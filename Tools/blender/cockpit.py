# First-person cockpit of the Blue fighter, and the enemy capitals' shield generator.
# Run: Blender -b --python Tools/blender/cockpit.py -- [noexport] [views=front,left]
#
# Built round the pilot's eye (origin), real metres, game axes (x right, y up, z forward). It carries its own nose and wings (same shapes
# as craft.py's b_fighter, shifted by EYE) because the game hides the ordinary fighter while the pilot is inside.
# After photographs of the Type 0 carrier fighter: olive walls with lightened ribs, two machine-gun breeches with their numbers in white
# reaching into the cockpit either side of a raised centre panel, black boards with luminous dials, a reflector sight with a leather pad.
# Parts: Tub (paint), Metal (black enamel), Bright (bare metal), Leather, Skin (nose and wings), Glow, Panes, Stick, Lever,
# and the needles N_Speed, N_Boost, N_Heat, N_Hull, N_Shield. The board leans by TILT (see Cockpit.cs).
import sys, os, math, random
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from interiorkit import *
from craftkit import *

ROOT = os.path.normpath(os.path.join(HERE, '..', '..'))
OUT = os.path.join(ROOT, 'Assets', 'Resources', 'Models')
PREV = os.path.join(HERE, '_preview')
ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
EXPORT = 'noexport' not in ARGS
reset()
random.seed(12)
seed(12)

EYE = (0.0, 1.50, 0.30)            # in the fighter's own space (game axes); Cockpit.cs uses the same numbers
TILT = 16.0                        # the instrument board leans away from the pilot at the top (deg)
P = PAL['B']
OLIVE, OLIVE2, OLIVE3 = '#7d8662', '#687150', '#555d43'
ENAMEL, ENAMEL2, GUNMETAL, HIDE = '#1b1d20', '#26292d', '#2b2f35', '#3a2417'
WHITE_ = '#e9ece6'
K = Kit()

# ───────────── canopy: windscreen, hoops, rails ─────────────
SILL = -0.235                      # height of the canopy rail


def hoop(z, hw, top, r=0.013, z_top=None, n=72, col=OLIVE3, bolts=0):
    """Canopy hoop: a flat strip (wider fore-and-aft than thick) swept with a fixed frame, with a raised inner bead and its bolts."""
    zt = z if z_top is None else z_top
    pts = []
    for i in range(n + 1):
        a = math.pi * i / n
        s = math.sin(a)
        pts.append(Vector((hw * math.cos(a) * (1.0 - 0.10 * s), SILL + (top - SILL) * (s ** 0.8), z + (zt - z) * s)))
    bm = bmesh.new()
    rings = []
    fwd = Vector((0, 0, 1))
    sec = [(-1.0, -0.40), (-0.86, -0.70), (-0.42, -0.70), (-0.34, -1.15), (0.34, -1.15), (0.42, -0.70), (0.86, -0.70), (1.0, -0.40), (1.0, 0.70), (-1.0, 0.70)]
    frames = []
    for i, q in enumerate(pts):
        t = (pts[min(i + 1, n)] - pts[max(i - 1, 0)]).normalized()
        nrm = t.cross(fwd).normalized()                              # out of the canopy
        if nrm.dot(q - Vector((0, SILL, q.z))) < 0:
            nrm = -nrm
        ax = t.cross(nrm).normalized()
        if ax.z < 0:
            ax = -ax
        frames.append((q, nrm, ax))
        rings.append([bm.verts.new(Vector(B(q + ax * (u * r * 1.55) + nrm * (v * r * 0.62)))) for u, v in sec])
    for a, b in zip(rings[:-1], rings[1:]):
        for k in range(len(sec)):
            j = (k + 1) % len(sec)
            bm.faces.new((a[k], a[j], b[j], b[k]))
    bm.faces.new(rings[0])
    bm.faces.new(list(reversed(rings[-1])))
    K.add('Tub', finish(bm, 'Hoop', col=col, jit=0.0, smooth=True))
    for k in range(bolts):
        i = int(round((k + 0.5) * n / bolts))
        q, nrm, ax = frames[i]
        for sg in (-1, 1):
            p = q + ax * (sg * r * 0.98) - nrm * (r * 0.44)
            bd = Board(p, ax, ax.cross(nrm))
            if bd.n.dot(-nrm) < 0:
                bd.n = -bd.n
            K.add('Bright', bd.disc('Bolt', 0, 0, 0, [(0.0024, 0), (0.0022, 0.0011), (0, 0.0014)], '#9aa08e', segs=8))


ARCH_Z, ARCH_HW, ARCH_TOP = 0.52, 0.505, 0.285
hoop(ARCH_Z, ARCH_HW, ARCH_TOP, r=0.0125, z_top=0.44, bolts=22)
hoop(-0.02, 0.53, 0.33, r=0.0105, bolts=20)
hoop(-0.50, 0.52, 0.31, r=0.0105)
WX, WZ, WY = 0.155, 1.10, -0.195   # foot of the windscreen posts


