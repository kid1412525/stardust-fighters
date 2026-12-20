# Small craft, ordnance and debris. Run: Blender -b --python Tools/blender/craft.py -- [noexport]
# Craft are built at game scale (metres), nose toward -Y. Parts: Body (mat 0), Dark (mat 1), Lights (mat 2), Glass (mat 3).
import sys, os, math, json
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from starkit import *

ROOT = os.path.normpath(os.path.join(HERE, '..', '..'))
OUT = os.path.join(ROOT, 'Assets', 'Resources', 'Models')
PREV = os.path.join(HERE, '_preview')
ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
EXPORT = 'noexport' not in ARGS
reset()


def loft(name, secs, segs=8, off=None, **kw):
    """Fuselage: sections (y, rx, rz, zc) joined into a tube along Y. rx = 0 closes to a point."""
    segs *= 2                                   # rounder fuselages (shaded smooth on export)
    off = math.pi / segs if off is None else off
    bm = bmesh.new()
    rings = []
    for (y, rx, rz, zc) in secs:
        if rx <= 1e-6:
            rings.append([bm.verts.new((0, y, zc))])
        else:
            rings.append([bm.verts.new((rx * math.cos(off + 2 * math.pi * i / segs), y, zc + rz * math.sin(off + 2 * math.pi * i / segs))) for i in range(segs)])
    for a, b in zip(rings[:-1], rings[1:]):
        for i in range(segs):
            j = (i + 1) % segs
            if len(a) == 1 and len(b) == 1:
                continue
            if len(a) == 1:
                bm.faces.new((a[0], b[i], b[j]))
            elif len(b) == 1:
                bm.faces.new((a[i], a[j], b[0]))
            else:
                bm.faces.new((a[i], a[j], b[j], b[i]))
    if len(rings[0]) > 1:
        bm.faces.new(list(reversed(rings[0])))
    if len(rings[-1]) > 1:
        bm.faces.new(rings[-1])
    return finish(bm, name, **kw)


def slab(name, pts, z, t_root, t_tip=None, dz=0.0, **kw):
    """Wing panel: outline [(x, y)] where the first two points are the root edge; thickness tapers to the far points; dz lifts the tip."""
    t_tip = t_root * 0.35 if t_tip is None else t_tip
    xs = [abs(p[0]) for p in pts]
    x0, x1 = min(xs), max(xs)
    bm = bmesh.new()
    top, bot = [], []
    for (x, y) in pts:
        u = (abs(x) - x0) / max(x1 - x0, 1e-6)
        t = lerp(t_root, t_tip, u) * 0.5
        zc = z + dz * u
        top.append(bm.verts.new((x, y, zc + t)))
        bot.append(bm.verts.new((x, y, zc - t)))
    n = len(pts)
    bm.faces.new(top)
    bm.faces.new(list(reversed(bot)))
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((bot[i], bot[j], top[j], top[i]))
    return finish(bm, name, **kw)


def wings(name, pts, z, t, dz=0.0, **kw):
    """Mirrored pair of slabs. pts for the +x side."""
    return [slab(name, pts, z, t, dz=dz, **kw), slab(name, [(-x, y) for x, y in reversed(pts)], z, t, dz=dz, **kw)]


def vfin(name, pts, x=0.0, thick=0.12, lean=0.0, **kw):
    """Vertical fin in the YZ plane: pts [(y, z)]."""
    ob = plate(name, pts, thick=thick, plane='XZ', rot=(0, 0, 90), **kw)
    if lean:
        zc = min(b for a, b in pts)
        m = Matrix.Translation((0, 0, zc)) @ Matrix.Rotation(math.radians(lean), 4, 'Y') @ Matrix.Translation((0, 0, -zc))
        for v in ob.data.vertices:
            v.co = m @ v.co
    for v in ob.data.vertices:
        v.co.x += x
    return ob


