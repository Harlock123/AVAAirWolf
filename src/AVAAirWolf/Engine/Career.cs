namespace AVAAirWolf.Engine;

/// <summary>How one mission went, as the debriefing reads it.</summary>
public sealed record Debrief(
    Mission Mission, Outcome Outcome, string Cause, IReadOnlyList<Kill> Kills, bool Primary, bool Secondary,
    int KillPoints, int Bonus, double Multiplier, int Total, string Verdict, string? Medal, bool Wounded,
    string? Promotion)
{
    public bool CareerOver => Outcome is Outcome.Killed or Outcome.Captured;
}

/// <summary>
/// The pilot's record over a career: points, missions flown, rank and medals. A career ends when the pilot is
/// killed or captured, or retires.
/// </summary>
public sealed class Career
{
    public static readonly (string Rank, string Short, int Points)[] Ranks =
    [
        ("SECOND LIEUTENANT", "2LT", 0),
        ("FIRST LIEUTENANT", "1LT", 1500),
        ("CAPTAIN", "CPT", 4000),
        ("MAJOR", "MAJ", 8000),
        ("LIEUTENANT COLONEL", "LTC", 14000),
        ("COLONEL", "COL", 22000),
        ("BRIGADIER GENERAL", "BG", 32000),
    ];

    public const int PrimaryBonus = 1000, SecondaryBonus = 500, HomeBonus = 200;

    public int Points { get; private set; }
    public int Missions { get; private set; }
    public int Kills { get; private set; }
    public List<string> Medals { get; } = [];
    public string Ending { get; set; } = "";

    public int RankIndex
    {
        get
        {
            int r = 0;
            for (int i = 0; i < Ranks.Length; i++)
                if (Points >= Ranks[i].Points) r = i;
            return r;
        }
    }

    public string Rank => Ranks[RankIndex].Rank;

    /// <summary>Reads a finished mission, scores it and adds it to the record.</summary>
    public Debrief Score(World w)
    {
        var t = w.Theatre;
        int bonus = (w.PrimaryDone ? PrimaryBonus : 0) + (w.SecondaryDone ? SecondaryBonus : 0) + (w.Outcome == Outcome.Home ? HomeBonus : 0);
        double mult = t.Points * (w.Night ? 1.25 : 1);
        int total = Math.Max(0, (int)Math.Round((w.KillPoints + bonus) * mult));
        string verdict = w.PrimaryDone && w.SecondaryDone ? "OUTSTANDING" : w.PrimaryDone ? "SUCCESSFUL" : w.SecondaryDone ? "PARTIAL SUCCESS" : "FAILED";
        if (w.Kills.Any(k => k.Side == Side.Friend)) verdict += " - OWN FORCES HIT";
        string? medal = null;
        if (t.Live && w.Outcome is not (Outcome.Killed or Outcome.Captured))
        {
            medal = total switch
            {
                >= 6000 when w.PrimaryDone && w.SecondaryDone && t.Index >= 2 => "MEDAL OF HONOR",
                >= 3500 => "DISTINGUISHED FLYING CROSS",
                >= 2300 => "SILVER STAR",
                >= 1400 => "BRONZE STAR",
                >= 800 => "AIR MEDAL",
                _ => null,
            };
        }
        int before = RankIndex;
        Points += total;
        Missions++;
        Kills += w.Kills.Count(k => k.Side == Side.Enemy);
        if (medal is not null) Medals.Add(medal);
        if (w.Wounded && t.Live) Medals.Add("PURPLE HEART");
        string? promotion = RankIndex > before && w.Outcome is not (Outcome.Killed or Outcome.Captured) ? Rank : null;
        return new Debrief(w.Mission, w.Outcome, w.Cause, w.Kills, w.PrimaryDone, w.SecondaryDone, w.KillPoints, bonus,
            mult, total, verdict, medal, w.Wounded && t.Live, promotion);
    }
}
