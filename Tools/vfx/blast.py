#!/usr/bin/env python3
"""Explosion, fire and smoke flipbooks for the game, computed as real (if simplified) gas dynamics on the GPU.

A cube of gas is solved step by step: burning fuel expands and heats, turbulence folds it, radiation cools it, soot forms where it cools.
There is no gravity: these go off in space. Every frame is then integrated along the line of sight into eight pictures:
how it looks lit from the right, left, top, bottom, front and back (so that the game can light it from any sun), its cover, and its own glow.

  python blast.py <name> [--n 192] [--px 256] [--out DIR] [--preview FILE] [--frames 64]
  names: see SHOTS at the end of this file
needs: pip install mlx numpy pillow   (Apple silicon; computed on the GPU)
"""
import sys, math, time, argparse, os
import numpy as np
import mlx.core as mx
from PIL import Image

ap = argparse.ArgumentParser()
ap.add_argument('name'); ap.add_argument('--n', type=int, default=192); ap.add_argument('--px', type=int, default=256)
ap.add_argument('--out', default='.'); ap.add_argument('--preview', default=''); ap.add_argument('--frames', type=int, default=64)
ap.add_argument('--rest', type=float, default=0.0, help='seconds to leave the GPU idle after each frame')
A = ap.parse_args()
N = A.n; H = 2.0 / N
mx.set_cache_limit(512 << 20); mx.set_memory_limit(3 << 30)          # leave the machine's memory to its user

HEADER = f"""
constant int N = {N};
inline int ix(int x, int y, int z) {{ return ((clamp(z,0,N-1) * N + clamp(y,0,N-1)) * N + clamp(x,0,N-1)); }}
template <int C> inline void tri(const device float* a, float3 p, thread float* r, thread float* lo, thread float* hi)
{{
    p = clamp(p, float3(0.0), float3(N - 1.001));
    int3 i = int3(floor(p)); float3 f = p - float3(i);
    for (int c = 0; c < C; c++) {{ r[c] = 0; lo[c] = 1e9; hi[c] = -1e9; }}
    for (int k = 0; k < 8; k++)
    {{
        int3 o = int3(k & 1, (k >> 1) & 1, k >> 2);
        float w = (o.x ? f.x : 1 - f.x) * (o.y ? f.y : 1 - f.y) * (o.z ? f.z : 1 - f.z);
        int b = ix(i.x + o.x, i.y + o.y, i.z + o.z) * C;
        for (int c = 0; c < C; c++) {{ float v = a[b + c]; r[c] += w * v; lo[c] = min(lo[c], v); hi[c] = max(hi[c], v); }}
    }}
}}
inline float3 velAt(const device float* v, float3 p)
{{
    float r[3], lo[3], hi[3]; tri<3>(v, p, r, lo, hi); return float3(r[0], r[1], r[2]);
}}
"""
# back-trace with a midpoint step; dirn = +1 looks upstream (the step itself), -1 downstream (MacCormack's check)
ADV = """
    int3 g = int3(thread_position_in_grid); float3 p = float3(g); int b = ix(g.x, g.y, g.z);
    float k = dt[0] * dirn[0];
    float3 v0 = float3(vel[b*3], vel[b*3+1], vel[b*3+2]);
    float3 q = p - k * velAt(vel, p - 0.5 * k * v0);
    float r[CH], lo[CH], hi[CH]; tri<CH>(phi, q, r, lo, hi);
    for (int c = 0; c < CH; c++) out[b*CH+c] = r[c];
"""
FIX = """
    int3 g = int3(thread_position_in_grid); float3 p = float3(g); int b = ix(g.x, g.y, g.z);
    float k = dt[0];
    float3 v0 = float3(vel[b*3], vel[b*3+1], vel[b*3+2]);
    float3 q = p - k * velAt(vel, p - 0.5 * k * v0);
    float r[CH], lo[CH], hi[CH]; tri<CH>(phi, q, r, lo, hi);
    for (int c = 0; c < CH; c++) { float v = fwd[b*CH+c] + 0.5 * sharp[0] * (phi[b*CH+c] - back[b*CH+c]); out[b*CH+c] = clamp(v, lo[c], hi[c]); }
"""
adv_k = mx.fast.metal_kernel(name='adv', input_names=['phi', 'vel', 'dt', 'dirn'], output_names=['out'], source=ADV, header=HEADER)
fix_k = mx.fast.metal_kernel(name='fix', input_names=['phi', 'vel', 'dt', 'fwd', 'back', 'sharp'], output_names=['out'], source=FIX, header=HEADER)

