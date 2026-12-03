#!/usr/bin/env python3
"""Synthesises AVAAirWolf's sound effects and tunes into ../src/AVAAirWolf/Sounds as 16-bit mono WAV.

Nothing is sampled from anywhere: every effect is built here from square, triangle, sine and noise voices, and the
tunes are new compositions: a march for the title, a quiet theme for the briefing room, and short calls for the
debriefing and the end of a career. The rotor is a seamless loop. The gunship's warning voice speaks through the
formant voice in speech.py. Run it from anywhere:
    python3 tools/make_sounds.py
"""
import math
import os
import random
import struct
import wave

from speech import say



RATE = 22050
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "src", "AVAAirWolf", "Sounds")
RNG = random.Random(1985)


def write(name, samples, volume=0.7):
    peak = max(1e-9, max(abs(s) for s in samples))
    with wave.open(os.path.join(OUT, name), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(b"".join(struct.pack("<h", int(s / peak * volume * 32767)) for s in samples))


def voice(kind, phase):
    p = phase % 1.0
    if kind == "square":
        return 1.0 if p < 0.5 else -1.0
    if kind == "pulse":
        return 1.0 if p < 0.25 else -1.0
    if kind == "tri":
        return 4 * p - 1 if p < 0.5 else 3 - 4 * p
    if kind == "saw":
        return 2 * p - 1
    if kind == "sine":
        return math.sin(2 * math.pi * p)
    return RNG.uniform(-1, 1)


def tone(seconds, f0, f1=None, kind="square", attack=0.004, release=1.0, vibrato=0.0, vib_rate=8.0, gain=1.0):
    """A note gliding from f0 to f1 (exponentially), with a short attack and a shaped decay."""
    n = int(RATE * seconds)
    f1 = f1 or f0
    out, phase, held = [], 0.0, 0.0
    for i in range(n):
        t = i / RATE
        f = f0 * (f1 / f0) ** (i / max(1, n - 1))
        if vibrato:
            f *= 1 + vibrato * math.sin(2 * math.pi * vib_rate * t)
        phase += f / RATE
        if kind == "noise":
            # Noise re-sampled at the voice's rate: a lower 'pitch' sounds rougher.
            if int(phase) != int(phase - f / RATE):
                held = RNG.uniform(-1, 1)
            s = held
        else:
            s = voice(kind, phase)
        env = min(1.0, t / attack) * (1 - i / n) ** release
        out.append(s * env * gain)
    return out


def silence(seconds):
    return [0.0] * int(RATE * seconds)


def cat(*parts):
    out = []
    for p in parts:
        out.extend(p)
    return out


def mix(*parts):
    n = max(len(p) for p in parts)
    out = [0.0] * n
    for p in parts:
        for i, v in enumerate(p):
            out[i] += v
    return out


NOTES = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}


def hz(note):
    n = NOTES[note[0]]
    rest = note[1:]
    while rest and rest[0] in "#b":
        n += 1 if rest[0] == "#" else -1
        rest = rest[1:]
    return 440.0 * 2 ** ((12 * (int(rest) + 1) + n - 69) / 12)


def tune(bpm, lead, bass, kind="pulse"):
    """Two voices: a lead and a bass line, as (note, beats) lists; '-' is a rest."""
    beat = 60.0 / bpm

    def line(notes, k, gain, release):
        out = []
        for note, beats in notes:
            d = beats * beat
            out.extend(silence(d) if note == "-" else tone(d, hz(note), kind=k, release=release, gain=gain))
        return out

    return mix(line(lead, kind, 0.55, 0.6), line(bass, "tri", 0.6, 0.3))


def seq(bpm, notes, kind="pulse", gain=0.55, release=0.6):
    beat = 60.0 / bpm
    out = []
    for note, beats in notes:
        d = beats * beat
        out.extend(silence(d) if note == "-" else tone(d, hz(note), kind=kind, release=release, gain=gain))
    return out




def computer(words, pitch=150):
    return say(words, rate=RATE, pitch=pitch, speed=1.05, size=0.95)


