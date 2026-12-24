# fablekit — tiny low-poly modelling kit for Blender (run with: Blender -b --python <script>).
#
# Models are low-poly, vertex-coloured, split into named parts (for procedural animation in the
# game) and exported to a compact binary format (.bytes) that the game loads at runtime
# (Assets/Scripts/Visual/ModelLib.cs). No FBX, no textures, no UVs.
#
# Conventions
#   1 unit = 1 m. Ground is z = 0. Models FACE -Y (toward Blender's front view).
#   Vertex colour RGB = albedo (sRGB), A = 1 - emissive.
#   Part material tag: 0 paper (matte), 1 ink (glossy black, wobbles), 2 glow (unlit emissive), 3 ice/glass.
import bpy, bmesh, math, random, struct, os
from mathutils import Vector, Matrix, Euler, noise
from mathutils.bvhtree import BVHTree

PAPER, INK, GLOW, ICE = 0, 1, 2, 3
_rng = random.Random(7)


# ───────────────────────── colour helpers ─────────────────────────
def hexc(h):
    if isinstance(h, (tuple, list)):
        return tuple(h[:3])
    h = h.lstrip('#')
    return (int(h[0:2], 16) / 255.0, int(h[2:4], 16) / 255.0, int(h[4:6], 16) / 255.0)


def mix(a, b, t):
    a, b = hexc(a), hexc(b)
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))


def shade(c, k):
    c = hexc(c)
    return tuple(max(0.0, min(1.0, v * k)) for v in c)


class Grad:
    """Vertical gradient from colour c0 at z0 to c1 at z1 (world z). z0/z1 default to the mesh bounds."""
    def __init__(self, c0, c1, z0=None, z1=None, axis=2, power=1.0):
        self.c0, self.c1, self.z0, self.z1, self.axis, self.power = hexc(c0), hexc(c1), z0, z1, axis, power

    def bind(self, lo, hi):
        z0 = lo[self.axis] if self.z0 is None else self.z0
        z1 = hi[self.axis] if self.z1 is None else self.z1
        ax, c0, c1, pw = self.axis, self.c0, self.c1, self.power
        span = (z1 - z0) or 1.0

        def f(co, n, fi):
            t = max(0.0, min(1.0, (co[ax] - z0) / span)) ** pw
            return (c0[0] + (c1[0] - c0[0]) * t, c0[1] + (c1[1] - c0[1]) * t, c0[2] + (c1[2] - c0[2]) * t)
        return f


# ───────────────────────── scene ─────────────────────────
def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    _rng.seed(7)


def seed(n):
    _rng.seed(n)


def rnd(a=0.0, b=1.0):
    return a + (b - a) * _rng.random()


def _xform(bm, loc=(0, 0, 0), rot=(0, 0, 0), scale=(1, 1, 1)):
    if isinstance(scale, (int, float)):
        scale = (scale, scale, scale)
    m = Matrix.Translation(Vector(loc)) @ Euler([math.radians(a) for a in rot], 'XYZ').to_matrix().to_4x4() @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts)


def finish(bm, name, col='#ffffff', loc=(0, 0, 0), rot=(0, 0, 0), scale=(1, 1, 1), pivot=None, smooth=False,
           mat=PAPER, emit=0.0, jit=0.04, parent=None, bevel=0.0, tri=False):
    """bmesh → object. Geometry is transformed by scale/rot/loc into world space; the object's origin becomes `pivot`
    (default: world origin)."""
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1, affect='EDGES', profile=0.5)
    _xform(bm, loc, rot, scale)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if tri:
        bmesh.ops.triangulate(bm, faces=bm.faces)
    piv = Vector(pivot) if pivot is not None else Vector((0, 0, 0))
    bmesh.ops.translate(bm, vec=-piv, verts=bm.verts)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = smooth
    ob = bpy.data.objects.new(name, me)
    ob.location = piv
    bpy.context.scene.collection.objects.link(ob)
    ob["mat"] = mat
    ob["parent"] = parent or ""
    me.color_attributes.new("Col", 'BYTE_COLOR', 'CORNER')
    paint(ob, col, emit=emit, jit=jit)
    return ob