def strut(name, a, b, w, t, face, col=OLIVE3, bolts=0):
    """Flat windscreen post from a to b: w wide, t thick, its broad side turned to `face`; a bead down the middle, bolts along both edges."""
    a, b = V(a), V(b)
    d = (b - a).normalized()
    f = V(face)
    f = (f - d * f.dot(d)).normalized()
    s = d.cross(f)
    bm = bmesh.new()
    sec = [(-0.5, 0.0), (-0.5, 0.6), (-0.2, 0.6), (-0.15, 1.0), (0.15, 1.0), (0.2, 0.6), (0.5, 0.6), (0.5, 0.0)]
    r0 = [bm.verts.new(B(a + s * (u * w) + f * (v * t))) for u, v in sec]
    r1 = [bm.verts.new(B(b + s * (u * w) + f * (v * t))) for u, v in sec]
    for k in range(len(sec)):
        j = (k + 1) % len(sec)
        bm.faces.new((r0[k], r0[j], r1[j], r1[k]))
    bm.faces.new(r0)
    bm.faces.new(list(reversed(r1)))
    K.add('Tub', finish(bm, name, col=col, jit=0.0))
    for k in range(bolts):
        p = a.lerp(b, (k + 0.5) / bolts)
        for sg in (-1, 1):
            bd = Board(p + s * (sg * w * 0.35) + f * (t * 0.6), s, d)
            if bd.n.dot(f) < 0:
                bd.n = -bd.n
            K.add('Bright', bd.disc('Bolt', 0, 0, 0, [(0.0021, 0), (0.0019, 0.0010), (0, 0.0013)], '#9aa08e', segs=8))


for sg in (1, -1):
    top = (sg * 0.150, 0.262, 0.452)
    foot = (sg * WX, WY, WZ)
    strut('Post', top, foot, 0.0165, 0.0105, (-sg * 0.35, -0.55, -0.75), bolts=11)
    K.add('Tub', tube('Base', bend([foot, (sg * 0.40, SILL + 0.015, 0.80), (sg * ARCH_HW * 0.995, SILL, ARCH_Z)], 0.14, 10), 0.0125, OLIVE3, segs=12))
    K.add('Tub', tube('RailMid', [(sg * 0.434, 0.035, 0.498), (sg * 0.466, 0.050, -0.02), (sg * 0.460, 0.045, -0.52)], 0.0066, OLIVE3, segs=10))
    K.add('Tub', tube('RailTop', [(sg * 0.216, 0.236, 0.452), (sg * 0.235, 0.280, -0.02), (sg * 0.230, 0.262, -0.52)], 0.0066, OLIVE3, segs=10))
    # sill: a padded roll over the tub wall, the hood's track beside it with its rollers
    K.add('Leather', pad('Sill', (0.066, 0.048, 1.66), (sg * 0.538, SILL - 0.012, -0.07), HIDE, r=0.022, segs=5))
    K.add('Bright', ub('Track', (0.012, 0.012, 1.60), (sg * 0.505, SILL + 0.010, -0.08), '#8e938c', bevel=0.002))
K.add('Tub', tube('Brow', [(-WX, WY, WZ), (WX, WY, WZ)], 0.0115, OLIVE3, segs=12))
K.add('Tub', tube('TopBar', [(-0.150, 0.262, 0.452), (0.150, 0.262, 0.452)], 0.0095, OLIVE3, segs=10))
K.add('Bright', pipe('Handle', [(-0.055, 0.262, 0.436), (-0.055, 0.236, 0.418), (0.055, 0.236, 0.418), (0.055, 0.262, 0.436)], 0.0048, '#8e938c', rad=0.014, segs=10))
# rear-view mirror inside the windscreen's top
mb = Board(V(0.0, 0.222, 0.520), (1, 0, 0), V(0, 0.93, -0.30).normalized())        # leaning toward the pilot; the glass itself is live (Cockpit.cs)
if mb.n.z > 0:
    mb.n = -mb.n
K.add('Metal', mb.rect('MirrorBack', 0, 0, 0.162, 0.050, -0.012, 0.0, ENAMEL, rad=0.018), mb.rect('MirrorRim', 0, 0, 0.162, 0.050, 0.0, 0.0024, GUNMETAL, rad=0.018))
K.add('Metal', mb.rect('Mirror', 0, 0, 0.150, 0.038, 0.0024, 0.0030, '#14181c', rad=0.010))
K.add('Metal', tube('MirrorArm', [(0, 0.236, 0.512), (0, 0.262, 0.456)], 0.005, GUNMETAL, segs=8))


def pane(name, pts, cuts=0):
    bm = bmesh.new()
    bm.faces.new([bm.verts.new(B(p)) for p in pts])
    return finish(bm, name, col='#9fb8c4', jit=0)


K.add('Panes', pane('Front', [(-WX, WY, WZ), (WX, WY, WZ), (0.150, 0.262, 0.452), (-0.150, 0.262, 0.452)]))
for sg in (1, -1):
    K.add('Panes', pane('Side', [(sg * WX, WY, WZ), (sg * 0.40, SILL + 0.015, 0.80), (sg * 0.50, SILL, 0.52), (sg * 0.468, 0.035, 0.485), (sg * 0.36, 0.165, 0.462), (sg * 0.150, 0.262, 0.452)]),
          pane('Hood', [(sg * 0.505, SILL, 0.50), (sg * 0.53, SILL, -0.02), (sg * 0.492, 0.045, -0.02), (sg * 0.468, 0.035, 0.485)]),
          pane('Hood2', [(sg * 0.468, 0.035, 0.485), (sg * 0.492, 0.045, -0.02), (sg * 0.27, 0.275, -0.02), (sg * 0.255, 0.236, 0.452)]))

