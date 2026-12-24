#!/usr/bin/env python3
"""艦橋の小物のGLBを全部作り直すスクリプト。必要なライブラリは numpy だけ。

使い方:  python3 make_props.py [出力先フォルダ]     (省略時はこのファイルと同じ場所)

形の寸法はミリメートルで書き、書き出すときに 1単位=1m に直す。Yが上。
各部品は閉じた立体で作る（レンズの面と定規の目盛り線だけは薄い1枚の面）。
"""
import json, struct, sys
from pathlib import Path
import numpy as np

LIMIT = 1500
# 色は見本用の仮の値。ゲーム側で名前を見て付け直す前提。
MATERIALS = {
    "metal_dark": dict(c=(0.035, 0.037, 0.040), m=0.6, r=0.45),
    "brass":      dict(c=(0.560, 0.380, 0.140), m=1.0, r=0.30),
    "glass":      dict(c=(0.020, 0.035, 0.055), m=0.0, r=0.05),
    "leather":    dict(c=(0.022, 0.020, 0.018), m=0.0, r=0.75),
    "ceramic":    dict(c=(0.780, 0.790, 0.760), m=0.0, r=0.15),
}
MD, BR, GL, LE, CE = MATERIALS


# ---------------------------------------------------------------- 形の道具
def ear_clip(p):
    """2次元の多角形（反時計回り）を三角形に分ける。へこみがあってもよい。"""
    idx, out = list(range(len(p))), []
    cr = lambda a, b, c: (b[0]-a[0])*(c[1]-a[1]) - (b[1]-a[1])*(c[0]-a[0])
    while len(idx) > 3:
        best = None
        for k in range(len(idx)):
            i, j, l = idx[k-1], idx[k], idx[(k+1) % len(idx)]
            a, b, c = p[i], p[j], p[l]
            if cr(a, b, c) <= 1e-9:
                continue
            if any(cr(a, b, p[m]) >= -1e-9 and cr(b, c, p[m]) >= -1e-9 and cr(c, a, p[m]) >= -1e-9
                   for m in idx if m not in (i, j, l)):
                continue
            e = [np.linalg.norm(np.subtract(u, v)) for u, v in ((a, b), (b, c), (c, a))]
            q = cr(a, b, c) / max(e)**2          # 細長い三角形を避ける
            if best is None or q > best[0]:
                best = (q, k, (i, j, l))
        if best is None:
            raise ValueError("多角形を分けられない")
        out.append(best[2]); idx.pop(best[1])
    return out + [tuple(idx)]


class Part:
    """ひとつの部品。closed=True なら閉じた立体として向きを自動でそろえる。"""
    def __init__(self, v, f, m, crease=50, closed=True):
        self.v, self.f, self.m = np.array(v, float), np.array(f, int), list(m)
        self.crease, self.closed = crease, closed
        if closed and self.volume() < 0:
            self.f = self.f[:, ::-1]

    def volume(self):
        a, b, c = (self.v[self.f[:, k]] for k in range(3))
        return float(np.einsum("ij,ij->i", a, np.cross(b, c)).sum() / 6)

    def map(self, fn):
        return Part(fn(self.v.copy()), self.f, self.m, self.crease, self.closed)

    def move(self, x=0, y=0, z=0):
        return self.map(lambda v: v + (x, y, z))

    def turn(self, axis, deg, about=(0, 0, 0)):
        R = rot(axis, deg)
        return self.map(lambda v: (v - about) @ R.T + about)

    def mirror_x(self):
        q = Part(self.v * (-1, 1, 1), self.f[:, ::-1], self.m, self.crease, self.closed)
        return q


def rot(axis, deg):
    a = np.radians(deg); c, s = np.cos(a), np.sin(a)
    return np.array({"x": [[1, 0, 0], [0, c, -s], [0, s, c]],
                     "y": [[c, 0, s], [0, 1, 0], [-s, 0, c]],
                     "z": [[c, -s, 0], [s, c, 0], [0, 0, 1]]}[axis])


