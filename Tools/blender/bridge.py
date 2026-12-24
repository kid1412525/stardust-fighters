# The flagship's bridge, seen from the captain's place. Run: Blender -b --python Tools/blender/bridge.py -- [noexport]
#
# Built round the captain's eye (origin), real metres, game axes (x right, y up, z forward). The captain stands on a low platform (PLAT) a step
# above the deck (FLOOR), so the crew's heads stay below the line of sight. Laid out after photographs of
# wartime battleship bridges: a band of tall windows between thin posts, instrument boxes and voice pipes under them, repeaters on the
# header, a brass binnacle, cable runs overhead. In the middle stands a plotting table whose picture the game draws live (Bridge.cs).
# Parts: Shell (painted steel), Deck, Metal, Brass, Glow, Panes, Wheel, needles N_Speed N_Rudder N_Head N_Shield N_Hull N_Power,
# lamps L_G0..4 (main turrets), L_S0..1 (secondaries), L_Alarm; clock hands N_ClockH/M/S.
import sys, os, math, random
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from interiorkit import *

ROOT = os.path.normpath(os.path.join(HERE, '..', '..'))
OUT = os.path.join(ROOT, 'Assets', 'Resources', 'Models')
PREV = os.path.join(HERE, '_preview')
ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
EXPORT = 'noexport' not in ARGS
reset()
random.seed(44)
seed(44)

FLOOR, SILL, HEAD, CEIL = -1.97, -0.95, 0.72, 1.12
PLAT = -1.62
GREY, GREY2, GREY3, LINO = '#8a9297', '#6f777d', '#565d63', '#3f4a4c'
TABLE = (0.0, -0.66, 1.30)
TABLE_R = 0.42
# the window wall in plan (x, z), centre to starboard; port is its mirror image
WALL = [(0.85, 2.30), (2.05, 1.80), (2.92, 0.80), (3.16, -0.50), (3.16, -1.50)]
SIDE = WALL[-1][0]
REAR = -2.75
K = Kit()


def seg(i):
    """End points of window bay i (0 = centre bay, 1.. starboard, -1.. port), left to right as the captain sees them."""
    if i == 0:
        return (-WALL[0][0], WALL[0][1]), WALL[0]
    a, b = WALL[abs(i) - 1], WALL[abs(i)]
    return (a, b) if i > 0 else ((-b[0], b[1]), (-a[0], a[1]))


def bay_board(i, y, back=0.0, tilt=0.0):
    """Board lying against bay i: origin at its middle, height y, moved `back` toward the room, leaning by tilt degrees (top toward the viewer)."""
    (x0, z0), (x1, z1) = seg(i)
    r = V(x1 - x0, 0, z1 - z0).normalized()
    n = V(r.z, 0, -r.x)                                   # into the room
    if n.dot(V(-(x0 + x1) / 2, 0, -(z0 + z1) / 2)) < 0:
        n = -n
    t = math.radians(tilt)
    u = V(0, math.cos(t), 0) + n * math.sin(t)
    o = V((x0 + x1) / 2, y, (z0 + z1) / 2) + n * back
    return Board(o, r, u), (V(x1 - x0, 0, z1 - z0)).length


BAYS = [0, 1, 2, 3, 4, -1, -2, -3, -4]

# ───────────── window wall ─────────────
for i in BAYS:
    (x0, z0), (x1, z1) = seg(i)
    bd, L = bay_board(i, 0.0)
    # plating under and over the glass
    K.add('Shell', bd.rect('Lower', 0, (FLOOR + SILL) / 2, L + 0.03, SILL - FLOOR, -0.05, 0.0, GREY2, jit=0.02))
    K.add('Shell', bd.rect('Header', 0, (HEAD + CEIL) / 2, L + 0.03, CEIL - HEAD + 0.06, -0.05, 0.0, GREY2, jit=0.02))
    # sill ledge and drip strip
    K.add('Shell', bd.rect('Sill', 0, SILL + 0.012, L + 0.05, 0.024, -0.05, 0.085, GREY, bevel=0.006))
    K.add('Shell', bd.rect('Lintel', 0, HEAD - 0.012, L + 0.05, 0.024, -0.05, 0.050, GREY, bevel=0.006))
    # sash frames with their bolts
    H = HEAD - SILL
    cy = (HEAD + SILL) / 2
    for (a, b, w, h) in ((0, SILL + 0.040, L, 0.030), (0, HEAD - 0.040, L, 0.030), (-L / 2 + 0.036, cy, 0.030, H), (L / 2 - 0.036, cy, 0.030, H)):
        K.add('Metal', bd.rect('Sash', a, b, w, h, 0.0, 0.016, GREY3, bevel=0.004))
    nb = max(3, int(L / 0.17))
    for k in range(nb):
        a = -L / 2 + 0.06 + (L - 0.12) * k / (nb - 1)
        for b in (SILL + 0.040, HEAD - 0.040):
            K.add('Metal', bd.disc('Bolt', a, b, 0.016, [(0.0062, 0), (0.0062, 0.004), (0.004, 0.0062), (0, 0.0062)], '#9aa1a7', segs=8))
    for k in range(7):
        b = SILL + 0.12 + (H - 0.24) * k / 6
        for a in (-L / 2 + 0.036, L / 2 - 0.036):
            K.add('Metal', bd.disc('Bolt', a, b, 0.016, [(0.0062, 0), (0.0062, 0.004), (0.004, 0.0062), (0, 0.0062)], '#9aa1a7', segs=8))
    if i != 0:                                            # side bays: one slim mullion; the centre pane stays clear for the sight
        K.add('Metal', bd.rect('Mullion', 0, cy, 0.024, H, -0.012, 0.020, GREY3, bevel=0.005))
    K.add('Panes', poly('Glass', [bd.on(-L / 2, SILL, -0.004), bd.on(L / 2, SILL, -0.004), bd.on(L / 2, HEAD, -0.004), bd.on(-L / 2, HEAD, -0.004)], '#9fb8c4'))
    # stiffeners, junction boxes and cable runs on the plating below
    n = max(2, int(L / 0.42))
    for k in range(n):
        a = -L / 2 + L * (k + 0.5) / n
        K.add('Shell', bd.rect('Rib', a, (FLOOR + SILL) / 2 - 0.03, 0.022, SILL - FLOOR - 0.08, 0.0, 0.040, GREY2, bevel=0.004))
    for k in range(2):
        b = -1.40 - 0.10 * k
        K.add('Metal', pipe('Run', [bd.on(-L / 2, b, 0.055), bd.on(L / 2, b, 0.055)], 0.014 - 0.004 * k, [GREY3, '#7a4a34'][k], clips=0.34, clipcol=GREY))
    if abs(i) in (1, 2, 3):
        for k in range(2):
            a = (-0.27 + 0.54 * k) * L * 0.75
            K.add('Shell', bd.rect('JBox', a, -1.22, 0.17, 0.13, 0.0, 0.075, GREY, bevel=0.010))
            K.screws(bd, [(a + sx * 0.068, -1.22 + sy * 0.048) for sx in (-1, 1) for sy in (-1, 1)], c=0.075)
            K.lamp(bd, a - 0.03, -1.22, AMBER if k else GREENL, r=0.006, c=0.075)
            K.toggle(bd, a + 0.03, -1.22, c=0.075, up=bool(k))
            K.add('Metal', pipe('Drop', [bd.on(a, -1.285, 0.03), bd.on(a, -1.60, 0.03), bd.on(a + 0.10, -1.75, 0.03), bd.on(a + 0.10, FLOOR, 0.03)], 0.008, GREY3, clips=0.2, clipcol=GREY))

# posts between the bays
pts = [(-x, z) for x, z in reversed(WALL)] + WALL
for (x, z) in pts:
    d = V(-x, 0, -z).normalized()
    c = V(x, (HEAD + SILL) / 2, z) + d * 0.004
    yaw = math.degrees(math.atan2(x, z))
    K.add('Shell', ub('Post', (0.058, HEAD - SILL + 0.10, 0.095), tuple(c), GREY, rot=(0, yaw, 0), bevel=0.010))
    K.add('Shell', ub('PostLow', (0.075, SILL - FLOOR, 0.10), (x, (FLOOR + SILL) / 2, z), GREY2, rot=(0, yaw, 0), bevel=0.010))
    for k in range(6):
        p = V(x, SILL + 0.14 + k * 0.28, z) + d * 0.053
        K.add('Metal', ub('Stud', (0.012, 0.012, 0.006), tuple(p), '#a4abb1', rot=(0, yaw, 0), bevel=0.003))

# handrail round the wall
rail = [V(x, SILL + 0.055, z) + V(-x, 0, -z).normalized() * 0.155 for x, z in pts[1:-1]]
K.add('Brass', pipe('Rail', rail, 0.0155, '#a08a5c', rad=0.12, segs=12))
for p, (x, z) in zip(rail, pts[1:-1]):
    K.add('Metal', tube('RailArm', [p, V(x, SILL - 0.01, z) + V(-x, 0, -z).normalized() * 0.05], 0.009, STEEL, segs=8))

# ───────────── instruments on the header ─────────────
def header(i, build, w=None, y=0.875, h=0.21):
    bd, L = bay_board(i, y, back=0.115, tilt=20)
    w = w or L * 0.90
    K.add('Shell', bd.rect('HBox', 0, 0, w, h, -0.13, 0.0, GREY3, bevel=0.012))
    K.add('Metal', bd.rect('HFace', 0, 0, w - 0.030, h - 0.030, 0.0, 0.003, '#1d2125', rad=0.018))
    K.screws(bd, [(sx * (w / 2 - 0.026), sy * (h / 2 - 0.026)) for sx in (-1, 1) for sy in (-1, 1)], c=0.003, r=0.005)
    build(bd, w)


LAMPS = []


def lamp_part(name, bd, a, b, r, c=0.003):
    K.add('Metal', bd.disc('LRim', a, b, c, [(r * 1.4, 0), (r * 1.35, r * 0.5), (r * 1.05, r * 0.5)], '#9aa1a7', segs=18))
    o = bd.disc(name, a, b, c + 0.001, [(r, 0), (r * 0.85, r * 0.45), (0, r * 0.7)], '#ffffff', segs=16, emit=1.0)
    LAMPS.append(join(name, [o], pivot=B(bd.on(a, b, c)), mat=GLOW))


def h_centre(bd, w):
    K.gauge(bd, -0.52, 0, 0.070, tick=ICE_, needle='N_Speed', ncol=AMBER, labels=['0', '10', '20', '30'], title='速力', c=0.003)
    K.gauge(bd, -0.33, 0, 0.070, tick='#e8eef2', sweep_=140, n=14, needle='N_Rudder', ncol=REDL, title='舵角', c=0.003)
    K.add('Glow', bd.rect('PortBar', -0.355, 0.052, 0.026, 0.004, 0.0085, 0.0092, REDL, emit=1.0), bd.rect('StbBar', -0.305, 0.052, 0.026, 0.004, 0.0085, 0.0092, GREENL, emit=1.0))
    # turret state: five lamps with their names
    K.add('Metal', bd.rect('GunPlate', 0, 0, 0.36, 0.135, 0.003, 0.010, '#2a2f34', rad=0.012))
    K.add('Glow', text(bd, '主砲', -0.128, 0.040, 0.0104, 0.026, '#cfe3ee', emit=0.8))
    for k, s in enumerate(('一', '二', '三', '四', '五')):
        a = -0.056 + k * 0.050
        lamp_part('L_G%d' % k, bd, a, 0.040, 0.0125, c=0.010)
        K.add('Glow', text(bd, s, a, 0.011, 0.0104, 0.018, '#9fb4c0', emit=0.7))
    K.add('Glow', text(bd, '副砲', -0.128, -0.036, 0.0104, 0.026, '#cfe3ee', emit=0.8))
    for k, s in enumerate(('前', '後')):
        a = -0.056 + k * 0.050
        lamp_part('L_S%d' % k, bd, a, -0.030, 0.0125, c=0.010)
        K.add('Glow', text(bd, s, a, -0.057, 0.0104, 0.018, '#9fb4c0', emit=0.7))
    lamp_part('L_Alarm', bd, 0.130, -0.030, 0.0155, c=0.010)
    K.add('Glow', text(bd, '警報', 0.130, -0.058, 0.0104, 0.018, '#ff9a86', emit=0.7))
    for k in range(3):
        K.toggle(bd, 0.050 + k * 0.026, -0.036, c=0.010, up=k != 1, s=0.9)
    K.gauge(bd, 0.33, 0, 0.070, tick=ICE_, needle='N_Shield', ncol=ICE_, title='障壁', c=0.003)
    K.gauge(bd, 0.52, 0, 0.070, tick='#8dffa8', needle='N_Hull', ncol='#d8ffe0', title='艦体', c=0.003)