def advect(phi, vel, dt, sharp=1.0):
    ch = phi.shape[-1]
    d = mx.array([dt / H], dtype=mx.float32); run = dict(grid=(N, N, N), threadgroup=(8, 8, 4), output_shapes=[phi.shape], output_dtypes=[mx.float32])
    f = adv_k(inputs=[phi, vel, d, mx.array([1.0])], template=[('CH', ch)], **run)[0]
    if sharp <= 0: return f
    r = adv_k(inputs=[f, vel, d, mx.array([-1.0])], template=[('CH', ch)], **run)[0]
    return fix_k(inputs=[phi, vel, d, f, r, mx.array([sharp], dtype=mx.float32)], template=[('CH', ch)], **run)[0]

# ── spectral tools ──
_k = np.fft.fftfreq(N, d=1.0 / N).astype(np.float32) * math.pi; _kr = np.arange(N // 2 + 1, dtype=np.float32) * math.pi
KZ = mx.array(_k)[:, None, None]; KY = mx.array(_k)[None, :, None]; KX = mx.array(_kr)[None, None, :]
K2 = KX * KX + KY * KY + KZ * KZ; K2i = mx.where(K2 > 0, 1.0 / mx.maximum(K2, 1e-6), 0.0)
def F(a): return mx.fft.rfftn(a, axes=(0, 1, 2))
def IF(a): return mx.fft.irfftn(a, s=(N, N, N), axes=(0, 1, 2))
I = mx.array(1j, dtype=mx.complex64)

def project(vel, div, visc=0.0):
    """Takes the pressure out: what is left of the flow has exactly the wanted divergence (the swelling of the burning gas)."""
    fx, fy, fz = F(vel[..., 0]), F(vel[..., 1]), F(vel[..., 2])
    kd = (KX * fx + KY * fy + KZ * fz) * K2i
    if div is not None: kd = kd + I * F(div) * K2i            # i k·u = D  →  add −i k D/k² … written with the same factor
    damp = GRID ** visc if visc > 0 else 1.0
    return mx.stack([IF((fx - KX * kd) * damp), IF((fy - KY * kd) * damp), IF((fz - KZ * kd) * damp)], axis=-1)

GRID = mx.exp(-mx.power(mx.sqrt(K2) / (math.pi * N * 0.36), 6.0))

def curl(vel):
    fx, fy, fz = F(vel[..., 0]), F(vel[..., 1]), F(vel[..., 2])
    return mx.stack([IF(I * (KY * fz - KZ * fy)), IF(I * (KZ * fx - KX * fz)), IF(I * (KX * fy - KY * fx))], axis=-1)

def grad(a):
    f = F(a); return mx.stack([IF(I * KX * f), IF(I * KY * f), IF(I * KZ * f)], axis=-1)

def confinement(vel, eps):
    w = curl(vel); m = mx.sqrt((w * w).sum(-1) + 1e-6)
    g = grad(m); g = g / (mx.sqrt((g * g).sum(-1, keepdims=True)) + 1e-3)
    return eps * H * mx.stack([g[..., 1] * w[..., 2] - g[..., 2] * w[..., 1], g[..., 2] * w[..., 0] - g[..., 0] * w[..., 2], g[..., 0] * w[..., 1] - g[..., 1] * w[..., 0]], axis=-1)

def turbulence(seed, kmin, kmax, slope):
    """A divergence-free random flow, unit rms, with a power-law spectrum between two wave numbers (cycles per cube)."""
    key = mx.random.key(seed); ks = mx.random.split(key, 3)
    n = [F(mx.random.normal((N, N, N), key=k)) for k in ks]
    k = mx.sqrt(K2) / math.pi
    amp = mx.where((k >= kmin) & (k <= kmax), mx.power(mx.maximum(k, 1e-3), -(slope + 2.0) * 0.5), 0.0)
    n = [x * amp for x in n]
    kd = (KX * n[0] + KY * n[1] + KZ * n[2]) * K2i
    v = mx.stack([IF(n[0] - KX * kd), IF(n[1] - KY * kd), IF(n[2] - KZ * kd)], axis=-1)
    v = v / mx.sqrt((v * v).sum(-1).mean()); mx.eval(v); return v

def noise(seed, kmin, kmax, slope):
    f = F(mx.random.normal((N, N, N), key=mx.random.key(seed))); k = mx.sqrt(K2) / math.pi
    v = IF(f * mx.where((k >= kmin) & (k <= kmax), mx.power(mx.maximum(k, 1e-3), -(slope + 2.0) * 0.5), 0.0))
    v = v / mx.sqrt((v * v).mean()); mx.eval(v); return v

_c = (np.arange(N, dtype=np.float32) + 0.5) * H - 1.0
X = mx.array(_c)[None, None, :]; Y = mx.array(_c)[None, :, None]; Z = mx.array(_c)[:, None, None]
def smooth(a, b, x): t = mx.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def ball(c, r, soft): return 1 - smooth(r * (1 - soft), r * (1 + soft), mx.sqrt((X - c[0]) ** 2 + (Y - c[1]) ** 2 + (Z - c[2]) ** 2))
_e = 1.0 - np.abs(_c); _w = np.clip(_e / 0.10, 0, 1); _w = _w * _w * (3 - 2 * _w)
WALL = (mx.array(_w)[None, None, :] * mx.array(_w)[None, :, None] * mx.array(_w)[:, None, None])[..., None]

def blur(a, r): return IF(F(a) * mx.exp(-0.5 * K2 * r * r))

# ── the camera: orthographic, looking along −Z ──
def picture(T, s, look):
    """T, s → (right, left, top, bottom, front, back, cover, glow), all premultiplied, px × px."""
    s = mx.maximum(blur(s, H * 0.75), 0); T = mx.maximum(blur(T, H * 0.55), 0)            # (nothing finer than the grid can carry)
    sig = s * look['kappa']
    e = mx.power(mx.clip(T, 0, 2), look.get('tpow', 3.0))
    hot = e * look.get('hotcover', 6.0)                          # flame hides a little of what is behind it, too
    ext = sig + hot
    da = 1 - mx.exp(-ext * H)
    od = mx.cumsum(ext, axis=0, reverse=True, inclusive=False) * H         # from the camera (+Z) inwards
    tr = mx.exp(-od) * da
    def lit(axis, rev):
        t = mx.cumsum(sig, axis=axis, reverse=rev, inclusive=False) * H
        g = look.get('scatter', 0.55)                           # several scatterings let light seep deep into a cloud
        return (1 - g) * mx.exp(-t) + g * (0.62 * mx.exp(-t * 0.30) + 0.38 * mx.exp(-t * 0.09))
    ph = da * 0 + 1
    share = sig / mx.maximum(ext, 1e-5)
    L = [(tr * share * lit(2, True)).sum(0), (tr * share * lit(2, False)).sum(0), (tr * share * lit(1, True)).sum(0), (tr * share * lit(1, False)).sum(0),
         (tr * share * lit(0, True)).sum(0), (tr * share * lit(0, False)).sum(0)]
    cover = tr.sum(0)
    # its own light: straight from the flame, and what the smoke round it catches
    gl = (blur(e, look.get('halo', 0.055)) * look.get('halo_amt', 0.30) + blur(e, look.get('halo', 0.055) * 2.6) * look.get('halo_amt', 0.30) * 0.55)
    tr2 = mx.exp(-od)
    glow = (tr2 * (e * look.get('emit', 10.0) + mx.maximum(gl, 0) * sig * look.get('halo_k', 1.0)) * H).sum(0)
    rr = mx.sqrt(X[0] ** 2 + Y[0] ** 2); vig = 1 - smooth(0.86, 0.985, rr)         # nothing may touch the edge of its picture
    out = mx.stack(L + [cover, glow], axis=-1) * vig[..., None]
    mx.eval(out)
    return np.array(out)[::-1, :, :]                             # row 0 = top

def resize(img, px):
    if img.shape[0] == px: return img
    return np.stack([np.asarray(Image.fromarray(img[..., c].astype(np.float32), 'F').resize((px, px), Image.BICUBIC if px > img.shape[0] else Image.LANCZOS)) for c in range(img.shape[-1])], -1)

# ── what the game's shader will make of it (for judging the look here) ──
def ramp(g):
    """glow → colour of hot soot: deep red, orange, yellow, white."""
    g = np.maximum(g, 0)[..., None]
    t = np.clip(np.power(g, 0.45) / 1.55, 0, 1)
    c = np.array([1.0, 0.16, 0.018]) * (1 - t) + np.array([1.0, 0.62, 0.22]) * t
    return c * g
def shade(f, sun=(-0.55, 0.62, 0.56), suncol=(2.3, 2.1, 1.85), amb=(0.10, 0.12, 0.17), albedo=0.15, em=1.0):
    s = np.array(sun) / np.linalg.norm(sun); w = s * s
    l = f[..., 0 if s[0] > 0 else 1] * w[0] + f[..., 2 if s[1] > 0 else 3] * w[1] + f[..., 4 if s[2] > 0 else 5] * w[2]
    a = f[..., :6].mean(-1)
    c = (l[..., None] * np.array(suncol) + a[..., None] * np.array(amb) * 2) * albedo * np.array([1.0, 0.95, 0.90]) + ramp(f[..., 7]) * em
    return c, f[..., 6]
def tone(c):                                                     # close to the game's ACES curve
    a, b, cc, d, e = 2.51, 0.03, 2.43, 0.59, 0.14
    c = np.clip(c * 0.8, 0, None); c = np.clip(c * (a * c + b) / (c * (cc * c + d) + e), 0, 1)
    return (np.power(c, 1 / 2.2) * 255 + 0.5).astype(np.uint8)

# ── the run ──
def simulate(P):
    rs = np.random.RandomState(P['seed'])
    nf = A.frames + (P['loop_extra'] if P['kind'] == 'plume' else 0)
    vel = mx.zeros((N, N, N, 3)); q = mx.zeros((N, N, N, 4))     # q: gas mark (1 inside the blast), temperature, soot, fuel left
    turb = [turbulence(P['seed'] * 10 + i, P.get('kmin', 3), min(P.get('kmax', 40), N * 0.40), P.get('slope', 1.7)) for i in range(3)]
    lump = mx.clip(noise(P['seed'] + 77, 2, 26, 2.4), -1.5, 2.2)
    patch = mx.clip(0.5 + 0.55 * noise(P['seed'] + 78, 3, 30, 2.0), 0, 1.4)            # richer and leaner mixture: some of it burns longer
    if P['kind'] == 'blast':
        bs = P.get('base', (0, 0, 0)); r = mx.sqrt((X - bs[0]) ** 2 + (Y - bs[1]) ** 2 + (Z - bs[2]) ** 2)
        r0 = P['r0']
        m = 1 - smooth(r0 * 0.86, r0 * 1.14, r + lump * r0 * P.get('lump', 0.30))
        for j in range(P['jets']):
            d = rs.normal(size=3); d /= np.linalg.norm(d)
            if P.get('hemi'): d[1] = abs(d[1]) * 0.9 + P.get('steep', 0.7); d /= np.linalg.norm(d)
            a = rs.uniform(*P['jet_v']); c = d * r0 * rs.uniform(0.7, 1.25) + np.array(bs); rj = r0 * rs.uniform(0.30, 0.58)
            b = ball(c, rj, 0.5); m = mx.maximum(m, b)
            g = ball(c, rj * 1.3, 0.6)
            vel = vel + g[..., None] * mx.array((d * a).astype(np.float32))
        if P.get('hemi'):
            vel = vel + m[..., None] * mx.array([0.0, P.get('throw', 3.4), 0.0]); FLOOR = smooth(bs[1] - 0.10, bs[1] - 0.02, Y)
        q = mx.stack([m, m * 1.0, m * P.get('soot0', 0.10), m * mx.clip(patch * 2.4 - P.get('lean', 0.6), 0, 1.6)], axis=-1)
        # small charges that go off a moment later, inside or at the rim
        pops = [(rs.uniform(*P['pop_t']), rs.normal(size=3), rs.uniform(0.35, 0.62)) for _ in range(P.get('pops', 0))]
    else: pops = []
    pops.sort(key=lambda a: a[0])
    mx.eval(vel, q)
    t = 0.0; frames = []; T_end = P['time']; k = 0
    want = [P.get('warm', 0.0) + T_end * ((i + P.get('first', 0.35)) / nf) ** P.get('pace', 1.5) for i in range(nf)]
    dt0 = P.get('dt', 1 / 140.0); step = 0
    while k < nf:
        dt = min(dt0 if t > 0.25 or P['kind'] != 'blast' else dt0 * 0.5, want[k] - t) if want[k] - t > 1e-6 else 0.0
        if dt > 0:
            m, T, s, fu = q[..., 0], q[..., 1], q[..., 2], q[..., 3]
            D = None
            if P['kind'] == 'blast':
                D = m * (P['swell'] / P['tau'] * math.exp(-t / P['tau']))
                if P.get('feed') and t < P['feed'][0]:
                    # out of a breach it keeps coming for a moment
                    x = 1 - t / P['feed'][0]; src = ball(bs, r0 * 0.85, 0.5) * mx.clip(0.7 + 0.6 * mx.roll(lump, int(t * 500) % N, axis=1), 0, 1.2)
                    m = mx.maximum(m, src); T = mx.maximum(T, src); fu = mx.maximum(fu, src * patch * 1.7); s = mx.maximum(s, src * 0.12)
                    D = D + src * (P['feed'][2] * x)
                    wob = 0.30 * math.sin(t * 21.0), 0.30 * math.cos(t * 17.0)
                    side = mx.stack([X / r0 * 0.55 + wob[0] + 0.35 * mx.roll(lump, 31, axis=0), lump * 0.25 + 1, Z / r0 * 0.55 + wob[1] + 0.35 * mx.roll(lump, 57, axis=2)], axis=-1)
                    vel = vel + (side * (P['feed'][1] * (0.35 + 0.65 * x)) - vel) * (src * min(1.0, dt * 60))[..., None]
                while pops and pops[0][0] <= t:
                    _, d, rk = pops.pop(0); d = d / np.linalg.norm(d)
                    if P.get('hemi'): d[1] = abs(d[1])
                    here = (r0 * math.exp(P['swell'] / 3 * (1 - math.exp(-t / P['tau']))))
                    c_ = d * here * rs.uniform(0.35, 0.95) + np.array(bs)
                    if P.get('hemi'): c_ = c_ * np.array([0.7, 1, 0.7]) + np.array([0, rs.uniform(0.05, 0.55) * min(1.0, 0.3 + t * 2.4), 0])
                    b = ball(c_, here * rk * 0.50, 0.75) * mx.clip(0.45 + 0.75 * lump, 0, 1)          # (ragged, not a ball)
                    T = mx.maximum(T, b * 1.05); m = mx.maximum(m, b); vel = vel + b[..., None] * mx.array((d * rs.uniform(0.5, 1.3)).astype(np.float32))
                    D = D + b * 26.0; fu = mx.maximum(fu, b * patch * 1.6)
            else:
                # a burner: gas and fuel stream in at the bottom, a steady wind carries them up and tears at them
                w = P['wind']; y0 = -0.86
                src = ball((0, y0, 0), P['r0'], 0.45)
                flick = 0.75 + 0.30 * math.sin(t * 7.0) + 0.22 * math.sin(t * 17.0 + 1.0)
                jit = mx.clip(0.75 + 0.75 * mx.roll(lump, int(t * P.get('lump_v', 60)) % N, axis=1), 0, 2)
                m = mx.maximum(m, src); T = mx.maximum(T, src * mx.clip(jit, 0.3, 1.1)); fu = mx.maximum(fu, src * jit * P.get('fuel', 1.2)); s = mx.maximum(s, src * jit * P.get('soot0', 0.2))
                D = src * P['swell'] * flick
                up = mx.array([0.0, 1.0, 0.0])
                vel = vel + src[..., None] * up * (P.get('push', 2.0) * flick * dt * 10)
                vel = vel + (up * w - vel) * ((1 - math.exp(-dt * P.get('drive', 1.6))) * (1 - 0.5 * mx.clip(m, 0, 1)))[..., None]
                vel = vel + up * (P.get('lift', 1.2) * dt * mx.clip(T, 0, 1.2))[..., None]
                keep = 1 - smooth(0.80, 0.98, Y); q_edge = keep * (1 - smooth(0.80, 0.97, mx.abs(X))) * (1 - smooth(0.80, 0.97, mx.abs(Z)))
                m, T, s, fu = m * q_edge, T * q_edge, s * q_edge, fu * q_edge          # what leaves at the top must not come back in at the bottom
            # burning lasts a moment, then the gas only cools: hot parts lose heat fastest (radiation), thin edges by mixing
            hold = max(0.0, 1 - t / P.get('burn', 0.2)) if P['kind'] == 'blast' else 0.0
            cool = P['cool'] * (1 - hold)
            if True:
                rate = P.get('rate', 2.6)
                T = T + dt * P.get('heat', 9.0) * fu * mx.maximum(1.05 - T, 0); fu = fu * math.exp(-dt * rate)
            wrap = blur(m * 0.4 + s, P.get('skin', 0.045)); open_ = mx.exp(-mx.maximum(wrap, 0) * P.get('wrap', 2.2))
            T = T * mx.exp(-dt * cool * (P.get('inner', 0.16) + open_ * (0.5 + 1.6 * mx.power(mx.clip(T, 0, 2), 2.0))))
            # soot: made while hot gas cools through the middle range; it thins out in the end
            s = s + dt * P['soot'] * m * mx.exp(-mx.square((T - 0.42) / 0.26))
            if P['kind'] == 'blast':
                x = t / T_end; late = max(0.0, (x - P.get('thin_at', 0.12)) / (1 - P.get('thin_at', 0.12)))
                s = s * math.exp(-dt * P.get('fade', 0.25) * (0.2 + 2.2 * late)) - dt * P.get('eat', 0.10) * late * (1 + 0.6 * lump)
                s = mx.maximum(s, 0)
                if D is not None: s = s * mx.exp(-dt * mx.clip(D, 0, 60) * P.get('dilute', 0.06))
            else:
                # the plume frays out toward its end
                far = smooth(P.get('fray', -0.25), 0.92, Y)
                s = mx.maximum(s * mx.exp(-dt * P.get('fade', 0.25) * (1 + 3.5 * far)) - dt * P.get('eat', 0.8) * far * (1 + 0.7 * lump), 0)
            q = mx.stack([m, T, s, fu], axis=-1); mx.eval(q, vel)
            # turbulence: stirred hard while it swells, then left to itself
            amp = P['stir'] * ((math.exp(-t / P.get('stir_t', 0.35)) + P.get('stir_min', 0.10)) if P['kind'] == 'blast' else 1.0)
            tn = turb[step % 3]; sh = [int(x) for x in rs.randint(0, N, 3)]
            if step % 6 == 0: cur = mx.roll(turb[rs.randint(3)], sh, axis=(0, 1, 2)) * mx.array(rs.choice([-1.0, 1.0], 3).astype(np.float32))
            edge = mx.clip(m * 1.4, 0, 1)
            vel = vel + (cur * edge[..., None]) * (amp * dt * 10.0)
            cf = P.get('confine', 0) * ((math.exp(-t / P.get('confine_t', 0.45)) + P.get('confine_min', 0.08)) if P['kind'] == 'blast' else 1.0)
            if cf > 0: vel = vel + confinement(vel, cf) * dt; mx.eval(vel)
            vel = vel * math.exp(-dt * P.get('drag', 0.6))
            vel = project(vel, D, P.get('visc', 1.0) * dt * 100); mx.eval(vel)
            vel = vel * WALL if P['kind'] == 'blast' else vel
            crisp = max(0.0, 1 - max(0.0, t / T_end - 0.30) / 0.25) if P['kind'] == 'blast' else P.get('crisp', 0.8)
            vn = advect(vel, vel, dt, crisp); mx.eval(vn); q = advect(q, vel, dt, crisp)
            if P['kind'] == 'blast': q = q * WALL
            if P.get('hemi'): q = q * FLOOR[..., None]; vn = vn * mx.stack([FLOOR * 0 + 1, FLOOR, FLOOR * 0 + 1], axis=-1)
            vel = vn
            mx.eval(vel, q)
            t += dt; step += 1
        if want[k] - t <= 1e-6:
            f = resize(picture(q[..., 1], q[..., 2], P['look']), A.px)
            if P['kind'] == 'blast':
                u = (k + 1) / nf; f = f * (1 - min(1.0, max(0.0, (u - 0.86) / 0.14)) ** 1.5)          # nothing is left on the last frame
            frames.append(np.maximum(f, 0)); k += 1
            if A.rest > 0: time.sleep(A.rest)
    fr = np.stack(frames)
    if P['kind'] == 'plume':
        # make it run in a circle: the run-out melts into the frames before the first one
        nx = P['loop_extra']; a = fr[:nf - nx].copy(); tail = fr[nf - nx:]
        for i in range(nx): w_ = (i + 0.5) / nx; w_ = w_ * w_ * (3 - 2 * w_); a[i] = tail[i] * (1 - w_) + a[i] * w_
        fr = a
    return fr

LOOK = dict(kappa=26.0, tpow=3.0, emit=16.0, hotcover=4.0, halo=0.045, halo_amt=0.30, halo_k=0.4, scatter=0.36)
BALL = dict(kind='blast', r0=0.118, jets=14, jet_v=(1.4, 4.0), swell=3.7, tau=0.09, burn=0.05, cool=10.0, inner=0.07, wrap=3.0, soot=2.7, soot0=0.10, lean=0.6, heat=11.0, rate=2.2, fade=2.2, eat=0.28, thin_at=0.14, dilute=0.10,
            stir=4.6, stir_t=0.22, stir_min=0.05, confine=5.0, confine_t=0.35, confine_min=0.05, drag=1.7, time=2.6, pace=1.6, pops=7, pop_t=(0.04, 0.34), lump=0.42, look=LOOK)
FIRE = dict(kind='plume', r0=0.105, wind=1.25, swell=6.0, push=3.0, lift=1.9, drive=1.8, fuel=1.7, heat=13.0, rate=2.3, cool=5.6, inner=0.10, wrap=2.4, soot=1.35, soot0=0.06, fade=0.9, eat=0.85, fray=-0.30, stir=2.8, confine=6.0, drag=0.20,
            warm=2.2, time=1.9, pace=1.0, first=0.0, loop_extra=16, dt=1 / 110.0, crisp=0.8, look=dict(LOOK, kappa=20.0))
SHOTS = {
    # the common blast: a ragged ball with tongues, dark and torn when it has burnt out
    'A': dict(BALL, seed=3),
    'B': dict(BALL, seed=11, jets=10, jet_v=(1.8, 5.2), r0=0.110, pops=9, lean=0.4),
    'C': dict(BALL, seed=23, jets=16, jet_v=(1.0, 3.2), r0=0.116, lean=0.9, soot=3.1, base=(-0.02, -0.17, 0.0)),        # (it drifts upward: started low, it stays clear of the box)
    # thrown up from a surface (up in the picture = away from the plating)
    'H': dict(BALL, seed=31, hemi=True, base=(0, -0.72, 0), throw=4.0, steep=0.8, jets=5, jet_v=(3.0, 7.0), r0=0.112, swell=2.5, pops=5, drag=0.9, stir=6.5, stir_t=0.35, feed=(0.42, 6.5, 9.0)),
    # a wound that burns and streams off with the ship's way on her (up in the picture = downstream); runs in a circle
    'F': dict(FIRE, seed=41),
    'G': dict(FIRE, seed=57, r0=0.088, wind=1.05, fuel=1.3, soot=2.4, rate=3.4, eat=0.60),
}

if __name__ == '__main__':
    P = SHOTS[A.name]; t0 = time.time()
    fr = simulate(P)
    print('peak memory %.1f GB' % (mx.get_peak_memory() / 2 ** 30), end=' ')
    print(A.name, 'frames', fr.shape, 'took %.0fs' % (time.time() - t0), 'max light %.2f cover %.2f glow %.2f' % (fr[..., :6].max(), fr[..., 6].max(), fr[..., 7].max()), 'last cover %.3f' % fr[-1, ..., 6].max())
    os.makedirs(A.out, exist_ok=True)
    np.save(os.path.join(A.out, A.name + '.npy'), fr.astype(np.float16))
    if A.preview:
        ids = [0, 2, 4, 7, 10, 14, 18, 23, 28, 34, 40, 46, 52, 57, 60, 63]
        ids = [int(i * (A.frames - 1) / 63) for i in ids]
        W = Image.new('RGB', (4 * 400, 4 * 400))
        for n, i in enumerate(ids):
            c, a = shade(resize(fr[i], 400)); bg = np.full(c.shape, 0.012) * np.array([0.8, 0.9, 1.3])
            W.paste(Image.fromarray(tone(c + bg * (1 - a[..., None]))), ((n % 4) * 400, (n // 4) * 400))
        W.save(A.preview, quality=90)
