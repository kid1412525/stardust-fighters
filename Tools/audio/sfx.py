"""Sound effects of Stardust Fighters.

Palette: WW2 naval gunnery translated to space. The capital main battery is a deep, saturated
thump with an energy crack and a rolling tail; fighters are crisp lasers; explosions are layered
(transient crack + sub body + blast noise + debris + rumble). Cockpit/UI sounds are clean, slightly
"military electronics". Every recipe takes (rng, v) - v is the variant index (0 = base file,
1 = "<name>_2", 2 = "<name>_3") - and returns a mono float array. `render()` trims, fades and
loudness-normalises one-shots; loops are built exactly periodic and are never trimmed.
"""
from __future__ import annotations

import math

import numpy as np

from dsp import (SR, LN1000, bp, brown, curve, decay_env, fade, hp, lp, make_ir, mix, mtof, ns, phase,
                 pink, reverb, rng_for, sat, saw, pulse, sine, smooth_noise, svf, trim, tvec, white, normalize,
                 peak, undb, limiter_gain, momentary_max, loudness, pnoise, loop_freq, periodic_lfo,
                 periodic_smooth, steady_loop, wrap_tail, place)
from instruments import (glass, grains, sweep_noise, thud, timpani, taiko, crash, bell, anvil, boom, horn,
                         trombone, trumpet, synth_pad, strings)

# ───────────────────────────── shared helpers ─────────────────────────────
_IR = {}


def ir(kind: str) -> np.ndarray:
    if kind not in _IR:
        r = np.random.default_rng(1777 + len(kind) * 31 + sum(map(ord, kind)))
        spec = {
            "cockpit": dict(t60=0.25, t60_hi=0.12, predelay=0.002, er=0.35, hi_cut=9000),
            "small": dict(t60=0.45, t60_hi=0.25, predelay=0.004, er=0.3),
            "room": dict(t60=0.9, t60_hi=0.45, predelay=0.008, er=0.25),
            "hall": dict(t60=2.2, t60_hi=1.0, predelay=0.018, er=0.2),
            "void": dict(t60=3.2, t60_hi=0.9, predelay=0.03, er=0.12, hi_cut=7000, lo_cut=40.0),
        }[kind]
        _IR[kind] = make_ir(r, stereo=False, **spec)
    return _IR[kind]


def verb(x, kind="room", wet=0.15):
    return reverb(x, ir(kind), wet)


def mono(x):
    return x.mean(axis=0) if x.ndim == 2 else x


def tick(rng, f=3200.0, amp=1.0, t60=0.02):
    n = ns(max(t60 * 1.2, 0.006))
    t = tvec(n)
    x = np.sin(2 * np.pi * f * t) * decay_env(n, t60, 0.0003)
    k = ns(0.002)
    x[:k] += hp(white(k, rng), 2500) * np.exp(-np.arange(k) / (k * 0.3)) * 0.7
    return x * amp


def chirp(f0, f1, dur, t60=None, tau=None, harm=0.0, attack=0.0015):
    n = ns(dur)
    t = tvec(n)
    if tau is None:
        fr = f0 * (f1 / f0) ** np.minimum(t / dur, 1.0)
    else:
        fr = f1 + (f0 - f1) * np.exp(-t / tau)
    ph = phase(fr, n)
    x = np.sin(ph) + harm * np.sin(2 * ph)
    return x * decay_env(n, t60 or dur, attack)


def env(n, pts, mode="lin"):
    return curve(pts, n, mode)


def crack(rng, dur=0.006, hp_hz=2500.0, amp=1.0):
    """Very short broadband transient (the 'snap' at the front of a blast or impact)."""
    k = max(8, ns(dur))
    return hp(white(k, rng), hp_hz) * np.exp(-np.arange(k) / (k * 0.25)) * amp


def blast(rng, dur, f_pts, amp_pts, color="pink", q=0.7):
    """Low-passed noise burst with a falling cutoff (the body of an explosion)."""
    return sweep_noise(dur, f_pts, q, amp_pts, rng, color, mode="lp")


def rumble(rng, dur, fc=140.0, pts=None, wobble=0.35, rate=3.0):
    n = ns(dur)
    x = lp(brown(n, rng), fc, 2)
    x = x / (np.max(np.abs(x)) + 1e-9)
    if wobble:
        x *= 1 + wobble * smooth_noise(n, rate, rng)
    if pts is not None:
        x *= env(n, pts)
    return x


def modal(rng, f, dur, ratios=(1.0, 2.71, 4.37, 6.1, 8.3), amps=(1.0, 0.6, 0.4, 0.3, 0.2), t60s=(1.0, 0.7, 0.5, 0.33, 0.2)):
    """Struck metal: inharmonic decaying modes (t60s are multiplied by dur)."""
    n = ns(dur * 1.05)
    t = tvec(n)
    x = np.zeros(n)
    for r, a, d in zip(ratios, amps, t60s):
        fr = f * r * rng.uniform(0.99, 1.01)
        if fr < 17000:
            x += a * np.sin(2 * np.pi * fr * t + rng.uniform(0, 6.28)) * np.exp(-LN1000 * t / (dur * d))
    return fade(x, 0.0004, 0.01)


def debris(rng, dur, count, f_lo=900.0, f_hi=4500.0, t60=(0.03, 0.15), skew=1.6):
    """Shrapnel: many small metallic pings, denser at the start."""
    n = ns(dur + t60[1] * 1.2)
    out = np.zeros(n)
    for _ in range(count):
        tt = dur * rng.uniform() ** skew
        f = math.exp(rng.uniform(math.log(f_lo), math.log(f_hi)))
        d = rng.uniform(*t60)
        p = modal(rng, f, d, ratios=(1.0, 2.4, 3.9), amps=(1.0, 0.4, 0.2), t60s=(1.0, 0.5, 0.3))
        place(out, p * rng.uniform(0.2, 1.0) * (1 - 0.7 * tt / (dur + 1e-9)), ns(tt))
    return out


def creak(rng, dur, f0=40.0, f1=22.0, res=(140.0, 330.0, 610.0, 980.0), q=8.0, jitter=0.25):
    """Metal groan: an irregular low impulse train ringing through resonances (a ship's hull bending)."""
    n = ns(dur)
    t = tvec(n)
    f = (f0 * (f1 / f0) ** (t / dur)) * (1 + jitter * smooth_noise(n, 3.0, rng))
    ph = np.cumsum(np.maximum(f, 5.0)) / SR
    wraps = np.nonzero(np.diff(np.floor(ph)) > 0)[0]
    imp = np.zeros(n)
    imp[wraps] = rng.uniform(0.3, 1.0, wraps.size)
    x = np.zeros(n)
    for i, fr in enumerate(res):
        drift = 1 + 0.08 * smooth_noise(n, 0.8, rng)
        x += svf(imp, fr * drift, q, "bp") * (0.9 ** i)
    return x * env(n, [(0, 0), (dur * 0.15, 1), (dur * 0.7, 0.8), (dur, 0)])


def pop_burst(rng, size=1.0):
    """A small secondary explosion (used in chains)."""
    th = thud(110 / size ** 0.3, 40, 0.35 * size, rng, click=0.5, tau=0.03)
    bl = blast(rng, 0.45 * size, [(0, 5000), (0.45 * size, 300)], [(0, 0), (0.003, 1), (0.1 * size, 0.4), (0.45 * size, 0)])
    return mix(th * 0.8, bl * 0.8, crack(rng, 0.004, 3000, 0.4))


# ───────────────────────────── weapons ─────────────────────────────
def laser_blue(rng, v=0):
    p = [1.0, 0.94, 1.065][v]
    tau = [0.028, 0.032, 0.025][v]
    dur = 0.24
    n = ns(dur)
    t = tvec(n)
    f = (700 + 1950 * np.exp(-t / tau)) * p
    ph = phase(f, n)
    core = np.sin(ph + 0.9 * np.exp(-t / 0.035) * np.sin(2 * ph)) * decay_env(n, 0.17, 0.0008)
    sweet = np.sin(1.5 * ph + 0.4) * decay_env(n, 0.085, 0.0008) * 0.32
    air = sweep_noise(0.06, [(0, 7000 * p), (0.06, 3000)], 1.5, [(0, 0), (0.002, 1), (0.06, 0)], rng) * 0.18
    body = thud(240 * p, 120, 0.05, rng, click=0.0) * 0.22
    x = mix((core, 0, 0.8), sweet, air, body, crack(rng, 0.0015, 3500, 0.3))
    return verb(lp(x, 10000), "small", 0.05)


def laser_red(rng, v=0):
    p = [1.0, 0.93, 1.06][v]
    dur = 0.28
    n = ns(dur)
    t = tvec(n)
    f = (320 + 1150 * np.exp(-t / 0.036)) * p
    x = pulse(f, n, 0.3, rng.uniform()) * 0.6 + saw(f * 1.012, n, rng.uniform()) * 0.45
    x = x * (0.7 + 0.3 * np.sin(phase(f * 0.71, n)))          # ring-mod roughness
    x = svf(x, 420 + 3600 * np.exp(-t / 0.045), 1.6, "lp")
    x = sat(x * 1.4, 2.2) * decay_env(n, 0.2, 0.001)
    nz = bp(white(ns(0.05), rng), 1000, 4500) * decay_env(ns(0.05), 0.025, 0.0005) * 0.4
    body = thud(170 * p, 80, 0.08, rng, click=0.0) * 0.35
    return verb(mix((x, 0, 0.7), nz, body), "small", 0.06)


