"""
CTRL-ZED original soundtrack generator.

Every sound here is synthesised from scratch (oscillators, noise, filters), so the
output is fully original and free of third-party copyright.

Usage (needs numpy + scipy, and ffmpeg on PATH for .ogg export):
    python compose.py <output_dir>

Loops are rendered so the end flows into the start with no gap (effect tails are
wrapped around), and exported as Ogg Vorbis, which Unity loops seamlessly
(MP3 adds encoder padding that causes an audible gap at the loop point).
"""
import os
import subprocess
import sys
import wave

import numpy as np
from scipy.signal import butter, sosfilt

SR = 44100
RNG = np.random.default_rng(7)

# --------------------------------------------------------------------------- notes

NOTE_INDEX = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}


def midi(name):
    """'C#4' / 'Eb5' / 'A3' -> MIDI number."""
    letter, rest = name[0], name[1:]
    acc = 0
    while rest and rest[0] in "#b":
        acc += 1 if rest[0] == "#" else -1
        rest = rest[1:]
    return 12 * (int(rest) + 1) + NOTE_INDEX[letter] + acc


def hz(m):
    return 440.0 * 2 ** ((m - 69) / 12)


def chord(*names):
    return [midi(n) for n in names]


def parse_line(text, start_beat=0.0):
    """'E5:1 D5:.5 r:1' -> [(beat, dur, midi)] (r = rest)."""
    events, beat = [], start_beat
    for tok in text.split():
        name, dur = tok.split(":")
        dur = float(dur)
        if name != "r":
            events.append((beat, dur, midi(name)))
        beat += dur
    return events, beat


# --------------------------------------------------------------------- DSP helpers

def lowpass(x, cutoff, order=2):
    cutoff = min(cutoff, SR * 0.45)
    return sosfilt(butter(order, cutoff, "low", fs=SR, output="sos"), x)


def highpass(x, cutoff, order=2):
    return sosfilt(butter(order, cutoff, "high", fs=SR, output="sos"), x)


def bandpass(x, lo, hi, order=2):
    return sosfilt(butter(order, [lo, hi], "band", fs=SR, output="sos"), x)


def polyblep(t, dt):
    out = np.zeros_like(t)
    dt = np.broadcast_to(dt, t.shape)
    m = t < dt
    x = t[m] / dt[m]
    out[m] = x + x - x * x - 1.0
    m = t > 1.0 - dt
    x = (t[m] - 1.0) / dt[m]
    out[m] = x * x + x + x + 1.0
    return out


def phase(freq, n, start=0.0):
    f = np.broadcast_to(freq, (n,)).astype(float)
    return (start + np.cumsum(f) / SR) % 1.0, f / SR


def saw(freq, n, start=None):
    t, dt = phase(freq, n, RNG.random() if start is None else start)
    return 2.0 * t - 1.0 - polyblep(t, dt)


def pulse(freq, n, duty=0.5):
    t, dt = phase(freq, n, 0.0)
    a = 2.0 * t - 1.0 - polyblep(t, dt)
    t2 = (t + (1.0 - duty)) % 1.0
    b = 2.0 * t2 - 1.0 - polyblep(t2, dt)
    return 0.5 * (a - b)


def sine(freq, n, start=0.0):
    t, _ = phase(freq, n, start)
    return np.sin(2 * np.pi * t)


def adsr(n, a, d, s, r, gate):
    """Envelope of length n samples; gate = held length in samples."""
    env = np.zeros(n)
    a_n, d_n, r_n = max(1, int(a * SR)), max(1, int(d * SR)), max(1, int(r * SR))
    gate = max(1, min(gate, n))
    idx = np.arange(n)
    env = np.where(idx < a_n, idx / a_n, s + (1 - s) * np.exp(-(idx - a_n) / d_n * 3.0))
    level_at_gate = env[gate - 1]
    after = idx >= gate
    env[after] = level_at_gate * np.exp(-(idx[after] - gate) / r_n * 4.0)
    return env


def comb(x, d, g):
    y = x.copy()
    for s in range(d, len(x), d):
        e = min(s + d, len(x))
        y[s:e] += g * y[s - d:e - d]
    return y