header(0, h_centre, w=1.42, h=0.215)


def h_star(bd, w):
    K.gauge(bd, -0.30, 0, 0.062, tick=AMBER, needle='N_Power', title='充填', c=0.003)
    K.gauge(bd, -0.12, 0, 0.062, tick='#e8eef2', n=12, title='気圧', c=0.003)
    K.add('Glow', bd.bar('H', -0.12, 0, 0.012, 0.046, 0.004, 0.001, 65, '#e8eef2', emit=1.0))
    for r in range(3):
        for c_ in range(8):
            K.lamp(bd, 0.05 + c_ * 0.040, 0.045 - r * 0.042, random.choice([AMBER, GREENL, ICE_, REDL, GREENL, ICE_]), r=0.0062, c=0.003, on=random.random() < 0.62)


def h_port(bd, w):
    K.gauge(bd, 0.30, 0, 0.066, tick='#e8eef2', sweep_=360, n=12, needle='N_Head', ncol=REDL, title='針路', c=0.003)
    K.gauge(bd, 0.12, 0, 0.062, tick=ICE_, n=8, title='回転', c=0.003)
    K.add('Glow', bd.bar('H', 0.12, 0, 0.012, 0.046, 0.004, 0.001, -40, AMBER, emit=1.0))
    for r in range(2):
        for c_ in range(6):
            K.toggle(bd, -0.36 + c_ * 0.055, 0.035 - r * 0.075, c=0.003, up=random.random() < 0.6, s=1.15)
            K.lamp(bd, -0.36 + c_ * 0.055, 0.066 - r * 0.075, random.choice([AMBER, GREENL, ICE_]), r=0.0050, c=0.003, on=random.random() < 0.6)


header(1, h_star)
header(-1, h_port)
for i in (2, -2, 3, -3):
    def side(bd, w):
        for k in range(4):
            K.gauge(bd, -w * 0.33 + k * w * 0.22, 0, 0.048, tick=random.choice([ICE_, AMBER, '#e8eef2']), n=8, c=0.003)
            K.add('Glow', bd.bar('H', -w * 0.33 + k * w * 0.22, 0, 0.012, 0.036, 0.0034, 0.001, random.uniform(-110, 110), random.choice([AMBER, REDL, ICE_]), emit=1.0))
    header(i, side, h=0.17)

# ───────────── instrument boxes along the sill ─────────────
def sill_box(i, a, w, h, build, y=-0.95, back=0.10, tilt=-34, depth=0.16):
    bd0, L = bay_board(i, y, back=back)
    bd, _ = bay_board(i, y, back=back, tilt=tilt)
    bd.o = bd.o + bd.r * a
    K.add('Shell', bd.rect('SBox', 0, 0, w, h, -depth, 0.0, GREY, bevel=0.014))
    K.add('Metal', bd.rect('SFace', 0, 0, w - 0.03, h - 0.03, 0.0, 0.004, '#24292e', rad=0.02))
    K.screws(bd, [(sx * (w / 2 - 0.028), sy * (h / 2 - 0.028)) for sx in (-1, 1) for sy in (-1, 1)], c=0.004, r=0.0055)
    build(bd)


def twin(bd):
    for sg in (-1, 1):
        K.gauge(bd, sg * 0.090, 0.004, 0.066, tick=random.choice([ICE_, AMBER]), n=10, c=0.004, face='#101214')
        K.add('Glow', bd.bar('H', sg * 0.090, 0.004, 0.016, 0.050, 0.0042, 0.0012, random.uniform(-100, 100), AMBER, emit=1.0))


def keys(bd):
    for r in range(3):
        for c_ in range(7):
            on = random.random() < 0.5
            col = random.choice([AMBER, ICE_, GREENL, '#dfe7ec'])
            K.add('Glow' if on else 'Metal', bd.rect('Key', -0.120 + c_ * 0.040, 0.042 - r * 0.040, 0.030, 0.026, 0.004, 0.011, col if on else '#59626a', bevel=0.003, emit=0.75 if on else 0.0))


for s_ in (1, -1):
    sill_box(s_, 0.16 * s_, 0.40, 0.22, twin)
    sill_box(2 * s_, -0.28 * s_, 0.36, 0.20, keys)
    sill_box(2 * s_, 0.30 * s_, 0.40, 0.22, twin)
    sill_box(3 * s_, 0.30 * s_, 0.36, 0.20, keys)

# voice pipes: brass, flared, outboard of the helmsman and the gunnery officer
for sg, n_ in ((1, 3), (-1, 2)):
    for k in range(n_):
        # (the helmsman's pair stands farther out: from the captain's chair their bells sat on his cap like ears)
        x, z = sg * (1.36 + 0.125 * k), 1.90 - 0.055 * k
        if sg < 0:
            x = -1.80 - 0.125 * k
            z = math.sqrt(2.41 ** 2 - x * x)
        top = -0.62 - 0.06 * (k % 2)
        run = [V(x, FLOOR, z), V(x, top - 0.12, z), V(x - sg * 0.045, top + 0.02, z - 0.13)]
        K.add('Brass', pipe('Voice', run, 0.0175, BRASS, rad=0.16, segs=16, clips=0.36, clipcol='#8a6a32'))
        d = (run[-1] - run[-2]).normalized()
        q = run[-1]
        K.add('Brass', tube('Bell', [q - d * 0.004, q + d * 0.022, q + d * 0.040, q + d * 0.055, q + d * 0.066, q + d * 0.071], [0.0180, 0.0200, 0.0245, 0.0325, 0.0430, 0.0500], BRASS, segs=28, cap=False))
        K.add('Brass', tube('BellIn', [q + d * 0.071, q + d * 0.060, q + d * 0.044, q + d * 0.012], [0.0490, 0.0370, 0.0260, 0.0140], '#3a2b12', segs=28))

# ───────────── plotting table ─────────────
tb = Board(TABLE, (1, 0, 0), (0, 0, 1))                    # lies flat; its normal must point up
if tb.n.y < 0:
    tb.n = -tb.n
R_ = TABLE_R
K.add('Shell', tb.disc('TableRim', 0, 0, -0.10, [(R_ + 0.010, 0), (R_ + 0.052, 0.030), (R_ + 0.060, 0.075), (R_ + 0.052, 0.098), (R_ + 0.014, 0.106), (R_ + 0.004, 0.100), (R_ + 0.002, 0.094)], GREY3, segs=72, cap=False))
K.add('Metal', tb.disc('TableBed', 0, 0, -0.012, [(R_ + 0.003, 0), (R_ + 0.003, 0.002), (0, 0.002)], '#070b0f', segs=72))
K.add('Metal', tb.disc('TableUnder', 0, 0, -0.10, [(R_ + 0.010, 0), (0.17, -0.07), (0.12, -0.16), (0.12, FLOOR - TABLE[1] + 0.16), (0.22, FLOOR - TABLE[1] + 0.12), (0.25, FLOOR - TABLE[1] + 0.10)], '#30353a', segs=48, cap=False))
for rr in (0.25, 0.5, 0.75, 0.985):
    K.add('Glow', tb.disc('Ring', 0, 0, -0.0085, [(R_ * rr, 0), (R_ * rr, 0.0006), (R_ * rr - 0.0022, 0.0006), (R_ * rr - 0.0022, 0)], '#2aa6c4', segs=96, emit=0.75, cap=False))
for k in range(72):
    major = k % 6 == 0
    K.add('Glow', tb.bar('Tick', 0, 0, -0.0082, R_ * (0.055 if major else 0.028), 0.0030 if major else 0.0018, 0.0006, k * 5, '#6fdcf2', emit=0.9, r0=R_ * (0.925 if major else 0.952)))
for k in range(4):
    K.add('Glow', tb.bar('Cross', 0, 0, -0.0084, R_ * 0.90, 0.0014, 0.0005, k * 90, '#1f7f99', emit=0.7, r0=R_ * 0.03))
for k in range(12):
    t = math.radians(k * 30)
    K.add('Metal', tb.disc('RimBolt', math.sin(t) * (R_ + 0.034), math.cos(t) * (R_ + 0.034), 0.004, [(0.0065, 0), (0.0065, 0.003), (0, 0.004)], '#a4abb1', segs=10))
for k in range(24):
    t = math.radians(k * 15 + 7.5)
    if k % 3:
        K.lamp(tb, math.sin(t) * (R_ + 0.034), math.cos(t) * (R_ + 0.034), [ICE_, AMBER][k % 2], r=0.0040, c=0.004)

# ───────────── steering stand and wheel (port side of the captain) ─────────────
HX, HZ = -0.94, 1.06
hub = V(HX, FLOOR + 1.060, HZ + 0.485)
K.add('Shell', ub('Stand', (0.30, 0.86, 0.26), (HX, FLOOR + 0.43, hub.z + 0.215), GREY, bevel=0.022), ub('StandTop', (0.36, 0.10, 0.32), (HX, FLOOR + 0.90, hub.z + 0.225), GREY2, bevel=0.022))
K.add('Metal', tube('Shaft', [hub + V(0, 0, -0.02), hub + V(0, 0, 0.20)], 0.022, STEEL, segs=14))
sb = Board(V(HX, FLOOR + 1.06, hub.z + 0.17), (1, 0, 0), (0, 0.80, 0.60))
K.add('Shell', sb.rect('RepBox', 0, 0.055, 0.26, 0.17, -0.07, 0.0, GREY, bevel=0.014))
K.gauge(sb, 0, 0.055, 0.062, tick='#e8eef2', sweep_=360, n=12, title='転輪', c=0.0)
wb = Board(hub, (1, 0, 0), (0, 1, 0))
wh = [wb.disc('Hub', 0, 0, -0.012, [(0.050, 0), (0.050, 0.020), (0.034, 0.032), (0.018, 0.036), (0, 0.036)], BRASS, segs=24)]
rimpts = [wb.on(math.sin(t) * 0.250, math.cos(t) * 0.250, 0) for t in [2 * math.pi * k / 48 for k in range(49)]]
wh.append(tube('Rim', rimpts, 0.0150, '#5b3a22', segs=10, cap=False))
wh.append(tube('RimIn', [wb.on(math.sin(t) * 0.232, math.cos(t) * 0.232, 0) for t in [2 * math.pi * k / 48 for k in range(49)]], 0.0055, BRASS, segs=8, cap=False))
for k in range(8):
    t = 2 * math.pi * k / 8
    e = lambda r, c=0.0: wb.on(math.sin(t) * r, math.cos(t) * r, c)
    wh.append(tube('Spoke', [e(0.045), e(0.13), e(0.245)], [0.010, 0.0125, 0.0095], '#5b3a22', segs=10))
    wh.append(tube('Grip', [e(0.262), e(0.285), e(0.315), e(0.338)], [0.0085, 0.0135, 0.0125, 0.0085], '#5b3a22', segs=10))
WHEEL = join('Wheel', wh, pivot=B(hub), mat=DARK)

# engine telegraph beside the wheel
tx, tz = -0.52, 1.93
K.add('Brass', lathe('TelCol', [(0.115, 0), (0.115, 0.03), (0.060, 0.07), (0.046, 0.98), (0.062, 1.05), (0.062, 1.13)], segs=28, loc=B((tx, FLOOR, tz)), col=BRASS))
td = Board(V(tx, -0.715, tz), (0.966, 0, -0.259), (0, 1, 0.22))
K.add('Brass', td.disc('TelDrum', 0, 0, -0.055, [(0.128, 0), (0.135, 0.02), (0.135, 0.09), (0.128, 0.110), (0.110, 0.112)], BRASS, segs=44, cap=False))
K.add('Metal', td.disc('TelFace', 0, 0, 0.052, [(0.112, 0), (0.112, 0.002), (0, 0.002)], '#e9e2cf', segs=44))
for k, s in enumerate(('後進', '停止', '微速', '半速', '原速', '強速', '最大')):
    t = math.radians(-120 + 40 * k)
    K.add('Metal', text(td, s, math.sin(t) * 0.078, math.cos(t) * 0.078, 0.0545, 0.024, '#1a1a1a' if k != 1 else '#b0261a'))
    K.add('Metal', td.bar('Div', 0, 0, 0.0545, 0.040, 0.0014, 0.0006, -140 + 40 * k, '#1a1a1a', r0=0.068))
