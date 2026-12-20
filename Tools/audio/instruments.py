"""Synthesized instruments shared by the music engine and the SFX (Stardust Fighters; base from Lantern Fable).

Every melodic voice has the signature  voice(f, dur, vel, rng, **kw) -> np.ndarray
(mono (n,) or stereo (2, n)); `dur` is the gate time in seconds, the result includes
the natural release / ring-out. Percussion voices take (vel, rng, ...).
"""
from __future__ import annotations

import math

import numpy as np

from dsp import (SR, LN1000, adsr, bp, curve, decay_env, fade, hp, lp, ns, phase, pink, saw,
                 sat, sine, smooth_noise, svf, tvec, white, ks_string, peq, mtof, pulse)


def _partials(f, n, parts, rng, t, base_ph=None):
    """Sum of decaying sine partials. parts: (ratio, amp, t60)."""
    out = np.zeros(n)
    for ratio, amp, t60 in parts:
        fr = f * ratio
        if fr > 17500 or amp <= 0:
            continue
        ph = rng.uniform(0, 2 * np.pi) if base_ph is None else base_ph * ratio
        out += amp * np.sin(2 * np.pi * fr * t + ph) * np.exp(-LN1000 * t / t60)
    return out


# ───────────────────────────── tuned percussion ─────────────────────────────
def music_box(f, dur, vel, rng, bright=1.0, t60=None, click=1.0):
    """Comb tine: strong fundamental (detuned pair -> gentle shimmer), cantilever overtones, pluck click."""
    T = t60 or float(np.clip(2.7 * (600.0 / f) ** 0.6, 0.8, 4.5))
    n = ns(min(T * 1.02, 6.0))
    t = tvec(n)
    det = 1.0 + rng.uniform(0.0005, 0.0013)
    x = 0.56 * np.sin(2 * np.pi * f * t + rng.uniform(0, 6.28)) * np.exp(-LN1000 * t / T)
    x += 0.44 * np.sin(2 * np.pi * f * det * t + rng.uniform(0, 6.28)) * np.exp(-LN1000 * t / (T * 0.85))
    b = bright * (0.55 + 0.45 * vel)
    x += _partials(f, n, [(2.0, 0.06, T * 0.35), (3.0, 0.025, T * 0.2),
                          (6.267, 0.20 * b, min(0.4, T * 0.13)), (17.55, 0.05 * b, 0.05)], rng, t)
    if click > 0:
        k = ns(0.004)
        c = white(k, rng) * np.exp(-np.arange(k) / (k * 0.25))
        c = svf(c, 4200.0, 1.2, "bp")
        x[:k] += c * 0.25 * click * (0.5 + 0.5 * vel)
    x = fade(x, 0.0006, 0.01)
    return x * vel


def celesta(f, dur, vel, rng, t60=None, bright=1.0):
    T = t60 or float(np.clip(2.3 * (500.0 / f) ** 0.5, 0.8, 3.6))
    n = ns(min(T * 1.02, 5.0))
    t = tvec(n)
    x = np.sin(2 * np.pi * f * t + rng.uniform(0, 6.28)) * np.exp(-LN1000 * t / T)
    x += 0.35 * np.sin(2 * np.pi * f * 1.0007 * t + rng.uniform(0, 6.28)) * np.exp(-LN1000 * t / (T * 0.8))
    x += _partials(f, n, [(2.0, 0.10 * bright, T * 0.35), (3.0, 0.045 * bright, T * 0.2), (4.0, 0.05 * bright, 0.15),
                          (2.756, 0.035 * bright, 0.12), (5.404, 0.02 * bright, 0.05)], rng, t)
    k = ns(0.008)
    h = lp(white(k, rng), 2200, 2) * np.exp(-np.arange(k) / (k * 0.3))
    x[:k] += h * 0.12 * vel
    x = fade(x, 0.0015, 0.01)
    return x * vel / 1.25


def glass(f, dur, vel, rng, t60=1.2, bright=1.0):
    """Free-free bar (glockenspiel / glass chime)."""
    n = ns(min(t60 * 1.05, 5.0))
    t = tvec(n)
    x = _partials(f, n, [(1.0, 1.0, t60), (2.757, 0.38 * bright, t60 * 0.4), (5.404, 0.16 * bright, t60 * 0.18),
                         (8.933, 0.07 * bright, t60 * 0.08), (1.003, 0.4, t60 * 0.9)], rng, t)
    k = ns(0.003)
    x[:k] += svf(white(k, rng), 6000, 1.0, "bp") * 0.2 * np.exp(-np.arange(k) / (k * 0.3))
    return fade(x, 0.0004, 0.01) * vel / 1.6


