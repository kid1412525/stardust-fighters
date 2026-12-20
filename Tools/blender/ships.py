# Capital ships and their turrets. Run: /Applications/Blender.app/Contents/MacOS/Blender -b --python Tools/blender/ships.py -- [only=Name] [noexport]
# Writes Assets/Resources/Models/*.bytes, Assets/Scripts/Core/Layouts.cs and previews under Tools/blender/_preview/.
import sys, os, math
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from starkit import *

ROOT = os.path.normpath(os.path.join(HERE, '..', '..'))
OUT = os.path.join(ROOT, 'Assets', 'Resources', 'Models')
PREV = os.path.join(HERE, '_preview')
ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
ONLY = [a[5:] for a in ARGS if a.startswith('only=')]
EXPORT = 'noexport' not in ARGS

reset()
LIB = {}


def T(name, objs):
    LIB[name] = objs
    for o in objs:
        o.hide_render = True
    return objs


# ───────────── turrets (real metres) ─────────────
T('B_Triple', turret('B_Triple', 'B', 3, hw=6.4, hl=17.0, hh=4.6, blen=17.5, br=0.50, gap=3.05, ears=1.7, front=0.60, slope=0.80, path=OUT if EXPORT else None))
T('B_Twin', turret('B_Twin', 'B', 2, hw=4.3, hl=9.6, hh=3.3, blen=9.2, br=0.30, gap=2.2, ears=0.9, front=0.66, slope=0.84, path=OUT if EXPORT else None))
T('B_AA', aa_mount('B_AA', 'B', path=OUT if EXPORT else None))
T('R_Twin', turret('R_Twin', 'R', 2, hw=6.0, hl=15.0, hh=4.4, blen=16.0, br=0.46, gap=3.6, ears=1.5, front=0.70, slope=0.86, back_round=False, path=OUT if EXPORT else None))
T('R_Triple', turret('R_Triple', 'R', 3, hw=7.0, hl=16.5, hh=4.8, blen=18.0, br=0.52, gap=3.3, ears=1.6, front=0.66, slope=0.84, back_round=False, path=OUT if EXPORT else None))
T('R_Single', turret('R_Single', 'R', 1, hw=2.3, hl=5.2, hh=2.9, blen=5.6, br=0.24, gap=0, ears=0, front=0.72, slope=0.86, hood=False, path=OUT if EXPORT else None))
T('R_AA', aa_mount('R_AA', 'R', path=OUT if EXPORT else None))

SHIPS = []


def aa_row(S, model, ss, x, rise=0.0, size=1.0, scale=1.0, tilt=0.0, up=1, z=None):
    for s in ss:
        S.gun('Turret', model, s, x=x, up=up, rise=rise, size=size, scale=scale, tilt=tilt, arc=180, mirror=x != 0, z=z)


