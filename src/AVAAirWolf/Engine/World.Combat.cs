namespace AVAAirWolf.Engine;

public sealed partial class World
{
    public const double ShellSpeed = 850, RocketSpeed = 600, HellfireSpeed = 380, StingerSpeed = 560;
    public const double HellfireRange = 8000, StingerRange = 5000, GunRange = 2500, LockRange = 9000;
    /// <summary>Below this height over the ground, radar can't pick the gunship out of the clutter.</summary>
    public const double RadarFloor = 25;

    private double _denyCool, _seeCool;

    // ───────────────────────────── the gunship's weapons ─────────────────────────────

    private void Arms(Controls c)
    {
        var h = Player;
        double dt = Step;
        h.GunCool -= dt;
        h.RocketCool -= dt;
        h.MissileCool -= dt;
        h.FlareCool -= dt;
        h.ChaffCool -= dt;
        _denyCool -= dt;

        if (c.Pick is >= 1 and <= 4 && c.Pick != _prev.Pick) Select((Weapon)(c.Pick - 1));
        if (Pressed(c.NextWeapon, _prev.NextWeapon))
        {
            for (int k = 1; k <= 4; k++)
            {
                var w = (Weapon)(((int)h.Selected + k) % 4);
                if (h.Count(w) > 0) { h.Selected = w; Hear(Sfx.Click); break; }
            }
        }
        if (Pressed(c.Target, _prev.Target)) NextTarget();
        if (Pressed(c.Waypoint, _prev.Waypoint))
        {
            Waypoint = (Waypoint + 1) % 3;
            Hear(Sfx.Click);
        }
        if (c.Flare && h.FlareCool <= 0) DropFlare();
        if (c.Chaff && h.ChaffCool <= 0) DropChaff();

        // The lock holds while the camera can see the target.
        if (h.Target is { } locked)
        {
            if (locked.Dead && locked.Wrecked > 1.5 || (locked.Pos - h.Pos).Length > LockRange * 1.1 || !h.Has(Systems.Tads))
                h.Target = null;
            else if ((_seeCool -= dt) <= 0)
            {
                _seeCool = 0.2;
                h.Unseen = Visible(locked) ? 0 : h.Unseen + 0.2;
                if (h.Unseen > 2.5) { h.Target = null; Say("TARGET LOST", 1.5); }
            }
        }

        if (!c.Fire || h.Crashed) return;
        switch (h.Selected)
        {
            case Weapon.Gun:
                if (h.GunCool > 0) break;
                if (h.Rounds <= 0 || !h.Has(Systems.Gun)) { Deny(h.Rounds <= 0 ? "GUN EMPTY" : "GUN DAMAGED"); break; }
                h.GunCool = 0.1;
                h.Rounds = Math.Max(0, h.Rounds - 6);
                FireGun();
                break;
            case Weapon.Rockets:
                if (h.RocketCool > 0) break;
                if (h.Rockets <= 0) { Deny("NO ROCKETS"); break; }
                h.RocketCool = 0.22;
                h.Rockets--;
                FireRocket();
                break;
            case Weapon.Hellfire:
            {
                if (h.MissileCool > 0) break;
                if (h.Hellfires <= 0) { Deny("NO HELLFIRES"); break; }
                if (!h.Has(Systems.Tads)) { Deny("TADS DAMAGED"); break; }
                if (h.Target is null || h.Target.Dead || h.Target.S.Air) AutoTarget(air: false);
                var t = h.Target;
                if (t is null || t.Dead || t.S.Air) { Deny("NO TARGET"); break; }
                double d = (t.Centre - h.Pos).Length;
                if (d > HellfireRange) { Deny("OUT OF RANGE"); break; }
                if (h.Unseen > 0) { Deny("NO LINE OF SIGHT"); break; }
                h.MissileCool = 1.0;
                h.Hellfires--;
                Launch(ShotKind.Hellfire, t, HellfireSpeed, 30);
                Hear(Sfx.Hellfire);
                break;
            }
            case Weapon.Stinger:
            {
                if (h.MissileCool > 0) break;
                if (h.Stingers <= 0) { Deny("NO STINGERS"); break; }
                if (h.Target is null || h.Target.Dead || !h.Target.S.Air) AutoTarget(air: true);
                var t = h.Target;
                if (t is null || t.Dead || !t.S.Air) { Deny("NO AIR TARGET"); break; }
                var to = t.Centre - h.Pos;
                if (to.Length > StingerRange) { Deny("OUT OF RANGE"); break; }
                if (Math.Abs(Angle.Wrap(Angle.Bearing(h.Pos, t.Pos) - h.Heading)) > 0.8) { Deny("TURN TO THE TARGET"); break; }
                h.MissileCool = 1.0;
                h.Stingers--;
                Launch(ShotKind.Stinger, t, StingerSpeed, 15);
                Hear(Sfx.Stinger);
                break;
            }
        }
    }