def allpass(x, d, g):
    u = -g * x
    u[d:] += x[:-d]
    return comb(u, d, g)


def reverb(x, size=1.0, damp=5000):
    """Small Schroeder reverb, mono in -> stereo out."""
    out = []
    for offs in (0, 23):
        combs = [int((n + offs) * size) for n in (1557, 1617, 1491, 1422)]
        y = np.zeros_like(x)
        for d in combs:
            y += comb(x, d, 0.80) * 0.25
        for d in (225 + offs, 556 + offs):
            y = allpass(y, d, 0.5)
        out.append(lowpass(y, damp).astype(np.float32))
    return np.stack(out, axis=1)


def echo(x, delay_s, fb=0.35):
    d = int(delay_s * SR)
    shifted = np.zeros_like(x)
    shifted[d:] = x[:-d]
    return comb(shifted, d, fb)


def pan(mono, p):
    """p in [-1, 1] -> stereo (equal power)."""
    a = (p + 1) * np.pi / 4
    return np.stack([mono * np.cos(a), mono * np.sin(a)], axis=1)


# ---------------------------------------------------------------------- instruments

def inst_kick(vel=1.0):
    n = int(0.35 * SR)
    t = np.arange(n) / SR
    f = 45 + 110 * np.exp(-t * 32)
    body = sine(f, n) * np.exp(-t * 9)
    click = highpass(RNG.standard_normal(n), 3000) * np.exp(-t * 300) * 0.25
    return np.tanh((body + click) * 1.6) * vel


def inst_snare(vel=1.0):
    n = int(0.25 * SR)
    t = np.arange(n) / SR
    noise = bandpass(RNG.standard_normal(n), 1200, 7000) * np.exp(-t * 18)
    tone = sine(190 * (1 + 0.3 * np.exp(-t * 40)), n) * np.exp(-t * 30)
    return (noise * 0.7 + tone * 0.6) * vel


def inst_hat(vel=1.0, open_=False):
    n = int((0.25 if open_ else 0.06) * SR)
    t = np.arange(n) / SR
    noise = highpass(RNG.standard_normal(n), 7500, 4)
    return noise * np.exp(-t * (14 if open_ else 70)) * 0.35 * vel


def inst_crash(vel=1.0):
    n = int(1.6 * SR)
    t = np.arange(n) / SR
    noise = highpass(RNG.standard_normal(n), 4000, 2)
    return noise * np.exp(-t * 2.6) * 0.3 * vel


def inst_tom(m, vel=1.0):
    n = int(0.4 * SR)
    t = np.arange(n) / SR
    f = hz(m) * (1 + 0.6 * np.exp(-t * 25))
    return sine(f, n) * np.exp(-t * 8) * vel


def inst_bass(m, dur, vel=1.0, cutoff=900, sub=0.6):
    gate = int(dur * SR)
    n = gate + int(0.08 * SR)
    f = hz(m)
    x = saw(f, n) * 0.7 + sine(f / 2 if sub < 0 else f, n) * abs(sub)
    x = lowpass(x, cutoff * (0.6 + 0.4 * vel), 2)
    return x * adsr(n, 0.004, 0.15, 0.7, 0.05, gate) * vel


def inst_pluck(m, dur, vel=1.0, bright=3500, decay=9.0):
    gate = int(dur * SR)
    n = gate + int(0.25 * SR)
    t = np.arange(n) / SR
    f = hz(m)
    x = saw(f, n) * 0.5 + pulse(f * 1.003, n, 0.3) * 0.5
    x = lowpass(x, bright, 2)
    return x * np.exp(-t * decay) * adsr(n, 0.002, 0.05, 1.0, 0.1, gate) * vel


def inst_lead(m, dur, vel=1.0, duty=0.25, cutoff=5000, vib=0.004):
    gate = int(dur * SR)
    n = gate + int(0.12 * SR)
    t = np.arange(n) / SR
    vib_env = np.clip((t - 0.18) * 4, 0, 1)
    f = hz(m) * (1 + vib * vib_env * np.sin(2 * np.pi * 5.5 * t))
    x = pulse(f, n, duty) * 0.6 + saw(f * 1.004, n) * 0.4
    x = lowpass(x, cutoff, 2)
    return x * adsr(n, 0.008, 0.2, 0.75, 0.08, gate) * vel


