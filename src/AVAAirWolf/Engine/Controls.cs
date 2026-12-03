namespace AVAAirWolf.Engine;

/// <summary>
/// The player's hands on the controls for one step. <see cref="Pitch"/> is the cyclic forward (+1, nose down, to
/// go faster) or back; <see cref="Roll"/> the cyclic right (+1) or left; <see cref="Yaw"/> the pedals, +1 right;
/// <see cref="Lift"/> the collective, +1 to climb. The buttons are held states: the world acts on presses.
/// <see cref="Pick"/> chooses a weapon outright (1 gun, 2 rockets, 3 Hellfire, 4 Stinger; 0 no choice).
/// </summary>
public readonly record struct Controls(
    double Pitch = 0, double Roll = 0, double Yaw = 0, double Lift = 0,
    bool Fire = false, bool Flare = false, bool Chaff = false,
    bool Target = false, bool NextWeapon = false, bool Waypoint = false, int Pick = 0);
