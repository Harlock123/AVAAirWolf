using AVAAirWolf.Engine;

namespace AVAAirWolf.Render;

/// <summary>Where a view is seen from: the eye, and the directions forward, right and up (all unit length).</summary>
public readonly record struct Camera(V3 Eye, V3 Fwd, V3 Right, V3 Up, double HalfFov)
{
    /// <summary>The camera of an aircraft with a heading, a pitch (nose down positive) and a roll (right wing down positive).</summary>
    public static Camera Of(V3 eye, double heading, double pitch, double roll, double halfFov)
    {
        var f0 = Angle.Ahead(heading);
        var r0 = Angle.Right(heading);
        var u0 = V3.Up;
        var f1 = f0 * Math.Cos(pitch) - u0 * Math.Sin(pitch);
        var u1 = u0 * Math.Cos(pitch) + f0 * Math.Sin(pitch);
        var r2 = r0 * Math.Cos(roll) - u1 * Math.Sin(roll);
        var u2 = u1 * Math.Cos(roll) + r0 * Math.Sin(roll);
        return new Camera(eye, f1, r2, u2, halfFov);
    }

    /// <summary>A level-ish camera looking from one point at another.</summary>
    public static Camera Looking(V3 eye, V3 at, double halfFov)
    {
        var f = (at - eye).Norm;
        var r = f.Cross(V3.Up).Norm;
        if (r.Length < 0.5) r = new V3(1, 0, 0);
        var u = r.Cross(f).Norm;
        return new Camera(eye, f, r, u, halfFov);
    }
}

public enum Look { Normal, Night, Thermal }

/// <summary>
/// Draws the world into a pixel buffer the way mid-1980s 3D did it, only faster: flat-shaded polygons, nearest
/// first by a depth buffer, fading into the haze with distance. The land is drawn as its triangles out to the haze;
/// units, trees, smoke and rounds go in after. Pure pixel work: no Avalonia in here.
/// </summary>
public sealed class Renderer
{
    public const double Near = 0.4;

    public int W { get; }
    public int H { get; }
    public uint[] Pixels { get; }
    private readonly float[] _z;
    private double _focal, _cx, _cy;
    private Camera _cam;
    private uint _haze, _skyTop, _below;
    private double _far, _fogNear;
    private Look _look;
    private double _clock;
    private Palette _pal = Theatre.All[0].Colours;

    public Renderer(int w, int h)
    {
        W = w;
        H = h;
        Pixels = new uint[w * h];
        _z = new float[w * h];
    }

    public double Focal => _focal;
    public Camera Camera => _cam;

    /// <summary>Draws the world as seen by <paramref name="cam"/>.</summary>
    public void Draw(World w, Camera cam, double clock, Look look, bool showPlayer = false, double far = 7000)
    {
        _cam = cam;
        _clock = clock;
        _look = look;
        _pal = w.Theatre.Colours;
        _focal = W / 2.0 / Math.Tan(cam.HalfFov);
        _cx = W / 2.0;
        _cy = H / 2.0;
        _far = look == Look.Night ? Math.Min(far, 4200) : far;
        _fogNear = _far * 0.35;
        (_skyTop, _haze, _below) = look switch
        {
            Look.Night => (0xFF060814u, 0xFF1A2230u, 0xFF101620u),
            Look.Thermal => (0xFF101010u, 0xFF303030u, 0xFF282828u),
            _ => (_pal.SkyTop, _pal.Haze, Terrain.Scale(_pal.Haze, 0.92)),
        };
        Sky();
        Ground(w.Land);
        Forest(w);
        foreach (var u in w.Units) Unit(w, u);
        if (showPlayer) Player(w);
        foreach (var s in w.Shots) Round(s);
        foreach (var d in w.Decoys) Disc(d.Pos, d.Flare ? 1.6 : 0.8, d.Flare ? 0xFFFFF0C0 : 0xFFB0B0B0, glow: d.Flare);
        foreach (var p in w.Puffs) Puff(p);
    }

    // ───────────────────────────── projection ─────────────────────────────

