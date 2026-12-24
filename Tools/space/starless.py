#!/usr/bin/env python3
"""Takes the single stars out of NASA's Deep Star Maps panorama and keeps the glow of the galaxy and its dust: starless.py <panorama> <out.jpg>
The sky shader draws its own stars, sharp at any magnification; the panorama's, a few texels wide, would only look like blots between them.
(numpy, scipy, Pillow)"""
import sys
import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter, percentile_filter

src, out = sys.argv[1], sys.argv[2]
im = Image.open(src).convert('RGB').resize((4096, 2048), Image.LANCZOS)
a = np.asarray(im).astype(np.float32) / 255.0
a = np.where(a <= 0.04045, a / 12.92, ((a + 0.055) / 1.055) ** 2.4)
wrap = ('nearest', 'wrap')
# the ground of the picture: a low percentile over a window wider than any star, then smoothed
P = 8
b = np.concatenate([a[:, -P:], a, a[:, :P]], 1)                      # (the picture closes on itself at its left and right edges)
low = np.stack([percentile_filter(b[..., c], 34, size=(7, 7), mode='nearest')[:, P:-P] for c in range(3)], -1)
low = np.stack([gaussian_filter(low[..., c], 1.5, mode=wrap) for c in range(3)], -1)
# the unresolved light of all the stars taken out, given back as an even glow (else the galaxy goes dull)
mean = np.stack([gaussian_filter(np.minimum(a[..., c], low[..., c] * 2.2 + 0.02), 7.0, mode=wrap) for c in range(3)], -1)
g = low + (mean - np.stack([gaussian_filter(low[..., c], 7.0, mode=wrap) for c in range(3)], -1)) * (low.mean(-1, keepdims=True) / (gaussian_filter(low.mean(-1), 7.0, mode=wrap)[..., None] + 1e-4))
g = np.clip(g, 0, 1)
print('ground: median %.4f, 99.5%% %.3f (before %.4f, %.3f)' % (np.median(g), np.percentile(g, 99.5), np.median(a), np.percentile(a, 99.5)))
s = np.where(g <= 0.0031308, g * 12.92, 1.055 * np.maximum(g, 1e-6) ** (1 / 2.4) - 0.055)
rng = np.random.default_rng(3)
s = s + rng.uniform(-0.5, 0.5, s.shape) / 255.0                       # (dither: the darkest steps would show as contour lines)
Image.fromarray((np.clip(s, 0, 1) * 255 + 0.5).astype(np.uint8)).save(out, quality=95, subsampling=0)
