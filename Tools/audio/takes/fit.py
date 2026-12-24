"""Second and third takes of five big sounds, made by make_space_sounds.py, fitted to the game: the blow falls at the moment the picture
shows it, and each take is about as loud as the first one.   python fit.py   (needs numpy, scipy)"""
import os, subprocess, sys, tempfile, wave
import numpy as np
from scipy.ndimage import minimum_filter1d, uniform_filter1d
HERE = os.path.dirname(os.path.abspath(__file__))
SFX = os.path.join(HERE, '..', '..', '..', 'Assets', 'Resources', 'Audio', 'Sfx')
SR = 44100
# name: (seconds cut from the start, seconds of silence put before, playing speed)
FIT = {'explode_huge_2': (0, 0, 1), 'explode_huge_3': (0.235, 0, 1),         # the main blast at once
       'breakup_2': (0, 0.28, 1), 'breakup_3': (1.2, 0, 1),                  # the hull parts 2.4 s after the first blow
       'warp_in_2': (1.02, 0, 1), 'warp_in_3': (0.82, 0, 1),                 # arrival at 0.9 s
       'catapult_2': (0.06, 0, 1.12 / 1.17), 'catapult_3': (0.335, 0, 0.935 / 1.17),   # 1.17 s down the hall to the buffers
       'torpedo_launch_2': (0, 0, 1), 'torpedo_launch_3': (0, 0, 1)}


def read(p):
    with wave.open(p) as w:
        assert w.getframerate() == SR and w.getsampwidth() == 2
        return np.frombuffer(w.readframes(w.getnframes()), '<i2').reshape(-1, w.getnchannels()).mean(1) / 32768


def loud(x):
    k = SR // 20
    r = np.sort([np.mean(x[i:i + k] ** 2) for i in range(0, len(x) - k, k)])
    return np.sqrt(np.mean(r[-len(r) // 3:]))


def limit(x, top):
    g = np.minimum(1, top / np.maximum(np.abs(x), 1e-9))
    k = int(0.006 * SR)
    g = uniform_filter1d(minimum_filter1d(g, 2 * k + 1), k)
    return np.clip(x * uniform_filter1d(g, k // 2), -top, top)


with tempfile.TemporaryDirectory() as d:
    subprocess.run([sys.executable, '-I', os.path.join(HERE, 'make_space_sounds.py'), d], check=True)
    for name, (cut, lead, speed) in FIT.items():
        x = read(os.path.join(d, name + '.wav'))[int(cut * SR):]
        k = int(0.004 * SR) if cut < 0.5 else int(0.12 * SR)
        if cut:
            x = x * np.minimum(1, np.arange(len(x)) / k)
        if speed != 1:
            x = np.interp(np.arange(int(len(x) / speed)) * speed, np.arange(len(x)), x)
        x = np.concatenate([np.zeros(int(lead * SR)), x])
        goal = loud(read(os.path.join(SFX, name[:-2] + '.wav'))) * 10 ** (-1 / 20)
        g = goal / loud(x)
        for _ in range(4):
            y = limit(x * g, 10 ** (-0.8 / 20))
            g *= min(1.25, goal / loud(y))
        y = limit(x * g, 10 ** (-0.8 / 20))
        with wave.open(os.path.join(SFX, name + '.wav'), 'wb') as w:
            w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR)
            w.writeframes(np.round(y * 32767).astype('<i2').tobytes())
        lim = 20 * np.log10(np.abs(x * g).max() / np.abs(y).max())
        print(f'{name:18s} {len(y) / SR:.2f} s  gain {20 * np.log10(g):+.1f} dB  tamed peaks by {lim:.1f} dB')