# ───────────── tub: walls, lightened ribs, stringers, wiring ─────────────
for sg in (1, -1):
    K.add('Tub', ub('Wall', (0.03, 0.62, 1.75), (sg * 0.545, SILL - 0.33, -0.05), OLIVE))
    for i in range(7):
        z = 0.66 - i * 0.22
        rb = Board(V(sg * 0.507, SILL - 0.32, z - 0.012), (0, 0, 0) if False else (sg, 0, 0), (0, 1, 0))
        if rb.n.z > 0:
            rb.n = -rb.n
        K.add('Tub', rb.rect('Rib', 0, 0, 0.044, 0.60, -0.004, 0.0, OLIVE2))
        for k in range(8):                                    # lightening holes, flanged
            K.add('Tub', rb.disc('Hole', 0, 0.245 - k * 0.070, 0.0, [(0.0150, 0), (0.0148, 0.0022), (0.0122, 0.0022), (0.0118, 0.0002), (0, 0.0002)], OLIVE3 if k % 2 else OLIVE2, segs=18))
            K.add('Metal', rb.disc('Dark', 0, 0.245 - k * 0.070, 0.0003, [(0.0116, 0), (0, 0.0001)], '#0d0f0c', segs=18))
    for y in (SILL - 0.075, SILL - 0.21, SILL - 0.36):
        K.add('Tub', ub('Stringer', (0.018, 0.020, 1.66), (sg * 0.522, y, -0.05), OLIVE2, bevel=0.003))
    wb = Board(V(sg * 0.530, 0, 0), (0, 0, 1), (0, 1, 0))
    if wb.n.x * sg > 0:
        wb.n = -wb.n
    for i in range(34):                                       # rivets along the skin
        for y in (SILL - 0.045, SILL - 0.140, SILL - 0.290):
            K.add('Tub', wb.disc('Rivet', 0.74 - i * 0.047, y, 0.0, [(0.0030, 0), (0.0026, 0.0012), (0, 0.0016)], OLIVE, segs=7, cap=False))
    K.add('Bright', pipe('Pipe', [(sg * 0.505, SILL - 0.105, 0.74), (sg * 0.505, SILL - 0.105, 0.30), (sg * 0.505, SILL - 0.135, 0.18), (sg * 0.505, SILL - 0.135, -0.60)], 0.0065, '#a7aca4', rad=0.05, segs=10, clips=0.21, clipcol=OLIVE3))
    K.add('Bright', pipe('Copper', [(sg * 0.503, SILL - 0.124, 0.74), (sg * 0.503, SILL - 0.124, 0.40), (sg * 0.503, SILL - 0.175, 0.28), (sg * 0.503, SILL - 0.175, -0.60)], 0.0045, '#b06a42', rad=0.04, segs=8, clips=0.17, clipcol=OLIVE3))
    for k in range(4):
        pts = [V(sg * (0.503 - 0.004 * (k % 2)), SILL - 0.236 - 0.0085 * k - 0.010 * abs(math.sin(j * 0.9 + k)), 0.72 - j * 0.13) for j in range(11)]
        K.add('Metal', tube('Loom', pts, 0.0042, ['#22261f', '#2e2a22', '#1e2226', '#33281e'][k], segs=6))
K.add('Metal', ub('Floor', (1.10, 0.03, 1.9), (0, -0.90, -0.05), ENAMEL))
K.add('Metal', ub('Kick', (1.10, 0.34, 0.02), (0, -0.745, 0.655), ENAMEL), ub('Fore', (1.12, 0.70, 0.02), (0, -0.60, 0.86), ENAMEL))      # no daylight under the board
for sg in (-1, 1):                                                # rudder pedals in front of it
    K.add('Bright', ub('Pedal', (0.13, 0.018, 0.17), (sg * 0.17, -0.815, 0.555), '#7f847b', rot=(-38, 0, 0), bevel=0.006), tube('PedalBar', [(sg * 0.17, -0.86, 0.62), (sg * 0.17, -0.80, 0.58)], 0.010, '#7f847b', segs=8))
K.add('Leather', pad('SeatEdge', (0.42, 0.075, 0.12), (0, -0.64, 0.04), HIDE, r=0.035, puff=0.004))

# ───────────── left console: engine quadrant ─────────────
qb = Board(V(-0.432, SILL - 0.176, 0.150), (1, 0, 0), (0, 0, 1))
if qb.n.y < 0:
    qb.n = -qb.n
K.add('Tub', qb.rect('ConsL', 0, 0, 0.150, 0.80, -0.11, 0.0, OLIVE2, bevel=0.010))
K.add('Metal', qb.rect('QuadPlate', 0, 0.045, 0.120, 0.330, 0.0, 0.006, ENAMEL, rad=0.012))
K.screws(qb, [(sx * 0.050, 0.045 + sy * 0.152) for sx in (-1, 1) for sy in (-1, 1)], c=0.006, r=0.0045)
for k, x in enumerate((-0.030, 0.007, 0.038)):
    K.add('Metal', qb.rect('Slot', x, 0.050, 0.0085, 0.225, 0.0058, 0.0064, '#050606', rad=0.004))
    K.add('Glow', text(qb, ('推力', '混合', '回転')[k], x, 0.188, 0.0066, 0.0115, WHITE_, emit=0.7))
    for t in range(7):
        K.add('Glow', qb.rect('Mark', x + 0.0105, -0.045 + t * 0.032, 0.0055, 0.0012, 0.0062, 0.0066, WHITE_, emit=0.55))
for x, z, c_ in ((0.007, 0.020, '#d9b53c'), (0.038, 0.060, '#3f7a4a')):
    K.add('Bright', tube('MiniArm', [qb.on(x, z, 0.0), qb.on(x, z + 0.012, 0.062)], 0.0042, '#a7aca4', segs=8))
    K.add('Metal', ico('Knob', r=0.0125, sub=3, loc=B(qb.on(x, z + 0.014, 0.070)), col=c_, jit=0))
