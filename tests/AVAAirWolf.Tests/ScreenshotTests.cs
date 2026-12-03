using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using AVAAirWolf.Engine;
using AVAAirWolf.Views;
using Controls = AVAAirWolf.Engine.Controls;

namespace AVAAirWolf.Tests;

/// <summary>
/// Draws the game in a real (headless) window at the moments worth showing. Set AIRWOLF_SHOTS to a folder to
/// save them as PNGs: the README's screenshots come from here.
/// </summary>
public sealed class ScreenshotTests
{
    private static (Window W, GameCanvas Canvas, GameEngine G) Open(int seed = 11)
    {
        var g = new GameEngine(HighScoreTable.Load(Path.Combine(Path.GetTempPath(), "avaairwolf-ui-" + Guid.NewGuid().ToString("N"))), seed) { Silent = true };
        var canvas = new GameCanvas(g, new SoundManager(silent: true), startTimer: false);
        var w = new Window { Width = 1024, Height = 768, Content = canvas };
        w.Show();
        Pump();
        return (w, canvas, g);
    }

    private static void Pump()
    {
        for (int i = 0; i < 10; i++) Dispatcher.UIThread.RunJobs();
    }

    private static void Shot(Window w, GameCanvas c, string name)
    {
        c.InvalidateVisual();
        Pump();
        var frame = w.CaptureRenderedFrame();
        Assert.NotNull(frame);
        var dir = Environment.GetEnvironmentVariable("AIRWOLF_SHOTS");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        frame.Save(Path.Combine(dir, $"AVAAirWolf-{name}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }

    /// <summary>Lets the computer pilot fly until something worth a picture is on screen.</summary>
    private static bool FlyUntil(World w, GameCanvas c, Func<World, bool> done, int maxSeconds = 600)
    {
        var pilot = new Autopilot();
        for (int t = 0; t < 60 * maxSeconds; t++)
        {
            if (done(w)) { c.Advance(0.016); return true; }
            w.Tick(pilot.Decide(w));
            w.Heard.Clear();
            if (t % 3 == 0) c.Advance(1 / 20.0);
        }
        return false;
    }

    /// <summary>The first day (or night) mission in a theatre from mission number one on.</summary>
    private static World Mission(GameEngine g, int theatre, bool night = false, Store[]? loadout = null)
    {
        for (int n = 1; ; n++)
        {
            var w = g.Go(theatre, n, loadout);
            if (w.Night == night) { w.Invulnerable = true; return w; }
        }
    }

    [AvaloniaFact]
    public void The_title()
    {
        var (w, c, g) = Open();
        c.Advance(3);
        Shot(w, c, "title");
        w.Close();
    }

    [AvaloniaFact]
    public void The_duty_roster_briefing_and_arming()
    {
        var (w, c, g) = Open();
        g.NewCareer();
        g.Run(30);
        g.Tick(new Controls(Pitch: -1));
        g.Run(5);
        c.Advance(1);
        Assert.Equal(GameState.Duty, g.State);
        Assert.Equal(2, g.Choice);
        Shot(w, c, "duty");
        g.Tick(default, start: true);
        g.Run(5);
        Assert.Equal(GameState.Briefing, g.State);
        Shot(w, c, "briefing");
        g.Tick(default, start: true);
        g.Run(5);
        g.Tick(new Controls(Pitch: -1));
        g.Run(3);
        g.Tick(new Controls(Roll: 1));
        g.Run(3);
        Assert.Equal(GameState.Arming, g.State);
        Shot(w, c, "arming");
        w.Close();
    }

    [AvaloniaFact]
    public void Flying_low_to_the_target()
    {
        var (w, c, g) = Open();
        var world = Mission(g, 2);
        Assert.True(FlyUntil(world, c, x => x.Time > 45));
        Shot(w, c, "cockpit");
        w.Close();
    }

    [AvaloniaFact]
    public void A_hellfire_on_its_way()
    {
        var (w, c, g) = Open();
        var world = Mission(g, 3);
        Assert.True(FlyUntil(world, c, x => x.Shots.Any(s => s.Mine && s.Kind == ShotKind.Hellfire && s.Age > 3 && s.Target == x.Player.Target)));
        Shot(w, c, "hellfire");
        w.Close();
    }

    [AvaloniaFact]
    public void A_target_destroyed()
    {
        var (w, c, g) = Open();
        var world = Mission(g, 2);
        int kills = 0;
        Assert.True(FlyUntil(world, c, x =>
        {
            if (x.Kills.Count > kills && x.Player.Target is { Dead: true } t && (t.Pos - x.Player.Pos).Length < 3500) return true;
            kills = x.Kills.Count;
            return false;
        }));
        for (int i = 0; i < 8; i++) { world.Tick(default); c.Advance(1 / 60.0); }
        Shot(w, c, "strike");
        w.Close();
    }

    [AvaloniaFact]
    public void From_outside()
    {
        var (w, c, g) = Open();
        var world = Mission(g, 3);
        c.Chase = true;
        Assert.True(FlyUntil(world, c, x => x.Time > 70));
        Shot(w, c, "outside");
        w.Close();
    }

    [AvaloniaFact]
    public void At_night()
    {
        var (w, c, g) = Open();
        var world = Mission(g, 1, night: true);
        Assert.True(FlyUntil(world, c, x => x.Player.Target is { Dead: false } t && x.Visible(t) && (t.Pos - x.Player.Pos).Length < 4000));
        Shot(w, c, "night");
        w.Close();
    }

    [AvaloniaFact]
    public void The_map()
    {
        var (w, c, g) = Open();
        var world = Mission(g, 1);
        Assert.True(FlyUntil(world, c, x => x.Time > 40));
        c.ShowMap = true;
        Shot(w, c, "map");
        w.Close();
    }

    [AvaloniaFact]
    public void A_missile_coming()
    {
        var (w, c, g) = Open();
        var world = Mission(g, 3);
        // A missile in front of the canopy, closing.
        Assert.True(FlyUntil(world, c, x => x.MissileInbound && x.Shots.Any(s => s.Threat && s.Decoy is null
            && (s.Pos - x.Player.Pos).Length is > 500 and < 1800
            && Math.Abs(Angle.Wrap(Angle.Bearing(x.Player.Pos, s.Pos) - x.Player.Heading)) < 0.35), 900));
        Shot(w, c, "missile");
        w.Close();
    }

    [AvaloniaFact]
    public void The_debriefing_and_the_high_scores()
    {
        var (w, c, g) = Open();
        var world = Mission(g, 2);
        for (int i = 0; i < 60 * 1200 && g.State == GameState.Playing; i++) g.Tick(g.Pilot.Decide(g));
        Assert.Equal(GameState.Debrief, g.State);
        g.Run(90);
        Shot(w, c, "debrief");
        g.Show(GameState.HighScores);
        c.Advance(2);
        Shot(w, c, "high-scores");
        w.Close();
    }
}