class Craft:
    def __init__(self, name, team, cls):
        self.name, self.team, self.cls = name, team, cls
        self.body, self.dark, self.light, self.glass = [], [], [], []
        self.engines = []
        self.P = PAL[team]

    def engine(self, x, y, z, r, length=None, mirror=False, shroud=True):
        ln = length or r * 2.2
        for sg in ((1, -1) if mirror else (1,)):
            if shroud:
                self.dark.append(lathe('Nozzle', [(0.8, 0), (1.0, 0.5), (1.0, 0.62), (1.06, 0.66), (1.06, 0.74), (0.96, 0.78), (0.92, 1.0), (0.78, 1.0), (0.7, 0.3)], segs=20, cap=False, scale=(r, r, ln),
                                       rot=(-90, 0, 0), loc=(sg * x, y - ln, z), col=self.P['dark']))
            self.light.append(lathe('Burn', [(0.74, 0.35), (0.0, 0.2)], segs=20, cap=False, scale=(r, r, ln), rot=(-90, 0, 0), loc=(sg * x, y - ln, z),
                                    col=self.P['glow'], emit=1.0, jit=0))
            self.engines.append((Vector((sg * x, y, z)), r))

    def gun(self, x, y0, y1, z, r=0.07, mirror=True):
        for sg in ((1, -1) if mirror else (1,)):
            self.dark.append(tube_y('Gun', y0, y1, r, r * 0.85, x=sg * x, z=z, segs=8, col=self.P['dark']))

    def nav(self, x, y, z, r=0.14):
        self.light.append(ico('Nav', r=r, sub=1, loc=(x, y, z), col='#ff4a3a', emit=1.0, jit=0))
        self.light.append(ico('Nav', r=r, sub=1, loc=(-x, y, z), col='#4aff7a', emit=1.0, jit=0))

    def parts(self):
        out = [join('Body', self.body, mat=HULL)]
        if self.dark:
            out.append(join('Dark', self.dark, mat=DARK))
        if self.light:
            out.append(join('Lights', self.light, mat=GLOW))
        if self.glass:
            out.append(join('Glass', self.glass, mat=GLASS))
        return out


def two_tone(up, low, zsplit=0.0, band=None):
    """Upper/lower camouflage with an optional accent band: band = (axis, lo, hi, colour)."""
    up, low = hexc(up), hexc(low)

    def f(co, n, fi):
        if band and band[1] <= (abs(co[0]) if band[0] == 0 else co[band[0]]) <= band[2]:
            return hexc(band[3])
        return up if (co.z > zsplit or n.z > 0.5) and n.z > -0.5 else low
    return f


# ───────────── Blue fighter: low-wing, long canopy, radial cowl ─────────────
def b_fighter():
    C = Craft('B_Fighter', 'B', 'Fighter')
    P = C.P
    col = two_tone('#c3c6bd', '#8f979c')
    C.body.append(loft('Fus', [(-5.6, 0.95, 0.95, 0), (-4.2, 1.05, 1.05, 0), (-1.0, 0.92, 1.0, 0.05), (2.5, 0.62, 0.78, 0.18), (6.2, 0.26, 0.4, 0.4), (7.0, 0.0, 0, 0.45)], col=col))
    C.dark.append(loft('Cowl', [(-6.9, 0.55, 0.55, 0), (-6.6, 1.0, 1.0, 0), (-5.5, 1.12, 1.12, 0), (-4.3, 1.1, 1.1, 0)], col=P['dark']))
    C.light.append(loft('Intake', [(-7.0, 0.5, 0.5, 0), (-6.86, 0.56, 0.56, 0)], col=P['glow'], emit=1.0, jit=0))
    wpts = [(0.7, -3.4), (0.7, 0.4), (5.6, -0.3), (7.6, -1.2), (7.9, -2.0), (7.4, -2.7), (5.2, -3.0)]
    C.body += wings('Wing', wpts, -0.55, 0.42, dz=0.75, col=two_tone('#c3c6bd', '#8f979c', -10, band=(0, 5.4, 6.4, P['accent'])))
    C.body += wings('Tail', [(0.2, 4.6), (0.2, 6.6), (2.3, 6.5), (2.9, 5.9), (2.6, 5.2)], 0.35, 0.2, col=col)
    C.body.append(vfin('Fin', [(4.4, 0.55), (6.9, 0.5), (7.1, 2.3), (6.3, 2.7), (5.6, 2.3)], thick=0.16, col='#c3c6bd'))
    C.body.append(vfin('FinBand', [(5.9, 1.5), (7.03, 1.5), (7.08, 2.0), (5.75, 2.0)], thick=0.2, col=P['accent']))
    C.glass.append(loft('Canopy', [(-3.3, 0.0, 0, 1.0), (-2.5, 0.52, 0.5, 1.05), (-0.4, 0.58, 0.62, 1.08), (1.6, 0.4, 0.4, 1.0), (2.6, 0.0, 0, 0.9)], col='#1d3344'))
    C.engine(0, 7.4, 0.42, 0.42)
    C.engine(1.75, 0.9, -0.62, 0.36, mirror=True)
    C.gun(2.6, -3.2, -4.6, -0.42)
    C.gun(0.45, -4.4, -5.9, 1.0, r=0.05)
    C.nav(7.75, -2.0, 0.22)
    return C