# trim wheel and its indicator
tw = Board(qb.on(-0.004, -0.215, 0.016), (0, 0, 1), (0, 1, 0))
if tw.n.x < 0:
    tw.n = -tw.n
K.add('Metal', tw.disc('Trim', 0, 0, -0.011, [(0.064, 0), (0.068, 0.004), (0.068, 0.018), (0.064, 0.022), (0.050, 0.020), (0.046, 0.012), (0, 0.012)], ENAMEL2, segs=48))
for k in range(24):
    K.add('Metal', tw.bar('Knurl', 0, 0, 0.0, 0.006, 0.0050, 0.022, k * 15, GUNMETAL, r0=0.0665))
# ───────────── right console: wireless set and switches ─────────────
rb_ = Board(V(0.432, SILL - 0.176, 0.150), (1, 0, 0), (0, 0, 1))
if rb_.n.y < 0:
    rb_.n = -rb_.n
K.add('Tub', rb_.rect('ConsR', 0, 0, 0.150, 0.80, -0.11, 0.0, OLIVE2, bevel=0.010))
rs = Board(rb_.on(0.0, 0.235, 0.040), (1, 0, 0), (0, 0.62, 0.78))
K.add('Metal', rs.rect('Set', 0, 0, 0.132, 0.120, -0.055, 0.0, ENAMEL, bevel=0.006))
K.screws(rs, [(sx * 0.057, sy * 0.051) for sx in (-1, 1) for sy in (-1, 1)], c=0.0, r=0.0042)
K.gauge(rs, -0.028, 0.016, 0.024, tick=AMBER, n=8, c=0.0, depth=0.009)
K.add('Glow', rs.bar('H', -0.028, 0.016, 0.0072, 0.018, 0.0018, 0.0008, 35, WHITE_, emit=1.0))
for x, y in ((0.030, 0.022), (0.030, -0.024), (-0.028, -0.036)):
    K.add('Metal', rs.disc('Knob', x, y, 0.0, [(0.0135, 0), (0.0135, 0.004), (0.0095, 0.006), (0.0090, 0.018), (0, 0.019)], GUNMETAL, segs=22))
    K.add('Glow', rs.bar('KM', x, y, 0.0195, 0.0070, 0.0014, 0.0006, random.uniform(-120, 120), WHITE_, emit=0.9))
K.add('Glow', text(rs, '無線', 0.004, 0.047, 0.0005, 0.011, WHITE_, emit=0.7))
K.add('Metal', rb_.rect('SwPlate', 0, -0.045, 0.120, 0.300, 0.0, 0.005, ENAMEL, rad=0.010))
K.screws(rb_, [(sx * 0.051, -0.045 + sy * 0.139) for sx in (-1, 1) for sy in (-1, 1)], c=0.005, r=0.0042)
for r in range(5):
    for c_ in range(3):
        x, z = -0.034 + c_ * 0.034, 0.070 - r * 0.054
        K.toggle(rb_, x, z, c=0.005, up=random.random() < 0.6, s=1.25)
        if (r + c_) % 2 == 0:
            K.lamp(rb_, x, z + 0.022, random.choice([AMBER, GREENL, ICE_]), r=0.0036, c=0.005, on=random.random() < 0.75)
        else:
            K.add('Glow', rb_.rect('Tag', x, z + 0.022, 0.018, 0.0045, 0.005, 0.0054, WHITE_, emit=0.35))

# ───────────── instrument board ─────────────
a_ = math.radians(TILT)
bd = Board(V(0.0, -0.318, 0.715), (1, 0, 0), (0, math.cos(a_), math.sin(a_)))
BW, BT, BB = 0.505, 0.135, -0.30
edge = [(-BW, BB), (BW, BB), (BW, 0.045), (0.36, 0.105), (0.17, BT), (-0.17, BT), (-0.36, 0.105), (-BW, 0.045)]
K.add('Metal', bd.plate('Board', edge, -0.030, 0.0, ENAMEL, bevel=0.0025))
K.screws(bd, [(sg * u, v) for sg in (-1, 1) for u, v in ((0.482, 0.020), (0.482, -0.120), (0.385, 0.078), (0.262, 0.105), (0.272, -0.050), (0.150, -0.165))], c=0.0, r=0.0046)
# glare shield: a leather roll over the board, stitched
rows = []
bm = bmesh.new()
for i in range(41):
    u = -BW + 2 * BW * i / 40
    e = abs(u) / BW
    v = 0.150 - 0.105 * e ** 2.4
    prof = [(0.078, -0.004), (0.083, 0.004), (0.080, 0.012), (0.068, 0.0175), (0.040, 0.0190), (0.0, 0.0180), (-0.060, 0.0150), (-0.060, -0.004), (0.060, -0.010)]
    rows.append([bm.verts.new(B(bd.on(u, v + dv, n))) for n, dv in prof])
for a, b in zip(rows[:-1], rows[1:]):
    for k in range(len(rows[0])):
        j = (k + 1) % len(rows[0])
        bm.faces.new((a[k], b[k], b[j], a[j]))
bm.faces.new(rows[0])
bm.faces.new(list(reversed(rows[-1])))
K.add('Leather', finish(bm, 'Shield', col='#1f1712', jit=0.0, smooth=True))
for i in range(56):
    u = -BW + 0.012 + (2 * BW - 0.024) * i / 55
    v = 0.150 - 0.105 * (abs(u) / BW) ** 2.4
    K.add('Leather', ico('Stitch', r=0.0016, sub=1, squash=(2.0, 1, 1), loc=B(bd.on(u, v + 0.0185, 0.052)), col='#8a7350', jit=0))

