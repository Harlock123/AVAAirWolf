using AVAAirWolf.Engine;

namespace AVAAirWolf.Render;

/// <summary>A flat, single-coloured, convex polygon of a model, in the model's own space: X right, Y forward, Z up.</summary>
public readonly record struct Face(V3[] V, uint Colour);

/// <summary>A model: its faces, and the part that spins (a rotor or a radar dish), if any.</summary>
public sealed class Model
{
    public List<Face> Body { get; } = [];
    public List<Face> Spinner { get; } = [];
    /// <summary>Where the spinning part turns about, and how fast (turns of the clock).</summary>
    public V3 Hub;
    public double Radius;

    public void Measure()
    {
        double r = 0;
        foreach (var f in Body.Concat(Spinner))
            foreach (var v in f.V) r = Math.Max(r, v.Length);
        Radius = r;
    }
}

/// <summary>
/// Every model in the game, built from boxes, beams, prisms and cylinders. None is copied from anywhere: they're
/// plain low-polygon shapes in the manner of mid-1980s 3D.
/// </summary>
public static class Models
{
    private static readonly Dictionary<(Kind, uint), Model> Cache = [];
    private static Model? _gunship;
    private static readonly Dictionary<(Trees, int), Model> TreeCache = [];

    public const uint Glass = 0xFF2A3A48, Dark = 0xFF2A2A26, Steel = 0xFF6A6E70, Concrete = 0xFF9A968C, White = 0xFFE8E8E0;

    public static Model For(Kind k, uint paint)
    {
        if (Cache.TryGetValue((k, paint), out var m)) return m;
        m = new Model();
        Build(m, k, paint);
        m.Measure();
        Cache[(k, paint)] = m;
        return m;
    }

    // ───────────────────────────── shapes ─────────────────────────────

    private static void Box(List<Face> f, double cx, double cy, double cz, double sx, double sy, double sz, uint c, uint? top = null)
    {
        double x0 = cx - sx / 2, x1 = cx + sx / 2, y0 = cy - sy / 2, y1 = cy + sy / 2, z0 = cz - sz / 2, z1 = cz + sz / 2;
        V3 a = new(x0, y0, z0), b = new(x1, y0, z0), c2 = new(x1, y1, z0), d = new(x0, y1, z0);
        V3 e = new(x0, y0, z1), g = new(x1, y0, z1), h = new(x1, y1, z1), i = new(x0, y1, z1);
        f.Add(new([e, g, h, i], top ?? c));
        f.Add(new([a, d, c2, b], c));
        f.Add(new([a, b, g, e], c));
        f.Add(new([c2, d, i, h], c));
        f.Add(new([b, c2, h, g], c));
        f.Add(new([d, a, e, i], c));
    }

    /// <summary>A square-section beam from one point to another.</summary>
    private static void Beam(List<Face> f, V3 p, V3 q, double t, uint c)
    {
        var axis = (q - p).Norm;
        var side = axis.Cross(Math.Abs(axis.Z) > 0.9 ? new V3(1, 0, 0) : V3.Up).Norm * (t / 2);
        var up = side.Cross(axis).Norm * (t / 2);
        V3[] r0 = [p + side + up, p - side + up, p - side - up, p + side - up];
        V3[] r1 = [q + side + up, q - side + up, q - side - up, q + side - up];
        for (int k = 0; k < 4; k++)
        {
            int n = (k + 1) % 4;
            f.Add(new([r0[k], r0[n], r1[n], r1[k]], c));
        }
        f.Add(new([r1[0], r1[1], r1[2], r1[3]], c));
        f.Add(new([r0[3], r0[2], r0[1], r0[0]], c));
    }

    private static void Cylinder(List<Face> f, double cx, double cy, double r, double z0, double z1, int sides, uint c, uint? top = null)
    {
        var ring0 = new V3[sides];
        var ring1 = new V3[sides];
        for (int k = 0; k < sides; k++)
        {
            double a = k * 2 * Math.PI / sides;
            ring0[k] = new V3(cx + Math.Cos(a) * r, cy + Math.Sin(a) * r, z0);
            ring1[k] = new V3(cx + Math.Cos(a) * r, cy + Math.Sin(a) * r, z1);
        }
        for (int k = 0; k < sides; k++)
        {
            int n = (k + 1) % sides;
            f.Add(new([ring0[k], ring0[n], ring1[n], ring1[k]], c));
        }
        f.Add(new(ring1, top ?? c));
    }