def flak(rng, v=0):
    """40 mm: a hard crack in front, a short bark, and the report running off."""
    p = [1.0, 0.9, 1.12][v]
    th = thud(200 * p, 80, 0.16, rng, click=0.3, tau=0.014) * 0.7
    n = ns(0.05)
    cr = hp(white(n, rng), 1700) * decay_env(n, 0.016, 0.0002) * 1.5
    m = ns(0.16)
    body = svf(pink(m, rng), 520 * p, 1.6, "bp") * decay_env(m, 0.09, 0.0008) * 1.0
    tail = blast(rng, 0.42, [(0, 3200), (0.1, 1200), (0.42, 300)], [(0, 0), (0.004, 1), (0.08, 0.35), (0.42, 0)]) * 0.34
    slap = blast(rng, 0.2, [(0, 2200), (0.2, 500)], [(0, 0), (0.004, 1), (0.2, 0)]) * 0.16
    return sat(mix(th, cr, body, tail, (slap, [0.085, 0.1, 0.075][v]), crack(rng, 0.003, 3500, 1.1)), 1.35)


def main_charge(rng, v=0):
    dur = 0.62
    n = ns(dur)
    t = tvec(n)
    u = t / dur
    f = 250 * (1900 / 250) ** (u ** 1.25)
    f = f * (1 + 0.012 * u * np.sin(2 * np.pi * np.cumsum(7 + 32 * u) / SR))
    whine = np.sin(phase(f, n)) + 0.35 * u * np.sin(phase(2.01 * f, n))
    hum = svf(saw(55.0, n) + 0.6 * saw(55.4, n), 380 + 900 * u, 0.9, "lp") + 0.5 * np.sin(2 * np.pi * 110 * t)
    cr = grains(dur, 500, rng, 2500, 9000, (0.0008, 0.003), [0.0, 0.15, 0.4, 0.8, 1.0])[:n]
    amp = env(n, [(0, 0), (0.05, 0.25), (0.55, 1.0), (dur, 0.0)]) ** 1.2
    return (whine * 0.45 * amp + hum * 0.32 * env(n, [(0, 0), (0.08, 0.4), (0.56, 1), (dur, 0)]) + cr * 0.5 * amp)


def main_fire(rng, v=0):
    """The signature, in three layers: the crack of the discharge, the blow of the gun, and the report rolling away for seconds."""
    p = [1.0, 0.9, 1.08][v]
    # 1  crack
    k = ns(0.12)
    cr2 = bp(white(k, rng), 1500, 7500) * decay_env(k, 0.055, 0.0004)
    zn = ns(0.4)
    zt = tvec(zn)
    zf = (110 + 2800 * np.exp(-zt / 0.045)) * p
    zap = (saw(zf, zn, rng.uniform()) * 0.5 + np.sin(phase(zf * 0.5, zn)) * 0.6)
    zap = svf(zap, 300 + 6500 * np.exp(-zt / 0.07), 1.1, "lp") * decay_env(zn, 0.32, 0.001)
    el = grains(0.5, 1500, rng, 3000, 10000, (0.0006, 0.003), [1.0, 0.6, 0.3, 0.1, 0.0])
    # 2  blow
    sub = thud(94 * p, 27 * p, 1.9, rng, click=0.0, tau=0.095)
    body = thud(190 * p, 80 * p, 0.45, rng, click=0.0, tau=0.035)
    bl = blast(rng, 1.3, [(0, 7500), (0.05, 2500), (0.4, 700), (1.3, 180)],
               [(0, 0), (0.002, 1), (0.09, 0.6), (0.4, 0.26), (1.3, 0)])
    wn = ns(1.3)
    wt = tvec(wn)
    vw = saw(62 * p, wn, rng.uniform()) + 0.8 * np.sin(phase(31 * p, wn))
    vw = svf(vw, 160 + 1300 * np.exp(-wt / 0.15), 1.2, "lp") * decay_env(wn, 1.1, 0.004)
    # 3  report
    rb = rumble(rng, 4.2, 190, [(0, 0), (0.05, 1), (0.6, 0.72), (1.8, 0.42), (4.2, 0)], wobble=0.6, rate=4.0)
    far = [[0.34, 0.95, 1.75], [0.41, 1.08, 1.95], [0.30, 0.86, 1.6]][v]
    rolls = [(blast(rng, d, [(0, f), (d, 130)], [(0, 0), (0.05, 1), (d * 0.35, 0.45), (d, 0)]), tt, a)
             for tt, d, f, a in zip(far, (0.9, 1.3, 1.7), (1700, 1000, 650), (0.42, 0.36, 0.28))]
    x = mix((sub, 0, 0.85), (body, 0, 0.6), (bl, 0, 1.0), crack(rng, 0.005, 2000, 1.0), (cr2, 0, 0.75), (zap, 0.003, 0.5),
            (el, 0.004, 0.34), (vw, 0.0, 0.45), (rb, 0.0, 0.75), *rolls)
    x = sat(x * 1.05, 1.5)
    return verb(x, "void", 0.16)


def salvo_fire(rng, v=0):
    """The whole main battery on one order: three hammer blows running together, then the sky giving it back."""
    parts = []
    for i, tt in enumerate((0.0, 0.075, 0.17)):
        q = (1.0, 0.88, 0.78)[i]
        parts += [(thud(88 * q, 23, 2.4, rng, click=0.0, tau=0.12), tt, 0.8), (thud(170 * q, 60, 0.6, rng, click=0.0, tau=0.05), tt, 0.55),
                  (blast(rng, 1.7, [(0, 8000), (0.06, 2600), (0.5, 650), (1.7, 140)], [(0, 0), (0.002, 1), (0.12, 0.6), (0.6, 0.28), (1.7, 0)]), tt, 0.75),
                  (crack(rng, 0.008, 1700, 1.0), tt, 0.9), (grains(0.7, 1500, rng, 2500, 9000, (0.0008, 0.004), [1.0, 0.6, 0.3, 0.1, 0.0]), tt, 0.25)]
    parts.append((rumble(rng, 5.6, 170, [(0, 0), (0.08, 1), (1.0, 0.8), (2.8, 0.45), (5.6, 0)], wobble=0.6, rate=3.0), 0, 0.9))
    for tt, d, f, a in ((0.55, 1.2, 1700, 0.45), (1.3, 1.6, 950, 0.42), (2.4, 2.0, 600, 0.32)):
        parts.append((blast(rng, d, [(0, f), (d, 110)], [(0, 0), (0.07, 1), (d * 0.35, 0.45), (d, 0)]), tt, a))
    parts.append((creak(rng, 1.6, 30, 18, (95.0, 210.0, 420.0), q=7.0), 0.5, 0.22))          # the hull takes it
    return verb(sat(mix(*parts), 1.45), "void", 0.2)


def missile_launch(rng, v=0):
    p = [1.0, 0.92][v]
    dur = 1.0
    n = ns(dur)
    ig = mix(thud(140 * p, 70, 0.12, rng, click=0.4) * 0.6, crack(rng, 0.004, 2000, 0.4),
             bp(white(ns(0.04), rng), 800, 5000) * decay_env(ns(0.04), 0.03) * 0.4)
    hiss = sweep_noise(dur, [(0, 900 * p), (0.12, 3600 * p), (dur, 1500 * p)], 0.8,
                       [(0, 0), (0.02, 1), (0.25, 0.65), (dur, 0)], rng, "pink")
    jit = 1 + 0.45 * lp(white(n, rng), 45) * 6
    roar = lp(white(n, rng), 700) * env(n, [(0, 0), (0.03, 1), (0.4, 0.5), (dur, 0)]) * jit
    cr = grains(0.8, 700, rng, 1500, 6500, (0.0008, 0.003), [1, 0.8, 0.5, 0.2, 0])
    return verb(sat(mix(ig, (hiss, 0.01, 0.7), (roar, 0.0, 0.45), (cr, 0.02, 0.35)), 1.4), "small", 0.08)


