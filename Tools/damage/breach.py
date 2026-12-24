#!/usr/bin/env python3
"""Breaches in ships' plating, computed: breach.py [out-folder] [variants] [inside]      (numpy, numba, scipy, Pillow; about 12 seconds each)

After photographs of blast damage to steel hulls: the plate tears along a few lines that run out from the middle, and the tongues between them are bent
outward and fold back over the plate (or are driven inward), their back sides bare and scorched. Behind it stand broken frames, stringers, decks and pipes.
Round it the plate is dished and buckled, chipped and scored by splinters, its paint burnt off near the edge and blackened in tongues further out.

The plate is modelled in three dimensions and looked at squarely from outside. What lies behind it are three screens one behind the other: frames and
stringers under the plate, decks and pipes further in, and what burns at the far side. Hull.shader looks through the opening at each in its own depth, so
they slide behind one another and behind the plate as one passes. A tile spans ±HALF wound radii. Three pictures for each variant, all numbers, not colours:
    Damage/Breach<k>a.png    R, G = normal (x, y)     B = how open the place lies to the sky              A = 1 where the plate is gone
    Damage/Breach<k>b.png    R = burnt bare steel     G = char and soot on what is left of the paint      B = where the metal stays hot longest   A = tone
    Damage/Inside<k>.png     R = frames, stringers    G = decks, bulkheads, pipes                         B = fire at the far side                A = tone of the structure
"""
import math
import os
import sys

import numpy as np
from numba import njit, prange, set_num_threads
from PIL import Image
from scipy import ndimage as ndi

set_num_threads(3)
HERE = os.path.dirname(os.path.abspath(__file__))
HALF = 2.2
N = 1024                       # one tile
SS = 2                         # drawn so many times finer
M = N * SS
f32 = np.float32


# ───────────────────────── noise ─────────────────────────
@njit(cache=True)
def _h(ix, iy, s):
    n = (ix * 374761393 + iy * 668265263 + s * 1274126177) & 0xFFFFFFFF
    n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
    n = ((n ^ (n >> 16)) * 2246822519) & 0xFFFFFFFF
    return n ^ (n >> 13)


@njit(cache=True)
def perlin(x, y, s):
    ix, iy = math.floor(x), math.floor(y)
    fx, fy = x - ix, y - iy
    ix, iy = int(ix), int(iy)
    u, v = fx * fx * fx * (fx * (fx * 6 - 15) + 10), fy * fy * fy * (fy * (fy * 6 - 15) + 10)
    r = 0.0
    for a in (0, 1):
        for b in (0, 1):
            an = (_h(ix + a, iy + b, s) & 1023) * (6.283185307 / 1024.0)
            r += (u if a else 1 - u) * (v if b else 1 - v) * (math.cos(an) * (fx - a) + math.sin(an) * (fy - b))
    return r * 1.5


@njit(cache=True)
def fbm(x, y, s, oct_, gain):
    v, a, t = 0.0, 1.0, 0.0
    for k in range(oct_):
        v += a * perlin(x, y, s + k)
        t += a
        x, y = x * 1.61 + y * 1.21 + 11.3, y * 1.61 - x * 1.21 + 4.7
        a *= gain
    return v / t


@njit(parallel=True, cache=True)
def field(X, Y, s, oct_, gain):
    out = np.empty(X.shape, np.float32)
    for i in prange(X.shape[0]):
        for j in range(X.shape[1]):
            out[i, j] = fbm(X[i, j], Y[i, j], s, oct_, gain)
    return out


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