# ───────────── 大和型 (Blue battleship) ─────────────
def yamato():
    S = Ship('B_Battleship', 'B', 'Battleship', 650, 263)
    P = S.pal
    k = S.k
    sts = stations(263, 38.9, 8.6, 13.5, n=24, entry=0.43, run=0.24, stern_w=0.46, sheer_bow=0.46, sheer_stern=0.0,
                   dip=(0.25, 0.13, 0.09), flare=0.44, keel_w=0.40, cut_bow=0.38, cut_stern=0.66, stern_keel_w=0.62)
    S.hull(sts, P['deck'], rake=9.0, forefoot=10.0)
    S.std_marks()
    d = S.deck
    S.boxr(47, 0, d(47), (16, 0.8, 1.6), col=P['hull2'])
    S.boxr(22, 3.2, d(22), (1.4, 5, 0.9), col=P['dark'], mirror=True, kind='dark')
    # main battery
    S.gun('MainGun', 'B_Triple', 69.5, arc=148, size=1.0, barb=(6.9, 1.6), rise=1.6)
    S.gun('MainGun', 'B_Triple', 88.0, arc=148, size=1.0, barb=(6.9, 5.6), rise=5.6)
    S.gun('MainGun', 'B_Triple', 182.0, fwd=1, arc=148, size=1.0, barb=(6.9, 1.8), rise=1.8)
    S.gun('Turret', 'B_Triple', 101.0, arc=150, size=2.6, scale=0.46, barb=(3.3, 9.3), rise=9.3)
    S.gun('Turret', 'B_Triple', 168.5, fwd=1, arc=150, size=2.6, scale=0.46, barb=(3.3, 8.6), rise=8.6)
    # superstructure
    zb = d(140)
    z1 = S.house(104, 176, 11.5, zb, 3.2, nose=5, tail=6, top=(0.94, 0.985), col=P['hull2'])
    z2 = S.house(107, 172, 8.6, z1, 3.0, nose=4, tail=5, top=(0.92, 0.98))
    t = S.house(108.5, 125.5, 6.0, z2, 5.6, nose=3.5, tail=3, top=(0.86, 0.92))
    t = S.house(110.0, 124.0, 4.9, t, 6.0, nose=3, tail=2.5, top=(0.90, 0.94), shift=0.3)
    S.boxr(113.0, 6.6, t - 1.4 * k, (4.6, 6.5, 1.1), col=P['hull2'], mirror=True)
    t = S.house(111.0, 123.0, 4.2, t, 6.4, nose=2.6, tail=2.2, top=(0.90, 0.95), shift=0.3)
    t = S.house(111.8, 122.2, 3.7, t, 3.6, nose=2.2, tail=2.0, top=(1.10, 1.04), col=P['hull2'])
    t = S.house(113.0, 121.0, 3.0, t, 2.8, nose=1.8, tail=1.6, top=(0.86, 0.9))
    top = t
    S.boxr(117.0, 0, top, (31.0, 2.0, 1.8), col=P['hull2'])
    S.boxr(117.0, 15.5, top - 0.4 * k, (1.2, 3.4, 2.8), col=P['dark'], mirror=True, kind='dark')
    S.boxr(117.0, 9.0, top + 1.8 * k, (5.6, 0.5, 3.6), col=P['steel'], mirror=True, kind='dark')
    S.hullp.append(cyl('Director', 2.3 * k, 2.6 * k, segs=10, loc=(0, S.Y(117.0), top + 1.8 * k), col=P['sup']))
    S.mast(118.5, top + 4.0 * k, 7.0, spread=0, yard=4.0, legs=1)
    S.funnel(137.5, z2 - 0.5 * k, 17.0, 4.4, 7.4, rake=24, cap=0.16)
    S.house(131.0, 146.0, 6.4, z2, 4.6, nose=2, tail=2, top=(0.8, 0.9), col=P['hull2'], emit=0)
    for s in (129.5, 147.5):
        S.boxr(s, 6.2, z2, (2.6, 2.6, 6.5), col=P['hull2'], mirror=True)
        for sg in (-1, 1):
            S.lightp.append(ico('Search', r=1.25 * k, sub=1, loc=(sg * 6.2 * k, S.Y(s), z2 + 7.4 * k), col=P['glow2'], emit=1.0, jit=0))
    S.mast(151.5, z2, 22.0, spread=3.0, yard=6.0, lean=6.0)
    a = S.house(154.0, 164.0, 4.8, z2, 5.0, nose=2, tail=2, top=(0.85, 0.9))
    a = S.house(155.5, 162.5, 3.6, a, 4.2, nose=1.5, tail=1.5, top=(0.9, 0.92))
    S.boxr(159.0, 0, a, (17.0, 1.6, 1.5), col=P['hull2'])
    S.boxr(159.0, 8.5, a - 0.3 * k, (1.0, 2.8, 2.2), col=P['dark'], mirror=True, kind='dark')
    for s in (116.0, 130.0, 144.0):
        S.boxr(s, 13.6, zb, (7.5, 9.5, 4.6), col=P['hull2'], mirror=True)
    aa_row(S, 'B_AA', (116.0, 130.0, 144.0), 13.6, size=1.6, scale=1.45, z=zb + 4.6 * k)
    aa_row(S, 'B_AA', (109.0, 123.0, 137.0, 151.0, 163.0), 9.6, size=1.0, scale=0.95, z=z1)
    aa_row(S, 'B_AA', (58.0, 200.0, 226.0), 9.0, size=1.0, scale=0.95)
    aa_row(S, 'B_AA', (36.0, 246.0), 0.0, size=1.0, scale=0.95)
    S.house(196.0, 214.0, 9.0, d(205), 2.6, nose=2, tail=4, top=(0.9, 0.96), col=P['hull2'])
    for sg in (-1, 1):
        S.darkp.append(box('Catapult', (2.2 * k, 19.0 * k, 1.4 * k), loc=(sg * 10.5 * k, S.Y(243.0), d(243) + 0.7 * k), rot=(0, 0, sg * 14), col=P['steel']))
    S.darkp.append(sweep('Crane', [(0, S.Y(257.0), d(257)), (0, S.Y(256.0), d(257) + 8 * k), (0, S.Y(243.0), d(257) + 13.5 * k)], [0.6 * k, 0.5 * k, 0.3 * k], segs=4, col=P['steel']))
    S.hangar(229.0, S.at(229.0)[2] * 0.985 / k, 3.2 * k, (1.0, -0.35, 0.12), w=11.0, h=3.6)
    # space fittings
    kz = S.keel
    S.gun('MainGun', 'B_Triple', 92.0, up=-1, fwd=-1, arc=150, size=1.0, barb=(6.9, 1.4), rise=1.4)
    S.gun('MainGun', 'B_Triple', 170.0, up=-1, fwd=1, arc=150, size=1.0, barb=(6.9, 1.4), rise=1.4)
    g = S.house(112.0, 152.0, 6.2, kz(130), 3.6, nose=7, tail=6, top=(0.8, 0.9), down=True)
    g = S.house(120.0, 144.0, 4.0, g, 3.0, nose=5, tail=4, top=(0.75, 0.85), down=True, col=P['sup'])
    S.lightp.append(box('KeelLight', (1.2 * k, 16 * k, 0.5 * k), loc=(0, S.Y(132.0), g - 0.2 * k), col=P['glow'], emit=1.0, jit=0))
    aa_row(S, 'B_AA', (70.0, 150.0, 200.0), 5.0, up=-1, size=1.0, scale=0.95)
    aa_row(S, 'B_AA', (104.0, 186.0), 16.2, size=1.0, scale=0.95, tilt=118, z=-2.2 * k)
    zs = S.keel(263)
    S.hullp.append(prism('EngineBlock', plan(S.Y(232.0), S.Y(262.0), 12.5 * k, nose=10 * k, nw=0.55), zs * 1.02, 1.5 * k, top=(0.92, 0.98), col=P['hull2'], jit=0.05))
    S.nozzle(5.3, -5.0, 3.5, mirror=True)
    S.nozzle(12.6, -1.6, 2.5, s=258.0, mirror=True)
    for sg in (-1, 1):
        S.hullp.append(tube_y('Nacelle', S.Y(222.0), S.Y(257.0), 1.6 * k, 3.0 * k, x=sg * 12.6 * k, z=-1.6 * k, segs=10, col=P['hull2']))
    S.fin([(232, -1.2 * k), (262, -1.2 * k), (266, -2.6 * k), (240, -2.6 * k)], x=13.0, thick=1.0, mirror=True, lean=-72)
    S.fin([(216, zs + 1 * k), (258, zs + 1 * k), (263, zs - 10 * k), (250, zs - 10 * k)], thick=1.4, col=P['low'])
    S.lightp.append(box('BowLight', (0.5 * k, 0.5 * k, 2.2 * k), loc=(0, S.Y(0) - 8.6 * k, d(0) - 1.6 * k), col=P['glow2'], emit=1.0, jit=0))
    S.sphere(117, d(117) + 16 * k, 13)
    S.sphere(140, d(140) + 9 * k, 11)
    return S