# ───────────── Blue interceptor: canard pusher ─────────────
def b_interceptor():
    C = Craft('B_Interceptor', 'B', 'Interceptor')
    P = C.P
    col = two_tone('#4f6b58', '#aab0ae')
    C.body.append(loft('Fus', [(-6.2, 0.0, 0, 0), (-5.0, 0.36, 0.36, 0), (-2.4, 0.68, 0.72, 0.05), (1.0, 0.86, 0.92, 0.1), (3.6, 0.9, 0.95, 0.1), (5.2, 0.74, 0.74, 0.1)], col=col))
    C.body += wings('Canard', [(0.3, -5.0), (0.3, -4.0), (2.3, -3.7), (2.4, -4.3)], 0.0, 0.14, col=col)
    wpts = [(0.75, 0.2), (0.75, 4.6), (5.6, 5.4), (6.3, 4.6), (6.0, 3.9)]
    C.body += wings('Wing', wpts, -0.1, 0.36, dz=0.25, col=two_tone('#4f6b58', '#aab0ae', -10, band=(0, 4.4, 5.2, P['accent'])))
    for sg in (-1, 1):
        C.body.append(vfin('Fin', [(3.9, -0.9), (5.6, -0.9), (6.0, 1.9), (5.2, 1.9)], x=sg * 3.5, thick=0.14, col='#4f6b58'))
    C.glass.append(loft('Canopy', [(-3.2, 0.0, 0, 0.62), (-2.3, 0.42, 0.42, 0.78), (-0.7, 0.48, 0.52, 0.9), (0.6, 0.3, 0.3, 0.92), (1.2, 0.0, 0, 0.9)], col='#1d3344'))
    C.dark.append(loft('Scoop', [(1.6, 0.3, 0.28, 0), (2.2, 0.36, 0.34, 0), (3.6, 0.3, 0.3, 0)], col=P['dark'], loc=(1.05, 0, 0.3)))
    C.dark.append(loft('Scoop', [(1.6, 0.3, 0.28, 0), (2.2, 0.36, 0.34, 0), (3.6, 0.3, 0.3, 0)], col=P['dark'], loc=(-1.05, 0, 0.3)))
    C.engine(0, 6.3, 0.1, 0.72, length=1.3)
    C.gun(0.32, -5.2, -6.9, -0.1, r=0.06)
    C.light.append(ico('NoseLight', r=0.16, sub=1, loc=(0, -6.2, 0), col=P['glow2'], emit=1.0, jit=0))
    C.nav(6.15, 4.6, 0.2)
    return C


