"""Composing engine and the score of Stardust Fighters.

One original main theme ("the Fleet theme") runs through the whole score. Its head motif is a
rising triad in a dotted march rhythm that turns and leaps up a fifth:

    D major:  F#4 . A4 | D5 —  | C#5 B4 A4 | E5 —        (3 5 1' | 7 6 5 2')

title     80 BPM  D major   stately statement: bugle call, horns, strings, then full tutti
approach  126 BPM D minor   quiet sequencer pulse; the motif in fragments (horn, low strings)
battle    126 BPM D minor   the march in full: low brass theme, trumpets an octave up, a heroic
                            F-major lift, a rising sequence, drums + string/synth ostinati
critical  126 BPM D minor   same tempo/key as battle (cross-fades on bar lines): Phrygian Eb, the
                            motif in the trombones, 16th ostinati, choir, chromatic climb
victory   108 BPM D major   the theme triumphant, ending bVI-bVII-I (not looped)
defeat     63 BPM D minor   a lone horn plays the motif and fails to resolve upward (not looped)

Engine (from Lantern Fable): a Song owns named buses; notes are rendered by instrument functions
and placed with humanised timing. Every bus is auto-levelled to a loudness target, sent to a
convolution hall, the tail past the loop end is folded onto the start (seamless loops), then
the track is normalised to its loudness target under a -1 dBFS limiter (computed on the tiled
loop so the gain curve is periodic too).
"""
from __future__ import annotations

import itertools
import math
from fractions import Fraction

import numpy as np

import instruments as I
from dsp import (SR, biquad, db, fade, hp, limiter_gain, loudness, lp, make_ir, mtof, ns, pan_stereo, peak,
                 place, reverb, rng_for, undb, white, curve, svf, tvec, wrap_tail)
from instruments import sweep_noise

# ───────────────────────────── notation ─────────────────────────────
_PC = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}


def nn(s: str) -> int:
    """'C#5' -> MIDI number (C4 = 60)."""
    s = s.strip()
    i, acc = 1, 0
    while i < len(s) and s[i] in "#b":
        acc += 1 if s[i] == "#" else -1
        i += 1
    return 12 * (int(s[i:]) + 1) + _PC[s[0].upper()] + acc


def pc(s: str) -> int:
    i, acc = 1, 0
    while i < len(s) and s[i] in "#b":
        acc += 1 if s[i] == "#" else -1
        i += 1
    return (_PC[s[0].upper()] + acc) % 12


def parse(text: str, bpb: float = 4, vel: float = 0.75, offset_bars: float = 0.0):
    """'A4:1 F#5:2 | E5:1 D5 B4 | r:3 | [D4,F#4]:2 ~:1' -> [(beat, midi|[midis], dur, vel)].
    Durations carry over; '~' ties onto the previous note; '@0.9' sets velocity. Bars are validated."""
    events = []
    t = offset_bars * bpb
    last = 1.0
    for bi, bar in enumerate(text.split("|")):
        toks = bar.split()
        if not toks:
            continue
        bt = 0.0
        for tok in toks:
            v = vel
            if "@" in tok:
                tok, vs = tok.split("@")
                v = float(vs)
            if ":" in tok:
                name, d = tok.rsplit(":", 1)
                d = float(Fraction(d))
            else:
                name, d = tok, last
            last = d
            if name == "~":
                b0, m0, d0, v0 = events[-1]
                events[-1] = (b0, m0, d0 + d, v0)
            elif name != "r":
                m = [nn(x) for x in name[1:-1].split(",")] if name.startswith("[") else nn(name)
                events.append((t + bt, m, d, v))
            bt += d
        if abs(bt - bpb) > 1e-6:
            raise ValueError(f"bar {bi + 1} has {bt} beats (expected {bpb}): {bar!r}")
        t += bpb
    return events


def at(bar: int, text: str, vel: float = 0.75, bpb: int = 4):
    """Events of `text` starting at 1-based bar number `bar`."""
    return parse(text, bpb, vel, offset_bars=bar - 1)


def shift(events, semis):
    out = []
    for b, m, d, v in events:
        out.append((b, [x + semis for x in m] if isinstance(m, list) else m + semis, d, v))
    return out


def scale_vel(events, k, add=0.0):
    return [(b, m, d, float(np.clip(v * k + add, 0.05, 1.0))) for b, m, d, v in events]


def window(events, b0, b1):
    return [e for e in events if b0 <= e[0] < b1]


QUAL = {
    "": [0, 4, 7], "m": [0, 3, 7], "7": [0, 4, 7, 10], "maj7": [0, 4, 7, 11], "m7": [0, 3, 7, 10],
    "sus4": [0, 5, 7], "sus2": [0, 2, 7], "add9": [0, 4, 7, 14], "madd9": [0, 3, 7, 14], "m6": [0, 3, 7, 9],
    "6": [0, 4, 7, 9], "dim": [0, 3, 6], "dim7": [0, 3, 6, 9], "m7b5": [0, 3, 6, 10], "7sus4": [0, 5, 7, 10],
    "m9": [0, 3, 7, 10, 14], "9": [0, 4, 7, 10, 14], "maj9": [0, 4, 7, 11, 14], "7b9": [0, 4, 7, 10, 13],
    "aug": [0, 4, 8], "5": [0, 7],
}


class Chord:
    def __init__(self, sym: str, beat: float, dur: float):
        self.sym, self.beat, self.dur = sym, beat, dur
        main, _, bass = sym.partition("/")
        k = 2 if len(main) > 1 and main[1] in "#b" else 1
        self.root = pc(main[:k])
        self.ints = QUAL[main[k:]]
        self.bass = pc(bass) if bass else self.root
        self.pcs = sorted({(self.root + i) % 12 for i in self.ints})

    def tones(self, lo: int, hi: int):
        return [m for m in range(lo, hi + 1) if m % 12 in self.pcs]

    def bass_note(self, lo: int = 36):
        return lo + (self.bass - lo) % 12

    def root_note(self, lo: int = 36):
        return lo + (self.root - lo) % 12

    def fifth(self, lo: int = 36):
        f = (self.root + (6 if 6 in self.ints and 7 not in self.ints else 7)) % 12
        return lo + (f - lo) % 12


def chords(text: str, bpb: float = 4):
    out = []
    t = 0.0
    for bi, bar in enumerate(text.split("|")):
        toks = bar.split()
        if not toks:
            continue
        bt = 0.0
        for tok in toks:
            sym, d = tok.rsplit(":", 1)
            d = float(Fraction(d))
            out.append(Chord(sym, t + bt, d))
            bt += d
        if abs(bt - bpb) > 1e-6:
            raise ValueError(f"chord bar {bi + 1} has {bt} beats: {bar!r}")
        t += bpb
    return out


def chord_at(chs, beat):
    for c in chs:
        if c.beat <= beat + 1e-9 < c.beat + c.dur:
            return c
    return chs[-1]


def voicing(ch: Chord, lo: int, hi: int, prev=None, n: int = 4):
    cands = ch.tones(lo, hi)
    fifth = (ch.root + 7) % 12
    need = set(ch.pcs)
    if len(need) > n:
        need.discard(fifth)
    if len(need) > n:
        need.discard(ch.root)
    best, bc = None, 1e9
    for combo in itertools.combinations(cands, n):
        if combo[-1] - combo[0] > 19:
            continue
        cov = {m % 12 for m in combo}
        if not need <= cov:
            continue
        cost = 0.0
        if prev is not None:
            cost += sum(abs(a - b) for a, b in zip(combo, prev))
        else:
            cost += abs(sum(combo) / n - (lo + hi) / 2) * 2
        for a, b in zip(combo, combo[1:]):
            if b - a <= 2 and a < 60:
                cost += 4
            if b - a == 1:
                cost += 2
        if cost < bc:
            best, bc = combo, cost
    if best is None:
        best = tuple(cands[:n]) if len(cands) >= n else tuple(cands)
    return list(best)


