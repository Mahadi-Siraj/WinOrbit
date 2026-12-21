"""Synthesize Afterlight, a 16-bar instrumental at 80 BPM. Writes song.wav in the current folder."""

import numpy as np
from scipy.signal import butter, sosfilt
from scipy.io.wavfile import write

sr = 44100
rng = np.random.default_rng(196)
n = sr * 48
mix = np.zeros((n, 2))


def add(at, x, gain, pan=0):
    i = int(sr * at)
    y = x[: n - i, None]
    mix[i : i + len(y)] += gain * y * np.sqrt([1 - pan, 1 + pan])


def tim(d):
    return np.arange(int(d * sr)) / sr


def note(at, midi, d, amp, pan=0, kind="bell"):
    t = tim(d)
    f = 440 * 2 ** ((midi - 69) / 12)
    a = 2 * np.pi * t * f
    if kind == "pad":
        x = (
            (
                np.sin(a + 0.4 * np.sin(a * 2))
                + 0.62 * np.sin(1.002 * a + 0.1 * np.sin(t * 3))
                + 0.22 * np.sin(2.0003 * a)
            )
            * (1 - np.exp(-3 * t))
            * np.exp(-0.32 * t)
        )
    elif kind == "bass":
        x = (
            np.sin(a + 0.6 * np.exp(-2 * t) * np.sin(a))
            * (1 - np.exp(-t * 22))
            * np.exp(-0.63 * t)
        )
    else:
        x = (
            np.sin(a + 1.4 * np.exp(-6 * t) * np.sin(2.001 * a))
            + 0.15 * np.sin(a * 2.004) * np.exp(-2 * t)
            + 0.06 * np.sin(a * 3.998)
        )
        x *= (1 - np.exp(-t * 130)) * np.exp(-1.9 * t)
    x *= np.minimum(1, (d - t) / (0.6 if kind == "pad" else 0.14))
    add(at, x, amp, pan)
    if kind == "bell":
        for lag, g in [(0.5625, 0.22), (1.125, 0.10)]:
            if at + lag < 48:
                add(at + lag, x, amp * g, -pan)


chords = [
    [41, 53, 57, 60, 64, 67],
    [45, 52, 55, 60, 64, 69],
    [36, 52, 55, 59, 62, 67],
    [43, 50, 55, 57, 62, 67],
]
notes = [[76, 72, 69, 67], [72, 71, 69, 64], [67, 71, 74, 76], [74, 71, 69, 67]]
for i in range(16):
    j = i % 4
    c = chords[j]
    at = i * 3
    for k, m in enumerate(c[1:]):
        note(at + 0.035 * k, m, 5.3, 0.052, (-1) ** k * 0.54, "pad")
    note(at, c[0] - 12 if c[0] > 42 else c[0], 3.3, 0.215, 0, "bass")
    for k in range(4):
        beat = at + k * 0.75
        if i not in [8, 9, 15] and (k == 0 or k == 2):
            t = tim(0.48)
            add(
                beat,
                np.sin(2 * np.pi * (49 * t - 2.9 * np.exp(-t * 34)))
                * np.exp(-10 * t)
                * (1 - np.exp(-200 * t)),
                0.235,
            )
        if i in [4, 5, 6, 7, 10, 11, 12, 13, 14]:
            t = tim(0.26)
            h = sosfilt(
                butter(3, 7600, fs=sr, btype="high", output="sos"),
                rng.normal(size=len(t)),
            )
            add(beat + 0.375, h * np.exp(-t * 46), 0.026, 0.47)
            if k % 2:
                add(beat, h * np.exp(-t * 23), 0.07, -0.24)
        if i not in [8, 9]:
            note(
                beat + 0.02,
                c[1 + (k * 2 + j) % 5] + (12 if k % 2 else 0),
                2.1,
                0.065,
                -0.33,
            )
    for k, m in enumerate(notes[j]):
        if i in [8, 9] and k > 0:
            continue
        note(
            at + [0, 0.75, 1.125, 2.25][k] + 0.032,
            m + (12 if i in [8, 9] else 0),
            3,
            0.095 if i % 8 < 4 else 0.135,
            0.26,
        )
for lag in [0.037, 0.058, 0.085, 0.147, 0.204, 0.273, 0.335, 0.433, 0.526, 0.83]:
    l = int(sr * lag)
    mix[l:] += 0.065 * mix[:-l, ::-1]
mix *= np.minimum(1, np.arange(n)[::-1] / (sr * 2.8))[:, None]
write("song.wav", sr, (np.tanh(1.7 * mix) * 31000).astype("int16"))
