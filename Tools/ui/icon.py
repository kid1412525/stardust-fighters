"""The application's icon: a picture taken in the game, set into the rounded square of a Mac icon, with the shooting star of the logo.

    python -I icon.py <still.png> <out.png> [--crop x y size] [--star x y reach] [--gain g] [--sheet preview.jpg]        (numpy, scipy, Pillow)

still: a square picture without the interface, e.g.  … -autotest -mission 0 -mode command -nobot -noui -watch 2 -shipcam <x y z yaw pitch fov> -screen-width 1400 -screen-height 1400
crop, star: in pixels of the still. --sheet shows the icon at the sizes the system uses.
"""
import argparse
import numpy as np
from PIL import Image
from scipy import ndimage as ndi

ap = argparse.ArgumentParser()
ap.add_argument('still'); ap.add_argument('out')
ap.add_argument('--crop', nargs=3, type=float); ap.add_argument('--star', nargs=3, type=float)
ap.add_argument('--gain', type=float, default=1.0); ap.add_argument('--sheet', default='')
A = ap.parse_args()

N, SS = 1024, 2                          # the picture, and how much finer it is drawn
M = N * SS
BODY, RAD = 824 * SS, 186 * SS           # the rounded square of Apple's template: 824 of 1024, the rest is air and shadow

im = Image.open(A.still).convert('RGB')
x, y, s = A.crop or (0, 0, min(im.size))
im = im.resize((BODY, BODY), Image.LANCZOS, box=(x, y, x + s, y + s))
a = np.asarray(im).astype(np.float32) / 255.0
a = np.where(a <= 0.04045, a / 12.92, ((a + 0.055) / 1.055) ** 2.4) * A.gain

yy, xx = np.mgrid[0:BODY, 0:BODY].astype(np.float32)
if A.star:                                # the star that ends the long bar of the name in the logo: a hard point, four rays, a tail thinning out behind it
    f = BODY / s
    cx, cy, r = (A.star[0] - x) * f, (A.star[1] - y) * f, A.star[2] * f
    dx, dy = xx - cx, yy - cy
    d = np.hypot(dx, dy)
    g = 1.6 * np.exp(-(d / (0.085 * r)) ** 2) + 0.16 * np.exp(-d / (0.30 * r))
    for ang, k, w in ((0, 1.0, 0.011), (90, 0.72, 0.011), (45, 0.30, 0.012), (135, 0.30, 0.012)):
        c, n = np.cos(np.radians(ang)), np.sin(np.radians(ang))
        u, v = np.abs(dx * c + dy * n) / (r * k), np.abs(-dx * n + dy * c) / r
        g += 1.1 * np.clip(1 - u, 0, 1) ** 2.2 * np.exp(-(v / (w * (0.35 + np.clip(1 - u, 0, 1)))) ** 2)
    a += g[..., None] * np.array([0.78, 0.92, 1.0], np.float32)

# a soft shoulder in place of clipped lights, corners a little darker, a line of light along the upper edge
a = np.where(a > 0.72, 0.72 + 0.28 * (1 - np.exp(-(a - 0.72) / 0.28)), a)
q = np.hypot(xx / BODY - 0.5, yy / BODY - 0.5)
a *= (1.0 - 0.34 * np.clip((q - 0.36) / 0.34, 0, 1) ** 2)[..., None]


def squircle(size, half, rad):
    """Cover of a rounded square with corners that run in softly (superellipse arcs), half = half its side."""
    t = np.arange(size, dtype=np.float32) + 0.5 - size * 0.5
    px, py = np.meshgrid(np.abs(t), np.abs(t))
    ix, iy = np.clip(px - (half - rad * 1.18), 0, None) / (rad * 1.18), np.clip(py - (half - rad * 1.18), 0, None) / (rad * 1.18)
    e = 2.45
    k = (ix ** e + iy ** e) ** (1 / e)
    return np.clip((1.0 - k) * rad * 1.18 + 0.5, 0, 1) if rad > 0 else np.ones((size, size), np.float32)


mask = squircle(BODY, BODY * 0.5, RAD)
edge = np.clip(mask - ndi.shift(mask, (3.0 * SS, 0), order=1, cval=0.0), 0, 1)
inner = ndi.gaussian_filter(np.clip(mask - squircle(BODY, BODY * 0.5 - 2.4 * SS, RAD - 2.4 * SS), 0, 1), 0.8 * SS)
a = a + (edge * 0.30 + inner * 0.05)[..., None] * np.array([0.86, 0.94, 1.0], np.float32)
rgb = np.clip(a, 0, 1)
rgb = np.where(rgb <= 0.0031308, rgb * 12.92, 1.055 * np.maximum(rgb, 1e-6) ** (1 / 2.4) - 0.055)

cv = np.zeros((M, M, 4), np.float32)
o = (M - BODY) // 2
full = np.zeros((M, M), np.float32); full[o:o + BODY, o:o + BODY] = mask
shade = ndi.gaussian_filter(ndi.shift(full, (12 * SS, 0), order=1), 14 * SS) * 0.50
col = np.zeros((M, M, 3), np.float32); col[o:o + BODY, o:o + BODY] = rgb
al = full + shade * (1 - full)
cv[..., :3] = np.where(al[..., None] > 1e-4, col * full[..., None] / np.maximum(al, 1e-4)[..., None], 0)
cv[..., 3] = al
pre = cv.copy(); pre[..., :3] *= pre[..., 3:4]
pre = pre.reshape(N, SS, N, SS, 4).mean((1, 3))
out = pre.copy(); out[..., :3] = np.where(pre[..., 3:4] > 1e-4, pre[..., :3] / np.maximum(pre[..., 3:4], 1e-4), 0)
icon = Image.fromarray((np.clip(out, 0, 1) * 255 + 0.5).astype(np.uint8), 'RGBA')
icon.save(A.out)
print('icon', A.out, icon.size)

if A.sheet:
    sizes = (512, 256, 128, 64, 32, 16)
    sh = Image.new('RGB', (sum(sizes) + 40 * (len(sizes) + 1), 2 * 592), (232, 233, 236))
    sh.paste((38, 40, 46), (0, 592, sh.width, 1184))
    for row in range(2):
        px = 40
        for z in sizes:
            t = icon.resize((z, z), Image.LANCZOS)
            sh.paste(t, (px, row * 592 + 40 + (512 - z) // 2), t)
            px += z + 40
    sh.save(A.sheet, quality=92)