# ───────────── 高雄型 (Blue heavy cruiser) ─────────────
def takao():
    S = Ship('B_Cruiser', 'B', 'Cruiser', 430, 204)
    P = S.pal
    k = S.k
    sts = stations(204, 21.8, 5.6, 9.0, n=22, entry=0.42, run=0.26, stern_w=0.42, sheer_bow=0.62, sheer_stern=0.10,
                   dip=(0.30, 0.10, 0.10), flare=0.46, keel_w=0.42, cut_bow=0.36, cut_stern=0.66, stern_keel_w=0.6)
    S.hull(sts, P['lino'], rake=6.5, forefoot=7.0)
    S.std_marks(belt=(0.32, 0.74))
    d = S.deck
    tw = dict(size=0.5, arc=146)
    S.gun('MainGun', 'B_Twin', 35.0, barb=(4.2, 1.2), rise=1.2, **tw)
    S.gun('MainGun', 'B_Twin', 46.5, barb=(4.2, 4.4), rise=4.4, **tw)
    S.gun('MainGun', 'B_Twin', 58.0, barb=(4.2, 1.2), rise=1.2, **tw)
    S.gun('MainGun', 'B_Twin', 152.0, fwd=1, barb=(4.2, 4.2), rise=4.2, **tw)
    S.gun('MainGun', 'B_Twin', 164.0, fwd=1, barb=(4.2, 1.2), rise=1.2, **tw)
    zb = d(100)
    z1 = S.house(63, 146, 7.4, zb, 2.6, nose=4, tail=5, top=(0.95, 0.99), col=P['hull2'])
    # the castle bridge
    t = S.house(64.5, 86.0, 6.6, z1, 5.4, nose=4.5, tail=3, top=(0.94, 0.95))
    t = S.house(65.5, 85.0, 6.0, t, 5.0, nose=4.0, tail=3, top=(0.93, 0.94), shift=0.3)
    S.boxr(72.0, 6.9, t - 1.2 * k, (3.2, 7.0, 1.0), col=P['hull2'], mirror=True)
    t = S.house(67.0, 84.0, 5.2, t, 4.4, nose=3.4, tail=2.6, top=(0.9, 0.94), shift=0.3)
    t = S.house(68.5, 82.0, 4.2, t, 3.0, nose=2.6, tail=2.2, top=(1.06, 1.03), col=P['hull2'])
    t = S.house(70.0, 80.0, 3.2, t, 2.2, nose=2, tail=1.6, top=(0.85, 0.9))
    S.dome(75.0, t, 2.2, arms=4.6)
    S.mast(79.0, t, 9.0, spread=2.2, yard=4.2, lean=2.0)
    # trunked fore funnel (heavily raked) and upright aft funnel
    S.funnel(96.5, z1 - 0.5 * k, 12.5, 3.3, 6.2, rake=30, cap=0.16)
    S.funnel(110.0, z1 - 0.5 * k, 10.0, 2.5, 3.9, rake=8, cap=0.18)
    S.house(90.0, 114.0, 4.6, z1, 2.4, nose=2, tail=2, top=(0.85, 0.95), col=P['hull2'], emit=0)
    S.mast(122.0, z1, 17.0, spread=2.6, yard=4.5, lean=4.0)
    a = S.house(134.0, 146.5, 5.0, z1, 4.0, nose=2.5, tail=2, top=(0.88, 0.92))
    S.dome(140.0, a, 1.8, arms=3.4)
    S.tubes(104.0, n=4, length=9.0, x=8.4, z=zb, rise=0.3, mirror=True)
    S.tubes(121.0, n=4, length=9.0, x=8.4, z=zb, rise=0.3, mirror=True)
    for sg in (-1, 1):
        S.darkp.append(box('Catapult', (1.8 * k, 16.0 * k, 1.2 * k), loc=(sg * 7.4 * k, S.Y(128.0), z1 + 0.6 * k), rot=(0, 0, sg * 10), col=P['steel']))
    aa_row(S, 'B_AA', (90.0, 113.0), 7.9, size=1.5, scale=1.3, z=z1)
    aa_row(S, 'B_AA', (70.0, 131.0), 9.2, size=1.0, scale=0.9)
    aa_row(S, 'B_AA', (22.0, 186.0), 0.0, size=1.0, scale=0.9)
    S.hangar(132.0, S.at(132.0)[2] * 0.985 / k, 2.2 * k, (1.0, -0.35, 0.12), w=9.0, h=2.8)
    kz = S.keel
    S.gun('MainGun', 'B_Twin', 84.0, up=-1, fwd=-1, barb=(4.2, 1.2), rise=1.2, size=0.5, arc=160)
    g = S.house(96.0, 126.0, 4.2, kz(110), 2.8, nose=6, tail=5, top=(0.78, 0.9), down=True)
    S.lightp.append(box('KeelLight', (0.9 * k, 12 * k, 0.4 * k), loc=(0, S.Y(111.0), g - 0.15 * k), col=P['glow'], emit=1.0, jit=0))
    aa_row(S, 'B_AA', (52.0, 150.0), 3.0, up=-1, size=1.0, scale=0.9)
    zs = S.keel(204)
    S.hullp.append(prism('EngineBlock', plan(S.Y(180.0), S.Y(203.0), 7.6 * k, nose=8 * k, nw=0.55), zs * 1.02, 1.0 * k, top=(0.92, 0.98), col=P['hull2'], jit=0.05))
    S.nozzle(3.4, -3.2, 2.5, mirror=True)
    S.nozzle(8.0, -1.0, 1.7, s=200.0, mirror=True)
    for sg in (-1, 1):
        S.hullp.append(tube_y('Nacelle', S.Y(172.0), S.Y(199.0), 1.0 * k, 2.0 * k, x=sg * 8.0 * k, z=-1.0 * k, segs=10, col=P['hull2']))
    S.fin([(168, zs + 1 * k), (200, zs + 1 * k), (204, zs - 7 * k), (194, zs - 7 * k)], thick=1.0, col=P['low'])
    S.lightp.append(box('BowLight', (0.4 * k, 0.4 * k, 1.8 * k), loc=(0, S.Y(0) - 6.3 * k, d(0) - 1.4 * k), col=P['glow2'], emit=1.0, jit=0))
    S.sphere(75, d(75) + 12 * k, 9)
    return S


