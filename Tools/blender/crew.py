# Bridge crew of the Blue flagship. Run: Blender -b --python Tools/blender/crew.py -- [noexport] [only=Name]
#
# Bodies, skin, suit, shoes and eyes come from the MakeHuman community assets (CC0) through the MPFB extension:
#   Blender --online-mode --command extension install --sync --enable mpfb
#   asset packs "makehuman_system_assets" and "suits01" unpacked into the extension's user data folder
# The game's models carry colours in their vertices, no pictures: skin, eyes and brows are sampled from the photographs into a dense mesh.
# The suit is given a little too much cloth and dropped onto the posed body by Blender's cloth solver, so its folds are where they belong.
# Caps, rank rings, buttons, cords, ribbons, headsets, binoculars and every pose are made here. Models stand with their feet at the origin,
# facing the game's +Z. Parts: Body (cloth), Gear (metal, leather), Head (skin, hair, cap; pivot at the neck, turned by Bridge.cs), HeadGear.
import sys, os, math, importlib
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from interiorkit import *
from weld import weld
from craft_shapes import comet
import addon_utils
import numpy as np
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree
from mathutils.interpolate import poly_3d_calc

ROOT = os.path.normpath(os.path.join(HERE, '..', '..'))
OUT = os.path.join(ROOT, 'Assets', 'Resources', 'Models')
PREV = os.path.join(HERE, '_preview')
ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
EXPORT = 'noexport' not in ARGS
ONLY = [a[5:] for a in ARGS if a.startswith('only=')]

NAVY, NAVY2, WHITE, GOLD, TIE, SHIRT, BLACKL, HAIR = '#373d4a', '#1b1f28', '#e9ecee', '#c79a3c', '#0c0d10', '#dfe4e6', '#0d0d0f', '#120f0e'


def services():
    addon_utils.enable('bl_ext.blender_org.mpfb', default_set=False)
    b = 'bl_ext.blender_org.mpfb.services.'
    return (importlib.import_module(b + 'humanservice').HumanService, importlib.import_module(b + 'targetservice').TargetService,
            importlib.import_module(b + 'locationservice').LocationService)


class Person:
    def __init__(self, name, age=0.5, muscle=0.55, weight=0.5, height=0.55, prop=0.65, asian=1.0, brow='eyebrow001', suit='toigo_male_double-breasted_suit'):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        HS, TS, LS = services()
        self.HS, self.D, self.name = HS, LS.get_user_data(), name
        inf = TS.get_default_macro_info_dict()
        inf.update(gender=1.0, age=age, muscle=muscle, weight=weight, height=height, proportions=prop)
        inf['race'] = dict(asian=asian, caucasian=1.0 - asian, african=0.0)
        self.h = HS.create_human(macro_detail_dict=inf)
        self.rig = HS.add_builtin_rig(self.h, 'game_engine')
        self.suit = self.wear('clothes', suit)
        self.shoes = self.wear('clothes', 'shoes01')
        self.brow = self.wear('eyebrows', brow)
        self.eyes = self.wear('eyes', 'low-poly')
        bpy.context.view_layer.update()

    def wear(self, sub, nm):
        d = os.path.join(self.D, sub, nm)
        f = [x for x in os.listdir(d) if x.endswith('.mhclo')][0]
        return self.HS.add_mhclo_asset(os.path.join(d, f), self.h, asset_type=dict(clothes='Clothes', hair='Hair', eyebrows='Eyebrows', eyes='Eyes')[sub], subdiv_levels=0)

    # —— posing in armature space (Blender axes: the figure faces -Y, its left hand is +X) ——
    def pb(self, n):
        return self.rig.pose.bones[n]

    def aim(self, bone, d, roll=0.0):
        """Point a bone along d (Blender axes), then roll it about itself."""
        p = self.pb(bone)
        cur = (p.tail - p.head).normalized()
        d = Vector(d).normalized()
        q = cur.rotation_difference(d)
        if roll:
            q = Matrix.Rotation(math.radians(roll), 3, d).to_quaternion() @ q
        m = q.to_matrix().to_4x4() @ p.matrix.to_3x3().to_4x4()
        m.translation = p.head
        p.matrix = m
        bpy.context.view_layer.update()

    def turn(self, bone, axis, deg):
        """Rotate a bone about a world axis through its head."""
        p = self.pb(bone)
        m = Matrix.Rotation(math.radians(deg), 4, Vector(axis)) @ p.matrix.to_3x3().to_4x4()
        m.translation = p.head
        p.matrix = m
        bpy.context.view_layer.update()

    def move(self, bone, d):
        p = self.pb(bone)
        m = p.matrix.copy()
        m.translation += Vector(d)
        p.matrix = m
        bpy.context.view_layer.update()

    def arm(self, side, elbow, hand, roll=0.0, hroll=0.0, wrist=None):
        """Place a hand: directions of the upper and the lower arm; optional wrist direction."""
        self.aim('upperarm_' + side, elbow, 0)
        self.aim('lowerarm_' + side, hand, roll)
        self.aim('hand_' + side, wrist or hand, hroll)

    def reach(self, side, target, pole):
        """Two-bone IK: wrist to target (Blender axes), elbow toward pole."""
        u, l = self.pb('upperarm_' + side), self.pb('lowerarm_' + side)
        a, t = u.head.copy(), Vector(target)
        L1, L2 = u.length, l.length
        d = t - a
        D = min(d.length, (L1 + L2) * 0.995)
        dn = d.normalized()
        x = (L1 * L1 - L2 * L2 + D * D) / (2 * D)
        y = math.sqrt(max(0.0, L1 * L1 - x * x))
        pv = Vector(pole) - dn * Vector(pole).dot(dn)
        e = a + dn * x + pv.normalized() * y
        self.aim('upperarm_' + side, e - a)
        self.aim('lowerarm_' + side, a + dn * D - e)

    def curl(self, side, deg, thumb=None, spread=0.0):
        """Close the fingers: each joint turns about the hand's side axis."""
        h = self.pb('hand_' + side)
        f = (self.pb('middle_01_' + side).tail - self.pb('middle_01_' + side).head).normalized()
        across = (self.pb('index_01_' + side).head - self.pb('pinky_01_' + side).head).normalized()
        s = 1 if side == 'l' else -1
        for fn in ('index', 'middle', 'ring', 'pinky'):
            for k in (1, 2, 3):
                self.turn('%s_0%d_%s' % (fn, k, side), across, -deg * s * (1.0 if k > 1 else 0.8))
        if thumb is not None:
            for k in (2, 3):
                self.turn('thumb_0%d_%s' % (k, side), across, -thumb * s)

    def grip(self, side, bar, axis, hdir, r=0.016, pole=(0.55, 0.45, -1.0), curl=(58, 78, 52), palm_at=0.088, thumb=(24, 34)):
        """Close a hand round a bar: bar = a point on it, axis = its direction (thumb side), hdir = the way the hand comes in.
        The wrist is put where the bar lies across the palm at the root of the fingers."""
        s = 1 if side == 'l' else -1
        hdir, axis, bar = Vector(hdir).normalized(), Vector(axis).normalized(), Vector(bar)
        axis = (axis - hdir * axis.dot(hdir)).normalized()
        back = hdir.cross(axis) * (-s)                              # out of the back of the hand
        wrist = bar - hdir * palm_at + back * (r + 0.014)
        self.reach(side, wrist, (pole[0] * s, pole[1], pole[2]))
        self.aim('hand_' + side, hdir)
        cur = (self.pb('index_01_' + side).head - self.pb('pinky_01_' + side).head)
        cur = (cur - hdir * cur.dot(hdir)).normalized()
        a = math.degrees(math.atan2(cur.cross(axis).dot(hdir), cur.dot(axis)))
        self.turn('hand_' + side, hdir, a)
        across = (self.pb('index_01_' + side).head - self.pb('pinky_01_' + side).head).normalized()
        # which way do the fingers close? toward the palm (away from the back of the hand)
        sign = 1 if (Matrix.Rotation(math.radians(30), 3, across) @ hdir).dot(back) < 0 else -1
        for fn, spread in (('index', 0.94), ('middle', 1.0), ('ring', 1.04), ('pinky', 1.08)):
            for k in (1, 2, 3):
                self.turn('%s_0%d_%s' % (fn, k, side), across, sign * curl[k - 1] * spread)
        t = self.pb('thumb_01_' + side)
        self.turn('thumb_01_' + side, hdir, -s * 18)
        for k, d in zip((2, 3), thumb):
            self.turn('thumb_0%d_%s' % (k, side), across, sign * d)
        print('[grip] %s wrist err %.3f' % (side, (self.pb('hand_' + side).head - wrist).length))

    def flat(self, side, at, hdir, thumb, pole, curl=10):
        """Lay the palm on a point: hdir = the way the fingers point, thumb = the side the thumb is on."""
        s = 1 if side == 'l' else -1
        hdir = Vector(hdir).normalized()
        axis = Vector(thumb)
        axis = (axis - hdir * axis.dot(hdir)).normalized()
        back = hdir.cross(axis) * (-s)                              # out of the back of the hand
        self.reach(side, Vector(at) - hdir * 0.066 + back * 0.020, pole)
        self.aim('hand_' + side, hdir)
        cur = self.pb('index_01_' + side).head - self.pb('pinky_01_' + side).head
        cur = (cur - hdir * cur.dot(hdir)).normalized()
        self.turn('hand_' + side, hdir, math.degrees(math.atan2(cur.cross(axis).dot(hdir), cur.dot(axis))))
        across = (self.pb('index_01_' + side).head - self.pb('pinky_01_' + side).head).normalized()
        sign = 1 if (Matrix.Rotation(math.radians(30), 3, across) @ hdir).dot(back) < 0 else -1
        for fn in ('index', 'middle', 'ring', 'pinky'):
            for k in (1, 2, 3):
                self.turn('%s_0%d_%s' % (fn, k, side), across, sign * curl)

    def ears(self):
        """Where the ear cups will sit (as build() and deck_helmet() place them), outer faces, left and right."""
        co = [v.co for v in self.bake(self.h, 'probe').vertices]
        zt = max(c.z for c in co)
        band = [c for c in co if zt - 0.085 < c.z < zt - 0.060]
        x0, x1, y0, y1 = min(c.x for c in band), max(c.x for c in band), min(c.y for c in band), max(c.y for c in band)
        return [Vector(((x0 + x1) / 2 + s * ((x1 - x0) / 2 + 0.031), (y0 + y1) / 2 + 0.010, zt - 0.114)) for s in (1, -1)]

    # —— baking ——
    def bake(self, ob, name):
        dg = bpy.context.evaluated_depsgraph_get()
        ev = ob.evaluated_get(dg)
        me = bpy.data.meshes.new_from_object(ev, preserve_all_data_layers=True, depsgraph=dg)
        me.transform(ob.matrix_world)
        return me