def loft(rings, mats, cap0, cap1, crease=50):
    """同じ点数の輪をつないで側面を張り、両端をふさぐ。mats は輪と輪の間ごとの材質。"""
    n, v, f, m = len(rings[0]), np.concatenate(rings), [], []
    for k, mat in enumerate(mats):
        for i in range(n):
            j = (i + 1) % n
            a, b, c, d = k*n+i, k*n+j, (k+1)*n+j, (k+1)*n+i
            f += [(a, b, c), (a, c, d)]; m += [mat]*2
    for ring, base, mat, flip in ((rings[0], 0, cap0, True), (rings[-1], (len(rings)-1)*n, cap1, False)):
        # 端の面に沿った2次元の座標に直して三角形に分ける
        c = ring - ring.mean(0)
        nrm = sum(np.cross(c[i], c[(i+1) % n]) for i in range(n)); nrm /= np.linalg.norm(nrm)
        ux = c[0] - nrm*(c[0] @ nrm); ux /= np.linalg.norm(ux); uy = np.cross(nrm, ux)
        for t in ear_clip(np.stack([c @ ux, c @ uy], 1)):
            t = [base + q for q in t]
            f.append(t[::-1] if flip else t); m.append(mat)
    return Part(v, f, m, crease)


def circle(r, n, y=0.0, phase=0.0):
    a = 2*np.pi*(np.arange(n) + phase)/n
    return np.stack([r*np.sin(a), np.full(n, y), r*np.cos(a)], 1)


def lathe(prof, mats, cap0, cap1, n, phase=0.0, crease=50):
    """Y軸まわりの回転体。prof は (半径, 高さ) の列。"""
    return loft([circle(r, n, y, phase) for r, y in prof], mats, cap0, cap1, crease)


def disc(r, y, n, mat, bulge=0.0, up=True, phase=0.0):
    """レンズ用の1枚の面。bulge だけ真ん中がふくらむ。法線は丸いレンズとして付く。"""
    v = np.vstack([circle(r, n, y, phase), [[0, y + bulge, 0]]])
    f = [(i, (i+1) % n, n) for i in range(n)]
    p = Part(v, f if up else [t[::-1] for t in f], [mat]*n, 80, closed=False)
    return p


def inset(p, d):
    """多角形を内側へ d だけ縮める（角は延長線で合わせる）。"""
    p = np.array(p, float); a = p - np.roll(p, 1, 0); b = np.roll(p, -1, 0) - p
    na, nb = (np.stack([-e[:, 1], e[:, 0]], 1)/np.linalg.norm(e, axis=1)[:, None] for e in (a, b))
    s = na + nb
    return p + d * 2*s/np.einsum("ij,ij->i", s, s)[:, None]


def prism(outline, y0, y1, mat, top=0.0, bot=0.0, crease=50, edge=None):
    """XZ平面の輪郭（X, Z）を y0 から y1 まで立ち上げる。top/bot は面取りの幅。"""
    p = np.array(outline, float)
    area = np.sum(p[:, 0]*np.roll(p[:, 1], -1) - np.roll(p[:, 0], -1)*p[:, 1])
    if area < 0:
        p = p[::-1]
    lay = lambda q, y: np.stack([q[:, 0], np.full(len(q), y), q[:, 1]], 1)
    rings, mats = [], []
    if bot: rings.append(lay(inset(p, bot), y0)); mats.append(edge or mat)
    rings += [lay(p, y0 + bot), lay(p, y1 - top)]; mats.append(mat)
    if top: rings.append(lay(inset(p, top), y1)); mats.append(edge or mat)
    return loft(rings, mats, mat, mat, crease)


