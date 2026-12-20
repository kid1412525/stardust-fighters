"""Programmatic checks on the generated WAVs (analysis only - nothing is ever played).

Checks
  * every Snd name in Assets/Scripts/Core/Contracts.cs, every variant, loop and music track exists
  * format: 44.1 kHz 16-bit; SFX mono, music stereo; duration within the expected range
  * peak <= -0.3 dBFS, no clipped samples, no DC offset, no NaN/Inf (float pipeline is checked at render time)
  * one-shots: start and end at (near) zero, no long leading silence
  * loops (SFX loops and looped music): the wrap-around seam is continuous in value and slope, carries no
    click energy above what is normal inside the file, and its spectrum matches the material on both sides
  * loudness: SFX against the loudness plan in sfx.py (loudest 400 ms, LUFS-ish), summarised per category;
    music integrated loudness consistent across tracks
  * looped music lengths are whole numbers of bars (AudioMan switches battle/critical/approach on bar lines)
"""
from __future__ import annotations

import math
import re
import sys
import wave
from pathlib import Path

import numpy as np

from dsp import SR, hp, loudness, momentary_max, read_wav

MUSIC_RANGE = {"title": (60, 100), "approach": (55, 100), "battle": (60, 100), "critical": (55, 100),
               "victory": (20, 31), "defeat": (15, 21)}
MUSIC_LUFS = (-19.5, -14.5)
SFX_TOL_LU = 1.0


def contract_names(root: Path):
    src = (root / "Assets/Scripts/Core/Contracts.cs").read_text(encoding="utf-8")
    m = re.search(r"public static class Snd\s*\{(.*?)\n    \}", src, re.S)
    return sorted(set(re.findall(r'=\s*"([a-z0-9_]+)"', m.group(1)))) if m else []


def _rms(seg):
    return math.sqrt(float(np.mean(seg ** 2)) + 1e-20)


