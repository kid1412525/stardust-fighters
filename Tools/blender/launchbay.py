# The flagship's launch bay: a carrier's hangar deck with a catapult running out through the ship's side.
# Run: Blender -b --python Tools/blender/launchbay.py -- [noexport] [views=lane,seat,…]
#
# Looked at for this: the sideways hangar catapults of USS Hornet and Yorktown (F6Fs, 1942-44), the hangars of Katsuragi, Argus and Bon Homme Richard:
# deep cross girders with rows of lightening holes, a ceiling gridded with stiffeners, lamps on rods, a dark deck that mirrors them, ribbed sides hung with gear.
#
# Bay space (metres): x right, y up, z outward. Origin = where the fighter's own origin passes the mouth. The bay lies at z < 0.
# The game (LaunchBay.cs) repeats the parts: Cell* every 8 m, Pillar* every 16 m, Mouth* and Back* once, Cradle* under the fighter, the rest along the sides.
# Each part is modelled round its own origin; in the file they stand far apart so that none shades another.
import sys, os, math, random
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from interiorkit import *
import bmesh

ROOT = os.path.normpath(os.path.join(HERE, '..', '..'))
OUT = os.path.join(ROOT, 'Assets', 'Resources', 'Models')
PREV = os.path.join(HERE, '_preview')
ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
EXPORT = 'noexport' not in ARGS
reset()
random.seed(11)

DECK, GIRD, SLAB, LANE, SIDE, FR, CELLS = -2.4, 6.2, 8.0, 10.5, 27.0, 8.0, 14
OPENW, OPENH, OPENR = 14.5, 5.3, 2.2
PALE, PALE2, CEIL, DADO, DECKC, STEELC, DARKC = '#a4abac', '#8d9597', '#6d7579', '#39454f', '#363b3f', '#7f868c', '#1d2023'
YEL, BLK, LINE, RED, LAG, OCH = '#d8a21e', '#17181a', '#d3d4cd', '#a32c20', '#c9c5b8', '#94763a'


def quadgrid(name, o, u, v, nu, nv, col, jit=0.02, emit=0.0):
    """Flat sheet from corner o, edges u and v, split so that baked shade has somewhere to live; seen from the side u × v points to."""
    o, u, v = V(o), V(u), V(v)
    bm = bmesh.new()
    g = [[bm.verts.new(B(o + u * (i / nu) + v * (j / nv))) for j in range(nv + 1)] for i in range(nu + 1)]
    for i in range(nu):
        for j in range(nv):
            bm.faces.new((g[i][j], g[i + 1][j], g[i + 1][j + 1], g[i][j + 1]))
    ob = finish(bm, name, col=col, jit=jit, emit=emit)
    n = Vector(B(u.cross(v))).normalized()
    if ob.data.polygons and ob.data.polygons[0].normal.dot(n) < 0:
        ob.data.flip_normals()
    return ob


def perf(name, o, u, v, n, r, t, col, seg=4, jit=0.03):
    """A web plate with a row of round holes: corner o, long edge u, height v, n holes of radius r, thickness t (centred on the sheet)."""
    o, u, v = V(o), V(u), V(v)
    un, vn = u.normalized(), v.normalized()
    w, h = u.length / n, v.length
    nn = un.cross(vn).normalized() * (t * 0.5)
    bm = bmesh.new()
    for c in range(n):
        ce = o + un * (w * (c + 0.5)) + vn * (h * 0.5)
        out = []
        for (a, b) in (((-1, -1), (1, -1)), ((1, -1), (1, 1)), ((1, 1), (-1, 1)), ((-1, 1), (-1, -1))):
            for k in range(seg):
                s = k / seg
                out.append(((a[0] + (b[0] - a[0]) * s) * w * 0.5, (a[1] + (b[1] - a[1]) * s) * h * 0.5))
        m = len(out)
        rows = []
        for side in (1, -1):
            of = [bm.verts.new(B(ce + un * x + vn * y + nn * side)) for x, y in out]
            inn = []
            for x, y in out:
                d = math.hypot(x, y)
                inn.append(bm.verts.new(B(ce + un * (x / d * r) + vn * (y / d * r) + nn * side)))
            rows.append((of, inn))
            for i in range(m):
                j = (i + 1) % m
                bm.faces.new((of[i], of[j], inn[j], inn[i]) if side > 0 else (of[j], of[i], inn[i], inn[j]))
        a, b = rows[0][1], rows[1][1]
        for i in range(m):
            j = (i + 1) % m
            bm.faces.new((a[i], a[j], b[j], b[i]))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4)
    return finish(bm, name, col=col, jit=jit)


def lathe_y(name, at, prof, col, segs=14, emit=0.0, jit=0.02):
    """Surface of revolution about the vertical through `at`: prof = [(radius, y)]."""
    bm = bmesh.new()
    rings = []
    x, y0, z = at
    for rad, y in prof:
        if rad <= 1e-6:
            rings.append([bm.verts.new(B((x, y0 + y, z)))])
        else:
            rings.append([bm.verts.new(B((x + rad * math.cos(2 * math.pi * i / segs), y0 + y, z + rad * math.sin(2 * math.pi * i / segs)))) for i in range(segs)])
    for p, q in zip(rings[:-1], rings[1:]):
        for i in range(segs):
            j = (i + 1) % segs
            if len(p) == 1 and len(q) == 1:
                continue
            if len(p) == 1:
                bm.faces.new((p[0], q[i], q[j]))
            elif len(q) == 1:
                bm.faces.new((p[i], p[j], q[0]))
            else:
                bm.faces.new((p[i], p[j], q[j], q[i]))
    return finish(bm, name, col=col, emit=emit, jit=jit)


def wheel(name, at, r, w, col, axis=(1, 0, 0), hub=STEELC, segs=20):
    a = V(axis).normalized() * (w * 0.5)
    c = V(at)
    return [tube(name, [c - a, c - a * 0.8, c + a * 0.8, c + a], [r * 0.90, r, r, r * 0.90], col, segs=segs), tube('Hub', [c - a * 1.08, c + a * 1.08], r * 0.46, hub, segs=12)]


def chevrons(k, group, o, u, v, n, c0=YEL, c1=BLK, slant=0.9, lift=0.005):
    """Hazard stripes on a strip: corner o, along u, width v; n pairs."""
    o, u, v = V(o), V(u), V(v)
    nn = u.normalized().cross(v.normalized()) * lift
    k.add(group, quadgrid('Hz', o + nn, u, v, max(1, n), 1, c0, jit=0.03))
    w = u.length / n
    un = u.normalized()
    for i in range(n):
        a = o + un * (w * i) + nn * 2.4
        sl = un * min(v.length * slant, w * 0.5)
        k.add(group, slabq('Hz', [a, a + un * (w * 0.5), a + un * (w * 0.5) + sl * 0.98 + v, a + sl * 0.98 + v], 0.002, c1, jit=0.02))


