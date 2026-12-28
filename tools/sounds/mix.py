# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
"""Mixes the game's sounds from free (CC0) recordings listed in docs/ASSETS.md.

usage: mix.py <folder with the unpacked recordings> <game/sounds>
Needs numpy, scipy and soundfile. Each sound is a few recordings laid over each
other: a sharp start, a heavy body and a long tail, muffled as if heard through
the hull. Change a number, run it again, and the game has the new sound.
"""
import os
import sys

import numpy as np
import soundfile as sf
from scipy.signal import butter, fftconvolve, resample_poly, sosfilt

RATE = 44100
source, output = sys.argv[1:3]
files = {name: os.path.join(folder, name) for folder, _, names in os.walk(source) for name in names}


def take(name, pitch=1.0, low=None, high=None, start=0.0, length=None, rise=0.0, fall=None, back=False):
    """A recording, slowed down (a pitch under 1 is deeper and longer), without
    what is above low or below high, cut and faded. All times are in seconds."""
    sound, rate = sf.read(files[name], always_2d=True)
    sound = sound.mean(1)
    sound = resample_poly(sound, RATE, int(rate * pitch))
    if back:
        sound = sound[::-1]
    sound = sound[int(start * RATE):][:int(length * RATE) if length else None].copy()
    if low:
        sound = sosfilt(butter(2, low, fs=RATE, output="sos"), sound)
    if high:
        sound = sosfilt(butter(2, high, "high", fs=RATE, output="sos"), sound)
    sound /= max(1e-6, abs(sound).max())
    if rise:
        n = min(len(sound), int(rise * RATE))
        sound[:n] *= np.linspace(0, 1, n) ** 2
    if fall:
        sound *= np.exp(-np.arange(len(sound)) / RATE / fall)
    n = min(len(sound), int(0.03 * RATE))
    sound[-n:] *= np.linspace(1, 0, n)
    return sound


def layer(*parts):
    """Lays sounds over each other: each is (sound, loudness, when it starts)."""
    parts = [(p + (0.0,))[:3] for p in parts]
    whole = np.zeros(max(len(s) + int(at * RATE) for s, _, at in parts))
    for sound, loud, at in parts:
        whole[int(at * RATE):][:len(sound)] += sound * loud
    return whole


def room(sound, seconds=1.2, wet=0.25, low=1800):
    """The echo of a large steel hull, a little different in each ear."""
    chance = np.random.default_rng(5)
    n = int(seconds * RATE)
    ears = []
    for _ in range(2):
        echo = sosfilt(butter(1, low, fs=RATE, output="sos"), chance.normal(size=n)) * np.exp(-np.arange(n) / RATE / (seconds / 5))
        tail = fftconvolve(sound, echo / np.sqrt((echo ** 2).sum()))
        dry = np.pad(sound, (0, n - 1))
        ears.append(dry * (1 - wet) + tail * wet * 1.6)
    return np.stack(ears, 1)


