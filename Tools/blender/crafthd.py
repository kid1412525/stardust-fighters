# High-detail builders for the small craft (used by craft.py). Outlines come from craft_shapes.py; paint, panel lines, rivets and markings
# are drawn separately by livery.py and projected in the game, so the painted parts here are plain white with baked occlusion.
# Helper coordinates are the game's (x right, y up, z forward, metres); B() turns a point into Blender's axes.
import bpy, bmesh, math, os, sys, random
from mathutils import Vector, Matrix
from starkit import *
from craft_shapes import *

WHITE = '#ffffff'
OPEN = True                                                       # cut the office open (cockpit.py takes the closed skin)
BLACKC, IRON, IRON2, BARE = '#1d2024', '#2c3036', '#3d434a', '#8d9298'


def B(p):
    return Vector((-p[0], -p[2], p[1]))


def grid(name, rows, close=False, cap0=False, cap1=False, col=WHITE, emit=0.0, jit=0.0):
    """Skin over rows of points (game axes). close = each row is a ring."""
    bm = bmesh.new()
    R = [[bm.verts.new(B(p)) for p in r] for r in rows]
    n = len(R[0])
    for a, b in zip(R[:-1], R[1:]):
        for i in range(n if close else n - 1):
            j = (i + 1) % n
            q = [a[i], a[j], b[j], b[i]]
            try:
                bm.faces.new(q)
            except ValueError:
                pass
    if cap0:
        bm.faces.new(R[0])
    if cap1:
        bm.faces.new(list(reversed(R[-1])))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    return finish(bm, name, col=col, emit=emit, jit=jit, smooth=True)


def face_to(ob, ref):
    """Turns every face of an open sheet toward ref(centre) (Blender axes): single sheets have no outside of their own."""
    for p in ob.data.polygons:
        if p.normal.dot(Vector(ref(p.center))) < 0:
            p.flip()
    ob.data.update()
    return ob


def tubeg(name, pts, r, col, segs=10, **kw):
    return sweep(name, [B(p) for p in pts], r, segs=segs, col=col, jit=0, **kw)


def turned(name, prof, at=(0, 0, 0), col=IRON, segs=40, emit=0.0, cap=False):
    """Surface of revolution about the fore-and-aft axis: prof = [(radius, z)]."""
    return lathe(name, prof, segs=segs, cap=cap, rot=(90, 0, 0), loc=B(at), col=col, emit=emit, jit=0)


def boxg(name, size, at, col, rot=(0, 0, 0), bevel=0.0, emit=0.0):
    return box(name, (size[0], size[2], size[1]), loc=B(at), rot=(rot[0], rot[2], -rot[1]), col=col, bevel=bevel, emit=emit, jit=0)


def frange(a, b, step):
    n = max(1, int(round(abs(b - a) / step)))
    return [a + (b - a) * i / n for i in range(n + 1)]


