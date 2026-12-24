# Wreckage thrown out when a ship breaks up. Run: Blender -b --python Tools/blender/wreck.py -- [noexport]
# Debris1..9, each about one unit across its longer half: torn plating with the frames and stringers still on its back, bent girders, a piece of a lattice
# mast, the corner of a deck house, a crumpled sheet, a bundle of pipes. Torn edges are still hot (emissive vertex colour).
import sys, os, math
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from fablekit import *
from fablekit import _rng
from starkit import beauty, HULL
from mathutils import Vector, noise
import bmesh, bpy

OUT = os.path.join(HERE, '..', '..', 'Assets', 'Resources', 'Models')
ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
PAINT, PRIMER, STEEL, SOOT = '#868c93', '#4a3a34', '#5c6065', '#23211f'
HOT = (1.0, 0.36, 0.07, 0.72)


def nz(x, y, s, k=1.0):
    return noise.noise(Vector((x * k + s * 7.31, y * k - s * 3.17, s * 1.7)))


class Fold:
    """a flat piece of ship's side after the blast: rolled, creased along a line or two, buckled"""
    def __init__(self, s, roll, creases, buckle):
        self.s, self.roll, self.creases, self.buckle = s, roll, creases, buckle

    def at(self, x, y, h=0.0):
        """a point h above the plate, in space"""
        p, n = Vector((x, y, self.roll * x * x + self.buckle * (nz(x, y, self.s, 1.7) + 0.4 * nz(x, y, self.s + 3, 4.1)))), Vector((-2 * self.roll * x, 0, 1)).normalized()
        for (cx, cy, a, ang, soft) in self.creases:             # everything beyond the line is turned up about it
            d = Vector((math.cos(a), math.sin(a), 0)); q = (p - Vector((cx, cy, 0))).dot(d)
            if q <= 0:
                continue
            t = ang * (1 - math.exp(-q / soft))
            up, rest = p.z, p - d * q
            q2 = q - soft * (1 - math.exp(-q / soft)) * 0.3
            p = Vector((rest.x, rest.y, 0)) + d * (q2 * math.cos(t) - up * math.sin(t)) + Vector((0, 0, q2 * math.sin(t) + up * math.cos(t)))
            nd = n.dot(d); n = n + d * (nd * math.cos(t) - n.z * math.sin(t) - nd) + Vector((0, 0, nd * math.sin(t) + n.z * math.cos(t) - n.z))
        return p + n.normalized() * h


def plate(name, F, w, h, s, rag=0.16, thick=0.020, step=0.105, windows=None):
    """the plate itself: painted outside, primer inside, ragged and still hot round its edge"""
    nx, ny = int(2 * w / step) + 2, int(2 * h / step) + 2
    def inside(x, y):
        a = math.atan2(y / h, x / w); r = max(abs(x) / w, abs(y) / h)
        lim = 0.80 + rag * (2.2 * nz(math.cos(a) * 2.1, math.sin(a) * 2.1, s + 11) + 1.6 * nz(math.cos(a) * 6, math.sin(a) * 6, s + 17))
        return r < lim
    def hole(x, y):
        return windows and any(abs(x - a) < b and abs(y - c) < d for a, c, b, d in windows)
    bm = bmesh.new(); top, bot = {}, {}
    cells = [(i, j) for i in range(nx) for j in range(ny) if inside(-w + (i + 0.5) * step, -h + (j + 0.5) * step)]
    keep = set(c for c in cells if not hole(-w + (c[0] + 0.5) * step, -h + (c[1] + 0.5) * step))
    rim = {}
    for i, j in keep:
        for a, b in ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)):
            rim[(a, b)] = rim.get((a, b), 0) + 1
    def vert(k):
        if k not in top:
            x, y = -w + k[0] * step, -h + k[1] * step
            if rim[k] < 4 and not hole(x + 0.5 * step, y + 0.5 * step) and not hole(x - 0.5 * step, y - 0.5 * step):
                x += rnd(-0.42, 0.42) * step; y += rnd(-0.42, 0.42) * step
            top[k] = bm.verts.new(F.at(x, y, thick * 0.5)); bot[k] = bm.verts.new(F.at(x, y, -thick * 0.5))
        return k
    side = bm.faces.layers.int.new('side')
    for i, j in keep:
        q = [vert(k) for k in ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1))]
        d = rnd() < 0.5                                         # broken into triangles, now one way, now the other: creased sheet
        for t in ((q[0], q[1], q[2]), (q[0], q[2], q[3])) if d else ((q[0], q[1], q[3]), (q[1], q[2], q[3])):
            f = bm.faces.new([top[k] for k in t]); f[side] = 0
            f = bm.faces.new([bot[k] for k in reversed(t)]); f[side] = 1
    for i, j in keep:
        for (di, dj, a, b) in ((-1, 0, (i, j + 1), (i, j)), (1, 0, (i + 1, j), (i + 1, j + 1)), (0, -1, (i, j), (i + 1, j)), (0, 1, (i + 1, j + 1), (i, j + 1))):
            if (i + di, j + dj) in keep:
                continue
            f = bm.faces.new((top[a], bot[a], bot[b], top[b])); f[side] = 3 if (i + di, j + dj) in cells else 2
    bm.normal_update()
    sides = {}
    bm.faces.index_update()
    for f in bm.faces:
        sides[f.index] = f[side]
    paint_, primer, hot, soot = hexc(PAINT), hexc(PRIMER), HOT, hexc(SOOT)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
    ob['mat'], ob['parent'] = HULL, ''
    me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
    def col(co, n, fi):
        k = sides[fi]
        if k == 2:
            return hot
        if k == 3:
            return hexc(STEEL)
        q = max(0.0, min(1.0, 0.5 + 1.4 * nz(co.x, co.y + co.z, s + 29, 2.3)))
        return mix(paint_ if k == 0 else primer, soot, 0.25 + 0.75 * q)
    paint(ob, col, jit=0.06)
    return ob