def pad_events(chs, lo, hi, n=4, vel=0.6, overlap=0.15, vel_fn=None):
    ev, prev = [], None
    for c in chs:
        v = voicing(c, lo, hi, prev, n)
        prev = v
        ev.append((c.beat, v, c.dur + overlap, vel_fn(c.beat) if vel_fn else vel))
    return ev


# ───────────────────────────── song engine ─────────────────────────────
REF_LUFS = -24.0


class Song:
    def __init__(self, name: str, bpm: float, bars: int, bpb: int = 4, tail: float = 9.0, loop: bool = True):
        self.name = name
        self.rng = rng_for("song:" + name)
        self.bpm, self.bars, self.bpb = bpm, bars, bpb
        self.spb = 60.0 / bpm
        self.loop = loop
        self.L = ns(bars * bpb * self.spb)
        self.N = self.L + ns(tail)
        self.buses = {}
        self.order = []

    def bus(self, name, level=0.0, send=0.25, eq=(), hp_hz=None, lp_hz=None):
        self.buses[name] = dict(buf=np.zeros((2, self.N)), level=level, send=send, eq=list(eq), hp=hp_hz, lp=lp_hz)
        self.order.append(name)
        return name

    def sec(self, beat):
        return beat * self.spb

    @property
    def beats(self):
        return self.bars * self.bpb

    def add(self, bus, sig, t_sec, pan=0.0, gain=1.0):
        if sig.ndim == 1:
            s = pan_stereo(sig, pan)
        else:
            s = sig
            if pan:
                s = s * np.array([[min(1.0, 1.0 - pan)], [min(1.0, 1.0 + pan)]])
        i = ns(abs(t_sec)) * (1 if t_sec >= 0 else -1)
        if i < 0:
            i = i + self.L if self.loop else 0
        place(self.buses[bus]["buf"], s, i, gain)

    def play(self, bus, voice, events, pan=0.0, gain=1.0, human=0.004, velr=0.05, transpose=0, gate=1.0,
             spread=0.0, accent=0.0, **kw):
        rng = self.rng
        for beat, m, dur, vel in events:
            ms = m if isinstance(m, (list, tuple)) else [m]
            tj = rng.normal(0, human) if human else 0.0
            for k, mm in enumerate(ms):
                v = vel * (1 + rng.normal(0, velr))
                if accent and abs(beat % self.bpb) < 1e-6:
                    v *= 1 + accent
                v = float(np.clip(v, 0.05, 1.0))
                sig = voice(mtof(mm + transpose), max(0.05, dur * self.spb * gate), v, rng, **kw)
                p = pan + (spread * ((k / (len(ms) - 1)) - 0.5) * 2 if spread and len(ms) > 1 else 0.0)
                self.add(bus, sig, self.sec(beat) + tj + (rng.normal(0, human * 0.5) if len(ms) > 1 and human else 0), p, gain)

    def hit(self, bus, sig, beat, pan=0.0, gain=1.0, human=0.003):
        tj = self.rng.normal(0, human) if human else 0.0
        self.add(bus, sig, self.sec(beat) + tj, pan, gain)

    def render(self, ir, target_lufs, ceiling_db=-1.0, wet=1.0, verbose=False):
        mixb = np.zeros((2, self.N))
        sends = np.zeros((2, self.N))
        info = {}
        for name in self.order:
            b = self.buses[name]
            x = b["buf"]
            if peak(x) < 1e-7:
                continue
            for kind, fc, g, q in b["eq"]:
                x = biquad(x, kind, fc, q, g)
            if b["hp"]:
                x = hp(x, b["hp"], 2)
            if b["lp"]:
                x = lp(x, b["lp"], 2)
            lu = loudness(x[:, : self.L + ns(2.0)] if self.loop else x)
            x = x * undb(REF_LUFS + b["level"] - lu)
            info[name] = (lu, b["level"])
            mixb += x
            sends += x * b["send"]
        y = mixb + reverb(sends, ir, wet, dry=0.0)[:, : self.N]
        y = hp(y, 25.0, 2)
        if self.loop:
            y = wrap_tail(y, self.L)
        else:
            a = np.max(np.abs(y), axis=0)
            idx = np.nonzero(a > peak(y) * undb(-62))[0]
            end = min(y.shape[1], int(idx[-1]) + ns(0.05)) if idx.size else y.shape[1]
            y = fade(y[:, :end], 0.0, min(1.5, end / SR * 0.1))
        ceil = undb(ceiling_db)
        g = undb(target_lufs - loudness(y))
        out = y
        for _ in range(6):
            z = y * g
            if peak(z) > ceil * 0.98:
                if self.loop:
                    n = z.shape[1]
                    lg = limiter_gain(np.tile(z, (1, 3)), ceil * 0.97, lookahead=0.004, release=0.15)[n: 2 * n]
                else:
                    lg = limiter_gain(z, ceil * 0.97, lookahead=0.004, release=0.15)
                z = z * lg
            if peak(z) > ceil:
                z = z * (ceil / peak(z))
            out = z
            m = loudness(z)
            if abs(m - target_lufs) < 0.1:
                break
            g *= undb(target_lufs - m)
        if verbose:
            gr = db(peak(y * g)) - db(peak(out))
            print(f"  [{self.name}] {out.shape[1] / SR:.1f}s  {loudness(out):.1f} LUFS  peak {db(peak(out)):.1f} dBFS  "
                  f"limiter max GR {max(0.0, gr):.1f} dB")
            for name, (lu, lvl) in info.items():
                print(f"    {name:10s} raw {lu:6.1f} LUFS -> {lvl:+.1f}")
        return out


def hall(seed, t60=2.6, t60_hi=None, predelay=0.02, hi_cut=11000.0):
    return make_ir(np.random.default_rng(seed), t60=t60, t60_hi=t60_hi or t60 * 0.5, stereo=True, predelay=predelay,
                   er=0.2, hi_cut=hi_cut)


class Kit:
    """Pre-rendered round-robin variants so repeated hits don't sound identical."""

    def __init__(self, rng):
        self.rng = rng
        self.cache = {}

    def get(self, key, make, variants=4):
        if key not in self.cache:
            self.cache[key] = [make() for _ in range(variants)]
        lst = self.cache[key]
        return lst[int(self.rng.integers(len(lst)))]


# ───────────────────────────── part helpers ─────────────────────────────
def snare_roll(s, bus, kit, beat0, beats, v0, v1, rate=8, pan=0.08):
    steps = int(round(beats * rate))
    for i in range(steps):
        v = v0 + (v1 - v0) * (i / max(1, steps - 1)) ** 1.3
        s.hit(bus, kit.get("roll", lambda: I.snare(1.0, s.rng), 8) * v, beat0 + i / rate, pan=pan, human=0.002)


def timp_roll(s, bus, f, beat0, beats, v0, v1, rate=8, pan=-0.2):
    steps = int(round(beats * rate))
    for i in range(steps):
        v = v0 + (v1 - v0) * (i / max(1, steps - 1)) ** 1.5
        s.hit(bus, I.timpani(f, v, s.rng, T=0.9), beat0 + i / rate, pan=pan + 0.08 * ((i % 2) - 0.5), human=0.002)


def riser(s, bus, beat0, beats, lo=250.0, hi=6000.0, pan=0.0, gain=1.0):
    d = s.sec(beats)
    x = sweep_noise(d, [(0, lo), (d, hi)], 1.0, [(0, 0), (d * 0.7, 0.4), (d, 1.0)], s.rng, "pink")
    s.add(bus, np.vstack([x, np.roll(x, ns(0.011))]), s.sec(beat0), pan, gain)


def rev_crash(s, bus, beat_end, beats, pan=0.0):
    c = I.crash(1.0, s.rng, 2.4)[::-1]
    n = ns(s.sec(beats))
    c = c[-n:] if c.size >= n else np.concatenate([np.zeros(n - c.size), c])
    c = c * np.linspace(0, 1, c.size) ** 2
    s.add(bus, c, s.sec(beat_end) - c.size / SR, pan)


