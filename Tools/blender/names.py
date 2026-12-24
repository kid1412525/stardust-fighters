# The names on the sterns, raised letters: one part per ship in Assets/Resources/Models/Names.bytes, one em high, centred, facing aft.
# Views.cs hangs the right one on every capital ship.  Run: Blender -b --python Tools/blender/names.py
# The Imperial Navy wrote them in kana, in the spelling of the time (たかを, かげろふ); the others in Roman capitals.
import sys, os
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from starkit import *

ROOT = os.path.normpath(os.path.join(HERE, '..', '..'))
FONTS = os.path.join(ROOT, 'Assets', 'Resources', 'Fonts')
KANA, ROMAN = os.path.join(FONTS, 'ZenKakuGothicNew-Bold.ttf'), os.path.join(FONTS, 'Rajdhani-Bold.ttf')
NAMES = [
    ('Yamato', 'やまと'), ('Musashi', 'むさし'), ('Nagato', 'ながと'), ('Takao', 'たかを'), ('Atago', 'あたご'), ('Maya', 'まや'), ('Chokai', 'ちやうかい'),
    ('Yukikaze', 'ゆきかぜ'), ('Kagero', 'かげろふ'), ('Shiranui', 'しらぬひ'), ('Shimakaze', 'しまかぜ'),
    ('Iowa', 'IOWA'), ('Missouri', 'MISSOURI'), ('Montana', 'MONTANA'), ('Baltimore', 'BALTIMORE'), ('Fletcher', 'FLETCHER'), ('Johnston', 'JOHNSTON'),
    ('Bismarck', 'BISMARCK'), ('Tirpitz', 'TIRPITZ'), ('Hipper', 'ADMIRAL HIPPER'), ('Eugen', 'PRINZ EUGEN'), ('Z1', 'Z1'), ('Z23', 'Z23'), ('Z25', 'Z25'),
]

reset()
obs = []
for key, text in NAMES:
    kana = ord(text[0]) > 0x3000
    cu = bpy.data.curves.new(key, 'FONT')
    cu.body, cu.size, cu.extrude, cu.bevel_depth, cu.resolution_u = text, 1.0 if kana else 1.25, 0.030, 0.010, 2
    cu.align_x, cu.align_y, cu.space_character = 'CENTER', 'CENTER', 1.10 if kana else 1.18
    cu.font = bpy.data.fonts.load(KANA if kana else ROMAN, check_existing=True)
    tmp = bpy.data.objects.new('tmp', cu)
    bpy.context.scene.collection.objects.link(tmp)
    me = bpy.data.meshes.new_from_object(tmp.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    bpy.data.objects.remove(tmp)
    me.transform(Matrix(((-1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1))))          # read from astern: along −x, upright, its face aft
    xs, zs = [v.co.x for v in me.vertices], [v.co.z for v in me.vertices]
    me.transform(Matrix.Translation((-(min(xs) + max(xs)) * 0.5, 0, -(min(zs) + max(zs)) * 0.5)))
    o = bpy.data.objects.new(key, me)
    bpy.context.scene.collection.objects.link(o)
    for ly in list(me.uv_layers):
        me.uv_layers.remove(ly)
    me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
    paint(o, '#ece7d8', jit=0)
    o['mat'], o['parent'] = HULL, ''
    obs.append(o)
export_model('Names', obs, os.path.join(ROOT, 'Assets', 'Resources', 'Models'), ao=False, smooth_deg=30)
print('[names] %d names, %d triangles' % (len(obs), tris(obs)))