def bar(name, pts, ups, prof, col, hot=True):
    """a rolled section along a path. prof: its outline (across, up), closed"""
    bm = bmesh.new(); rings = []
    for i, p in enumerate(pts):
        t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        u = (ups[i] - t * ups[i].dot(t)).normalized(); a = t.cross(u)
        rings.append([bm.verts.new(p + a * x + u * y) for x, y in prof])
    n = len(prof)
    for r0, r1 in zip(rings[:-1], rings[1:]):
        for i in range(n):
            bm.faces.new((r0[i], r1[i], r1[(i + 1) % n], r0[(i + 1) % n]))
    ends = [bm.faces.new(rings[0]), bm.faces.new(list(reversed(rings[-1])))]
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.faces.index_update(); ei = set(f.index for f in ends); c = hexc(col); s = hexc(SOOT)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
    ob['mat'], ob['parent'] = HULL, ''
    me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
    paint(ob, lambda co, n_, fi: HOT if hot and fi in ei else mix(c, s, max(0.0, min(1.0, 0.45 + 1.3 * nz(co.x + co.z, co.y, 5, 2.0)))), jit=0.08)
    return ob


def tee(w, d, t):               # a flange with its web standing on the plate (the web's root at y = 0, pointing down)
    return [(-t, 0), (-t, -d + t * 1.6), (-w, -d + t * 1.6), (-w, -d), (w, -d), (w, -d + t * 1.6), (t, -d + t * 1.6), (t, 0)]


def eye(w, d, t):               # a girder
    return [(-w, d), (-w, d - 2 * t), (-t, d - 2 * t), (-t, -d + 2 * t), (-w, -d + 2 * t), (-w, -d), (w, -d), (w, -d + 2 * t), (t, -d + 2 * t), (t, d - 2 * t), (w, d - 2 * t), (w, d)]


def behind(F, x0, y0, x1, y1, d, prof, name, n=11):
    """a frame or stringer on the back of the plate, following it; past the plate's edge it is bent away"""
    P, U = [], []
    bend0, bend1, out0, out1 = rnd(-0.5, 0.9), rnd(-0.5, 0.9), rnd(0.0, 0.32), rnd(0.0, 0.32)
    for i in range(n + 1):
        t = i / n * (1 + out0 + out1) - out0
        x, y = x0 + (x1 - x0) * t, y0 + (y1 - y0) * t
        o = max(-t, t - 1, 0) * math.hypot(x1 - x0, y1 - y0)
        p = F.at(x, y, -0.008 - (bend0 if t < 0 else bend1) * o * o * 1.6)
        P.append(p); U.append((F.at(x, y, 0.05) - F.at(x, y, 0)).normalized())
    return bar(name, P, U, prof, PRIMER)