def save(name, sound, loud=0.16, push=1.0, loop=False):
    """Presses the peaks down, sets the loudness, and writes the file."""
    if sound.ndim == 1:
        sound = np.stack([sound, sound], 1)
    # Small speakers play nothing below about 100 Hz. Take the deepest part out,
    # hold the rest of the bass back, and let what presses the peaks down turn
    # some of it into higher notes that can be heard.
    sound = sosfilt(butter(3, 48, "high", fs=RATE, output="sos"), sound, axis=0)
    bass = sosfilt(butter(1, 170, fs=RATE, output="sos"), sound, axis=0)
    sound = sound - bass * 0.72
    sound = np.tanh(sound / abs(sound).max() * push * 2.2)
    if loop:
        # The end fades into the beginning, so that no seam is heard.
        n = int(0.8 * RATE)
        part = np.sqrt(np.linspace(0, 1, n))[:, None]
        sound[:n] = sound[:n] * part + sound[-n:] * part[::-1]
        sound = sound[:-n]
    else:
        keep = np.nonzero(abs(sound).max(1) > abs(sound).max() * 0.004)[0][-1]
        sound = sound[:keep]
        n = min(len(sound), int(0.05 * RATE))
        sound[-n:] *= np.linspace(1, 0, n)[:, None]
    heard = sosfilt(butter(1, 220, "high", fs=RATE, output="sos"), sound, axis=0)
    loudest = max(np.sqrt((heard[i:i + RATE // 5] ** 2).mean()) for i in range(0, len(sound), RATE // 10))
    sound = sound * min(loud / loudest, 0.89 / abs(sound).max())
    sf.write(os.path.join(output, name + ".ogg"), sound.astype("float32"), RATE, format="OGG", subtype="VORBIS")


# ---- Weapons ----
for i, (shot, pitch) in enumerate([("laserLarge_000.ogg", 0.62), ("laserLarge_003.ogg", 0.58), ("laserLarge_002.ogg", 0.66)], 1):
    beam = layer(
        (take(shot, pitch, low=2600), 0.9),
        (take("thrusterFire_002.ogg", 1.1, low=2200, high=160, start=0.4 * i, length=1.15, rise=0.05, fall=0.7), 0.8, 0.02),
        (take("engineCircular_003.ogg", 1.5, low=1500, start=0.5 * i, length=1.1, rise=0.08, fall=0.8), 0.45, 0.02))
    save(f"beam-{i}", room(beam, 1.0, 0.25), 0.17)
    save(f"beam-far-{i}", room(sosfilt(butter(2, 650, fs=RATE, output="sos"), beam), 1.6, 0.5, 700), 0.12)
    save(f"pulse-{i}", room(layer((take(f"laserLarge_00{i + 1}.ogg", 0.95, low=3000, length=0.35, fall=0.16), 0.8), (take(f"cannon_0{i}.ogg", 0.8, low=900, fall=0.2), 0.7)), 0.8, 0.2), 0.16)
save("torpedo", room(layer((take("lowFrequency_explosion_001.ogg", 0.8, low=500), 0.9), (take("rocket_01.ogg", 0.85, low=1600), 0.8), (take("thrusterFire_000.ogg", 0.9, low=900, length=1.6, rise=0.1, fall=0.6), 0.5)), 1.4, 0.3), 0.2)

# ---- Damage ----
for i in (1, 2, 3):
    save(f"shield-{i}", room(layer(
        (take("sfx_11c.ogg", 0.55, low=1500, high=120, start=1.1 * i, length=0.7, rise=0.01, fall=0.18), 0.55),
        (take(f"impactMetal_00{i}.ogg", 0.6, low=350), 0.8)), 1.3, 0.4, 1200), 0.12)
    save(f"hull-{i}", room(layer(
        (take(f"impactMetal_00{i}.ogg", 0.55), 0.9), (take("metal_slam_01.ogg", 0.42 + 0.05 * i, low=1100), 0.55),
        (take(f"explosionCrunch_00{i - 1}.ogg", 0.7, low=700, fall=0.5), 0.6)), 1.5, 0.3, 900), 0.2)
save("shield-down", room(layer(
    (take("sfx_11c.ogg", 0.4, low=1400, length=1.3, fall=0.35), 0.5), (take("misc_04.ogg", 0.45, low=1200), 0.6),
    (take("lowFrequency_explosion_000.ogg", 0.7, low=400), 0.9)), 1.8, 0.35, 1000), 0.19)
for i, piece in enumerate(("explosionCrunch_002.ogg", "explosionCrunch_001.ogg"), 1):
    save(f"break-{i}", room(layer(
        (take(piece, 0.65, low=1800), 0.9), (take(f"metal_sheet_0{i + 2 if i == 1 else 6}.ogg", 0.42, low=1700), 0.4, 0.05),
        (take("explosion_02.ogg", 0.7, low=600), 0.7)), 1.6, 0.3, 1100), 0.2)
save("crash", room(layer(
    (take("explosionCrunch_003.ogg", 0.6), 1.0), (take("bang_03.ogg", 0.5, low=900), 0.8), (take("metal_slam_01.ogg", 0.3, low=1200), 0.8),
    (take("metal_sheet_03.ogg", 0.28, low=1500), 0.45, 0.12), (take("metal_falling_01.ogg", 0.3, low=1600, fall=1.6), 0.25, 0.3),
    (take("explosionCrunch_004.ogg", 0.7, low=500), 0.7, 0.35), (take("thrusterFire_002.ogg", 0.5, low=800, high=90, length=4, fall=1.0), 0.7)), 2.8, 0.4, 900), 0.26, 1.6)
save("explosion", room(layer(
    (take("cannon_02.ogg", 0.6, low=3000), 1.0), (take("bang_06.ogg", 0.5, low=2600), 0.7), (take("lowFrequency_explosion_000.ogg", 0.5), 1.0), (take("explosion_01.ogg", 0.55), 0.8),
    (take("explosionCrunch_001.ogg", 0.5, low=900), 0.8, 0.08), (take("explosionCrunch_003.ogg", 0.45, low=600), 0.8, 0.5),
    (take("thrusterFire_002.ogg", 0.45, low=900, high=90, length=6, fall=1.6), 0.9)), 3.5, 0.45, 800), 0.28, 1.8)
save("strike-team", room(layer((take("rocket_01.ogg", 1.0, low=1400), 0.8), (take("metal_slam_01.ogg", 0.5, low=900), 0.5)), 1.0, 0.25), 0.13)

# ---- The bridge ----
# Low, short and rare: a console answers, it does not sing.
save("message", room(take("terminal_06.ogg", 0.7, low=2600), 0.7, 0.25), 0.06)
save("done", room(take("terminal_05.ogg", 0.55, low=2600), 0.7, 0.25), 0.05)
save("refused", room(take("misc_03.ogg", 0.9, low=700, start=0.8), 0.5, 0.2), 0.07)
save("scan", room(take("computerNoise_002.ogg", 0.6, low=900, length=1.8, rise=0.3, fall=0.9), 1.2, 0.3), 0.045)
save("engines-surge", room(take("rocket_01.ogg", 0.7, low=700), 1.2, 0.3, 700), 0.15)
# Two dull blows of a horn, then a pause.
horn = take("sfx_08a.ogg", 0.62, low=1100)
save("collision", room(layer((horn, 1.0), (horn, 1.0, 0.62), (np.zeros(int(2.3 * RATE)), 0)), 0.8, 0.25, 900)[:int(2.4 * RATE)], 0.13, loop=True)
save("bridge", room(take("sfx_19b.ogg", 0.8, low=420, start=4, length=24), 1.0, 0.2, 500), 0.08, loop=True)
save("engine", layer((take("spaceEngineLow_004.ogg", 0.8, low=420), 0.8), (take("thrusterFire_001.ogg", 0.8, low=320), 0.6)), 0.12, loop=True)
save("tractor", layer((take("engineCircular_002.ogg", 0.6, low=700), 0.8), (take("spaceEngineLow_001.ogg", 0.8, low=500), 0.5)), 0.1, loop=True)
