"""Synthesized trailer music for LBD (numpy only, like Tools/make_sounds.py).

Usage: python make_music.py <out.wav> <total_seconds> <hit_times comma separated> <outro_start>
  - 120 bpm, A minor (Am - F - C - G), stereo 44.1 kHz
  - a low drone + soft arpeggio for the intro, then bass, kick and hats drive
    the gameplay; every hit time gets a deep boom + cymbal swell (cuts to
    title cards), and from outro_start one big chord rings out.
"""
import sys
import wave

import numpy as np

SR = 44100
BPM = 120
BEAT = 60.0 / BPM
rng = np.random.default_rng(7)

# Am  F  C  G : root notes (MIDI) and chord tones
PROG = [(57, [57, 60, 64]), (53, [53, 57, 60]), (48, [48, 52, 55]), (55, [55, 59, 62])]


def hz(m):
    return 440.0 * 2 ** ((m - 69) / 12.0)


def env(n, a, r):
    e = np.ones(n)
    a = min(n, max(1, int(a * SR))); r = min(n, max(1, int(r * SR)))  # never longer than the note
    e[:a] = np.linspace(0, 1, a)
    e[-r:] *= np.linspace(1, 0, r)
    return e


def tone(f, dur, kind="saw", a=0.005, r=0.1):
    n = int(dur * SR)
    t = np.arange(n) / SR
    if kind == "saw":
        x = 2 * ((t * f) % 1.0) - 1
        x = np.convolve(x, np.ones(6) / 6, mode="same")  # soften
    elif kind == "square":
        x = np.sign(np.sin(2 * np.pi * f * t)) * 0.6
        x = np.convolve(x, np.ones(10) / 10, mode="same")
    else:
        x = np.sin(2 * np.pi * f * t)
    return x * env(n, a, r)


def add(buf, start, x, gain=1.0, pan=0.0):
    i = int(start * SR)
    if i >= buf.shape[0]:
        return
    x = x[: buf.shape[0] - i]
    l = gain * (1 - max(0.0, pan))
    rr = gain * (1 + min(0.0, pan))
    buf[i:i + len(x), 0] += x * l
    buf[i:i + len(x), 1] += x * rr


def kick():
    n = int(0.35 * SR); t = np.arange(n) / SR
    f = 120 * np.exp(-t * 18) + 42
    return np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t * 7)


def hat():
    n = int(0.05 * SR)
    x = rng.standard_normal(n)
    x = x - np.convolve(x, np.ones(4) / 4, mode="same")
    return x * np.exp(-np.arange(n) / SR * 70) * 0.5


def snare():
    n = int(0.22 * SR); t = np.arange(n) / SR
    return (rng.standard_normal(n) * 0.6 + np.sin(2 * np.pi * 190 * t) * 0.5) * np.exp(-t * 16)


def boom():
    n = int(2.2 * SR); t = np.arange(n) / SR
    f = 70 * np.exp(-t * 3) + 30
    low = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t * 2.2)
    noise = rng.standard_normal(n) * np.exp(-t * 5) * 0.25
    noise = np.convolve(noise, np.ones(30) / 30, mode="same")
    return low + noise


def swell(dur):
    n = int(dur * SR)
    x = rng.standard_normal(n)
    x = x - np.convolve(x, np.ones(8) / 8, mode="same")
    return x * np.linspace(0, 1, n) ** 2 * 0.25


def main(out, total, hits, outro):
    buf = np.zeros((int(total * SR) + SR, 2))
    first_hit = hits[0] if hits else 3.0

    # intro drone + arpeggio until the first cut
    add(buf, 0, tone(hz(45), first_hit + 0.5, "saw", a=1.5, r=0.6) * 0.25)
    add(buf, 0, tone(hz(57), first_hit + 0.5, "sine", a=1.0, r=0.6) * 0.2)

    t = 0.0
    step = BEAT / 2  # eighth notes
    i = 0
    while t < outro:
        bar = int(t / (BEAT * 4)) % 4
        root, chord = PROG[bar]
        note = chord[i % 3] + 12 * (1 + (i // 3) % 2)
        add(buf, t, tone(hz(note), step * 0.9, "square", r=0.08), 0.09, pan=0.35 if i % 2 else -0.35)
        if t >= first_hit:
            if i % 2 == 0:  # bass on the beat, octave bounce
                add(buf, t, tone(hz(root - 12 + (12 if (i // 2) % 2 else 0)), BEAT * 0.9, "saw", r=0.1), 0.32)
                add(buf, t, kick(), 0.9 if (i // 2) % 2 == 0 else 0.55)
            add(buf, t, hat(), 0.35, pan=0.2)
            if i % 4 == 2 and t > first_hit + 8:
                add(buf, t, snare(), 0.4)
        t += step
        i += 1

    for h in hits:  # cuts to title cards
        add(buf, max(0.0, h - 1.0), swell(1.0), 1.0)
        add(buf, h, boom(), 0.9)

    # outro: one big Am chord ringing out
    add(buf, outro, boom(), 1.0)
    for m in (45, 57, 60, 64, 69):
        add(buf, outro, tone(hz(m), total - outro + 0.5, "saw", a=0.02, r=2.5), 0.12)

    # gentle compression + fade out
    buf = np.tanh(buf * 1.2) * 0.85
    n_total = int(total * SR)
    buf = buf[:n_total]
    fade = int(1.2 * SR)
    buf[-fade:] *= np.linspace(1, 0, fade)[:, None]

    data = (buf * 32767).astype(np.int16)
    with wave.open(out, "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(data.tobytes())
    print("music written:", out, f"{total:.1f}s")


if __name__ == "__main__":
    hits = [float(x) for x in sys.argv[3].split(",") if x]
    main(sys.argv[1], float(sys.argv[2]), hits, float(sys.argv[4]))
