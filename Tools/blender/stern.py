# The after end of a ship: a rounded cruiser stern, the smooth housing of the main engines, outboard engines on pylons, fins with a real section,
# the aircraft crane and the catapults (lattice girders, after the photographs of Yamato's quarterdeck), the ensign staff. The names: names.py.
# Used by ships.py on a Ship of starkit.py. Lengths are real metres (times S.k); s = distance from the bow.
import bpy, bmesh, math, os
from mathutils import Vector, Matrix
from starkit import *
from craft_shapes import comet


def round_stern(sts, s0, end_w, p=2.4, keel_end=None, n=8, roll=0.24):
    """From s0 on the plan closes in an arc, down to end_w of its width; the keel sweeps up to keel_end. sts as from stations().
    The plates of the flat after face are rolled round its corners: roll = the share of the half width they take."""
    L = sts[-1][0]

    def at(s):
        for a, b in zip(sts[:-1], sts[1:]):
            if a[0] <= s <= b[0] + 1e-6:
                u = (s - a[0]) / max(b[0] - a[0], 1e-6)
                return [lerp(a[i], b[i], u) for i in range(1, 6)]
        return list(sts[-1][1:])
    out = [q for q in sts if q[0] < s0 - 0.5]
    a = (1 - end_w ** p) ** (1 / p)
    for i in range(n + 1):
        t = math.sin(i / n * math.pi / 2)
        f = (1 - (a * t) ** p) ** (1 / p)
        bd, zd, bw, zk, bk = at(s0 + (L - s0) * t)
        if keel_end is not None:
            zk = lerp(zk, keel_end, t ** 1.6)
        out.append((s0 + (L - s0) * t, bd * f, zd, bw * f, zk, bk * f))
    if roll:
        a, b = out[-2], out.pop()
        d = math.hypot(b[0] - a[0], a[1] - b[1])
        u = min(0.92, roll * b[1] * 1.15 / d)
        first = [lerp(b[i], a[i], u) for i in range(6)]
        last = [b[0], b[1] * (1 - roll), b[2], b[3] * (1 - roll), b[4], b[5] * (1 - roll)]
        for q in (0.0, 0.30, 0.62, 1.0):
            out.append(tuple(lerp(lerp(first[i], b[i], q), lerp(b[i], last[i], q), q) for i in range(6)))
    return out


def hull_x(S, s, z):
    """Half breadth of the hull (game units) at s (real metres) and height z (game units)."""
    if s > S.real:
        return 0.0
    q = S._side(*S.at(s))
    for (x0, z0), (x1, z1) in zip(q[:-1], q[1:]):
        if z0 >= z >= z1:
            return lerp(x0, x1, (z0 - z) / max(z0 - z1, 1e-6))
    return 0.0 if z < q[-1][1] else q[0][0]


def shell(name, secs, m=36, e=4.4, caps=(True, True), **kw):
    """Smooth housing through sections shaped like rounded rectangles: (y, half width, z low, z high) in game units."""
    bm = bmesh.new()
    rings = []
    for (y, hw, z0, z1) in secs:
        cz, hh = (z0 + z1) * 0.5, (z1 - z0) * 0.5
        ring = []
        for i in range(m):
            a = 2 * math.pi * (i + 0.5) / m
            ca, sa = math.cos(a), math.sin(a)
            ring.append(bm.verts.new((hw * math.copysign(abs(ca) ** (2 / e), ca), y, cz + hh * math.copysign(abs(sa) ** (2 / e), sa))))
        rings.append(ring)
    for a, b in zip(rings[:-1], rings[1:]):
        for i in range(m):
            j = (i + 1) % m
            bm.faces.new((a[i], a[j], b[j], b[i]))
    if caps[0]:
        bm.faces.new(rings[0])
    if caps[1]:
        bm.faces.new(list(reversed(rings[-1])))
    return finish(bm, name, **kw)


def inward(ob):
    """The inside of a hollow: its faces look to the middle."""
    ob.data.flip_normals()
    return ob


def at_sec(secs, y):
    for a, b in zip(secs[:-1], secs[1:]):
        if a[0] <= y <= b[0]:
            u = (y - a[0]) / max(b[0] - a[0], 1e-6)
            return [lerp(a[i], b[i], u) for i in range(1, 4)]
    return list(secs[-1][1:])