def round_poly(pts, radii, k=2):
    """角を k 分割で丸めた多角形。"""
    out, n = [], len(pts); pts = np.array(pts, float)
    for i in range(n):
        p, r = pts[i], radii[i]
        if r <= 0: out.append(p); continue
        a, b = pts[i-1]-p, pts[(i+1) % n]-p
        a /= np.linalg.norm(a); b /= np.linalg.norm(b)
        h = np.arccos(np.clip(a @ b, -1, 1))/2
        A, B = p + a*r/np.tan(h), p + b*r/np.tan(h)
        c = p + (a+b)/np.linalg.norm(a+b)*r/np.sin(h)
        t0 = np.arctan2(*(A-c)[::-1]); dt = np.arctan2(*(B-c)[::-1]) - t0
        dt = (dt + np.pi) % (2*np.pi) - np.pi
        out += [c + r*np.array([np.cos(t0+dt*q/k), np.sin(t0+dt*q/k)]) for q in range(k+1)]
    return np.array(out)


def align(part, origin, direction, up_hint=(1, 0, 0)):
    """Y軸向きに作った部品を direction の向きに置く。"""
    y = np.array(direction, float); y /= np.linalg.norm(y)
    x = np.array(up_hint, float); x -= y*(x @ y); x /= np.linalg.norm(x)
    M = np.stack([x, y, np.cross(x, y)], 1)
    return part.map(lambda v: v @ M.T + np.array(origin, float))


def slot_screw(r, y0, y1, gap, mat, n=5):
    """すりわり付きの小ねじ。半月形を2つ並べて溝を見せる。"""
    out = []
    a0 = np.arcsin(gap/2/r)
    for s in (0, np.pi):
        a = np.linspace(a0, np.pi - a0, n) + s
        out.append(prism(np.stack([r*np.cos(a), r*np.sin(a)], 1), y0, y1, mat))
    return out


# ---------------------------------------------------------------- 双眼鏡 7x50
def binoculars():
    IPD2, HZ = 32.0, 24.0                 # 接眼の間隔の半分、蝶番の位置
    # プリズム箱を上から見た輪郭: 3つの円を包む形（写真から測った比率）
    circ = [((32, 0), 19.0), ((78, -6.0), 13.0), ((49, 24.5), 12.0)]
    dirs = []
    for i in range(3):                    # 隣どうしの円の外側の接線の向き
        (c0, r0), (c1, r1) = circ[i], circ[(i+1) % 3]
        d = np.subtract(c1, c0); L = np.hypot(*d)
        dirs.append(np.arctan2(d[1], d[0]) - np.arccos((r0 - r1)/L))
    def outline(off, y):
        out = []
        for i, k in enumerate((5, 5, 4)):
            a0, a1 = dirs[i-1], dirs[i]
            a1 = a0 + (a1 - a0) % (2*np.pi)
            (cx, cz), r = circ[i]
            out += [(cx + (r+off)*np.cos(a), y, cz + (r+off)*np.sin(a)) for a in np.linspace(a0, a1, k)]
        return np.array(out)[::-1]
    half = [loft([outline(-9, 49), outline(0.9, 58), outline(1.4, 62.4), outline(0, 63.2),
                  outline(0, 126.4), outline(0, 130), outline(-1.1, 131)],
                 [LE, BR, BR, LE, MD, BR], LE, MD, 40)]
    # 対物側の筒。接眼の中心より外へ27mmずれる（ポロプリズムのずれ）
    OX = IPD2 + 27
    half.append(lathe([(27.6, 56), (28.4, 11), (29.6, 10.4), (29.3, 0), (25.6, 5.5)],
                      [LE, MD, MD, MD], LE, MD, 18).move(OX))
    half.append(disc(25.7, 4.6, 18, GL, -1.8, up=False).move(OX))
    # 接眼部: 首、視度調整の輪、目当て、くぼみ、レンズ
    half.append(lathe([(14.5, 130), (14.5, 137), (17.2, 138.4), (17.2, 155), (18.4, 158), (19.4, 183.6), (18.2, 186), (12.2, 178)],
                      [MD]*3 + [BR] + [MD]*3, MD, MD, 14).move(IPD2))
    half.append(disc(12.3, 178.7, 14, GL, 1.6).move(IPD2))
    # 蝶番: 上下の腕と軸
    arm = [(0, 35), (8.5, 32.5), (17, 28.6), (37, 31), (25, 14), (12, 11.6), (0, 11.2)]
    arm = arm + [(-x, z) for x, z in arm[-2:0:-1]]
    mid = [prism(arm, 117, 126, MD, top=1.0), prism(arm, 56.5, 65.5, MD, top=1.0),
           lathe([(6.5, 53), (5.2, 58), (5.2, 122), (9.6, 123), (9.6, 131.5), (8.2, 133)], [MD]*4 + [BR], MD, MD, 10).move(z=HZ)]
    return half + [p.mirror_x() for p in half] + mid


