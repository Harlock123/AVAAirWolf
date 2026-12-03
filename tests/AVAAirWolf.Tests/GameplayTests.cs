using Avalonia.Input;
using AVAAirWolf.Engine;

namespace AVAAirWolf.Tests;

/// <summary>The land, the flying, the weapons, the enemy, a mission's goals and a career, all without a window.</summary>
public sealed class GameplayTests
{
    private static World NewWorld(int theatre = 2, int mission = 1, int seed = 1, Store[]? pylons = null)
    {
        var t = Theatre.All[theatre];
        return new World(Mission.Make(t, mission, seed), pylons ?? GameEngine.DefaultLoadout(t), seed);
    }

    private static GameEngine NewEngine(int seed = 3) =>
        new(HighScoreTable.Load(Path.Combine(Path.GetTempPath(), "avaairwolf-test-" + Guid.NewGuid().ToString("N"))), seed) { Silent = true };

    private static void Run(World w, int steps, Controls c = default)
    {
        for (int i = 0; i < steps; i++) w.Tick(c);
    }

    /// <summary>Puts the gunship in a steady hover at a height over a point.</summary>
    private static void Hover(World w, V3 at, double agl, double heading = 0)
    {
        var h = w.Player;
        h.Landed = false;
        h.Pos = at.WithZ(w.Land.Height(at) + agl + Heli.SkidHeight);
        h.Vel = V3.Zero;
        h.Heading = heading;
        h.Collective = h.Weight / 2;
        w.Units.RemoveAll(u => u.Enemy);
    }

    private static Unit Place(World w, Kind kind, V3 at, Side side = Side.Enemy)
    {
        var u = new Unit { Id = 1000 + w.Units.Count, Kind = kind, Side = side, Pos = at.WithZ(w.Land.Height(at)), Hp = Stats.Of(kind).Hp, Missiles = World.MissilesFor(kind) };
        w.Units.Add(u);
        return u;
    }

    // ───────────────────────────── the land ─────────────────────────────

    [Fact]
    public void The_ground_height_comes_from_the_drawn_triangles()
    {
        var land = NewWorld().Land;
        for (int i = 3; i < 120; i += 13)
        for (int j = 5; j < 120; j += 11)
        {
            Assert.Equal(land.Corner(i, j), land.Height(i * Terrain.Cell, j * Terrain.Cell), 3);
            // Halfway along the diagonal is the average of its two ends.
            double mid = land.Height((i + 0.5) * Terrain.Cell, (j + 0.5) * Terrain.Cell);
            Assert.Equal((land.Corner(i, j) + land.Corner(i + 1, j + 1)) / 2, mid, 3);
        }
    }

    [Fact]
    public void Each_theatre_always_has_the_same_land()
    {
        foreach (var t in Theatre.All)
        {
            var a = Mission.Make(t, 1, 1).Land;
            var b = Mission.Make(t, 7, 99).Land;
            // Away from the flattened sites, the land is the theatre's own.
            Assert.Equal(a.Corner(10, 120), b.Corner(10, 120));
            Assert.Equal(a.Corner(120, 70), b.Corner(120, 70));
        }
    }

    [Fact]
    public void The_delta_has_water_and_the_front_has_snow()
    {
        var delta = Mission.Make(Theatre.All[1], 1, 1).Land;
        int wet = 0;
        for (int i = 0; i < Terrain.N; i++) for (int j = 0; j < Terrain.N; j++) if (delta.Wet(i, j)) wet++;
        Assert.InRange(wet, Terrain.N * Terrain.N / 10, Terrain.N * Terrain.N * 6 / 10);
        var front = Mission.Make(Theatre.All[3], 1, 1).Land;
        double top = 0;
        for (int i = 0; i < Terrain.N; i++) for (int j = 0; j < Terrain.N; j++) top = Math.Max(top, front.Corner(i, j));
        Assert.True(top > Theatre.All[3].PeakAt, $"the highest ridge is {top:0} m");
    }