# ───────────────────────── drawing sheets of metal from above ─────────────────────────
@njit(cache=True)
def sheet(P, Q, A, zb, nm, at, half, mat_up, mat_dn):
    """a grid of points P with normals Q and attributes A (tip, edge): kept where it is the highest. mat_up / mat_dn: what its two faces are"""
    m = zb.shape[0]
    k = m / (2.0 * half)
    for i in range(P.shape[0] - 1):
        for j in range(P.shape[1] - 1):
            for t in (0, 1):
                if t == 0:
                    a, b, c = (i, j), (i + 1, j), (i + 1, j + 1)
                else:
                    a, b, c = (i, j), (i + 1, j + 1), (i, j + 1)
                ax, ay = (P[a][0] + half) * k - 0.5, (half - P[a][1]) * k - 0.5
                bx, by = (P[b][0] + half) * k - 0.5, (half - P[b][1]) * k - 0.5
                cx, cy = (P[c][0] + half) * k - 0.5, (half - P[c][1]) * k - 0.5
                d = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay)
                if abs(d) < 1e-9:
                    continue
                x0, x1 = max(0, int(math.ceil(min(ax, bx, cx)))), min(m - 1, int(math.floor(max(ax, bx, cx))))
                y0, y1 = max(0, int(math.ceil(min(ay, by, cy)))), min(m - 1, int(math.floor(max(ay, by, cy))))
                for y in range(y0, y1 + 1):
                    for x in range(x0, x1 + 1):
                        w1 = ((x - ax) * (cy - ay) - (cx - ax) * (y - ay)) / d
                        w2 = ((bx - ax) * (y - ay) - (x - ax) * (by - ay)) / d
                        w0 = 1.0 - w1 - w2
                        if w0 < -1e-4 or w1 < -1e-4 or w2 < -1e-4:
                            continue
                        z = w0 * P[a][2] + w1 * P[b][2] + w2 * P[c][2]
                        if z <= zb[y, x]:
                            continue
                        nx = w0 * Q[a][0] + w1 * Q[b][0] + w2 * Q[c][0]
                        ny = w0 * Q[a][1] + w1 * Q[b][1] + w2 * Q[c][1]
                        nz = w0 * Q[a][2] + w1 * Q[b][2] + w2 * Q[c][2]
                        l = math.sqrt(nx * nx + ny * ny + nz * nz) + 1e-9
                        up = nz >= 0
                        if not up:
                            nx, ny, nz = -nx, -ny, -nz
                        zb[y, x] = z
                        nm[y, x, 0], nm[y, x, 1], nm[y, x, 2] = nx / l, ny / l, nz / l
                        at[y, x, 0] = w0 * A[a][0] + w1 * A[b][0] + w2 * A[c][0]
                        at[y, x, 1] = w0 * A[a][1] + w1 * A[b][1] + w2 * A[c][1]
                        at[y, x, 2] = mat_up if up else mat_dn


def normals(P):
    du, dv = np.gradient(P, axis=0), np.gradient(P, axis=1)
    n = np.cross(du, dv)
    return n / (np.linalg.norm(n, axis=-1, keepdims=True) + 1e-12)


@njit(parallel=True, cache=True)
def openness(H, px, reach, dirs, steps):
    """how much of the sky each place sees, over its horizon in a number of directions"""
    n = H.shape[0]
    out = np.empty((n, n), np.float32)
    lens = np.empty(steps)
    for s in range(steps):
        lens[s] = px * 1.3 * (reach / (px * 1.3)) ** (s / (steps - 1.0))
    for y in prange(n):
        for x in range(n):
            tot = 0.0
            for d in range(dirs):
                a = (d + 0.5 * ((x * 7 + y * 13) % 4) / 4.0) * 6.283185307 / dirs
                cx, cy = math.cos(a), math.sin(a)
                hi = 0.0
                for s in range(steps):
                    xx, yy = int(x + cx * lens[s] / px + 0.5), int(y + cy * lens[s] / px + 0.5)
                    if xx < 0 or yy < 0 or xx >= n or yy >= n:
                        break
                    t = (H[yy, xx] - H[y, x]) / lens[s]
                    if t > hi:
                        hi = t
                tot += 1.0 - hi / math.sqrt(1.0 + hi * hi)
            out[y, x] = tot / dirs
    return out


# ───────────────────────── one breach ─────────────────────────
#            seed, tears, size of the hole, share of tongues bent outward, how far they are folded (radians) from … to, splinters
KINDS = {1: (11, 7, 0.60, 0.92, (1.5, 2.9), 150),
         2: (23, 9, 0.64, 0.70, (1.1, 2.6), 190),
         3: (37, 6, 0.55, 1.00, (1.9, 3.1), 120),
         4: (58, 8, 0.66, 0.35, (1.0, 2.4), 210)}
PX = 2 * HALF / M
_c = (np.arange(M, dtype=f32) + 0.5) * PX - HALF
X, Y = np.meshgrid(_c, -_c)
R, TH = np.hypot(X, Y), np.arctan2(Y, X)


def down(a, k=SS):
    n = a.shape[0] // k
    return a.reshape(n, k, n, k, *a.shape[2:]).mean((1, 3))


