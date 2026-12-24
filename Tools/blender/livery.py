# Paints the small craft: one atlas per type (Assets/Resources/Livery/<name>.png), projected on the model by the hull shader.
# Run with any Python that has Pillow and numpy:  python livery.py [B_Fighter ...]
#
# Atlas: top-left = seen from above, top-right = seen from below, bottom-left = port side, bottom-right = starboard side.
# Every tile covers ext × ext metres round the model's origin (craft_shapes.py). RGB = paint, A = relief (128 = skin, darker = groove, lighter = rivet head).
import os, sys, math
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter, ImageChops
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from craft_shapes import *

ROOT = os.path.normpath(os.path.join(HERE, '..', '..'))
OUT = os.environ.get('LIVERY_OUT') or os.path.join(ROOT, 'Assets', 'Resources', 'Livery')
FONT = os.path.join(ROOT, 'Assets', 'Resources', 'Fonts', 'ZenKakuGothicNew-Bold.ttf')
FONTN = os.path.join(ROOT, 'Assets', 'Resources', 'Fonts', 'Rajdhani-Bold.ttf')
TOP, BOT, PORT, STBD = 0, 1, 2, 3
SS = 2


def noise2(n, cells, seed, octaves=5, stretch=(1, 1)):
    """Tileable-enough value noise, 0..1, n × n."""
    r = np.random.default_rng(seed)
    out = np.zeros((n, n), np.float32)
    amp, tot = 1.0, 0.0
    for o in range(octaves):
        cx, cy = max(2, int(cells * stretch[0] * 2 ** o)), max(2, int(cells * stretch[1] * 2 ** o))
        if max(cx, cy) > n:
            break
        g = Image.fromarray((r.random((cy + 3, cx + 3)) * 255).astype(np.uint8)).resize((n, n), Image.BICUBIC)
        out += amp * np.asarray(g, np.float32) / 255
        tot += amp
        amp *= 0.55
    return out / tot