def bell(f, dur, vel, rng, t60=4.0, bright=1.0):
    """Church / tubular-ish bell: hum, prime, minor tierce, quint, nominal + upper partials."""
    n = ns(min(t60 * 1.0, 8.0))
    t = tvec(n)
    parts = [(0.5, 0.35, t60 * 1.3), (1.0, 1.0, t60), (1.183, 0.45, t60 * 0.7), (1.506, 0.28, t60 * 0.5),
             (2.0, 0.55 * bright, t60 * 0.45), (2.514, 0.22 * bright, t60 * 0.3), (2.662, 0.15 * bright, t60 * 0.25),
             (3.011, 0.14 * bright, t60 * 0.2), (4.166, 0.08 * bright, t60 * 0.12), (5.433, 0.05 * bright, 0.25)]
    x = _partials(f, n, parts, rng, t)
    k = ns(0.006)
    x[:k] += svf(white(k, rng), 3000, 0.8, "bp") * 0.3 * np.exp(-np.arange(k) / (k * 0.3))
    return fade(x, 0.0008, 0.02) * vel / 2.2


# ───────────────────────────── plucked strings ─────────────────────────────
def harp(f, dur, vel, rng, bright=0.45, t60=None, pos=0.13, body=True):
    T = t60 or float(np.clip(5.0 * (110.0 / f) ** 0.55, 0.7, 6.0))
    n = ns(min(T * 0.9, 6.5))
    per = max(4, int(SR / f))
    e = rng.uniform(-1, 1, per)
    e = lp(e, min(16000.0, f * (3 + 14 * bright * vel)), 1)
    e -= np.mean(e)
    k = max(1, int(per * pos))
    e = e - np.concatenate([np.zeros(k), e[:-k]])
    e *= np.hanning(per + 2)[1:-1] ** 0.5
    y = ks_string(f, n, T, 0.55 + 0.4 * bright, e)
    if body:
        y = y + 0.25 * svf(y, 260.0, 1.5, "bp") + 0.12 * svf(y, 640.0, 2.0, "bp")
    m = np.max(np.abs(y[: min(n, per * 6)])) + 1e-9
    y = fade(y / m, 0.0005, 0.03)
    return y * vel * 0.8


def pizz(f, dur, vel, rng):
    y = harp(f, dur, vel, rng, bright=0.25, t60=float(np.clip(0.9 * (200.0 / f) ** 0.3, 0.35, 1.2)), pos=0.18)
    return lp(y, 3500, 2)


# ───────────────────────────── sustained ─────────────────────────────
def strings(f, dur, vel, rng, attack=0.5, release=1.0, cutoff=2200.0, voices=4, detune=12.0, vib=0.0025,
            decay=0.6, sustain=0.85, q=0.6, env_mod=0.5):
    """Warm string ensemble: detuned band-limited saws, slow attack, low-pass that opens with the envelope."""
    n = ns(dur + release + 0.05)
    t = tvec(n)
    env = adsr(n, attack, decay, sustain, release, dur)
    out = np.zeros((2, n))
    for c in range(2):
        acc = np.zeros(n)
        for v in range(voices):
            cents = ((v / max(voices - 1, 1)) - 0.5) * 2 * detune + rng.normal(0, 2.0)
            vrate = 4.8 + rng.uniform(-0.5, 0.5)
            vd = vib * (1 - np.exp(-t / 0.7)) * np.sin(2 * np.pi * vrate * t + rng.uniform(0, 6.28))
            drift = 0.0008 * smooth_noise(n, 0.7, rng)
            fv = f * 2 ** (cents / 1200.0) * (1 + vd + drift)
            acc += saw(fv, n, rng.uniform())
        acc /= math.sqrt(voices)
        fc = cutoff * (f / 440.0) ** 0.3 * ((1 - env_mod) + env_mod * env)
        out[c] = svf(acc, fc, q, "lp")
    return out * env * vel * 0.32