def ostinato(chs, bars, bpb, step, pattern, lo=38, vel=(0.85, 0.6), b0=0, which="bass"):
    """Bass-register ostinato. pattern entries: 'r' root, '8' octave, '5' fifth, 'b2' flat-second neighbour, None rest."""
    ev = []
    per = int(round(bpb / step))
    for bar in range(b0, b0 + bars):
        for j in range(per):
            p = pattern[j % len(pattern)]
            if p is None:
                continue
            beat = bar * bpb + j * step
            c = chord_at(chs, beat)
            r = c.bass_note(lo) if which == "bass" else c.root_note(lo)
            f5 = c.fifth(lo)
            f5 = f5 if f5 > r else f5 + 12
            if p == "b2":   # upper neighbour within D minor + flat 2 (D Eb F G A Bb C): Phrygian menace on D, C over Bb...
                m = next(mm for mm in range(r + 1, r + 3) if mm % 12 in (2, 3, 5, 7, 9, 10, 0))
            else:
                m = {"r": r, "8": r + 12, "5": f5}[p]
            v = vel[0] if j % 4 == 0 else vel[1]
            ev.append((beat, m, step, v))
    return ev


def chord_tones_seq(chs, b0, bars, bpb, step, idx_pattern, lo, hi, vel=(0.7, 0.5)):
    ev = []
    per = int(round(bpb / step))
    for bar in range(b0, b0 + bars):
        for j in range(per):
            beat = bar * bpb + j * step
            c = chord_at(chs, beat)
            tn = c.tones(lo, hi)
            k = idx_pattern[j % len(idx_pattern)]
            if k is None:
                continue
            ev.append((beat, tn[k % len(tn)], step, vel[0] if j % 4 == 0 else vel[1]))
    return ev


def stabs(chs, bars, bpb, rhythm, lo, hi, b0=0, n=4):
    ev, prev = [], None
    for bar in range(b0, b0 + bars):
        for off, d, vel in rhythm:
            beat = bar * bpb + off
            c = chord_at(chs, beat)
            v = voicing(c, lo, hi, prev, n)
            prev = v
            ev.append((beat, v, d, vel))
    return ev


def bass_line(chs, lo=38, vel=0.75, b0=None, b1=None, overlap=0.05):
    return [(c.beat, c.bass_note(lo), c.dur + overlap, vel) for c in chs
            if (b0 is None or c.beat >= b0) and (b1 is None or c.beat < b1)]


# ───────────────────────────── the theme ─────────────────────────────
THEME_A = """
    F#4:1.5 A4:0.5 D5:2 | C#5:0.75 B4:0.25 A4:1 E5:2 | F#5:1.5 E5:0.5 D5:1 B4:1 | A4:3 r:1 |
    F#4:1.5 A4:0.5 D5:2 | C#5:0.75 B4:0.25 A4:1 G5:2 | F#5:1 E5:0.5 D5:0.5 C#5:1 E5:1 | D5:4 |"""
CH_A = "D:4 | F#m:2 A:2 | Bm:2 G:2 | Asus4:2 A:2 | D:4 | F#m:2 Em7:2 | D/A:2 A7:2 | D:4 |"
THEME_B = """
    B4:2 C#5:1 D5:1 | E5:1.5 D5:0.5 C#5:1 A4:1 | G4:1.5 A4:0.5 B4:1 D5:1 | C#5:3 r:1 |
    B4:2 C#5:1 D5:1 | E5:1.5 F#5:0.5 G5:1 E5:1 | F#5:1.5 E5:0.5 D5:1 C#5:1 | E5:2 A4:2 |"""
CH_B = "Bm:4 | A:4 | G:4 | A:4 | Bm:4 | Em:4 | G:2 A:2 | Asus4:2 A7:2 |"
COUNTER_A = "D4:2 F#4:2 | A3:2 C#4:2 | D4:2 B3:2 | D4:2 C#4:2 | F#4:2 A4:2 | A4:2 B4:2 | A4:2 G4:2 | F#4:4 |"
# the same theme in D minor (battle / critical / approach / defeat)
THEME_AM = """
    F4:1.5 A4:0.5 D5:2 | C5:0.75 Bb4:0.25 A4:1 E5:2 | F5:1.5 E5:0.5 D5:1 Bb4:1 | A4:3 r:1 |
    F4:1.5 A4:0.5 D5:2 | C5:0.75 Bb4:0.25 A4:1 G5:2 | F5:1 E5:0.5 D5:0.5 C#5:1 E5:1 | D5:4 |"""


# ───────────────────────────── title ─────────────────────────────
def build_title():
    s = Song("title", 80, 26)
    mel = parse("r:1 A4:0.75 A4:0.25 D5:1 F#5:1 | A5:2.5 F#5:0.5 D5:1 |" + THEME_A + THEME_B + THEME_A)
    chs = chords("D:4 | D:2 A/D:2 |" + CH_A + CH_B + CH_A)
    bugle = window(mel, 0, 8)
    melA, melB, melA2 = window(mel, 8, 40), window(mel, 40, 72), window(mel, 72, 104)

    s.bus("bugle", level=-6.0, send=0.55, hp_hz=200)
    s.bus("horn", level=-1.0, send=0.35, hp_hz=90, eq=[("peak", 450.0, 2.0, 0.9)])
    s.bus("vln", level=-2.5, send=0.4, hp_hz=180)
    s.bus("tpt", level=-3.0, send=0.35, hp_hz=200)
    s.bus("counter", level=-7.5, send=0.35, hp_hz=90)
    s.bus("pad", level=-7.0, send=0.4, hp_hz=120, eq=[("peak", 2500.0, -2.0, 0.8)])
    s.bus("low", level=-6.0, send=0.25, hp_hz=35, lp_hz=2500)
    s.bus("harp", level=-9.0, send=0.35, hp_hz=90)
    s.bus("glock", level=-15.0, send=0.5)
    s.bus("choir", level=-9.0, send=0.5, hp_hz=140)
    s.bus("timp", level=-8.0, send=0.3)
    s.bus("snare", level=-14.0, send=0.25)
    s.bus("bd", level=-11.0, send=0.15)
    s.bus("cym", level=-15.0, send=0.35)
    s.bus("synth", level=-15.0, send=0.45, hp_hz=300)
    s.bus("spad", level=-14.0, send=0.5, hp_hz=150)

    s.play("bugle", I.trumpet, scale_vel(bugle, 0.75), pan=-0.35, human=0.006, bright=0.7)
    s.play("horn", I.horn, scale_vel(melA, 0.85), human=0.006)
    s.play("horn", I.horn, shift(scale_vel(melA2, 1.15), -12), human=0.005, pan=-0.1)
    s.play("vln", I.lead_strings, scale_vel(melB, 1.0), human=0.005, pan=0.1)
    s.play("vln", I.lead_strings, scale_vel(melA2, 1.15), human=0.005, pan=0.15)
    s.play("tpt", I.trumpet, scale_vel(melA2, 1.2), human=0.005, pan=0.05)
    counter_b = at(11, "F#4:4 | E4:4 | D4:4 | E4:4 | F#4:4 | G4:4 | B4:2 A4:2 | A4:2 G4:2 |", 0.6)
    s.play("counter", I.horn, counter_b, pan=-0.25)
    s.play("counter", I.horn, at(19, COUNTER_A, 0.85), pan=-0.3)
    s.play("pad", I.strings, pad_events(chs, 54, 74, 4, 0.6, 0.2, vel_fn=lambda b: 0.5 if b < 40 else 0.62 if b < 72 else 0.8),
           attack=0.5, release=1.2, cutoff=2400)
    lowv = lambda b: 0.55 if b < 40 else 0.65 if b < 72 else 0.85
    s.play("low", I.strings, [(c.beat, [c.bass_note(38), c.bass_note(38) + 12], c.dur + 0.05, lowv(c.beat)) for c in chs],
           attack=0.15, release=0.6, cutoff=1300, voices=3)
    s.play("low", I.bass_sub, [(c.beat, c.bass_note(26), c.dur, lowv(c.beat)) for c in chs], attack=0.05, release=0.5)
    harp_ev = chord_tones_seq(chs, 0, 18, 4, 0.5, [0, 2, 4, 5, 6, 5, 4, 2], 50, 86, vel=(0.55, 0.4))
    s.play("harp", I.harp, harp_ev, pan=-0.3, bright=0.4)
    glk = window(melB, 56, 72) + [(b, m, d, v * 0.7) for b, m, d, v in melA2]
    s.play("glock", I.glass, glk, transpose=12, pan=0.35, t60=1.4)
    s.play("choir", I.choir, pad_events([c for c in chs if c.beat >= 72], 55, 72, 4, 0.7, 0.15),
           vowel="a", attack=0.35, release=1.0)
    synth_ev = chord_tones_seq(chs, 2, 8, 4, 0.25, [0, 1, 2, 3, 2, 1, 2, 3], 74, 93, vel=(0.5, 0.35)) + \
        chord_tones_seq(chs, 18, 8, 4, 0.25, [0, 1, 2, 3, 2, 1, 2, 3], 74, 93, vel=(0.6, 0.42))
    s.play("synth", I.synth_pulse, synth_ev, human=0.0, pan=0.4, cutoff=1500, decay=0.08, gate_len=0.12)
    s.play("spad", I.synth_pad, pad_events(chs, 62, 81, 3, 0.55, 0.3), attack=1.5, release=2.0, cutoff=1400)

    k = Kit(s.rng)
    for bar in (0, 2, 6, 10, 14, 18, 22):
        c = chord_at(chs, bar * 4)
        s.hit("timp", I.timpani(mtof(c.bass_note(38)), 0.65 if bar < 18 else 0.95, s.rng), bar * 4, pan=-0.2)
    timp_roll(s, "timp", mtof(45), 17 * 4 + 1, 3, 0.15, 0.7)
    snare_roll(s, "snare", k, 17 * 4 + 2, 2, 0.15, 0.6)
    rev_crash(s, "cym", 72, 4)
    s.hit("cym", I.crash(0.9, s.rng, 3.0), 72, pan=0.3)
    s.hit("cym", I.crash(0.6, s.rng, 3.0), 88, pan=-0.3)
    for bar in range(18, 25):
        o = bar * 4
        s.hit("bd", k.get("bd", lambda: I.kick(0.9, s.rng, "felt")), o)
        s.hit("bd", k.get("bd", lambda: I.kick(0.9, s.rng, "felt")) * 0.8, o + 2)
        for off, v in ((0, 0.9), (1.75, 0.35), (2, 0.6), (2.5, 0.35), (3, 0.8), (3.5, 0.4), (3.75, 0.45)):
            s.hit("snare", k.get("sn", lambda: I.snare(1.0, s.rng), 6) * v, o + off, pan=0.12)
    timp_roll(s, "timp", mtof(38), 25 * 4, 3.5, 0.5, 0.1)
    return s, hall(11, 2.8, 1.3, 0.025), -16.5