class HD:
    def __init__(self, name, team, cls, seg=44, step=0.16, foiln=20):
        self.name, self.team, self.cls, self.s = name, team, cls, SHAPES[name]
        self.seg, self.step, self.foiln = seg, step, foiln
        self.body, self.dark, self.light, self.glass, self.engines = [], [], [], [], []
        self.crew = []
        self.P = PAL[team]
        self.well = None                                          # (front, rear) of the opening cut into the fuselage under the glass

    # —— skins ——
    def ring(self, sec, z, x0=0.0, y0=0.0, seg=None):
        w, u, d, c, e = sec
        n = seg or self.seg
        out = []
        for i in range(n):
            a = 2 * math.pi * (i + 0.5) / n
            ca, sa = math.cos(a), math.sin(a)
            x = w * math.copysign(abs(ca) ** (2 / e), ca)
            y = c + (u if sa > 0 else d) * math.copysign(abs(sa) ** (2 / e), sa)
            out.append((x0 + x, y0 + y, z))
        return out

    def fuselage(self, key='fus', x0=0.0, y0=0.0, seg=None, cap=(False, False)):
        keys = self.s[key]['keys'] if isinstance(self.s[key], dict) else self.s[key]
        z0, z1 = keys[0][0], keys[-1][0]
        zs = frange(z0, z1, self.step)
        if keys[0][1] < 0.05:                                     # pointed nose: finer stations at the tip
            L = keys[1][0] - keys[0][0]
            zs = [z0 + L * 1.6 * (k / 7) ** 2 for k in range(7)] + [z for z in zs if z < z0 + L * 1.6 - 0.05]
        if key == 'fus' and self.well and OPEN:
            return self._opened(keys, zs, cap)
        self.body.append(grid('Fus', [self.ring(section(self.s, z, key), z, x0, y0, seg) for z in zs], close=True, cap0=cap[0], cap1=cap[1]))

    # —— the office: the skin cut open under the glass, a tub, a panel, a seat and somebody in it ——
    def sill(self, z):
        """Half width and height of the opening's edge: where the glass stands on the skin."""
        K = self.s['canopy']
        w, u, d, c, e = section(self.s, z)
        x = min(max(pchip(K, min(max(z, K[-1][0]), K[0][0]))[0] * 0.985, 0.03), w * 0.92)
        return x, c + u * (1 - (x / w) ** e) ** (1 / e)

    def _opened(self, keys, zs, cap):
        s, K = self.s, self.s['canopy']
        zf, zr = self.well
        extra = [zf, zr, K[0][0], K[-1][0]] + [K[0][0] - (K[0][0] - zf) * i / 6 for i in range(1, 6)]
        zs = sorted([z for z in zs if all(abs(z - q) > 0.035 for q in extra)] + [q for q in extra], reverse=True)
        nl, nt = int(self.seg * 0.84), 14
        rows = []
        for z in zs:
            w, u, d, c, e = section(s, z)
            x, y = self.sill(z)
            a0 = math.acos((x / w) ** (e / 2))
            an = [a0 - (math.pi + 2 * a0) * i / nl for i in range(nl + 1)] + [math.pi - a0 - (math.pi - 2 * a0) * j / nt for j in range(1, nt)]
            row = []
            for a in an:
                ca, sa = math.cos(a), math.sin(a)
                row.append((w * math.copysign(abs(ca) ** (2 / e), ca), c + (u if sa > 0 else d) * math.copysign(abs(sa) ** (2 / e), sa), z))
            rows.append(row)
        bm = bmesh.new()
        R = [[bm.verts.new(B(p)) for p in r] for r in rows]
        n, under = len(R[0]), []
        for k, (a, b) in enumerate(zip(R[:-1], R[1:])):
            hole = zs[k] <= zf + 1e-4 and zs[k + 1] >= zr - 1e-4
            deck = zs[k] <= K[0][0] + 1e-4 and zs[k + 1] >= K[-1][0] - 1e-4
            for i in range(n):
                top = i >= nl
                if top and hole:
                    continue
                j = (i + 1) % n
                bm.faces.new((a[i], a[j], b[j], b[i]))
                under.append(top and deck)
        if cap[0]:
            bm.faces.new(R[0]); under.append(False)
        if cap[1]:
            bm.faces.new(list(reversed(R[-1]))); under.append(False)
        for f in list(bm.verts):
            if not f.link_faces:
                bm.verts.remove(f)
        dk, wh = hexc('#3b4138' if self.team == 'B' else '#2c2b2c'), hexc(WHITE)
        self.body.append(finish(bm, 'Fus', col=lambda co, nn, fi: dk if fi < len(under) and under[fi] else wh, jit=0, smooth=True))

    def office(self, seats, floor=0.42, panel=True):
        """Tub, instrument panel, seats and crew. seats = [(z of the seat's back, facing: 1 ahead, -1 astern)]."""
        if not OPEN:
            return
        zf, zr = self.well
        s, K = self.s, self.s['canopy']
        tub, dark = ('#4a5442' if self.team == 'B' else '#3b3634'), '#15171a'
        rows = []
        for z in frange(zf, zr, 0.12):
            x, y = self.sill(z)
            f = min(y - 0.12, floor)
            half = [(x, y - 0.004), (x - 0.028, y - 0.030), (x - 0.034, y - 0.16), (x - 0.050, lerp(y, f, 0.6)), (x - 0.10, f + 0.02), (x * 0.45, f)]
            rows.append([(p[0], p[1], z) for p in half] + [(-p[0], p[1], z) for p in reversed(half)])
        self.dark.append(face_to(grid('Tub', rows, col=lambda co, nn, fi: mix(tub, dark, min(1.0, max(0.0, (0.95 - (co.z - floor) / 0.55) * 0.8)))), lambda c_: (-c_.x, 0, 0.12)))
        for z, d in ((zf, 1), (zr, -1)):                          # its ends
            x, y = self.sill(z)
            w, u, dd, c, e = section(s, z)
            arc = [(x * t, c + u * (1 - min(1.0, abs(x * t) / w) ** e) ** (1 / e) - 0.004, z) for t in [1 - 2 * i / 12 for i in range(13)]]
            wall = [[(p[0], p[1], z) for p in arc], [(p[0] * 0.80, floor, z) for p in arc]]
            self.dark.append(face_to(grid('End', wall, col=dark if d > 0 else tub), lambda c_: (0, d, 0)))
        # stringers and boxes along the sides, a coaming of leather along the edge
        for sg in (1, -1):
            self.dark.append(tubeg('Coaming', [(sg * (self.sill(z)[0] - 0.006), self.sill(z)[1] + 0.006, z) for z in frange(zf, zr, 0.12)], 0.017, '#2a211c', segs=8))
        if panel:
            x, y = self.sill(zf)
            top = pchip(K, zf)[1] * 0.42 + self.s['cy']
            # the panel under its hood, dials alight
            hw = x * 0.93
            pz = zf - 0.10
            prof = [(-1, 0.0), (-0.96, 0.55), (-0.70, 0.88), (-0.30, 1.0), (0.30, 1.0), (0.70, 0.88), (0.96, 0.55), (1, 0.0)]
            y0 = y - 0.05
            self.dark.append(face_to(grid('Panel', [[(hw * a, y0 + (top - y0) * b, pz) for a, b in prof], [(hw * 0.86 * a, floor + 0.12, pz + 0.10) for a, b in prof]], col='#101214'), lambda c_: (0, 1, 0)))
            round_ = lambda c_: Vector((c_.x, 0, c_.z - y0 + 0.05))
            self.dark.append(face_to(grid('Hood', [[(hw * 1.03 * a, y0 + (top + 0.022 - y0) * b, z) for a, b in prof] for z in (zf + 0.26, zf + 0.10, pz - 0.10)], col='#1b1c1f'), round_))
            self.dark.append(face_to(grid('HoodIn', [[(hw * 1.01 * a, y0 + (top + 0.010 - y0) * b, z) for a, b in prof] for z in (zf + 0.26, pz - 0.10)], col='#0a0b0c'), lambda c_: -round_(c_)))
            for (gx, gy, gr) in ((-0.56, 0.42, 0.050), (0.0, 0.60, 0.062), (0.56, 0.42, 0.050), (-0.28, 0.40, 0.036), (0.28, 0.40, 0.036), (-0.30, 0.76, 0.030), (0.30, 0.76, 0.030)):
                at = (hw * gx, y0 + (top - y0) * gy, 0)
                self.dark.append(turned('Dial', [(gr * 1.18, pz - 0.001), (gr * 1.18, pz - 0.014), (gr, pz - 0.014), (gr, pz - 0.004)], at=at, col=IRON2, segs=20))
                self.light.append(face_to(turned('DialFace', [(gr, pz - 0.006), (0, pz - 0.006)], at=at, col=mix(self.P['glow2'], '#20303a', 0.62), emit=0.42, segs=20), lambda c_: (0, 1, 0)))
            self.dark.append(boxg('Sight', (0.095, 0.085, 0.15), (0, top + 0.055, zf + 0.02), '#16181b', bevel=0.012))
        for z, face in seats:
            self.seat(z, face, floor)

    def seat(self, z, face, floor):
        s, K = self.s, self.s['canopy']
        roof = self.s['cy'] + pchip(K, z + 0.06 * face)[1]
        yp = roof - 0.085 - 0.925                                  # the helmet clears the glass by a hand's breadth
        w = min(0.235, self.sill(z)[0] - 0.09)
        f = lambda x, y, d: (x, yp + y, z + d * face)              # d: ahead of the seat's back
        P = self.P
        # bucket seat, its back rising into the headrest
        back = [(0.0, w * 0.92, 0.0), (0.18, w, -0.02), (0.40, w * 0.98, -0.055), (0.58, w * 0.80, -0.085), (0.66, w * 0.62, -0.095)]
        rows = []
        for h, hw, d in back:
            rows.append([f(hw * math.sin(t), h, d + 0.075 * (1 - math.cos(t))) for t in [math.radians(a) for a in (-80, -50, -25, 0, 25, 50, 80)]])
        self.dark.append(face_to(grid('SeatBack', rows, col='#4b4f45' if self.team == 'B' else '#35322f'), lambda c_: (-c_.x * 1.5, -face * 0.4, 0)))
        self.dark.append(face_to(grid('SeatShell', [[f(p[0] * 1.03, p[1] - yp, (p[2] - z) * face - 0.012) for p in r] for r in rows], col='#5a5f55' if self.team == 'B' else '#403c38'), lambda c_: (c_.x * 1.5, face * 0.4, 0)))
        self.dark.append(boxg('Pan', (w * 1.9, 0.09, 0.44), f(0, 0.02, 0.24), '#33362f', bevel=0.03))
        self.dark.append(boxg('Armour', (w * 1.10, 0.50, 0.030), f(0, 0.70, -0.150), IRON2, bevel=0.012))
        self.dark.append(boxg('Rest', (0.205, 0.165, 0.085), f(0, 0.785, -0.108), '#5b2f22', bevel=0.030))
        for sg in (1, -1):
            self.dark.append(tubeg('Brace', [f(sg * w * 0.50, 0.92, -0.160), f(sg * w * 0.62, 0.42, -0.42), f(sg * w * 0.66, 0.10, -0.46)], 0.018, IRON2, segs=8))
        self.pilot(f, w, floor - yp)

    def pilot(self, f, w, deck=-0.3):
        """Suit, straps, gloves, helmet with a dark visor. f maps (x, height above the pan, ahead of the seat's back) to the craft."""
        blue = self.team == 'B'
        suit, dark, strap = ('#8b8467', '#5c5845', '#d8d2bd') if blue else ('#4b4a4d', '#2f2e31', '#9c3a30')
        C = self.crew
        body = [(0.04, 0.150, 0.125, 0.150), (0.16, 0.145, 0.112, 0.135), (0.30, 0.165, 0.118, 0.125), (0.42, 0.185, 0.122, 0.112), (0.50, 0.180, 0.108, 0.100), (0.555, 0.125, 0.085, 0.095), (0.585, 0.082, 0.078, 0.098), (0.62, 0.074, 0.074, 0.102)]
        C.append(grid('Suit', [[f(a * math.cos(t), h, d + b * math.sin(t)) for t in [2 * math.pi * i / 22 for i in range(22)]] for h, a, b, d in body], close=True, cap1=True, col=suit))
        C.append(grid('Collar', [[f(r * math.cos(t), h, 0.102 + r * math.sin(t)) for t in [2 * math.pi * i / 22 for i in range(22)]] for h, r in ((0.590, 0.088), (0.602, 0.108), (0.640, 0.106), (0.652, 0.088))], close=True, col='#a9adb0'))
        reach = min(w, 0.22)
        for sg in (1, -1):
            hand = (0.035, 0.215, 0.455) if sg > 0 else (-reach - 0.02, 0.235, 0.420)
            C.append(tubeg('Arm', [f(sg * 0.150, 0.485, 0.098), f(sg * 0.205, 0.455, 0.105), f(sg * (reach + 0.030), 0.330, 0.150), f(sg * (reach + 0.035), 0.240, 0.215), f((hand[0] + sg * reach) * 0.5 + sg * 0.01, 0.222, 0.340), f(*hand)],
                           [0.068, 0.074, 0.062, 0.056, 0.048, 0.040], suit, segs=12))
            C.append(ico('Glove', r=0.052, sub=2, squash=(1, 1.25, 0.9), loc=B(f(*hand)), col='#3a2a20' if blue else '#1c1c1e', jit=0))
            ank = max(-0.23, deck + 0.10)                          # feet on the pedals, whatever the depth of the tub
            C.append(tubeg('Leg', [f(sg * 0.085, 0.085, 0.16), f(sg * 0.105, 0.130, 0.36), f(sg * 0.120, 0.140, 0.50), f(sg * 0.120, 0.095, 0.585), f(sg * 0.112, lerp(0.095, ank, 0.55), 0.70), f(sg * 0.105, ank, 0.80)],
                           [0.088, 0.080, 0.070, 0.064, 0.056, 0.048], suit, segs=12))
            C.append(tubeg('Boot', [f(sg * 0.105, ank + 0.07, 0.775), f(sg * 0.105, ank - 0.01, 0.815), f(sg * 0.105, ank - 0.035, 0.90), f(sg * 0.105, ank - 0.020, 0.985)], [0.054, 0.058, 0.048, 0.034], '#2b2320' if blue else '#161618', segs=12))
            C.append(tubeg('Strap', [f(sg * 0.085, 0.560, 0.020), f(sg * 0.087, 0.578, 0.085), f(sg * 0.088, 0.555, 0.150), f(sg * 0.087, 0.500, 0.200), f(sg * 0.084, 0.430, 0.238), f(sg * 0.060, 0.270, 0.256), f(sg * 0.020, 0.140, 0.268)], 0.0135, strap, segs=6))
        C.append(boxg('Buckle', (0.075, 0.060, 0.022), f(0, 0.150, 0.262), '#c7b27a', bevel=0.008))
        # the head: shell, visor, the gap between them, mask and hose
        hy, hd = 0.770, 0.128
        shell, band = ('#ece8da', '#2350a6') if blue else ('#2a292c', '#b32b20')
        def head(a, e, k=1.0):
            ca, sa, ce, se = math.cos(a), math.sin(a), math.cos(e), math.sin(e)
            return f(0.128 * k * sa * ce, hy + 0.148 * k * (se if se > 0 else se * 0.90), hd + 0.150 * k * ca * ce)
        els = [math.radians(-62 + 152 * i / 14) for i in range(15)]
        azs = [2 * math.pi * i / 36 for i in range(36)]
        C.append(grid('Helmet', [[head(a, e) for a in azs] for e in els], close=True, cap1=True, col=shell))
        hc = B(f(0, hy, hd))
        stripe = []                                               # a stripe over the crown, two fingers wide
        for i in range(27):
            t = math.radians(43 + (222 - 43) * i / 26)
            stripe.append([f(x, hy + 0.148 * k * (math.sin(t) if math.sin(t) > 0 else 0.9 * math.sin(t)), hd + 0.150 * k * math.cos(t)) for x in (-0.025, -0.009, 0.009, 0.025) for k in (1.012 * math.sqrt(1 - (x / 0.128) ** 2),)])
        C.append(face_to(grid('Stripe', stripe, col=band), lambda c_: c_ - hc))
        rim = [(math.radians(68 * math.copysign(abs(math.cos(t)) ** 0.75, math.cos(t))), math.radians(4 + 33 * math.copysign(abs(math.sin(t)) ** 0.75, math.sin(t)))) for t in [2 * math.pi * i / 40 for i in range(41)]]
        C.append(tubeg('Rim', [head(a, e, 1.012) for a, e in rim], 0.0075, '#8d9194' if blue else '#6a2b25', segs=6, cap=False))
        rows = []
        for r in (1.0, 0.86, 0.6, 0.3, 0.02):
            rows.append([head(a * r, math.radians(4) + (e - math.radians(4)) * r, 1.022 + 0.028 * (1 - r * r)) for a, e in rim[:-1]])
        C.append(face_to(grid('Visor', rows, close=True, cap1=True, col='#0b1016' if blue else '#1c0b08'), lambda c_: c_ - hc))
        for sg in (1, -1):
            C.append(ico('Cup', r=0.046, sub=2, squash=(0.55, 1.1, 1.2), loc=B(f(sg * 0.128, hy - 0.015, hd - 0.010)), col='#6d7276' if blue else '#58595c', jit=0))
        C.append(ico('Mask', r=0.056, sub=2, squash=(1.0, 0.95, 0.85), loc=B(f(0, hy - 0.098, hd + 0.118)), col='#25282c', jit=0))
        C.append(tubeg('Hose', [f(0.0, hy - 0.120, hd + 0.140), f(-0.045, hy - 0.215, hd + 0.150), f(-0.105, hy - 0.345, hd + 0.075), f(-0.150, hy - 0.470, hd + 0.045)], 0.017, '#33373b', segs=8))

    def wing(self, keys='wing', yk='wy', tk='wt', t=None, y=None, m=0.018, n=26):
        """A pair of flying surfaces with a real aerofoil section and rounded tips."""
        s = self.s
        K = s[keys]
        y0, dy = y or s[yk]
        t0, t1 = t or s[tk]
        x0, x1 = K[0][0], K[-1][0]
        xs = [x0 + (x1 - x0) * 0.82 * i / n for i in range(n)] + [x0 + (x1 - x0) * (0.82 + 0.18 * math.sin(math.pi / 2 * k / 9)) for k in range(10)]
        for sg in (1, -1):
            rows = []
            for x in xs:
                le, te = pchip(K, x)
                u = (x - x0) / (x1 - x0)
                f = foil(t0 + (t1 - t0) * u, m, self.foiln)
                ch = max(0.012, le - te)
                rows.append([(sg * x, y0 + dy * u + h * ch, le - c * ch) for c, h in f])
            self.body.append(grid('Wing', rows, close=True, cap1=True))

    def fin(self, keys, x=0.0, t=0.085, n=18, lean=0.0):
        rows = []
        y0, y1 = keys[0][0], keys[-1][0]
        for i in range(n + 1):
            v = i / n
            y = y0 + (y1 - y0) * (v if v < 0.8 else 0.8 + 0.2 * math.sin(math.pi / 2 * (v - 0.8) / 0.2))
            le, te = pchip(keys, y)
            ch = max(0.012, le - te)
            rows.append([(x + h * ch + lean * (y - y0), y, le - c * ch) for c, h in foil(t, 0.0, 14)])
        self.body.append(grid('Fin', rows, close=True, cap1=True))

    def fillet(self, r0=0.10, r1=0.52, aft=1.9, grow=1.0):
        """Fairing between the wing's upper skin and the fuselage: small at the leading edge, wide at the trailing edge, dying away behind it."""
        s = self.s
        rows = {1: [], -1: []}
        xr = s['wing'][0][0]
        le, te = pchip(s['wing'], xr + 0.6)
        zs = frange(le - 0.05, te - aft, 0.16)
        for z in zs:
            behind = min(1.0, max(0.0, (te - z) / aft))
            f = min(1.0, max(0.0, (le - z) / (le - te)))
            r = (r0 + (r1 - r0) * f ** 1.4) * (1.0 - behind) ** 1.2 + 0.012
            zz = max(z, te + 0.03)
            yw = wing_y(s, xr + 0.6 + r * 0.4, zz)
            w, u, d, c, e = section(s, z)
            yw = yw - behind * 0.05
            xf = surf_x(s, min(max(yw, c - d * 0.97), c + u * 0.97), z)
            y1 = min(yw + r * 1.05, c + u * 0.6)
            p1 = (surf_x(s, y1, z) + 0.003, y1)
            x2 = xf + r
            yw2 = (wing_y(s, x2, zz) if behind <= 0 else yw) + 0.004
            p2, pc = (x2, yw2), (xf + 0.004, yw + 0.004)
            for sg in (1, -1):
                rows[sg].append([(sg * ((1 - t) ** 2 * p1[0] + 2 * t * (1 - t) * pc[0] + t * t * p2[0]), (1 - t) ** 2 * p1[1] + 2 * t * (1 - t) * pc[1] + t * t * p2[1], z) for t in [k / 7 for k in range(8)]])
        for sg in (1, -1):
            self.body.append(grid('Fillet', rows[sg]))

    # —— canopy ——
    def can(self, z, a, off=0.0):
        """Point of the canopy skin at z, angle a (deg, 0 = starboard sill, 90 = top), pushed out by off."""
        w, h = pchip(self.s['canopy'], z)
        e = 2.25
        ca, sa = math.cos(math.radians(a)), math.sin(math.radians(a))
        x = w * math.copysign(abs(ca) ** (2 / e), ca)
        y = h * math.copysign(abs(sa) ** (2 / e), sa)
        n = Vector((math.copysign(abs(ca) ** (2 - 2 / e), ca) / max(w, 1e-3), math.copysign(abs(sa) ** (2 - 2 / e), sa) / max(h, 1e-3), 0)).normalized()
        return Vector((x, self.s['cy'] + y, z)) + n * off

    def canopy(self, frames, rails=(40, 140), sill=0.020, fw=0.030, tint='#1b3040', posts=None):
        K = self.s['canopy']
        z0, z1 = K[0][0], K[-1][0]
        self.glass.append(grid('Canopy', [[self.can(z, -28 + 236 * i / 34) for i in range(35)] for z in frange(z0, z1, 0.09)], col=tint))
        for z in frames:                                          # hoops
            sec = [(-1, 0.002), (-1, 0.012), (-0.45, 0.017), (0.45, 0.017), (1, 0.012), (1, 0.002)]
            self.body.append(grid('Hoop', [[self.can(z, -14 + 208 * i / 40, o) + Vector((0, 0, k * fw)) for k, o in sec] for i in range(41)]))
        zf, zr = max(frames), min(frames)
        for a in rails:
            self.body.append(tubeg('Rail', [self.can(z, a, 0.006) for z in frange(zf, zr, 0.14)], 0.0125, WHITE, segs=6))
        for a in (0, 180):
            self.body.append(tubeg('Sill', [self.can(z, a - 5 if a == 0 else a + 5, 0.004) for z in frange(z0 - 0.12, z1 + 0.25, 0.14)], sill, WHITE, segs=8))
        for a in posts or ():                                     # windscreen posts
            self.body.append(tubeg('Post', [self.can(z, a, 0.006) for z in frange(z0 - 0.08, zf, 0.08)], 0.013, WHITE, segs=6))
        self.body.append(tubeg('Foot', [self.can(z0 - 0.10, a, 0.004) for a in range(-10, 191, 10)], 0.016, WHITE, segs=6))

    # —— machinery ——
    def nozzle(self, x, y, z, r, length=None, mirror=False, petals=14, housing=True):
        """Thrust nozzle ending at z: housing ring, petals, a bright throat."""
        ln = length or r * 2.0
        for sg in ((1, -1) if mirror else (1,)):
            at = (sg * x, y, 0)
            pr = [(r * 1.05, z + ln)] if housing else []
            pr += [(r * 1.08, z + ln * 0.92), (r * 1.08, z + ln * 0.66), (r * 1.00, z + ln * 0.62), (r * 1.03, z + ln * 0.57), (r * 0.98, z + ln * 0.25), (r * 0.90, z),
                   (r * 0.84, z), (r * 0.82, z + ln * 0.22), (r * 0.74, z + ln * 0.52), (r * 0.70, z + ln * 0.60)]
            self.dark.append(turned('Nozzle', pr, at=at, col=IRON, segs=36))
            for k in range(petals):
                a = 2 * math.pi * (k + 0.5) / petals
                c, s_ = math.cos(a), math.sin(a)
                self.dark.append(tubeg('Petal', [(sg * x + c * r * 1.045, y + s_ * r * 1.045, z + ln * 0.55), (sg * x + c * r * 0.985, y + s_ * r * 0.985, z + ln * 0.24), (sg * x + c * r * 0.905, y + s_ * r * 0.905, z + 0.004)], r * 0.028, IRON2, segs=5))
            self.light.append(turned('Throat', [(r * 0.74, z + ln * 0.52), (r * 0.46, z + ln * 0.60), (r * 0.44, z + ln * 0.44), (r * 0.20, z + ln * 0.50), (0, z + ln * 0.34)], at=at, col=self.P['glow'], emit=1.0, segs=32))
            self.dark.append(turned('Vane', [(r * 0.60, z + ln * 0.46), (r * 0.64, z + ln * 0.40), (r * 0.56, z + ln * 0.36), (r * 0.52, z + ln * 0.42)], at=at, col=IRON2, segs=32))
            self.engines.append((B((sg * x, y, z)), r))

    def barrel(self, x, y, z0, z1, r=0.05, mirror=True, fair=0.0):
        """Gun: fairing, jacket, muzzle with a flared brake."""
        for sg in ((1, -1) if mirror else (1,)):
            L = z1 - z0
            self.dark.append(turned('Gun', [(r * 1.5, z0), (r * 1.5, z0 + L * 0.30), (r * 1.05, z0 + L * 0.36), (r * 0.92, z0 + L * 0.86), (r * 1.30, z0 + L * 0.88), (r * 1.34, z0 + L * 0.985), (r * 1.1, z1), (r * 0.62, z1), (r * 0.6, z1 - L * 0.06), (0, z1 - L * 0.07)], at=(sg * x, y, 0), col=IRON, segs=14))
            if fair > 0:
                self.body.append(turned('GunFair', [(0.012, z0 - fair * 2.6), (r * 1.7, z0 - fair * 1.2), (r * 2.1, z0 - fair * 0.2), (r * 1.9, z0 + fair * 0.35), (r * 1.55, z0 + fair * 0.5)], at=(sg * x, y, 0), col=WHITE, segs=18))

    def nav(self, x, y, z, r=0.075):
        for sg, c in ((-1, '#ff4a3a'), (1, '#4aff7a')):
            self.light.append(ico('Nav', r=r, sub=2, squash=(1.0, 1.5, 0.8), loc=B((sg * x, y, z)), col=c, emit=1.0, jit=0))
            self.dark.append(turned('NavBase', [(r * 1.15, z - r * 1.6), (r * 1.15, z - r * 0.2), (r * 0.9, z)], at=(sg * x * 0.995, y, 0), col=IRON, segs=12))

    def rcs(self, pts):
        """Attitude jets: small black blocks with two mouths. pts = [(x, y, z, outward (x, y))], mirrored."""
        for (x, y, z, nx, ny) in pts:
            for sg in (1, -1):
                a = math.degrees(math.atan2(nx * sg, ny))
                self.dark.append(boxg('Rcs', (0.13, 0.045, 0.24), (sg * x, y, z), BLACKC, rot=(0, 0, a), bevel=0.012))
                for k in (-1, 1):
                    self.dark.append(boxg('RcsHole', (0.075, 0.050, 0.055), (sg * (x + nx * 0.004), y + ny * 0.004, z + k * 0.06), '#070809', rot=(0, 0, a)))

    def aerial(self, z, y, h, back=0.25, r=0.022):
        self.dark.append(tubeg('Mast', [(0, y - 0.05, z), (0, y + h, z - back)], [r * 1.5, r * 0.7], IRON, segs=8))

    def pitot(self, x, y, z, L=0.95):
        self.dark.append(tubeg('Pitot', [(x, y, z), (x, y - 0.03, z + L * 0.35), (x, y - 0.03, z + L)], [0.020, 0.016, 0.010], IRON2, segs=8))

    def finish(self, tris_l=1500):
        """The four parts, and a light copy of them for the distance."""
        out = [join('Body', self.body, mat=HULL), join('Dark', self.dark, mat=DARK), join('Lights', self.light, mat=GLOW), join('Glass', self.glass, mat=GLASS)]
        if self.crew:
            out.append(join('Pilot', self.crew, mat=DARK))
        return out

    def low(self, parts, target=1500):
        lo = []
        total = max(1, tris(parts))
        for p in parts:
            if p.name == 'Pilot':                                  # (nobody is seen through the dark glass of the light copy)
                continue
            q = p.copy()
            q.data = p.data.copy()
            bpy.context.scene.collection.objects.link(q)
            n = tris([q])
            want = target * (n / total) if p.name != 'Glass' else 90
            decimate(q, max(0.01, min(1.0, want / n)))
            q.name = p.name + 'L'
            lo.append(q)
        return lo