def foil(name, root, tip, n=10, rows=5, **kw):
    """A fin with a proper section: root and tip = (leading edge, trailing edge, thickness) as points in game units; round in front, sharp behind."""
    bm = bmesh.new()
    prof = []
    for i in range(n + 1):
        c = 0.5 - 0.5 * math.cos(math.pi * i / n)
        prof.append((c, 5 * (0.2969 * math.sqrt(c) - 0.1260 * c - 0.3516 * c * c + 0.2843 * c ** 3 - 0.1036 * c ** 4)))
    span = (Vector(tip[0]) + Vector(tip[1]) - Vector(root[0]) - Vector(root[1])).normalized()
    rings = []
    for r in range(rows + 1):
        u = r / rows
        le, te, th = Vector(root[0]).lerp(Vector(tip[0]), u), Vector(root[1]).lerp(Vector(tip[1]), u), lerp(root[2], tip[2], u)
        ch = te - le
        nrm = ch.cross(span).normalized()
        ring = [bm.verts.new(le + ch * c + nrm * (h * th)) for c, h in prof] + [bm.verts.new(le + ch * c - nrm * (h * th)) for c, h in reversed(prof[1:-1])]
        rings.append(ring)
    m = len(rings[0])
    for a, b in zip(rings[:-1], rings[1:]):
        for i in range(m):
            j = (i + 1) % m
            bm.faces.new((a[i], a[j], b[j], b[i]))
    # a rounded tip: one more ring, drawn in and moved out
    c = sum((v.co for v in rings[-1]), Vector()) / m
    th = tip[2]
    last = [bm.verts.new(c + (v.co - c) * 0.90 + span * th * 0.35) for v in rings[-1]]
    for i in range(m):
        j = (i + 1) % m
        bm.faces.new((rings[-1][i], rings[-1][j], last[j], last[i]))
    bm.faces.new(last)
    bm.faces.new(list(reversed(rings[0])))
    return finish(bm, name, **kw)


def girder(pts, wide, high, bays, r, col, lace=0.6, name='Girder'):
    """A lattice girder along the straight line pts[0] → pts[1]; wide and high are (start, end) in game units."""
    a, b = Vector(pts[0]), Vector(pts[1])
    d = (b - a).normalized()
    side = d.cross(Vector((0, 0, 1))).normalized()
    up = side.cross(d).normalized()

    def corner(u, i):
        sx, sy = ((-1, -1), (1, -1), (1, 1), (-1, 1))[i]
        return a.lerp(b, u) + side * (sx * lerp(wide[0], wide[1], u) * 0.5) + up * (sy * lerp(high[0], high[1], u) * 0.5)
    out = [sweep(name, [corner(0, i), corner(1, i)], r, segs=4, col=col, jit=0, emit=wire(r)) for i in range(4)]
    e = wire(r * lace)
    for n in range(bays):
        u0, u1 = n / bays, (n + 1) / bays
        for i in range(4):
            j = (i + 1) % 4
            p, q = (corner(u0, i), corner(u1, j)) if n % 2 == 0 else (corner(u0, j), corner(u1, i))
            out.append(sweep(name, [p, q], r * lace, segs=3, col=col, jit=0, cap=False, emit=e))
            out.append(sweep(name, [corner(u1, i), corner(u1, j)], r * lace, segs=3, col=col, jit=0, cap=False, emit=e))
    return out


def crane(S, s, reach=15.5, rise=10.5, x=0.0):
    """Aircraft crane at the after end of the quarterdeck, its jib stowed fore and aft."""
    k, P = S.k, S.pal
    o = Vector((x * k, S.Y(s), S.deck(s)))
    V = lambda dx, ds, dz: o + Vector((dx * k, ds * k, dz * k))
    D = S.darkp
    S.hullp.append(lathe('CraneSeat', [(1.9 * k, 0), (1.9 * k, 0.45 * k), (1.55 * k, 0.6 * k), (1.45 * k, 1.15 * k), (0, 1.2 * k)], segs=24, cap=False, loc=tuple(o), col=P['hull2'], jit=0))
    D.append(sweep('CranePost', [V(0, 0.4, 1.0), V(0, 0.4, 5.0), V(0, 0.4, 9.2)], [0.62 * k, 0.52 * k, 0.32 * k], segs=10, col=P['steel'], jit=0))
    S.hullp.append(box('CraneCab', (1.7 * k, 1.7 * k, 1.9 * k), loc=tuple(V(1.45, 0.3, 2.3)), col=P['sup'], bevel=0.12 * k, jit=0.02))
    D.append(box('CraneGlass', (1.72 * k, 1.1 * k, 0.62 * k), loc=tuple(V(1.49, 0.0, 2.75)), col='#10151b', jit=0))
    D.append(box('CraneWinch', (1.5 * k, 1.5 * k, 1.1 * k), loc=tuple(V(0, 1.5, 1.75)), col=P['dark'], bevel=0.1 * k, jit=0.02))
    foot, head = V(0, -0.75, 2.2), V(0, -reach, rise)
    W = S.wirep
    W += girder((foot, head), (1.5 * k, 0.55 * k), (1.5 * k, 0.5 * k), 11, 0.105 * k, P['steel'], name='Jib')
    for dx in (-0.28, 0.28):                                                    # stays from the head of the post to the head of the jib
        W.append(sweep('Stay', [V(dx, 0.4, 9.1), V(dx * 0.7, -reach * 0.985, rise + 0.2)], 0.045 * k, segs=4, col=P['dark'], jit=0, cap=False, emit=wire(0.045 * k)))
    W.append(sweep('Stay', [V(0, 0.4, 9.1), V(0, 2.0, 2.2)], 0.05 * k, segs=4, col=P['dark'], jit=0, cap=False, emit=wire(0.05 * k)))
    D.append(lathe('Sheave', [(0, -0.16 * k), (0.55 * k, -0.16 * k), (0.42 * k, 0), (0.55 * k, 0.16 * k), (0, 0.16 * k)], segs=14, cap=False, rot=(0, 90, 0), loc=tuple(head), col=P['dark'], jit=0))
    for dx in (-0.16, 0.16):
        W.append(sweep('Fall', [head + Vector((dx * k, -0.45 * k, 0)), head + Vector((dx * 0.6 * k, -0.45 * k, -4.4 * k))], 0.035 * k, segs=4, col=P['dark'], jit=0, cap=False, emit=wire(0.035 * k)))
    D.append(box('Hook', (0.5 * k, 0.32 * k, 0.8 * k), loc=tuple(head + Vector((0, -0.45 * k, -4.7 * k))), col='#b8862a', bevel=0.06 * k, jit=0))


