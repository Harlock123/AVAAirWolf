using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using AVAAirWolf.Engine;
using AVAAirWolf.Render;

namespace AVAAirWolf.Views;

public sealed partial class GameCanvas
{
    private static readonly Dictionary<uint, IBrush> BrushCache = [];
    private static readonly Dictionary<(uint, double), Pen> PenCache = [];
    private static readonly Typeface Retro = new(new FontFamily("avares://AVAAirWolf/Assets/Fonts#VT323"));

    public static IBrush Brush(uint argb)
    {
        if (!BrushCache.TryGetValue(argb, out var b))
            BrushCache[argb] = b = new SolidColorBrush(Color.FromUInt32(argb)).ToImmutable();
        return b;
    }

    private static Pen Pen(uint argb, double width = 1)
    {
        if (!PenCache.TryGetValue((argb, width), out var p))
            PenCache[(argb, width)] = p = new Pen(Brush(argb), width, lineCap: PenLineCap.Round);
        return p;
    }

    private const uint White = 0xFFF2F2EA, Yellow = 0xFFFFD84A, Red = 0xFFFF4A3A, Dim = 0xFF8A9488, Hud = 0xFF7CFF96,
        Amber = 0xFFFFA830, Green = 0xFF5ADC6A, Khaki = 0xFFC8C090;