    private void Select(Weapon w)
    {
        if (Player.Count(w) <= 0) { Deny("NONE LEFT"); return; }
        Player.Selected = w;
        Hear(Sfx.Click);
    }

    private void Deny(string why)
    {
        if (_denyCool > 0) return;
        _denyCool = 0.6;
        Say(why, 1.2);
        Hear(Sfx.Deny);
    }

    /// <summary>The camera's eye: the nose turret under the front cockpit.</summary>
    public V3 Eye => Player.Pos + new V3(0, 0, -0.6);

    /// <summary>Whether the targeting camera can see a unit.</summary>
    public bool Visible(Unit u) => Land.Clear(Eye, u.Centre + new V3(0, 0, 1), 0.5);

    /// <summary>The units the camera could lock: in front, in range and in sight, nearest first.</summary>
    public List<Unit> Lockable(bool? air = null)
    {
        var h = Player;
        var list = new List<(Unit U, double D)>();
        foreach (var u in Units)
        {
            if (u.Dead || u.Kind is Kind.Pad or Kind.Hangar or Kind.Tower) continue;
            if (air is { } a && u.S.Air != a) continue;
            var to = u.Centre - h.Pos;
            double d = to.Length;
            if (d > LockRange) continue;
            if (Math.Abs(Angle.Wrap(Angle.Bearing(h.Pos, u.Pos) - h.Heading)) > 1.05) continue;
            if (!Visible(u)) continue;
            list.Add((u, d));
        }
        return list.OrderBy(p => p.D).Select(p => p.U).ToList();
    }

    public void NextTarget()
    {
        var h = Player;
        if (!h.Has(Systems.Tads)) { Deny("TADS DAMAGED"); return; }
        var list = Lockable();
        if (list.Count == 0) { h.Target = null; Deny("NO TARGETS IN VIEW"); return; }
        int at = h.Target is null ? -1 : list.IndexOf(h.Target);
        h.Target = list[(at + 1) % list.Count];
        h.Unseen = 0;
        Hear(Sfx.Lock);
    }

    /// <summary>Locks the nearest enemy in view when a guided weapon is fired with nothing locked.</summary>
    private void AutoTarget(bool air)
    {
        var u = Lockable(air).FirstOrDefault(u => u.Enemy);
        if (u is null) return;
        Player.Target = u;
        Player.Unseen = 0;
        Hear(Sfx.Lock);
    }

    /// <summary>A random direction within a cone about <paramref name="dir"/> (spread in radians, roughly normal).</summary>
    private V3 Scatter(V3 dir, double spread)
    {
        var side = dir.Cross(V3.Up).Norm;
        if (side.Length < 0.5) side = new V3(1, 0, 0);
        var up = side.Cross(dir).Norm;
        double a = (Dice.Next() + Dice.Next() - 1) * spread, b = (Dice.Next() + Dice.Next() - 1) * spread;
        return (dir + side * a + up * b).Norm;
    }

    /// <summary>The 30 mm gun is slaved to the camera: with a target in its arc it leads it; otherwise it fires along the nose.</summary>
    public V3 GunAim()
    {
        var h = Player;
        var muzzle = h.Pos + new V3(0, 0, -1.6);
        if (h.Target is { Dead: false } t && h.Unseen == 0 && h.Has(Systems.Tads))
        {
            var to = t.Centre - muzzle;
            double d = to.Length;
            if (d < GunRange * 1.2 && Math.Abs(Angle.Wrap(Angle.Bearing(h.Pos, t.Pos) - h.Heading)) < 1.5)
            {
                double tof = d / ShellSpeed;
                var aim = t.Centre + (t.Vel - h.Vel) * tof + new V3(0, 0, 0.5 * G * tof * tof);
                return (aim - muzzle).Norm;
            }
        }
        return h.Nose;
    }

    private void FireGun()
    {
        var h = Player;
        var dir = Scatter(GunAim(), 0.006 + h.Speed * 0.00006);
        Shots.Add(new Shot { Kind = ShotKind.Shell, Mine = true, Pos = h.Pos + new V3(0, 0, -1.6) + dir * 4, Vel = dir * ShellSpeed + h.Vel, Life = 3.2 });
        Hear(Sfx.Gun);
        Alarm(h.Pos, 2500);
    }

    private void FireRocket()
    {
        var h = Player;
        var r = Angle.Right(h.Heading) * (h.RocketSide++ % 2 == 0 ? -2.2 : 2.2);
        var dir = Scatter(h.Nose, 0.008);
        Shots.Add(new Shot { Kind = ShotKind.Rocket, Mine = true, Pos = h.Pos + r + new V3(0, 0, -1) + dir * 3, Vel = dir * RocketSpeed + h.Vel, Life = 7 });
        Hear(Sfx.Rocket);
        Alarm(h.Pos, 3000);
    }