def catapult(S, s, x, yaw, length=19.4):
    """Powder catapult: a lattice girder on a turntable, with its trolley run back to the inboard end."""
    k, P = S.k, S.pal
    o = Vector((x * k, S.Y(s), S.deck(s)))
    c, n = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
    V = lambda dx, dy, dz: o + Vector(((dx * c - dy * n) * k, (dx * n + dy * c) * k, dz * k))
    D = S.darkp
    S.hullp.append(lathe('CataSeat', [(2.1 * k, 0), (2.1 * k, 0.28 * k), (1.75 * k, 0.4 * k), (1.7 * k, 0.72 * k), (0, 0.74 * k)], segs=24, cap=False, loc=tuple(o), col=P['hull2'], jit=0))
    a, b = V(0, -length * 0.5, 1.35), V(0, length * 0.5, 1.35)
    S.wirep += girder((a, b), (1.35 * k, 1.35 * k), (1.15 * k, 1.15 * k), 12, 0.095 * k, P['steel'], name='Cata')
    for e in (-1, 1):                                                           # the two rails and the walkway beside them
        D.append(box('CataRail', (0.22 * k, length * 1.01 * k, 0.16 * k), loc=tuple(V(e * 0.68, 0, 1.98)), rot=(0, 0, yaw), col=P['gun'], jit=0))
    D.append(box('CataEnd', (1.6 * k, 0.35 * k, 1.35 * k), loc=tuple(V(0, -length * 0.5, 1.35)), rot=(0, 0, yaw), col=P['dark'], bevel=0.05 * k, jit=0))
    D.append(box('CataEnd', (1.6 * k, 0.35 * k, 1.35 * k), loc=tuple(V(0, length * 0.5, 1.35)), rot=(0, 0, yaw), col=P['dark'], bevel=0.05 * k, jit=0))
    S.hullp.append(box('Trolley', (1.5 * k, 2.3 * k, 0.34 * k), loc=tuple(V(0, length * 0.5 - 2.6, 2.24)), rot=(0, 0, yaw), col='#a8842f', bevel=0.05 * k, jit=0.02))
    for e in (-0.8, 0.8):
        for f in (-0.55, 0.55):
            D.append(sweep('Cradle', [V(f, length * 0.5 - 2.6 + e, 2.4), V(f * 0.55, length * 0.5 - 2.6 + e * 0.8, 3.1)], 0.07 * k, segs=5, col=P['steel'], jit=0))


