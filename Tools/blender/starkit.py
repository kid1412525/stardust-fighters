# starkit — warship parts on top of fablekit (run inside Blender: Blender -b --python ships.py).
#
# Ships are built at game scale (metres). Blender axes: bow at -Y, stern at +Y, +Z up, waterline z = 0.
# Stations/positions are given in "real" metres from the bow (s) and scaled by the ship's factor k.
# A ship model has three static parts: Hull (mat 0), Dark (mat 1: funnel caps, masts, nozzles), Lights (mat 2: emissive).
# Turrets are separate little models placed by the game at the hardpoints recorded here.
# Vertex colour 4th channel: 0 = plain, WIN (≈0.12) = "window zone" (the hull shader sprinkles lit windows), ≥0.5 = emissive.
import bpy, bmesh, math, os, sys, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from fablekit import *
import fablekit as fk
from mathutils import Vector, Matrix, Euler

HULL, DARK, GLOW, GLASS, WIRES = 0, 1, 2, 3, 4
WIN = 0.12
PORTS = 0.075     # the belt of scuttles along the hull: from near by the detail model has real ones there, the shader only gives their shimmer from afar

PAL = {
    'B': dict(hull='#8d949b', hull2='#767e87', sup='#9aa1a8', low='#26334e', boot='#dfe3e6', deck='#b99c6b', lino='#7d4c39',
              dark='#2b2e34', gun='#5d646c', glow='#56ccff', glow2='#c9f2ff', accent='#2c6bd0', steel='#6c737b'),
    'R': dict(hull='#62676d', hull2='#4c5157', sup='#72777d', low='#471a1d', boot='#17181b', deck='#97774e', lino='#3d4046',
              dark='#202125', gun='#484c52', glow='#ff5722', glow2='#ffd2a6', accent='#a82323', steel='#55595f'),
}


def wire(r):
    """Vertex mark of a wire, rail or lattice bar of radius r (game units): Hull.shader keeps it about a pixel wide in the distance."""
    return (4 + max(1, min(8, round(r / 0.04)))) / 255.0


def lerp(a, b, t):
    return a + (b - a) * t


def prism(name, pts, z0, z1, top=1.0, shift=(0.0, 0.0), **kw):
    """Extrude an XY outline (CCW seen from above) from z0 to z1; the top outline is scaled about the centroid by `top`
    (number or (sx, sy)) and moved by `shift`."""
    bm = bmesh.new()
    cx = sum(p[0] for p in pts) / len(pts)
    cy = sum(p[1] for p in pts) / len(pts)
    tx, ty = top if isinstance(top, (tuple, list)) else (top, top)
    b = [bm.verts.new((x, y, z0)) for x, y in pts]
    t = [bm.verts.new((cx + (x - cx) * tx + shift[0], cy + (y - cy) * ty + shift[1], z1)) for x, y in pts]
    bm.faces.new(t)
    bm.faces.new(list(reversed(b)))
    n = len(pts)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((b[i], b[j], t[j], t[i]))
    return finish(bm, name, **kw)


def plan(y0, y1, hw, nose=0.0, tail=0.0, nw=0.5, tw=0.5):
    """Deck-house outline between y0 (fore) and y1 (aft), half-width hw, with chamfered nose / tail."""
    pts = []
    if nose > 0:
        pts += [(-hw * nw, y0), (hw * nw, y0), (hw, y0 + nose)]
    else:
        pts += [(-hw, y0), (hw, y0)]
    if tail > 0:
        pts += [(hw, y1 - tail), (hw * tw, y1), (-hw * tw, y1), (-hw, y1 - tail)]
    else:
        pts += [(hw, y1), (-hw, y1)]
    if nose > 0:
        pts += [(-hw, y0 + nose)]
    return pts


def tube_y(name, y0, y1, r0, r1, x=0.0, z=0.0, segs=8, **kw):
    """Round tube along Y from y0 to y1 (radius r0 → r1)."""
    return lathe(name, [(r0, 0), (r1, abs(y1 - y0))], segs=segs, rot=(90 if y1 < y0 else -90, 0, 0), loc=(x, y0, z), **kw)


# ───────────────────────── stations ─────────────────────────
def stations(Lr, B, D, Dl, n=22, entry=0.40, run=0.26, stern_w=0.55, sheer_bow=0.32, sheer_stern=0.0, dip=None,
             flare=0.38, keel_w=0.42, cut_bow=0.45, cut_stern=0.62, full=1.0, stern_keel_w=None):
    """Hull sections in real metres: (s, half beam at deck, deck z, half beam at waterline, keel z, keel half width)."""
    out = []
    for i in range(n + 1):
        t = (i / n)
        t = t ** 1.12 if t < 0.5 else t     # a little denser toward the bow
        if t < entry:
            u = t / entry
            f = (1 - (1 - u) ** 2.1) ** (0.82 * full)
        elif t > 1 - run:
            u = (t - (1 - run)) / run
            f = 1 - (1 - stern_w) * u ** 2.0
        else:
            f = 1.0
        bd = max(B * 0.5 * f, 0.22)
        zd = D * (1 + sheer_bow * max(0.0, 1 - t / 0.30) ** 2 + sheer_stern * max(0.0, (t - 0.8) / 0.2) ** 2)
        if dip:
            zd -= D * dip[1] * math.exp(-((t - dip[0]) / dip[2]) ** 2)
        fl = flare * max(0.0, 1 - t / entry) ** 1.4
        bw = max(bd * (1 - fl) * 0.965, 0.18)
        g = 1.0
        if t < 0.14:
            g = lerp(cut_bow, 1.0, (t / 0.14) ** 0.7)
        if t > 0.78:
            g = lerp(1.0, cut_stern, ((t - 0.78) / 0.22) ** 1.4)
        kw_ = keel_w
        if stern_keel_w is not None and t > 0.7:
            kw_ = lerp(keel_w, stern_keel_w, (t - 0.7) / 0.3)
        out.append((t * Lr, bd, zd, bw, -Dl * g, bw * kw_))
    return out