# raised centre panel, light alloy, with the scope in it (the game draws live contacts on it)
SR, SC, RAISE = 0.082, -0.012, 0.022
K.add('Bright', bd.rect('SubFrame', 0, SC, 0.262, 0.250, 0.0, RAISE - 0.004, '#8d917f', rad=0.030, bevel=0.002))
K.add('Metal', bd.rect('SubPlate', 0, SC, 0.240, 0.228, RAISE - 0.004, RAISE, ENAMEL2, rad=0.024))
K.screws(bd, [(sx * 0.106, SC + sy * 0.100) for sx in (-1, 1) for sy in (-1, 1)], c=RAISE, r=0.0052, group='Bright')
K.add('Metal', bd.disc('ScopeRim', 0, SC, RAISE, [(SR * 1.17, 0), (SR * 1.17, 0.010), (SR * 1.10, 0.017), (SR * 1.01, 0.0155), (SR * 0.98, 0.002), (0, 0.002)], '#2e3237', segs=72))
K.add('Metal', bd.disc('ScopeFace', 0, SC, RAISE + 0.0022, [(SR * 0.98, 0), (SR * 0.98, 0.0005), (0, 0.0005)], '#03100e', segs=72))
for rr in (0.33, 0.66, 0.96):
    K.add('Glow', bd.disc('ScopeRing', 0, SC, RAISE + 0.0031, [(SR * rr, 0), (SR * rr, 0.0004), (SR * (rr - 0.013), 0.0004), (SR * (rr - 0.013), 0)], '#1f8f86', segs=72, emit=0.8, cap=False))
for a in range(0, 360, 30):
    m = a % 90 == 0
    K.add('Glow', bd.bar('ScopeLine', 0, SC, RAISE + 0.0031, SR * (0.90 if m else 0.10), SR * (0.010 if m else 0.014), 0.0004, a, '#1a7a72', emit=0.75, r0=SR * (0.05 if m else 0.84)))
for sg, s in ((-1, '損傷'), (1, '誘導弾')):
    K.add('Metal', bd.rect('WarnRim', sg * 0.076, SC + 0.100, 0.060, 0.020, RAISE, RAISE + 0.0035, '#3a3f45', rad=0.004))
    K.add('Metal', bd.rect('WarnGlass', sg * 0.076, SC + 0.100, 0.053, 0.0140, RAISE + 0.0035, RAISE + 0.0040, '#2a0c08', rad=0.003))
    K.add('Glow', text(bd, s, sg * 0.076, SC + 0.100, RAISE + 0.0042, 0.0105, '#c8553f', emit=0.55))

K.gauge(bd, -0.208, 0.030, 0.050, tick=ICE_, needle='N_Speed', labels=['0', '1', '2', '3', '4', '5'], title='速力')
K.gauge(bd, 0.208, 0.030, 0.050, tick=AMBER, needle='N_Boost', ncol='#ffe2ac', labels=['0', '2', '4', '6', '8', '10'], title='推進')
K.gauge(bd, -0.334, 0.008, 0.043, tick=ICE_, needle='N_Shield', ncol=ICE_, labels=['0', '', '5', '', '10'], title='障壁')
K.gauge(bd, 0.334, 0.008, 0.043, tick='#8dffa8', needle='N_Hull', ncol='#c8ffd4', labels=['0', '', '5', '', '10'], title='機体')
K.gauge(bd, -0.436, -0.028, 0.030, tick=AMBER, red_from=0.7, needle='N_Heat', title='砲熱')
K.gauge(bd, 0.436, -0.028, 0.030, tick='#d8e6ee', sweep_=330, n=11)
K.add('Glow', bd.bar('Hour', 0.436, -0.028, 0.0105, 0.014, 0.0026, 0.001, 305, '#d8e6ee', emit=1.0), bd.bar('Min', 0.436, -0.028, 0.0112, 0.022, 0.0019, 0.001, 60, '#d8e6ee', emit=1.0))
for u, s, c_ in ((-0.332, '油圧', '#d8e6ee'), (-0.212, '気圧', '#d8e6ee'), (0.212, '燃料', '#d8e6ee'), (0.332, '油温', '#d8e6ee')):
    K.gauge(bd, u, -0.112, 0.037, tick=c_, n=8, labels=['0', '', '', '', '8'], title=s)
    K.add('Glow', bd.bar('H', u, -0.112, 0.0105, 0.027, 0.0026, 0.001, random.uniform(-100, 100), AMBER, emit=1.0))
    K.add('Metal', bd.disc('Hub', u, -0.112, 0.0110, [(0.0050, 0), (0.0040, 0.002), (0, 0.002)], '#30343a', segs=14))
K.add('Metal', bd.rect('SwPanel', 0, -0.150, 0.262, 0.062, 0.0, 0.006, ENAMEL2, rad=0.008))
for i, s in enumerate(('主電', '兵装', '照準', '航法', '灯火', '酸素')):
    u = -0.100 + i * 0.040
    K.toggle(bd, u, -0.158, c=0.006, up=i != 4, s=1.45)
    K.add('Glow', text(bd, s, u, -0.131, 0.0062, 0.0120, WHITE_, emit=0.6))
for sg in (1, -1):
    for i in range(3):
        K.lamp(bd, sg * (0.165 + i * 0.024), 0.104 - i * 0.006, [REDL, AMBER, GREENL][i], r=0.0052, c=0.0, on=i != 0)