def mesh_part(me, name, colour, faces=None, mat=HULL):
    """Copy (a subset of) a baked mesh into a kit object with corner colours. colour(co, normal) -> rgb."""
    bm = bmesh.new()
    bm.from_mesh(me)
    if faces is not None:
        bm.faces.ensure_lookup_table()
        dead = [f for f in bm.faces if not faces(f)]
        bmesh.ops.delete(bm, geom=dead, context='FACES')
    if not bm.faces:
        bm.free()
        return None
    m2 = bpy.data.meshes.new(name)
    bm.to_mesh(m2)
    bm.free()
    for a in list(m2.color_attributes):
        m2.color_attributes.remove(a)
    m2.materials.clear()
    ob = bpy.data.objects.new(name, m2)
    bpy.context.scene.collection.objects.link(ob)
    ob['mat'], ob['parent'] = mat, ''
    m2.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
    paint(ob, (lambda co, n, fi: colour(co, n)) if callable(colour) else colour, jit=0.0)
    return ob


def crest():
    """Cap badge, in the xz plane facing -Y: the fleet's silver comet on a blue disc, a gold laurel round it."""
    g = [lathe('Badge', [(0.0100, 0), (0.0100, 0.0022), (0.0090, 0.0034), (0.0082, 0.0024), (0, 0.0024)], segs=28, rot=(90, 0, 0), col=GOLD, jit=0),
         lathe('Badge', [(0.0083, 0.0025), (0, 0.0025)], segs=28, rot=(90, 0, 0), col='#1f4c9c', jit=0)]
    # the star flies up to the wearer's right, its three streaks behind it
    k, c45 = 0.0056, math.sqrt(0.5)
    for n, poly in enumerate(comet(0.07)):
        q = [((a_ + 0.30) * k, u_ * k) for a_, u_ in poly]
        q = [((-a_ + u_) * c45, (a_ + u_) * c45) for a_, u_ in q]
        bm = bmesh.new()
        rim = [bm.verts.new((x, -0.0026, z)) for x, z in q]
        cx_, cz_ = sum(x for x, _ in q) / len(q), sum(z for _, z in q) / len(q)
        top = bm.verts.new((cx_, -0.0046 if n == 0 else -0.0032, cz_))
        for i in range(len(rim)):
            bm.faces.new((rim[i], rim[(i + 1) % len(rim)], top))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        if sum((f.normal for f in bm.faces), Vector()).y > 0:
            bmesh.ops.reverse_faces(bm, faces=bm.faces)
        g.append(finish(bm, 'Badge', col='#dfe3e6', jit=0))
    for sg in (-1, 1):
        for k in range(7):
            t = math.radians(-78 + k * 23)                             # up the arc, from the ribbon at the bottom
            for lane, r, tilt_ in ((0, 0.0138, 26), (1, 0.0168, -20)):
                an = t + math.radians(8) * lane
                at = Vector((math.cos(an) * r, 0, math.sin(an) * r))
                o = ico('Badge', r=1.0, sub=1, squash=(0.0019, 0.0014, 0.0049 - 0.0003 * k), col=GOLD, jit=0)
                M = Matrix.Translation(at) @ Matrix.Rotation(-an - math.radians(tilt_ - 6), 4, 'Y')
                for v in o.data.vertices:
                    v.co = M @ v.co
                    v.co.x *= sg
                if sg < 0:
                    o.data.flip_normals()
                g.append(o)
    for a_ in (-32, 32):
        g.append(box('Badge', (0.0095, 0.0026, 0.0032), rot=(0, a_, 0), loc=(math.copysign(0.0042, a_), -0.0008, -0.0170), col=GOLD, jit=0))
    g.append(ico('Badge', r=0.0026, sub=1, loc=(0, -0.0016, -0.0160), col=GOLD, jit=0))
    return g


def cap(c, ax, ay, z, white, tilt=-7.0, badge=True):
    """Officer's peaked cap round a head: c = centre of the skull at the hat line, ax/ay half-widths there (side, fore-aft)."""
    obs, gear = [], []
    top = WHITE if white else NAVY
    band = NAVY2

    def ring(rx, ry, h, dy=0.0, front=0.0, n=40):
        pts = []
        for i in range(n):
            a = 2 * math.pi * i / n
            y = -math.cos(a)
            lift = front * (0.5 - 0.5 * y) ** 2 if front else 0.0        # the crown rises smoothly toward the front
            pts.append(Vector((math.sin(a) * rx, y * ry + dy, h + lift)))
        return pts
    prof = [(1.02, 1.02, -0.012, 0, 0), (1.045, 1.04, 0.0, 0, 0), (1.045, 1.04, 0.030, 0, 0.002), (1.06, 1.055, 0.036, 0, 0.004), (1.27, 1.205, 0.060, -0.004, 0.016),
            (1.325, 1.25, 0.0695, -0.005, 0.0205), (1.335, 1.26, 0.0735, -0.005, 0.0215), (1.348, 1.272, 0.0752, -0.005, 0.0218), (1.348, 1.272, 0.0778, -0.005, 0.0218), (1.332, 1.257, 0.0792, -0.005, 0.022), (1.24, 1.17, 0.0818, -0.0045, 0.022), (1.05, 0.99, 0.0825, -0.004, 0.0205), (0.80, 0.755, 0.0805, -0.003, 0.0185), (0.52, 0.49, 0.0785, -0.002, 0.016), (0.24, 0.225, 0.0775, -0.001, 0.0135)]
    # (the crown as worn at sea: low, a finger's breadth wider than the band)
    prof = [r if r[2] <= 0.0301 else (1.045 + (r[0] - 1.045) * 0.70 if r[0] > 1.045 else r[0], 1.04 + (r[1] - 1.04) * 0.70 if r[1] > 1.04 else r[1], 0.030 + (r[2] - 0.030) * 0.62, r[3], r[4] * 0.80) for r in prof]
    bm = bmesh.new()
    rings = [[bm.verts.new(p) for p in ring(ax * r[0], ay * r[1], r[2], r[3], r[4])] for r in prof]
    for a, b in zip(rings[:-1], rings[1:]):
        for i in range(len(a)):
            j = (i + 1) % len(a)
            bm.faces.new((a[i], a[j], b[j], b[i]))
    ctr = bm.verts.new(Vector((0, 0, prof[-1][2] + 0.0024)))
    for i in range(len(rings[-1])):
        bm.faces.new((rings[-1][i], rings[-1][(i + 1) % len(rings[-1])], ctr))
    R = Matrix.Translation(Vector((c[0], c[1], z))) @ Matrix.Rotation(math.radians(tilt), 4, 'X')
    bmesh.ops.transform(bm, matrix=R, verts=bm.verts)
    inv = R.inverted()
    ob = finish(bm, 'Cap', col='#ffffff', jit=0)
    paint(ob, lambda co, n, fi: hexc(band) if (inv @ co).z < 0.033 else hexc(top), jit=0.0)
    obs.append(ob)
    # peak
    bm = bmesh.new()
    rows = []
    for k in range(6):
        t = k / 5
        row = []
        for i in range(15):
            a = math.radians(-66 + 132 * i / 14)
            w = max(0.0, math.cos(a * 1.34)) ** 0.62                      # (full at the brow, nothing at the temples)
            row.append(bm.verts.new(R @ Vector((math.sin(a) * ax * (1.035 + 0.13 * t * w), -math.cos(a) * ay * (1.035 + 0.57 * t * w), 0.004 - 0.031 * w * t ** 1.4))))
        rows.append(row)
    for a, b in zip(rows[:-1], rows[1:]):
        for i in range(14):
            bm.faces.new((a[i], a[i + 1], b[i + 1], b[i]))
    ret = bmesh.ops.extrude_face_region(bm, geom=list(bm.faces))
    bmesh.ops.translate(bm, vec=Vector((0, 0, 0.0035)), verts=[v for v in ret['geom'] if isinstance(v, bmesh.types.BMVert)])
    gear.append(finish(bm, 'Peak', col=BLACKL, jit=0))
    # gold chin strap over the peak, side buttons, badge
    strap = [R @ Vector((math.sin(a) * ax * 1.075, -math.cos(a) * ay * 1.075, 0.013)) for a in [math.radians(-78 + 156 * i / 18) for i in range(19)]]
    gear.append(sweep('Strap', strap, 0.0034, segs=6, col=GOLD))
    for sg in (-1, 1):
        gear.append(ico('Btn', r=0.0058, sub=2, loc=tuple(R @ Vector((sg * ax * 1.06, -ay * 0.20, 0.013))), col=GOLD, jit=0))
    if badge:
        p = Vector((0, -ay * 1.085, 0.036))
        lean = Matrix.Rotation(math.radians(-11), 4, 'X')               # the band of the cap leans back a little
        for o in crest():
            for v in o.data.vertices:
                v.co = R @ (lean @ v.co + p)
            gear.append(o)
    return obs, gear