def choir(f, dur, vel, rng, vowel="a", part=None, attack=0.6, release=1.1, voices=3, breath=0.04, vib=0.005):
    """Formant-filtered saw ensemble."""
    if part is None:
        part = "bass" if f < 200 else "tenor" if f < 300 else "alto" if f < 500 else "soprano"
    F, A, B = FORMANTS[(part, vowel)]
    n = ns(dur + release + 0.05)
    t = tvec(n)
    env = adsr(n, attack, 0.8, 0.9, release, dur)
    out = np.zeros((2, n))
    for c in range(2):
        src = np.zeros(n)
        for v in range(voices):
            cents = ((v / max(voices - 1, 1)) - 0.5) * 18 + rng.normal(0, 3)
            vr = 5.2 + rng.uniform(-0.5, 0.6)
            vd = vib * (1 - np.exp(-t / 0.35)) * np.sin(2 * np.pi * vr * t + rng.uniform(0, 6.28))
            drift = 0.0015 * smooth_noise(n, 1.2, rng)
            src += saw(f * 2 ** (cents / 1200) * (1 + vd + drift), n, rng.uniform())
        src /= math.sqrt(voices)
        src += breath * hp(white(n, rng), 1500, 2)
        y = np.zeros(n)
        for fk, ak, bk in zip(F, A, B):
            if fk > 17000:
                continue
            y += 10 ** (ak / 20) * svf(src, fk, max(fk / bk, 0.7), "bp")
        out[c] = y
    return out * env * vel * 0.9


FORMANTS = {
    ("soprano", "a"): ([800, 1150, 2900, 3900, 4950], [0, -6, -32, -20, -50], [80, 90, 120, 130, 140]),
    ("alto", "a"): ([800, 1150, 2800, 3500, 4950], [0, -4, -20, -36, -60], [80, 90, 120, 130, 140]),
    ("tenor", "a"): ([650, 1080, 2650, 2900, 3250], [0, -6, -7, -8, -22], [80, 90, 120, 130, 140]),
    ("bass", "a"): ([600, 1040, 2250, 2450, 2750], [0, -7, -9, -9, -20], [60, 70, 110, 120, 130]),
    ("soprano", "o"): ([450, 800, 2830, 3800, 4950], [0, -11, -22, -22, -50], [70, 80, 100, 130, 135]),
    ("alto", "o"): ([450, 800, 2830, 3500, 4950], [0, -9, -16, -28, -55], [70, 80, 100, 130, 135]),
    ("tenor", "o"): ([400, 800, 2600, 2800, 3000], [0, -10, -12, -12, -26], [40, 80, 100, 120, 120]),
    ("bass", "o"): ([400, 750, 2400, 2600, 2900], [0, -11, -21, -20, -40], [40, 80, 100, 120, 120]),
    ("soprano", "u"): ([325, 700, 2700, 3800, 4950], [0, -16, -35, -40, -60], [50, 60, 170, 180, 200]),
    ("alto", "u"): ([325, 700, 2530, 3500, 4950], [0, -12, -30, -40, -64], [50, 60, 170, 180, 200]),
    ("tenor", "u"): ([350, 600, 2700, 2900, 3300], [0, -20, -17, -14, -26], [40, 60, 100, 120, 120]),
    ("bass", "u"): ([350, 600, 2400, 2675, 2950], [0, -20, -32, -28, -36], [40, 80, 100, 120, 120]),
}


def organ(f, dur, vel, rng, bars=((0.5, 0.55), (1, 1.0), (1.5, 0.3), (2, 0.45), (3, 0.16), (4, 0.2), (6, 0.06), (8, 0.05)),
          attack=0.09, release=0.35, chiff=0.06, cutoff=5000.0):
    n = ns(dur + release + 0.05)
    t = tvec(n)
    env = adsr(n, attack, 0.3, 0.92, release, dur)
    out = np.zeros((2, n))
    for c, cents in enumerate((-1.8, 1.8)):
        fd = f * 2 ** (cents / 1200)
        trem = 1 + 0.06 * np.sin(2 * np.pi * 0.9 * t + c * 1.6)
        acc = np.zeros(n)
        for r, a in bars:
            if fd * r > 16000:
                continue
            acc += a * np.sin(2 * np.pi * fd * r * t + rng.uniform(0, 6.28))
        if chiff > 0:
            k = ns(0.08)
            ch = svf(white(k, rng), min(f * 3, 9000), 2.0, "bp") * np.exp(-np.arange(k) / (k * 0.25))
            acc[:k] += ch * chiff * 6
        out[c] = lp(acc * trem, cutoff, 2)
    return out * env * vel * 0.28


def bass_sub(f, dur, vel, rng, attack=0.012, release=0.25, decay=0.4, sustain=0.65, drive=1.3):
    n = ns(dur + release + 0.02)
    t = tvec(n)
    ph = rng.uniform(0, 1)
    x = np.sin(2 * np.pi * f * t + ph) + 0.28 * np.sin(4 * np.pi * f * t + ph * 2) + 0.08 * np.sin(6 * np.pi * f * t)
    x = sat(x * 0.6, drive)
    return x * adsr(n, attack, decay, sustain, release, dur) * vel * 0.8