# ───────────── gun breeches beside the sight ─────────────
for sg, no in ((-1, '三八一'), (1, '三八二')):
    gx, gy = sg * 0.236, -0.160
    K.add('Metal', ub('Receiver', (0.074, 0.076, 0.34), (gx, gy, 0.845), GUNMETAL, bevel=0.010))
    K.add('Metal', ub('Cover', (0.060, 0.018, 0.22), (gx, gy + 0.044, 0.835), '#23272c', bevel=0.007))
    K.add('Bright', ub('Latch', (0.022, 0.010, 0.026), (gx, gy + 0.054, 0.742), '#8e938c', bevel=0.003))
    for k in range(5):
        K.add('Metal', ub('CoverRib', (0.058, 0.003, 0.006), (gx, gy + 0.0545, 0.79 + k * 0.026), '#30353b', bevel=0.001))
    # back plate toward the pilot, with the gun's number
    bp = Board(V(gx, gy, 0.672), (1, 0, 0), (0, 1, 0))
    K.add('Metal', bp.rect('BackPlate', 0, 0, 0.082, 0.086, -0.012, 0.0, ENAMEL, rad=0.012, bevel=0.002))
    K.screws(bp, [(sx * 0.032, sy * 0.034) for sx in (-1, 1) for sy in (-1, 1)], c=0.0, r=0.0046, group='Bright')
    K.add('Tub', text(bp, no, -sg * 0.014, 0, 0.0004, 0.0225, '#f2f0e6', vertical=True, spacing=1.02))
    K.add('Metal', bp.disc('Buffer', sg * 0.014, -0.002, 0.0, [(0.0135, 0), (0.0135, 0.005), (0.0110, 0.008), (0.0065, 0.008), (0.0055, 0.004), (0, 0.004)], '#3b4046', segs=24))
    # cocking lever: slot and handle on the inboard side, feed chute outboard
    K.add('Metal', ub('CockSlot', (0.003, 0.012, 0.17), (gx - sg * 0.0378, gy + 0.012, 0.80), '#08090a'))
    K.add('Bright', tube('Cock', [(gx - sg * 0.036, gy + 0.012, 0.735), (gx - sg * 0.052, gy + 0.013, 0.733)], 0.0052, '#a7aca4', segs=12))
    K.add('Metal', ico('CockKnob', r=0.0110, sub=3, loc=B((gx - sg * 0.060, gy + 0.0135, 0.732)), col='#17191b', jit=0))
    for k in range(9):
        t = k / 8.0
        K.add('Bright', ub('Chute', (0.030, 0.052, 0.050), (gx + sg * (0.046 + 0.060 * t), gy - 0.004 - 0.075 * t * t, 0.86), '#7f847b' if k % 2 else '#6a6f67', rot=(0, 0, sg * (8 + 50 * t)), bevel=0.004))
    # the charge line of the energy cell, behind a guard
    K.add('Glow', ub('Cell', (0.0030, 0.0075, 0.120), (gx - sg * 0.0385, gy - 0.017, 0.810), P['glow'], emit=0.9, jit=0))
    for k in range(5):
        K.add('Metal', ub('Guard', (0.0060, 0.0115, 0.0040), (gx - sg * 0.0390, gy - 0.017, 0.754 + k * 0.028), GUNMETAL, bevel=0.001))
    # perforated jacket running forward under the cowling
    ja, jb = V(gx, gy + 0.004, 1.00), V(sg * 0.300, -0.236, 1.36)
    K.add('Metal', tube('Jacket', [ja, jb], 0.0255, '#24272c', segs=20))
    d = (jb - ja).normalized()
    for r in range(9):
        for k in range(7):
            an = 2 * math.pi * (k + 0.5 * (r % 2)) / 7
            nn = (V(0, 1, 0) - d * d.y).normalized()
            nn = (Matrix.Rotation(an, 3, d) @ nn).normalized()
            hb = Board(ja.lerp(jb, 0.08 + r * 0.075) + nn * 0.0254, d, d.cross(nn))
            if hb.n.dot(nn) < 0:
                hb.n = -hb.n
            K.add('Metal', hb.disc('JHole', 0, 0, 0.0, [(0.0058, 0), (0, 0.0002)], '#070809', segs=12))

# ───────────── reflector sight ─────────────
K.add('Metal', ub('SightMount', (0.050, 0.106, 0.090), (0, -0.183, 0.700), ENAMEL2, bevel=0.005))
K.add('Metal', ub('SightBody', (0.074, 0.062, 0.118), (0, -0.106, 0.690), ENAMEL, bevel=0.009))
K.add('Metal', ub('SightTop', (0.064, 0.020, 0.092), (0, -0.068, 0.684), ENAMEL2, bevel=0.006))
sp = Board(V(0.0375, -0.104, 0.700), (0, 0, 1), (0, 1, 0))
if sp.n.x < 0:
    sp.n = -sp.n
K.add('Bright', sp.rect('Placard', 0.004, -0.008, 0.050, 0.018, 0.0, 0.0010, '#a7aca4'))
kn = Board(V(-0.038, -0.112, 0.692), (0, 0, 1), (0, 1, 0))
if kn.n.x > 0:
    kn.n = -kn.n
K.add('Metal', kn.disc('SKnob', 0, 0, 0.0, [(0.018, 0), (0.0185, 0.003), (0.0185, 0.015), (0.0165, 0.018), (0, 0.018)], '#121416', segs=36))
for k in range(18):
    K.add('Metal', kn.bar('SKn', 0, 0, 0.009, 0.0022, 0.0020, 0.012, k * 20, '#2a2e33', r0=0.0180))
