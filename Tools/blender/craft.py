# Small craft and ordnance (wreckage: wreck.py). Run: Blender -b --python Tools/blender/craft.py -- [noexport] [only=B_Fighter] [nomisc]
# Craft are built at game scale (metres), nose toward -Y, by crafthd.py from the outlines in craft_shapes.py. Parts: Body (mat 0, painted by
# Assets/Resources/Livery/<name>.png, see livery.py), Dark (mat 1), Lights (mat 2), Glass (mat 3). <name>_L is a light copy for the distance.
import sys, os, math, json
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from starkit import *
from craftkit import *
from crafthd import *

ROOT = os.path.normpath(os.path.join(HERE, '..', '..'))
OUT = os.path.join(ROOT, 'Assets', 'Resources', 'Models')
PREV = os.path.join(HERE, '_preview')
ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
EXPORT = 'noexport' not in ARGS
reset()


# ───────────── ordnance ─────────────
def ordnance():
    out = []
    for team in ('B', 'R'):
        P = PAL[team]
        b = [loft('M', [(-1.6, 0.0, 0, 0), (-1.1, 0.16, 0.16, 0), (1.2, 0.16, 0.16, 0), (1.5, 0.11, 0.11, 0)], col='#d9dbdd', segs=6)]
        for a in range(4):
            b.append(box('F', (0.03, 0.5, 0.5), loc=(0, 1.15, 0), rot=(0, a * 45, 0), col=P['accent']))
        g = [loft('G', [(1.5, 0.1, 0.1, 0), (1.62, 0.0, 0, 0)], col=P['glow'], emit=1.0, jit=0, segs=6),
             loft('Band', [(-0.8, 0.17, 0.17, 0), (-0.65, 0.17, 0.17, 0)], col=P['glow'], emit=1.0, jit=0, segs=6)]
        out.append((team + '_Missile', [join('Body', b, mat=HULL), join('Lights', g, mat=GLOW)], 1.6))
        b = [loft('T', [(-3.6, 0.0, 0, 0), (-2.9, 0.42, 0.42, 0), (2.6, 0.42, 0.42, 0), (3.4, 0.24, 0.24, 0)], col='#3a3d43' if team == 'B' else '#2a2b2f', segs=8)]
        for a in range(4):
            b.append(box('F', (0.06, 1.1, 1.3), loc=(0, 2.7, 0), rot=(0, a * 45, 0), col=P['accent']))
        g = [loft('G', [(3.4, 0.22, 0.22, 0), (3.62, 0.0, 0, 0)], col=P['glow'], emit=1.0, jit=0, segs=8),
             loft('Band', [(-2.6, 0.44, 0.44, 0), (-2.2, 0.44, 0.44, 0)], col=P['glow'], emit=1.0, jit=0, segs=8),
             loft('Band2', [(1.6, 0.44, 0.44, 0), (1.8, 0.44, 0.44, 0)], col=P['glow2'], emit=1.0, jit=0, segs=8)]
        out.append((team + '_Torpedo', [join('Body', b, mat=HULL), join('Lights', g, mat=GLOW)], 3.6))
    return out


os.makedirs(os.path.join(HERE, '_layout'), exist_ok=True)
shots = []
ONLY = [a_[5:] for a_ in ARGS if a_.startswith('only=')]
for fn in (b_fighter_hd, b_interceptor_hd, b_bomber_hd, r_fighter_hd, r_interceptor_hd, r_bomber_hd):
    if ONLY and fn.__name__[:-3].lower() not in [o.lower() for o in ONLY]:
        continue
    C = fn()
    parts = C.finish()
    if EXPORT:
        export_model(C.name, parts, OUT, ao_strength=0.62, ao_dist=1.6, ao_ground=False, ao_samples=28, smooth_deg=38)
        lo = C.low(parts, 1700)
        export_model(C.name + '_L', [o for o in lo], OUT, ao=False, smooth_deg=50)
        for o in lo:
            bpy.data.objects.remove(o)
        ext = max(max(abs(v.co.y + o.location.y) for v in o.data.vertices) for o in parts)
        json.dump(dict(name=C.name, team=C.team, cls=C.cls, length=round(ext * 2, 1), radius=0,
                       points=[dict(kind='Engine', pos=[round(v, 2) for v in uvec(p)], up=[0, 1, 0], fwd=[0, 0, -1], arc=180, size=round(r, 2), model='', scale=1) for p, r in C.engines],
                       hull=[]), open(os.path.join(HERE, '_layout', C.name + '.json'), 'w'), indent=0)
    else:
        bake_ao(parts, strength=0.62, dist=1.6, ground=False, samples=10)
        for o in parts:
            autosmooth(o, 38)
    for tag, view in (('', (0.55, -0.72, 0.42)), ('_u', (-0.5, 0.7, -0.45)), ('_b', (0.10, 0.95, 0.32))):
        beauty(os.path.join(PREV, C.name + tag + '.png'), parts, view=view, res=(1300, 820), bg=(0.05, 0.06, 0.09), fit=1.05)
    if C.crew and C.well:                                         # the office, with the glass taken off
        mid, bare = (C.well[0] + C.well[1]) / 2, [o for o in parts if not o.name.startswith('Glass')]
        for tag, view in (('_c1', (0.62, -0.62, 0.52)), ('_c2', (-0.55, 0.62, 0.60)), ('_c3', (1.0, -0.02, 0.10)), ('_c4', (0.0, -1.0, 0.18))):
            beauty(os.path.join(PREV, C.name + tag + '.png'), bare, view=view, res=(1100, 900), bg=(0.05, 0.06, 0.09), fit=max(3.0, 6.0 / max(1.0, (C.well[0] - C.well[1]) / 2.0)), target=B((0, C.s['cy'] + 0.15, mid)))
    for o in parts:
        o.hide_render = True
    print('[craft] %s tris=%d engines=%d' % (C.name, tris(parts), len(C.engines)))
if 'nomisc' in ARGS:
    sys.exit(0)
for (nm, parts, sz) in ordnance():
    if EXPORT:
        export_model(nm, parts, OUT, ao=True, ao_strength=0.5, ao_dist=sz * 0.6, ao_ground=False, smooth_deg=33.0)
    for o in parts:
        o.hide_render = True
    print('[misc] %s tris=%d' % (nm, tris(parts)))