# ═════════════════════════════ the six ═════════════════════════════
def cowling(C):
    """Radial cowl round an annular intake: rounded lip, fan with twisted blades in front of a burning ring, cooling gills, exhaust stubs."""
    P = C.P
    C.dark.append(turned('Cowl', [(1.045, 4.40), (1.095, 4.75), (1.125, 5.25), (1.130, 5.75), (1.108, 6.25), (1.055, 6.58), (0.985, 6.78), (0.905, 6.875), (0.835, 6.895), (0.775, 6.855), (0.742, 6.76), (0.730, 6.55), (0.730, 6.02)], col=BLACKC, segs=64))
    for z, r in ((4.98, 1.112), (6.42, 1.088)):                   # seams of the cowl panels
        C.dark.append(turned('Seam', [(r, z - 0.012), (r + 0.006, z - 0.008), (r + 0.006, z + 0.008), (r, z + 0.012)], col=IRON2, segs=64))
    C.light.append(turned('Core', [(0.73, 6.06), (0.50, 6.03), (0.26, 6.06)], col=P['glow'], emit=1.0, segs=48))
    C.dark.append(turned('Hub', [(0.30, 6.02), (0.30, 6.42), (0.285, 6.60), (0.235, 6.82), (0.150, 6.99), (0.060, 7.07), (0, 7.085)], col='#5b1f1a', segs=36))
    for k in range(18):
        a = 2 * math.pi * k / 18
        ca, sa = math.cos(a), math.sin(a)
        rows = []
        for i in range(6):
            r = 0.28 + 0.455 * i / 5
            tw = math.radians(58 - 26 * i / 5)
            hw = 0.075 + 0.035 * math.sin(math.pi * i / 5)
            row = []
            for u in (-1, -0.33, 0.33, 1):
                dz, dt = u * hw * math.sin(tw), u * hw * math.cos(tw) + 0.012 * (1 - u * u)
                row.append((ca * r - sa * dt, sa * r + ca * dt, 6.33 + dz))
            rows.append(row)
        bl = grid('Blade', rows, col=IRON2)
        C.dark.append(bl)
        bk = grid('Blade', [list(reversed(r)) for r in rows], col=IRON2)
        C.dark.append(bk)
    for k in range(26):                                           # gills, a little open; none along the belly
        a = 2 * math.pi * (k + 0.5) / 26 - math.pi / 2
        if math.sin(a) < -0.86:
            continue
        rows = []
        for z, r in ((4.78, 1.098), (4.62, 1.122), (4.40, 1.165)):
            rows.append([(math.cos(a + d) * r, math.sin(a + d) * r, z) for d in (-0.108, -0.04, 0.04, 0.108)])
        C.dark.append(grid('Gill', rows, col=BLACKC))
        C.dark.append(grid('GillIn', [[(p[0] * 0.985, p[1] * 0.985, p[2]) for p in reversed(r)] for r in rows], col='#0c0d0f'))
    for sg in (1, -1):
        for k in range(3):
            x, y, z = sg * (0.93 - 0.05 * k), -0.52 - 0.13 * k, 4.32 - 0.10 * k
            C.dark.append(tubeg('Stub', [(x * 0.92, y * 0.92, z + 0.25), (x, y, z), (x * 1.05, y * 1.06, z - 0.34)], [0.062, 0.066, 0.060], '#4a3a30', segs=12))
    # scoop under the cowl
    C.dark.append(grid('Scoop', [[(0.30 * math.cos(t) * k, -1.10 - 0.17 * math.sin(t) * k2, z) for t in [math.pi * i / 14 for i in range(15)]] for z, k, k2 in ((4.7, 0.5, 0.2), (5.1, 0.9, 0.9), (6.0, 1.0, 1.05), (6.44, 0.95, 1.0), (6.46, 0.86, 0.82), (6.2, 0.80, 0.75))], col=BLACKC))