    private void Launch(ShotKind kind, Unit t, double speed, double loft)
    {
        var h = Player;
        var r = Angle.Right(h.Heading) * (h.RocketSide++ % 2 == 0 ? -2.6 : 2.6);
        var dir = (h.Nose + new V3(0, 0, loft / 300)).Norm;
        Shots.Add(new Shot { Kind = kind, Mine = true, Target = t, Pos = h.Pos + r + new V3(0, 0, -1), Vel = dir * speed * 0.5 + h.Vel, Life = kind == ShotKind.Stinger ? 12 : 26 });
    }

    /// <summary>The point on the ground where a rocket fired now would land (for the sight), or null if it wouldn't.</summary>
    public V3? RocketImpact()
    {
        var h = Player;
        var p = h.Pos + new V3(0, 0, -1);
        var v = h.Nose * RocketSpeed + h.Vel;
        double above = p.Z - Land.Height(p);
        for (int i = 0; i < 300; i++)
        {
            var next = p + v * 0.02;
            v += new V3(0, 0, -G * 0.02);
            double now = next.Z - Land.Height(next);
            // Where between the two samples it crossed the ground.
            if (now <= 0) return p + (next - p) * (above / Math.Max(1e-6, above - now));
            p = next;
            above = now;
        }
        return null;
    }

    private void DropFlare()
    {
        var h = Player;
        if (h.Flares <= 0) { Deny("NO FLARES"); h.FlareCool = 0.5; return; }
        h.Flares--;
        h.FlareCool = 0.45;
        var d = new Decoy { Flare = true, Pos = h.Pos + new V3(0, 0, -2), Vel = h.Vel * 0.4 + new V3(Dice.Range(-8, 8), Dice.Range(-8, 8), -6) };
        Decoys.Add(d);
        Hear(Sfx.Flare);
        foreach (var s in Shots)
            if (s.Kind == ShotKind.Heat && s.Decoy is null && !s.Lost && (s.Pos - h.Pos).Length < 4500 && Dice.Chance(0.72 / Math.Sqrt(Theatre.Skill)))
                s.Decoy = d;
    }

    private void DropChaff()
    {
        var h = Player;
        if (h.Chaff <= 0) { Deny("NO CHAFF"); h.ChaffCool = 0.5; return; }
        h.Chaff--;
        h.ChaffCool = 0.45;
        var d = new Decoy { Flare = false, Pos = h.Pos + new V3(0, 0, -1), Vel = h.Vel * 0.2 };
        Decoys.Add(d);
        Hear(Sfx.Chaff);
        foreach (var s in Shots)
            if (s.Kind == ShotKind.Sam && s.Decoy is null && !s.Lost && Dice.Chance(0.7 / Math.Sqrt(Theatre.Skill)))
                s.Decoy = d;
        // The cloud also breaks radar locks still building.
        foreach (var u in Units)
            if (u.Enemy && u.S.Radar && u.Lock > 0 && Dice.Chance(0.5)) u.Lock = 0;
    }

    // ───────────────────────────── the enemy ─────────────────────────────

    /// <summary>Gunfire is heard: enemy units within <paramref name="range"/> are put on the alert.</summary>
    private void Alarm(V3 at, double range)
    {
        foreach (var u in Units)
            if (u.Enemy && !u.Dead && Math.Abs(u.Pos.X - at.X) < range && Math.Abs(u.Pos.Y - at.Y) < range)
                u.Alert = Math.Max(u.Alert, 12);
    }

    private void Enemy()
    {
        double dt = Step;
        var h = Player;
        foreach (var u in Units)
        {
            if (u.Dead)
            {
                u.Wrecked += dt;
                if (u.S.Air && u.Pos.Z > Land.Height(u.Pos) + 0.5)
                {
                    // A gunship shot down falls, burning.
                    u.Vel += new V3(0, 0, -G * dt);
                    u.Pos += u.Vel * dt;
                    u.Heading += dt * 3;
                    if (u.Pos.Z <= Land.Height(u.Pos) + 0.5)
                    {
                        u.Pos = u.Pos.WithZ(Land.Height(u.Pos));
                        Blast(u.Pos, 1.3, true);
                        Hear(Sfx.Explode);
                    }
                }
                continue;
            }
            if (u.Route is { } route) Drive(u, route, dt);
            if (u.Kind == Kind.Hind) Hover(u, dt);
            if (!u.Enemy) continue;
            u.Alert -= dt;
            u.Cool -= dt;
            if ((u.Look -= dt) <= 0)
            {
                u.Look = 0.25 + u.Id % 7 * 0.01;
                Sense(u);
            }
            if (u.S.Radar)
                u.Lock = u.Sees ? u.Lock + dt : Math.Max(0, u.Lock - dt * 2);
            if (Theatre.Live && !h.Crashed) Shoot(u, dt);
        }
    }