    [Fact]
    public void Hills_block_the_line_of_sight()
    {
        var w = NewWorld(3);
        var land = w.Land;
        // Find a ridge: a corner well above its neighbours on either side.
        for (int i = 10; i < 118; i++)
        for (int j = 10; j < 118; j++)
        {
            double h = land.Corner(i, j);
            double west = land.Corner(i - 6, j), east = land.Corner(i + 6, j);
            if (h - west < 120 || h - east < 120) continue;
            var a = new V3((i - 6) * Terrain.Cell, j * Terrain.Cell, west + 5);
            var b = new V3((i + 6) * Terrain.Cell, j * Terrain.Cell, east + 5);
            Assert.False(land.Clear(a, b));
            Assert.True(land.Clear(a.WithZ(h + 400), b.WithZ(h + 400)));
            return;
        }
        Assert.Fail("no ridge found");
    }

    // ───────────────────────────── missions ─────────────────────────────

    [Fact]
    public void A_mission_is_the_same_from_the_same_seed()
    {
        var a = Mission.Make(Theatre.All[2], 3, 42);
        var b = Mission.Make(Theatre.All[2], 3, 42);
        Assert.Equal(a.Primary, b.Primary);
        Assert.Equal(a.Secondary, b.Secondary);
        Assert.Equal(a.Night, b.Night);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Targets_are_on_dry_ground_behind_the_enemy_lines(int theatre)
    {
        for (int n = 1; n <= 8; n++)
        {
            var m = Mission.Make(Theatre.All[theatre], n, 5);
            foreach (var s in new[] { m.Primary, m.Secondary })
            {
                Assert.False(m.Friendly(s.At));
                Assert.True(s.Y > m.Front(s.X) + 1000);
                Assert.True(m.Land.Height(s.X, s.Y) > 1);
            }
            Assert.NotEqual(m.Primary.Kind, m.Secondary.Kind);
            Assert.True(m.Friendly(Mission.BaseAt));
        }
    }

    [Fact]
    public void A_mission_has_its_targets_guards_and_our_own_forces()
    {
        var w = NewWorld(2);
        Assert.Equal(w.Mission.Primary.Targets.Length, w.Units.Count(u => u.Goal == 1));
        Assert.Equal(w.Mission.Secondary.Targets.Length, w.Units.Count(u => u.Goal == 2));
        Assert.All(w.Units.Where(u => u.Goal > 0), u => Assert.Equal(Side.Enemy, u.Side));
        Assert.Contains(w.Units, u => u.Kind == Kind.Pad && u.Side == Side.Friend);
        Assert.Contains(w.Units, u => u.Side == Side.Friend && u.Kind is Kind.Tank or Kind.Apc or Kind.Truck);
        Assert.Contains(w.Units, u => u.Enemy && u.S.Arm is Arm.Flak or Arm.Sam);
        Assert.Equal(Theatre.All[2].Hinds, w.Units.Count(u => u.Kind == Kind.Hind));
        Assert.All(w.Units.Where(u => u.Enemy && !u.S.Air), u => Assert.False(w.Mission.Friendly(u.Pos)));
    }

    // ───────────────────────────── flying ─────────────────────────────

    [Fact]
    public void The_gunship_starts_on_the_pad_and_lifts_off_on_the_collective()
    {
        var w = NewWorld();
        var h = w.Player;
        Assert.True(h.Landed);
        Assert.True((h.Pos - Mission.BaseAt).LengthXY < 1);
        Run(w, 60);
        Assert.True(h.Landed);
        Run(w, 60 * 4, new Controls(Lift: 1));
        Assert.False(h.Landed);
        Assert.True(w.Flown);
        Assert.True(w.Agl > 15, $"only {w.Agl:0.0} m up");
    }

    [Fact]
    public void With_the_controls_let_go_it_holds_its_height()
    {
        var w = NewWorld();
        Hover(w, new V3(8000, 3000, 0), 80);
        double z = w.Player.Pos.Z;
        Run(w, 60 * 8);
        Assert.InRange(w.Player.Pos.Z, z - 3, z + 3);
        Assert.True(w.Player.Speed < 2);
    }

    [Fact]
    public void Forward_cyclic_tips_the_nose_down_and_gathers_speed_and_back_cyclic_slows_it()
    {
        var w = NewWorld();
        Hover(w, new V3(8000, 3000, 0), 120);
        Run(w, 60 * 15, new Controls(Pitch: 1));
        var h = w.Player;
        Assert.True(h.Pitch > 0.3);
        Assert.True(h.Vel.Dot(Angle.Ahead(h.Heading)) > 40, $"only {h.Speed:0} m/s");
        Assert.True(h.Speed < 80, "too fast");
        double fast = h.Speed;
        Run(w, 60 * 6, new Controls(Pitch: -1));
        Assert.True(h.Speed < fast - 25);
    }

    [Fact]
    public void A_bank_at_speed_turns_the_nose_and_the_pedals_turn_it_in_a_hover()
    {
        var w = NewWorld();
        Hover(w, new V3(8000, 3000, 0), 150);
        Run(w, 60 * 10, new Controls(Pitch: 1));
        double before = w.Player.Heading;
        Run(w, 60 * 3, new Controls(Pitch: 0.5, Roll: 1));
        Assert.True(Angle.Wrap(w.Player.Heading - before) > 0.6, "a right bank should turn right");

        Hover(w, new V3(8000, 3000, 0), 150);
        before = w.Player.Heading;
        Run(w, 60, new Controls(Yaw: -1));
        Assert.True(Angle.Wrap(w.Player.Heading - before) < -0.5, "left pedal should turn left");
        Assert.True(w.Player.Speed < 3);
    }

    [Fact]
    public void A_heavier_load_needs_more_torque_to_hover()
    {
        var light = NewWorld(pylons: [Store.Stinger, Store.Stinger, Store.Stinger, Store.Stinger]);
        var heavy = NewWorld(pylons: [Store.Fuel, Store.Hellfire, Store.Hellfire, Store.Fuel]);
        Hover(light, new V3(8000, 3000, 0), 80);
        Hover(heavy, new V3(8000, 3000, 0), 80);
        Run(light, 60 * 5);
        Run(heavy, 60 * 5);
        Assert.True(heavy.Player.Collective > light.Player.Collective + 0.05);
        Assert.True(heavy.Player.FuelMax > light.Player.FuelMax);
    }

    [Fact]
    public void Letting_down_gently_lands_and_dropping_hard_crashes()
    {
        var w = NewWorld();
        Hover(w, new V3(8000, 3000, 0), 40);
        for (int i = 0; i < 60 * 40 && !w.Player.Landed; i++) w.Tick(new Controls(Lift: -1));
        Assert.True(w.Player.Landed);
        Assert.False(w.Player.Crashed);

        var hard = NewWorld();
        Hover(hard, new V3(8000, 3000, 0), 8);
        hard.Player.Vel = new V3(0, 0, -18);
        Run(hard, 60 * 3);
        Assert.True(hard.Player.Crashed);
        Assert.True(hard.Over);
    }

    [Fact]
    public void Out_of_fuel_the_engine_stops_and_the_rotor_slows_the_fall()
    {
        var w = NewWorld();
        Hover(w, new V3(8000, 3000, 0), 400);
        w.Player.Fuel = 0.0001;
        Run(w, 60);
        Assert.True(w.Player.Stricken);
        Run(w, 60 * 5);
        // Free fall would be near 50 m/s by now.
        Assert.True(w.Player.Vel.Z > -14, $"falling at {w.Player.Vel.Z:0} m/s");
        for (int i = 0; i < 60 * 60 && !w.Over; i++) w.Tick(default);
        Assert.True(w.Player.Crashed);
    }

    [Fact]
    public void Landing_back_on_the_pad_ends_the_mission()
    {
        var w = NewWorld(0);
        Run(w, 60 * 4, new Controls(Lift: 1));
        Assert.True(w.Flown);
        for (int i = 0; i < 60 * 60 && !w.Over; i++) w.Tick(new Controls(Lift: -1));
        Assert.Equal(Outcome.Home, w.Outcome);
    }

    // ───────────────────────────── weapons ─────────────────────────────

    [Fact]
    public void The_camera_locks_the_nearest_unit_in_front_and_steps_on()
    {
        var w = NewWorld(2);
        var at = new V3(8000, 9000, 0);
        Hover(w, at, 300);
        var near = Place(w, Kind.Truck, at + new V3(0, 1500, 0));
        var far = Place(w, Kind.Tank, at + new V3(200, 3000, 0));
        var behind = Place(w, Kind.Apc, at + new V3(0, -1500, 0));
        w.Tick(new Controls(Target: true));
        Assert.Same(near, w.Player.Target);
        w.Tick(default);
        w.Tick(new Controls(Target: true));
        Assert.Same(far, w.Player.Target);
        Assert.DoesNotContain(behind, w.Lockable());
    }

    [Fact]
    public void A_hellfire_kills_a_tank_while_the_camera_holds_it()
    {
        var w = NewWorld(2);
        var at = new V3(8000, 9000, 0);
        Hover(w, at, 300);
        var tank = Place(w, Kind.Tank, at + new V3(0, 4000, 0));
        w.Player.Target = tank;
        w.Tick(new Controls(Pick: 3));
        w.Tick(new Controls(Pick: 3, Fire: true));
        Assert.Equal(w.Player.Hellfires, GameEngine.DefaultLoadout(Theatre.All[2]).Count(s => s == Store.Hellfire) * 4 - 1);
        for (int i = 0; i < 60 * 20 && !tank.Dead; i++) w.Tick(new Controls(Pick: 3));
        Assert.True(tank.Dead);
        Assert.Contains(w.Kills, k => k.Kind == Kind.Tank && k.Points == Stats.Of(Kind.Tank).Points);
    }

    [Fact]
    public void A_hellfire_goes_astray_when_the_laser_moves_to_another_target()
    {
        var w = NewWorld(2);
        var at = new V3(8000, 9000, 0);
        Hover(w, at, 300);
        var tank = Place(w, Kind.Tank, at + new V3(0, 5000, 0));
        var other = Place(w, Kind.Truck, at + new V3(1500, 2000, 0));
        w.Player.Target = tank;
        w.Tick(new Controls(Pick: 3));
        w.Tick(new Controls(Pick: 3, Fire: true));
        Run(w, 60, new Controls(Pick: 3));
        w.Player.Target = other;
        for (int i = 0; i < 60 * 20 && w.Shots.Count > 0; i++) w.Tick(new Controls(Pick: 3));
        Assert.False(tank.Dead);
    }

    [Fact]
    public void A_hellfire_needs_a_target_in_range()
    {
        var w = NewWorld(2);
        var at = new V3(8000, 9000, 0);
        Hover(w, at, 300);
        int before = w.Player.Hellfires;
        w.Tick(new Controls(Pick: 3, Fire: true));
        Assert.Equal(before, w.Player.Hellfires);
        Assert.Equal("NO TARGET", w.News);
    }

    [Fact]
    public void The_gun_follows_the_camera_and_cuts_up_a_truck()
    {
        var w = NewWorld(2);
        var at = new V3(8000, 9000, 0);
        Hover(w, at, 400);
        var truck = Place(w, Kind.Truck, at + new V3(500, 800, 0));
        Assert.True(w.Visible(truck));
        w.Player.Target = truck;
        var aim = w.GunAim();
        var to = (truck.Centre - w.Player.Pos).Norm;
        Assert.True(aim.Dot(to) > 0.99, "the gun should point at the target, not along the nose");
        for (int i = 0; i < 60 * 6 && !truck.Dead; i++) w.Tick(new Controls(Pick: 1, Fire: true));
        Assert.True(truck.Dead);
        Assert.True(w.Player.Rounds < Heli.GunRounds);
    }

    [Fact]
    public void Rockets_fly_along_the_nose_and_fall_where_the_sight_says()
    {
        var w = NewWorld(2);
        var at = new V3(8000, 9000, 0);
        Hover(w, at, 60);
        w.Player.Pitch = 0.12;
        var impact = w.RocketImpact();
        Assert.NotNull(impact);
        Assert.True((impact.Value - w.Player.Pos).Dot(Angle.Ahead(0)) > 100);
        var truck = Place(w, Kind.Truck, impact.Value);
        w.Player.Arm([Store.Rockets, Store.Rockets, Store.Rockets, Store.Rockets]);
        for (int i = 0; i < 60 * 3; i++)
        {
            w.Player.Vel = V3.Zero;
            w.Tick(new Controls(Pitch: 0.12 / World.MaxNoseDown, Pick: 2, Fire: i < 40));
        }
        Assert.True(truck.Dead);
    }

    [Fact]
    public void A_stinger_needs_an_enemy_gunship()
    {
        var w = NewWorld(3);
        var at = new V3(8000, 9000, 0);
        Hover(w, at, 100);
        var tank = Place(w, Kind.Tank, at + new V3(0, 1500, 0));
        w.Player.Target = tank;
        int stingers = w.Player.Stingers;
        w.Tick(new Controls(Pick: 4, Fire: true));
        Assert.Equal(stingers, w.Player.Stingers);
        var hind = Place(w, Kind.Hind, at + new V3(300, 2500, 0));
        hind.Pos = hind.Pos.WithZ(w.Player.Pos.Z);
        w.Player.Target = hind;
        Run(w, 70);
        w.Tick(new Controls(Pick: 4, Fire: true));
        Assert.Equal(stingers - 1, w.Player.Stingers);
        for (int i = 0; i < 60 * 10 && !hind.Dead; i++) w.Tick(default);
        Assert.True(hind.Dead);
    }

    [Fact]
    public void Shooting_our_own_side_costs_points()
    {
        var w = NewWorld(2);
        var at = new V3(8000, 3000, 0);
        Hover(w, at, 200);
        var ours = Place(w, Kind.Truck, at + new V3(0, 900, 0), Side.Friend);
        w.Player.Target = ours;
        for (int i = 0; i < 60 * 8 && !ours.Dead; i++) w.Tick(new Controls(Pick: 1, Fire: true));
        Assert.True(ours.Dead);
        Assert.True(w.KillPoints < 0);
        Assert.Contains("ONE OF OURS", w.News);
    }

    // ───────────────────────────── the enemy ─────────────────────────────

    [Fact]
    public void Radar_cannot_see_a_gunship_hugging_the_ground_but_eyes_can()
    {
        var w = NewWorld(2);
        var at = new V3(8000, 9000, 0);
        Hover(w, at, 10);
        var sam = Place(w, Kind.SamLauncher, at + new V3(0, 2500, 0));
        var squad = Place(w, Kind.Infantry, at + new V3(150, 1500, 0));
        Run(w, 30);
        Assert.False(sam.Sees);
        Hover(w, at, 120);
        w.Units.Add(sam);
        w.Units.Add(squad);
        Run(w, 30);
        Assert.True(sam.Sees);
    }

    [Fact]
    public void A_radar_missile_follows_the_gunship_and_chaff_draws_it_off()
    {
        int hits = 0, decoyed = 0;
        for (int seed = 1; seed <= 12; seed++)
        {
            // The delta is flat: nothing gets in the radar's way.
            var w = NewWorld(1, seed: seed);
            var at = new V3(8000, 9000, 0);
            Hover(w, at, 300);
            var sam = Place(w, Kind.SamLauncher, at + new V3(0, 3500, 0));
            Assert.True(w.Land.Clear(sam.Centre + new V3(0, 0, 2), w.Player.Pos));
            Run(w, 60 * 5);
            Assert.Contains(w.Shots, s => s.Kind == ShotKind.Sam);
            Assert.True(w.MissileInbound);
            double hp = w.Player.Hp;
            bool chaff = seed % 2 == 0;
            for (int i = 0; i < 60 * 12; i++)
            {
                w.Tick(new Controls(Chaff: chaff && i % 40 == 0 && w.Shots.Any(s => s.Kind == ShotKind.Sam && (s.Pos - w.Player.Pos).Length < 2500)));
                sam.Cool = 99;
            }
            if (w.Player.Hp < hp) hits++;
            if (chaff && w.Player.Hp >= hp) decoyed++;
        }
        Assert.True(hits >= 4, $"only {hits} hits");
        Assert.True(decoyed >= 3, $"chaff saved only {decoyed} of 6");
    }

    [Fact]
    public void On_the_training_range_nothing_fires_back()
    {
        var w = NewWorld(0);
        var at = new V3(8000, 9000, 0);
        Hover(w, at, 150);
        Place(w, Kind.SamLauncher, at + new V3(0, 3000, 0));
        Place(w, Kind.FlakTrack, at + new V3(0, 1500, 0));
        Run(w, 60 * 20);
        Assert.Empty(w.Shots);
        Assert.Equal(Heli.MaxHp, w.Player.Hp);
    }

    [Fact]
    public void Destroying_the_primary_moves_the_waypoint_on()
    {
        var w = NewWorld(2);
        Assert.Equal(0, w.Waypoint);
        foreach (var u in w.Units.Where(u => u.Goal == 1)) u.Hp = 0;
        w.Tick(default);
        Assert.True(w.PrimaryDone);
        Assert.Equal(1, w.Waypoint);
        foreach (var u in w.Units.Where(u => u.Goal == 2)) u.Hp = 0;
        w.Tick(default);
        Assert.Equal(2, w.Waypoint);
        Assert.Equal(Mission.BaseAt, w.WaypointAt());
        w.Tick(new Controls(Waypoint: true));
        Assert.Equal(0, w.Waypoint);
    }

    // ───────────────────────────── a career ─────────────────────────────

    [Fact]
    public void The_debriefing_adds_the_bonuses_and_the_theatres_multiplier()
    {
        var w = NewWorld(2);
        var goals = w.Units.Where(u => u.Goal == 1).ToList();
        foreach (var u in goals) u.Hp = 0.01;
        Hover(w, goals[0].Pos - new V3(0, 1500, 0), 200);
        w.Units.AddRange(goals);
        foreach (var u in goals)
        {
            w.Player.Target = u;
            for (int i = 0; i < 60 * 20 && !u.Dead; i++) w.Tick(new Controls(Pick: 1, Fire: true));
        }
        w.Tick(default);
        Assert.True(w.PrimaryDone);
        var career = new Career();
        var d = career.Score(w);
        double mult = Theatre.All[2].Points * (w.Night ? 1.25 : 1);
        Assert.Equal(Career.PrimaryBonus, d.Bonus);
        Assert.Equal((int)Math.Round((w.KillPoints + Career.PrimaryBonus) * mult), d.Total);
        Assert.Equal(d.Total, career.Points);
        Assert.Equal(1, career.Missions);
        Assert.StartsWith("SUCCESSFUL", d.Verdict);
    }

    [Fact]
    public void Points_bring_promotion()
    {
        Assert.Equal("SECOND LIEUTENANT", new Career().Rank);
        var ranks = Career.Ranks.Select(r => r.Points).ToList();
        Assert.Equal(ranks.OrderBy(p => p), ranks);
    }

    // ───────────────────────────── the game ─────────────────────────────

    [Fact]
    public void From_the_title_through_the_roster_briefing_and_arming_into_the_air()
    {
        var g = NewEngine();
        Assert.Equal(GameState.Title, g.State);
        g.Run(30);
        g.Tick(default, start: true);
        Assert.Equal(GameState.Duty, g.State);
        g.Tick(new Controls(Pitch: -1));
        g.Run(2);
        Assert.Equal(2, g.Choice);
        g.Tick(new Controls(Pitch: 1));
        g.Run(2);
        Assert.Equal(1, g.Choice);
        g.Tick(default, start: true);
        Assert.Equal(GameState.Briefing, g.State);
        Assert.Equal(Theatre.All[1], g.Mission!.Theatre);
        g.Back();
        Assert.Equal(GameState.Duty, g.State);
        g.Run(2);
        g.Tick(default, start: true);
        g.Run(2);
        g.Tick(default, start: true);
        Assert.Equal(GameState.Arming, g.State);
        var first = g.Loadout[0];
        g.Tick(new Controls(Roll: 1));
        Assert.NotEqual(first, g.Loadout[0]);
        g.Run(2);
        g.Tick(default, start: true);
        Assert.Equal(GameState.Playing, g.State);
        Assert.NotNull(g.World);
        Assert.Equal(g.Loadout, g.World!.Player.Pylons);
    }

    [Fact]
    public void Killed_in_action_ends_the_career_and_a_good_one_goes_on_the_table()
    {
        var g = NewEngine();
        var w = g.Go(2);
        w.Player.Landed = false;
        w.Player.Pos += new V3(0, 3000, 200);
        w.Player.Hp = 0;
        w.Player.Stricken = true;
        w.Player.Vel = new V3(0, 0, -40);
        for (int i = 0; i < 60 * 30 && g.State == GameState.Playing; i++) g.Tick(default);
        Assert.Equal(GameState.Debrief, g.State);
        Assert.True(g.Last!.Outcome is Outcome.Killed or Outcome.Captured or Outcome.Rescued);
        if (!g.Last.CareerOver) return;
        g.Run(90);
        g.Tick(default, start: true);
        Assert.Equal(GameState.GameOver, g.State);
        for (int i = 0; i < 60 * 8 && g.State == GameState.GameOver; i++) g.Tick(default);
        Assert.True(g.State is GameState.EnterInitials or GameState.HighScores);
    }

    [Fact]
    public void Retiring_from_the_roster_ends_the_career()
    {
        var g = NewEngine();
        g.NewCareer();
        g.Back();
        Assert.Equal(GameState.Title, g.State);
        var w = g.Go(0);
        for (int i = 0; i < 60 * 4; i++) g.Tick(new Controls(Lift: 1));
        for (int i = 0; i < 60 * 90 && g.State == GameState.Playing; i++) g.Tick(new Controls(Lift: -1));
        Assert.Equal(GameState.Debrief, g.State);
        g.Run(90);
        g.Tick(default, start: true);
        Assert.Equal(GameState.Duty, g.State);
        Assert.Equal(1, g.Career.Missions);
        g.Back();
        Assert.Equal(GameState.GameOver, g.State);
        Assert.Equal("RETIRED", g.Career.Ending);
    }

    [Fact]
    public void The_same_seed_flies_the_same_mission()
    {
        var a = NewWorld(3, seed: 9);
        var b = NewWorld(3, seed: 9);
        var pa = new Autopilot();
        var pb = new Autopilot();
        for (int i = 0; i < 60 * 120; i++)
        {
            a.Tick(pa.Decide(a));
            b.Tick(pb.Decide(b));
        }
        Assert.Equal(a.Player.Pos, b.Player.Pos);
        Assert.Equal(a.Kills.Count, b.Kills.Count);
        Assert.Equal(a.Shots.Count, b.Shots.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void The_computer_pilot_can_fly_a_mission_in_every_theatre(int theatre)
    {
        var w = NewWorld(theatre, seed: 3);
        w.Invulnerable = true;
        var pilot = new Autopilot();
        for (int i = 0; i < 60 * 1500 && !w.Over; i++) w.Tick(pilot.Decide(w));
        Assert.True(w.PrimaryDone, "the primary target still stands");
        Assert.Equal(Outcome.Home, w.Outcome);
    }

    // ───────────────────────────── the controls ─────────────────────────────

    [Fact]
    public void Up_pushes_the_cyclic_forward_and_w_raises_the_collective()
    {
        using var input = new InputHandler();
        input.OnKeyDown(Key.Up);
        input.OnKeyDown(Key.W);
        input.OnKeyDown(Key.Right);
        input.OnKeyDown(Key.A);
        var c = input.Player;
        Assert.Equal(1, c.Pitch);
        Assert.Equal(1, c.Lift);
        Assert.Equal(1, c.Roll);
        Assert.Equal(-1, c.Yaw);
        input.OnKeyUp(Key.Up);
        input.OnKeyDown(Key.Down);
        input.OnKeyDown(Key.D3);
        input.OnKeyDown(Key.F);
        c = input.Player;
        Assert.Equal(-1, c.Pitch);
        Assert.Equal(3, c.Pick);
        Assert.True(c.Flare);
    }

    [Fact]
    public void Every_sound_has_a_wav()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "Sounds");
        foreach (var s in Enum.GetValues<Sfx>())
        {
            if (s == Sfx.MusicStop || s == Sfx.RotorStop) continue;
            Assert.True(File.Exists(Path.Combine(folder, s + ".wav")), $"no {s}.wav");
        }
    }
}
