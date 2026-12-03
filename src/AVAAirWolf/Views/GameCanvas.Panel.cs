using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using AVAAirWolf.Engine;
using AVAAirWolf.Render;

namespace AVAAirWolf.Views;

public sealed partial class GameCanvas
{
    private const double PanelY = 512;

    // ───────────────────────────── the instrument panel ─────────────────────────────

    private void DrawPanel(DrawingContext dc, World w)
    {
        var h = w.Player;
        dc.FillRectangle(Brush(0xFF22241E), new Rect(0, PanelY, ScreenWidth, ScreenHeight - PanelY));
        dc.FillRectangle(Brush(0xFF34372D), new Rect(0, PanelY, ScreenWidth, 4));
        // Screws.
        foreach (var (x, y) in new[] { (10.0, 526.0), (1014.0, 526.0), (10.0, 756.0), (1014.0, 756.0) })
            dc.DrawEllipse(Brush(0xFF4A4C42), null, new Point(x, y), 4, 4);

        DrawTads(dc, w, new Rect(22, 526, 280, 224));
        DrawThreats(dc, w, new Point(452, 640), 104);
        DrawStores(dc, w, new Rect(578, 526, 210, 224));
        DrawGauges(dc, w, new Rect(800, 526, 204, 224));
    }

    private static void Bezel(DrawingContext dc, Rect r, string title)
    {
        dc.FillRectangle(Brush(0xFF101210), r.Inflate(6), 6);
        dc.DrawRectangle(null, Pen(0xFF4A4E40, 2), r.Inflate(6), 6, 6);
        Text(dc, title, new Point(r.X + 4, r.Y - 1), 15, 0xFF9AA088, shadow: false);
    }

    /// <summary>The targeting camera: a zoomed picture of the target, in black and white (thermal at night).</summary>
    private void DrawTads(DrawingContext dc, World w, Rect r)
    {
        var h = w.Player;
        Bezel(dc, r, "");
        if (!h.Has(Systems.Tads))
        {
            for (int k = 0; k < 600; k++)
            {
                uint hs = Terrain.Hash(k, (int)(_clock * 20), 7);
                dc.FillRectangle(Brush((hs & 1) == 0 ? 0xFF6A6A6A : 0xFF2A2A2A), new Rect(r.X + hs % 276, r.Y + (hs >> 9) % 220, 4, 3));
            }
            Text(dc, "TADS FAIL", r.Center, 34, Red, center: true);
            return;
        }
        Camera cam;
        var t = h.Target;
        if (t is not null)
        {
            double d = Math.Max(30, (t.Centre - w.Eye).Length);
            // Zoomed in on the target; out a little once it's gone up, to see the blast.
            double half = Math.Atan(Math.Max(t.S.Radius * 3.2, 14) / d) * (t.Dead ? 3.5 : 1);
            cam = Camera.Looking(w.Eye, t.Centre, Math.Clamp(half, 0.004, 0.3));
        }
        else cam = Camera.Of(w.Eye, h.Heading, h.Pitch * 0.55 + 0.06, 0, 0.16);
        _tads.Draw(w, cam, _clock, Look.Thermal);
        Show(dc, _tads, ref _tadsBmp, r, c =>
        {
            uint g = c & 255;
            return 0xFF000000u | (uint)(g * 0.55) << 16 | g << 8 | (uint)(g * 0.62);
        });
        var line = Pen(0xFF9AFFA8, 1.2);
        dc.DrawLine(line, new Point(r.Center.X - 30, r.Center.Y), new Point(r.Center.X - 10, r.Center.Y));
        dc.DrawLine(line, new Point(r.Center.X + 10, r.Center.Y), new Point(r.Center.X + 30, r.Center.Y));
        dc.DrawLine(line, new Point(r.Center.X, r.Center.Y - 30), new Point(r.Center.X, r.Center.Y - 10));
        dc.DrawLine(line, new Point(r.Center.X, r.Center.Y + 10), new Point(r.Center.X, r.Center.Y + 30));
        Text(dc, "TADS", new Point(r.X + 8, r.Y + 12), 18, 0xFF9AFFA8, shadow: false);
        if (t is not null)
        {
            string side = t.Enemy ? "ENEMY" : "FRIEND";
            Text(dc, t.S.Name + (t.Dead ? " - DESTROYED" : ""), new Point(r.X + 8, r.Bottom - 30), 18, t.Dead ? Amber : 0xFF9AFFA8, shadow: false);
            Text(dc, $"{side}  {(t.Centre - h.Pos).Length / 1000:0.00} KM", new Point(r.X + 8, r.Bottom - 12), 18, t.Enemy ? 0xFF9AFFA8 : Yellow, shadow: false);
            if (t.Goal > 0) Text(dc, t.Goal == 1 ? "PRIMARY" : "SECONDARY", new Point(r.Right - 8, r.Y + 12), 18, Yellow, right: true, shadow: false);
            if (h.Unseen > 0 && Blink()) Text(dc, "NO LINE OF SIGHT", new Point(r.Center.X, r.Y + 34), 18, Amber, center: true, shadow: false);
        }
        else Text(dc, "T: LOCK A TARGET", new Point(r.X + 8, r.Bottom - 12), 18, 0xFF9AFFA8, shadow: false);
    }