    private void Drive(Unit u, V3[] route, double dt)
    {
        var to = route[u.Leg] - u.Pos;
        to = to.WithZ(0);
        if (to.LengthXY < 25) { u.Leg = 1 - u.Leg; return; }
        var dir = to.Norm;
        // Don't drive into the water.
        var next = u.Pos + dir * (u.Speed * dt);
        if (Land.Height(next) <= 1.0) { u.Leg = 1 - u.Leg; return; }
        u.Heading = Angle.Bearing(u.Pos, route[u.Leg]);
        u.Vel = dir * u.Speed;
        u.Pos = next.WithZ(Land.Height(next));
    }

    /// <summary>An enemy gunship: patrols until it hears of the player, then closes to gun range.</summary>
    private void Hover(Unit u, double dt)
    {
        var h = Player;
        bool hunting = u.Alert > 0 && !h.Crashed;
        V3 goal;
        double speedWanted;
        if (hunting)
        {
            var away = (u.Pos - h.Pos).WithZ(0);
            double d = away.LengthXY;
            goal = h.Pos + away.Norm * Math.Min(d, 1000);
            speedWanted = d > 1500 ? 62 : 25;
        }
        else
        {
            if ((u.Goto - u.Pos).LengthXY < 300) u.Goto = new V3(Dice.Range(2000, 14000), Dice.Range(Mission.Front(u.Pos.X) + 2500, 15000), 0);
            goal = u.Goto;
            speedWanted = 35;
        }
        var to = (goal - u.Pos).WithZ(0);
        var want = to.LengthXY > 5 ? to.Norm * Math.Min(speedWanted, to.LengthXY * 0.25) : V3.Zero;
        var dv = want - u.Vel.WithZ(0);
        double acc = 7 * dt;
        if (dv.Length > acc) dv = dv.Norm * acc;
        u.Vel = new V3(u.Vel.X + dv.X, u.Vel.Y + dv.Y, 0);
        double ground = Math.Max(Land.Height(u.Pos), Land.HighestAlong(u.Pos, u.Vel.Norm, 500));
        double alt = Angle.Approach(u.Pos.Z, ground + u.Cruise, 9 * dt);
        u.Pos = new V3(u.Pos.X + u.Vel.X * dt, u.Pos.Y + u.Vel.Y * dt, alt);
        // It faces where it's going, or the player when it's fighting.
        double face = hunting && to.LengthXY < 1600 ? Angle.Bearing(u.Pos, h.Pos) : u.Vel.LengthXY > 3 ? Math.Atan2(u.Vel.X, u.Vel.Y) : u.Heading;
        double turn = Angle.Wrap(face - u.Heading);
        u.Heading = Angle.Wrap(u.Heading + Math.Clamp(turn, -0.9 * dt, 0.9 * dt));
    }

    /// <summary>Whether a unit can see (or track on radar) the gunship.</summary>
    private void Sense(Unit u)
    {
        var h = Player;
        u.Sees = false;
        if (h.Crashed || u.S.Sight <= 0) return;
        var eye = u.Centre + new V3(0, 0, 2);
        double d = (h.Pos - eye).Length;
        double sight = u.S.Sight * (Night && !u.S.Radar ? 0.6 : 1) * (u.Alert > 0 ? 1.15 : 1);
        if (d > sight) return;
        // Radar can't pick the gunship out of the ground clutter when it hugs the earth.
        if (u.S.Radar && Agl < RadarFloor) return;
        if (!Land.Clear(eye, h.Pos, 0.5)) return;
        u.Sees = true;
        u.Alert = Math.Max(u.Alert, 15);
        u.Goto = h.Pos;
        if (u.Kind == Kind.Radar)
        {
            // The station passes the track to the batteries around it.
            foreach (var o in Units)
                if (o.Enemy && !o.Dead && o != u && (o.Pos - u.Pos).LengthXY < 6000)
                    o.Alert = Math.Max(o.Alert, 15);
        }
    }