def paint(ob, col, emit=0.0, jit=0.04, faces=None):
    """Colour an object. col: hex / rgb tuple / Grad / callable(co_world, normal, face_index) -> rgb or rgbe."""
    me = ob.data
    attr = me.color_attributes["Col"]
    off = Vector(ob.location)
    if isinstance(col, Grad):
        xs = [v.co + off for v in me.vertices]
        lo = (min(v.x for v in xs), min(v.y for v in xs), min(v.z for v in xs))
        hi = (max(v.x for v in xs), max(v.y for v in xs), max(v.z for v in xs))
        fn = col.bind(lo, hi)
    elif callable(col):
        fn = col
    else:
        c = hexc(col)
        fn = lambda co, n, fi: c
    for p in me.polygons:
        if faces is not None and p.index not in faces:
            continue
        j = 1.0 + (_rng.random() * 2 - 1) * jit
        for li in p.loop_indices:
            v = me.vertices[me.loops[li].vertex_index]
            r = fn(v.co + off, p.normal, p.index)
            e = r[3] if len(r) > 3 else emit
            attr.data[li].color_srgb = (min(1, r[0] * j), min(1, r[1] * j), min(1, r[2] * j), 1.0 - e)
    return ob


# ───────────────────────── shape builders ─────────────────────────
def lathe(name, profile, segs=8, cap=True, twist=0.0, **kw):
    """Revolve a profile [(radius, z), ...] around Z. Radius 0 collapses to a point."""
    bm = bmesh.new()
    rings = []
    for k, (r, z) in enumerate(profile):
        if r <= 1e-6:
            rings.append([bm.verts.new((0, 0, z))])
        else:
            a0 = twist * k
            rings.append([bm.verts.new((r * math.cos(a0 + 2 * math.pi * i / segs), r * math.sin(a0 + 2 * math.pi * i / segs), z)) for i in range(segs)])
    for a, b in zip(rings[:-1], rings[1:]):
        if len(a) == 1 and len(b) == 1:
            continue
        for i in range(segs):
            j = (i + 1) % segs
            if len(a) == 1:
                bm.faces.new((a[0], b[i], b[j]))
            elif len(b) == 1:
                bm.faces.new((a[i], a[j], b[0]))
            else:
                bm.faces.new((a[i], a[j], b[j], b[i]))
    if cap:
        if len(rings[0]) > 1:
            bm.faces.new(list(reversed(rings[0])))
        if len(rings[-1]) > 1:
            bm.faces.new(rings[-1])
    return finish(bm, name, **kw)


def cone(name, r, h, segs=8, r_top=0.0, **kw):
    return lathe(name, [(r, 0), (r_top, h)], segs=segs, **kw)


def cyl(name, r, h, segs=8, **kw):
    return lathe(name, [(r, 0), (r, h)], segs=segs, **kw)


def box(name, size, **kw):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    return finish(bm, name, **kw)


def ico(name, r=1.0, sub=2, bump=0.0, bump_scale=1.5, squash=(1, 1, 1), cut=None, **kw):
    """Icosphere, optionally noise-displaced (rocks, blobs, foliage). cut(co) -> True deletes faces centred there."""
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=r)
    if bump > 0:
        o = Vector((rnd(-50, 50), rnd(-50, 50), rnd(-50, 50)))
        for v in bm.verts:
            d = noise.noise(v.co * bump_scale / max(r, 1e-3) + o)
            v.co += v.co.normalized() * d * bump * r
    bmesh.ops.scale(bm, vec=Vector(squash), verts=bm.verts)
    if cut is not None:
        dead = [f for f in bm.faces if cut(f.calc_center_median())]
        bmesh.ops.delete(bm, geom=dead, context='FACES')
    return finish(bm, name, **kw)


def plate(name, pts, thick=0.05, plane='XZ', **kw):
    """Extruded 2-D outline (paper cut-out). pts: [(u, v), ...] counter-clockwise. plane 'XZ' stands upright facing -Y,
    'XY' lies flat on the ground."""
    bm = bmesh.new()
    h = thick * 0.5
    if plane == 'XZ':
        f = [bm.verts.new((u, -h, v)) for u, v in pts]
        b = [bm.verts.new((u, h, v)) for u, v in pts]
    else:
        f = [bm.verts.new((u, v, h)) for u, v in pts]
        b = [bm.verts.new((u, v, -h)) for u, v in pts]
    n = len(pts)
    bm.faces.new(f)
    bm.faces.new(list(reversed(b)))
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((f[j], f[i], b[i], b[j]))
    return finish(bm, name, tri=True, **kw)


