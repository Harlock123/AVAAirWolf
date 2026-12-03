namespace AVAAirWolf.Engine;

public enum Objective { Headquarters, FuelDepot, RadarStation, SamBattery, AmmoDump, CommandPost, ArmourColumn, Convoy, Bunkers }

/// <summary>A target area: what's to be destroyed there and where.</summary>
public sealed record Site(Objective Kind, double X, double Y)
{
    public V3 At => new(X, Y, 0);

    public string Grid => Mission.Grid(X, Y);

    public string Title => Kind switch
    {
        Objective.Headquarters => "ENEMY HEADQUARTERS",
        Objective.FuelDepot => "FUEL DEPOT",
        Objective.RadarStation => "RADAR STATION",
        Objective.SamBattery => "SAM BATTERY",
        Objective.AmmoDump => "AMMUNITION DUMP",
        Objective.CommandPost => "FORWARD COMMAND POST",
        Objective.ArmourColumn => "ARMOURED COLUMN",
        Objective.Convoy => "SUPPLY CONVOY",
        _ => "BUNKER LINE",
    };

    /// <summary>The units that make up the objective; all of them must go.</summary>
    public Kind[] Targets => Kind switch
    {
        Objective.Headquarters => [Engine.Kind.Headquarters],
        Objective.FuelDepot => [Engine.Kind.Depot],
        Objective.RadarStation => [Engine.Kind.Radar],
        Objective.SamBattery => [Engine.Kind.SamLauncher, Engine.Kind.SamLauncher],
        Objective.AmmoDump => [Engine.Kind.AmmoDump],
        Objective.CommandPost => [Engine.Kind.CommandPost],
        Objective.ArmourColumn => [Engine.Kind.Tank, Engine.Kind.Tank, Engine.Kind.Tank],
        Objective.Convoy => [Engine.Kind.Truck, Engine.Kind.Truck, Engine.Kind.Truck, Engine.Kind.Truck],
        _ => [Engine.Kind.Bunker, Engine.Kind.Bunker],
    };

    /// <summary>What stands about the objective without being part of it.</summary>
    public Kind[] Extras => Kind switch
    {
        Objective.Headquarters => [Engine.Kind.Truck, Engine.Kind.Truck, Engine.Kind.Bunker],
        Objective.FuelDepot => [Engine.Kind.Truck, Engine.Kind.Truck],
        Objective.RadarStation => [Engine.Kind.Bunker],
        Objective.SamBattery => [Engine.Kind.Radar, Engine.Kind.Truck],
        Objective.AmmoDump => [Engine.Kind.Truck],
        Objective.CommandPost => [Engine.Kind.Apc, Engine.Kind.Truck],
        Objective.ArmourColumn => [Engine.Kind.Apc],
        Objective.Convoy => [Engine.Kind.FlakTrack],
        _ => [Engine.Kind.Apc],
    };

    public bool Moving => Kind is Objective.ArmourColumn or Objective.Convoy;
}

/// <summary>
/// One mission: the theatre, the primary and secondary targets, day or night, and the land it's flown over. The
/// squadron's base is in the south; the front line wanders across the map north of it, and everything beyond is
/// enemy country.
/// </summary>
public sealed class Mission
{
    public static readonly V3 BaseAt = new(8000, 1500, 0);

    public Theatre Theatre { get; }
    public int Number { get; }
    public int Seed { get; }
    public Site Primary { get; }
    public Site Secondary { get; }
    public bool Night { get; }
    public Terrain Land { get; }

    public static int LandSeed(Theatre t) => 1000 + t.Index * 77;

    private Mission(Theatre t, int number, int seed, Site primary, Site secondary, bool night, Terrain land)
    {
        Theatre = t;
        Number = number;
        Seed = seed;
        Primary = primary;
        Secondary = secondary;
        Night = night;
        Land = land;
    }

    /// <summary>The front line's northing at an easting: everything north of it is enemy country.</summary>
    public double Front(double x) => FrontLine(Theatre, x);

    public static double FrontLine(Theatre t, double x) =>
        4300 + 450 * Math.Sin(x / 2100 + t.Index) + 220 * Math.Sin(x / 830 + 2 * t.Index);

    public bool Friendly(V3 p) => p.Y < Front(p.X);

    public static string Grid(double x, double y) =>
        $"{Math.Clamp((int)(x / 160), 0, 99):00}-{Math.Clamp((int)(y / 160), 0, 99):00}";

    /// <summary>Makes a mission in a theatre. The same theatre, number and seed always make the same mission.</summary>
    public static Mission Make(Theatre t, int number, int seed)
    {
        var dice = new Dice(seed * 7919 + number * 131 + t.Index);
        var land = new Terrain(t, LandSeed(t));
        var kinds = Enum.GetValues<Objective>();
        var primary = Place(t, land, dice, kinds[dice.Next(kinds.Length)], 7200, 14600, null);
        var second = kinds.Where(k => k != primary.Kind).ToArray();
        var secondary = Place(t, land, dice, second[dice.Next(second.Length)], 6000, 13800, primary);
        bool night = dice.Chance(t.NightChance);
        land.Flatten(BaseAt.X, BaseAt.Y, 240, Math.Max(8, land.Height(BaseAt.X, BaseAt.Y)));
        foreach (var s in new[] { primary, secondary })
            if (!s.Moving) land.Flatten(s.X, s.Y, 120);
        land.Finish(LandSeed(t));
        return new Mission(t, number, seed, primary, secondary, night, land);
    }

    private static Site Place(Theatre t, Terrain land, Dice dice, Objective kind, double y0, double y1, Site? other)
    {
        for (int tries = 0; ; tries++)
        {
            double x = dice.Range(1600, Terrain.Size - 1600), y = dice.Range(y0, y1);
            if (y < FrontLine(t, x) + 1500) continue;
            if (other is not null && Math.Abs(other.X - x) + Math.Abs(other.Y - y) < 3500) continue;
            if (tries < 400)
            {
                // Dry, fairly level ground, a little lower than its surroundings is best (it hides the site).
                bool dry = true;
                double lo = double.MaxValue, hi = double.MinValue;
                for (int k = 0; k < 9 && dry; k++)
                {
                    double h = land.Height(x + (k % 3 - 1) * 150, y + (k / 3 - 1) * 150);
                    if (h <= 2) dry = false;
                    lo = Math.Min(lo, h);
                    hi = Math.Max(hi, h);
                }
                if (!dry || hi - lo > (t.Land == Engine.Land.Mountains ? 90 : 45)) continue;
            }
            return new Site(kind, x, y);
        }
    }

    /// <summary>The words on the briefing screen.</summary>
    public string[] Orders()
    {
        var lines = new List<string>
        {
            $"PRIMARY:    DESTROY THE {Primary.Title} AT GRID {Primary.Grid}",
            $"SECONDARY:  DESTROY THE {Secondary.Title} AT GRID {Secondary.Grid}",
        };
        if (Primary.Moving || Secondary.Moving) lines.Add("THE COLUMN IS ON THE MOVE: LOOK ALONG THE ROAD NEAR THE GRID.");
        lines.Add(Night ? "A NIGHT MISSION: THE TARGETING CAMERA SEES IN THE DARK." : "A DAY MISSION.");
        lines.Add("RETURN TO BASE AND LAND ON THE PAD.");
        return [.. lines];
    }
}