# ───────────────────────────── approach ─────────────────────────────
APPROACH_CH = """
    Dm:4 | Dm:4 | Bb/D:4 | Bb/D:4 | Gm/D:4 | Gm/D:4 | A/C#:4 | A/C#:4 |
    Dm:4 | F:2 A:2 | Bb:4 | Bb:4 | Gm:4 | Bb:2 Eb:2 | Asus4:4 | A:4 |
    Dm:4 | C:4 | Bb:4 | A:4 | Dm:4 | F:4 | Eb:4 | A:4 |
    Gm:4 | Bb:4 | Dm/A:4 | A:4 | Bb:4 | Gm:4 | Asus4:4 | A:4 |"""


def build_approach():
    s = Song("approach", 126, 32)
    chs = chords(APPROACH_CH)

    def shape(bar):  # 0..1 build over bars 1-28, receding over 29-32 (back to the quiet start)
        return min(1.0, bar / 26.0) if bar < 28 else max(0.15, 1.0 - (bar - 27) / 4.5)

    s.bus("pulse", level=-4.5, send=0.25, hp_hz=70)
    s.bus("drone", level=-11.5, send=0.15, lp_hz=500)
    s.bus("pad", level=-8.0, send=0.5, hp_hz=110, lp_hz=5000)
    s.bus("spad", level=-10.0, send=0.55, hp_hz=120)
    s.bus("tick", level=-14.0, send=0.2)
    s.bus("rim", level=-18.0, send=0.25)
    s.bus("timp", level=-9.0, send=0.35)
    s.bus("boom", level=-8.0, send=0.35)
    s.bus("tbn", level=-9.0, send=0.4, hp_hz=50)
    s.bus("horn", level=-3.0, send=0.45, hp_hz=90, eq=[("peak", 450.0, 2.0, 0.9)])
    s.bus("lowstr", level=-5.0, send=0.4, hp_hz=60)
    s.bus("vln", level=-4.0, send=0.45, hp_hz=200)
    s.bus("tpt", level=-9.0, send=0.55, hp_hz=200)
    s.bus("ost", level=-8.0, send=0.2, hp_hz=50)
    s.bus("taiko", level=-11.0, send=0.25)

    for bar in range(32):
        sh = shape(bar)
        ev = ostinato(chs, 1, 4, 0.5, ["r", "r", "8", "r", "r", "8", "r", "5"], lo=38, vel=(0.8, 0.55), b0=bar)
        s.play("pulse", I.synth_pulse, ev, human=0.0, cutoff=700 + 2600 * sh, decay=0.09 + 0.05 * sh, res=1.6, gate_len=0.22, sub=0.18)
    s.play("drone", I.bass_sub, [(c.beat, c.bass_note(26), c.dur + 0.1, 0.7) for c in chs], attack=0.3, release=0.8, decay=2.0, sustain=0.85)
    s.play("pad", I.strings, pad_events(chs, 50, 69, 4, 0.5, 0.25, vel_fn=lambda b: 0.42 + 0.3 * shape(b / 4)),
           attack=1.0, release=1.4, cutoff=1500)
    s.play("spad", I.synth_pad, pad_events(chs, 57, 76, 3, 0.5, 0.3), attack=2.0, release=2.5, cutoff=1100, sweep=0.5)
    k = Kit(s.rng)
    for bar in range(32):
        o = bar * 4
        sh = shape(bar)
        for j in range(16):
            acc = 1.0 if j % 4 == 0 else 0.55 if j % 2 == 0 else 0.35
            s.hit("tick", k.get("h", lambda: I.hat(1.0, s.rng), 6) * acc * (0.4 + 0.6 * sh), o + j * 0.25, pan=0.35, human=0.002)
        if 8 <= bar < 30:
            for off in (1, 3):
                s.hit("rim", k.get("r", lambda: I.rim(0.9, s.rng, 1400)) * (0.5 + 0.5 * sh), o + off, pan=-0.3)
        if bar % 4 == 0:
            c = chord_at(chs, o)
            s.hit("timp", I.timpani(mtof(c.bass_note(38)), 0.45 + 0.4 * sh, s.rng, T=2.5), o, pan=-0.2)
        if 24 <= bar < 28:
            for off, v in ((0, 1.0), (1.5, 0.6), (2.5, 0.7)):
                s.hit("taiko", k.get("t", lambda: I.taiko(1.0, s.rng)) * v * (0.5 + 0.5 * sh), o + off, pan=0.1)
    for bar, v in ((16, 0.8), (24, 1.0)):
        s.hit("boom", I.boom(v, s.rng, 70, 28, 3.0), bar * 4)
    s.play("tbn", I.trombone, [(c.beat, [c.bass_note(38), c.bass_note(38) + 7 if (c.bass + 7) % 12 in c.pcs else c.bass_note(38) + 12],
                               c.dur * 0.9, 0.45 + 0.3 * shape(c.beat / 4)) for c in chs if c.beat >= 32 and c.beat < 112 and int(c.beat / 4) % 4 == 0],
           human=0.004)
    s.play("lowstr", I.lead_strings, at(3, "D4:1.5 F4:0.5 Bb4:2 | A4:0.75 G4:0.25 F4:1 D5:2 |", 0.55), transpose=-12, pan=-0.15)
    s.play("horn", I.horn, at(9, "F4:1.5 A4:0.5 D5:2 | C5:0.75 Bb4:0.25 A4:1 E4:2 |", 0.6), pan=-0.2)
    s.play("horn", I.horn, at(13, "Bb4:1.5 D5:0.5 G5:2 | F5:0.75 Eb5:0.25 D5:1 Bb4:2 |", 0.65), pan=-0.2)
    s.play("vln", I.lead_strings, at(17, "F5:1.5 A5:0.5 D6:2 | C6:0.75 Bb5:0.25 A5:1 E5:2 | F5:1.5 E5:0.5 D5:1 Bb4:1 | A4:3 r:1 |", 0.7),
           pan=0.15)
    s.play("horn", I.horn, at(21, "F4:1.5 A4:0.5 D5:2 | C5:0.75 Bb4:0.25 A4:1 F4:2 | G4:1.5 Bb4:0.5 Eb5:2 | C#5:2 E5:2 |", 0.75),
           pan=-0.2)
    s.play("tpt", I.trumpet, at(25, "D5:4 | F5:4 | A5:4 | E5:4 | F5:4 | D5:4 |", 0.5), pan=0.25, bright=0.6)
    ost = [e for e in ostinato(chs, 12, 4, 0.5, ["r", "8", "r", "8", "r", "8", "5", "8"], lo=38, vel=(0.8, 0.55), b0=16)]
    ost = [(b, m, d, v * (0.55 + 0.45 * shape(b / 4))) for b, m, d, v in ost]
    s.play("ost", I.spiccato, ost, human=0.003, length=0.16, cutoff=2200)
    return s, hall(21, 3.2, 1.2, 0.03, hi_cut=8000), -18.0