    /// <summary>A pyramid (or a cone with few sides) from a base ring up to a point.</summary>
    private static void Cone(List<Face> f, double cx, double cy, double r, double z0, double z1, int sides, uint c)
    {
        var apex = new V3(cx, cy, z1);
        for (int k = 0; k < sides; k++)
        {
            double a = k * 2 * Math.PI / sides + 0.4, b = (k + 1) * 2 * Math.PI / sides + 0.4;
            f.Add(new([new V3(cx + Math.Cos(a) * r, cy + Math.Sin(a) * r, z0), new V3(cx + Math.Cos(b) * r, cy + Math.Sin(b) * r, z0), apex],
                Terrain.Scale(c, k % 2 == 0 ? 1 : 0.85)));
        }
    }

    /// <summary>A ridge roof (triangular prism) along Y.</summary>
    private static void Roof(List<Face> f, double cx, double cy, double z, double sx, double sy, double rise, uint c)
    {
        double x0 = cx - sx / 2, x1 = cx + sx / 2, y0 = cy - sy / 2, y1 = cy + sy / 2;
        V3 a = new(x0, y0, z), b = new(x1, y0, z), c1 = new(x1, y1, z), d = new(x0, y1, z);
        V3 r0 = new(cx, y0, z + rise), r1 = new(cx, y1, z + rise);
        f.Add(new([a, r0, r1, d], c));
        f.Add(new([b, c1, r1, r0], Terrain.Scale(c, 0.85)));
        f.Add(new([a, b, r0], c));
        f.Add(new([c1, d, r1], c));
    }

    // ───────────────────────────── the models ─────────────────────────────

