#!/usr/bin/env python3
"""Burnt paint and heated plates, computed: scorch.py [out-folder]      (numpy, numba, Pillow; a few seconds)

One tile that repeats in both directions, all numbers, not colours. Hull.shader lays it over a failing ship twice, at two sizes:
    Damage/Scorch.png    R = which places burn first (coast lines of every size)      G = what is left: 0 soot … 1 ash
                         B = where it still glows: the cracks between blisters, sparks A = where the plate is eaten through first
"""
import math
import os
import sys

import numpy as np
from numba import njit, prange, set_num_threads
from PIL import Image

set_num_threads(3)
HERE = os.path.dirname(os.path.abspath(__file__))
N = 1024
f32 = np.float32


@njit(cache=True)
def _h(ix, iy, s):
    n = (ix * 374761393 + iy * 668265263 + s * 1274126177) & 0xFFFFFFFF
    n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
    n = ((n ^ (n >> 16)) * 2246822519) & 0xFFFFFFFF
    return n ^ (n >> 13)


@njit(cache=True)
def perlin(x, y, p, s):
    """repeats after p"""
    ix, iy = math.floor(x), math.floor(y)
    fx, fy = x - ix, y - iy
    u, v = fx * fx * fx * (fx * (fx * 6 - 15) + 10), fy * fy * fy * (fy * (fy * 6 - 15) + 10)
    r = 0.0
    for a in (0, 1):
        for b in (0, 1):
            an = (_h(int(ix + a) % p, int(iy + b) % p, s) & 1023) * (6.283185307 / 1024.0)
            r += (u if a else 1 - u) * (v if b else 1 - v) * (math.cos(an) * (fx - a) + math.sin(an) * (fy - b))
    return r * 1.5


@njit(parallel=True, cache=True)
def fbm(U, V, f, s, oct_, gain):
    out = np.empty(U.shape, np.float32)
    for i in prange(U.shape[0]):
        for j in range(U.shape[1]):
            v, a, t, p = 0.0, 1.0, 0.0, f
            for k in range(oct_):
                v += a * perlin(U[i, j] * p, V[i, j] * p, p, s + k)
                t += a; a *= gain; p *= 2
            out[i, j] = v / t
    return out


@njit(parallel=True, cache=True)
def cells(U, V, g, s):
    """distance to the nearest seed, how near the border to the next cell, and a number for the cell"""
    a, b, c = np.empty(U.shape, np.float32), np.empty(U.shape, np.float32), np.empty(U.shape, np.float32)
    for i in prange(U.shape[0]):
        for j in range(U.shape[1]):
            x, y = U[i, j] * g, V[i, j] * g
            ix, iy = math.floor(x), math.floor(y)
            d1, d2, id_ = 9.0, 9.0, 0
            for m in range(-1, 2):
                for n in range(-1, 2):
                    h = _h(int(ix + m) % g, int(iy + n) % g, s)
                    px, py = ix + m + (h & 1023) / 1023.0, iy + n + ((h >> 10) & 1023) / 1023.0
                    d = math.hypot(px - x, py - y)
                    if d < d1:
                        d2, d1, id_ = d1, d, h >> 20
                    elif d < d2:
                        d2 = d
            a[i, j], b[i, j], c[i, j] = d1, d2 - d1, (id_ & 255) / 255.0
    return a, b, c


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def even(x):
    """the same shape with every value equally common: a threshold then takes that share of the tile"""
    r = np.empty(x.size, f32); r[np.argsort(x, axis=None, kind='stable')] = np.linspace(0, 1, x.size, dtype=f32)
    return r.reshape(x.shape)


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, '..', '..', 'Assets', 'Resources', 'Damage')
    os.makedirs(out, exist_ok=True)
    c = (np.arange(N, dtype=f32) + 0.5) / N
    U, V = np.meshgrid(c, c)
    wx, wy = fbm(U, V, 4, 1, 4, 0.5), fbm(U, V, 4, 11, 4, 0.5)
    Uw, Vw = U + wx * 0.035, V + wy * 0.035
    front = even(fbm(Uw, Vw, 5, 21, 7, 0.56))
    d, edge, num = cells(U + fbm(U, V, 24, 31, 3, 0.5) * 0.010, V + fbm(U, V, 24, 36, 3, 0.5) * 0.010, 58, 5)            # blisters
    d2, edge2, num2 = cells(U + fbm(U, V, 40, 41, 2, 0.5) * 0.005, V + fbm(U, V, 40, 46, 2, 0.5) * 0.005, 150, 6)
    crack = np.exp(-(edge / 0.085) ** 2); crack2 = np.exp(-(edge2 / 0.12) ** 2)
    cloud = fbm(Uw, Vw, 7, 51, 6, 0.55); fine = fbm(U, V, 48, 61, 4, 0.62)
    ash = 0.42 + 0.62 * cloud + 0.20 * fine + 0.20 * (num - 0.5) - 0.24 * crack - 0.12 * crack2
    live = smooth(0.0, 0.40, fbm(Uw, Vw, 11, 71, 5, 0.6) + 0.05)
    spark = np.exp(-(d2 / 0.20) ** 2) * (num2 > 0.86)
    ember = np.clip((crack * (0.55 + 0.9 * fine) + 0.35 * crack2) * live + spark * (0.35 + 0.65 * live), 0, 1)
    rent = even(fbm(Uw + 0.31, Vw + 0.17, 8, 81, 6, 0.52) + 0.10 * fbm(U, V, 40, 91, 3, 0.6))
    x = np.clip(np.stack([front, ash, ember, rent], -1), 0, 1)
    y = np.clip(np.round(x * 255 + np.random.default_rng(3).random(x.shape) - 0.5), 0, 255).astype(np.uint8)
    p = os.path.join(out, 'Scorch.png')
    Image.fromarray(y, 'RGBA').save(p, compress_level=6)
    print('Scorch.png %.1f MB, means' % (os.path.getsize(p) / 1e6), x.mean((0, 1)).round(3))


if __name__ == '__main__':
    main()
