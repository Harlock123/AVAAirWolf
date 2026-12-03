namespace AVAAirWolf.Engine;

/// <summary>
/// The computer pilot: flies the demonstration, and lets the tests play whole missions. It flies through
/// <see cref="Controls"/> as a person would: lifts off, follows the ground to the target area, stands off and fires
/// Hellfires (rockets and the gun when they're gone), drops flares and chaff when a missile comes, and flies home
/// to land on the pad.
/// </summary>
public sealed class Autopilot
{
    public const double Cruise = 58, CruiseAgl = 45, LowAgl = 22;

    private int _tick;
    private Unit? _want;
    private double _strafe = 1, _strafeTime, _engaged;
    private bool _breakOff;
    private double _decoyGap;
    private readonly HashSet<Unit> _skip = [];

    public void Reset()
    {
        _tick = 0;
        _want = null;
        _engaged = 0;
        _skip.Clear();
    }

    /// <summary>What the pilot is after.</summary>
    public Unit? Want => _want;

    /// <summary>Where the pilot is headed: 0 primary, 1 secondary, 2 home.</summary>
    public int Goal { get; private set; }

    public Controls Decide(GameEngine g) => g.World is { } w ? Decide(w) : default;

    public Controls Decide(World w)
    {
        _tick++;
        var h = w.Player;
        if (w.Over || h.Crashed) return default;
        Goal = !w.PrimaryDone ? 0 : !w.SecondaryDone && Armed(h) && h.Fuel > 0.4 * h.FuelMax ? 1 : 2;
        if (!Armed(h) && h.Rounds < 100 || h.Fuel < 0.3 * h.FuelMax) Goal = 2;

        // Countermeasures in short bursts as a missile closes.
        bool flare = false, chaff = false;
        _decoyGap -= World.Step;
        foreach (var s in w.Shots)
        {
            if (!s.Threat || s.Decoy is not null || s.Lost) continue;
            if ((s.Pos - h.Pos).Length < 2200 && _decoyGap <= 0)
            {
                if (s.Kind == ShotKind.Heat) flare = true;
                else chaff = true;
            }
        }
        if (flare || chaff) _decoyGap = 1.1;

        if (Goal == 2) return Home(w) with { Flare = flare, Chaff = chaff };
        return Attack(w) with { Flare = flare, Chaff = chaff };
    }

    private static bool Armed(Heli h) => h.Hellfires > 0 || h.Rockets > 0 || h.Rounds > 300;

    // ───────────────────────────── going places ─────────────────────────────

    /// <summary>Flies toward a point at up to <paramref name="speed"/>, following the ground at <paramref name="agl"/>.</summary>
    private static Controls Toward(World w, V3 to, double speed, double agl, double? face = null)
    {
        var h = w.Player;
        var off = (to - h.Pos).WithZ(0);
        double dist = off.LengthXY;
        double want = Math.Min(speed, Math.Sqrt(2 * 2.2 * Math.Max(0, dist - 2)) + (dist > 2 ? 0.4 : 0));
        var vel = dist > 0.5 ? off.Norm * want : V3.Zero;
        double heading = face ?? (want > 12 ? Math.Atan2(vel.X, vel.Y) : h.Heading);
        return Steer(w, vel, heading, agl);
    }

    /// <summary>Works the cyclic, pedals and collective to fly at a velocity and heading, at a height over the ground.</summary>
    private static Controls Steer(World w, V3 vel, double heading, double agl)
    {
        var h = w.Player;
        var f = Angle.Ahead(h.Heading);
        var r = Angle.Right(h.Heading);
        double err = Angle.Wrap(heading - h.Heading);
        double speed = h.Speed;

        // Look ahead along the way we're going for rising ground.
        var dir = vel.LengthXY > 1 ? vel.Norm : f;
        double ahead = Math.Max(250, speed * 9);
        double ground = Math.Max(w.Land.Height(h.Pos), w.Land.HighestAlong(h.Pos, dir, ahead));
        double alt = ground + agl + Heli.SkidHeight;
        double climb = Math.Clamp((alt - h.Pos.Z) * 0.5, -7, 9);
        double lift = climb >= 0 ? climb / 9 : climb / 7;
        // Slow down for a climb the collective can't make in time.
        if (alt - h.Pos.Z > 35) vel = vel.LengthXY > 20 ? vel.Norm * 20 : vel;

        double dvF = vel.Dot(f) - h.Vel.Dot(f);
        double dvR = vel.Dot(r) - h.Vel.Dot(r);
        double pitch = Math.Clamp(dvF * 0.11, -1, 1);
        double roll = Math.Clamp(dvR * 0.09, -1, 1);
        double yaw = Math.Clamp(err * 2.2, -1, 1);
        // At speed, bank into the turn as well.
        if (speed > 20) roll = Math.Clamp(roll + err * 1.6, -1, 1);
        return new Controls(Pitch: pitch, Roll: roll, Yaw: yaw, Lift: lift);
    }