class Paint:
    def __init__(self, name, tile):
        self.name, self.s, self.T = name, SHAPES[name], tile * SS
        self.ext = self.s['ext']
        n = self.T * 2
        self.n = n
        self.rgb = Image.new('RGB', (n, n), (128, 128, 128))
        self.groove = Image.new('L', (n, n), 0)
        self.bump = Image.new('L', (n, n), 0)
        self.tone = Image.new('L', (n, n), 128)
        self.soot = Image.new('L', (n, n), 0)
        self.wear = Image.new('L', (n, n), 0)                      # where paint has gone
        self.R = np.random.default_rng(abs(hash(name)) % 9973 if False else sum(map(ord, name)))
        self.d = {k: ImageDraw.Draw(getattr(self, k)) for k in ('rgb', 'groove', 'bump', 'tone', 'soot', 'wear')}

    # —— metres → pixels. TOP/BOT take (x, z), PORT/STBD take (z, y) ——
    def px(self, t, p):
        a, b = p
        u = a / self.ext + 0.5
        v = b / self.ext + 0.5
        if t == PORT:
            u = 1.0 - u
        ox, oy = (0 if t in (TOP, PORT) else self.T), (0 if t in (TOP, BOT) else self.T)
        return (ox + u * self.T, oy + (1.0 - v) * self.T)

    def m(self, metres):
        return metres / self.ext * self.T

    def pts(self, t, P):
        return [self.px(t, p) for p in P]

    # —— marks ——
    def poly(self, t, P, col, layer='rgb'):
        self.d[layer].polygon(self.pts(t, P), fill=col)

    def line(self, t, P, w=0.012, deep=200, layer='groove'):
        self.d[layer].line(self.pts(t, P), fill=deep, width=max(1, int(round(self.m(w)))), joint='curve')

    def rivets(self, t, P, step=0.07, r=0.0075, off=0.0):
        """A row of flush rivets along a polyline."""
        q = [np.array(p, float) for p in P]
        rr = max(0.9, self.m(r))
        for a, b in zip(q[:-1], q[1:]):
            L = np.linalg.norm(b - a)
            if L < 1e-6:
                continue
            d = (b - a) / L
            nn = np.array([-d[1], d[0]]) * off
            for k in range(int(L / step)):
                x, y = self.px(t, a + d * (k + 0.5) * step + nn)
                self.d['bump'].ellipse((x - rr, y - rr, x + rr, y + rr), fill=150)
                self.d['groove'].ellipse((x - rr * 1.5, y - rr * 1.5, x + rr * 1.5, y + rr * 1.5), outline=70, width=1)

    def seam(self, t, P, w=0.013, rivet=True, step=0.075, deep=210):
        self.line(t, P, w, deep)
        if rivet:
            self.rivets(t, P, step, off=0.030)
            self.rivets(t, P, step, off=-0.030)

    def hatch(self, t, c, w, h, screws=True, deep=185, r=0.03, tone=0):
        x0, y0 = self.px(t, (c[0] - w / 2, c[1] + h / 2))
        x1, y1 = self.px(t, (c[0] + w / 2, c[1] - h / 2))
        x0, x1 = min(x0, x1), max(x0, x1)
        y0, y1 = min(y0, y1), max(y0, y1)
        if tone:
            self.d['tone'].rounded_rectangle((x0, y0, x1, y1), radius=self.m(r), fill=128 + tone)
        self.d['groove'].rounded_rectangle((x0, y0, x1, y1), radius=self.m(r), outline=deep, width=max(1, int(round(self.m(0.011)))))
        if screws:
            i = self.m(0.028)
            rr = max(1.0, self.m(0.0095))
            for sx in (x0 + i, x1 - i):
                for sy in (y0 + i, y1 - i):
                    self.d['bump'].ellipse((sx - rr, sy - rr, sx + rr, sy + rr), fill=190)

    def disc(self, t, c, r, col, layer='rgb'):
        x, y = self.px(t, c)
        r = self.m(r)
        self.d[layer].ellipse((x - r, y - r, x + r, y + r), fill=col)

    def ring(self, t, c, r, w=0.011, deep=185):
        x, y = self.px(t, c)
        r = self.m(r)
        self.d['groove'].ellipse((x - r, y - r, x + r, y + r), outline=deep, width=max(1, int(round(self.m(w)))))

    def text(self, t, s, c, size, col, rot=0.0, font=FONT, layer='rgb'):
        """Lettering that reads correctly on the finished skin (mirrored in the tile for the underside)."""
        f = ImageFont.truetype(font, max(4, int(self.m(size))))
        b = f.getbbox(s)
        im = Image.new('L', (b[2] - b[0] + 8, b[3] - b[1] + 8), 0)
        ImageDraw.Draw(im).text((4 - b[0], 4 - b[1]), s, font=f, fill=255)
        if t == BOT:
            im = im.transpose(Image.FLIP_LEFT_RIGHT)
        if rot:
            im = im.rotate(rot, expand=True, resample=Image.BICUBIC)
        x, y = self.px(t, c)
        self.rgb.paste(Image.new('RGB', im.size, col), (int(x - im.width / 2), int(y - im.height / 2)), im)

    def star(self, t, c, r):
        """The Azure Star fleet's badge (craft_shapes.comet), flying the way the craft flies: white, in a dark blue line."""
        r *= 1.12
        at = (lambda a, b: (c[0] + b * r, c[1] + (a + 0.28) * r)) if t in (TOP, BOT) else (lambda a, b: (c[0] + (a + 0.28) * r, c[1] + b * r))
        for q in comet(0.085):
            self.poly(t, [at(a, b) for a, b in q], (24, 58, 140))
        for k, q in enumerate(comet()):
            self.poly(t, [at(a, b) for a, b in q], (242, 244, 244) if k == 0 else (206, 226, 240))

    def chevron(self, t, c, r, flip=1):
        """The Burning fleet's badge: a crimson lozenge edged in white, split by a black chevron."""
        def dia(q):
            return [(c[0], c[1] + q), (c[0] + q * 0.78, c[1]), (c[0], c[1] - q), (c[0] - q * 0.78, c[1])]
        self.poly(t, dia(r * 1.14), (226, 222, 214))
        self.poly(t, dia(r), (168, 28, 26))
        self.poly(t, [(c[0] - r * 0.62, c[1] - r * 0.20), (c[0], c[1] + r * 0.42 * flip), (c[0] + r * 0.62, c[1] - r * 0.20), (c[0] + r * 0.40, c[1] - r * 0.46), (c[0], c[1] + r * 0.02 * flip), (c[0] - r * 0.40, c[1] - r * 0.46)], (22, 20, 22))

    def streak(self, t, c, length, w0, w1, k=150, n=26):
        """Soot or oil drawn aft from c (z decreasing)."""
        for i in range(n):
            f = self.R.random()
            a = (self.R.random() - 0.5)
            L = length * (0.35 + 0.65 * self.R.random())
            p0, p1 = (c[0] + a * w0, c[1]), (c[0] + a * w1, c[1] - L)
            if t in (PORT, STBD):
                p0, p1 = (c[0], c[1] + a * w0), (c[0] - L, c[1] + a * w1)
            tmp = int(k * (0.25 + 0.5 * f))
            self.d['soot'].line(self.pts(t, [p0, p1]), fill=tmp, width=max(1, int(self.m(0.05 + 0.06 * self.R.random()))))

    # —— surfaces ——
    def wing_pt(self, keys, x, f):
        """Point at span x (signed), chord fraction f (0 = leading edge)."""
        le, te = pchip(keys, abs(x))
        return (x, le + (te - le) * f)

    def span(self, keys, sg, x0, x1, f, n=24):
        return [self.wing_pt(keys, sg * (x0 + (x1 - x0) * i / n), f) for i in range(n + 1)]

    def wing_skin(self, keys, ribs, spars, moving, tiles=(TOP, BOT), rivet=0.075, tone=9):
        """Panel lines of a wing: ribs at spans, spars at chord fractions, moving surfaces [(x0, x1, f)] cut out behind a deep gap."""
        for t in tiles:
            for sg in (1, -1):
                xs = [keys[0][0]] + list(ribs) + [keys[-1][0]]
                fs = [0.0] + list(spars) + [1.0]
                for a, b in zip(xs[:-1], xs[1:]):
                    for f0, f1 in zip(fs[:-1], fs[1:]):
                        v = int(self.R.normal(0, tone))
                        self.poly(t, self.span(keys, sg, a, b, f0, 6) + list(reversed(self.span(keys, sg, a, b, f1, 6))), 128 + v, 'tone')
                for x in ribs:
                    fmax = min([f for (a, b, f) in moving if a < x < b] + [1.0])
                    self.seam(t, [self.wing_pt(keys, sg * x, f) for f in [fmax * k / 10 for k in range(11)]], step=rivet)
                for f in spars:
                    self.seam(t, self.span(keys, sg, keys[0][0], keys[-1][0] * 0.97, f), step=rivet)
                self.line(t, self.span(keys, sg, keys[0][0], keys[-1][0] * 0.98, 0.035), 0.010, 150)
                for (a, b, f) in moving:
                    self.line(t, [self.wing_pt(keys, sg * a, 1.0)] + self.span(keys, sg, a, b, f) + [self.wing_pt(keys, sg * b, 1.0)], 0.030, 255)
                    self.rivets(t, self.span(keys, sg, a + 0.05, b - 0.05, f + 0.045), rivet)
                    for k in range(1, 6):                          # ribs under the fabric of the moving surface
                        x = a + (b - a) * k / 6
                        self.line(t, [self.wing_pt(keys, sg * x, f + 0.04), self.wing_pt(keys, sg * x, 0.98)], 0.016, 60)

    def fus_top(self, frames, half=0.80, t=TOP, centre=True, rivet=0.07):
        s = self.s
        for z in frames:
            w = section(s, z)[0] * half
            self.seam(t, [(-w, z), (w, z)], step=rivet)
        if centre:
            self.line(t, [(0, frames[0]), (0, frames[-1])], 0.011, 150)

    def fus_side(self, frames, stringers, tiles=(PORT, STBD), key='fus', y0=0.0, tone=8, rivet=0.07):
        """Frames as vertical seams, stringers as fractions of the height, a tone of its own for every sheet between them."""
        s = self.s
        fr = sorted(frames, reverse=True)
        for t in tiles:
            for a, b in zip(fr[:-1], fr[1:]):
                hs = [1.0] + list(stringers) + [-1.0]
                for h0, h1 in zip(hs[:-1], hs[1:]):
                    P = []
                    for z, h in ((a, h0), (b, h0), (b, h1), (a, h1)):
                        w, u, d, c, e = section(s, z, key)
                        P.append((z, y0 + c + (u if h > 0 else d) * h))
                    self.poly(t, P, 128 + int(self.R.normal(0, tone)), 'tone')
            for z in fr:
                w, u, d, c, e = section(s, z, key)
                self.seam(t, [(z, y0 + c + u * 0.98), (z, y0 + c - d * 0.98)], step=rivet)
            for h in stringers:
                P = []
                for z in [fr[0] + (fr[-1] - fr[0]) * i / 40 for i in range(41)]:
                    w, u, d, c, e = section(s, z, key)
                    P.append((z, y0 + c + (u if h > 0 else d) * h))
                self.seam(t, P, step=rivet)

    def fin_skin(self, keys, moving=0.66, ribs=(), tiles=(PORT, STBD)):
        def pt(y, f):
            le, te = pchip(keys, y)
            return (le + (te - le) * f, y)
        y0, y1 = keys[0][0], keys[-1][0]
        for t in tiles:
            for y in ribs:
                self.seam(t, [pt(y, f) for f in [moving * k / 8 for k in range(9)]])
            self.line(t, [pt(y0 + 0.05 + (y1 - 0.12 - y0) * k / 20, moving) for k in range(21)] + [pt(y1 - 0.07, 1.0)], 0.028, 255)
            for k in range(1, 6):
                y = y0 + (y1 - y0) * k / 6.4
                self.line(t, [pt(y, moving + 0.05), pt(y, 0.98)], 0.016, 60)

    # —— weather ——
    def edge_wear(self, keys, depth=0.16, tiles=(TOP, BOT), k=255):
        """Chipped paint along a leading edge."""
        for t in tiles:
            for sg in (1, -1):
                P = [self.wing_pt(keys, sg * (keys[0][0] + (keys[-1][0] - keys[0][0]) * i / 40), 0) for i in range(41)]
                Q = [(x, z - depth) for x, z in reversed(P)]
                self.poly(t, P + Q, k, 'wear')

    def finish(self, chips=0.50, grime=0.55, fade=0.10, save=True):
        n = self.n // SS
        k_ = 1.0 / SS                                              # metres → pixels of the finished picture
        lay = {}
        for nm in ('rgb', 'groove', 'bump', 'tone', 'soot', 'wear'):
            lay[nm] = getattr(self, nm).resize((n, n), Image.LANCZOS)
            setattr(self, nm, None)
        f = lambda im: np.asarray(im, np.float32) / 255
        blur = lambda im, r: im.filter(ImageFilter.GaussianBlur(self.m(r) * k_))
        rgb = f(lay['rgb']) ** 2.2
        g = np.clip(f(lay['groove']), 0, 1)
        gb = f(blur(lay['groove'], 0.035))
        big, mid = noise2(n, 7, 3), noise2(n, 40, 5)
        fine = noise2(n, 190, 8, 4)
        # sun-bleached sheets, streaks along the airflow, dirt gathered in the seams
        k = 1.0 + (f(lay['tone']) - 0.502) * 1.1 + (big - 0.5) * 0.30 * grime + (noise2(n, 46, 13, 4, (1.0, 0.10)) - 0.5) * 0.22 * grime + (fine - 0.5) * 0.10
        k *= 1.0 - np.clip(gb * 1.5, 0, 1) * 0.30 * grime
        rgb *= k[..., None]
        lum = rgb.mean(axis=2, keepdims=True)
        rgb += (np.array([0.40, 0.40, 0.37], np.float32) * lum * 1.2 - rgb) * (fade * np.clip((big - 0.45) * 4, 0, 1))[..., None]
        rgb *= (1.0 - np.clip(f(blur(lay['soot'], 0.05)), 0, 1) * 0.86)[..., None]
        rgb *= (1.0 - g * 0.62)[..., None]
        # paint gone: along edges first, then round the seams and wherever boots and tools go
        w = f(blur(lay['wear'], 0.07))
        seam = np.clip(f(blur(lay['groove'], 0.02)) * 2.2, 0, 1)
        cn = noise2(n, 300, 21, 3) * 0.62 + noise2(n, 60, 29, 3) * 0.38         # flecks, gathered in patches
        th = 0.79 - 0.36 * w * chips - 0.13 * seam * chips * mid
        where = np.clip(w * 3 + seam * 0.8 + 0.06, 0, 1)
        chip = np.clip((cn - th) / 0.022, 0, 1) * where
        prim = np.clip((cn - th + 0.020) / 0.018, 0, 1) * where
        rgb += (np.array([0.115, 0.075, 0.055], np.float32) - rgb) * (prim * 0.75)[..., None]                          # primer
        rgb += (np.array([0.40, 0.41, 0.42], np.float32) * (0.85 + 0.3 * fine[..., None]) - rgb) * (chip * 0.95)[..., None]      # bare alloy
        h = 0.5 - g * 0.42 + f(lay['bump']) * 0.30 - chip * 0.06
        im = Image.fromarray((np.clip(rgb, 0, 1) ** (1 / 2.2) * 255).astype(np.uint8), 'RGB')
        im.putalpha(Image.fromarray((np.clip(h, 0, 1) * 255).astype(np.uint8)))
        if save:
            os.makedirs(OUT, exist_ok=True)
            im.save(os.path.join(OUT, self.name + '.png'))
        print('[livery]', self.name, im.size, os.path.getsize(os.path.join(OUT, self.name + '.png')) // 1024, 'KB')
        return im

    # —— ground coats ——
    def coat(self, top, bottom, side_split=None, wave=0.0, soft=0.03):
        """Upper and lower colours; on the sides they meet at height side_split (None = all top colour), wandering by wave metres."""
        T = self.T
        self.d['rgb'].rectangle((0, 0, T, T), fill=top)
        self.d['rgb'].rectangle((T, 0, 2 * T, T), fill=bottom)
        self.d['rgb'].rectangle((0, T, 2 * T, 2 * T), fill=top)
        if side_split is not None:
            for t in (PORT, STBD):
                P = []
                for i in range(121):
                    z = self.ext * (i / 120 - 0.5)
                    P.append((z, side_split(z) + wave * math.sin(z * 2.3 + 1.1) + wave * 0.6 * math.sin(z * 5.1)))
                self.poly(t, P + [(self.ext / 2, -self.ext / 2), (-self.ext / 2, -self.ext / 2)], bottom)


# ═════════════════════════════ the six coats ═════════════════════════════
YEL = (214, 158, 48)


def id_band(p, x0, x1, f=0.13, col=YEL):
    """Recognition strip along the inner leading edges."""
    for sg in (1, -1):
        p.poly(TOP, p.span(p.s['wing'], sg, x0, x1, 0.0) + list(reversed(p.span(p.s['wing'], sg, x0, x1, f))), col)
        p.poly(BOT, p.span(p.s['wing'], sg, x0, x1, 0.0) + list(reversed(p.span(p.s['wing'], sg, x0, x1, f * 0.7))), col)


def b_fighter(tile=1536):
    p = Paint('B_Fighter', tile)
    s, W, TL = p.s, p.s['wing'], p.s['tail']
    ash = (166, 168, 154)
    p.coat(ash, (156, 160, 152))
    id_band(p, 0.95, 3.7)
    # wing tips in the squadron's blue, thin white edge
    BLUE = (32, 78, 164)
    for t in (TOP, BOT):
        for sg in (1, -1):
            p.poly(t, p.span(W, sg, 7.02, 7.12, 0) + list(reversed(p.span(W, sg, 7.02, 7.12, 1))), (228, 230, 228))
            p.star(t, (sg * 5.35, pchip(W, 5.35)[0] * 0.52 + pchip(W, 5.35)[1] * 0.48), 0.78)
    # fuselage: blue band edged white, roundel, tail stripes and code
    for t in (PORT, STBD):
        for a, b, c in ((-3.30, -3.72, (228, 230, 228)), (-3.36, -3.66, BLUE)):
            p.poly(t, [(a, 1.6), (b, 1.6), (b, -1.4), (a, -1.4)], c)
        p.star(t, (-2.35, 0.20), 0.46)
        for y0, y1, c in ((2.02, 2.24, BLUE), (1.74, 1.86, BLUE)):
            p.poly(t, [(-4.6, y0), (-7.2, y0), (-7.2, y1), (-4.6, y1)], c)
        p.text(t, '大-103', (-6.02, 1.38), 0.40, (26, 60, 140))
        p.text(t, '三一二', (3.05, -0.36), 0.12, (40, 42, 44))
    for t in (TOP, BOT):
        p.poly(t, [(-1.4, -3.30), (1.4, -3.30), (1.4, -3.72), (-1.4, -3.72)], (228, 230, 228))
        p.poly(t, [(-1.4, -3.36), (1.4, -3.36), (1.4, -3.66), (-1.4, -3.66)], BLUE)
    # skin
    p.wing_skin(W, (1.15, 1.95, 2.60, 3.45, 4.30, 5.15, 6.0, 6.85), (0.16, 0.38, 0.60), ((1.3, 4.05, 0.80), (4.2, 7.0, 0.76)))
    p.wing_skin(TL, (0.75, 1.35, 1.95), (0.30,), ((0.5, 2.72, 0.62),))
    p.fin_skin(s['fin'], 0.64, (1.15, 1.70, 2.20))
    fr = (4.1, 3.45, 2.75, 1.95, 1.05, 0.10, -0.85, -1.75, -2.6, -3.9, -4.6, -5.3, -5.95)
    p.fus_side(fr, (0.55, 0.10, -0.40))
    p.fus_top(fr[:3] + fr[7:])
    p.fus_top(fr, t=BOT)
    for sg in (1, -1):
        # gun bay, ammunition door, fuel cap, landing-gear door, walkway and the do-not-step lines
        p.hatch(TOP, (sg * 2.60, 2.05), 0.46, 0.72, tone=6)
        p.hatch(TOP, (sg * 3.05, 1.55), 0.30, 0.42, tone=-5)
        p.ring(TOP, (sg * 1.55, 1.15), 0.095); p.disc(TOP, (sg * 1.55, 1.15), 0.075, (150, 40, 32))
        p.hatch(TOP, (sg * 5.0, 1.30), 0.22, 0.16)
        p.hatch(TOP, (sg * 6.3, 1.65), 0.18, 0.14)
        RED = (152, 44, 36)
        wk = [(sg * 1.05, 2.55), (sg * 1.62, 2.55), (sg * 1.62, 0.62), (sg * 1.05, 0.62)]
        for a, b in zip(wk, wk[1:] + wk[:1]):
            p.line(TOP, [a, b], 0.022, RED, 'rgb')
        p.text(TOP, 'ノルナ', (sg * 2.65, 0.20), 0.115, RED)
        p.text(TOP, 'フムナ', (sg * 5.5, 0.72), 0.105, RED)
        for c, r in (((sg * 1.75, 2.05), 0.42), ((sg * 2.55, 1.95), 0.40)):
            p.ring(BOT, c, r, 0.016, 220)
        p.hatch(BOT, (sg * 3.4, 1.6), 0.40, 0.62)
        p.hatch(BOT, (sg * 4.6, 1.5), 0.30, 0.22)
        p.streak(BOT, (sg * 1.75, 0.35), 2.0, 0.5, 0.8, 130)
        p.streak(TOP, (sg * 2.60, 2.95), 1.7, 0.12, 0.35, 95, 14)
        p.wear.paste(150, [int(v) for v in (min(p.px(TOP, (sg * 1.05, 0))[0], p.px(TOP, (sg * 1.62, 0))[0]), p.px(TOP, (0, 2.5))[1], max(p.px(TOP, (sg * 1.05, 0))[0], p.px(TOP, (sg * 1.62, 0))[0]), p.px(TOP, (0, 0.7))[1])])
    for t in (PORT, STBD):
        p.hatch(t, (3.75, 0.20), 0.42, 0.40, tone=7)
        p.hatch(t, (0.55, 0.05), 0.50, 0.34)
        p.hatch(t, (-1.30, -0.15), 0.42, 0.36, tone=-6)
        p.hatch(t, (-4.95, 0.30), 0.26, 0.22)
        p.ring(t, (2.3, 0.45), 0.075); p.disc(t, (2.3, 0.45), 0.055, (150, 40, 32))
        p.hatch(t, (1.35, -0.62), 0.16, 0.09, screws=False)                    # footstep
        p.streak(t, (4.25, -0.42), 3.6, 0.28, 0.62, 170, 44)
        p.wear.paste(120, [int(v) for v in (min(p.px(t, (2.0, 0))[0], p.px(t, (-1.4, 0))[0]), p.px(t, (0, 0.95))[1], max(p.px(t, (2.0, 0))[0], p.px(t, (-1.4, 0))[0]), p.px(t, (0, 0.55))[1])])
    p.edge_wear(W, 0.15)
    p.edge_wear(TL, 0.10)
    return p.finish(chips=0.62, grime=0.60, fade=0.12)


def b_interceptor(tile=1024):
    p = Paint('B_Interceptor', tile)
    s, W, K = p.s, p.s['wing'], p.s['canard']
    green, grey = (58, 80, 64), (152, 158, 156)
    p.coat(green, grey, lambda z: -0.16 + (0.10 if z > 3 else 0), 0.05)
    id_band(p, 1.0, 3.3, 0.07)
    BLUE = (40, 92, 186)
    for t in (TOP, BOT):
        for sg in (1, -1):
            p.star(t, (sg * 4.55, pchip(W, 4.55)[0] * 0.52 + pchip(W, 4.55)[1] * 0.48), 0.56)
    for t in (PORT, STBD):
        fk = s['fins']['keys']
        p.poly(t, [(-3.7, 1.12), (-6.1, 1.12), (-6.1, 1.42), (-3.7, 1.42)], (226, 229, 228))
        p.poly(t, [(-3.7, 1.17), (-6.1, 1.17), (-6.1, 1.37), (-3.7, 1.37)], BLUE)
        p.text(t, '大-201', (-4.95, 0.62), 0.34, (228, 230, 228))
        p.star(t, (-2.1, 0.12), 0.40)
        p.fin_skin(fk, 0.66, (0.35, 0.95, 1.55), tiles=(t,))
    p.wing_skin(W, (1.4, 2.2, 3.05, 3.55, 4.4, 5.2), (0.20, 0.44), ((1.0, 3.2, 0.82), (3.8, 5.7, 0.78)))
    p.wing_skin(K, (0.7, 1.3, 1.85), (), ((0.45, 2.1, 0.58),))
    fr = (5.4, 4.6, 3.7, 2.7, 1.7, 0.7, -0.4, -1.5, -2.6, -3.6, -4.5)
    p.fus_side(fr, (0.50, 0.0, -0.50))
    p.fus_top(fr[:3] + fr[6:])
    p.fus_top(fr, t=BOT)
    for sg in (1, -1):
        p.hatch(TOP, (sg * 1.7, -2.2), 0.42, 0.55, tone=7)
        p.hatch(TOP, (sg * 2.7, -3.0), 0.30, 0.30, tone=-6)
        p.ring(TOP, (sg * 1.3, -3.2), 0.085); p.disc(TOP, (sg * 1.3, -3.2), 0.066, (160, 44, 34))
        p.text(TOP, 'フムナ', (sg * 2.6, -4.05), 0.12, (190, 60, 44))
        p.ring(BOT, (sg * 2.1, -2.7), 0.36, 0.016, 220)
        p.hatch(BOT, (sg * 3.0, -3.1), 0.36, 0.52)
    for t in (PORT, STBD):
        p.hatch(t, (4.2, 0.02), 0.62, 0.34, tone=8)
        p.hatch(t, (-0.4, -0.35), 0.44, 0.36, tone=-6)
        p.hatch(t, (-3.2, 0.25), 0.50, 0.42)
        p.streak(t, (-3.6, 0.1), 1.6, 0.9, 1.1, 120, 30)
    p.edge_wear(W, 0.14)
    p.edge_wear(K, 0.10)
    return p.finish(chips=0.85, grime=0.60, fade=0.16)


def b_bomber(tile=1024):
    p = Paint('B_Bomber', tile)
    s, W, TL = p.s, p.s['wing'], p.s['tail']
    green, grey = (62, 80, 62), (146, 152, 150)
    p.coat(green, grey, lambda z: -0.35, 0.08)
    id_band(p, 1.3, 7.4)
    BLUE = (40, 92, 186)
    for t in (TOP, BOT):
        for sg in (1, -1):
            p.star(t, (sg * 7.9, pchip(W, 7.9)[0] * 0.52 + pchip(W, 7.9)[1] * 0.48), 0.92)
    for t in (PORT, STBD):
        for a, b, c in ((-4.2, -4.85, (226, 229, 228)), (-4.3, -4.75, BLUE)):
            p.poly(t, [(a, 2.0), (b, 2.0), (b, -1.6), (a, -1.6)], c)
        p.star(t, (-2.9, 0.30), 0.62)
        p.poly(t, [(-6.6, 2.55), (-9.4, 2.55), (-9.4, 2.90), (-6.6, 2.90)], BLUE)
        p.text(t, '大-331', (-7.75, 1.95), 0.52, (228, 230, 228))
    p.wing_skin(W, (1.6, 2.6, 5.2, 6.2, 7.2, 8.3, 9.3), (0.16, 0.40, 0.62), ((1.3, 5.6, 0.80), (5.9, 9.9, 0.76)), rivet=0.09)
    p.wing_skin(TL, (0.9, 1.7, 2.6), (0.30,), ((0.6, 3.6, 0.62),), rivet=0.09)
    p.fin_skin(s['fin'], 0.64, (1.4, 2.1, 2.8))
    fr = (8.4, 7.4, 6.4, 5.4, 4.2, 3.0, 1.8, 0.6, -0.6, -1.8, -3.0, -4.05, -5.2, -6.3, -7.3, -8.2)
    p.fus_side(fr, (0.50, 0.0, -0.50), rivet=0.09)
    p.fus_top(fr[:3] + fr[8:], rivet=0.09)
    p.fus_top(fr, t=BOT, rivet=0.09)
    for t in (PORT, STBD):
        for k in range(4):                                          # small windows
            p.ring(t, (3.4 - k * 1.3, 0.42), 0.13, 0.02, 230); p.disc(t, (3.4 - k * 1.3, 0.42), 0.105, (18, 26, 34))
        p.hatch(t, (-1.6, -0.10), 0.85, 1.15, tone=6)
        p.hatch(t, (6.6, -0.35), 0.6, 0.45, tone=-6)
    for sg in (1, -1):
        p.streak(TOP, (sg * 4.0, 1.4), 2.6, 0.9, 1.2, 150, 40)
        p.streak(BOT, (sg * 4.0, 1.4), 2.6, 1.1, 1.4, 165, 40)
        p.hatch(TOP, (sg * 2.2, 1.2), 0.6, 0.6, tone=7)
        p.hatch(TOP, (sg * 6.7, 1.0), 0.5, 0.4, tone=-6)
        p.ring(TOP, (sg * 5.7, 1.6), 0.11); p.disc(TOP, (sg * 5.7, 1.6), 0.085, (160, 44, 34))
        p.text(TOP, 'フムナ', (sg * 3.2, -0.35), 0.16, (190, 60, 44))
    p.edge_wear(W, 0.18)
    p.edge_wear(TL, 0.13)
    return p.finish(chips=0.80, grime=0.62, fade=0.16)


def splinter(p, cols, tiles, seed, n=26, lo=1.4, hi=3.4):
    """Hard-edged camouflage: straight-sided patches."""
    r = np.random.default_rng(seed)
    e = p.ext / 2
    for t in tiles:
        before = p.rgb.copy()
        for k in range(n):
            c = (r.uniform(-e, e), r.uniform(-e, e) if t in (TOP, BOT) else r.uniform(0.0, 2.6))
            q = r.uniform(lo, hi)
            a0 = r.uniform(0, 6.28)
            P = []
            m = r.integers(4, 6)
            for j in range(m):
                a = a0 + 2 * math.pi * j / m + r.uniform(-0.3, 0.3)
                d = q * r.uniform(0.55, 1.1)
                P.append((c[0] + math.cos(a) * d, c[1] + math.sin(a) * d * (0.75 if t in (TOP, BOT) else 0.5)))
            p.poly(t, P, cols[k % len(cols)])
        # nothing may spill into the neighbouring tiles
        ox, oy = (0 if t in (TOP, PORT) else p.T), (0 if t in (TOP, BOT) else p.T)
        mine = p.rgb.crop((ox, oy, ox + p.T, oy + p.T))
        p.rgb.paste(before)
        p.rgb.paste(mine, (ox, oy))


def mottle(p, col, tiles, seed, box, n=150, r0=0.06, r1=0.20):
    r = np.random.default_rng(seed)
    lay = Image.new('L', (p.n, p.n), 0)
    d = ImageDraw.Draw(lay)
    for t in tiles:
        for k in range(n):
            c = (r.uniform(box[0], box[1]), r.uniform(box[2], box[3]))
            q = p.m(r.uniform(r0, r1))
            x, y = p.px(t, c)
            d.ellipse((x - q * 1.3, y - q, x + q * 1.3, y + q), fill=int(r.uniform(110, 210)))
    lay = lay.filter(ImageFilter.GaussianBlur(p.m(0.05)))
    p.rgb.paste(Image.new('RGB', p.rgb.size, col), (0, 0), lay)


RED = (150, 30, 26)


def r_fighter(tile=1024):
    p = Paint('R_Fighter', tile)
    s, W, TL = p.s, p.s['wing'], p.s['tail']
    p.coat((92, 97, 104), (138, 145, 150), lambda z: 0.02 if z > -3 else 0.16, 0.03)
    splinter(p, [(66, 71, 79)], (TOP,), 4, 30)
    mottle(p, (70, 75, 84), (PORT, STBD), 7, (-6.0, 5.5, -0.2, 0.75))
    for t in (TOP, BOT):
        p.poly(t, [(-1.2, 7.4), (1.2, 7.4), (1.2, 5.55), (-1.2, 5.55)], RED)
        p.poly(t, [(-1.2, 5.55), (1.2, 5.55), (1.2, 5.45), (-1.2, 5.45)], (224, 220, 212))
        for sg in (1, -1):
            p.poly(t, p.span(W, sg, 6.35, 7.1, 0) + list(reversed(p.span(W, sg, 6.35, 7.1, 1))), RED)
            p.poly(t, p.span(W, sg, 6.25, 6.35, 0, 4) + list(reversed(p.span(W, sg, 6.25, 6.35, 1, 4))), (224, 220, 212))
            p.chevron(t, (sg * 4.75, pchip(W, 4.75)[0] * 0.5 + pchip(W, 4.75)[1] * 0.5), 0.80)
    for t in (PORT, STBD):
        p.poly(t, [(7.4, 1), (5.55, 1), (5.55, -1), (7.4, -1)], RED)
        p.poly(t, [(5.55, 1), (5.45, 1), (5.45, -1), (5.55, -1)], (224, 220, 212))
        p.poly(t, [(-3.55, 1.5), (-4.05, 1.5), (-4.05, -1.4), (-3.55, -1.4)], RED)
        p.chevron(t, (-2.55, 0.14), 0.50)
        p.poly(t, [(-4.8, 1.80), (-7.3, 1.80), (-7.3, 2.75), (-4.8, 2.75)], RED)
        p.text(t, '17', (-0.95, 0.12), 0.62, (226, 222, 214), font=FONTN)
    p.wing_skin(W, (1.2, 2.3, 3.0, 3.9, 5.2, 6.2), (0.15, 0.42), ((1.3, 3.7, 0.80), (3.9, 6.2, 0.77)))
    p.wing_skin(TL, (0.9, 1.7, 2.4), (0.30,), ((0.5, 2.7, 0.64),))
    p.fin_skin(s['fin'], 0.64, (1.2, 1.75, 2.2))
    fr = (6.0, 5.2, 4.4, 3.65, 2.8, 1.75, 0.95, 0.1, -0.9, -1.8, -2.8, -3.4, -4.3, -5.2, -6.0)
    p.fus_side(fr, (0.55, 0.05, -0.45))
    p.fus_top(fr[:5] + fr[9:])
    p.fus_top(fr, t=BOT)
    for sg in (1, -1):
        p.hatch(TOP, (sg * 2.65, 1.7), 1.05, 0.62, tone=6)
        p.hatch(TOP, (sg * 1.75, 0.7), 0.40, 0.40, tone=-6)
        p.ring(TOP, (sg * 1.4, 1.3), 0.085); p.disc(TOP, (sg * 1.4, 1.3), 0.066, (210, 170, 60))
        p.hatch(BOT, (sg * 1.9, 1.4), 0.9, 0.7)
        p.streak(TOP, (sg * 2.3, 2.6), 1.5, 0.12, 0.3, 90, 12)
    for t in (PORT, STBD):
        p.hatch(t, (4.9, -0.28), 0.85, 0.40, tone=7)
        p.hatch(t, (2.6, 0.25), 0.40, 0.40, tone=-6)
        p.streak(t, (3.9, 0.16), 3.8, 0.10, 0.42, 190, 60)
    p.edge_wear(W, 0.14)
    p.edge_wear(TL, 0.10)
    return p.finish(chips=0.70, grime=0.62, fade=0.10)


def r_interceptor(tile=1024):
    p = Paint('R_Interceptor', tile)
    s, W = p.s, p.s['wing']
    p.coat((118, 30, 27), (58, 61, 67), lambda z: -0.05, 0.04)
    mottle(p, (74, 20, 20), (TOP,), 5, (-7, 7, -4.6, 5), 190, 0.12, 0.34)
    mottle(p, (74, 20, 20), (PORT, STBD), 6, (-5, 5, 0.12, 3.2), 110, 0.10, 0.26)
    for t in (TOP, BOT):
        for sg in (1, -1):
            # chequered tips
            for i in range(4):
                for j in range(5):
                    a, b = 6.35 + i * 0.30, 6.35 + (i + 1) * 0.30
                    if b > 7.6:
                        b = 7.6
                    f0, f1 = j / 5, (j + 1) / 5
                    c = (222, 218, 210) if (i + j) % 2 else (24, 22, 24)
                    p.poly(t, [p.wing_pt(W, sg * a, f0), p.wing_pt(W, sg * b, f0), p.wing_pt(W, sg * b, f1), p.wing_pt(W, sg * a, f1)], c)
            p.chevron(t, (sg * 4.6, pchip(W, 4.6)[0] * 0.5 + pchip(W, 4.6)[1] * 0.5), 0.74)
    for t in (PORT, STBD):
        p.chevron(t, (-1.55, 0.18), 0.46)
        p.poly(t, [(-2.2, 2.35), (-5.2, 2.35), (-5.2, 2.72), (-2.2, 2.72)], (222, 218, 210))
        p.text(t, '04', (-3.65, 1.72), 0.62, (222, 218, 210), font=FONTN)
    p.wing_skin(W, (1.4, 2.4, 3.4, 4.6, 5.8), (0.18, 0.46), ((1.1, 3.4, 0.84), (3.7, 6.2, 0.78)))
    p.fin_skin(s['fin'], 0.68, (1.4, 2.1, 2.7))
    fr = (4.4, 3.6, 2.7, 1.8, 0.9, 0.0, -0.9, -1.8, -2.7, -3.6)
    p.fus_side(fr, (0.52, 0.0, -0.5))
    p.fus_top(fr[:2] + fr[5:])
    p.fus_top(fr, t=BOT)
    for sg in (1, -1):
        p.hatch(TOP, (sg * 1.6, 0.6), 0.44, 0.66, tone=7)
        p.hatch(TOP, (sg * 2.6, -1.3), 0.36, 0.40, tone=-6)
        p.ring(TOP, (sg * 1.5, -0.8), 0.085); p.disc(TOP, (sg * 1.5, -0.8), 0.066, (210, 170, 60))
        p.hatch(BOT, (sg * 2.0, -0.6), 0.7, 0.8)
    for t in (PORT, STBD):
        p.hatch(t, (3.2, 0.0), 0.6, 0.42, tone=7)
        p.hatch(t, (-2.8, 0.2), 0.50, 0.46, tone=-6)
        p.streak(t, (-2.6, 0.1), 1.5, 0.9, 1.1, 130, 30)
    p.edge_wear(W, 0.15)
    return p.finish(chips=0.85, grime=0.60, fade=0.10)


def r_bomber(tile=1024):
    p = Paint('R_Bomber', tile)
    s, W = p.s, p.s['wing']
    p.coat((70, 74, 81), (48, 51, 57), lambda z: -0.10, 0.05)
    splinter(p, [(54, 58, 65)], (TOP,), 11, 34, 1.8, 4.2)
    mottle(p, (52, 56, 63), (PORT, STBD), 9, (-8, 6, 0.0, 1.2), 150, 0.10, 0.28)
    for t in (TOP, BOT):
        for sg in (1, -1):
            p.poly(t, p.span(W, sg, 9.05, 9.75, 0, 6) + list(reversed(p.span(W, sg, 9.05, 9.75, 1, 6))), RED)
            p.chevron(t, (sg * 7.1, pchip(W, 7.1)[0] * 0.5 + pchip(W, 7.1)[1] * 0.5), 0.95)
    for t in (TOP, BOT, PORT, STBD):
        for a, b in ((-4.6, -5.2),):
            if t in (TOP, BOT):
                for sg in (1, -1):
                    p.poly(t, [(sg * 3.0, a), (sg * 4.2, a), (sg * 4.2, b), (sg * 3.0, b)], RED)
            else:
                p.poly(t, [(a, 1.0), (b, 1.0), (b, -0.6), (a, -0.6)], RED)
    for t in (PORT, STBD):
        p.text(t, '32', (-3.4, 0.30), 0.58, (222, 218, 210), font=FONTN)
        p.poly(t, [(-6.4, 1.35), (-9.0, 1.35), (-9.0, 1.72), (-6.4, 1.72)], (222, 218, 210))
        p.fin_skin(s['fins']['keys'], 0.64, (0.4, 1.0, 1.6), tiles=(t,))
        p.chevron(t, (-7.35, 0.62), 0.42)
    p.wing_skin(W, (1.4, 2.4, 4.8, 6.0, 7.4, 8.8), (0.16, 0.42), ((1.2, 2.8, 0.80), (4.5, 6.2, 0.80), (6.5, 9.9, 0.76)), rivet=0.09)
    fr = (5.2, 4.4, 3.6, 2.8, 1.9, 1.0, 0.1, -0.8, -1.7, -2.6, -3.6, -4.45, -5.35, -6.2, -7.0)
    p.fus_side(fr[1:10], (0.5, 0.0, -0.5), rivet=0.09)
    p.fus_side(fr, (0.0,), key='boom', y0=s['boom']['y'], rivet=0.09)
    p.fus_top(fr[1:3] + fr[8:10], rivet=0.09)
    p.fus_top(fr[1:10], t=BOT, rivet=0.09)
    for sg in (1, -1):
        for z in fr:
            w = section(s, z, 'boom')[0] * 0.8
            p.seam(TOP, [(sg * 3.6 - w, z), (sg * 3.6 + w, z)], step=0.09)
            p.seam(BOT, [(sg * 3.6 - w, z), (sg * 3.6 + w, z)], step=0.09)
        p.hatch(TOP, (sg * 2.3, 0.7), 0.6, 0.6, tone=6)
        p.hatch(TOP, (sg * 5.6, 0.8), 0.5, 0.5, tone=-6)
        p.streak(TOP, (sg * 3.6, 2.2), 4.0, 0.9, 1.0, 120, 40)
        p.streak(BOT, (sg * 3.6, 2.2), 4.0, 0.9, 1.0, 120, 40)
        p.line(TOP, [(sg * 0.2, -7.6), (sg * 3.3, -7.6)], 0.03, 255)
    p.edge_wear(W, 0.16)
    return p.finish(chips=0.70, grime=0.62, fade=0.08)


ALL = dict(B_Fighter=b_fighter, B_Interceptor=b_interceptor, B_Bomber=b_bomber, R_Fighter=r_fighter, R_Interceptor=r_interceptor, R_Bomber=r_bomber)
if __name__ == '__main__':
    for n in (sys.argv[1:] or ALL):
        ALL[n]()
