using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using AVAAirWolf.Engine;
using AVAAirWolf.Render;

namespace AVAAirWolf.Views;

public sealed partial class GameCanvas
{
    private readonly Renderer _backdrop = new(512, 384);
    private WriteableBitmap? _backdropBmp;
    private World? _scene;

    /// <summary>A gunship hovering over a valley on the northern front, behind the title and the menus.</summary>
    private void DrawBackdrop(DrawingContext dc, double dim)
    {
        if (_scene is null)
        {
            var t = Theatre.All[3];
            var m = Mission.Make(t, 1, 5);
            _scene = new World(m, GameEngine.DefaultLoadout(t), 5);
            var at = new V3(5200, 9300, 0);
            _scene.Player.Pos = at.WithZ(m.Land.Height(at) + 70);
            _scene.Player.Landed = false;
            _scene.Player.Heading = 2.6;
            _scene.Player.Pitch = 0.08;
            _scene.Player.Roll = -0.12;
        }
        var h = _scene.Player;
        h.Spin = _clock * 28;
        double swing = Math.Sin(_clock * 0.07) * 0.35;
        var eye = h.Pos + Angle.Ahead(h.Heading + 0.9 + swing) * 34 + new V3(0, 0, 2);
        var cam = Camera.Looking(eye, h.Pos + new V3(0, 0, 2), 0.5);
        _backdrop.Draw(_scene, cam, _clock, Look.Normal, showPlayer: true, far: 9000);
        Show(dc, _backdrop, ref _backdropBmp, new Rect(0, 0, ScreenWidth, ScreenHeight), null);
        if (dim > 0) dc.FillRectangle(Brush(Alpha(0xFF000000, dim)), new Rect(0, 0, ScreenWidth, ScreenHeight));
    }

    private void DrawTitle(DrawingContext dc)
    {
        DrawBackdrop(dc, 0.15);
        dc.FillRectangle(Brush(0x90000000), new Rect(0, 40, ScreenWidth, 150));
        Text(dc, "AIR WOLF", new Point(512, 100), 120, Yellow, center: true);
        Text(dc, "ATTACK HELICOPTER", new Point(512, 166), 34, White, center: true);
        dc.FillRectangle(Brush(0xB0000000), new Rect(150, 520, 724, 230), 8);
        string[] lines =
        [
            "ARROWS: CYCLIC   W/S: COLLECTIVE   A/D: PEDALS",
            "SPACE: FIRE   1-4 OR Q: WEAPON   T: LOCK TARGET",
            "F: FLARE   C: CHAFF   TAB: MAP   N: WAYPOINT   V: VIEW",
        ];
        for (int i = 0; i < lines.Length; i++) Text(dc, lines[i], new Point(512, 548 + i * 32), 24, Khaki, center: true);
        if (Blink(1.6)) Text(dc, "PRESS ENTER TO REPORT FOR DUTY", new Point(512, 660), 34, White, center: true);
        Text(dc, $"TOP CAREER {Engine.HighScores.TopScore}", new Point(512, 712), 22, Dim, center: true);
    }

    private void DrawDuty(DrawingContext dc)
    {
        var g = Engine;
        DrawBackdrop(dc, 0.72);
        Text(dc, "DUTY ROSTER", new Point(512, 52), 56, Yellow, center: true);
        Text(dc, "CHOOSE WHERE TO FLY: UP AND DOWN, THEN ENTER", new Point(512, 96), 22, Dim, center: true);
        for (int i = 0; i < Theatre.All.Length; i++)
        {
            var t = Theatre.All[i];
            bool sel = i == g.Choice;
            double y = 140 + i * 104;
            dc.FillRectangle(Brush(sel ? 0xC02E4A30 : 0x90101010), new Rect(60, y, 560, 94), 6);
            if (sel) dc.DrawRectangle(null, Pen(Yellow, 2), new Rect(60, y, 560, 94), 6, 6);
            Text(dc, t.Name, new Point(80, y + 22), 34, sel ? Yellow : White);
            Text(dc, $"{t.Region}   POINTS x{t.Points:0.##}", new Point(600, y + 22), 22, Khaki, right: true);
            for (int k = 0; k < 2; k++) Text(dc, t.Notes[k].ToUpperInvariant(), new Point(80, y + 52 + k * 22), 20, sel ? White : Dim);
        }
        var c = g.Career;
        dc.FillRectangle(Brush(0xC0101010), new Rect(650, 140, 320, 406), 6);
        Text(dc, "PILOT RECORD", new Point(810, 166), 30, Yellow, center: true);
        Text(dc, c.Rank, new Point(810, 210), 24, White, center: true);
        string[] rec = [$"POINTS      {c.Points}", $"MISSIONS    {c.Missions}", $"KILLS       {c.Kills}", $"MEDALS      {c.Medals.Count}"];
        for (int i = 0; i < rec.Length; i++) Text(dc, rec[i], new Point(676, 254 + i * 30), 24, Khaki);
        var medals = c.Medals.GroupBy(m => m).Select(gr => gr.Count() > 1 ? $"{gr.Key} x{gr.Count()}" : gr.Key).ToList();
        for (int i = 0; i < Math.Min(6, medals.Count); i++) Text(dc, medals[i], new Point(676, 386 + i * 24), 18, White);
        Text(dc, c.Missions > 0 ? "ESC: RETIRE" : "ESC: BACK TO THE TITLE", new Point(512, 740), 22, Dim, center: true);
        Text(dc, Theatre.All[g.Choice].Notes[2].ToUpperInvariant(), new Point(512, 584), 22, White, center: true);
    }