def torpedo_launch(rng, v=0):
    """Clamp opens – a breath – the motor lights and draws away: three events, one after the other."""
    dur = 1.7
    n = ns(dur)
    t = tvec(n)
    clunk = mix(anvil(0.5, rng, 205.0, 0.35) * 0.5, thud(115, 45, 0.22, rng, click=0.5) * 0.8)
    f = 70 * (150 / 70) ** np.minimum(t / 1.2, 1.0)
    hum = svf(saw(f, n) + 0.7 * saw(f * 1.5, n), 350 + 400 * t / dur, 1.0, "lp") * env(n, [(0, 0), (0.05, 1.0), (0.5, 0.6), (dur, 0)])
    light = mix(thud(84, 32, 0.6, rng, click=0.3, tau=0.05), (blast(rng, 0.5, [(0, 5000), (0.5, 500)], [(0, 0), (0.004, 1), (0.12, 0.4), (0.5, 0)]), 0, 0.8))
    rr = lp(brown(n, rng), 380) * env(n, [(0, 0), (0.03, 1), (0.5, 0.45), (dur, 0)])
    wh = sweep_noise(dur, [(0, 2600), (0.4, 1500), (dur, 350)], 0.9, [(0, 0), (0.03, 1), (0.5, 0.4), (dur, 0)], rng, "pink")
    x = mix((clunk, 0.0, 0.8), (light, 0.24, 1.0), (hum, 0.24, 0.16), (rr / (peak(rr) + 1e-9), 0.24, 0.4), (wh, 0.25, 0.35))
    return verb(sat(x, 1.2), "room", 0.1)


# ───────────────────────────── impacts ─────────────────────────────
def hit_hull(rng, v=0):
    f = [430.0, 520.0, 365.0][v]
    m = modal(rng, f, 0.28)
    k = ns(0.06)
    nz = bp(white(k, rng), 1000, 6500) * decay_env(k, 0.025, 0.0003)
    th = thud(165, 75, 0.12, rng, click=0.3) * 0.6
    gr = grains(0.16, 1100, rng, 1000, 5000, (0.001, 0.005), [1, 0.6, 0.3, 0.0])
    return verb(sat(mix((m, 0, 0.55), nz * 0.8, th, (gr, 0.005, 0.45), crack(rng, 0.003, 2500, 0.6)), 1.4), "small", 0.07)


def hit_shield(rng, v=0):
    p = [1.0, 1.12, 0.9][v]
    whum = chirp(240 * p, 130, 0.16, t60=0.14, tau=0.04) * 0.45
    p1 = glass(2900 * p, 0.35, 1.0, rng, t60=0.33) * 0.55
    p2 = glass(4370 * p, 0.25, 1.0, rng, t60=0.2) * 0.3
    fz = grains(0.34, 2600, rng, 3500, 9000, (0.0005, 0.002), [1, 0.65, 0.3, 0.1, 0]) * 0.42
    zp = chirp(3300 * p, 1500 * p, 0.08, t60=0.07, tau=0.02) * 0.22
    return verb(hp(mix(whum, p1, (p2, 0.003), fz, zp), 150), "room", 0.09)


def hit_heavy(rng, v=0):
    p = [1.0, 0.9][v]
    bm = thud(86 * p, 28, 1.25, rng, click=0.8, tau=0.06)
    k = ns(0.1)
    cr2 = bp(white(k, rng), 1000, 8000) * decay_env(k, 0.05, 0.0004)
    crunch = modal(rng, 180 * p, 0.65, t60s=(1.0, 0.6, 0.45, 0.3, 0.2))
    bl = blast(rng, 0.9, [(0, 5000), (0.9, 150)], [(0, 0), (0.003, 1), (0.15, 0.45), (0.9, 0)])
    db = debris(rng, 0.85, 26, 900, 4200)
    gr = grains(0.7, 600, rng, 800, 5000, (0.002, 0.008), [1, 0.7, 0.4, 0.15, 0])
    rb = rumble(rng, 1.6, 140, [(0, 0), (0.05, 1), (0.5, 0.5), (1.6, 0)])
    x = mix(bm, (cr2, 0, 0.6), crack(rng, 0.005, 2000, 0.9), (crunch, 0.0, 0.5), (bl, 0, 0.7), (db, 0.03, 0.3),
            (gr, 0.02, 0.35), (rb, 0, 0.5))
    return verb(sat(x * 1.2, 1.7), "hall", 0.12)


# ───────────────────────────── explosions ─────────────────────────────
def explode_small(rng, v=0):
    p = [1.0, 1.1, 0.92][v]
    th = thud(140 * p, 62, 0.45, rng, click=0.6, tau=0.03)
    bl = blast(rng, 0.75, [(0, 7500), (0.06, 3000), (0.75, 280)], [(0, 0), (0.002, 1), (0.1, 0.45), (0.75, 0)])
    cr = grains(0.6, 320, rng, 800, 6000, (0.0015, 0.006), [1, 0.8, 0.45, 0.15, 0])
    pops = mix(*[(pop_burst(rng, 0.35) * rng.uniform(0.2, 0.45), rng.uniform(0.06, 0.35)) for _ in range(2)])
    db = debris(rng, 0.5, 10, 1500, 6000, (0.02, 0.08))
    x = mix(crack(rng, 0.004, 2500, 0.9), (th, 0, 0.8), (bl, 0, 1.0), (cr, 0.01, 0.55), pops, (db, 0.02, 0.3))
    return verb(sat(x, 1.6), "room", 0.1)


def explode_medium(rng, v=0):
    p = [1.0, 0.9][v]
    th = thud(96 * p, 35, 1.0, rng, click=0.8, tau=0.05)
    bl = blast(rng, 1.25, [(0, 6500), (0.08, 2500), (1.25, 200)], [(0, 0), (0.003, 1), (0.15, 0.45), (1.25, 0)])
    sec = mix(*[(pop_burst(rng, 0.6) * a, tt) for tt, a in ((0.12, 0.55), (0.31, 0.4), (0.52, 0.3))])
    db = debris(rng, 0.9, 20, 1000, 5000)
    cr = grains(1.0, 300, rng, 700, 5000, (0.002, 0.008), [1, 0.8, 0.5, 0.25, 0])
    rb = rumble(rng, 1.7, 150, [(0, 0), (0.05, 1), (0.6, 0.5), (1.7, 0)])
    x = mix(crack(rng, 0.005, 2500, 0.9), (th, 0, 0.9), (bl, 0, 1.0), sec, (db, 0.03, 0.28), (cr, 0.02, 0.4), (rb, 0, 0.45))
    return verb(sat(x * 1.1, 1.7), "hall", 0.12)


def explode_large(rng, v=0):
    p = [1.0, 0.92][v]
    bm = boom(1.0, rng, 76 * p, 27, 2.0, noise=0.6)
    b1 = blast(rng, 1.6, [(0, 7000), (0.1, 2200), (1.6, 160)], [(0, 0), (0.003, 1), (0.2, 0.5), (1.6, 0)])
    b2 = blast(rng, 1.3, [(0, 4000), (1.3, 140)], [(0, 0), (0.01, 1), (0.25, 0.4), (1.3, 0)])
    sec = mix((pop_burst(rng, 1.0) * 0.55, 0.0), (pop_burst(rng, 0.7) * 0.35, 0.32))
    rb = rumble(rng, 2.5, 130, [(0, 0), (0.06, 1), (0.9, 0.6), (2.5, 0)], wobble=0.5)
    db = debris(rng, 1.3, 34, 800, 4500)
    cr = grains(1.6, 260, rng, 600, 4500, (0.002, 0.01), [1, 0.8, 0.55, 0.3, 0.1, 0])
    x = mix(crack(rng, 0.006, 2000, 1.0), (bm, 0, 0.9), (b1, 0, 1.0), (b2, 0.07, 0.7), (sec, 0.42), (rb, 0, 0.55),
            (db, 0.04, 0.3), (cr, 0.03, 0.4))
    return verb(sat(x * 1.3, 2.1), "hall", 0.16)


def explode_huge(rng, v=0):
    """Capital ship death: flash, sub-bass body, chained secondaries, rolling rumble, groaning metal."""
    bm = boom(1.0, rng, 60, 22, 3.6, noise=0.7)
    bl = blast(rng, 2.6, [(0, 8000), (0.12, 2500), (0.8, 600), (2.6, 120)], [(0, 0), (0.003, 1), (0.3, 0.55), (1.2, 0.25), (2.6, 0)])
    n = ns(2.4)
    t = tvec(n)
    ring = sum(np.sin(phase(f * (1 - 0.25 * t / 2.4), n)) * a for f, a in ((70, 1.0), (105, 0.6), (141, 0.35)))
    ring = ring * env(n, [(0, 0), (0.1, 1), (2.4, 0)]) ** 1.5
    chain = [pop_burst(rng, s) * a for s, a in ((1.0, 0.6), (0.8, 0.5), (1.2, 0.5), (0.7, 0.35), (0.9, 0.3))]
    times = (0.35, 0.8, 1.3, 1.9, 2.6)
    rb = rumble(rng, 4.3, 120, [(0, 0), (0.08, 1), (1.5, 0.75), (3.2, 0.4), (4.3, 0)], wobble=0.55, rate=2.5)
    gr = creak(rng, 2.4, 34, 20, (120.0, 280.0, 520.0, 900.0), q=9.0)
    db = debris(rng, 2.2, 50, 700, 4000, (0.04, 0.2))
    cr = grains(3.4, 220, rng, 600, 4000, (0.002, 0.01), [1, 0.9, 0.7, 0.5, 0.3, 0.1, 0])
    x = mix(crack(rng, 0.008, 1800, 1.0), (bm, 0, 1.0), (bl, 0, 0.9), (ring, 0.02, 0.22),
            *[(c, tt) for c, tt in zip(chain, times)], (rb, 0, 0.85), (gr, 1.0, 0.25), (db, 0.05, 0.3), (cr, 0.05, 0.4))
    return verb(sat(x * 1.1, 1.45), "void", 0.18)