def bass_pluck(f, dur, vel, rng, cutoff=1400.0, release=0.15):
    n = ns(dur + release + 0.02)
    t = tvec(n)
    x = 0.6 * saw(f, n, rng.uniform()) + 0.8 * np.sin(2 * np.pi * f * t)
    fc = 160 + cutoff * vel * np.exp(-t / 0.09)
    x = svf(x, fc, 0.9, "lp")
    e = adsr(n, 0.004, 0.25, 0.45, release, dur)
    return sat(x * e * 0.8, 1.4) * vel


def spiccato(f, dur, vel, rng, cutoff=2600.0, length=0.2):
    """Short bowed low-string note for ostinatos."""
    g = min(dur, length)
    n = ns(g + 0.25)
    t = tvec(n)
    env = adsr(n, 0.007, 0.08, 0.55, 0.12, g)
    out = np.zeros((2, n))
    for c in range(2):
        acc = np.zeros(n)
        for v in range(3):
            cents = (v - 1) * 9 + rng.normal(0, 2)
            acc += saw(f * 2 ** (cents / 1200), n, rng.uniform())
        fc = 300 + cutoff * vel * np.exp(-t / 0.07) + 500
        out[c] = svf(acc / 1.7, fc, 0.7, "lp")
    k = ns(0.03)
    bow = svf(white(k, rng), 2500, 1.0, "bp") * np.exp(-np.arange(k) / (k * 0.3)) * 0.25
    out[:, :k] += bow
    return out * env * vel * 0.5


def brass(f, dur, vel, rng, release=0.18, bright=1.0):
    n = ns(dur + release + 0.03)
    t = tvec(n)
    scoop = 2 ** (-0.6 * np.exp(-t / 0.035) / 12)
    env = adsr(n, 0.018, 0.25, 0.72, release, dur)
    fenv = np.minimum(1.0, t / 0.045) * (0.45 + 0.55 * np.exp(-np.maximum(t - 0.045, 0) / 0.25))
    out = np.zeros((2, n))
    for c in range(2):
        acc = np.zeros(n)
        for v in range(3):
            cents = (v - 1) * 7 + rng.normal(0, 1.5) + (c - 0.5) * 4
            acc += saw(f * scoop * 2 ** (cents / 1200), n, rng.uniform())
        acc += 0.5 * saw(f * 0.5 * scoop, n, rng.uniform())
        fc = f * (1.2 + 7.0 * vel * bright * fenv) + 200
        out[c] = sat(svf(acc / 2.0, fc, 0.8, "lp") * 1.4, 1.8)
    return out * env * vel * 0.45


def lead_strings(f, dur, vel, rng):
    return strings(f, dur, vel, rng, attack=0.06, release=0.35, cutoff=3800.0, voices=3, detune=9.0, vib=0.004,
                   decay=0.3, sustain=0.9, env_mod=0.3)


# ───────────────────────────── drums ─────────────────────────────
def kick(vel, rng, kind="soft"):
    if kind == "big":
        f0, f1, T, cl, dr = 170.0, 42.0, 0.6, 0.35, 2.2
    elif kind == "felt":
        f0, f1, T, cl, dr = 120.0, 52.0, 0.32, 0.06, 1.1
    else:
        f0, f1, T, cl, dr = 140.0, 48.0, 0.4, 0.15, 1.4
    n = ns(T * 1.1)
    t = tvec(n)
    fr = f1 + (f0 - f1) * np.exp(-t / 0.032)
    x = np.sin(phase(fr, n)) * decay_env(n, T, 0.001)
    k = ns(0.004)
    x[:k] += lp(white(k, rng), 5000, 2) * cl * np.exp(-np.arange(k) / (k * 0.3))
    return sat(x, dr) * vel


def snare(vel, rng, kind="orch"):
    n = ns(0.35)
    t = tvec(n)
    tone = (0.6 * np.sin(2 * np.pi * 185 * t) + 0.35 * np.sin(2 * np.pi * 330 * t)) * decay_env(n, 0.12, 0.001)
    nz = bp(white(n, rng), 1500, 9000, 2) * decay_env(n, 0.22 if kind == "orch" else 0.3, 0.0015)
    if kind == "brush":
        nz = bp(white(n, rng), 2000, 7000, 2) * curve([(0, 0), (0.012, 1), (0.05, 0.5), (0.3, 0)], n)
        return (nz * 0.8 + tone * 0.15) * vel
    return sat(tone * 0.7 + nz * 0.9, 1.5) * vel