def binoculars(M, s=1.0):
    """7×50 glasses with prisms: eyepieces toward +Y (the face, 64 mm apart), the wide objectives toward -Y; M places them."""
    g, DK, RIM = [], '#1c1e21', '#2c2f33'
    for sg in (-1, 1):
        e, x = sg * 0.032, sg * 0.0555
        g.append(lathe('Eye', [(0.0125, 0), (0.0165, 0.004), (0.0165, 0.020), (0.0135, 0.024), (0.0135, 0.032)], segs=20, rot=(-90, 0, 0), loc=(e, 0.026, 0.004), col='#0c0d0e'))
        g.append(box('Prism', (0.049, 0.034, 0.043), loc=(sg * 0.0440, 0.011, 0.001), col=DK, bevel=0.009))
        for y in (0.029, -0.007):
            g.append(box('Plate', (0.046, 0.0022, 0.040), loc=(sg * 0.0440, y, 0.001), col=RIM, bevel=0.0009))
        g.append(lathe('Tube', [(0.0185, 0), (0.0195, 0.012), (0.0215, 0.030), (0.0262, 0.066), (0.0280, 0.080), (0.0305, 0.084), (0.0305, 0.106), (0.0270, 0.106), (0.0255, 0.092)], segs=26, rot=(90, 0, 0), loc=(x, -0.006, -0.002), col=DK))
        g.append(lathe('Lens', [(0.0258, 0), (0.0, 0.004)], segs=26, rot=(90, 0, 0), loc=(x, -0.006 - 0.094, -0.002), col='#1d3a55'))
    g.append(tube_y('Hinge', 0.030, -0.034, 0.0062, 0.0062, x=0, z=0.004, segs=14, col=RIM))
    for y in (0.020, -0.022):
        g.append(box('Arm', (0.050, 0.0085, 0.010), loc=(0, y, 0.004), col=DK, bevel=0.002))
    g.append(tube_y('Focus', 0.040, 0.028, 0.0088, 0.0088, x=0, z=0.004, segs=16, col='#33373b'))
    for o in g:
        for v in o.data.vertices:
            v.co = M @ (v.co * s)
    return g


def headset(c, ax, z):
    """Telephone set of a talker: band over the cap, earpieces, mouthpiece on an arm."""
    g = []
    pts = [Vector((math.sin(a) * (ax + 0.030), c[1] + 0.012, z - 0.03 + math.cos(a) * 0.128)) for a in [math.radians(-88 + 176 * i / 16) for i in range(17)]]
    g.append(sweep('Band', pts, 0.0045, segs=6, col=METAL))
    for sg in (-1, 1):
        g.append(lathe('Ear', [(0.036, 0), (0.038, 0.008), (0.034, 0.020), (0.018, 0.026), (0, 0.027)], segs=24, rot=(0, 90 * sg, 0), loc=(c[0] + sg * (ax + 0.006), c[1] + 0.012, z - 0.050), col='#202327'))
    m0 = Vector((c[0] + ax + 0.026, c[1] + 0.006, z - 0.062))
    g.append(sweep('Arm', [m0, m0 + Vector((0.004, -0.050, -0.040)), Vector((c[0] + 0.028, c[1] - 0.128, z - 0.128))], [0.0034, 0.003, 0.003], segs=6, col=METAL))
    g.append(ico('Mic', r=0.012, sub=2, loc=(c[0] + 0.026, c[1] - 0.130, z - 0.129), col='#17191c', jit=0))
    return g


# ───────────── pictures into vertices ─────────────
_img = {}


def picture(path):
    """RGBA array (sRGB values, row 0 at the bottom)."""
    if path not in _img:
        im = bpy.data.images.load(path)
        a = np.empty(im.size[0] * im.size[1] * 4, np.float32)
        im.pixels.foreach_get(a)
        _img[path] = a.reshape(im.size[1], im.size[0], 4)
        bpy.data.images.remove(im)
    return _img[path]


def sample(pic, uv):
    """Bilinear lookup; uv: n × 2."""
    h, w = pic.shape[:2]
    x, y = (uv[:, 0] % 1.0) * w - 0.5, (uv[:, 1] % 1.0) * h - 0.5
    x0, y0 = np.floor(x).astype(int), np.floor(y).astype(int)
    fx, fy = (x - x0)[:, None], (y - y0)[:, None]
    g = lambda yy, xx: pic[np.clip(yy, 0, h - 1), np.clip(xx, 0, w - 1)]
    return (g(y0, x0) * (1 - fx) + g(y0, x0 + 1) * fx) * (1 - fy) + (g(y0 + 1, x0) * (1 - fx) + g(y0 + 1, x0 + 1) * fx) * fy


def loops_uv(me):
    a = np.empty(len(me.loops) * 2, np.float32)
    me.uv_layers.active.data.foreach_get('uv', a)
    return a.reshape(-1, 2)


def loops_vi(me):
    a = np.empty(len(me.loops), np.int32)
    me.loops.foreach_get('vertex_index', a)
    return a


def verts_co(me):
    a = np.empty(len(me.vertices) * 3, np.float32)
    me.vertices.foreach_get('co', a)
    return a.reshape(-1, 3)


def set_cols(ob, rgb):
    """rgb: one sRGB colour per corner (n × 3)."""
    me = ob.data
    for a in list(me.color_attributes):
        me.color_attributes.remove(a)
    at = me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
    c = np.ones((len(me.loops), 4), np.float32)
    c[:, :3] = np.clip(rgb, 0, 1)
    at.data.foreach_set('color_srgb', c.ravel())


def as_object(me, name, keep=None):
    """A bare object from a mesh; keep(face) chooses faces."""
    m2 = me.copy()
    if keep is not None:
        bm = bmesh.new()
        bm.from_mesh(m2)
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if not keep(f)], context='FACES')
        bm.to_mesh(m2)
        bm.free()
    m2.materials.clear()
    ob = bpy.data.objects.new(name, m2)
    bpy.context.scene.collection.objects.link(ob)
    ob['mat'], ob['parent'] = HULL, ''
    return ob


def dense(ob, levels):
    """Catmull-Clark, applied; texture coordinates and vertex groups come along."""
    if levels <= 0:
        return ob
    m = ob.modifiers.new('s', 'SUBSURF')
    m.levels = m.render_levels = levels
    m.use_limit_surface = False
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    ob.modifiers.clear()
    old = ob.data
    ob.data = me
    bpy.data.meshes.remove(old)
    return ob


def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


# ───────────── cloth ─────────────
LAPEL = (0.455, 0.555, 0.415, 0.675)                                # where the suit's lapels lie on its pattern (u, u, v, v)
BUTTON = (0.805, 0.965, 0.80, 0.96)


