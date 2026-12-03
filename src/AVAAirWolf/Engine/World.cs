namespace AVAAirWolf.Engine;

public enum Outcome { None, Home, PickedUp, Rescued, Captured, Killed }

/// <summary>A unit the player destroyed, and what it was worth before the theatre's multiplier.</summary>
public readonly record struct Kill(Kind Kind, Side Side, int Goal, int Points);

/// <summary>
/// One mission in flight: the land, every unit on it, the shots and missiles in the air, smoke and fire, and the
/// player's gunship. <see cref="Tick"/> moves it all on one fixed step. Split over partial files: this one sets the
/// mission up and flies the gunship; <c>World.Combat.cs</c> has the guns, missiles and the enemy.
/// </summary>
public sealed partial class World
{
    public const double Step = 1.0 / 60, G = 9.81;
    public const double MaxNoseDown = 0.42, MaxNoseUp = 0.30, MaxRoll = 0.62, AttitudeRate = 1.3;
    public const double PadRadius = 60;

    public Mission Mission { get; }
    public Theatre Theatre => Mission.Theatre;
    public Terrain Land => Mission.Land;
    public Dice Dice { get; }
    public Heli Player { get; } = new();
    public List<Unit> Units { get; } = [];
    public List<Shot> Shots { get; } = [];
    public List<Decoy> Decoys { get; } = [];
    public List<Puff> Puffs { get; } = [];
    public List<Kill> Kills { get; } = [];
    /// <summary>Trees, bucketed by the kilometre square they stand in: X, Y, ground height in Z; height in the list's second item.</summary>
    public List<(V3 At, double Tall)>[] Trees { get; } = new List<(V3, double)>[TreeGrid * TreeGrid];
    public const int TreeGrid = 16;
    public List<Sfx> Heard { get; } = [];

    public double Time { get; private set; }
    public bool Invulnerable { get; set; }
    /// <summary>The gunship has left the ground at least once.</summary>
    public bool Flown { get; private set; }
    public bool PrimaryDone { get; private set; }
    public bool SecondaryDone { get; private set; }
    /// <summary>0 the primary target, 1 the secondary, 2 home.</summary>
    public int Waypoint { get; private set; }
    public Outcome Outcome { get; private set; }
    public string Cause { get; private set; } = "";
    /// <summary>An enemy radar is tracking the gunship (the warning receiver's tone).</summary>
    public bool RadarTracked { get; private set; }
    /// <summary>A missile is coming for the gunship.</summary>
    public bool MissileInbound { get; private set; }
    /// <summary>A line for the pilot, and how long it stays up.</summary>
    public string? News { get; private set; }
    public double NewsTime { get; private set; }
    public bool Wounded { get; private set; }
    public bool Night => Mission.Night;

    private Controls _prev;
    private double _rwrTone, _missileTone, _dust;
    private int _nextId;

    public World(Mission mission, Store[] pylons, int seed)
    {
        Mission = mission;
        Dice = new Dice(seed);
        for (int i = 0; i < Trees.Length; i++) Trees[i] = [];
        Player.Arm(pylons);
        var pad = Mission.BaseAt;
        Player.Pos = new V3(pad.X, pad.Y, Land.Height(pad.X, pad.Y) + Heli.SkidHeight);
        Player.Heading = 0;
        Populate();
        Plant();
        Say("CLEARED FOR TAKE-OFF", 3);
    }

    public void Say(string text, double seconds = 2.5)
    {
        News = text;
        NewsTime = seconds;
    }

    private void Hear(Sfx s) => Heard.Add(s);

    public bool Over => Outcome != Outcome.None;

    // ───────────────────────────── setting the mission up ─────────────────────────────

    private Unit Add(Kind k, Side side, double x, double y, double heading = 0, int goal = 0)
    {
        var u = new Unit
        {
            Id = _nextId++, Kind = k, Side = side, Heading = heading, Goal = goal,
            Pos = new V3(x, y, Land.Height(x, y)), Hp = Stats.Of(k).Hp,
            Missiles = MissilesFor(k),
        };
        Units.Add(u);
        return u;
    }