# ---------------------------------------------------------------- 平行定規 18インチ
def parallel_rule():
    LEN, W, T, GAP = 457.0, 32.0, 5.0, 26.0       # 長さ、1枚の幅、厚み、開き
    PD, LK = 9.0, 76.0                            # 軸の位置（内側の縁から）、腕の長さ
    X0 = (-170.0, 96.0)                           # 腕の軸（奥の板）のX
    closed_dx = np.sqrt(LK**2 - (2*PD)**2)
    ang = np.arcsin((2*PD + GAP)/LK); open_dx = LK*np.cos(ang)
    slip = open_dx - closed_dx                    # 開くと手前の板が横にずれる量
    parts = []

    def blade(marks):
        # 板の内側の縁を z=0、外側を z=-W とした奥の板。閉じたとき腕が入る切り欠き付き
        pts, rad = [(-LEN/2, -W), (LEN/2, -W), (LEN/2, 0)], [2.5, 2.5, 2.5]
        for x in X0[::-1]:
            pts += [(x+58, 0), (x+8, -13.0), (x+8, 0)]; rad += [0, 2.5, 0]
        pts += [(-LEN/2, 0)]; rad += [2.5]
        body = prism(round_poly(pts, rad, 2), 0, T, MD, top=0.6, bot=0.4, crease=40)
        # 目盛り: 真ん中の印から放射状に引いた角度の線（marks は 角度と線の長さ）
        ticks_v, ticks_f = [], []
        def tick(a, b, w=0.9):
            a, b = np.array(a, float), np.array(b, float); d = (b-a)/np.linalg.norm(b-a)
            s = np.array([-d[1], d[0]])*w/2; k = len(ticks_v)
            ticks_v.extend([(q[0], T + 0.12, q[1]) for q in (a-s, a+s, b+s, b-s)])
            ticks_f.extend([(k, k+1, k+2), (k, k+2, k+3)])
        for deg, n in marks:
            t = np.radians(deg); u = np.array([np.cos(t), -np.sin(t)])
            R = min(W/np.sin(t), (LEN/2)/max(abs(np.cos(t)), 1e-9))
            tick(u*(R-1.6/np.sin(t)), u*(R - 1.6/np.sin(t) - n))
        tk = Part(ticks_v, ticks_f, [BR]*len(ticks_f), closed=False)
        a, b, c = (tk.v[tk.f[:, k]] for k in range(3))
        if np.cross(b-a, c-a)[0, 1] < 0: tk.f = tk.f[:, ::-1]
        out = [body, tk]
        for x in X0:                              # 軸を隠す丸い真鍮の板とねじ
            out.append(lathe([(7.8, T-0.4), (7.8, T+0.7), (7.1, T+1.2)], [BR]*2, BR, BR, 16).move(x, 0, -PD))
            out += [q.turn("y", 25).move(x, 0, -PD) for q in slot_screw(3.2, T+1.0, T+1.8, 0.9, MD)]
        # つまみ
        out.append(lathe([(5.2, T-0.4), (5.2, T+0.8), (2.6, T+1.6), (2.9, T+3.2), (5.0, T+4.6), (4.2, T+6.0)],
                         [BR]*5, BR, BR, 14).move(0, 0, -W/2 - 2))
        return out

    # 奥の板は10度ごとの分度器、手前の板は羅針盤の方位（11.25度ごと）
    A = blade([(d, 11 if d == 90 else 8 if d % 30 == 0 else 5) for d in range(10, 171, 10)])
    B = blade([(k*11.25, 11 if k == 8 else 8 if k % 4 == 0 else 5) for k in range(1, 16)])
    B = [p.turn("y", 180) for p in B]             # 手前の板は半回転した形
    # 半回転した板の軸は x=-X0。腕が届く位置まで横へずらして合わせる
    shift = X0[1] + open_dx + X0[0]
    A = [p.move(z=-GAP/2) for p in A]
    B = [p.move(shift, 0, GAP/2) for p in B]
    parts = A + B
    for x in X0:                                  # 腕
        a = np.linspace(np.pi/2, 3*np.pi/2, 6); w = 5.5
        o = np.concatenate([np.stack([w*np.cos(a), w*np.sin(a)], 1), np.stack([LK - w*np.cos(a), -w*np.sin(a)], 1)])
        parts.append(prism(o, 1.6, 3.6, BR, top=0.4).turn("y", -np.degrees(ang)).move(x, 0, -GAP/2 - PD))
    return parts