lv = [td.bar('TelArm', 0, 0, 0.068, 0.135, 0.016, 0.007, 0, BRASS), td.disc('TelBoss', 0, 0, 0.060, [(0.022, 0), (0.022, 0.012), (0.012, 0.018), (0, 0.018)], BRASS, segs=20),
      tube('TelGrip', [td.on(0, 0.132, 0.068), td.on(0, 0.165, 0.074), td.on(0, 0.192, 0.080)], [0.010, 0.0145, 0.011], '#3a2415', segs=12)]
TEL = join('Telegraph', lv, pivot=B(td.on(0, 0, 0.066)), mat=DARK)

# ───────────── binnacle (gyro repeater) to starboard ─────────────
bx, bz = 0.55, 1.90
BY = -0.735
K.add('Brass', lathe('BinCol', [(0.130, 0), (0.130, 0.035), (0.075, 0.08), (0.056, 0.80), (0.066, 0.92), (0.088, 1.02), (0.088, 1.10)], segs=40, loc=B((bx, FLOOR, bz)), col=BRASS))
bb = Board(V(bx, BY, bz), (1, 0, 0), (0, 0.42, 0.907))
if bb.n.y < 0:
    bb.n = -bb.n
K.add('Brass', bb.disc('BinBowl', 0, 0, 0.0, [(0.060, -0.150), (0.100, -0.110), (0.126, -0.055), (0.136, 0.0)], BRASS, segs=48, cap=False))
K.add('Brass', bb.disc('BinRim', 0, 0, 0.0, [(0.136, 0), (0.146, 0.010), (0.140, 0.026), (0.118, 0.026), (0.112, 0.012)], BRASS, segs=48, cap=False))
card = [bb.disc('Card', 0, 0, 0.004, [(0.111, 0), (0.111, 0.002), (0, 0.002)], '#f0ead8', segs=48)]
for k in range(36):
    card.append(bb.bar('CT', 0, 0, 0.0064, 0.016 if k % 3 == 0 else 0.008, 0.0022, 0.0004, k * 10, '#1a1a1a', r0=0.090))
for k, s in enumerate(('北', '東', '南', '西')):
    t = math.radians(k * 90)
    card += text(bb, s, math.sin(t) * 0.070, math.cos(t) * 0.070, 0.0064, 0.030, '#b0261a' if k == 0 else '#1a1a1a')
CARD = join('Card', card, pivot=B(bb.on(0, 0, 0.004)), mat=DARK)
for sg in (1, -1):
    K.add('Brass', tube('Sight', [bb.on(sg * 0.142, 0, 0.020), bb.on(sg * 0.142, 0, 0.080)], 0.0055, BRASS, segs=10))

# ───────────── fire-control desk (starboard, under the gunnery officer's hands) ─────────────
GX, GZ, GYAW = 1.04, 1.20, 24
t_ = math.radians(GYAW)
gf, gr = V(math.sin(t_), 0, math.cos(t_)), V(math.cos(t_), 0, -math.sin(t_))
dc = V(GX, 0, GZ) + gf * 0.52 - gr * 0.02
K.add('Shell', ub('Desk', (0.60, 0.86, 0.26), (dc.x, FLOOR + 0.43, dc.z), GREY, rot=(0, GYAW, 0), bevel=0.02))
fb = Board(V(dc.x, FLOOR + 0.925, dc.z) - gf * 0.02, gr, gf * 0.80 + V(0, 0.42, 0))
if fb.n.y < 0:
    fb.n = -fb.n
K.add('Shell', fb.rect('DeskTop', 0, 0, 0.62, 0.30, -0.09, 0.0, GREY2, bevel=0.014))
K.add('Metal', fb.rect('DeskFace', 0, 0, 0.58, 0.26, 0.0, 0.004, '#22272c', rad=0.02))
K.gauge(fb, -0.20, 0.02, 0.066, tick=AMBER, n=10, c=0.004)
K.add('Glow', fb.bar('H', -0.20, 0.02, 0.016, 0.050, 0.0042, 0.0012, 40, '#e8eef2', emit=1.0))
K.gauge(fb, 0.20, 0.02, 0.066, tick=ICE_, n=10, c=0.004)
K.add('Glow', fb.bar('H', 0.20, 0.02, 0.016, 0.050, 0.0042, 0.0012, -70, AMBER, emit=1.0))
for k in range(5):
    K.lamp(fb, -0.072 + k * 0.036, 0.070, [REDL, AMBER, GREENL, GREENL, ICE_][k], r=0.0070, c=0.004)
    K.toggle(fb, -0.072 + k * 0.036, 0.020, c=0.004, up=k % 2 == 0, s=1.2)
for k in range(2):                                           # firing grips
    K.add('Metal', fb.disc('GripBase', -0.05 + k * 0.10, -0.065, 0.004, [(0.026, 0), (0.026, 0.010), (0.014, 0.020)], '#3b4147', segs=20))
    K.add('Metal', tube('FGrip', [fb.on(-0.05 + k * 0.10, -0.065, 0.02), fb.on(-0.05 + k * 0.10, -0.068, 0.075), fb.on(-0.05 + k * 0.10, -0.060, 0.115)], [0.010, 0.0155, 0.0130], RUB, segs=14))

# ───────────── big glasses at the port window, pedestal chart lamp, stool ─────────────
LX, LZ, LYAW = -2.16, 0.42, -62
gd = V(math.sin(math.radians(LYAW)), 0.02, math.cos(math.radians(LYAW))).normalized()
gx, gz = LX + gd.x * 0.49, LZ + gd.z * 0.49
side_ = V(gd.z, 0, -gd.x)
K.add('Metal', lathe('GlCol', [(0.16, 0), (0.16, 0.03), (0.07, 0.07), (0.055, 1.02), (0.075, 1.08), (0.075, 1.14)], segs=24, loc=B((gx, FLOOR, gz)), col=GREY3))
gy = FLOOR + 1.30
for sg in (-1, 1):
    o = V(gx, gy, gz) + side_ * (0.074 * sg)
    K.add('Metal', tube('GlTube', [o - gd * 0.24, o - gd * 0.10, o + gd * 0.10, o + gd * 0.30, o + gd * 0.36], [0.030, 0.036, 0.046, 0.068, 0.070], '#3a4046', segs=20))
    K.add('Metal', tube('GlEye', [o - gd * 0.30, o - gd * 0.24], [0.024, 0.021], RUB, segs=16))
    K.add('Metal', tube('GlGrip', [o - gd * 0.05 + side_ * (0.05 * sg), o - gd * 0.05 + side_ * (0.12 * sg), o - gd * 0.10 + side_ * (0.135 * sg) + V(0, -0.09, 0)], 0.012, '#22262a', segs=8))
    K.add('Panes', tube('GlLens', [o + gd * 0.356, o + gd * 0.358], [0.066, 0.066], '#24506e', segs=20))
K.add('Metal', ub('GlYoke', (0.24, 0.06, 0.10), (gx, gy - 0.075, gz), GREY3, rot=(0, math.degrees(math.atan2(gd.x, gd.z)), 0), bevel=0.01))

# ───────────── deck, coaming, deckhead ─────────────
deck = [V(x, FLOOR, z) for x, z in WALL] + [V(SIDE, FLOOR, REAR), V(-SIDE, FLOOR, REAR)] + [V(-x, FLOOR, z) for x, z in reversed(WALL)]
K.add('Deck', slabq('Deck', deck, 0.05, LINO))


def half_w(z):
    """Half the width of the room at z."""
    if z >= WALL[0][1]:
        return WALL[0][0]
    for (x0, z0), (x1, z1) in zip(WALL[:-1], WALL[1:]):
        if z1 <= z <= z0:
            return x1 + (x0 - x1) * (z - z1) / (z0 - z1)
    return SIDE


for k in range(-3, 4):
    x = k * 0.90
    zf = next(z for z in [2.25 - 0.05 * j for j in range(80)] if half_w(z) > abs(x) + 0.02)
    K.add('Brass', ub('DeckStrip', (0.012, 0.004, zf - REAR), (x, FLOOR + 0.002, (zf + REAR) / 2), '#8a7238'))
for k in range(5):
    z = 1.75 - k * 1.0
    K.add('Brass', ub('DeckStrip', (2 * half_w(z), 0.004, 0.012), (0, FLOOR + 0.002, z), '#8a7238'))
# the captain's platform: chequered top, brass nosing, one step down on each side, a rail behind
PX, PZ0, PZ1 = 0.72, -0.95, 0.72
K.add('Shell', ub('Plat', (PX * 2, PLAT - FLOOR - 0.012, PZ1 - PZ0), (0, (PLAT + FLOOR) / 2 - 0.006, (PZ0 + PZ1) / 2), GREY2, bevel=0.010))
K.add('Deck', ub('PlatTop', (PX * 2 - 0.03, 0.014, PZ1 - PZ0 - 0.03), (0, PLAT - 0.006, (PZ0 + PZ1) / 2), '#20262a', bevel=0.003))
for (cx, cz, w, d_) in ((0, PZ1 - 0.012, PX * 2, 0.030), (0, PZ0 + 0.012, PX * 2, 0.030), (PX - 0.012, (PZ0 + PZ1) / 2, 0.030, PZ1 - PZ0), (-PX + 0.012, (PZ0 + PZ1) / 2, 0.030, PZ1 - PZ0)):
    K.add('Brass', ub('Nosing', (w, 0.022, d_), (cx, PLAT - 0.005, cz), '#a08040', bevel=0.006))
for k in range(30):
    K.add('Deck', ub('MatRib', (PX * 2 - 0.14, 0.006, 0.018), (0, PLAT + 0.003, PZ0 + 0.10 + k * 0.0508), '#2b3237'))
for sg in (-1, 1):
    K.add('Shell', ub('Step', (0.30, 0.17, 0.62), (sg * (PX + 0.15), FLOOR + 0.085, -0.15), GREY2, bevel=0.010))
    K.add('Deck', ub('StepTop', (0.27, 0.010, 0.58), (sg * (PX + 0.15), FLOOR + 0.172, -0.15), '#20262a'))
    K.add('Brass', ub('StepNose', (0.024, 0.018, 0.62), (sg * (PX + 0.292), FLOOR + 0.166, -0.15), '#a08040', bevel=0.005))
    K.add('Brass', pipe('PlatRail', [V(sg * (PX - 0.04), PLAT, PZ0 + 0.05), V(sg * (PX - 0.04), PLAT + 0.92, PZ0 + 0.05), V(sg * (PX - 0.04), PLAT + 0.92, -0.52), V(sg * (PX - 0.04), PLAT, -0.52)], 0.019, '#a08a5c', rad=0.10, segs=14))
    K.add('Brass', tube('PlatRail2', [V(sg * (PX - 0.04), PLAT + 0.46, PZ0 + 0.05), V(sg * (PX - 0.04), PLAT + 0.46, -0.52)], 0.013, '#a08a5c', segs=12))
    for z in (PZ0 + 0.05, -0.52):
        K.add('Brass', lathe('RailFoot', [(0.045, 0), (0.045, 0.010), (0.024, 0.020), (0.020, 0.030)], segs=20, loc=B((sg * (PX - 0.04), PLAT, z)), col='#a08a5c'))
# the captain's chair, bolted down behind him
cz_ = -0.62
K.add('Metal', lathe('ChairCol', [(0.17, 0), (0.17, 0.025), (0.060, 0.06), (0.050, 0.44), (0.12, 0.50)], segs=28, loc=B((0, PLAT, cz_)), col=GREY3))
K.add('Deck', pad('Seat', (0.52, 0.125, 0.50), (0, PLAT + 0.555, cz_), '#4b2a1d', r=0.050, puff=0.018),
      pad('Back', (0.50, 0.62, 0.105), (0, PLAT + 0.93, cz_ - 0.265), '#4b2a1d', rot=(-9, 0, 0), r=0.045, puff=0.016),
      pad('HeadRest', (0.31, 0.15, 0.095), (0, PLAT + 1.325, cz_ - 0.335), '#4b2a1d', rot=(-9, 0, 0), r=0.045, puff=0.010))