def rotor(seconds=2.0, blades=17):
    """The rotor: a seamless loop of blade thumps over the turbines' whine and a low rumble."""
    n = int(RATE * seconds)
    out = []
    lp = 0.0
    for i in range(n):
        t = i / RATE
        # Each thump: a short swell of low, filtered noise, a whole number of them in the loop.
        ph = (t * blades / seconds) % 1.0
        thump = math.exp(-ph * 9) * (1 - math.exp(-ph * 120))
        lp += (RNG.uniform(-1, 1) - lp) * 0.08
        body = lp * thump * 1.6 + math.sin(2 * math.pi * 55 * t) * thump * 0.5
        # The turbines: two quiet whines with a whole number of cycles in the loop.
        whine = 0.05 * math.sin(2 * math.pi * 2200 * t) + 0.04 * math.sin(2 * math.pi * 1650 * t)
        rumble = lp * 0.25
        out.append(body + whine + rumble)
    return out


def burst(count, gap, one):
    return cat(*[cat(one(), silence(gap)) for _ in range(count)])


def main():
    os.makedirs(OUT, exist_ok=True)
    for f in os.listdir(OUT):
        if f.endswith(".wav"):
            os.remove(os.path.join(OUT, f))
    # The gunship's weapons.
    write("Gun.wav", mix(tone(0.07, 600, 120, "noise", attack=0.001, release=1.2), tone(0.06, 140, 60, "square", attack=0.001, release=1.0, gain=0.5)), 0.34)
    write("Rocket.wav", mix(tone(0.5, 3000, 700, "noise", attack=0.003, release=0.7, gain=0.8), tone(0.3, 220, 90, "saw", release=0.8, gain=0.3)), 0.36)
    write("Hellfire.wav", cat(tone(0.08, 1800, 1800, "square", release=0.1, gain=0.3),
                              mix(tone(1.2, 2600, 500, "noise", attack=0.02, release=0.5), tone(1.0, 160, 70, "saw", attack=0.02, release=0.6, gain=0.3))), 0.45)
    write("Stinger.wav", mix(tone(0.9, 3600, 900, "noise", attack=0.01, release=0.5), tone(0.7, 900, 300, "saw", release=0.6, gain=0.25)), 0.42)
    write("Flare.wav", mix(tone(0.12, 400, 120, "square", attack=0.001, release=1.0, gain=0.5), tone(0.35, 3200, 1600, "noise", release=0.8, gain=0.5)), 0.3)
    write("Chaff.wav", tone(0.3, 5000, 2400, "noise", attack=0.002, release=0.9), 0.24)
    # Things blowing up.
    write("Explode.wav", cat(mix(tone(1.3, 2200, 40, "noise", attack=0.002, release=0.45), tone(1.1, 100, 25, "sine", release=0.5)), silence(0.1)), 0.55)
    write("BigExplode.wav", cat(mix(tone(2.4, 1800, 30, "noise", attack=0.003, release=0.35), tone(2.0, 80, 20, "sine", release=0.4),
                                    cat(silence(0.25), tone(1.4, 1200, 60, "noise", release=0.5, gain=0.6))), silence(0.1)), 0.62)
    write("Crash.wav", cat(mix(tone(1.6, 2400, 40, "noise", attack=0.001, release=0.5), tone(1.2, 120, 25, "sine", release=0.6),
                               tone(0.5, 900, 200, "square", release=0.8, gain=0.3)), silence(0.2)), 0.6)
    # The enemy.
    write("EnemyGun.wav", burst(5, 0.05, lambda: tone(0.05, 900, 300, "noise", attack=0.001, release=1.2)), 0.26)
    write("Flak.wav", burst(4, 0.07, lambda: mix(tone(0.08, 400, 100, "noise", attack=0.001, release=1.0), tone(0.06, 90, 50, "sine", release=1.0))), 0.3)
    write("TankFire.wav", mix(tone(0.6, 1200, 60, "noise", attack=0.001, release=0.6), tone(0.5, 70, 30, "sine", release=0.6)), 0.42)
    write("SamLaunch.wav", mix(tone(1.4, 1800, 400, "noise", attack=0.15, release=0.4), tone(1.2, 90, 140, "saw", attack=0.2, release=0.5, gain=0.3)), 0.36)
    # Being hit, and the warnings.
    write("Hit.wav", mix(tone(0.18, 2500, 500, "noise", attack=0.001, release=1.0), tone(0.12, 300, 120, "square", attack=0.001, release=1.0, gain=0.5)), 0.4)
    write("RadarLock.wav", cat(tone(0.09, 1200, kind="square", release=0.1, gain=0.5), silence(0.05), tone(0.09, 1200, kind="square", release=0.1, gain=0.5)), 0.18)
    write("MissileWarning.wav", cat(tone(0.12, 1600, 2400, "square", release=0.05, gain=0.5), tone(0.12, 2400, 1600, "square", release=0.05, gain=0.5)), 0.22)
    write("Alarm.wav", cat(*[tone(0.15, f, kind="square", release=0.1, gain=0.5) for f in (880, 660, 880, 660)]), 0.24)
    # The cockpit's clicks.
    write("Lock.wav", cat(tone(0.04, 2000, kind="square", release=0.2), silence(0.02), tone(0.06, 2600, kind="square", release=0.3)), 0.2)
    write("Click.wav", tone(0.03, 1400, 900, "square", attack=0.001, release=1.0), 0.16)
    write("Select.wav", tone(0.06, 880, 1320, "pulse", release=0.6), 0.18)
    write("Deny.wav", cat(tone(0.1, 220, kind="square", release=0.2), silence(0.04), tone(0.14, 170, kind="square", release=0.4)), 0.2)
    write("TouchDown.wav", mix(tone(0.25, 110, 60, "sine", attack=0.002, release=1.0), tone(0.15, 900, 200, "noise", release=1.2, gain=0.4)), 0.32)
    write("Objective.wav", cat(*[tone(0.09, hz(n), kind="pulse", release=0.3) for n in ["G5", "C6", "E6"]],
                               silence(0.1), computer("T AA1 R G IH T , D IH S T R AO1 IY D !")), 0.42)
    write("Medal.wav", tune(132, [("C5", 0.5), ("E5", 0.5), ("G5", 0.5), ("C6", 1), ("G5", 0.5), ("C6", 2)],
                            [("C3", 1), ("G2", 1), ("C3", 1), ("C3", 2)], kind="pulse"), 0.34)
    # The rotor (looped on the ambience channel).
    write("Rotor.wav", rotor(), 0.5)

    # The tunes (original compositions).
    march = [("D5", 1), ("A4", 0.5), ("D5", 0.5), ("F5", 1), ("E5", 0.5), ("D5", 0.5), ("C5", 1), ("A4", 1), ("D5", 2),
             ("F5", 1), ("G5", 0.5), ("A5", 0.5), ("Bb5", 1), ("A5", 0.5), ("G5", 0.5), ("F5", 1), ("E5", 1), ("D5", 2),
             ("A5", 1), ("G5", 0.5), ("F5", 0.5), ("E5", 1), ("C5", 1), ("D5", 1), ("A4", 1), ("D5", 2)]
    mbass = [("D3", 1), ("A2", 1)] * 4 + [("Bb2", 1), ("F2", 1), ("Bb2", 1), ("F2", 1), ("A2", 1), ("E2", 1), ("D3", 2)] + \
            [("D3", 1), ("A2", 1), ("C3", 1), ("G2", 1), ("D3", 1), ("A2", 1), ("D3", 2)]
    write("TitleTune.wav", cat(tune(118, march, mbass, kind="square"), silence(1.0)), 0.32)
    quiet = [("A4", 2), ("C5", 1), ("B4", 1), ("A4", 2), ("E4", 2), ("F4", 2), ("A4", 1), ("G4", 1), ("E4", 4),
             ("A4", 2), ("C5", 1), ("D5", 1), ("E5", 2), ("C5", 2), ("B4", 2), ("G4", 1), ("B4", 1), ("A4", 4)]
    qbass = [("A2", 4), ("C3", 4), ("D3", 4), ("E2", 4), ("A2", 4), ("C3", 4), ("G2", 4), ("A2", 4)]
    write("BriefingTune.wav", tune(76, quiet, qbass, kind="tri"), 0.26)
    write("DebriefTune.wav", tune(120, [("D5", 0.5), ("F5", 0.5), ("A5", 0.5), ("D6", 1.5), ("C6", 0.5), ("A5", 0.5), ("D6", 2)],
                                  [("D3", 1), ("A2", 1), ("F2", 1), ("D3", 3)], kind="pulse"), 0.36)
    write("GameOverTune.wav", tune(60, [("A4", 1), ("F4", 1), ("E4", 1), ("C4", 1), ("D4", 4)], [("D3", 2), ("Bb2", 2), ("A2", 2), ("D2", 2)], kind="tri"), 0.42)


if __name__ == "__main__":
    main()
