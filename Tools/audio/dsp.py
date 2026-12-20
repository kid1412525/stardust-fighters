"""DSP toolkit for Stardust Fighters' synthesized audio (adapted from Lantern Fable's pipeline).

Everything here is plain numpy/scipy; the few per-sample kernels (band-limited saw,
state-variable filter, Karplus-Strong string, limiter release) use numba when it is
installed and fall back to (slow) pure Python otherwise.
Additions for this game: periodic noise / loop rendering helpers, momentary loudness.
"""
from __future__ import annotations

import math
import wave
import zlib

import numpy as np
from scipy import signal
from scipy.ndimage import minimum_filter1d, uniform_filter1d

SR = 44100
LN1000 = math.log(1000.0)  # exp(-LN1000 * t / t60) reaches -60 dB at t = t60

try:  # numba is optional (pip install numba); it makes the build ~50x faster
    from numba import njit
except Exception:  # pragma: no cover
    def njit(*a, **k):
        if a and callable(a[0]):
            return a[0]
        return lambda f: f


# ───────────────────────────── basics ─────────────────────────────
def ns(sec: float) -> int:
    return max(0, int(round(sec * SR)))


def tvec(n: int) -> np.ndarray:
    return np.arange(n, dtype=np.float64) / SR


def rng_for(name: str, salt: int = 0) -> np.random.Generator:
    return np.random.default_rng((zlib.crc32(name.encode("utf-8")) * 7919 + salt * 104729) & 0xFFFFFFFF)


def mtof(m: float) -> float:
    return 440.0 * 2.0 ** ((m - 69.0) / 12.0)


def db(x: float) -> float:
    return 20.0 * math.log10(max(float(x), 1e-12))


def undb(d: float) -> float:
    return 10.0 ** (d / 20.0)


def arr(v, n: int) -> np.ndarray:
    """Scalar or array -> float array of length n (arrays of other lengths are resampled)."""
    if np.ndim(v) == 0:
        return np.full(n, float(v))
    a = np.asarray(v, dtype=np.float64)
    if a.size != n:
        a = np.interp(np.linspace(0.0, 1.0, n), np.linspace(0.0, 1.0, a.size), a)
    return np.ascontiguousarray(a)


# ───────────────────────────── envelopes ─────────────────────────────
def curve(points, n: int, mode: str = "lin") -> np.ndarray:
    """Piecewise envelope through (time_sec, value) points. mode 'exp' interpolates in log space."""
    t = tvec(n)
    ts = np.array([p[0] for p in points], dtype=np.float64)
    vs = np.array([p[1] for p in points], dtype=np.float64)
    if mode == "exp":
        return np.exp(np.interp(t, ts, np.log(np.maximum(vs, 1e-9))))
    return np.interp(t, ts, vs)


def decay_env(n: int, t60: float, attack: float = 0.001, hold: float = 0.0) -> np.ndarray:
    t = tvec(n)
    e = np.exp(-LN1000 * np.maximum(t - attack - hold, 0.0) / max(t60, 1e-4))
    a = ns(attack)
    if a > 1:
        e[:a] *= 0.5 - 0.5 * np.cos(np.pi * np.arange(a) / a)
    return e


def adsr(n: int, a: float, d: float, s: float, r: float, gate: float) -> np.ndarray:
    """Smooth ADSR. gate = note-on time (s); release reaches -60 dB after r seconds."""
    t = tvec(n)
    a = max(a, 1e-4)

    def held(tt):
        att = np.sin(np.clip(tt / a, 0.0, 1.0) * np.pi * 0.5) ** 2
        dec = s + (1.0 - s) * np.exp(-5.0 * np.maximum(tt - a, 0.0) / max(d, 1e-4))
        return np.where(tt < a, att, dec)

    lvl = held(t)
    g = float(held(np.array([gate]))[0])
    rel = g * np.exp(-LN1000 * np.maximum(t - gate, 0.0) / max(r, 1e-4))
    e = np.where(t < gate, lvl, rel)
    k = min(n, ns(0.004))
    if k > 1:
        e[n - k:] *= np.linspace(1.0, 0.0, k)
    return e


def fade(x: np.ndarray, fin: float = 0.0, fout: float = 0.0) -> np.ndarray:
    x = np.array(x, dtype=np.float64, copy=True)
    n = x.shape[-1]
    a, b = min(ns(fin), n), min(ns(fout), n)
    if a > 1:
        x[..., :a] *= 0.5 - 0.5 * np.cos(np.pi * np.arange(a) / a)
    if b > 1:
        x[..., n - b:] *= 0.5 + 0.5 * np.cos(np.pi * np.arange(b) / b)
    return x


