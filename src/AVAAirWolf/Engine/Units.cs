namespace AVAAirWolf.Engine;

public enum Kind
{
    Truck, Apc, Tank, FlakTrack, SamLauncher, Infantry, Hind,
    Headquarters, Depot, Radar, Bunker, AmmoDump, CommandPost,
    Pad, Hangar, Tower,
}

public enum Side { Enemy, Friend }

/// <summary>What an enemy unit shoots with.</summary>
public enum Arm { None, Gun, Cannon, Flak, Sam, Manpad, Rotary }

/// <summary>
/// What each kind of unit is: its name on the targeting display, how much punishment it takes, what it's worth,
/// how big it is to hit, what it sees with and what it fires.
/// </summary>
public sealed record Stats(
    string Name, double Hp, int Points, double Radius, double Tall, bool Air, bool Building,
    double Armour, double Sight, bool Radar, Arm Arm, double Range)
{
    private static readonly Stats[] Table =
    [
        new("TRUCK", 2, 50, 4, 3, false, false, 1, 2500, false, Arm.None, 0),
        new("APC", 4, 100, 4, 2.6, false, false, 0.7, 2500, false, Arm.Gun, 1600),
        new("TANK", 8, 150, 4.5, 2.8, false, false, 0.35, 3000, false, Arm.Cannon, 2400),
        new("FLAK TRACK", 4, 250, 4, 3.5, false, false, 0.7, 4200, true, Arm.Flak, 3200),
        new("SAM LAUNCHER", 4, 300, 5, 3.5, false, false, 0.8, 8000, true, Arm.Sam, 7500),
        new("INFANTRY", 1.5, 50, 6, 2, false, false, 1, 2800, false, Arm.Manpad, 3000),
        new("GUNSHIP", 6, 500, 9, 5, true, false, 0.8, 6000, false, Arm.Rotary, 1800),
        new("HEADQUARTERS", 24, 400, 20, 11, false, true, 0.25, 0, false, Arm.None, 0),
        new("FUEL DEPOT", 12, 300, 16, 8, false, true, 0.5, 0, false, Arm.None, 0),
        new("RADAR STATION", 10, 300, 12, 16, false, true, 0.4, 9000, true, Arm.None, 0),
        new("BUNKER", 16, 200, 10, 4, false, true, 0.15, 0, false, Arm.None, 0),
        new("AMMO DUMP", 10, 300, 15, 5, false, true, 0.6, 0, false, Arm.None, 0),
        new("COMMAND POST", 8, 250, 11, 6, false, true, 0.5, 0, false, Arm.None, 0),
        new("HELIPAD", 999, 0, 14, 0.5, false, true, 0, 0, false, Arm.None, 0),
        new("HANGAR", 999, 0, 16, 10, false, true, 0, 0, false, Arm.None, 0),
        new("TOWER", 999, 0, 5, 14, false, true, 0, 0, false, Arm.None, 0),
    ];

    public static Stats Of(Kind k) => Table[(int)k];
}

/// <summary>A vehicle, a building, a squad or a gunship on the map.</summary>
public sealed class Unit
{
    public int Id;
    public Kind Kind;
    public Side Side;
    public V3 Pos;
    public double Heading;
    public double Hp;
    /// <summary>1 for the primary target, 2 for the secondary, 0 for anything else.</summary>
    public int Goal;
    /// <summary>Seconds since it was destroyed (it burns, then smoulders).</summary>
    public double Wrecked;
    /// <summary>A vehicle on the move drives up and down this road.</summary>
    public V3[]? Route;
    public int Leg;
    public double Speed;
    public double Cool, Lock, Alert, Look, BurstGap;
    /// <summary>Rounds left in the burst being fired.</summary>
    public int Burst;
    /// <summary>It can see the gunship this moment.</summary>
    public bool Sees;
    public int Missiles;
    public V3 Vel;
    /// <summary>A gunship's height above the ground it's holding.</summary>
    public double Cruise;
    /// <summary>For the gunship: where it's flying; for others: where they last saw the gunship.</summary>
    public V3 Goto;

    public Stats S => Stats.Of(Kind);
    public bool Dead => Hp <= 0;
    public bool Enemy => Side == Side.Enemy;
    /// <summary>The middle of it, where shots aim.</summary>
    public V3 Centre => Pos + new V3(0, 0, S.Tall * 0.5);
}

public enum Weapon { Gun, Rockets, Hellfire, Stinger }

/// <summary>What one of the four pylons under the stub wings carries.</summary>
public enum Store { Hellfire, Rockets, Stinger, Fuel }

