# Fitting-out of the capital ships: everything small enough to matter only from close by — anchor gear, bollards, vents, reels, hatches,
# splinter shields round the light guns, portholes, rafts, boats, ladders, signal flags. Built on a finished Ship (starkit.py) from its own
# numbers and exported as a second model, <name>_D, which the game shows only near the camera.
# Lengths are real metres (times S.k); s = distance from the bow, u = position down the hull side (see Ship.side).
import bpy, bmesh, math, random
from mathutils import Vector, Matrix
from starkit import *
from craft_shapes import comet

WHITE_, RUST, CANVAS, CHAIN, RAFT = '#d9dcdd', '#6b4a38', '#9b9a86', '#3a3c40', '#7d7f74'


class Fit:
    def __init__(self, S, seed):
        self.S, self.k, self.P = S, S.k, S.pal
        self.hull, self.dark, self.light, self.wire = [], [], [], list(S.railp)
        self.r = random.Random(seed)

    # —— basic pieces: positions in game units (Blender axes), sizes in real metres ——
    def cyl(self, at, r, h, col, segs=14, dark=False, cap=0.0):
        k = self.k
        prof = [(r * k, 0), (r * k, h * k)] if not cap else [(r * k, 0), (r * k, (h - cap) * k), ((r - cap) * k, h * k)]
        o = lathe('C', prof, segs=segs, loc=tuple(at), col=col, jit=0.02)
        (self.dark if dark else self.hull).append(o)

    def turned(self, at, prof, col, segs=16, dark=False, axis=None, emit=0.0):
        k = self.k
        o = lathe('T', [(r * k, z * k) for r, z in prof], segs=segs, cap=False, col=col, jit=0.02 if not emit else 0, emit=emit)
        if axis is not None:
            q = Vector((0, 0, 1)).rotation_difference(Vector(axis).normalized()).to_matrix().to_4x4()
            for v in o.data.vertices:
                v.co = q @ v.co
        for v in o.data.vertices:
            v.co += Vector(at)
        (self.light if emit else self.dark if dark else self.hull).append(o)

    def box(self, at, size, col, rot=(0, 0, 0), dark=False, bevel=0.0, emit=0.0):
        k = self.k
        o = box('B', tuple(s * k for s in size), loc=tuple(at), rot=rot, col=col, bevel=bevel * k, emit=emit, jit=0.0 if emit else 0.03)
        (self.light if emit else self.dark if dark else self.hull).append(o)

    def tube(self, pts, r, col, segs=6, dark=True):
        thin = r * self.k <= 0.33
        o = sweep('W', [Vector(p) for p in pts], r * self.k, segs=segs, col=col, jit=0, emit=wire(r * self.k) if thin else 0.0)
        (self.wire if thin else self.dark if dark else self.hull).append(o)

    def D(self, s, x, up=0.0):
        """Point on the deck (real metres)."""
        S, k = self.S, self.k
        return Vector((x * k, S.Y(s), S.deck(s) + up * k))

    def edge(self, s, sg, inb):
        """Point inb metres inboard of the deck edge."""
        p = self.S.side(s, 0, sg)
        return Vector((p.x - sg * inb * self.k, p.y, self.S.deck(s)))

    # —— fittings ——
    def bollard(self, at, along=(0, 1, 0)):
        k = self.k
        a = math.degrees(math.atan2(along[0], along[1]))
        self.box(at + Vector((0, 0, 0.08 * k)), (0.95, 2.1, 0.16), self.P['hull2'], rot=(0, 0, -a), bevel=0.04)
        d = Vector(along).normalized()
        for e in (-0.62, 0.62):
            self.turned(at + d * (e * k), [(0.34, 0.1), (0.27, 0.25), (0.27, 0.80), (0.38, 0.88), (0.38, 0.98), (0.30, 1.04), (0, 1.05)], self.P['steel'], 12, dark=True)

    def reel(self, at, yaw=0.0):
        k = self.k
        ax = Vector((math.cos(yaw), math.sin(yaw), 0))
        c = at + Vector((0, 0, 0.75 * k))
        self.turned(c - ax * (0.65 * k), [(0.0, 0), (0.62, 0), (0.62, 0.06), (0.34, 0.09), (0.36, 0.4), (0.34, 0.9), (0.34, 1.21), (0.62, 1.24), (0.62, 1.30), (0.0, 1.30)], CANVAS if self.r.random() < 0.5 else RUST, 16, dark=True, axis=ax)
        for e in (-0.72, 0.72):
            self.box(at + ax * (e * k) + Vector((0, 0, 0.42 * k)), (0.10, 0.5, 0.84), self.P['steel'], rot=(0, 0, math.degrees(yaw)), dark=True)

    def mushroom(self, at, r=0.45, h=1.0):
        self.turned(at, [(r * 0.62, 0), (r * 0.62, h * 0.62), (r * 1.08, h * 0.66), (r * 1.12, h * 0.80), (r * 0.85, h * 0.96), (0, h)], self.P['sup'], 16)

    def cowl(self, at, yaw, r=0.34, h=1.7):
        """Swan-neck ventilator."""
        k = self.k
        d = Vector((math.sin(yaw), math.cos(yaw), 0))
        z = Vector((0, 0, 1))
        P = [at, at + z * (h * 0.62 * k), at + z * (h * 0.86 * k) + d * (0.10 * k), at + z * (h * k) + d * (0.38 * k), at + z * (h * 0.95 * k) + d * (0.72 * k)]
        o = sweep('Cowl', P, [r * k, r * k, r * 1.05 * k, r * 1.2 * k, r * 1.55 * k], segs=12, col=self.P['sup'], jit=0)
        self.hull.append(o)
        self.turned(P[-1] + d * (0.012 * k), [(r * 1.38, 0), (0, 0.0)], '#0c0d0f', 12, dark=True, axis=(P[-1] - P[-2]))

    def hatch(self, at, w=1.4, l=1.7):
        k = self.k
        self.box(at + Vector((0, 0, 0.22 * k)), (w, l, 0.44), self.P['hull2'], bevel=0.05)
        self.box(at + Vector((0, 0, 0.48 * k)), (w * 0.86, l * 0.86, 0.09), self.P['sup'], bevel=0.03)
        self.turned(at + Vector((0, 0, 0.54 * k)), [(0.20, 0), (0.24, 0.04), (0.20, 0.08), (0.16, 0.04)], self.P['steel'], 12, dark=True)

    def locker(self, at, yaw=0.0, l=1.9):
        self.box(at + Vector((0, 0, 0.5 * self.k)), (0.85, l, 1.0), self.P['sup'] if self.r.random() < 0.6 else self.P['hull2'], rot=(0, 0, math.degrees(yaw)), bevel=0.06)
        self.box(at + Vector((0, 0, 1.02 * self.k)), (0.92, l + 0.07, 0.07), self.P['hull2'], rot=(0, 0, math.degrees(yaw)))

    def raft(self, c, n, l=2.6, w=1.3):
        """Life raft (an oval float with a net floor) standing against a wall whose outward normal is n."""
        k = self.k
        n = Vector(n).normalized()
        t = Vector((0, 0, 1)).cross(n).normalized()
        u = n.cross(t)
        P = []
        for i in range(29):
            a = 2 * math.pi * i / 28
            ca, sa = math.cos(a), math.sin(a)
            P.append(c + n * (0.26 * k) + t * (l * 0.5 * k * math.copysign(abs(ca) ** 0.6, ca)) + u * (w * 0.5 * k * math.copysign(abs(sa) ** 0.6, sa)))
        self.hull.append(sweep('Raft', P, 0.17 * k, segs=8, col=RAFT, jit=0, cap=False))
        for i in range(-2, 3):
            self.tube([c + n * (0.24 * k) + t * (i * l * 0.17 * k) - u * (w * 0.45 * k), c + n * (0.24 * k) + t * (i * l * 0.17 * k) + u * (w * 0.45 * k)], 0.028, CANVAS, 4)

    def ladder(self, a, b, n, w=0.55):
        """Vertical ladder from a to b on a wall with outward normal n."""
        k = self.k
        a, b, n = Vector(a), Vector(b), Vector(n).normalized()
        t = (b - a).normalized().cross(n).normalized()
        o = n * (0.16 * k)
        for e in (-1, 1):
            self.tube([a + o + t * (e * w * 0.5 * k), b + o + t * (e * w * 0.5 * k)], 0.040, self.P['steel'], 4)
        L = (b - a).length / k
        m = max(2, int(L / 0.42))
        for i in range(m):
            c = a.lerp(b, (i + 0.5) / m) + o
            self.tube([c - t * (w * 0.5 * k), c + t * (w * 0.5 * k)], 0.026, self.P['steel'], 4)

    def tub(self, pos, up, scale, r=2.75, h=1.05):
        """Splinter shield round a light gun: a ring wall open aft, stiffened outside."""
        up = Vector(up).normalized()
        q = Vector((0, 0, 1)).rotation_difference(up).to_matrix()
        R, H, w = r * scale, h * scale, 0.055 * scale
        a0, a1 = math.radians(28), math.radians(332)
        N = 24
        for col, rr, flip in ((self.P['hull2'], R, 1), (self.P['sup'], R - w, -1)):
            bm = bmesh.new()
            rows = []
            for i in range(N + 1):
                a = a0 + (a1 - a0) * i / N
                d = Vector((math.sin(a), math.cos(a), 0))
                rows.append([bm.verts.new(Vector(pos) + q @ (d * rr + Vector((0, 0, z)))) for z in (0.0, H)])
            for x, y in zip(rows[:-1], rows[1:]):
                bm.faces.new((x[0], y[0], y[1], x[1]) if flip > 0 else (x[1], y[1], y[0], x[0]))
            me = bpy.data.meshes.new('Tub')
            bm.normal_update()
            bm.to_mesh(me)
            bm.free()
            o = bpy.data.objects.new('Tub', me)
            bpy.context.scene.collection.objects.link(o)
            me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
            paint(o, col, jit=0.02)
            o['mat'], o['parent'] = HULL, ''
            self.hull.append(o)
        P = [Vector(pos) + q @ (Vector((math.sin(a), math.cos(a), 0)) * (R - w * 0.5) + Vector((0, 0, H))) for a in [a0 + (a1 - a0) * i / N for i in range(N + 1)]]
        self.hull.append(sweep('TubRim', P, 0.07 * scale, segs=6, col=self.P['hull2'], jit=0))
        for i in range(9):
            a = a0 + (a1 - a0) * (i + 0.5) / 9
            d = Vector((math.sin(a), math.cos(a), 0))
            o = box('Rib', (0.06 * scale, 0.16 * scale, H * 0.92), loc=(0, 0, 0), rot=(0, 0, -math.degrees(a)), col=self.P['hull2'], jit=0)
            for v in o.data.vertices:
                v.co = Vector(pos) + q @ (v.co + d * (R + 0.07 * scale) + Vector((0, 0, H * 0.46)))
            self.hull.append(o)
        for e in (-1, 1):                                         # ready-use lockers inside
            o = box('Ready', (0.42 * scale, 0.95 * scale, 0.62 * scale), loc=(0, 0, 0), rot=(0, 0, e * 62), col=self.P['sup'], jit=0.02, bevel=0.03 * scale)
            for v in o.data.vertices:
                v.co = Vector(pos) + q @ (v.co + Vector((e * (R - 0.42 * scale) * 0.92, -(R - 0.42 * scale) * 0.38, 0.31 * scale)))
            self.hull.append(o)

    def boat(self, c, l=9.0, w=2.5, davit=True, sg=1):
        """Ship's boat under a canvas cover, slung from a pair of davits (sg = side it hangs on)."""
        k = self.k
        rows = []
        for i in range(13):
            t = i / 12
            y = (t - 0.5) * l
            b = w * 0.5 * (math.sin(math.pi * min(1, max(0, 0.06 + 0.90 * t))) ** 0.55 if t < 0.92 else 0.72 * (1 - (t - 0.92) * 2))
            d = 1.05 * (0.55 + 0.45 * math.sin(math.pi * (0.12 + 0.8 * t)))
            sh = 0.35 * (1 - t) ** 2
            ring = []
            for j in range(9):
                a = math.pi * j / 8
                ring.append(c + Vector((math.cos(a) * b, y, -math.sin(a) ** 0.8 * d + sh * (1 - math.sin(a)))) * k)
            rows.append(ring)
        bm = bmesh.new()
        V_ = [[bm.verts.new(p) for p in r] for r in rows]
        for a, b in zip(V_[:-1], V_[1:]):
            for j in range(8):
                bm.faces.new((a[j], b[j], b[j + 1], a[j + 1]))
        o = finish(bm, 'Boat', col=self.P['sup'], jit=0)
        self.hull.append(o)
        bm = bmesh.new()
        T_ = []
        for i, r in enumerate(rows):
            ridge = (r[0] + r[-1]) * 0.5 + Vector((0, 0, (0.42 * math.sin(math.pi * (0.1 + 0.8 * i / 12)) + 0.05) * k))
            T_.append([bm.verts.new(r[0] + Vector((0, 0, 0.02 * k))), bm.verts.new(ridge), bm.verts.new(r[-1] + Vector((0, 0, 0.02 * k)))])
        for a, b in zip(T_[:-1], T_[1:]):
            for j in range(2):
                bm.faces.new((a[j], a[j + 1], b[j + 1], b[j]))
        self.hull.append(finish(bm, 'Cover', col=CANVAS, jit=0))
        if davit:
            for e in (-0.36, 0.36):
                p = c + Vector((-sg * (w * 0.5 + 0.7), e * l, -1.9)) * k
                self.tube([p, p + Vector((0, 0, 3.0 * k)), p + Vector((sg * 0.5 * k, 0, 3.7 * k)), p + Vector((sg * 1.5 * k, 0, 3.85 * k)), p + Vector((sg * (w * 0.5 + 0.75) * k, 0, 3.55 * k))], 0.13, self.P['steel'], 8)
                q = p + Vector((sg * (w * 0.5 + 0.75) * k, 0, 3.55 * k))
                self.tube([q, Vector((q.x, q.y, c.z + 0.1 * k))], 0.035, CHAIN, 4)

    def chain(self, a, b, link=0.85):
        k = self.k
        a, b = Vector(a), Vector(b)
        L = (b - a).length / k
        n = int(L / (link * 0.72))
        d = (b - a).normalized()
        side = d.cross(Vector((0, 0, 1))).normalized()
        for i in range(n):
            c = a.lerp(b, (i + 0.5) / n)
            v = side if i % 2 == 0 else Vector((0, 0, 1))
            P = [c + d * (math.cos(t) * link * 0.5 * k) + v * (math.sin(t) * link * 0.27 * k) for t in [2 * math.pi * j / 10 for j in range(11)]]
            self.dark.append(sweep('Link', P, 0.085 * k, segs=5, col=CHAIN, jit=0, cap=False))

    def capstan(self, at):
        self.turned(at, [(0.95, 0), (0.95, 0.18), (0.70, 0.24), (0.60, 0.6), (0.62, 0.95), (0.82, 1.05), (0.82, 1.25), (0.55, 1.34), (0, 1.36)], self.P['steel'], 20, dark=True)
        for i in range(8):
            a = 2 * math.pi * i / 8
            d = Vector((math.cos(a), math.sin(a), 0))
            self.box(at + d * (0.66 * self.k) + Vector((0, 0, 0.6 * self.k)), (0.10, 0.14, 0.66), self.P['dark'], rot=(0, 0, math.degrees(a)), dark=True)

    def searchlight(self, at, aim, r=0.85):
        k = self.k
        aim = Vector(aim).normalized()
        self.turned(at, [(0.42, 0), (0.42, 0.5), (0.24, 0.55), (0.24, 0.8)], self.P['steel'], 12, dark=True)
        c = at + Vector((0, 0, (0.8 + r) * k))
        self.turned(c - aim * (r * 0.75 * k), [(0, 0), (r * 0.72, 0.05), (r, r * 0.35), (r, r * 1.45), (r * 1.08, r * 1.47), (r * 1.08, r * 1.58), (r * 0.94, r * 1.58)], self.P['sup'], 22, axis=aim)
        self.turned(c + aim * (r * 0.78 * k), [(r * 0.94, 0.0), (r * 0.5, 0.06), (0, 0.08)], '#7d909a', 22, axis=aim, emit=0.6)
        t = aim.cross(Vector((0, 0, 1))).normalized()
        for e in (-1, 1):
            self.tube([at + Vector((0, 0, 0.7 * k)) + t * (e * 0.2 * k), at + Vector((0, 0, 0.9 * k)) + t * (e * r * 1.12 * k), c + t * (e * r * 1.12 * k)], 0.075, self.P['steel'], 6)

    def flags(self, a, b, n, seed):
        """A hoist of signal flags on a halyard from a (top) to b."""
        k = self.k
        a, b = Vector(a), Vector(b)
        self.tube([a, b], 0.030, '#8c8f92', 4)
        r = random.Random(seed)
        C = ['#c8342c', '#e8e6de', '#2456b0', '#e0b428', '#1c1d20']
        d = (b - a).normalized()
        aft = Vector((0, 1, 0))
        for i in range(n):
            c = a.lerp(b, 0.10 + 0.115 * i)
            h, w = 1.05 * k, 1.5 * k
            c0, c1 = r.choice(C), r.choice(C)
            bm = bmesh.new()
            rows = []
            for u in range(5):
                wob = math.sin(u * 1.5 + i) * 0.13 * k * (u / 4)
                rows.append([bm.verts.new(c + d * (v * h) + aft * (u / 4 * w) + Vector((wob, 0, -0.05 * k * u))) for v in (-0.5, 0.0, 0.5)])
            fs = []
            for p, q in zip(rows[:-1], rows[1:]):
                for j in range(2):
                    fs.append(bm.faces.new((p[j], q[j], q[j + 1], p[j + 1])))
            two = bmesh.ops.duplicate(bm, geom=fs)
            back = [f for f in two['geom'] if isinstance(f, bmesh.types.BMFace)]
            bmesh.ops.reverse_faces(bm, faces=back)
            for f in back:
                for v in f.verts:
                    pass
            me = bpy.data.meshes.new('Flag')
            bm.normal_update()
            bm.to_mesh(me)
            bm.free()
            o = bpy.data.objects.new('Flag', me)
            bpy.context.scene.collection.objects.link(o)
            me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
            style = r.randrange(3)
            paint(o, (lambda co, n_, fi: hexc(c0) if ((fi % 8) // 4 if style == 0 else (fi % 2) if style == 1 else 0) == 0 else hexc(c1)), jit=0)
            o['mat'], o['parent'] = HULL, ''
            self.hull.append(o)

    # —— on the hull side ——
    def side_frame(self, s, u, sg):
        """Point on the hull side with its outward normal and fore-and-aft tangent."""
        S = self.S
        p = S.side(s, u, sg)
        t = (S.side(s + 0.6, u, sg) - S.side(s - 0.6, u, sg)).normalized()
        v = (S.side(s, min(4.9, u + 0.12), sg) - S.side(s, max(0.0, u - 0.12), sg)).normalized()
        n = t.cross(v).normalized()
        if n.x * sg < 0:
            n = -n
        return p, n, t, v

    def porthole(self, s, u, sg, r=0.26, lit=False):
        p, n, t, v = self.side_frame(s, u, sg)
        p = p + n * (0.19 * self.k)                                # clear of the painted strip, and of plating that bulges between two frames
        self.turned(p - n * (0.12 * self.k), [(r * 1.35, -0.16), (r * 1.35, 0.20), (r * 1.12, 0.23), (r * 1.0, 0.19)], self.P['hull2'], 20, axis=n)
        self.turned(p + n * (0.035 * self.k), [(r * 1.02, 0), (0, 0.0)], self.P['glow2'] if lit else '#0d1013', 18, axis=n, emit=0.7 if lit else 0.0, dark=not lit)

    def cable(self, u, s0, s1, sg, r=0.13, out=0.16):
        P = []
        s = s0
        while s < s1:
            P.append(self.S.side(s, u, sg, out=out * self.k))
            s += 2.6
        self.tube(P, r, self.P['hull2'], 6)
        for i in range(1, len(P) - 1, 2):
            self.tube([P[i] - (P[i + 1] - P[i]).normalized() * (0.14 * self.k), P[i] + (P[i + 1] - P[i]).normalized() * (0.14 * self.k)], r * 1.5, self.P['steel'], 6)

    def anchor(self, s, u, sg):
        k = self.k
        p, n, t, v = self.side_frame(s, u, sg)
        c = p + n * (0.32 * k)
        dn = v
        self.tube([c - dn * (0.2 * k), c + dn * (2.3 * k)], 0.20, CHAIN, 8)
        self.tube([c + dn * (2.35 * k) - t * (1.15 * k), c + dn * (2.35 * k) + t * (1.15 * k)], 0.27, CHAIN, 8)
        for e in (-1, 1):
            a = c + dn * (2.35 * k) + t * (e * 1.0 * k)
            self.dark.append(sweep('Fluke', [a, a - dn * (0.8 * k) + n * (0.12 * k), a - dn * (1.75 * k) + n * (0.05 * k)], [0.24 * k, 0.22 * k, 0.06 * k], segs=6, col=CHAIN, jit=0))
        self.turned(p + n * (0.02 * k) - dn * (0.35 * k), [(0.86, 0), (0.92, 0.18), (0.70, 0.30), (0.52, 0.18), (0.50, 0.02)], self.P['hull2'], 18, axis=n)
        self.turned(p + n * (0.06 * k) - dn * (0.35 * k), [(0.52, 0), (0, 0)], '#0a0b0d', 14, axis=n, dark=True)

    def jets(self, s, u, sg):
        """Manoeuvring thrusters: an armoured box with three mouths."""
        k = self.k
        p, n, t, v = self.side_frame(s, u, sg)
        yaw = math.degrees(math.atan2(-t.x, t.y))
        m = Matrix((t, v, n)).transposed().to_4x4()
        def put(o, c):
            for q in o.data.vertices:
                q.co = c + (m @ q.co)
        o = box('Jet', (3.6 * k, 1.5 * k, 0.55 * k), col=self.P['hull2'], bevel=0.12 * k, jit=0.02)
        put(o, p + n * (0.18 * k))
        self.hull.append(o)
        for e in (-1.15, 0, 1.15):
            c = p + n * (0.44 * k) + t * (e * k)
            self.turned(c, [(0.36, -0.1), (0.44, 0.10), (0.40, 0.16), (0.30, 0.02), (0.18, -0.12)], self.P['dark'], 14, axis=n, dark=True)
            self.turned(c, [(0.24, -0.04), (0, -0.02)], self.P['glow'], 12, axis=n, emit=0.6)

    def emblem(self, s, u, sg, r):
        """The fleet's badge, raised on the bow."""
        k = self.k
        p, n, t, v = self.side_frame(s, u, sg)
        o_ = p + n * (0.10 * k)
        blue = self.S.team == 'B'
        def face(pts, col, h, em=0.0):
            bm = bmesh.new()
            vs = [bm.verts.new(o_ + t * (a * k) - v * (b * k) + n * (h * k)) for a, b in pts]
            f = bm.faces.new(vs)
            bm.normal_update()
            if f.normal.dot(n) < 0:
                bmesh.ops.reverse_faces(bm, faces=[f])
            me = bpy.data.meshes.new('Badge')
            bm.to_mesh(me)
            bm.free()
            o = bpy.data.objects.new('Badge', me)
            bpy.context.scene.collection.objects.link(o)
            me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
            paint(o, col, jit=0)
            o['mat'], o['parent'] = HULL, ''
            self.hull.append(o)
        circ = lambda q: [(math.cos(a) * q, math.sin(a) * q) for a in [2 * math.pi * i / 36 for i in range(36)]]
        if blue:
            # the comet star in gilt on dark blue, flying ahead of the ship (t points astern)
            q_ = r * 1.25
            for h, e, cols in ((0.02, 0.10, ('#1a3a80',) * 4), (0.10, 0.0, ('#e2bf6a', '#cfa552', '#cfa552', '#cfa552'))):
                for pts, col in zip(comet(e), cols):
                    if len(pts) > 6:                               # (a star is not convex: from its middle, ray by ray)
                        for i in range(0, 16, 2):
                            a_, b_, c_ = pts[i - 1], pts[i], pts[(i + 1) % 16]
                            face([(-x * q_, y * q_) for x, y in ((0, 0), a_, b_, c_)], col, h)
                    else:
                        face([(-x * q_, y * q_) for x, y in pts], col, h)
        else:
            dia = lambda q: [(q, 0), (0, q * 1.2), (-q, 0), (0, -q * 1.2)]
            face(dia(r * 1.14), WHITE_, 0.0)
            face(dia(r), '#a61f1c', 0.05)
            face([(-r * 0.62, -r * 0.30), (0, r * 0.42), (r * 0.62, -r * 0.30), (r * 0.40, -r * 0.58), (0, -r * 0.02), (-r * 0.40, -r * 0.58)], '#17161a', 0.10)


def fit_out(S, small=False):
    """Dresses a finished ship. Everything is placed from what the ship recorded while it was built: turrets, deck houses, funnels, masts."""
    R0, k0 = S.real, S.k
    guns = [(p.y / k0 + S.L * 0.5 / k0, p.x / k0, size) for (kind, p, up, f, arc, size, model, sc_) in S.hps if kind == 'MainGun' and up.z > 0]
    foredeck = (0.012 * R0, min(g[0] for g in guns) - (9.5 if not small else 3.4) * (1.0 if S.cls in ('Battleship', 'Dreadnought') else 0.72 if not small else 1.0))
    afterdeck = (max(g[0] for g in guns) + (11.0 if not small else 4.0), 0.975 * R0)
    keep = [(g[0], g[1], (11.0 if S.cls in ('Battleship', 'Dreadnought') else 7.0) if not small else 3.8) for g in guns]
    for (kind, p, up, f, arc, size, model, sc_) in S.hps:
        if kind == 'Turret' and up.z > 0.5:
            keep.append((p.y / k0 + S.L * 0.5 / k0, p.x / k0, 3.4 * sc_ / k0 + 0.8))
    keep += S.nofit
    walls = [t for t in S.tiers if not t[7] and t[6] == 0]

    def free(s, x, r=1.0):
        """Is this spot of the open deck clear of guns and deck houses?"""
        return all((s - a) ** 2 + (x - b) ** 2 > (q + r) ** 2 for a, b, q in keep) and all(not (t[0] - r < s < t[1] + r and abs(x) < t[2] + r) for t in walls) and abs(x) + r < S.at(s)[0] / k0
    houses = [(t[0] + t[8], t[1] - t[9], t[2] * (1 + (t[5][0] if isinstance(t[5], tuple) else t[5])) * 0.5, t[3], t[4]) for t in walls if t[1] - t[0] > 6 and t[4] > 2.1]
    funnels = S.stacks
    base = max(walls, key=lambda t: (t[1] - t[0]) * t[2])
    boats = []
    for s in [f[0] + d for f in funnels for d in (-9.0, 4.5)] if not small else [funnels[0][0] + 8.0]:
        x = base[2] + (2.4 if not small else 1.9)
        if x < S.at(s)[0] / k0 + 1.5 and all(abs(s - a) > q + 4.0 or abs(x - abs(b)) > q + 1.6 for a, b, q in keep) and all(abs(s - q[0]) > 9.6 for q in boats) and base[0] + 5 < s < base[1] - 5:
            boats.append((s, x, base[3] + 2.7 * k0))
    m = max(S.masts, key=lambda q: q[3] * q[2])
    flagmast = (m[0] + m[4] * 0.8, m[1] + m[2] * 0.8 * k0, m[3], m[1] + 1.0 * k0) if m[3] > 0 else None
    F = Fit(S, sum(map(ord, S.name)))
    k, R, P, r = S.k, S.real, S.pal, F.r
    sc = 0.62 if small else 1.0
    # ── forecastle: chains from the hawse pipes over the capstans, breakwater, jackstaff ──
    a, b = foredeck
    x = 1.9 * sc + 0.4
    for sg in (1, -1):
        F.turned(F.D(a + 5.0 * sc, sg * x), [(0.62, 0), (0.70, 0.16), (0.52, 0.24), (0.36, 0.12)], P['hull2'], 18)
        F.capstan(F.D(a + 16.5 * sc, sg * x))
        F.chain(F.D(a + 5.2 * sc, sg * x, 0.12), F.D(a + 15.4 * sc, sg * x, 0.20), 0.85 * (0.75 if small else 1))
        F.chain(F.D(a + 17.8 * sc, sg * x * 0.86, 0.16), F.D(a + 21.5 * sc, sg * x * 0.55, 0.10), 0.85 * (0.75 if small else 1))
        F.box(F.D(a + 9.5 * sc, sg * x, 0.10), (0.9, 1.1, 0.2), P['steel'], dark=True, bevel=0.03)
        F.anchor(a + 4.6 * sc + R * 0.018, 0.55, sg)
    F.turned(F.D(a + 21.8 * sc, 0), [(0.5, 0), (0.58, 0.12), (0.40, 0.18)], P['hull2'], 16)
    j = F.D(max(0.5, a - 1.0), 0)
    F.tube([j, j + Vector((0, -0.25 * k, 5.2 * k * sc))], 0.075, P['steel'], 8)
    F.tube([j + Vector((0, 1.7 * k * sc, 0)), j + Vector((0, -0.16 * k, 3.4 * k * sc))], 0.05, P['steel'], 6)
    # V-shaped breakwater with its brackets
    sb = b - 3.5
    hw = S.at(sb)[0] / k * 0.80
    for sg in (1, -1):
        p0, p1 = F.D(sb - 4.0 * sc, 0), F.D(sb + 1.0, sg * hw)
        d = p1 - p0
        o = box('Break', (0.14 * k, d.length, 1.35 * k * sc), loc=tuple((p0 + p1) * 0.5 + Vector((0, 0, 0.62 * k * sc))), rot=(0, 0, math.degrees(math.atan2(-d.x, d.y))), col=P['hull2'], jit=0.02)
        F.hull.append(o)
        for i in range(7):
            c = p0.lerp(p1, (i + 0.5) / 7) + Vector((0, 0.42 * k, 0.42 * k * sc))
            F.box(c, (0.10, 0.75, 0.80 * sc), P['hull2'])
    # ── along both deck edges ──
    s = a + 3.0
    while s < R * 0.965:
        for sg in (1, -1):
            q = F.edge(s, sg, 1.25 * sc)
            t = (S.side(s + 1, 0, sg) - S.side(s - 1, 0, sg))
            if free(s, abs(q.x) / k, 0.6):
                F.bollard(q, (t.x, t.y, 0))
        s += R * (0.062 if not small else 0.085)
    for (a0, b0, n) in ((foredeck[0] + 12 * sc, foredeck[1] - 5, 11 if not small else 6), (afterdeck[0] + 2, afterdeck[1] - 4, 18 if not small else 8), (foredeck[1], afterdeck[0], 14 if not small else 6)):
        for i in range(n):
            s = a0 + (b0 - a0) * (i + r.random() * 0.8) / n
            w = S.at(s)[0] / k
            q = r.random()
            xx = w * r.uniform(0.30, 0.74)
            if not free(s, xx, 1.1) or (s < a + 24 * sc and xx < 4.5 * sc):
                continue
            for sg in (1, -1):
                at = F.D(s, sg * xx)
                if q < 0.22: F.mushroom(at, 0.42 * (0.8 if small else 1))
                elif q < 0.40: F.hatch(at)
                elif q < 0.58: F.reel(at, 0.0 if sg > 0 else math.pi)
                elif q < 0.78: F.locker(at)
                else: F.cowl(at, math.pi if q < 0.9 else 0.0)
    # ── guns: a splinter shield round every light mount that stands on something flat ──
    for (kind, pos, up, fwd, arc, size, model, scale) in S.hps:
        if model.endswith('_AA'):
            F.tub(pos, up, scale)
    # ── hull sides ──
    in_bay = lambda s, z: any(a0 < s < a1 and z0 < z < z1 for (a0, a1, z0, z1) in getattr(S, 'bays', []))
    for sg in (1, -1):
        F.cable(0.20, R * 0.05, R * 0.955, sg, 0.12 * (0.7 if small else 1))
        for (s0, s1) in ((0.105, 0.30), (0.74, 0.90)):
            s = R * s0
            i = 0
            while s < R * s1:
                for u in ((0.34, 0.64) if not small else (0.42,)):
                    lit = r.random() < 0.42
                    if not in_bay(s, S.side(s, u, sg).z):
                        F.porthole(s, u, sg, 0.25 if not small else 0.19, lit=lit)
                s += 2.7 if not small else 2.2
                i += 1
        for s in ((0.13, 0.42, 0.69, 0.88) if not small else (0.14, 0.86)):
            if not in_bay(R * s, S.side(R * s, 1.32, sg).z):
                F.jets(R * s, 1.32, sg)
        F.emblem(R * 0.055 + 4.0 * sc, 0.80, sg, 1.75 * (0.75 if small else 1))
        # belt plates' butt straps
        if not small:
            s = R * 0.31
            while s < R * 0.75:
                q = [S.side(s, u, sg, out=0.30 * k) for u in (0.98, 1.2, 1.5, 1.8, 1.95)]
                F.tube(q, 0.10, P['hull2'], 4)
                s += R * 0.034
    # ── superstructure walls ──
    for (s0, s1, hw, z, h) in houses:
        L = s1 - s0
        for sg in (1, -1):
            n = max(1, int(L / 9.0))
            for i in range(n):
                s = s0 + L * (0.14 + 0.72 * (i + 0.5) / n)
                q = r.random()
                c = Vector((sg * hw * k, S.Y(s), z + h * k * 0.48))
                if q < 0.55 and h > 2.0:
                    F.raft(c + Vector((0, 0, 0.1 * k)), (sg, 0, 0), l=2.7 * (0.8 if small else 1), w=1.35 * (0.8 if small else 1))
                    if L > 24:
                        F.raft(c + Vector((0, 3.1 * k, 0.1 * k)), (sg, 0, 0))
                elif h > 2.0:
                    F.ladder((sg * hw * k, S.Y(s), z), (sg * hw * k, S.Y(s), z + (h + 0.9) * k), (sg, 0, 0))
                    # a door beside it
                    F.box(Vector((sg * (hw + 0.05) * k, S.Y(s + 1.4), z + 1.0 * k)), (0.12, 0.85, 1.75), P['hull2'], bevel=0.04)
                    F.turned(Vector((sg * (hw + 0.11) * k, S.Y(s + 1.4), z + 1.45 * k)), [(0.17, 0), (0.17, 0.03), (0, 0.03)], '#0e1114', 12, axis=(sg, 0, 0), dark=True)
    for (s, x, z) in boats:
        for sg in (1, -1):
            F.boat(Vector((sg * x * k, S.Y(s), z)), l=9.0 * sc, w=2.5 * sc, sg=sg)
    for (s, z0, h, rx, ry, rake) in funnels:
        ra = math.radians(rake)
        top = lambda f, dx, dy: Vector((dx * k, S.Y(s) + dy * k * math.cos(ra) + math.sin(ra) * h * k * f, z0 - dy * k * math.sin(ra) + math.cos(ra) * h * k * f))      # raked with the funnel
        for i, dx in enumerate((-0.62, 0.0, 0.62)):               # steam pipes up the fore side
            F.tube([top(f, dx * rx * 0.8, -ry * (1.05 if dx == 0 else 0.86)) for f in (0.02, 0.5, 1.02)], 0.20 * sc, P['steel'], 8)
        for sg in (1, -1):
            F.ladder(top(0.05, sg * rx * 1.02, 0), top(0.95, sg * rx * 0.97, 0), (sg, 0, 0))
            for i in range(3):
                F.cowl(Vector((sg * (rx + 1.6) * k, S.Y(s + (i - 1) * ry * 0.8), z0 + 0.4 * k)), math.pi if i else 0.0, r=0.42 * sc, h=2.4 * sc)
        ring = [top(0.70, math.cos(t) * rx * 1.04, math.sin(t) * ry * 1.04) for t in [2 * math.pi * i / 24 for i in range(25)]]
        F.hull.append(sweep('Hoop', ring, 0.10 * k * sc, segs=6, col=P['hull2'], jit=0, cap=False))
        for i in range(7):                                        # bars over the uptake
            t = -0.8 + 1.6 * i / 6
            e = math.sqrt(max(0.0, 1 - t * t))
            F.tube([top(1.0, -rx * 0.86 * e, ry * t * 0.86), top(1.03, 0, ry * t * 0.86), top(1.0, rx * 0.86 * e, ry * t * 0.86)], 0.07 * sc, P['steel'], 5)
    if flagmast:
        s, zt, yd, zf = flagmast
        for sg in (1, -1):
            a_ = Vector((sg * yd * 0.86 * k, S.Y(s), zt))
            F.flags(a_, Vector((sg * yd * 1.05 * k, S.Y(s + 5.5), zf)), 5, 7 + sg)
            F.flags(a_ - Vector((sg * yd * 0.34 * k, 0, 0)), Vector((sg * yd * 0.70 * k, S.Y(s + 5.0), zf)), 3, 17 + sg)
    # aerials: from yard to yard between the masts, and down to the after deck
    tops = sorted(((q[0] + q[4], q[1] + q[2] * 0.93 * k, max(q[3], 1.2)) for q in S.masts), key=lambda q: q[0])
    if len(tops) > 1:
        (sa, za, ya), (sb_, zb_, yb) = max(((p, q) for p in tops for q in tops if q[0] > p[0] + 6), key=lambda e: e[1][0] - e[0][0])
        for u in (-0.9, -0.3, 0.3, 0.9):
            p, q = Vector((u * ya * k, S.Y(sa), za)), Vector((u * yb * k, S.Y(sb_), zb_))
            sag = 0.02 * (q - p).length
            F.tube([p.lerp(q, t) - Vector((0, 0, sag * 4 * t * (1 - t))) for t in (0, 0.2, 0.4, 0.6, 0.8, 1)], 0.022, '#26282c', 4)
            for t in (0.04, 0.96):
                F.tube([p.lerp(q, t), p.lerp(q, t + 0.012)], 0.075, '#d8d4c6', 6)
        for u in (-0.6, 0.6):
            q = Vector((u * yb * k, S.Y(sb_), zb_))
            g = F.D(min(sb_ + (R - sb_) * 0.62, R * 0.955), u * 3.2, 1.6)
            F.tube([q, q.lerp(g, 0.5) - Vector((0, 0, 0.018 * (g - q).length)), g], 0.022, '#26282c', 4)
            F.tube([g - Vector((0, 0, 1.6 * k)), g], 0.06, P['steel'], 6)
    for (s, x, z) in S.lamps:
        for sg in ((1, -1) if x else (1,)):
            F.searchlight(Vector((sg * x * k, S.Y(s), z)), (sg * 0.8, -0.55, 0.12), 0.95 * sc)
    out = []
    for nm, obs, mat in (('Hull', F.hull, HULL), ('Dark', F.dark, DARK), ('Lights', F.light, GLOW), ('Wires', F.wire, WIRES)):
        if obs:
            out.append(join(nm, obs, mat=mat))
    return out
