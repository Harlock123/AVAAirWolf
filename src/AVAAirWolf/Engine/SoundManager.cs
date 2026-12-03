using AVAAirWolf.Audio;

namespace AVAAirWolf.Engine;

/// <summary>Sounds the game asks for; the host decides how they sound. Every one has a WAV of the same name.</summary>
public enum Sfx
{
    Gun, Rocket, Hellfire, Stinger, Explode, BigExplode, Hit, Alarm, RadarLock, MissileWarning, Flare, Chaff,
    EnemyGun, Flak, TankFire, SamLaunch, Lock, Deny, Click, TouchDown, Crash, Objective, Select, Medal,
    Rotor, RotorStop, TitleTune, BriefingTune, DebriefTune, GameOverTune, MusicStop,
}

/// <summary>
/// Plays the game's sounds through OpenAL Soft, which mixes as many at once as the game needs. The rotor runs on the
/// ambience channel; the tunes play on the music channel. In a virtual machine a larger mixing buffer keeps the
/// sound from breaking up.
/// </summary>
public sealed class SoundManager : IDisposable
{
    private readonly IAudioEngine _engine;
    private readonly string _folder;

    public SoundManager(bool silent = false)
    {
        _folder = Path.Combine(AppContext.BaseDirectory, "Sounds");
        _engine = silent
            ? new NullAudioEngine("silent")
            : OpenAlAudioEngine.CreateOrSilent(AudioBuffer.PeriodFrames(AudioBuffer.Automatic, VirtualMachine.Detect()));
        _engine.SetVolumes(0.9f, 0.8f, 0.6f);
        _engine.SetAmbienceVolume(0.55f);
    }

    public bool IsAvailable => _engine.IsAvailable;

    public bool IsMuted
    {
        get => _muted;
        set
        {
            _muted = value;
            if (value) StopAll();
        }
    }
    private bool _muted;

    private string File(Sfx s) => Path.Combine(_folder, s + ".wav");

    public void Play(Sfx sfx)
    {
        if (_muted) return;
        switch (sfx)
        {
            case Sfx.TitleTune or Sfx.BriefingTune: _engine.PlayMusic(File(sfx), loop: true); return;
            case Sfx.DebriefTune or Sfx.GameOverTune: _engine.PlayMusic(File(sfx), loop: false); return;
            case Sfx.MusicStop: _engine.StopMusic(); return;
            case Sfx.Rotor: _engine.PlayAmbience(File(sfx)); return;
            case Sfx.RotorStop: _engine.StopAmbience(); return;
        }
        _engine.PlayEffect(File(sfx), sfx switch
        {
            Sfx.Gun => 0.5f,
            Sfx.EnemyGun or Sfx.Flak => 0.55f,
            Sfx.Click or Sfx.Deny or Sfx.Lock => 0.5f,
            Sfx.RadarLock => 0.45f,
            Sfx.Hit => 0.8f,
            _ => 1f,
        });
    }

    public void StopAll()
    {
        _engine.StopAmbience();
        _engine.StopMusic();
    }

    public void Dispose() => _engine.Dispose();
}