def breakup(rng, v=0):
    """A hull giving way: strain, the first frames go, then the long tear, and pieces drifting off. Nothing comes twice."""
    dur = 5.4
    rb = rumble(rng, dur, 130, [(0, 0), (0.15, 0.8), (1.6, 1.0), (2.4, 0.7), (dur, 0)], wobble=0.7, rate=1.7)
    parts = [(rb, 0, 0.75), (thud(70, 30, 0.8, rng, click=0.5, tau=0.05), 0.0, 0.5)]
    parts.append((creak(rng, 1.5, 30, 52, (150.0, 340.0, 640.0), q=9.0), 0.05, 0.5))                     # strain, rising
    parts.append((creak(rng, 2.9, 54, 15, (105.0, 260.0, 470.0, 820.0), q=7.0), 1.65, 0.55))              # … and letting go
    for tt, a, f in ((0.95, 0.5, 90), (1.13, 0.35, 120), (1.62, 1.0, 58)):                                # frames snapping, then the keel
        parts.append((mix((thud(f, 26, 1.0, rng, click=0.6, tau=0.06), 0, 0.8), crack(rng, 0.007, 1600, 0.9), (modal(rng, f * 2.7, 0.7), 0, 0.3)), tt, a * 0.8))
    d = 1.9
    k = ns(d)
    jag = grains(d, 1700, rng, 500, 3600, (0.002, 0.014), [0.1, 0.9, 1.0, 0.5, 0.75, 0.3, 0.1, 0])[:k]
    parts.append((sat(jag * 2.2, 1.6) + bp(white(k, rng), 700, 2300) * env(k, [(0, 0), (0.25, 0.5), (d, 0)]) * 0.3, 1.7, 0.4))
    for tt, z, a in ((2.05, 1.1, 0.5), (2.62, 0.6, 0.3), (3.5, 0.8, 0.26), (3.71, 0.45, 0.16)):
        parts.append((pop_burst(rng, z), tt, a))
    parts.append((debris(rng, 2.4, 34, 500, 3200, (0.05, 0.3), 1.2), 2.4, 0.3))
    x = mix(*parts)
    x = x * env(x.size, [(0, 0), (0.004, 1), (4.4, 1), (5.6, 0), (max(5.7, x.size / SR + 0.01), 0)])
    return verb(sat(x, 1.3), "hall", 0.18)


# ───────────────────────────── movement / world ─────────────────────────────
def flyby(rng, v=0):
    D = 1.7
    tc = [0.72, 0.68, 0.78][v]
    f0 = [150.0, 132.0, 172.0][v]
    n = ns(D)
    t = tvec(n)
    vs, d0, c = 85.0, 9.0, 340.0
    x_ = vs * (t - tc)
    r = np.sqrt(x_ ** 2 + d0 ** 2)
    vr = x_ * vs / r
    fac = c / (c + vr)
    amp = (d0 / r) ** 1.1
    amp = lp(amp, 30, 1)
    eng = saw(f0 * fac, n, rng.uniform()) + 0.6 * saw(f0 * 1.5 * fac * 1.003, n, rng.uniform())
    eng = svf(eng, 900 + 2400 * (d0 / r), 0.8, "lp")
    whine = np.sin(phase(1750 * fac, n)) * 0.12
    wh = svf(pink(n, rng), np.minimum(700 * fac * (1 + 3 * d0 / r), 9000), 0.9, "bp")
    air = svf(white(n, rng), 1200 + 9000 * (d0 / r), 0.7, "lp") * 0.4
    x = (eng * 0.35 + whine + wh * 0.9 + air) * amp
    return lp(x, 12000) * env(n, [(0, 0), (0.06, 1), (D - 0.1, 1), (D, 0)])


def warp_in(rng, v=0):
    sw = 0.9
    n = ns(sw)
    t = tvec(n)
    u = t / sw
    seed = mix(crash(0.8, rng, 1.2) * 0.5, thud(90, 40, 0.6, rng, click=0.3) * 0.6,
               sum(np.sin(2 * np.pi * f * tvec(ns(1.0))) * 0.15 for f in (220, 330, 495, 660)) * decay_env(ns(1.0), 1.0))
    rev = verb(seed, "hall", 0.9)[::-1]
    rev = rev[-n:] if rev.size >= n else np.concatenate([np.zeros(n - rev.size), rev])
    rev = rev / (peak(rev) + 1e-9) * u ** 1.5
    shimmer = sum(np.sin(phase(f * 10 ** (u * 1.0), n)) * a for f, a in ((180, 1.0), (271, 0.6), (362, 0.4))) * u ** 2.2
    suck = svf(pink(n, rng), 300 * (8000 / 300) ** u, 0.8, "lp") * u ** 2
    impact = mix(thud(82, 27, 1.4, rng, click=0.9, tau=0.07), crack(rng, 0.006, 2000, 0.9),
                 blast(rng, 0.9, [(0, 6000), (0.9, 180)], [(0, 0), (0.003, 1), (0.15, 0.4), (0.9, 0)]) * 0.7,
                 sweep_noise(0.6, [(0, 3000), (0.6, 200)], 1.2, [(0, 0), (0.01, 1), (0.6, 0)], rng, "pink") * 0.5)
    m = ns(1.6)
    tm = tvec(m)
    ring = sum(np.sin(phase(f * (1 - 0.06 * tm / 1.6), m)) * a for f, a in ((110, 1.0), (110.7, 0.8), (220.4, 0.35), (331, 0.2)))
    ring = ring * decay_env(m, 1.5, 0.01) * 0.25
    x = mix((rev, 0, 0.5), (shimmer, 0, 0.12), (suck, 0, 0.35), (impact, sw), (ring, sw + 0.01))
    return verb(sat(x, 1.4), "void", 0.14)


def hangar_launch(rng, v=0):
    dur = 1.3
    n = ns(dur)
    t = tvec(n)
    clunk = mix(anvil(0.8, rng, 300.0, 0.3) * 0.4, thud(125, 60, 0.15, rng, click=0.4) * 0.6)
    f = 220 * (1400 / 220) ** np.minimum(t / 0.6, 1.0)
    whine = (np.sin(phase(f, n)) + 0.25 * svf(saw(f, n), f * 3, 0.7, "lp")) * env(n, [(0, 0), (0.1, 0.5), (0.55, 1), (dur, 0)])
    wh = sweep_noise(1.2, [(0, 400), (0.6, 3500), (1.2, 1100)], 0.9, [(0, 0), (0.5, 1), (1.2, 0)], rng, "pink")
    roar = svf(pink(n, rng), 2500 * np.exp(-t / 0.5) + 300, 0.7, "lp") * env(n, [(0, 0), (0.4, 1), (dur, 0)])
    return verb(mix(clunk, (whine, 0.05, 0.2), (wh, 0.05, 0.7), (roar, 0.05, 0.4)), "room", 0.08)


# ───────────────────────────── cockpit / logic ─────────────────────────────
def player_hit(rng, v=0):
    th = thud(110, 45, 0.38, rng, click=0.6, tau=0.03)
    rat = mix(modal(rng, 650, 0.25) * 0.4, grains(0.25, 900, rng, 900, 4000, (0.002, 0.007), [1, 0.7, 0.3, 0]) * 0.5)
    sp = grains(0.3, 1200, rng, 2500, 9000, (0.0005, 0.002), [1, 0.4, 0.8, 0.2, 0]) * 0.45
    zp = chirp(2600, 900, 0.09, t60=0.08, tau=0.02) * 0.15
    return verb(sat(lp(mix((th, 0, 1.0), (rat, 0.005), (sp, 0.01), zp), 9000), 1.6), "cockpit", 0.15)


def player_shield_hit(rng, v=0):
    wm = thud(185, 90, 0.25, rng, click=0.1) * 0.32
    n = ns(0.45)
    t = tvec(n)
    buzz = hp(white(n, rng), 2500) * (0.5 + 0.5 * np.sin(2 * np.pi * 60 * t)) * decay_env(n, 0.38, 0.002) * 0.45
    fz = grains(0.35, 1800, rng, 3000, 10000, (0.0005, 0.002), [1, 0.6, 0.3, 0]) * 0.55
    pg = mix(glass(1850, 0.4, 1.0, rng, t60=0.45) * 0.5, glass(2780, 0.3, 1.0, rng, t60=0.3) * 0.28)
    sw = chirp(1200, 500, 0.2, t60=0.18) * 0.18
    return verb(lp(mix(wm, buzz, fz, pg, sw), 11000), "cockpit", 0.15)