def hoop(name, pts, r, col, segs=10):
    """Tube along a path that lies in a plane z = const: its cross-section keeps the bay's own axis, so it cannot twist where the path starts to bend."""
    P = [V(p) for p in pts]
    bm = bmesh.new()
    rings = []
    for i, p in enumerate(P):
        a, b = P[max(0, i - 1)], P[min(len(P) - 1, i + 1)]
        t = (b - a).normalized()
        n = V(t.y, -t.x, 0)
        k = 1.0
        if 0 < i < len(P) - 1:
            k = 1.0 / max(0.5, (p - a).normalized().dot(t))
        rings.append([bm.verts.new(B(p + n * (math.cos(2 * math.pi * j / segs) * r * k) + V(0, 0, math.sin(2 * math.pi * j / segs) * r))) for j in range(segs)])
    for p, q in zip(rings[:-1], rings[1:]):
        for j in range(segs):
            bm.faces.new((p[j], p[(j + 1) % segs], q[(j + 1) % segs], q[j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return finish(bm, name, col=col, jit=0.0, smooth=True)


PARTS = []
SLOT = [0]


class Part(Kit):
    """One group of joined meshes with a common origin; `done` moves it to a place of its own in the file and names its pieces."""
    def done(self, name, tags):
        obs = []
        slot = V(400.0 * SLOT[0], 0, 0)
        SLOT[0] += 1
        for g, tag in tags.items():
            if not self.g.get(g):
                continue
            nm = name + ('' if g == 'Paint' else g)
            ob = join(nm, self.g[g], mat=tag)
            ob.location = Vector(B(slot))                 # the vertices stay relative to the part's own origin
            PARTS.append(ob)
            obs.append(ob)
        return obs


# ───────────── one frame space of the hangar: the frame stands at z = 0, the lamps hang at z = -4 ─────────────
C = Part()
C.add('Deck', quadgrid('Floor', (-SIDE, DECK, -4), (0, 0, FR), (SIDE * 2, 0, 0), 8, 54, DECKC, jit=0.05))
# catapult track: a sunk strip, two rails on chairs, the slot with its towing chain
C.add('Metal', ub('Bed', (3.3, 0.03, FR), (0, DECK + 0.004, 0), '#24282b', jit=0))
for s in (-1, 1):
    C.add('Metal', ub('Rail', (0.20, 0.15, FR), (1.25 * s, DECK + 0.085, 0), '#9aa0a5', bevel=0.02, jit=0),
          ub('Foot', (0.46, 0.04, FR), (1.25 * s, DECK + 0.03, 0), '#5b6167', jit=0),
          ub('Lip', (0.09, 0.07, FR), (0.24 * s, DECK + 0.045, 0), '#8c9297', jit=0),
          ub('Edge', (0.10, 0.05, FR), (1.66 * s, DECK + 0.03, 0), '#767c82', jit=0))
    for i in range(8):
        C.add('Metal', ub('Chair', (0.60, 0.05, 0.22), (1.25 * s, DECK + 0.045, -3.5 + i), '#4b5157', bevel=0.01))
        for q in (-0.22, 0.22):
            C.add('Metal', lathe_y('Bolt', (1.25 * s + q, DECK + 0.07, -3.5 + i), [(0.035, 0), (0.035, 0.03), (0, 0.03)], '#a4a9ad', segs=6))
    # guide lamps along both sides of the track
    for i in range(4):
        z = -3.0 + 2.0 * i
        C.add('Metal', lathe_y('Well', (2.15 * s, DECK, z), [(0.21, 0), (0.21, 0.02), (0.17, 0.055), (0.125, 0.055), (0.125, 0.03)], '#878d92', segs=16))
        C.add('Guide', lathe_y('Lens', (2.15 * s, DECK, z), [(0.125, 0.030), (0.085, 0.062), (0, 0.072)], '#bfe6ff', segs=16, emit=1.0))
    # lane edge: a white line, hazard stripes outside it
    C.add('Lines', quadgrid('Line', (9.05 * s - 0.09, DECK + 0.006, -4), (0, 0, FR), (0.18, 0, 0), 4, 1, LINE, jit=0.05))
    chevrons(C, 'Lines', (9.42 * s - 0.20, DECK + 0.006, -4), (0, 0, FR), (0.40, 0, 0), 8)
    for i in range(2):                                          # broken guide lines for the parked machines
        C.add('Lines', quadgrid('Dash', (17.0 * s - 0.06, DECK + 0.006, -3.4 + 4 * i), (0, 0, 2.2), (0.12, 0, 0), 2, 1, '#b9bbb4', jit=0.06))
for i in range(-9, 10):                                          # lashing points let into the deck
    x = i * 2.8
    if abs(x) < 2.6:
        continue
    for z in (-2.7, 0.0, 2.7):
        C.add('Metal', lathe_y('Eye', (x, DECK, z), [(0.115, 0.004), (0.10, 0.010), (0, 0.010)], '#141618', segs=12), ub('Bar', (0.20, 0.012, 0.028), (x, DECK + 0.014, z), '#8b9095', rot=(0, 45, 0), jit=0))
# ceiling: slab, stiffeners fore and aft, two shallow beams, the deep girder with its row of holes
C.add('Paint', quadgrid('Slab', (-SIDE, SLAB, -4), (SIDE * 2, 0, 0), (0, 0, FR), 54, 8, CEIL, jit=0.04))
NH = 30
for i in range(NH + 1):
    x = -SIDE + SIDE * 2 / NH * i
    if abs(x) > SIDE - 0.3:
        continue
    C.add('Paint', ub('LongW', (0.03, 0.30, FR), (x, SLAB - 0.15, 0), PALE2, jit=0.05), ub('LongF', (0.17, 0.03, FR), (x, SLAB - 0.31, 0), PALE2, jit=0.05))
for z in (-2.0, 2.0):
    C.add('Paint', ub('BeamW', (SIDE * 2, 0.62, 0.05), (0, SLAB - 0.31, z), PALE2, jit=0.04), ub('BeamF', (SIDE * 2, 0.05, 0.26), (0, SLAB - 0.64, z), PALE2, jit=0.04))
C.add('Paint', perf('Girder', (-SIDE, GIRD, 0), (SIDE * 2, 0, 0), (0, SLAB - GIRD, 0), NH, 0.47, 0.06, PALE),
      ub('GirdF', (SIDE * 2, 0.08, 0.52), (0, GIRD, 0), PALE, bevel=0.015), ub('GirdT', (SIDE * 2, 0.06, 0.40), (0, SLAB - 0.03, 0), PALE))
for i in range(0, NH + 1, 2):                                    # web stiffeners between the holes
    x = -SIDE + SIDE * 2 / NH * i
    for q in (-1, 1):
        C.add('Paint', ub('Stiff', (0.05, SLAB - GIRD - 0.1, 0.17), (x, (SLAB + GIRD) / 2, q * 0.12), PALE, jit=0.03))
# pipes and ducts threaded through the holes
hx = lambda i: -SIDE + SIDE * 2 / NH * (i + 0.5)
hy = (SLAB + GIRD) / 2
for (i, r, col, dy) in ((4, 0.30, '#8a9194', 0.02), (6, 0.10, RED, 0.12), (6, 0.07, OCH, -0.18), (8, 0.20, LAG, 0.0), (9, 0.09, '#4d6c86', 0.10), (9, 0.05, STEELC, -0.16), (9, 0.05, STEELC, -0.03), (12, 0.12, LAG, -0.05),
                        (17, 0.08, OCH, 0.12), (17, 0.12, '#5d6b61', -0.14), (20, 0.34, '#8a9194', 0.0), (21, 0.10, RED, -0.14), (21, 0.13, LAG, 0.16), (23, 0.22, LAG, 0.0), (24, 0.06, '#4d6c86', 0.14), (24, 0.06, STEELC, -0.02), (24, 0.06, STEELC, -0.16), (26, 0.16, '#5d6b61', 0.0)):
    C.add('Paint', tube('Pipe', [(hx(i), hy + dy, -4), (hx(i), hy + dy, 4)], r, col, segs=10 if r < 0.15 else 14))
    for z in (-2.9, 2.9):
        C.add('Metal', tube('Joint', [(hx(i), hy + dy, z - 0.05), (hx(i), hy + dy, z + 0.05)], r * 1.28 + 0.01, '#6d7378', segs=12))
for i in (2, 13, 16, 27):                                        # cable trays under the stiffeners
    x = hx(i)
    C.add('Metal', ub('Tray', (0.62, 0.03, FR), (x, GIRD + 0.62, 0), '#555b60'), ub('TrayS', (0.03, 0.12, FR), (x - 0.31, GIRD + 0.67, 0), '#555b60'), ub('TrayS', (0.03, 0.12, FR), (x + 0.31, GIRD + 0.67, 0), '#555b60'))
    for q in range(5):
        C.add('Metal', tube('Cable', [(x - 0.24 + q * 0.12, GIRD + 0.675, -4), (x - 0.24 + q * 0.12 + random.uniform(-0.03, 0.03), GIRD + 0.675, 0), (x - 0.24 + q * 0.12, GIRD + 0.675, 4)], 0.042, random.choice(['#1b1c1f', '#26282c', '#3a2320', '#1b1c1f']), segs=6))
# lamps on rods: two over the lane, two over the parked machines
for x, big in ((-18.0, 1), (-5.2, 0), (5.2, 0), (18.0, 1)):
    y = GIRD - 0.56
    C.add('Metal', tube('Rod', [(x, SLAB, -4), (x, y + 0.30, -4)], 0.030, '#50565b', segs=6),
          lathe_y('Shade', (x, y, -4), [(0.05, 0.42), (0.11, 0.40), (0.13, 0.26), (0.30, 0.14), (0.47, 0.0), (0.455, 0.0), (0.28, 0.12), (0.0, 0.16)], '#5f676b', segs=22),
          lathe_y('Cage', (x, y, -4), [(0.36, 0.005), (0.375, -0.012), (0.36, -0.03), (0.345, -0.012), (0.36, 0.005)], '#7c8388', segs=22))
    C.add('Warm' if big else 'Cool', lathe_y('Bulb', (x, y, -4), [(0.33, 0.035), (0.30, -0.02), (0.18, -0.075), (0, -0.095)], '#ffffff', segs=20, emit=1.0))
# sides: plating with a dark dado, the ribs with holes, lighter stiffeners, stringers, pipes
for s in (-1, 1):
    X = SIDE * s
    f = lambda y0, y1, col, nv: quadgrid('Side', (X, y0, -4 * s), (0, 0, FR * s), (0, y1 - y0, 0), 8, nv, col, jit=0.03)
    C.add('Paint', f(DECK, DECK + 1.75, DADO, 3), f(DECK + 1.75, SLAB, PALE2, 9))
    C.add('Lines', quadgrid('Band', (X - 0.012 * s, DECK + 1.75, -4 * s), (0, 0, FR * s), (0, 0.10, 0), 4, 1, '#c9a43a', jit=0.03))
    C.add('Paint', perf('Rib', (X - 0.95 * s, DECK, 0), (0, GIRD - DECK, 0), (0.95 * s, 0, 0), 7, 0.30, 0.05, PALE), ub('RibF', (0.06, GIRD - DECK, 0.36), (X - 0.97 * s, (GIRD + DECK) / 2, 0), PALE, bevel=0.012))
    C.add('Paint', slabq('Knee', [(X - 0.95 * s, GIRD, 0.03), (X - 2.9 * s, GIRD, 0.03), (X - 0.95 * s, GIRD - 1.9, 0.03)] if s > 0 else [(X - 0.95 * s, GIRD, 0.03), (X - 0.95 * s, GIRD - 1.9, 0.03), (X - 2.9 * s, GIRD, 0.03)], 0.06, PALE),
          ub('KneeF', (2.75, 0.05, 0.30), (X - 1.93 * s, GIRD - 0.95, 0), PALE, rot=(0, 0, 44.3 * s)))
    for z in (-2.67, -1.33, 1.33, 2.67):
        C.add('Paint', ub('StW', (0.24, SLAB - DECK, 0.035), (X - 0.12 * s, (SLAB + DECK) / 2, z), PALE2, jit=0.04), ub('StF', (0.03, SLAB - DECK, 0.13), (X - 0.25 * s, (SLAB + DECK) / 2, z), PALE2, jit=0.04))
    for y in (0.9, 3.4):
        C.add('Paint', ub('Str', (0.34, 0.04, FR), (X - 0.17 * s, y, 0), PALE2, jit=0.04), ub('StrF', (0.03, 0.15, FR), (X - 0.35 * s, y, 0), PALE2, jit=0.04))
    for (y, r, col) in ((4.35, 0.075, RED), (4.62, 0.055, OCH), (4.95, 0.13, LAG), (5.36, 0.09, '#4d6c86'), (5.62, 0.045, STEELC), (5.76, 0.045, STEELC)):
        C.add('Paint', tube('WPipe', [(X - 0.52 * s, y, -4), (X - 0.52 * s, y, 4)], r, col, segs=10))
        for z in (-2.0, 2.0):
            C.add('Metal', tube('Clip', [(X - 0.52 * s, y, z - 0.03), (X - 0.52 * s, y, z + 0.03)], r * 1.25 + 0.012, '#62686d', segs=10))
    for z in (-2.0, 2.0):
        C.add('Metal', ub('Hang', (0.05, 1.75, 0.06), (X - 0.40 * s, 5.05, z), '#62686d'))
    # a caged lamp on every bay of the side
    C.add('Metal', ub('LampB', (0.10, 0.34, 0.24), (X - 0.30 * s, 2.75, -2.0), '#6f767b', bevel=0.02))
    C.add('Warm', ub('LampG', (0.12, 0.22, 0.14), (X - 0.40 * s, 2.75, -2.0), '#ffffff', bevel=0.03, emit=1.0))
C.done('Cell', dict(Paint=HULL, Deck=HULL, Lines=HULL, Metal=DARK, Cool=GLOW, Warm=GLOW, Guide=GLOW))

# ───────────── pillar at the edge of the lane (right side; the left one is the same turned round) ─────────────
P = Part()
h = GIRD - DECK
P.add('Paint', perf('Web', (0, DECK + 1.7, -0.30), (0, h - 1.7, 0), (0, 0, 0.60), 5, 0.17, 0.05, PALE), ub('WebL', (0.05, 1.7, 0.60), (0, DECK + 0.85, 0), PALE))
for q in (-1, 1):
    P.add('Paint', ub('Fl', (0.56, h, 0.06), (0, DECK + h / 2, 0.31 * q), PALE, bevel=0.012))
    for k in range(5):                                           # hazard bands at the foot
        P.add('Lines', ub('Bnd', (0.575, 0.26, 0.075), (0, DECK + 0.34 + 0.26 * k, 0.31 * q), YEL if k % 2 == 0 else BLK, jit=0.02))
    P.add('Paint', slabq('HeadG', [(-0.26, GIRD, 0.36 * q), (0.26, GIRD, 0.36 * q), (0.10, GIRD - 0.85, 0.36 * q), (-0.10, GIRD - 0.85, 0.36 * q)], 0.03, PALE))
P.add('Metal', ub('Base', (1.05, 0.07, 1.05), (0, DECK + 0.035, 0), '#5b6167', bevel=0.015))
for a in (-1, 1):
    for b in (-1, 1):
        P.add('Metal', lathe_y('Nut', (0.42 * a, DECK + 0.07, 0.42 * b), [(0.055, 0), (0.055, 0.06), (0.03, 0.065), (0.03, 0.10), (0, 0.10)], '#9a9fa4', segs=6))
# a strip light let into the side that faces the lane, in its own housing
P.add('Metal', ub('StripB', (0.10, 4.5, 0.30), (-0.33, 1.55, 0), '#4a5056', bevel=0.02), ub('StripE', (0.14, 0.10, 0.34), (-0.34, 3.83, 0), '#6c7277', bevel=0.02), ub('StripE', (0.14, 0.10, 0.34), (-0.34, -0.73, 0), '#6c7277', bevel=0.02))
P.add('Cool', ub('Strip', (0.05, 4.3, 0.13), (-0.385, 1.55, 0), '#ffffff', bevel=0.02, emit=1.0))
for q in (-1, 1):
    P.add('Metal', tube('Cond', [(0.20 * q, DECK + 0.1, -0.37), (0.20 * q, GIRD, -0.37)], 0.035, '#53595e', segs=8))
P.add('Metal', ub('Box', (0.34, 0.46, 0.16), (0, 0.10, -0.42), '#5d6469', bevel=0.02), ub('BoxD', (0.26, 0.10, 0.02), (0, 0.19, -0.505), '#c9ccc6'))
P.done('Pillar', dict(Paint=HULL, Lines=HULL, Metal=DARK, Cool=GLOW))

# numbers for the pillars, black on a white plate, read by someone looking toward the mouth
for n in range(1, 8):
    k = Part()
    bd = Board((0, 3.2, -0.355), (1, 0, 0), (0, 1, 0))
    k.add('Paint', bd.rect('Plate', 0, 0, 0.62, 0.62, 0.0, 0.02, '#dcdcd4', rad=0.05), text(bd, '%d' % n, 0, 0.0, 0.022, 0.50, '#15171a'))
    k.done('No%d' % n, dict(Paint=HULL))

# ───────────── the mouth ─────────────
M_ = Part()


def outline(w, h, r, n=8):
    """Opening seen from inside: up the right side, over the top, down the left."""
    pts = [(w, DECK)]
    for (cx, cy, a0) in ((w - r, h - r, 0), (-w + r, h - r, 90)):
        for k in range(n + 1):
            a = math.radians(a0 + 90 * k / n)
            pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    pts.append((-w, DECK))
    return pts


rim = outline(OPENW, OPENH, OPENR)
T0, T1 = -1.3, 0.0
# wall round the opening: a fan of quads from the rim to the box of the hall
def onbox(p):
    if p[1] >= OPENH - OPENR + 1e-6:
        cx, cy = 0.0, OPENH - OPENR
        dx, dy = p[0] - cx * 0, p[1] - DECK
        s = min(SIDE / max(1e-6, abs(p[0])), (SLAB - DECK) / max(1e-6, p[1] - DECK))
        return (p[0] * s, DECK + (p[1] - DECK) * s)
    return (math.copysign(SIDE, p[0]), p[1])


bm = bmesh.new()
for a, b in zip(rim[:-1], rim[1:]):
    qa, qb = onbox(a), onbox(b)
    pts = [a, qa, qb, b]
    if abs(qa[0]) > SIDE - 1e-3 and abs(qb[1] - SLAB) < 1e-3 and abs(qb[0]) < SIDE - 1e-3:
        pts = [a, qa, (math.copysign(SIDE, qa[0]), SLAB), qb, b]
    if abs(qb[0]) > SIDE - 1e-3 and abs(qa[1] - SLAB) < 1e-3 and abs(qa[0]) < SIDE - 1e-3:
        pts = [a, qa, (math.copysign(SIDE, qb[0]), SLAB), qb, b]
    cl = []
    for p in pts:
        if not cl or (abs(p[0] - cl[-1][0]) + abs(p[1] - cl[-1][1])) > 1e-4:
            cl.append(p)
    if len(cl) > 2:
        bm.faces.new([bm.verts.new(B((p[0], p[1], T0))) for p in cl])
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4)
wall = finish(bm, 'Front', col=PALE2, jit=0.02)
if wall.data.polygons[0].normal.dot(Vector(B((0, 0, -1)))) < 0:
    wall.data.flip_normals()
M_.add('Paint', wall)
# the reveal, painted with hazard stripes; a heavy rolled frame on the inside edge, a second outside
L = 0.0
for a, b in zip(rim[:-1], rim[1:]):
    d = math.hypot(b[0] - a[0], b[1] - a[1])
    n = max(1, int(round(d / 0.75)))
    for k in range(n):
        p = (a[0] + (b[0] - a[0]) * k / n, a[1] + (b[1] - a[1]) * k / n)
        q = (a[0] + (b[0] - a[0]) * (k + 1) / n, a[1] + (b[1] - a[1]) * (k + 1) / n)
        M_.add('Lines', slabq('Rev', [(p[0], p[1], T0), (q[0], q[1], T0), (q[0], q[1], T1 + 0.4), (p[0], p[1], T1 + 0.4)], -0.05, YEL if int(L / 0.75 + 0.01) % 2 == 0 else BLK, jit=0.02))
        L += d / n
fr = outline(OPENW + 0.12, OPENH + 0.12, OPENR + 0.1)
M_.add('Metal', hoop('Frame', [(x, y, T0 - 0.05) for x, y in fr], 0.26, '#6f767c', segs=12))
M_.add('Metal', hoop('Frame2', [(x, y, T1 + 0.45) for x, y in fr], 0.20, '#6f767c', segs=12))
# bolts round the frame
L, nextb = 0.0, 0.5
fr2 = outline(OPENW + 0.66, OPENH + 0.62, OPENR + 0.5)
for a, b in zip(fr2[:-1], fr2[1:]):
    d = math.hypot(b[0] - a[0], b[1] - a[1])
    while L + d >= nextb:
        t = (nextb - L) / d
        x, y = a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t
        M_.add('Metal', tube('Bolt', [(x, y, T0), (x, y, T0 - 0.09)], 0.075, '#8d9398', segs=6))
        nextb += 0.8
    L += d
# signal lamps round the opening (red while the catapult is held, green to go)
L, nextb = 0.0, 1.1
fr3 = outline(OPENW + 1.25, OPENH + 1.02, OPENR + 1.0)
for a, b in zip(fr3[:-1], fr3[1:]):
    d = math.hypot(b[0] - a[0], b[1] - a[1])
    while L + d >= nextb:
        t = (nextb - L) / d
        x, y = a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t
        M_.add('Metal', tube('SigB', [(x, y, T0), (x, y, T0 - 0.14)], 0.24, '#4d5358', segs=16))
        M_.add('Signal', tube('Sig', [(x, y, T0 - 0.10), (x, y, T0 - 0.20), (x, y, T0 - 0.235)], [0.165, 0.15, 0.05], '#ffffff', segs=16, emit=1.0))
        nextb += 2.35
    L += d
# beam over the opening
M_.add('Paint', ub('Lintel', (30.0, 0.34, 0.30), (0, 6.95, T0 - 0.12), PALE, bevel=0.03))
# the armoured doors, slid back to both sides
for s in (-1, 1):
    cx = 20.6 * s
    M_.add('Paint', ub('Door', (9.8, 8.2, 0.42), (cx, DECK + 4.15, T0 - 0.75), '#59646d', bevel=0.05))
    for y in (DECK + 0.9, DECK + 4.1, DECK + 7.4):
        M_.add('Paint', ub('DRib', (9.6, 0.30, 0.22), (cx, y, T0 - 1.05), '#66717a', bevel=0.03))
    for x in (-4.5, -1.5, 1.5, 4.5):
        M_.add('Paint', ub('DRibV', (0.30, 8.0, 0.18), (cx + x, DECK + 4.15, T0 - 1.03), '#66717a', bevel=0.03))
    for k in range(3):
        a0, a1 = cx - 4.5 + 3 * k, cx - 1.5 + 3 * k
        M_.add('Paint', tube('Br', [(a0, DECK + 1.0, T0 - 1.0), (a1, DECK + 4.0, T0 - 1.0)], 0.08, '#66717a', segs=6), tube('Br', [(a1, DECK + 4.2, T0 - 1.0), (a0, DECK + 7.3, T0 - 1.0)], 0.08, '#66717a', segs=6))
    chevrons(M_, 'Lines', (cx - 4.9 * s - (0.0 if s > 0 else 0.55), DECK + 0.1, T0 - 0.975), (0, 8.1, 0), (0.55, 0, 0), 9)
    M_.add('Metal', ub('Track', (12.4, 0.28, 0.5), (cx, DECK + 8.5, T0 - 0.75), '#5d646a', bevel=0.03))
    for x in (-3.6, 3.6):
        M_.add('Metal', *wheel('DW', (cx + x, DECK + 8.52, T0 - 1.03), 0.24, 0.12, '#33373b', axis=(0, 0, 1)))
# the catapult runs on for five metres outside, with buffers for the cradle
M_.add('Deck', quadgrid('Sill', (-OPENW, DECK, T0 - 0.2), (0, 0, 1.6), (OPENW * 2, 0, 0), 2, 28, DECKC, jit=0.05))
M_.add('Metal', ub('Spur', (5.4, 0.55, 5.2), (0, DECK - 0.29, 3.0), '#4c5359', bevel=0.05), ub('SpurT', (5.0, 0.03, 5.0), (0, DECK + 0.004, 3.0), '#2b2f33'))
for s in (-1, 1):
    M_.add('Metal', ub('Rail', (0.20, 0.15, 6.6), (1.25 * s, DECK + 0.085, 2.1), '#9aa0a5', bevel=0.02, jit=0), ub('Lip', (0.09, 0.07, 6.6), (0.24 * s, DECK + 0.045, 2.1), '#8c9297', jit=0),
           ub('Buf', (0.62, 0.62, 0.5), (1.25 * s, DECK + 0.32, 5.2), '#5b6167', bevel=0.05), tube('Ram', [(1.25 * s, DECK + 0.40, 5.0), (1.25 * s, DECK + 0.40, 4.0)], 0.13, '#b4b9bd', segs=14), tube('Pad', [(1.25 * s, DECK + 0.40, 4.02), (1.25 * s, DECK + 0.40, 3.86)], 0.22, BLK, segs=14))
    chevrons(M_, 'Lines', (2.44 * s - 0.17, DECK + 0.03, 0.5), (0, 0, 5.0), (0.34, 0, 0), 6)
    for i in range(3):
        M_.add('Metal', lathe_y('Well', (1.95 * s, DECK, 1.2 + 1.8 * i), [(0.21, 0), (0.21, 0.02), (0.17, 0.055), (0.125, 0.055), (0.125, 0.03)], '#878d92', segs=16))
        M_.add('Guide', lathe_y('Lens', (1.95 * s, DECK, 1.2 + 1.8 * i), [(0.125, 0.030), (0.085, 0.062), (0, 0.072)], '#bfe6ff', segs=16, emit=1.0))
M_.done('Mouth', dict(Paint=HULL, Deck=HULL, Lines=HULL, Metal=DARK, Signal=GLOW, Guide=GLOW))

# ───────────── signal bridge: the number of the catapult between two groups of lamps, hung under a girder ─────────────
S_ = Part()
bd = Board((0, 5.45, -0.16), (1, 0, 0), (0, 1, 0))
S_.add('Metal', bd.rect('Name', 0, 0, 5.3, 0.92, -0.30, 0.0, '#14171a', bevel=0.02), bd.rect('NameR', 0, 0, 5.5, 1.10, -0.28, -0.06, '#6a7076', bevel=0.02))
S_.add('Name', text(bd, '第一発進口', 0, 0.0, 0.006, 0.74, '#ffffff', emit=1.0, thick=0.02))
for s in (-1, 1):
    S_.add('Metal', ub('Arm', (0.12, 0.75, 0.12), (2.3 * s, 6.15, 0), '#6a7076'), ub('Arm', (0.12, 0.75, 0.12), (4.5 * s, 6.15, 0), '#6a7076'))
    S_.add('Metal', bd.rect('Panel', 4.35 * s, 0, 2.75, 1.02, -0.26, -0.02, '#1b1e21', bevel=0.03))
    for q in range(3):
        x = (3.50 + 0.85 * q) * s
        S_.add('Metal', bd.disc('Hood', x, 0, -0.02, [(0.38, 0), (0.38, 0.30), (0.345, 0.30), (0.345, 0.02)], '#3a3f44', segs=26, cap=False))
        S_.add('Signal', bd.disc('Lamp', x, 0, 0.0, [(0.325, 0.0), (0.30, 0.05), (0.16, 0.10), (0, 0.115)], '#ffffff', segs=24, emit=1.0))
S_.done('Bridge', dict(Metal=DARK, Signal=GLOW, Name=GLOW))

# ───────────── paint on the deck: read from the catapult, drawn out lengthwise for a low eye ─────────────
D_ = Part()
fl = Board((0, DECK + 0.008, 0), (1, 0, 0), (0, 0, 1))
for x, t_ in ((-5.5, '第一'), (5.5, '発進')):
    for o in text(fl, t_, x, 0.0, 0.0, 2.3, '#c9cac3', thick=0.001):
        for v in o.data.vertices:
            v.co.y *= 2.1                                        # Blender's y runs along the bay
        D_.add('Paint', o)
for s in (-1, 1):
    for k in range(3):
        z = 9.0 + 2.6 * k
        D_.add('Paint', slabq('Chev', [(5.5 * s - 1.5, DECK + 0.008, z - 1.0), (5.5 * s - 1.5, DECK + 0.008, z), (5.5 * s, DECK + 0.008, z + 1.3), (5.5 * s, DECK + 0.008, z + 0.3)], 0.002, '#c9cac3'),
               slabq('Chev', [(5.5 * s, DECK + 0.008, z + 0.3), (5.5 * s, DECK + 0.008, z + 1.3), (5.5 * s + 1.5, DECK + 0.008, z), (5.5 * s + 1.5, DECK + 0.008, z - 1.0)], 0.002, '#c9cac3'))
D_.done('Deckmark', dict(Paint=HULL))

# ───────────── trestles for the parked machines: their tops 1.1 m over the deck at y = 0 of the part ─────────────
T_ = Part()
for z, w in ((2.0, 1.3), (-2.6, 1.0)):
    T_.add('Paint', ub('TBm', (w * 2, 0.16, 0.20), (0, DECK + 0.92, z), '#8a6a18', bevel=0.02))
    for s in (-1, 1):
        for q in (-1, 1):
            T_.add('Paint', tube('TLeg', [(w * 0.86 * s, DECK + 0.90, z), ((w * 0.86 + 0.18) * s, DECK + 0.02, z + 0.42 * q)], 0.045, '#8a6a18', segs=8))
        T_.add('Metal', ub('TPad', (0.55, 0.12, 0.30), (w * 0.42 * s, DECK + 1.03, z), '#1c1d20', rot=(0, 0, 14 * s), bevel=0.02), ub('TFt', (0.26, 0.04, 1.04), ((w * 0.86 + 0.18) * s, DECK + 0.02, z), '#3a3f44', bevel=0.01))
        T_.add('Paint', tube('TBr', [(w * 0.80 * s, DECK + 0.84, z), (-(w * 0.86 + 0.12) * s, DECK + 0.30, z)], 0.028, '#8a6a18', segs=6))
T_.done('Trestle', dict(Paint=HULL, Metal=DARK))

# ───────────── the inner end: seen in the pilot's mirror ─────────────
K_ = Part()
K_.add('Paint', quadgrid('BackW', (-SIDE, DECK, 0), (SIDE * 2, 0, 0), (0, SLAB - DECK, 0), 27, 6, PALE2, jit=0.03))
K_.add('Paint', ub('BDoor', (19.0, 8.6, 0.4), (0, DECK + 4.3, 0.2), '#59646d', bevel=0.05))
for x in (-8, -4, 0, 4, 8):
    K_.add('Paint', ub('BRib', (0.36, 8.4, 0.26), (x, DECK + 4.3, 0.5), '#66717a', bevel=0.03))
for y in (0.6, 4.3, 8.0):
    K_.add('Paint', ub('BRibH', (18.6, 0.36, 0.22), (0, DECK + y, 0.48), '#66717a', bevel=0.03))
chevrons(K_, 'Lines', (-9.6, DECK + 8.75, 0.45), (19.2, 0, 0), (0, 0.6, 0), 14)
for s in (-1, 1):
    chevrons(K_, 'Lines', (9.75 * s - 0.3, DECK, 0.45), (0, 8.7, 0), (0.6, 0, 0), 7)
K_.done('Back', dict(Paint=HULL, Lines=HULL))

# ───────────── the cradle that carries the fighter down the rails ─────────────
Q = Part()
yb = DECK + 0.16
for s in (-1, 1):
    Q.add('Paint', ub('Beam', (0.26, 0.30, 6.2), (1.25 * s, yb + 0.34, -0.4), '#c08c1c', bevel=0.03))
    for z in (-3.1, -1.3, 0.5, 2.3):
        Q.add('Metal', *wheel('W', (1.25 * s, yb + 0.14, z), 0.17, 0.15, '#2b2e32'))
    for z, top in ((1.9, -1.02), (-2.3, -0.86)):                  # arms up to the belly
        Q.add('Paint', tube('Arm', [(1.20 * s, yb + 0.45, z - 0.55), (0.62 * s, top - 0.02, z)], 0.085, '#c08c1c', segs=10), tube('Arm', [(1.20 * s, yb + 0.45, z + 0.55), (0.62 * s, top - 0.02, z)], 0.085, '#c08c1c', segs=10))
        Q.add('Metal', ub('Pad', (0.40, 0.09, 0.62), (0.58 * s, top, z), '#202226', rot=(0, 0, 24 * s), bevel=0.02))
for z in (-3.2, -0.4, 2.4):
    Q.add('Paint', ub('Cross', (2.6, 0.22, 0.24), (0, yb + 0.34, z), '#c08c1c', bevel=0.03))
Q.add('Metal', ub('Tow', (0.34, 0.5, 1.5), (0, yb + 0.18, 1.2), '#4b5157', bevel=0.04), tube('Ram', [(0, yb + 0.52, -2.9), (0, yb + 0.52, 0.9)], 0.10, '#b0b5b9', segs=12), tube('Cyl', [(0, yb + 0.52, -3.1), (0, yb + 0.52, -0.9)], 0.16, '#5c6268', segs=14))
chevrons(Q, 'Lines', (-1.38, yb + 0.22, 2.725), (2.76, 0, 0), (0, 0.26, 0), 6)
Q.done('Cradle', dict(Paint=HULL, Lines=HULL, Metal=DARK))

# ───────────── gear along the sides: origin at the foot of the wall, the wall at x = 0, the hall at x < 0 ─────────────
def label(k, at, w, h_, s, size, bg='#dcdcd4', fg='#15171a', group='Paint'):
    """Plate on the right-hand wall, read from inside the hall."""
    b = Board(at, (0, 0, -1), (0, 1, 0))
    b.n = V(-1, 0, 0)
    k.add(group, b.rect('Lb', 0, 0, w, h_, 0.0, 0.02, bg, rad=0.02), text(b, s, 0, 0, 0.021, size, fg))


A = Part()                                                       # fire station: cabinet, hose reel, extinguishers
A.add('Paint', ub('Cab', (0.42, 1.7, 1.25), (-0.62, DECK + 1.35, 1.1), RED, bevel=0.03), ub('CabD', (0.03, 1.5, 1.05), (-0.84, DECK + 1.35, 1.1), '#b23325', bevel=0.01))
label(A, (-0.86, DECK + 1.75, 1.1), 0.72, 0.26, '消火栓', 0.20, '#e6e4da', '#a32c20')
rl = [(-0.42 - 0.14, 0), (-0.42 + 0.14, 0)]
c = V(-0.75, DECK + 1.75, -0.75)
A.add('Metal', tube('Drum', [c + V(-0.22, 0, 0), c + V(0.22, 0, 0)], 0.24, '#5d646a', segs=20))
for q in (-0.24, 0.24):
    A.add('Paint', tube('Disc', [c + V(q - 0.02, 0, 0), c + V(q + 0.02, 0, 0)], 0.60, RED, segs=28))
for k in range(5):
    x_ = -0.18 + 0.09 * k
    A.add('Metal', tube('Hose', [c + V(x_, math.cos(t * math.pi / 12) * 0.44, math.sin(t * math.pi / 12) * 0.44) for t in range(25)], 0.048, '#2a241c', segs=6, cap=False))
A.add('Metal', ub('Bkt', (0.7, 0.10, 0.16), (-0.35, DECK + 1.75, -0.75), '#5d646a'), tube('HoseE', bend([(-0.95, DECK + 1.35, -0.95), (-1.0, DECK + 0.5, -1.0), (-1.15, DECK + 0.06, -1.3), (-1.7, DECK + 0.05, -1.9), (-1.3, DECK + 0.05, -2.6)], 0.4), 0.045, '#2a241c', segs=6))
for k in range(3):
    z = 2.25 + 0.34 * k
    A.add('Paint', lathe_y('Ext', (-0.55, DECK + 0.35, z), [(0, 0), (0.12, 0), (0.13, 0.03), (0.13, 0.58), (0.09, 0.68), (0.035, 0.71), (0.035, 0.80), (0, 0.80)], RED, segs=14))
    A.add('Metal', ub('ExtV', (0.09, 0.05, 0.18), (-0.55, DECK + 1.16, z), '#26282b'), ub('ExtB', (0.05, 0.05, 0.30), (-0.43, DECK + 0.80, z), '#5d646a'))
A.done('KitA', dict(Paint=HULL, Metal=DARK))

A = Part()                                                       # workshop: bench with vice, tool board, lockers
A.add('Paint', ub('Top', (0.85, 0.09, 3.3), (-0.75, DECK + 0.95, 1.0), '#6a4b2e', bevel=0.015), ub('Leg', (0.70, 0.90, 0.08), (-0.72, DECK + 0.45, -0.5), '#4f5b55'), ub('Leg', (0.70, 0.90, 0.08), (-0.72, DECK + 0.45, 2.5), '#4f5b55'), ub('Shelf', (0.62, 0.04, 3.0), (-0.68, DECK + 0.32, 1.0), '#4f5b55'))
A.add('Paint', ub('TB', (0.05, 1.15, 2.9), (-0.42, DECK + 1.95, 1.0), '#39464a'))
for k in range(13):
    z = -0.28 + 0.21 * k
    l = random.uniform(0.22, 0.62)
    A.add('Metal', ub('Tool', (0.03, l, 0.035), (-0.47, DECK + 2.42 - l / 2, z), random.choice(['#9aa0a5', '#b7bcc0', '#7d8388'])), ub('ToolH', (0.045, 0.11, 0.075), (-0.47, DECK + 2.40 - (l if k % 3 else 0), z), random.choice(['#9aa0a5', '#a8382a', '#c79a2c', '#7d8388'])))
A.add('Metal', ub('Vice', (0.22, 0.16, 0.34), (-1.02, DECK + 1.08, 0.1), '#41565f', bevel=0.02), ub('ViceJ', (0.10, 0.10, 0.12), (-1.02, DECK + 1.20, 0.22), '#7d8388'), tube('ViceH', [(-1.20, DECK + 1.06, 0.40), (-0.84, DECK + 1.06, 0.40)], 0.016, '#a5aaae', segs=6))
for k in range(4):
    A.add('Paint', ub('Bin', (0.40, 0.22, 0.30), (-0.68, DECK + 0.46, 0.0 + 0.62 * k), random.choice(['#8a3a2a', '#3e5a74', '#b08a2c', '#4f5b55']), bevel=0.01))
A.add('Paint', ub('Box', (0.34, 0.20, 0.52), (-0.80, DECK + 1.10, 1.9), '#a32c20', bevel=0.02))
for k in range(3):
    z = -1.15 - 0.62 * k
    A.add('Paint', ub('Lk', (0.55, 1.9, 0.60), (-0.62, DECK + 1.0, z), '#5f6f68', bevel=0.015), ub('LkD', (0.02, 1.78, 0.53), (-0.905, DECK + 1.0, z), '#697a72', bevel=0.006))
    for q in range(4):
        A.add('Metal', ub('Vent', (0.012, 0.018, 0.30), (-0.918, DECK + 1.62 + q * 0.05, z), '#2d3532'))
    A.add('Metal', ub('Hd', (0.03, 0.14, 0.03), (-0.93, DECK + 1.05, z + 0.20), '#a5aaae'))
A.done('KitB', dict(Paint=HULL, Metal=DARK))

A = Part()                                                       # stores: gas bottles in a rack, a cable reel, crates
for k in range(7):
    z = 2.6 - 0.34 * k
    col = ['#2a2d30', '#2a2d30', '#3f6b4a', '#3f6b4a', '#6d7378', '#c08c1c', '#2a2d30'][k]
    A.add('Paint', lathe_y('Gas', (-0.62, DECK + 0.06, z), [(0, 0), (0.135, 0), (0.145, 0.03), (0.145, 1.28), (0.11, 1.42), (0.045, 1.47), (0.045, 1.53), (0.07, 1.54), (0.07, 1.66), (0, 1.67)], col, segs=16))
for y in (0.55, 1.15):
    A.add('Metal', ub('Rk', (0.04, 0.06, 2.6), (-0.80, DECK + y, 1.58), '#7d8388'), ub('Rk2', (0.5, 0.06, 0.04), (-0.56, DECK + y, 0.30), '#7d8388'), ub('Rk2', (0.5, 0.06, 0.04), (-0.56, DECK + y, 2.86), '#7d8388'))
A.add('Metal', ub('RkF', (0.55, 0.06, 2.62), (-0.60, DECK + 0.03, 1.58), '#4b5157'))
c = V(-0.95, DECK + 0.62, -0.75)
for q in (-0.34, 0.34):
    A.add('Paint', tube('Fl', [c + V(0, 0, q - 0.03), c + V(0, 0, q + 0.03)], 0.62, '#7b5b36', segs=28))
A.add('Metal', tube('Core', [c + V(0, 0, -0.31), c + V(0, 0, 0.31)], 0.42, '#1c1d20', segs=26))
for (x, y, z, sx, sy, sz, r) in ((-0.95, 0.40, -2.15, 1.1, 0.80, 1.0, 4), (-0.90, 1.13, -2.25, 0.8, 0.62, 0.8, -9), (-1.75, 0.31, -2.9, 0.7, 0.62, 0.9, 14)):
    A.add('Paint', ub('Crate', (sx, sy, sz), (x, DECK + y, z), '#7c6240', rot=(0, r, 0), bevel=0.015, jit=0.06))
    for q in (-0.42, 0.42):
        A.add('Paint', ub('Batt', (sx + 0.04, 0.09, sz + 0.04), (x, DECK + y + q * sy * 0.9, z), '#8c7049', rot=(0, r, 0), jit=0.06))
A.done('KitC', dict(Paint=HULL, Metal=DARK))

A = Part()                                                       # watertight door with its wheel, telephone, ladder to a gallery
A.add('Paint', ub('Fr', (0.16, 2.15, 1.20), (-0.32, DECK + 1.35, 0.9), PALE, bevel=0.06), ub('Dr', (0.10, 1.86, 0.92), (-0.42, DECK + 1.35, 0.9), '#7f8a90', bevel=0.05))
c = V(-0.60, DECK + 1.40, 0.9)
A.add('Metal', tube('Whl', [c + V(0, math.cos(t * math.pi / 12) * 0.20, math.sin(t * math.pi / 12) * 0.20) for t in range(25)], 0.020, '#b08a45', segs=6, cap=False), tube('Ax', [c + V(0.12, 0, 0), c + V(-0.03, 0, 0)], 0.035, '#8d9398', segs=10))
for t in range(3):
    a = math.radians(30 + 120 * t)
    A.add('Metal', tube('Sp', [c, c + V(0, math.cos(a) * 0.20, math.sin(a) * 0.20)], 0.013, '#b08a45', segs=6))
for y in (0.72, 1.98):
    for z in (0.46, 1.34):
        A.add('Metal', ub('Dog', (0.10, 0.07, 0.20), (-0.50, DECK + y, z), '#8d9398', bevel=0.01))
label(A, (-0.42, DECK + 2.66, 0.9), 0.9, 0.24, '機関区', 0.18)
A.add('Metal', ub('Tel', (0.20, 0.40, 0.28), (-0.42, DECK + 1.62, -0.2), '#2b2e31', bevel=0.03), tube('TelH', [(-0.56, DECK + 1.78, -0.2), (-0.56, DECK + 1.50, -0.2)], 0.028, '#17181a', segs=8), tube('TelC', bend([(-0.55, DECK + 1.50, -0.2), (-0.60, DECK + 1.15, -0.12), (-0.45, DECK + 1.42, -0.3)], 0.1), 0.010, '#17181a', segs=5))
for q in (-0.24, 0.24):
    A.add('Metal', tube('Ld', [(-1.10, DECK + 0.02, -1.6 + q), (-1.10, 4.05, -1.6 + q), (-0.7, 4.05, -1.6 + q)], 0.030, '#c9a43a', segs=8))
for k in range(17):
    A.add('Metal', tube('Rg', [(-1.10, DECK + 0.32 + 0.34 * k, -1.84), (-1.10, DECK + 0.32 + 0.34 * k, -1.36)], 0.018, '#c9a43a', segs=6))
A.add('Metal', ub('Gal', (1.05, 0.06, 6.6), (-0.98, 3.02, 0.0), '#565c61'), ub('GalE', (0.05, 0.18, 6.6), (-1.50, 3.05, 0.0), '#c9a43a'))
for z in (-3.2, -1.9, -0.65, 0.65, 1.9, 3.2):
    A.add('Metal', tube('Gp', [(-1.50, 3.05, z), (-1.50, 4.08, z)], 0.024, '#c9a43a', segs=6))
for y in (3.55, 4.08):
    A.add('Metal', tube('Gr', [(-1.50, y, -3.2), (-1.50, y, 3.2)], 0.024, '#c9a43a', segs=6))
A.done('KitD', dict(Paint=HULL, Metal=DARK))

# ───────────── things that stand about on the deck ─────────────
A = Part()                                                       # ordnance trolley (the game lays a torpedo on it)
for s in (-1, 1):
    A.add('Paint', ub('Bm', (0.10, 0.12, 3.0), (0.36 * s, DECK + 0.52, 0), '#c08c1c', bevel=0.015))
    for z in (-1.15, 1.15):
        A.add('Metal', *wheel('W', (0.62 * s, DECK + 0.27, z), 0.27, 0.16, '#17181a'))
for z in (-1.15, 0, 1.15):
    A.add('Paint', ub('Cr', (0.95, 0.10, 0.12), (0, DECK + 0.46, z), '#c08c1c', bevel=0.015))
for z in (-0.8, 0.8):
    for s in (-1, 1):
        A.add('Paint', ub('Cd', (0.34, 0.07, 0.24), (0.24 * s, DECK + 0.66, z), '#8a6a18', rot=(0, 0, 34 * s), bevel=0.01))
A.add('Metal', tube('Bar', bend([(0, DECK + 0.42, 1.5), (0, DECK + 0.35, 2.2), (0, DECK + 0.9, 2.9)], 0.3), 0.032, '#c08c1c', segs=8), tube('BarH', [(-0.22, DECK + 0.9, 2.9), (0.22, DECK + 0.9, 2.9)], 0.026, '#17181a', segs=8))
A.done('Trolley', dict(Paint=HULL, Metal=DARK))

A = Part()                                                       # boarding steps
for s in (-1, 1):
    A.add('Paint', tube('St', [(0.34 * s, DECK + 0.06, -0.95), (0.34 * s, DECK + 1.75, 0.35), (0.34 * s, DECK + 1.75, 0.95)], 0.035, '#c08c1c', segs=8), tube('St2', [(0.34 * s, DECK + 0.06, 0.95), (0.34 * s, DECK + 1.75, 0.95)], 0.035, '#c08c1c', segs=8), tube('Hr', bend([(0.36 * s, DECK + 0.75, -0.95), (0.36 * s, DECK + 2.62, 0.35), (0.36 * s, DECK + 2.62, 0.95), (0.36 * s, DECK + 1.75, 0.95)], 0.15), 0.022, '#c08c1c', segs=6))
    for z in (-0.95, 0.95):
        A.add('Metal', *wheel('Cs', (0.34 * s, DECK + 0.08, z), 0.08, 0.05, '#17181a', segs=12))
for k in range(6):
    A.add('Metal', ub('Tr', (0.66, 0.035, 0.22), (0, DECK + 0.30 + 0.27 * k, -0.74 + 0.208 * k), '#6d7378'))
A.add('Metal', ub('Pf', (0.70, 0.04, 0.66), (0, DECK + 1.76, 0.65), '#6d7378'))
A.done('Steps', dict(Paint=HULL, Metal=DARK))

A = Part()                                                       # towing tractor
A.add('Paint', ub('Bd', (1.36, 0.46, 2.5), (0, DECK + 0.62, 0), '#c9971f', bevel=0.06), ub('Hood', (1.10, 0.34, 1.05), (0, DECK + 1.00, 0.66), '#c9971f', bevel=0.07), ub('Rear', (1.30, 0.30, 0.62), (0, DECK + 0.95, -0.92), '#c9971f', bevel=0.05))
A.add('Metal', ub('Seat', (0.62, 0.12, 0.46), (0, DECK + 0.98, -0.32), '#22201d', bevel=0.04), ub('SeatB', (0.62, 0.42, 0.10), (0, DECK + 1.24, -0.56), '#22201d', rot=(-10, 0, 0), bevel=0.04), ub('Grl', (0.86, 0.26, 0.04), (0, DECK + 0.98, 1.20), '#1b1c1f'), ub('Bmp', (1.44, 0.18, 0.14), (0, DECK + 0.46, 1.30), '#2b2e31', bevel=0.03))
for s in (-1, 1):
    A.add('Metal', *wheel('W', (0.62 * s, DECK + 0.33, 0.80), 0.33, 0.24, '#17181a'), *wheel('W', (0.62 * s, DECK + 0.38, -0.78), 0.38, 0.28, '#17181a'))
    A.add('Metal', tube('Hl', [(0.42 * s, DECK + 1.02, 1.17), (0.42 * s, DECK + 1.02, 1.25)], 0.10, '#b9bdc0', segs=14))
c = V(0, DECK + 1.38, 0.10)
A.add('Metal', tube('Col', [(0, DECK + 1.05, 0.32), c], 0.026, '#33373b', segs=8), tube('Wh', [c + V(math.cos(t * math.pi / 10) * 0.20, math.sin(t * math.pi / 10) * 0.15, math.sin(t * math.pi / 10) * -0.13) for t in range(21)], 0.017, '#17181a', segs=6, cap=False))
chevrons(A, 'Lines', (0.66, DECK + 0.46, -1.262), (-1.32, 0, 0), (0, 0.28, 0), 5)
A.done('Tractor', dict(Paint=HULL, Lines=HULL, Metal=DARK))

print('[bay] parts=%d tris=%d' % (len(PARTS), tris(PARTS)))
for o in PARTS:
    print('   %-14s %6d' % (o.name, tris([o])))
if EXPORT:
    export_model('B_Bay', PARTS, OUT, ao_strength=0.72, ao_dist=1.5, ao_ground=False, ao_samples=28)

# ───────────── preview: the hall put together the way the game does it ─────────────
show = []


def put(name, at, yaw=0.0, roll=0.0):
    for o in PARTS:
        b = o.name.split('.')[0]
        if b == name or (b.startswith(name) and b[len(name):] in ('Deck', 'Lines', 'Metal', 'Cool', 'Warm', 'Guide', 'Signal', 'Name')) and not (name == 'Deck'):
            q = o.copy()
            q.location = Vector(B(at))
            q.rotation_euler = (0, 0, -math.radians(yaw))
            bpy.context.scene.collection.objects.link(q)
            show.append(q)


def craft(name, at, yaw):
    import struct
    b = open(os.path.join(OUT, name + '.bytes'), 'rb').read()
    n = struct.unpack_from('<H', b, 6)[0]
    o, piv = 8, []
    t = math.radians(yaw)
    for _ in range(n):
        l = b[o]; o += 1; nm = b[o:o + l].decode(); o += l
        par, mat = struct.unpack_from('<hB', b, o); o += 3
        pv = V(*struct.unpack_from('<3f', b, o)); o += 12
        if par >= 0:
            pv = pv + piv[par]
        piv.append(pv)
        vc, ic = struct.unpack_from('<II', b, o); o += 8
        vs = []
        for i in range(vc):
            vs.append(V(*struct.unpack_from('<3f', b, o)) + pv); o += 28
        idx = struct.unpack_from('<%d%s' % (ic, 'H' if vc < 65536 else 'I'), b, o); o += ic * (2 if vc < 65536 else 4)
        me = bpy.data.meshes.new(nm)
        me.from_pydata([B((at[0] + v.x * math.cos(t) + v.z * math.sin(t), at[1] + v.y, at[2] - v.x * math.sin(t) + v.z * math.cos(t))) for v in vs], [], [(idx[k], idx[k + 2], idx[k + 1]) for k in range(0, len(idx), 3)])
        a = me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
        for lp in me.loops:
            a.data[lp.index].color_srgb = (0.55, 0.57, 0.6, 1) if mat == 0 else (0.2, 0.2, 0.22, 1)
        ob = bpy.data.objects.new(nm, me)
        bpy.context.scene.collection.objects.link(ob)
        show.append(ob)


for k in range(CELLS):
    put('Cell', (0, 0, -FR * k - 4))
for k in range(7):
    z = -16 * k - 12
    put('Pillar', (LANE, 0, z)); put('Pillar', (-LANE, 0, z), 180)
    put('No%d' % (k + 1), (LANE, 0, z)); put('No%d' % (k + 1), (-LANE, 0, z))
put('Mouth', (0, 0, 0)); put('Back', (0, 0, -FR * CELLS)); put('Cradle', (0, 0, -74))
for i, (k, side, z) in enumerate((('KitA', 1, -20), ('KitB', 1, -36), ('KitC', 1, -52), ('KitD', 1, -68), ('KitC', -1, -28), ('KitD', -1, -44), ('KitA', -1, -60), ('KitB', -1, -76))):
    put(k, (SIDE * side, 0, z), 0 if side > 0 else 180)
put('Bridge', (0, 0, -20)); put('Deckmark', (0, 0, -58))
put('Trolley', (12.4, 0, -58), -14); put('Steps', (-13.0, 0, -52), 60); put('Tractor', (12.8, 0, -40), 24)
craft('B_Fighter_L', (0, 0, -74), 0)
for (m, x, z, yaw) in (('B_Fighter_L', 18.8, -60, -32), ('B_Fighter_L', -18.8, -58, 32), ('B_Interceptor_L', 18.6, -42, -32), ('B_Interceptor_L', -18.6, -40, 32), ('B_Bomber_L', 19.5, -22, -24), ('B_Bomber_L', -19.5, -20, 24)):
    craft(m, (x, DECK + (1.02 + 1.3 if 'Fighter' in m else 1.02 + 1.05 if 'Interceptor' in m else 0.98 + 2.07), z), yaw)
    put('Trestle', (x, 0, z), yaw)
VIEWS = [('lane', (0, 3.6, -89), 0, -3, 62), ('seat', (0, 1.5, -73.7), 0, 0, 64), ('side', (2, 1.2, -70), 58, -3, 55), ('back', (0, 2.3, -40), 180, -2, 60), ('mouth', (-3, 1.0, -22), 8, 4, 60), ('low', (-6.5, -1.2, -66), 24, 6, 60)]
pick = [a_[6:].split(',') for a_ in ARGS if a_.startswith('views=')]
for nm, at, yaw, pitch, fv in VIEWS:
    if pick and nm not in pick[0]:
        continue
    eye_view(os.path.join(PREV, 'B_Bay_%s.png' % nm), show, fov=fv, yaw=yaw, pitch=pitch, at=at, bg=(0.02, 0.03, 0.06), light=(0.25, 0.4, 0.85))