    private static void Build(Model m, Kind k, uint paint)
    {
        var f = m.Body;
        uint dark = Terrain.Scale(paint, 0.65), light = Terrain.Scale(paint, 1.15);
        switch (k)
        {
            case Kind.Tank:
                Box(f, -1.55, 0, 0.5, 0.7, 7, 1.0, Dark);
                Box(f, 1.55, 0, 0.5, 0.7, 7, 1.0, Dark);
                Box(f, 0, 0, 1.0, 2.6, 6.6, 1.0, paint);
                Box(f, 0, -0.4, 1.85, 2.4, 3.0, 0.75, light);
                Beam(f, new V3(0, 1.0, 1.85), new V3(0, 5.2, 1.95), 0.28, dark);
                break;
            case Kind.Apc:
                Box(f, 0, 0, 0.5, 3.0, 6.2, 0.9, Dark);
                Box(f, 0, -0.3, 1.45, 2.9, 5.4, 1.0, paint);
                f.Add(new([new V3(-1.45, 2.4, 1.0), new V3(1.45, 2.4, 1.0), new V3(1.45, 2.4, 1.95), new V3(-1.45, 2.4, 1.95)], paint));
                Box(f, 0, 2.8, 1.2, 2.9, 0.9, 0.5, light);
                Box(f, 0.4, 0.2, 2.15, 1.0, 1.0, 0.45, dark);
                Beam(f, new V3(0.4, 0.6, 2.2), new V3(0.4, 2.4, 2.25), 0.15, Dark);
                break;
            case Kind.Truck:
                Box(f, 0, 0, 0.5, 2.2, 6.2, 0.6, Dark);
                Box(f, 0, 2.2, 1.6, 2.3, 1.6, 1.8, paint);
                Box(f, 0, 3.0, 2.0, 2.0, 0.1, 0.7, Glass);
                Box(f, 0, -0.8, 1.9, 2.4, 4.2, 2.2, Terrain.Mix(paint, 0xFF6A6A50, 0.5), Terrain.Mix(paint, 0xFF8A8A6A, 0.5));
                break;
            case Kind.FlakTrack:
                Box(f, 0, 0, 0.5, 3.2, 6.4, 0.9, Dark);
                Box(f, 0, 0, 1.35, 3.0, 6.0, 0.9, paint);
                Box(f, 0, -0.4, 2.25, 2.4, 2.4, 1.0, light);
                foreach (double x in new[] { -0.8, -0.4, 0.4, 0.8 })
                    Beam(f, new V3(x, 0.6, 2.4), new V3(x, 3.0, 3.6), 0.14, Dark);
                Beam(f, new V3(0, -1.4, 2.7), new V3(0, -1.4, 3.6), 0.2, Steel);
                Box(f, 0, -1.4, 3.8, 1.6, 0.15, 0.9, Steel);
                break;
            case Kind.SamLauncher:
                Box(f, 0, 0, 0.5, 2.6, 7.2, 0.7, Dark);
                Box(f, 0, 2.6, 1.6, 2.6, 1.8, 1.8, paint);
                Box(f, 0, -1.0, 1.15, 2.6, 4.6, 0.6, paint);
                foreach (double x in new[] { -0.7, 0, 0.7 })
                {
                    Beam(f, new V3(x, -2.8, 1.6), new V3(x, 1.2, 3.9), 0.18, dark);
                    Beam(f, new V3(x, -2.6, 1.95), new V3(x, 1.0, 4.05), 0.36, White);
                }
                break;
            case Kind.Infantry:
                foreach (var (x, y) in new[] { (-1.2, 0.8), (0.9, 1.4), (-0.3, -0.9), (1.5, -0.6), (0.2, 2.6) })
                {
                    Box(f, x, y, 0.55, 0.45, 0.35, 1.1, dark);
                    Box(f, x, y, 1.4, 0.55, 0.4, 0.6, paint);
                    Box(f, x, y, 1.85, 0.3, 0.3, 0.3, 0xFF8A6A50);
                }
                Beam(f, new V3(0.9, 1.4, 1.6), new V3(0.9, 2.6, 1.9), 0.22, Dark);
                break;
            case Kind.Hind:
                Box(f, 0, 0.5, 1.9, 2.4, 7.5, 2.3, paint);
                Box(f, 0, 4.9, 1.6, 1.8, 1.8, 1.7, Glass);
                Box(f, 0, 6.1, 1.3, 1.2, 1.0, 1.1, light);
                Box(f, 0, 1.3, 3.3, 1.6, 4.2, 0.8, dark);
                Beam(f, new V3(0, -3.0, 2.2), new V3(0, -11.5, 2.9), 0.8, paint);
                Box(f, 0, -11.4, 4.0, 0.3, 1.4, 2.6, dark);
                Box(f, 0, 0.3, 1.6, 6.8, 1.3, 0.25, dark);
                Box(f, -3.0, 0.4, 1.1, 0.6, 2.0, 0.6, Steel);
                Box(f, 3.0, 0.4, 1.1, 0.6, 2.0, 0.6, Steel);
                Box(f, 0, 0.5, 0.4, 2.0, 3.0, 0.15, Dark);
                Rotor(m, new V3(0, 1, 3.95), 8.6, 5, Dark);
                break;
            case Kind.Headquarters:
                Box(f, 0, 0, 5, 30, 20, 10, Concrete, 0xFF6A6860);
                Box(f, -12, 14, 3, 10, 9, 6, Concrete, 0xFF6A6860);
                Box(f, 6, 0, 11, 8, 6, 2, 0xFF5A5850);
                for (int i = -3; i <= 3; i++) Box(f, i * 4, -10.05, 6.5, 2, 0.1, 1.6, Glass);
                Beam(f, new V3(10, -4, 10), new V3(10, -4, 26), 0.5, Steel);
                Beam(f, new V3(-8, 4, 10), new V3(-8, 4, 18), 0.4, Steel);
                break;
            case Kind.Depot:
                foreach (var (x, y) in new[] { (-10.0, 0.0), (0.0, 6.0), (10.0, -1.0), (2.0, -9.0) })
                    Cylinder(f, x, y, 4.2, 0, 7, 8, 0xFFB0B0A8, 0xFF8A8A84);
                Beam(f, new V3(-10, 0, 1), new V3(10, -1, 1), 0.5, Steel);
                Box(f, -6, -14, 2, 9, 5, 4, paint);
                break;
            case Kind.Radar:
                Box(f, 0, 0, 3, 10, 8, 6, Concrete, 0xFF6A6860);
                Beam(f, new V3(0, 0, 6), new V3(0, 0, 13), 1.0, Steel);
                m.Hub = new V3(0, 0, 14);
                m.Spinner.Add(new([new V3(-6, -1.5, -1.5), new V3(6, -1.5, -1.5), new V3(6, 1.5, 3), new V3(-6, 1.5, 3)], 0xFFC8CCD0));
                m.Spinner.Add(new([new V3(-6, -1.6, -1.6), new V3(-6, 1.4, 2.9), new V3(6, 1.4, 2.9), new V3(6, -1.6, -1.6)], Steel));
                break;
            case Kind.Bunker:
                Box(f, 0, 0, 1.6, 14, 9, 3.2, Concrete);
                Box(f, 0, 4.55, 1.9, 9, 0.1, 0.6, Dark);
                Roof(f, 0, 0, 3.2, 14, 9, 1.2, 0xFF7A766C);
                break;
            case Kind.AmmoDump:
                Box(f, 0, -12, 1.2, 26, 2.5, 2.4, 0xFF7A6A4A);
                Box(f, -12, 0, 1.2, 2.5, 22, 2.4, 0xFF7A6A4A);
                Box(f, 12, 0, 1.2, 2.5, 22, 2.4, 0xFF7A6A4A);
                for (int i = 0; i < 6; i++)
                    Box(f, -6 + i % 3 * 6, -2 + i / 3 * 7, 1.1, 4, 5, 2.2, dark, paint);
                break;
            case Kind.CommandPost:
                Box(f, -5, 0, 1.6, 6, 8, 3.2, paint);
                Roof(f, -5, 0, 3.2, 6, 8, 1.5, dark);
                Box(f, 5, 2, 1.3, 5, 6, 2.6, paint);
                Roof(f, 5, 2, 2.6, 5, 6, 1.3, dark);
                Beam(f, new V3(1, -5, 0), new V3(1, -5, 14), 0.3, Steel);
                break;
            case Kind.Pad:
                Box(f, 0, 0, 0.15, 30, 30, 0.3, 0xFF6A6A66);
                Box(f, -4.5, 0, 0.33, 1.6, 11, 0.06, White);
                Box(f, 4.5, 0, 0.33, 1.6, 11, 0.06, White);
                Box(f, 0, 0, 0.33, 7.4, 1.6, 0.06, White);
                break;
            case Kind.Hangar:
                Box(f, 0, 0, 4.5, 26, 32, 9, 0xFF7A8070);
                Roof(f, 0, 0, 9, 26, 32, 4, 0xFF5A6050);
                Box(f, 0, 16.05, 4, 18, 0.1, 8, 0xFF3A3E36);
                break;
            case Kind.Tower:
                foreach (var (x, y) in new[] { (-2.0, -2.0), (2.0, -2.0), (2.0, 2.0), (-2.0, 2.0) })
                    Beam(f, new V3(x, y, 0), new V3(x * 0.7, y * 0.7, 11), 0.4, Steel);
                Box(f, 0, 0, 12.5, 5, 5, 3, Concrete, 0xFF5A5A58);
                Box(f, 0, 0, 12.8, 5.1, 5.1, 1.2, Glass);
                break;
        }
    }