def inst_pad(m, dur, vel=1.0, cutoff=1800):
    """Supersaw pad, returns stereo."""
    gate = int(dur * SR)
    n = gate + int(0.6 * SR)
    f = hz(m)
    detunes = (-0.012, -0.006, 0.0, 0.006, 0.012)
    left = sum(saw(f * (1 + d), n) for d in detunes[:3])
    right = sum(saw(f * (1 + d), n) for d in detunes[2:])
    env = adsr(n, 0.35, 0.5, 0.85, 0.5, gate) * vel / 3
    return np.stack([lowpass(left, cutoff) * env, lowpass(right, cutoff) * env], axis=1)


def inst_bell(m, dur, vel=1.0):
    gate = int(dur * SR)
    n = gate + int(1.2 * SR)
    t = np.arange(n) / SR
    f = hz(m)
    mod = sine(f * 3.5, n) * (2.2 * np.exp(-t * 6))
    x = np.sin(2 * np.pi * f * t + mod)
    return x * np.exp(-t * 2.2) * adsr(n, 0.002, 0.1, 1.0, 0.4, gate) * vel


# ------------------------------------------------------------------------- the mixer

class Track:
    """Collects notes on named buses, then mixes them into a seamless stereo loop."""

    def __init__(self, bpm, bars, loop=True, tail_s=0.0):
        self.bpm = bpm
        self.spb = 60.0 / bpm
        self.loop = loop
        self.length = int(bars * 4 * self.spb * SR) + (0 if loop else int(tail_s * SR))
        self.buses = {}
        self.kicks = []

    def bus(self, name):
        if name not in self.buses:
            self.buses[name] = np.zeros((self.length, 2), dtype=np.float32)
        return self.buses[name]

    def add(self, name, beat, audio, p=0.0):
        if audio.ndim == 1:
            audio = pan(audio, p)
        buf = self.bus(name)
        start = int(beat * self.spb * SR)
        n = len(audio)
        if self.loop:
            idx = (np.arange(n) + start) % self.length
            np.add.at(buf, idx, audio)
        else:
            end = min(start + n, self.length)
            buf[start:end] += audio[: end - start]

    def beats(self, b):
        return b * self.spb

    # convenience note writers --------------------------------------------------
    def notes(self, name, events, fn, p=0.0, **kw):
        for beat, dur, m in events:
            self.add(name, beat, fn(m, self.beats(dur), **kw), p)

    def kick(self, beat, vel=1.0):
        self.kicks.append(beat)
        self.add("drums", beat, inst_kick(vel))

    def sidechain(self, depth=0.5, release=0.16):
        n = self.length
        k = np.exp(-np.arange(int(release * 5 * SR)) / (release * SR)).astype(np.float32)
        env = np.zeros(n, dtype=np.float32)
        for b in self.kicks:
            s = int(b * self.spb * SR) % n
            idx = (np.arange(len(k)) + s) % n if self.loop else np.arange(s, min(s + len(k), n))
            env[idx] = np.maximum(env[idx], k[: len(idx)])
        return (1 - depth * env)[:, None]

    def mixdown(self, levels, sends, duck=None, verb_size=1.0, echo_s=None, echo_buses=()):
        """levels: bus -> gain; sends: bus -> reverb send; duck: (depth, [buses])."""
        n = self.length
        gain_duck = self.sidechain(duck[0]) if duck else None
        dry = np.zeros((n, 2), dtype=np.float32)
        send = np.zeros(n, dtype=np.float32)
        echo_in = np.zeros(n, dtype=np.float32)
        for name in list(self.buses):
            x = self.buses.pop(name) * levels.get(name, 1.0)
            if duck and name in duck[1]:
                x *= gain_duck
            dry += x
            mono = x.mean(axis=1)
            send += mono * sends.get(name, 0.0)
            if name in echo_buses:
                echo_in += mono
            del x, mono

        def fx(signal, fn):
            # Run effects over two copies so tails from the end flow into the loop start.
            if not self.loop:
                return fn(signal.astype(np.float32))
            tail = min(n, int(6 * SR))  # effect tails die out well within 6 s
            return fn(np.concatenate([signal[-tail:], signal]))[-n:]

        dry += (fx(send, lambda s: reverb(s, verb_size)) * 0.9).astype(np.float32)
        if echo_s:
            e = fx(echo_in, lambda s: lowpass(echo(s, echo_s, 0.38), 3500)).astype(np.float32) * 0.28
            dry += np.stack([e, np.roll(e, int(0.011 * SR))], axis=1)
        for ch in range(2):
            dry[:, ch] = highpass(dry[:, ch], 28)
        dry /= np.max(np.abs(dry)) + 1e-9
        np.tanh(dry * 1.25, out=dry)
        dry *= 0.89 / np.tanh(1.25)
        return dry