def sweep(name, pts, radii, segs=6, cap=True, **kw):
    """Tube along a polyline (staffs, arms, tails, branches). radii: one number or one per point."""
    if isinstance(radii, (int, float)):
        radii = [radii] * len(pts)
    P = [Vector(p) for p in pts]
    bm = bmesh.new()
    rings = []
    up = Vector((0, 0, 1))
    for k, p in enumerate(P):
        t = (P[min(k + 1, len(P) - 1)] - P[max(k - 1, 0)]).normalized()
        ref = up if abs(t.dot(up)) < 0.95 else Vector((1, 0, 0))
        a = t.cross(ref).normalized()
        b = t.cross(a).normalized()
        r = radii[k]
        if r <= 1e-6:
            rings.append([bm.verts.new(p)])
        else:
            rings.append([bm.verts.new(p + (a * math.cos(2 * math.pi * i / segs) + b * math.sin(2 * math.pi * i / segs)) * r) for i in range(segs)])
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
    if cap:
        if len(rings[0]) > 1:
            bm.faces.new(list(reversed(rings[0])))
        if len(rings[-1]) > 1:
            bm.faces.new(rings[-1])
    return finish(bm, name, **kw)


def star_pts(n, r_out, r_in, rot=90.0):
    pts = []
    for i in range(n * 2):
        r = r_out if i % 2 == 0 else r_in
        a = math.radians(rot) + math.pi * i / n
        pts.append((r * math.cos(a), r * math.sin(a)))
    return pts


def ngon_pts(n, r, rot=90.0, sx=1.0, sy=1.0):
    return [(r * sx * math.cos(math.radians(rot) + 2 * math.pi * i / n), r * sy * math.sin(math.radians(rot) + 2 * math.pi * i / n)) for i in range(n)]


# ───────────────────────── editing ─────────────────────────
def join(name, objs, pivot=None, mat=None, parent=None, smooth=None):
    """Merge objects into one part (keeps colours)."""
    objs = [o for o in objs if o is not None]
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    ob = objs[0]
    ob.name = name
    ob.data.name = name
    if mat is not None:
        ob["mat"] = mat
    if parent is not None:
        ob["parent"] = parent
    if smooth is not None:
        for p in ob.data.polygons:
            p.use_smooth = smooth
    set_pivot(ob, pivot if pivot is not None else (0, 0, 0))
    return ob


def set_pivot(ob, pivot):
    piv = Vector(pivot)
    d = Vector(ob.location) - piv
    for v in ob.data.vertices:
        v.co += d
    ob.location = piv
    return ob


def move(ob, d):
    ob.location = Vector(ob.location) + Vector(d)
    return ob


def decimate(ob, ratio):
    m = ob.modifiers.new("dec", 'DECIMATE')
    m.ratio = ratio
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.modifier_apply(modifier=m.name)
    return ob


def tris(obs):
    n = 0
    for o in obs:
        o.data.calc_loop_triangles()
        n += len(o.data.loop_triangles)
    return n