    private static void Rotor(Model m, V3 hub, double radius, int blades, uint c)
    {
        m.Hub = hub;
        for (int b = 0; b < blades; b++)
        {
            double a = b * 2 * Math.PI / blades;
            var dir = new V3(Math.Cos(a), Math.Sin(a), 0);
            var side = new V3(-dir.Y, dir.X, 0) * 0.28;
            m.Spinner.Add(new([dir * 0.5 + side, dir * radius + side, dir * radius - side, dir * 0.5 - side], c));
        }
    }

    /// <summary>The player's gunship, seen from outside: a slim tandem two-seater on stub wings.</summary>
    public static Model Gunship
    {
        get
        {
            if (_gunship is { } g) return g;
            var m = new Model();
            var f = m.Body;
            const uint paint = 0xFF5C6644, dark = 0xFF3A4030;
            Box(f, 0, 0.6, 1.7, 1.3, 7.2, 1.9, paint, dark);
            Box(f, 0, 2.4, 2.8, 1.05, 3.2, 0.9, Glass);
            Box(f, 0, 4.45, 1.3, 0.8, 1.0, 1.0, dark);
            Box(f, 0, 4.9, 1.0, 0.5, 0.5, 0.5, Glass);
            Beam(f, new V3(0, -3.0, 2.0), new V3(0, -10.2, 2.4), 0.6, paint);
            Box(f, 0, -10.2, 3.4, 0.25, 1.2, 2.6, dark);
            Box(f, 0, -9.6, 2.2, 3.2, 0.8, 0.15, dark);
            Box(f, 0, 0.3, 1.4, 4.8, 1.0, 0.2, dark);
            Box(f, -2.2, 0.5, 0.95, 0.5, 2.2, 0.55, Steel);
            Box(f, 2.2, 0.5, 0.95, 0.5, 2.2, 0.55, Steel);
            Box(f, -0.95, -0.3, 2.6, 0.7, 2.6, 0.8, paint);
            Box(f, 0.95, -0.3, 2.6, 0.7, 2.6, 0.8, paint);
            Beam(f, new V3(0, 0.3, 2.9), new V3(0, 0.3, 3.6), 0.3, Dark);
            Beam(f, new V3(-0.6, 1.5, 0.2), new V3(-0.6, -1.5, 0.2), 0.12, Dark);
            Beam(f, new V3(0.6, 1.5, 0.2), new V3(0.6, -1.5, 0.2), 0.12, Dark);
            Rotor(m, new V3(0, 0.3, 3.7), 7.3, 4, 0xFF22241E);
            m.Measure();
            return _gunship = m;
        }
    }