# ───────────────────────────── battle ─────────────────────────────
BATTLE_CH = """
    Dm:4 | Dm:4 | Bb:4 | A:4 |
    Dm:4 | F:2 A:2 | Dm:2 Bb:2 | Asus4:2 A:2 | Dm:4 | F:2 Eb:2 | Dm/A:2 A7:2 | Dm:4 |
    Dm:4 | F:2 A:2 | Bb:2 Gm:2 | Asus4:2 A:2 | Dm:2 Dm/C:2 | F:2 Eb:2 | Dm/A:2 A7:2 | Dm:4 |
    F:4 | Am:2 C:2 | Dm:2 Bb:2 | Csus4:2 C:2 | F:4 | Am:2 Gm:2 | Bb:2 C:2 | A:4 |
    Dm:4 | Dm:4 | Eb:4 | Eb:4 | F:4 | F:4 | Gm:4 | A7:4 |
    Bb:4 | Gm:4 | A:4 | A7:4 |"""
THEME_BF = """
    A4:1.5 C5:0.5 F5:2 | E5:0.75 D5:0.25 C5:1 G5:2 | A5:1.5 G5:0.5 F5:1 D5:1 | C5:3 r:1 |
    A4:1.5 C5:0.5 F5:2 | E5:0.75 D5:0.25 C5:1 Bb5:2 | A5:1 G5:0.5 F5:0.5 E5:1 G5:1 | A5:4 |"""
SEQ_C = "F4:1.5 A4:0.5 D5:2 | r:4 | G4:1.5 Bb4:0.5 Eb5:2 | r:4 | A4:1.5 C5:0.5 F5:2 | r:4 | Bb4:1.5 D5:0.5 G5:2 | A4:1 C#5:1 E5:1 G5:1 |"
ECHO_C = "r:4 | D6:1.5 A5:0.5 F5:2 | r:4 | Eb6:1.5 Bb5:0.5 G5:2 | r:4 | F6:1.5 C6:0.5 A5:2 | r:4 | r:4 |"