# ───────────── Blue bomber: twin nacelles, glazed nose, torpedo ─────────────
def b_bomber():
    C = Craft('B_Bomber', 'B', 'Bomber')
    P = C.P
    col = two_tone('#465f50', '#a3aaa8')
    C.body.append(loft('Fus', [(-8.6, 0.5, 0.6, -0.1), (-7.2, 1.0, 1.05, 0), (-3.0, 1.2, 1.3, 0.05), (2.0, 1.05, 1.2, 0.15), (7.0, 0.45, 0.6, 0.45), (9.0, 0.0, 0, 0.6)], col=col))
    C.glass.append(loft('Nose', [(-9.3, 0.0, 0, -0.15), (-8.9, 0.36, 0.42, -0.12), (-8.55, 0.52, 0.62, -0.1)], col='#1d3344'))
    C.glass.append(loft('Canopy', [(-6.4, 0.0, 0, 1.0), (-5.6, 0.6, 0.5, 1.12), (-1.5, 0.66, 0.6, 1.22), (0.8, 0.5, 0.45, 1.2), (1.8, 0.0, 0, 1.1)], col='#1d3344'))
    wpts = [(1.0, -3.6), (1.0, 1.2), (8.0, 0.4), (10.6, -0.6), (11.0, -1.6), (10.4, -2.4), (7.0, -3.2)]
    C.body += wings('Wing', wpts, 0.0, 0.5, dz=0.9, col=two_tone('#465f50', '#a3aaa8', -10, band=(0, 8.0, 9.0, P['accent'])))
    for sg in (-1, 1):
        C.body.append(loft('Nacelle', [(-5.2, 0.4, 0.4, 0), (-4.6, 0.78, 0.78, 0), (-1.0, 0.8, 0.82, 0), (2.6, 0.5, 0.5, 0)], col=col, loc=(sg * 4.0, 0, 0.1)))
        C.dark.append(loft('NacCowl', [(-5.5, 0.42, 0.42, 0), (-5.2, 0.8, 0.8, 0), (-4.5, 0.84, 0.84, 0)], col=P['dark'], loc=(sg * 4.0, 0, 0.1)))
        C.light.append(loft('NacIn', [(-5.56, 0.36, 0.36, 0), (-5.48, 0.42, 0.42, 0)], col=P['glow'], emit=1.0, jit=0, loc=(sg * 4.0, 0, 0.1)))
    C.body += wings('Tail', [(0.25, 6.2), (0.25, 8.6), (3.3, 8.5), (3.9, 7.7), (3.4, 6.9)], 0.5, 0.22, col=col)
    C.body.append(vfin('Fin', [(5.6, 0.7), (8.9, 0.7), (9.3, 3.2), (8.2, 3.5), (7.2, 2.8)], thick=0.18, col='#465f50'))
    C.body.append(vfin('FinBand', [(7.75, 2.2), (9.15, 2.2), (9.24, 2.8), (7.3, 2.8)], thick=0.22, col=P['accent']))
    C.dark.append(loft('Torpedo', [(-5.4, 0.0, 0, 0), (-4.6, 0.36, 0.36, 0), (1.6, 0.36, 0.36, 0), (2.4, 0.2, 0.2, 0)], col='#3a3d43', loc=(0, 0, -1.55)))
    C.light.append(loft('TorpGlow', [(-4.4, 0.38, 0.38, 0), (-4.1, 0.38, 0.38, 0)], col=P['glow'], emit=1.0, jit=0, loc=(0, 0, -1.55)))
    C.engine(4.0, 3.4, 0.1, 0.5, mirror=True)
    C.engine(0, 9.3, 0.6, 0.34)
    C.gun(0.0, -8.2, -9.9, 0.55, r=0.06, mirror=False)
    C.nav(10.8, -1.6, 0.55)
    return C


# ───────────── Red fighter: pointed nose, squared wings, belly scoop ─────────────
def r_fighter():
    C = Craft('R_Fighter', 'R', 'Fighter')
    P = C.P
    col = two_tone('#5a6068', '#878d93', band=(1, -6.2, -5.2, P['accent']))
    C.body.append(loft('Fus', [(-7.2, 0.0, 0, 0), (-6.2, 0.42, 0.42, 0), (-4.4, 0.8, 0.86, 0), (-0.6, 0.86, 1.0, 0.05), (3.0, 0.56, 0.74, 0.2), (6.4, 0.2, 0.34, 0.38), (7.0, 0.0, 0, 0.4)], col=col))
    wpts = [(0.6, -2.9), (0.6, 0.7), (6.9, 0.0), (7.1, -1.9), (4.0, -2.9)]
    C.body += wings('Wing', wpts, -0.6, 0.42, dz=0.6, col=two_tone('#5a6068', '#878d93', -10, band=(0, 6.0, 7.2, P['accent'])))
    C.body += wings('Tail', [(0.2, 4.8), (0.2, 6.5), (2.7, 6.4), (2.8, 5.4)], 0.6, 0.2, col=col)
    C.body.append(vfin('Fin', [(4.4, 0.5), (6.8, 0.5), (7.1, 2.6), (6.0, 2.6)], thick=0.16, col='#5a6068'))
    C.body.append(vfin('FinBand', [(6.2, 1.7), (6.98, 1.7), (7.06, 2.3), (6.05, 2.3)], thick=0.2, col=P['accent']))
    C.glass.append(loft('Canopy', [(-2.5, 0.0, 0, 0.92), (-1.6, 0.44, 0.46, 1.02), (0.3, 0.5, 0.56, 1.1), (1.5, 0.3, 0.3, 1.0), (2.0, 0.0, 0, 0.9)], col='#2b1d1d'))
    C.dark.append(loft('Scoop', [(-0.6, 0.5, 0.3, 0), (0.2, 0.6, 0.44, 0), (2.8, 0.5, 0.4, 0)], col=P['dark'], loc=(0, 0, -1.0)))
    C.light.append(ico('Sensor', r=0.2, sub=1, loc=(0, -7.15, 0), col=P['glow2'], emit=1.0, jit=0))
    C.engine(0, 3.6, -1.0, 0.44, length=0.9)
    C.engine(0, 7.3, 0.4, 0.36)
    C.gun(2.3, -2.7, -4.3, -0.48)
    C.gun(3.0, -2.6, -3.9, -0.42, r=0.06)
    C.nav(7.0, -1.0, 0.1)
    return C