    public static Model Tree(Trees kind, uint leaf, int variety)
    {
        if (TreeCache.TryGetValue((kind, variety), out var m)) return m;
        m = new Model();
        var f = m.Body;
        uint trunk = 0xFF5A4630;
        uint c = Terrain.Scale(leaf, 0.85 + variety * 0.1);
        switch (kind)
        {
            case Trees.Pines:
                Beam(f, new V3(0, 0, 0), new V3(0, 0, 0.25), 0.6, trunk);
                Cone(f, 0, 0, 3.4, 0.15, 0.66, 5, c);
                Cone(f, 0, 0, 2.5, 0.45, 1, 5, Terrain.Scale(c, 1.1));
                break;
            case Trees.Palms:
                Beam(f, new V3(0, 0, 0), new V3(0.6, 0.3, 0.92), 0.5, trunk);
                for (int k = 0; k < 5; k++)
                {
                    double a = k * 2 * Math.PI / 5 + variety;
                    var tip = new V3(0.6 + Math.Cos(a) * 4.5, 0.3 + Math.Sin(a) * 4.5, 0.62);
                    var side = new V3(-Math.Sin(a), Math.Cos(a), 0) * 0.9;
                    f.Add(new([new V3(0.6, 0.3, 0.95), tip + side, tip, tip - side], k % 2 == 0 ? c : Terrain.Scale(c, 0.8)));
                }
                break;
            default:
                Beam(f, new V3(0, 0, 0), new V3(0, 0, 0.45), 0.6, trunk);
                Box(f, 0, 0, 0.7, 5.5, 5.5, 0.55, c, Terrain.Scale(c, 1.15));
                Box(f, 0, 0, 0.72, 3.8, 6.8, 0.4, Terrain.Scale(c, 0.9));
                break;
        }
        // Trees are built a metre high (but true width): the renderer stretches them to their height.
        m.Measure();
        TreeCache[(kind, variety)] = m;
        return m;
    }
}
