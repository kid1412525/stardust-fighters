# Shapes shared by the small-craft models (craft.py) and the cockpit (cockpit.py). Metres, nose toward -Y.
from starkit import *


def loft(name, secs, segs=8, off=None, **kw):
    """Fuselage: sections (y, rx, rz, zc) joined into a tube along Y. rx = 0 closes to a point."""
    segs *= 2                                   # rounder fuselages (shaded smooth on export)
    off = math.pi / segs if off is None else off
    bm = bmesh.new()
    rings = []
    for (y, rx, rz, zc) in secs:
        if rx <= 1e-6:
            rings.append([bm.verts.new((0, y, zc))])
        else:
            rings.append([bm.verts.new((rx * math.cos(off + 2 * math.pi * i / segs), y, zc + rz * math.sin(off + 2 * math.pi * i / segs))) for i in range(segs)])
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
    if len(rings[0]) > 1:
        bm.faces.new(list(reversed(rings[0])))
    if len(rings[-1]) > 1:
        bm.faces.new(rings[-1])
    return finish(bm, name, **kw)


def slab(name, pts, z, t_root, t_tip=None, dz=0.0, **kw):
    """Wing panel: outline [(x, y)] where the first two points are the root edge; thickness tapers to the far points; dz lifts the tip."""
    t_tip = t_root * 0.35 if t_tip is None else t_tip
    xs = [abs(p[0]) for p in pts]
    x0, x1 = min(xs), max(xs)
    bm = bmesh.new()
    top, bot = [], []
    for (x, y) in pts:
        u = (abs(x) - x0) / max(x1 - x0, 1e-6)
        t = lerp(t_root, t_tip, u) * 0.5
        zc = z + dz * u
        top.append(bm.verts.new((x, y, zc + t)))
        bot.append(bm.verts.new((x, y, zc - t)))
    n = len(pts)
    bm.faces.new(top)
    bm.faces.new(list(reversed(bot)))
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((bot[i], bot[j], top[j], top[i]))
    return finish(bm, name, **kw)


def wings(name, pts, z, t, dz=0.0, **kw):
    """Mirrored pair of slabs. pts for the +x side."""
    return [slab(name, pts, z, t, dz=dz, **kw), slab(name, [(-x, y) for x, y in reversed(pts)], z, t, dz=dz, **kw)]


def vfin(name, pts, x=0.0, thick=0.12, lean=0.0, **kw):
    """Vertical fin in the YZ plane: pts [(y, z)]."""
    ob = plate(name, pts, thick=thick, plane='XZ', rot=(0, 0, 90), **kw)
    if lean:
        zc = min(b for a, b in pts)
        m = Matrix.Translation((0, 0, zc)) @ Matrix.Rotation(math.radians(lean), 4, 'Y') @ Matrix.Translation((0, 0, -zc))
        for v in ob.data.vertices:
            v.co = m @ v.co
    for v in ob.data.vertices:
        v.co.x += x
    return ob


def two_tone(up, low, zsplit=0.0, band=None):
    """Upper/lower camouflage with an optional accent band: band = (axis, lo, hi, colour)."""
    up, low = hexc(up), hexc(low)

    def f(co, n, fi):
        if band and band[1] <= (abs(co[0]) if band[0] == 0 else co[band[0]]) <= band[2]:
            return hexc(band[3])
        return up if (co.z > zsplit or n.z > 0.5) and n.z > -0.5 else low
    return f