def rim(vel, rng, f=1650.0):
    n = ns(0.08)
    t = tvec(n)
    x = np.sin(2 * np.pi * f * t) * decay_env(n, 0.05, 0.0005) + 0.5 * np.sin(2 * np.pi * f * 1.76 * t) * decay_env(n, 0.025, 0.0005)
    k = ns(0.002)
    x[:k] += hp(white(k, rng), 3000) * 0.6
    return x * vel * 0.7


def shaker(vel, rng):
    n = ns(0.11)
    e = curve([(0, 0), (0.004, 0.5), (0.012, 0.35), (0.02, 1.0), (0.11, 0)], n) ** 1.5
    x = svf(hp(white(n, rng), 4500, 2), 8000 + rng.uniform(-800, 800), 0.8, "bp")
    return x * e * vel


def sleigh(vel, rng):
    n = ns(0.32)
    t = tvec(n)
    x = np.zeros(n)
    for _ in range(9):
        f = rng.uniform(2600, 7600)
        on = ns(rng.uniform(0, 0.03))
        tt = t[: n - on]
        d = rng.uniform(0.05, 0.22)
        b = (np.sin(2 * np.pi * f * tt) + 0.5 * np.sin(2 * np.pi * f * 2.41 * tt)) * np.exp(-LN1000 * tt / d)
        x[on:] += b * rng.uniform(0.4, 1.0)
    x = x / 9 + hp(white(n, rng), 7000) * decay_env(n, 0.07, 0.002) * 0.25
    return fade(x, 0.001, 0.02) * vel


def tom(f, vel, rng, T=0.55):
    n = ns(T * 1.05)
    t = tvec(n)
    fr = f * (1 + 0.45 * np.exp(-t / 0.04))
    x = (np.sin(phase(fr, n)) + 0.25 * np.sin(phase(fr * 1.5, n))) * decay_env(n, T, 0.001)
    k = ns(0.02)
    x[:k] += lp(white(k, rng), 1200) * 0.4 * np.exp(-np.arange(k) / (k * 0.3))
    return sat(x, 1.3) * vel


def taiko(vel, rng):
    n = ns(1.1)
    t = tvec(n)
    fr = 58 + 22 * np.exp(-t / 0.05)
    x = np.sin(phase(fr, n)) * decay_env(n, 1.0, 0.001) + 0.3 * np.sin(phase(fr * 1.58, n)) * decay_env(n, 0.4, 0.001)
    sk = lp(white(n, rng), 900, 2) * decay_env(n, 0.12, 0.001)
    return sat(x + sk * 0.6, 1.6) * vel


def timpani(f, vel, rng, T=2.0):
    n = ns(T * 1.0)
    t = tvec(n)
    fr = f * (1 + 0.012 * np.exp(-t / 0.05))
    ph = phase(fr, n)
    x = np.zeros(n)
    for r, a, d in [(1.0, 1.0, 1.0), (1.504, 0.5, 0.6), (1.742, 0.25, 0.45), (2.0, 0.3, 0.4), (2.245, 0.15, 0.3), (2.494, 0.1, 0.25)]:
        x += a * np.sin(ph * r + rng.uniform(0, 6)) * np.exp(-LN1000 * t / (T * d))
    k = ns(0.02)
    x[:k] += lp(white(k, rng), 700) * 0.8 * np.exp(-np.arange(k) / (k * 0.3))
    return fade(x, 0.001, 0.05) * vel / 1.7


def metal(n, rng, scale=1.0):
    fs = np.array([205.3, 304.4, 369.6, 522.7, 540.0, 800.0]) * scale
    x = np.zeros(n)
    for f in fs:
        x += pulse(f * rng.uniform(0.995, 1.005), n, 0.5, rng.uniform())
    return x / 6


def crash(vel, rng, T=2.2):
    n = ns(T * 1.05)
    x = hp(metal(n, rng, 1.7), 5000, 2) * 0.8 + hp(white(n, rng), 7000, 2) * 0.5
    x = lp(x, 14000, 2) * decay_env(n, T, 0.001)
    return x * vel


def hat(vel, rng, open_=False):
    n = ns(0.4 if open_ else 0.08)
    x = hp(metal(n, rng, 2.2), 7500, 2) * 0.7 + hp(white(n, rng), 9000, 2) * 0.4
    return x * decay_env(n, 0.35 if open_ else 0.05, 0.0005) * vel


def woodblock(vel, rng, f=2600.0):
    return rim(vel, rng, f) * 0.8


# ───────────────────────────── SFX building blocks ─────────────────────────────
def bubble(f0, dur, rng, rise=1.6):
    """Single bubble: sine whose pitch rises as it decays (van den Doel)."""
    n = ns(dur)
    t = tvec(n)
    fr = f0 * (1 + (rise - 1) * t / dur)
    return np.sin(phase(fr, n)) * np.exp(-t / (dur * 0.35)) * np.minimum(1.0, t / 0.0015)