# ───────────── 陽炎型 (Blue destroyer) ─────────────
def kagero():
    S = Ship('B_Frigate', 'B', 'Frigate', 230, 118.5)
    P = S.pal
    k = S.k
    sts = stations(118.5, 11.8, 3.5, 5.6, n=20, entry=0.42, run=0.28, stern_w=0.48, sheer_bow=0.95, sheer_stern=0.0,
                   flare=0.46, keel_w=0.44, cut_bow=0.36, cut_stern=0.66, stern_keel_w=0.6)
    S.hull(sts, P['lino'], rake=4.4, forefoot=4.5)
    S.std_marks(belt=None, ports=(0.10, 0.86))
    d = S.deck
    tw = dict(size=0.3, arc=150, scale=0.60)
    S.gun('MainGun', 'B_Twin', 17.5, barb=(2.4, 0.8), rise=0.8, **tw)
    S.gun('MainGun', 'B_Twin', 90.0, fwd=1, barb=(2.4, 3.0), rise=3.0, **tw)
    S.gun('MainGun', 'B_Twin', 102.0, fwd=1, barb=(2.4, 0.8), rise=0.8, **tw)
    zb = d(60)
    t = S.house(25.0, 38.0, 3.9, d(30), 3.0, nose=3, tail=1.5, top=(0.95, 0.96), col=P['hull2'])
    t = S.house(26.5, 36.5, 3.4, t, 2.8, nose=2.6, tail=1.2, top=(0.92, 0.94))
    t = S.house(27.5, 35.5, 3.0, t, 2.2, nose=2.2, tail=1, top=(1.06, 1.03), col=P['hull2'])
    S.dome(31.5, t, 1.4, arms=2.4)
    S.mast(37.5, d(37.5), 17.0, spread=1.6, yard=3.2, lean=2.0)
    S.funnel(46.5, zb, 8.5, 1.7, 3.1, rake=12, cap=0.16)
    S.funnel(63.0, zb, 7.2, 1.5, 2.5, rake=12, cap=0.18)
    S.tubes(55.0, n=4, length=8.5, rise=1.0)
    S.tubes(73.0, n=4, length=8.5, rise=1.0)
    S.house(80.0, 94.0, 2.9, zb, 2.6, nose=1.5, tail=1.5, top=(0.92, 0.96))
    S.mast(79.0, zb, 10.0, spread=0, yard=2.0, legs=1)
    aa_row(S, 'B_AA', (41.0,), 3.6, size=1.0, scale=0.6)
    aa_row(S, 'B_AA', (68.0, 111.0), 0.0, size=1.0, scale=0.6, rise=1.2)
    S.boxr(68.0, 0, zb, (4.0, 4.0, 1.2), col=P['hull2'])
    S.boxr(111.0, 0, d(111), (3.4, 3.4, 1.2), col=P['hull2'])
    kz = S.keel
    g = S.house(50.0, 70.0, 2.3, kz(60), 1.7, nose=4, tail=3, top=(0.75, 0.9), down=True)
    S.lightp.append(box('KeelLight', (0.5 * k, 7 * k, 0.3 * k), loc=(0, S.Y(60.0), g - 0.1 * k), col=P['glow'], emit=1.0, jit=0))
    aa_row(S, 'B_AA', (34.0, 88.0), 0.0, up=-1, size=1.0, scale=0.6)
    zs = S.keel(118.5)
    S.hullp.append(prism('EngineBlock', plan(S.Y(104.0), S.Y(118.0), 4.3 * k, nose=5 * k, nw=0.55), zs * 1.02, 0.6 * k, top=(0.92, 0.98), col=P['hull2'], jit=0.05))
    S.nozzle(2.2, -2.1, 1.75, mirror=True)
    S.fin([(98, zs + 0.6 * k), (116, zs + 0.6 * k), (118.5, zs - 4.4 * k), (112, zs - 4.4 * k)], thick=0.7, col=P['low'])
    S.lightp.append(box('BowLight', (0.3 * k, 0.3 * k, 1.2 * k), loc=(0, S.Y(0) - 4.3 * k, d(0) - 1.0 * k), col=P['glow2'], emit=1.0, jit=0))
    return S


def stripes(S, pairs, col, col2=None, u1=1.98):
    """Angled recognition stripes on both hull sides. pairs: [(s, width, slant)]."""
    for (s, w, sl) in pairs:
        for sg in (-1, 1):
            rows = [(u, s + sl * u / 2.0, s + w + sl * u / 2.0) for u in (0.02, 1.0, u1)]
            S.hullp.append(S.decal('Stripe', rows, col, sign=sg, out=0.3 * S.k))
            if col2:
                rows = [(u, s + w + sl * u / 2.0, s + w * 1.8 + sl * u / 2.0) for u in (0.02, 1.0, u1)]
                S.hullp.append(S.decal('Stripe', rows, col2, sign=sg, out=0.3 * S.k))


# ───────────── Fletcher type (Red destroyer) ─────────────
def fletcher():
    S = Ship('R_Frigate', 'R', 'Frigate', 230, 114.8)
    P = S.pal
    k = S.k
    sts = stations(114.8, 12.4, 4.3, 5.6, n=20, entry=0.40, run=0.30, stern_w=0.52, sheer_bow=0.50, sheer_stern=0.0,
                   flare=0.40, keel_w=0.46, cut_bow=0.40, cut_stern=0.66, stern_keel_w=0.62)
    S.hull(sts, P['lino'], rake=3.6, forefoot=3.0)
    S.std_marks(belt=None, ports=(0.10, 0.86))
    stripes(S, [(40, 3.0, 7.0)], P['accent'], '#d8d8d8')
    d = S.deck
    sg1 = dict(size=0.3, arc=150)
    S.gun('MainGun', 'R_Single', 16.5, barb=(2.0, 0.6), rise=0.6, **sg1)
    S.gun('MainGun', 'R_Single', 24.5, barb=(2.0, 3.0), rise=3.0, **sg1)
    S.gun('MainGun', 'R_Single', 80.5, fwd=1, barb=(2.0, 3.2), rise=3.2, **sg1)
    S.gun('MainGun', 'R_Single', 89.5, fwd=1, barb=(2.0, 3.0), rise=3.0, **sg1)
    S.gun('MainGun', 'R_Single', 100.0, fwd=1, barb=(2.0, 0.6), rise=0.6, **sg1)
    zb = d(60)
    t = S.house(28.0, 42.0, 4.3, d(32), 2.8, nose=3.2, tail=1.5, top=(0.96, 0.97), col=P['hull2'], nw=0.62)
    t = S.house(29.0, 40.0, 3.7, t, 2.7, nose=3.0, tail=1.2, top=(0.94, 0.95), nw=0.66)
    t = S.house(30.0, 38.5, 3.2, t, 2.3, nose=2.6, tail=1, top=(0.9, 0.92), nw=0.7)
    S.hullp.append(cyl('Director', 1.5 * k, 1.9 * k, segs=10, loc=(0, S.Y(35.0), t), col=P['sup']))
    S.boxr(35.0, 0, t + 1.9 * k, (4.4, 0.5, 0.5), col=P['dark'], kind='dark')
    S.mast(40.5, t - 2 * k, 14.0, spread=0, yard=3.4, legs=1)
    S.funnel(47.5, zb, 8.2, 1.5, 3.0, rake=0, cap=0.2, flare=1.25)
    S.funnel(63.5, zb, 7.6, 1.5, 3.0, rake=0, cap=0.2, flare=1.25)
    S.house(43.0, 68.0, 2.4, zb, 2.2, nose=1.5, tail=1.5, top=(0.9, 0.97), col=P['hull2'], emit=0)
    S.tubes(55.5, n=5, length=8.0, rise=2.6)
    S.tubes(72.0, n=5, length=8.0, rise=1.0)
    S.house(76.0, 92.0, 3.0, zb, 2.6, nose=1.5, tail=1.5, top=(0.94, 0.97))
    aa_row(S, 'R_AA', (44.0,), 4.0, size=1.0, scale=0.6)
    aa_row(S, 'R_AA', (67.5, 108.0), 0.0, size=1.0, scale=0.6, rise=2.4)
    S.boxr(67.5, 0, zb, (3.6, 3.6, 2.4), col=P['hull2'])
    S.boxr(108.0, 0, d(108), (3.4, 3.4, 2.4), col=P['hull2'])
    kz = S.keel
    g = S.house(48.0, 70.0, 2.6, kz(60), 1.8, nose=3, tail=3, top=(0.7, 0.9), down=True)
    S.lightp.append(box('KeelLight', (0.5 * k, 7 * k, 0.3 * k), loc=(0, S.Y(59.0), g - 0.1 * k), col=P['glow'], emit=1.0, jit=0))
    aa_row(S, 'R_AA', (32.0, 86.0), 0.0, up=-1, size=1.0, scale=0.6)
    zs = S.keel(114.8)
    S.hullp.append(prism('EngineBlock', plan(S.Y(100.0), S.Y(114.4), 4.7 * k, nose=5 * k, nw=0.6), zs * 1.02, 1.0 * k, top=(0.94, 0.98), col=P['hull2'], jit=0.05))
    S.nozzle(2.4, -2.0, 1.8, mirror=True)
    S.fin([(96, zs + 0.6 * k), (113, zs + 0.6 * k), (114.8, zs - 3.6 * k), (106, zs - 3.6 * k)], x=2.4, thick=0.6, col=P['low'], mirror=True, lean=-18)
    return S