# ───────────────────────────── oscillators ─────────────────────────────
def phase(freq, n: int, ph0: float = 0.0) -> np.ndarray:
    """Instantaneous phase in radians for a (possibly time-varying) frequency."""
    if np.ndim(freq) == 0:
        return ph0 + 2.0 * np.pi * float(freq) * tvec(n)
    f = arr(freq, n)
    p = np.empty(n)
    p[0] = 0.0
    np.cumsum(f[:-1], out=p[1:])
    return ph0 + 2.0 * np.pi * p / SR


def sine(freq, n: int, ph0: float = 0.0) -> np.ndarray:
    return np.sin(phase(freq, n, ph0))


@njit(cache=True)
def _saw(freq, ph):
    n = freq.size
    out = np.empty(n)
    for i in range(n):
        dt = freq[i] / 44100.0
        if dt > 0.45:
            dt = 0.45
        if dt < 1e-7:
            dt = 1e-7
        v = 2.0 * ph - 1.0
        if ph < dt:
            x = ph / dt
            v -= x + x - x * x - 1.0
        elif ph > 1.0 - dt:
            x = (ph - 1.0) / dt
            v -= x * x + x + x + 1.0
        out[i] = v
        ph += dt
        if ph >= 1.0:
            ph -= 1.0
    return out


def saw(freq, n: int, ph0: float = 0.0) -> np.ndarray:
    """Band-limited (polyBLEP) sawtooth."""
    return _saw(arr(freq, n), float(ph0) % 1.0)


def pulse(freq, n: int, width: float = 0.5, ph0: float = 0.0) -> np.ndarray:
    f = arr(freq, n)
    return _saw(f, float(ph0) % 1.0) - _saw(f, float(ph0 + width) % 1.0)


def tri(freq, n: int, ph0: float = 0.0) -> np.ndarray:
    p = (phase(freq, n, ph0 * 2 * np.pi) / (2 * np.pi)) % 1.0
    return 4.0 * np.abs(p - 0.5) - 1.0


# ───────────────────────────── noise ─────────────────────────────
def white(n: int, rng) -> np.ndarray:
    return rng.uniform(-1.0, 1.0, n)


def pink(n: int, rng) -> np.ndarray:
    if n < 4:
        return np.zeros(n)
    X = np.fft.rfft(rng.standard_normal(n))
    f = np.fft.rfftfreq(n, 1.0 / SR)
    f[0] = f[1]
    X /= np.sqrt(f)
    x = np.fft.irfft(X, n)
    return x / (np.max(np.abs(x)) + 1e-12)


def brown(n: int, rng) -> np.ndarray:
    x = signal.lfilter([1.0], [1.0, -0.997], rng.standard_normal(n))
    x -= np.mean(x)
    return x / (np.max(np.abs(x)) + 1e-12)


def smooth_noise(n: int, rate_hz: float, rng) -> np.ndarray:
    """Slow random wobble in [-1, 1] (for drift / jitter modulation)."""
    k = max(4, int(n * rate_hz / SR) + 4)
    pts = rng.uniform(-1.0, 1.0, k)
    xs = np.linspace(0, n, k)
    from scipy.interpolate import CubicSpline
    return np.clip(CubicSpline(xs, pts)(np.arange(n)), -1.2, 1.2)


# ───────────────────────────── filters ─────────────────────────────
def _fc(f):
    return float(min(max(f, 8.0), SR * 0.45))


def lp(x, fc, order: int = 2):
    return signal.sosfilt(signal.butter(order, _fc(fc), "low", fs=SR, output="sos"), x, axis=-1)


def hp(x, fc, order: int = 2):
    return signal.sosfilt(signal.butter(order, _fc(fc), "high", fs=SR, output="sos"), x, axis=-1)


def bp(x, lo, hi, order: int = 2):
    return signal.sosfilt(signal.butter(order, [_fc(lo), _fc(hi)], "band", fs=SR, output="sos"), x, axis=-1)