K.add('Metal', ub('BackShell', (0.46, 0.60, 0.030), (0, PLAT + 0.92, cz_ - 0.325), GREY3, rot=(-9, 0, 0), bevel=0.012))
for sg in (-1, 1):
    K.add('Metal', tube('HeadPost', [V(sg * 0.09, PLAT + 1.20, cz_ - 0.31), V(sg * 0.09, PLAT + 1.29, cz_ - 0.325)], 0.008, STEEL, segs=10))
for sg in (-1, 1):
    K.add('Deck', pad('Arm', (0.085, 0.060, 0.42), (sg * 0.300, PLAT + 0.77, cz_ + 0.02), '#4b2a1d', r=0.028, puff=0.004))
    K.add('Metal', tube('ArmPost', [V(sg * 0.30, PLAT + 0.52, cz_ - 0.10), V(sg * 0.30, PLAT + 0.75, cz_ - 0.10)], 0.016, STEEL, segs=10), tube('ArmPost', [V(sg * 0.30, PLAT + 0.52, cz_ + 0.12), V(sg * 0.30, PLAT + 0.75, cz_ + 0.12)], 0.016, STEEL, segs=10))
for k in range(-1, 2):
    for j in range(3):
        K.add('Deck', ico('Button', r=0.010, sub=2, squash=(1, 0.6, 1), loc=B((k * 0.14, PLAT + 0.78 + j * 0.16, cz_ - 0.265 + 0.063 - (j - 1) * 0.0252)), col='#2f1a12', jit=0))
K.add('Shell', slabq('Deckhead', [V(p.x, CEIL, p.z) for p in deck], -0.05, '#7d858a'))
for k in range(9):
    z = 2.02 - k * 0.56
    w = 2 * half_w(z) - 0.04
    K.add('Shell', ub('Beam', (w, 0.10, 0.018), (0, CEIL - 0.05, z), GREY2), ub('BeamFl', (w, 0.012, 0.075), (0, CEIL - 0.10, z), GREY2))
runs = [(-1.82, 0.020, GREY3), (-1.74, 0.012, '#7a4a34'), (-1.67, 0.016, GREY), (-0.62, 0.011, GREY3), (-0.56, 0.014, GREY), (0.52, 0.022, GREY2), (0.62, 0.011, '#7a4a34'), (1.56, 0.016, GREY3), (1.64, 0.011, GREY), (1.72, 0.020, '#8b2f22'), (2.40, 0.014, GREY)]
for (x, r, c_) in runs:
    zf = next(z for z in [1.98 - 0.05 * j for j in range(80)] if half_w(z) > abs(x) + 0.16)
    K.add('Metal', pipe('Overhead', [V(x, CEIL - 0.125, zf), V(x, CEIL - 0.125, REAR)], r, c_, clips=0.56, clipcol=GREY2, segs=10))
for k in range(26):                                        # sagging cable bundles between the beams
    x = -0.95 + 0.028 * (k % 13) + (1.55 if k > 12 else 0.0)
    pts_ = []
    for j in range(19):
        z = 1.62 - j * 0.24
        pts_.append(V(x + 0.012 * math.sin(j * 1.7 + k), CEIL - 0.072 - 0.020 * abs(math.sin(j * math.pi / 2.42 + k * 0.4)) - 0.006 * (k % 3), z))
    K.add('Metal', tube('Cable', pts_, 0.0065, random.choice(['#23272b', '#2b3035', '#3a2a24', '#343a40']), segs=5))
for (x, z, c_, e) in ((-1.05, 0.90, '#ff5a40', 0.9), (1.05, 0.90, '#ff5a40', 0.9), (0.0, -1.35, '#ffd9a0', 0.8), (-2.2, -2.0, '#ffd9a0', 0.8), (2.2, -2.0, '#ffd9a0', 0.8)):
    K.add('Metal', lathe('LampBase', [(0.075, 0), (0.075, -0.030), (0.060, -0.040)], segs=20, loc=B((x, CEIL - 0.10, z)), col=GREY, cap=False))
    K.add('Glow', ico('LampGlobe', r=0.052, sub=3, squash=(1, 1, 0.8), loc=B((x, CEIL - 0.150, z)), col=c_, emit=e, jit=0))
    for j in range(4):
        t = math.pi / 4 + j * math.pi / 2
        K.add('Metal', tube('Cage', [V(x + math.cos(t) * 0.064, CEIL - 0.135, z + math.sin(t) * 0.064), V(x + math.cos(t) * 0.056, CEIL - 0.195, z + math.sin(t) * 0.056), V(x, CEIL - 0.212, z)], 0.0035, GREY3, segs=5))
# loudspeaker over the centre bay
lb = Board(V(1.02, 0.955, 1.72), (0.93, 0, -0.36), (0.15, 0.90, 0.40))
K.add('Metal', lb.disc('Speaker', 0, 0, 0, [(0.085, -0.05), (0.095, 0), (0.090, 0.012), (0.075, 0.014)], GREY3, segs=28, cap=False))
for k in range(5):
    K.add('Metal', lb.disc('Grille', 0, 0, 0.006, [(0.072 - k * 0.014, 0), (0.072 - k * 0.014, 0.004), (0.066 - k * 0.014, 0.004), (0.066 - k * 0.014, 0)], '#2b3035', segs=28, cap=False))

# ───────────── the after part: bulkhead, door, chart table, wireless panel, plot board ─────────────
rb = Board(V(0, 0, REAR), (-1, 0, 0), (0, 1, 0))              # faces forward, toward the captain when he turns round
if rb.n.z < 0:
    rb.n = -rb.n
K.add('Shell', rb.rect('Bulkhead', 0, (FLOOR + CEIL) / 2, SIDE * 2 + 0.05, CEIL - FLOOR, -0.05, 0.0, GREY2))
for k in range(13):
    if k == 6:
        continue                                              # (the door stands there)
    K.add('Shell', rb.rect('BRib', -2.88 + k * 0.48, (FLOOR + CEIL) / 2, 0.024, CEIL - FLOOR, 0.0, 0.045, GREY2, bevel=0.004))
    for q in range(12):                                       # a row of rivets along each frame
        K.add('Metal', rb.disc('Rivet', -2.88 + k * 0.48 + 0.030, FLOOR + 0.16 + q * 0.255, 0.0, [(0.0075, 0), (0.0055, 0.004), (0, 0.0052)], GREY2, segs=7))
K.add('Shell', rb.rect('Stringer', 0, 0.50, SIDE * 2, 0.030, 0.0, 0.052, GREY2, bevel=0.005), rb.rect('Skirt', 0, FLOOR + 0.09, SIDE * 2, 0.18, 0.0, 0.016, '#3a4046', bevel=0.004))


def line(bd, x0, y0, x1, y1, c, w, col):
    """A drawn line on a sheet: a flat strip."""
    d = V(x1 - x0, y1 - y0, 0)
    n_ = V(-d.y, d.x, 0).normalized() * (w * 0.5)
    e_ = d.normalized() * (w * 0.3)
    return flat(bd, [(x0 - e_.x - n_.x, y0 - e_.y - n_.y), (x1 + e_.x - n_.x, y1 + e_.y - n_.y), (x1 + e_.x + n_.x, y1 + e_.y + n_.y), (x0 - e_.x + n_.x, y0 - e_.y + n_.y)], c, col)


def flat(bd, pts, c, col, emit=0.0):
    """A flat coloured patch on a board, facing the viewer whichever way round it is given."""
    o = poly('Flat', [bd.on(x, y, c) for x, y in pts], col, emit=emit)
    if Vector(B(bd.n)).dot(o.data.polygons[0].normal) < 0:
        o.data.flip_normals()
    return o


def frame(bd, x, y, w, h, c=0.047, sheet='#d9d2bd', wood='#4a3a2a'):
    """A picture frame with its sheet; returns the height the ink lies at."""
    t = 0.020
    for (dx, dy, ww, hh) in ((0, h / 2 - t / 2, w, t), (0, -h / 2 + t / 2, w, t), (w / 2 - t / 2, 0, t, h - 2 * t), (-w / 2 + t / 2, 0, t, h - 2 * t)):
        K.add('Metal', bd.rect('Frame', x + dx, y + dy, ww, hh, c - 0.012, c + 0.014, wood, bevel=0.004))
    K.add('Metal', bd.rect('Sheet', x, y, w - t, h - t, c - 0.004, c + 0.002, sheet))
    return c + 0.0028


# the door: a coaming welded to the bulkhead, a gasket, the leaf with pressed fields and a round pane, clips all round
K.add('Shell', rb.rect('Coaming', 0, -0.93, 1.00, 2.10, 0.0, 0.050, GREY3, rad=0.19, bevel=0.012), rb.rect('Lip', 0, -0.93, 0.90, 2.00, 0.050, 0.066, GREY2, rad=0.16, bevel=0.006))
K.add('Metal', rb.rect('Gasket', 0, -0.93, 0.82, 1.92, 0.066, 0.074, '#15171a', rad=0.135))
K.add('Shell', rb.rect('Door', 0, -0.93, 0.79, 1.89, 0.074, 0.108, GREY, rad=0.12, bevel=0.012))
for (by, bh) in ((-1.52, 0.50), (-0.86, 0.36)):
    K.add('Shell', rb.rect('Field', 0, by, 0.58, bh, 0.108, 0.116, GREY, rad=0.05, bevel=0.007))
K.add('Metal', rb.disc('Port', 0, -0.36, 0.108, [(0.178, 0), (0.178, 0.022), (0.168, 0.032), (0.132, 0.034), (0.118, 0.026), (0.112, 0.004)], BRASS, segs=44, cap=False))
for k in range(8):
    t = math.radians(22.5 + k * 45)
    K.add('Metal', rb.disc('PBolt', math.sin(t) * 0.152, -0.36 + math.cos(t) * 0.152, 0.141, [(0.0125, 0), (0.0125, 0.007), (0.009, 0.010), (0, 0.010)], '#8a6a34', segs=6))
# through the pane: the passage behind, a lamp under its deckhead, pipes along the wall, the dark of the ladder
pc = 0.110
K.add('Glow', rb.disc('PaneBack', 0, -0.36, pc, [(0.114, 0), (0, 0.0002)], '#a9793f', segs=40, emit=0.42))
K.add('Glow', flat(rb, [(math.sin(t) * 0.112, -0.36 + math.cos(t) * 0.112) for t in [math.radians(118 + k * 124 / 14) for k in range(15)]], pc + 0.0006, '#3b2613', emit=0.30))
K.add('Glow', flat(rb, [(math.cos(t) * 0.030 - 0.018, -0.292 + math.sin(t) * 0.013) for t in [2 * math.pi * k / 16 for k in range(16)]], pc + 0.0009, '#fff0cf', emit=1.0))
K.add('Glow', flat(rb, [(math.cos(t) * 0.060 - 0.018, -0.300 + math.sin(t) * 0.032) for t in [2 * math.pi * k / 18 for k in range(18)]], pc + 0.0007, '#e2ac62', emit=0.6))
for (x_, w_) in ((0.052, 0.010), (0.068, 0.006), (-0.074, 0.012)):
    r_ = math.sqrt(0.110 ** 2 - x_ ** 2)
    K.add('Glow', flat(rb, [(x_ - w_ / 2, -0.36 - r_ * 0.98), (x_ + w_ / 2, -0.36 - r_ * 0.98), (x_ + w_ / 2, -0.36 + r_ * 0.94), (x_ - w_ / 2, -0.36 + r_ * 0.94)], pc + 0.0011, '#4a2f17', emit=0.28))
K.add('Glow', flat(rb, [(math.sin(t) * r_, -0.36 + math.cos(t) * r_) for r_, ts in ((0.102, range(0, 9)), (0.094, range(8, -1, -1))) for t in [math.radians(-68 + k * 7) for k in ts]], pc + 0.0016, '#cfe0ea', emit=0.34))
K.add('Brass', rb.disc('DoorWheel', 0.0, -1.02, 0.14, [(0.120, 0), (0.128, 0.010), (0.120, 0.020), (0.108, 0.010)], BRASS, segs=36, cap=False))
for k in range(4):
    K.add('Brass', rb.bar('DWS', 0, -1.02, 0.150, 0.115, 0.014, 0.012, 45 + k * 90, BRASS))