# ───────────── Hipper type (Red heavy cruiser) ─────────────
def hipper():
    S = Ship('R_Cruiser', 'R', 'Cruiser', 430, 205)
    P = S.pal
    k = S.k
    sts = stations(205, 22.0, 6.6, 9.2, n=22, entry=0.40, run=0.26, stern_w=0.46, sheer_bow=0.42, sheer_stern=0.0,
                   flare=0.50, keel_w=0.44, cut_bow=0.42, cut_stern=0.68, stern_keel_w=0.62)
    S.hull(sts, P['deck'], rake=11.0, forefoot=4.0)
    S.std_marks(belt=(0.30, 0.76))
    stripes(S, [(60, 5.0, 12.0), (150, 5.0, -12.0)], P['accent'], '#d8d8d8')
    d = S.deck
    tw = dict(size=0.5, arc=146, scale=0.60)
    S.gun('MainGun', 'R_Twin', 38.0, barb=(3.7, 1.2), rise=1.2, **tw)
    S.gun('MainGun', 'R_Twin', 50.5, barb=(3.7, 4.6), rise=4.6, **tw)
    S.gun('MainGun', 'R_Twin', 152.5, fwd=1, barb=(3.7, 4.4), rise=4.4, **tw)
    S.gun('MainGun', 'R_Twin', 165.0, fwd=1, barb=(3.7, 1.2), rise=1.2, **tw)
    zb = d(100)
    z1 = S.house(58, 147, 7.6, zb, 2.8, nose=4, tail=5, top=(0.95, 0.99), col=P['hull2'])
    c = S.house(60.0, 70.0, 4.6, z1, 4.4, nose=3, tail=1, top=(0.9, 0.92), nw=0.6)       # conning tower
    S.dome(65.0, c, 1.9, arms=3.6)
    t = S.house(70.0, 82.0, 4.6, z1, 7.0, nose=2, tail=2, top=(0.86, 0.9))
    t = S.house(71.5, 80.5, 3.6, t, 7.0, nose=1.6, tail=1.6, top=(0.88, 0.9))
    S.boxr(76.0, 0, t - 2.4 * k, (13.0, 6.0, 0.9), col=P['hull2'])                         # admiral's bridge platform
    t = S.house(72.5, 79.5, 3.0, t, 5.0, nose=1.4, tail=1.4, top=(1.12, 1.06), col=P['hull2'])
    S.dome(76.0, t, 2.4, arms=4.4)
    S.mast(79.0, t, 8.0, spread=0, yard=3.4, legs=1)
    S.funnel(96.0, z1 - 0.5 * k, 13.0, 3.5, 6.0, rake=4, cap=0.22, flare=1.12)
    S.house(88.0, 104.0, 5.2, z1, 3.6, nose=2, tail=2, top=(0.82, 0.92), col=P['hull2'], emit=0)
    S.house(105.0, 121.0, 5.6, z1, 5.4, nose=0, tail=0, top=(0.96, 0.98))                # aircraft hangar
    S.darkp.append(box('Catapult', (17.0 * k, 1.8 * k, 1.2 * k), loc=(0, S.Y(126.0), z1 + 0.6 * k), rot=(0, 0, 12), col=P['steel']))
    S.mast(128.5, z1, 20.0, spread=0, yard=4.0, legs=1)
    a = S.house(131.0, 146.0, 4.8, z1, 4.2, nose=2, tail=2.5, top=(0.88, 0.92))
    S.dome(139.0, a, 2.0, arms=3.8)
    S.tubes(112.0, n=3, length=8.0, x=9.0, z=zb, rise=0.3, mirror=True)
    aa_row(S, 'R_AA', (73.0, 100.0, 136.0), 8.3, size=1.5, scale=1.25, z=z1)
    aa_row(S, 'R_AA', (86.0, 122.0), 9.4, size=1.0, scale=0.9)
    aa_row(S, 'R_AA', (24.0, 188.0), 0.0, size=1.0, scale=0.9)
    S.hangar(113.0, S.at(113.0)[2] * 0.985 / k, 2.4 * k, (1.0, -0.3, 0.12), w=9.0, h=2.8)
    kz = S.keel
    S.gun('MainGun', 'R_Twin', 84.0, up=-1, fwd=-1, barb=(3.7, 1.2), rise=1.2, size=0.5, arc=160, scale=0.60)
    g = S.house(98.0, 128.0, 4.4, kz(112), 3.0, nose=4, tail=4, top=(0.7, 0.9), down=True)
    S.lightp.append(box('KeelLight', (0.9 * k, 12 * k, 0.4 * k), loc=(0, S.Y(113.0), g - 0.15 * k), col=P['glow'], emit=1.0, jit=0))
    aa_row(S, 'R_AA', (54.0, 152.0), 3.0, up=-1, size=1.0, scale=0.9)
    zs = S.keel(205)
    S.hullp.append(prism('EngineBlock', plan(S.Y(180.0), S.Y(204.4), 8.0 * k, nose=8 * k, nw=0.6), zs * 1.02, 1.6 * k, top=(0.94, 0.98), col=P['hull2'], jit=0.05))
    S.nozzle(0.0, -3.6, 2.5)
    S.nozzle(5.4, -2.6, 2.1, mirror=True)
    S.fin([(170, zs + 1 * k), (201, zs + 1 * k), (205, zs - 6.5 * k), (190, zs - 6.5 * k)], x=4.6, thick=0.9, col=P['low'], mirror=True, lean=-20)
    S.sphere(76, d(76) + 12 * k, 9)
    return S


