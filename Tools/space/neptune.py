"""Neptune as she really looks: the published map (Solar System Scope, CC BY 4.0) is the deep, stretched blue of the old Voyager prints.
The re-processed Voyager and Hubble pictures (Irwin et al. 2024) show a pale, slightly greenish blue with faint bands. This keeps the drawing of
the map - bands, the great dark spot, its white companions - gives it that colour and adds the thin cirrus the probe photographed.

    python -I neptune.py <in.jpg> <out.jpg>          (numpy, scipy, Pillow)
"""
import sys
import numpy as np
from PIL import Image
from scipy import ndimage as ndi

src, out = sys.argv[1], sys.argv[2]
a = np.asarray(Image.open(src).convert('RGB')).astype(np.float32) / 255.0
H, W = a.shape[:2]
lum = a @ np.array([0.30, 0.45, 0.25], np.float32)
broad = np.repeat(ndi.gaussian_filter1d(lum.mean(1), 14)[:, None], W, 1)          # the bands, by latitude
fine = lum - ndi.gaussian_filter(lum, (26, 60), mode=('nearest', 'wrap'))            # what is drawn on them
rng = np.random.default_rng(7)


def cirrus(sy, sx, seed):
    n = np.random.default_rng(seed).normal(size=(H, W)).astype(np.float32)
    n = ndi.gaussian_filter(n, (sy, sx), mode=('nearest', 'wrap'))
    return n / n.std()


lat = np.linspace(90, -90, H)[:, None]
b = (broad - broad.min()) / (broad.max() - broad.min())
tone = 0.55 * b + 0.22 * np.sin(np.radians(lat * 5.5 + 20)) * 0.5 + 0.28
tone = tone + 0.007 * cirrus(2.2, 240, 3) + 0.018 * cirrus(7.0, 120, 4) + 0.020 * cirrus(15.0, 420, 5)      # faint lines along the parallels
spot = np.clip(-ndi.gaussian_filter(fine, 3, mode=('nearest', 'wrap')), 0, 1)
tone = tone - spot * 5.0
lo, mid, hi = np.array([0.36, 0.53, 0.66]), np.array([0.50, 0.69, 0.79]), np.array([0.66, 0.82, 0.87])
t = np.clip(tone, 0, 1)[..., None]
col = np.where(t < 0.5, lo + (mid - lo) * t * 2, mid + (hi - mid) * (t * 2 - 1))
# white clouds: those of the map, and streaks of cirrus gathered in a few latitudes
white = np.clip(fine * 7.0 - 0.10, 0, 1)
belts = np.exp(-((lat + 24) / 7.0) ** 2) + 0.8 * np.exp(-((lat - 27) / 5.5) ** 2) + 0.55 * np.exp(-((lat + 45) / 5.0) ** 2) + 0.35 * np.exp(-((lat - 6) / 4.0) ** 2)
patch = np.clip(cirrus(16, 120, 11) * 0.8 - 0.55, 0, 1.4)
streak = np.clip(cirrus(1.3, 26, 12) * 0.62 + cirrus(2.4, 60, 13) * 0.5 - 0.55, 0, 1.2)
white = np.clip(white + belts * patch * streak * 0.85, 0, 1)[..., None]
col = col + (np.array([0.94, 0.965, 0.98]) - col) * white * 0.88
Image.fromarray((np.clip(col, 0, 1) * 255 + 0.5).astype(np.uint8)).save(out, quality=93)
print('mean', (col.mean((0, 1)) * 255).round(1))