for sx in (-1, 1):
    for q, by in enumerate((-1.62, -0.98, -0.30)):
        K.add('Metal', rb.disc('DogBoss', sx * 0.447, by, 0.050, [(0.030, 0), (0.030, 0.040), (0.022, 0.052), (0, 0.052)], STEEL, segs=16))
        K.add('Metal', rb.bar('Dog', sx * 0.447, by, 0.108, 0.150, 0.026, 0.016, -90 * sx - sx * (14 - 9 * q), STEEL, r0=-0.026), rb.disc('DogEnd', sx * (0.447 - 0.146), by + (0.030 - 0.020 * q) * 0.9, 0.100, [(0.017, 0), (0.017, 0.024), (0, 0.026)], RUB, segs=12))
for by in (-1.50, -0.42):
    K.add('Metal', tube('Hinge', [rb.on(0.424, by - 0.055, 0.098), rb.on(0.424, by + 0.055, 0.098)], 0.0165, GREY3, segs=12))
K.add('Metal', rb.rect('DPlate', 0, 0.225, 0.46, 0.098, 0.0, 0.010, '#e3e2d6', rad=0.010, bevel=0.002), text(rb, '第一艦橋', 0, 0.225, 0.0103, 0.060, '#1c2f4c', spacing=1.0))
K.add('Metal', rb.rect('DWarn', 0, 0.150, 0.46, 0.044, 0.0, 0.008, '#8e2219', rad=0.006), text(rb, '戦闘中ハ閉鎖ノコト', 0, 0.150, 0.0083, 0.028, '#efe9dc'))
K.screws(rb, [(sx * 0.215, 0.225 + sy * 0.034) for sx in (-1, 1) for sy in (-1, 1)], c=0.010, r=0.0050)
# the lamp over the door, in its cage
K.add('Metal', rb.disc('LampBase', 0, 0.385, 0.0, [(0.082, 0), (0.082, 0.022), (0.066, 0.034), (0, 0.034)], GREY3, segs=28))
K.add('Glow', rb.disc('LampGlass', 0, 0.385, 0.032, [(0.052, 0), (0.054, 0.018), (0.044, 0.044), (0.024, 0.058), (0, 0.062)], '#ffd9a4', segs=24, emit=0.95))
for k in range(4):
    t = math.radians(45 * k)
    q_ = [(-0.070, 0.034), (-0.064, 0.070), (-0.034, 0.100), (0, 0.106), (0.034, 0.100), (0.064, 0.070), (0.070, 0.034)]
    K.add('Metal', tube('Cage', [rb.on(math.sin(t) * r_, 0.385 + math.cos(t) * r_, c_) for r_, c_ in q_], 0.0034, STEEL, segs=6))
K.add('Metal', tube('CageRing', [rb.on(math.sin(t) * 0.052, 0.385 + math.cos(t) * 0.052, 0.086) for t in [2 * math.pi * k / 24 for k in range(25)]], 0.0034, STEEL, segs=6, cap=False))

# cables along the top of the wall, in a tray; drops to the lamp, to the junction boxes and to the rack
K.add('Shell', rb.rect('Tray', 0, 0.80, SIDE * 2 - 0.06, 0.235, 0.050, 0.060, GREY3, bevel=0.003), rb.rect('TrayL', 0, 0.690, SIDE * 2 - 0.06, 0.012, 0.050, 0.100, GREY3, bevel=0.003), rb.rect('TrayU', 0, 0.912, SIDE * 2 - 0.06, 0.012, 0.050, 0.100, GREY3, bevel=0.003))
for k, (r_, c_) in enumerate(((0.017, '#2b3035'), (0.012, '#3a3f45'), (0.015, '#1f2327'), (0.010, '#6e3a2a'), (0.014, '#2b3035'), (0.009, '#4c5a4a'), (0.012, '#24282c'))):
    K.add('Metal', pipe('Run', [rb.on(-SIDE + 0.04, 0.712 + k * 0.031, 0.062 + r_), rb.on(SIDE - 0.04, 0.712 + k * 0.031, 0.062 + r_)], r_, c_, segs=8))
for k in range(9):
    K.add('Metal', rb.rect('Strap', -2.70 + k * 0.675, 0.80, 0.030, 0.226, 0.060, 0.101, '#5f666c', bevel=0.003))
for (x_, y_) in ((0.62, -0.10), (-0.62, 0.30)):
    K.add('Metal', pipe('Drop', [rb.on(x_, 0.70, 0.074), rb.on(x_, y_ + 0.06, 0.030)], 0.011, '#2b3035', segs=8), rb.rect('JBox', x_, y_, 0.110, 0.140, 0.0, 0.052, GREY3, bevel=0.010, rad=0.012), rb.rect('JLid', x_, y_, 0.088, 0.118, 0.052, 0.058, GREY2, rad=0.010))
    K.screws(rb, [(x_ + sx * 0.036, y_ + sy * 0.050) for sx in (-1, 1) for sy in (-1, 1)], c=0.058, r=0.0050)
K.add('Metal', pipe('LampDrop', [rb.on(0, 0.70, 0.074), rb.on(0, 0.46, 0.022)], 0.010, '#2b3035', segs=8))
# a fire main with its valve, port side of the door
for (x_, r_, c_) in ((0.640, 0.028, '#8e2219'),):
    K.add('Metal', pipe('Main', [rb.on(x_, FLOOR, 0.082), rb.on(x_, -0.560, 0.082), rb.on(x_, -0.560, 0.0)], r_, c_, rad=0.075, segs=14, clips=0.0))
    K.add('Metal', rb.disc('Flange', x_, -0.560, 0.0, [(0.060, 0), (0.060, 0.013), (0.034, 0.018)], '#74201a', segs=22, cap=False), tube('Collar', [rb.on(x_, -1.02, 0.082), rb.on(x_, -0.995, 0.082)], 0.044, '#74201a', segs=18), tube('Collar', [rb.on(x_, -1.62, 0.082), rb.on(x_, -1.595, 0.082)], 0.044, '#74201a', segs=18))
    for k in range(6):
        K.add('Metal', rb.disc('FBolt', x_ + math.sin(k * math.pi / 3) * 0.047, -0.560 + math.cos(k * math.pi / 3) * 0.047, 0.013, [(0.0075, 0), (0.0075, 0.007), (0, 0.007)], STEEL, segs=6))
    K.add('Metal', rb.rect('VTag', x_, -0.725, 0.110, 0.036, 0.110, 0.113, '#e3e2d6'), text(rb, '消火主管', x_, -0.725, 0.1133, 0.0230, '#8a2a20'))
    K.add('Metal', rb.disc('VBody', x_, -0.86, 0.082, [(0.046, -0.02), (0.046, 0.034), (0.026, 0.046), (0.016, 0.080), (0, 0.080)], c_, segs=20))
    K.add('Metal', tube('VWheel', [rb.on(x_ + math.sin(t) * 0.072, -0.86 + math.cos(t) * 0.072, 0.162) for t in [2 * math.pi * k / 28 for k in range(29)]], 0.0085, '#a3281c', segs=8, cap=False))
    for k in range(5):
        K.add('Metal', rb.bar('VSp', x_, -0.86, 0.162, 0.072, 0.011, 0.008, k * 72, '#a3281c'))

# ── international signal flags, A to Z ──
FW, FB, FR, FY, FK = '#e9e6dc', '#20508f', '#b3271d', '#d9ab22', '#1b1d20'
_tri = lambda *q: ('p', list(q))
_x = lambda col: [('p', [(0, 0), (0.16, 0), (1, 0.78), (1, 1), (0.84, 1), (0, 0.22)], col), ('p', [(1, 0), (0.84, 0), (0, 0.78), (0, 1), (0.16, 1), (1, 0.22)], col)]
_v = lambda *cs: [('r', k / len(cs), 0, (k + 1) / len(cs), 1, c) for k, c in enumerate(cs)]                      # hoist to fly
_h = lambda *cs: [('r', 0, 1 - (k + 1) / len(cs), 1, 1 - k / len(cs), c) for k, c in enumerate(cs)]               # top to bottom
_c = lambda col, r=0.30: [('p', [(0.5 + r * 0.76 * math.cos(2 * math.pi * k / 20), 0.5 + r * math.sin(2 * math.pi * k / 20)) for k in range(20)], col)]
_cr = lambda col: [('r', 0.38, 0, 0.62, 1, col), ('r', 0, 0.34, 1, 0.66, col)]
SW = [(0, 0), (1, 0), (0.76, 0.5), (1, 1), (0, 1)]
FLAGS = {
    'A': [('r', 0, 0, 0.45, 1, FW), ('p', [(0.45, 0), (1, 0), (0.76, 0.5), (1, 1), (0.45, 1)], FB)], 'B': [('p', SW, FR)], 'C': _h(FB, FW, FR, FW, FB), 'D': [('r', 0, 0, 1, 1, FY), ('r', 0, 0.26, 1, 0.74, FB)], 'E': _h(FB, FR),
    'F': [('r', 0, 0, 1, 1, FW), ('p', [(0.5, 0.03), (0.97, 0.5), (0.5, 0.97), (0.03, 0.5)], FR)], 'G': _v(FY, FB, FY, FB, FY, FB), 'H': _v(FW, FR), 'I': [('r', 0, 0, 1, 1, FY)] + _c(FK), 'J': _h(FB, FW, FB), 'K': _v(FY, FB),
    'L': [('r', 0, 0.5, 0.5, 1, FY), ('r', 0.5, 0.5, 1, 1, FK), ('r', 0, 0, 0.5, 0.5, FK), ('r', 0.5, 0, 1, 0.5, FY)], 'M': [('r', 0, 0, 1, 1, FB)] + _x(FW),
    'N': [('r', i_ / 4, j_ / 4, (i_ + 1) / 4, (j_ + 1) / 4, FB if (i_ + j_) % 2 else FW) for i_ in range(4) for j_ in range(4)], 'O': [('p', [(0, 0), (1, 0), (0, 1)], FY), ('p', [(1, 0), (1, 1), (0, 1)], FR)],
    'P': [('r', 0, 0, 1, 1, FB), ('r', 0.30, 0.30, 0.70, 0.70, FW)], 'Q': [('r', 0, 0, 1, 1, FY)], 'R': [('r', 0, 0, 1, 1, FR)] + _cr(FY), 'S': [('r', 0, 0, 1, 1, FW), ('r', 0.30, 0.30, 0.70, 0.70, FB)], 'T': _v(FR, FW, FB),
    'U': [('r', 0, 0.5, 0.5, 1, FR), ('r', 0.5, 0.5, 1, 1, FW), ('r', 0, 0, 0.5, 0.5, FW), ('r', 0.5, 0, 1, 0.5, FR)], 'V': [('r', 0, 0, 1, 1, FW)] + _x(FR), 'W': [('r', 0, 0, 1, 1, FB), ('r', 0.18, 0.20, 0.82, 0.80, FW), ('r', 0.36, 0.38, 0.64, 0.62, FR)],
    'X': [('r', 0, 0, 1, 1, FW)] + _cr(FB), 'Y': [('r', 0, 0, 1, 1, FY)] + [('p', q, FR) for q in ([(0, 0.60), (0, 0.80), (0.20, 1), (0.40, 1)], [(0, 0.20), (0, 0.40), (0.60, 1), (0.80, 1)], [(0.20, 0), (0, 0), (1, 1), (1, 0.80)], [(0.60, 0), (0.40, 0), (1, 0.60), (1, 0.40)], [(1, 0), (0.80, 0), (1, 0.20)])],
    'Z': [('p', [(0, 1), (1, 1), (0.5, 0.5)], FY), ('p', [(0, 0), (0, 1), (0.5, 0.5)], FK), ('p', [(1, 0), (1, 1), (0.5, 0.5)], FB), ('p', [(0, 0), (1, 0), (0.5, 0.5)], FR)],
}