def b_fighter_hd():
    C = HD('B_Fighter', 'B', 'Fighter', seg=52, step=0.13, foiln=24)
    P, s = C.P, C.s
    C.well = (1.72, -0.30)
    C.fuselage()
    C.office([(0.10, 1)])
    cowling(C)
    C.wing(n=30)
    C.fillet(0.09, 0.56, 2.0)
    C.wing('tail', 'ty', t=(0.10, 0.075), m=0.0, n=14)
    C.fin(s['fin'])
    C.canopy((1.95, 1.22, 0.50, -0.22, -0.92), rails=(36, 144, 90), posts=(58, 122))
    C.aerial(-1.62, 1.18, 0.62, back=0.30)
    # thruster pods hung under the wings
    for sg in (1, -1):
        zs = [2.45, 2.40, 2.25, 1.9, 1.3, 0.6, 0.0, -0.22]
        rs = [0.215, 0.250, 0.290, 0.335, 0.365, 0.372, 0.365, 0.360]
        C.body.append(turned('Pod', list(zip(rs, zs)), at=(sg * 1.75, -0.62, 0), col=WHITE, segs=36))
        C.dark.append(turned('PodIn', [(0.215, 2.45), (0.190, 2.42), (0.185, 2.1), (0, 2.1)], at=(sg * 1.75, -0.62, 0), col='#0c0d0f', segs=28))
        C.light.append(turned('PodGlow', [(0.185, 2.12), (0.10, 2.13), (0.0, 2.12)], at=(sg * 1.75, -0.62, 0), col=P['glow'], emit=0.75, segs=24))
        C.dark.append(turned('PodHub', [(0.10, 2.1), (0.085, 2.26), (0.04, 2.36), (0, 2.38)], at=(sg * 1.75, -0.62, 0), col=IRON2, segs=20))
    C.nozzle(1.75, -0.62, -0.90, 0.36, length=0.72, mirror=True)
    C.nozzle(0, 0.42, -7.40, 0.42, length=0.72)
    C.barrel(2.60, wing_y(s, 2.6, 3.2) - 0.06, 3.02, 4.62, r=0.050, fair=0.42)
    for sg in (1, -1):                                            # nose guns in their troughs
        C.dark.append(tubeg('Trough', [(sg * 0.40, 1.00, 4.35), (sg * 0.40, 1.075, 5.2), (sg * 0.40, 1.052, 6.2)], [0.085, 0.080, 0.050], '#08090a', segs=12))
        C.dark.append(tubeg('NoseGun', [(sg * 0.40, 1.045, 4.6), (sg * 0.40, 1.062, 6.05)], 0.034, IRON2, segs=10))
    C.pitot(-6.35, wing_y(s, 6.35, 2.6), 2.75)
    C.nav(7.80, wing_y(s, 7.7, 2.0), 2.12)
    C.rcs([(7.35, wing_y(s, 7.3, 1.7) + 0.03, 1.72, 0.10, 1.0), (0.50, 0.60, -5.85, 1.0, 0.25), (0.86, 0.55, 3.95, 1.0, 0.45)])
    C.dark.append(boxg('Hook', (0.05, 0.05, 1.5), (0, -0.02, -4.9), IRON2, rot=(6, 0, 0), bevel=0.012))
    C.dark.append(turned('OilCooler', [(0.0, 3.0), (0.17, 3.3), (0.21, 3.9), (0.20, 4.28), (0.175, 4.30), (0.165, 4.1), (0, 4.08)], at=(0, -1.09, 0), col=BLACKC, segs=24))
    C.light.append(ico('Beacon', r=0.055, sub=2, loc=B((0, 2.79, -6.42)), col='#dff4ff', emit=1.0, jit=0))
    return C