    private void DrawBriefing(DrawingContext dc)
    {
        var g = Engine;
        var m = g.Mission!;
        dc.FillRectangle(Brush(0xFF16180F), new Rect(0, 0, ScreenWidth, ScreenHeight));
        Text(dc, $"MISSION {m.Number}: {m.Theatre.Name}", new Point(512, 34), 40, Yellow, center: true);
        DrawMap(dc, null, new Rect(24, 72, 470, 470), live: false, mission: m);
        double x = 520, y = 92;
        Text(dc, "ORDERS", new Point(x, y), 30, Yellow);
        y += 36;
        foreach (var line in m.Orders())
        {
            foreach (var part in Wrap(line, 40))
            {
                Text(dc, part, new Point(x, y), 22, White);
                y += 26;
            }
            y += 6;
        }
        y += 12;
        Text(dc, "INTELLIGENCE", new Point(x, y), 30, Yellow);
        y += 36;
        foreach (var line in m.Theatre.Notes)
        {
            foreach (var part in Wrap(line.ToUpperInvariant(), 40))
            {
                Text(dc, part, new Point(x, y), 22, Khaki);
                y += 26;
            }
        }
        if (!m.Theatre.Live) { Text(dc, "TRAINING: THE TARGETS DON'T FIRE BACK.", new Point(x, y + 10), 22, Green); }
        Text(dc, "THE RED LINE IS THE FRONT. YOUR BASE IS IN THE SOUTH.", new Point(259, 566), 20, Dim, center: true);
        Text(dc, "ENTER: ARM THE GUNSHIP     ESC: BACK", new Point(512, 740), 26, White, center: true);
    }

    private static IEnumerable<string> Wrap(string text, int width)
    {
        var words = text.Split(' ');
        var line = "";
        foreach (var word in words)
        {
            if (line.Length + word.Length + 1 > width && line.Length > 0)
            {
                yield return line;
                line = "";
            }
            line = line.Length == 0 ? word : line + " " + word;
        }
        if (line.Length > 0) yield return line;
    }

    private static string StoreName(Store s) => s switch
    {
        Store.Hellfire => "HELLFIRE x4",
        Store.Rockets => "ROCKETS x19",
        Store.Stinger => "STINGER x2",
        _ => "FUEL TANK",
    };