public enum ShotKind { Shell, Rocket, Hellfire, Stinger, Bullet, TankRound, Flak, Sam, Heat }

/// <summary>A round or a missile in flight.</summary>
public sealed class Shot
{
    public ShotKind Kind;
    public V3 Pos, Vel;
    public double Age, Life;
    /// <summary>Fired by the player.</summary>
    public bool Mine;
    /// <summary>What a player's missile is after.</summary>
    public Unit? Target;
    /// <summary>An enemy missile drawn off by a flare or chaff chases this instead of the player.</summary>
    public Decoy? Decoy;
    /// <summary>The guidance has lost its target: it flies on straight.</summary>
    public bool Lost;
    /// <summary>The enemy unit that fired it (a radar missile is guided by its launcher).</summary>
    public Unit? From;

    public bool Guided => Kind is ShotKind.Hellfire or ShotKind.Stinger or ShotKind.Sam or ShotKind.Heat;
    public bool Threat => !Mine && Kind is ShotKind.Sam or ShotKind.Heat;
}

/// <summary>A flare (for heat seekers) or a cloud of chaff (for radar missiles).</summary>
public sealed class Decoy
{
    public bool Flare;
    public V3 Pos, Vel;
    public double Age;
}

public enum Fx { Fire, Smoke, Dust, Splash, Spark, Flash }

/// <summary>Smoke, fire, dust and sparks: drawn as soft discs, they don't touch anything.</summary>
public sealed class Puff
{
    public Fx Kind;
    public V3 Pos, Vel;
    public double Age, Life, Size, Grow;
}

[Flags]
public enum Systems
{
    None = 0,
    Engine = 1,
    Tads = 2,
    Gun = 4,
    Fuel = 8,
    Warning = 16,
}

/// <summary>
/// The player's gunship: where it is and how it's flying, the collective, the fuel and armour, what's broken, and
/// what it's carrying.
/// </summary>
public sealed class Heli
{
    public const double MaxHp = 100, SkidHeight = 1.8;
    public const int GunRounds = 1200, Flares0 = 30, Chaff0 = 30;

    public V3 Pos, Vel;
    public double Heading, Pitch, Roll;
    public double Collective;
    public double Hp = MaxHp;
    /// <summary>Fuel left, as a fraction of the internal tanks (more with a drop tank).</summary>
    public double Fuel = 1, FuelMax = 1;
    public bool Landed = true;
    /// <summary>Shot down (or out of fuel): the engine is gone and it's falling.</summary>
    public bool Stricken;
    public bool Crashed;
    public Systems Broken;
    public Store[] Pylons = [Store.Hellfire, Store.Rockets, Store.Rockets, Store.Hellfire];
    public int Rounds = GunRounds, Rockets, Hellfires, Stingers, Flares = Flares0, Chaff = Chaff0;
    public Weapon Selected = Weapon.Hellfire;
    public Unit? Target;
    /// <summary>Seconds the target has been out of sight (the lock drops after a while).</summary>
    public double Unseen;
    public double GunCool, RocketCool, MissileCool, FlareCool, ChaffCool;
    public int RocketSide;
    /// <summary>The weight against an empty gunship, which sets how hard the rotor works to hover.</summary>
    public double Weight = 1;
    public double Spin;

    public bool Has(Systems s) => (Broken & s) == 0;
    public double Speed => Vel.LengthXY;

    public void Arm(Store[] pylons)
    {
        Pylons = pylons;
        Rockets = Hellfires = Stingers = 0;
        FuelMax = 1;
        Weight = 1.0;
        foreach (var p in pylons)
        {
            switch (p)
            {
                case Store.Hellfire: Hellfires += 4; Weight += 0.06; break;
                case Store.Rockets: Rockets += 19; Weight += 0.065; break;
                case Store.Stinger: Stingers += 2; Weight += 0.025; break;
                case Store.Fuel: FuelMax += 0.45; Weight += 0.08; break;
            }
        }
        Fuel = FuelMax;
        Selected = Hellfires > 0 ? Weapon.Hellfire : Rockets > 0 ? Weapon.Rockets : Weapon.Gun;
    }

    public int Count(Weapon w) => w switch
    {
        Weapon.Gun => Rounds,
        Weapon.Rockets => Rockets,
        Weapon.Hellfire => Hellfires,
        _ => Stingers,
    };

    /// <summary>The way the nose points, as a unit vector, with the fuselage's pitch.</summary>
    public V3 Nose
    {
        get
        {
            var f = Angle.Ahead(Heading);
            return (f * Math.Cos(Pitch) + V3.Up * -Math.Sin(Pitch)).Norm;
        }
    }
}