    private Controls Home(World w)
    {
        var h = w.Player;
        var pad = Mission.BaseAt;
        double d = (pad - h.Pos).LengthXY;
        if (h.Landed && d < World.PadRadius) return default;
        // Come in over the hangar and the tower, and let down only over the pad.
        if (d > 60) return Toward(w, pad, Cruise, d > 900 ? LowAgl : 25);
        var c = Toward(w, pad, 12, 25);
        // Over the pad and steady: let down.
        if (d < 8 && h.Speed < 2.5) c = c with { Lift = -1 };
        return c;
    }

    // ───────────────────────────── fighting ─────────────────────────────

    private Controls Attack(World w)
    {
        var h = w.Player;
        var site = w.WaypointAt(Goal);
        double d = (site - h.Pos).LengthXY;

        // Take off first.
        if (h.Landed) return new Controls(Lift: 1);
        if (w.Agl < 25 && (h.Pos - Mission.BaseAt).LengthXY < 400) return Steer(w, V3.Zero, h.Heading, CruiseAgl);

        // A Hellfire on its way: hold still and keep the laser on its target until it lands.
        if (w.Shots.FirstOrDefault(s => s.Mine && s.Kind == ShotKind.Hellfire && s.Target is { Dead: false } && h.Target == s.Target) is { } guiding)
        {
            var t = guiding.Target!;
            var hold = Steer(w, V3.Zero, Angle.Bearing(h.Pos, t.Pos), CruiseAgl);
            return hold with { Pick = 3, Lift = w.Agl < 25 ? hold.Lift : 0 };
        }

        var target = Choose(w, Goal);
        if (target is null)
        {
            _want = null;
            double face = Angle.Bearing(h.Pos, site);
            return Toward(w, site, d > 7000 ? Cruise : 30, LowAgl, d < 7000 ? face : null);
        }

        // Give up on something that can't be got at, and come back to it later.
        _engaged += World.Step;
        if (_engaged > 75) { _skip.Add(target); _want = null; _engaged = 0; }

        // Stand off and fight.
        var weapon = Pick(h, target, Spare(w, Goal));
        double range = (target.Centre - h.Pos).Length;
        double standoff = weapon switch
        {
            Weapon.Hellfire => 3400,
            Weapon.Stinger => 2500,
            // Rockets fall: hold off where they come down.
            Weapon.Rockets => w.RocketImpact() is { } imp ? Math.Clamp((imp - h.Pos).LengthXY, 600, 2400) : 1500,
            _ => 1100,
        };
        double bearing = Angle.Bearing(h.Pos, target.Pos);
        bool seen = w.Visible(target);
        V3 spot;
        double agl = CruiseAgl;
        if (!seen)
        {
            // Can't see it: close in, and climb a little to look over what's in the way.
            spot = target.Pos + (h.Pos - target.Pos).WithZ(0).Norm * Math.Max(600, range * 0.6);
            agl = Math.Min(140, w.Agl + 30);
        }
        else
        {
            // Hold off at the weapon's range, sliding sideways a little so we're not a sitting duck.
            if ((_strafeTime -= World.Step) <= 0) { _strafeTime = 6; _strafe = -_strafe; }
            var away = (h.Pos - target.Pos).WithZ(0).Norm;
            var side = new V3(away.Y, -away.X, 0) * (_strafe * 120);
            spot = target.Pos + away * Math.Min(standoff, Math.Max(standoff * 0.8, range)) + side;
        }
        if (weapon == Weapon.Rockets && seen)
        {
            // A rocket run: fly steadily at it with the nose a little down, fire as the sight crosses it, then
            // break off and come round again.
            var away = (h.Pos - target.Pos).WithZ(0).Norm;
            if (range < 330) _breakOff = true;
            if (_breakOff)
            {
                if (range > 1700) _breakOff = false;
                return Toward(w, target.Pos + away * 1900, 40, CruiseAgl) with { Pick = 2 };
            }
            var run = Steer(w, -away * 26, bearing, CruiseAgl) with { Pick = 2 };
            bool onIt = w.RocketImpact() is { } hit && (hit - target.Pos).LengthXY < 45;
            return run with { Fire = onIt && Math.Abs(Angle.Wrap(bearing - h.Heading)) < 0.1 };
        }
        var c = Toward(w, spot, 30, agl, bearing);
        c = c with { Pick = (int)weapon + 1 };

        // Lock it: the camera only steps through what's in view, nearest first.
        if (h.Target != target)
        {
            if (Math.Abs(Angle.Wrap(bearing - h.Heading)) < 0.9 && seen && _tick % 2 == 0) c = c with { Target = true };
            return c;
        }
        if (h.Selected != weapon || !seen) return c;
        bool facing = Math.Abs(Angle.Wrap(bearing - h.Heading)) < (weapon == Weapon.Stinger ? 0.6 : 0.9);
        bool inFlight = w.Shots.Any(s => s.Mine && s.Target == target && !s.Lost);
        bool fire = weapon switch
        {
            Weapon.Hellfire => facing && range < World.HellfireRange - 300 && !inFlight,
            Weapon.Stinger => facing && range < World.StingerRange - 300 && !inFlight,
            Weapon.Rockets => facing && w.RocketImpact() is { } p && (p - target.Pos).LengthXY < 40,
            _ => facing && range < World.GunRange,
        };
        return c with { Fire = fire };
    }

