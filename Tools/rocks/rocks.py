#!/usr/bin/env python3
"""Asteroids, computed: rocks.py [out-root] [names]      (numpy, numba, Pillow; about a minute)

Shape after the photographs of Ida, Eros and Phobos: a body of flattened facets with rounded edges, broken by a few large scars, then craters whose
number grows as their size falls (N ~ r^-2), old ones worn soft, young ones sharp and pale; last a skin of dust. Everything is a height over
the direction from the middle, so one function gives the mesh and two pictures:
    Models/Asteroid<k>[_L|_S].bytes   the mesh; its "normals" carry the direction from the middle, which is where the pictures are looked up
    Space/Rock<k>.png            the true normals in the rock's own axes (RGB) and its tone (A), 2048 × 1024, longitude × latitude
    Space/Rock<k>_h.png          the height, 16 bits, 1024 × 512: Rock.shader walks through it toward the sun, so every hollow throws its shadow
"""
import math, os, struct, sys
import numpy as np
from numba import njit, prange, set_num_threads
from PIL import Image
set_num_threads(3)
HERE = os.path.dirname(os.path.abspath(__file__))
TW, TH = 2048, 1024
R0, R1 = 0.30, 1.50                                              # the heights the 16-bit picture spans (Rock.shader: Height)


@njit(cache=True)
def _h(ix, iy, iz, s):
    n = (ix * 374761393 + iy * 668265263 + iz * 2147483647 + s * 1274126177) & 0xFFFFFFFF
    n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
    n = ((n ^ (n >> 16)) * 2246822519) & 0xFFFFFFFF
    return n ^ (n >> 13)


@njit(cache=True)
def _g(h, x, y, z):
    h &= 15
    u = x if h < 8 else y
    v = y if h < 4 else (x if h == 12 or h == 14 else z)
    return (u if (h & 1) == 0 else -u) + (v if (h & 2) == 0 else -v)


@njit(cache=True)
def perlin(x, y, z, s):
    ix, iy, iz = math.floor(x), math.floor(y), math.floor(z)
    fx, fy, fz = x - ix, y - iy, z - iz
    ix, iy, iz = int(ix), int(iy), int(iz)
    u, v, w = fx * fx * fx * (fx * (fx * 6 - 15) + 10), fy * fy * fy * (fy * (fy * 6 - 15) + 10), fz * fz * fz * (fz * (fz * 6 - 15) + 10)
    r = 0.0
    for a in (0, 1):
        for b in (0, 1):
            for c in (0, 1):
                r += (u if a else 1 - u) * (v if b else 1 - v) * (w if c else 1 - w) * _g(_h(ix + a, iy + b, iz + c, s), fx - a, fy - b, fz - c)
    return r


@njit(cache=True)
def fbm(x, y, z, s, oct_, gain):
    v, a = 0.0, 1.0
    for k in range(oct_):
        v += a * perlin(x, y, z, s + k)
        x, y, z = x * 2.03 + 11.3, y * 2.03 + 4.7, z * 2.03 + 7.9
        a *= gain
    return v


@njit(parallel=True, cache=True)
def base(D, U, dd, p, seed, amp):
    n = D.shape[0]
    out = np.empty(n)
    for i in prange(n):
        x, y, z = D[i]
        s = 0.0
        for j in range(U.shape[0]):
            q = (x * U[j, 0] + y * U[j, 1] + z * U[j, 2]) / dd[j]
            if q > 0:
                s += q ** p
        r = s ** (-1.0 / p)
        # broad swells, then ridges and slumps that follow them
        r *= 1.0 + amp * fbm(x * 1.4, y * 1.4, z * 1.4, seed, 3, 0.45)
        rd = 1.0 - abs(perlin(x * 2.6 + 3.0, y * 2.6, z * 2.6, seed + 9)) * 2.0
        r += 0.030 * rd * max(0.0, rd)
        r += 0.010 * fbm(x * 6.0, y * 6.0, z * 6.0, seed + 20, 3, 0.45)
        out[i] = r
    return out


@njit(cache=True)
def _crater(t, a, fresh):
    """height over the ground at t crater radii from the middle"""
    dep, rim = 0.34 * a * (0.30 + 0.70 * fresh), 0.055 * a * (0.25 + 0.75 * fresh)
    w = 0.16 + 0.10 * (1.0 - fresh)
    if t < 1.0:
        bowl = -dep * (1.0 - t ** (2.0 + 0.9 * fresh)) + rim * math.exp(-((t - 1.0) / w) ** 2)
        return bowl
    return rim * math.exp(-((t - 1.0) / (w * 1.9)) ** 1.5)