def build_battle():
    s = Song("battle", 126, 40)
    chs = chords(BATTLE_CH)
    A = at(5, THEME_AM, 0.85)
    A2 = at(13, THEME_AM, 0.9)
    B = at(21, THEME_BF, 0.95)
    C = at(29, SEQ_C, 0.9)
    E = at(29, ECHO_C, 0.7)
    T = at(37, "D5:4 | D5:4 | C#5:4 | E5:2 G5:2 |", 0.85)

    s.bus("tbn", level=-1.5, send=0.25, hp_hz=50)
    s.bus("horn", level=-2.5, send=0.3, hp_hz=90, eq=[("peak", 450.0, 2.0, 0.9)])
    s.bus("tpt", level=-2.5, send=0.3, hp_hz=200)
    s.bus("vlnmel", level=-6.0, send=0.3, hp_hz=200)
    s.bus("stab", level=-6.0, send=0.25, hp_hz=80)
    s.bus("pad", level=-10.0, send=0.35, hp_hz=150)
    s.bus("choir", level=-9.0, send=0.45, hp_hz=130)
    s.bus("ost", level=-5.0, send=0.15, hp_hz=45)
    s.bus("vln16", level=-9.0, send=0.2, hp_hz=250)
    s.bus("synth", level=-11.0, send=0.25, hp_hz=200)
    s.bus("sbass", level=-6.5, send=0.05, lp_hz=2500)
    s.bus("kick", level=-5.0, send=0.08)
    s.bus("snare", level=-8.0, send=0.18)
    s.bus("hat", level=-17.0, send=0.1)
    s.bus("toms", level=-9.0, send=0.2)
    s.bus("taiko", level=-8.0, send=0.2)
    s.bus("timp", level=-8.0, send=0.25)
    s.bus("cym", level=-15.0, send=0.3)
    s.bus("anvil", level=-15.0, send=0.3, hp_hz=200)
    s.bus("boom", level=-9.0, send=0.3)
    s.bus("fx", level=-16.0, send=0.4, hp_hz=200)

    # melody
    s.play("tbn", I.trombone, shift(A, -12), human=0.004)
    s.play("tbn", I.trombone, shift(C, -12), human=0.004)
    s.play("horn", I.horn, A, human=0.004, pan=-0.15)
    s.play("horn", I.horn, shift(B, -12), human=0.004, pan=-0.15)
    s.play("horn", I.horn, shift(T, -12), human=0.004, pan=-0.15)
    s.play("horn", I.horn, at(13, "D4:2 F4:2 | C4:2 E4:2 | D4:2 D4:2 | E4:2 C#4:2 | F4:2 A4:2 | C4:2 G4:2 | A4:2 G4:2 | F4:4 |", 0.8),
           pan=-0.3, human=0.004)
    s.play("tpt", I.trumpet, shift(A2, 12), human=0.004, pan=0.12)
    s.play("tpt", I.trumpet, B, human=0.004, pan=0.12)
    s.play("tpt", I.trumpet, E, human=0.004, pan=0.3, bright=0.8)
    s.play("tpt", I.trumpet, T, human=0.004, pan=0.12)
    s.play("vlnmel", I.lead_strings, shift(A2, 12), human=0.004, pan=0.2)
    s.play("vlnmel", I.lead_strings, shift(B, 12), human=0.004, pan=0.2)
    # harmony
    s.play("stab", I.trombone, stabs(chs, 4, 4, [(0, 0.75, 1.0), (1.5, 0.5, 0.75), (3, 0.5, 0.85)], 45, 62, b0=0), human=0.003, spread=0.4)
    s.play("stab", I.horn, stabs(chs, 8, 4, [(0, 0.5, 0.95), (2.5, 0.5, 0.7)], 55, 70, b0=28), human=0.003, spread=0.4)
    s.play("stab", I.trombone, stabs(chs, 4, 4, [(0, 0.75, 1.0), (1.5, 0.5, 0.75), (2.5, 0.5, 0.8), (3.5, 0.5, 0.9)], 45, 62, b0=36),
           human=0.003, spread=0.4)
    s.play("pad", I.strings, pad_events(chs, 55, 76, 4, 0.6, 0.1), attack=0.25, release=0.6, cutoff=2600)
    s.play("choir", I.choir, pad_events([c for c in chs if 80 <= c.beat < 144], 52, 72, 4, 0.7, 0.15), vowel="a", attack=0.3, release=0.8)
    # ostinati
    gallop = ["r", "r", "8", "r", "r", "8", "r", "8", "r", "r", "8", "r", "r", "8", "5", "8"]
    s.play("ost", I.spiccato, ostinato(chs, 40, 4, 0.25, gallop, lo=38, vel=(0.9, 0.62)), human=0.002, length=0.12, cutoff=3000)
    v16 = chord_tones_seq(chs, 12, 16, 4, 0.25, [0, 1, 2, 1, 3, 2, 1, 2], 62, 81, vel=(0.62, 0.45)) + \
        chord_tones_seq(chs, 36, 4, 4, 0.25, [0, 1, 2, 3, 4, 3, 2, 1], 62, 86, vel=(0.7, 0.5))
    s.play("vln16", I.spiccato, v16, human=0.002, length=0.09, cutoff=3600)
    syn = chord_tones_seq(chs, 0, 12, 4, 0.25, [0, 2, 1, 2, 3, 2, 1, 2], 62, 84, vel=(0.7, 0.5)) + \
        chord_tones_seq(chs, 28, 12, 4, 0.25, [0, 2, 1, 2, 3, 2, 1, 2], 62, 84, vel=(0.7, 0.5))
    s.play("synth", I.synth_pulse, syn, human=0.0, pan=-0.35, cutoff=2600, decay=0.07, gate_len=0.1)
    s.play("sbass", I.synth_bass, ostinato(chs, 40, 4, 0.5, ["r", "8", "r", "8", "r", "8", "r", "8"], lo=26, vel=(0.9, 0.7)),
           human=0.0, cutoff=900)
    # drums
    k = Kit(s.rng)
    for bar in range(40):
        o = bar * 4
        sec = 0 if bar < 4 else 1 if bar < 12 else 2 if bar < 20 else 3 if bar < 28 else 4 if bar < 36 else 5
        if sec == 4:   # half-time development: taiko + toms carry it
            kp = ((0, 1.0), (2.5, 0.7))
        elif sec in (2, 3):
            kp = ((0, 1.0), (0.75, 0.55), (1.5, 0.75), (2, 0.95), (3.5, 0.6))
        else:
            kp = ((0, 1.0), (1.5, 0.7), (2, 0.9), (2.75, 0.5))
        for off, v in kp:
            s.hit("kick", k.get("k", lambda: I.kick(1.0, s.rng, "big")) * v, o + off)
        if sec == 4:
            s.hit("snare", k.get("sn", lambda: I.snare(1.0, s.rng)), o + 2, pan=0.1)
        else:
            s.hit("snare", k.get("sn", lambda: I.snare(1.0, s.rng)), o + 1, pan=0.1)
            s.hit("snare", k.get("sn", lambda: I.snare(1.0, s.rng)), o + 3, pan=0.1)
            if sec in (1, 2, 3):   # march ghost notes
                for off, v in ((0.75, 0.25), (2.25, 0.2), (2.75, 0.3), (3.75, 0.25)):
                    s.hit("snare", k.get("sn", lambda: I.snare(1.0, s.rng)) * v, o + off, pan=0.1)
        if sec in (2, 3, 5):
            for j in range(8):
                s.hit("hat", k.get("h", lambda: I.hat(1.0, s.rng)) * (0.9 if j % 2 else 0.5), o + j * 0.5, pan=0.35)
        if sec in (3, 4):
            for off, v in ((0, 1.0), (1.5, 0.55), (2, 0.85), (3, 0.6), (3.5, 0.7)):
                s.hit("taiko", k.get("t", lambda: I.taiko(1.0, s.rng)) * v, o + off, pan=-0.1)
        c = chord_at(chs, o)
        if bar == 0 or chord_at(chs, o - 4).sym != c.sym or bar % 4 == 0:
            s.hit("timp", I.timpani(mtof(c.bass_note(38)), 0.85, s.rng), o, pan=-0.2)
        if sec in (1, 2) and bar % 2 == 1:
            s.hit("anvil", k.get("a", lambda: I.anvil(1.0, s.rng, 410.0, 0.7)), o + 3.5, pan=0.4)
        if bar in (0, 4, 12, 20, 28, 36):
            s.hit("cym", k.get("cr", lambda: I.crash(1.0, s.rng, 2.6)), o, pan=-0.3)
        if bar in (11, 19, 27, 35, 39):
            for j, f in enumerate((165, 131, 110, 87)):
                s.hit("toms", I.tom(f, 0.85, s.rng), o + 2 + j * 0.5, pan=0.4 - 0.25 * j)
        if sec == 4 and bar % 2 == 1:
            for j, f in enumerate((147, 123)):
                s.hit("toms", I.tom(f, 0.8, s.rng), o + 3 + j * 0.5, pan=0.2 - 0.3 * j)
    snare_roll(s, "snare", k, 19 * 4 + 2, 2, 0.2, 0.8)
    snare_roll(s, "snare", k, 39 * 4, 4, 0.15, 0.9, rate=6)
    for bar in (0, 20, 36):
        s.hit("boom", I.boom(1.0, s.rng, 70, 28, 2.5), bar * 4)
    riser(s, "fx", 18 * 4, 8)
    riser(s, "fx", 38 * 4, 8)
    rev_crash(s, "cym", 20 * 4, 4)
    rev_crash(s, "cym", 40 * 4, 4)
    return s, hall(31, 2.2, 1.0, 0.018), -15.5


# ───────────────────────────── critical ─────────────────────────────
CRIT_CH = """
    Dm:4 | Eb/D:4 | Dm:4 | Eb/D:4 |
    Dm:4 | F:2 Eb:2 | Bb:2 Gm:2 | A7:4 | Dm:4 | A7:2 Dm:2 | Gm:2 A7:2 | Dm:4 |
    Dm:4 | F:2 Eb:2 | Bb:2 Gm:2 | A7:4 | Dm:4 | A7:2 Dm:2 | Gm:2 A7:2 | Dm:4 |
    Bb:4 | Bbm:4 | Dm/A:4 | G#dim7:4 | Gm:4 | Eb:4 | A7:4 | A7:4 |
    Dm:4 | Eb:4 | Dm:4 | A7:4 |"""
CRIT_MOTIF = """
    F3:1.5 A3:0.5 D4:2 | C4:0.75 Bb3:0.25 A3:1 Eb4:2 | D4:1.5 C4:0.5 Bb3:1 G3:1 | A3:4 |
    F3:1.5 A3:0.5 D4:2 | C#4:0.75 D4:0.25 E4:1 F4:2 | G4:1.5 F4:0.5 E4:1 C#4:1 | D4:4 |"""
CRIT_CLIMB = """
    F5:1.5 D5:0.5 Bb4:2 | F5:1.5 Db5:0.5 Bb4:2 | F5:1.5 D5:0.5 A4:2 | F5:1.5 D5:0.5 B4:2 |
    G5:1.5 D5:0.5 Bb4:2 | G5:1.5 Eb5:0.5 Bb4:2 | A5:2 G5:1 E5:1 | C#5:2 E5:1 A5:1 |"""


