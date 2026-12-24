# Parts for first-person interiors (cockpit.py, bridge.py). Real metres, built round the viewer's eye (origin).
# Coordinates in this kit are the GAME's: x right, y up, z forward. B() turns a point into Blender's axes (nose toward -Y).
import bpy, bmesh, math, os, random
from mathutils import Vector, Matrix
from starkit import *

BLACK, METAL, STEEL, RUB, BRASS, ALU = '#17191c', '#4a4f55', '#7a8086', '#101113', '#b08a45', '#a9afb5'
AMBER, ICE_, REDL, GREENL = '#ffb347', '#8fe3ff', '#ff4a34', '#7dff9c'


def B(p):
    return (-p[0], -p[2], p[1])


def V(*a):
    return Vector(a if len(a) == 3 else a[0])


def ub(name, size, at, col, rot=(0, 0, 0), bevel=0.0, emit=0.0, jit=0.03):
    """Box: size and centre in game axes; rot = (pitch nose-down, yaw right, roll right) in degrees."""
    return box(name, (size[0], size[2], size[1]), loc=B(at), rot=(rot[0], rot[2], -rot[1]), col=col, bevel=bevel, emit=emit, jit=jit)


def pad(name, size, at, col, rot=(0, 0, 0), r=0.04, puff=0.0, segs=5, jit=0.02):
    """Upholstery: a box with fully rounded edges; puff swells the middle of its faces."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    s = Vector((size[0], size[2], size[1]))
    bmesh.ops.scale(bm, vec=s, verts=bm.verts)
    bmesh.ops.bevel(bm, geom=list(bm.edges), offset=min(r, min(s) * 0.49), segments=segs, affect='EDGES', profile=0.5)
    if puff > 0:
        bmesh.ops.subdivide_edges(bm, edges=[e for e in bm.edges if e.calc_length() > min(s) * 0.5], cuts=6, use_grid_fill=True)
        for v in bm.verts:
            q = Vector((v.co.x / s.x, v.co.y / s.y, v.co.z / s.z)) * 2
            k = max(0.0, (1 - q.x ** 2)) * max(0.0, (1 - q.y ** 2)) + max(0.0, (1 - q.x ** 2)) * max(0.0, (1 - q.z ** 2)) + max(0.0, (1 - q.y ** 2)) * max(0.0, (1 - q.z ** 2))
            if v.co.length > 1e-6:
                v.co += Vector((q.x / s.x, q.y / s.y, q.z / s.z)).normalized() * puff * k
    return finish(bm, name, col=col, loc=B(at), rot=(rot[0], rot[2], -rot[1]), smooth=True, jit=jit)


def tube(name, pts, r, col, segs=8, **kw):
    return sweep(name, [B(p) for p in pts], r, segs=segs, col=col, **kw)


def bend(pts, rad=0.05, n=5):
    """Rounds the corners of a polyline (pipe runs)."""
    P = [V(p) for p in pts]
    out = [P[0]]
    for i in range(1, len(P) - 1):
        a, b, c = P[i - 1], P[i], P[i + 1]
        d1, d2 = (a - b), (c - b)
        r = min(rad, d1.length * 0.45, d2.length * 0.45)
        p1, p2 = b + d1.normalized() * r, b + d2.normalized() * r
        for k in range(n + 1):
            t = k / n
            out.append(p1.lerp(b, t).lerp(b.lerp(p2, t), t))
    out.append(P[-1])
    return out


def pipe(name, pts, r, col, rad=0.05, segs=8, clips=0.0, clipcol=METAL):
    """Pipe run with rounded bends; clips = spacing of wall clamps along it. Returns a list of objects."""
    q = bend(pts, rad)
    obs = [tube(name, q, r, col, segs=segs)]
    if clips > 0:
        L = 0.0
        nextc = clips * 0.5
        for a, b in zip(q[:-1], q[1:]):
            d = (b - a).length
            while L + d >= nextc:
                c = a.lerp(b, (nextc - L) / max(d, 1e-6))
                obs.append(tube('Clip', [c - (b - a).normalized() * r * 0.5, c + (b - a).normalized() * r * 0.5], r * 1.45, clipcol, segs=segs))
                nextc += clips
            L += d
    return obs


def poly(name, pts, col, **kw):
    """Single flat face from game-space points."""
    bm = bmesh.new()
    bm.faces.new([bm.verts.new(B(p)) for p in pts])
    return finish(bm, name, col=col, jit=kw.pop('jit', 0), **kw)


def slabq(name, quad, t, col, bevel=0.0, emit=0.0, jit=0.03):
    """Plate of thickness t: quad = 4+ game-space corners; the plate grows away from the viewer (along -normal of the winding)."""
    P = [V(p) for p in quad]
    n = (P[1] - P[0]).cross(P[2] - P[1]).normalized()
    bm = bmesh.new()
    a = [bm.verts.new(B(p)) for p in P]
    b = [bm.verts.new(B(p - n * t)) for p in P]
    bm.faces.new(a)
    bm.faces.new(list(reversed(b)))
    for i in range(len(P)):
        j = (i + 1) % len(P)
        bm.faces.new((b[i], b[j], a[j], a[i]))
    return finish(bm, name, col=col, bevel=bevel, emit=emit, jit=jit)


class Board:
    """A flat instrument board: origin o, right r, up u (game axes, unit); n points at the viewer."""
    def __init__(self, o, r=(1, 0, 0), u=(0, 1, 0)):
        self.o, self.r = V(o), V(r).normalized()
        self.u = V(u)
        self.u = (self.u - self.r * self.u.dot(self.r)).normalized()
        self.n = -(self.r.cross(self.u))

    def on(self, a, b, c=0.0):
        return self.o + self.r * a + self.u * b + self.n * c

    def disc(self, name, a, b, c, prof, col, segs=36, emit=0.0, cap=True, jit=0.02):
        """Surface of revolution standing on the board: prof = [(radius, height above the board), …]."""
        bm = bmesh.new()
        rings = []
        for (rad, h) in prof:
            if rad <= 1e-6:
                rings.append([bm.verts.new(B(self.on(a, b, c + h)))])
            else:
                rings.append([bm.verts.new(B(self.on(a + rad * math.cos(2 * math.pi * i / segs), b + rad * math.sin(2 * math.pi * i / segs), c + h))) for i in range(segs)])
        for p, q in zip(rings[:-1], rings[1:]):
            if len(p) == 1 and len(q) == 1:
                continue
            for i in range(segs):
                j = (i + 1) % segs
                if len(p) == 1:
                    bm.faces.new((p[0], q[i], q[j]))
                elif len(q) == 1:
                    bm.faces.new((p[i], p[j], q[0]))
                else:
                    bm.faces.new((p[i], p[j], q[j], q[i]))
        if cap:
            for rg in (rings[0], rings[-1]):
                if len(rg) > 1:
                    bm.faces.new(rg)
        return finish(bm, name, col=col, emit=emit, jit=0.0 if emit else jit)

    def bar(self, name, a, b, c, ln, wd, th, ang, col, emit=0.0, r0=0.0):
        """Bar starting r0 from (a, b), pointing at clock angle ang (0 = up, + = clockwise)."""
        t = math.radians(ang)
        ca, cb = a + math.sin(t) * (r0 + ln * 0.5), b + math.cos(t) * (r0 + ln * 0.5)
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0)
        ac, bc = (math.cos(t), -math.sin(t)), (math.sin(t), math.cos(t))
        for v in bm.verts:
            x, y, z = v.co.x * wd, v.co.y * ln, v.co.z * th
            v.co = Vector(B(self.on(ca + ac[0] * x + bc[0] * y, cb + ac[1] * x + bc[1] * y, c + z)))
        return finish(bm, name, col=col, emit=emit, jit=0)

    def plate(self, name, pts, c0, c1, col, bevel=0.0, emit=0.0, jit=0.02):
        """Outline [(a, b)] extruded from height c0 to c1."""
        bm = bmesh.new()
        t = [bm.verts.new(B(self.on(x, y, c1))) for x, y in pts]
        d = [bm.verts.new(B(self.on(x, y, c0))) for x, y in pts]
        bm.faces.new(t)
        bm.faces.new(list(reversed(d)))
        for i in range(len(pts)):
            j = (i + 1) % len(pts)
            bm.faces.new((d[i], d[j], t[j], t[i]))
        return finish(bm, name, col=col, bevel=bevel, emit=emit, jit=jit)

    def rect(self, name, a, b, w, h, c0, c1, col, bevel=0.0, emit=0.0, rad=0.0, jit=0.02):
        x0, x1, y0, y1 = a - w / 2, a + w / 2, b - h / 2, b + h / 2
        if rad <= 0:
            pts = [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]
        else:
            pts = []
            for (cx, cy, s) in ((x1 - rad, y0 + rad, -90), (x1 - rad, y1 - rad, 0), (x0 + rad, y1 - rad, 90), (x0 + rad, y0 + rad, 180)):
                for k in range(5):
                    t = math.radians(s + 90 * k / 4)
                    pts.append((cx + rad * math.cos(t), cy + rad * math.sin(t)))
        return self.plate(name, pts, c0, c1, col, bevel=bevel, emit=emit, jit=jit)


FONT = None


def font():
    global FONT
    if FONT is None:
        p = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Assets', 'Resources', 'Fonts'))
        f = [x for x in os.listdir(p) if x.startswith('ZenKaku') and 'Bold' in x and not x.endswith('.meta')][0]
        FONT = bpy.data.fonts.load(os.path.join(p, f))
    return FONT


def text(board, s, a, b, c, size, col, emit=0.0, thick=0.0006, vertical=False, spacing=1.12, align='CENTER'):
    """Raised lettering on a board (the game's own OFL typeface), as mesh. vertical: characters stacked top to bottom."""
    lines = list(s) if vertical else [s]
    obs = []
    for i, ln in enumerate(lines):
        cu = bpy.data.curves.new('Txt', 'FONT')
        cu.body, cu.font, cu.size, cu.align_x, cu.align_y = ln, font(), size, align, 'CENTER'
        cu.extrude, cu.resolution_u = thick * 0.5, 2
        o = bpy.data.objects.new('Txt', cu)
        bpy.context.scene.collection.objects.link(o)
        me = bpy.data.meshes.new_from_object(o)
        bpy.data.objects.remove(o)
        off = ((len(lines) - 1) / 2 - i) * size * spacing if vertical else 0.0
        bm = bmesh.new()
        bm.from_mesh(me)
        for v in bm.verts:
            v.co = Vector(B(board.on(a + v.co.x, b + off + v.co.y, c + v.co.z)))
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)      # front, sides and back come apart: joined, their normals can be turned outward
        obs.append(finish(bm, 'Txt', col=col, emit=emit, jit=0))
        bpy.data.meshes.remove(me)
    return obs