# ----------------------------------------------------------------- drum pattern helpers

def drums_four_floor(t, bars, start_bar=0, hats16=True, open_hat=True, snare=True, vel=1.0):
    for bar in range(start_bar, start_bar + bars):
        b0 = bar * 4
        for q in range(4):
            t.kick(b0 + q, vel)
            if snare and q in (1, 3):
                t.add("drums", b0 + q, inst_snare(0.9 * vel))
            if open_hat:
                t.add("drums", b0 + q + 0.5, inst_hat(0.7 * vel, open_=True), 0.25)
        steps = 16 if hats16 else 8
        for s in range(steps):
            beat = b0 + s * 4 / steps
            accent = 1.0 if s % 2 == 0 else 0.6
            if not (open_hat and abs((beat - b0) % 1 - 0.5) < 1e-6):
                t.add("drums", beat, inst_hat(0.55 * accent * vel), -0.25)


def arp(t, bus, chords_per_bar, bar_from, bar_to, step, pattern, fn, octave=12, p=0.0, **kw):
    """chords_per_bar: list of chord lists, one per bar (looped)."""
    for bar in range(bar_from, bar_to):
        ch = chords_per_bar[bar % len(chords_per_bar)]
        tones = sorted(ch) + [x + octave for x in sorted(ch)]
        for i in range(int(4 / step)):
            m = tones[pattern[i % len(pattern)] % len(tones)]
            t.add(bus, bar * 4 + i * step, fn(m, t.beats(step * 0.9), **kw), p)


# =============================================================================== tracks

def track_title():
    """'Boot Sequence' — StartMenu. Slow, mysterious, A minor, 84 BPM."""
    t = Track(84, 16)
    prog = [  # 2 bars each
        chord("A3", "C4", "E4", "G4"),
        chord("F3", "A3", "C4", "E4"),
        chord("D3", "F3", "A3", "C4", "E4"),
        chord("E3", "A3", "B3", "E4"),
    ]
    prog[3:] = [chord("E3", "A3", "B3", "E4")]
    bars = [prog[0], prog[0], prog[1], prog[1], prog[2], prog[2], prog[3], chord("E3", "G#3", "B3", "E4")]
    roots = ["A1", "A1", "F1", "F1", "D2", "D2", "E2", "E2"]
    for rep in range(2):
        for i, ch in enumerate(bars):
            bar = rep * 8 + i
            for m in ch:
                t.add("pad", bar * 4, inst_pad(m, t.beats(4), 0.55, cutoff=1400))
            t.add("bass", bar * 4, inst_bass(midi(roots[i]), t.beats(3.8), 0.8, cutoff=400))
    arp(t, "arp", bars, 0, 16, 0.25, [0, 2, 4, 6, 4, 2, 1, 3], inst_pluck, p=0.3, bright=2600, decay=10)
    # bell melody on the second pass
    mel, _ = parse_line(
        "E5:1.5 D5:.5 C5:1 B4:1 A4:3 r:1 "
        "C5:1.5 A4:.5 C5:1 E5:1 F5:2 E5:2 "
        "D5:1.5 E5:.5 F5:1 A5:1 G5:2 F5:1 E5:1 "
        "E5:1.5 D5:.5 B4:2 G#4:3 r:1",
        start_beat=32,
    )
    t.notes("bell", mel, inst_bell, p=-0.15, vel=0.55)
    # heartbeat kick + soft hats on the second pass
    for bar in range(8, 16):
        t.kick(bar * 4, 0.55)
        t.kick(bar * 4 + 2.5, 0.35)
        t.add("drums", bar * 4 + 1, inst_hat(0.4, True), 0.3)
        t.add("drums", bar * 4 + 3, inst_hat(0.4, True), 0.3)
    return t.mixdown(
        levels={"pad": 0.55, "bass": 0.55, "arp": 0.3, "bell": 0.45, "drums": 0.6},
        sends={"pad": 0.45, "arp": 0.4, "bell": 0.6, "drums": 0.1},
        verb_size=1.3,
        echo_s=t.beats(0.75),
        echo_buses=("arp", "bell"),
    )