def housing(S, secs, frames, louvres=(), rim=0.7, recess=1.3):
    """The armoured housing of the main engines. secs: (s, half width, z low, z high) in real metres, the last one is its after edge."""
    k, P = S.k, S.pal
    Q = [(S.Y(s), hw * k, a * k, b * k) for s, hw, a, b in secs]
    sh = shell('Housing', Q, caps=(True, False), col=P['hull2'], jit=0)
    split_long(sh, S.L * 0.0135)
    S.hullp.append(sh)
    y, hw, a, b = Q[-1]
    r, d = rim * k, recess * k
    # the rim turns in, and the after bulkhead lies in its shadow
    S.hullp.append(shell('Rim', [(y, hw, a, b), (y + 0.28 * k, hw - r * 0.45, a + r * 0.45, b - r * 0.45), (y + 0.22 * k, hw - r, a + r, b - r)], caps=(False, False), col=P['sup'], jit=0))
    S.darkp.append(inward(shell('Well', [(y + 0.22 * k, hw - r, a + r, b - r), (y - d, hw - r * 1.15, a + r * 1.15, b - r * 1.15)], caps=(False, False), col=P['dark'], jit=0)))
    S.darkp.append(shell('Bulkhead', [(y - d, hw - r, a + r, b - r), (y - d + 0.02 * k, hw - r * 1.05, a + r * 1.05, b - r * 1.05)], caps=(False, True), col=P['steel'], jit=0))
    for s in frames:
        hw_, a_, b_ = at_sec(Q, S.Y(s))
        o, w = 0.20 * k, 0.32 * k
        yy = S.Y(s)
        S.hullp.append(shell('Frame', [(yy - w, hw_, a_, b_), (yy - w * 0.7, hw_ + o, a_ - o, b_ + o), (yy + w * 0.7, hw_ + o, a_ - o, b_ + o), (yy + w, hw_, a_, b_)], caps=(False, False), col=P['hull2'], jit=0))
    for (s0, s1, z0, z1) in louvres:                                            # cooling louvres in the sides, slats turned aft
        for sg in (1, -1):
            hw_ = at_sec(Q, S.Y((s0 + s1) * 0.5))[0]
            S.darkp.append(box('Louvre', (0.30 * k, (s1 - s0) * k, (z1 - z0) * k), loc=(sg * hw_ * 0.992, S.Y((s0 + s1) * 0.5), (z0 + z1) * 0.5 * k), col='#0e1013', jit=0))
            n = max(4, int((s1 - s0) / 0.55))
            for i in range(n):
                S.hullp.append(box('Slat', (0.34 * k, 0.12 * k, (z1 - z0) * 1.0 * k), loc=(sg * (hw_ * 0.992 + 0.12 * k), S.Y(s0 + (s1 - s0) * (i + 0.5) / n), (z0 + z1) * 0.5 * k), rot=(0, 0, sg * 38), col=P['hull2'], jit=0))
            for zz in (z0, z1):
                S.hullp.append(box('LouvreEdge', (0.42 * k, (s1 - s0 + 0.5) * k, 0.24 * k), loc=(sg * (hw_ * 0.992 + 0.06 * k), S.Y((s0 + s1) * 0.5), zz * k), col=P['hull2'], jit=0, bevel=0.05 * k))
    return Q


def pod(S, x, z, r, s0, s1, foot_x, tip=None):
    """Outboard engine: a turned body with frames, on a pylon that grows out of the hull at foot_x. tip: end of its fin (x, s fore, s aft, z)."""
    k, P = S.k, S.pal
    L = s1 - s0
    body = [(0, 0), (0.25, 0.012), (0.48, 0.045), (0.68, 0.10), (0.83, 0.17), (0.93, 0.255), (0.985, 0.35), (1.0, 0.45), (1.0, 0.47), (1.05, 0.478), (1.05, 0.512), (1.0, 0.52),
            (1.0, 0.70), (0.95, 0.704), (0.95, 0.722), (1.0, 0.726), (1.0, 0.86), (1.05, 0.868), (1.05, 0.90), (1.0, 0.908), (0.97, 0.965), (0.90, 1.0), (0.70, 1.002)]
    for sg in (1, -1):
        def colf(co, n, fi, y0=S.Y(s0)):
            u = (co.y - y0) / (L * k)
            return hexc(P['steel']) if u > 0.905 else hexc(P['boot']) if 0.478 <= u <= 0.512 else hexc(P['hull2'])
        o = lathe('Pod', [(q * r * k, u * L * k) for q, u in body], segs=36, cap=False, rot=(-90, 0, 0), loc=(sg * x * k, S.Y(s0), z * k), col=colf, jit=0)
        S.hullp.append(o)
        # pylon: a short thick wing between hull and body
        a, b = (sg * foot_x * k, S.Y(s0 + L * 0.30), z * k), (sg * foot_x * k, S.Y(s0 + L * 0.94), z * k)
        c, d = (sg * (x - r * 0.72) * k, S.Y(s0 + L * 0.40), z * k), (sg * (x - r * 0.72) * k, S.Y(s0 + L * 0.90), z * k)
        S.hullp.append(foil('Pylon', (a, b, 0.155 * (b[1] - a[1])), (c, d, 0.150 * (d[1] - c[1])), rows=2, col=P['hull2'], jit=0))
        if tip:
            tx, ta, tb, tz = tip
            le, te = (sg * (x + r * 0.80) * k, S.Y(s0 + L * 0.42), z * k), (sg * (x + r * 0.80) * k, S.Y(s0 + L * 0.93), z * k)
            t0, t1 = (sg * tx * k, S.Y(ta), tz * k), (sg * tx * k, S.Y(tb), tz * k)
            S.hullp.append(foil('Fin', (le, te, 0.10 * (te[1] - le[1])), (t0, t1, 0.10 * (t1[1] - t0[1])), col=P['hull2'], jit=0))
            fin_marks(S, le, te, t0, t1)
            S.lightp.append(ico('TipLight', r=0.24 * k, sub=2, loc=(sg * (tx + 0.12) * k, S.Y(lerp(ta, tb, 0.30)), tz * k), col='#9dffc0' if sg < 0 else '#ff7a5c', emit=1.0, jit=0))
    S.nozzle(x, z * k, r * 0.86, s=s1 + 0.3, mirror=True)