    private void Shoot(Unit u, double dt)
    {
        var h = Player;
        var eye = u.Centre + new V3(0, 0, 1.5);
        double d = (h.Pos - eye).Length;
        double skill = Theatre.Skill;
        // A burst under way.
        if (u.Burst > 0)
        {
            if ((u.BurstGap -= dt) > 0) return;
            u.Burst--;
            switch (u.S.Arm)
            {
                case Arm.Gun:
                    u.BurstGap = 0.12;
                    Fire(u, ShotKind.Bullet, 700, 0.026 / skill, 3);
                    break;
                case Arm.Flak:
                    u.BurstGap = 0.09;
                    Fire(u, ShotKind.Flak, 1000, 0.014 / skill, 3.4, fuse: d / 1000);
                    break;
                case Arm.Rotary:
                    u.BurstGap = 0.08;
                    Fire(u, ShotKind.Bullet, 800, 0.022 / skill, 2.6);
                    break;
            }
            return;
        }
        if (!u.Sees || u.Cool > 0 || d > u.S.Range) return;
        switch (u.S.Arm)
        {
            case Arm.Gun:
                if (d > 1400) return;
                u.Burst = 4;
                u.Cool = 4 / skill;
                Hear(Sfx.EnemyGun);
                break;
            case Arm.Cannon:
                if (Agl > 100 || d > 1800) return;
                u.Cool = 9 / skill;
                Fire(u, ShotKind.TankRound, 900, 0.01 / skill, 6);
                Hear(Sfx.TankFire);
                break;
            case Arm.Flak:
                if (u.Lock < 1.2) return;
                u.Burst = 6;
                u.Cool = 3.0 / skill;
                Hear(Sfx.Flak);
                break;
            case Arm.Sam:
                if (u.Lock < 3 || u.Missiles <= 0 || Shots.Any(s => s.From == u)) return;
                u.Missiles--;
                u.Cool = 10 / skill;
                EnemyMissile(u, ShotKind.Sam, 300, 22);
                Hear(Sfx.SamLaunch);
                break;
            case Arm.Manpad:
                if (u.Missiles <= 0) return;
                u.Missiles--;
                u.Cool = 14 / skill;
                EnemyMissile(u, ShotKind.Heat, 220, 10);
                Hear(Sfx.SamLaunch);
                break;
            case Arm.Rotary:
            {
                double off = Math.Abs(Angle.Wrap(Angle.Bearing(u.Pos, h.Pos) - u.Heading));
                if (off > 0.45) return;
                if (u.Missiles > 0 && d > 1200 && Dice.Chance(0.35))
                {
                    u.Missiles--;
                    u.Cool = 9 / skill;
                    EnemyMissile(u, ShotKind.Heat, 300, 9);
                    Hear(Sfx.SamLaunch);
                }
                else
                {
                    u.Burst = 6;
                    u.Cool = 4.2 / skill;
                    Hear(Sfx.EnemyGun);
                }
                break;
            }
        }
    }

    private void Fire(Unit u, ShotKind kind, double speed, double spread, double life, double fuse = 0)
    {
        var h = Player;
        var from = u.Centre + new V3(0, 0, 1.5);
        double tof = (h.Pos - from).Length / speed;
        var aim = h.Pos + h.Vel * tof + new V3(0, 0, 0.5 * G * tof * tof * (kind == ShotKind.Flak ? 0.3 : 1));
        // Faster targets are harder to hit.
        var dir = Scatter((aim - from).Norm, spread * (1 + h.Speed / 45));
        Shots.Add(new Shot { Kind = kind, Pos = from, Vel = dir * speed, Life = fuse > 0 ? fuse + Dice.Range(-0.12, 0.12) : life, From = u });
    }

    private void EnemyMissile(Unit u, ShotKind kind, double speed, double up)
    {
        var dir = ((Player.Pos - u.Centre).Norm + new V3(0, 0, 0.3)).Norm;
        Shots.Add(new Shot { Kind = kind, Pos = u.Centre + new V3(0, 0, 2), Vel = dir * speed + new V3(0, 0, up), Life = kind == ShotKind.Sam ? 20 : 11, From = u });
    }

    // ───────────────────────────── rounds and missiles in flight ─────────────────────────────