# ───────────── Bismarck type (Red battleship) ─────────────
def bismarck(name='R_Battleship', cls='Battleship'):
    S = Ship(name, 'R', cls, 650, 251)
    P = S.pal
    k = S.k
    sts = stations(251, 36.0, 8.4, 13.5, n=24, entry=0.40, run=0.25, stern_w=0.50, sheer_bow=0.40, sheer_stern=0.0,
                   flare=0.48, keel_w=0.42, cut_bow=0.42, cut_stern=0.68, stern_keel_w=0.64)
    S.hull(sts, P['deck'], rake=12.0, forefoot=4.0)
    S.std_marks()
    stripes(S, [(52, 6.0, 15.0), (70, 6.0, 15.0), (178, 6.0, -15.0), (196, 6.0, -15.0)], P['accent'], '#dcdcdc')
    d = S.deck
    S.boxr(40, 0, d(40), (15, 0.8, 1.5), col=P['hull2'])
    tw = dict(size=0.9, arc=146)
    S.gun('MainGun', 'R_Twin', 58.0, barb=(6.4, 1.8), rise=1.8, **tw)
    S.gun('MainGun', 'R_Twin', 76.5, barb=(6.4, 6.0), rise=6.0, **tw)
    S.gun('MainGun', 'R_Twin', 177.0, fwd=1, barb=(6.4, 5.6), rise=5.6, **tw)
    S.gun('MainGun', 'R_Twin', 195.5, fwd=1, barb=(6.4, 1.8), rise=1.8, **tw)
    zb = d(125)
    z1 = S.house(84, 168, 12.6, zb, 3.0, nose=5, tail=6, top=(0.95, 0.99), col=P['hull2'])
    z2 = S.house(88, 162, 9.0, z1, 3.0, nose=4, tail=5, top=(0.93, 0.98))
    # 15 cm twin secondaries on the beam (three a side)
    for s in (95.0, 113.0, 146.0):
        S.gun('Turret', 'R_Twin', s, x=14.2, z=zb + 1.2 * k, side=True, arc=92, size=2.4, scale=0.44, mirror=True)
        for sg in (-1, 1):
            S.hullp.append(cyl('Barbette', 2.9 * k, 1.2 * k, segs=10, loc=(sg * 14.2 * k, S.Y(s), zb), col=P['hull2']))
    c = S.house(88.5, 97.0, 4.6, z2, 4.6, nose=3, tail=1, top=(0.9, 0.92), nw=0.6)         # conning tower
    S.dome(93.0, c, 2.1, arms=4.2)
    t = S.house(97.0, 110.0, 5.6, z2, 7.0, nose=2, tail=2.4, top=(0.86, 0.9))
    t = S.house(98.5, 108.5, 4.5, t, 7.6, nose=1.8, tail=2.0, top=(0.88, 0.9))
    S.boxr(103.5, 0, t - 2.6 * k, (16.0, 7.0, 0.9), col=P['hull2'])
    t = S.house(99.5, 107.5, 3.7, t, 5.6, nose=1.5, tail=1.5, top=(1.14, 1.06), col=P['hull2'])
    S.dome(103.5, t, 2.9, arms=5.4)
    S.mast(107.0, t, 9.0, spread=0, yard=4.0, legs=1)
    S.funnel(124.0, z2 - 0.5 * k, 14.5, 5.0, 8.4, rake=3, cap=0.2, flare=1.1)
    S.house(115.0, 133.0, 7.0, z2, 4.4, nose=2, tail=2, top=(0.84, 0.94), col=P['hull2'], emit=0)
    for s in (118.0, 130.0):
        for sg in (-1, 1):
            S.lightp.append(ico('Search', r=1.2 * k, sub=1, loc=(sg * 6.6 * k, S.Y(s), z2 + 5.4 * k), col=P['glow2'], emit=1.0, jit=0))
    S.darkp.append(box('Catapult', (33.0 * k, 2.2 * k, 1.3 * k), loc=(0, S.Y(137.5), z1 + 0.65 * k), col=P['steel']))
    S.mast(141.0, z2, 24.0, spread=0, yard=5.0, legs=1)
    S.house(141.0, 152.0, 6.2, z2, 4.6, nose=0, tail=2, top=(0.94, 0.96))                  # aft hangar
    a = S.house(153.0, 162.0, 4.6, z2, 6.0, nose=1.5, tail=2, top=(0.86, 0.9))
    S.dome(157.5, a, 2.6, arms=5.0)
    aa_row(S, 'R_AA', (104.0, 122.0, 138.0, 156.0), 10.4, size=1.6, scale=1.4, z=z1)
    aa_row(S, 'R_AA', (44.0, 208.0), 8.5, size=1.0, scale=0.95)
    aa_row(S, 'R_AA', (28.0, 228.0), 0.0, size=1.0, scale=0.95)
    aa_row(S, 'R_AA', (128.0, 166.0), 6.0, size=1.0, scale=0.95, z=z2)
    S.hangar(130.0, S.at(130.0)[2] * 0.985 / k, 3.4 * k, (1.0, -0.3, 0.12), w=11.0, h=3.6)
    kz = S.keel
    S.gun('MainGun', 'R_Twin', 86.0, up=-1, fwd=-1, arc=150, size=0.9, barb=(6.4, 1.4), rise=1.4)
    S.gun('MainGun', 'R_Twin', 170.0, up=-1, fwd=1, arc=150, size=0.9, barb=(6.4, 1.4), rise=1.4)
    g = S.house(106.0, 150.0, 6.4, kz(128), 3.8, nose=5, tail=5, top=(0.72, 0.9), down=True)
    g = S.house(116.0, 140.0, 3.8, g, 2.6, nose=3, tail=3, top=(0.7, 0.85), down=True, col=P['sup'])
    S.lightp.append(box('KeelLight', (1.2 * k, 16 * k, 0.5 * k), loc=(0, S.Y(128.0), g - 0.2 * k), col=P['glow'], emit=1.0, jit=0))
    aa_row(S, 'R_AA', (64.0, 152.0, 196.0), 5.0, up=-1, size=1.0, scale=0.95)
    aa_row(S, 'R_AA', (100.0, 182.0), 15.2, size=1.0, scale=0.95, tilt=118, z=-2.2 * k)
    zs = S.keel(251)
    S.hullp.append(prism('EngineBlock', plan(S.Y(220.0), S.Y(250.4), 13.0 * k, nose=10 * k, nw=0.6), zs * 1.02, 2.0 * k, top=(0.94, 0.98), col=P['hull2'], jit=0.05))
    S.nozzle(0.0, -5.6, 3.6)
    S.nozzle(8.2, -4.0, 3.3, mirror=True)
    S.fin([(206, zs + 1 * k), (246, zs + 1 * k), (251, zs - 9 * k), (232, zs - 9 * k)], x=6.0, thick=1.2, col=P['low'], mirror=True, lean=-22)
    S.sphere(103, d(103) + 15 * k, 13)
    S.sphere(128, d(128) + 9 * k, 11)
    return S