def fin_marks(S, le, te, t0, t1, th=0.10):
    """What tells the size of a fin: the gap before its rudder, straps across it, the hinges."""
    k, P = S.k, S.pal
    le, te, t0, t1 = Vector(le), Vector(te), Vector(t0), Vector(t1)
    span = (t0 + t1 - le - te).normalized()
    for sd in (1, -1):
        def pt(c, u, out=0.0):
            a, b = le.lerp(t0, u), te.lerp(t1, u)
            ch = b - a
            n = ch.cross(span).normalized() * sd
            y = 5 * (0.2969 * math.sqrt(c) - 0.1260 * c - 0.3516 * c * c + 0.2843 * c ** 3 - 0.1036 * c ** 4)
            return a + ch * c + n * (y * th * ch.length + out * k)
        S.darkp.append(sweep('Gap', [pt(0.70, u, -0.01) for u in (0.10, 0.4, 0.7, 0.94)], 0.075 * k, segs=4, col='#101216', jit=0, cap=False))
        for u in (0.14, 0.52, 0.90):
            S.hullp.append(sweep('Strap', [pt(c, u, 0.0) for c in (0.05, 0.14, 0.28, 0.45, 0.66)], 0.085 * k, segs=4, col=P['sup'], jit=0, cap=False))
            S.hullp.append(sweep('Hinge', [pt(0.665, u, 0.03), pt(0.77, u, 0.03)], 0.13 * k, segs=6, col=P['steel'], jit=0))


def ventral(S, le, te, t0, t1):
    """The keel fin: (s, z) of root and tip in real metres."""
    k, P = S.k, S.pal
    V = lambda q: (0.0, S.Y(q[0]), q[1] * k)
    a, b, c, d = V(le), V(te), V(t0), V(t1)
    S.hullp.append(foil('Ventral', (a, b, 0.075 * (b[1] - a[1])), (c, d, 0.075 * (d[1] - c[1])), n=12, rows=6, col=P['low'], jit=0))
    fin_marks(S, a, b, c, d, 0.075)
    S.lightp.append(ico('TipLight', r=0.26 * k, sub=2, loc=(0, S.Y(lerp(t0[0], t1[0], 0.35)), (t0[1] - 0.25) * k), col=P['glow2'], emit=1.0, jit=0))


def ensign(S, s, h=7.0, w=4.2, lean=14.0):
    """Ensign staff with the fleet's own flag: the comet star in gilt on dark blue."""
    k, P = S.k, S.pal
    o = Vector((0, S.Y(s), S.deck(s)))
    d = Vector((0, math.sin(math.radians(lean)), math.cos(math.radians(lean))))
    S.wirep.append(sweep('Staff', [o, o + d * (h * k)], [0.11 * k, 0.06 * k], segs=6, col=P['steel'], jit=0, emit=wire(0.085 * k)))
    S.hullp.append(ico('Truck', r=0.16 * k, sub=2, loc=tuple(o + d * (h * k)), col='#d8b45a', jit=0))
    ht = w * 0.66
    top = o + d * ((h - 0.35) * k)
    wave = lambda u: math.sin(u * 5.2 + 0.4) * 0.34 * u
    P3 = lambda u, v: top + Vector((wave(u) * k, u * w * k, -0.10 * u * w * k)) - d * (v * ht * k)
    bm = bmesh.new()
    n, m_ = 12, 4
    G = [[bm.verts.new(P3(i / n, j / m_)) for j in range(m_ + 1)] for i in range(n + 1)]
    for i in range(n):
        for j in range(m_):
            bm.faces.new((G[i][j], G[i + 1][j], G[i + 1][j + 1], G[i][j + 1]))
    two = bmesh.ops.duplicate(bm, geom=list(bm.faces))
    bmesh.ops.reverse_faces(bm, faces=[f for f in two['geom'] if isinstance(f, bmesh.types.BMFace)])
    S.hullp.append(raw(bm, 'Flag', '#16346f'))
    q = ht * 0.40
    for sd in (1, -1):
        for pts, col in zip(comet(0.0), ('#e2bf6a', '#cfa552', '#cfa552', '#cfa552')):
            bm = bmesh.new()
            put = lambda x, y: bm.verts.new(P3(0.56 - x * q / w, 0.5 - y * q / ht) + Vector((sd * 0.045 * k, 0, 0)))
            if len(pts) > 6:
                for i in range(0, 16, 2):
                    f = bm.faces.new([put(*p) for p in ((0, 0), pts[i - 1], pts[i], pts[(i + 1) % 16])])
            else:
                bm.faces.new([put(*p) for p in pts])
            bm.normal_update()
            for f in bm.faces:
                if f.normal.x * sd < 0:
                    f.normal_flip()
            S.hullp.append(raw(bm, 'FlagStar', col))


