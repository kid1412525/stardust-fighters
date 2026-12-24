"""The game's logotype: brushed steel letters, cut through by the path of a shooting star that ends as the long bar of the name.

    python -I logo.py <MPLUS1p-Black.ttf> <Rajdhani-Bold.ttf> <out.png> [preview.jpg]        (numpy, scipy, Pillow; both typefaces: SIL Open Font License)
"""
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage as ndi

jp, en, out = sys.argv[1:4]
SS = 2                                   # drawn at twice the size
W, H = 1760, 520                         # the picture; on the screen 880 x 260 units of a 1080-high panel
w, h = W * SS, H * SS
SLANT = 0.17
BASE = 316 * SS                          # foot of the letters
rng = np.random.default_rng(11)

# ── the letters ──
text = [('星', 250, 0), ('屑', 250, -8), ('フ', 212, -4), ('ァ', 212, -30), ('イ', 212, -26), ('タ', 212, -14), ('ー', 212, -6), ('ズ', 212, 6)]
mask = np.zeros((h, w), np.float32)
x = 66 * SS
bar = None
for ch, size, kern in text:
    f = ImageFont.truetype(jp, size * SS)
    x += kern * SS
    l, t, r, b = f.getbbox(ch, anchor='ls')
    im = Image.new('L', (w, h), 0)
    ImageDraw.Draw(im).text((x, BASE), ch, font=f, fill=255, anchor='ls')
    a = np.asarray(im).astype(np.float32) / 255.0
    if ch == 'ー':
        ys, xs = np.where(a > 0.5)
        bar = (xs.min(), xs.max(), ys.min(), ys.max())
    else:
        mask = np.maximum(mask, a)
    x += (r - l) * 0.985 + 10 * SS if ch in '星屑' else f.getlength(ch) * 0.94
end = x


def slant(a, order=1):
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    return ndi.map_coordinates(a, [yy, xx + SLANT * (yy - BASE)], order=order, mode='constant')


mask = slant(mask)
yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
# the bar in slanted space
by = 0.5 * (bar[2] + bar[3]) - 4 * SS
off = -SLANT * (by - BASE)
bx0, bx1, bt = bar[0] + off, bar[1] + off, (bar[3] - bar[2]) * 0.5

# ── the path of the star: a hair at the far left, as thick as the bar at its end ──
u = np.clip((xx - 20 * SS) / (bx1 - 20 * SS), 0, 1)                       # 0 at the start … 1 at the head
into = np.clip((xx - bx0) / (bx1 - bx0), 0, 1)
half = 0.4 * SS + 3.2 * SS * u ** 1.6 + (bt * 0.92 - 3.6 * SS) * np.clip(into, 0, 1) ** 0.72
R0 = bt * 0.95                                                               # its head is round
head = np.sqrt(np.clip(1 - (np.clip(xx - (bx1 - R0), 0, None) / R0) ** 2, 0, 1))
path = np.clip((half * head - np.abs(yy - by)) / SS + 0.5, 0, 1) * (xx < bx1) * (xx > 20 * SS)
gap = np.clip((half + (2.0 + 3.0 * u) * SS * (u > 0.02) - np.abs(yy - by)) / SS + 0.5, 0, 1) * (xx < bx0 + 4 * SS) * (xx > 40 * SS)
letters = np.clip(mask - gap, 0, 1)

# ── steel: a rounded edge, light from the upper left, brushing along the letters ──
d = ndi.distance_transform_edt(letters > 0.5)
bev = 7.0 * SS
hgt = np.sqrt(np.clip(1 - (1 - np.clip(d / bev, 0, 1)) ** 2, 0, 1)) * bev
hgt = ndi.gaussian_filter(hgt, 0.8 * SS)
gy, gx = np.gradient(hgt)
n = np.stack([-gx, -gy, np.ones_like(gx) * 1.0], -1)
n /= np.linalg.norm(n, axis=-1, keepdims=True)
L = np.array([-0.45, -0.72, 0.53]); L /= np.linalg.norm(L)
lit = np.clip(n @ L, 0, 1)
v = np.clip((yy - (BASE - 222 * SS)) / (222 * SS), 0, 1)                    # 0 top of the letters … 1 foot
brush = ndi.gaussian_filter1d(rng.normal(size=(h, w)).astype(np.float32), 46, axis=1); brush /= brush.std()
top, mid, foot = np.array([0.985, 0.992, 1.0]), np.array([0.79, 0.845, 0.905]), np.array([0.43, 0.525, 0.645])
vv = v[..., None]
face = np.where(vv < 0.55, top + (mid - top) * vv / 0.55, mid + (foot - mid) * (vv - 0.55) / 0.45)
face = face * (1 + brush[..., None] * 0.012)
shade = 0.40 + 0.66 * lit / max(L[2], 1e-3) * 0.96
flat = np.clip(d / bev, 0, 1)[..., None]
steel = face * np.clip(shade, 0.30, 1.32)[..., None]
steel = steel + (np.clip(lit - 0.72, 0, 1) * 1.1)[..., None] * (1 - flat) * np.array([1.0, 1.0, 1.0])
# the star lights the edges it passes
glowline = np.exp(-(np.abs(yy - by) - half).clip(0) / (15.0 * SS)) * (0.15 + 0.85 * u ** 1.3) * (xx < bx1 + 40 * SS)
steel = steel + glowline[..., None] * np.array([0.20, 0.42, 0.60]) * 0.62