    private V3 ToCam(V3 p)
    {
        var d = p - _cam.Eye;
        return new V3(d.Dot(_cam.Right), d.Dot(_cam.Up), d.Dot(_cam.Fwd));
    }

    /// <summary>Where a world point falls on the picture, in its pixels, or null if it's behind the eye.</summary>
    public (double X, double Y, double Depth)? Project(V3 p)
    {
        var c = ToCam(p);
        if (c.Z < Near) return null;
        return (_cx + c.X / c.Z * _focal, _cy - c.Y / c.Z * _focal, c.Z);
    }

    // ───────────────────────────── the sky ─────────────────────────────

    private void Sky()
    {
        Span<uint> lut = stackalloc uint[257];
        for (int k = 0; k <= 256; k++)
        {
            double e = k / 256.0;
            lut[k] = Terrain.Mix(_haze, _skyTop, Math.Pow(Math.Min(1, e * 2.6), 0.75));
        }
        var f = _cam.Fwd;
        var r = _cam.Right;
        var u = _cam.Up;
        bool stars = _look == Look.Night;
        for (int y = 0; y < H; y++)
        {
            double v = (y + 0.5 - _cy) / _focal;
            for (int x = 0; x < W; x++)
            {
                double uu = (x + 0.5 - _cx) / _focal;
                double z = f.Z + r.Z * uu - u.Z * v;
                double e = z / Math.Sqrt(1 + uu * uu + v * v);
                int i = y * W + x;
                _z[i] = 0;
                Pixels[i] = e <= 0 ? _below : lut[(int)(e * 256)];
            }
        }
        if (stars)
        {
            for (int s = 0; s < 220; s++)
            {
                uint hsh = Terrain.Hash(s, 3, 9);
                double az = (hsh & 0xFFFF) / 65536.0 * 2 * Math.PI, el = ((hsh >> 16) & 0xFFF) / 4096.0 * 1.2 + 0.03;
                var dir = new V3(Math.Sin(az) * Math.Cos(el), Math.Cos(az) * Math.Cos(el), Math.Sin(el));
                if (Project(_cam.Eye + dir * 1000) is { } p && p.X >= 0 && p.X < W && p.Y >= 0 && p.Y < H)
                    Pixels[(int)p.Y * W + (int)p.X] = (hsh & 3) == 0 ? 0xFFFFFFFF : 0xFF8890A0;
            }
        }
    }

    // ───────────────────────────── the land ─────────────────────────────

    private void Ground(Terrain land)
    {
        var e = _cam.Eye;
        double tanX = (W / 2.0 + 2) / _focal, tanY = (H / 2.0 + 2) / _focal;
        const double cellR = Terrain.Cell * 0.75;
        int i0 = Math.Max(0, (int)((e.X - _far) / Terrain.Cell)), i1 = Math.Min(Terrain.N - 1, (int)((e.X + _far) / Terrain.Cell));
        int j0 = Math.Max(0, (int)((e.Y - _far) / Terrain.Cell)), j1 = Math.Min(Terrain.N - 1, (int)((e.Y + _far) / Terrain.Cell));
        Span<V3> tri = stackalloc V3[3];
        double far2 = _far * _far;
        for (int j = j0; j <= j1; j++)
        for (int i = i0; i <= i1; i++)
        {
            double mx = (i + 0.5) * Terrain.Cell, my = (j + 0.5) * Terrain.Cell;
            double dx = mx - e.X, dy = my - e.Y;
            double d2 = dx * dx + dy * dy;
            if (d2 > far2) continue;
            var mid = ToCam(new V3(mx, my, land.Corner(i, j)));
            if (mid.Z < -cellR - 400) continue;
            double zz = Math.Max(mid.Z, 1) + cellR;
            if (Math.Abs(mid.X) > zz * tanX + cellR) continue;
            if (Math.Abs(mid.Y) > zz * tanY + cellR + 600) continue;
            var a = ToCam(new V3(i * Terrain.Cell, j * Terrain.Cell, land.Corner(i, j)));
            var b = ToCam(new V3((i + 1) * Terrain.Cell, j * Terrain.Cell, land.Corner(i + 1, j)));
            var c = ToCam(new V3((i + 1) * Terrain.Cell, (j + 1) * Terrain.Cell, land.Corner(i + 1, j + 1)));
            var d = ToCam(new V3(i * Terrain.Cell, (j + 1) * Terrain.Cell, land.Corner(i, j + 1)));
            double dist = Math.Sqrt(d2);
            tri[0] = a; tri[1] = b; tri[2] = c;
            Poly(tri, Lit(land.Colour[2 * (j * Terrain.N + i)], dist, true));
            tri[0] = a; tri[1] = c; tri[2] = d;
            Poly(tri, Lit(land.Colour[2 * (j * Terrain.N + i) + 1], dist, true));
        }
    }