# ---------------------------------------------------------------- ディバイダー 180mm
def dividers():
    HALF = 11.0                                   # 片脚の開き（度）
    parts = []
    def leg():
        # 長さ方向(-Z から +Z) に断面を並べる。x: 半幅, y: 半厚, off: 中心のずれ
        st = [(4, 4.4, 1.9, 2.2), (12, 3.7, 2.6, 3.4), (20, 3.6, 3.3, 3.9), (30, 2.2, 3.3, 5.0), (50, 1.9, 3.1, 5.2),
              (64, 2.2, 2.9, 4.4), (74, 3.2, 2.8, 3.2), (100, 2.8, 2.5, 2.6), (128, 2.1, 2.1, 1.9)]
        rings = []
        for z, hx, hy, off in st:
            c = min(hx, hy)*0.45
            o = [(hx, hy-c), (hx-c, hy), (-hx+c, hy), (-hx, hy-c), (-hx, -hy+c), (-hx+c, -hy), (hx-c, -hy), (hx, -hy+c)]
            rings.append(np.array([(off+x, y, z) for x, y in o]))
        ps = [loft(rings, [BR]*(len(st)-1), BR, BR, 35)]
        # 針を留める輪と、鋼の針。針先は脚の合わせ目(x=0)に来る
        d = np.array([-1.9, 0, 52.0])
        ps.append(align(lathe([(2.5, -4), (3.0, -3.4), (3.0, 1.4), (2.3, 2.2)], [BR]*3, BR, BR, 12), (1.9, 0, 128), d))
        ps.append(align(lathe([(1.7, 0), (1.55, 14), (1.15, 34), (0.12, 52.0)], [MD]*3, MD, MD, 10), (1.9, 0, 128), d))
        # 針を締める小ねじ
        ps.append(align(lathe([(1.2, 0), (1.2, 3.0), (2.4, 3.4), (2.4, 5.0), (2.0, 5.4)], [MD]*4, MD, MD, 12), (4.1, 0, 122), (1, 0, 0.0), (0, 1, 0)))
        return ps
    L = leg()
    for s in (1, -1):
        for p in L:
            parts.append((p if s > 0 else p.mirror_x()).turn("y", s*HALF))
    # 頭: 3枚重ねの蝶番と、両面のねじ
    parts.append(lathe([(7.6, -4.2), (8.2, -3.6), (8.2, -1.5), (7.5, -1.2), (7.5, 1.2), (8.2, 1.5), (8.2, 3.6), (7.6, 4.2)],
                       [BR]*7, BR, BR, 24, crease=35))
    for s in (0, 180):
        parts.append(lathe([(4.6, 4.0), (4.6, 4.7), (4.2, 5.0)], [MD]*2, MD, MD, 12).turn("x", s))
        parts += [q.turn("y", 35).turn("x", s) for q in slot_screw(3.6, 4.8, 5.4, 0.9, MD, 5)]
    # 机に置いた姿勢: 頭の下の面と、脚のいちばん低い所が同じ高さに触れるように傾ける
    head, far = np.concatenate([p.v for p in parts if p.v[:, 2].max() < 12]), np.concatenate([p.v for p in parts if p.v[:, 2].max() > 100])
    a0, a1 = 0.0, 5.0
    for _ in range(40):
        a = (a0 + a1)/2; R = rot("x", a).T
        if (far @ R)[:, 1].min() > (head @ R)[:, 1].min(): a0 = a
        else: a1 = a
    return [p.turn("x", a) for p in parts]