class Kit:
    """Collects the pieces of one interior by material group."""
    def __init__(self):
        self.g = {}

    def add(self, group, *obs):
        for o in obs:
            if isinstance(o, (list, tuple)):
                self.add(group, *o)
            elif o is not None:
                self.g.setdefault(group, []).append(o)

    def screws(self, bd, pts, r=0.0045, col='#8b9198', c=0.0, group='Metal'):
        for (a, b) in pts:
            self.add(group, bd.disc('Screw', a, b, c, [(r, 0), (r, r * 0.45), (r * 0.7, r * 0.7), (0, r * 0.7)], col, segs=8),
                     bd.bar('Slot', a, b, c + r * 0.72, r * 1.3, r * 0.25, r * 0.12, random.uniform(0, 180), '#22252a', r0=-r * 0.65))

    def gauge(self, bd, a, b, r, tick=ICE_, sweep_=270.0, n=10, red_from=None, needle=None, ncol=AMBER, rim='#3a3f45', labels=None, c=0.0, title=None, face='#0b0c0e', depth=0.016):
        """Round instrument: bezel, dark face, luminous ticks and (optionally) numerals; needle = part name with its pivot on the dial centre."""
        self.add('Metal', bd.disc('Bezel', a, b, c, [(r * 1.20, 0), (r * 1.20, depth * 0.62), (r * 1.10, depth), (r * 1.0, depth * 0.88), (r * 0.97, depth * 0.31), (0, depth * 0.31)], rim))
        self.add('Metal', bd.disc('Dial', a, b, c + depth * 0.33, [(r * 0.97, 0), (r * 0.97, 0.0008), (0, 0.0008)], face))
        for i in range(n + 1):
            t = -sweep_ / 2 + sweep_ * i / n
            major = i % 2 == 0
            col = REDL if red_from is not None and i / n >= red_from else tick
            self.add('Glow', bd.bar('Tick', a, b, c + depth * 0.33 + 0.0012, r * (0.20 if major else 0.12), r * (0.055 if major else 0.035), 0.0008, t, col, emit=1.0, r0=r * (0.72 if major else 0.80)))
        if labels:
            m = len(labels)
            for i, s in enumerate(labels):
                t = math.radians(-sweep_ / 2 + sweep_ * i / max(1, m - 1))
                self.add('Glow', text(bd, s, a + math.sin(t) * r * 0.55, b + math.cos(t) * r * 0.55, c + depth * 0.33 + 0.0012, r * 0.24, tick, emit=1.0))
        if title:
            self.add('Glow', text(bd, title, a, b - r * 0.42, c + depth * 0.33 + 0.0012, r * 0.19, tick, emit=0.8))
        if needle:
            h = c + depth * 0.66
            nb = [bd.bar('N', a, b, h, r * 0.74, r * 0.06, 0.0016, 0.0, ncol, emit=1.0), bd.bar('NT', a, b, h, r * 0.20, r * 0.09, 0.0016, 180.0, ncol, emit=1.0)]
            self.g.setdefault('_needles', []).append(join(needle, nb, pivot=B(bd.on(a, b, h)), mat=GLOW))
            self.add('Metal', bd.disc('Hub', a, b, h + 0.001, [(r * 0.13, 0), (r * 0.10, 0.003), (0, 0.003)], '#30343a', segs=16))

    def lamp(self, bd, a, b, col, r=0.0055, c=0.0, on=True):
        self.add('Glow' if on else 'Metal', bd.disc('Lamp', a, b, c + 0.001, [(r, 0), (r * 0.85, r * 0.5), (0, r * 0.75)], col if on else shade(col, 0.35), segs=12, emit=1.0 if on else 0.0))
        self.add('Metal', bd.disc('LampRim', a, b, c, [(r * 1.45, 0), (r * 1.4, r * 0.55), (r * 1.05, r * 0.55)], '#8d9298', segs=14))

    def toggle(self, bd, a, b, c=0.0, up=True, col='#c9ccd0', s=1.0):
        self.add('Metal', bd.disc('TogBase', a, b, c, [(0.0075 * s, 0), (0.0075 * s, 0.003 * s), (0.005 * s, 0.005 * s), (0, 0.005 * s)], '#6f757b', segs=10))
        p0, p1 = bd.on(a, b, c + 0.004 * s), bd.on(a, b + (0.010 if up else -0.010) * s, c + 0.024 * s)
        self.add('Metal', tube('Tog', [p0, p1], [0.0022 * s, 0.0034 * s], col, segs=8))

    def parts(self, groups):
        """groups: {name: material tag}. Returns joined parts plus the needles."""
        out = []
        for name, tag in groups.items():
            if self.g.get(name):
                out.append(join(name, self.g[name], mat=tag))
        return out + self.g.get('_needles', [])