def track_hub():
    """'Safe Mode' — Hub/MainMenu. Chill, warm, D major, 98 BPM, long loop."""
    t = Track(98, 32)
    bars = [
        chord("D3", "F#3", "A3", "C#4"),
        chord("B2", "D3", "F#3", "A3"),
        chord("G2", "B2", "D3", "F#3"),
        chord("A2", "C#3", "E3", "F#3"),
    ]
    roots = ["D2", "B1", "G1", "A1"]
    for bar in range(32):
        ch = bars[bar % 4]
        for m in ch:
            t.add("pad", bar * 4, inst_pad(m + 12, t.beats(4), 0.4, cutoff=1100))
        r = midi(roots[bar % 4])
        if not 16 <= bar < 20:
            for beat, dur in ((0, 1.5), (1.5, 0.5), (2.5, 1.0), (3.5, 0.5)):
                m = r + (12 if beat == 3.5 else 0)
                t.add("bass", bar * 4 + beat, inst_bass(m, t.beats(dur * 0.9), 0.8, cutoff=700))
    arp(t, "arp", bars, 0, 32, 0.5, [0, 2, 4, 3, 5, 2, 4, 1], inst_pluck, octave=12, p=0.35, bright=2200, decay=7)
    # drums: laid-back, off in the breakdown
    for bar in range(32):
        if 16 <= bar < 24:
            continue
        b0 = bar * 4
        t.kick(b0, 0.8)
        t.kick(b0 + 2.5, 0.6)
        t.add("drums", b0 + 1, inst_snare(0.45), 0.1)
        t.add("drums", b0 + 3, inst_snare(0.45), 0.1)
        for s in range(8):
            swing = 0.08 if s % 2 else 0.0
            t.add("drums", b0 + s * 0.5 + swing, inst_hat(0.45 if s % 2 else 0.6), -0.3)
    melody = (
        "F#5:1.5 E5:.5 D5:1 A4:1 B4:1 D5:1 F#5:1.5 E5:.5 "
        "D5:1.5 E5:.5 F#5:2 E5:3 r:1 "
        "A5:1.5 F#5:.5 E5:1 D5:1 F#5:1 E5:.5 D5:.5 B4:2 "
        "G5:1 F#5:1 D5:1 B4:1 C#5:2 E5:1 r:1"
    )
    for start in (8, 24):
        ev, _ = parse_line(melody, start_beat=start * 4)
        t.notes("lead", ev, inst_lead, p=-0.1, vel=0.5, duty=0.5, cutoff=2400, vib=0.005)
    counter, _ = parse_line("A5:2 F#5:2 F#5:2 D5:2 B5:2 G5:2 A5:4 " * 2, start_beat=64)
    t.notes("bell", counter, inst_bell, p=0.2, vel=0.5)
    return t.mixdown(
        levels={"pad": 0.45, "bass": 0.6, "arp": 0.28, "lead": 0.4, "bell": 0.4, "drums": 0.55},
        sends={"pad": 0.35, "arp": 0.3, "lead": 0.35, "bell": 0.55, "drums": 0.08},
        duck=(0.3, ["pad", "bass"]),
        echo_s=t.beats(0.75),
        echo_buses=("lead", "bell"),
    )