def hull_piece(s, w, h, roll, creases, frames, strs):
    seed(s); F = Fold(s, roll, creases, 0.030)
    o = [plate('P', F, w, h, s)]
    for i in range(strs):
        y = -h * 0.8 + 1.6 * h * (i + 0.5) / strs + rnd(-0.03, 0.03); a, b = -w * rnd(0.55, 0.92), w * rnd(0.55, 0.92)
        o.append(behind(F, a, y, b, y, 0.05, tee(0.022, 0.065, 0.006), 'S%d' % i))
    for i in range(frames):
        x = -w * 0.8 + 1.6 * w * (i + 0.5) / frames + rnd(-0.04, 0.04); a, b = -h * rnd(0.6, 0.98), h * rnd(0.6, 0.98)
        o.append(behind(F, x, a, x, b, 0.12, tee(0.045, 0.135, 0.009), 'F%d' % i))
    return o


def girder(s, l, kink, twist, w, d):
    seed(s); P, U = [], []
    for i in range(21):
        t = i / 20 * 2 - 1
        z = kink * abs(t - 0.15) ** 1.15 + 0.03 * nz(t, 0, s, 2.0)
        P.append(Vector((t * l, 0.10 * kink * math.sin(t * 2.4), -z))); a = twist * t
        U.append(Vector((0, math.sin(a), math.cos(a))))
    o = [bar('G', P, U, eye(w, d, 0.010), STEEL)]
    for i in (5, 9, 14):                                        # stiffeners, a torn stump of a cross beam
        u = U[i]; o.append(bar('W%d' % i, [P[i] - u * d * 0.9, P[i] + u * d * 0.9], [Vector((0, 1, 0))] * 2, [(-0.004, -w * 0.9), (-0.004, w * 0.9), (0.004, w * 0.9), (0.004, -w * 0.9)], STEEL, hot=False))
    q = P[12]; o.append(bar('X', [q, q + Vector((0.03, 0.16, 0.0)), q + Vector((0.09, 0.30, -0.05)), q + Vector((0.17, 0.40, -0.14))], [Vector((0, 0, 1))] * 4, eye(w * 0.6, d * 0.7, 0.008), STEEL))
    return o


def lattice(s, l, r):
    seed(s); o = []
    def leg(k, t):
        a = k * 2 * math.pi / 3 + 0.5 * t
        b = 0.42 * max(0.0, t - 0.1) ** 1.6
        return Vector((t * l - 0.35 * b * l, r * math.cos(a) * (1 - 0.12 * t) + b * l * 0.55, r * math.sin(a) * (1 - 0.12 * t) + b * l * 0.35))
    for k in range(3):
        e0, e1 = -rnd(0.70, 1.0), rnd(0.70, 1.0)
        o.append(sweep('L%d' % k, [leg(k, e0 + (e1 - e0) * i / 14) for i in range(15)], [0.022] * 15, segs=6, col=STEEL, jit=0.08))
        for i in range(8):
            t = -0.86 + i * 0.22
            if rnd() < 0.22 or not (e0 < t and t + 0.22 < e1):
                continue
            o.append(sweep('B%d_%d' % (k, i), [leg(k, t), leg((k + 1) % 3, t + 0.22)], [0.011, 0.011], segs=5, col=STEEL, jit=0.08))
            if rnd() < 0.7:
                o.append(sweep('C%d_%d' % (k, i), [leg(k, t), leg((k + 1) % 3, t)], [0.010, 0.010], segs=5, col=STEEL, jit=0.08))
        for e, d in ((e0, -1), (e1, 1)):                        # hot stumps
            p = leg(k, e); q = leg(k, e + 0.05 * d); o.append(sweep('H%d%d' % (k, d), [p, q], [0.0235, 0.017], segs=6, col=HOT[:3], emit=HOT[3], jit=0))
    return o


def corner(s):
    seed(s); F = Fold(s, 0.0, [(0.10, 0, 0.0, -1.45, 0.020), (-0.55, -0.3, 2.6, 0.8, 0.14)], 0.018)
    o = [plate('P', F, 0.95, 0.58, s, windows=[(-0.55, 0.12, 0.10, 0.12), (-0.18, 0.12, 0.10, 0.12), (0.52, 0.12, 0.10, 0.12)])]
    for i, y in enumerate((-0.32, 0.36)):
        o.append(behind(F, -0.75, y, 0.0, y, 0.05, tee(0.022, 0.060, 0.006), 'S%d' % i))
    # what is left of a deck edge along its foot
    o.append(bar('K', [F.at(x, -0.44, 0.012) for x in (-0.80, -0.55, -0.3, -0.05)], [Vector((0, 0, 1))] * 4, [(-0.022, 0.0), (-0.022, 0.10), (0.022, 0.10), (0.022, 0.0)], PAINT))
    return o