    /// <summary>A colour as the current look shows it, faded into the haze by distance.</summary>
    private uint Lit(uint c, double dist, bool land = false, bool hot = false)
    {
        switch (_look)
        {
            case Look.Night:
                c = Terrain.Scale(Terrain.Mix(c, 0xFF304060, 0.3), 0.46);
                break;
            case Look.Thermal:
            {
                double lum = (((c >> 16) & 255) * 0.3 + ((c >> 8) & 255) * 0.59 + (c & 255) * 0.11) / 255;
                double v = hot ? 150 + lum * 105 : land ? 40 + lum * 70 : 70 + lum * 90;
                uint g = (uint)Math.Clamp(v, 0, 255);
                c = 0xFF000000u | g << 16 | g << 8 | g;
                break;
            }
        }
        double t = (dist - _fogNear) / (_far - _fogNear);
        return t <= 0 ? c : Terrain.Mix(c, _haze, t);
    }

    // ───────────────────────────── models ─────────────────────────────

    private void Forest(World w)
    {
        if (w.Theatre.Trees == Trees.None) return;
        var e = _cam.Eye;
        double range = _look == Look.Thermal ? 2600 : 2300;
        int bx0 = Math.Max(0, (int)((e.X - range) / 1000)), bx1 = Math.Min(World.TreeGrid - 1, (int)((e.X + range) / 1000));
        int by0 = Math.Max(0, (int)((e.Y - range) / 1000)), by1 = Math.Min(World.TreeGrid - 1, (int)((e.Y + range) / 1000));
        double tanX = (W / 2.0 + 2) / _focal;
        for (int by = by0; by <= by1; by++)
        for (int bx = bx0; bx <= bx1; bx++)
        {
            foreach (var (at, tall) in w.Trees[by * World.TreeGrid + bx])
            {
                var c = ToCam(at + new V3(0, 0, tall * 0.5));
                if (c.Z < -8 || c.Z > range) continue;
                if (Math.Abs(c.X) > Math.Max(c.Z, 0) * tanX + 8) continue;
                double px = tall * _focal / Math.Max(1, c.Z);
                int variety = (int)(Terrain.Hash((int)at.X, (int)at.Y, 1) % 3);
                if (px < 3)
                {
                    Disc(at + new V3(0, 0, tall * 0.6), tall * 0.25, Terrain.Scale(w.Theatre.Colours.Tree, 0.85 + variety * 0.1));
                    continue;
                }
                var m = Models.Tree(w.Theatre.Trees, w.Theatre.Colours.Tree, variety);
                double turn = (Terrain.Hash((int)at.X, (int)at.Y, 2) & 255) / 40.0;
                Mesh(m.Body, at, turn, 0, new V3(1, 1, tall), c.Z, 1, false);
            }
        }
    }