def shield_down(rng, v=0):
    dur = 1.15
    n = ns(dur)
    t = tvec(n)
    f = 880 * (90 / 880) ** np.minimum(t / 0.9, 1.0)
    pd = svf(saw(f, n) * 0.5 + np.sin(phase(f, n)), f * 4, 0.8, "lp") * env(n, [(0, 0), (0.02, 1), (0.9, 0.55), (dur, 0)])
    cr = grains(0.6, 1500, rng, 2000, 8000, (0.0006, 0.003), [1, 0.8, 0.5, 0.2, 0]) * 0.4
    sh = mix(*[(glass(rng.uniform(2500, 7000), 0.2, 1.0, rng, t60=rng.uniform(0.08, 0.25)) * 0.22, rng.uniform(0, 0.3) ** 1.4)
               for _ in range(12)])
    th = thud(120, 50, 0.4, rng, click=0.4) * 0.5
    hum = chirp(110, 55, 1.0, t60=1.0, attack=0.01) * 0.3
    return verb(mix((pd, 0, 0.4), cr, sh, th, hum), "cockpit", 0.18)


def alarm(rng, v=0):
    """Two-tone klaxon (F5 / C5, a soft fourth), rounded square timbre, 4 x 0.3 s."""
    parts = []
    for i, f in enumerate((698.46, 523.25, 698.46, 523.25)):
        n = ns(0.33)
        t = tvec(n)
        x = pulse(f, n, 0.4, rng.uniform()) * 0.35 + saw(f, n, rng.uniform()) * 0.15 + np.sin(phase(f, n)) * 0.6
        x = svf(x, 2200, 0.7, "lp") * (1 + 0.04 * np.sin(2 * np.pi * 6 * t))
        x *= env(n, [(0, 0), (0.015, 1), (0.27, 0.85), (0.33, 0)])
        parts.append((x, i * 0.3))
    return verb(mix(*parts), "cockpit", 0.2)


def lock_tick(rng, v=0):
    n = ns(0.045)
    t = tvec(n)
    x = (np.sin(2 * np.pi * 2093 * t) + 0.25 * np.sin(2 * np.pi * 4186 * t)) * decay_env(n, 0.03, 0.001)
    return x


def lock_on(rng, v=0):
    parts = [(lock_tick(rng) * 0.8, i * 0.055) for i in range(3)]
    n = ns(0.42)
    t = tvec(n)
    tone = (np.sin(2 * np.pi * 2093 * t) + 0.6 * np.sin(2 * np.pi * 3136 * t)) * (1 - 0.25 * (0.5 + 0.5 * np.sin(2 * np.pi * 22 * t)))
    tone *= env(n, [(0, 0), (0.006, 1), (0.34, 0.9), (0.42, 0)])
    parts.append((tone * 0.6, 0.17))
    return mix(*parts)


def missile_warning(rng, v=0):
    parts = []
    for i in range(2):
        n = ns(0.078)
        x = pulse(1320, n, 0.5, 0.0) * 0.5 + np.sin(phase(1320, n)) * 0.5
        x = svf(x, 4000, 0.7, "lp") * env(n, [(0, 0), (0.003, 1), (0.07, 1), (0.078, 0)])
        parts.append((x, i * 0.125))
    return mix(*parts)


def boost(rng, v=0):
    dur = 1.0
    n = ns(dur)
    t = tvec(n)
    kick = thud(92, 40, 0.3, rng, click=0.5) * 0.7
    fc = np.where(t < 0.25, 250 * (3200 / 250) ** (t / 0.25), 3200 * (1200 / 3200) ** ((t - 0.25) / 0.75))
    roar = svf(pink(n, rng), fc, 0.7, "lp") * env(n, [(0, 0), (0.04, 1), (0.3, 0.8), (dur, 0)])
    rb = lp(brown(n, rng), 200) * env(n, [(0, 0), (0.05, 1), (dur, 0)])
    cr = grains(0.6, 600, rng, 1500, 6000, (0.0008, 0.003), [0.5, 1, 0.6, 0.2, 0])
    x = mix(kick, crack(rng, 0.004, 2000, 0.4), (roar, 0, 0.8), (rb / (peak(rb) + 1e-9), 0, 0.45), (cr, 0.02, 0.3))
    return sat(x, 1.4)


def dodge(rng, v=0):
    dur = 0.5
    n = ns(dur)
    t = tvec(n)
    wh = sweep_noise(dur, [(0, 500), (0.2, 2800), (dur, 900)], 1.3, [(0, 0), (0.12, 1), (dur, 0)], rng, "pink")
    wh *= 1 + 0.5 * np.sin(2 * np.pi * 14 * t)
    puff = lambda: bp(white(ns(0.08), rng), 600, 3000) * decay_env(ns(0.08), 0.06, 0.002)
    return mix((wh, 0, 0.9), (puff(), 0.0, 0.35), (puff(), 0.18, 0.3))


# The start from the launch hall. The game counts for 1.5 s (SmallCraft.HallHold; the three signal lamps come on at 0.10, 0.55 and 1.00 s), then the
# catapult throws the fighter 74 m down the hall in CAT_RUN seconds, evenly accelerated, and it is out in the open.
CAT_RUN = 1.17


def _signal(f, dur):
    n = ns(dur)
    t = tvec(n)
    x = np.sin(2 * np.pi * f * t) + 0.35 * np.sin(2 * np.pi * 2 * f * t) + 0.12 * np.sin(2 * np.pi * 3 * f * t)
    return x * env(n, [(0, 0), (0.004, 1), (dur * 0.7, 0.8), (dur, 0)])


def bay_ready(rng, v=0):
    """On the catapult: the shuttle takes up the strain, a hose lets go, the engine runs up against the holdback, three signals count."""
    dur = 1.85
    n = ns(dur)
    t = tvec(n)
    hook = mix(anvil(0.9, rng, 205.0, 0.35) * 0.4, thud(125, 52, 0.24, rng, click=0.7) * 0.9, (thud(170, 80, 0.12, rng, click=0.5) * 0.5, 0.11))
    hiss = hp(white(ns(0.7), rng), 2400) * env(ns(0.7), [(0, 0), (0.03, 1), (0.2, 0.5), (0.7, 0)])
    u = np.clip(t / 1.5, 0, 1)
    f = 88 * 2.7 ** (u * u)
    turb = svf(saw(f, n) * 0.5 + saw(f * 1.006, n, 0.37) * 0.5, f * 5, 0.8, "lp")
    whine = 0.12 * np.sin(phase(f * 11.0, n)) + 0.07 * np.sin(phase(f * 16.03, n))
    air = svf(pink(n, rng), 260 + 2100 * u * u, 0.7, "lp")
    run = (turb * 0.32 + whine + air * 0.7) * env(n, [(0, 0.08), (0.35, 0.22), (1.4, 1.0), (1.55, 0.9), (dur, 0)])
    rattle = grains(1.3, 60, rng, 700, 2600, (0.002, 0.008), [0.1, 0.2, 0.5, 1.0]) * 0.10       # the airframe shivers as the thrust comes on
    beeps = mix(*[(_signal(698.46, 0.12), 0.09 + 0.45 * k) for k in range(3)])
    x = verb(mix((hook, 0, 0.8), (hiss, 0.05, 0.16), (run, 0, 0.55), (rattle, 0.3), (beeps, 0, 0.30)), "hall", 0.14)
    m = x.size
    return x * env(m, [(0, 1), (1.6, 1), (2.15, 0), (m / SR, 0)])


def catapult(rng, v=0):
    """Release, the run down the hall over its deck joints, the shuttle in the buffers, and suddenly nothing around but space."""
    T, dur = CAT_RUN, 2.7
    n = ns(dur)
    t = tvec(n)
    u = np.clip(t / T, 0, 1)
    snap = mix(anvil(1.0, rng, 185.0, 0.4) * 0.5, thud(150, 46, 0.36, rng, click=0.9), crack(rng, 0.005, 1800, 0.5))
    steam = hp(white(ns(0.55), rng), 2000) * decay_env(ns(0.55), 0.45, 0.003)
    f = 105 + 1350 * u
    drive = (np.sin(phase(f, n)) + 0.35 * svf(saw(f, n), f * 2.5, 0.7, "lp")) * env(n, [(0, 0), (0.06, 0.35), (T * 0.92, 1), (T, 0.8), (T + 0.09, 0), (dur, 0)])
    roar = svf(pink(n, rng), 240 + 3200 * u, 0.7, "lp") * env(n, [(0, 0), (0.05, 0.35), (T, 1), (T + 0.05, 0.55), (T + 0.6, 0.22), (dur, 0)])
    sub = lp(brown(n, rng), 110) * env(n, [(0, 0), (0.05, 0.7), (T, 1), (T + 0.25, 0.45), (dur, 0)])
    joints = [(thud(235, 110, 0.05, rng, click=0.35) * (0.14 + 0.03 * k), T * math.sqrt(8.0 * k / 74.0)) for k in range(1, 10)]
    hall = verb(mix(snap, (steam, 0, 0.30), (drive, 0, 0.17), mix(*joints), (roar, 0, 0.55)), "hall", 0.24)
    m = hall.size
    hall = hall * env(m, [(0, 1), (T, 1), (T + 0.16, 0.42), (T + 0.55, 0.12), (T + 1.3, 0), (m / SR, 0)])       # the room falls away
    buffers = mix(anvil(1.0, rng, 148.0, 0.8) * 0.55, thud(108, 36, 0.55, rng, click=0.9), debris(rng, 0.45, 12) * 0.22)
    out = sweep_noise(1.0, [(0, 5600), (0.2, 2600), (1.0, 420)], 0.8, [(0, 0), (0.03, 1), (0.3, 0.45), (1.0, 0)], rng)
    x = mix(hall, (sub / (peak(sub) + 1e-9), 0, 0.42), (buffers, T - 0.005, 0.7), (out, T - 0.03, 0.55), (_signal(1396.9, 0.2), 0, 0.10))
    return sat(x, 1.3)