    /// <summary>The missiles a unit of this kind starts with.</summary>
    public static int MissilesFor(Kind k) => k switch { Kind.SamLauncher => 4, Kind.Infantry => 2, Kind.Hind => 2, _ => 0 };

    private void Populate()
    {
        var b = Mission.BaseAt;
        Add(Kind.Pad, Side.Friend, b.X, b.Y);
        Add(Kind.Hangar, Side.Friend, b.X - 150, b.Y - 40, 0.3);
        Add(Kind.Tower, Side.Friend, b.X + 130, b.Y - 90);
        Add(Kind.Truck, Side.Friend, b.X - 60, b.Y - 70, 1.2);
        Add(Kind.Truck, Side.Friend, b.X + 50, b.Y - 80, 1.4);

        // Our own forces, just behind the front.
        for (int i = 0; i < 10; i++)
        {
            double x = Dice.Range(800, Terrain.Size - 800);
            double y = Mission.Front(x) - Dice.Range(250, 1700);
            if (Land.Height(x, y) <= 1) continue;
            var k = Dice.Pick([Kind.Tank, Kind.Tank, Kind.Apc, Kind.Truck]);
            Add(k, Side.Friend, x, y, Dice.Range(-0.6, 0.6));
        }

        Site(Mission.Primary, 1);
        Site(Mission.Secondary, 2);

        // Enemy units across their side of the line, some of them on the move.
        var weights = Theatre.Mix;
        double total = weights.Sum(w => w.Weight);
        for (int i = 0; i < Theatre.Scatter; i++)
        {
            double pick = Dice.Next() * total;
            var kind = weights[^1].Kind;
            foreach (var (k, wgt) in weights)
            {
                if ((pick -= wgt) < 0) { kind = k; break; }
            }
            for (int tries = 0; tries < 40; tries++)
            {
                double x = Dice.Range(600, Terrain.Size - 600), y = Dice.Range(Mission.Front(Dice.Range(0, Terrain.Size)) + 500, Terrain.Size - 500);
                if (y < Mission.Front(x) + 400 || Land.Height(x, y) <= 1.5) continue;
                var u = Add(kind, Side.Enemy, x, y, Dice.Range(-Math.PI, Math.PI));
                if (kind is Kind.Truck or Kind.Tank or Kind.Apc && Dice.Chance(0.35)) Drive(u, Dice.Range(-Math.PI, Math.PI), 1600);
                break;
            }
        }

        for (int i = 0; i < Theatre.Hinds; i++)
        {
            double x = Dice.Range(2000, Terrain.Size - 2000), y = Dice.Range(12500, 15400);
            var h = Add(Kind.Hind, Side.Enemy, x, y, Math.PI);
            h.Cruise = Dice.Range(60, 110);
            h.Pos = h.Pos.WithZ(h.Pos.Z + h.Cruise);
            h.Goto = new V3(Dice.Range(2000, 14000), Dice.Range(9000, 15000), 0);
        }
    }