def track_battle():
    """'Firewall' — auto-battle. Driving synthwave, E minor, 132 BPM."""
    t = Track(132, 32)
    a_bars = [chord("E3", "G3", "B3"), chord("C3", "E3", "G3"), chord("G2", "B2", "D3"), chord("D3", "F#3", "A3")]
    b_bars = [chord("A2", "C3", "E3"), chord("C3", "E3", "G3"), chord("D3", "F#3", "A3"), chord("B2", "D#3", "F#3")]
    a_roots, b_roots = ["E2", "C2", "G1", "D2"], ["A1", "C2", "D2", "B1"]
    plan = []
    for bar in range(32):
        in_b = 16 <= bar < 24
        plan.append(((b_bars if in_b else a_bars)[bar % 4], (b_roots if in_b else a_roots)[bar % 4]))
    for bar, (ch, root) in enumerate(plan):
        for m in ch:
            t.add("pad", bar * 4, inst_pad(m + 12, t.beats(4), 0.5, cutoff=2200))
        r = midi(root)
        for e in range(8):  # octave-pumping 8th bass
            m = r + (12 if e % 2 else 0)
            t.add("bass", bar * 4 + e * 0.5, inst_bass(m, t.beats(0.42), 0.9 if e % 2 == 0 else 0.75, cutoff=1300))
    arp(t, "arp", [c for c, _ in plan], 0, 32, 0.25, [0, 1, 2, 3, 2, 1, 4, 2], inst_pluck, octave=12, p=-0.35, bright=4000, decay=14)
    drums_four_floor(t, 32)
    for bar in (0, 8, 16, 24):
        t.add("drums", bar * 4, inst_crash(0.8), 0.2)
    # fill before each section
    for bar in (7, 15, 23, 31):
        for i, m in enumerate(["A3", "A3", "F3", "F3", "D3", "D3", "A2", "A2"]):
            t.add("drums", bar * 4 + 2 + i * 0.25, inst_tom(midi(m), 0.6), -0.3 + i * 0.08)
    mel_a = (
        "E5:.75 B4:.75 E5:.5 G5:1 F#5:.5 E5:.5 "
        "G5:.75 E5:.75 C5:.5 E5:1 G5:1 "
        "B5:.75 A5:.75 G5:.5 D5:1 G5:1 "
        "F#5:1.5 E5:.5 D5:1 A4:1 "
        "E5:.75 B4:.75 E5:.5 G5:1 A5:.5 B5:.5 "
        "C6:1.5 B5:.5 G5:1 E5:1 "
        "D6:.75 B5:.75 G5:.5 A5:.5 G5:.5 D5:1 "
        "F#5:2 A5:1 F#5:1"
    )
    mel_b = (
        "A5:1 C6:.5 B5:.5 A5:1 E5:1 "
        "G5:1.5 E5:.5 C5:1 E5:1 "
        "F#5:1 A5:1 D6:1 C6:.5 A5:.5 "
        "B5:2 A5:.5 F#5:.5 D#5:1 "
        "A5:.5 B5:.5 C6:1 B5:.5 A5:.5 E5:1 "
        "G5:.5 A5:.5 G5:1 E5:1 C5:1 "
        "D5:.5 F#5:.5 A5:1 D6:1 F#6:1 "
        "D#6:2 B5:2"
    )
    for start, line, harm in ((8, mel_a, False), (16, mel_b, False), (24, mel_a, True)):
        ev, _ = parse_line(line, start_beat=start * 4)
        t.notes("lead", ev, inst_lead, p=0.05, vel=0.7, duty=0.25, cutoff=5500)
        if harm:  # an octave below for the last pass, a little wider
            low = [(b, d, m - 12) for b, d, m in ev]
            t.notes("lead", low, inst_lead, p=-0.2, vel=0.4, duty=0.5, cutoff=3000)
    return t.mixdown(
        levels={"pad": 0.4, "bass": 0.65, "arp": 0.26, "lead": 0.5, "drums": 0.75},
        sends={"pad": 0.3, "arp": 0.25, "lead": 0.3, "drums": 0.06},
        duck=(0.55, ["pad", "bass", "arp"]),
        verb_size=0.9,
        echo_s=t.beats(0.75),
        echo_buses=("lead",),
    )