def raw(bm, name, col, mat=HULL):
    """bmesh → object as it is, without touching the side its faces look to."""
    me = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
    paint(o, col, jit=0)
    o['mat'], o['parent'] = mat, ''
    return o


def engine_room(S, engines, hw, zb, zt, length=None, out=None, small=(), louvre=True, rim=None):
    """Housing, bulkhead and nozzles for the main engines of any ship. engines: (x, z, r) in real metres, x > 0 on both sides."""
    k, P, R = S.k, S.pal, S.real
    Ln, e = length or 0.150 * R, out if out is not None else 0.0085 * R
    cz, hh = (zb + zt) * 0.5, (zt - zb) * 0.5
    end = R + e
    form = ((0.0, 0.26, 0.24), (0.13, 0.47, 0.45), (0.26, 0.67, 0.66), (0.39, 0.825, 0.83), (0.52, 0.925, 0.935), (0.65, 0.98, 0.985), (0.79, 1.0, 1.0), (0.90, 0.985, 0.98), (0.965, 0.95, 0.94), (1.0, 0.905, 0.89))
    secs = [(end - Ln * (1 - u), hw * a, cz - hh * b, cz + hh * b) for u, a, b in form]

    def clear(s, z):
        """How far the housing stands outside the hull there (real metres)."""
        w, a, b = at_sec(secs, s)
        q = abs(z - (a + b) * 0.5) / ((b - a) * 0.5)
        return -9.0 if q >= 1 else w * (1 - q ** 4.4) ** (1 / 4.4) - hull_x(S, s, z * k) / k
    f = [end - Ln * (1 - u) for u in (0.56, 0.69, 0.82, 0.925)]
    lv = []
    if louvre:
        for i in (0, 1):
            s0, s1 = f[i] + 0.034 * Ln, f[i + 1] - 0.034 * Ln
            z0, z1 = cz - hh * 0.64, cz + hh * 0.06
            while s1 - s0 > 0.045 * Ln and min(clear(s0, z0), clear(s0, cz - hh * 0.2)) < 0.25:
                s0 += 0.004 * Ln
            while z1 - z0 > 0.1 * hh and min(clear(s0, z1), clear(s1, z1)) < 0.25:
                z1 -= 0.02 * hh
            if s1 - s0 > 0.045 * Ln and z1 - z0 > 0.36 * hh:
                lv.append((s0, s1, z0, z1))
    # a frame is worth its steel where most of it can be seen
    f = [s for s in f if sum(clear(s, cz + hh * (j / 10 - 0.9)) > 0.05 for j in range(19)) >= 9]
    print('[stern] %s frames %s louvres %s' % (S.name, ['%.1f' % s for s in f], ['%.1f-%.1f/%.1f..%.1f' % q for q in lv]))
    big = max(q[2] for q in engines)
    Q = housing(S, secs, f, louvres=lv, rim=rim or 0.26 * big, recess=0.42 * big)
    y = S.Y(end) - 0.40 * big * k
    for (x, z, q) in engines:
        S.nozzle(x, z * k, q, s=end - 0.06 * big, mirror=x != 0)
        for sg in ((1, -1) if x else (1,)):                                     # struts from the bulkhead to the throat
            for i in range(8):
                t = 2 * math.pi * (i + 0.5) / 8
                c, d = math.cos(t) * q * k, math.sin(t) * q * k
                S.darkp.append(sweep('Strut', [(sg * x * k + c * 1.10, y, z * k + d * 1.10), (sg * x * k + c * 0.90, y + 0.42 * q * k, z * k + d * 0.90)], 0.045 * q * k, segs=6, col=P['steel'], jit=0))
    for (x, z, q) in small:                                                     # little thrusters in the corners
        for sg in ((1, -1) if x else (1,)):
            S.darkp.append(lathe('Small', [(0.7 * q * k, 0), (1.0 * q * k, 0.8 * q * k), (1.12 * q * k, 2.2 * q * k), (0.95 * q * k, 2.2 * q * k), (0.6 * q * k, 0.8 * q * k)], segs=16, cap=False, rot=(-90, 0, 0), loc=(sg * x * k, y, z * k), col=P['dark'], jit=0))
            S.lightp.append(lathe('SmallGlow', [(0.70 * q * k, 1.0 * q * k), (0, 0.9 * q * k)], segs=16, cap=False, rot=(-90, 0, 0), loc=(sg * x * k, y, z * k), col=P['glow'], emit=1.0, jit=0))
    return Q