    private void Fly(List<Shot> shots)
    {
        double dt = Step;
        var h = Player;
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            var s = shots[i];
            s.Age += dt;
            if (s.Guided) Guide(s, dt);
            else if (s.Kind is ShotKind.Rocket or ShotKind.Shell or ShotKind.TankRound or ShotKind.Bullet)
                s.Vel += new V3(0, 0, -G * dt);
            var from = s.Pos;
            s.Pos += s.Vel * dt;
            if (s.Guided && (int)(s.Age * 30) != (int)((s.Age - dt) * 30))
                Puffs.Add(new Puff { Kind = Fx.Smoke, Pos = from, Vel = new V3(0, 0, 0.8), Life = s.Mine ? 1.8 : 2.6, Size = 1.2, Grow = 2.2 });
            if (Strike(s, from) || s.Age > s.Life)
            {
                if (s.Age > s.Life)
                {
                    if (s.Kind == ShotKind.Flak) FlakBurst(s.Pos);
                    else if (s.Guided) Puffs.Add(new Puff { Kind = Fx.Fire, Pos = s.Pos, Life = 0.5, Size = 3, Grow = 8 });
                }
                shots.RemoveAt(i);
            }
        }
        for (int i = Decoys.Count - 1; i >= 0; i--)
        {
            var d = Decoys[i];
            d.Age += dt;
            d.Vel = d.Flare ? new V3(d.Vel.X * 0.98, d.Vel.Y * 0.98, d.Vel.Z - G * 0.4 * dt) : d.Vel * 0.95 + new V3(0, 0, -0.8 * dt);
            d.Pos += d.Vel * dt;
            if (d.Flare && (int)(d.Age * 20) != (int)((d.Age - dt) * 20))
                Puffs.Add(new Puff { Kind = Fx.Smoke, Pos = d.Pos, Life = 1.4, Size = 1, Grow = 2 });
            if (d.Age > (d.Flare ? 5 : 8))
            {
                foreach (var s in shots) if (s.Decoy == d) { s.Decoy = null; s.Lost = true; }
                Decoys.RemoveAt(i);
            }
        }
    }

    private void Guide(Shot s, double dt)
    {
        var h = Player;
        double speed, turn;
        V3 aim, aimVel;
        switch (s.Kind)
        {
            case ShotKind.Hellfire:
            {
                speed = HellfireSpeed;
                turn = 1.1;
                var t = s.Target!;
                // Laser-guided: the gunship must keep the target in its camera.
                bool lit = h.Target == t && h.Unseen == 0 && h.Has(Systems.Tads) && !h.Crashed;
                if (!lit) { s.Lost = true; break; }
                s.Lost = false;
                aim = t.Centre;
                aimVel = t.Vel;
                double d = (aim - s.Pos).LengthXY;
                // Loft: fly high, then come down on the target.
                if (d > 900) aim += new V3(0, 0, Math.Min(140, d * 0.06));
                Steer(s, aim, aimVel, speed, turn, dt);
                return;
            }
            case ShotKind.Stinger:
            {
                speed = StingerSpeed;
                turn = 2.4;
                var t = s.Target!;
                if (t.Dead) { s.Lost = true; break; }
                Steer(s, t.Centre, t.Vel, speed, turn, dt);
                return;
            }
            case ShotKind.Sam or ShotKind.Heat:
            {
                speed = s.Kind == ShotKind.Sam ? 430 : 380;
                turn = (s.Kind == ShotKind.Sam ? 0.9 : 1.25) * Theatre.Skill;
                if (s.Decoy is { } d) { Steer(s, d.Pos, d.Vel, speed, turn, dt); return; }
                if (s.Lost || h.Crashed) break;
                // A radar missile is steered by its launcher's radar, which must still see the gunship; a heat seeker
                // must see it itself.
                if ((int)(s.Age * 5) != (int)((s.Age - dt) * 5))
                {
                    bool sees = s.Kind == ShotKind.Sam
                        ? s.From is { Dead: false } f && f.Sees
                        : Land.Clear(s.Pos, h.Pos, 0.5) && (h.Pos - s.Pos).Dot(s.Vel) > 0;
                    if (!sees) { s.Lost = true; break; }
                }
                Steer(s, h.Pos, h.Vel, speed, turn, dt);
                return;
            }
            default:
                return;
        }
        // Unguided: it flies on, under power, and starts to fall.
        s.Vel += new V3(0, 0, -G * 0.5 * dt);
    }

    private static void Steer(Shot s, V3 aim, V3 aimVel, double speed, double turn, double dt)
    {
        var cur = s.Vel.Norm;
        double dist = (aim - s.Pos).Length;
        var want = (aim + aimVel * Math.Min(3, dist / speed) - s.Pos).Norm;
        double ang = Math.Acos(Math.Clamp(cur.Dot(want), -1, 1));
        var dir = ang < 1e-6 ? want : (cur * (1 - Math.Min(1, turn * dt / ang)) + want * Math.Min(1, turn * dt / ang)).Norm;
        double v = Math.Min(speed, s.Vel.Length + speed * 1.5 * dt);
        s.Vel = dir * v;
    }

    /// <summary>Whether a round or missile hit something on this step (and deals with it if so).</summary>
    private bool Strike(Shot s, V3 from)
    {
        var to = s.Pos;
        var h = Player;
        if (!s.Mine)
        {
            if (!h.Crashed)
            {
                double near = Closest(from, to, h.Pos);
                double fuse = s.Kind switch { ShotKind.Sam => 12, ShotKind.Heat => 9, ShotKind.Flak => 11, ShotKind.TankRound => 5, _ => 4.5 };
                if (near < fuse && s.Decoy is null)
                {
                    switch (s.Kind)
                    {
                        case ShotKind.Sam: Blast(s.Pos, 0.8, false); Damage(32, "A RADAR MISSILE", 0.7); break;
                        case ShotKind.Heat: Blast(s.Pos, 0.6, false); Damage(30, "A HEAT-SEEKING MISSILE", 0.6); break;
                        case ShotKind.Flak: FlakBurst(s.Pos); Damage(6 * (1 - near / 14), "FLAK", 0.25); break;
                        case ShotKind.TankRound: Damage(18, "A TANK ROUND", 0.5); break;
                        default: Damage(2.5, s.From?.Kind == Kind.Hind ? "A GUNSHIP'S GUN" : "GROUND FIRE", 0.12); break;
                    }
                    return true;
                }
            }
            if (s.Decoy is { } d && (s.Pos - d.Pos).Length < 25)
            {
                Puffs.Add(new Puff { Kind = Fx.Fire, Pos = s.Pos, Life = 0.6, Size = 4, Grow = 10 });
                return true;
            }
            if (to.Z <= Land.Height(to))
            {
                Ground(s, to);
                return true;
            }
            return false;
        }

        // The player's: anything it passes close enough to.
        foreach (var u in Units)
        {
            if (u.Dead && !u.S.Building) continue;
            if (u.Kind is Kind.Pad) continue;
            // A ruin is only a third the height it was.
            if (u.Dead && to.Z - u.Pos.Z > u.S.Tall * 0.35) continue;
            if (Math.Abs(u.Pos.X - to.X) > 40 || Math.Abs(u.Pos.Y - to.Y) > 40) continue;
            double r = u.S.Radius * (u.S.Building ? 0.9 : 0.75) + (s.Guided ? 3 : 0);
            if (Closest(from, to, u.Centre) > r) continue;
            if (u.Dead) { Ground(s, to); return true; }
            switch (s.Kind)
            {
                case ShotKind.Shell:
                    Spark(to);
                    Hit(u, 0.7 * u.S.Armour);
                    break;
                case ShotKind.Rocket:
                    Blast(to, 0.5, false);
                    Hit(u, 4 * Math.Max(0.5, u.S.Armour));
                    Splash(to, 18, 2.5, u);
                    Hear(Sfx.Explode);
                    break;
                case ShotKind.Hellfire:
                    Blast(to, 0.8, false);
                    Hit(u, 14);
                    Splash(to, 15, 3, u);
                    Hear(Sfx.Explode);
                    break;
                case ShotKind.Stinger:
                    Blast(to, 0.6, false);
                    Hit(u, u.S.Air ? 12 : 3);
                    Hear(Sfx.Explode);
                    break;
            }
            return true;
        }
        if (to.Z <= Land.Height(to))
        {
            Ground(s, to);
            return true;
        }
        return false;
    }

    private void Ground(Shot s, V3 at)
    {
        bool wet = Land.Water(at.X, at.Y);
        switch (s.Kind)
        {
            case ShotKind.Shell or ShotKind.Bullet:
                Puffs.Add(new Puff { Kind = wet ? Fx.Splash : Fx.Dust, Pos = at, Vel = new V3(0, 0, 3), Life = 0.7, Size = 1.2, Grow = 2.5 });
                break;
            default:
                Blast(at, s.Kind is ShotKind.Rocket or ShotKind.TankRound ? 0.45 : 0.7, false);
                if (s.Mine) Splash(at, s.Kind == ShotKind.Rocket ? 18 : 15, s.Kind == ShotKind.Rocket ? 2.5 : 5, null);
                if (s.Mine) Hear(Sfx.Explode);
                break;
        }
    }

    private void Splash(V3 at, double radius, double damage, Unit? not)
    {
        foreach (var u in Units)
        {
            if (u == not || u.Dead || u.S.Air) continue;
            double d = (u.Centre - at).Length - u.S.Radius * 0.5;
            if (d < radius) Hit(u, damage * (1 - Math.Max(0, d) / radius) * Math.Max(0.4, u.S.Armour));
        }
    }

    private static double Closest(V3 a, V3 b, V3 p)
    {
        var ab = b - a;
        double len2 = ab.Dot(ab);
        double t = len2 < 1e-9 ? 0 : Math.Clamp((p - a).Dot(ab) / len2, 0, 1);
        return (a + ab * t - p).Length;
    }

    // ───────────────────────────── damage ─────────────────────────────

    private void Hit(Unit u, double damage)
    {
        if (u.Dead || u.S.Hp >= 999) return;
        u.Hp -= damage;
        u.Alert = Math.Max(u.Alert, 20);
        if (u.Hp > 0) return;
        u.Wrecked = 0;
        u.Vel = u.S.Air ? u.Vel * 0.5 : V3.Zero;
        u.Route = null;
        bool big = u.S.Building || u.Kind is Kind.FlakTrack or Kind.SamLauncher;
        Blast(u.Centre, u.Kind is Kind.AmmoDump or Kind.Depot ? 2.2 : big ? 1.4 : 1.0, true);
        Hear(big ? Sfx.BigExplode : Sfx.Explode);
        int points = u.Enemy ? u.S.Points : -500;
        Kills.Add(new Kill(u.Kind, u.Side, u.Goal, points));
        if (!u.Enemy) Say("THAT WAS ONE OF OURS!", 3);
        else if (u.Goal == 0) Say(u.S.Name + " DESTROYED", 1.6);
        if (Player.Target == u) Player.Unseen = 0;
        Alarm(u.Pos, 3000);
    }

    private void Damage(double amount, string by, double systems)
    {
        var h = Player;
        if (h.Crashed) return;
        Hear(Sfx.Hit);
        if (Invulnerable || !Theatre.Live) return;
        Taken[by] = Taken.GetValueOrDefault(by) + amount;
        h.Hp -= amount;
        if (h.Hp < MaxHpWound) Wounded = true;
        if (h.Hp <= 0)
        {
            if (!h.Stricken)
            {
                h.Stricken = true;
                Say("HIT BY " + by + " - GOING DOWN", 4);
                Hear(Sfx.Alarm);
            }
            return;
        }
        if (Dice.Chance(systems))
        {
            var options = new[] { Systems.Engine, Systems.Tads, Systems.Gun, Systems.Fuel, Systems.Warning }.Where(s => h.Has(s)).ToArray();
            if (options.Length > 0)
            {
                var broke = options[Dice.Next(options.Length)];
                h.Broken |= broke;
                if (broke == Systems.Tads) h.Target = null;
                Say(broke switch
                {
                    Systems.Engine => "ENGINE DAMAGED",
                    Systems.Tads => "TARGETING CAMERA DAMAGED",
                    Systems.Gun => "GUN DAMAGED",
                    Systems.Fuel => "FUEL TANK HOLED",
                    _ => "WARNING RECEIVER DAMAGED",
                }, 3);
                Hear(Sfx.Alarm);
                return;
            }
        }
        Say("HIT BY " + by, 1.6);
    }

    private const double MaxHpWound = 40;

    /// <summary>The damage taken this mission, by what did it.</summary>
    public Dictionary<string, double> Taken { get; } = [];

    // ───────────────────────────── fire and smoke ─────────────────────────────

    private void Blast(V3 at, double size, bool lasting)
    {
        Puffs.Add(new Puff { Kind = Fx.Flash, Pos = at, Life = 0.25, Size = 7 * size, Grow = 30 * size });
        int n = (int)(6 * size) + 2;
        for (int i = 0; i < n; i++)
        {
            var v = new V3(Dice.Range(-1, 1), Dice.Range(-1, 1), Dice.Range(0.2, 1.4)) * (9 * size);
            Puffs.Add(new Puff { Kind = Fx.Fire, Pos = at, Vel = v, Life = Dice.Range(0.5, 1.1), Size = 2.5 * size, Grow = 7 * size });
        }
        for (int i = 0; i < n; i++)
        {
            var v = new V3(Dice.Range(-1, 1), Dice.Range(-1, 1), Dice.Range(0.5, 1.5)) * (4 * size);
            Puffs.Add(new Puff { Kind = Fx.Smoke, Pos = at, Vel = v, Life = Dice.Range(1.5, 3) * (lasting ? 1.5 : 1), Size = 3 * size, Grow = 5 * size });
        }
    }

    private void FlakBurst(V3 at)
    {
        Puffs.Add(new Puff { Kind = Fx.Fire, Pos = at, Life = 0.2, Size = 3, Grow = 10 });
        Puffs.Add(new Puff { Kind = Fx.Smoke, Pos = at, Vel = new V3(0, 0, 0.3), Life = 2.5, Size = 3, Grow = 3 });
    }

    private void Spark(V3 at) =>
        Puffs.Add(new Puff { Kind = Fx.Spark, Pos = at, Life = 0.25, Size = 1.5, Grow = 4 });

    private double _smokeTick;

    private void Smoke()
    {
        double dt = Step;
        for (int i = Puffs.Count - 1; i >= 0; i--)
        {
            var p = Puffs[i];
            p.Age += dt;
            if (p.Age >= p.Life) { Puffs.RemoveAt(i); continue; }
            p.Pos += p.Vel * dt;
            p.Vel = p.Kind == Fx.Smoke ? p.Vel * 0.985 + new V3(0.6 * dt, 0.3 * dt, 0.8 * dt) : p.Vel * 0.96 + new V3(0, 0, -2 * dt);
            p.Size += p.Grow * dt;
        }
        // Wrecks burn, then smoulder.
        if ((_smokeTick -= dt) > 0) return;
        _smokeTick = 0.2;
        var h = Player;
        foreach (var u in Units)
        {
            if (!u.Dead || u.Wrecked > 50 || u.S.Air && u.Pos.Z > Land.Height(u.Pos) + 1) continue;
            if (Math.Abs(u.Pos.X - h.Pos.X) > 7000 || Math.Abs(u.Pos.Y - h.Pos.Y) > 7000) continue;
            double heat = Math.Clamp(1 - u.Wrecked / 50, 0.2, 1);
            if (u.Wrecked < 15) Puffs.Add(new Puff { Kind = Fx.Fire, Pos = u.Pos + new V3(Dice.Range(-2, 2), Dice.Range(-2, 2), 1), Vel = new V3(0, 0, 3), Life = 0.6, Size = 2 * (u.S.Building ? 2 : 1), Grow = 2 });
            Puffs.Add(new Puff { Kind = Fx.Smoke, Pos = u.Pos + new V3(0, 0, u.S.Tall), Vel = new V3(0, 0, 5 * heat), Life = 5 * heat, Size = 2.5 * (u.S.Building ? 1.8 : 1), Grow = 3.5 });
        }
        if (Puffs.Count > 900) Puffs.RemoveRange(0, Puffs.Count - 900);
    }
}