def bubbles(dur, rate, rng, f_lo=150, f_hi=700, size=(0.012, 0.045), density_curve=None):
    n = ns(dur + size[1])
    out = np.zeros(n)
    count = int(dur * rate)
    for _ in range(count):
        tt = rng.uniform(0, dur)
        if density_curve is not None:
            tt = density_curve(rng.uniform())
            tt *= dur
        f0 = math.exp(rng.uniform(math.log(f_lo), math.log(f_hi)))
        d = rng.uniform(*size) * (300.0 / f0) ** 0.3
        b = bubble(f0, d, rng, rng.uniform(1.3, 2.2)) * rng.uniform(0.3, 1.0)
        i = ns(tt)
        m = min(b.size, n - i)
        if m > 0:
            out[i:i + m] += b[:m]
    return out


def sparkle(dur, count, rng, f_lo=3000, f_hi=9000, t60=(0.08, 0.35), rising=False, decay=True):
    n = ns(dur + t60[1] * 1.05)
    out = np.zeros(n)
    for i in range(count):
        tt = rng.uniform(0, dur) if not rising else dur * (i / max(1, count - 1)) ** 0.8 + rng.uniform(-0.01, 0.01)
        if rising:
            lf = math.log(f_lo) + (math.log(f_hi) - math.log(f_lo)) * (i / max(1, count - 1))
            f = math.exp(lf + rng.uniform(-0.1, 0.1))
        else:
            f = math.exp(rng.uniform(math.log(f_lo), math.log(f_hi)))
        d = rng.uniform(*t60)
        g = glass(f, d, 1.0, rng, t60=d, bright=0.6)
        amp = rng.uniform(0.35, 1.0) * ((1 - tt / (dur + 1e-9)) ** 0.7 if decay and not rising else 1.0)
        place(out, g * amp, ns(max(tt, 0)))
    return out


def place(buf, sig, start):
    m = min(sig.size, buf.size - start)
    if m > 0 and start >= 0:
        buf[start:start + m] += sig[:m]


def noise_burst(dur, rng, lo=200, hi=8000, t60=None, attack=0.001, color="white"):
    n = ns(dur)
    nz = white(n, rng) if color == "white" else pink(n, rng)
    x = bp(nz, lo, hi, 2)
    return x * decay_env(n, t60 or dur, attack)


def sweep_noise(dur, f_pts, q, amp_pts, rng, color="white", mode="bp"):
    n = ns(dur)
    nz = white(n, rng) if color == "white" else pink(n, rng)
    fc = curve(f_pts, n, "exp")
    return svf(nz, fc, q, mode) * curve(amp_pts, n)


def thud(f0, f1, dur, rng, click=0.2, tau=0.04):
    n = ns(dur)
    t = tvec(n)
    fr = f1 + (f0 - f1) * np.exp(-t / tau)
    x = np.sin(phase(fr, n)) * decay_env(n, dur, 0.001)
    k = ns(0.006)
    x[:k] += lp(white(k, rng), 3000) * click * np.exp(-np.arange(k) / (k * 0.3))
    return x


def grains(dur, rate, rng, lo=1500, hi=6000, glen=(0.002, 0.008), amp_curve=None):
    """Crackly granular noise (paper, fire): many tiny filtered noise grains."""
    n = ns(dur + glen[1])
    out = np.zeros(n)
    count = int(dur * rate)
    for _ in range(count):
        tt = rng.uniform(0, dur)
        g = ns(rng.uniform(*glen))
        if g < 4:
            continue
        gr = white(g, rng) * np.hanning(g)
        a = rng.uniform(0.2, 1.0) ** 2
        if amp_curve is not None:
            a *= float(np.interp(tt / dur, np.linspace(0, 1, len(amp_curve)), amp_curve))
        place(out, gr * a, ns(tt))
    return bp(out, lo, hi, 2)


def pop(rng, f=1200.0, dur=0.02):
    n = ns(dur)
    t = tvec(n)
    x = np.sin(2 * np.pi * f * t * (1 - 0.3 * t / dur)) * np.exp(-t / (dur * 0.2))
    x[: ns(0.0008)] += white(ns(0.0008), rng) * 0.6
    return x