def plate(kind):
    seed, tears, size, outward, fold, splinters = KINDS[kind]
    rng = np.random.default_rng(seed)

    # the tears: where they run, where the tongues are hinged, how far the cracks go on
    gaps = rng.uniform(0.55, 1.45, tears); gaps *= 2 * math.pi / gaps.sum()
    ang = np.cumsum(gaps) + rng.uniform(0, 6.28)
    long_ = rng.permutation(tears) < tears // 2
    rb = size * rng.uniform(0.80, 1.22, tears)
    rb[long_] *= 1.12
    base = np.stack([rb * np.cos(ang), rb * np.sin(ang)], 1)

    # the outline of the opening (the hinges), as a function of the angle
    outline, tongues = [], []
    for i in range(tears):
        a, b = base[i], base[(i + 1) % tears]
        u = np.linspace(0, 1, 121)
        chord = b - a
        L = np.linalg.norm(chord); et = chord / L
        en = np.array([-et[1], et[0]])                                  # toward the middle
        if np.dot(en, -0.5 * (a + b)) < 0:
            en = -en
        bow = rng.uniform(-0.05, 0.13) * L                              # the hinge is not quite straight
        wob = np.array([fbm(t * L * 7 + i * 31.7, 3.3, seed + 5, 3, 0.55) for t in u]) * 0.035 * np.sin(np.pi * u) ** 0.5
        pts = a[None] + chord[None] * u[:, None] - en[None] * (bow * np.sin(np.pi * u) + wob)[:, None]
        outline.append(pts[:-1]); tongues.append((pts, et, en, L))
    line = np.concatenate(outline)
    la, lr = np.mod(np.arctan2(line[:, 1], line[:, 0]), 2 * np.pi), np.hypot(line[:, 0], line[:, 1])
    order = np.argsort(la); la, lr = la[order], lr[order]
    B = np.interp(np.mod(TH, 2 * np.pi), la, lr, period=2 * np.pi).astype(f32)
    out = R - B; o = np.maximum(out, 0)                                 # distance (radial) outside the opening

    # ── the plate: dished toward the opening, drawn up at the hinges, buckled ──
    lift, bend, start = np.zeros(tears), np.zeros(tears), np.zeros(tears)
    for i in range(tears):
        up = rng.random() < outward
        start[i] = rng.uniform(*fold) if up else -rng.uniform(0.6, 1.15)               # at the hinge …
        bend[i] = rng.uniform(-0.25, 0.95) if up else -rng.uniform(0.2, 0.6)           # … and on toward the tip
        lift[i] = 0.075 if up else -0.10
    mid = np.mod(ang + gaps[(np.arange(tears) + 1) % tears] * 0.5, 2 * np.pi)
    lf = np.interp(np.mod(TH, 2 * np.pi), np.sort(mid), lift[np.argsort(mid)], period=2 * np.pi)
    big = field(X * 1.5 + 9.1, Y * 1.5, seed + 40, 3, 0.5)
    Z = (lf * np.exp(-o * 9.0) - 0.055 * np.exp(-o * 2.2) + big * 0.075 * np.exp(-o * 1.7)).astype(f32)
    folds = field(X * 5.0, Y * 5.0 + 3.0, seed + 44, 3, 0.5)
    Z += folds * 0.022 * np.exp(-o * 3.2)

    # splinters: chips and scores, thickest near the opening, drawn out along their flight
    bare = np.zeros_like(Z); fresh = np.zeros_like(Z)
    for k in range(splinters):
        a = rng.uniform(0, 2 * np.pi)
        r = np.interp(a, la, lr, period=2 * np.pi) + 0.07 + 1.45 * rng.random() ** 1.8
        s = (0.0045 + 0.017 * rng.random() ** 2.6) * (1.25 - 0.4 * min(r, 1.6) / 1.6)
        lon = s * rng.uniform(1.0, 2.2) if rng.random() < 0.72 else s * rng.uniform(5, 14)
        if lon > 4 * s:
            s *= 0.45
        cx, cy = r * math.cos(a), r * math.sin(a)
        a += rng.normal(0, 0.12)
        e = 2.2 * lon
        x0, x1 = int((cx - e + HALF) / PX), int((cx + e + HALF) / PX) + 1
        y0, y1 = int((HALF - cy - e) / PX), int((HALF - cy + e) / PX) + 1
        if x0 < 0 or y0 < 0 or x1 >= M or y1 >= M:
            continue
        w = np.s_[y0:y1, x0:x1]
        dx, dy = X[w] - cx, Y[w] - cy
        lu, lv = (dx * math.cos(a) + dy * math.sin(a)) / lon, (-dx * math.sin(a) + dy * math.cos(a)) / s
        f = np.arctan2(lv, lu); p = rng.uniform(0, 6.28, 3)
        d = np.sqrt(lu * lu + lv * lv) * (1 + 0.20 * np.sin(2 * f + p[0]) + 0.16 * np.sin(3 * f + p[1]) + 0.10 * np.sin(7 * f + p[2]))      # no two alike
        Z[w] -= (smooth(1.0, 0.55, d) * s * 0.42).astype(f32)
        bare[w] = np.maximum(bare[w], smooth(1.30, 1.05, d))
        fresh[w] = np.maximum(fresh[w], smooth(1.12, 0.85, d) * rng.uniform(0.15, 1.0))

    gz = np.gradient(Z, PX)
    nm = np.stack([-gz[1], gz[0], np.ones_like(Z)], -1).astype(f32)
    nm /= np.linalg.norm(nm, axis=-1, keepdims=True)

    # ── cracks that run on from some of the tears ──
    slit = np.full_like(Z, 9.0)
    for i in range(tears):
        if not long_[i]:
            continue
        p = base[i].astype(float); d = ang[i] + rng.normal(0, 0.10); left = rng.uniform(0.22, 0.62); whole = left
        while left > 0:
            st = rng.uniform(0.03, 0.09)
            q = p + st * np.array([math.cos(d), math.sin(d)])
            w0 = 0.017 * (left / whole) ** 0.8; w1 = 0.017 * max(left - st, 0) / whole
            x0, x1 = sorted((p[0], q[0])); y0, y1 = sorted((p[1], q[1]))
            ix0, ix1 = max(0, int((x0 - 0.05 + HALF) / PX)), min(M, int((x1 + 0.05 + HALF) / PX) + 1)
            iy0, iy1 = max(0, int((HALF - y1 - 0.05) / PX)), min(M, int((HALF - y0 + 0.05) / PX) + 1)
            w = np.s_[iy0:iy1, ix0:ix1]
            s = np.clip(((X[w] - p[0]) * (q[0] - p[0]) + (Y[w] - p[1]) * (q[1] - p[1])) / st ** 2, 0, 1)
            dd = np.hypot(X[w] - (p[0] + s * (q[0] - p[0])), Y[w] - (p[1] + s * (q[1] - p[1])))
            slit[w] = np.minimum(slit[w], dd - (w0 + (w1 - w0) * s))
            p = q; left -= st; d += rng.normal(0, 0.38); d += (ang[i] - d) * 0.25
    gone = (out < 0) | (slit < 0)
    Z = np.where(gone, -0.60, Z)                                        # (deep enough to shade the edges)

    # ── the tongues ──
    zb = Z.astype(np.float64)
    nm, at = nm.astype(np.float64), np.zeros((M, M, 3))                 # at: tip, edge, what it is: 0 the ship's own paint, 1 the back of a plate, 2 its torn edge
    thick = 0.022
    for i in range(tears):
        pts, et, en, L = tongues[i]
        nu, nv = 170, 190
        u = np.linspace(0, 1, nu); v = np.linspace(0, 1, nv)
        hinge = np.stack([np.interp(u, np.linspace(0, 1, len(pts)), pts[:, k]) for k in (0, 1)], -1)
        # flat, before the blast: from the hinge toward the middle; the tip broken off somewhere, its sides torn
        reach = np.linalg.norm(0.5 * (pts[0] + pts[-1])) * rng.uniform(0.62, 1.05)
        lean, tw = rng.uniform(0.32, 0.68), rng.uniform(0.12, 0.42)                          # where along the hinge the tip points, how blunt it is
        ut = lean + (u - 0.5) * tw
        ragt = np.array([fbm(t * 7.0 * L, i * 17.3, seed + 80, 4, 0.46) for t in u])
        s_end = reach * (1.0 + 0.55 * ragt - 0.60 * np.abs(u - 0.5) ** 1.5)
        ts, s0 = np.einsum('ij,j->i', hinge - pts[0], et), np.einsum('ij,j->i', hinge - pts[0], en)
        V, U = np.meshgrid(v, u)
        side = np.abs(U - 0.5) * 2
        rs = np.array([[fbm(q * 4.2 + 40 * k + i * 9.0, 7.7, seed + 90, 4, 0.60) for q in v] for k in (0, 1)])
        tear = np.where(U < 0.5, rs[0][None, :], rs[1][None, :]) * np.sin(np.pi * V ** 0.7) * side ** 3
        Sx = V * s_end[:, None]                                                              # along the sheet, from the hinge
        full = Sx / reach
        T = ts[:, None] * (1 - full) + (ut * L)[:, None] * full + tear * 0.16 * L
        # bent about the hinge: a sharp turn first, then a gentle curl on to the tip, stronger on one side
        lop = rng.uniform(-0.35, 0.35)
        up = start[i] > 0
        turn = rng.uniform(0.16, 0.34)
        wrink = field((T * 2.6 + i * 13).astype(f32), (Sx * 2.6).astype(f32), seed + 100, 3, 0.40).astype(float)
        th = start[i] * (1 + 0.30 * lop * (U - 0.5) * 2) * smooth(-0.02, turn, full) + bend[i] * (1 + lop * (U - 0.5) * 2) * full ** rng.uniform(0.8, 1.7) + wrink * 0.75 * smooth(0, 0.4, full)
        ds = np.gradient(Sx, axis=1)
        N_in = np.cumsum(np.cos(th) * ds, axis=1) - np.cos(th[:, :1]) * ds[:, :1]
        rise = np.cumsum(np.sin(th) * ds, axis=1) - np.sin(th[:, :1]) * ds[:, :1]
        z0 = 0.02 + (lift[i] - 0.02) * np.sin(np.pi * u) - 0.05
        P = np.empty((nu, nv, 3))
        P[..., 0] = pts[0][0] + et[0] * T + en[0] * (s0[:, None] + N_in)
        P[..., 1] = pts[0][1] + et[1] * T + en[1] * (s0[:, None] + N_in)
        P[..., 2] = z0[:, None] + rise
        if up:                                                          # a folded tongue lies on the plate, it does not go through it
            over = np.maximum(-(s0[:, None] + N_in), 0)
            P[..., 2] = np.where(over > 0.005, np.maximum(P[..., 2], 0.035 + 0.05 * wrink + 0.02 * np.sin(over * 20)), P[..., 2])
        Q = normals(P)
        if Q[nu // 2, 1, 2] < 0:                                        # the painted side looks up at the hinge
            Q = -Q
        A = np.stack([np.clip(full, 0, 1), np.zeros_like(V)], -1)
        back = P - Q * (thick * (1 - 0.35 * V))[..., None]
        sheet(P, Q, A, zb, nm, at, HALF, 0.0, 1.0)                      # outer face: the ship's paint; seen from behind: bare
        sheet(back, -Q, A, zb, nm, at, HALF, 1.0, 1.0)
        for sl in (np.s_[0, :], np.s_[-1, :], np.s_[:, -1]):            # its broken edge, as thick as the plate
            a3, b3 = P[sl], back[sl]
            strip = np.stack([a3, 0.5 * (a3 + b3), b3], 1)
            sheet(strip, normals(strip), np.stack([np.stack([A[sl][:, 0]] * 3, 1), np.ones((len(a3), 3))], -1), zb, nm, at, HALF, 2.0, 2.0)

    Z, nm, what, tip = zb.astype(f32), nm.astype(f32), at[..., 2].astype(f32), at[..., 0].astype(f32)
    petal = tip > 0
    hole = gone & ~petal

    # ── surface: scale and hammer marks on the bare steel ──
    fine = field(X * 26.0, Y * 26.0, seed + 120, 4, 0.6)
    rough = np.where(petal, 0.55, np.exp(-o * 4.0) * 0.45)
    gf = np.gradient(fine, PX)
    nm[..., 0] += -np.clip(gf[1] * 0.0105, -0.5, 0.5) * rough; nm[..., 1] += np.clip(gf[0] * 0.0105, -0.5, 0.5) * rough
    nm[hole] = (0, 0, 1)
    nm /= np.linalg.norm(nm, axis=-1, keepdims=True)

    # ── bare steel: the backs, the edges; the paint has gone round the opening in a ragged ring, and off the tips ──
    coast = field(X * 3.1 + 5, Y * 3.1, seed + 130, 6, 0.60)
    ring = smooth(-0.05, 0.05, 0.13 + coast * 0.42 - o) * (what == 0) * (o > 0)
    flaked = smooth(-0.05, 0.10, coast + 0.55 * tip + 0.10) * ((what == 0) & petal)
    steel = np.where((what >= 1) | hole, 1.0, np.maximum(np.maximum(ring, flaked), np.clip(bare, 0, 1)))

    # ── soot, blown outward in tongues that waver a little, dense near the opening ──
    puff = field(X * 2.2 + 1.7, Y * 2.2, seed + 150, 6, 0.60)
    wx, wy = field(X * 1.9, Y * 1.9 + 4, seed + 152, 4, 0.55), field(X * 1.9 + 8, Y * 1.9, seed + 156, 4, 0.55)
    ca, sa = X + wx * 0.13 * R, Y + wy * 0.13 * R
    rr = np.maximum(np.hypot(ca, sa), 1e-3); ca, sa = ca / rr, sa / rr
    ln = np.log(np.maximum(R, 0.05))
    streak = field(ca * 8.0 + ln * 0.9, sa * 8.0 + 7.7, seed + 140, 5, 0.60)
    streak2 = field(ca * 2.3, sa * 2.3 + ln * 0.5, seed + 145, 3, 0.55)
    far = 0.50 + 0.85 * np.clip(0.5 + streak2 * 1.6, 0, 1.4) + 0.34 * streak
    s = np.clip(1.16 - (o + puff * 0.42) / np.maximum(far, 0.12), 0, 1)
    soot = s ** 0.85 * (0.96 + 0.40 * puff) + 0.5 * s * (1 - s) * streak
    spat = field(X * 30.0, Y * 30.0, seed + 160, 3, 0.62)
    soot += smooth(0.26, 0.44, spat) * np.exp(-o * 1.5) * 0.12 * (soot > 0.02)                # spatter
    soot = np.clip(soot * smooth(HALF - 0.04, HALF - 0.40, np.maximum(np.abs(X), np.abs(Y))), 0, 1)
    soot *= 1 - 0.75 * np.clip(fresh, 0, 1)                                                   # splinters struck through it

    # ── how open each place lies, and where the heat stays: thin torn edges, tips, the ends of cracks ──
    sky = openness(down(Z).astype(np.float64), 2 * HALF / N, 0.75, 16, 12)
    dist = ndi.distance_transform_edt(~((what == 2) | hole)) * PX
    hotn = field(X * 7.0, Y * 7.0 + 2, seed + 170, 4, 0.6)
    glow = (np.exp(-dist / 0.030) * 0.75 + np.exp(-dist / 0.13) * 0.42) * np.where(petal, 0.55 + 0.55 * tip, 0.55) * np.clip(0.78 + hotn * 1.5, 0.05, 1.5) * (R < 1.75)

    # ── tone: scratches, scale ──
    scr = field(X * 60.0, Y * 9.0, seed + 180, 3, 0.6) * 0.5 + field(X * 9.0, Y * 60.0, seed + 184, 3, 0.6) * 0.5
    tone = 0.5 + 0.34 * coast + 0.26 * fine + 0.18 * scr
    tone = np.where(what == 2, tone + 0.30, tone) + 0.38 * np.clip(fresh, 0, 1)

    n_ = down(nm); n_ /= np.linalg.norm(n_, axis=-1, keepdims=True)
    a = np.stack([n_[..., 0] * 0.5 + 0.5, n_[..., 1] * 0.5 + 0.5, sky, down(hole.astype(f32))], -1)
    b = np.stack([down(np.clip(x, 0, 1).astype(f32)) for x in (steel, soot, glow, tone)], -1)
    print('breach %d: opening %.0f %% of the wound' % (kind, 100 * hole.sum() * PX * PX / math.pi))
    return a, b


def inside(kind):
    """frames, stringers, decks, pipes and what burns behind them: broken toward the middle, whole further out. Decks lie level (along x)."""
    seed = KINDS[kind][0] + 700
    rng = np.random.default_rng(seed)
    n1, n2, n3 = field(X * 2.3, Y * 2.3, seed + 60, 3, 0.55), field(X * 6.1, Y * 6.1, seed + 64, 3, 0.55), field(X * 17.0, Y * 17.0, seed + 68, 2, 0.55)
    fine = field(X * 26.0, Y * 26.0, seed + 120, 4, 0.6)
    push = np.exp(-(R / 0.52) ** 2)                                     # bent where the blast went through, straight elsewhere
    high = [np.zeros_like(X), np.zeros_like(X)]                         # the two screens: cover, tone
    tone = [np.zeros_like(X), np.zeros_like(X)]
    rank = [np.full_like(X, -9.0), np.full_like(X, -9.0)]

    def put(k, cover, z, p, w=np.s_[:, :]):
        front = (cover > 0) & (z > rank[k][w])
        rank[k][w] = np.where(front, z, rank[k][w]); tone[k][w] = np.where(front, p, tone[k][w]); high[k][w] = np.maximum(high[k][w], cover)

    def member(k, across, along, at, wide, z, eaten, ragged, p, rivets=0.0):
        """a rolled bar at 'at': straight, with a kink where the blast caught it, its ends torn off"""
        kink, far, reach = rng.uniform(-0.6, 0.6), rng.uniform(0.05, 0.17) * rng.choice([-1, 1]), rng.uniform(0.30, 0.75)
        bow = push * (far * np.maximum(0, 1 - np.sqrt((along - kink) ** 2 + 0.02 ** 2) / reach) + n1 * 0.008)
        w = across - at - bow
        cover = np.clip((wide - np.abs(w)) / PX, 0, 1) * np.clip(((R + n2 * ragged * 1.5 + n3 * 0.04) - eaten) / (2 * PX), 0, 1)
        q = w / wide                                                    # a flat face between two rolled edges: the upper one takes the light, the lower is dark
        t = p * (0.50 + 0.10 * q) + 0.46 * np.exp(-((q - 0.84) / 0.11) ** 2) - 0.22 * np.exp(-((q + 0.80) / 0.16) ** 2)
        if rivets:
            for e in (-0.45, 0.45):
                d = np.hypot(np.mod(along / rivets, 1.0) * rivets - rivets * 0.5, w - e * wide)
                t += 0.26 * np.clip(1.5 - d / 0.0050, 0, 1) - 0.12 * np.clip(1 - np.abs(d - 0.0085) / 0.003, 0, 1)
        put(k, cover, z, t)

    def rope(k, pts, rad, z, p):
        """a cable, given by its points"""
        for a, b in zip(pts[:-1], pts[1:]):
            x0, x1 = int((min(a[0], b[0]) - 3 * rad + HALF) / PX), int((max(a[0], b[0]) + 3 * rad + HALF) / PX) + 1
            y0, y1 = int((HALF - max(a[1], b[1]) - 3 * rad) / PX), int((HALF - min(a[1], b[1]) + 3 * rad) / PX) + 1
            if x0 < 0 or y0 < 0 or x1 >= M or y1 >= M:
                continue
            w = np.s_[y0:y1, x0:x1]
            d = np.array(b) - np.array(a); L2 = d @ d
            u = np.clip(((X[w] - a[0]) * d[0] + (Y[w] - a[1]) * d[1]) / L2, 0, 1)
            ex, ey = X[w] - a[0] - u * d[0], Y[w] - a[1] - u * d[1]
            put(k, np.clip((rad - np.hypot(ex, ey)) / PX + 0.5, 0, 1), z, p * (0.55 + 0.5 * np.clip(ey / rad, -1, 1)), w)

    def scrap(k, c, size, z, p):
        """a torn piece of plate hanging in the way"""
        e = size * 1.7
        x0, x1, y0, y1 = int((c[0] - e + HALF) / PX), int((c[0] + e + HALF) / PX), int((HALF - c[1] - e) / PX), int((HALF - c[1] + e) / PX)
        w = np.s_[y0:y1, x0:x1]
        a = rng.uniform(0, np.pi); dx, dy = X[w] - c[0], Y[w] - c[1]
        u, v = dx * np.cos(a) + dy * np.sin(a), -dx * np.sin(a) + dy * np.cos(a)
        d = np.maximum(np.abs(u + v * rng.uniform(-0.5, 0.5)) - size, np.abs(v) - size * rng.uniform(0.25, 0.6)) + n2[w] * 0.05 + n3[w] * 0.016      # its edges are ragged
        cover = np.clip(-d / PX, 0, 1)
        put(k, cover, z, p * (0.75 + 0.5 * (u + v) / size * rng.choice([-0.5, 0.5])) + 0.45 * np.clip(1 + d / 0.008, 0, 1), w)

    span = HALF + 0.3
    decks = np.arange(-span, span, 0.40) + rng.uniform(-0.12, 0.12); walls = np.arange(-span, span, 0.52) + rng.uniform(-0.2, 0.2)
    for y0 in decks:                                                                        # decks, seen edge on
        member(1, Y, X, y0, 0.024, 0.0, rng.uniform(0.18, 0.44), 0.10, 0.75)
    for x0 in walls:                                                                        # bulkheads
        member(1, X, Y, x0, 0.018, -0.1, rng.uniform(0.15, 0.45), 0.10, 0.60)
    for k in range(10):                                                                     # pipes and cable runs
        flat = rng.random() < 0.6
        a_, b_ = (Y, X) if flat else (X, Y)
        at, rad = rng.uniform(-1.4, 1.4) if k > 4 else rng.uniform(-0.6, 0.6), rng.uniform(0.012, 0.030)
        member(1, a_, b_, at, rad, 0.1 + 0.01 * k, rng.uniform(0.02, 0.30), 0.12, rng.uniform(0.55, 1.0))
    for k in range(7):
        a, r_ = rng.uniform(0, 2 * np.pi), rng.uniform(0.15, 0.62)
        scrap(1, (r_ * np.cos(a), r_ * np.sin(a)), rng.uniform(0.045, 0.13), 0.5 + 0.1 * k, rng.uniform(0.25, 0.8))
    strs, frms = np.arange(-span, span, 0.235) + rng.uniform(-0.06, 0.06), np.arange(-span, span, 0.37) + rng.uniform(-0.12, 0.12)
    for y0 in strs:                                                                         # stringers
        member(0, Y, X, y0, 0.021, 0.0, rng.uniform(0.26, 0.56), 0.12, 0.62)
    for x0 in frms:                                                                         # frames, stouter, riveted
        member(0, X, Y, x0, 0.036, 0.1, rng.uniform(0.30, 0.60), 0.13, 0.58, rivets=0.050)
    for x0 in frms:                                                                         # brackets in the corners between them
        for y0 in strs:
            if math.hypot(x0, y0) < 0.60 or math.hypot(x0, y0) > 1.9 or rng.random() < 0.45:
                continue
            sx, sy = rng.choice([-1, 1]), rng.choice([-1, 1]); e = 0.115
            i0, i1, j0, j1 = int((x0 - e + HALF) / PX), int((x0 + e + HALF) / PX), int((HALF - y0 - e) / PX), int((HALF - y0 + e) / PX)
            if i0 < 0 or j0 < 0 or i1 >= M or j1 >= M:
                continue
            w = np.s_[j0:j1, i0:i1]
            u, v = (X[w] - x0) * sx, (Y[w] - y0) * sy
            d = np.maximum(u + v - 0.105, np.maximum(-u, -v)); hole = 0.014 - np.hypot(u - 0.052, v - 0.040)
            put(0, np.clip(-np.maximum(d, hole) / PX, 0, 1), 0.05, 0.42 + 0.35 * np.clip(1 + d / 0.006, 0, 1), w)
    for k in range(6):                                                                      # cables torn loose, hanging
        a = rng.uniform(0, 2 * np.pi); r_ = rng.uniform(0.40, 0.70)
        x, y = r_ * np.cos(a), abs(r_ * np.sin(a)) * rng.uniform(0.4, 1.0)
        if rng.random() < 0.5:                                          # from one side to the other
            x1, y1 = x + rng.uniform(0.4, 0.8) * -np.sign(x), y + rng.uniform(-0.2, 0.2); sag = rng.uniform(0.10, 0.34)
            pts = [(x + (x1 - x) * t, y + (y1 - y) * t - sag * 4 * t * (1 - t)) for t in np.linspace(0, 1, 26)]
        else:                                                           # one end free
            l, c = rng.uniform(0.25, 0.60), rng.uniform(-0.22, 0.22)
            pts = [(x + c * t * t + 0.02 * math.sin(t * 7 + a), y - l * t) for t in np.linspace(0, 1, 22)]
        rope(0 if k % 2 else 1, pts, rng.uniform(0.0055, 0.0095), 2.0, rng.uniform(0.4, 0.9))

    # each compartment burns as it likes, brightest low down; where its walls are gone the fires run together
    wx, wy = field(X * 1.7, Y * 1.7 + 4, seed + 152, 4, 0.55), field(X * 1.7 + 8, Y * 1.7, seed + 156, 4, 0.55)
    f1 = field(X * 2.6 + wx * 0.9, Y * 2.0 + wy * 0.9, seed + 190, 5, 0.58); f2 = field(X * 7.0 + wx * 2, Y * 4.6 + wy * 2, seed + 196, 5, 0.62)
    room = np.zeros_like(X)
    for x0, x1 in zip(walls[:-1], walls[1:]):
        for y0, y1 in zip(decks[:-1], decks[1:]):
            q = rng.random() ** 1.5
            room = np.where((X >= x0) & (X < x1) & (Y >= y0) & (Y < y1), (0.08 + 0.95 * q) * (1.0 - 0.50 * np.clip((Y - y0) / (y1 - y0), 0, 1)), room)
    soft = ndi.gaussian_filter(room, 0.10 / PX); room = ndi.gaussian_filter(room, 0.02 / PX)
    k = np.clip(np.exp(-(R / 0.60) ** 2) * 1.3, 0, 1)
    room = room * (1 - k) + soft * k
    fire = np.clip(room * (0.50 + 1.6 * f1) + 0.9 * np.clip(f2 * 1.3 + 0.08, 0, 1) * room, 0, 1)
    t_ = np.where(high[0] > 0.5, tone[0], tone[1]) * (0.92 + 0.30 * fine + 0.30 * n2) + 0.02
    print('  inside: frames over %.0f %%, decks %.0f %%, burning %.2f on average' % (100 * high[0].mean(), 100 * high[1].mean(), fire.mean()))
    return np.stack([down(np.clip(x, 0, 1).astype(f32), SS) for x in (high[0], high[1], fire, t_)], -1)


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, '..', '..', 'Assets', 'Resources', 'Damage')
    only = 'inside' in sys.argv                                          # the insides alone
    kinds = [int(k) for k in sys.argv[2:] if k != 'inside'] or sorted(KINDS)
    os.makedirs(out, exist_ok=True)
    rng = np.random.default_rng(3)
    for k in kinds:
        plates = [] if only else list(zip(('Breach%da' % k, 'Breach%db' % k), plate(k)))
        for name, x in plates + [('Inside%d' % k, inside(k))]:
            y = np.clip(x, 0, 1) * 255 + rng.random(x.shape) - 0.5
            p = os.path.join(out, name + '.png')
            Image.fromarray(np.clip(np.round(y), 0, 255).astype(np.uint8), 'RGBA').save(p, compress_level=6)
            print('  ', os.path.basename(p), x.shape[0], '%.1f MB' % (os.path.getsize(p) / 1e6))


if __name__ == '__main__':
    main()
