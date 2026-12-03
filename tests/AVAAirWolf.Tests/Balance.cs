using AVAAirWolf.Engine;

namespace AVAAirWolf.Tests;

/// <summary>
/// How the computer pilot fares with the gunship vulnerable, six missions in each fighting theatre: for tuning, not
/// a pass or fail. Runs only with AIRWOLF_PROBE set:
/// <c>AIRWOLF_PROBE=1 dotnet test tests/AVAAirWolf.Tests --filter Balance --logger "console;verbosity=detailed"</c>
/// </summary>
public sealed class Balance(ITestOutputHelper output)
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Six_missions(int theatre)
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("AIRWOLF_PROBE"))) return;
        int prim = 0, sec = 0, home = 0;
        var lines = new List<string>();
        for (int seed = 1; seed <= 6; seed++)
        {
            var g = new GameEngine(HighScoreTable.Load(Path.Combine(Path.GetTempPath(), "aw-" + Guid.NewGuid().ToString("N"))), seed) { Silent = true };
            var w = g.Go(theatre, seed);
            var pilot = new Autopilot();
            for (int i = 0; i < 60 * 1500 && !w.Over; i++) { w.Tick(pilot.Decide(w)); w.Heard.Clear(); }
            if (w.PrimaryDone) prim++;
            if (w.SecondaryDone) sec++;
            if (w.Outcome == Outcome.Home) home++;
            lines.Add($"{w.Mission.Primary.Kind}/{w.Mission.Secondary.Kind}: {(w.PrimaryDone ? "P" : "-")}{(w.SecondaryDone ? "S" : "-")} {w.Outcome} {w.Time:0}s armour {w.Player.Hp:0} | " +
                      string.Join(", ", w.Taken.Select(kv => $"{kv.Key} {kv.Value:0}")));
        }
        output.WriteLine($"{Theatre.All[theatre].Name}: primary {prim}/6, secondary {sec}/6, home {home}/6");
        foreach (var l in lines) output.WriteLine("   " + l);
    }
}