def fin4(S, pts, x=0.0, thick=1.0, col=None, mirror=False, lean=0.0, light=True):
    """A fin as Ship.fin takes it - root fore, root aft, tip aft, tip fore as (s, z in game units) - with a real section, rudder and lamp."""
    k = S.k
    for sg in ((1, -1) if mirror else (1,)):
        V4 = [Vector((0, S.Y(a), b)) for a, b in pts]
        if lean:
            zc = max(b for a, b in pts)
            m = Matrix.Translation((0, 0, zc)) @ Matrix.Rotation(math.radians(-lean * sg), 4, 'Y') @ Matrix.Translation((0, 0, -zc))
            V4 = [m @ v for v in V4]
        V4 = [v + Vector((sg * x * k, 0, 0)) for v in V4]
        le, te, t1, t0 = V4
        ch, ct = (te - le).length, (t1 - t0).length
        th = max(0.052, min(0.10, 1.6 * thick * k / ch))
        S.hullp.append(foil('Fin', (le, te, th * ch), (t0, t1, th * ct), n=10, rows=5, col=col or S.pal['hull2'], jit=0))
        fin_marks(S, le, te, t0, t1, th)
        if light:
            tip = t0.lerp(t1, 0.35)
            S.lightp.append(ico('TipLight', r=0.20 * thick ** 0.5 * k, sub=2, loc=tuple(tip + (tip - le.lerp(te, 0.35)).normalized() * (0.2 * k)), col=S.pal['glow2'], emit=1.0, jit=0))


def flight_deck(S, s0, s1, lift, turntables, inb=0.95):
    """Steel deck for the aircraft: plates over the planking, handling rails from the lift to the turntables, painted safety lines."""
    k, P = S.k, S.pal
    ss = sorted(set([s0] + [q[0] for q in S.sts if s0 < q[0] < s1] + [s0 + (s1 - s0) * i / 14 for i in range(15)] + [s1]))
    bm = bmesh.new()
    prev = None
    for s in ss:
        w = S.at(s)[0] - inb * k
        z = S.deck(s) + 0.05 * k
        row = [bm.verts.new((w * (j / 4 - 1), S.Y(s), z)) for j in range(9)]
        if prev:
            for j in range(8):
                bm.faces.new((prev[j], prev[j + 1], row[j + 1], row[j]))
        prev = row
    S.hullp.append(raw(bm, 'FlightDeck', '#6d747b'))
    z = lambda s, up: S.deck(s) + up * k
    for sg in (1, -1):                                                           # the coaming where steel meets wood, and round the edge
        S.hullp.append(sweep('Coaming', [(sg * (S.at(s)[0] - inb * k), S.Y(s), z(s, 0.06)) for s in ss], 0.10 * k, segs=4, col=P['hull2'], jit=0, cap=False))
    S.hullp.append(box('Coaming', (2 * (S.at(s0)[0] - inb * k), 0.22 * k, 0.16 * k), loc=(0, S.Y(s0), z(s0, 0.06)), col=P['hull2'], jit=0))
    ls, lw, ll = lift
    line = lambda a, b, w, col, up: S.hullp.append(sweep('Line', [Vector((a[0] * k, S.Y(a[1]), z(a[1], up))), Vector((b[0] * k, S.Y(b[1]), z(b[1], up)))], w * k, segs=4, col=col, jit=0, cap=False))
    # the lift down to the launch hall: a gap all round, a painted border
    h, v = lw * 0.5, ll * 0.5
    S.hullp.append(box('Lift', (lw * k, ll * k, 0.10 * k), loc=(0, S.Y(ls), z(ls, 0.06)), col='#5f666d', bevel=0.04 * k, jit=0))
    for (a, b) in (((-h, ls - v), (h, ls - v)), ((h, ls - v), (h, ls + v)), ((h, ls + v), (-h, ls + v)), ((-h, ls + v), (-h, ls - v))):
        line(a, b, 0.13, '#15171a', 0.03)
        line((a[0] * 1.13, ls + (a[1] - ls) * 1.10), (b[0] * 1.13, ls + (b[1] - ls) * 1.10), 0.12, '#d4a93a', 0.0)
    for (s, x, rad) in turntables:
        for sg in (1, -1):
            S.hullp.append(lathe('Ring', [((rad + 0.9) * k, 0), ((rad + 0.9) * k, 0.035 * k), ((rad + 1.15) * k, 0.035 * k), ((rad + 1.15) * k, 0)], segs=40, cap=False, loc=(sg * x * k, S.Y(s), z(s, 0.05)), col='#d5d8da', jit=0))
            for o in (-0.55, 0.55):                                              # a pair of handling rails, lift → turntable
                a, b = Vector((sg * h * 0.4, ls + v)), Vector((sg * (x - rad * 0.8), s - rad * 0.8))
                d = (b - a).normalized()
                n = Vector((-d.y, d.x)) * o
                line((a.x + n.x, a.y + n.y), (b.x + n.x, b.y + n.y), 0.065, P['steel'], 0.06)
    s = ls + v + 3.0
    while s < s1 - 6:                                                            # broken centre line
        line((0, s), (0, s + 1.6), 0.10, '#d5d8da', 0.0)
        s += 3.4