def track_boss():
    """'Kernel Panic' — boss stages. Dark and urgent, C minor, 148 BPM."""
    t = Track(148, 32)
    bars = [chord("C3", "Eb3", "G3"), chord("Ab2", "C3", "Eb3"), chord("F2", "Ab2", "C3"), chord("G2", "B2", "D3")]
    roots = ["C2", "Ab1", "F1", "G1"]
    for bar in range(32):
        ch = bars[bar % 4]
        for m in ch:
            t.add("pad", bar * 4, inst_pad(m + 12, t.beats(4), 0.45, cutoff=2600))
        r = midi(roots[bar % 4])
        # driving 16th bass with accents
        for s in range(16):
            m = r + (12 if s in (3, 6, 11, 14) else 0)
            vel = 1.0 if s % 4 == 0 else 0.7
            t.add("bass", bar * 4 + s * 0.25, inst_bass(m, t.beats(0.2), vel, cutoff=1600, sub=0.4))
    for bar in range(32):
        b0 = bar * 4
        for k in (0, 1, 2, 2.75, 3) if bar % 2 else (0, 0.75, 1, 2, 3, 3.5):
            t.kick(b0 + k, 1.0)
        t.add("drums", b0 + 1, inst_snare(1.0))
        t.add("drums", b0 + 3, inst_snare(1.0))
        for s in range(16):
            t.add("drums", b0 + s * 0.25, inst_hat(0.5 if s % 2 else 0.8), -0.3)
        if bar % 8 == 7:
            for i in range(8):
                t.add("drums", b0 + 2 + i * 0.25, inst_snare(0.4 + i * 0.07), 0.1)
    for bar in (0, 8, 16, 24):
        t.add("drums", bar * 4, inst_crash(1.0), -0.2)
    riff = (
        "C5:.5 G4:.5 C5:.5 Eb5:.5 D5:.5 C5:.5 G5:1 "
        "Ab5:.5 G5:.5 Eb5:.5 C5:.5 Eb5:1 Ab5:1 "
        "F5:.5 Ab5:.5 C6:1 Bb5:.5 Ab5:.5 F5:1 "
        "G5:1.5 B5:.5 D6:1 B5:1 "
        "C6:1 G5:.5 Eb5:.5 C6:.5 D6:.5 Eb6:1 "
        "C6:1 Ab5:1 Eb5:.5 F5:.5 G5:1 "
        "Ab5:.5 G5:.5 F5:.5 Eb5:.5 F5:1 C6:1 "
        "B5:2 D6:1 G6:1"
    )
    for start in (8, 24):
        ev, _ = parse_line(riff, start_beat=start * 4)
        t.notes("lead", ev, inst_lead, p=0.0, vel=0.75, duty=0.5, cutoff=6500, vib=0.006)
        t.notes("lead", [(b, d, m - 12) for b, d, m in ev], inst_lead, p=0.0, vel=0.35, duty=0.25, cutoff=3000)
    # menacing bell stabs in the second section
    arp(t, "arp", bars, 16, 24, 0.5, [0, 2, 1, 2], inst_pluck, octave=12, p=0.4, bright=5000, decay=16)
    return t.mixdown(
        levels={"pad": 0.35, "bass": 0.6, "arp": 0.3, "lead": 0.5, "drums": 0.8},
        sends={"pad": 0.25, "arp": 0.3, "lead": 0.25, "drums": 0.05},
        duck=(0.5, ["pad", "bass"]),
        verb_size=0.85,
        echo_s=t.beats(0.5),
        echo_buses=("lead",),
    )


