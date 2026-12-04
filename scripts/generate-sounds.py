#!/usr/bin/env python3
"""Generates GameAtlas's UI sounds from scratch (sine tones, sweeps and filtered noise).

The sounds are original works made by this script and are dedicated to the public domain (CC0 1.0).
Run it again to regenerate src/GameAtlas.App/Assets/Sounds/*.wav. Standard library only.
"""
import math, os, random, struct, wave

RATE = 44100
OUT = os.path.join(os.path.dirname(__file__), "..", "src", "GameAtlas.App", "Assets", "Sounds")


def tone(freq, dur, amp=0.5, attack=0.002, decay=8.0, harmonics=((1, 1.0),), sweep_to=None):
    n = int(RATE * dur)
    out = []
    phase = [0.0] * len(harmonics)
    for i in range(n):
        t = i / RATE
        f = freq if sweep_to is None else freq + (sweep_to - freq) * (i / n)
        env = min(1.0, t / attack) * math.exp(-decay * t)
        v = 0.0
        for k, (mult, weight) in enumerate(harmonics):
            phase[k] += 2 * math.pi * f * mult / RATE
            v += weight * math.sin(phase[k])
        out.append(amp * env * v)
    return out


def noise(dur, amp=0.3, decay=30.0, smooth=0.6, seed=1):
    rnd = random.Random(seed)
    n = int(RATE * dur)
    out, prev = [], 0.0
    for i in range(n):
        t = i / RATE
        prev = smooth * prev + (1 - smooth) * rnd.uniform(-1, 1)  # one-pole low-pass
        out.append(amp * math.exp(-decay * t) * prev)
    return out


def mix(*parts):
    """parts: (offset_seconds, samples)"""
    length = max(int(off * RATE) + len(s) for off, s in parts)
    buf = [0.0] * length
    for off, s in parts:
        start = int(off * RATE)
        for i, v in enumerate(s):
            buf[start + i] += v
    return buf


def fade_out(buf, dur=0.01):
    n = min(len(buf), int(RATE * dur))
    for i in range(n):
        buf[-1 - i] *= i / n
    return buf


def write(name, buf, peak=0.7):
    buf = fade_out(buf)
    m = max(abs(v) for v in buf) or 1.0
    scale = peak / m
    os.makedirs(OUT, exist_ok=True)
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(b"".join(struct.pack("<h", int(max(-1, min(1, v * scale)) * 32767)) for v in buf))


bell = ((1, 1.0), (2.01, 0.35), (3.0, 0.12))
soft = ((1, 1.0), (2, 0.15))

NOTE = lambda semis: 440.0 * 2 ** (semis / 12)  # semitones from A4

# Focus move: a short, soft wooden tick.
write("move", mix((0, tone(1850, 0.035, decay=140, harmonics=soft)), (0, noise(0.012, 0.25, decay=400, smooth=0.3))), peak=0.35)
# Can't move: a low, muted bump.
write("bump", tone(150, 0.09, decay=45, harmonics=((1, 1.0), (1.5, 0.3)), sweep_to=110), peak=0.45)
# Confirm (A): two rising bell notes.
write("confirm", mix((0, tone(NOTE(19), 0.16, decay=22, harmonics=bell)), (0.055, tone(NOTE(26), 0.22, decay=18, harmonics=bell))), peak=0.5)
# Back (B): a soft falling swoosh.
write("back", mix((0, tone(900, 0.12, decay=25, harmonics=soft, sweep_to=420)), (0, noise(0.12, 0.25, decay=28, smooth=0.85, seed=2))), peak=0.4)
# Switch tab / filter (LB/RB): a page flip of filtered noise with a light tick.
write("page", mix((0, noise(0.09, 0.4, decay=40, smooth=0.5, seed=3)), (0.01, tone(1300, 0.04, decay=90, harmonics=soft))), peak=0.4)
# Open a menu or settings: rising two-note pop.
write("open", mix((0, tone(NOTE(12), 0.1, decay=30, harmonics=soft)), (0.045, tone(NOTE(19), 0.14, decay=26, harmonics=soft))), peak=0.45)
# Launch a game: a bright rising arpeggio that rings out.
write("launch", mix(*[(i * 0.07, tone(NOTE(s), 0.9 - i * 0.07, decay=5.5, harmonics=bell)) for i, s in enumerate([3, 7, 10, 15, 19])]), peak=0.55)
# App startup: a short, calm jingle.
write("startup", mix(*[(o, tone(NOTE(s), d, decay=4.5, harmonics=bell, amp=a)) for o, s, d, a in
                       [(0, -2, 0.9, 0.6), (0.12, 5, 0.9, 0.6), (0.24, 10, 1.0, 0.6), (0.24, 14, 1.0, 0.35)]]), peak=0.5)
print("wrote", sorted(os.listdir(OUT)))