K.add('Metal', lathe('LensRing', [(0.026, 0), (0.026, 0.008), (0.0215, 0.011), (0.0205, 0.006)], segs=40, loc=B((0, -0.058, 0.676)), col=GUNMETAL, cap=False))
K.add('Panes', lathe('Lens', [(0.0205, 0.0055), (0.012, 0.0085), (0, 0.0095)], segs=32, loc=B((0, -0.058, 0.676)), col='#5fb0c8', cap=False))
K.add('Leather', pad('Pad', (0.084, 0.050, 0.034), (0, -0.098, 0.608), HIDE, rot=(-6, 0, 0), r=0.0165, puff=0.0045, segs=6))
for sg in (1, -1):
    K.add('Metal', ub('PadClip', (0.006, 0.030, 0.024), (sg * 0.039, -0.098, 0.630), GUNMETAL, bevel=0.002))
    K.add('Metal', ub('GArm', (0.0055, 0.034, 0.013), (sg * 0.0465, -0.046, 0.700), GUNMETAL, rot=(-32, 0, 0), bevel=0.0015))
    K.add('Bright', ub('GScrew', (0.0085, 0.0075, 0.0075), (sg * 0.0490, -0.052, 0.706), '#8e938c', bevel=0.002))
SG = [(-0.044, -0.052, 0.702), (0.044, -0.052, 0.702), (0.044, 0.046, 0.640), (-0.044, 0.046, 0.640)]          # (Cockpit.cs: Glass)
K.add('Panes', pane('SightGlass', SG))
for a, b in ((0, 1), (1, 2), (2, 3), (3, 0)):
    K.add('Bright', tube('GlassRim', [SG[a], SG[b]], 0.0013, '#c4cac6', segs=6))
# ring and bead on the right, for the day the lamp fails
K.add('Metal', tube('RArm', [(0.030, -0.122, 0.745), (0.084, -0.122, 0.752), (0.084, -0.090, 0.752)], 0.0032, ENAMEL, segs=8))
rg = Board(V(0.084, -0.068, 0.752), (1, 0, 0), (0, 1, 0))
for R0 in (0.0205, 0.0085):
    K.add('Metal', tube('Ring', [rg.on(math.cos(t) * R0, math.sin(t) * R0) for t in [2 * math.pi * i / 40 for i in range(41)]], 0.0011, '#17191b', segs=6, cap=False))
for k in range(4):
    K.add('Metal', rg.bar('RSpoke', 0, 0, 0, 0.012, 0.0013, 0.0013, 45 + k * 90, '#17191b', r0=0.0085))
K.add('Metal', tube('Bead', [(0.084, -0.122, 0.655), (0.084, -0.072, 0.655)], [0.0020, 0.0011], '#17191b', segs=8), ico('BeadTip', r=0.0024, sub=2, loc=B((0.084, -0.070, 0.655)), col='#c9b27a', jit=0), tube('BArm', [(0.034, -0.122, 0.655), (0.084, -0.122, 0.655)], 0.0030, ENAMEL, segs=8))

# ───────────── stick and throttle lever (moving parts) ─────────────
st = [tube('Col', [(0, -0.62, 0.36), (0, -0.44, 0.40), (0, -0.375, 0.385)], [0.016, 0.013, 0.013], '#6b7168', segs=14),
      tube('Grip', [(0, -0.392, 0.390), (0, -0.375, 0.386), (0, -0.335, 0.374), (0, -0.300, 0.365)], [0.0185, 0.0220, 0.0205, 0.0175], RUB, segs=18),
      ub('Head', (0.050, 0.030, 0.036), (0, -0.290, 0.362), ENAMEL, bevel=0.008), ub('Trigger', (0.012, 0.030, 0.014), (0, -0.325, 0.395), '#b8322a', bevel=0.003)]
STICK = join('Stick', st, pivot=B((0, -0.62, 0.36)), mat=DARK)
lp = qb.on(-0.030, 0.050, 0.0)
lv = [tube('Arm', [lp, lp + V(0, 0.088, 0.014)], 0.0075, '#a7aca4', segs=12), tube('Knob', [lp + V(-0.026, 0.096, 0.015), lp + V(-0.020, 0.096, 0.015), lp + V(0.020, 0.096, 0.015), lp + V(0.026, 0.096, 0.015)], [0.012, 0.0165, 0.0165, 0.012], '#2a1a12', segs=20)]
LEVER = join('Lever', lv, pivot=B(lp), mat=DARK)

# ───────────── nose and wings: the high-detail fighter itself (crafthd.py), moved so that the pilot's eye is the origin ─────────────
import crafthd
crafthd.OPEN = False
hd = crafthd.b_fighter_hd()


def take(objs, keep):
    """Join pieces of the fighter, shift them into the cockpit's space and drop every face that keep(x, y, z) refuses (craft coordinates)."""
    o = join('Taken', [q for q in objs], mat=HULL)
    bm = bmesh.new()
    bm.from_mesh(o.data)
    dead = []
    for f in bm.faces:
        c = f.calc_center_median()
        if not keep(-c.x, c.z, -c.y):
            dead.append(f)
    bmesh.ops.delete(bm, geom=dead, context='FACES')
    bmesh.ops.translate(bm, vec=Vector(B((-EYE[0], -EYE[1], -EYE[2]))), verts=bm.verts)
    bm.to_mesh(o.data)
    bm.free()
    return o