# ───────────── Red interceptor: tailless swept wing ─────────────
def r_interceptor():
    C = Craft('R_Interceptor', 'R', 'Interceptor')
    P = C.P
    col = two_tone('#6d2424', '#3a3d43')
    C.body.append(loft('Fus', [(-5.2, 0.0, 0, 0), (-4.2, 0.5, 0.5, 0), (-2.0, 0.95, 1.0, 0.05), (1.0, 1.0, 1.05, 0.08), (3.6, 0.7, 0.7, 0.1), (4.4, 0.5, 0.5, 0.1)], col=col))
    wpts = [(0.8, -2.4), (0.8, 2.6), (3.0, 3.2), (7.3, 4.6), (7.6, 3.6), (4.0, -0.2)]
    C.body += wings('Wing', wpts, 0.0, 0.46, dz=0.2, col=two_tone('#6d2424', '#3a3d43', -10, band=(0, 6.2, 8.0, '#d9d9d9')))
    C.body.append(vfin('Fin', [(1.6, 0.9), (4.2, 0.9), (4.9, 3.3), (3.8, 3.3)], thick=0.16, col='#3a3d43'))
    C.glass.append(loft('Canopy', [(-3.2, 0.0, 0, 0.72), (-2.4, 0.46, 0.44, 0.86), (-0.8, 0.52, 0.56, 1.0), (0.6, 0.32, 0.3, 0.98), (1.1, 0.0, 0, 0.92)], col='#2b1d1d'))
    C.engine(0, 5.2, 0.1, 0.62, length=1.0)
    C.gun(1.2, -2.2, -3.8, -0.05)
    C.light.append(ico('Sensor', r=0.17, sub=1, loc=(0, -5.2, 0), col=P['glow2'], emit=1.0, jit=0))
    C.nav(7.45, 4.1, 0.2)
    return C


# ───────────── Red bomber: twin booms ─────────────
def r_bomber():
    C = Craft('R_Bomber', 'R', 'Bomber')
    P = C.P
    col = two_tone('#565b62', '#85898f')
    C.body.append(loft('Pod', [(-6.2, 0.0, 0, 0), (-5.0, 0.7, 0.7, 0), (-2.0, 1.1, 1.15, 0.05), (1.6, 0.9, 1.0, 0.1), (3.4, 0.0, 0, 0.15)], col=col))
    C.glass.append(loft('Canopy', [(-3.8, 0.0, 0, 0.82), (-3.0, 0.5, 0.45, 0.98), (-1.0, 0.56, 0.56, 1.12), (0.6, 0.36, 0.34, 1.05), (1.2, 0.0, 0, 0.98)], col='#2b1d1d'))
    wpts = [(0.9, -2.2), (0.9, 1.4), (10.2, 0.4), (10.6, -1.3), (6.0, -2.4)]
    C.body += wings('Wing', wpts, 0.0, 0.5, dz=0.7, col=two_tone('#565b62', '#85898f', -10, band=(0, 8.6, 9.8, P['accent'])))
    for sg in (-1, 1):
        C.body.append(loft('Boom', [(-5.0, 0.0, 0, 0), (-4.2, 0.62, 0.62, 0), (-0.5, 0.76, 0.8, 0), (4.0, 0.42, 0.5, 0.05), (8.0, 0.24, 0.3, 0.1)], col=col, loc=(sg * 3.6, 0, 0.26)))
        C.body.append(vfin('Fin', [(6.6, -0.5), (8.4, -0.4), (8.8, 2.0), (7.6, 2.2)], x=sg * 3.6, thick=0.14, col='#565b62'))
        C.body.append(vfin('FinBand', [(7.7, 1.3), (8.68, 1.3), (8.76, 1.8), (7.62, 1.8)], x=sg * 3.6, thick=0.18, col=P['accent']))
        C.light.append(ico('Sensor', r=0.17, sub=1, loc=(sg * 3.6, -5.0, 0.26), col=P['glow2'], emit=1.0, jit=0))
    C.body.append(slab('TailPlane', [(-3.6, 7.0), (3.6, 7.0), (3.6, 8.3), (-3.6, 8.3)], 0.5, 0.18, 0.18, col=col))
    C.dark.append(loft('Torpedo', [(-4.6, 0.0, 0, 0), (-3.8, 0.36, 0.36, 0), (2.2, 0.36, 0.36, 0), (3.0, 0.2, 0.2, 0)], col='#2a2b2f', loc=(0, 0, -1.4)))
    C.light.append(loft('TorpGlow', [(-3.6, 0.38, 0.38, 0), (-3.3, 0.38, 0.38, 0)], col=P['glow'], emit=1.0, jit=0, loc=(0, 0, -1.4)))
    C.engine(3.6, 8.4, 0.36, 0.34, mirror=True)
    C.engine(0, 3.9, 0.15, 0.5, length=0.9)
    C.gun(0.4, -5.2, -6.8, -0.2, r=0.06)
    C.nav(10.4, -0.5, 0.6)
    return C