@njit(parallel=True, cache=True)
def carve(D, r, tone, C, lo, step, wrap):
    """C = [x, y, z, size, freshness]; D is sorted by latitude rows (lo, step) when wrap > 0, so a small crater only visits its own rows"""
    n = D.shape[0]
    for k in range(C.shape[0]):
        cx, cy, cz, a, fr = C[k]
        cosm = math.cos(min(math.pi, a * 2.4))
        i0, i1 = 0, n
        if wrap > 0:
            lat = math.asin(max(-1.0, min(1.0, cy)))
            j0 = int(math.floor((lat - a * 2.4 - lo) / step)); j1 = int(math.ceil((lat + a * 2.4 - lo) / step)) + 1
            i0, i1 = max(0, j0) * wrap, min(n // wrap, j1) * wrap
        for i in prange(i0, i1):
            c = D[i, 0] * cx + D[i, 1] * cy + D[i, 2] * cz
            if c < cosm:
                continue
            t = math.acos(min(1.0, c)) / a
            # no crater is a perfect circle
            t *= 1.0 + 0.10 * perlin(D[i, 0] * 1.7 / a, D[i, 1] * 1.7 / a, D[i, 2] * 1.7 / a, 77 + k % 13)
            if t > 2.3:
                continue
            h = _crater(t, a, fr)
            r[i] += h
            # young ones have thrown out pale dust, and dark ground slides into the old
            tone[i, 0] += (fr - 0.55) * 0.20 * (math.exp(-((t - 0.95) / 0.45) ** 2)) if t < 2.3 else 0.0


@njit(parallel=True, cache=True)
def skin(D, r, tone, seed):
    n = D.shape[0]
    for i in prange(n):
        x, y, z = D[i]
        g = fbm(x * 30.0, y * 30.0, z * 30.0, seed + 40, 4, 0.62)
        r[i] += 0.0016 * g + 0.0022 * perlin(x * 13.0, y * 13.0, z * 13.0, seed + 60)
        tone[i, 0] += 0.10 * fbm(x * 2.2, y * 2.2, z * 2.2, seed + 80, 4, 0.55) + 0.045 * g


def ico(sub):
    t = (1 + 5 ** 0.5) / 2
    v = [(-1, t, 0), (1, t, 0), (-1, -t, 0), (1, -t, 0), (0, -1, t), (0, 1, t), (0, -1, -t), (0, 1, -t), (t, 0, -1), (t, 0, 1), (-t, 0, -1), (-t, 0, 1)]
    f = [(0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6), (7, 1, 8), (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1)]
    v = [np.array(p, float) / np.linalg.norm(p) for p in v]
    for _ in range(sub):
        mid, g = {}, []
        def m(a, b):
            k = (min(a, b), max(a, b))
            if k not in mid:
                q = v[a] + v[b]; v.append(q / np.linalg.norm(q)); mid[k] = len(v) - 1
            return mid[k]
        for a, b, c in f:
            ab, bc, ca = m(a, b), m(b, c), m(c, a)
            g += [(a, ab, ca), (b, bc, ab), (c, ca, bc), (ab, bc, ca)]
        f = g
    return np.array(v), np.array(f)


def place(D, r, S, bend):
    P = D * r[:, None] * S[None]
    P[:, 1] += bend * (P[:, 0] ** 2 - 0.25)
    return P


ROCKS = {
    # name: seed, planes, sharpness, stretch, bend, swell, biggest scars, number of craters
    1: dict(seed=5, planes=15, p=11.0, S=(1.00, 0.56, 0.62), bend=-0.16, amp=0.13, scars=(0.62, 0.44, 0.36, 0.30), n=1900),      # long and bent, like Ida
    2: dict(seed=23, planes=22, p=9.0, S=(1.00, 0.82, 0.88), bend=0.0, amp=0.09, scars=(0.80, 0.40, 0.34, 0.27, 0.24), n=2300),   # a battered potato with one great crater, like Phobos
    3: dict(seed=41, planes=11, p=14.0, S=(1.00, 0.70, 0.54), bend=0.10, amp=0.10, scars=(0.50, 0.42, 0.25), n=1500),             # a shard with flat faces
    4: dict(seed=67, planes=26, p=8.0, S=(1.00, 0.88, 0.80), bend=0.0, amp=0.17, scars=(0.46, 0.38, 0.33, 0.30, 0.22), n=2100),   # lumpy rubble
}


def build(k, root):
    q = ROCKS[k]
    rng = np.random.default_rng(q['seed'])
    U = rng.normal(size=(q['planes'] * 40, 3)); U /= np.linalg.norm(U, axis=1)[:, None]
    keep = [U[0]]                                                 # directions well apart
    for u in U[1:]:
        if len(keep) < q['planes'] and all(np.dot(u, w) < math.cos(1.9 / math.sqrt(q['planes'])) for w in keep):
            keep.append(u)
    U = np.array(keep)
    dd = rng.uniform(0.74, 1.12, len(U))
    # craters: size of the i-th largest falls as i^-1/2
    C = []
    for i in range(q['n']):
        c = rng.normal(size=3); c /= np.linalg.norm(c)
        a = q['scars'][i] if i < len(q['scars']) else 0.30 * (i - len(q['scars']) + 1.8) ** -0.435
        fr = float(np.clip(rng.beta(1.5, 1.4) if i > 6 else rng.uniform(0.1, 0.45), 0, 1))
        C.append((*c, max(a, 0.0075), fr))
    C = np.array(C)
    S = np.array(q['S'])

    def height(D, rows=None, fine=True):
        r = base(D, U, dd, q['p'], q['seed'], q['amp'])
        tone = np.full((len(D), 1), 0.5)
        lo, step, wrap = rows or (0.0, 1.0, 0)
        carve(D, r, tone, C if fine else C[C[:, 3] > 0.035], lo, step, wrap)
        if fine:
            skin(D, r, tone, q['seed'])
        return r, tone[:, 0]

    # —— the pictures: u = longitude / 2π + ½ (longitude = atan2(x, z)), v = latitude / π + ½, first row = north ——
    def grid(w, h):
        lon = (np.arange(w) + 0.5) / w * 2 * np.pi - np.pi; lat = (np.arange(h) + 0.5) / h * np.pi - np.pi / 2
        lo, la = np.meshgrid(lon, lat)
        return np.stack([np.sin(lo) * np.cos(la), np.sin(la), np.cos(lo) * np.cos(la)], -1).reshape(-1, 3), (lat[0], np.pi / h, w)
    D, rows = grid(TW, TH)
    r, tone = height(D, rows)
    unit = np.abs(place(D, r, S, q['bend'])).max(); r /= unit; q['unit'] = unit      # one unit from the middle to the farthest point
    P = place(D, r, S, q['bend']).reshape(TH, TW, 3)
    du = np.roll(P, -1, 1) - np.roll(P, 1, 1)
    dv = np.empty_like(P); dv[1:-1] = P[2:] - P[:-2]; dv[0] = P[1] - P[0]; dv[-1] = P[-1] - P[-2]
    N = np.cross(dv, du); N /= np.maximum(np.linalg.norm(N, axis=-1), 1e-12)[..., None]
    if (N * D.reshape(TH, TW, 3)).sum(-1).mean() < 0:
        N = -N
    # hollows keep their dust and see less of the sky
    from scipy.ndimage import gaussian_filter
    R = r.reshape(TH, TW)
    wide = gaussian_filter(R, (14, 14), mode=('nearest', 'wrap')); near = gaussian_filter(R, (4, 4), mode=('nearest', 'wrap'))
    cav = np.clip((R - wide) * 7.0, -0.30, 0.16) + np.clip((R - near) * 16.0, -0.18, 0.12)
    A = np.clip(0.60 + (tone.reshape(TH, TW) - 0.5) * 1.25 + cav, 0.05, 1.0)
    os.makedirs(os.path.join(root, 'Space'), exist_ok=True)
    img = np.concatenate([N * 0.5 + 0.5, A[..., None]], -1)[::-1]
    Image.fromarray((np.clip(img, 0, 1) * 255 + 0.5).astype(np.uint8), 'RGBA').save(os.path.join(root, 'Space', 'Rock%d.png' % k), compress_level=7)
    H = R[::2, ::2] * 0.25 + R[1::2, ::2] * 0.25 + R[::2, 1::2] * 0.25 + R[1::2, 1::2] * 0.25
    print('rock %d: height %.2f … %.2f, facets %d' % (k, H.min(), H.max(), len(U)))
    Image.fromarray((np.clip((H[::-1] - R0) / (R1 - R0), 0, 1) * 65535 + 0.5).astype(np.uint16)).save(os.path.join(root, 'Space', 'Rock%d_h.png' % k))

    # —— meshes: a full one, a light one, and one for the grit of the belt ——
    os.makedirs(os.path.join(root, 'Models'), exist_ok=True)
    for name, sub in (('Asteroid%d' % k, 5), ('Asteroid%d_L' % k, 3), ('Asteroid%d_S' % k, 2)):
        V, F = ico(sub)
        rr, _ = height(V, None, False); rr = rr / unit
        Q = place(V, rr, S, q['bend'])
        a, b, c = Q[F[:, 0]], Q[F[:, 1]], Q[F[:, 2]]
        flip = (np.cross(b - a, c - a) * (a + b + c)).sum(-1) < 0
        F[flip] = F[flip][:, [0, 2, 1]]
        out = bytearray(b'FBLM' + struct.pack('<HH', 1, 1) + struct.pack('<B', 4) + b'Body' + struct.pack('<hB', -1, 0) + struct.pack('<3f', 0, 0, 0) + struct.pack('<II', len(V), F.size))
        rec = np.zeros(len(V), dtype=[('p', '<f4', 3), ('n', '<f4', 3), ('c', 'u1', 4)])
        rec['p'], rec['n'], rec['c'] = Q, V, (255, 255, 255, 0)
        out += rec.tobytes() + F.astype('<u2' if len(V) < 65536 else '<u4').tobytes()
        open(os.path.join(root, 'Models', name + '.bytes'), 'wb').write(out)
        print('   %s: %d triangles, %.0f KB' % (name, len(F), len(out) / 1024))
    return P, N, A, S, q['bend'], H


if __name__ == '__main__':
    root = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, '..', '..', 'Assets', 'Resources')
    for k in ([int(x) for x in sys.argv[2:]] or sorted(ROCKS)):
        build(k, root)