@njit(cache=True)
def _svf(x, fc, q, mode):
    n = x.size
    out = np.empty(n)
    ic1 = 0.0
    ic2 = 0.0
    for i in range(n):
        f = fc[i]
        if f < 5.0:
            f = 5.0
        if f > 19500.0:
            f = 19500.0
        g = math.tan(math.pi * f / 44100.0)
        k = 1.0 / q[i]
        a1 = 1.0 / (1.0 + g * (g + k))
        a2 = g * a1
        a3 = g * a2
        v0 = x[i]
        v3 = v0 - ic2
        v1 = a1 * ic1 + a2 * v3
        v2 = ic2 + a2 * ic1 + a3 * v3
        ic1 = 2.0 * v1 - ic1
        ic2 = 2.0 * v2 - ic2
        if mode == 0:
            out[i] = v2
        elif mode == 1:
            out[i] = k * v1
        elif mode == 2:
            out[i] = v0 - k * v1 - v2
        else:
            out[i] = v0 - k * v1
    return out


_SVF_MODES = {"lp": 0, "bp": 1, "hp": 2, "notch": 3}


def svf(x, fc, q=0.707, mode: str = "lp") -> np.ndarray:
    """Time-varying TPT state-variable filter. 'bp' has unity gain at the centre."""
    x = np.ascontiguousarray(x, dtype=np.float64)
    n = x.size
    return _svf(x, arr(fc, n), arr(q, n), _SVF_MODES[mode])


def biquad(x, kind: str, fc: float, q: float = 0.707, gain_db: float = 0.0):
    A = 10.0 ** (gain_db / 40.0)
    w0 = 2.0 * math.pi * _fc(fc) / SR
    cw, sw = math.cos(w0), math.sin(w0)
    alpha = sw / (2.0 * q)
    if kind == "peak":
        b = [1 + alpha * A, -2 * cw, 1 - alpha * A]
        a = [1 + alpha / A, -2 * cw, 1 - alpha / A]
    elif kind == "lowshelf":
        sa = 2 * math.sqrt(A) * alpha
        b = [A * ((A + 1) - (A - 1) * cw + sa), 2 * A * ((A - 1) - (A + 1) * cw), A * ((A + 1) - (A - 1) * cw - sa)]
        a = [(A + 1) + (A - 1) * cw + sa, -2 * ((A - 1) + (A + 1) * cw), (A + 1) + (A - 1) * cw - sa]
    elif kind == "highshelf":
        sa = 2 * math.sqrt(A) * alpha
        b = [A * ((A + 1) + (A - 1) * cw + sa), -2 * A * ((A - 1) + (A + 1) * cw), A * ((A + 1) + (A - 1) * cw - sa)]
        a = [(A + 1) - (A - 1) * cw + sa, 2 * ((A - 1) - (A + 1) * cw), (A + 1) - (A - 1) * cw - sa]
    elif kind == "hp":
        b = [(1 + cw) / 2, -(1 + cw), (1 + cw) / 2]
        a = [1 + alpha, -2 * cw, 1 - alpha]
    elif kind == "lp":
        b = [(1 - cw) / 2, 1 - cw, (1 - cw) / 2]
        a = [1 + alpha, -2 * cw, 1 - alpha]
    else:
        raise ValueError(kind)
    b = np.array(b) / a[0]
    a = np.array(a) / a[0]
    return signal.lfilter(b, a, x, axis=-1)


def peq(x, fc, gain_db, q=1.0):
    return biquad(x, "peak", fc, q, gain_db)


def hshelf(x, fc, gain_db, q=0.707):
    return biquad(x, "highshelf", fc, q, gain_db)


def lshelf(x, fc, gain_db, q=0.707):
    return biquad(x, "lowshelf", fc, q, gain_db)


# ───────────────────────────── physical-ish voices ─────────────────────────────
@njit(cache=True)
def _ks(exc, n, delay, loopgain, s):
    """Karplus-Strong loop: one-zero lowpass (blend s) + allpass fractional delay."""
    N = int(delay - s)
    frac = delay - s - N
    if frac < 0.1:
        N -= 1
        frac += 1.0
    if N < 2:
        N = 2
    c = (1.0 - frac) / (1.0 + frac)
    buf = np.zeros(N)
    idx = 0
    prev = 0.0
    ax1 = 0.0
    ay1 = 0.0
    out = np.empty(n)
    ne = exc.size
    for i in range(n):
        d = buf[idx]
        lpv = (1.0 - s) * d + s * prev
        prev = d
        apv = c * lpv + ax1 - c * ay1
        ax1 = lpv
        ay1 = apv
        y = loopgain * apv
        if i < ne:
            y += exc[i]
        buf[idx] = y
        idx += 1
        if idx >= N:
            idx = 0
        out[i] = y
    return out