# ───────────── ordnance and debris ─────────────
def rock(i):
    """Asteroid: displaced icosphere with layered noise and a few craters, shaded smooth."""
    from mathutils import noise as mn
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=4, radius=1.0)
    o = Vector((rnd(-50, 50), rnd(-50, 50), rnd(-50, 50)))
    craters = []
    for _ in range(7 + 2 * i):
        d = Vector((rnd(-1, 1), rnd(-1, 1), rnd(-1, 1)))
        if d.length > 0.1:
            craters.append((d.normalized(), rnd(0.16, 0.42)))
    depth = {}
    for v in bm.verts:
        n = v.co.normalized()
        h = mn.noise(n * (1.0 + 0.25 * i) + o) * 0.42 + mn.noise(n * 2.7 + o * 1.7) * 0.16 + mn.noise(n * 6.5 + o * 0.3) * 0.05
        cr = 0.0
        for c, rad in craters:
            a = math.acos(max(-1.0, min(1.0, n.dot(c)))) / rad
            if a < 1.3:
                bowl = -(1 - min(1.0, a) ** 2) * 0.5 * rad               # dish
                rim = math.exp(-((a - 1.0) / 0.16) ** 2) * 0.13 * rad     # raised lip
                cr += bowl + rim
        depth[v.index] = cr
        v.co = n * (1.0 + h + cr)
    sq = Vector((1.0, 0.72 + 0.12 * i, 0.82))
    for v in bm.verts:
        v.co = Vector((v.co.x * sq.x, v.co.y * sq.y, v.co.z * sq.z))
    bm.verts.index_update()
    ob = finish(bm, 'Body', col='#ffffff', jit=0.0)
    me = ob.data
    lo, hi = hexc('#3a3532'), hexc('#8d8278')

    def colf(co, n, fi):
        r = co.length
        t = max(0.0, min(1.0, (r - 0.55) / 0.75))
        g = 0.5 + 0.5 * mn.noise(co * 3.1 + o)
        c = mix(lo, hi, t * 0.75 + g * 0.25)
        return (c[0] * (0.92 + 0.16 * g), c[1] * (0.92 + 0.14 * g), c[2] * (0.92 + 0.12 * g))
    paint(ob, colf, jit=0.03)
    return ob