    private void DrawArming(DrawingContext dc)
    {
        var g = Engine;
        dc.FillRectangle(Brush(0xFF16180F), new Rect(0, 0, ScreenWidth, ScreenHeight));
        Text(dc, "ARMING THE GUNSHIP", new Point(512, 40), 48, Yellow, center: true);
        // The gunship from above.
        const uint body = 0xFF4A5238, edge = 0xFF8A9A70;
        Poly(dc, body, edge, 2, new Point(262, 120), new Point(282, 160), new Point(286, 400), new Point(270, 560), new Point(254, 560), new Point(238, 400), new Point(242, 160));
        Poly(dc, 0xFF2A3A48, edge, 1.5, new Point(262, 140), new Point(274, 170), new Point(274, 260), new Point(250, 260), new Point(250, 170));
        dc.FillRectangle(Brush(body), new Rect(140, 300, 244, 26));
        dc.DrawRectangle(null, Pen(edge, 2), new Rect(140, 300, 244, 26));
        Poly(dc, body, edge, 2, new Point(220, 540), new Point(304, 540), new Point(304, 556), new Point(220, 556));
        dc.DrawEllipse(null, Pen(0x60C0C0B0, 2), new Point(262, 312), 150, 150);
        double[] px = [156, 212, 312, 368];
        for (int i = 0; i < 4; i++)
        {
            bool sel = i == g.Pylon;
            var r = new Rect(px[i] - 18, 330, 36, 80);
            dc.FillRectangle(Brush(sel ? 0xFF6A5A20 : 0xFF303428), r, 4);
            dc.DrawRectangle(null, Pen(sel ? Yellow : edge, sel ? 3 : 1.5), r, 4, 4);
            string tag = g.Loadout[i] switch { Store.Hellfire => "H", Store.Rockets => "R", Store.Stinger => "S", _ => "F" };
            Text(dc, tag, new Point(px[i], 370), 34, sel ? Yellow : White, center: true);
            Text(dc, (i + 1).ToString(), new Point(px[i], 428), 20, Dim, center: true);
        }
        // The list.
        Text(dc, "PYLONS", new Point(560, 120), 30, Yellow);
        for (int i = 0; i < 4; i++)
        {
            bool sel = i == g.Pylon;
            double y = 168 + i * 44;
            if (sel) dc.FillRectangle(Brush(0xFF2E4A30), new Rect(548, y - 18, 420, 36), 4);
            Text(dc, $"{i + 1}  {(sel ? "< " : "  ")}{StoreName(g.Loadout[i])}{(sel ? " >" : "")}", new Point(560, y), 28, sel ? Yellow : White);
        }
        var probe = new Heli();
        probe.Arm([.. g.Loadout]);
        double y2 = 370;
        string[] totals =
        [
            $"HELLFIRES {probe.Hellfires}   ROCKETS {probe.Rockets}   STINGERS {probe.Stingers}",
            $"GUN {Heli.GunRounds} ROUNDS   FLARES {Heli.Flares0}   CHAFF {Heli.Chaff0}",
            $"WEIGHT {probe.Weight * 100:0}% OF EMPTY   FUEL {probe.FuelMax * 100:0}%",
            $"HOVER TORQUE {probe.Weight * 50:0}%",
        ];
        foreach (var line in totals) { Text(dc, line, new Point(560, y2), 22, Khaki); y2 += 30; }
        string[] help =
        [
            "HELLFIRE: LASER-GUIDED, FOR ARMOUR AND BUILDINGS. KEEP THE TARGET IN VIEW.",
            "ROCKETS: UNGUIDED, AIMED WITH THE NOSE. STINGER: FOR ENEMY GUNSHIPS.",
            "A FUEL TANK STRETCHES THE RANGE. MORE WEIGHT MEANS LESS CLIMB.",
        ];
        for (int i = 0; i < help.Length; i++) Text(dc, help[i], new Point(512, 620 + i * 28), 20, Dim, center: true);
        Text(dc, "UP/DOWN: PYLON   LEFT/RIGHT: CHANGE   ENTER: LAUNCH   ESC: BACK", new Point(512, 740), 24, White, center: true);
    }

    private void DrawDebrief(DrawingContext dc)
    {
        var g = Engine;
        var d = g.Last!;
        dc.FillRectangle(Brush(0xFF16180F), new Rect(0, 0, ScreenWidth, ScreenHeight));
        Text(dc, "DEBRIEFING", new Point(512, 40), 52, Yellow, center: true);
        Text(dc, d.Cause, new Point(512, 88), 26, d.Outcome == Outcome.Home ? Green : d.CareerOver ? Red : Amber, center: true);
        double y = 136;
        Text(dc, "DESTROYED", new Point(80, y), 28, Yellow);
        y += 34;
        var groups = d.Kills.GroupBy(k => (k.Kind, k.Side)).OrderByDescending(gr => gr.Sum(k => k.Points)).ToList();
        if (groups.Count == 0) { Text(dc, "NOTHING", new Point(100, y), 24, Dim); y += 28; }
        foreach (var gr in groups.Take(11))
        {
            string name = Stats.Of(gr.Key.Kind).Name + (gr.Key.Side == Side.Friend ? " (OURS)" : "");
            Text(dc, $"{gr.Count()} x {name}", new Point(100, y), 24, gr.Key.Side == Side.Friend ? Red : White);
            Text(dc, gr.Sum(k => k.Points).ToString(), new Point(470, y), 24, gr.Key.Side == Side.Friend ? Red : Khaki, right: true);
            y += 28;
        }
        double x = 560;
        y = 136;
        string[] rows =
        [
            $"PRIMARY TARGET       {(d.Primary ? "DESTROYED" : "MISSED")}",
            $"SECONDARY TARGET     {(d.Secondary ? "DESTROYED" : "MISSED")}",
            $"KILLS                {d.KillPoints}",
            $"BONUSES              {d.Bonus}",
            $"THEATRE{(d.Mission.Night ? " AND NIGHT" : ""),-10}    x{d.Multiplier:0.##}",
        ];
        foreach (var row in rows) { Text(dc, row, new Point(x, y), 24, White); y += 30; }
        y += 8;
        Text(dc, $"MISSION POINTS       {d.Total}", new Point(x, y), 28, Yellow);
        y += 44;
        Text(dc, "EVALUATION: " + d.Verdict, new Point(x, y), 24, d.Primary ? Green : Amber);
        y += 40;
        if (d.Medal is { } medal) { Text(dc, "AWARDED THE " + medal, new Point(x, y), 24, Yellow); y += 30; }
        if (d.Wounded) { Text(dc, "AWARDED THE PURPLE HEART", new Point(x, y), 24, Yellow); y += 30; }
        if (d.Promotion is { } rank) { Text(dc, "PROMOTED TO " + rank, new Point(x, y), 24, Yellow); y += 30; }
        var c = g.Career;
        dc.FillRectangle(Brush(0xFF22241E), new Rect(60, 560, 904, 120), 6);
        Text(dc, $"{c.Rank}", new Point(512, 590), 30, White, center: true);
        Text(dc, $"CAREER POINTS {c.Points}    MISSIONS {c.Missions}    KILLS {c.Kills}    MEDALS {c.Medals.Count}", new Point(512, 640), 24, Khaki, center: true);
        Text(dc, d.CareerOver ? "ENTER: CONTINUE" : "ENTER: BACK TO THE DUTY ROSTER", new Point(512, 732), 26, White, center: true);
    }

