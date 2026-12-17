"""
CTRL-ZED combat sound effects generator.

Short synthesised one-shots for the arena battle, made from oscillators and noise so
they are fully original and match the soundtrack's chiptune/synth palette.

Usage (needs numpy + scipy):
    python sfx.py <output_dir>

Writes 16-bit mono 44.1 kHz .wav files. Each sound is short (under ~0.6 s) because
shots and hits can fire many times a second.
"""
import os
import sys
import wave

import numpy as np
from scipy.signal import butter, sosfilt

SR = 44100
RNG = np.random.default_rng(11)


def t_axis(seconds):
    return np.arange(int(SR * seconds)) / SR


def lowpass(x, cutoff):
    return sosfilt(butter(2, min(cutoff, SR * 0.45), "low", fs=SR, output="sos"), x)


def highpass(x, cutoff):
    return sosfilt(butter(2, cutoff, "high", fs=SR, output="sos"), x)


def bandpass(x, lo, hi):
    return sosfilt(butter(2, [lo, hi], "band", fs=SR, output="sos"), x)


def sweep_phase(f0, f1, seconds, curve="exp"):
    """Phase (in cycles) of a tone gliding from f0 to f1."""
    t = t_axis(seconds)
    k = t / seconds
    f = f0 * (f1 / f0) ** k if curve == "exp" else f0 + (f1 - f0) * k
    return np.cumsum(f) / SR


def square(phase, duty=0.5):
    return np.where((phase % 1.0) < duty, 1.0, -1.0)


def saw(phase):
    return 2.0 * (phase % 1.0) - 1.0


def tri(phase):
    return 4.0 * np.abs((phase % 1.0) - 0.5) - 1.0


def decay(seconds, tau, attack=0.002):
    t = t_axis(seconds)
    env = np.exp(-t / tau)
    a = int(SR * attack)
    if a > 0:
        env[:a] *= np.linspace(0.0, 1.0, a)
    return env


def crush(x, bits=6, hold=3):
    """Lo-fi: sample-and-hold plus bit reduction."""
    y = np.repeat(x[::hold], hold)[: len(x)]
    steps = 2 ** (bits - 1)
    return np.round(y * steps) / steps


def noise(seconds):
    return RNG.uniform(-1.0, 1.0, int(SR * seconds))


def fit(x, n):
    out = np.zeros(n)
    out[: min(n, len(x))] = x[:n]
    return out


def finish(x, peak_db):
    x = x - np.mean(x)
    fade = min(len(x), int(SR * 0.004))
    x[-fade:] *= np.linspace(1.0, 0.0, fade)
    return x / (np.max(np.abs(x)) + 1e-9) * 10 ** (peak_db / 20)


# ------------------------------------------------------------------------- sounds

def zap():
    """A ship's shot landing on malware: a quick downward pew with a click."""
    d = 0.09
    tone = square(sweep_phase(1500, 420, d), duty=0.35) * decay(d, 0.028)
    click = highpass(noise(0.012), 3000) * decay(0.012, 0.003)
    return finish(lowpass(tone, 6500) + 0.5 * fit(click, len(tone)), -6)


def enemy_pop():
    """Malware deleted: a crunchy pixel burst and a falling blip."""
    d = 0.22
    burst = crush(bandpass(noise(d), 300, 5000), bits=5, hold=4) * decay(d, 0.045)
    blip = square(sweep_phase(900, 180, d)) * decay(d, 0.06, attack=0.004)
    return finish(burst + 0.45 * blip, -4)


def ship_hit():
    """A defender ship takes damage: a short low thud with digital grit."""
    d = 0.14
    thud = np.sin(2 * np.pi * sweep_phase(170, 55, d)) * decay(d, 0.05)
    grit = crush(lowpass(noise(d), 2500), bits=4, hold=6) * decay(d, 0.025)
    return finish(thud + 0.35 * grit, -5)


def ship_down():
    """A ship goes offline: a glitchy power-down sweep."""
    d = 0.55
    t = t_axis(d)
    tone = saw(sweep_phase(620, 70, d)) + 0.5 * square(sweep_phase(310, 35, d))
    gate = np.where(((t * 28.0) % 1.0) < 0.6, 1.0, 0.35)          # stutter
    env = decay(d, 0.22, attack=0.004)
    hiss = lowpass(noise(d), 3000) * decay(d, 0.08)
    out = crush(lowpass(tone * gate, 3500), bits=6, hold=2) * env + 0.25 * hiss
    return finish(out, -5)


def core_hit():
    """The city OS core is breached: a heavy bass hit with a two-tone warning."""
    d = 0.42
    bass = np.sin(2 * np.pi * sweep_phase(95, 42, d)) * decay(d, 0.14)
    crunch = crush(bandpass(noise(d), 150, 2500), bits=4, hold=5) * decay(d, 0.04)
    alarm = np.zeros(int(SR * d))
    for i, f in enumerate((660.0, 440.0)):
        s = int(SR * (0.02 + i * 0.075))
        seg = square(np.arange(int(SR * 0.065)) * f / SR) * decay(0.065, 0.03, attack=0.003)
        alarm[s:s + len(seg)] += seg
    return finish(bass + 0.4 * crunch + 0.22 * lowpass(alarm, 4000), -3)


def skill_cast():
    """A ship fires its skill: a fast rising arpeggio with a little echo."""
    notes = (659.26, 830.61, 987.77, 1318.51)   # E5 G#5 B5 E6
    step, d = 0.045, 0.42
    out = np.zeros(int(SR * d))
    for i, f in enumerate(notes):
        s = int(SR * i * step)
        n = int(SR * 0.12)
        ph = np.arange(n) * f / SR
        seg = (0.6 * square(ph, duty=0.25) + 0.4 * tri(ph)) * decay(0.12, 0.05, attack=0.003)
        out[s:s + n] += seg[: len(out) - s]
    echo = int(SR * 0.09)
    out[echo:] += 0.35 * out[:-echo]
    return finish(lowpass(out, 7000), -6)


SOUNDS = {
    "SFX_Combat_Zap": zap,
    "SFX_Combat_EnemyPop": enemy_pop,
    "SFX_Combat_ShipHit": ship_hit,
    "SFX_Combat_ShipDown": ship_down,
    "SFX_Combat_CoreHit": core_hit,
    "SFX_Combat_Skill": skill_cast,
}


def write_wav(path, x):
    data = (np.clip(x, -1.0, 1.0) * 32767).astype("<i2")
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(data.tobytes())


def main():
    out_dir = sys.argv[1] if len(sys.argv) > 1 else "."
    os.makedirs(out_dir, exist_ok=True)
    for name, build in SOUNDS.items():
        path = os.path.join(out_dir, name + ".wav")
        write_wav(path, build())
        print("wrote", path)


if __name__ == "__main__":
    main()