base = lambda o: o.name.split('.')[0]
OUTER, OUTDARK = ('Fus', 'Wing', 'Fillet', 'GunFair'), ('Cowl', 'Seam', 'Gill', 'Trough', 'NoseGun', 'Gun', 'Pitot', 'Rcs', 'NavBase')
junk = [o.name for o in hd.light + hd.glass + hd.crew] + [o.name for o in hd.body if base(o) not in OUTER] + [o.name for o in hd.dark if base(o) not in OUTDARK]
# the fuselage ahead of the windscreen, the wings and their fairings; nothing the pilot cannot see
K.add('Skin', take([o for o in hd.body if base(o) in OUTER], lambda x, y, z: z > -2.4 and not (abs(x) < 0.95 and z < 1.44 and y > -0.35)))
K.add('SkinDark', take([o for o in hd.dark if base(o) in OUTDARK], lambda x, y, z: z > -2.4 and y > -0.75))
for n_ in junk:
    o = bpy.data.objects.get(n_)
    if o is not None:
        bpy.data.objects.remove(o)

parts = K.parts({'Tub': HULL, 'Metal': DARK, 'Bright': DARK, 'Leather': DARK, 'Skin': HULL, 'SkinDark': DARK, 'Glow': GLOW, 'Panes': GLASS}) + [STICK, LEVER]
print('[cockpit] tris=%d' % tris(parts))
if EXPORT:
    export_model('B_Cockpit', parts, OUT, ao_strength=0.74, ao_dist=0.16, ao_ground=False, ao_samples=36)
show = [o for o in parts if not o.name.startswith('Panes')]
VIEWS = [('', 0, 0, 63), ('_left', -48, -10, 63), ('_right', 46, -12, 63), ('_down', 0, -30, 63), ('_guns', 0, -14, 30)]
pick = [a_[6:].split(',') for a_ in ARGS if a_.startswith('views=')]
for nm, yaw, pitch, fv in VIEWS:
    if pick and nm.strip('_') not in pick[0]:
        continue
    eye_view(os.path.join(PREV, 'B_Cockpit%s.png' % nm), show, fov=fv, yaw=yaw, pitch=pitch, bg=(0.05, 0.07, 0.13), light=(0.3, 0.45, 0.8))
for o in parts:
    o.hide_render = True

# ───────────── shield generator (unit dome: radius 1, foot at z = 0) ─────────────
R = PAL['R']
seed(31)
gh = [lathe('Foot', [(1.34, 0), (1.34, 0.10), (1.20, 0.20), (1.08, 0.22), (1.05, 0.34)], segs=28, col=R['hull2']),
      lathe('Collar', [(1.05, 0.34), (1.12, 0.38), (1.12, 0.50), (1.02, 0.54)], segs=28, col=R['sup'], cap=False)]
gd, gl = [], []
prof = [(math.cos(a) * 0.98, 0.54 + math.sin(a) * 0.80) for a in [math.radians(x) for x in (0, 12, 25, 38, 51, 64, 76)]]
gh.append(lathe('Dome', prof + [(0.0, 1.345)], segs=28, col='#7d838a'))
for i in range(8):
    a = 2 * math.pi * i / 8
    pts = [(math.cos(a) * math.cos(math.radians(e)) * 1.02, math.sin(a) * math.cos(math.radians(e)) * 1.02, 0.54 + math.sin(math.radians(e)) * 0.84) for e in (0, 15, 30, 45, 60, 74)]
    gd.append(sweep('Rib', pts, 0.045, segs=6, col=R['dark']))
    # emitter pylons standing round the foot
    if i % 2 == 0:
        b = a + math.pi / 8
        c, s_ = math.cos(b), math.sin(b)
        gd.append(sweep('Pylon', [(c * 1.20, s_ * 1.20, 0.10), (c * 1.42, s_ * 1.42, 0.80), (c * 1.30, s_ * 1.30, 1.18)], [0.085, 0.065, 0.045], segs=8, col=R['steel']))
        gl.append(ico('Tip', r=0.10, sub=2, loc=(c * 1.29, s_ * 1.29, 1.24), col=R['glow'], emit=1.0, jit=0))
for i in range(8):
    a0 = 2 * math.pi * (i + 0.16) / 8
    pts = [(math.cos(a0 + 2 * math.pi * 0.68 / 8 * k / 4) * 1.135, math.sin(a0 + 2 * math.pi * 0.68 / 8 * k / 4) * 1.135, 0.44) for k in range(5)]
    gl.append(sweep('Band', pts, 0.032, segs=5, col=R['glow'], emit=1.0, jit=0))
    a1 = 2 * math.pi * (i + 0.5) / 8
    for e in (22, 46):
        gl.append(ico('Cell', r=0.075, sub=1, squash=(1, 1, 1), loc=(math.cos(a1) * math.cos(math.radians(e)) * 0.97, math.sin(a1) * math.cos(math.radians(e)) * 0.97, 0.54 + math.sin(math.radians(e)) * 0.79), col=R['glow2'], emit=1.0, jit=0))
gd.append(lathe('Crown', [(0.22, 1.30), (0.26, 1.36), (0.20, 1.46), (0.07, 1.50), (0.05, 1.78), (0, 1.80)], segs=16, col=R['dark']))
gl.append(ico('Star', r=0.085, sub=2, loc=(0, 0, 1.84), col=R['glow2'], emit=1.0, jit=0))
gp = [join('Hull', gh, mat=HULL), join('Dark', gd, mat=DARK), join('Lights', gl, mat=GLOW)]
if EXPORT:
    export_model('R_ShieldGen', gp, OUT, ao_strength=0.6, ao_dist=0.6, ao_ground=True, ao_samples=24)
beauty(os.path.join(PREV, 'R_ShieldGen.png'), gp, view=(0.6, -0.7, 0.45), res=(700, 560), bg=(0.05, 0.06, 0.09), fit=1.0)
print('[gen] tris=%d' % tris(gp))