def dock(rng, v=0):
    hiss = hp(white(ns(0.35), rng), 2500) * env(ns(0.35), [(0, 0), (0.05, 1), (0.35, 0)]) * 0.25
    c1 = mix(anvil(0.9, rng, 280.0, 0.35) * 0.5, thud(140, 60, 0.18, rng, click=0.6) * 0.7)
    c2 = mix(anvil(0.9, rng, 330.0, 0.3) * 0.45, thud(150, 65, 0.16, rng, click=0.6) * 0.6)
    m = ns(0.4)
    tm = tvec(m)
    servo = svf(saw(300 + 150 * tm / 0.4, m), 1500, 0.7, "lp") * env(m, [(0, 0), (0.05, 1), (0.35, 1), (0.4, 0)]) * 0.15
    k = ns(0.85)
    tk = tvec(k)
    f = 600 * (80 / 600) ** (tk / 0.85)
    pdown = (np.sin(phase(f, k)) + 0.3 * svf(saw(f, k), f * 3, 0.7, "lp")) * env(k, [(0, 0), (0.02, 1), (0.85, 0)]) * 0.35
    return verb(mix(hiss, (c1, 0.35), (c2, 0.52), (servo, 0.62), (pdown, 1.0)), "cockpit", 0.2)


def _radio(x, rng):
    return sat(bp(x, 350, 3400), 1.6)


def squad_order(rng, v=0):
    a = chirp(1000, 1500, 0.06, t60=0.08)
    b = chirp(1500, 1500, 0.05, t60=0.05)
    sq = bp(white(ns(0.05), rng), 1500, 5000) * decay_env(ns(0.05), 0.04) * 0.15
    return _radio(mix((a, 0, 0.6), (b, 0.09, 0.6), (sq, 0.15)), rng)


def target_mark(rng, v=0):
    n = ns(0.5)
    t = tvec(n)
    f = 1175 * (1 + 0.02 * np.exp(-t / 0.01))
    x = (np.sin(phase(f, n)) + 0.5 * np.sin(phase(f * 1.5, n))) * decay_env(n, 0.38, 0.001)
    return mix((x, 0, 0.6), (x * 0.25, 0.12))


def denied(rng, v=0):
    def bz(f):
        n = ns(0.11)
        x = pulse(f, n, 0.5, 0.0) * 0.6 + pulse(f * 1.06, n, 0.5, 0.3) * 0.4
        return svf(x, 1500, 0.7, "lp") * env(n, [(0, 0), (0.004, 1), (0.1, 0.8), (0.11, 0)])
    return mix(bz(196), (bz(185), 0.15))


def salvo_ready(rng, v=0):
    ch = [38, 45, 50, 54]
    br = mix(*[mono(trombone(mtof(m), 0.55, 0.75, rng)) if m < 48 else mono(horn(mtof(m), 0.55, 0.7, rng)) for m in ch])
    sub = thud(75, 36, 0.6, rng, click=0.2) * 0.5
    bl = bell(mtof(74), 1.0, 0.8, rng, t60=1.2) * 0.35
    return verb(mix((br, 0, 0.55), sub, (bl, 0.04)), "room", 0.15)


def radio_in(rng, v=0):
    k = ns(0.04)
    sq = white(k, rng) * env(k, [(0, 0), (0.003, 1), (0.04, 0.6)]) * 0.6
    n = ns(0.055)
    beep = np.sin(phase(1000, n)) * env(n, [(0, 0), (0.003, 1), (0.05, 1), (0.055, 0)]) * 0.5
    m = ns(0.1)
    tail = white(m, rng) * env(m, [(0, 0.35), (0.09, 0.25), (0.1, 0)]) * 0.5
    return _radio(mix(sq, (beep, 0.035), (tail, 0.09)), rng)


def banner(rng, v=0):
    sw = 0.5
    n = ns(sw)
    rs = crash(0.9, rng, 1.0)[::-1]
    rs = rs[-n:] * (tvec(n) / sw) ** 2
    rise = sweep_noise(sw, [(0, 300), (sw, 5000)], 0.9, [(0, 0), (sw, 1)], rng, "pink") * 0.4
    stab = mix(*[mono(trombone(mtof(m), 0.35, 0.95, rng)) for m in (38, 45)], *[mono(horn(mtof(m), 0.35, 0.9, rng)) for m in (50, 57, 62)])
    hitx = mix(boom(1.0, rng, 70, 28, 2.0), taiko(0.8, rng) * 0.7, anvil(0.8, rng, 330.0, 1.2) * 0.4,
               (stab, 0.0, 0.5), crash(0.6, rng, 2.0) * 0.35)
    return verb(sat(mix((rs, 0, 0.4), (rise, 0, 1.0), (hitx, sw)), 1.3), "hall", 0.25)


def kill_confirm(rng, v=0):
    a = mix(glass(mtof(81), 0.3, 1.0, rng, t60=0.3), glass(mtof(93), 0.3, 1.0, rng, t60=0.15) * 0.3)
    b = mix(glass(mtof(88), 0.4, 1.0, rng, t60=0.45), glass(mtof(100), 0.3, 1.0, rng, t60=0.2) * 0.3)
    th = thud(160, 90, 0.08, rng, click=0.2) * 0.3
    return verb(mix(tick(rng, 3000, 0.3, 0.01), th, (a, 0.0, 0.6), (b, 0.075, 0.7)), "room", 0.12)


# ───────────── bridge gunnery: powder guns, the Type 3 shell, orders, hit markers ─────────────
def san_fire(rng, v=0):
    """Main battery firing a powder charge (no energy crack): a heavier, dirtier boom with a long rolling report."""
    p = [1.0, 0.93][v]
    sub = thud(84 * p, 24 * p, 1.7, rng, click=0.0, tau=0.10)
    body = thud(150 * p, 58 * p, 0.6, rng, click=0.0, tau=0.045)
    bl = blast(rng, 1.7, [(0, 5200), (0.05, 1900), (0.4, 520), (1.7, 130)], [(0, 0), (0.002, 1), (0.10, 0.70), (0.45, 0.30), (1.7, 0)], "brown")
    air = blast(rng, 0.5, [(0, 6800), (0.12, 2600), (0.5, 700)], [(0, 0), (0.001, 1), (0.06, 0.45), (0.5, 0)])
    rb = rumble(rng, 2.6, 130, [(0, 0), (0.05, 1), (0.8, 0.6), (2.6, 0)], wobble=0.55, rate=4.0)
    ech = blast(rng, 1.0, [(0, 900), (1.0, 120)], [(0, 0), (0.02, 1), (0.3, 0.35), (1.0, 0)])
    x = mix((sub, 0, 0.9), (body, 0, 0.7), (bl, 0, 1.0), (air, 0, 0.7), crack(rng, 0.006, 1500, 1.0), (rb, 0, 0.7), (ech, 0.34, 0.3), (ech * 0.6, 0.71, 0.2))
    return verb(sat(x * 1.25, 2.0), "void", 0.14)


def san_burst(rng, v=0):
    """A Type 3 shell opening: a hard airburst, then hundreds of burning pellets hissing outward."""
    p = [1.0, 1.1, 0.92][v]
    hit = mix(crack(rng, 0.007, 1800, 1.0), (thud(170 * p, 60 * p, 0.5, rng, click=0.2, tau=0.03), 0, 0.8),
              (blast(rng, 0.45, [(0, 6500), (0.08, 2100), (0.45, 400)], [(0, 0), (0.001, 1), (0.10, 0.4), (0.45, 0)]), 0, 0.9))
    fizz = grains(1.9, 520, rng, 1800, 9500, (0.0008, 0.006), [0.2, 1.0, 0.75, 0.4, 0.18, 0.05, 0.0])
    hiss = sweep_noise(1.9, [(0, 5200 * p), (0.5, 3600 * p), (1.9, 1500)], 0.8, [(0, 0), (0.05, 1), (0.5, 0.45), (1.9, 0)], rng, "pink")
    return verb(sat(mix((hit, 0, 1.0), (fizz, 0.02, 0.55), (hiss, 0.0, 0.35)), 1.4), "void", 0.10)


def sec_fire(rng, v=0):
    """15.5 cm secondary: a sharp medium gun, quick enough to fire in strings."""
    p = [1.0, 1.07, 0.94][v]
    x = mix((thud(150 * p, 52 * p, 0.55, rng, click=0.0, tau=0.035), 0, 0.9),
            (blast(rng, 0.5, [(0, 7000), (0.04, 2400), (0.5, 350)], [(0, 0), (0.001, 1), (0.07, 0.42), (0.5, 0)]), 0, 0.95),
            crack(rng, 0.004, 2200, 0.9), (rumble(rng, 0.8, 190, [(0, 0), (0.02, 1), (0.8, 0)], wobble=0.3, rate=7.0), 0, 0.35))
    return verb(sat(x * 1.15, 1.7), "void", 0.08)


