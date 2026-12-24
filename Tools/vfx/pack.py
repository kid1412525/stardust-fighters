#!/usr/bin/env python3
"""Packs the computed films (Tools/vfx/blast.py → <name>.npy) into the pictures the game loads.

    pack.py <folder with A.npy … G.npy> [names]        → Assets/Resources/Vfx/<name>0.png and <name>1.png

A film is 64 frames of 256 × 256 with eight channels: the gas lit by one white light from the right, the left, above, below, the front, the back,
how much it covers, and what it gives off itself. Two pictures of 2048 × 2048 hold it, 8 × 8 frames each, the first at the top left, read like a page:
    0:  R, G, B = lit from the right, the left, above        A = cover
    1:  R, G, B = lit from below, the front, the back        A = its own glow / 2.4
All but the cover are stored as square roots, which spends the 8 bits where the eye looks; Particle.shader squares them again.
"""
import os
import sys

import numpy as np
from PIL import Image

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Assets', 'Resources', 'Vfx')
GLOW = 2.4


def sheet(f):
    """(64, 256, 256, c) → (2048, 2048, c)"""
    n, h, w, c = f.shape
    return f.reshape(8, 8, h, w, c).transpose(0, 2, 1, 3, 4).reshape(8 * h, 8 * w, c)


def dither(x, rng):
    """to 8 bits with a grain of half a step: thin smoke has no contour lines"""
    y = x * 255.0
    return np.clip(np.floor(y + 0.5 + (rng.random(y.shape, dtype=np.float32) - 0.5) * (y > 0.02)), 0, 255).astype(np.uint8)


def main():
    src = sys.argv[1]
    names = sys.argv[2:] or ['A', 'B', 'C', 'H', 'F', 'G']
    os.makedirs(OUT, exist_ok=True)
    rng = np.random.default_rng(7)
    for name in names:
        f = np.load(os.path.join(src, name + '.npy')).astype(np.float32)
        f = np.nan_to_num(np.clip(f, 0.0, 4.0))
        # nothing may reach the border of a frame: the picture beside it would show there
        e = np.minimum(np.arange(256), 255 - np.arange(256)) / 7.0
        e = np.clip(e, 0.0, 1.0).astype(np.float32)
        side = np.abs(f[:, :, [0, 255], 6]).max(), np.abs(f[:, [0, 255], :, 6]).max()
        f *= (e[None, None, :, None] * e[None, :, None, None])
        r, l, t, b, fr, bk, cover, glow = [f[..., i] for i in range(8)]
        root = lambda x: np.sqrt(np.clip(x, 0.0, 1.0))
        a = np.stack([root(r), root(l), root(t), np.clip(cover, 0.0, 1.0)], -1)
        c = np.stack([root(b), root(fr), root(bk), root(glow / GLOW)], -1)
        for k, x in enumerate((a, c)):
            p = os.path.join(OUT, '%s%d.png' % (name, k))
            Image.fromarray(dither(sheet(x), rng), 'RGBA').save(p, compress_level=6)
            print(os.path.relpath(p, os.path.join(OUT, '..', '..', '..')), '%.1f MB' % (os.path.getsize(p) / 1e6))
        print('  %s: cover at the border before the fade %.3f / %.3f, brightest light %.2f, glow %.2f' % (name, *side, max(x.max() for x in (r, l, t, b, fr, bk)), glow.max()))


if __name__ == '__main__':
    main()