# ───────────────────────────── Stardust Fighters additions: brass, strings, synths ─────────────────────────────
def horn(f, dur, vel, rng, attack=0.07, release=0.4, bright=1.0, vib=0.0028, voices=3):
    """French-horn section: detuned saws through a steep, velocity-opened low-pass. Round, dark, noble."""
    n = ns(dur + release + 0.05)
    t = tvec(n)
    env = adsr(n, attack, 0.5, 0.82, release, dur)
    scoop = 2 ** (-0.4 * np.exp(-t / 0.05) / 12)
    fenv = np.minimum(1.0, t / max(attack * 1.4, 1e-3)) * (0.75 + 0.25 * np.exp(-np.maximum(t - attack, 0) / 0.5))
    out = np.zeros((2, n))
    for c in range(2):
        vd = vib * (1 - np.exp(-np.maximum(t - 0.3, 0) / 0.4)) * np.sin(2 * np.pi * (4.9 + 0.3 * c) * t + rng.uniform(0, 6.28))
        acc = np.zeros(n)
        for v in range(voices):
            cents = ((v / max(voices - 1, 1)) - 0.5) * 12 + rng.normal(0, 1.5) + (c - 0.5) * 3
            acc += saw(f * scoop * (1 + vd) * 2 ** (cents / 1200), n, rng.uniform())
        acc = acc / math.sqrt(voices) + 0.5 * np.sin(phase(f * scoop * (1 + vd), n))
        fc = np.minimum(f * (1.1 + 2.8 * vel * bright * fenv) + 220, 6000)
        y = svf(svf(acc, fc, 0.6, "lp"), fc * 1.3, 0.6, "lp")
        out[c] = sat(y * 1.1, 1.3)
    return out * env * vel * 0.5


def trumpet(f, dur, vel, rng, release=0.16, bright=1.0, vib=0.0035):
    """Trumpet section: brighter, faster bite, a little growl at forte."""
    n = ns(dur + release + 0.03)
    t = tvec(n)
    scoop = 2 ** (-0.7 * np.exp(-t / 0.03) / 12)
    env = adsr(n, 0.014, 0.25, 0.78, release, dur)
    fenv = np.minimum(1.0, t / 0.03) * (0.55 + 0.45 * np.exp(-np.maximum(t - 0.03, 0) / 0.3))
    out = np.zeros((2, n))
    for c in range(2):
        vd = vib * (1 - np.exp(-np.maximum(t - 0.2, 0) / 0.3)) * np.sin(2 * np.pi * (5.4 + 0.2 * c) * t + rng.uniform(0, 6.28))
        acc = np.zeros(n)
        for v in range(3):
            cents = (v - 1) * 6 + rng.normal(0, 1.5) + (c - 0.5) * 4
            acc += saw(f * scoop * (1 + vd) * 2 ** (cents / 1200), n, rng.uniform())
        fc = np.minimum(f * (1.6 + 8.0 * vel * bright * fenv) + 400, 14000)
        y = svf(acc / 1.8, fc, 0.9, "lp")
        out[c] = sat(y * (1.2 + 0.8 * vel), 2.0)
    return out * env * vel * 0.38


def trombone(f, dur, vel, rng, release=0.25, bright=1.0):
    """Low brass (trombones + tuba): heavy, buzzy when loud."""
    n = ns(dur + release + 0.04)
    t = tvec(n)
    scoop = 2 ** (-0.5 * np.exp(-t / 0.04) / 12)
    env = adsr(n, 0.025, 0.35, 0.8, release, dur)
    fenv = np.minimum(1.0, t / 0.05) * (0.6 + 0.4 * np.exp(-np.maximum(t - 0.05, 0) / 0.35))
    out = np.zeros((2, n))
    for c in range(2):
        acc = np.zeros(n)
        for v in range(3):
            cents = (v - 1) * 7 + rng.normal(0, 1.5) + (c - 0.5) * 4
            acc += saw(f * scoop * 2 ** (cents / 1200), n, rng.uniform())
        acc += 0.6 * saw(f * 0.5 * scoop, n, rng.uniform())
        fc = np.minimum(f * (1.3 + 6.0 * vel * bright * fenv) + 150, 7000)
        y = svf(acc / 2.0, fc, 0.8, "lp")
        out[c] = sat(y * (1.3 + vel), 2.2)
    return out * env * vel * 0.42


def trem_strings(f, dur, vel, rng, rate=12.5, depth=0.55, attack=0.1, release=0.45, cutoff=3400.0):
    """Bowed tremolo: string ensemble with fast irregular bow-change amplitude flutter."""
    s = strings(f, dur, vel, rng, attack=attack, release=release, cutoff=cutoff, voices=4, detune=10.0, vib=0.002)
    n = s.shape[1]
    t = tvec(n)
    out = np.zeros_like(s)
    for c in range(2):
        r = rate * (1 + 0.06 * smooth_noise(n, 2.0, rng))
        am = 1 - depth * (0.5 + 0.5 * np.sin(phase(r, n) + rng.uniform(0, 6.28))) ** 2
        out[c] = s[c] * am
    return out * 1.15


