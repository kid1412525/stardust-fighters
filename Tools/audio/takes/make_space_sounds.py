#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""星屑ファイターズの効果音 別テイク10個を、計算だけで作る。録音素材は使わない。

使い方:  python3 make_space_sounds.py [書き出し先のフォルダ]   （省くとこのファイルと同じ場所）
必要な物: Python 3.9以上 と numpy
結果:    explode_huge / breakup / warp_in / catapult / torpedo_launch の _2 と _3 .wav
         （44.1kHz 16bit モノラル、最大音量 -3dB）
         sounds_list.md（一覧）、sounds_preview.wav と sounds_preview.txt（全部をつないだ試聴用と順番）
乱数の種は固定なので、何度実行しても同じ音になる。

考え方（どの音も、物の動きを時刻つきの出来事に分けて、出来事ごとに鳴る物を計算する）
  爆発   : 衝撃波の一撃 ＋ 高さごとに減り方の違う轟音 ＋ 下がっていく重低音 ＋ 破片 ＋ 広い余韻
  鉄     : 整数倍にならない響きの集まり。力がかかると響きの高さがずれていく
  きしみ : 「引っかかって、ためて、滑る」の繰り返し。長くためた時ほど大きく滑る。間隔は不ぞろい
  裂ける : 小さな割れが次々に走り、だんだん混み合って、最後に大きく折れる
  蒸気、推進器: 乱れた流れの雑音。高さごとに別々に揺れる
  重低音 : 小さいスピーカーでも分かるように、必ず倍音（90〜450Hz）を足す