class Ship:
    def __init__(self, name, team, cls, L, real):
        self.name, self.team, self.cls, self.L, self.real = name, team, cls, float(L), float(real)
        self.k = L / real
        self.pal = PAL[team]
        self.hullp, self.darkp, self.lightp = [], [], []
        self.wirep, self.railp = [], []        # thin things: in the ship herself / only near by (fitout.py takes them)
        self.hps = []          # (kind, pos(blender), up, fwd, arc, size, model, scale)
        self.spheres = []      # (centre(blender), radius)
        self.sts = None
        self.tiers, self.stacks, self.masts, self.lamps = [], [], [], []      # what was built, for fitout.py
        self.nofit = []        # places on deck to keep free of small fittings: (s, x, radius) in real metres

    # —— coordinate helpers (inputs in real metres) ——
    def Y(self, s):
        return s * self.k - self.L * 0.5

    def m(self, v):
        return v * self.k

    def at(self, s):
        """Interpolated station at s (real metres) → scaled (bd, zd, bw, zk, bk)."""
        st = self.sts
        if s <= st[0][0]:
            a = st[0]
            return tuple(v * self.k for v in a[1:])
        for a, b in zip(st[:-1], st[1:]):
            if a[0] <= s <= b[0]:
                u = (s - a[0]) / max(b[0] - a[0], 1e-6)
                return tuple(lerp(a[i], b[i], u) * self.k for i in range(1, 6))
        return tuple(v * self.k for v in st[-1][1:])

    def deck(self, s):
        return self.at(s)[1]

    def keel(self, s):
        return self.at(s)[3]

    def side(self, s, u, sign=1, out=0.0):
        """Point on the hull side at station s; u: 0 deck edge, 1 knuckle, 2 waterline, 3 bilge, 4 chine, 5 keel edge."""
        bd, zd, bw, zk, bk = self.at(s)
        pts = self._side(bd, zd, bw, zk, bk)
        i = min(int(u), len(pts) - 2)
        f = u - i
        x = lerp(pts[i][0], pts[i + 1][0], f) + out
        z = lerp(pts[i][1], pts[i + 1][1], f)
        return Vector((sign * x, self.Y(s) + self._yshift(s, z, zd, zk), z))

    @staticmethod
    def _side(bd, zd, bw, zk, bk):
        return [(bd, zd), (bd * 0.5 + bw * 0.5, zd * 0.40), (bw, 0.0), (bw * 0.93 + bk * 0.07, zk * 0.38),
                (bk + (bw - bk) * 0.36, zk * 0.82), (bk, zk)]

    def _yshift(self, s, z, zd, zk):
        t = s / self.real
        kb = max(0.0, 1 - t / 0.14) ** 2
        if z >= 0:
            return -self.rake * self.k * kb * (z / max(zd, 1e-3))
        return self.forefoot * self.k * kb * (z / min(zk, -1e-3))

    # —— hull ——
    def hull(self, sts, deck_col, rake=6.0, forefoot=8.0, glowline=True, bootline=True):
        self.sts, self.rake, self.forefoot = sts, rake, forefoot
        P = self.pal
        bm = bmesh.new()
        rings = []
        for (s, bd, zd, bw, zk, bk) in sts:
            k = self.k
            side = self._side(bd * k, zd * k, bw * k, zk * k, bk * k)
            y0 = self.Y(s)
            ys = [y0 + self._yshift(s, z, zd * k, zk * k) for _, z in side]
            ring = [bm.verts.new((x, ys[i], z)) for i, (x, z) in enumerate(side)]
            ring += [bm.verts.new((-x, ys[i], z)) for i, (x, z) in reversed(list(enumerate(side)))]
            rings.append(ring)
        mcount = len(rings[0])
        for a, b in zip(rings[:-1], rings[1:]):
            for i in range(mcount):
                j = (i + 1) % mcount
                bm.faces.new((a[i], b[i], b[j], a[j]))
        bm.faces.new(rings[0])
        bm.faces.new(list(reversed(rings[-1])))
        ob = finish(bm, 'HullShell', col='#ffffff', jit=0.0)
        me = ob.data
        cz = [p.center.z for p in me.polygons]
        cn = [p.normal.z for p in me.polygons]
        up, up2, low, dk = hexc(P['hull']), hexc(P['hull2']), hexc(P['low']), hexc(deck_col)
        zmax = max(v.co.z for v in me.vertices)
        zmin = min(v.co.z for v in me.vertices)

        def colf(co, n, fi):
            if cn[fi] > 0.8 and cz[fi] > 0.5:
                return dk
            if cz[fi] < 0:
                t = min(1.0, co.z / zmin)
                return mix(low, shade(low, 0.72), t)
            t = max(0.0, min(1.0, co.z / zmax))
            return mix(up2, up, t)
        paint(ob, colf, jit=0.035)
        split_long(ob, self.L * 0.0135)
        self.hullp.append(ob)
        s0, s1 = sts[0][0], sts[-1][0]
        if bootline:
            self.hullp.append(self.strip('Boot', s0 + 0.004 * self.real, s1, 2.0, 2.22, P['boot'], out=0.12))
        if glowline:
            self.darkp.append(self.strip('GlowBed', self.real * 0.095, self.real * 0.97, 2.425, 2.555, P['dark'], out=0.10))
            self.lightp.append(self.strip('GlowLine', self.real * 0.10, self.real * 0.965, 2.468, 2.512, P['glow'], out=0.17, emit=1.0))
        # collision spheres down the length
        s = 0.0
        while s < self.real:
            bd, zd, bw, zk, bk = self.at(s)
            r = max(bd, (zd - zk) * 0.5) * 1.02
            r = max(r, 0.035 * self.L)
            self.spheres.append((Vector((0, self.Y(s), (zd + zk) * 0.5)), r))
            s += max(r * 1.15, 0.02 * self.L) / self.k
        return ob

    def strip(self, name, s0, s1, u0, u1, col, out=0.15, emit=0.0, both=True, mat=None):
        """Band following the hull side between side-params u0..u1 (see side())."""
        ss = [s for s in [st[0] for st in self.sts] if s0 < s < s1]
        ss = [s0] + ss + [s1]
        bm = bmesh.new()
        for sign in ((1, -1) if both else (1,)):
            prev = None
            for s in ss:
                a = bm.verts.new(self.side(s, u0, sign, out))
                b = bm.verts.new(self.side(s, u1, sign, out))
                if prev:
                    bm.faces.new((prev[0], a, b, prev[1]))
                prev = (a, b)
        return split_long(finish(bm, name, col=col, emit=emit, jit=0.0 if emit else 0.03), self.L * 0.0135)

    def decal(self, name, rows, col, sign=1, out=0.25, emit=0.0):
        """Painted patch on the hull side. rows: [(u, s_fore, s_aft), ...] from top to bottom."""
        bm = bmesh.new()
        prev = None
        for (u, sa, sb) in rows:
            a = bm.verts.new(self.side(sa, u, sign, out))
            b = bm.verts.new(self.side(sb, u, sign, out))
            if prev:
                bm.faces.new((prev[0], prev[1], b, a))
            prev = (a, b)
        return finish(bm, name, col=col, emit=emit, jit=0.0)

    # —— superstructure pieces (s in real metres from the bow, sizes in real metres, z0 absolute game z unless rel) ——
    def house(self, s0, s1, hw, z0, h, nose=0.0, tail=0.0, top=1.0, col=None, emit=WIN, nw=0.5, tw=0.5, shift=0.0, x=0.0, jit=0.05, kind='hull', down=False, detail=True):
        """Deck house tier; returns the z of its far face. down=True hangs it below z0 (ventral structures)."""
        k = self.k
        self.tiers.append((s0, s1, hw, z0, h, top, x, down, nose, tail))
        pts = plan(self.Y(s0), self.Y(s1), hw * k, nose * k, tail * k, nw, tw)
        if x:
            pts = [(px + x * k, py) for px, py in pts]
        bev = min(0.42, h * 0.14, hw * 0.16) * k        # chamfered edges catch the light
        if down:
            cx = sum(p[0] for p in pts) / len(pts)
            cy = sum(p[1] for p in pts) / len(pts)
            tx, ty = top if isinstance(top, (tuple, list)) else (top, top)
            small = [(cx + (px - cx) * tx, cy + (py - cy) * ty + shift * k) for px, py in pts]
            ob = prism('House', small, z0 - h * k, z0, top=(1 / tx, 1 / ty), shift=(0, -shift * k), col=col or self.pal['hull2'], emit=emit, jit=jit, bevel=bev)
        else:
            ob = prism('House', pts, z0, z0 + h * k, top=top, shift=(0, shift * k), col=col or self.pal['sup'], emit=emit, jit=jit, bevel=bev)
        (self.hullp if kind == 'hull' else self.darkp).append(ob)
        if detail and kind == 'hull':
            self._dress(s0, s1, hw, z0, h, top, shift, x, down, pts)
        return z0 - h * k if down else z0 + h * k


    def _dress(self, s0, s1, hw, z0, h, top, shift, x0, down, pts):
        """Fine detail on a deck-house tier: an overhanging walkway at its top, ribs / lockers / pipe runs / lamps on the
        walls and small fittings round the roof edge. Seeded from the tier's own numbers, mirrored port/starboard."""
        k, P = self.k, self.pal
        L = s1 - s0
        if L < 5.0 or h < 1.8 or hw < 2.0:
            return
        rng = random.Random(int(s0 * 131 + s1 * 71 + hw * 977 + abs(z0) * 13 + h * 7))
        tx, ty = top if isinstance(top, (tuple, list)) else (top, top)
        sg_z = -1 if down else 1
        zc = lambda t: z0 + sg_z * h * k * t
        wall = lambda t: hw * (1 - (1 - tx) * t)                      # half-width (real m) at relative height t
        ys = lambda s, t: self.Y(s) + shift * k * t * (1 if not down else -1)
        # walkway round the top of the tier
        if not down and h >= 2.2 and hw >= 2.6:
            cx = sum(q[0] for q in pts) / len(pts)
            cy = sum(q[1] for q in pts) / len(pts)
            fx, fy = 1 + 0.75 / hw, 1 + 0.75 / (L * 0.5)
            ledge = [(cx + (px - cx) * tx * fx, cy + (py - cy) * ty * fy + shift * k) for px, py in pts]
            self.hullp.append(prism('Ledge', ledge, zc(1) - 0.30 * k, zc(1) + 0.03 * k, col=P['hull2'], emit=0.0, jit=0.03, bevel=0.07 * k))
        n = max(2, int(L / 4.6))
        for i in range(n):
            s = s0 + L * 0.10 + L * 0.80 * (i + rng.random() * 0.7) / n
            kind = rng.random()
            t = rng.uniform(0.22, 0.78)
            for sg in (1, -1):
                xw = (x0 + sg * wall(t)) * k
                if kind < 0.30:        # vertical rib
                    self.hullp.append(box('Rib', (0.55 * k, 0.75 * k, h * 0.84 * k), loc=((x0 + sg * wall(0.5)) * k, ys(s, 0.5), zc(0.5)), col=P['hull2']))
                elif kind < 0.55:      # locker / sponson
                    ln = rng.uniform(1.6, 3.4) if sg == 1 else ln
                    self.hullp.append(box('Locker', (1.5 * k, ln * k, 1.15 * k), loc=(xw, ys(s, t), zc(t)), col=P['sup'], bevel=0.06 * k))
                elif kind < 0.78:      # pipe run
                    ln = rng.uniform(3.5, 8.0) if sg == 1 else ln
                    self.darkp.append(box('Pipe', (0.34 * k, ln * k, 0.34 * k), loc=(xw + sg * 0.16 * k, ys(s, t), zc(t)), col=P['steel']))
                    self.darkp.append(box('PipeClamp', (0.55 * k, 0.5 * k, 0.6 * k), loc=(xw + sg * 0.1 * k, ys(s, t), zc(t)), col=P['dark']))
                else:                  # work lamp
                    self.darkp.append(box('LampArm', (0.9 * k, 0.22 * k, 0.22 * k), loc=(xw + sg * 0.3 * k, ys(s, t), zc(t)), col=P['dark']))
                    self.lightp.append(box('Lamp', (0.42 * k, 0.42 * k, 0.42 * k), loc=(xw + sg * 0.78 * k, ys(s, t), zc(t)), col=P['glow2'], emit=1.0, jit=0))
        if down:
            return
        m = max(1, int(L / 8.0))
        for i in range(m):
            s = s0 + L * 0.15 + L * 0.70 * (i + rng.random() * 0.8) / m
            kind = rng.random()
            u = rng.uniform(0.60, 0.80)
            sz = (rng.uniform(0.9, 2.0), rng.uniform(1.0, 2.6), rng.uniform(0.6, 1.3))
            ah = rng.uniform(2.6, 5.5)
            for sg in (1, -1):
                xr = (x0 + sg * hw * tx * u) * k
                if kind < 0.5:
                    self.hullp.append(box('RoofBox', (sz[0] * k, sz[1] * k, sz[2] * k), loc=(xr, ys(s, 1), zc(1) + sz[2] * k * 0.5), col=P['hull2'], bevel=0.05 * k))
                elif kind < 0.8:
                    self.darkp.append(cyl('Vent', 0.5 * k, sz[2] * 1.2 * k, segs=10, loc=(xr, ys(s, 1), zc(1)), col=P['steel']))
                else:
                    self.wirep.append(box('Whip', (0.13 * k, 0.13 * k, ah * k), loc=(xr, ys(s, 1), zc(1) + ah * k * 0.5), col=P['dark'], emit=wire(0.065 * k), jit=0))

    def rails(self, f0=0.035, f1=0.975, step=3.4, height=1.15, tail=()):
        """Guard rails along both deck edges: stanchions and two rails (thin beams; one mesh). tail: from its first station on the rails follow every bend of the stern and go across it."""
        k, P = self.k, self.pal
        bm = bmesh.new()

        def beam(a, b, w):
            d = (b - a)
            if d.length < 1e-5:
                return
            d.normalize()
            side = d.cross(Vector((0, 0, 1)))
            if side.length < 1e-4:
                side = Vector((1, 0, 0))
            side.normalize()
            upv = side.cross(d).normalized()
            ra = [bm.verts.new(a + side * (w * sx) + upv * (w * sy)) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
            rb = [bm.verts.new(b + side * (w * sx) + upv * (w * sy)) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
            for i in range(4):
                j = (i + 1) % 4
                bm.faces.new((ra[i], ra[j], rb[j], rb[i]))
            bm.faces.new(list(reversed(ra)))
            bm.faces.new(rb)
        s = self.real * f0
        ss = []
        while s <= self.real * f1:
            if not tail or s < tail[0] - step * 0.4:
                ss.append(s)
            s += step
        n = len(ss)
        if tail:
            last = self.real - 0.22
            ss += [q[0] for q in self.sts if tail[0] - 0.1 < q[0] < last - 0.2] + [last]
        ends = []
        for sign in (1, -1):
            prev = post = None
            for i, s in enumerate(ss):
                base = self.side(s, 0, sign, out=-0.22 * k)
                topv = base + Vector((0, 0, height * k))
                if i < n or post is None or i == len(ss) - 1 or (base - post).length > step * 0.62 * k:
                    beam(base, topv, 0.07 * k)
                    post = base
                if prev is not None:
                    beam(prev[1], topv, 0.055 * k)
                    beam(prev[0] + Vector((0, 0, height * k * 0.52)), base + Vector((0, 0, height * k * 0.52)), 0.045 * k)
                prev = (base, topv)
            ends.append(prev)
        if tail:
            beam(ends[0][1], ends[1][1], 0.055 * k)
            half = Vector((0, 0, height * k * 0.52))
            beam(ends[0][0] + half, ends[1][0] + half, 0.045 * k)
            m = max(2, round((ends[0][0] - ends[1][0]).length / (step * 0.8 * k)))
            for i in range(1, m):
                beam(ends[0][0].lerp(ends[1][0], i / m), ends[0][1].lerp(ends[1][1], i / m), 0.07 * k)
        self.railp.append(finish(bm, 'Rails', col=P['steel'], jit=0.0, emit=wire(0.055 * k)))

    def boxr(self, s, x, z, size, col=None, emit=0.0, rot=(0, 0, 0), kind='hull', mirror=False):
        k = self.k
        for sg in ((1, -1) if mirror else (1,)):
            ob = box('Box', (size[0] * k, size[1] * k, size[2] * k), loc=(sg * x * k, self.Y(s), z + size[2] * k * 0.5),
                     rot=(rot[0], rot[1] * sg, rot[2] * sg), col=col or self.pal['sup'], emit=emit,
                     bevel=(min(size) * 0.12 if min(size) > 0.9 and not emit else 0.0))
            (self.hullp if kind == 'hull' else self.darkp if kind == 'dark' else self.lightp).append(ob)

    def rangefinder(self, s, z, half, r):
        """The long arm of a stereoscopic rangefinder athwart a tower: tapering tube, hooded ends with their lenses, bands and a turning drum. z = bottom, sizes in real metres."""
        k, P = self.k, self.pal
        y, zc = self.Y(s), z + r * k
        for sg in (-1, 1):
            self.hullp.append(lathe('RfArm', [(r * 1.25 * k, 0), (r * 1.18 * k, half * 0.24 * k), (r * 0.98 * k, half * 0.27 * k), (r * 0.80 * k, (half - 2.2 * r) * k), (r * 1.02 * k, (half - 2.05 * r) * k), (r * 1.02 * k, (half + 0.1 * r) * k), (r * 0.84 * k, (half + 0.35 * r) * k), (0, (half + 0.4 * r) * k)],
                                    segs=22, rot=(0, sg * 90, 0), loc=(0, y, zc), col=P['hull2'], jit=0))
            for f in (0.42, 0.58, 0.74):
                rr = (0.98 - 0.18 * (f - 0.27) / 0.6) * r
                self.hullp.append(lathe('RfBand', [(rr * k, (half * f - 0.12) * k), (rr * 1.09 * k, (half * f - 0.09) * k), (rr * 1.09 * k, (half * f + 0.09) * k), (rr * k, (half * f + 0.12) * k)], segs=22, cap=False, rot=(0, sg * 90, 0), loc=(0, y, zc), col=P['hull2'], jit=0))
            at = (sg * (half - 0.95 * r) * k, y, zc)
            self.hullp.append(lathe('RfHood', [(r * 0.72 * k, 0), (r * 0.72 * k, r * 1.6 * k), (r * 0.56 * k, r * 1.6 * k), (r * 0.52 * k, r * 1.25 * k)], segs=18, cap=False, rot=(90, 0, 0), loc=at, col=P['hull2'], jit=0))
            self.darkp.append(lathe('RfLens', [(r * 0.54 * k, r * 1.28 * k), (0, r * 1.36 * k)], segs=18, cap=False, rot=(90, 0, 0), loc=at, col='#0b1016', jit=0))
        self.hullp.append(cyl('RfDrum', r * 2.1 * k, r * 2.5 * k, segs=26, loc=(0, y, z - 0.25 * r * k), col=P['sup']))

    def radar(self, s, x, z, w, h):
        """A mattress aerial, both sides: frame, bars, rows of dipoles standing out in front of it, a stay behind. z = bottom, real metres."""
        k, P = self.k, self.pal
        for sg in (-1, 1):
            c = Vector((sg * x * k, self.Y(s), z + h * 0.5 * k))
            add = lambda n_, size, off, col: self.darkp.append(box(n_, tuple(v * k for v in size), loc=tuple(c + Vector(off) * k), col=col, jit=0))
            for e in (-1, 1):
                add('RaFrame', (w, 0.16, 0.16), (0, 0, e * h * 0.5), P['steel']); add('RaFrame', (0.16, 0.16, h), (e * w * 0.5, 0, 0), P['steel'])
            for i in range(1, 8): add('RaBar', (0.05, 0.06, h), (w * (i / 8 - 0.5), 0, 0), P['steel'])
            for j in range(1, 6): add('RaBar', (w, 0.06, 0.05), (0, 0, h * (j / 6 - 0.5)), P['steel'])
            for i in range(4):
                for j in range(3):
                    o = (w * ((i + 0.5) / 4 - 0.5), -0.34, h * ((j + 0.5) / 3 - 0.5))
                    add('RaDip', (w * 0.17, 0.07, 0.07), o, P['dark']); add('RaArm', (0.05, 0.34, 0.05), (o[0], -0.17, o[2]), P['steel'])
            add('RaStay', (0.18, 1.0, 0.18), (0, 0.5, -h * 0.30), P['steel']); add('RaStay', (0.18, 1.0, 0.18), (0, 0.5, h * 0.18), P['steel'])

    def funnel(self, s, z0, h, rx, ry, rake=12.0, x=0.0, cap=0.18, col=None, segs=20, flare=1.0):
        k = self.k
        P = self.pal
        self.stacks.append((s, z0, h, rx, ry, rake))
        body = lathe('Funnel', [(1.0 * flare, 0), (1.0, 0.15), (0.94, 1 - cap)], segs=segs, cap=False,
                     scale=(rx * k, ry * k, h * k), rot=(-rake, 0, 0), loc=(x * k, self.Y(s), z0), col=col or P['sup'], emit=0.0)
        self.darkp.append(lathe('FunnelBand', [(1.03, 0.52), (1.03, 0.58)], segs=segs, cap=False, scale=(rx * k, ry * k, h * k), rot=(-rake, 0, 0), loc=(x * k, self.Y(s), z0), col=P['dark']))
        capo = lathe('FunnelCap', [(0.94, 1 - cap), (0.96, 1.0), (0.80, 1.0), (0.78, 0.9), (0.0, 0.9)], segs=segs, cap=False,
                     scale=(rx * k, ry * k, h * k), rot=(-rake, 0, 0), loc=(x * k, self.Y(s), z0), col=P['dark'])
        self.hullp.append(body)
        self.darkp.append(capo)
        return body

    def mast(self, s, z0, h, spread=3.0, r=0.35, yard=5.0, lean=0.0, legs=3, x=0.0):
        k = self.k
        P = self.pal
        y = self.Y(s)
        self.masts.append((s, z0, h, yard, lean))
        top = Vector((x * k, y + lean * k, z0 + h * k))
        obs = [sweep('Mast', [(x * k, y, z0), top], [r * k, r * 0.6 * k], segs=8, col=P['steel'])]
        if legs >= 3:
            for sg in (-1, 1):
                obs.append(sweep('MastLeg', [(x * k + sg * spread * k, y + spread * 1.2 * k, z0), top - Vector((0, 0, h * 0.25 * k))],
                                 r * 0.7 * k, segs=6, col=P['steel']))
        if yard > 0:
            obs.append(box('Yard', (yard * 2 * k, r * 0.9 * k, r * 0.9 * k), loc=(x * k, y + lean * 0.8 * k, z0 + h * 0.8 * k), col=P['steel']))
        self.darkp += obs
        self.lightp.append(ico('MastLight', r=r * 1.1 * k, sub=1, loc=tuple(top), col=P['glow2'], emit=1.0, jit=0))

    def nozzle(self, x, z, r, s=None, length=None, y=None, mirror=False):
        """Engine at the stern (real metres); records an Engine hardpoint."""
        k = self.k
        P = self.pal
        y0 = self.Y(self.real if s is None else s) if y is None else y
        ln = (length or r * 1.6) * k
        for sg in ((1, -1) if mirror else (1,)):
            xx = sg * x * k
            self.darkp.append(lathe('Nozzle', [(0.72, -0.5), (0.86, -0.1), (1.0, 0.25), (1.0, 0.55), (1.07, 0.6), (1.07, 0.7), (1.0, 0.75), (1.06, 1.0), (0.9, 1.0), (0.8, 0.3)], segs=36 if r > 3 else 28, cap=False,
                                    scale=(r * k, r * k, ln), rot=(-90, 0, 0), loc=(xx, y0 - ln * 0.35, z), col=P['dark']))
            self.lightp.append(lathe('NozzleGlow', [(0.82, 0.3), (0.0, 0.2)], segs=36 if r > 3 else 28, cap=False,
                                     scale=(r * k, r * k, ln), rot=(-90, 0, 0), loc=(xx, y0 - ln * 0.35, z), col=P['glow'], emit=1.0, jit=0))
            self.hps.append(('Engine', Vector((xx, y0 + ln * 0.62, z)), Vector((0, 0, 1)), Vector((0, 1, 0)), 180.0, r * k, '', 1.0))

    def barbette(self, s, x, z, r, h, up=1):
        k = self.k
        zz = z if up > 0 else z - h * k
        self.hullp.append(cyl('Barbette', r * k, h * k, segs=24, loc=(x * k, self.Y(s), zz), col=self.pal['hull2']))

    def gun(self, kind, model, s, x=0.0, z=None, up=1, fwd=-1, arc=150.0, size=1.0, scale=1.0, barb=None, rise=0.0, tilt=0.0, mirror=False, side=False):
        """Record a MainGun/Turret hardpoint. z default: deck (up=1) or keel (up=-1). rise: extra height (real m). tilt: lean outward (deg).
        barb: (radius, height) of a barbette to build in real metres."""
        k = self.k
        for sg in ((1, -1) if mirror else (1,)):
            if z is None:
                zz = self.deck(s) + rise * k if up > 0 else self.keel(s) - rise * k
            else:
                zz = z
            if barb:
                bz = zz - barb[1] * k if up > 0 else zz
                self.hullp.append(cyl('Barbette', barb[0] * k, barb[1] * k, segs=24, loc=(sg * x * k, self.Y(s), bz), col=self.pal['hull2']))
            a = math.radians(tilt) * sg
            upv = Vector((math.sin(a), 0, math.cos(a))) * (1 if up > 0 else -1)
            fv = Vector((sg, 0, 0)) if side else Vector((0, fwd, 0))
            fv = (fv - upv * fv.dot(upv)).normalized()
            self.hps.append((kind, Vector((sg * x * k, self.Y(s), zz)), upv, fv, arc, size, model, scale * k))

    def hull_x(self, s, z):
        """Half breadth of the hull (game units) at s (real metres) and height z (game units)."""
        q = self._side(*self.at(min(s, self.real)))
        for (x0, z0), (x1, z1) in zip(q[:-1], q[1:]):
            if z0 >= z >= z1:
                return lerp(x0, x1, (z0 - z) / max(z0 - z1, 1e-6))
        return 0.0 if z < q[-1][1] else q[0][0]

    def hangar(self, s, x, z, fwd, w=8.0, h=4.0, mirror=True):
        """Lit launch bay on the hull side; fwd = launch direction (blender vec, for the +x side). x (real m) is the least:
        it goes out until the whole mouth stands clear of the plating, also at the end where the ship is broader."""
        k = self.k
        P = self.pal
        hy, hz = w * 0.625 + 0.42, h * 0.70 + 0.36                          # half length and height of the housing's face (real m)
        skin = lambda a, b: self.hull_x(s + a, z + b * k) / k
        x0 = x
        x = max(x, max(skin(a * hy, b * hz) for a in (-1, -0.5, 0, 0.5, 1) for b in (-1, 0, 1)) - 1.0 + 0.60)
        # from the face its armour slopes back into the side; the further out it stands, the longer the slope
        run = [min(max((x + 1.0 - min(skin(a * (hy + 5.0), -hz), skin(a * (hy + 5.0), hz))) * 1.9, 2.8), 11.0) for a in (-1, 1)]
        self.bays = getattr(self, 'bays', []) + [(s - hy - run[0] - 0.5, s + hy + run[1] + 0.5, z - (hz + 2.3) * k, z + (hz + 2.3) * k)]
        print('[bay] %s s=%.0f x %.2f -> %.2f, slopes %.1f / %.1f m' % (self.name, s, x0, x, run[0], run[1]))
        for sg in ((1, -1) if mirror else (1,)):
            f = Vector((fwd[0] * sg, fwd[1], fwd[2])).normalized()
            pos = Vector((sg * x * k, self.Y(s), z))
            self.darkp.append(box('Bay', (2.2 * k, w * 1.25 * k, h * 1.4 * k), loc=tuple(pos), col=P['dark']))
            bm = bmesh.new()
            cs = ((-1, -1), (1, -1), (1, 1), (-1, 1))
            o_ = [bm.verts.new((pos.x + sg * 1.0 * k, pos.y + a * hy * k, pos.z + b * hz * k)) for a, b in cs]
            q_ = [bm.verts.new((sg * (skin(a * (hy + run[(a + 1) // 2]), b * (hz + 1.8)) - 0.8) * k, pos.y + a * (hy + run[(a + 1) // 2]) * k, pos.z + b * (hz + 1.8) * k)) for a, b in cs]
            for i in range(4):
                bm.faces.new((o_[i], o_[(i + 1) % 4], q_[(i + 1) % 4], q_[i]))
            bm.faces.new(o_)
            bm.faces.new(q_)
            self.hullp.append(split_long(finish(bm, 'BayFrame', col=P['hull2'], jit=0, bevel=0.16 * k), self.L * 0.0135))
            self.lightp.append(box('BayGlow', (2.5 * k, w * k, h * k), loc=tuple(pos + Vector((sg * 0.3 * k, 0, 0))), col=P['glow2'], emit=1.0, jit=0))
            # a coaming: the mouth (Views.MakeMouth: w·k + 0.5 by h·k + 0.4) lies half a metre deep in it
            hw, hh, t_ = w * 0.5 * k + 0.27, h * 0.5 * k + 0.22, 0.55 * k
            for (cy, cz, sy, sz) in ((0, hh + t_ * 0.5, hw * 2 + t_ * 2, t_), (0, -hh - t_ * 0.5, hw * 2 + t_ * 2, t_), (hw + t_ * 0.5, 0, t_, hh * 2), (-hw - t_ * 0.5, 0, t_, hh * 2)):
                self.hullp.append(box('Coaming', (1.25 * k, sy, sz), loc=(pos.x + sg * 1.50 * k, pos.y + cy, pos.z + cz), col=P['hull2'], bevel=0.10 * k, jit=0))
            self.hps.append(('Hangar', pos + f * (3.0 * k), Vector((0, 0, 1)), f, 180.0, 1.0, '', 1.0))

    def fin(self, pts, x=0.0, thick=1.0, col=None, mirror=False, kind='hull', lean=0.0):
        """Flat plate in the YZ plane. pts: [(s real m, z game units), ...]; lean tilts it outward (deg)."""
        k = self.k
        for sg in ((1, -1) if mirror else (1,)):
            ob = plate('Fin', [(self.Y(a), b) for a, b in pts], thick=thick * k, plane='XZ', rot=(0, 0, 90), col=col or self.pal['hull2'])
            if lean:
                zc = max(b for a, b in pts)
                m = Matrix.Translation((0, 0, zc)) @ Matrix.Rotation(math.radians(-lean * sg), 4, 'Y') @ Matrix.Translation((0, 0, -zc))
                for v in ob.data.vertices:
                    v.co = m @ v.co
            for v in ob.data.vertices:
                v.co.x += sg * x * k
            (self.hullp if kind == 'hull' else self.darkp).append(ob)

    def dome(self, s, z, r, x=0.0, col=None, arms=0.0, mirror=False):
        """Rangefinder dome with optional arms (real metres)."""
        k = self.k
        for sg in ((1, -1) if mirror else (1,)):
            self.hullp.append(ico('Dome', r=r * k, sub=3, squash=(1, 1, 0.8), loc=(sg * x * k, self.Y(s), z + r * 0.5 * k), col=col or self.pal['sup'], jit=0.05))
            if arms > 0:
                self.hullp.append(box('Arms', (arms * 2 * k, r * 0.5 * k, r * 0.5 * k), loc=(sg * x * k, self.Y(s), z + r * 0.6 * k), col=self.pal['hull2']))
                for e in (-1, 1):
                    self.darkp.append(box('ArmCap', (r * 0.3 * k, r * 0.7 * k, r * 0.7 * k), loc=(sg * x * k + e * arms * k, self.Y(s), z + r * 0.6 * k), col=self.pal['dark']))

    def tubes(self, s, n=4, length=8.0, r=0.42, x=0.0, z=None, rise=0.6, mirror=False):
        """Torpedo tube mount (visual only)."""
        k = self.k
        zz = (self.deck(s) if z is None else z) + rise * k
        for sg in ((1, -1) if mirror else (1,)):
            for i in range(n):
                xx = sg * x * k + (i - (n - 1) / 2) * r * 2.3 * k
                self.darkp.append(tube_y('Tube', self.Y(s) - length * 0.5 * k, self.Y(s) + length * 0.5 * k, r * k, r * k, x=xx, z=zz + r * k, segs=10, col=self.pal['steel']))
            self.hullp.append(box('TubeBase', (n * r * 2.5 * k, length * 0.4 * k, rise * k + r * k), loc=(sg * x * k, self.Y(s), zz - rise * k * 0.5 + r * 0.5 * k), col=self.pal['hull2']))

    def std_marks(self, belt=(0.30, 0.76), ports=(0.12, 0.90), sheer=0.985, tail=()):
        P = self.pal
        R = self.real
        if belt:
            self.hullp.append(self.strip('Belt', R * belt[0], R * belt[1], 0.95, 1.96, P['hull2'], out=0.22 * self.k))
        if ports:
            self.hullp.append(self.strip('Ports', R * ports[0], R * ports[1], 0.26, 0.66, P['hull'], out=0.08 * self.k, emit=PORTS))
        self.hullp.append(self.strip('Sheer', R * 0.02, R * sheer, 0.0, 0.10, P['hull2'], out=0.16 * self.k))       # rubbing strake under the deck edge
        self.hullp.append(self.strip('Bilge', R * 0.22, R * 0.80, 3.05, 3.30, P['dark'], out=0.30 * self.k))       # bilge keel band
        self.rails(tail=tail)

    def sphere(self, s, z, r):
        self.spheres.append((Vector((0, self.Y(s), z)), r * self.k))

    # —— output ——
    def parts(self):
        out = []
        if self.hullp:
            out.append(join('Hull', self.hullp, mat=HULL))
        if self.darkp:
            out.append(join('Dark', self.darkp, mat=DARK))
        if self.lightp:
            out.append(join('Lights', self.lightp, mat=GLOW))
        if self.wirep:
            out.append(join('Wires', self.wirep, mat=WIRES))
        self.hullp, self.darkp, self.lightp, self.wirep = out[0:1], out[1:2], out[2:3], out[3:4]
        return out


# ───────────────────────── turrets (built in real metres, placed with scale k) ─────────────────────────
def turret(name, team, nb, hw, hl, hh, blen, br, gap, ears=0.0, front=0.62, slope=0.80, barbette=0.0, back_round=True, path=None, hood=True):
    """Gun house facing -Y, origin at the centre of its base. Parts: Base (yaw) and Guns (pitch, child)."""
    P = PAL[team]
    yf, yb = -hl * 0.52, hl * 0.48
    pts = [(-hw * front, yf), (hw * front, yf), (hw, yf + hl * 0.32), (hw, yb - hl * 0.18)]
    pts += [(hw * 0.62, yb), (-hw * 0.62, yb)] if back_round else [(hw, yb), (-hw, yb)]
    pts += [(-hw, yb - hl * 0.18), (-hw, yf + hl * 0.32)]
    base = [prism('House', pts, 0, hh, top=(0.9, slope), shift=(0, hl * 0.06), col=P['hull'], jit=0.05, bevel=min(hw, hh) * 0.09)]
    base.append(cyl('Ring', hw * 0.97, hh * 0.16, segs=28, loc=(0, 0, -hh * 0.16), col=P['hull2']))
    if barbette > 0:
        base.append(cyl('Barb', hw * 0.9, barbette, segs=28, loc=(0, 0, -hh * 0.16 - barbette), col=P['hull2']))
    if ears > 0:   # rangefinder arms
        r_, y_, z_, w_ = hh * 0.17, yb - hl * 0.26, hh * 0.76, hw + ears
        for sg in (-1, 1):
            base.append(lathe('Ear', [(r_ * 1.45, hw * 0.78), (r_ * 1.25, hw * 0.94), (r_, hw * 0.98), (r_, w_ - r_ * 1.5), (r_ * 1.22, w_ - r_ * 1.4), (r_ * 1.22, w_ + r_ * 0.9), (r_ * 0.98, w_ + r_ * 1.2), (0, w_ + r_ * 1.25)],
                              segs=18, rot=(0, sg * 90, 0), loc=(0, y_, z_), col=P['hull2'], jit=0))
            base.append(lathe('EarHood', [(r_ * 0.80, 0), (r_ * 0.80, r_ * 1.55), (r_ * 0.62, r_ * 1.55), (r_ * 0.58, r_ * 1.30)], segs=14, cap=False, rot=(90, 0, 0), loc=(sg * (w_ - r_ * 0.25), y_, z_), col=P['hull2'], jit=0))
            base.append(lathe('EarLens', [(r_ * 0.60, r_ * 1.32), (0, r_ * 1.38)], segs=14, cap=False, rot=(90, 0, 0), loc=(sg * (w_ - r_ * 0.25), y_, z_), col='#0b1016', jit=0))
    if hood:
        base.append(box('Hood', (hw * 0.5, hl * 0.3, hh * 0.18), loc=(0, hl * 0.12, hh * 1.03), col=P['hull2'], bevel=hh * 0.03))
        for sg in (-1, 1):   # sighting hoods and a vent on the roof, ladder rungs up the side
            base.append(box('Sight', (hw * 0.16, hl * 0.09, hh * 0.16), loc=(sg * hw * 0.52, yf + hl * 0.30, hh * 1.0), col=P['hull2']))
            base.append(box('RoofVent', (hw * 0.2, hl * 0.12, hh * 0.1), loc=(sg * hw * 0.36, hl * 0.30, hh * 1.0), col=P['dark']))
            for r_ in range(4):
                base.append(box('Rung', (hw * 0.03, hl * 0.06, hh * 0.035), loc=(sg * hw * 0.99, hl * 0.02, hh * (0.2 + 0.2 * r_)), col=P['dark']))
    # roof edge rails, bolted roof plates, vision blocks, hatches, doors in the back, grab rails and a ladder
    big = nb > 1
    roof = lambda x, y: (x * 0.9, y * slope + hl * 0.06 + (yf + yb) * 0.5 * (1 - slope), hh)
    rd = P['steel']
    if big:
        for sg in (-1, 1):
            q = [roof(sg * hw * 0.90, yf + hl * 0.36), roof(sg * hw * 0.90, yb - hl * 0.20)]
            top = [(x, y, hh + hh * 0.17) for x, y, _ in q]
            base.append(sweep('Rail', top, hw * 0.0075, segs=5, col=rd, jit=0))
            for i in range(6):
                c = Vector(q[0]).lerp(Vector(q[1]), i / 5)
                base.append(sweep('Post', [tuple(c), (c.x, c.y, hh * 1.17)], hw * 0.0065, segs=4, col=rd, jit=0))
            base.append(lathe('Dome', [(hw * 0.10, 0), (hw * 0.10, hh * 0.05), (hw * 0.075, hh * 0.10), (hw * 0.03, hh * 0.125), (0, hh * 0.13)], segs=16, loc=roof(sg * hw * 0.30, yf + hl * 0.62), col=P['hull2'], jit=0.02))
            base.append(box('Door', (hw * 0.17, hl * 0.02, hh * 0.46), loc=(sg * hw * 0.36, yb * 0.985 + hl * 0.012, hh * 0.36), col=P['hull2'], bevel=hh * 0.01))
            base.append(box('Periscope', (hw * 0.055, hl * 0.035, hh * 0.13), loc=roof(sg * hw * 0.60, yf + hl * 0.44)[:2] + (hh * 1.05,), col=P['dark'], bevel=hh * 0.01))
            for r_ in range(9):                                   # bolts along the foot of the armour
                y = yf + hl * 0.36 + hl * 0.42 * r_ / 8
                base.append(lathe('Bolt', [(hw * 0.012, 0), (hw * 0.010, hw * 0.008), (0, hw * 0.010)], segs=6, rot=(0, sg * 90, 0), loc=(sg * hw * 0.998, y, hh * 0.10), col=rd, jit=0))
        for f in (0.30, 0.66):
            y = lerp(yf, yb, f)
            x = hw * 0.80
            base.append(box('PlateSeam', (x * 2, hl * 0.012, hh * 0.022), loc=roof(0, y)[:2] + (hh * 1.004,), col=P['hull2']))
    b = join('Base', base, mat=HULL)
    guns = []
    piv = (0, yf + hl * 0.20, hh * 0.52)
    for i in range(nb):
        x = (i - (nb - 1) / 2) * gap
        rot = dict(rot=(90, 0, 0), jit=0)                           # turned along the bore: profile heights run toward the muzzle
        at = (x, yf, piv[2])
        # canvas blast bag, gathered in folds
        N_ = 22
        fold = [(br * (2.02 - 0.42 * (k / N_) ** 1.6 + 0.085 * math.sin(k * 2.1 + i) * (0.6 + 0.4 * math.sin(k * 0.9))), -hl * 0.22 + (hl * 0.22 + blen * 0.085) * k / N_) for k in range(N_ + 1)]
        cloth = '#827e72' if team == 'B' else '#3f3d3a'
        guns.append(lathe('Sleeve', fold + [(br * 1.42, blen * 0.10)], segs=22, cap=False, loc=at, col=cloth, **rot))
        guns.append(lathe('Lash', [(br * 1.50, blen * 0.083), (br * 1.58, blen * 0.086), (br * 1.58, blen * 0.094), (br * 1.46, blen * 0.098)], segs=22, cap=False, loc=at, col=P['steel'], **rot))
        # built-up barrel: chase, hoops, tapering to a swelled muzzle; the bore glows
        prof = [(1.40, 0.06), (1.36, 0.30), (1.47, 0.302), (1.45, 0.335), (1.28, 0.338), (1.22, 0.55), (1.32, 0.552), (1.30, 0.585), (1.14, 0.588), (0.98, 0.93), (1.10, 0.955), (1.16, 0.985), (1.10, 1.0), (0.74, 1.0), (0.70, 0.965)]
        guns.append(lathe('Barrel', [(br * r_, blen * z_) for r_, z_ in prof], segs=24, cap=False, loc=at, col=P['gun'], **rot))
        guns.append(lathe('Bore', [(br * 0.71, blen * 0.968), (0, blen * 0.955)], segs=16, cap=False, loc=at, col='#0c0f13', emit=0.0, **rot))
    g = join('Guns', guns, pivot=piv, mat=DARK, parent='Base')
    if path:
        export_model(name, [b, g], path, ao_strength=0.5, ao_dist=max(hw, 1.0) * 1.2, ao_ground=False)
        _far_copy(name, [b, g], path, 900)
    return [b, g]


def _far_copy(name, parts, path, target):
    """<name>_L: the same two parts with few triangles, for ships in the distance."""
    lo = []
    n = tris(parts)
    for p in parts:
        q = p.copy()
        q.data = p.data.copy()
        bpy.context.scene.collection.objects.link(q)
        decimate(q, min(1.0, target / n))
        lo.append(q)
    export_model(name + '_L', lo, path, ao=False, smooth_deg=45)
    for q in lo:
        bpy.data.objects.remove(q)


def aa_mount(name, team, path=None):
    """Light gun mount (≈5 m across at scale 1): drum, open-backed splinter shield, twin barrels in a cradle, sights and seats."""
    P = PAL[team]
    base = [lathe('Drum', [(2.35, 0), (2.35, 0.32), (2.10, 0.42), (2.05, 1.02), (2.30, 1.12), (0, 1.12)], segs=24, cap=False, col=P['hull2'], jit=0.02),
            prism('Shield', [(-1.35, -2.0), (1.35, -2.0), (2.15, -0.9), (2.25, 1.0), (-2.25, 1.0), (-2.15, -0.9)], 1.12, 3.15, top=(0.80, 0.74), shift=(0, 0.35), col=P['hull'], jit=0.03, bevel=0.12),
            box('Visor', (1.9, 0.5, 0.12), loc=(0, -1.02, 3.2), col=P['hull2'], bevel=0.03)]
    for sg in (-1, 1):
        base.append(box('Side', (0.10, 1.5, 1.3), loc=(sg * 2.0, 1.5, 1.8), col=P['hull'], rot=(0, sg * 7, 0), bevel=0.03))
        base.append(box('Seat', (0.55, 0.55, 0.16), loc=(sg * 1.35, 1.45, 1.55), col=P['dark'], bevel=0.04))
        base.append(lathe('Hatch', [(0.34, 0), (0.34, 0.07), (0.20, 0.12), (0, 0.13)], segs=12, loc=(sg * 0.85, 0.15, 3.14), col=P['hull2'], jit=0))
    b = join('Base', base, mat=HULL)
    guns = []
    for sg in (-1, 1):
        at = (sg * 0.75, -1.2, 2.3)
        guns.append(lathe('Barrel', [(0.40, -0.7), (0.40, 0.5), (0.30, 0.6), (0.27, 2.2), (0.31, 2.25), (0.29, 2.45), (0.24, 2.5), (0.20, 5.0), (0.36, 5.15), (0.33, 5.7), (0.20, 5.7), (0.18, 5.5)], segs=12, cap=False, rot=(90, 0, 0), loc=at, col=P['gun'], jit=0))
        guns.append(box('Breech', (0.72, 1.7, 0.86), loc=(sg * 0.75, -0.7, 2.3), col=P['dark'], bevel=0.08))
    guns.append(box('Cradle', (1.9, 0.5, 0.36), loc=(0, -1.7, 2.02), col=P['steel'], bevel=0.05))
    ring = [(0.0 + math.cos(t) * 0.30, -2.5, 3.02 + math.sin(t) * 0.30) for t in [2 * math.pi * k / 14 for k in range(15)]]
    guns.append(sweep('SightRing', ring, 0.035, segs=4, col=P['steel'], jit=0, cap=False))
    guns.append(sweep('SightPost', [(0, -2.5, 2.1), (0, -2.5, 2.72)], 0.05, segs=5, col=P['steel'], jit=0))
    g = join('Guns', guns, pivot=(0, -0.9, 2.3), mat=DARK, parent='Base')
    if path:
        export_model(name, [b, g], path, ao_strength=0.5, ao_dist=3.0, ao_ground=False)
        _far_copy(name, [b, g], path, 230)
    return [b, g]


# ───────────────────────── layout / preview ─────────────────────────
def uvec(v):
    return (-v[0], v[2], -v[1])


def fmt3(v):
    u = uvec(v)
    return 'new Vector3(%gf, %gf, %gf)' % (round(u[0], 2), round(u[1], 2), round(u[2], 2))


def layout_cs(ship):
    """C# initialiser for this ship: (layout source, art source)."""
    order = {'MainGun': 0, 'Turret': 1, 'Hangar': 2, 'Engine': 3}
    hps = sorted(ship.hps, key=lambda h: order[h[0]])
    lines, art = [], []
    for (kind, pos, up, fwd, arc, size, model, scale) in hps:
        lines.append('                new Hardpoint(HpKind.%s, %s, %s, %s, %gf, %gf),' % (kind, fmt3(pos), fmt3(up), fmt3(fwd), arc, round(size, 3)))
        art.append('new HpArt("%s", %gf)' % (model, round(scale, 3)))
    sph = ['new Sphere(%s, %gf)' % (fmt3(c), round(r, 1)) for c, r in ship.spheres]
    rad = max((Vector(c).length + r) for c, r in ship.spheres) if ship.spheres else ship.L * 0.5
    return (lines, art, sph, rad)


def place_turrets(ship, lib):
    """Preview only: copies of the turret models at the ship's hardpoints."""
    out = []
    for (kind, pos, up, fwd, arc, size, model, scale) in ship.hps:
        if not model or model not in lib:
            continue
        z = Vector(up).normalized()
        f = Vector(fwd)
        f = (f - z * f.dot(z)).normalized()
        x = f.cross(z) * -1.0          # model faces -Y: model -Y → f, model Z → z, model X → z × (-f)… keep right-handed
        x = (-f).cross(z)
        rot = Matrix((x, -f, z)).transposed().to_4x4()
        for src in lib[model]:
            o = src.copy()
            o.data = src.data.copy()
            bpy.context.scene.collection.objects.link(o)
            piv = Vector(src.location)
            m = Matrix.Translation(pos) @ rot @ Matrix.Diagonal((scale, scale, scale, 1.0)) @ Matrix.Translation(piv)
            for v in o.data.vertices:
                v.co = m @ v.co
            o.location = (0, 0, 0)
            out.append(o)
    return out


def beauty(path, objs, view=(0.55, -0.75, 0.38), res=(1800, 900), fit=1.0, bg=(0.02, 0.025, 0.04), ortho=True, target=None, light=(0.4, -0.5, 0.75)):
    """Workbench render of the given objects (everything else hidden)."""
    sc = bpy.context.scene
    for o in sc.collection.objects:
        if o.type == 'MESH':
            o.hide_render = o not in objs
    lo = Vector((1e9, 1e9, 1e9))
    hi = -lo
    for o in objs:
        off = Vector(o.location)
        for v in o.data.vertices:
            p = v.co + off
            lo = Vector((min(lo.x, p.x), min(lo.y, p.y), min(lo.z, p.z)))
            hi = Vector((max(hi.x, p.x), max(hi.y, p.y), max(hi.z, p.z)))
    c = Vector(target) if target else (lo + hi) * 0.5
    size = (hi - lo).length
    cam_d = bpy.data.cameras.new("cam")
    cam_d.type = 'ORTHO' if ortho else 'PERSP'
    cam_d.ortho_scale = size * 0.92 / fit
    cam_d.clip_start, cam_d.clip_end = size * 0.01, size * 20
    cam = bpy.data.objects.new("cam", cam_d)
    v = Vector(view).normalized()
    cam.location = c + v * size * 3
    cam.rotation_euler = (-v).to_track_quat('-Z', 'Y').to_euler()
    sc.collection.objects.link(cam)
    sc.camera = cam
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light = 'STUDIO'
    sh.color_type = 'VERTEX'
    sh.show_shadows = True
    sh.shadow_intensity = 0.55
    sh.show_cavity = True
    sh.cavity_type = 'WORLD'
    sh.show_object_outline = False
    sc.display.light_direction = light
    sc.display.shadow_focus = 0.6
    sc.display.render_aa = '8'
    sc.view_settings.view_transform = 'Standard'
    if sc.world is None:
        sc.world = bpy.data.worlds.new("w")
    sc.world.color = bg
    sc.render.film_transparent = False
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = 'PNG'
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam)
    print('[beauty]', path)