def flag(bd, key, x, y, w, h, c):
    """x, y: middle of the flag."""
    for n_, q in enumerate(FLAGS[key]):
        pts = [(q[1], q[2]), (q[3], q[2]), (q[3], q[4]), (q[1], q[4])] if q[0] == 'r' else q[1]
        K.add('Metal', flat(bd, [(x + (u - 0.5) * w, y + (v - 0.5) * h) for u, v in pts], c + n_ * 0.0005, q[5] if q[0] == 'r' else q[2]))


SX, SY, SWD, SHT = -1.20, -0.155, 0.80, 0.70
ink = frame(rb, SX, SY, SWD, SHT, sheet='#cfc8b2')
K.add('Metal', text(rb, '国際信号旗', SX, SY + SHT / 2 - 0.062, ink, 0.052, '#23282c', spacing=1.0), line(rb, SX - 0.35, SY + SHT / 2 - 0.100, SX + 0.35, SY + SHT / 2 - 0.100, ink, 0.003, '#8a2a20'))
for k, key in enumerate(sorted(FLAGS)):
    r_, c_ = (k // 7, k % 7)
    x_, y_ = SX - 0.318 + c_ * 0.106 + (0.106 if r_ == 3 else 0), SY + 0.172 - r_ * 0.140
    K.add('Metal', rb.rect('FlagEdge', x_, y_, 0.081, 0.065, ink - 0.0006, ink, '#55534b'))
    flag(rb, key, x_, y_, 0.077, 0.061, ink + 0.0004)
    K.add('Metal', text(rb, key, x_, y_ - 0.052, ink, 0.030, '#23282c'))
# under it the flag locker: pigeonholes with the bunting rolled up in them
LX, LY, LW, LH = SX, -1.44, 0.84, 0.80
K.add('Shell', rb.rect('LBack', LX, LY, LW, LH, 0.0, 0.020, GREY3), rb.rect('LTop', LX, LY + LH / 2 - 0.010, LW + 0.03, 0.022, 0.0, 0.265, '#5d4029', bevel=0.004), rb.rect('LFoot', LX, LY - LH / 2 + 0.03, LW, 0.06, 0.0, 0.245, GREY3, bevel=0.004))
for k in range(8):
    K.add('Shell', rb.rect('LUp', LX - LW / 2 + 0.010 + k * (LW - 0.02) / 7, LY, 0.012, LH, 0.0, 0.250, GREY, bevel=0.002))
for k in range(1, 5):
    K.add('Shell', rb.rect('LSh', LX, LY - LH / 2 + 0.06 + k * (LH - 0.08) / 5, LW, 0.010, 0.0, 0.248, GREY, bevel=0.002))
for r_ in range(5):
    for c_ in range(7):
        x_, y_ = LX - LW / 2 + 0.010 + (c_ + 0.5) * (LW - 0.02) / 7, LY - LH / 2 + 0.06 + (r_ + 0.5) * (LH - 0.08) / 5
        if random.random() < 0.10:
            continue
        cs = random.choice(((FY, FB), (FR, FW), (FB, FW), (FW, FR), (FY, FK), (FR, FY), (FB, FR)))
        z_ = random.uniform(0.195, 0.232)
        y_ -= 0.018
        K.add('Metal', rb.disc('Roll', x_, y_, 0.03, [(0.046, 0), (0.046, z_ - 0.040), (0.040, z_ - 0.030)], cs[0], segs=14, cap=False), rb.disc('RollEnd', x_, y_, 0.03, [(0.040, z_ - 0.030), (0.028, z_ - 0.028), (0.026, z_ - 0.030)], cs[1], segs=14, cap=False), rb.disc('RollIn', x_, y_, 0.03, [(0.026, z_ - 0.030), (0.012, z_ - 0.028), (0, z_ - 0.029)], cs[0], segs=14))

# ── general arrangement of the ship, a blueprint: her side and her deck ──
PX, PY, PW, PH = 1.170, -0.110, 0.94, 0.60
ink = frame(rb, PX, PY, PW, PH, sheet='#1d3c60')
WH = '#c9dcec'
SIDEV = [
    [(-0.500, 0.012), (-0.492, -0.018), (-0.440, -0.036), (0.440, -0.038), (0.474, -0.030), (0.470, -0.014), (0.500, 0.040), (0.360, 0.024), (0.200, 0.010), (0.000, 0.014), (-0.320, 0.014)],
    [(0.238, 0.012), (0.238, 0.034), (0.284, 0.034), (0.292, 0.012)], [(0.292, 0.026), (0.352, 0.033)], [(0.168, 0.012), (0.168, 0.054), (0.214, 0.054), (0.222, 0.030), (0.222, 0.012)], [(0.222, 0.044), (0.284, 0.052)], [(0.128, 0.040), (0.128, 0.064), (0.154, 0.064), (0.158, 0.040)],
    [(0.052, 0.014), (0.052, 0.062), (0.126, 0.062), (0.126, 0.014)], [(0.068, 0.062), (0.074, 0.122), (0.104, 0.122), (0.110, 0.062)], [(0.058, 0.124), (0.058, 0.132), (0.122, 0.132), (0.122, 0.124)], [(0.088, 0.132), (0.084, 0.178)],
    [(-0.026, 0.040), (-0.040, 0.100), (0.004, 0.100), (0.026, 0.040)], [(-0.160, 0.014), (-0.160, 0.040), (0.052, 0.040)], [(-0.090, 0.040), (-0.100, 0.150)], [(-0.070, 0.040), (-0.098, 0.120)],
    [(-0.248, 0.014), (-0.248, 0.040), (-0.202, 0.046), (-0.196, 0.014)], [(-0.248, 0.030), (-0.312, 0.036)], [(-0.196, 0.040), (-0.196, 0.058), (-0.168, 0.058), (-0.168, 0.040)], [(-0.470, 0.012), (-0.466, 0.060), (-0.430, 0.072)],
]
L_, bx_, by_ = 0.80, PX, PY + 0.050
for n_, q in enumerate(SIDEV):
    closed = len(q) > 3
    for i_ in range(len(q) if closed else len(q) - 1):
        a_, b_ = q[i_], q[(i_ + 1) % len(q)]
        K.add('Metal', line(rb, bx_ + a_[0] * L_, by_ + a_[1] * L_, bx_ + b_[0] * L_, by_ + b_[1] * L_, ink, 0.0030 if n_ == 0 else 0.0022, WH))
half_ = [(-0.500, 0.010), (-0.470, 0.030), (-0.400, 0.050), (-0.250, 0.066), (-0.050, 0.072), (0.120, 0.070), (0.260, 0.054), (0.370, 0.030), (0.450, 0.011), (0.500, 0.0)]
dy_ = PY - 0.120
for sg in (1, -1):
    for a_, b_ in zip(half_[:-1], half_[1:]):
        K.add('Metal', line(rb, bx_ + a_[0] * L_, dy_ + sg * a_[1] * L_, bx_ + b_[0] * L_, dy_ + sg * b_[1] * L_, ink, 0.0030, WH))
ring_ = lambda x, r: [(bx_ + x * L_ + r * L_ * math.cos(2 * math.pi * k / 18), dy_ + r * L_ * math.sin(2 * math.pi * k / 18)) for k in range(19)]
for (x_, r_) in ((0.262, 0.026), (0.192, 0.026), (0.142, 0.015), (0.088, 0.024), (-0.182, 0.015), (-0.222, 0.026)):
    q = ring_(x_, r_)
    for a_, b_ in zip(q[:-1], q[1:]):
        K.add('Metal', line(rb, a_[0], a_[1], b_[0], b_[1], ink, 0.0020, WH))
for (x_, d_) in ((0.262, 1), (0.192, 1), (-0.222, -1)):
    for o_ in (-0.009, 0, 0.009):
        K.add('Metal', line(rb, bx_ + (x_ + d_ * 0.026) * L_, dy_ + o_ * L_, bx_ + (x_ + d_ * 0.082) * L_, dy_ + o_ * L_, ink, 0.0018, WH))
K.add('Metal', line(rb, bx_ - 0.45 * PW, dy_, bx_ + 0.45 * PW, dy_, ink - 0.0004, 0.0010, '#7f9dba'))
for (x_, s_) in ((0.262, '一番主砲'), (0.180, '二番'), (0.088, '艦橋'), (-0.015, '煙突'), (-0.222, '三番主砲'), (-0.385, '発進口')):
    K.add('Metal', line(rb, bx_ + x_ * L_, dy_ - 0.078 * L_, bx_ + x_ * L_, dy_ - 0.098 * L_, ink, 0.0014, '#7f9dba'), text(rb, s_, bx_ + x_ * L_, dy_ - 0.122 * L_, ink, 0.0205, WH))
K.add('Metal', text(rb, '軍艦 大和　一般艤装図', PX - 0.40, PY + PH / 2 - 0.058, ink, 0.036, WH, align='LEFT'), line(rb, PX - 0.42, PY - PH / 2 + 0.052, PX + 0.42, PY - PH / 2 + 0.052, ink, 0.0014, WH), text(rb, '縮尺 二百分ノ一', PX + 0.41, PY - PH / 2 + 0.032, ink, 0.0205, WH, align='RIGHT'), text(rb, '蒼星艦隊 艦政部', PX - 0.41, PY - PH / 2 + 0.032, ink, 0.0205, WH, align='LEFT'))
for k in range(5):
    x_ = PX + 0.10 + k * 0.05
    K.add('Metal', rb.rect('Scale', x_, PY - PH / 2 + 0.032, 0.048, 0.008, ink - 0.0004, ink, WH if k % 2 else '#5b7896'))
# lockers under it, numbered
for k in range(3):
    x_ = PX - 0.250 + k * 0.300
    K.add('Shell', rb.rect('Locker', x_, -1.44, 0.292, 0.86, 0.0, 0.230, GREY3, bevel=0.010), rb.rect('LDoor', x_, -1.44, 0.262, 0.80, 0.230, 0.242, GREY2, rad=0.018, bevel=0.005))
    for q in range(4):
        K.add('Metal', rb.rect('Louvre', x_, -1.150 - q * 0.026, 0.150, 0.010, 0.242, 0.250, '#2b3035', bevel=0.002))
    K.add('Metal', rb.rect('LPull', x_ + 0.095, -1.46, 0.018, 0.085, 0.242, 0.262, STEEL, bevel=0.005), rb.rect('LTag', x_, -1.310, 0.120, 0.044, 0.242, 0.2445, '#e3e2d6'), text(rb, ('防毒面', '救命胴衣', '応急具')[k], x_, -1.310, 0.2448, 0.0265, '#23282c'))
    K.screws(rb, [(x_ + sx * 0.112, -1.44 + sy * 0.375) for sx in (-1, 1) for sy in (-1, 1)], c=0.242, r=0.0050)

# ── the watch bill, starboard side by the chart table ──
WX, WY = -1.920, -0.235
ink = frame(rb, WX, WY, 0.40, 0.54, sheet='#d6cfb9')
K.add('Metal', text(rb, '当直割', WX, WY + 0.212, ink, 0.044, '#23282c'), line(rb, WX - 0.165, WY + 0.178, WX + 0.165, WY + 0.178, ink, 0.0026, '#8a2a20'))
for k, (h_, n_) in enumerate((('〇〇 — 〇四', '第一分隊'), ('〇四 — 〇八', '第二分隊'), ('〇八 — 十二', '第三分隊'), ('十二 — 十六', '第一分隊'), ('十六 — 二十', '第二分隊'), ('二十 — 二四', '第三分隊'))):
    y_ = WY + 0.142 - k * 0.050
    K.add('Metal', text(rb, h_, WX - 0.162, y_, ink, 0.0275, '#23282c', align='LEFT'), text(rb, n_, WX + 0.162, y_, ink, 0.0275, '#23282c', align='RIGHT'), line(rb, WX - 0.165, y_ - 0.025, WX + 0.165, y_ - 0.025, ink - 0.0003, 0.0012, '#9a937e'))
K.add('Metal', text(rb, '見張ハ厳ニスベシ', WX, WY - 0.190, ink, 0.030, '#8a2a20'), rb.rect('Pin', WX - 0.160, WY + 0.240, 0.010, 0.010, ink, ink + 0.004, BRASS))
# wireless / telephone panel, port side aft
for q, (o_, r_, w) in enumerate(((V(-SIDE + 0.06, -0.72, -2.06), (0, 0, 1), 0.86), (V(-2.10, -0.72, REAR + 0.05), (1, 0, 0), 0.86))):
    pb = Board(o_, r_, (0, 1, 0))
    if pb.n.dot(V(1, 0, 1)) < 0:
        pb.n = -pb.n
    K.add('Shell', pb.rect('Rack', 0, 0, w, 1.30, 0.0, 0.20, GREY3, bevel=0.012))
    for r in range(4):
        b = 0.46 - r * 0.30
        K.add('Metal', pb.rect('Unit', 0, b, w - 0.06, 0.27, 0.20, 0.212, '#262b30', rad=0.012))
        K.screws(pb, [(sx * (w / 2 - 0.05), b + sy * 0.11) for sx in (-1, 1) for sy in (-1, 1)], c=0.212, r=0.0055)
        kind = (r + q) % 4
        if kind == 0:
            for sx in (-0.24, 0.0, 0.24):
                K.gauge(pb, sx, b + 0.01, 0.075, tick=random.choice([AMBER, ICE_]), n=8, sweep_=140, c=0.212)
                K.add('Glow', pb.bar('H', sx, b + 0.01, 0.225, 0.056, 0.004, 0.001, random.uniform(-60, 60), '#e8eef2', emit=1.0))
        elif kind == 1:
            for rr in range(4):
                for cc in range(16):
                    K.lamp(pb, -0.33 + cc * 0.044, b + 0.080 - rr * 0.052, random.choice([AMBER, GREENL, ICE_, REDL]), r=0.0065, c=0.212, on=random.random() < 0.4)
        elif kind == 2:
            for cc in range(6):
                K.add('Metal', pb.disc('Knob', -0.30 + cc * 0.12, b + 0.03, 0.212, [(0.030, 0), (0.030, 0.010), (0.022, 0.014), (0.022, 0.032), (0, 0.034)], '#3b4147', segs=20))
                K.add('Glow', pb.bar('KM', -0.30 + cc * 0.12, b + 0.03, 0.247, 0.020, 0.003, 0.001, random.uniform(-130, 130), '#e8eef2', emit=0.9))
                K.toggle(pb, -0.30 + cc * 0.12, b - 0.07, c=0.212, up=random.random() < 0.5, s=1.3)
        else:
            K.add('Metal', pb.rect('Screen', 0.12, b, 0.42, 0.20, 0.212, 0.218, '#06140f', rad=0.02))
            for ln in range(6):
                K.add('Glow', pb.rect('Line', 0.12 - 0.02 * (ln % 3), b + 0.075 - ln * 0.030, 0.30 - 0.05 * (ln * 7 % 4), 0.0055, 0.218, 0.2186, '#5fe0a0', emit=0.7))
            for cc in range(3):
                K.toggle(pb, -0.32 + cc * 0.07, b, c=0.212, s=1.4)
# chart table and lamp, starboard side aft
CTX, CTZ = SIDE - 0.50, -2.06
K.add('Shell', ub('ChartTop', (0.86, 0.045, 1.20), (CTX, FLOOR + 0.98, CTZ), '#6b4a30', bevel=0.010), ub('ChartBody', (0.80, 0.90, 1.12), (CTX + 0.02, FLOOR + 0.48, CTZ), GREY, bevel=0.014))
for r in range(5):
    K.add('Shell', ub('Drawer', (0.012, 0.13, 1.02), (CTX - 0.387, FLOOR + 0.17 + r * 0.155, CTZ), GREY2, bevel=0.005))
    for sz in (-0.3, 0.3):
        K.add('Brass', ub('Pull', (0.020, 0.014, 0.11), (CTX - 0.400, FLOOR + 0.17 + r * 0.155, CTZ + sz), BRASS, bevel=0.005))
K.add('Metal', ub('Chart', (0.66, 0.003, 0.92), (CTX - 0.02, FLOOR + 1.004, CTZ), '#d9d2bd', rot=(0, 4, 0)))
for k in range(7):
    K.add('Metal', ub('ChartLine', (0.60, 0.0008, 0.0025), (CTX - 0.02, FLOOR + 1.0062, CTZ - 0.34 + k * 0.112), '#7d8f96', rot=(0, 4, 0)), ub('ChartLine', (0.0025, 0.0008, 0.84), (CTX - 0.28 + k * 0.088, FLOOR + 1.0062, CTZ), '#7d8f96', rot=(0, 4, 0)))
for (x0_, z0_, x1_, z1_) in ((2.05, -2.15, 2.22, -1.90), (2.22, -1.90, 2.44, -1.72), (2.44, -1.72, 2.40, -1.50)):
    K.add('Metal', tube('Course', [V(x0_ + CTX - 2.28, FLOOR + 1.0072, z0_ + CTZ + 1.86), V(x1_ + CTX - 2.28, FLOOR + 1.0072, z1_ + CTZ + 1.86)], 0.0022, '#b0261a', segs=4))
K.add('Brass', pipe('LampArm', [V(CTX + 0.34, FLOOR + 1.0, CTZ - 0.44), V(CTX + 0.34, FLOOR + 1.42, CTZ - 0.44), V(CTX + 0.06, FLOOR + 1.46, CTZ - 0.16)], 0.009, BRASS, rad=0.08, segs=10))
K.add('Metal', lathe('Shade', [(0.030, 0.06), (0.085, 0.0), (0.080, 0.0), (0.026, 0.055)], segs=24, loc=B((CTX + 0.04, FLOOR + 1.38, CTZ - 0.14)), col='#1d3b2c', cap=False))
K.add('Glow', ico('Bulb', r=0.028, sub=2, loc=B((CTX + 0.04, FLOOR + 1.395, CTZ - 0.14)), col='#ffe2b0', emit=1.0, jit=0))
# what lies on the chart table (props/make_props.py): the rule along the course line, dividers, somebody's tea, a pair of glasses
import json, struct, tempfile
sys.path.insert(0, os.path.join(HERE, 'props'))
import make_props
PROP = {'metal_dark': ('Metal', '#2b2e32'), 'brass': ('Brass', BRASS), 'glass': ('Metal', '#0d1a26'), 'leather': ('Metal', '#1b1815'), 'ceramic': ('Shell', '#c9d3cd')}


def prop(name, at, yaw, cols=PROP):
    """One of the small models (GLB, metres, y up) set down at a point, turned by yaw degrees."""
    fn, centre = make_props.PROPS[name]
    with tempfile.TemporaryDirectory() as tmp_:
        make_props.write_glb(os.path.join(tmp_, name), name, fn(), centre)
        with open(os.path.join(tmp_, name), 'rb') as fh:
            raw = fh.read()
    n = struct.unpack_from('<I', raw, 12)[0]
    g, blob = json.loads(raw[20:20 + n]), raw[28 + n:]

    def get(i):
        a_ = g['accessors'][i]
        o_ = g['bufferViews'][a_['bufferView']].get('byteOffset', 0)
        k_ = {'SCALAR': 1, 'VEC3': 3}[a_['type']]
        v_ = struct.unpack_from('<%d%s' % (a_['count'] * k_, {5123: 'H', 5126: 'f'}[a_['componentType']]), blob, o_)
        return v_ if k_ == 1 else [v_[q:q + 3] for q in range(0, len(v_), 3)]
    t_ = math.radians(yaw)
    for pr in g['meshes'][0]['primitives']:
        group, col = cols[g['materials'][pr['material']]['name']]
        ps, ix = get(pr['attributes']['POSITION']), get(pr['indices'])
        seen, vs, to = {}, [], []                               # one vertex per place; the edges are found again by their angle
        for p_ in ps:
            key = tuple(round(c_, 6) for c_ in p_)
            if key not in seen:
                x_, y_, z_ = p_[0], p_[1], -p_[2]
                seen[key] = len(vs)
                vs.append(B((at[0] + x_ * math.cos(t_) + z_ * math.sin(t_), at[1] + y_, at[2] - x_ * math.sin(t_) + z_ * math.cos(t_))))
            to.append(seen[key])
        me = bpy.data.meshes.new('Prop')                        # (its faces already look the right way: single-sided lines and lenses keep theirs)
        me.from_pydata(vs, [], [tri_ for tri_ in ([to[ix[q + r_]] for r_ in range(3)] for q in range(0, len(ix), 3)) if len(set(tri_)) == 3])
        ob = bpy.data.objects.new('Prop', me)
        bpy.context.scene.collection.objects.link(ob)
        ob['mat'], ob['parent'] = PAPER, ''
        me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
        paint(ob, col, jit=0)
        K.add(group, ob)


prop('parallel_rule', (CTX - 0.07, FLOOR + 1.0085, CTZ + 0.10), 72)
prop('dividers', (CTX - 0.22, FLOOR + 1.0065, CTZ - 0.18), 38)
prop('yunomi', (CTX - 0.30, FLOOR + 1.0025, CTZ + 0.525), 0)
prop('binoculars', (CTX + 0.16, FLOOR + 1.0025, CTZ + 0.515), 100)
K.add('Metal', lathe('Tea', [(0.0332, 0.0), (0.0, 0.0004)], segs=32, loc=B((CTX - 0.30, FLOOR + 1.0025 + 0.054, CTZ + 0.525)), col='#5d5a1e', cap=False))
# extinguisher, telephone sets
K.add('Metal', tube('Ext', [V(0.74, -1.48, REAR + 0.12), V(0.74, -1.08, REAR + 0.12), V(0.74, -1.02, REAR + 0.12)], [0.066, 0.066, 0.030], '#a32318', segs=20), tube('ExtV', [V(0.74, -1.02, REAR + 0.12), V(0.74, -0.96, REAR + 0.12), V(0.68, -0.96, REAR + 0.16)], 0.012, BRASS, segs=8))
for (x, z, yaw) in ((SIDE, -1.62, -90), (-SIDE, -1.56, 90)):
    pb = Board(V(x - 0.0, -0.40, z), (0, 0, 1 if yaw < 0 else -1), (0, 1, 0))
    if pb.n.x * x > 0:
        pb.n = -pb.n
    K.add('Metal', pb.rect('Tel', 0, 0, 0.17, 0.24, 0.0, 0.085, '#1c1f22', bevel=0.012), pb.disc('Dial', 0, -0.03, 0.085, [(0.052, 0), (0.052, 0.008), (0.020, 0.010), (0, 0.010)], '#33383d', segs=28))
    for k in range(10):
        t = math.radians(-60 + k * 30)
        K.add('Metal', pb.disc('DH', math.sin(t) * 0.036, -0.03 + math.cos(t) * 0.036, 0.0935, [(0.007, 0), (0, 0.0004)], '#d9d9d4', segs=10))
    K.add('Metal', tube('Handset', [pb.on(-0.095, 0.105, 0.10), pb.on(-0.06, 0.125, 0.115), pb.on(0.06, 0.125, 0.115), pb.on(0.095, 0.105, 0.10)], [0.026, 0.014, 0.014, 0.026], '#0f1113', segs=12))
# side walls aft of the windows
for sg in (1, -1):
    sbd = Board(V(sg * SIDE, 0, (WALL[-1][1] + REAR) / 2), (0, 0, 1), (0, 1, 0))
    if sbd.n.x * sg > 0:
        sbd.n = -sbd.n
    K.add('Shell', sbd.rect('SideWall', 0, (FLOOR + CEIL) / 2, WALL[-1][1] - REAR + 0.06, CEIL - FLOOR, -0.05, 0.0, GREY2))
    for k in range(3):                                           # ribs and a cable tray along the top of the wall
        K.add('Shell', sbd.rect('SRib', -0.50 + 0.50 * k, (FLOOR + CEIL) / 2, 0.024, CEIL - FLOOR, 0.0, 0.040, GREY2, bevel=0.004))
    for k, (r_, c_) in enumerate(((0.017, GREY3), (0.011, '#7a4a34'), (0.014, GREY), (0.009, '#8b2f22'))):
        K.add('Metal', pipe('SRun', [sbd.on(-0.66, 0.90 - 0.050 * k, 0.062), sbd.on(0.66, 0.90 - 0.050 * k, 0.062)], r_, c_, clips=0.33, clipcol=GREY2))


# ───────────── starboard wall over the chart table: clock, enemy ship recognition table, signal books ─────────────
wl = Board(V(SIDE - 0.045, 0, -2.10), (0, 0, -1), (0, 1, 0))      # as one faces the wall: right = aft
if wl.n.x > 0:
    wl.n = -wl.n


def silhouette(bd, a, b, L, parts, c, col='#20262b'):
    """Side view of a ship: parts = [(x0, y0, x1, y1)] boxes or point lists, in ship lengths."""
    for q in parts:
        pts_ = [(q[0], q[1]), (q[2], q[1]), (q[2], q[3]), (q[0], q[3])] if not isinstance(q[0], tuple) else list(q)
        o = poly('Sil', [bd.on(a + x * L, b + y * L, c) for x, y in pts_], col)
        if (Vector(B(bd.n)) - Vector(B((0, 0, 0)))).dot(o.data.polygons[0].normal) < 0:
            o.data.flip_normals()
        K.add('Metal', o)


HULLS = {
    'BB': [((-0.500, 0.020), (-0.470, -0.020), (0.455, -0.020), (0.500, 0.030), (0.300, 0.020)), (0.225, 0.020, 0.285, 0.040), (0.285, 0.031, 0.350, 0.036), (0.150, 0.034, 0.205, 0.056), (0.205, 0.046, 0.272, 0.051), (0.055, 0.020, 0.140, 0.060),
           (0.085, 0.060, 0.118, 0.118), (0.076, 0.112, 0.128, 0.126), (0.099, 0.126, 0.103, 0.185), (-0.030, 0.020, 0.045, 0.082), (-0.022, 0.082, 0.036, 0.090), (-0.150, 0.020, -0.040, 0.052), (-0.112, 0.052, -0.090, 0.086), (-0.102, 0.086, -0.099, 0.150),
           (-0.235, 0.034, -0.180, 0.056), (-0.300, 0.046, -0.235, 0.051), (-0.330, 0.020, -0.270, 0.040), (-0.398, 0.031, -0.330, 0.036)],
    'CA': [((-0.500, 0.018), (-0.475, -0.016), (0.460, -0.016), (0.500, 0.030), (0.280, 0.018)), (0.235, 0.018, 0.280, 0.034), (0.280, 0.026, 0.335, 0.030), (0.165, 0.030, 0.208, 0.047), (0.208, 0.039, 0.262, 0.043), (0.070, 0.018, 0.150, 0.056),
           (0.098, 0.056, 0.128, 0.098), (0.111, 0.098, 0.115, 0.170), (-0.010, 0.018, 0.050, 0.076), (-0.004, 0.076, 0.044, 0.083), (-0.130, 0.018, -0.030, 0.046), (-0.085, 0.046, -0.081, 0.132), (-0.225, 0.030, -0.182, 0.047), (-0.280, 0.039, -0.225, 0.043),
           (-0.315, 0.018, -0.270, 0.034), (-0.370, 0.026, -0.315, 0.030)],
    'DD': [((-0.500, 0.012), (-0.480, -0.020), (0.470, -0.020), (0.500, 0.040), (0.220, 0.014)), (0.300, 0.026, 0.338, 0.050), (0.338, 0.038, 0.372, 0.043), (0.232, 0.040, 0.270, 0.064), (0.270, 0.052, 0.304, 0.057), (0.130, 0.014, 0.215, 0.070), (0.150, 0.070, 0.190, 0.092),
           (0.126, 0.070, 0.131, 0.190), (0.052, 0.014, 0.100, 0.082), (-0.062, 0.014, -0.014, 0.082), (-0.170, 0.014, -0.110, 0.048), (-0.250, 0.030, -0.212, 0.054), (-0.284, 0.042, -0.250, 0.047), (-0.330, 0.014, -0.292, 0.038), (-0.364, 0.026, -0.330, 0.031)],
}
K.add('Metal', wl.rect('RFrame', 0.16, 0.26, 0.86, 0.66, 0.0, 0.018, '#4a3a2a', bevel=0.006))
K.add('Metal', wl.rect('RSheet', 0.16, 0.26, 0.82, 0.62, 0.018, 0.020, '#d6cfb9'))
K.add('Metal', text(wl, '敵艦識別表', 0.16, 0.510, 0.0206, 0.050, '#23282c'), wl.rect('RLine', 0.16, 0.468, 0.76, 0.003, 0.0200, 0.0206, '#8a2a20'))
for k, (key, nm, L_, note) in enumerate((('BB', '戦艦　ビスマルク型', 0.70, '主砲 八門　二軸線'), ('CA', '重巡洋艦　ヒッパー型', 0.60, '煙突 一本'), ('DD', '駆逐艦　フレッチャー型', 0.44, '煙突 二本　快速'))):
    b_ = 0.345 - 0.160 * k
    silhouette(wl, 0.16, b_, L_, HULLS[key], 0.0206)
    K.add('Metal', text(wl, nm, -0.045, b_ - 0.040, 0.0206, 0.026, '#23282c'), text(wl, note, 0.385, b_ - 0.040, 0.0206, 0.020, '#8a2a20'))
    if k < 2:
        K.add('Metal', wl.rect('RLine', 0.16, b_ - 0.062, 0.76, 0.0018, 0.0200, 0.0206, '#9a937e'))
K.screws(wl, [(0.16 + sx * 0.415, 0.26 + sy * 0.315) for sx in (-1, 1) for sy in (-1, 1)], c=0.018, r=0.006)
# the ship's clock: brass case, white face; its hands go (Bridge.cs)
CA_, CB_ = -0.44, 0.50
K.add('Brass', wl.disc('ClockCase', CA_, CB_, 0.0, [(0.132, 0), (0.138, 0.020), (0.134, 0.044), (0.118, 0.050), (0.112, 0.040)], BRASS, segs=52, cap=False))
K.add('Metal', wl.disc('ClockFace', CA_, CB_, 0.030, [(0.114, 0), (0.114, 0.002), (0, 0.002)], '#ece6d4', segs=52))
for k in range(60):
    K.add('Metal', wl.bar('CTick', CA_, CB_, 0.0324, 0.014 if k % 5 == 0 else 0.006, 0.0040 if k % 5 == 0 else 0.0016, 0.0005, k * 6, '#1a1a1a', r0=0.094 if k % 5 == 0 else 0.102))
for k, t_s in enumerate(('12', '3', '6', '9')):
    t = math.radians(k * 90)
    K.add('Metal', text(wl, t_s, CA_ + math.sin(t) * 0.072, CB_ + math.cos(t) * 0.072, 0.0326, 0.032, '#1a1a1a'))
CLOCK = []
for nm, r1, w_, c_, col in (('N_ClockH', 0.056, 0.0085, 0.0350, '#1a1a1a'), ('N_ClockM', 0.086, 0.0060, 0.0372, '#1a1a1a'), ('N_ClockS', 0.092, 0.0022, 0.0394, '#b0261a')):
    CLOCK.append(join(nm, [wl.bar('Hand', CA_, CB_, c_, r1, w_, 0.0012, 0, col, r0=-0.018), wl.disc('Boss', CA_, CB_, c_, [(0.008, 0), (0.008, 0.0016), (0, 0.0020)], col, segs=16)], pivot=B(wl.on(CA_, CB_, c_)), mat=DARK))
# signal books on a shelf with a brass rail
K.add('Shell', wl.rect('Shelf', 0.16, -0.420, 0.78, 0.018, 0.0, 0.190, '#5d4029', bevel=0.004), wl.rect('ShelfL', -0.235, -0.330, 0.016, 0.190, 0.0, 0.180, '#5d4029', bevel=0.004), wl.rect('ShelfR', 0.555, -0.330, 0.016, 0.190, 0.0, 0.180, '#5d4029', bevel=0.004))
x_ = -0.220
while x_ < 0.50:
    w_ = random.uniform(0.018, 0.046)
    h_ = random.uniform(0.135, 0.178)
    col = random.choice(['#6d2a22', '#23405c', '#2d4a37', '#3a3a3f', '#6b5a34', '#23405c', '#4c2330'])
    K.add('Metal', wl.rect('Book', x_ + w_ / 2, -0.411 + h_ / 2, w_ - 0.0015, h_, 0.020, 0.150 + random.uniform(-0.01, 0.008), col, bevel=0.003))
    for q in (0.30, 0.74):
        K.add('Metal', wl.rect('Gilt', x_ + w_ / 2, -0.411 + h_ * q, w_ - 0.006, 0.0035, 0.1505, 0.1596, '#b08c44'))
    x_ += w_
K.add('Brass', tube('BookRail', [wl.on(-0.235, -0.340, 0.178), wl.on(0.555, -0.340, 0.178)], 0.0055, BRASS, segs=10))

parts = K.parts({'Shell': HULL, 'Deck': HULL, 'Metal': DARK, 'Brass': DARK, 'Glow': GLOW, 'Panes': GLASS}) + LAMPS + [WHEEL, TEL, CARD] + CLOCK
print('[bridge] tris=%d' % tris(parts))
if EXPORT:
    export_model('B_Bridge', parts, OUT, ao_strength=0.80, ao_dist=0.55, ao_ground=False, ao_samples=36)

# ───────────── previews, with the crew standing in ─────────────
CREW = {'Helm': (HX, HZ, 0), 'Gun': (GX, GZ, GYAW), 'Look': (LX, LZ, LYAW), 'XO': (1.62, -0.10, 12), 'Talk': (-2.38, -2.06, -90)}


def load_model(name):
    """Reads a .bytes model back (preview only)."""
    import struct
    b = open(os.path.join(OUT, name + '.bytes'), 'rb').read()
    n = struct.unpack_from('<H', b, 6)[0]
    o, obs, piv = 8, [], []
    for _ in range(n):
        l = b[o]; o += 1; nm = b[o:o + l].decode(); o += l
        par, mat = struct.unpack_from('<hB', b, o); o += 3
        pv = V(*struct.unpack_from('<3f', b, o)); o += 12
        if par >= 0:
            pv = pv + piv[par]
        piv.append(pv)
        vc, ic = struct.unpack_from('<II', b, o); o += 8
        vs, cs = [], []
        for i in range(vc):
            vs.append(V(*struct.unpack_from('<3f', b, o)) + pv); cs.append(struct.unpack_from('<4B', b, o + 24)); o += 28
        idx = struct.unpack_from('<%d%s' % (ic, 'H' if vc < 65536 else 'I'), b, o); o += ic * (2 if vc < 65536 else 4)
        obs.append((nm, vs, cs, idx))
    return obs


def place(name, x, z, yaw):
    out = []
    if not os.path.exists(os.path.join(OUT, 'Crew_' + name + '.bytes')):
        return out
    t = math.radians(yaw)
    for (nm, vs, cs, idx) in load_model('Crew_' + name):
        me = bpy.data.meshes.new(nm)
        me.from_pydata([B((x + v.x * math.cos(t) + v.z * math.sin(t), FLOOR + v.y, z - v.x * math.sin(t) + v.z * math.cos(t))) for v in vs], [], [(idx[k], idx[k + 2], idx[k + 1]) for k in range(0, len(idx), 3)])
        a = me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
        for lp in me.loops:
            c = cs[lp.vertex_index]
            a.data[lp.index].color_srgb = (c[0] / 255, c[1] / 255, c[2] / 255, 1)
        for p in me.polygons:
            p.use_smooth = True
        ob = bpy.data.objects.new(nm, me)
        bpy.context.scene.collection.objects.link(ob)
        out.append(ob)
    return out


crew = [o for nm, (x, z, yaw) in CREW.items() for o in place(nm, x, z, yaw)]
show = [o for o in parts if not o.name.startswith('Panes')] + crew
VIEWS = [('front', 0, 0, 62), ('down', 0, -26, 62), ('left', -62, -6, 62), ('right', 58, -6, 62), ('rear', 172, -8, 62),
         ('helm', -36, -26, 26), ('gun', 42, -16, 26), ('head', 0, 21, 26), ('wall', 124, -4, 34), ('port', -124, -6, 40)]
pick = [a_[6:].split(',') for a_ in ARGS if a_.startswith('views=')]
for nm, yaw, pitch, fv in VIEWS:
    if pick and nm not in pick[0]:
        continue
    eye_view(os.path.join(PREV, 'B_Bridge_%s.png' % nm), show, fov=fv, yaw=yaw, pitch=pitch, bg=(0.10, 0.13, 0.22), light=(0.2, 0.5, 0.7))