def build_critical():
    s = Song("critical", 126, 32)
    chs = chords(CRIT_CH)
    A = at(5, CRIT_MOTIF, 0.9)
    A2 = at(13, CRIT_MOTIF, 0.95)
    D = at(21, CRIT_CLIMB, 0.95)

    s.bus("tbn", level=-1.0, send=0.25, hp_hz=40)
    s.bus("horn", level=-3.5, send=0.3, hp_hz=80, eq=[("peak", 450.0, 2.0, 0.9)])
    s.bus("tpt", level=-2.5, send=0.3, hp_hz=200)
    s.bus("vlnmel", level=-6.0, send=0.3, hp_hz=200)
    s.bus("warn", level=-13.0, send=0.35, hp_hz=300)
    s.bus("stab", level=-6.0, send=0.25, hp_hz=70)
    s.bus("choir", level=-7.0, send=0.45, hp_hz=110)
    s.bus("pad", level=-11.0, send=0.35, hp_hz=150)
    s.bus("ost", level=-4.5, send=0.15, hp_hz=40)
    s.bus("synth", level=-10.0, send=0.25, hp_hz=200)
    s.bus("sbass", level=-6.0, send=0.05, lp_hz=2200)
    s.bus("kick", level=-4.5, send=0.08)
    s.bus("snare", level=-8.0, send=0.18)
    s.bus("hat", level=-17.0, send=0.1)
    s.bus("toms", level=-8.0, send=0.2)
    s.bus("taiko", level=-7.0, send=0.2)
    s.bus("timp", level=-7.5, send=0.25)
    s.bus("cym", level=-15.0, send=0.3)
    s.bus("anvil", level=-14.0, send=0.3, hp_hz=200)
    s.bus("boom", level=-8.0, send=0.3)
    s.bus("fx", level=-16.0, send=0.4, hp_hz=200)

    s.play("tbn", I.trombone, A, human=0.004)
    s.play("tbn", I.trombone, A2, human=0.004)
    s.play("horn", I.horn, shift(A, 12), human=0.004, pan=-0.15, gain=0.8)
    s.play("horn", I.horn, shift(D, -12), human=0.004, pan=-0.2)
    s.play("tpt", I.trumpet, shift(A2, 24), human=0.004, pan=0.12)
    s.play("tpt", I.trumpet, D, human=0.004, pan=0.12)
    s.play("vlnmel", I.lead_strings, shift(A2, 24), human=0.004, pan=0.2)
    s.play("vlnmel", I.lead_strings, shift(D, 12), human=0.004, pan=0.2)
    s.play("tbn", I.trombone, at(29, "D3:4 | Eb3:4 | D3:4 | C#3:2 E3:2 |", 0.95), human=0.003)
    warn = []
    for bar in list(range(0, 4)) + list(range(28, 32)):
        warn += [(bar * 4, nn("A5"), 2, 0.55), (bar * 4 + 2, nn("Bb5"), 2, 0.6)]
    s.play("warn", I.trem_strings, warn, pan=0.3, rate=14.0, attack=0.05, release=0.3, cutoff=4500)
    s.play("stab", I.trombone, stabs(chs, 4, 4, [(0, 0.5, 1.0), (0.75, 0.25, 0.7), (1.5, 0.5, 0.85), (3, 0.5, 0.9)], 43, 60, b0=0),
           human=0.003, spread=0.4)
    s.play("stab", I.trombone, stabs(chs, 4, 4, [(0, 0.5, 1.0), (0.75, 0.25, 0.7), (1.5, 0.5, 0.85), (2.5, 0.5, 0.8), (3.5, 0.5, 0.9)],
                                     43, 60, b0=28), human=0.003, spread=0.4)
    s.play("choir", I.choir, pad_events([c for c in chs if c.beat < 16 or c.beat >= 80], 50, 70, 4, 0.75, 0.15), vowel="o",
           attack=0.4, release=0.8)
    s.play("pad", I.strings, pad_events(chs, 55, 76, 4, 0.6, 0.1), attack=0.2, release=0.5, cutoff=2400)
    s.play("ost", I.spiccato, ostinato(chs, 32, 4, 0.25, ["r", "r", "b2", "r", "8", "r", "b2", "r"], lo=38, vel=(0.92, 0.66)),
           human=0.002, length=0.1, cutoff=2800)
    s.play("synth", I.synth_pulse, chord_tones_seq(chs, 0, 32, 4, 0.25, [0, 1, 2, 3, 2, 1, 0, 1], 62, 82, vel=(0.75, 0.55)),
           human=0.0, pan=-0.35, cutoff=3000, decay=0.06, gate_len=0.09)
    s.play("sbass", I.synth_bass, ostinato(chs, 32, 4, 0.25, ["r", None, "r", "8", "r", None, "r", "8"], lo=26, vel=(0.95, 0.7),
                                           which="root"), human=0.0, cutoff=1100, decay=0.08)
    k = Kit(s.rng)
    for bar in range(32):
        o = bar * 4
        sec = 0 if bar < 4 else 1 if bar < 12 else 2 if bar < 20 else 3 if bar < 28 else 4
        for off, v in ((0, 1.0), (0.5, 0.55), (1.5, 0.75), (2, 0.95), (2.5, 0.55), (3.5, 0.7)):
            s.hit("kick", k.get("k", lambda: I.kick(1.0, s.rng, "big")) * v, o + off)
        s.hit("snare", k.get("sn", lambda: I.snare(1.0, s.rng)), o + 1, pan=0.1)
        s.hit("snare", k.get("sn", lambda: I.snare(1.0, s.rng)), o + 3, pan=0.1)
        for off, v in ((1.75, 0.3), (3.25, 0.25), (3.75, 0.35)):
            s.hit("snare", k.get("sn", lambda: I.snare(1.0, s.rng)) * v, o + off, pan=0.1)
        for j in range(16 if sec in (2, 3) else 8):
            st = 0.25 if sec in (2, 3) else 0.5
            s.hit("hat", k.get("h", lambda: I.hat(1.0, s.rng)) * (0.85 if j % 2 else 0.45), o + j * st, pan=0.35)
        for off, v in ((0, 1.0), (0.75, 0.5), (1.5, 0.7), (2, 0.9), (2.75, 0.5), (3.5, 0.75)):
            if sec != 0 or off in (0, 2):
                s.hit("taiko", k.get("t", lambda: I.taiko(1.0, s.rng)) * v, o + off, pan=-0.1)
        c = chord_at(chs, o)
        s.hit("timp", I.timpani(mtof(c.bass_note(38)), 0.9, s.rng), o, pan=-0.2)
        if bar % 2 == 1:
            s.hit("anvil", k.get("a", lambda: I.anvil(1.0, s.rng, 370.0, 0.8)), o + 2.5, pan=0.4)
        if bar in (0, 4, 12, 20, 28):
            s.hit("cym", k.get("cr", lambda: I.crash(1.0, s.rng, 2.6)), o, pan=-0.3)
        if bar in (3, 11, 19, 27, 31):
            for j, f in enumerate((175, 147, 123, 98, 82, 73)):
                s.hit("toms", I.tom(f, 0.9, s.rng), o + 1 + j * 0.5, pan=0.4 - 0.16 * j)
    for bar in (0, 12, 20, 28):
        s.hit("boom", I.boom(1.0, s.rng, 66, 26, 2.6), bar * 4)
    timp_roll(s, "timp", mtof(45), 27 * 4, 4, 0.2, 0.9)
    snare_roll(s, "snare", k, 31 * 4 + 2, 2, 0.2, 0.85)
    riser(s, "fx", 26 * 4, 8, 200, 7000)
    rev_crash(s, "cym", 32 * 4, 3)
    return s, hall(41, 2.4, 1.0, 0.02), -15.5