def pipes(s):
    seed(s); o = []
    for k in range(4):
        x0, x1, y, z, r = -rnd(0.6, 1.0), rnd(0.6, 1.0), (k - 1.5) * 0.105, rnd(-0.02, 0.02), (0.045, 0.030, 0.052, 0.024)[k]
        b0, b1 = rnd(-0.4, 0.5), rnd(-0.3, 0.6)
        pts = [Vector((x, y + (b1 if x > 0 else b0) * 0.35 * x * x, z + (b1 if x > 0 else -b0) * x * x * 0.7)) for x in [x0 + (x1 - x0) * i / 12 for i in range(13)]]
        o.append(sweep('P%d' % k, pts, [r] * 13, segs=9, col=(PAINT, STEEL, PRIMER, STEEL)[k], jit=0.08))
        for a, b, tag in ((pts[0], pts[1], 'a'), (pts[-1], pts[-2], 'b')):
            o.append(sweep('H%d%s' % (k, tag), [a + (a - b).normalized() * 0.012, a + (b - a).normalized() * 0.02], [r * 0.93, r * 1.05], segs=9, col=HOT[:3], emit=HOT[3], jit=0))
    for x in (-0.28, 0.30):
        o.append(box('Y%d' % int(x * 100), (0.05, 0.50, 0.03), loc=(x, 0.0, -0.062), col=STEEL, jit=0.05))
    return o


reset()
MADE = [('Debris1', hull_piece(3, 0.98, 0.62, 0.16, [(0.42, 0.0, 0.35, 1.25, 0.10)], 2, 3)),
        ('Debris2', hull_piece(8, 0.72, 0.86, -0.10, [(-0.18, 0.1, 2.75, 0.9, 0.12), (0.4, 0.35, 0.8, 0.8, 0.09)], 2, 4)),
        ('Debris3', hull_piece(15, 0.98, 0.44, 0.34, [(-0.40, 0.0, 3.0, 1.5, 0.08)], 3, 2)),
        ('Debris4', [plate('P', Fold(21, -0.45, [(0.05, 0.0, 1.0, 1.9, 0.10), (-0.35, 0.0, 3.6, 1.1, 0.10)], 0.05), 0.80, 0.55, 21, rag=0.24)]),
        ('Debris5', girder(27, 0.98, 0.42, 0.5, 0.075, 0.115)),
        ('Debris6', lattice(33, 0.95, 0.20)),
        ('Debris7', corner(41)),
        ('Debris8', pipes(47)),
        ('Debris9', [plate('P', Fold(55, 0.6, [(0.0, 0.1, 2.0, 1.3, 0.06)], 0.06), 0.52, 0.40, 55, rag=0.28)])]
done = []
for k, (nm, parts) in enumerate(MADE):
    ob = join('Body', parts, mat=HULL)
    if 'noexport' not in ARGS:
        export_model(nm, [ob], OUT, ao=True, ao_strength=0.7, ao_dist=0.5, ao_ground=False, ao_samples=16, smooth_deg=28.0)
    ob.name = nm; done.append(ob)
    print('[wreck] %s tris=%d' % (nm, tris([ob])))
for k, ob in enumerate(done):
    ob.location = ((k % 5) * 2.3, 0, -(k // 5) * 2.2); ob.rotation_euler = (0.9, 0.35 * (k % 3), 0.5 + k)
bpy.context.view_layer.update()
flat = []
for ob in done:                                                 # (beauty wants plain coordinates)
    me = ob.data.copy(); me.transform(ob.matrix_world); q = bpy.data.objects.new(ob.name + 'v', me); bpy.context.scene.collection.objects.link(q); flat.append(q)
beauty(os.path.join(HERE, '_preview', 'wreck.png'), flat, view=(0.0, -1.0, 0.12), res=(2000, 900), bg=(0.05, 0.06, 0.09), fit=1.0)