def drape(suit, body, pins, tight, frames=36, extra=0.055):
    """Give the posed suit a little too much cloth and let it fall onto the body. pins: weight per vertex (1 = stays); tight: 1 = cut to measure."""
    g = suit.vertex_groups.new(name='pin')
    for i, w in enumerate(pins):
        if w > 0.001:
            g.add([i], float(w), 'REPLACE')
    q = suit.vertex_groups.new(name='tight')
    for i, w in enumerate(tight):
        if w > 0.001:
            q.add([i], float(w), 'REPLACE')
    c = suit.modifiers.new('cloth', 'CLOTH')
    st = c.settings
    st.quality = 9
    st.mass = 0.32
    st.air_damping = 2.0
    st.tension_stiffness = st.compression_stiffness = 22
    st.shear_stiffness = 8
    st.bending_stiffness = 2.6
    st.tension_damping = st.compression_damping = 12
    st.shear_damping = 8
    st.bending_damping = 0.8
    st.shrink_min, st.shrink_max = -extra, 0.0
    st.vertex_group_shrink = 'tight'
    st.vertex_group_mass = 'pin'
    st.pin_stiffness = 1.0
    c.collision_settings.use_collision = True
    c.collision_settings.distance_min = 0.004
    c.collision_settings.collision_quality = 3
    c.collision_settings.use_self_collision = True
    c.collision_settings.self_distance_min = 0.003
    body.modifiers.new('hit', 'COLLISION')
    body.collision.thickness_outer = 0.004
    body.collision.cloth_friction = 12
    sc = bpy.context.scene
    sc.frame_start, sc.frame_end = 1, frames + 1
    c.point_cache.frame_start, c.point_cache.frame_end = 1, frames + 1
    for f in range(1, frames + 1):
        sc.frame_set(f)
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(suit.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    a, b = verts_co(suit.data), verts_co(me)
    d = np.linalg.norm(a - b, axis=1)
    print('[drape] verts=%d moved mean %.1f mm max %.1f mm' % (len(d), d.mean() * 1000, d.max() * 1000))
    suit.modifiers.clear()
    suit.data = me
    return suit


def pieces(me):
    """What each vertex of the suit belongs to: 0 jacket, 1 trousers, 2 button, 3 tie, 4 shirt, 5 the shirt's cuffs."""
    n = len(me.vertices)
    par = list(range(n))

    def find(a):
        while par[a] != a:
            par[a] = par[par[a]]
            a = par[a]
        return a
    ed = np.empty(len(me.edges) * 2, np.int32)
    me.edges.foreach_get('vertices', ed)
    for a, b in ed.reshape(-1, 2):
        a, b = find(int(a)), find(int(b))
        if a != b:
            par[a] = b
    lab = np.array([find(i) for i in range(n)])
    co, uv, vi = verts_co(me), loops_uv(me), loops_vi(me)
    kind = np.zeros(n, np.int32)
    for L in np.unique(lab):
        m = lab == L
        u, v = uv[m[vi]].mean(0)
        if co[m, 2].min() < 0.40:
            k = 1
        elif u > 0.80 and v > 0.78:
            k = 2
        elif 0.48 < u < 0.56 and 0.70 < v < 0.81:
            k = 3
        elif np.ptp(co[m, 2]) < 0.40:
            k = 4 if co[m, 2].mean() > 1.20 and abs(co[m, 0].mean()) < 0.05 else 5
        else:
            k = 0
        kind[m] = k
    return kind


def straight_legs(co, sel, legs):
    """Dress trousers: from the middle of the thigh they hang clear of the leg, with an ironed crease before and behind; the hem breaks on the shoe."""
    out, z0 = co.copy(), co[sel, 2].min()
    for i in np.nonzero(sel)[0]:
        x, y, z = (float(q) for q in co[i])
        best = None
        for hip, knee, ank in legs:
            a, b = (knee, hip) if z > knee.z else (ank, knee)
            c = a.lerp(b, max(0.0, min(1.0, (z - a.z) / (b.z - a.z))))
            d = math.hypot(x - c.x, y - c.y)
            if best is None or d < best[0]:
                best = (d, c, knee, ank)
        d, c, knee, ank = best
        w = float(smoothstep(knee.z + 0.27, knee.z - 0.03, np.array(z)))
        if w <= 0 or d < 1e-4:
            continue
        k = max(0.0, min(1.0, (knee.z - z) / (knee.z - ank.z)))
        dx, dy = (x - c.x) / d, (y - c.y) / d
        cs = -dy                                                        # 1 = front, -1 = back
        R = (0.0705 - 0.0035 * k) * (0.93 + 0.17 * abs(cs) ** 6)
        r = d + (max(d + 0.004, R) - d) * w
        dz = float(smoothstep(z0 + 0.20, z0, np.array(z))) * (z0 - (0.034 + 0.030 * max(0.0, cs)))
        out[i] = (c.x + dx * r, c.y + dy * r, z - dz)
    return out


def rim_of(me):
    """Vertices on open edges."""
    bm = bmesh.new()
    bm.from_mesh(me)
    r = np.array([any(len(e.link_faces) < 2 for e in v.link_edges) for v in bm.verts])
    bm.free()
    return r


def lace(bvh, a, b, t, w=0.0105, curl=None, reach=0.10, col=GOLD, lift_=0.0015):
    """Gold braid round a sleeve at t of the forearm a→b: a band laid on the cloth. curl: direction in which the top ring carries its loop."""
    ax = (b - a).normalized()
    c = a.lerp(b, t)
    u = ax.orthogonal().normalized()
    v = ax.cross(u)
    n = 56

    def hit(at, d):
        h = bvh.ray_cast(at + d * reach, -d, reach)
        return (h[0] - at).dot(d) if h[0] is not None else None
    rows = []
    for off, lift in ((-w / 2, 0.0002), (-w / 2 + 0.0008, lift_), (w / 2 - 0.0008, lift_), (w / 2, 0.0002)):
        rr = [hit(c + ax * off, u * math.cos(2 * math.pi * i / n) + v * math.sin(2 * math.pi * i / n)) for i in range(n)]
        good = [r for r in rr if r is not None]
        mid = sorted(good)[len(good) // 2] if good else 0.055
        rr = [min(max(r if r is not None else mid, mid * 0.75), mid * 1.30) for r in rr]
        rr = [max((rr[i - 1] + rr[i] + rr[(i + 1) % n]) / 3, rr[i]) for i in range(n)]
        rows.append([c + ax * off + (u * math.cos(2 * math.pi * i / n) + v * math.sin(2 * math.pi * i / n)) * (rr[i] + lift) for i in range(n)])
    bm = bmesh.new()
    vs = [[bm.verts.new(q) for q in row] for row in rows]
    for p, q in zip(vs[:-1], vs[1:]):
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((p[i], p[j], q[j], q[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    f = max(bm.faces, key=lambda f: (f.calc_center_median() - c).length)
    if f.normal.dot(f.calc_center_median() - c) < 0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    out = [finish(bm, 'Lace', col=col, jit=0)]
    if curl is not None:
        d = (Vector(curl) - ax * Vector(curl).dot(ax)).normalized()
        sd = ax.cross(d)
        R, pts = 0.0115, []
        for i in range(23):
            th = 2 * math.pi * i / 22
            at = c - ax * (w / 2 + R * 0.86 - R * math.cos(th)) + sd * (R * math.sin(th))
            r = hit(at, d)
            pts.append(at + d * ((r if r is not None else 0.055) + 0.0012))
        out.append(sweep('Lace', pts, 0.0036, segs=6, col=GOLD))
    return out


def eye_paint(ey, pic):
    """Brown eyes: the pupil's place comes from the photograph, its colours are drawn by the angle from there. Returns the glints of the room's lamps."""
    me = ey.data
    co, uv, vi = verts_co(me), loops_uv(me), loops_vi(me)
    lum = np.zeros(len(co))
    np.maximum.at(lum, vi, sample(pic, uv)[:, :3].mean(1))
    out = np.ones((len(co), 3), np.float32)
    glint = []
    for left in (True, False):
        m = (co[:, 0] > co[:, 0].mean()) == left
        c = co[m].mean(0)
        r = np.linalg.norm(co[m] - c, axis=1).max()
        q = co[m & (lum < 0.16)]
        ax = (q.mean(0) - c) if len(q) else np.array((0, -1.0, 0))
        ax = ax / np.linalg.norm(ax)
        d = (co[m] - c) / np.linalg.norm(co[m] - c, axis=1)[:, None]
        a = np.degrees(np.arccos(np.clip(d @ ax, -1, 1)))
        white = np.array((0.83, 0.80, 0.77)) * (1 - 0.18 * smoothstep(45, 80, a))[:, None]
        iris = np.array((0.30, 0.175, 0.10)) * (0.55 + 0.75 * smoothstep(12, 23, a))[:, None]
        k = smoothstep(25.5, 28.5, a)[:, None]
        rim = np.exp(-((a - 26.0) / 2.6) ** 2)[:, None]
        cc = iris * (1 - k) + white * k
        cc = cc * (1 - 0.72 * rim)
        cc = cc * smoothstep(9.0, 12.5, a)[:, None] + 0.012
        out[m] = cc
        g = np.array(ax) + np.array((0.16, 0, 0.20))
        g = g / np.linalg.norm(g)
        at = co[m][int(np.argmax(d @ g))]                               # (the ball is flattened: take the place on its surface)
        glint.append(ico('Glint', r=0.0010, sub=1, loc=tuple(at + g * 0.0002), col='#ffffff', emit=0.20, jit=0))
    set_cols(ey, out[vi])
    return glint


def seams(me):
    """Points along the borders of the suit's pattern pieces: sewn seams and hems."""
    bm = bmesh.new()
    bm.from_mesh(me)
    uvl = bm.loops.layers.uv.active
    pts = []
    for e in bm.edges:
        ls = e.link_loops
        cut = len(ls) < 2
        if len(ls) == 2:
            a, b = ls
            cut = (a[uvl].uv - b.link_loop_next[uvl].uv).length > 1e-3 or (a.link_loop_next[uvl].uv - b[uvl].uv).length > 1e-3
        if cut:
            for k in range(4):
                pts.append(e.verts[0].co.lerp(e.verts[1].co, k / 3))
    bm.free()
    kd = KDTree(len(pts))
    for i, q in enumerate(pts):
        kd.insert(q, i)
    kd.balance()
    return kd


def in_uv(uv, box_):
    return (uv[:, 0] > box_[0]) & (uv[:, 0] < box_[1]) & (uv[:, 1] > box_[2]) & (uv[:, 1] < box_[3])


# ───────────── small things on the uniform ─────────────
def surf_front(bvh, x, z, y0=-0.6, lift=0.0):
    h = bvh.ray_cast(Vector((x, y0, z)), Vector((0, 1, 0)))
    if h[0] is None:
        return Vector((x, -0.12, z)), Vector((0, -1, 0))
    n = h[1] if h[1].y < 0 else -h[1]
    return h[0] + n * lift, n


def place(obs, at, n, up=(0, 0, 1)):
    """Put flat things built in the xz plane (facing -Y) onto a surface."""
    n = Vector(n).normalized()
    x = Vector(up).cross(-n).normalized() * -1
    z = x.cross(n) * -1
    M = Matrix((x, -n, z)).transposed().to_4x4()
    if M.determinant() < 0:
        M = Matrix((-x, -n, z)).transposed().to_4x4()
    M.translation = at
    for o in obs:
        for v in o.data.vertices:
            v.co = M @ v.co
    return obs


def button(at, n, r=0.0095):
    o = lathe('Button', [(r, 0), (r, r * 0.30), (r * 0.86, r * 0.52), (r * 0.72, r * 0.46), (r * 0.40, r * 0.62), (0, r * 0.70)], segs=18, rot=(90, 0, 0), col=GOLD, jit=0)
    return place([o], at, n)


def ribbons(bvh, cx, cz, rows):
    out = []
    w, h = 0.0165, 0.0062
    for r, row in enumerate(rows):
        for i, bands in enumerate(row):
            x, z = cx + (i - (len(row) - 1) / 2) * (w + 0.0008), cz - r * (h + 0.0010)
            at, n = surf_front(bvh, x, z, lift=0.0022)
            k = len(bands)
            obs = [box('Rib', (w / k, 0.0016, h), loc=((j + 0.5) / k * w - w / 2, 0, 0), col=c, jit=0) for j, c in enumerate(bands)]
            out += place(obs, at, n)
    return out


def cords(bvh, P0, buttons):
    """Aiguillette: plaited gold cords from the right shoulder across the chest to the first button, with two loose loops and their points."""
    out = []
    A = Vector(P0)
    for k, (B, sag, r) in enumerate(((buttons[0], 0.055, 0.0036), (buttons[0], 0.092, 0.0036), (buttons[1], 0.150, 0.0030))):
        pts = []
        for i in range(25):
            t = i / 24
            x, z = A.x + (B.x - A.x) * t, A.z + (B.z - A.z) * t - sag * 4 * t * (1 - t)
            q, n = surf_front(bvh, x, z, lift=0.0055 + 0.002 * k)
            if t < 0.12:
                q = Vector(P0).lerp(q, t / 0.12)
            pts.append(q)
        # twisted look: two strands round a common spine
        for ph in (0.0, math.pi):
            tw = []
            for i, q in enumerate(pts):
                d = (pts[min(i + 1, 24)] - pts[max(i - 1, 0)]).normalized()
                a = d.cross(Vector((0, -1, 0))).normalized()
                b = d.cross(a)
                an = ph + i * 1.35
                tw.append(q + (a * math.cos(an) + b * math.sin(an)) * r * 0.62)
            out.append(sweep('Cord', tw, r * 0.80, segs=6, col=GOLD))
    # the two metal points hang from the shoulder
    for dx in (0.0, 0.017):
        q0 = A + Vector((0.012 + dx, -0.012, -0.030))
        q0, n = surf_front(bvh, q0.x, q0.z, lift=0.007)
        q1, n1 = surf_front(bvh, q0.x + 0.006, q0.z - 0.095, lift=0.007)
        q2, _ = surf_front(bvh, q0.x + 0.008, q0.z - 0.140, lift=0.007)
        out.append(sweep('Tail', [A + Vector((dx, 0, 0)), q0, q1], 0.0026, segs=6, col=GOLD))
        out.append(sweep('Point', [q1, q2], [0.0036, 0.0020], segs=8, col=GOLD))
    out.append(sweep('Knot', [A + Vector((-0.012, 0.012, 0.004)), A + Vector((0.0, -0.004, 0.006)), A + Vector((0.026, -0.010, -0.004))], [0.0075, 0.0085, 0.0070], segs=8, col=GOLD))
    return out


def shade(targets, around, dist, strength, samples):
    bake_ao(targets, strength=strength, dist=dist, ground=False, samples=samples, around=[o for o in around if o not in targets])


def drop_scalp(hd, c, zb, tilt, h):
    """The part of the skull inside the cap is never seen, and a low crown would cut through it."""
    inv = (Matrix.Translation(Vector((c[0], c[1], zb))) @ Matrix.Rotation(math.radians(tilt), 4, 'X')).inverted()
    bm = bmesh.new()
    bm.from_mesh(hd.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if all((inv @ v.co).z > h for v in f.verts)], context='FACES')
    bm.to_mesh(hd.data)
    bm.free()


def uniform(others, legs_, neck, sleeves, whole, rings, staff, medals, rs):
    """The officer's double-breasted coat and trousers, draped, with braid, buttons, cords and ribbons."""
    su = as_object(others['suit'], 'Suit')
    su = dense(su, 1)
    uv, vi, co = loops_uv(su.data), loops_vi(su.data), verts_co(su.data)
    kind = pieces(su.data)
    print('[suit]', {n_: int((kind == k).sum()) for k, n_ in enumerate(('jacket', 'trousers', 'button', 'tie', 'shirt', 'cuff'))})
    co = straight_legs(co, kind == 1, legs_)
    su.data.vertices.foreach_set('co', co.ravel())
    stiff = np.zeros(len(co))
    stiff[vi[in_uv(uv, LAPEL) & (kind[vi] == 0)]] = 1.0                                          # lapels, buttons, shirt and tie keep their shape
    stiff[kind >= 2] = 1.0
    kd = KDTree(int((stiff > 0.5).sum()))
    for i in np.nonzero(stiff > 0.5)[0]:
        kd.insert(co[i], int(i))
    kd.balance()
    near = np.array([kd.find(c)[2] for c in co])
    front = co[:, 1] < neck.y - 0.03
    stiff = np.maximum(stiff, np.where(front, smoothstep(0.050, 0.012, near), smoothstep(0.030, 0.008, near)))
    hem = np.nonzero(rim_of(su.data) & (kind == 0) & (co[:, 2] < neck.z - 0.40))[0]              # the jacket's hem is taped, it does not curl
    kh = KDTree(max(1, len(hem)))
    for i in hem:
        kh.insert(co[i], int(i))
    kh.balance()
    if len(hem):
        dh = np.array([kh.find(c)[2] for c in co])
        stiff = np.where(kind == 0, np.maximum(stiff, 0.45 * smoothstep(0.045, 0.004, dh)), stiff)
    stiff = np.where(kind == 1, np.maximum(stiff, 0.30 + 0.62 * smoothstep(0.42, 0.14, co[:, 2])), stiff)
    tight = np.where(kind == 1, 1.0, 0.0)
    stiff = np.maximum(stiff, smoothstep(neck.z - 0.115, neck.z - 0.045, co[:, 2]))            # collar and shoulders keep their tailoring
    for sd in 'lr':
        a, b = np.array(sleeves[sd][0]), np.array(sleeves[sd][1])
        ab = b - a
        t = ((co - a) @ ab) / (ab @ ab)
        r = np.linalg.norm(co - (a + np.outer(t, ab)), axis=1)
        stiff = np.maximum(stiff, np.where(r < 0.085, smoothstep(0.86, 0.98, t) * 0.9, 0))      # cuffs
    col_ob = as_object(whole, 'Collider')
    su = drape(su, col_ob, stiff, tight)
    bpy.data.objects.remove(col_ob)
    sk = seams(su.data)
    su = dense(su, 1)
    kind = pieces(su.data)
    uv, vi, co = loops_uv(su.data), loops_vi(su.data), verts_co(su.data)
    seam_d = np.array([sk.find(c)[2] for c in co])[vi]
    nv = np.array(hexc(NAVY))
    big = np.array([noise_at(c) for c in co])[vi]
    col = nv * (1.0 + 0.16 * (big[:, None] - 0.5)) * (1.0 - 0.42 * np.exp(-(seam_d / 0.0028) ** 2))[:, None]
    fine = rs.rand(len(co))[vi][:, None]
    col = col * (0.955 + 0.09 * fine)                                                            # the nap of the wool
    nl = np.array([q.loop_total for q in su.data.polygons])
    st = np.array([q.loop_start for q in su.data.polygons])
    kl = kind[vi]
    for k, c in ((3, TIE), (4, SHIRT), (5, SHIRT)):
        col[kl == k] = np.array(hexc(c))
    set_cols(su, col)
    # rank: gold braid laid round the sleeves, the top one with its loop
    trim = []
    fc = np.array([tuple(q.center) for q in su.data.polygons])
    fnm = np.array([tuple(q.normal) for q in su.data.polygons])
    fk = kind[vi[st]]
    for sd in 'lr':
        a, b = np.array(sleeves[sd][0]), np.array(sleeves[sd][1])
        ab = b - a
        t = ((fc - a) @ ab) / (ab @ ab)
        rad = fc - (a + np.outer(t, ab))
        r = np.linalg.norm(rad, axis=1)
        own = (fk == 0) & (r < 0.095) & (t > 0.40) & (t < 1.10) & ((fnm * rad).sum(1) > 0.15 * r)   # (the coat beside the arm looks the other way)
        ids = np.nonzero(own)[0]
        sl = BVHTree.FromPolygons([v.co for v in su.data.vertices], [tuple(su.data.polygons[int(i)].vertices) for i in ids])
        for i in range(rings):
            trim += lace(sl, sleeves[sd][0], sleeves[sd][1], 0.86 - 0.066 * i, curl=(1 if sd == 'l' else -1, 0.25, 0.35) if i == rings - 1 else None)
    # gilt buttons where the suit has its own
    bf = fk == 2
    bm = bmesh.new()
    bm.from_mesh(su.data)
    bm.faces.ensure_lookup_table()
    todo, spots = {int(i) for i in np.nonzero(bf)[0]}, []
    while todo:
        seed_ = todo.pop()
        grp, stack = [seed_], [seed_]
        while stack:
            f = bm.faces[stack.pop()]
            for e in f.edges:
                for g in e.link_faces:
                    if g.index in todo:
                        todo.discard(g.index)
                        grp.append(g.index)
                        stack.append(g.index)
        c = sum((bm.faces[i].calc_center_median() for i in grp), Vector()) / len(grp)
        n = sum((bm.faces[i].normal for i in grp), Vector())
        spots.append((c, n.normalized() if n.length > 1e-6 else Vector((0, -1, 0)), len(grp)))
    bm.free()
    sbvh = BVHTree.FromPolygons([v.co for v in su.data.vertices], [tuple(q.vertices) for q in su.data.polygons])
    chest = sorted([q for q in spots if q[0].y < neck.y - 0.04 and q[0].z > 0.80], key=lambda q: -q[0].z)
    print('[buttons]', [(tuple(round(x, 3) for x in q[0]), q[2]) for q in chest], 'all', len(spots))
    if len(chest) < 4:                                               # a suit without buttons of its own: two rows of three
        chest = []
        for k, z in enumerate((neck.z - 0.285, neck.z - 0.375, neck.z - 0.465)):
            for x in (-0.052, 0.052):
                q, n = surf_front(sbvh, x + (0.006 * k if x > 0 else -0.006 * k) * -1, z, lift=0.0005)
                chest.append((q, n, 0))
    for c, n, _ in chest:
        q, nn = surf_front(sbvh, c.x, c.z, lift=0.0008)
        trim += button(q, nn)
    if staff:
        sh = sbvh.ray_cast(Vector((-0.125, neck.y + 0.012, neck.z + 0.25)), Vector((0, 0, -1)))
        A = (sh[0] if sh[0] is not None else Vector((-0.125, 0, neck.z))) + Vector((0, 0, 0.004))
        rt = sorted([c for c, _, _ in chest if c.x < 0.02], key=lambda c: -c.z)
        trim += cords(sbvh, A, [surf_front(sbvh, c.x, c.z, lift=0.004)[0] for c in (rt + rt)[:2]])
    if medals:
        trim += ribbons(sbvh, 0.098, neck.z - 0.165, medals)
    return su, trim


def work_suit(me, groups, work, neck, rs):
    """A deck hand's coverall (it comes with its folds), a coloured vest over it, a web belt."""
    su = as_object(me, 'Suit')
    bm = bmesh.new()
    bm.from_mesh(su.data)
    bmesh.ops.holes_fill(bm, edges=[e for e in bm.edges if e.is_boundary], sides=14)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    bm.to_mesh(su.data)
    bm.free()
    su = dense(su, 1)
    co, vi = verts_co(su.data), loops_vi(su.data)
    chest, arm = np.zeros(len(co)), np.zeros(len(co))
    for v in su.data.vertices:
        for g in v.groups:
            n_ = groups.get(g.group, '')
            if n_.startswith(('spine', 'clavicle', 'neck')):
                chest[v.index] += g.weight
            elif 'arm' in n_ or n_.startswith('hand'):
                arm[v.index] += g.weight
    a, b = np.array(work['spine'][0]), np.array(work['spine'][1])                                  # pelvis → neck: how far up the trunk
    up = ((co - a) @ (b - a)) / ((b - a) @ (b - a))
    vest = (arm < 0.42) & (chest > 0.35) & (up > 0.17)
    n = np.empty(len(co) * 3, np.float32)
    su.data.vertices.foreach_get('normal', n)
    co = co + n.reshape(-1, 3) * np.where(vest, 0.0075, 0.0)[:, None]                              # the vest lies over the cloth
    su.data.vertices.foreach_set('co', co.ravel())
    su.data.update()
    big = np.array([noise_at(c) for c in co])[vi][:, None]
    fine = rs.rand(len(co))[vi][:, None]
    col = np.array(hexc(work['suit'])) * (0.90 + 0.20 * big) * (0.96 + 0.08 * fine)
    lv = vest[vi]
    edge = np.where(lv, 1 - 0.45 * smoothstep(0.30, 0.42, arm[vi]), 1.0)[:, None]                   # the hem of the armhole
    col = np.where(lv[:, None], np.array(hexc(work['vest'])) * (0.92 + 0.16 * big) * (0.97 + 0.06 * fine) * edge, col)
    set_cols(su, col)
    # belt and pale stripe are laid round the trunk alone (not round an arm that happens to be in the way)
    trim, pol = [], [tuple(q.vertices) for q in su.data.polygons]
    trunk = (arm < 0.30) & (chest > 0.10)
    bv = BVHTree.FromPolygons([v.co for v in su.data.vertices], [q for q in pol if all(trunk[k] for k in q)])
    lo, hi = Vector(work['spine'][0]), Vector(work['spine'][1])
    trim += lace(bv, lo, hi, 0.235, w=0.046, reach=0.32, col='#3b3a33', lift_=0.010)
    trim += lace(bv, lo, hi, 0.50, w=0.042, reach=0.32, col='#d4d6ce', lift_=0.0050)
    # canvas leggings
    def off(q, a_, b_):                                                                             # how far from the line of a shin
        a_, b_ = np.array(a_), np.array(b_)
        t_ = np.clip(((q - a_) @ (b_ - a_)) / ((b_ - a_) @ (b_ - a_)), 0, 1)[:, None]
        return np.linalg.norm(q - a_ - t_ * (b_ - a_), axis=1)
    apart = off(co, *work['shins'][0]) - off(co, *work['shins'][1])                                 # which leg a point belongs to
    for j, (knee, ankle) in enumerate(work['shins']):
        near = (np.linalg.norm(co - np.array(knee.lerp(ankle, 0.75)), axis=1) < 0.26) & ((apart < 0) if j == 0 else (apart >= 0))
        bl = BVHTree.FromPolygons([v.co for v in su.data.vertices], [q for q in pol if all(near[k] for k in q)])
        trim.append(legging(bl, ankle, knee, -0.02, 0.56, work.get('legging', '#a8a48f')))
        # the trouser leg is gathered in under the canvas, so that no fold comes through it
        a_, ab_ = np.array(ankle), np.array(knee) - np.array(ankle)
        t = ((co - a_) @ ab_) / (ab_ @ ab_)
        foot = a_ + np.outer(t, ab_)
        k_ = np.where(near, 1 - 0.30 * smoothstep(0.54, 0.47, t), 1.0)[:, None]
        co = foot * (1 - k_) + co * k_
    su.data.vertices.foreach_set('co', co.astype(np.float32).ravel())
    su.data.update()
    return su, trim


def legging(bvh, a, b, t0, t1, col, n=26, m=8):
    """Laced canvas from the ankle to the calf."""
    ax = (b - a).normalized()
    u = ax.orthogonal().normalized()
    v = ax.cross(u)
    bm, rows = bmesh.new(), []
    for k in range(m):
        c = a.lerp(b, t0 + (t1 - t0) * k / (m - 1))
        rr = []
        for i in range(n):
            d = u * math.cos(2 * math.pi * i / n) + v * math.sin(2 * math.pi * i / n)
            h = bvh.ray_cast(c + d * 0.14, -d, 0.14)
            rr.append((h[0] - c).dot(d) if h[0] is not None else None)
        good = sorted(r for r in rr if r is not None)
        mid = good[len(good) // 2] if good else 0.060
        rr = [min(max(r if r is not None else mid, mid * 0.85), mid * 1.12) for r in rr]
        rr = [(rr[i - 1] + rr[i] * 2 + rr[(i + 1) % n]) / 4 for i in range(n)]
        lift = 0.0075 if 0 < k < m - 1 else -0.004
        rows.append([bm.verts.new(c + (u * math.cos(2 * math.pi * i / n) + v * math.sin(2 * math.pi * i / n)) * (rr[i] + lift)) for i in range(n)])
    for p, q in zip(rows[:-1], rows[1:]):
        for i in range(n):
            bm.faces.new((p[i], p[(i + 1) % n], q[(i + 1) % n], q[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return finish(bm, 'Legging', col=col, jit=0.02)


def deck_helmet(c, ax, ay, zb, col, goggles=True):
    """Cloth helmet with ear cups, goggles pushed up on the brow."""
    obs, gear = [], []
    prof = [(1.075, 1.05, -0.034), (1.095, 1.075, -0.010), (1.095, 1.085, 0.014), (1.06, 1.06, 0.038), (0.96, 0.97, 0.058), (0.80, 0.81, 0.0735), (0.56, 0.57, 0.0835), (0.28, 0.285, 0.0885)]
    bm, n = bmesh.new(), 40
    rows = []
    for fx, fy, h in prof:
        row = []
        for i in range(n):
            t = 2 * math.pi * i / n
            y = -math.cos(t)
            lift = 0.042 * (0.5 - 0.5 * y) ** 1.6 * float(smoothstep(0.030, -0.034, np.array(h)))       # cut out over the face
            row.append(bm.verts.new((c[0] + math.sin(t) * ax * fx, c[1] + y * ay * fy, zb + h + lift)))
        rows.append(row)
    for a, b in zip(rows[:-1], rows[1:]):
        for i in range(n):
            bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]))
    top = bm.verts.new((c[0], c[1], zb + 0.0905))
    for i in range(n):
        bm.faces.new((rows[-1][i], rows[-1][(i + 1) % n], top))
    obs.append(finish(bm, 'Helmet', col=col, jit=0))
    seam = [Vector((c[0], c[1] - math.cos(t) * ay * 1.085, zb + 0.012 + math.sin(t) * 0.079)) for t in [math.radians(18 + 150 * i / 16) for i in range(17)]]
    gear.append(sweep('Seam', seam, 0.0022, segs=5, col=tuple(q * 0.7 for q in hexc(col))))
    for sg in (-1, 1):
        gear.append(lathe('Ear', [(0.036, 0), (0.038, 0.008), (0.034, 0.020), (0.018, 0.026), (0, 0.027)], segs=24, rot=(0, 90 * sg, 0), loc=(c[0] + sg * (ax + 0.004), c[1] + 0.012, zb - 0.040), col='#202327'))
    gear.append(sweep('Chin', [Vector((c[0] + math.sin(t) * (ax + 0.006), c[1] - 0.030 - 0.030 * math.cos(t), zb - 0.050 - 0.106 * math.cos(t) ** 0.8)) for t in [math.radians(-88 + 176 * i / 14) for i in range(15)]], 0.0045, segs=5, col='#3b3a33'))
    if goggles:
        strap = [Vector((c[0] + math.sin(t) * ax * 1.115, c[1] - math.cos(t) * ay * 1.105, zb + 0.030 + 0.006 * math.cos(t))) for t in [2 * math.pi * i / 36 for i in range(37)]]
        gear.append(sweep('Strap', strap, 0.0052, segs=6, col='#25262a'))
        for sg in (-1, 1):
            x = sg * 0.036
            y = -math.sqrt(max(0.0, 1 - (x / (ax * 1.1)) ** 2)) * ay * 1.10
            o1 = lathe('Goggle', [(0.029, 0), (0.030, 0.010), (0.026, 0.014), (0.024, 0.012)], segs=22, rot=(90, 0, 0), col='#2a2723')
            o2 = lathe('Glass', [(0.0245, 0.0115), (0, 0.0135)], segs=22, rot=(90, 0, 0), col='#5b7f86')
            M = Matrix.Translation((c[0] + x, c[1] + y + 0.002, zb + 0.036)) @ Matrix.Rotation(math.radians(sg * 20), 4, 'Z') @ Matrix.Rotation(math.radians(-14), 4, 'X') @ Matrix.Scale(0.84, 4, Vector((0, 0, 1)))
            for o in (o1, o2):
                for v in o.data.vertices:
                    v.co = M @ v.co
                gear.append(o)
    return obs, gear


def build(name, pose, white_cap=False, rings=2, skin='#dcb393', skin_map='middleage_asian_male/middleage_lightskinned_male_diffuse2.png', head=(0, 0, 0), hs=False, glasses=None,
          staff=False, medals=None, head_lv=2, cloth_tris=52000, grey=0.0, work=None, head_tris=46000, **body):
    """Pose, drape, bake and assemble one figure. pose(P) sets the bones. head = extra (pitch down, yaw left, tilt) degrees."""
    P = Person(name, **(dict(body, suit='male_casualsuit01') if work else body))
    pose(P)
    bpy.context.view_layer.update()
    neck = P.pb('neck_01').head.copy()
    hw_names = ('head', 'neck_01')
    groups = {g.index: g.name for g in P.h.vertex_groups}
    body_me = P.bake(P.h, 'b')
    hw = [0.0] * len(body_me.vertices)                              # (weights survive the mask modifiers: read them from the evaluated mesh)
    for v in body_me.vertices:
        for g in v.groups:
            if groups.get(g.group) in hw_names:
                hw[v.index] += g.weight
    # the body under the clothes, for the cloth to fall on: everything but MakeHuman's helper geometry
    for m in P.h.modifiers:
        if m.type == 'MASK' and 'helper' not in m.name.lower():
            m.show_viewport = m.show_render = False
    bpy.context.view_layer.update()
    whole = P.bake(P.h, 'whole')
    others = {k: P.bake(getattr(P, k), k) for k in ('suit', 'shoes', 'brow', 'eyes')}
    wear_groups = {g.index: g.name for g in P.suit.vertex_groups}
    sleeves = {sd: (P.pb('lowerarm_' + sd).head.copy(), P.pb('lowerarm_' + sd).tail.copy()) for sd in 'lr'}
    if work:
        work = dict(work, spine=(P.pb('pelvis').head.copy(), P.pb('neck_01').head.copy()), shins=[(P.pb('calf_' + sd).head.copy(), P.pb('calf_' + sd).tail.copy()) for sd in 'lr'])
        hands = {sd: (P.pb('hand_' + sd).head.copy(), (P.pb('hand_' + sd).matrix @ Vector((0, 1, 0)) - P.pb('hand_' + sd).head).normalized(), P.pb('middle_01_' + sd).head.copy()) for sd in 'lr'}
    legs_ = [(P.pb('thigh_' + sd).head.copy(), P.pb('calf_' + sd).head.copy(), P.pb('calf_' + sd).tail.copy()) for sd in 'lr']
    D = P.D
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o)
    if work and work.get('hold'):
        work['things'] = work['hold'](hands)

    # ── head ──
    hv = [body_me.vertices[i].co for i in range(len(hw)) if hw[i] > 0.5]
    zt = max(v.z for v in hv)
    band = [v for v in hv if zt - 0.085 < v.z < zt - 0.060]
    cx = (max(v.x for v in band) + min(v.x for v in band)) / 2
    cy = (max(v.y for v in band) + min(v.y for v in band)) / 2
    ax = (max(v.x for v in band) - min(v.x for v in band)) / 2
    ay = (max(v.y for v in band) - min(v.y for v in band)) / 2
    zb = zt - 0.074
    fh = lambda f: sum(hw[v.index] for v in f.verts) / len(f.verts) > 0.5
    pic = picture(os.path.join(D, 'skins', *skin_map.split('/')))
    tone = np.array(hexc(skin)) / pic[1200:1500, 700:1000, :3].reshape(-1, 3).mean(0)          # (the chest: an even patch of plain skin)
    hd = dense(as_object(body_me, 'HeadSkin', fh), head_lv)
    uv, vi, co = loops_uv(hd.data), loops_vi(hd.data), verts_co(hd.data)
    col = sample(pic, uv)[:, :3] * tone
    P3 = co[vi]
    # cropped hair: the photograph's stubble, darkened to black hair
    lum = sample(pic, uv)[:, :3] @ np.array([0.35, 0.5, 0.15])
    back = smoothstep(cy - 0.035, cy + 0.005, P3[:, 1]) * smoothstep(neck.z + 0.045, neck.z + 0.085, P3[:, 2])
    stub = smoothstep(0.66, 0.50, lum) * back
    hair_c = np.array(hexc(HAIR)) * (1 - grey) + np.array((0.36, 0.36, 0.37)) * grey
    rs = np.random.RandomState(5)
    vn = rs.rand(len(co))[vi]
    col = col * (1 - stub[:, None] * 0.93) + hair_c * (0.75 + 0.6 * vn[:, None]) * (stub[:, None] * 0.93)
    # lids: a dark line where they meet the eye, lashes on the upper one
    eyes = others['eyes']
    ebvh = BVHTree.FromPolygons([v.co for v in eyes.vertices], [tuple(q.vertices) for q in eyes.polygons])
    ec = np.array([v.co for v in eyes.vertices])
    ez = ec[:, 2].mean()
    line = np.zeros(len(co))
    fy = ec[:, 1].min()
    for i, c in enumerate(co):
        if abs(c[2] - ez) < 0.022 and c[1] < fy + 0.022:
            h = ebvh.find_nearest(Vector(c), 0.004)
            if h[0] is not None:
                up_ = c[2] > ez - 0.0005
                line[i] = (1.0 if up_ else 0.45) * float(smoothstep(0.0026, 0.0007, np.array(h[3])))
    col = col * (1 - 0.88 * line[vi][:, None])
    # brows: the photographed hairs, laid on the skin
    br = others['brow']
    bpic = picture([os.path.join(r, f) for r, _, fs in os.walk(os.path.join(D, 'eyebrows', body.get('brow', 'eyebrow001'))) for f in fs if f.endswith('.png')][0])
    bbvh = BVHTree.FromPolygons([v.co for v in br.vertices], [tuple(q.vertices) for q in br.polygons])
    buv = loops_uv(br)
    bz = [min(v.co.z for v in br.vertices) - 0.004, max(v.co.z for v in br.vertices) + 0.004]
    hair_w = np.zeros(len(co))
    for i, c in enumerate(co):
        if bz[0] < c[2] < bz[1] and c[1] < cy - 0.02:
            h = bbvh.find_nearest(Vector(c), 0.007)
            if h[0] is None:
                continue
            q = br.polygons[h[2]]
            w = poly_3d_calc([br.vertices[k].co for k in q.vertices], h[0])
            t = sum((Vector(buv[li]) * ww for li, ww in zip(q.loop_indices, w)), Vector((0, 0)))
            hair_w[i] = sample(bpic, np.array([[t.x, t.y]]))[0, 3]
    hb = np.clip(hair_w[vi] * 1.35, 0, 0.92)[:, None]
    col = col * (1 - hb) + (hair_c * 0.8 + 0.02) * hb
    set_cols(hd, col)
    drop_scalp(hd, (cx, cy + 0.004), zb, -7.0, 0.024)

    hn = dense(as_object(body_me, 'Hands', lambda f: not fh(f)), 1)
    set_cols(hn, sample(pic, loops_uv(hn.data))[:, :3] * tone * np.array([0.97, 0.94, 0.93]))
    if work and work.get('gloves'):
        set_cols(hn, np.array(hexc(work['gloves'])) * (0.92 + 0.16 * rs.rand(len(hn.data.vertices))[loops_vi(hn.data)][:, None]))
    ey = dense(as_object(eyes, 'Eyes'), 2)
    glint = eye_paint(ey, picture(os.path.join(D, 'eyes', 'materials', 'brown_eye.png')))
    ey['mat'] = DARK

    su, trim = work_suit(others['suit'], wear_groups, work, neck, rs) if work else uniform(others, legs_, neck, sleeves, whole, rings, staff, medals, rs)

    # ── cap and the rest ──
    H, HG, badge = [hd], [ey] + glint, []
    a, b = deck_helmet((cx, cy), ax + 0.002, ay + 0.002, zb, work['helmet']) if work else cap((cx, cy + 0.004), ax + 0.004, ay + 0.004, zb, white_cap)
    H += a
    for o in b:
        (badge if o.name.startswith(('Badge', 'Ray', 'Btn', 'Strap')) else HG).append(o)
    if hs:
        HG += headset((cx, cy), ax + 0.006, zb + 0.012)
    if glasses:
        HG += glasses(P, Vector((cx, cy, zb)), ay) if callable(glasses) else []
    if work:
        trim += work.get('things', [])
    shoes = dense(as_object(others['shoes'], 'Shoes'), 1)
    set_cols(shoes, np.tile(np.array(hexc('#0e0e10')), (len(shoes.data.loops), 1)))

    # light that does not get into the folds: broad hollows, then the creases themselves
    decimate(su, min(1.0, cloth_tris / max(1, tris([su]))))
    decimate(hd, min(1.0, head_tris / max(1, tris([hd]))))
    decimate(hn, min(1.0, (5000 if work else 13000) / max(1, tris([hn]))))
    decimate(shoes, min(1.0, (2600 if work else 6000) / max(1, tris([shoes]))))
    every = [hd, hn, su, shoes] + a + b + [o for o in HG if o is not ey and o not in glint]
    shade([su], every, 0.20, 0.55, 14)
    shade([su], [su], 0.035, 0.60, 12)
    shade([hd], [o for o in every if o not in badge], 0.13, 0.46, 16)
    shade([hd], [hd] + a, 0.018, 0.34, 12)
    shade([hn], every, 0.10, 0.55, 14)
    shade([ey], [hd] + a, 0.016, 0.62, 16)                            # the lids' shadow on the eyeball
    shade(a, [hd] + a, 0.10, 0.5, 14)                                # (the badge must not smear a stain on the white crown)
    shade([o for o in HG + badge + [shoes] + trim if o is not ey and o not in glint], every, 0.05, 0.45, 10)

    parts = []
    for nm, obs, mat in (('Body', [su, hn], HULL), ('Gear', [shoes] + trim, DARK), ('Head', H, HULL), ('HeadGear', HG + badge, DARK)):
        parts.append(join(nm, obs, mat=mat, pivot=tuple(neck) if nm.startswith('Head') else None))
    if any(head):
        R2 = Euler([math.radians(a) for a in (head[0], head[2], head[1])], 'XYZ').to_matrix()
        for p in parts:
            if p.name.startswith('Head'):
                for v in p.data.vertices:
                    v.co = R2 @ v.co
    if work:
        low = min((p.matrix_world @ v.co).z for p in parts for v in p.data.vertices)
        for p in parts:
            p.location.z -= low
        bpy.context.view_layer.update()
    print('[crew] %s tris=%d neck=%s' % (name, tris(parts), tuple(round(x, 3) for x in neck)))
    return parts


def noise_at(c):
    from mathutils import noise
    return 0.5 + 0.5 * noise.noise(Vector((c[0] * 9, c[1] * 9, c[2] * 9)))


# ───────────── poses (Blender axes: facing -Y, own left = +X, up = +Z) ─────────────
def stand_at_ease(P):
    """Hands clasped behind the back, weight even, chest up."""
    P.turn('spine_02', (1, 0, 0), 4)
    for sd, s in (('l', 1), ('r', -1)):
        P.aim('thigh_' + sd, (s * 0.10, 0.0, -1))
        P.aim('calf_' + sd, (s * 0.02, 0.02, -1))
    for sd, s, y in (('l', 1, 0.178), ('r', -1, 0.214)):                # the right hand lies in the left
        P.reach(sd, (s * 0.088, y, 0.985), (s * 0.80, 0.62, -0.30))
        P.aim('hand_' + sd, (-s * 0.90, -0.02, -0.40))
        P.curl(sd, 15, 10)


def legs(P, wide=0.07, bend=0.0):
    for sd, s in (('l', 1), ('r', -1)):
        P.aim('thigh_' + sd, (s * wide, -bend, -1))
        P.aim('calf_' + sd, (s * 0.02, bend * 1.2 + 0.02, -1))


def at_helm(P):
    """Both hands closed round the rim of the wheel at ten to three, a little weight on it."""
    P.turn('spine_01', (1, 0, 0), 3)
    P.turn('spine_03', (1, 0, 0), 4)
    legs(P, 0.12)
    # wheel: centre (0, -0.485, 1.060), rim radius 0.250 (bridge.py)
    for sd, s in (('l', 1), ('r', -1)):
        t = math.radians(74)                                        # clock angle of the hand on the rim
        bar = (s * math.sin(t) * 0.250, -0.485, 1.060 + math.cos(t) * 0.250)
        P.grip(sd, bar, (-s * math.cos(t), 0.0, math.sin(t)), (-s * 0.10, -0.96, 0.22))


def with_glasses(P):
    """Binoculars at the eyes, elbows down."""
    P.turn('spine_02', (1, 0, 0), -3)
    legs(P, 0.10)
    for sd, s in (('l', 1), ('r', -1)):
        P.reach(sd, (s * 0.090, -0.200, 1.500), (s * 0.42, 0.10, -1.0))
        P.aim('hand_' + sd, (-s * 0.18, -0.35, 0.92), roll=s * 28)
        P.curl(sd, 30, 14)


def at_big_glasses(P):
    """Bent to the eyepieces of the mounted glasses, hands on their grips."""
    P.turn('pelvis', (1, 0, 0), 5)
    P.turn('spine_01', (1, 0, 0), 8)
    P.turn('spine_03', (1, 0, 0), 8)
    P.turn('neck_01', (1, 0, 0), -10)
    for sd, s in (('l', 1), ('r', -1)):
        P.aim('thigh_' + sd, (s * 0.13, -0.10 if s > 0 else 0.16, -1))
        P.aim('calf_' + sd, (s * 0.02, 0.06, -1))
        P.reach(sd, (s * 0.165, -0.455, 1.165), (s * 0.50, 0.30, -1.0))
        P.aim('hand_' + sd, (-s * 0.12, -0.80, 0.42), roll=-s * 10)
        P.curl(sd, 50, 26)


def talker(P):
    """One hand on the earphone, the other holding a message pad."""
    P.turn('spine_03', (0, 0, 1), 6)
    legs(P, 0.09)
    P.flat('l', P.ears()[0] + Vector((0.004, -0.004, -0.004)), (-0.06, 0.36, 0.93), (0, 1, -0.3), (0.9, -0.35, -0.7), curl=10)
    P.reach('r', (-0.100, -0.300, 1.020), (-0.55, 0.45, -1.0))
    P.aim('hand_r', (0.55, -0.80, 0.16), roll=70)
    P.curl('r', 34, 24)


def hold_glasses(P, c, ay):
    # eyes sit about 6 cm below the hat line; the eyepieces rest against them
    return binoculars(Matrix.Translation(Vector((c.x, c.y - ay - 0.040, c.z - 0.052))) @ Matrix.Rotation(math.radians(-2), 4, 'X'))


# —— the men of the launch deck ——
def kneel_and_point(P):
    """The launching officer: down on the right knee, arm stretched toward the bow, left hand on the knee."""
    foot = {sd: (P.pb('foot_' + sd).tail - P.pb('foot_' + sd).head).normalized() for sd in 'lr'}
    P.move('pelvis', (0, 0.05, -0.43))
    P.turn('pelvis', (1, 0, 0), 7)
    P.turn('spine_01', (1, 0, 0), 8)
    P.turn('spine_03', (1, 0, 0), 9)
    P.turn('spine_02', (0, 0, 1), 9)
    P.aim('thigh_l', (0.17, -1.0, -0.12))
    P.aim('calf_l', (0.02, -0.04, -1))
    P.aim('foot_l', foot['l'])
    P.aim('thigh_r', (-0.08, 0.14, -1))
    P.aim('calf_r', (0.0, 1.0, -0.12))
    P.aim('foot_r', (0.0, 0.42, -0.90))
    P.arm('r', (-0.22, -1.0, 0.02), (0.05, -1.0, 0.09), wrist=(0.03, -1.0, 0.12))
    fist(P, 'r', ('ring', 'pinky'), 66, 26)
    P.turn('hand_r', (0, 1, 0), 22)
    k = P.pb('calf_l').head
    P.reach('l', (k.x + 0.015, k.y + 0.120, k.z + 0.100), (0.9, 0.35, -0.2))
    P.aim('hand_l', (-0.08, -0.80, -0.36))
    P.curl('l', 20, 8)


def fist(P, side, fingers, deg, thumb):
    """Some of the fingers closed, the others left as they are."""
    across = (P.pb('index_01_' + side).head - P.pb('pinky_01_' + side).head).normalized()
    s = 1 if side == 'l' else -1
    for fn in fingers:
        for k in (1, 2, 3):
            P.turn('%s_0%d_%s' % (fn, k, side), across, -deg * s)
    for k in (2, 3):
        P.turn('thumb_0%d_%s' % (k, side), across, -thumb * s)


def hands_on_ears(P):
    """Both hands pressed on the ear cups, a little bent: it is loud in there."""
    P.turn('spine_01', (1, 0, 0), 5)
    P.turn('spine_03', (1, 0, 0), 9)
    legs(P, 0.14)
    for (sd, s), at in zip((('l', 1), ('r', -1)), P.ears()):
        P.flat(sd, at, (-s * 0.06, 0.30, 0.95), (0, 1, -0.3), (s * 1.0, -0.42, -0.42), curl=9)


WANDS = (((0.395, -0.330, 1.690), (0.24, -0.42, 0.90), (0.10, -0.62, 0.78)), ((-0.470, -0.250, 1.470), (-0.62, -0.42, 0.66), (-0.42, -0.70, 0.55)))


def with_wands(P):
    """Light wands in both hands: this way."""
    legs(P, 0.12)
    P.turn('spine_03', (0, 0, 1), -8)
    for sd, (bar, axis, hdir) in zip('lr', WANDS):
        P.grip(sd, bar, axis, hdir, r=0.017, pole=(0.9, 0.4, -0.8))


def wands(hands):
    out = []
    for bar, axis, _ in WANDS:
        b, a = Vector(bar), Vector(axis).normalized()
        out.append(sweep('Grip', [b - a * 0.075, b + a * 0.065], 0.0165, segs=12, col='#1b1c1f'))
        out.append(sweep('Light', [b + a * 0.066, b + a * 0.30, b + a * 0.335], [0.0200, 0.0200, 0.0110], segs=14, col='#ffa838', emit=0.9))
    return out


def with_board(P):
    """Reading the check list off a board."""
    P.turn('spine_03', (1, 0, 0), 5)
    legs(P, 0.08)
    P.reach('l', (0.115, -0.265, 1.055), (0.85, 0.35, -1.0))
    P.aim('hand_l', (-0.62, -0.78, 0.06), roll=-62)
    P.curl('l', 26, 18)
    P.reach('r', (-0.150, -0.300, 1.190), (-0.90, 0.35, -0.9))
    P.aim('hand_r', (0.48, -0.70, -0.40), roll=20)
    P.curl('r', 40, 26)


def board(hands):
    M = Matrix.Translation((0.010, -0.395, 1.130)) @ Matrix.Rotation(math.radians(38), 4, 'X')
    out = [box('Board', (0.235, 0.320, 0.006), col='#5a4128', bevel=0.002), box('Paper', (0.205, 0.270, 0.0016), loc=(0, -0.010, 0.0040), col='#dfe1d8'), box('Clip', (0.090, 0.022, 0.010), loc=(0, 0.140, 0.006), col=METAL, bevel=0.002)]
    for k in range(9):
        out.append(box('Line', (0.150 - 0.022 * (k % 3), 0.0035, 0.0006), loc=(-0.012 - 0.011 * (k % 3), 0.090 - 0.024 * k, 0.0050), col='#5c6470', jit=0))
    for o in out:
        for v in o.data.vertices:
            v.co = M @ v.co
    return out


def hand(vest, **kw):
    d = dict(suit='#86877d', vest=vest, helmet=vest, gloves='#6d5c44')
    d.update(kw)
    return d


CREW = {
    'XO': dict(pose=stand_at_ease, white_cap=True, rings=4, age=0.64, weight=0.55, height=0.55, staff=True, grey=0.16, cloth_tris=70000, brow='eyebrow001',
               medals=((('#7a1420', '#d8d2c4', '#7a1420'), ('#2a4c8c', '#d8b24a', '#2a4c8c'), ('#d8d2c4', '#7a1420', '#d8d2c4', '#7a1420', '#d8d2c4')),
                       (('#1d5a3c', '#e0dccf', '#1d5a3c'), ('#c08a2a', '#4a2a16', '#c08a2a'), ('#3a3f52', '#c9c9c9', '#3a3f52')))),
    'Helm': dict(pose=at_helm, white_cap=False, rings=1, age=0.42, weight=0.45, height=0.50, muscle=0.65, skin='#d3a582', skin_map='young_asian_male/young_lightskinned_male_diffuse3.png'),
    'Gun': dict(pose=with_glasses, white_cap=True, rings=3, age=0.56, weight=0.58, height=0.58, muscle=0.6, glasses=hold_glasses, skin='#d7ab88', brow='eyebrow006',
                medals=((('#2a4c8c', '#d8b24a', '#2a4c8c'), ('#7a1420', '#d8d2c4', '#7a1420')),)),
    'Look': dict(pose=at_big_glasses, white_cap=False, rings=1, age=0.40, weight=0.42, height=0.46, skin_map='young_asian_male/young_lightskinned_male_diffuse3.png'),
    'DeckShoot': dict(pose=kneel_and_point, work=hand('#cfa01c'), age=0.48, weight=0.50, height=0.54, head=(-2, -16, 0), head_lv=1, head_tris=15000, cloth_tris=30000),
    'DeckEars': dict(pose=hands_on_ears, work=hand('#2d5da6'), age=0.42, weight=0.44, height=0.50, head=(0, 0, 0), head_lv=1, head_tris=15000, cloth_tris=30000, skin='#d3a582', skin_map='young_asian_male/young_lightskinned_male_diffuse3.png'),
    'DeckWand': dict(pose=with_wands, work=hand('#c4591d', hold=wands), age=0.45, weight=0.48, height=0.56, head_lv=1, head_tris=15000, cloth_tris=30000, brow='eyebrow006'),
    'DeckBoard': dict(pose=with_board, work=hand('#3d7d4b', hold=board, gloves=None), age=0.50, weight=0.56, height=0.52, head=(20, 0, 0), head_lv=1, head_tris=15000, cloth_tris=30000, skin='#dfb898', brow='eyebrow008'),
    'Talk': dict(pose=talker, white_cap=False, rings=2, age=0.44, weight=0.40, height=0.50, hs=True, skin='#dfb898', head=(0, 0, 0), skin_map='young_asian_male/young_lightskinned_male_diffuse3.png', brow='eyebrow008'),
}

if __name__ == '__main__':
    for nm, kw in CREW.items():
        if ONLY and nm not in ONLY:
            continue
        kw = dict(kw)
        parts = build(nm, kw.pop('pose'), **kw)
        if EXPORT:
            export_model('Crew_' + nm, parts, OUT, ao=False, smooth_deg=70)
            weld(os.path.join(OUT, 'Crew_' + nm + '.bytes'))
        else:
            for o in parts:
                autosmooth(o, 70)
        bpy.context.scene.display.shading.show_specular_highlight = False
        for i, v in enumerate(((0.55, 1.0, 0.25), (-0.7, -1.0, 0.15))):
            beauty(os.path.join(PREV, 'Crew_%s_%d.png' % (nm, i)), parts, view=v, res=(620, 1100), bg=(0.10, 0.11, 0.13), fit=0.92)
        if 'face' in ARGS:
            hd = [p for p in parts if p.name.startswith('Head')]
            beauty(os.path.join(PREV, 'Crew_%s_face.png' % nm), hd, view=(-0.45, -1.0, 0.06), res=(900, 1000), bg=(0.10, 0.11, 0.13), fit=0.95)
