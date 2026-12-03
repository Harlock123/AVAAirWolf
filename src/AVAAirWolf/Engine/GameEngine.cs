namespace AVAAirWolf.Engine;

public enum GameState { Title, Attract, Duty, Briefing, Arming, Playing, Paused, Debrief, GameOver, EnterInitials, HighScores }

/// <summary>
/// The whole game with no UI: the title, the duty roster (pick a theatre), the briefing, arming the gunship, the
/// mission itself, the debriefing, and the end of a career. Call <see cref="Update"/> with the elapsed time and the
/// controls; it runs in fixed 60 Hz steps, so it plays the same at any frame rate.
/// </summary>
public sealed class GameEngine
{
    public const double TitleIdleSeconds = 18, AttractSeconds = 80, HighScoreSeconds = 10, AfterSeconds = 4;

    private double _accumulator, _idle, _after;
    private bool _startPrev, _tunePending = true, _rotor;
    private int _menuPrevY, _menuPrevX;
    private bool _firePrev;
    private int _seed;

    public GameEngine(HighScoreTable? table = null, int seed = 1)
    {
        HighScores = table ?? HighScoreTable.Load();
        _seed = seed;
    }

    public event Action<Sfx>? Sound;

    public GameState State { get; private set; } = GameState.Title;
    public double StateTime { get; private set; }
    public HighScoreTable HighScores { get; }
    public InitialsEntry? Initials { get; private set; }
    public int NewEntryIndex { get; private set; } = -1;
    public bool Silent { get; set; }
    public Autopilot Pilot { get; } = new();
    public Career Career { get; private set; } = new();
    public World? World { get; private set; }
    public Mission? Mission { get; private set; }
    public Debrief? Last { get; private set; }
    /// <summary>The theatre picked on the duty roster.</summary>
    public int Choice { get; private set; } = 1;
    /// <summary>The pylon picked on the arming screen.</summary>
    public int Pylon { get; private set; }
    public Store[] Loadout { get; private set; } = [Store.Rockets, Store.Hellfire, Store.Hellfire, Store.Rockets];
    public int Score => Career.Points;

    private void Play(Sfx s)
    {
        if (!Silent) Sound?.Invoke(s);
    }

    public void Update(double dt, Controls c, bool start)
    {
        _accumulator += Math.Min(dt, 0.25);
        while (_accumulator >= World.Step)
        {
            _accumulator -= World.Step;
            Tick(c, start);
        }
    }

    public void Tick(Controls c, bool start = false)
    {
        double dt = World.Step;
        StateTime += dt;
        bool startPressed = start && !_startPrev;
        _startPrev = start;
        bool firePressed = c.Fire && !_firePrev;
        _firePrev = c.Fire;
        bool accept = startPressed || firePressed && StateTime > 0.4;
        // Menus: up the list is the cyclic forward (+1).
        int my = c.Pitch > 0.5 ? -1 : c.Pitch < -0.5 ? 1 : 0;
        int mx = c.Roll > 0.5 ? 1 : c.Roll < -0.5 ? -1 : 0;
        int menuY = my != _menuPrevY ? my : 0, menuX = mx != _menuPrevX ? mx : 0;
        _menuPrevY = my;
        _menuPrevX = mx;

        switch (State)
        {
            case GameState.Title:
                if (_tunePending) { _tunePending = false; Play(Sfx.TitleTune); }
                _idle += dt;
                if (accept) NewCareer();
                else if (_idle > TitleIdleSeconds) StartAttract();
                break;
            case GameState.Attract:
                Fly(Pilot.Decide(this));
                if (startPressed) { Rotor(false); NewCareer(); break; }
                if (State == GameState.Attract && (StateTime > AttractSeconds || World!.Over && _after > AfterSeconds))
                {
                    Rotor(false);
                    ShowHighScores(-1);
                }
                break;
            case GameState.Duty:
                if (menuY != 0) { Choice = (Choice + menuY + Theatre.All.Length) % Theatre.All.Length; Play(Sfx.Select); }
                if (accept) Brief();
                break;
            case GameState.Briefing:
                if (accept) { Go(GameState.Arming); Pylon = 0; Play(Sfx.Select); }
                break;
            case GameState.Arming:
                if (menuY != 0) { Pylon = (Pylon + menuY + 4) % 4; Play(Sfx.Select); }
                if (menuX != 0)
                {
                    Loadout[Pylon] = (Store)(((int)Loadout[Pylon] + menuX + 4) % 4);
                    Play(Sfx.Click);
                }
                if (accept) Launch();
                break;
            case GameState.Playing:
                Fly(c);
                if (World!.Over && _after > AfterSeconds) Finish();
                break;
            case GameState.Debrief:
                if (accept && StateTime > 1.2)
                {
                    if (Last!.CareerOver) EndCareer(Last.Outcome == Outcome.Killed ? "KILLED IN ACTION" : "CAPTURED");
                    else Go(GameState.Duty, Sfx.BriefingTune);
                }
                break;
            case GameState.GameOver:
                if (StateTime > 6 || accept && StateTime > 1.5)
                {
                    if (HighScores.Qualifies(Score))
                    {
                        Go(GameState.EnterInitials);
                        Initials = new InitialsEntry(HighScores.LastInitials);
                    }
                    else ShowHighScores(-1);
                }
                break;
            case GameState.EnterInitials:
                if (Initials is { IsDone: true } done)
                {
                    int place = HighScores.Insert(done.Initials, Score, Career.Missions);
                    HighScores.Save();
                    ShowHighScores(place);
                }
                break;
            case GameState.HighScores:
                if (accept) NewCareer();
                else if (StateTime > HighScoreSeconds) ReturnToTitle();
                break;
        }
    }