    private void Site(Site s, int goal)
    {
        double heading = Dice.Range(-Math.PI, Math.PI);
        var targets = s.Targets;
        var extras = s.Extras;
        if (s.Moving)
        {
            // A column strung out along a road, the escort at the back.
            var all = targets.Select(k => (k, goal)).Concat(extras.Select(k => (k, goal: 0))).ToArray();
            var dir = Angle.Ahead(heading);
            for (int i = 0; i < all.Length; i++)
            {
                var at = s.At + dir * (-(i - all.Length / 2.0) * 55);
                var u = Add(all[i].k, Side.Enemy, at.X, at.Y, heading, all[i].goal);
                u.Route = [s.At + dir * 1300, s.At - dir * 1300];
                u.Speed = 7;
            }
        }
        else
        {
            for (int i = 0; i < targets.Length; i++)
            {
                double a = heading + i * 2.1;
                double r = targets.Length == 1 ? 0 : 45;
                Add(targets[i], Side.Enemy, s.X + Math.Sin(a) * r, s.Y + Math.Cos(a) * r, heading, goal);
            }
            for (int i = 0; i < extras.Length; i++)
            {
                double a = heading + 1 + i * 1.7;
                Add(extras[i], Side.Enemy, s.X + Math.Sin(a) * Dice.Range(45, 90), s.Y + Math.Cos(a) * Dice.Range(45, 90), Dice.Range(-Math.PI, Math.PI));
            }
        }
        // The guard: anti-aircraft and armour around the site.
        int guards = Theatre.Live ? 2 + (int)(Theatre.Skill * 2.5) + Dice.Next(3) : 2;
        Kind[] pool = [Kind.FlakTrack, Kind.FlakTrack, Kind.Infantry, Kind.SamLauncher, Kind.Apc, Kind.Tank];
        if (Theatre.Index == 1) pool = [Kind.FlakTrack, Kind.Infantry, Kind.Infantry, Kind.Apc, Kind.SamLauncher];
        for (int i = 0; i < guards; i++)
        {
            for (int tries = 0; tries < 30; tries++)
            {
                double a = Dice.Range(-Math.PI, Math.PI), r = Dice.Range(220, 700);
                double x = s.X + Math.Sin(a) * r, y = s.Y + Math.Cos(a) * r;
                if (Land.Height(x, y) <= 1.5) continue;
                Add(Dice.Pick(pool), Side.Enemy, x, y, a);
                break;
            }
        }
    }

    private void Drive(Unit u, double heading, double length)
    {
        var d = Angle.Ahead(heading);
        u.Route = [u.Pos + d * length * 0.5, u.Pos - d * length * 0.5];
        u.Speed = u.Kind == Kind.Truck ? 9 : 6;
        u.Leg = Dice.Next(2);
    }

    private void Plant()
    {
        int count = Theatre.Trees switch { Engine.Trees.Leafy => 2200, Engine.Trees.Palms => 2600, Engine.Trees.Pines => 4200, _ => 0 };
        var keepClear = new List<V3> { Mission.BaseAt, Mission.Primary.At, Mission.Secondary.At };
        for (int i = 0; i < count; i++)
        {
            // In clumps: a centre, then a handful around it.
            double cx = Dice.Range(0, Terrain.Size), cy = Dice.Range(0, Terrain.Size);
            int clump = 1 + Dice.Next(6);
            for (int k = 0; k < clump && i < count; k++, i++)
            {
                double x = cx + Dice.Range(-90, 90), y = cy + Dice.Range(-90, 90);
                if (x < 0 || y < 0 || x >= Terrain.Size || y >= Terrain.Size) continue;
                double h = Land.Height(x, y);
                if (h <= 1.5 || (Theatre.Trees == Engine.Trees.Pines && h > Theatre.PeakAt - 30)) continue;
                if (keepClear.Any(c => Math.Abs(c.X - x) < 330 && Math.Abs(c.Y - y) < 330)) continue;
                if (Units.Any(u => Math.Abs(u.Pos.X - x) < 25 && Math.Abs(u.Pos.Y - y) < 25)) continue;
                Trees[TreeCell(x, y)].Add((new V3(x, y, h), Dice.Range(9, 17)));
            }
        }
    }

    public static int TreeCell(double x, double y) =>
        Math.Clamp((int)(y / 1000), 0, TreeGrid - 1) * TreeGrid + Math.Clamp((int)(x / 1000), 0, TreeGrid - 1);

    // ───────────────────────────── one step ─────────────────────────────

    public void Tick(Controls c)
    {
        double dt = Step;
        Time += dt;
        if (NewsTime > 0 && (NewsTime -= dt) <= 0) News = null;
        if (!Player.Crashed)
        {
            Fly(c);
            Arms(c);
        }
        Enemy();
        Fly(Shots);
        Smoke();
        Goals();
        Warnings();
        _prev = c;
    }

    private bool Pressed(bool now, bool before) => now && !before;

    /// <summary>The gunship's height above the ground under it (to the skids).</summary>
    public double Agl => Player.Pos.Z - Heli.SkidHeight - Land.Height(Player.Pos);