    private void Unit(World w, Unit u)
    {
        var c = ToCam(u.Centre);
        if (c.Z > _far) return;
        var stats = u.S;
        double size = Math.Max(stats.Radius, stats.Tall);
        if (c.Z < -size * 2) return;
        double tanX = (W / 2.0 + 2) / _focal;
        if (Math.Abs(c.X) > Math.Max(c.Z, 0) * tanX + size * 1.5) return;
        uint paint = u.Side == Side.Enemy ? _pal.Enemy : _pal.Friend;
        var m = Models.For(u.Kind, paint);
        double px = size * _focal / Math.Max(1, c.Z);
        bool hot = _look == Look.Thermal && !stats.Building && (!u.Dead || u.Wrecked < 30);
        if (px < 1.6)
        {
            if (!stats.Building || px > 0.4) Disc(u.Centre, size * 0.6, Lit(u.Dead ? 0xFF303030 : paint, c.Z, hot: hot));
            return;
        }
        double dark = u.Dead ? (stats.Building ? 0.35 : 0.3) : 1;
        var scale = u.Dead && stats.Building ? new V3(1, 1, 0.35) : new V3(1, 1, 1);
        double roll = u.Kind == Kind.Hind && !u.Dead ? Math.Clamp(Angle.Wrap(Math.Atan2(u.Vel.X, u.Vel.Y) - u.Heading) * 0.2, -0.25, 0.25) * Math.Min(1, u.Vel.LengthXY / 20) : 0;
        Mesh(m.Body, u.Pos, u.Heading, roll, scale, c.Z, dark, hot);
        if (m.Spinner.Count > 0 && !(u.Dead && stats.Building) && !(u.Dead && stats.Air && u.Wrecked > 0.2 && u.Pos.Z <= w.Land.Height(u.Pos) + 1))
        {
            double spin = u.Kind == Kind.Radar ? _clock * 1.3 : _clock * 26;
            if (u.Dead) spin = 0;
            var hub = u.Pos + Rot(m.Hub, u.Heading, roll);
            Mesh(m.Spinner, hub, u.Heading + spin, roll, new V3(1, 1, 1), c.Z, dark, hot);
        }
    }

    private void Player(World w)
    {
        var h = w.Player;
        var m = Models.Gunship;
        var at = h.Pos - new V3(0, 0, Heli.SkidHeight);
        double dist = (at - _cam.Eye).Length;
        Mesh(m.Body, at, h.Heading, h.Roll, new V3(1, 1, 1), dist, h.Crashed ? 0.3 : 1, false, h.Pitch);
        if (!h.Crashed)
            Mesh(m.Spinner, at + Rot(m.Hub, h.Heading, h.Roll, h.Pitch), h.Heading + h.Spin, h.Roll, new V3(1, 1, 1), dist, 1, false, h.Pitch);
    }

    /// <summary>A model-space point turned to a heading (and tipped by a roll and a nose-down pitch).</summary>
    private static V3 Rot(V3 v, double heading, double roll, double pitch = 0)
    {
        if (pitch != 0)
        {
            double cp = Math.Cos(pitch), sp = Math.Sin(pitch);
            v = new V3(v.X, v.Y * cp + v.Z * sp, -v.Y * sp + v.Z * cp);
        }
        if (roll != 0)
        {
            double cr = Math.Cos(roll), sr = Math.Sin(roll);
            v = new V3(v.X * cr + v.Z * sr, v.Y, -v.X * sr + v.Z * cr);
        }
        var f = Angle.Ahead(heading);
        var r = Angle.Right(heading);
        return r * v.X + f * v.Y + V3.Up * v.Z;
    }

    private void Mesh(List<Face> faces, V3 at, double heading, double roll, V3 scale, double dist, double dark, bool hot, double pitch = 0)
    {
        Span<V3> cam = stackalloc V3[8];
        foreach (var face in faces)
        {
            int n = Math.Min(8, face.V.Length);
            V3 w0 = default, w1 = default, w2 = default;
            for (int k = 0; k < n; k++)
            {
                var v = face.V[k];
                var wv = at + Rot(new V3(v.X * scale.X, v.Y * scale.Y, v.Z * scale.Z), heading, roll, pitch);
                if (k == 0) w0 = wv;
                else if (k == 1) w1 = wv;
                else if (k == 2) w2 = wv;
                cam[k] = ToCam(wv);
            }
            var normal = (w1 - w0).Cross(w2 - w0).Norm;
            if (normal.Dot(_cam.Eye - w0) < 0) normal = -normal;
            double light = 0.5 + 0.55 * Math.Max(0, normal.Dot(Terrain.Sun));
            uint col = Terrain.Scale(face.Colour, light * dark);
            Poly(cam[..n], Lit(col, dist, hot: hot));
        }
    }