# ---------------------------------------------------------------- 伝声管（壁付け）
def voice_pipe():
    R, ZP, N = 19.0, 70.0, 12                     # 管の半径（外径38mm）、壁から管の中心まで
    PHI, RB = 55.0, 60.0                          # 口の傾き、上の曲がりの半径
    Y0, Y1 = -150.0, 85.0                         # 壁から出る高さ、曲がり始めの高さ
    path = [((0, Y0, 3), (0, 0, 1))]
    r0 = 36.0
    for t in np.radians(np.linspace(0, 90, 5)):
        path.append(((0, Y0 + r0*(1-np.cos(t)), ZP - r0 + r0*np.sin(t)), (0, np.sin(t), np.cos(t))))
    for t in np.radians(np.linspace(0, PHI, 4)):
        path.append(((0, Y1 + RB*np.sin(t), ZP + RB*(1-np.cos(t))), (0, np.cos(t), np.sin(t))))
    rings = []
    for c, d in path:
        d = np.array(d, float); e1 = np.array([1.0, 0, 0]); e2 = np.cross(d, e1)
        a = 2*np.pi*np.arange(N)/N
        rings.append(np.array(c) + R*(np.cos(a)[:, None]*e1 + np.sin(a)[:, None]*e2))
    parts = [loft(rings, [BR]*(len(rings)-1), BR, BR)]
    end, d = np.array(path[-1][0], float), np.array(path[-1][1], float)
    u = np.array([0, d[2], -d[1]])                # 口の縁の、上（壁側）の向き
    # ラッパ口。外側から縁で折り返し、内側をのどまで
    horn = [(24.5, -8), (24.5, 6), (21.0, 7.5), (23.5, 42), (31, 80), (45, 106), (58, 119.5),
            (56, 122), (42.5, 108), (28.5, 80), (19.5, 40)]
    parts.append(align(lathe(horn, [BR]*(len(horn)-1), BR, MD, 22), end, d))
    # ふた。上の縁の蝶番で開いた姿勢
    TH = 121.5; hinge = end + d*(TH + 2.0) + u*64.0
    def lid_side(p):                              # 閉じた位置に置いてから開く
        p = align(p, end + d*TH, d)
        return p.turn("x", -152, hinge)
    lid = lathe([(48, 0.4), (50, 1.2), (57.5, 1.2), (58, 4.2), (14, 8.4)], [LE, BR, BR, BR], LE, BR, 22)
    knob = lathe([(3.4, 7.5), (3.4, 12), (6, 14.5), (5.2, 17)], [BR]*3, BR, BR, 6)
    arm = prism([(-8, 50), (8, 50), (8, 66), (-8, 66)], 1.6, 5.4, BR)
    sgn = 1 if (align(arm, (0, 0, 0), d).v @ u).mean() > 0 else -1
    if sgn < 0: arm = arm.turn("y", 180)
    parts += [lid_side(lid), lid_side(knob), lid_side(arm)]
    pin = lathe([(3.6, -15), (3.6, 15)], [BR], BR, BR, 8)
    parts.append(align(pin, hinge, (1, 0, 0), (0, 1, 0)))
    for s in (-1, 1):                             # 口の側の蝶番の耳
        ear = prism([(s*9.2, 52), (s*13.6, 52), (s*13.6, 66.5), (s*9.2, 66.5)], -4.0, 4.0, BR)
        ear = ear if sgn > 0 else ear.turn("y", 180)
        parts.append(align(ear, end + d*(TH - 0.5), d))
    # 壁のフランジ（管が隔壁を抜ける所）とボルト
    out = (0, 0, 1)
    parts.append(align(lathe([(45, 0), (45, 6), (43.5, 7.5)], [BR]*2, BR, BR, 16), (0, Y0, 0), out))
    bolt = lathe([(6.2, 0), (6.2, 4.6), (5.0, 5.6)], [MD]*2, MD, MD, 6)
    for k in range(4):
        a = np.pi/4 + k*np.pi/2
        parts.append(align(bolt, (34*np.cos(a), Y0 + 34*np.sin(a), 7.2), out))
    # 管を壁に留める金具
    YB = 40.0
    pad = prism(round_poly([(-44, -16), (44, -16), (44, 16), (-44, 16)], [6]*4, 2), 0, 6, MD, top=1.0)
    parts.append(align(pad, (0, YB, 0), out))
    parts.append(align(prism([(-9, -7), (9, -7), (9, 7), (-9, 7)], 5, ZP - 12, MD), (0, YB, 0), out))
    parts.append(lathe([(21.6, -9), (22.8, -7.8), (22.8, 7.8), (21.6, 9)], [MD]*3, MD, MD, 12, phase=0.0).move(0, YB, ZP))
    for s in (-1, 1):
        parts.append(align(bolt, (s*31, YB, 5.8), out))
    cy = (Y0 - 45 + YB + 16)/2                    # 壁に付く範囲（フランジ下端〜金具上端）の中心
    return [p.move(y=-cy) for p in parts]