    private void Go(GameState s, Sfx? tune = null)
    {
        State = s;
        StateTime = 0;
        if (tune is { } t) Play(t);
    }

    private void Fly(Controls c)
    {
        var w = World!;
        w.Tick(c);
        if (w.Over) _after += World.Step;
        Rotor(!w.Player.Crashed);
        foreach (var s in w.Heard) Play(s);
        w.Heard.Clear();
    }

    private void Rotor(bool on)
    {
        if (on == _rotor) return;
        _rotor = on;
        Play(on ? Sfx.Rotor : Sfx.RotorStop);
    }

    // ───────────────────────────── a career ─────────────────────────────

    public void NewCareer()
    {
        Career = new Career();
        World = null;
        NewEntryIndex = -1;
        _seed++;
        Go(GameState.Duty, Sfx.BriefingTune);
    }

    private void Brief()
    {
        var t = Theatre.All[Choice];
        Mission = Mission.Make(t, Career.Missions + 1, _seed);
        Loadout = DefaultLoadout(t);
        Go(GameState.Briefing);
        Play(Sfx.Select);
    }

    public static Store[] DefaultLoadout(Theatre t) =>
        t.Hinds >= 2 ? [Store.Stinger, Store.Hellfire, Store.Hellfire, Store.Rockets] : [Store.Rockets, Store.Hellfire, Store.Hellfire, Store.Rockets];

    private void Launch()
    {
        World = new World(Mission!, [.. Loadout], _seed * 101 + Career.Missions);
        _after = 0;
        Pilot.Reset();
        Go(GameState.Playing, Sfx.MusicStop);
    }

    private void Finish()
    {
        Rotor(false);
        Last = Career.Score(World!);
        Go(GameState.Debrief, Last.CareerOver ? Sfx.GameOverTune : Sfx.DebriefTune);
        if (Last.Medal is not null || Last.Promotion is not null) Play(Sfx.Medal);
    }

    /// <summary>Esc: back a screen, or (on the duty roster) retire.</summary>
    public void Back()
    {
        switch (State)
        {
            case GameState.Briefing: Go(GameState.Duty); break;
            case GameState.Arming: Go(GameState.Briefing); break;
            case GameState.Duty:
                if (Career.Missions > 0) EndCareer("RETIRED");
                else ReturnToTitle();
                break;
            case GameState.Attract or GameState.HighScores or GameState.Debrief or GameState.GameOver:
                ReturnToTitle();
                break;
        }
    }

    private void EndCareer(string how)
    {
        Career.Ending = how;
        Rotor(false);
        Go(GameState.GameOver);
    }

    private void StartAttract()
    {
        _seed++;
        var t = Theatre.All[1 + _seed % 3];
        Mission = Mission.Make(t, 1, _seed);
        World = new World(Mission, DefaultLoadout(t), _seed) { Invulnerable = true };
        _after = 0;
        Pilot.Reset();
        Go(GameState.Attract, Sfx.MusicStop);
    }

    public void ReturnToTitle()
    {
        Rotor(false);
        State = GameState.Title;
        StateTime = 0;
        _idle = 0;
        _tunePending = true;
        World = null;
    }

    private void ShowHighScores(int place)
    {
        Go(GameState.HighScores);
        NewEntryIndex = place;
    }

    public void Pause()
    {
        if (State != GameState.Playing) return;
        State = GameState.Paused;
        Rotor(false);
    }

    public void Resume()
    {
        if (State != GameState.Paused) return;
        State = GameState.Playing;
    }

    // ───────────────────────────── for tests ─────────────────────────────

    public void Run(int steps, Controls c = default)
    {
        for (int i = 0; i < steps; i++) Tick(c);
    }

    /// <summary>Straight into a mission in a theatre, past the menus.</summary>
    public World Go(int theatre, int mission = 1, Store[]? loadout = null)
    {
        Career = new Career();
        var t = Theatre.All[theatre];
        Choice = theatre;
        Mission = Mission.Make(t, mission, _seed);
        Loadout = loadout ?? DefaultLoadout(t);
        Launch();
        return World!;
    }

    public void Show(GameState s) => Go(s);
}