"""
import os
import sys
import wave

import numpy as np

SR = 44100
PEAK_DB = -3.0
TAU = 2 * np.pi


# ------------------------------------------------------------------ 道具
def tm(sec):
    return np.arange(int(round(sec * SR))) / SR


def add(y, x, t, g=1.0):
    """時刻 t 秒から x を足す。はみ出した分は捨てる。"""
    i = int(round(t * SR))
    m = min(len(x), len(y) - i)
    if m > 0:
        y[i:i + m] += g * x[:m]


def close(x, part=.2):
    """終わりの part の割合を、なめらかに0まで下げる。途中で切れた「ぷつっ」を防ぐ。"""
    k = int(len(x) * part)
    x[-k:] *= np.cos(np.linspace(0, np.pi / 2, k)) ** 2
    return x


def fast(n):
    return 1 << int(np.ceil(np.log2(n)))


def band(x, lo=None, hi=None, order=2):
    """なだらかな帯域フィルター。"""
    n = len(x)
    m = fast(n + SR // 4)
    f = np.fft.rfftfreq(m, 1 / SR)
    h = np.ones_like(f)
    if lo:
        r = (np.maximum(f, 1e-6) / lo) ** (2 * order)
        h *= np.sqrt(r / (1 + r))
    if hi:
        h /= np.sqrt(1 + (f / hi) ** (2 * order))
    return np.fft.irfft(np.fft.rfft(x, m) * h, m)[:n]


def convolve(x, h):
    m = fast(len(x) + len(h))
    return np.fft.irfft(np.fft.rfft(x, m) * np.fft.rfft(h, m), m)[:len(x)]


def curve(t, pts):
    """(時刻, 値) を滑らかにつないだ曲線。"""
    ts, vs = [p[0] for p in pts], [p[1] for p in pts]
    y = np.where(t < ts[0], vs[0], vs[-1]).astype(float)
    for a, b, va, vb in zip(ts, ts[1:], vs, vs[1:]):
        m = (t >= a) & (t < b)
        u = (t[m] - a) / (b - a)
        y[m] = va + (vb - va) * u * u * (3 - 2 * u)
    return y


def wander(rng, n, hz, depth):
    """平均1の、ゆっくりした不規則な揺れ。"""
    k = max(4, int(n / SR * hz) + 4)
    v = np.exp(depth * rng.standard_normal(k))
    p = np.arange(n) / n * (k - 1)
    i = p.astype(int)
    u = p - i
    return (v[i] + (v[i + 1] - v[i]) * u * u * (3 - 2 * u)) / v.mean()


def loud(x, ms=30):
    """短い時間ごとの大きさの、いちばん大きい所。"""
    k = int(ms * SR / 1000)
    c = np.cumsum(np.concatenate([[0], x * x]))
    return float(np.sqrt(np.max(c[k:] - c[:-k]) / k)) if len(x) > k else float(np.std(x))


def lv(x, g):
    """大きさをそろえてから g 倍する。層の重ね方を、この数字だけで決められるようにする。"""
    return x * g / (loud(x) + 1e-12)


def sat(x, k):
    """飛び出た山を丸める。k が大きいほど強くつぶれて、倍音が増える。"""
    return np.tanh(k * x / (np.max(np.abs(x)) + 1e-12)) / np.tanh(k)


def rush(rng, t, env, lo=26.0, hi=14000.0, turb=.3, rate=9.0):
    """乱れた流れの雑音。半オクターブずつに分け、env(高さ, t) の強さで鳴らして足す。"""
    n = len(t)
    m = fast(n)
    w = np.fft.rfft(rng.standard_normal(m))
    lf = np.log2(np.maximum(np.fft.rfftfreq(m, 1 / SR), 1e-3))
    y = np.zeros(n)
    fc = lo
    while fc <= hi:
        b = np.fft.irfft(w * np.cos(np.pi / 2 * np.clip(np.abs(lf - np.log2(fc)) / .5, 0, 1)), m)[:n]
        y += b / b.std() * env(fc, t) * wander(rng, n, rate * (fc / 200) ** .35, turb)
        fc *= 2 ** .5
    return y


def hall(rng, x, low, high, wet, dark=2500.0, pre=.018):
    """広い空間の余韻。low, high は低い音と高い音が消えるまでの秒数。"""
    t = tm(min(len(x) / SR, low * 1.1))

    def env(fc, t):
        rt = high + (low - high) / (1 + (fc / 350) ** 1.1)
        return np.exp(-6.9 * t / rt) * (1 - np.exp(-t / .03)) / (1 + (fc / dark) ** 1.5)
    h = np.concatenate([np.zeros(int(pre * SR)), rush(rng, t, env, 32, 9000, .25)])
    r = convolve(x, h)
    return x + r * wet * loud(x) / (loud(r) + 1e-12)


def small_speaker(x, g):
    """重低音から倍音を作って足す。"""
    s = band(x, 28, 105, 3)
    s = s / (np.max(np.abs(s)) + 1e-12)
    h = band(np.tanh(4 * s + .8) - np.tanh(.8), 95, 420, 2)
    return x + h * g * loud(s) * np.max(np.abs(band(x, 28, 105, 3))) / (loud(h) + 1e-12)


# ------------------------------------------------------------------ 鳴る物
def shock(ms, sec=None):
    """衝撃波。一瞬で上がり、ゆるく負に振れて戻る。ms が長いほど大きな爆発。"""
    T = ms / 1000
    t = tm(sec or 7 * T)
    y = (1 - t / T) * np.exp(-1.2 * t / T)
    k = max(3, int(.00016 * SR))
    y[:k] *= np.linspace(0, 1, k)
    return y


def crack(rng, ms=2.2, echoes=9, spread=.07):
    """鋭い一撃と、まわりの物から跳ね返ってくる細かい反射。"""
    y = np.zeros(int((spread + .12) * SR))
    add(y, shock(ms), 0, 1.0)
    add(y, shock(ms * 3.3), .0006, .8)
    for _ in range(echoes):
        d = rng.uniform(.004, spread)
        add(y, band(shock(ms * rng.uniform(.6, 2)), None, 6500 * np.exp(-d / .04)), d,
            rng.choice((-1, 1)) * .55 * np.exp(-d / .03))
    return y


def deep(f0, f1, fall, tau, drive=2.6):
    """腹に響く重低音。高さが f0 から f1 へ下がる。"""
    t = tm(min(5.0, 7 * tau))
    y = np.sin(TAU * np.cumsum(f1 + (f0 - f1) * np.exp(-t / fall)) / SR) * (1 - np.exp(-t / .003)) * np.exp(-t / tau)
    return close(np.tanh(drive * y) / np.tanh(drive))


def boom(rng, size=1.0, bright=1.0, sec=None):
    """爆発1つ。轟音、重低音、一撃を重ねる。size は大きさ（低音の長さ）。"""
    t = tm(sec or min(5.0, 3.6 * size + .6))

    def env(fc, t):
        tau = max(.05, .95 * size * (fc / 50) ** -.48)
        g = (fc / 60) ** -.2 * (bright if fc > 900 else 1) / (1 + (fc / 5200) ** 2)
        return g * (1 - np.exp(-t / (.0005 + .1 / fc))) * (.78 * np.exp(-t / (.3 * tau)) + .22 * np.exp(-t / (1.25 * tau)))
    body = sat(rush(rng, t, env, turb=.32, rate=11), 2.4)
    y = lv(body, 1.0)
    add(y, lv(deep(92, 33 / size ** .3, .07 * size, .38 * size), .95), .002)
    c = crack(rng, 2.0 * size ** .4)
    add(y, c / np.max(np.abs(c)), 0, 2.6 * (.4 + .6 * bright))
    return close(y, .25)


def plate_modes(rng, base, count, dens, tau, damp, tilt=.35):
    """鉄の板や骨組みの響き。高さは整数倍にならず、上ほど混み合う。"""
    k = np.arange(count)
    f = base * (1 + dens * k) ** 1.18 * np.exp(.045 * rng.standard_normal(count))
    ok = f < 9000
    f = f[ok]
    ta = tau * (f / base) ** -damp * rng.uniform(.6, 1.3, len(f))
    g = (f / base) ** -tilt * np.exp(.55 * rng.standard_normal(len(f)))
    return f, ta, g


def struck(rng, modes, touch_ms, sec, sag=.012):
    """響きの集まりを一度叩く。touch_ms は触れている時間で、長いほど鈍い。強く叩くほど出だしの高さがずれる。"""
    t = tm(sec)
    y = np.zeros(len(t))
    for f, tau, g in zip(*modes):
        x = 2 * f * touch_ms / 1000
        w = .25 / (1 + x) + .75 / (1 + x * x)
        d = 1 + sag * np.exp(-t / .05)
        y += g * w * np.exp(-t / tau) * np.sin(TAU * f * np.cumsum(d) / SR + rng.uniform(0, .6))
    k = max(4, int(.3 * touch_ms * SR / 1000))
    y[:k] *= np.linspace(0, 1, k)
    return close(y)


def driven(force, modes, bend):
    """響きの集まりに力の列 force を通す。bend(曲線)で響きの高さがずれていく。"""
    n = len(force)
    t = np.arange(n) / SR
    y = np.zeros(n)
    turn = np.cumsum(bend) / SR
    for i, (f, tau, g) in enumerate(zip(*modes)):
        tau = max(tau, t[-1] / 600)
        ph = TAU * f * (turn if i % 3 else .6 * turn + .4 * t)     # ずれ方は響きごとに少し違う
        z = np.cumsum(force * np.exp(-1j * ph + t / tau)) * np.exp(1j * ph - t / tau)
        y += g * z.imag
    return y


def slip_force(rng, t, rate, press, rough=.16, width=.0011):
    """きしみの元の力。引っかかって、ためて、滑る。長くためた時ほど大きく滑る。"""
    n = len(t)
    y = np.zeros(n + 2000)
    mean = 1.0
    i = 0
    while i < n:
        r = max(6.0, rate[i])
        mean += .25 * (1 - mean) + .1 * rng.standard_normal()        # 間隔はゆっくりも、1回ごとにも揺れる
        gap = max(.35, mean) * np.exp(rough * rng.standard_normal())
        if rng.random() < .07:
            gap *= rng.uniform(1.6, 2.6)                             # ときどき強く引っかかる
        i += max(8, int(SR / r * gap))
        if i >= n:
            break
        a = press[i] * gap ** 1.3
        m = max(6, int(width * rng.uniform(.5, 1.6) * SR))
        y[i:i + m] += a * np.sin(np.pi * np.arange(m) / m) ** 2 / m
        for _ in range(rng.integers(0, 4)):                          # 滑る間の細かい引っかかり
            j = i + int(rng.exponential(.0035) * SR)
            if j < n:
                y[j] += .22 * a * rng.standard_normal() / 6
    return y[:n]


def groan(rng, t, rate, press, base, bend, count=34, tau=.16):
    """大きな鉄の骨組みのきしみ。"""
    fo = slip_force(rng, t, rate, press)
    y = driven(fo, plate_modes(rng, base, count, .62, tau, .55, .1), bend)
    drag = rush(rng, t, lambda fc, t: np.exp(-(np.log2(fc / 420) / 1.6) ** 2), 60, 6000, .5, 24)
    e = band(np.abs(y), None, 45, 1)
    return y / loud(y) + .16 * drag * np.maximum(e, 0) / (np.max(e) + 1e-12)


def ripping(rng, t, rate, amp, modes, bend, heavy=1.0):
    """鉄が裂ける。小さな割れの列で、板と骨組みを鳴らす。"""
    n = len(t)
    fo = np.zeros(n)
    burst = wander(rng, n, 13, .9)                                   # 割れは、ひとかたまりずつ走る
    k = np.nonzero(rng.random(n) < np.clip(rate * burst / SR, 0, .5))[0]
    fo[k] = amp[k] * np.minimum(6, np.exp(heavy * rng.standard_normal(len(k)))) * rng.choice((-1, 1), len(k), p=(.3, .7))
    dry = band(fo, 140, 3800, 1)
    y = driven(band(fo, None, 5200, 1), modes, bend)
    return y / loud(y) + .5 * dry / (loud(dry) + 1e-12)


def shards(rng, y, t0, span, count, base=(260, 1500), g=.3, late=2.4):
    """吹き飛んだ鉄片が、ばらばらにぶつかる。大きい物ほど低く、長く響く。"""
    for _ in range(count):
        u = rng.random()
        b = base[0] * (base[1] / base[0]) ** u
        d = span * rng.beta(1.3, 2.6)
        m = plate_modes(rng, b, 11, .8, .11 * (base[0] / b) ** .5, .7, .2)
        x = band(struck(rng, m, rng.uniform(.25, .9), .5), None, 5200 * np.exp(-d / 2.5), 1)
        a = g * min(2.2, rng.lognormal(-.2, .6)) * np.exp(-late * d / span) * min(1, 1.7 * (1 - d / span)) * (1 - .45 * u)
        x = x / (np.max(np.abs(x)) + 1e-12)
        add(y, x, t0 + d, a)
        if rng.random() < .5:                                        # 跳ねて、もう一度当たる
            add(y, x, t0 + d + rng.uniform(.05, .19), .4 * a)


def gravel(rng, t, rate, fc=1500.0):
    """細かいかけらの雨。"""
    y = np.zeros(len(t) + 3000)
    for i in np.nonzero(rng.random(len(t)) < rate / SR)[0]:
        f = min(7000, fc * np.exp(.7 * rng.standard_normal()))
        u = np.arange(int(5 / f * SR) + 4) / SR
        y[i:i + len(u)] += min(4, np.exp(rng.standard_normal())) * np.sin(TAU * f * u + rng.uniform(0, 6)) * np.exp(-u * f / 1.1) * np.minimum(1, u * f * 2)
    return y[:len(t)] * (rate / np.max(rate)) ** .7                  # まばらになるほど、弱く遠くなる


# ------------------------------------------------------------------ 1. 戦艦の爆沈
def explode_huge(v):
    rng = np.random.default_rng(6100 + v)
    sec = {2: 5.0, 3: 5.2}[v]
    t = tm(sec)
    y = np.zeros(len(t))
    if v == 2:                                                       # 一撃で全部が吹き飛び、遅れて弾薬庫が腹の底で鳴る
        blasts = [(0, 1.0, 1.15, 1.0, None), (.062, .5, .8, .5, 1500), (1.42, .5, .95, .35, 420), (2.35, .2, .8, .2, 220)]
        deb, gr = (.45, 2.6, 26, (190, 1300), .42), [(0, 0), (.25, 0), (.8, 260), (2.0, 90), (3.6, 0)]
        rt, wet = (5.2, 1.1), .42
        roll = [(0, .2), (.5, .9), (1.5, 1), (3.0, .55), (5.0, .1)]
    else:                                                            # 小さく裂け、間をおいて本体が爆ぜ、誘爆が転がっていく
        blasts = [(0, .56, .4, 1.25, None), (.105, .34, .35, .9, 5000), (.255, 1.0, 1.3, .8, None),
                  (.69, .56, .6, .75, 2600), (.93, .36, .5, .6, 1500), (1.72, .4, .85, .4, 600), (2.6, .2, .8, .3, 300)]
        deb, gr = (.32, 3.3, 34, (130, 900), .5), [(0, 0), (.3, 60), (.6, 330), (1.2, 160), (1.8, 210), (3.2, 40), (4.2, 0)]
        rt, wet = (3.9, .8), .34
        roll = [(0, 0), (.3, .6), (.9, 1), (1.7, .8), (2.5, .9), (4.0, .3), (5.2, .05)]
    for t0, g, size, bright, dull in blasts:
        b = boom(rng, size, bright)
        add(y, band(b, None, dull, 1) if dull else b, t0, g)
    d = np.zeros(len(t))
    shards(rng, d, *deb[:4], deb[4])
    d += lv(gravel(rng, t, curve(t, gr), 1300 if v == 2 else 1000), .1)
    y += d
    y = hall(rng, y, *rt, wet, 1800)
    y += lv(rush(rng, t, lambda fc, t: (fc / 40) ** -.75 * curve(t, roll), 26, 420, .75, 3.2), .24)   # 遠くで転がる轟き
    return small_speaker(y, .6), sec, 2.3, 2.3, 34


# ------------------------------------------------------------------ 2. 艦体が折れる
def snap(rng, size=1.0):
    """骨組みが折れる一瞬。割れ、板の響き、重い揺れ。"""
    y = np.zeros(int(2.2 * SR))
    c = crack(rng, 1.3, 12, .05)
    add(y, c / np.max(np.abs(c)), 0, 1.5)
    add(y, lv(struck(rng, plate_modes(rng, 74 / size, 44, .55, .42, .62, .12), .7, 2.0, .03), .75), .001)
    add(y, lv(deep(82, 41, .06, .2 * size), .75), .003)
    add(y, lv(boom(rng, .4 * size, .5, 1.2), .5), .002)
    return close(y)


def breakup(v):
    rng = np.random.default_rng(6200 + v)
    sec = {2: 5.0, 3: 5.0}[v]
    t = tm(sec)
    y = np.zeros(len(t))
    if v == 2:                                                       # ゆっくり曲がって、割れが混み合い、折れて、引きちぎれる
        g1 = groan(rng, t, curve(t, [(0, 24), (.5, 41), (1.0, 33), (1.7, 72), (2.05, 96), (2.2, 40)]),
                   curve(t, [(0, .25), (.35, .8), (.75, .35), (1.1, .75), (1.95, 1.2), (2.12, 1.2), (2.22, 0)]), 68,
                   curve(t, [(0, .94), (1.0, 1.0), (2.1, 1.22), (2.3, .9)]))
        g2 = groan(rng, t, curve(t, [(2.3, 88), (2.9, 58), (3.5, 66), (4.2, 34), (5, 19)]),
                   curve(t, [(2.35, 0), (2.7, .9), (3.1, .45), (3.45, .8), (4.1, .5), (4.8, .1)]), 53,
                   curve(t, [(2.3, 1.16), (3.4, .98), (5, .84)]), 40, .22)
        rate = curve(t, [(0, 2), (.8, 6), (1.5, 26), (2.08, 190), (2.2, 330), (2.7, 420), (3.1, 160), (3.35, 230), (3.8, 20), (4.6, 0)])
        amp = curve(t, [(0, .6), (1.6, .6), (2.1, 1), (3.2, .9), (3.8, .5), (4.6, .2)])
        rip = ripping(rng, t, rate, amp, plate_modes(rng, 150, 30, .6, .06, .5, .1),
                      curve(t, [(0, 1), (2.1, 1.1), (2.7, 1.3), (3.2, 1.0), (3.4, 1.18), (4, .9)]))
        y += .62 * g1 + .6 * g2 + .32 * rip
        y *= np.interp(t, [1.93, 2.06, 2.119, 2.12], [1, .28, .22, 1])   # 折れる直前、一瞬だけ張りつめて静まる
        for t0, size, g in [(.42, .35, .22), (1.18, .4, .3), (1.62, .35, .34), (2.12, 1.25, 1.5), (3.33, .8, .55)]:
            add(y, snap(rng, size), t0, g)
        shards(rng, y, 2.5, 2.2, 16, (150, 800), .34)
        rt, wet = (2.5, .9), .36
    else:                                                            # いきなり折れ、支えが順に持っていかれ、最後にもう一度大きく裂ける
        g1 = groan(rng, t, curve(t, [(.2, 64), (.75, 47), (1.25, 108), (1.5, 82), (1.75, 40)]),
                   curve(t, [(.22, 0), (.45, .8), (.9, .5), (1.3, 1.1), (1.62, .6), (1.8, 0)]), 81,
                   curve(t, [(.2, .92), (1.35, 1.25), (1.8, 1.0)]), 30, .12)
        g2 = groan(rng, t, curve(t, [(1.9, 21), (2.5, 34), (3.1, 29), (3.55, 61), (3.7, 25), (5, 15)]),
                   curve(t, [(1.85, 0), (2.2, .8), (2.7, 1.1), (3.0, .6), (3.55, 1.25), (3.68, .35), (4.3, .45), (4.8, .1)]), 47,
                   curve(t, [(1.9, 1.05), (2.8, .93), (3.6, 1.14), (5, .8)]), 44, .27)
        rate = curve(t, [(0, 260), (.35, 90), (.6, 30), (1.1, 120), (1.55, 360), (1.8, 60), (2.4, 9), (3.2, 40), (3.58, 380), (4.05, 300), (4.35, 30), (4.8, 0)])
        amp = curve(t, [(0, .9), (.5, .5), (1.5, .8), (2, .5), (3.5, .8), (3.7, 1), (4.2, .6), (4.8, .2)])
        rip = ripping(rng, t, rate, amp, plate_modes(rng, 118, 34, .5, .075, .5, .15),
                      curve(t, [(0, 1.2), (.6, .95), (1.5, 1.28), (2, .95), (3.5, 1.08), (4.0, 1.25), (4.6, .85)]), 1.15)
        y += .55 * g1 + .68 * g2 + .32 * rip
        y *= np.interp(t, [3.4, 3.54, 3.599, 3.6], [1, .3, .24, 1])
        for t0, size, g in [(0, .9, 1.1), (.31, .4, .4), (1.02, .45, .33), (1.57, .7, .62), (1.7, .4, .3), (2.74, .4, .3), (3.6, 1.4, 1.5), (3.78, .6, .45)]:
            add(y, snap(rng, size), t0, g)
        shards(rng, y, .5, 1.3, 9, (220, 1100), .26)
        shards(rng, y, 3.85, 1.0, 10, (120, 600), .32)
        rt, wet = (2.1, .75), .3
    y = hall(rng, band(y, None, 5200, 1), *rt, wet, 1700)
    return small_speaker(y, .5), sec, 1.7, 1.7, 36


# ------------------------------------------------------------------ 3. 跳躍して現れる
def warp_in(v):
    rng = np.random.default_rng(6300 + v)
    p = {2: dict(sec=3.1, hit=1.92, shut=.012, gap=0.0, howl=[(0, 95), (1.0, 170), (1.92, 520)], base=58, grow=.62),
         3: dict(sec=3.0, hit=1.72, shut=.03, gap=.085, howl=[(0, 210), (.7, 130), (1.3, 240), (1.64, 760)], base=44, grow=.55)}[v]
    t = tm(p['sec'])
    n = len(t)
    end = p['hit'] - p['gap']
    shut = 1 / (1 + np.exp((t - end) / (p['shut'] / 4)))             # 吸い込みが一瞬で閉じる
    start = np.minimum(1, t / .25) ** 2

    def env(fc, t):                                                  # 高い音ほど遅れて、急に高まる
        g = p['grow'] / (1 + (fc / 700) ** .5) + .1
        return (fc / 90) ** -.42 * np.exp((t - end) / g) / (1 + (fc / 5000) ** 2)
    air = rush(rng, t, env, turb=.3, rate=7)
    # 風が巨大な筒を抜けるうなり。雑音を、幅の広い響きに通して作る
    howl = curve(t, p['howl'])
    force = rng.standard_normal(n) * np.exp((t - end) / .6)
    tube = driven(force, (np.array([1.0, 1.47, 2.31, 3.2]), np.array([.017, .011, .008, .006]), np.array([1, .75, .45, .3])),
                  howl * wander(rng, n, 5, .07))
    # 叩いた鉄の響きを逆さまにする。余韻が集まってきて、一撃になる
    hull = hall(rng, struck(rng, plate_modes(rng, 63 if v == 2 else 92, 46, .4, .34, .35, -.15), .7, end), 1.7, .8, .9)[::-1]
    y = lv(air, .85) + lv(tube, .42)
    add(y, lv(hull * (tm(end) / end) ** 1.2, .2), 0)
    y += lv(np.sin(TAU * np.cumsum(curve(t, [(0, 27), (end, 58)])) / SR) * np.exp((t - end) / .32), .3)
    if v == 3:                                                       # 空間が引っかかりながら縮む。脈が詰まっていく
        beat = np.cumsum(curve(t, [(0, 3.2), (.8, 6), (1.62, 19)])) / SR
        y *= .3 + .7 * (.5 - .5 * np.cos(TAU * beat)) ** 1.4
    y *= shut * start
    tail = np.zeros(n)                                               # 到着: 重い体が空間を押しのけて、止まる
    add(tail, band(boom(rng, .62 if v == 2 else .8, .4, 1.4), None, 1500 if v == 2 else 1000, 1), p['hit'], .85)
    add(tail, lv(struck(rng, plate_modes(rng, p['base'], 36, .5, .5, .6, .3), 2.2, 1.2, .02), .5), p['hit'] + .002)
    if v == 3:
        add(tail, band(boom(rng, .5, .3, 1.2), None, 500, 1), p['hit'] + .17, .5)
    else:
        add(tail, lv(deep(66, 36, .2, .28, 1.8), .45), p['hit'] + .01)
    after = groan(rng, t, np.full(n, 17.0 if v == 2 else 23.0), curve(t, [(p['hit'] + .2, 0), (p['hit'] + .42, 1), (p['hit'] + .95, 0)]), p['base'] * 1.2,
                  curve(t, [(p['hit'], 1.05), (p['sec'], .9)]))
    tail += .13 * after                                              # 艦体が落ち着くきしみ
    y = y + hall(rng, tail, 1.6, .6, .28, 1300)
    return small_speaker(y, .5), p['sec'], 1.7, 2.0, 34


# ------------------------------------------------------------------ 4. 蒸気カタパルト
def steam(rng, t, press, low=1.0, top=3300.0):
    """噴き出す蒸気。圧が高いほど、高い音まで出る。"""
    q = np.clip(press, 0, None)
    return rush(rng, t, lambda fc, t: q ** (1 + .22 * max(0, np.log2(fc / 500))) *
                (np.exp(-(np.log2(fc / top) / 1.7) ** 2) + low * .75 * np.exp(-(np.log2(fc / 170) / 1.3) ** 2)), 40, 12000, .28, 14)


def clunk(rng, base, heavy=1.0, touch=.9):
    """留め金や受け金がかみ合う、重い金属の当たり。"""
    y = lv(struck(rng, plate_modes(rng, base, 26, .7, .085 * heavy, .55, .15), touch, .8), .8)
    add(y, lv(deep(120, 58, .02, .06 * heavy), .7), .001)
    c = crack(rng, .7, 6, .02)
    add(y, c / np.max(np.abs(c)), 0, .8)
    return y


def catapult(v):
    rng = np.random.default_rng(6400 + v)
    p = {2: dict(sec=2.55, go=.07, slam=1.18, sp=[(.07, 0), (.4, .34), (.8, .72), (1.18, 1), (1.2, 0)],
                 st=[(.05, 0), (.085, 1), (.3, .62), (1.16, .5), (1.2, .85), (1.45, .4), (2.4, 0)], rail=46, base=88),
         3: dict(sec=2.6, go=.36, slam=1.27, sp=[(.36, 0), (.6, .5), (.95, .85), (1.27, 1), (1.29, 0)],
                 st=[(.0, .12), (.3, .2), (.345, .2), (.38, 1.1), (.55, .75), (1.25, .45), (1.3, .3), (1.42, .9), (1.6, .35), (1.72, .7), (1.95, .25), (2.5, 0)],
                 rail=61, base=71)}[v]
    t = tm(p['sec'])
    n = len(t)
    y = np.zeros(n)
    sp = curve(t, p['sp'])
    pr = np.interp(t, *zip(*p['st'])) if v == 2 else curve(t, p['st'])
    y += lv(steam(rng, t, band(pr, None, 60, 1), 1.0 if v == 2 else 1.3, 3000 if v == 2 else 2300), .42)
    # 滑走台が溝を走る。継ぎ目を踏む間隔が、速さとともに詰まる
    fo = np.zeros(n)
    k = np.nonzero(np.diff(np.floor(np.cumsum(sp * p['rail']) / SR)) > 0)[0]
    fo[k] = sp[k] * np.exp(.35 * rng.standard_normal(len(k)))
    j = np.nonzero(rng.random(n) < 420 * sp / SR)[0]
    fo[j] += .3 * sp[j] * rng.standard_normal(len(j)) * np.exp(.5 * rng.standard_normal(len(j)))
    run = driven(band(fo, None, 2600, 1), plate_modes(rng, 96 if v == 2 else 128, 30, .6, .028, .4, .15), (1 + .12 * sp) * wander(rng, n, 14, .05))
    y += lv(run, .5)
    y += lv(rush(rng, t, lambda fc, t: (fc / 60) ** -.55 * sp ** (1.2 + .25 * np.log2(fc / 30)), 30, 2500, .35, 16), .62)  # 甲板ごと揺れる低い唸り
    for t0, b, h, g in ([(0, 210, 1, .55), (.045, 96, 1.6, .7)] if v == 2 else
                        [(0, 260, .8, .45), (.13, 180, 1, .4), (.345, 84, 1.8, .85)]):
        add(y, clunk(rng, b, h), t0, g)
    if v == 3:                                                       # 射出の前に、索が張りつめる
        y += .16 * groan(rng, t, curve(t, [(.05, 42), (.33, 95)]), curve(t, [(.03, 0), (.12, .7), (.32, 1), (.35, 0)]), 150,
                         curve(t, [(0, .9), (.35, 1.2)]), 26, .06)
    # 終点で受け止められる
    s = np.zeros(int(1.4 * SR))
    add(s, lv(struck(rng, plate_modes(rng, p['base'], 40, .55, .24, .55, .2), 1.0, 1.3, .02), .85), 0)
    add(s, lv(deep(86, 37, .05, .2), .95), .001)
    add(s, boom(rng, .32, .55, .9), 0, .55)
    add(y, s, p['slam'], 1.0)
    if v == 3:
        add(y, clunk(rng, 104, 1.5), p['slam'] + .115, .5)           # 反動で一度跳ね返る
        add(y, clunk(rng, 142, 1.2), p['slam'] + .235, .28)
    else:
        add(y, clunk(rng, 124, 1.3), p['slam'] + .29, .3)
    # 飛び出した機体が遠ざかる
    away = np.maximum(0, t - p['slam'])
    y += lv(rush(rng, t, lambda fc, t: (away > 0) * (1 - np.exp(-away / .05)) * np.exp(-away / .42) *
                 np.exp(-(np.log2(fc / (190 + 420 * np.exp(-away / .16))) / 1.25) ** 2), 40, 6000, .3, 20), .36)
    y = hall(rng, y, 1.7, .55, .3, 1900)
    return small_speaker(y, .5), p['sec'], 1.7, 1.2, 34


# ------------------------------------------------------------------ 5. 魚雷の発射
def motor(rng, t, on, size, fade):
    """推進器の噴射。点火で吹き上がり、遠ざかるほど高い音から消える。"""
    u = np.maximum(0, t - on)
    live = (t >= on) * (1 - np.exp(-u / .012)) * (1 + .9 * np.exp(-u / .09))

    def env(fc, t):
        far = 1 / (1 + (fc / (5200 * np.exp(-u / (.5 * fade)) + 260)) ** 1.6)
        return live * np.exp(-u / fade) * far * (fc / 110) ** -.33 / (1 + (55 / fc) ** 3)
    y = sat(rush(rng, t, env, 30, 11000, .3, 22), 2.0)
    k = np.nonzero(rng.random(len(t)) < 170 * live / SR)[0]          # 濃い噴射に混じる、ばりばりという小さな衝撃波
    c = np.zeros(len(t))
    for i in k:
        add(c, shock(rng.uniform(.5, 1.8) * size), i / SR, min(5, rng.lognormal(0, .8)) * np.exp(-u[i] / (.7 * fade)))
    return lv(y, 1.0) + lv(band(c, 90, 3800, 1), .42)


def torpedo_launch(v):
    rng = np.random.default_rng(6500 + v)
    p = {2: dict(sec=2.15, eject=.075, on=.44, fade=.72, base=112),
         3: dict(sec=2.2, eject=.03, on=.72, fade=.6, base=83)}[v]
    t = tm(p['sec'])
    n = len(t)
    y = np.zeros(n)
    for t0, b, h, g in ([(0, 230, .9, .55), (.07, p['base'], 1.7, .8), (.165, 310, .7, .22)] if v == 2 else
                        [(0, p['base'], 2.0, .95), (.21, 270, .8, .26), (.262, 190, .9, .2)]):
        add(y, clunk(rng, b, h), t0, g)
    # 圧縮した気体で、重い筒が押し出される
    e = np.maximum(0, t - p['eject'])
    push = (t >= p['eject']) * (1 - np.exp(-e / .008)) * np.exp(-e / (.085 if v == 2 else .15))
    y += lv(steam(rng, t, push, 2.2, 1500), .5)
    add(y, lv(deep(105 if v == 2 else 84, 44, .05, .1 if v == 2 else .17), .75), p['eject'])
    if v == 3:                                                       # 一度咳きこんで消え、二度目で本点火する
        add(y, band(boom(rng, .16, .9, .4), 60, 2600, 1), .5, .34)
        y += .3 * motor(rng, t, .5, .8, .05)
        add(y, lv(struck(rng, plate_modes(rng, 140, 20, .7, .07, .5), .8, .5), .15), .33)
    b = boom(rng, .3 if v == 2 else .42, .9, .9)                     # 点火の一撃
    add(y, b, p['on'], .75)
    y += .95 * motor(rng, t, p['on'] + .004, 1.0 if v == 2 else 1.4, p['fade'])
    y = hall(rng, y, 1.4, .45, .24, 2000)
    return small_speaker(y, .5), p['sec'], 1.7, 1.7, 34


# ------------------------------------------------------------------ 仕上げ
def true_peak(x):
    """4倍に細かくした波形の最大値。"""
    m = fast(len(x) + 256)
    return float(np.max(np.abs(np.fft.irfft(np.fft.rfft(x, m), 4 * m) * 4)))


def loudness(x):
    """耳の感じ方に寄せた大きさ。低い音を軽く見る。"""
    e = band(x, 100, None, 1) + .4 * band(x, 1800, None, 1)
    fr = SR // 25
    q = np.array([np.mean(e[i:i + fr] ** 2) for i in range(0, len(e) - fr, fr // 2)])
    return float(np.sqrt(np.mean(np.sort(q)[-len(q) // 3:])))


def finish(y, sec, drive, tilt, low, fade):
    m = fast(len(y) + SR // 4)                                       # tilt: 1オクターブごとに何dB明るくするか。low: 重低音の下限
    f = np.fft.rfftfreq(m, 1 / SR)
    y = np.fft.irfft(np.fft.rfft(y, m) * (np.clip(f, 70, 2800) / 70) ** (tilt / 6.02), m)[:len(y)]
    y = band(y, low, 13500, 2)
    n = int(round(sec * SR))
    y = band(sat(np.pad(y, (0, max(0, n - len(y))))[:n], drive), 26, 15000, 2)
    w = np.ones(n)
    k = int(.0012 * SR)
    w[:k] = np.sin(np.linspace(0, np.pi / 2, k)) ** 2
    z, k = int(.004 * SR), int(fade * SR)
    w[n - z - k:n - z] = np.cos(np.linspace(0, np.pi / 2, k)) ** 2
    w[n - z:] = 0
    y = y * w
    y -= w * y.sum() / w.sum()                                       # 直流成分を消す
    return y * 10 ** (PEAK_DB / 20) / true_peak(y) * .998


def finish_pair(raw, fade):
    """同じ種類の2つは、最大音量も、聞こえる大きさもそろえる。"""
    goal = np.sqrt(np.prod([loudness(finish(*r, fade)) for r in raw]))
    out = []
    for y, sec, drive, tilt, low in raw:
        lo, hi = .4 * drive, 2.2 * drive
        for _ in range(9):
            mid = (lo + hi) / 2
            x = finish(y, sec, mid, tilt, low, fade)
            lo, hi = (mid, hi) if loudness(x) < goal else (lo, mid)
        out.append(x)
    return out


KINDS = [('explode_huge', explode_huge, .9, '戦艦の爆沈', {2: '一撃で吹き飛び、1.4秒後に弾薬庫が低く鳴る', 3: '小さく裂けてから本体が爆ぜ、誘爆が続く'}),
         ('breakup', breakup, .45, '艦体が折れる', {2: 'ゆっくり曲がり、2.1秒で折れて引きちぎれる', 3: 'いきなり折れ、3.6秒でもう一度大きく裂ける'}),
         ('warp_in', warp_in, .4, '跳躍して現れる', {2: 'なめらかに吸い込み、1.9秒で重く止まる', 3: '脈打ちながら縮み、一瞬の無音のあと1.7秒で二段に止まる'}),
         ('catapult', catapult, .4, '蒸気カタパルト', {2: 'すぐ射出し、1.2秒で終点に当たる', 3: '索が張りつめてから射出し、終点で跳ね返る'}),
         ('torpedo_launch', torpedo_launch, .4, '魚雷の発射', {2: '切り離しから0.4秒で点火', 3: '強く押し出し、一度咳きこんで0.7秒で本点火'})]


def write_wav(path, x):
    with wave.open(path, 'wb') as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(np.round(np.clip(x, -1, 1) * 32767).astype('<i2').tobytes())


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else os.path.dirname(os.path.abspath(__file__))
    os.makedirs(out, exist_ok=True)
    joined, order, table, pos = [np.zeros(int(.3 * SR))], [], [], .3
    for name, fn, fade, label, notes in KINDS:
        for v, x in zip((2, 3), finish_pair([fn(v) for v in (2, 3)], fade)):
            write_wav(os.path.join(out, f'{name}_{v}.wav'), x)
            table.append(f'| `{name}_{v}.wav` | {label} | {len(x) / SR:.2f}秒 | {notes[v]} |')
            order.append(f'{pos:5.1f}秒  {name}_{v}  {label}: {notes[v]}')
            gap = .9 if v == 2 else 1.5
            joined += [x, np.zeros(int(round(gap * SR)))]
            pos += len(x) / SR + gap
    with open(os.path.join(out, 'sounds_list.md'), 'w', encoding='utf-8') as f:
        f.write('# 効果音 別テイクの一覧\n\n44.1kHz、16bit、モノラル、最大音量は-3dB。すべて計算で作った自作の音で、録音素材は使っていない。\n\n'
                '| ファイル | 場面 | 長さ | 中身 |\n|---|---|---|---|\n' + '\n'.join(table) + '\n')
    write_wav(os.path.join(out, 'sounds_preview.wav'), np.concatenate(joined))
    with open(os.path.join(out, 'sounds_preview.txt'), 'w', encoding='utf-8') as f:
        f.write('sounds_preview.wav の順番（左は鳴り始める時刻）\n\n' + '\n'.join(order) + '\n')
    print('できました:', out)


if __name__ == '__main__':
    main()