# ---------------------------------------------------------------- 湯のみ
def yunomi():
    # 口径73mm、高さ72mm。高台の裏もへこませ、縁は丸める
    prof = [(17.0, 3.4), (19.2, 0.5), (20.6, 0.0), (21.9, 0.7), (22.5, 4.6), (27.5, 8.0), (32.0, 14.5), (34.2, 24), (35.4, 42), (36.3, 69.6),
            (35.9, 71.6), (34.9, 72.0), (33.9, 71.2), (32.4, 44), (30.6, 22), (25.0, 11.5), (14.0, 8.2)]
    n = 44
    return [lathe(prof, [CE]*(len(prof)-1), CE, CE, n)]


# ---------------------------------------------------------------- 法線と書き出し
def corner_normals(p):
    """角ごとの法線。折れ目が crease 度より急なら分け、平らな広い面ほど強く効かせる
    （面取りの帯だけがなめらかに変わり、平らな面は平らに見える）。"""
    v, f = p.v, p.f
    n = np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]])
    area = np.linalg.norm(n, axis=1)/2; n = n/(2*area[:, None])
    grp = list(range(len(f)))                     # 同じ平面でつながる三角形をまとめる
    def find(a):
        while grp[a] != a: a = grp[a]
        return a
    edges = {}
    for i, t in enumerate(f):
        for a, b in ((t[0], t[1]), (t[1], t[2]), (t[2], t[0])):
            j = edges.setdefault((min(a, b), max(a, b)), i)
            if j != i and n[i] @ n[j] > np.cos(np.radians(0.6)): grp[find(i)] = find(j)
    ga = np.zeros(len(f))
    for i in range(len(f)): ga[find(i)] += area[i]
    at = {}
    for i, t in enumerate(f):
        for k in range(3):
            a, b = v[t[(k+1) % 3]] - v[t[k]], v[t[(k+2) % 3]] - v[t[k]]
            w = np.arccos(np.clip(a @ b/np.linalg.norm(a)/np.linalg.norm(b), -1, 1))
            at.setdefault(int(t[k]), []).append((i, w*ga[find(i)]))
    lim, out = np.cos(np.radians(p.crease)), np.zeros((len(f), 3, 3))
    for i, t in enumerate(f):
        for k in range(3):
            s = sum(n[j]*w for j, w in at[int(t[k])] if n[i] @ n[j] >= lim)
            out[i, k] = s/np.linalg.norm(s)
    return out