def yamato_stern(S):
    """Everything abaft the after turret of Yamato that is not hull."""
    k = S.k
    engine_room(S, [(5.25, -4.6, 3.75)], hw=13.2, zb=-11.2, zt=1.6, length=41.0, out=2.3, small=((0.0, -1.7, 0.62), (0.0, -7.9, 0.62), (9.35, -1.6, 0.54), (9.35, -8.0, 0.54)))
    pod(S, 17.0, -1.3, 2.75, 235.0, 256.0, foot_x=11.8, tip=(24.6, 250.5, 257.5, -3.4))
    ventral(S, (221.0, -10.6), (257.5, -10.6), (247.5, -20.5), (260.0, -20.5))
    flight_deck(S, 216.6, 262.4, (222.4, 7.0, 9.0), ((243.0, 10.4, 2.1),))
    for sg in (1, -1):
        catapult(S, 243.0, sg * 10.4, sg * 14.0)
        S.nofit += [(243.0 + q, sg * (10.4 - q * 0.242), 2.2) for q in (-8.5, -5.0, -1.5, 1.5, 5.0, 8.5)]
    crane(S, 257.2)
    S.nofit += [(257.2, 0.0, 3.2), (219.5, 0.0, 4.6), (225.0, 0.0, 4.6), (232.0, 5.5, 2.2), (232.0, -5.5, 2.2), (236.0, 7.5, 2.0), (236.0, -7.5, 2.0)]
    ensign(S, 262.3)


def takao_stern(S):
    engine_room(S, [(3.35, -2.6, 2.45)], hw=7.4, zb=-6.2, zt=1.0, small=((0.0, -0.85, 0.38), (0.0, -4.35, 0.38)))
    pod(S, 10.6, -0.9, 1.80, 183.0, 197.5, foot_x=6.8, tip=(15.0, 193.6, 198.8, -2.2))
    ventral(S, (172.0, -6.0), (199.5, -6.0), (192.0, -12.4), (201.5, -12.4))
    ensign(S, 203.4, h=5.6, w=3.0)


def kagero_stern(S):
    engine_room(S, [(2.2, -1.5, 1.70)], hw=4.75, zb=-4.0, zt=0.95)
    ventral(S, (99.0, -3.8), (115.5, -3.8), (110.8, -7.9), (117.2, -7.9))
    ensign(S, 118.0, h=4.2, w=2.2)


def fletcher_stern(S):
    k = S.k
    engine_room(S, [(2.4, -1.5, 1.80)], hw=5.1, zb=-4.1, zt=1.0)
    zs = -3.7 * k
    fin4(S, [(96, zs + 0.3 * k), (113, zs + 0.3 * k), (115.5, zs - 3.8 * k), (107, zs - 3.8 * k)], x=2.6, thick=0.6, col=S.pal['low'], mirror=True, lean=-18)


def hipper_stern(S):
    k = S.k
    engine_room(S, [(0.0, -2.5, 2.60), (5.65, -2.5, 2.15)], hw=9.0, zb=-6.2, zt=1.2)
    zs = -5.8 * k
    fin4(S, [(170, zs + 0.4 * k), (201, zs + 0.4 * k), (206, zs - 6.8 * k), (191, zs - 6.8 * k)], x=4.8, thick=0.9, col=S.pal['low'], mirror=True, lean=-20)


def bismarck_stern(S):
    k = S.k
    engine_room(S, [(0.0, -3.7, 3.85), (8.6, -3.7, 3.25)], hw=13.7, zb=-9.2, zt=1.8, small=((4.8, -0.75, 0.50), (4.8, -6.65, 0.50)))
    zs = -8.8 * k
    fin4(S, [(206, zs + 0.5 * k), (246, zs + 0.5 * k), (252, zs - 9.4 * k), (233, zs - 9.4 * k)], x=6.4, thick=1.2, col=S.pal['low'], mirror=True, lean=-22)


def dreadnought_stern(S):
    k = S.k
    engine_room(S, [(0.0, -4.8, 5.2), (10.9, -1.05, 3.0), (10.9, -8.55, 3.0)], hw=17.4, zb=-14.2, zt=4.6, rim=1.04, small=((5.7, 0.9, 0.62), (5.7, -10.5, 0.62)))
    zs = -12.9 * k
    fin4(S, [(282, zs + 1 * k), (338, zs + 1 * k), (347, zs - 14 * k), (320, zs - 14 * k)], x=9.4, thick=1.6, col=S.pal['low'], mirror=True, lean=-26)
    fin4(S, [(292, 2.0 * k), (336, 2.0 * k), (346, 20 * k), (327, 20 * k)], x=19.0, thick=1.4, col=S.pal['hull2'], mirror=True, lean=24)