# ───────────────────────── ambient occlusion bake ─────────────────────────
def bake_ao(objs, strength=0.55, dist=1.2, samples=20, ground=True, skip_emissive=True, around=()):
    """Darken vertex colours by ray-cast ambient occlusion over the whole model (plus an implicit ground plane)."""
    verts, polys = [], []
    for o in list(objs) + list(around):                # around = things that cast occlusion but are not painted
        if o.get('mat') == 3:                          # (glass lets the light through)
            continue
        base = len(verts)
        off = Vector(o.location)
        verts += [v.co + off for v in o.data.vertices]
        polys += [[base + i for i in p.vertices] for p in o.data.polygons]
    bvh = BVHTree.FromPolygons(verts, polys, all_triangles=False)
    r = random.Random(3)
    dirs = []
    while len(dirs) < samples:
        d = Vector((r.uniform(-1, 1), r.uniform(-1, 1), r.uniform(-1, 1)))
        if 0.05 < d.length <= 1:
            dirs.append(d.normalized())
    for o in objs:
        me = o.data
        attr = me.color_attributes["Col"]
        off = Vector(o.location)
        cache = {}
        for p in me.polygons:
            n = p.normal
            for li in p.loop_indices:
                vi = me.loops[li].vertex_index
                key = (vi, round(n.x, 2), round(n.y, 2), round(n.z, 2))
                occ = cache.get(key)
                if occ is None:
                    co = me.vertices[vi].co + off
                    # nudge toward the face centre so shared edges do not self-hit
                    start = co + (p.center + off - co) * 0.12 + n * (0.02 * dist / 1.2)
                    hit = 0.0
                    tot = 0.0
                    for d in dirs:
                        w = d.dot(n)
                        if w <= 0.05:
                            d = d - n * (2 * w)
                            w = d.dot(n)
                            if w <= 0.05:
                                continue
                        tot += w
                        h = bvh.ray_cast(start, d, dist)
                        if h[0] is not None:
                            hit += w * (1.0 - h[3] / dist)
                        elif ground and d.z < -0.05:
                            t = -start.z / d.z
                            if 0 < t < dist:
                                hit += w * (1.0 - t / dist)
                    occ = hit / tot if tot > 0 else 0.0
                    cache[key] = occ
        # where the surface runs on smoothly across an edge both sides take the same shade
        near = {}
        for (vi, x, y, z), occ in cache.items():
            near.setdefault(vi, []).append((Vector((x, y, z)), occ))
        for p in me.polygons:
            n = p.normal
            for li in p.loop_indices:
                c = attr.data[li].color_srgb
                if skip_emissive and c[3] < 0.5:
                    continue
                q = [occ for m, occ in near[me.loops[li].vertex_index] if m.dot(n) > 0.82]
                k = 1.0 - strength * (sum(q) / len(q))
                # occluded creases drift slightly toward a cool tone instead of plain black
                attr.data[li].color_srgb = (c[0] * k, c[1] * k, c[2] * (k * 0.92 + 0.08), c[3])


def split_long(ob, longest):
    """Halve edges until none is longer: gives a wide plain surface enough corners to carry baked shade. Colours are carried along."""
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    for _ in range(7):
        es = [e for e in bm.edges if e.calc_length() > longest]
        if not es:
            break
        bmesh.ops.subdivide_edges(bm, edges=es, cuts=1, use_grid_fill=True)
    bm.to_mesh(ob.data)
    bm.free()
    ob.data.update()
    return ob


# ───────────────────────── export ─────────────────────────
def _u(v):
    # Blender (x, y, z), facing -Y  →  Unity (x, y, z), facing +Z
    return (-v[0], v[2], -v[1])


def _base(n):
    """Blender renames duplicates to "Body.001"; within one model the base names are unique."""
    i = n.rfind('.')
    return n[:i] if i > 0 and n[i + 1:].isdigit() else n


def autosmooth(ob, deg=33.0):
    """Round surfaces shade smooth, edges sharper than `deg` stay crisp (bevels keep their flat chamfers)."""
    me = ob.data
    for p in me.polygons:
        p.use_smooth = True
    me.set_sharp_from_angle(angle=math.radians(deg))