def ks_string(f: float, n: int, t60: float, bright: float, exc: np.ndarray) -> np.ndarray:
    delay = SR / f
    s = 0.5 * (1.0 - float(np.clip(bright, 0.0, 1.0)))
    g = 0.001 ** (1.0 / max(t60 * f, 1e-3))
    return _ks(np.ascontiguousarray(exc, dtype=np.float64), n, delay, g, s)


# ───────────────────────────── dynamics ─────────────────────────────
def sat(x, drive: float = 1.5):
    """Soft saturation that keeps |x|=1 at 1."""
    return np.tanh(x * drive) / math.tanh(drive)


def peak(x) -> float:
    return float(np.max(np.abs(x))) if np.size(x) else 0.0


def normalize(x, peak_db: float):
    p = peak(x)
    if p < 1e-9:
        return x
    return x * (undb(peak_db) / p)


@njit(cache=True)
def _release(g, coef):
    n = g.size
    out = np.empty(n)
    cur = 1.0
    for i in range(n):
        tgt = g[i]
        if tgt < cur:
            cur = tgt
        else:
            cur = tgt + (cur - tgt) * coef
        out[i] = cur
    return out


def limiter_gain(x, thresh: float, lookahead: float = 0.004, release: float = 0.12) -> np.ndarray:
    """Gain curve (<=1) that keeps |x| below thresh. x: (c, n) or (n,)."""
    a = np.max(np.abs(np.atleast_2d(x)), axis=0)
    req = np.minimum(1.0, thresh / np.maximum(a, 1e-9))
    la = max(2, ns(lookahead))
    g = minimum_filter1d(req, size=2 * la + 1, mode="nearest")
    g = uniform_filter1d(g, size=la + 1, mode="nearest")
    g = np.minimum(g, minimum_filter1d(req, size=la + 1, mode="nearest"))
    coef = math.exp(-1.0 / (release * SR))
    return _release(np.ascontiguousarray(g), coef)


# ───────────────────────────── loudness (approx. ITU-R BS.1770) ─────────────────────────────
def k_weight(x):
    y = biquad(x, "highshelf", 1681.97, 0.7071752, 3.99984)
    return biquad(y, "hp", 38.1355, 0.5003270)


def loudness(x) -> float:
    """Gated integrated loudness (LUFS-ish). x: (c, n) or (n,)."""
    x = np.atleast_2d(x)
    y = k_weight(x)
    blk, hop = ns(0.4), ns(0.1)
    if y.shape[1] < blk:
        z = np.sum(np.mean(y ** 2, axis=1))
        return -0.691 + 10 * math.log10(max(z, 1e-12))
    sq = np.sum(y ** 2, axis=0)
    c = np.concatenate([[0.0], np.cumsum(sq)])
    starts = np.arange(0, y.shape[1] - blk + 1, hop)
    z = (c[starts + blk] - c[starts]) / blk
    lb = -0.691 + 10 * np.log10(np.maximum(z, 1e-12))
    z = z[lb > -70]
    if z.size == 0:
        return -120.0
    rel = -0.691 + 10 * math.log10(np.mean(z)) - 10
    lb = -0.691 + 10 * np.log10(np.maximum(z, 1e-12))
    z = z[lb > rel]
    return -0.691 + 10 * math.log10(max(np.mean(z), 1e-12))