# ── light: the trail, its head, the dust that comes off it ──
hx, hy = bx1 - R0 * 0.55, by
core = path
hot = np.stack([0.62 + 0.38 * into, 0.86 + 0.14 * into, np.ones_like(u)], -1)
halo = np.exp(-np.abs(yy - by) / (half * 0.9 + 5 * SS)) * (0.05 + 0.40 * u ** 2.0) * (xx < hx) * np.clip((xx - 20 * SS) / (200 * SS), 0, 1)
dx, dy = (xx - hx) / SS, (yy - hy) / SS
r = np.hypot(dx, dy)
star = np.exp(-(r / 13.0) ** 2) * 1.5 + 0.50 * np.exp(-r / 34.0)
star = star + np.exp(-np.abs(dy) / 1.6 / (1 + np.abs(dx) * 0.004)) * np.exp(-np.abs(dx) / 62.0) * 0.95 + np.exp(-np.abs(dx) / 1.5) * np.exp(-np.abs(dy) / 40.0) * 0.85
dust = np.zeros((h, w), np.float32)
for k in range(300):
    q = rng.random() ** 0.75
    px = 60 * SS + (hx - 60 * SS) * q
    spread = (10 + 58 * (1 - q) ** 0.8) * SS
    py = by + rng.normal() * spread * 0.55 + (1 - q) * 6 * SS
    s = SS * (0.55 + 1.5 * rng.random() ** 4)
    x0, y0, R = int(px), int(py), int(5 * s) + 2
    if x0 - R < 0 or y0 - R < 0 or x0 + R >= w or y0 + R >= h:
        continue
    gy2, gx2 = np.mgrid[-R:R + 1, -R:R + 1]
    dust[y0 - R:y0 + R + 1, x0 - R:x0 + R + 1] += np.exp(-(gx2 ** 2 + gy2 ** 2) / (2 * s * s)) * (0.25 + 0.75 * rng.random()) * (0.35 + 0.65 * q)
dust *= (1 - letters * 0.65)

# ── the English line ──
fe = ImageFont.truetype(en, 58 * SS)
im = Image.new('L', (w, h), 0); dr = ImageDraw.Draw(im)
s = 'STARDUST FIGHTERS'; track = 30 * SS
x = 74 * SS
ey = 414 * SS
for ch in s:
    dr.text((x, ey), ch, font=fe, fill=255, anchor='ls'); x += fe.getlength(ch) + track
eng = slant(np.asarray(im).astype(np.float32) / 255.0)
engx1 = x - SLANT * (ey - BASE)

# ── put together: straight alpha ──
rgb = np.zeros((h, w, 3)); al = np.zeros((h, w))


def over(col, a):
    global rgb, al
    a = np.clip(a, 0, 1)
    na = a + al * (1 - a)
    rgb = np.where(na[..., None] > 1e-5, (col * a[..., None] + rgb * (al * (1 - a))[..., None]) / np.maximum(na, 1e-5)[..., None], col)
    al = na


sh = ndi.gaussian_filter(np.maximum(letters, eng * 0.8), 11 * SS)
over(np.array([0.004, 0.010, 0.022]), np.clip(sh * 1.15, 0, 0.72))
edge = np.clip((2.4 * SS - ndi.distance_transform_edt(letters < 0.5)) / SS + 0.5, 0, 1)
over(np.array([0.015, 0.035, 0.070]), edge * 0.95)
over(np.clip(steel, 0, 1), letters)
over(np.array([0.60, 0.84, 1.0]), eng * 0.97)
# a fine rule carries the line on to the end of the name
rx0, rx1 = engx1 + 6 * SS, end + 20 * SS
rule = np.clip((1.1 * SS - np.abs(yy - (ey - 20 * SS))) / SS + 0.5, 0, 1) * (xx > rx0) * (xx < rx1) * (1 - np.clip((xx - rx0) / (rx1 - rx0), 0, 1)) ** 0.8
over(np.array([0.60, 0.84, 1.0]), rule * 0.75)
light = halo[..., None] * np.array([0.30, 0.68, 1.0]) + dust[..., None] * np.array([0.72, 0.88, 1.0]) + star[..., None] * np.array([0.80, 0.93, 1.0])
la = np.clip(light.max(-1), 0, 1)
over(np.clip(light / np.maximum(light.max(-1, keepdims=True), 1e-4), 0, 1), la * (0.96 - 0.25 * letters * (star.clip(0, 1) < 0.3)))
over(np.clip(hot, 0, 1), core * np.clip(0.12 + 1.0 * u ** 1.1, 0, 1))
over(np.array([1.0, 1.0, 1.0]), np.clip(star - 0.55, 0, 1))

img = np.concatenate([np.clip(rgb, 0, 1), al[..., None]], -1).astype(np.float32)
pre = img.copy(); pre[..., :3] *= pre[..., 3:]
pre = pre.reshape(H, SS, W, SS, 4).mean((1, 3))
res = pre.copy(); res[..., :3] /= np.maximum(res[..., 3:], 1e-5)
Image.fromarray((np.clip(res, 0, 1) * 255 + 0.5).astype(np.uint8), 'RGBA').save(out, optimize=True)
print('letters end at', round(end / SS), 'english ends at', round(engx1 / SS), 'star at', round(hx / SS), round(hy / SS))
if len(sys.argv) > 4:
    bg = np.zeros((H, W, 3)) + np.array([0.030, 0.034, 0.055]); bg[:, W // 2:] = np.array([0.20, 0.16, 0.10])
    c = pre[..., :3] + bg * (1 - pre[..., 3:])
    Image.fromarray((np.clip(c, 0, 1) * 255).astype(np.uint8)).save(sys.argv[4], quality=94)