    /// <summary>The threat display: heading up, out to eight kilometres, with radars, missiles and the waypoint.</summary>
    private void DrawThreats(DrawingContext dc, World w, Point c, double radius)
    {
        var h = w.Player;
        dc.DrawEllipse(Brush(0xFF101210), Pen(0xFF4A4E40, 3), c, radius + 8, radius + 8);
        if (!h.Has(Systems.Warning))
        {
            Text(dc, "RWR FAIL", c, 28, Red, center: true);
            return;
        }
        const double range = 8000;
        var ring = Pen(0xFF2E5A36, 1);
        dc.DrawEllipse(null, ring, c, radius / 2, radius / 2);
        dc.DrawEllipse(null, ring, c, radius, radius);
        dc.DrawLine(ring, new Point(c.X, c.Y - radius), new Point(c.X, c.Y + radius));
        dc.DrawLine(ring, new Point(c.X - radius, c.Y), new Point(c.X + radius, c.Y));
        Point? At(V3 p, bool clamp = false)
        {
            var d = p - h.Pos;
            double b = Angle.Wrap(Math.Atan2(d.X, d.Y) - h.Heading);
            double dist = d.LengthXY / range;
            if (dist > 1) { if (!clamp) return null; dist = 1; }
            return new Point(c.X + Math.Sin(b) * dist * radius, c.Y - Math.Cos(b) * dist * radius);
        }
        if (At(Mission.BaseAt, true) is { } home) Text(dc, "B", home, 18, 0xFF6AA0FF, center: true, shadow: false);
        if (At(w.WaypointAt(), true) is { } wp)
            Poly(dc, 0, Yellow, 2, new Point(wp.X, wp.Y - 7), new Point(wp.X + 7, wp.Y), new Point(wp.X, wp.Y + 7), new Point(wp.X - 7, wp.Y));
        foreach (var u in w.Units)
        {
            if (u.Dead || !u.Enemy || !(u.Sees || u.S.Air && u.Alert > 0 || h.Target == u)) continue;
            if (At(u.Pos) is not { } p) continue;
            uint col = u.S.Radar && u.Lock > 0.3 ? (Blink(6) ? Red : Amber) : u.S.Arm is Arm.None ? Dim : Amber;
            string sym = u.Kind switch { Kind.SamLauncher => "S", Kind.FlakTrack => "A", Kind.Hind => "H", Kind.Radar => "R", Kind.Infantry => "I", Kind.Tank => "T", _ => "+" };
            Text(dc, sym, p, 18, col, center: true, shadow: false);
        }
        foreach (var s in w.Shots)
        {
            if (!s.Threat || At(s.Pos) is not { } p) continue;
            dc.DrawEllipse(Brush(s.Decoy is null && !s.Lost ? Red : Dim), null, p, 3, 3);
        }
        // Our gunship in the middle.
        Poly(dc, Hud, null, 0, new Point(c.X, c.Y - 7), new Point(c.X + 5, c.Y + 6), new Point(c.X - 5, c.Y + 6));
        Text(dc, "8 KM", new Point(c.X + radius - 14, c.Y + radius - 4), 14, 0xFF4E8A58, center: true, shadow: false);
        if (w.MissileInbound) Text(dc, "MISSILE", new Point(c.X, c.Y + radius + 2), 18, Blink(5) ? Red : Amber, center: true, shadow: false);
        else if (w.RadarTracked) Text(dc, "RADAR LOCK", new Point(c.X, c.Y + radius + 2), 18, Amber, center: true, shadow: false);
    }