# ───────────── the never-built super battleship (Red dreadnought) ─────────────
def dreadnought():
    S = Ship('R_Dreadnought', 'R', 'Dreadnought', 1100, 345)
    P = S.pal
    k = S.k
    sts = stations(345, 52.0, 10.5, 18.0, n=26, entry=0.38, run=0.24, stern_w=0.56, sheer_bow=0.36, sheer_stern=0.0,
                   flare=0.40, keel_w=0.48, cut_bow=0.62, cut_stern=0.72, stern_keel_w=0.66, full=0.9)
    S.hull(sts, P['lino'], rake=10.0, forefoot=-22.0)          # ram prow: the keel runs ahead of the deck
    S.std_marks(belt=(0.24, 0.80))
    stripes(S, [(64, 7.0, 18.0), (84, 7.0, 18.0), (104, 7.0, 18.0), (236, 7.0, -18.0), (256, 7.0, -18.0), (276, 7.0, -18.0)], P['accent'], '#101114')
    d = S.deck
    S.boxr(50, 0, d(50), (20, 1.0, 2.0), col=P['hull2'])
    tw = dict(size=1.2, arc=146, scale=1.12)
    S.gun('MainGun', 'R_Triple', 76.0, barb=(8.2, 2.0), rise=2.0, **tw)
    S.gun('MainGun', 'R_Triple', 99.0, barb=(8.2, 7.2), rise=7.2, **tw)
    S.gun('MainGun', 'R_Triple', 246.0, fwd=1, barb=(8.2, 7.0), rise=7.0, **tw)
    S.gun('MainGun', 'R_Triple', 269.0, fwd=1, barb=(8.2, 2.0), rise=2.0, **tw)
    zb = d(170)
    z1 = S.house(110, 236, 18.5, zb, 3.6, nose=7, tail=8, top=(0.95, 0.99), col=P['hull2'])
    z2 = S.house(115, 230, 13.5, z1, 3.4, nose=5, tail=6, top=(0.93, 0.98))
    for s in (124.0, 148.0, 196.0, 220.0):
        S.gun('Turret', 'R_Twin', s, x=20.6, z=zb + 1.4 * k, side=True, arc=95, size=3.0, scale=0.52, mirror=True)
        for sg in (-1, 1):
            S.hullp.append(cyl('Barbette', 3.5 * k, 1.4 * k, segs=10, loc=(sg * 20.6 * k, S.Y(s), zb), col=P['hull2']))
    c = S.house(116.0, 127.0, 6.0, z2, 5.6, nose=4, tail=1, top=(0.9, 0.92), nw=0.6)
    S.dome(122.0, c, 2.8, arms=5.6)
    t = S.house(127.0, 145.0, 7.6, z2, 9.0, nose=3, tail=3, top=(0.86, 0.9))
    t = S.house(129.0, 143.0, 6.2, t, 9.0, nose=2.4, tail=2.4, top=(0.88, 0.9))
    S.boxr(136.0, 0, t - 3.2 * k, (23.0, 9.0, 1.1), col=P['hull2'])
    t = S.house(130.5, 141.5, 5.2, t, 8.0, nose=2, tail=2, top=(0.9, 0.92))
    S.boxr(136.0, 0, t - 2.6 * k, (17.0, 7.0, 1.0), col=P['hull2'])
    t = S.house(131.5, 140.5, 4.4, t, 6.0, nose=1.8, tail=1.8, top=(1.16, 1.08), col=P['hull2'])
    S.dome(136.0, t, 3.6, arms=7.0)
    S.mast(140.0, t, 11.0, spread=0, yard=5.0, legs=1)
    S.funnel(160.0, z2 - 0.5 * k, 17.0, 5.6, 8.6, rake=5, cap=0.2, flare=1.1)
    S.funnel(186.0, z2 - 0.5 * k, 15.0, 5.2, 8.0, rake=5, cap=0.2, flare=1.1)
    S.house(150.0, 196.0, 8.6, z2, 4.6, nose=2, tail=2, top=(0.84, 0.95), col=P['hull2'], emit=0)
    S.mast(173.0, z2 + 4.6 * k, 22.0, spread=3.4, yard=6.5, lean=0)
    a = S.house(202.0, 216.0, 6.6, z2, 8.0, nose=2, tail=2.4, top=(0.86, 0.9))
    a = S.house(204.0, 214.0, 5.0, a, 6.0, nose=1.6, tail=1.6, top=(1.1, 1.05), col=P['hull2'])
    S.dome(209.0, a, 3.2, arms=6.2)
    S.house(218.0, 229.0, 7.0, z2, 4.4, nose=0, tail=2, top=(0.94, 0.96))
    aa_row(S, 'R_AA', (112.0, 136.0, 160.0, 184.0, 208.0, 232.0), 15.2, size=1.6, scale=1.5, z=z1)
    aa_row(S, 'R_AA', (56.0, 290.0), 11.0, size=1.0, scale=1.05)
    aa_row(S, 'R_AA', (34.0, 312.0), 0.0, size=1.0, scale=1.05)
    aa_row(S, 'R_AA', (152.0, 194.0), 10.0, size=1.0, scale=1.05, z=z2)
    S.hangar(166.0, S.at(166.0)[2] * 0.985 / k, 4.0 * k, (1.0, -0.3, 0.12), w=12.0, h=4.0)
    S.hangar(192.0, S.at(192.0)[2] * 0.985 / k, 4.0 * k, (1.0, -0.3, 0.12), w=12.0, h=4.0)
    # armour slabs and glowing vents along the lower hull
    for (s0, s1) in ((120, 160), (176, 216)):
        for sg in (-1, 1):
            rows = [(u, s0 + (u - 2.5) * 3, s1 - (u - 2.5) * 3) for u in (2.62, 3.0, 3.7)]
            S.hullp.append(S.decal('Slab', rows, P['hull2'], sign=sg, out=1.6 * k))
            rows = [(u, s0 + 8, s1 - 8) for u in (3.76, 3.92)]
            S.lightp.append(S.decal('Vent', rows, P['glow'], sign=sg, out=0.5 * k, emit=1.0))
    kz = S.keel
    S.gun('MainGun', 'R_Triple', 108.0, up=-1, fwd=-1, barb=(8.2, 1.6), rise=1.6, **tw)
    S.gun('MainGun', 'R_Triple', 172.0, up=-1, fwd=-1, barb=(8.2, 5.0), rise=5.0, size=1.2, arc=175, scale=1.12)
    S.gun('MainGun', 'R_Triple', 240.0, up=-1, fwd=1, barb=(8.2, 1.6), rise=1.6, **tw)
    g = S.house(128.0, 160.0, 7.0, kz(144), 4.4, nose=6, tail=5, top=(0.72, 0.9), down=True)
    S.lightp.append(box('KeelLight', (1.4 * k, 14 * k, 0.5 * k), loc=(0, S.Y(144.0), g - 0.2 * k), col=P['glow'], emit=1.0, jit=0))
    g = S.house(186.0, 222.0, 7.0, kz(204), 4.4, nose=5, tail=6, top=(0.72, 0.9), down=True)
    S.lightp.append(box('KeelLight', (1.4 * k, 16 * k, 0.5 * k), loc=(0, S.Y(204.0), g - 0.2 * k), col=P['glow'], emit=1.0, jit=0))
    aa_row(S, 'R_AA', (80.0, 140.0, 206.0, 268.0), 8.0, up=-1, size=1.0, scale=1.05)
    aa_row(S, 'R_AA', (130.0, 172.0, 214.0), 23.0, size=1.0, scale=1.05, tilt=118, z=-3.0 * k)
    zs = S.keel(345)
    S.hullp.append(prism('EngineBlock', plan(S.Y(300.0), S.Y(344.4), 19.0 * k, nose=14 * k, nw=0.6), zs * 1.02, 2.4 * k, top=(0.94, 0.98), col=P['hull2'], jit=0.05))
    S.nozzle(0.0, -7.6, 4.8)
    S.nozzle(11.0, -9.4, 3.4, mirror=True)
    S.nozzle(11.5, -2.6, 3.4, mirror=True)
    S.fin([(282, zs + 1 * k), (338, zs + 1 * k), (345, zs - 14 * k), (318, zs - 14 * k)], x=9.0, thick=1.6, col=P['low'], mirror=True, lean=-26)
    S.fin([(292, 2.0 * k), (336, 2.0 * k), (345, 20 * k), (326, 20 * k)], x=19.0, thick=1.4, col=P['hull2'], mirror=True, lean=24)
    S.sphere(136, d(136) + 20 * k, 15)
    S.sphere(173, d(173) + 12 * k, 14)
    S.sphere(209, d(209) + 14 * k, 12)
    return S