    private void DrawGameOver(DrawingContext dc)
    {
        var c = Engine.Career;
        DrawBackdrop(dc, 0.75);
        Text(dc, "CAREER OVER", new Point(512, 150), 80, Yellow, center: true);
        Text(dc, c.Ending, new Point(512, 230), 40, c.Ending == "RETIRED" ? White : Red, center: true);
        Text(dc, c.Rank, new Point(512, 300), 32, White, center: true);
        Text(dc, $"{c.Points} POINTS IN {c.Missions} MISSION{(c.Missions == 1 ? "" : "S")}", new Point(512, 346), 30, Khaki, center: true);
        var medals = c.Medals.GroupBy(m => m).Select(gr => gr.Count() > 1 ? $"{gr.Key} x{gr.Count()}" : gr.Key).ToList();
        for (int i = 0; i < Math.Min(8, medals.Count); i++) Text(dc, medals[i], new Point(512, 410 + i * 30), 24, Yellow, center: true);
    }

    private void DrawHighScores(DrawingContext dc)
    {
        var g = Engine;
        DrawBackdrop(dc, 0.7);
        Text(dc, "THE SQUADRON'S BEST", new Point(512, 110), 60, Yellow, center: true);
        Text(dc, "RANK NAME   POINTS  MISSIONS", new Point(512, 180), 30, Dim, center: true);
        var entries = g.HighScores.Entries;
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            bool mine = i == g.NewEntryIndex && Blink(4);
            Text(dc, $"{i + 1,2}.  {e.Initials}  {e.Score,8}   {e.Stage,5}", new Point(512, 228 + i * 42), 34, mine ? Red : i == 0 ? Yellow : White, center: true);
        }
        Text(dc, "PRESS ENTER TO PLAY", new Point(512, 690), 30, White, center: true);
    }

    private void DrawInitials(DrawingContext dc)
    {
        var g = Engine;
        DrawBackdrop(dc, 0.75);
        Text(dc, "A PLACE IN THE SQUADRON'S BEST!", new Point(512, 200), 52, Yellow, center: true);
        Text(dc, g.Score.ToString(), new Point(512, 270), 52, White, center: true);
        Text(dc, "ENTER YOUR INITIALS", new Point(512, 350), 34, Dim, center: true);
        if (g.Initials is { } entry)
        {
            string s = entry.Initials;
            for (int i = 0; i < s.Length; i++)
            {
                bool cur = i == entry.Cursor && Blink();
                Text(dc, s[i].ToString(), new Point(452 + i * 60, 440), 80, cur ? Red : Yellow, center: true);
                dc.FillRectangle(Brush(i == entry.Cursor ? Red : Dim), new Rect(430 + i * 60, 480, 44, 4));
            }
        }
        Text(dc, "TYPE, OR UP/DOWN AND SPACE; ENTER WHEN DONE", new Point(512, 560), 26, White, center: true);
    }
}