# ───────────────────────────── reverb ─────────────────────────────
def make_ir(rng, t60: float = 2.0, t60_hi: float | None = None, length: float | None = None,
            stereo: bool = True, predelay: float = 0.012, er: float = 0.25, build: float = 0.015,
            lo_cut: float = 90.0, hi_cut: float = 11000.0) -> np.ndarray:
    """Synthesized room impulse response: band-wise exponentially decaying noise + early reflections.
    Energy-normalised (sum of squares = 1 per channel). Returns (2, n) or (n,)."""
    if t60_hi is None:
        t60_hi = t60 * 0.45
    length = length or (max(t60, t60_hi) * 1.05 + predelay)
    n = ns(length)
    t = tvec(n)
    edges = [0.0, 250.0, 700.0, 2000.0, 5000.0, SR / 2]
    chans = 2 if stereo else 1
    out = np.zeros((chans, n))
    for ch in range(chans):
        nz = rng.standard_normal(n)
        acc = np.zeros(n)
        for lo_e, hi_e in zip(edges[:-1], edges[1:]):
            if lo_e <= 0:
                b = lp(nz, hi_e, 4)
            elif hi_e >= SR / 2:
                b = hp(nz, lo_e, 4)
            else:
                b = bp(nz, lo_e, hi_e, 3)
            fcen = math.sqrt(max(lo_e, 60.0) * min(hi_e, 16000.0))
            fr = np.clip((math.log(fcen) - math.log(200.0)) / (math.log(8000.0) - math.log(200.0)), 0.0, 1.0)
            tb = t60 * (t60_hi / t60) ** fr
            acc += b * np.exp(-LN1000 * t / tb)
        acc *= 1.0 - np.exp(-t / max(build, 1e-3))
        # early reflections
        for _ in range(14):
            tt = rng.uniform(0.003, 0.075)
            i = ns(tt)
            if i < n:
                acc[i] += rng.choice([-1.0, 1.0]) * er * (1.0 - tt / 0.09) * rng.uniform(0.4, 1.0) * 6.0
        acc = hp(acc, lo_cut, 2)
        acc = lp(acc, hi_cut, 2)
        pd = ns(predelay)
        acc = np.concatenate([np.zeros(pd), acc])[:n]
        out[ch] = acc / math.sqrt(np.sum(acc ** 2) + 1e-12)
    return out if stereo else out[0]


def reverb(x, ir, wet: float, dry: float = 1.0, cross: float = 0.3):
    """Convolution reverb. Output is longer than the input by len(ir)-1."""
    if x.ndim == 1 and ir.ndim == 1:
        y = signal.oaconvolve(x, ir) * wet
        y[: x.size] += x * dry
        return y
    x2 = np.atleast_2d(x)
    if x2.shape[0] == 1:
        x2 = np.vstack([x2, x2])
    ir2 = np.atleast_2d(ir)
    if ir2.shape[0] == 1:
        ir2 = np.vstack([ir2, ir2])
    n = x2.shape[1] + ir2.shape[1] - 1
    y = np.zeros((2, n))
    for c in range(2):
        src = x2[c] * (1 - cross) + x2[1 - c] * cross
        y[c] = signal.oaconvolve(src, ir2[c]) * wet
    y[:, : x2.shape[1]] += x2 * dry
    return y


# ───────────────────────────── assembly helpers ─────────────────────────────
def place(buf: np.ndarray, sig: np.ndarray, start: int, gain: float = 1.0) -> None:
    n = buf.shape[-1]
    if start >= n:
        return
    s0 = max(start, 0)
    off = s0 - start
    m = min(n - s0, sig.shape[-1] - off)
    if m > 0:
        if gain == 1.0:
            buf[..., s0:s0 + m] += sig[..., off:off + m]
        else:
            buf[..., s0:s0 + m] += sig[..., off:off + m] * gain


def mix(*items) -> np.ndarray:
    """mix((sig, t_sec, gain), (sig, t_sec), sig, ...) -> mono sum, long enough for everything."""
    norm = []
    for it in items:
        if isinstance(it, np.ndarray):
            norm.append((it, 0.0, 1.0))
        elif len(it) == 2:
            norm.append((it[0], it[1], 1.0))
        else:
            norm.append(tuple(it))
    n = max(ns(t) + s.shape[-1] for s, t, _ in norm)
    out = np.zeros(n)
    for s, t, g in norm:
        place(out, s, ns(t), g)
    return out


def pan_stereo(x: np.ndarray, pan: float) -> np.ndarray:
    a = (np.clip(pan, -1.0, 1.0) + 1.0) * np.pi / 4.0
    return np.vstack([x * math.cos(a), x * math.sin(a)]) * math.sqrt(2.0)


def trim(x: np.ndarray, tail_db: float = -60.0, lead_db: float = -70.0, fade_out: float = 0.02) -> np.ndarray:
    p = peak(x)
    if p <= 0:
        return x
    a = np.abs(x)
    above = np.nonzero(a > p * undb(lead_db))[0]
    start = max(0, int(above[0]) - ns(0.0005)) if above.size else 0
    blk = 256
    nb = a.size // blk
    if nb > 1:
        env = a[: nb * blk].reshape(nb, blk).max(axis=1)
        idx = np.nonzero(env > p * undb(tail_db))[0]
        end = min(a.size, (int(idx[-1]) + 2) * blk) if idx.size else a.size
    else:
        end = a.size
    y = x[start:end]
    return fade(y, 0.0, min(fade_out, y.size / SR * 0.5))