def ordnance():
    out = []
    for team in ('B', 'R'):
        P = PAL[team]
        b = [loft('M', [(-1.6, 0.0, 0, 0), (-1.1, 0.16, 0.16, 0), (1.2, 0.16, 0.16, 0), (1.5, 0.11, 0.11, 0)], col='#d9dbdd', segs=6)]
        for a in range(4):
            b.append(box('F', (0.03, 0.5, 0.5), loc=(0, 1.15, 0), rot=(0, a * 45, 0), col=P['accent']))
        g = [loft('G', [(1.5, 0.1, 0.1, 0), (1.62, 0.0, 0, 0)], col=P['glow'], emit=1.0, jit=0, segs=6),
             loft('Band', [(-0.8, 0.17, 0.17, 0), (-0.65, 0.17, 0.17, 0)], col=P['glow'], emit=1.0, jit=0, segs=6)]
        out.append((team + '_Missile', [join('Body', b, mat=HULL), join('Lights', g, mat=GLOW)], 1.6))
        b = [loft('T', [(-3.6, 0.0, 0, 0), (-2.9, 0.42, 0.42, 0), (2.6, 0.42, 0.42, 0), (3.4, 0.24, 0.24, 0)], col='#3a3d43' if team == 'B' else '#2a2b2f', segs=8)]
        for a in range(4):
            b.append(box('F', (0.06, 1.1, 1.3), loc=(0, 2.7, 0), rot=(0, a * 45, 0), col=P['accent']))
        g = [loft('G', [(3.4, 0.22, 0.22, 0), (3.62, 0.0, 0, 0)], col=P['glow'], emit=1.0, jit=0, segs=8),
             loft('Band', [(-2.6, 0.44, 0.44, 0), (-2.2, 0.44, 0.44, 0)], col=P['glow'], emit=1.0, jit=0, segs=8),
             loft('Band2', [(1.6, 0.44, 0.44, 0), (1.8, 0.44, 0.44, 0)], col=P['glow2'], emit=1.0, jit=0, segs=8)]
        out.append((team + '_Torpedo', [join('Body', b, mat=HULL), join('Lights', g, mat=GLOW)], 3.6))
    seed(11)
    for i in range(4):
        n = 5 + i
        pts = [((0.6 + rnd(0, 0.6)) * math.cos(2 * math.pi * j / n), (0.6 + rnd(0, 0.6)) * math.sin(2 * math.pi * j / n)) for j in range(n)]
        c = ['#6f757b', '#4c5157', '#8a9097', '#3b3e44'][i]
        d = prism('Body', pts, -0.07 - 0.05 * i, 0.07 + 0.05 * i, top=(0.8 + rnd(0, 0.3), 0.8 + rnd(0, 0.3)), shift=(rnd(-0.2, 0.2), rnd(-0.2, 0.2)), col=c, jit=0.1, bevel=0.025)
        d["mat"] = HULL
        out.append(('Debris%d' % (i + 1), [d], 1.0))
    seed(5)
    for i in range(3):
        a = rock(i)
        a["mat"] = HULL
        out.append(('Asteroid%d' % (i + 1), [a], 1.0))
    return out


os.makedirs(os.path.join(HERE, '_layout'), exist_ok=True)
shots = []
for fn in (b_fighter, b_interceptor, b_bomber, r_fighter, r_interceptor, r_bomber):
    C = fn()
    parts = C.parts()
    if EXPORT:
        export_model(C.name, parts, OUT, ao_strength=0.5, ao_dist=2.2, ao_ground=False, ao_samples=24)
        ext = max(max(abs(v.co.y + o.location.y) for v in o.data.vertices) for o in parts)
        json.dump(dict(name=C.name, team=C.team, cls=C.cls, length=round(ext * 2, 1), radius=0,
                       points=[dict(kind='Engine', pos=[round(v, 2) for v in uvec(p)], up=[0, 1, 0], fwd=[0, 0, -1], arc=180, size=round(r, 2), model='', scale=1) for p, r in C.engines],
                       hull=[]), open(os.path.join(HERE, '_layout', C.name + '.json'), 'w'), indent=0)
    else:
        bake_ao(parts, strength=0.5, dist=2.2, ground=False, samples=12)
    p = os.path.join(PREV, C.name + '.png')
    beauty(p, parts, view=(0.55, -0.72, 0.42), res=(800, 520), bg=(0.05, 0.06, 0.09), fit=1.05)
    shots.append(p)
    p = os.path.join(PREV, C.name + '_u.png')
    beauty(p, parts, view=(-0.5, 0.7, -0.45), res=(800, 520), bg=(0.05, 0.06, 0.09), fit=1.05)
    for o in parts:
        o.hide_render = True
    print('[craft] %s tris=%d engines=%d' % (C.name, tris(parts), len(C.engines)))
for (nm, parts, sz) in ordnance():
    if EXPORT:
        export_model(nm, parts, OUT, ao=nm.startswith('Asteroid') or nm.startswith('Debris') is False, ao_strength=0.6 if nm.startswith('Asteroid') else 0.5,
                     ao_dist=(0.35 if nm.startswith('Asteroid') else sz * 0.6), ao_ground=False, smooth_deg=(70.0 if nm.startswith('Asteroid') else 33.0))
    for o in parts:
        o.hide_render = True
    print('[misc] %s tris=%d' % (nm, tris(parts)))