    // ───────────────────────────── rounds, smoke, fire ─────────────────────────────

    private void Round(Shot s)
    {
        switch (s.Kind)
        {
            case ShotKind.Shell:
                Streak(s.Pos, s.Vel, 0.35, 0xFFFFE060);
                break;
            case ShotKind.Bullet:
                Streak(s.Pos, s.Vel, 0.35, 0xFFFF7040);
                break;
            case ShotKind.TankRound:
                Disc(s.Pos, 0.4, 0xFFFFC080, glow: true);
                break;
            case ShotKind.Flak:
                break;
            case ShotKind.Rocket:
                Disc(s.Pos, 0.5, 0xFFE8E8E0);
                Disc(s.Pos - s.Vel.Norm * 1.5, 0.7, 0xFFFFC040, glow: true);
                break;
            default:
                Disc(s.Pos, 0.6, 0xFFE0E0D8);
                Disc(s.Pos - s.Vel.Norm * 1.8, 0.9, 0xFFFFF0A0, glow: true);
                break;
        }
    }

    private void Streak(V3 p, V3 vel, double r, uint c)
    {
        var dir = vel.Norm;
        for (int k = 0; k < 4; k++) Disc(p - dir * (k * 2.5), r, c, glow: true);
    }

    private void Puff(Puff p)
    {
        double t = p.Age / p.Life;
        uint c = p.Kind switch
        {
            Fx.Flash => 0xFFFFFFE0,
            Fx.Fire => Terrain.Mix(0xFFFFE070, 0xFFC03010, t * 1.4),
            Fx.Smoke => Terrain.Mix(0xFF2A2A28, 0xFF6A6A66, t),
            Fx.Dust => Terrain.Mix(_pal.Shore, _haze, t * 0.5),
            Fx.Splash => Terrain.Mix(0xFFE0ECF0, 0xFF8AA0B0, t),
            _ => 0xFFFFF0A0,
        };
        bool glow = p.Kind is Fx.Flash or Fx.Fire or Fx.Spark;
        if (p.Kind == Fx.Smoke && t > 0.6)
        {
            // Thinning smoke: drawn as a dither so the land shows through.
            Disc(p.Pos, p.Size, c, glow: false, dither: true);
            return;
        }
        Disc(p.Pos, p.Size, c, glow);
    }

    /// <summary>A round disc facing the eye, at the depth of its centre.</summary>
    private void Disc(V3 p, double radius, uint c, bool glow = false, bool dither = false)
    {
        var cc = ToCam(p);
        if (cc.Z < Near || cc.Z > _far + 500) return;
        double sx = _cx + cc.X / cc.Z * _focal, sy = _cy - cc.Y / cc.Z * _focal;
        double r = radius * _focal / cc.Z;
        uint col = glow && _look != Look.Thermal ? c : Lit(c, cc.Z, hot: glow);
        if (glow && _look == Look.Thermal) col = 0xFFFFFFFF;
        float iz = (float)(1 / cc.Z);
        if (r < 0.7)
        {
            int x = (int)sx, y = (int)sy;
            if (x < 0 || y < 0 || x >= W || y >= H) return;
            int i = y * W + x;
            if (iz > _z[i]) { Pixels[i] = col; _z[i] = iz; }
            return;
        }
        int x0 = Math.Max(0, (int)(sx - r)), x1 = Math.Min(W - 1, (int)(sx + r));
        int y0 = Math.Max(0, (int)(sy - r)), y1 = Math.Min(H - 1, (int)(sy + r));
        double r2 = r * r;
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
        {
            double dx = x + 0.5 - sx, dy = y + 0.5 - sy;
            if (dx * dx + dy * dy > r2) continue;
            if (dither && ((x + y) & 1) == 0) continue;
            int i = y * W + x;
            if (iz > _z[i]) { Pixels[i] = col; _z[i] = iz; }
        }
    }

    // ───────────────────────────── polygons ─────────────────────────────

