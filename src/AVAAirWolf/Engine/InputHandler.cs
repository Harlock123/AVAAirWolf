using Avalonia.Input;

namespace AVAAirWolf.Engine;

/// <summary>
/// Keyboard and gamepad boiled down to the controls. Up and down (the cyclic) are +1 forward, nose down, and -1
/// back; left and right bank. Up also moves up a menu.
/// </summary>
public sealed class InputHandler : IDisposable
{
    private readonly List<Key> _held = [];
    private readonly ControllerManager _pad = new(0);

    public void OnKeyDown(Key key)
    {
        _held.Remove(key);
        _held.Add(key);
    }

    public void OnKeyUp(Key key) => _held.Remove(key);
    public bool Has(Key key) => _held.Contains(key);
    private bool Any(params Key[] keys) => keys.Any(_held.Contains);
    private int Axis(Key[] plus, Key[] minus) => (Any(plus) ? 1 : 0) - (Any(minus) ? 1 : 0);

    public void Update() => _pad.Update();

    private static double Stick(float v) => Math.Abs(v) < 0.15f ? 0 : Math.Clamp(v, -1f, 1f);

    /// <summary>
    /// Arrows (or the numeric pad) for the cyclic; A and D (or Z and X) for the pedals; W and S (or Page Up and Page
    /// Down) for the collective. Space or Ctrl fires; 1 to 4 pick a weapon and Q steps through them; T locks the
    /// next target; F drops a flare and C chaff; N steps to the next waypoint. On a gamepad: the left stick is the
    /// cyclic, the right stick the pedals and collective (the triggers work the collective too), A fires, X steps
    /// the weapon, Y the target, the bumpers flares and chaff, and the d-pad's down the waypoint.
    /// </summary>
    public Controls Player
    {
        get
        {
            var p = _pad;
            double pitch = Axis([Key.Up, Key.NumPad8], [Key.Down, Key.NumPad2]);
            if (pitch == 0) pitch = -Stick(p.LeftStickY);
            double roll = Axis([Key.Right, Key.NumPad6], [Key.Left, Key.NumPad4]);
            if (roll == 0) roll = Stick(p.LeftStickX);
            double yaw = Axis([Key.D, Key.X], [Key.A, Key.Z]);
            if (yaw == 0) yaw = Stick(p.RightStickX);
            double lift = Axis([Key.W, Key.PageUp, Key.Add], [Key.S, Key.PageDown, Key.Subtract]);
            if (lift == 0) lift = -Stick(p.RightStickY);
            if (lift == 0) lift = p.RightTrigger - p.LeftTrigger is var t && Math.Abs(t) > 0.15 ? t : 0;
            if (pitch == 0 && roll == 0)
            {
                if (p.DPadUp) pitch = 1;
                if (p.DPadLeft) roll = -1;
                if (p.DPadRight) roll = 1;
            }
            bool fire = Any(Key.Space, Key.LeftCtrl, Key.RightCtrl) || p.ButtonA;
            int pick = Has(Key.D1) ? 1 : Has(Key.D2) ? 2 : Has(Key.D3) ? 3 : Has(Key.D4) ? 4 : 0;
            return new Controls(pitch, roll, yaw, lift, fire,
                Flare: Any(Key.F) || p.LeftBumper,
                Chaff: Any(Key.C) || p.RightBumper,
                Target: Any(Key.T, Key.Tab) || p.ButtonY,
                NextWeapon: Any(Key.Q) || p.ButtonX,
                Waypoint: Any(Key.N) || p.DPadDown,
                Pick: pick);
        }
    }

    /// <summary>Enter.</summary>
    public bool Start => Any(Key.Enter) || _pad.ButtonStart;

    public bool PadUp => _pad.DPadUp || _pad.LeftStickY < -0.5f;
    public bool PadDown => _pad.DPadDown || _pad.LeftStickY > 0.5f;
    public bool PadLeft => _pad.DPadLeft || _pad.LeftStickX < -0.5f;
    public bool PadRight => _pad.DPadRight || _pad.LeftStickX > 0.5f;
    public bool PadAccept => _pad.ButtonA || _pad.ButtonX || _pad.ButtonB;
    public bool PadDone => _pad.ButtonStart;
    public bool PadPause => _pad.ButtonStart;
    public bool PadBack => _pad.ButtonBack;
    public bool PadMap => _pad.ButtonB;

    public void Dispose() => _pad.Dispose();
}