def shell_change(rng, v=0):
    """Changing the main battery's ammunition: hoist rams, breech closes."""
    ram = sweep_noise(0.34, [(0, 500), (0.34, 1500)], 1.6, [(0, 0), (0.05, 1), (0.28, 0.8), (0.34, 0)], rng, "pink") * 0.25
    c1 = mix(modal(rng, 210, 0.5, t60s=(0.22, 0.16, 0.1, 0.07, 0.05)) * 0.6, thud(120, 60, 0.18, rng, click=0.5) * 0.7)
    c2 = mix(modal(rng, 148, 0.8, t60s=(0.4, 0.26, 0.16, 0.1, 0.06)) * 0.7, thud(92, 44, 0.3, rng, click=0.6))
    return verb(mix((c1, 0, 0.8), (ram, 0.07), (c2, 0.42, 1.0)), "room", 0.18)


def telegraph(rng, v=0):
    """Order acknowledged: two strokes of the engine-room telegraph's bell."""
    a = bell(mtof(86), 0.9, 1.0, rng, t60=0.7)
    return verb(mix((a, 0, 0.7), (bell(mtof(86), 1.1, 1.0, rng, t60=0.9), 0.17, 0.85), (tick(rng, 2600, 0.4, 0.012), 0), (tick(rng, 2600, 0.5, 0.012), 0.17)), "room", 0.12)


def hit_tick(rng, v=0):
    n = ns(0.06)
    t = tvec(n)
    x = np.sin(2 * np.pi * 1850 * t) * decay_env(n, 0.028, 0.0003) + 0.55 * np.sin(2 * np.pi * 3120 * t) * decay_env(n, 0.018, 0.0003)
    k = ns(0.0016)
    x[:k] += hp(white(k, rng), 2600) * 0.6
    return x


def hit_tick_kill(rng, v=0):
    n = ns(0.22)
    t = tvec(n)
    x = np.sin(phase(1240 * (1 + 0.05 * np.exp(-t / 0.012)), n)) * decay_env(n, 0.13, 0.0004) + 0.5 * np.sin(2 * np.pi * 2480 * t) * decay_env(n, 0.07, 0.0004)
    return verb(mix((thud(210, 95, 0.12, rng, click=0.4), 0, 0.7), (x, 0, 0.7), (x * 0.7, 0.055, 0.6)), "cockpit", 0.1)


# ───────────────────────────── UI ─────────────────────────────
def ui_move(rng, v=0):
    n = ns(0.04)
    t = tvec(n)
    x = np.sin(2 * np.pi * 2400 * t) * decay_env(n, 0.016, 0.0004) * 0.6
    x[: ns(0.001)] += hp(white(ns(0.001), rng), 3000) * 0.3
    return lp(x, 9000)


def ui_click(rng, v=0):
    n = ns(0.07)
    t = tvec(n)
    x = (np.sin(2 * np.pi * 1200 * t) * decay_env(n, 0.04, 0.0004) + 0.35 * np.sin(2 * np.pi * 2650 * t) * decay_env(n, 0.018, 0.0004))
    x[: ns(0.0015)] += hp(white(ns(0.0015), rng), 2500) * 0.5
    return x


def ui_back(rng, v=0):
    def t1(f):
        n = ns(0.06)
        return np.sin(phase(f, n)) * decay_env(n, 0.05, 0.0006)
    return mix((t1(1100), 0, 0.7), (t1(800), 0.045, 0.7))


def ui_confirm(rng, v=0):
    up = chirp(800, 1600, 0.07, t60=0.08) * 0.4
    c = mix(glass(1568, 0.35, 1.0, rng, t60=0.35), glass(2349, 0.3, 1.0, rng, t60=0.25) * 0.6)
    return verb(mix(up, (c, 0.06, 0.6)), "room", 0.1)


def upgrade_pick(rng, v=0):
    wh = sweep_noise(0.5, [(0, 500), (0.5, 5000)], 0.9, [(0, 0), (0.45, 1), (0.5, 0)], rng, "pink") * 0.2
    chime = mix(*[(glass(mtof(m), 0.6, 1.0, rng, t60=0.9) * 0.4, 0.45 + i * 0.03) for i, m in enumerate((74, 78, 81, 86))])
    pad = mono(synth_pad(mtof(50), 0.5, 0.7, rng, attack=0.15, release=0.8, cutoff=1800))
    hn = mix(*[mono(horn(mtof(m), 0.4, 0.75, rng)) for m in (62, 66, 69)])
    sp = mix(*[(glass(rng.uniform(3000, 8000), 0.1, 1.0, rng, t60=0.15) * 0.12, 0.5 + rng.uniform(0, 0.4)) for _ in range(10)])
    return verb(mix(wh, chime, (pad, 0.42, 0.4), (hn, 0.45, 0.35), sp), "hall", 0.2)


def result_tally(rng, v=0):
    n = ns(0.05)
    t = tvec(n)
    return (np.sin(2 * np.pi * 1760 * t) + 0.3 * np.sin(2 * np.pi * 3520 * t)) * decay_env(n, 0.035, 0.0005)


# ───────────────────────────── loops (exactly periodic) ─────────────────────────────
def _harmonics(f, n, amps, rng, am_cycles=0, am_depth=0.0):
    t = np.arange(n) / SR
    x = np.zeros(n)
    for k, a in enumerate(amps, start=1):
        if f * k < 16000 and a > 0:
            x += a * np.sin(2 * np.pi * f * k * t + rng.uniform(0, 6.28))
    if am_cycles:
        x *= 1 + am_depth * periodic_lfo(n, am_cycles, rng.uniform(0, 6.28))
    return x


def _periodic_grains(n, count, rng, glen=(0.0008, 0.004)):
    out = np.zeros(n)
    for _ in range(count):
        g = ns(rng.uniform(*glen))
        if g < 4:
            continue
        i = int(rng.integers(n))
        gr = white(g, rng) * np.hanning(g) * rng.uniform(0.2, 1.0) ** 2
        idx = (i + np.arange(g)) % n
        out[idx] += gr
    return out


def loop_cockpit(rng):
    n = ns(4.0)
    eng = _harmonics(loop_freq(72, n), n, [1.0 / k ** 1.25 for k in range(1, 14)], rng, am_cycles=7, am_depth=0.08)
    whine = np.sin(2 * np.pi * loop_freq(1150, n) * np.arange(n) / SR + 0.6 * periodic_lfo(n, 3)) * 0.05
    whine += np.sin(2 * np.pi * loop_freq(2310, n) * np.arange(n) / SR) * 0.018
    hum = _harmonics(loop_freq(120, n), n, [0.06, 0.03, 0.012], rng)
    air = pnoise(n, rng, "pink")
    rum = pnoise(n, rng, "brown")
    src = np.vstack([eng, whine, hum, air, rum])

    def proc(x):
        e = svf(x[0], 1400, 0.8, "lp") * 0.5
        a = bp(x[3], 250, 1800) * 0.12
        r = lp(x[4], 110) * 0.35
        return lp(hp(e + x[1] + x[2] + a + r, 30), 6000)
    return steady_loop(proc, src)


def loop_boost(rng):
    n = ns(3.0)
    roar = pnoise(n, rng, "pink")
    rum = pnoise(n, rng, "brown")
    flutter = 1 + 0.35 * periodic_smooth(n, 90, rng)
    cr = _periodic_grains(n, 1800, rng)
    tone = _harmonics(loop_freq(55, n), n, [0.5, 0.3, 0.15, 0.08], rng, am_cycles=11, am_depth=0.2)
    src = np.vstack([roar * flutter, rum, cr, tone])

    def proc(x):
        r = svf(x[0], 1300, 0.6, "lp") * 0.5 + bp(x[0], 1500, 4500) * 0.08
        b = lp(x[1], 250) * 0.5
        c = hp(x[2], 2000) * 0.5
        return lp(hp(r + b + c + x[3] * 0.25, 30), 9000)
    return steady_loop(proc, src)