# ───────────────────────────── WAV I/O ─────────────────────────────
def write_wav(path, x: np.ndarray, seed: int = 12345) -> None:
    x = np.atleast_2d(np.asarray(x, dtype=np.float64))
    c, n = x.shape
    rng = np.random.default_rng(seed)
    d = (rng.uniform(-0.5, 0.5, (c, n)) + rng.uniform(-0.5, 0.5, (c, n)))
    q = np.clip(np.round(x * 32767.0 + d), -32768, 32767).astype("<i2")
    with wave.open(str(path), "wb") as w:
        w.setnchannels(c)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(q.T.reshape(-1).tobytes())


def read_wav(path):
    with wave.open(str(path), "rb") as w:
        c, sw, sr, n = w.getnchannels(), w.getsampwidth(), w.getframerate(), w.getnframes()
        raw = w.readframes(n)
    assert sw == 2
    a = np.frombuffer(raw, dtype="<i2").astype(np.float64) / 32768.0
    return a.reshape(n, c).T, sr


# ───────────────────────────── loudness for one-shots ─────────────────────────────
def momentary_max(x) -> float:
    """Loudest 400 ms window (K-weighted, LUFS-ish). Files shorter than 400 ms count as padded with silence,
    so a 50 ms click measures quieter than a 400 ms burst of the same peak - roughly how it is perceived."""
    x = np.atleast_2d(np.asarray(x, dtype=np.float64))
    blk = ns(0.4)
    if x.shape[1] < blk:
        x = np.concatenate([x, np.zeros((x.shape[0], blk - x.shape[1]))], axis=1)
    y = k_weight(x)
    sq = np.sum(y ** 2, axis=0)
    c = np.concatenate([[0.0], np.cumsum(sq)])
    hop = ns(0.02)
    starts = np.arange(0, y.shape[1] - blk + 1, hop)
    z = (c[starts + blk] - c[starts]) / blk
    return -0.691 + 10 * math.log10(max(float(np.max(z)), 1e-12))


# ───────────────────────────── seamless loops ─────────────────────────────
def pnoise(n: int, rng, color: str = "white") -> np.ndarray:
    """Noise that is exactly periodic with period n (synthesised in the frequency domain). Unit RMS."""
    k = n // 2 + 1
    X = rng.standard_normal(k) + 1j * rng.standard_normal(k)
    f = np.fft.rfftfreq(n, 1.0 / SR)
    f[0] = f[1] if k > 1 else 1.0
    if color == "pink":
        X /= np.sqrt(f)
    elif color == "brown":
        X /= f
    X[0] = 0.0
    x = np.fft.irfft(X, n)
    return x / (np.sqrt(np.mean(x ** 2)) + 1e-12)


def loop_freq(f: float, n: int) -> float:
    """Nearest frequency that completes a whole number of cycles in n samples (so a sine loops seamlessly)."""
    L = n / SR
    return max(1, round(f * L)) / L


def periodic_lfo(n: int, cycles: int, ph: float = 0.0) -> np.ndarray:
    return np.sin(2 * np.pi * cycles * np.arange(n) / n + ph)


def periodic_smooth(n: int, points: int, rng) -> np.ndarray:
    """Smooth random wobble in about [-1, 1] that is periodic over n samples (cubic periodic spline)."""
    from scipy.interpolate import CubicSpline
    pts = rng.uniform(-1.0, 1.0, points)
    xs = np.linspace(0, n, points + 1)
    cs = CubicSpline(xs, np.append(pts, pts[0]), bc_type="periodic")
    return np.clip(cs(np.arange(n)), -1.3, 1.3)


def steady_loop(process, src: np.ndarray, periods: int = 3) -> np.ndarray:
    """Run a (possibly non-circular) processing chain on a periodic source repeated `periods` times and keep the
    last period: filter/reverb state has converged by then, so the kept period joins onto itself without a seam."""
    n = src.shape[-1]
    y = process(np.tile(src, periods) if src.ndim == 1 else np.tile(src, (1, periods)))
    return np.array(y[..., (periods - 1) * n: periods * n], copy=True)


def wrap_tail(y: np.ndarray, n: int) -> np.ndarray:
    """Fold everything past sample n back onto the start (reverb tails of a loop ring into its beginning)."""
    out = np.array(y[..., :n], copy=True)
    k = n
    while k < y.shape[-1]:
        m = min(n, y.shape[-1] - k)
        out[..., :m] += y[..., k:k + m]
        k += n
    return out