    private void Fly(Controls c)
    {
        var h = Player;
        double dt = Step;
        bool engine = !h.Stricken && h.Fuel > 0;
        double speed = h.Speed;
        double agl = Agl;

        // The cyclic tilts the rotor; let go and the stability system levels it.
        double pitchTo = c.Pitch * (c.Pitch > 0 ? MaxNoseDown : MaxNoseUp);
        double rollTo = c.Roll * MaxRoll;
        if (h.Landed) pitchTo = rollTo = 0;
        if (h.Stricken)
        {
            rollTo = 0.25 * Math.Sin(Time * 3.1);
            pitchTo = 0.1;
        }
        h.Pitch = Angle.Approach(h.Pitch, pitchTo, AttitudeRate * dt);
        h.Roll = Angle.Approach(h.Roll, rollTo, AttitudeRate * dt);

        // Pedals swing the nose; at speed, a bank turns it as the tail weathercocks into the wind.
        if (!h.Landed)
        {
            double turn = c.Yaw * 0.95 * (1 - 0.5 * Math.Clamp(speed / 60, 0, 1)) + h.Roll * 1.25 * Math.Clamp(speed / 25, 0, 1);
            if (h.Stricken) turn = 1.8;
            h.Heading = Angle.Wrap(h.Heading + turn * dt);
        }

        // The collective: the governor works it to give the climb or descent the lever asks for.
        double climb = c.Lift > 0 ? 9 * c.Lift : c.Lift < 0 ? 7 * c.Lift : 0;
        if (c.Lift < 0) climb = Math.Max(climb, -(1.2 + agl * 0.15));
        double perUnit = 2.0 * G / h.Weight * (h.Has(Systems.Engine) ? 1 : 0.74) * (1 + 0.12 * Math.Clamp((speed - 8) / 20, 0, 1));
        double tilt = Math.Max(0.4, Math.Cos(h.Pitch) * Math.Cos(h.Roll));
        double want = ((climb - h.Vel.Z) * 1.8 + G + 0.5 * h.Vel.Z) / (perUnit * tilt);
        if (h.Landed && c.Lift <= 0) want = 0.2;
        h.Collective = Angle.Approach(h.Collective, Math.Clamp(want, 0, 1), 1.4 * dt);
        double thrust = engine ? h.Collective * perUnit : 0;

        var f = Angle.Ahead(h.Heading);
        var r = Angle.Right(h.Heading);
        var up = (V3.Up * Math.Cos(h.Pitch) + f * Math.Sin(h.Pitch)) * Math.Cos(h.Roll) + r * Math.Sin(h.Roll);
        var acc = up * thrust + new V3(0, 0, -G);
        double fwd = h.Vel.Dot(f), side = h.Vel.Dot(r);
        acc -= f * (fwd * (0.03 + 0.0004 * Math.Abs(fwd)));
        acc -= r * (side * (0.35 + 0.003 * Math.Abs(side)));
        acc -= new V3(0, 0, 0.5 * h.Vel.Z);
        // With the engine gone, the rotor windmills (autorotation) and slows the fall.
        if (!engine) acc += new V3(0, 0, Math.Max(0, -h.Vel.Z) * 0.6);
        h.Vel += acc * dt;
        if (h.Landed) h.Vel = new V3(h.Vel.X * 0.9, h.Vel.Y * 0.9, Math.Max(0, h.Vel.Z));
        h.Pos += h.Vel * dt;
        h.Spin += dt * (engine ? 28 : 18);

        // Keep to the map.
        const double edge = 400;
        double cx = Math.Clamp(h.Pos.X, -edge, Terrain.Size + edge), cy = Math.Clamp(h.Pos.Y, -edge, Terrain.Size + edge);
        bool outX = cx != h.Pos.X, outY = cy != h.Pos.Y;
        if (outX || outY)
        {
            h.Pos = new V3(cx, cy, h.Pos.Z);
            h.Vel = new V3(outX ? 0 : h.Vel.X, outY ? 0 : h.Vel.Y, h.Vel.Z);
            if (NewsTime <= 0) Say("LEAVING THE AREA - TURN BACK", 2);
        }

        double ground = Land.Height(h.Pos) + Heli.SkidHeight;
        if (h.Pos.Z <= ground) Touch(ground);
        else if (h.Landed && h.Pos.Z > ground + 0.25)
        {
            h.Landed = false;
            if (!Flown) { Flown = true; Say(Waypoint == 0 ? $"PRIMARY TARGET: {Mission.Primary.Title} AT GRID {Mission.Primary.Grid}" : "AIRBORNE", 4); }
        }
        if (!h.Landed) Obstacles();

        // Fuel: the harder the rotor works, the more it burns; a holed tank leaks.
        if (engine)
        {
            double burn = (0.35 + h.Collective) / 1100 * (h.Landed ? 0.3 : 1);
            if (!h.Has(Systems.Fuel)) burn += 1 / 900.0;
            h.Fuel = Math.Max(0, h.Fuel - burn * dt);
            if (h.Fuel <= 0 && !h.Landed)
            {
                h.Stricken = true;
                Say("FLAME OUT - NO FUEL", 4);
                Hear(Sfx.Alarm);
            }
        }

        // Downwash kicks up dust (or spray) near the ground.
        if (agl < 18 && !h.Landed && engine && (_dust -= dt) <= 0)
        {
            _dust = 0.06;
            double a = Dice.Range(0, 2 * Math.PI);
            var at = new V3(h.Pos.X + Math.Sin(a) * 9, h.Pos.Y + Math.Cos(a) * 9, Land.Height(h.Pos));
            Puffs.Add(new Puff { Kind = Land.Water(at.X, at.Y) ? Fx.Splash : Fx.Dust, Pos = at, Vel = new V3(Math.Sin(a) * 10, Math.Cos(a) * 10, 1.5), Life = 1.2, Size = 2.5, Grow = 4 });
        }
    }