def export_model(name, objs, path, ao=True, ao_strength=0.55, ao_dist=1.2, ao_ground=True, ao_samples=20, smooth_deg=33.0):
    """Write the model as <path>/<name>.bytes. Parts keep their names; hierarchy from each part's `parent`."""
    objs = [o for o in objs if o is not None]
    if smooth_deg > 0:
        for o in objs:
            autosmooth(o, smooth_deg)
    if ao:
        bake_ao(objs, strength=ao_strength, dist=ao_dist, ground=ao_ground, samples=ao_samples)
    by = {_base(o.name): o for o in objs}
    assert len(by) == len(objs), "duplicate part names in " + name
    # parents first
    order = []

    def add(nm):
        if nm in order:
            return
        p = _base(by[nm].get("parent", ""))
        if p and p in by:
            add(p)
        order.append(nm)
    for o in objs:
        add(_base(o.name))
    out = bytearray()
    out += b'FBLM' + struct.pack('<HH', 1, len(order))
    total_tris = 0
    for nm in order:
        o = by[nm]
        me = o.data
        me.calc_loop_triangles()
        par = _base(o.get("parent", ""))
        pi = order.index(par) if par in order else -1
        ppiv = Vector(by[par].location) if pi >= 0 else Vector((0, 0, 0))
        piv = Vector(o.location) - ppiv
        attr = me.color_attributes["Col"]
        cn = me.corner_normals
        vmap, vdata, idx = {}, [], []
        for t in me.loop_triangles:
            tri = []
            for li in t.loops:
                co = me.vertices[me.loops[li].vertex_index].co
                n = cn[li].vector if o.get('mat') != 4 else me.vertices[me.loops[li].vertex_index].normal      # (wires: outward from their middle, Hull.shader widens them along it)
                c = attr.data[li].color_srgb
                key = (round(co.x, 5), round(co.y, 5), round(co.z, 5), round(n.x, 3), round(n.y, 3), round(n.z, 3),
                       int(c[0] * 255 + 0.5), int(c[1] * 255 + 0.5), int(c[2] * 255 + 0.5), int((1.0 - c[3]) * 255 + 0.5))
                vi = vmap.get(key)
                if vi is None:
                    vi = len(vdata)
                    vmap[key] = vi
                    vdata.append(key)
                tri.append(vi)
            idx += [tri[0], tri[2], tri[1]]   # flip winding (handedness change)
        total_tris += len(idx) // 3
        nb = nm.encode('utf-8')
        out += struct.pack('<B', len(nb)) + nb
        out += struct.pack('<hB', pi, int(o.get("mat", 0)))
        out += struct.pack('<3f', *_u(piv))
        out += struct.pack('<II', len(vdata), len(idx))
        for k in vdata:
            out += struct.pack('<3f', *_u(k[0:3]))
            out += struct.pack('<3f', *_u(k[3:6]))
            out += struct.pack('<4B', k[6], k[7], k[8], k[9])
        if len(vdata) < 65536:
            out += struct.pack('<%dH' % len(idx), *idx)
        else:
            out += struct.pack('<%dI' % len(idx), *idx)
    os.makedirs(path, exist_ok=True)
    with open(os.path.join(path, name + '.bytes'), 'wb') as f:
        f.write(out)
    print('[export] %-16s parts=%-2d tris=%-5d bytes=%d' % (name, len(order), total_tris, len(out)))
    return total_tris


# ───────────────────────── preview sheet ─────────────────────────
_sheet = []


def stash(name, objs, footprint=2.0):
    """Park a finished model for the contact-sheet render."""
    _sheet.append((name, [o for o in objs if o is not None], footprint))


def render_sheet(path, cols=6, cell=3.2, res=(1600, 1000), view=(0, -1, 0.72), zoom=1.0, bg=(0.16, 0.17, 0.22)):
    sc = bpy.context.scene
    n = len(_sheet)
    rows = (n + cols - 1) // cols
    for k, (name, objs, fp) in enumerate(_sheet):
        cx = (k % cols - (cols - 1) / 2) * cell
        cy = (k // cols - (rows - 1) / 2) * cell * 1.15
        for o in objs:
            o.location = Vector(o.location) + Vector((cx, cy, 0))
    # ground
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=max(cols, rows) * cell)
    g = bpy.data.meshes.new("ground")
    bm.to_mesh(g)
    bm.free()
    go = bpy.data.objects.new("ground", g)
    go.location = (0, 0, -0.001)
    sc.collection.objects.link(go)
    g.color_attributes.new("Col", 'BYTE_COLOR', 'CORNER')
    for d in g.color_attributes["Col"].data:
        d.color_srgb = (0.93, 0.89, 0.80, 1)
    cam_d = bpy.data.cameras.new("cam")
    cam_d.type = 'ORTHO'
    span_x = cols * cell
    span_y = rows * cell * 1.15
    cam_d.ortho_scale = max(span_x, span_y * res[0] / res[1] * 0.9) / zoom + 1.0
    cam = bpy.data.objects.new("cam", cam_d)
    v = Vector(view).normalized()
    cam.location = Vector((0, 0, 0.8)) + v * 60
    cam.rotation_euler = (-v).to_track_quat('-Z', 'Y').to_euler()
    sc.collection.objects.link(cam)
    sc.camera = cam
    sc.render.engine = 'BLENDER_WORKBENCH'
    sh = sc.display.shading
    sh.light = 'STUDIO'
    sh.color_type = 'VERTEX'
    sh.show_shadows = True
    sh.shadow_intensity = 0.35
    sh.show_cavity = False
    sh.show_object_outline = False
    sc.display.light_direction = (0.35, 0.45, 0.82)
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
    print('[sheet]', path)