    private void DrawStores(DrawingContext dc, World w, Rect r)
    {
        var h = w.Player;
        Bezel(dc, r, "");
        (Weapon W, string Name)[] rows = [(Weapon.Gun, "1 GUN 30MM"), (Weapon.Rockets, "2 ROCKETS"), (Weapon.Hellfire, "3 HELLFIRE"), (Weapon.Stinger, "4 STINGER")];
        for (int i = 0; i < rows.Length; i++)
        {
            double y = r.Y + 18 + i * 30;
            bool sel = h.Selected == rows[i].W;
            int n = h.Count(rows[i].W);
            if (sel) dc.FillRectangle(Brush(0xFF2E5A36), new Rect(r.X + 2, y - 13, r.Width - 4, 26));
            uint col = n == 0 ? 0xFF505850 : sel ? 0xFFB8FFC4 : Green;
            Text(dc, rows[i].Name, new Point(r.X + 10, y), 22, col, shadow: false);
            Text(dc, n.ToString(), new Point(r.Right - 10, y), 22, col, right: true, shadow: false);
        }
        double cy = r.Y + 140;
        Text(dc, $"FLARES {h.Flares}", new Point(r.X + 10, cy), 20, h.Flares > 0 ? Green : Red, shadow: false);
        Text(dc, $"CHAFF {h.Chaff}", new Point(r.Right - 10, cy), 20, h.Chaff > 0 ? Green : Red, right: true, shadow: false);
        // Systems lights.
        (Systems S, string Name)[] lights = [(Systems.Engine, "ENG"), (Systems.Tads, "TADS"), (Systems.Gun, "GUN"), (Systems.Fuel, "FUEL"), (Systems.Warning, "RWR")];
        for (int i = 0; i < lights.Length; i++)
        {
            double x = r.X + 6 + i * 41;
            bool ok = h.Has(lights[i].S);
            dc.FillRectangle(Brush(ok ? 0xFF1E4A26 : Blink() ? 0xFF8A1A10 : 0xFF4A1410), new Rect(x, r.Y + 166, 37, 22), 3);
            Text(dc, lights[i].Name, new Point(x + 18.5, r.Y + 177), 16, ok ? Green : 0xFFFFC0B0, center: true, shadow: false);
        }
        Text(dc, Mission.Grid(h.Pos.X, h.Pos.Y), new Point(r.X + 10, r.Y + 208), 20, Khaki, shadow: false);
        Text(dc, w.Night ? "NIGHT" : "DAY", new Point(r.Right - 10, r.Y + 208), 20, Khaki, right: true, shadow: false);
    }

    private void DrawGauges(DrawingContext dc, World w, Rect r)
    {
        var h = w.Player;
        Bezel(dc, r, "");
        Bar(dc, r.X + 10, r.Y + 14, "TORQUE", h.Collective, h.Collective > 0.92 ? Amber : Green);
        Bar(dc, r.X + 10, r.Y + 66, "FUEL", h.Fuel / h.FuelMax, h.Fuel / h.FuelMax < 0.2 ? (Blink() ? Red : Amber) : Green,
            $"{h.Fuel / h.FuelMax * 100:0}%");
        Bar(dc, r.X + 10, r.Y + 118, "ARMOUR", Math.Max(0, h.Hp) / Heli.MaxHp, h.Hp < 35 ? Red : h.Hp < 65 ? Amber : Green, $"{Math.Max(0, h.Hp):0}");
        Text(dc, AVAAirWolf.Engine.Career.Ranks[Engine.Career.RankIndex].Short + "  " + Engine.Career.Points, new Point(r.X + 10, r.Y + 176), 20, Khaki, shadow: false);
        Text(dc, $"KILLS {w.Kills.Count(k => k.Side == Side.Enemy)}", new Point(r.X + 10, r.Y + 202), 20, Khaki, shadow: false);
        string goals = (w.PrimaryDone ? "P" : "-") + (w.SecondaryDone ? "S" : "-");
        Text(dc, goals, new Point(r.Right - 10, r.Y + 202), 22, w.PrimaryDone ? Yellow : Dim, right: true, shadow: false);
    }

    private static void Bar(DrawingContext dc, double x, double y, string label, double v, uint col, string? value = null)
    {
        Text(dc, label, new Point(x, y), 18, 0xFF9AA088, shadow: false);
        if (value is not null) Text(dc, value, new Point(x + 184, y), 18, col, right: true, shadow: false);
        dc.FillRectangle(Brush(0xFF2A2C26), new Rect(x, y + 14, 184, 16));
        dc.FillRectangle(Brush(col), new Rect(x + 1, y + 15, 182 * Math.Clamp(v, 0, 1), 14));
        for (int k = 1; k < 4; k++) dc.FillRectangle(Brush(0xFF22241E), new Rect(x + 46 * k, y + 14, 1, 16));
    }

    // ───────────────────────────── the map ─────────────────────────────

    private WriteableBitmap? _mapBmp;
    private Mission? _mapOf;