    private void Touch(double ground)
    {
        var h = Player;
        double vz = h.Vel.Z, hs = h.Speed;
        h.Pos = h.Pos.WithZ(ground);
        if (h.Landed) return;
        bool water = Land.Water(h.Pos.X, h.Pos.Y);
        if (h.Stricken)
        {
            Crash(vz > -10 && hs < 25 ? "CRASH-LANDED" : "CRASHED", survivable: vz > -10 && hs < 25);
            return;
        }
        if (water)
        {
            Crash("DITCHED IN THE WATER", survivable: vz > -6);
            return;
        }
        if (vz < -5.5 || hs > 14 || Math.Abs(h.Roll) > 0.4 || Math.Abs(h.Pitch) > 0.4)
        {
            Crash("CRASHED", survivable: vz > -9 && hs < 30);
            return;
        }
        if (vz < -3.2) Damage(12, "HARD LANDING", 0);
        h.Landed = true;
        h.Vel = new V3(h.Vel.X, h.Vel.Y, 0);
        Hear(Sfx.TouchDown);
    }

    private void Obstacles()
    {
        var h = Player;
        foreach (var u in Units)
        {
            if (u.S.Air || u.Dead && !u.S.Building) continue;
            var d = h.Pos - u.Pos;
            if (Math.Abs(d.X) > u.S.Radius + 4 || Math.Abs(d.Y) > u.S.Radius + 4) continue;
            if (d.LengthXY < u.S.Radius * 0.8 + 3 && d.Z < u.S.Tall + 1)
            {
                Crash("FLEW INTO THE " + u.S.Name, survivable: h.Speed < 20);
                return;
            }
        }
        double agl = Agl;
        if (agl > 20) return;
        foreach (var (at, tall) in Trees[TreeCell(h.Pos.X, h.Pos.Y)])
        {
            if (Math.Abs(at.X - h.Pos.X) < 6 && Math.Abs(at.Y - h.Pos.Y) < 6 && h.Pos.Z - 1 < at.Z + tall)
            {
                Crash("THE ROTOR HIT THE TREES", survivable: h.Speed < 25);
                return;
            }
        }
    }