def b_interceptor_hd():
    C = HD('B_Interceptor', 'B', 'Interceptor', seg=40, step=0.17, foiln=18)
    P, s = C.P, C.s
    C.well = (2.36, 0.62)
    C.fuselage()
    C.office([(1.02, 1)], floor=0.10)
    C.wing(n=24)
    C.wing('canard', 'ky', t=(0.10, 0.08), m=0.0, n=12)
    for sg in (1, -1):
        C.fin(s['fins']['keys'], x=sg * s['fins']['x'], t=0.075, n=16)
    C.canopy((2.6, 1.85, 1.05, 0.25), rails=(38, 142), posts=(60, 120))
    for sg in (1, -1):                                            # cheek intakes
        rows = []
        for z, w, h in ((1.55, 0.20, 0.34), (1.60, 0.225, 0.37), (1.2, 0.26, 0.42), (0.2, 0.27, 0.44), (-1.2, 0.20, 0.36), (-2.4, 0.06, 0.16)):
            cx = surf_x(s, 0.20, z) + 0.02
            rows.append([(sg * (cx + w * math.copysign(abs(math.cos(t)) ** 0.7, math.cos(t))), 0.20 + h * math.copysign(abs(math.sin(t)) ** 0.7, math.sin(t)), z) for t in [2 * math.pi * i / 28 for i in range(28)]])
        C.body.append(grid('Intake', rows, close=True))
        cx = surf_x(s, 0.20, 1.55) + 0.02
        C.dark.append(grid('IntakeIn', [[(sg * (cx + 0.19 * k * math.copysign(abs(math.cos(t)) ** 0.7, math.cos(t))), 0.20 + 0.33 * k * math.copysign(abs(math.sin(t)) ** 0.7, math.sin(t)), z) for t in [2 * math.pi * i / 28 for i in range(28)]] for k, z in ((1.0, 1.56), (0.92, 1.35), (0.02, 1.34))], close=True, col='#0b0c0e'))
        C.light.append(boxg('IntakeGlow', (0.05, 0.40, 0.02), (sg * cx, 0.20, 1.36), P['glow'], emit=0.8))
    C.nozzle(0, 0.10, -6.30, 0.72, length=1.30, petals=20)
    for k in range(4):                                            # four guns in the nose
        C.dark.append(tubeg('Gun', [((k % 2 * 2 - 1) * 0.20, 0.12 - 0.26 * (k // 2), 4.7), ((k % 2 * 2 - 1) * 0.17, 0.10 - 0.22 * (k // 2), 6.45)], 0.036, IRON2, segs=10))
    C.light.append(ico('NoseLight', r=0.10, sub=2, loc=B((0, 0, 6.35)), col=P['glow2'], emit=1.0, jit=0))
    C.nav(6.24, wing_y(s, 6.2, -4.3), -4.10)
    C.rcs([(5.7, wing_y(s, 5.7, -4.6) + 0.03, -4.6, 0.05, 1.0), (0.44, 0.30, 4.2, 1.0, 0.5)])
    C.pitot(0.0, -0.02, 6.2, L=0.7)
    C.aerial(-0.9, 1.0, 0.42, back=0.22)
    return C


def b_bomber_hd():
    C = HD('B_Bomber', 'B', 'Bomber', seg=44, step=0.22, foiln=18)
    P, s = C.P, C.s
    C.well = (5.35, -0.10)
    C.fuselage()
    C.office([(3.85, 1), (2.05, 1), (0.85, -1)], floor=0.45)
    C.wing(n=26)
    C.fillet(0.10, 0.50, 1.8)
    C.wing('tail', 'ty', t=(0.10, 0.08), m=0.0, n=12)
    C.fin(s['fin'])
    C.canopy((5.6, 4.75, 3.9, 3.05, 2.2, 1.35, 0.5, -0.3), rails=(36, 144, 90), posts=(60, 120), fw=0.036)
    # glazed nose with its ribs
    nose = [(9.42, 0.05, 0.05), (9.36, 0.20, 0.22), (9.18, 0.35, 0.39), (8.95, 0.46, 0.52), (8.68, 0.54, 0.62)]
    C.glass.append(grid('Nose', [[(w * math.cos(t), -0.10 + h * math.sin(t), z) for t in [2 * math.pi * i / 36 for i in range(36)]] for z, w, h in nose], close=True, cap0=True, col='#1b3040'))
    C.dark.append(grid('NoseRoom', [[(w * k * math.cos(t), -0.10 + h * k * math.sin(t), z - 0.10) for t in [2 * math.pi * i / 30 for i in range(30)]] for z, w, h, k in [(8.62, 0.54, 0.62, 0.97), (8.60, 0.54, 0.62, 0.5), (8.60, 0.54, 0.62, 0.02)]], close=True, col='#15191c'))
    face_to(C.dark[-1], lambda c_: (0, -1, 0))
    C.dark.append(turned('BombSight', [(0.0, 9.02), (0.055, 9.0), (0.060, 8.86), (0.085, 8.82), (0.085, 8.52)], at=(0.0, -0.22, 0), col='#3a3f45', segs=18))
    for k in range(8):
        t = 2 * math.pi * k / 8
        C.body.append(tubeg('NoseRib', [((w + 0.006) * math.cos(t), -0.10 + (h + 0.006) * math.sin(t), z) for z, w, h in nose[1:]], 0.013, WHITE, segs=6))
    for z, w, h in (nose[1], nose[3]):
        C.body.append(tubeg('NoseRing', [((w + 0.006) * math.cos(t), -0.10 + (h + 0.006) * math.sin(t), z) for t in [2 * math.pi * i / 32 for i in range(33)]], 0.013, WHITE, segs=6, cap=False))
    for sg in (1, -1):
        prof = [(5.52, 0.60), (5.60, 0.68), (5.52, 0.76), (5.2, 0.84), (4.6, 0.89), (3.4, 0.88), (1.6, 0.84), (-0.4, 0.74), (-2.2, 0.58), (-2.75, 0.52)]
        at = (sg * 4.0, 0.10, 0)
        C.body.append(turned('Nacelle', [(r, z) for z, r in prof[4:]], at=at, col=WHITE, segs=40))
        C.dark.append(turned('NacCowl', [(r, z) for z, r in reversed(prof[:5])] + [(0.56, 5.45), (0.55, 4.9)], at=at, col=BLACKC, segs=48))
        C.light.append(turned('NacCore', [(0.55, 4.98), (0.36, 4.95), (0.2, 4.98)], at=at, col=P['glow'], emit=1.0, segs=36))
        C.dark.append(turned('NacHub', [(0.22, 4.9), (0.22, 5.2), (0.17, 5.45), (0.08, 5.6), (0, 5.63)], at=at, col='#5b1f1a', segs=28))
        for k in range(14):
            a = 2 * math.pi * k / 14
            C.dark.append(boxg('Blade', (0.09, 0.34, 0.012), (at[0] + math.cos(a) * 0.385, at[1] + math.sin(a) * 0.385, 5.12), IRON2, rot=(0, 0, 90 - math.degrees(a)), bevel=0.0))
        for k in range(20):
            a = 2 * math.pi * (k + 0.5) / 20
            C.dark.append(grid('Gill', [[(at[0] + math.cos(a + d) * r, at[1] + math.sin(a + d) * r, z) for d in (-0.135, 0, 0.135)] for z, r in ((4.75, 0.892), (4.45, 0.938))], col=BLACKC))
    C.nozzle(4.0, 0.10, -3.40, 0.50, length=0.80, mirror=True)
    C.nozzle(0, 0.60, -9.30, 0.34, length=0.62)
    # the torpedo in its crutches
    tz = [(5.42, 0.03), (5.30, 0.16), (5.05, 0.27), (4.6, 0.345), (4.0, 0.36), (-1.0, 0.36), (-1.9, 0.30), (-2.5, 0.20), (-2.75, 0.18)]
    C.dark.append(turned('Torpedo', [(r, z) for z, r in tz], at=(0, -1.62, 0), col='#474c53', segs=32))
    C.light.append(turned('TorpBand', [(0.366, 4.02), (0.366, 3.80)], at=(0, -1.62, 0), col=P['glow'], emit=1.0, segs=32))
    for a in range(4):
        C.dark.append(boxg('TFin', (0.02, 0.98, 0.55), (0, -1.62, -2.25), IRON2, rot=(0, 0, a * 45 + 22.5), bevel=0.006))
    for z in (3.0, 0.6):
        C.dark.append(boxg('Crutch', (0.62, 0.20, 0.16), (0, -1.27, z), IRON2, bevel=0.03))
    C.barrel(0.0, 0.55, 8.2, 9.75, r=0.045, mirror=False)
    C.dark.append(tubeg('TailGun', [(0, 1.60, -0.6), (0, 1.78, -2.4)], 0.034, IRON2, segs=10))
    C.nav(10.88, wing_y(s, 10.8, 1.6), 1.66)
    C.rcs([(10.3, wing_y(s, 10.2, 1.2) + 0.04, 1.2, 0.08, 1.0), (0.52, 0.92, -7.2, 1.0, 0.4)])
    C.aerial(-1.9, 1.35, 0.7, back=0.35)
    C.pitot(-9.2, wing_y(s, 9.2, 2.6), 2.72)
    return C


def r_fighter_hd():
    C = HD('R_Fighter', 'R', 'Fighter', seg=44, step=0.16, foiln=20)
    P, s = C.P, C.s
    C.well = (1.52, -0.36)
    C.fuselage()
    C.office([(0.12, 1)], floor=0.40)
    C.wing(n=24)
    C.fillet(0.08, 0.34, 1.3)
    C.wing('tail', 'ty', t=(0.10, 0.08), m=0.0, n=12)
    C.fin(s['fin'])
    C.canopy((1.75, 0.95, -0.55), rails=(), posts=(56, 124), fw=0.034, tint='#2b1f1f')
    # belly scoop feeding the lower motor
    rows = []
    for z, w, h, c in ((0.62, 0.40, 0.27, -1.16), (0.70, 0.43, 0.30, -1.16), (0.3, 0.50, 0.38, -1.12), (-0.8, 0.54, 0.46, -1.06), (-2.0, 0.52, 0.47, -1.02), (-2.72, 0.47, 0.46, -1.0)):
        rows.append([(w * math.copysign(abs(math.cos(t)) ** 0.75, math.cos(t)), c + h * math.copysign(abs(math.sin(t)) ** 0.75, math.sin(t)), z) for t in [2 * math.pi * i / 36 for i in range(36)]])
    C.body.append(grid('Scoop', rows, close=True))
    C.dark.append(grid('ScoopIn', [[(0.39 * k * math.copysign(abs(math.cos(t)) ** 0.75, math.cos(t)), -1.16 + 0.26 * k * math.copysign(abs(math.sin(t)) ** 0.75, math.sin(t)), z) for t in [2 * math.pi * i / 36 for i in range(36)]] for k, z in ((1.0, 0.63), (0.92, 0.35), (0.02, 0.34))], close=True, col='#0b0c0e'))
    C.light.append(boxg('ScoopGlow', (0.60, 0.05, 0.02), (0, -1.16, 0.36), P['glow'], emit=0.8))
    C.nozzle(0, -1.0, -3.60, 0.44, length=0.90)
    C.nozzle(0, 0.40, -7.30, 0.36, length=0.72)
    for x, r in ((2.3, 0.050), (3.0, 0.042)):
        C.barrel(x, wing_y(s, x, 2.7) - 0.05, 2.62, 4.25 if x < 2.6 else 3.95, r=r, fair=0.34)
    for sg in (1, -1):                                            # exhaust stubs along the cowl, louvres behind them
        for k in range(6):
            z = 5.35 - k * 0.27
            x = surf_x(s, 0.22, z)
            C.dark.append(tubeg('Stub', [(sg * (x - 0.05), 0.22, z + 0.05), (sg * (x + 0.075), 0.225, z), (sg * (x + 0.10), 0.225, z - 0.11)], [0.050, 0.046, 0.042], '#54443a', segs=10))
        for k in range(5):
            z = 3.55 - k * 0.13
            C.dark.append(boxg('Louvre', (0.02, 0.26, 0.045), (sg * (surf_x(s, -0.15, z) + 0.004), -0.15, z), IRON, rot=(0, sg * 8, 0), bevel=0.006))
    C.light.append(ico('Sensor', r=0.115, sub=2, squash=(1, 1.6, 1), loc=B((0, 0, 7.24)), col=P['glow2'], emit=1.0, jit=0))
    C.dark.append(turned('SensorRing', [(0.165, 6.86), (0.185, 6.92), (0.150, 7.05), (0.115, 7.12)], col=IRON, segs=28))
    C.nav(7.02, wing_y(s, 6.9, 1.6), 1.95)
    C.rcs([(6.5, wing_y(s, 6.5, 1.2) + 0.03, 1.2, 0.05, 1.0), (0.45, 0.60, -5.7, 1.0, 0.3)])
    C.aerial(-1.6, 1.12, 0.42, back=0.18)
    return C


def r_interceptor_hd():
    C = HD('R_Interceptor', 'R', 'Interceptor', seg=44, step=0.15, foiln=20)
    P, s = C.P, C.s
    C.well = (2.18, 0.30)
    C.fuselage()
    C.office([(0.80, 1)], floor=0.25)
    C.wing(n=26)
    C.fillet(0.08, 0.36, 0.9)
    C.fin(s['fin'], t=0.09)
    C.canopy((2.4, 1.6, 0.1), rails=(), posts=(58, 122), fw=0.034, tint='#2b1f1f')
    C.nozzle(0, 0.10, -5.20, 0.62, length=1.05, petals=18)
    C.barrel(1.20, wing_y(s, 1.2, 1.7) + 0.02, 2.0, 3.75, r=0.050, fair=0.36)
    for sg in (1, -1):                                            # shoulder scoops
        rows = []
        for z, w, h in ((1.02, 0.17, 0.16), (1.06, 0.19, 0.18), (0.7, 0.22, 0.21), (-0.3, 0.22, 0.20), (-1.5, 0.05, 0.06)):
            y = 0.66
            x = surf_x(s, y, z) + 0.0
            rows.append([(sg * (x + w * math.cos(t)), y + h * math.sin(t), z) for t in [2 * math.pi * i / 24 for i in range(24)]])
        C.body.append(grid('Shoulder', rows, close=True))
        x = surf_x(s, 0.66, 1.02)
        C.dark.append(turned('ShoulderIn', [(0.158, 1.03), (0.14, 0.8), (0, 0.79)], at=(sg * x, 0.66, 0), col='#0b0c0e', segs=20))
        C.light.append(turned('ShoulderGlow', [(0.12, 0.80), (0.0, 0.81)], at=(sg * x, 0.66, 0), col=P['glow'], emit=0.8, segs=20))
        C.dark.append(tubeg('Skid', [(sg * 0.32, -0.92, 2.2), (sg * 0.32, -1.02, 1.0), (sg * 0.32, -0.98, -1.4), (sg * 0.30, -0.80, -2.2)], 0.045, IRON2, segs=8))
    C.light.append(ico('Sensor', r=0.12, sub=2, squash=(1, 1.5, 1), loc=B((0, 0, 5.24)), col=P['glow2'], emit=1.0, jit=0))
    C.dark.append(turned('SensorRing', [(0.19, 4.90), (0.21, 4.96), (0.17, 5.08), (0.12, 5.14)], col=IRON, segs=28))
    C.nav(7.52, wing_y(s, 7.4, -3.9), -3.62)
    C.rcs([(6.9, wing_y(s, 6.9, -3.7) + 0.03, -3.7, 0.04, 1.0), (0.72, 0.42, 3.2, 1.0, 0.45)])
    return C


def r_bomber_hd():
    C = HD('R_Bomber', 'R', 'Bomber', seg=40, step=0.20, foiln=18)
    P, s = C.P, C.s
    C.well = (2.85, 0.05)
    C.fuselage()
    C.office([(1.55, 1), (0.95, -1)], floor=0.45)
    bx, by = s['boom']['x'], s['boom']['y']
    for sg in (1, -1):
        C.fuselage('boom', x0=sg * bx, y0=by, seg=32)
        C.fin(s['fins']['keys'], x=sg * bx, t=0.08, n=16)
        rows = []
        for z, w, h in ((3.05, 0.22, 0.17), (3.10, 0.25, 0.20), (2.6, 0.30, 0.27), (1.2, 0.30, 0.28), (-0.6, 0.08, 0.10)):
            rows.append([(sg * bx + w * math.cos(t), by - 0.72 + h * math.sin(t), z) for t in [2 * math.pi * i / 24 for i in range(24)]])
        C.body.append(grid('Chin', rows, close=True))
        C.dark.append(turned('ChinIn', [(0.17, 3.06), (0.15, 2.8), (0, 2.79)], at=(sg * bx, by - 0.72, 0), col='#0b0c0e', segs=20))
        C.light.append(turned('ChinGlow', [(0.13, 2.80), (0, 2.81)], at=(sg * bx, by - 0.72, 0), col=P['glow'], emit=0.8, segs=20))
        C.light.append(ico('Sensor', r=0.11, sub=2, squash=(1, 1.5, 1), loc=B((sg * bx, by, 5.08)), col=P['glow2'], emit=1.0, jit=0))
        for k in range(5):
            z = 3.4 - k * 0.26
            C.dark.append(tubeg('Stub', [(sg * (bx + 0.62), by + 0.30, z + 0.05), (sg * (bx + 0.76), by + 0.31, z), (sg * (bx + 0.78), by + 0.31, z - 0.11)], [0.048, 0.044, 0.040], '#54443a', segs=8))
    C.wing(n=26)
    C.fillet(0.08, 0.36, 1.0)
    # tailplane between the fins
    rows = []
    for x in [-3.42 + 6.84 * i / 14 for i in range(15)]:
        rows.append([(x, s['py'] + h * 1.34, -7.02 - c * 1.34) for c, h in foil(0.11, 0.0, 14)])
    C.body.append(grid('Plane', rows, close=True, cap0=True, cap1=True))
    C.canopy((3.1, 2.3, 1.4, 0.4), rails=(38, 142), posts=(58, 122), fw=0.034, tint='#2b1f1f')
    C.nozzle(bx, by + 0.10, -8.40, 0.34, length=0.72, mirror=True)
    C.nozzle(0, 0.15, -3.90, 0.50, length=0.90, petals=16)
    tz = [(4.62, 0.03), (4.50, 0.16), (4.25, 0.27), (3.8, 0.345), (3.2, 0.36), (-1.8, 0.36), (-2.6, 0.28), (-3.1, 0.18)]
    C.dark.append(turned('Torpedo', [(r, z) for z, r in tz], at=(0, -1.48, 0), col='#33363b', segs=32))
    C.light.append(turned('TorpBand', [(0.366, 3.30), (0.366, 3.08)], at=(0, -1.48, 0), col=P['glow'], emit=1.0, segs=32))
    for a in range(4):
        C.dark.append(boxg('TFin', (0.02, 0.98, 0.5), (0, -1.48, -2.75), IRON2, rot=(0, 0, a * 45 + 22.5), bevel=0.006))
    for z in (2.2, -0.4):
        C.dark.append(boxg('Crutch', (0.60, 0.22, 0.16), (0, -1.14, z), IRON2, bevel=0.03))
    C.barrel(0.42, -0.20, 5.0, 6.75, r=0.046)
    C.nav(10.56, wing_y(s, 10.4, 0.8), 0.98)
    C.rcs([(9.8, wing_y(s, 9.8, 0.8) + 0.04, 0.8, 0.06, 1.0)])
    C.aerial(-1.3, 1.1, 0.5, back=0.25)
    return C
