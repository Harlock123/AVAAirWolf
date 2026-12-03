namespace AVAAirWolf.Engine;

public enum Land { Hills, Delta, Mesas, Mountains }
public enum Trees { None, Leafy, Palms, Pines }

/// <summary>The colours of a theatre, as 0xAARRGGBB.</summary>
public sealed record Palette(
    uint SkyTop, uint Haze, uint Low, uint High, uint Peak, uint Water, uint Shore, uint Patch, uint Tree,
    uint Enemy, uint Friend);

/// <summary>
/// Where the squadron is sent. Each theatre has its own land and colours, its own mix of enemy units and how hard
/// they fight, and what a mission there is worth.
/// </summary>
public sealed record Theatre(
    int Index, string Name, string Region, string[] Notes, Land Land, Trees Trees, Palette Colours,
    double Amp, double PeakAt, double Points,
    // Whether the enemy fires live rounds (the training range doesn't).
    bool Live,
    // Enemy units scattered over the enemy side, beyond those guarding the targets.
    int Scatter,
    // How likely each kind is in the scatter and among a site's guards.
    (Kind Kind, double Weight)[] Mix,
    int Hinds, double NightChance, double Skill)
{
    public static readonly Theatre[] All =
    [
        new(0, "TRAINING RANGE", "HOME COUNTY",
            ["Live fire practice over the hills at home.", "The targets are old hulks, and they don't shoot back.", "Learn the controls; the points count for a quarter."],
            Land.Hills, Trees.Leafy,
            new(0xFF4F86C8, 0xFFB8CCD8, 0xFF5E9440, 0xFF7A9A48, 0xFF9AA070, 0xFF3A6A9A, 0xFFB0A070, 0xFF86A848, 0xFF2F6A2A, 0xFF8A7A5A, 0xFF55683A),
            150, 999, 0.25, false, 14,
            [(Kind.Truck, 3), (Kind.Apc, 2), (Kind.Tank, 2), (Kind.FlakTrack, 1), (Kind.SamLauncher, 1)],
            0, 0, 0),
        new(1, "RIVER DELTA", "SOUTH-EAST",
            ["A flat green delta of rivers and paddies.", "Supply trucks, infantry with shoulder missiles and light flak.", "Low cover is scarce: use the tree line."],
            Land.Delta, Trees.Palms,
            new(0xFF5A90C0, 0xFFC8D4C0, 0xFF4C8A34, 0xFF5E7E30, 0xFF6E7A3A, 0xFF4A6E70, 0xFF9A9060, 0xFF7AA040, 0xFF2A5A20, 0xFF9A8460, 0xFF4E6438),
            70, 999, 1.0, true, 26,
            [(Kind.Truck, 4), (Kind.Infantry, 4), (Kind.Apc, 2), (Kind.FlakTrack, 2), (Kind.SamLauncher, 0.6), (Kind.Tank, 0.5)],
            1, 0.25, 0.8),
        new(2, "HIGH DESERT", "MIDDLE EAST",
            ["Mesas and dry washes under a hard sky.", "Tank columns, radar missiles and flak; long open sight lines.", "Fly low in the washes and keep a mesa between you and the radars."],
            Land.Mesas, Trees.None,
            new(0xFF4C86D0, 0xFFE0D0B0, 0xFFC8A870, 0xFFB88A58, 0xFF9A6A48, 0xFF4A6E90, 0xFFD8C090, 0xFFD0B47C, 0xFF707040, 0xFF8A8A70, 0xFF6A6040),
            320, 999, 1.5, true, 30,
            [(Kind.Tank, 4), (Kind.Apc, 3), (Kind.Truck, 2), (Kind.FlakTrack, 2), (Kind.SamLauncher, 1.5), (Kind.Infantry, 1)],
            2, 0.3, 1.0),
        new(3, "NORTHERN FRONT", "CENTRAL EUROPE",
            ["Farmland, forests and snow on the ridges.", "Heavy armour, layered radar missiles and flak, and gunships.", "The hardest posting, and worth twice the points."],
            Land.Mountains, Trees.Pines,
            new(0xFF6A88A8, 0xFFB4BCC4, 0xFF5A8048, 0xFF4E6A40, 0xFF8A8A80, 0xFF4A6478, 0xFF8A8A6A, 0xFF8A9A50, 0xFF1E4A2A, 0xFF7A7A6A, 0xFF4A5A3A),
            520, 430, 2.0, true, 36,
            [(Kind.Tank, 4), (Kind.Apc, 3), (Kind.FlakTrack, 2.5), (Kind.SamLauncher, 2), (Kind.Truck, 2), (Kind.Infantry, 2)],
            3, 0.3, 1.25),
    ];
}