def loop_bridge(rng):
    n = ns(12.0)
    t = np.arange(n) / SR
    f = loop_freq(50, n)
    reactor = _harmonics(f, n, [1.0, 0.55, 0.3, 0.18, 0.08, 0.04], rng)
    reactor += _harmonics(f + 1.0 / 12.0, n, [0.6, 0.3, 0.12], rng)                  # one slow beat per loop: breathing
    reactor *= 1 + 0.06 * periodic_lfo(n, 3)
    vent = pnoise(n, rng, "pink")
    elec = np.zeros(n)
    for _ in range(9):                                                                # sparse soft data blips
        i = int(rng.integers(n))
        fb = rng.choice([1760.0, 2093.0, 2349.0, 2637.0, 3136.0])
        k = ns(rng.uniform(0.03, 0.06))
        b = np.sin(2 * np.pi * fb * np.arange(k) / SR) * np.hanning(k) * rng.uniform(0.3, 1.0)
        elec[(i + np.arange(k)) % n] += b
        if rng.uniform() < 0.5:
            elec[(i + ns(0.08) + np.arange(k)) % n] += b * 0.6
    m = ns(1.8)
    ping = np.sin(2 * np.pi * 880 * np.arange(m) / SR) * decay_env(m, 1.6, 0.004)
    i0 = int(rng.integers(n))
    elec[(i0 + np.arange(m)) % n] += ping * 0.6
    tick_ = np.zeros(n)
    for j in range(24):                                                               # very faint relay ticks
        k = ns(0.006)
        tick_[(int(j * n / 24 + rng.integers(-2000, 2000)) + np.arange(k)) % n] += hp(white(k, rng), 3000) * np.hanning(k) * 0.4
    src = np.vstack([reactor, vent, elec, tick_])

    def proc(x):
        r = lp(x[0], 700) * 0.5
        vv = lp(hp(x[1], 120), 900) * 0.06
        e = verb_loop(x[2] * 0.05 + x[3] * 0.02)
        return hp(r + vv + e, 30)
    return steady_loop(proc, src)


def verb_loop(x):
    y = reverb(x, ir("room"), 0.35)
    return y[: x.size]


def loop_battle_far(rng):
    n = ns(16.0)
    bed = pnoise(n, rng, "brown") * (1 + 0.45 * periodic_smooth(n, 10, rng))
    ev = np.zeros(n)
    for _ in range(14):                                                               # distant booms
        b = boom(rng.uniform(0.25, 1.0), rng, rng.uniform(55, 80), rng.uniform(25, 35), rng.uniform(1.2, 2.5), noise=0.8)
        i = int(rng.integers(n))
        ev[(i + np.arange(b.size)) % n] += b
    for _ in range(40):                                                               # far small pops
        b = pop_burst(rng, rng.uniform(0.3, 0.7)) * rng.uniform(0.05, 0.25)
        i = int(rng.integers(n))
        ev[(i + np.arange(b.size)) % n] += b
    src = np.vstack([bed, ev])

    def proc(x):
        bd = lp(x[0], 170) * 0.25
        e = lp(x[1], 380, 2) * 0.6
        y = reverb(bd + e, ir("void"), 0.4)[: x.shape[1]]
        return hp(y, 28)
    return steady_loop(proc, src)


# ───────────────────────────── registry ─────────────────────────────
# name: (recipe, target loudness - loudest 400 ms window, LUFS-ish -, variants)
SFX = {
    # world
    "laser_blue": (laser_blue, -19.0, 3), "laser_red": (laser_red, -19.0, 3), "flak": (flak, -20.0, 3),
    "main_charge": (main_charge, -18.0, 1), "main_fire": (main_fire, -13.0, 3),
    "missile_launch": (missile_launch, -14.5, 2), "torpedo_launch": (torpedo_launch, -13.5, 1),
    "hit_hull": (hit_hull, -18.0, 3), "hit_shield": (hit_shield, -18.0, 3), "hit_heavy": (hit_heavy, -13.0, 2),
    "explode_small": (explode_small, -13.5, 3), "explode_medium": (explode_medium, -12.0, 2),
    "explode_large": (explode_large, -12.5, 2), "explode_huge": (explode_huge, -11.5, 1),
    "breakup": (breakup, -13.0, 1), "flyby": (flyby, -14.0, 3), "warp_in": (warp_in, -12.0, 1),
    "hangar_launch": (hangar_launch, -14.0, 1),
    # logic / cockpit (2D)
    "player_hit": (player_hit, -15.0, 1), "player_shield_hit": (player_shield_hit, -18.5, 1),
    "shield_down": (shield_down, -13.0, 1), "alarm": (alarm, -13.5, 1), "lock_tick": (lock_tick, -24.0, 1),
    "lock_on": (lock_on, -18.0, 1), "missile_warning": (missile_warning, -17.0, 1), "boost": (boost, -13.5, 1),
    "dodge": (dodge, -15.0, 1), "catapult": (catapult, -12.5, 1), "dock": (dock, -14.0, 1),
    "squad_order": (squad_order, -19.0, 1), "target_mark": (target_mark, -19.0, 1), "denied": (denied, -18.0, 1),
    "salvo_ready": (salvo_ready, -15.0, 1), "radio_in": (radio_in, -20.0, 1), "banner": (banner, -12.5, 1),
    "kill_confirm": (kill_confirm, -16.0, 1),
    # UI
    "ui_move": (ui_move, -28.0, 1), "ui_click": (ui_click, -28.0, 1), "ui_back": (ui_back, -22.0, 1),
    "ui_confirm": (ui_confirm, -18.0, 1), "upgrade_pick": (upgrade_pick, -14.0, 1), "result_tally": (result_tally, -25.0, 1),
    # bridge gunnery and markers (categories set below)
    "san_fire": (san_fire, -12.5, 2), "san_burst": (san_burst, -13.0, 3), "sec_fire": (sec_fire, -14.5, 3),
    "shell_change": (shell_change, -16.0, 1), "telegraph": (telegraph, -19.0, 1),
    "hit_tick": (hit_tick, -27.0, 1), "hit_tick_kill": (hit_tick_kill, -20.3, 1),
    "bay_ready": (bay_ready, -18.5, 1),
    "salvo_fire": (salvo_fire, -11.0, 1),
}

# loops: name -> (recipe, target integrated loudness)
LOOPS = {
    "loop_cockpit": (loop_cockpit, -21.0), "loop_boost": (loop_boost, -19.0),
    "loop_bridge": (loop_bridge, -24.0), "loop_battle_far": (loop_battle_far, -25.0),
}

CATEGORY = {}
for _k in list(SFX)[:18]:
    CATEGORY[_k] = "world"
for _k in list(SFX)[18:36]:
    CATEGORY[_k] = "cockpit"
for _k in list(SFX)[36:]:
    CATEGORY[_k] = "ui"
for _k in LOOPS:
    CATEGORY[_k] = "loop"
for _k in ("san_fire", "san_burst", "sec_fire", "salvo_fire"):
    CATEGORY[_k] = "world"
for _k in ("shell_change", "telegraph", "bay_ready"):
    CATEGORY[_k] = "cockpit"

PEAK_CEIL_DB = -0.5
MAX_LIMIT_DB = 8.0     # most transient gain reduction the level fitter may apply


def files():
    """Every output file name (without extension) -> (base name, variant index)."""
    out = {}
    for name, (_, _, nv) in SFX.items():
        for v in range(nv):
            out[name if v == 0 else f"{name}_{v + 1}"] = (name, v)
    for name in LOOPS:
        out[name] = (name, 0)
    return out


def target_of(file_name: str) -> float:
    base, _ = files()[file_name]
    return SFX[base][1] if base in SFX else LOOPS[base][1]


def _fit_level(x, target, measure, periodic=False):
    """Gain to the loudness target while keeping peaks under the ceiling: a short look-ahead limiter takes up to
    MAX_LIMIT_DB of transient overshoot (punchier, denser hits); iterated because limiting lowers loudness.
    If the target would need more limiting than that, the sound ends up peak-bound (a little under target)."""
    ceil = undb(PEAK_CEIL_DB)
    cap = undb(MAX_LIMIT_DB)
    g = undb(target - measure(x))
    y = x
    for _ in range(10):
        y = x * g
        over = peak(y) / ceil
        capped = over >= cap
        if capped:
            g *= cap / over
            y = x * g
        if over > 1.0:
            if periodic:
                n = y.size
                gl = limiter_gain(np.tile(y, 3), ceil * 0.98, lookahead=0.003, release=0.08)[n:2 * n]
            else:
                gl = limiter_gain(y, ceil * 0.98, lookahead=0.002, release=0.06)
            y = y * gl
        if peak(y) > ceil:
            y = y * (ceil / peak(y))
        m = measure(y)
        if abs(m - target) < 0.12 or (capped and m < target):
            break
        g *= undb(target - m)
    return y


def render(file_name: str) -> np.ndarray:
    base, v = files()[file_name]
    if base in LOOPS:
        fn, tgt = LOOPS[base]
        x = np.asarray(fn(rng_for(base)), dtype=np.float64)
        x = x - np.mean(x)
        return _fit_level(x, tgt, loudness, periodic=True)
    fn, tgt, _ = SFX[base]
    rng = rng_for(base, salt=v)
    x = np.asarray(fn(rng, v), dtype=np.float64)
    x = hp(x, 28.0, 2)
    world = CATEGORY[base] == "world"          # world sounds: shorter tails free their voices sooner
    x = trim(x, tail_db=-50.0 if world else -60.0, fade_out=0.0)
    x = x - np.mean(x)
    dur = x.size / SR
    x = fade(x, 0.0003, min(0.3, 0.12 * dur) if dur > 0.5 else (0.02 if dur > 0.25 else 0.006))
    x = _fit_level(x, tgt, momentary_max)
    x = fade(x - np.mean(x), 0.0003, 0.004)          # the limiter can leave a hair of DC on asymmetric thumps
    return x * min(1.0, undb(PEAK_CEIL_DB) / max(peak(x), 1e-9))