def eye_view(path, objs, fov=62, yaw=0.0, pitch=0.0, res=(1600, 900), bg=(0.03, 0.04, 0.08), at=(0, 0, 0), light=(0.35, 0.35, 0.8)):
    """Workbench render from the viewer's eye."""
    sc = bpy.context.scene
    for o in sc.collection.objects:
        if o.type == 'MESH':
            o.hide_render = o not in objs
    cam_d = bpy.data.cameras.new('cam')
    cam_d.sensor_fit, cam_d.angle = 'VERTICAL', math.radians(fov)
    cam_d.clip_start, cam_d.clip_end = 0.02, 200
    cam = bpy.data.objects.new('cam', cam_d)
    cam.location = B(at)
    y, p = math.radians(yaw), math.radians(pitch)
    d = Vector(B((math.sin(y) * math.cos(p), math.sin(p), math.cos(y) * math.cos(p))))
    cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    sc.collection.objects.link(cam)
    sc.camera = cam
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light, sh.color_type = 'STUDIO', 'VERTEX'
    sh.show_backface_culling = True                              # as the game draws it
    sh.show_shadows, sh.shadow_intensity, sh.show_cavity, sh.cavity_type = True, 0.45, True, 'WORLD'
    sc.display.light_direction = light
    sc.display.render_aa = '8'
    sc.view_settings.view_transform = 'Standard'
    if sc.world is None:
        sc.world = bpy.data.worlds.new('w')
    sc.world.color = bg
    sc.render.film_transparent = False
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = 'PNG'
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam)