    private void Crash(string why, bool survivable)
    {
        var h = Player;
        if (h.Crashed) return;
        h.Crashed = true;
        h.Stricken = true;
        h.Landed = true;
        h.Vel = V3.Zero;
        Blast(h.Pos, 1.6, true);
        Hear(Sfx.Crash);
        bool lived = Invulnerable || Dice.Chance(survivable ? 0.9 : 0.3);
        if (!lived) End(Outcome.Killed, why + " - KILLED IN ACTION");
        else if (Mission.Friendly(h.Pos)) End(Outcome.Rescued, why + " - RESCUED BY OUR TROOPS");
        else if (Dice.Chance(0.3)) End(Outcome.Rescued, why + " - EVADED AND RESCUED");
        else End(Outcome.Captured, why + " - CAPTURED");
    }

    private void End(Outcome o, string cause)
    {
        if (Outcome != Outcome.None) return;
        Outcome = o;
        Cause = cause;
        Say(cause, 6);
    }

    // ───────────────────────────── the mission's goals ─────────────────────────────

    public V3 WaypointAt(int w)
    {
        if (w == 2) return Mission.BaseAt;
        var site = w == 0 ? Mission.Primary : Mission.Secondary;
        if (!site.Moving) return site.At;
        // Intelligence tracks a column on the move.
        var live = Units.Where(u => u.Goal == w + 1 && !u.Dead).ToList();
        if (live.Count == 0) live = Units.Where(u => u.Goal == w + 1).ToList();
        return new V3(live.Average(u => u.Pos.X), live.Average(u => u.Pos.Y), 0);
    }

    public V3 WaypointAt() => WaypointAt(Waypoint);

    public string WaypointName => Waypoint switch { 0 => "PRIMARY", 1 => "SECONDARY", _ => "BASE" };

    private void Goals()
    {
        if (!PrimaryDone && Units.Any(u => u.Goal == 1) && Units.Where(u => u.Goal == 1).All(u => u.Dead))
        {
            PrimaryDone = true;
            Say("PRIMARY TARGET DESTROYED", 4);
            Hear(Sfx.Objective);
            if (Waypoint == 0) Waypoint = SecondaryDone ? 2 : 1;
        }
        if (!SecondaryDone && Units.Any(u => u.Goal == 2) && Units.Where(u => u.Goal == 2).All(u => u.Dead))
        {
            SecondaryDone = true;
            Say("SECONDARY TARGET DESTROYED", 4);
            Hear(Sfx.Objective);
            if (Waypoint == 1) Waypoint = PrimaryDone ? 2 : 0;
        }
        var h = Player;
        if (Outcome == Outcome.None && h.Landed && Flown && !h.Crashed)
        {
            if ((h.Pos - Mission.BaseAt).LengthXY < PadRadius * 2.5)
                End(Outcome.Home, "LANDED AT BASE");
            else if (h.Fuel <= 0)
                End(Mission.Friendly(h.Pos) ? Outcome.PickedUp : Outcome.Captured,
                    Mission.Friendly(h.Pos) ? "OUT OF FUEL - PICKED UP BY A TRUCK" : "OUT OF FUEL BEHIND THE LINES - CAPTURED");
        }
    }

    private void Warnings()
    {
        var h = Player;
        bool rwr = h.Has(Systems.Warning) && !h.Crashed;
        RadarTracked = rwr && Units.Any(u => u.Enemy && !u.Dead && u.S.Radar && u.Sees && u.Lock > 0.3);
        MissileInbound = rwr && Shots.Any(s => s.Threat && s.Decoy is null && !s.Lost);
        if (MissileInbound)
        {
            if ((_missileTone -= Step) <= 0) { _missileTone = 0.5; Hear(Sfx.MissileWarning); }
        }
        else _missileTone = 0;
        if (RadarTracked && !MissileInbound)
        {
            if ((_rwrTone -= Step) <= 0) { _rwrTone = 1.2; Hear(Sfx.RadarLock); }
        }
        else _rwrTone = 0;
    }

    /// <summary>The mission's points before the theatre's multiplier: kills, less our own side destroyed.</summary>
    public int KillPoints => Kills.Sum(k => k.Points);
}