def stinger_victory():
    """Stage clear jingle (not looped)."""
    t = Track(140, 2, loop=False, tail_s=2.0)
    ev, _ = parse_line("C5:.25 E5:.25 G5:.25 C6:.25 E6:.25 G6:.25 r:.5 C6:3")
    t.notes("lead", ev, inst_lead, vel=0.8, duty=0.25, cutoff=7000)
    for m in chord("C4", "E4", "G4", "B4"):
        t.add("pad", 2, inst_pad(m, t.beats(3), 0.7, cutoff=3000))
    t.add("bass", 2, inst_bass(midi("C2"), t.beats(3), 1.0, cutoff=800))
    t.add("drums", 2, inst_crash(1.0))
    t.kick(2)
    for i, m in enumerate(["G5", "C6", "E6", "G6"]):
        t.add("bell", 2 + i * 0.25, inst_bell(midi(m), t.beats(1), 0.5), -0.4 + i * 0.25)
    return t.mixdown(
        levels={"lead": 0.6, "pad": 0.5, "bass": 0.5, "bell": 0.4, "drums": 0.6},
        sends={"lead": 0.3, "pad": 0.4, "bell": 0.6},
    )


def stinger_defeat():
    """Run failed jingle (not looped)."""
    t = Track(90, 2, loop=False, tail_s=2.5)
    ev, _ = parse_line("G4:.5 F#4:.5 F4:.5 E4:2.5")
    t.notes("lead", ev, inst_lead, vel=0.7, duty=0.5, cutoff=2500, vib=0.012)
    for m in chord("C3", "Eb3", "G3", "Bb3"):
        t.add("pad", 1.5, inst_pad(m, t.beats(2.5), 0.6, cutoff=1200))
    t.add("bass", 1.5, inst_bass(midi("C2"), t.beats(2.5), 0.9, cutoff=400))
    t.add("drums", 1.5, inst_tom(midi("C3"), 0.8))
    return t.mixdown(
        levels={"lead": 0.6, "pad": 0.55, "bass": 0.6, "drums": 0.6},
        sends={"lead": 0.4, "pad": 0.5},
        verb_size=1.3,
    )


# name -> (builder, target loudness in LUFS). Calm screens sit lower than combat so
# the player hears the step up in energy, and long Hub sessions don't tire the ear.
TRACKS = {
    "BGM_Title_BootSequence": (track_title, -17.0),
    "BGM_Hub_SafeMode": (track_hub, -17.0),
    "BGM_Battle_Firewall": (track_battle, -14.5),
    "BGM_Boss_KernelPanic": (track_boss, -13.5),
    "Jingle_StageClear": (stinger_victory, -14.0),
    "Jingle_RunFailed": (stinger_defeat, -15.0),
}


def measure_lufs(path):
    log = subprocess.run(
        ["ffmpeg", "-hide_banner", "-nostats", "-i", path, "-af", "ebur128", "-f", "null", "-"],
        capture_output=True, text=True,
    ).stderr
    summary = log[log.rfind("Summary:"):]
    for line in summary.splitlines():
        line = line.strip()
        if line.startswith("I:"):
            return float(line.split()[1])
    raise RuntimeError("could not measure loudness of " + path)


def write_wav(path, audio):
    data = (np.clip(audio, -1, 1) * 32767).astype("<i2")
    with wave.open(path, "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(data.tobytes())


def main():
    out_dir = sys.argv[1] if len(sys.argv) > 1 else "out"
    only = sys.argv[2:] or list(TRACKS)
    os.makedirs(out_dir, exist_ok=True)
    for name in only:
        build, target = TRACKS[name]
        audio = build()
        wav = os.path.join(out_dir, name + ".wav")
        write_wav(wav, audio)
        gain_db = target - measure_lufs(wav)
        ogg = os.path.join(out_dir, name + ".ogg")
        subprocess.run(
            ["ffmpeg", "-y", "-loglevel", "error", "-i", wav, "-af", f"volume={gain_db:.2f}dB",
             "-c:a", "libvorbis", "-q:a", "6", ogg],
            check=True,
        )
        os.remove(wav)
        print(f"{name}: {len(audio) / SR:.1f}s, {target} LUFS -> {ogg}")


if __name__ == "__main__":
    main()