    private WriteableBitmap MapImage(Mission m)
    {
        if (_mapBmp is not null && _mapOf == m) return _mapBmp;
        _mapOf = m;
        _mapBmp ??= new WriteableBitmap(new PixelSize(Terrain.N, Terrain.N), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using var fb = _mapBmp.Lock();
        unsafe
        {
            for (int j = 0; j < Terrain.N; j++)
            {
                var row = new Span<uint>((void*)(fb.Address + (Terrain.N - 1 - j) * fb.RowBytes), Terrain.N);
                for (int i = 0; i < Terrain.N; i++)
                {
                    uint c = Terrain.Mix(m.Land.Colour[2 * (j * Terrain.N + i)], m.Land.Colour[2 * (j * Terrain.N + i) + 1], 0.5);
                    // Contour shading by height.
                    double ht = m.Land.Corner(i, j);
                    if ((int)(ht / 60) != (int)(m.Land.Corner(i + 1, j) / 60)) c = Terrain.Scale(c, 0.8);
                    row[i] = c;
                }
            }
        }
        return _mapBmp;
    }

    /// <summary>The map of the theatre: the front, the base, the targets; with the gunship when flying.</summary>
    private void DrawMap(DrawingContext dc, World? w, Rect r, bool live, Mission? mission = null)
    {
        var m = w?.Mission ?? mission!;
        dc.FillRectangle(Brush(0xFF101210), r.Inflate(6), 4);
        using (dc.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.LowQuality }))
            dc.DrawImage(MapImage(m), new Rect(0, 0, Terrain.N, Terrain.N), r);
        double s = r.Width / Terrain.Size;
        Point At(V3 p) => new(r.X + Math.Clamp(p.X, 0, Terrain.Size) * s, r.Bottom - Math.Clamp(p.Y, 0, Terrain.Size) * s);
        // Grid lines every two kilometres.
        var grid = Pen(0x40000000, 1);
        for (double g = 2000; g < Terrain.Size; g += 2000)
        {
            dc.DrawLine(grid, At(new V3(g, 0, 0)), At(new V3(g, Terrain.Size, 0)));
            dc.DrawLine(grid, At(new V3(0, g, 0)), At(new V3(Terrain.Size, g, 0)));
        }
        // The front line.
        var front = Pen(0xFFE04030, 2.5);
        Point? last = null;
        for (double x = 0; x <= Terrain.Size; x += 250)
        {
            var p = At(new V3(x, m.Front(x), 0));
            if (last is { } l && ((int)(x / 250) % 2 == 0)) dc.DrawLine(front, l, p);
            last = p;
        }
        Text(dc, "ENEMY", new Point(r.X + 40, r.Y + 18), 18, 0xFFFFB0A0);
        Text(dc, "FRIENDLY", new Point(r.X + 40, r.Bottom - (live ? 42 : 16)), 18, 0xFFB0D0FF);
        var b = At(Mission.BaseAt);
        dc.DrawRectangle(Brush(0xFF3A70E0), Pen(White, 1.5), new Rect(b.X - 7, b.Y - 7, 14, 14));
        Text(dc, "BASE", new Point(b.X + 12, b.Y), 18, White, shadow: true);
        void SiteMark(Site site, int which, bool done)
        {
            var at = w is not null ? w.WaypointAt(which) : site.At;
            var p = At(at);
            uint c = done ? Dim : which == 0 ? Red : Amber;
            dc.DrawEllipse(null, Pen(c, 2.5), p, 13, 13);
            dc.DrawLine(Pen(c, 2), new Point(p.X - 18, p.Y), new Point(p.X + 18, p.Y));
            dc.DrawLine(Pen(c, 2), new Point(p.X, p.Y - 18), new Point(p.X, p.Y + 18));
            Text(dc, (which == 0 ? "P " : "S ") + site.Grid, new Point(p.X + 18, p.Y - 14), 18, c);
        }
        SiteMark(m.Primary, 0, w?.PrimaryDone ?? false);
        SiteMark(m.Secondary, 1, w?.SecondaryDone ?? false);
        if (live && w is not null)
        {
            var h = w.Player;
            var p = At(h.Pos);
            var f = new Point(Math.Sin(h.Heading), -Math.Cos(h.Heading));
            var rt = new Point(-f.Y, f.X);
            Poly(dc, Yellow, 0xFF000000, 1.5, new Point(p.X + f.X * 12, p.Y + f.Y * 12),
                new Point(p.X - f.X * 7 + rt.X * 7, p.Y - f.Y * 7 + rt.Y * 7), new Point(p.X - f.X * 7 - rt.X * 7, p.Y - f.Y * 7 - rt.Y * 7));
            dc.DrawLine(Pen(0x80FFD84A, 1.5), p, At(w.WaypointAt()));
            Text(dc, "TAB: CLOSE THE MAP   N: NEXT WAYPOINT", new Point(r.Center.X, r.Bottom - 16), 18, White, center: true);
        }
    }
}