    private static void Text(DrawingContext dc, string text, Point at, double size, uint colour, bool center = false, bool right = false, bool shadow = true)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Retro, size, Brush(colour));
        double x = center ? at.X - ft.Width / 2 : right ? at.X - ft.Width : at.X;
        if (shadow) dc.DrawText(new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Retro, size, Brush(0xC0000000)), new Point(x + 2, at.Y - ft.Height / 2 + 2));
        dc.DrawText(ft, new Point(x, at.Y - ft.Height / 2));
    }

    private static double Measure(string text, double size) =>
        new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Retro, size, Brush(White)).Width;

    private static void Poly(DrawingContext dc, uint fill, uint? edge, double width, params Point[] pts)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(pts[0], true);
            foreach (var p in pts.Skip(1)) c.LineTo(p);
            c.EndFigure(true);
        }
        dc.DrawGeometry(fill == 0 ? null : Brush(fill), edge is { } e ? Pen(e, width) : null, g);
    }

    private static uint Alpha(uint colour, double a) => (uint)(Math.Clamp(a, 0, 1) * 255) << 24 | (colour & 0x00FFFFFF);

    private bool Blink(double rate = 3) => (int)(_clock * rate) % 2 == 0;

    // ───────────────────────────── the frame ─────────────────────────────

    public const double ViewW = 1024, ViewH = 512;
    private readonly Renderer _view = new(512, 256);
    private readonly Renderer _tads = new(200, 160);
    private WriteableBitmap? _viewBmp, _tadsBmp;

    /// <summary>Outside the gunship, looking at it from behind (V switches).</summary>
    public bool Chase { get; set; }
    /// <summary>The map over the view (Tab).</summary>
    public bool ShowMap { get; set; }

    private void DrawScreen(DrawingContext dc)
    {
        var g = Engine;
        dc.FillRectangle(Brush(0xFF000000), new Rect(0, 0, ScreenWidth, ScreenHeight));
        switch (g.State)
        {
            case GameState.Title: DrawTitle(dc); break;
            case GameState.Duty: DrawDuty(dc); break;
            case GameState.Briefing: DrawBriefing(dc); break;
            case GameState.Arming: DrawArming(dc); break;
            case GameState.Debrief: DrawDebrief(dc); break;
            case GameState.HighScores: DrawHighScores(dc); break;
            case GameState.EnterInitials: DrawInitials(dc); break;
            case GameState.GameOver: DrawGameOver(dc); break;
            default:
                if (g.World is { } w)
                {
                    DrawFlight(dc, w);
                    if (g.State == GameState.Attract)
                        Text(dc, "DEMONSTRATION - PRESS ENTER TO PLAY", new Point(512, 92), 24, Yellow, center: true);
                }
                break;
        }
        if (g.State == GameState.Paused)
        {
            dc.FillRectangle(Brush(0x90000000), new Rect(0, 0, ScreenWidth, ScreenHeight));
            Text(dc, "PAUSED", new Point(512, 300), 80, Yellow, center: true);
            Text(dc, "ANY KEY TO CARRY ON - ESC TO QUIT", new Point(512, 360), 26, White, center: true);
        }
    }

    private void DrawFlight(DrawingContext dc, World w)
    {
        bool chase = Chase || w.Player.Crashed;
        var cam = ViewCamera(w, chase);
        _view.Draw(w, cam, _clock, w.Night ? Look.Night : Look.Normal, showPlayer: chase);
        Show(dc, _view, ref _viewBmp, new Rect(0, 0, ViewW, ViewH), null);
        if (!chase) DrawCanopy(dc);
        if (ShowMap) DrawMap(dc, w, new Rect(512 - 250, 6, 500, 500), live: true);
        else DrawHud(dc, w);
        DrawPanel(dc, w);
        if (w.News is { } news)
        {
            double wd = Measure(news, 30) + 36;
            dc.FillRectangle(Brush(0xA0000000), new Rect(512 - wd / 2, 392, wd, 42), 6);
            Text(dc, news, new Point(512, 413), 30, w.Over && w.Outcome != Outcome.Home ? Red : Yellow, center: true);
        }
    }

    private static Camera ViewCamera(World w, bool chase)
    {
        var h = w.Player;
        if (!chase)
            return Camera.Of(h.Pos + Angle.Ahead(h.Heading) * 2.4 + new V3(0, 0, 0.9), h.Heading, h.Pitch * 0.55, h.Roll, 0.62);
        var back = h.Pos - Angle.Ahead(h.Heading) * 30 + new V3(0, 0, 9);
        double ground = w.Land.Height(back) + 3;
        if (back.Z < ground) back = back.WithZ(ground);
        return Camera.Looking(back, h.Pos + Angle.Ahead(h.Heading) * 12 + new V3(0, 0, 1), 0.62);
    }

    /// <summary>Copies a renderer's picture into its bitmap and draws it, scaled with hard pixels.</summary>
    private static void Show(DrawingContext dc, Renderer r, ref WriteableBitmap? bmp, Rect to, Func<uint, uint>? tint)
    {
        bmp ??= new WriteableBitmap(new PixelSize(r.W, r.H), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using (var fb = bmp.Lock())
        {
            unsafe
            {
                for (int y = 0; y < r.H; y++)
                {
                    var row = new Span<uint>((void*)(fb.Address + y * fb.RowBytes), r.W);
                    var src = r.Pixels.AsSpan(y * r.W, r.W);
                    if (tint is null) src.CopyTo(row);
                    else for (int x = 0; x < r.W; x++) row[x] = tint(src[x]);
                }
            }
        }
        using (dc.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None }))
            dc.DrawImage(bmp, new Rect(0, 0, r.W, r.H), to);
    }

    private static void DrawCanopy(DrawingContext dc)
    {
        const uint frame = 0xFF1A1C18, edge = 0xFF34382E;
        Poly(dc, frame, edge, 2, new Point(0, 0), new Point(70, 0), new Point(22, ViewH), new Point(0, ViewH));
        Poly(dc, frame, edge, 2, new Point(ViewW, 0), new Point(ViewW - 70, 0), new Point(ViewW - 22, ViewH), new Point(ViewW, ViewH));
        Poly(dc, frame, edge, 2, new Point(70, 0), new Point(ViewW - 70, 0), new Point(ViewW - 80, 14), new Point(80, 14));
        dc.DrawLine(Pen(0x30FFFFFF, 1), new Point(200, 14), new Point(150, ViewH));
    }

    // ───────────────────────────── the head-up display ─────────────────────────────

    private void DrawHud(DrawingContext dc, World w)
    {
        var h = w.Player;
        double sx = ViewW / _view.W;
        Point? P(V3 p) => _view.Project(p) is { } q ? new Point(q.X * sx, q.Y * sx) : null;
        var pen = Pen(Hud, 2);
        var thin = Pen(Hud, 1.4);

        // The heading tape.
        double hdg = h.Heading / Angle.Deg;
        dc.DrawLine(thin, new Point(312, 46), new Point(712, 46));
        for (int d = -25; d <= 25; d++)
        {
            double a = Math.Floor(hdg) + d;
            if ((int)a % 5 != 0) continue;
            double x = 512 + (a - hdg) * 8;
            if (x < 312 || x > 712) continue;
            int deg = ((int)a % 360 + 360) % 360;
            bool major = deg % 10 == 0;
            dc.DrawLine(thin, new Point(x, 46), new Point(x, major ? 36 : 41));
            if (deg % 30 == 0)
            {
                string label = deg switch { 0 => "N", 90 => "E", 180 => "S", 270 => "W", _ => (deg / 10).ToString("00") };
                Text(dc, label, new Point(x, 24), 20, Hud, center: true, shadow: false);
            }
        }
        Poly(dc, Hud, null, 0, new Point(512, 48), new Point(506, 58), new Point(518, 58));
        Text(dc, Angle.Compass(h.Heading).ToString("000"), new Point(512, 70), 22, Hud, center: true, shadow: false);
        // Where the waypoint lies.
        var wp = w.WaypointAt();
        double wpBearing = Angle.Bearing(h.Pos, wp) / Angle.Deg;
        double off = Angle.Wrap((wpBearing - hdg) * Angle.Deg) / Angle.Deg;
        double wx = 512 + Math.Clamp(off, -25, 25) * 8;
        Poly(dc, 0, Yellow, 2, new Point(wx - 7, 30), new Point(wx + 7, 30), new Point(wx, 40));

        // Speed and height.
        double kts = h.Speed * 1.944;
        double feet = w.Agl * 3.281;
        HudBox(dc, new Point(150, 256), $"{kts:0}", "KTS");
        HudBox(dc, new Point(874, 256), $"{feet:0}", "FT AGL");
        double vs = h.Vel.Z * 196.85;
        Text(dc, (vs >= 0 ? "+" : "") + $"{vs / 100:0}" + "00", new Point(874, 296), 18, Hud, center: true, shadow: false);
        // Torque under the speed.
        Text(dc, $"TQ {h.Collective * 100:0}%", new Point(150, 296), 18, h.Collective > 0.92 ? Amber : Hud, center: true, shadow: false);

        // The boresight, and the horizon line.
        var cam = _view.Camera;
        if (P(cam.Eye + Angle.Ahead(h.Heading) * 1000) is { } ahead)
        {
            var side = Angle.Right(h.Heading) * 1000;
            if (P(cam.Eye + Angle.Ahead(h.Heading) * 1000 + side * 0.18) is { } r && P(cam.Eye + Angle.Ahead(h.Heading) * 1000 - side * 0.18) is { } l)
            {
                dc.DrawLine(thin, l, new Point(l.X + (ahead.X - l.X) * 0.7, l.Y + (ahead.Y - l.Y) * 0.7));
                dc.DrawLine(thin, r, new Point(r.X + (ahead.X - r.X) * 0.7, r.Y + (ahead.Y - r.Y) * 0.7));
            }
        }
        if (P(cam.Eye + h.Nose * 1000) is { } bore)
        {
            dc.DrawLine(pen, new Point(bore.X - 16, bore.Y), new Point(bore.X - 6, bore.Y));
            dc.DrawLine(pen, new Point(bore.X + 6, bore.Y), new Point(bore.X + 16, bore.Y));
            dc.DrawLine(pen, new Point(bore.X, bore.Y + 6), new Point(bore.X, bore.Y + 14));
        }
        // The sight for the weapon in hand.
        if (h.Selected == Weapon.Gun && P(h.Pos + w.GunAim() * 800) is { } gun)
            dc.DrawEllipse(null, pen, gun, 12, 12);
        if (h.Selected == Weapon.Rockets && w.RocketImpact() is { } hit && P(hit) is { } rk)
        {
            dc.DrawRectangle(null, pen, new Rect(rk.X - 10, rk.Y - 10, 20, 20));
            dc.DrawLine(thin, new Point(rk.X, rk.Y - 4), new Point(rk.X, rk.Y + 4));
        }

        // The target box.
        if (h.Target is { } t)
        {
            double range = (t.Centre - h.Pos).Length;
            uint col = t.Enemy ? Hud : Yellow;
            if (P(t.Centre) is { } tp && tp.X > 0 && tp.X < ViewW && tp.Y > 0 && tp.Y < ViewH)
            {
                double s = Math.Clamp(t.S.Radius * 2 * _view.Focal * sx / Math.Max(1, _view.Project(t.Centre)!.Value.Depth), 14, 80);
                var box = new Rect(tp.X - s, tp.Y - s, s * 2, s * 2);
                var cp = Pen(col, 2);
                double k = s * 0.5;
                foreach (var (cx, cy, dx, dy) in new[] { (box.Left, box.Top, 1, 1), (box.Right, box.Top, -1, 1), (box.Left, box.Bottom, 1, -1), (box.Right, box.Bottom, -1, -1) })
                {
                    dc.DrawLine(cp, new Point(cx, cy), new Point(cx + dx * k, cy));
                    dc.DrawLine(cp, new Point(cx, cy), new Point(cx, cy + dy * k));
                }
                Text(dc, $"{range / 1000:0.0}", new Point(box.Right + 6, box.Top + 8), 18, col, shadow: false);
            }
            else
            {
                // Off screen: an arrow at the edge toward it.
                double b = Angle.Wrap(Angle.Bearing(h.Pos, t.Pos) - h.Heading);
                double ex = b > 0 ? 960 : 64;
                Poly(dc, col, null, 0, new Point(ex + (b > 0 ? 14 : -14), 256), new Point(ex, 244), new Point(ex, 268));
            }
        }

        // The weapon and the waypoint.
        string wname = h.Selected switch { Weapon.Gun => "GUN", Weapon.Rockets => "RKT", Weapon.Hellfire => "HELLFIRE", _ => "STINGER" };
        Text(dc, $"{wname} {h.Count(h.Selected)}", new Point(110, 470), 24, Hud, shadow: false);
        Text(dc, $"{w.WaypointName} {(wp - h.Pos).LengthXY / 1000:0.0} KM", new Point(914, 470), 24, Hud, right: true, shadow: false);

        if (w.MissileInbound) Text(dc, "MISSILE", new Point(512, 128), 46, Blink(5) ? Red : White, center: true);
        else if (w.RadarTracked) Text(dc, "RADAR", new Point(512, 128), 30, Amber, center: true);
        if (h.Stricken && !h.Crashed && Blink(4)) Text(dc, "AUTOROTATE", new Point(512, 176), 34, Red, center: true);
        if (!h.Crashed && w.Agl < 30 && h.Vel.Z < -6 && Blink(4)) Text(dc, "PULL UP", new Point(512, 176), 34, Red, center: true);
    }

    private static void HudBox(DrawingContext dc, Point at, string value, string label)
    {
        dc.DrawRectangle(null, Pen(Hud, 1.6), new Rect(at.X - 44, at.Y - 16, 88, 32));
        Text(dc, value, at, 28, Hud, center: true, shadow: false);
        Text(dc, label, new Point(at.X, at.Y - 28), 16, Hud, center: true, shadow: false);
    }
}

internal static class DrawingExtensions
{
    public static void FillRectangle(this DrawingContext dc, IBrush brush, Rect rect, double radius) => dc.FillRectangle(brush, rect, (float)radius);
}