def synth_pulse(f, dur, vel, rng, cutoff=2200.0, decay=0.11, res=1.4, gate_len=None, sub=0.35, width=0.012):
    """Sequencer pluck: two detuned saws + square sub, resonant low-pass envelope. Stereo-detuned."""
    g = dur if gate_len is None else min(dur, gate_len)
    n = ns(g + 0.15)
    t = tvec(n)
    env = adsr(n, 0.002, decay * 1.6, 0.3, 0.07, g)
    fc = 90 + f * 1.2 + cutoff * vel * np.exp(-t / decay)
    out = np.zeros((2, n))
    for c in range(2):
        d = width * (1 if c else -1)
        x = 0.55 * saw(f * (1 + d), n, rng.uniform()) + 0.45 * saw(f * (1 - d * 0.5), n, rng.uniform())
        x += sub * pulse(f * 0.5, n, 0.5, rng.uniform())
        out[c] = svf(x, fc, res, "lp")
    return out * env * vel * 0.5


def synth_bass(f, dur, vel, rng, cutoff=900.0, decay=0.14, drive=1.6):
    n = ns(dur + 0.1)
    t = tvec(n)
    x = 0.6 * saw(f, n, rng.uniform()) + 0.35 * saw(f * 1.006, n, rng.uniform()) + 0.9 * np.sin(phase(f, n))
    fc = 70 + f * 1.5 + cutoff * vel * np.exp(-t / decay)
    y = svf(x, fc, 1.1, "lp")
    env = adsr(n, 0.003, 0.3, 0.6, 0.06, dur)
    return sat(y * env * 0.8, drive) * vel


def synth_pad(f, dur, vel, rng, attack=1.2, release=1.8, cutoff=1600.0, voices=5, detune=16.0, sweep=0.35):
    """Wide analogue pad: detuned saws, slow filter breathing. The electronic half of the score."""
    n = ns(dur + release + 0.05)
    t = tvec(n)
    env = adsr(n, attack, 1.0, 0.9, release, dur)
    out = np.zeros((2, n))
    for c in range(2):
        acc = np.zeros(n)
        for v in range(voices):
            cents = ((v / max(voices - 1, 1)) - 0.5) * 2 * detune + rng.normal(0, 3) + (c - 0.5) * 5
            acc += saw(f * 2 ** (cents / 1200), n, rng.uniform())
        acc /= math.sqrt(voices)
        lfo = 1 + sweep * np.sin(2 * np.pi * 0.11 * t + rng.uniform(0, 6.28) + c * 0.9)
        out[c] = svf(acc, np.minimum(cutoff * lfo * (0.5 + 0.5 * env), 12000), 0.8, "lp")
    return out * env * vel * 0.3


def anvil(vel, rng, f=380.0, T=0.9):
    """Struck steel plate / hull: inharmonic modes, the 'naval' metal accent in the percussion."""
    n = ns(T * 1.05)
    t = tvec(n)
    x = np.zeros(n)
    for r, a, d in [(1.0, 1.0, 1.0), (2.32, 0.6, 0.55), (3.17, 0.35, 0.4), (4.25, 0.45, 0.3), (5.9, 0.25, 0.2),
                    (7.13, 0.18, 0.12), (8.92, 0.12, 0.08)]:
        fr = f * r * rng.uniform(0.995, 1.005)
        if fr < 16000:
            x += a * np.sin(2 * np.pi * fr * t + rng.uniform(0, 6.28)) * np.exp(-LN1000 * t / (T * d))
    k = ns(0.004)
    x[:k] += hp(white(k, rng), 2000) * 1.2 * np.exp(-np.arange(k) / (k * 0.3))
    return fade(x, 0.0005, 0.03) * vel / 2.0


def boom(vel, rng, f0=72.0, f1=30.0, T=2.2, noise=0.5):
    """Cinematic low hit: pitched-down sine thump + dark noise bloom."""
    n = ns(T)
    t = tvec(n)
    fr = f1 + (f0 - f1) * np.exp(-t / 0.09)
    x = np.sin(phase(fr, n)) * decay_env(n, T, 0.002)
    nz = lp(white(n, rng), 600, 2) * decay_env(n, T * 0.35, 0.002) * noise
    k = ns(0.006)
    x[:k] += lp(white(k, rng), 4000) * 0.4 * np.exp(-np.arange(k) / (k * 0.3))
    return sat(x + nz, 1.6) * vel


__all__ = [k for k in dir() if not k.startswith("__")]