def write_glb(path, name, parts, center):
    allv = np.concatenate([p.v for p in parts])
    lo, hi = allv.min(0), allv.max(0)
    off = np.array([-(lo[0]+hi[0])/2, -lo[1], -(lo[2]+hi[2])/2]) if center else np.zeros(3)
    buckets = {}
    for p in parts:
        nr = corner_normals(p)
        for t, m, cn in zip(p.f, p.m, nr):
            buckets.setdefault(m, []).append((np.round((p.v[t] + off)*1e-3, 7), np.round(cn, 5)))
    blob, views, acc, prims, tris = bytearray(), [], [], [], 0
    def add(arr, target, comp, typ, mm=False):
        views.append(dict(buffer=0, byteOffset=len(blob), byteLength=arr.nbytes, target=target))
        a = dict(bufferView=len(views)-1, componentType=comp, count=len(arr) if typ == "VEC3" else arr.size, type=typ)
        if mm: a["min"], a["max"] = arr.min(0).tolist(), arr.max(0).tolist()
        acc.append(a); blob.extend(arr.tobytes()); blob.extend(b"\0"*(-len(blob) % 4))
        return len(acc)-1
    used = [m for m in MATERIALS if m in buckets]
    for m in used:
        key, vs, ns, idx = {}, [], [], []
        for P, Nn in buckets[m]:
            for a, b in zip(P, Nn):
                k = (*a, *b)
                if k not in key: key[k] = len(vs); vs.append(a); ns.append(b)
                idx.append(key[k])
        ns = np.array(ns); ns /= np.linalg.norm(ns, axis=1)[:, None]
        tris += len(idx)//3
        prims.append(dict(attributes=dict(POSITION=add(np.array(vs, "<f4"), 34962, 5126, "VEC3", True),
                                          NORMAL=add(ns.astype("<f4"), 34962, 5126, "VEC3")),
                          indices=add(np.array(idx, "<u2"), 34963, 5123, "SCALAR"), material=used.index(m), mode=4))
    mats = [dict(name=m, pbrMetallicRoughness=dict(baseColorFactor=[*MATERIALS[m]["c"], 1.0],
                 metallicFactor=MATERIALS[m]["m"], roughnessFactor=MATERIALS[m]["r"])) for m in used]
    g = dict(asset=dict(version="2.0", generator="make_props.py"), scene=0, scenes=[dict(nodes=[0])],
             nodes=[dict(name=name, mesh=0)], meshes=[dict(name=name, primitives=prims)], materials=mats,
             accessors=acc, bufferViews=views, buffers=[dict(byteLength=len(blob))])
    js = json.dumps(g, separators=(",", ":")).encode(); js += b" "*(-len(js) % 4)
    Path(path).write_bytes(struct.pack("<4sII", b"glTF", 2, 28 + len(js) + len(blob)) + struct.pack("<I4s", len(js), b"JSON") + js
                           + struct.pack("<I4s", len(blob), b"BIN\0") + bytes(blob))
    size = hi - lo
    print(f"{name:14s} 三角形 {tris:5d}  幅x高さx奥行 {size[0]:6.1f} x {size[1]:6.1f} x {size[2]:6.1f} mm  材質 {', '.join(used)}")
    if tris > LIMIT: print(f"  !! {LIMIT}を超えている"); return False
    return True


PROPS = {"binoculars": (binoculars, True), "parallel_rule": (parallel_rule, True), "dividers": (dividers, True),
         "voice_pipe": (voice_pipe, False), "yunomi": (yunomi, True)}

if __name__ == "__main__":
    out = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).resolve().parent
    out.mkdir(parents=True, exist_ok=True)
    ok = [write_glb(out/f"{k}.glb", k, fn(), c) for k, (fn, c) in PROPS.items()]
    sys.exit(0 if all(ok) else 1)