def seam_metrics(x, bar_samples=None):
    """x: (c, n). Returns dict of seam measures (all 'ratio' measures: < ~1 means indistinguishable from inside)."""
    x = np.atleast_2d(x)
    c, n = x.shape
    d1 = np.abs(np.diff(x, axis=1))
    d2 = np.abs(np.diff(x, n=2, axis=1))
    jump = float(np.max(np.abs(x[:, 0] - x[:, -1])))
    jump_r = jump / (np.percentile(d1, 99.9) + 1e-12)
    # slope continuity: second difference across the seam (x[-2], x[-1], x[0]) and (x[-1], x[0], x[1])
    s1 = np.abs(x[:, 0] - 2 * x[:, -1] + x[:, -2])
    s2 = np.abs(x[:, 1] - 2 * x[:, 0] + x[:, -1])
    slope_r = float(max(np.max(s1), np.max(s2))) / (np.percentile(d2, 99.9) + 1e-12)
    # click energy: >6 kHz energy in a 5 ms window centred on the seam vs the same at 200 internal points
    w = int(0.005 * SR)
    joined = np.concatenate([x[:, -4 * w:], x[:, :4 * w]], axis=1)
    hj = hp(joined, 6000.0, 4)
    seam_e = _rms(hj[:, 4 * w - w // 2: 4 * w + w // 2])
    rng = np.random.default_rng(1)
    pos = rng.integers(8 * w, n - 8 * w, 200)
    hx = hp(x, 6000.0, 4)
    inner = np.array([_rms(hx[:, p - w // 2: p + w // 2]) for p in pos])
    click_r = seam_e / (np.percentile(inner, 95) + 1e-12)
    # spectral similarity: log spectrum of 4096 samples before vs after the seam, compared with the
    # same distance between adjacent internal windows
    k = 4096
    win = np.hanning(k)

    def spec(seg):
        return np.log10(np.abs(np.fft.rfft(seg.mean(axis=0) * win)) + 1e-7)

    def dist(a, b):
        return float(np.sqrt(np.mean((spec(a) - spec(b)) ** 2)))
    seam_d = dist(x[:, -k:], x[:, :k])
    inner_d = [dist(x[:, p - k:p], x[:, p:p + k]) for p in rng.integers(2 * k, n - 2 * k, 40)]
    spec_r = seam_d / (np.percentile(inner_d, 90) + 1e-12)
    out = dict(jump=jump_r, slope=slope_r, click=click_r, spec=spec_r)
    if bar_samples:
        kk = int(0.05 * SR)
        seam_db = 20 * math.log10(_rms(x[:, :kk]) / _rms(x[:, -kk:]))
        bars = int(round(n / bar_samples))
        internal = [20 * math.log10(_rms(x[:, int(b * bar_samples): int(b * bar_samples) + kk]) /
                                    _rms(x[:, int(b * bar_samples) - kk: int(b * bar_samples)])) for b in range(1, bars)]
        out["rms_rel"] = seam_db - max(internal)
        out["bars"] = n / bar_samples
    return out


def run(root: Path) -> bool:
    import sfx
    import music
    ok = True
    sfx_dir = root / "Assets/Resources/Audio/Sfx"
    mus_dir = root / "Assets/Resources/Audio/Music"
    want_sfx = sfx.files()
    missing = [nm for nm in contract_names(root) if nm not in want_sfx]
    if missing:
        print("CONTRACT NAMES WITHOUT A RECIPE:", missing)
        ok = False
    rows = []
    cat_dev = {}
    total_bytes = 0
    for name in list(want_sfx) + list(music.TRACKS):
        is_music = name in music.TRACKS
        p = (mus_dir if is_music else sfx_dir) / f"{name}.wav"
        if not p.exists():
            print(f"MISSING {p.relative_to(root)}")
            ok = False
            continue
        total_bytes += p.stat().st_size
        with wave.open(str(p), "rb") as wf:
            sw = wf.getsampwidth()
        x, sr = read_wav(p)
        ch, n = x.shape
        pk = float(np.max(np.abs(x)))
        issues = []
        if sr != SR or sw != 2:
            issues.append(f"format{sr}/{sw * 8}bit")
        if not np.all(np.isfinite(x)):
            issues.append("nan")
        clip = int(np.sum(np.abs(x) >= 0.9999))
        if clip:
            issues.append(f"clip{clip}")
        pk_db = 20 * math.log10(pk + 1e-12)
        if pk_db > -0.3:
            issues.append(f"peak{pk_db:+.2f}")
        dc = float(np.max(np.abs(x.mean(axis=1))))
        if dc > 2e-3:
            issues.append(f"dc{dc:.4f}")
        row = dict(name=name, ch=ch, dur=n / sr, peak=pk_db, size=p.stat().st_size)
        looped = (name in sfx.LOOPS) or (is_music and name in music.LOOPED)
        if is_music:
            row["kind"] = "music"
            if ch != 2:
                issues.append("not-stereo")
            lo, hi = MUSIC_RANGE[name]
            if not lo <= row["dur"] <= hi:
                issues.append(f"length{row['dur']:.1f}")
            row["lufs"] = loudness(x)
            if not MUSIC_LUFS[0] <= row["lufs"] <= MUSIC_LUFS[1]:
                issues.append(f"lufs{row['lufs']:.1f}")
        else:
            base, _ = want_sfx[name]
            row["kind"] = sfx.CATEGORY[base]
            if ch != 1:
                issues.append("not-mono")
            if looped:
                row["lufs"] = loudness(x)
                tgt = sfx.LOOPS[base][1]
            else:
                row["lufs"] = momentary_max(x)
                tgt = sfx.SFX[base][1]
                if not 0.01 <= row["dur"] <= 7.0:
                    issues.append(f"length{row['dur']:.2f}")
            row["dev"] = row["lufs"] - tgt
            cat_dev.setdefault(row["kind"], []).append(row["dev"])
            if abs(row["dev"]) > SFX_TOL_LU:
                issues.append(f"loud{row['dev']:+.1f}LU")
        if looped:
            bar = None
            if is_music:
                bpm, bpb = music.TEMPO[name]
                bar = SR * 60.0 / bpm * bpb
            sm = seam_metrics(x, bar)
            row["seam"] = sm
            if sm["jump"] > 1.0:
                issues.append(f"seamjump{sm['jump']:.2f}")
            if sm["slope"] > 1.0:
                issues.append(f"seamslope{sm['slope']:.2f}")
            if sm["click"] > 1.5:
                issues.append(f"seamclick{sm['click']:.2f}")
            if sm["spec"] > 1.5:
                issues.append(f"seamspec{sm['spec']:.2f}")
            if is_music:
                if abs(sm["bars"] - round(sm["bars"])) > 1e-6:
                    issues.append(f"bars{sm['bars']:.4f}")
                if sm["rms_rel"] > 3.0:
                    issues.append(f"seamrms{sm['rms_rel']:+.1f}")
        else:
            edge = 0.003
            if abs(x[:, 0]).max() > edge or abs(x[:, -1]).max() > edge:
                issues.append(f"edges{abs(x[:, 0]).max():.3f}/{abs(x[:, -1]).max():.3f}")
            lead = int(np.argmax(np.max(np.abs(x), axis=0) > pk * 0.01)) / sr
            if lead > 0.25:
                issues.append(f"lead{lead:.2f}s")
        row["issues"] = issues
        if issues:
            ok = False
        rows.append(row)

    print(f"{'name':20s} {'kind':7s} ch {'dur(s)':>7s} {'peak':>6s} {'LU':>6s} {'dev':>5s}  "
          f"{'seam jump/slope/click/spec':27s} issues")
    for r in rows:
        sm = r.get("seam")
        st = f"{sm['jump']:.2f}/{sm['slope']:.2f}/{sm['click']:.2f}/{sm['spec']:.2f}" if sm else ""
        if sm and "rms_rel" in sm:
            st += f" rms{sm['rms_rel']:+.1f}"
        dev = f"{r['dev']:+.1f}" if "dev" in r else ""
        print(f"{r['name']:20s} {r['kind']:7s} {r['ch']:2d} {r['dur']:7.3f} {r['peak']:6.1f} {r['lufs']:6.1f} {dev:>5s}  "
              f"{st:27s} {' '.join(r['issues']) or 'ok'}")
    print("\nSFX loudness vs plan (LU, loudest 400 ms for one-shots / integrated for loops):")
    for cat, devs in cat_dev.items():
        d = np.array(devs)
        print(f"  {cat:8s} n={d.size:3d}  mean {d.mean():+.2f}  max |dev| {np.max(np.abs(d)):.2f}")
    mus = [r["lufs"] for r in rows if r["kind"] == "music"]
    if mus:
        print(f"music integrated loudness: {min(mus):.1f} .. {max(mus):.1f} LUFS (spread {max(mus) - min(mus):.1f} LU)")
        if max(mus) - min(mus) > 4.0:
            print("MUSIC LOUDNESS SPREAD > 4 LU")
            ok = False
    n_sfx = sum(1 for r in rows if r["kind"] != "music")
    n_mus = sum(1 for r in rows if r["kind"] == "music")
    mb_s = sum(r["size"] for r in rows if r["kind"] != "music") / 1e6
    mb_m = sum(r["size"] for r in rows if r["kind"] == "music") / 1e6
    print(f"files: {n_sfx} sfx ({mb_s:.1f} MB) + {n_mus} music ({mb_m:.1f} MB) = {total_bytes / 1e6:.1f} MB")
    print("VERIFY", "OK" if ok else "FOUND ISSUES")
    return ok


if __name__ == "__main__":
    sys.path.insert(0, str(Path(__file__).resolve().parent))
    sys.exit(0 if run(Path(__file__).resolve().parents[2]) else 1)