    /// <summary>Clips a convex polygon (in camera space) to the near plane, projects it and fills it.</summary>
    private void Poly(ReadOnlySpan<V3> cam, uint colour)
    {
        int n = cam.Length;
        Span<V3> clipped = stackalloc V3[12];
        int m = 0;
        bool allIn = true;
        for (int k = 0; k < n; k++)
            if (cam[k].Z < Near) { allIn = false; break; }
        if (allIn)
        {
            for (int k = 0; k < n; k++) clipped[m++] = cam[k];
        }
        else
        {
            for (int k = 0; k < n; k++)
            {
                var a = cam[k];
                var b = cam[(k + 1) % n];
                bool ain = a.Z >= Near, bin = b.Z >= Near;
                if (ain) clipped[m++] = a;
                if (ain != bin && m < 11)
                {
                    double t = (Near - a.Z) / (b.Z - a.Z);
                    clipped[m++] = a + (b - a) * t;
                }
            }
            if (m < 3) return;
        }
        Span<double> xs = stackalloc double[12];
        Span<double> ys = stackalloc double[12];
        Span<double> iz = stackalloc double[12];
        double minY = double.MaxValue, maxY = double.MinValue;
        double minX = double.MaxValue, maxX = double.MinValue;
        for (int k = 0; k < m; k++)
        {
            double inv = 1 / clipped[k].Z;
            xs[k] = _cx + clipped[k].X * inv * _focal;
            ys[k] = _cy - clipped[k].Y * inv * _focal;
            iz[k] = inv;
            minY = Math.Min(minY, ys[k]);
            maxY = Math.Max(maxY, ys[k]);
            minX = Math.Min(minX, xs[k]);
            maxX = Math.Max(maxX, xs[k]);
        }
        if (maxX < 0 || minX > W || maxY < 0 || minY > H) return;
        // Depth (1/z) is a plane across the screen: find it from the widest triangle of the polygon.
        double best = 0, A = 0, B = 0;
        for (int k = 1; k + 1 < m; k++)
        {
            double den = (xs[k] - xs[0]) * (ys[k + 1] - ys[0]) - (xs[k + 1] - xs[0]) * (ys[k] - ys[0]);
            if (Math.Abs(den) <= Math.Abs(best)) continue;
            best = den;
            A = ((iz[k] - iz[0]) * (ys[k + 1] - ys[0]) - (iz[k + 1] - iz[0]) * (ys[k] - ys[0])) / den;
            B = ((iz[k + 1] - iz[0]) * (xs[k] - xs[0]) - (iz[k] - iz[0]) * (xs[k + 1] - xs[0])) / den;
        }
        if (Math.Abs(best) < 1e-7) return;
        double C = iz[0] - A * xs[0] - B * ys[0];
        int yStart = Math.Max(0, (int)Math.Ceiling(minY - 0.5)), yEnd = Math.Min(H - 1, (int)Math.Ceiling(maxY - 0.5) - 1);
        for (int y = yStart; y <= yEnd; y++)
        {
            double yc = y + 0.5;
            double xl = double.MaxValue, xr = double.MinValue;
            for (int k = 0; k < m; k++)
            {
                int n2 = k + 1 == m ? 0 : k + 1;
                double ya = ys[k], yb = ys[n2];
                if (ya == yb || yc < Math.Min(ya, yb) || yc >= Math.Max(ya, yb)) continue;
                double x = xs[k] + (yc - ya) / (yb - ya) * (xs[n2] - xs[k]);
                if (x < xl) xl = x;
                if (x > xr) xr = x;
            }
            if (xl > xr) continue;
            int x0 = Math.Max(0, (int)Math.Ceiling(xl - 0.5)), x1 = Math.Min(W - 1, (int)Math.Ceiling(xr - 0.5) - 1);
            if (x1 < x0) continue;
            int row = y * W;
            double z = A * (x0 + 0.5) + B * yc + C;
            for (int x = x0; x <= x1; x++, z += A)
            {
                int i = row + x;
                if (z > _z[i])
                {
                    _z[i] = (float)z;
                    Pixels[i] = colour;
                }
            }
        }
    }
}