# ───────────────────────────── victory ─────────────────────────────
def build_victory():
    s = Song("victory", 108, 11, tail=5.0, loop=False)
    mel = parse("r:2 A4:1/3 A4:1/3 A4:1/3 A4:1 |"
                "F#4:1.5 A4:0.5 D5:2 | C#5:0.75 B4:0.25 A4:1 E5:2 | F#5:1.5 E5:0.5 D5:1 B4:1 | A4:3 A4:1/3 A4:1/3 A4:1/3 |"
                "F#4:1.5 A4:0.5 D5:2 | C#5:0.75 B4:0.25 A4:1 G5:2 | F#5:1 E5:0.5 D5:0.5 E5:2 | D5:4 |"
                "D5:2 E5:2 | F#5:4 |", vel=0.9)
    chs = chords("A:4 | D:4 | F#m:2 A:2 | Bm:2 G:2 | Asus4:2 A:2 | D:4 | F#m:2 Em7:2 | D/A:2 A7:2 | D:4 | Bb:2 C:2 | D:4 |")
    s.bus("tpt", level=-1.0, send=0.35, hp_hz=200)
    s.bus("horn", level=-3.0, send=0.35, hp_hz=90, eq=[("peak", 450.0, 2.0, 0.9)])
    s.bus("vln", level=-4.0, send=0.4, hp_hz=180)
    s.bus("pad", level=-7.0, send=0.4, hp_hz=120)
    s.bus("low", level=-5.0, send=0.25, hp_hz=35)
    s.bus("stab", level=-6.0, send=0.3, hp_hz=70)
    s.bus("choir", level=-8.0, send=0.5, hp_hz=130)
    s.bus("harp", level=-10.0, send=0.4, hp_hz=100)
    s.bus("glock", level=-14.0, send=0.5)
    s.bus("timp", level=-7.0, send=0.3)
    s.bus("snare", level=-11.0, send=0.25)
    s.bus("bd", level=-9.0, send=0.15)
    s.bus("cym", level=-13.0, send=0.4)

    s.play("tpt", I.trumpet, mel, human=0.004)
    s.play("horn", I.horn, shift(mel, -12), human=0.004, pan=-0.2)
    s.play("vln", I.lead_strings, shift(window(mel, 4, 44), 12), human=0.004, pan=0.2)
    s.play("pad", I.strings, pad_events(chs, 55, 76, 4, 0.75, 0.1), attack=0.12, release=1.2, cutoff=3000)
    s.play("low", I.strings, [(c.beat, [c.bass_note(38), c.bass_note(38) + 12], c.dur + 0.05, 0.85) for c in chs],
           attack=0.08, release=0.9, cutoff=1500, voices=3)
    s.play("low", I.bass_sub, [(c.beat, c.bass_note(26), c.dur, 0.85) for c in chs], attack=0.03, release=1.0)
    s.play("stab", I.trombone, [(c.beat, voicing(c, 43, 60, None, 3), c.dur * 0.95, 0.8) for c in chs if c.beat >= 36], human=0.003, spread=0.4)
    s.play("choir", I.choir, pad_events([c for c in chs if c.beat >= 32], 55, 74, 4, 0.8, 0.1), vowel="a", attack=0.3, release=1.5)
    s.play("harp", I.harp, [(39.0 + 0.0625 * i, m, 1.0, 0.45 + 0.04 * i) for i, m in enumerate([62, 66, 69, 74, 78, 81, 86, 90])],
           human=0.0, bright=0.5)
    s.play("glock", I.glass, [(40, [nn("D6"), nn("F#6"), nn("A6")], 2, 0.7)], t60=2.5)
    k = Kit(s.rng)
    timp_roll(s, "timp", mtof(45), 0, 4, 0.2, 0.85)
    snare_roll(s, "snare", k, 2, 2, 0.2, 0.7)
    for bar in range(1, 9):
        o = bar * 4
        s.hit("bd", k.get("bd", lambda: I.kick(0.9, s.rng, "big")), o)
        s.hit("bd", k.get("bd", lambda: I.kick(0.9, s.rng, "big")) * 0.75, o + 2)
        for off, v in ((0, 0.9), (1, 0.5), (1.5, 0.35), (2, 0.7), (3, 0.6), (3.5, 0.4), (3.75, 0.45)):
            s.hit("snare", k.get("sn", lambda: I.snare(1.0, s.rng), 6) * v, o + off, pan=0.1)
        c = chord_at(chs, o)
        s.hit("timp", I.timpani(mtof(c.bass_note(38)), 0.85, s.rng), o, pan=-0.2)
    s.hit("cym", I.crash(1.0, s.rng, 3.0), 4, pan=0.3)
    s.hit("cym", I.crash(0.8, s.rng, 3.0), 20, pan=-0.3)
    s.hit("timp", I.timpani(mtof(38), 1.0, s.rng, T=3.0), 32, pan=-0.2)
    timp_roll(s, "timp", mtof(38), 36, 4, 0.3, 0.9)
    snare_roll(s, "snare", k, 38, 2, 0.3, 0.9)
    s.hit("timp", I.timpani(mtof(38), 1.0, s.rng, T=3.5), 40, pan=-0.2)
    s.hit("bd", I.kick(1.0, s.rng, "big"), 40)
    s.hit("cym", I.crash(1.0, s.rng, 4.0), 40, pan=0.2)
    timp_roll(s, "timp", mtof(38), 41, 2.5, 0.5, 0.15)
    return s, hall(51, 3.0, 1.4, 0.025), -15.5


# ───────────────────────────── defeat ─────────────────────────────
def build_defeat():
    s = Song("defeat", 63, 4, tail=6.0, loop=False)
    mel = parse("F4:1.5 A4:0.5 D5:2 | C5:0.75 Bb4:0.25 A4:1 E4:2 | Bb4:1.5 A4:0.5 G4:1 E4:1 | D4:4 |", vel=0.6)
    chs = chords("Dm:4 | F/A:2 A:2 | Bb:2 Gm6:2 | Dm:4 |")
    s.bus("horn", level=0.0, send=0.5, hp_hz=90, eq=[("peak", 450.0, 2.0, 0.9)])
    s.bus("pad", level=-5.0, send=0.55, hp_hz=90, lp_hz=3500)
    s.bus("cello", level=-6.0, send=0.45, hp_hz=50)
    s.bus("spad", level=-11.0, send=0.6, hp_hz=120)
    s.bus("drone", level=-10.0, send=0.3, lp_hz=400)
    s.bus("choir", level=-9.0, send=0.6, hp_hz=120)
    s.bus("timp", level=-9.0, send=0.4)
    s.play("horn", I.horn, mel, human=0.008, bright=0.7, vib=0.004)
    s.play("pad", I.strings, pad_events(chs, 53, 72, 4, 0.5, 0.3), attack=1.0, release=2.5, cutoff=1600)
    s.play("cello", I.strings, parse("D3:4 | A2:4 | G2:2 E2:2 | D2:4 |", vel=0.6), attack=0.4, release=2.0, cutoff=1200, voices=3)
    s.play("spad", I.synth_pad, pad_events(chs, 57, 74, 3, 0.45, 0.5), attack=2.0, release=3.0, cutoff=900)
    s.play("drone", I.bass_sub, [(0, nn("D1"), 16, 0.6)], attack=1.5, release=3.0, decay=4.0, sustain=0.8)
    s.play("choir", I.choir, [(12, [nn("D4"), nn("F4"), nn("A4")], 4, 0.55)], vowel="u", attack=1.2, release=3.0)
    s.hit("timp", I.timpani(mtof(38), 0.6, s.rng, T=3.0), 0, pan=-0.2)
    s.hit("timp", I.timpani(mtof(38), 0.45, s.rng, T=3.5), 12, pan=-0.2)
    return s, hall(61, 3.6, 1.4, 0.035, hi_cut=8000), -18.0


TRACKS = {
    "title": build_title, "approach": build_approach, "battle": build_battle,
    "critical": build_critical, "victory": build_victory, "defeat": build_defeat,
}
LOOPED = {"title", "approach", "battle", "critical"}
# tempo map the runtime needs for bar-synced switches (AudioMan reads the same numbers)
TEMPO = {"title": (80, 4), "approach": (126, 4), "battle": (126, 4), "critical": (126, 4), "victory": (108, 4), "defeat": (63, 4)}


def bars_of(name):
    return {"title": 26, "approach": 32, "battle": 40, "critical": 32, "victory": 11, "defeat": 4}[name]


def render_track(key: str, verbose=False):
    song, ir, target = TRACKS[key]()
    return {key: song.render(ir, target, verbose=verbose)}