SHIPS += [yamato, takao, kagero, fletcher, hipper, bismarck, dreadnought]

# ───────────── build ─────────────
import json
os.makedirs(os.path.join(HERE, '_layout'), exist_ok=True)
for fn in SHIPS:
    nm = {'yamato': 'B_Battleship', 'takao': 'B_Cruiser', 'kagero': 'B_Frigate', 'fletcher': 'R_Frigate', 'hipper': 'R_Cruiser',
          'bismarck': 'R_Battleship', 'dreadnought': 'R_Dreadnought'}[fn.__name__]
    if ONLY and nm not in ONLY:
        continue
    S = fn()
    parts = S.parts()
    if EXPORT:
        export_model(S.name, parts, OUT, ao_strength=0.62, ao_dist=S.L * 0.035, ao_ground=False, ao_samples=24)
        order = {'MainGun': 0, 'Turret': 1, 'Hangar': 2, 'Engine': 3}
        hps = sorted(S.hps, key=lambda h: order[h[0]])
        rad = max((c.length + r) for c, r in S.spheres)
        json.dump(dict(name=S.name, team=S.team, cls=S.cls, length=S.L, radius=round(rad, 1),
                       points=[dict(kind=h[0], pos=[round(v, 2) for v in uvec(h[1])], up=[round(v, 3) for v in uvec(h[2])], fwd=[round(v, 3) for v in uvec(h[3])],
                                    arc=h[4], size=round(h[5], 3), model=h[6], scale=round(h[7], 3)) for h in hps],
                       hull=[dict(c=[round(v, 1) for v in uvec(c)], r=round(r, 1)) for c, r in S.spheres]),
                  open(os.path.join(HERE, '_layout', S.name + '.json'), 'w'), indent=0)
    else:
        bake_ao(parts, strength=0.62, dist=S.L * 0.035, ground=False, samples=12)
    tur = place_turrets(S, LIB)
    bake_ao(tur, strength=0.4, dist=S.L * 0.01, ground=False, samples=6)
    beauty(os.path.join(PREV, S.name + '_a.png'), parts + tur, view=(0.62, -0.70, 0.36), res=(1500, 760), bg=(0.05, 0.06, 0.09))
    beauty(os.path.join(PREV, S.name + '_b.png'), parts + tur, view=(1.0, 0.02, 0.04), res=(1500, 420), bg=(0.05, 0.06, 0.09))
    for o in parts + tur:
        o.hide_render = True
    print('[ship] %s tris=%d (with turrets %d) hardpoints=%d spheres=%d' % (S.name, tris(parts), tris(parts + tur), len(S.hps), len(S.spheres)))