    /// <summary>The next thing to shoot: whatever is shooting at us first, then the objective.</summary>
    private Unit? Choose(World w, int goal)
    {
        var h = w.Player;
        if (_want is { Dead: false } keep && !_skip.Contains(keep) && w.Visible(keep) && (keep.Goal == goal + 1 || keep.Alert > 0)) return keep;
        if (_want is null || _want.Dead) _engaged = 0;
        Unit? best = null;
        double bestScore = double.MaxValue;
        foreach (var u in w.Units)
        {
            if (u.Dead || !u.Enemy || _skip.Contains(u)) continue;
            double d = (u.Pos - h.Pos).LengthXY;
            bool goalUnit = u.Goal == goal + 1 && d < 7500;
            bool threat = u.S.Arm is Arm.Flak or Arm.Sam or Arm.Manpad or Arm.Rotary && u.Sees && d < Math.Min(5000, u.S.Range * 1.1);
            if (!goalUnit && !threat) continue;
            if (u.S.Air && h.Stingers == 0 && d > 1800) continue;
            double score = d + (threat ? -3000 : 0);
            if (score < bestScore) { bestScore = score; best = u; }
        }
        if (best != _want) _engaged = 0;
        _want = best;
        if (best is null && _skip.Count > 0 && w.Units.Any(u => u.Goal == goal + 1 && !u.Dead)) _skip.Clear();
        return best;
    }

    /// <summary>Hellfires beyond those the objectives still need.</summary>
    private static int Spare(World w, int goal)
    {
        int need = 0;
        foreach (var u in w.Units)
            if (!u.Dead && u.Goal > goal) need += (int)Math.Ceiling(u.Hp / 14);
        return w.Player.Hellfires - need;
    }

    private static Weapon Pick(Heli h, Unit t, int spare)
    {
        if (t.S.Air) return h.Stingers > 0 ? Weapon.Stinger : Weapon.Gun;
        if (h.Hellfires > 0 && h.Has(Systems.Tads) && (t.Goal > 0 || spare > 0 || h.Rockets == 0 && h.Rounds < 200)) return Weapon.Hellfire;
        if (h.Rounds > 0 && h.Has(Systems.Gun) && (t.S.Armour >= 0.5 || h.Rockets == 0)) return Weapon.Gun;
        if (h.Rockets > 0) return Weapon.Rockets;
        return Weapon.Gun;
    }
}
