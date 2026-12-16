"""Draws the logo "Gods of Gielinor". The letters are our own shapes, cut like a chisel would and lit from above.
   python tools/press/logo.py            the chosen one into brand/ and the game
   python tools/press/logo.py <folder>   all versions, to choose from"""
import math, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

SS = 2  # drawn larger, then made smaller

# ---------------- letters: polygons in a box 100 high; y points down ----------------

def stem(x, w=24, f=7):
    return [(x - f, 0), (x + w + f, 0), (x + w, 15), (x + w, 85), (x + w + f, 100), (x - f, 100), (x, 85), (x, 15)]

def ring(w, t=24, cut=26):
    out = [(w / 2, -5), (w - cut + 8, 4), (w, cut), (w, 100 - cut), (w - cut + 8, 96), (w / 2, 105), (cut - 8, 96), (0, 100 - cut), (0, cut), (cut - 8, 4)]
    k = t * 0.86
    inn = [(w / 2, k), (w - t - 5, k + 9), (w - t, k + 20), (w - t, 80 - k), (w - t - 5, 91 - k), (w / 2, 100 - k), (t + 5, 91 - k), (t, 80 - k), (t, k + 20), (t + 5, k + 9)]
    return out, inn

# letter: (width, [(polygon, filled?)...])
def glyph(c):
    if c == 'I': return 38, [(stem(7), 1)]
    if c == 'L': return 72, [(stem(7), 1), ([(20, 80), (52, 80), (68, 62), (72, 100), (20, 100)], 1)]
    if c in 'EF':
        p = [(stem(7), 1), ([(20, 0), (70, 0), (67, 36), (54, 20), (20, 20)], 1), ([(20, 40), (44, 40), (56, 30), (56, 70), (44, 60), (20, 60)], 1)]
        if c == 'E': p.append(([(20, 80), (54, 80), (69, 63), (73, 100), (20, 100)], 1))
        return (74 if c == 'E' else 70), p
    if c == 'N': return 92, [(stem(7, 22), 1), (stem(63, 22), 1), ([(0, 0), (30, 0), (85, 88), (85, 106), (62, 100), (14, 24)], 1)]
    if c == 'O':
        o, i = ring(88)
        return 88, [(o, 1), (i, 0)]
    if c == 'D': return 86, [([(0, 0), (54, 0), (76, 12), (86, 32), (86, 68), (76, 88), (54, 100), (0, 100), (7, 85), (7, 15)], 1), ([(31, 20), (48, 20), (58, 27), (62, 38), (62, 62), (58, 73), (48, 80), (31, 80)], 0)]
    if c == 'G':
        o, i = ring(88)
        return 90, [(o, 1), (i, 0), ([(60, 30), (100, 24), (100, 50), (60, 50)], 0), ([(44, 48), (94, 48), (88, 60), (88, 86), (64, 94), (64, 66), (52, 64)], 1)]
    if c == 'R': return 88, [(stem(7), 1), ([(20, 0), (56, 0), (76, 9), (82, 24), (82, 36), (75, 50), (58, 60), (20, 60)], 1), ([(31, 18), (50, 18), (58, 24), (58, 35), (50, 42), (31, 42)], 0), ([(36, 54), (60, 54), (78, 84), (92, 100), (60, 102)], 1)]
    if c == 'S': return 72, [([(70, 0), (70, 34), (60, 20), (34, 18), (25, 25), (28, 34), (62, 48), (72, 62), (70, 82), (54, 100), (14, 101), (0, 104), (0, 64), (12, 80), (38, 83), (47, 76), (44, 66), (10, 52), (1, 38), (3, 16), (20, 0), (52, -2)], 1)]
    return 40, []

def text(canvas, s, x, y, h, gap=9, scale=None):
    """Draws a word into a mask. scale: a factor for the height of each letter (the first and last can be bigger)."""
    for n, c in enumerate(s):
        k = h / 100 * (scale[n] if scale else 1)
        w, parts = glyph(c)
        yy = y - (h / 100 * ((scale[n] if scale else 1) - 1) * 100) * 0.5
        m = Image.new('L', canvas.size, 0)
        d = ImageDraw.Draw(m)
        for poly, fill in parts: d.polygon([((x + px * k) * SS, (yy + py * k) * SS) for px, py in poly], fill=255 if fill else 0)
        canvas.paste(255, (0, 0), m)
        x += (w + gap) * k
    return x

def width(s, h, gap=9, scale=None):
    return sum((glyph(c)[0] + gap) * h / 100 * (scale[n] if scale else 1) for n, c in enumerate(s)) - gap * h / 100

# ---------------- metal ----------------

def distance(mask, r, beyond=False):
    """Distance to the edge, up to r. beyond: whether the picture goes on outside its border."""
    on = np.asarray(mask) > 127
    H, W = on.shape
    big = float(r + 1)
    run = np.zeros((H, W), np.float32); back = np.zeros((H, W), np.float32)
    c = np.full(H, big if beyond else 0, np.float32); e = c.copy()
    out = big * big if beyond else 0
    for x in range(W):
        c = np.where(on[:, x], np.minimum(c + 1, big), 0); run[:, x] = c
        e = np.where(on[:, W - 1 - x], np.minimum(e + 1, big), 0); back[:, W - 1 - x] = e
    row = np.minimum(run, back) ** 2
    best = row.copy()
    for dy in range(1, r + 1):
        s = np.full_like(row, out); s[dy:] = row[:-dy]; best = np.minimum(best, s + dy * dy)
        s = np.full_like(row, out); s[:-dy] = row[dy:]; best = np.minimum(best, s + dy * dy)
    return np.sqrt(best)

GOLD = [(0, (58, 24, 6)), (.25, (138, 66, 12)), (.48, (226, 138, 26)), (.68, (255, 196, 64)), (.86, (255, 234, 140)), (1, (255, 253, 226))]
STEEL = [(0, (28, 32, 40)), (.3, (78, 88, 102)), (.55, (140, 152, 168)), (.8, (206, 216, 226)), (1, (255, 255, 255))]
STONE = [(0, (24, 20, 16)), (.35, (66, 58, 48)), (.6, (108, 97, 82)), (.85, (160, 147, 126)), (1, (206, 194, 170))]

def ramp(stops, v):
    xs = [s[0] for s in stops]
    return np.stack([np.interp(v, xs, [s[1][i] for s in stops]) for i in range(3)], -1)

def blur(a, s):
    r = max(1, int(s * 2.5))
    k = np.exp(-np.arange(-r, r + 1) ** 2 / (2 * s * s)); k /= k.sum()
    for ax in (0, 1): a = sum(np.roll(a, i - r, ax) * w for i, w in enumerate(k))
    return a

def metal(mask, depth, stops, flat=None, grain=0.05, soft=1.2, seed=3):
    """depth: how far the cut goes in from the edge. flat: where it ends in a level top (None = a ridge)."""
    r = int(depth * SS)
    d = distance(mask, r)
    if flat: d = np.minimum(d, flat * SS)
    h = blur(d, soft * SS)
    gy, gx = np.gradient(h)
    nz = 0.75
    l = np.sqrt(gx * gx + gy * gy + nz * nz)
    nx, ny = -gx / l, -gy / l
    light = np.clip(0.5 + (-0.34 * nx - 0.62 * ny) * 0.95 + (nz / l - 0.72) * 0.35, 0, 1)
    H, W = light.shape
    rows = np.where((np.asarray(mask) > 127).any(1))[0]
    t = np.clip((np.arange(H) - rows[0]) / max(1, rows[-1] - rows[0]), 0, 1)[:, None]
    light = light + 0.12 - 0.26 * t
    g = np.random.default_rng(seed)
    n = np.asarray(Image.fromarray((g.random((H // 5 + 1, W // 5 + 1)) * 255).astype(np.uint8)).resize((W, H), Image.BICUBIC)) / 255 - .5
    im = Image.fromarray(np.clip(ramp(stops, np.clip(light + n * grain * 2, 0, 1)), 0, 255).astype(np.uint8)).convert('RGBA')
    im.putalpha(mask)
    return im

def grow(mask, px):
    """Wider by px, with round corners."""
    inv = Image.eval(mask, lambda v: 255 - v)
    d = distance(inv, int(px * SS) + 2, True)
    return Image.fromarray(np.clip((px * SS - d) * 255 + 128, 0, 255).astype(np.uint8)) if px else mask

def solid(mask, colour):
    im = Image.new('RGBA', mask.size, colour + (255,)); im.putalpha(mask); return im

def stack(im, mask, stops, depth, dark=7, rim=None, shadow=10, **kw):
    """Shadow, rim, dark edge and the metal itself."""
    outer = grow(mask, dark + (rim or 0) + (4 if rim else 0))
    sh = Image.new('L', mask.size, 0); sh.paste(outer, (0, int(shadow * SS)))
    sh = sh.filter(ImageFilter.GaussianBlur(shadow * SS * 0.6))
    im.alpha_composite(solid(Image.eval(sh, lambda v: int(v * 0.75)), (0, 0, 0)))
    if rim:
        im.alpha_composite(solid(outer, (14, 8, 4)))
        im.alpha_composite(metal(grow(mask, dark + rim), rim, STONE, flat=rim * .5, grain=0.14))
    im.alpha_composite(solid(grow(mask, dark), (26, 12, 4)))
    im.alpha_composite(metal(mask, depth, stops, **kw))

# ---------------- gems and sword ----------------

GEMS = [('saradomin', (58, 120, 255)), ('zamorak', (226, 34, 24)), ('bandos', (104, 150, 48)), ('armadyl', (214, 230, 244)), ('zaros', (150, 60, 226))]

def poly(size, pts):
    m = Image.new('L', size, 0); ImageDraw.Draw(m).polygon([(x * SS, y * SS) for x, y in pts], fill=255); return m

def hexa(cx, cy, r, squash=1): return [(cx + r * math.sin(math.radians(60 * i)), cy - r * squash * math.cos(math.radians(60 * i))) for i in range(6)]

def gem(im, cx, cy, r, colour):
    """A cut stone in a gold setting, in the shape of a hex of the board."""
    ring_ = poly(im.size, hexa(cx, cy, r))
    im.alpha_composite(solid(grow(ring_, r * .09), (26, 12, 4)))
    im.alpha_composite(metal(ring_, r * .2, GOLD, flat=r * .12))
    im.alpha_composite(solid(poly(im.size, hexa(cx, cy, r * .76)), (20, 10, 6)))
    o, i = hexa(cx, cy, r * .7), hexa(cx, cy, r * .36)
    d = Image.new('RGBA', im.size, (0, 0, 0, 0)); dr = ImageDraw.Draw(d)
    for n, k in enumerate((1.35, .62, .42, .5, .8, 1.75)):
        a, b = o[n], o[(n + 1) % 6]; c, e = i[(n + 1) % 6], i[n]
        dr.polygon([(x * SS, y * SS) for x, y in (a, b, c, e)], fill=tuple(min(255, int(v * k + max(0, k - 1) * 60)) for v in colour) + (255,))
    dr.polygon([(x * SS, y * SS) for x, y in i], fill=tuple(min(255, int(v * 1.02 + 14)) for v in colour) + (255,))
    dr.polygon([(x * SS, y * SS) for x, y in (i[5], i[0], (cx + r * .02, cy - r * .1), (cx - r * .22, cy + r * .06))], fill=tuple(int(v + (255 - v) * .6) for v in colour) + (255,))
    im.alpha_composite(d)

def sword(im, cx, top, bottom, w, stone):
    """A godsword, point down."""
    L = bottom - top
    g = top + L * .25                       # where the blade starts
    blade = [(cx - w * .5, g), (cx + w * .5, g), (cx + w * .62, g + L * .1), (cx + w * .46, g + L * .2), (cx + w * .46, bottom - w * 1.3), (cx, bottom), (cx - w * .46, bottom - w * 1.3), (cx - w * .46, g + L * .2), (cx - w * .62, g + L * .1)]
    guard = [(cx - w * 2.5, g - w * .75), (cx - w * 1.5, g - w * .25), (cx - w * .5, g - w * .42), (cx, g - w * .62), (cx + w * .5, g - w * .42), (cx + w * 1.5, g - w * .25), (cx + w * 2.5, g - w * .75), (cx + w * 2.05, g + w * .4), (cx + w * .8, g + w * .42), (cx, g + w * .95), (cx - w * .8, g + w * .42), (cx - w * 2.05, g + w * .4)]
    grip = [(cx - w * .24, top + w * .5), (cx + w * .24, top + w * .5), (cx + w * .3, g), (cx - w * .3, g)]
    stack(im, poly(im.size, blade), STEEL, w * .6, dark=6, shadow=8, grain=.03)
    stack(im, poly(im.size, grip), STONE, w * .3, dark=5, shadow=0, grain=.1)
    fuller = [(cx - w * .1, g + L * .06), (cx + w * .1, g + L * .06), (cx + w * .07, bottom - w * 2.6), (cx, bottom - w * 2), (cx - w * .07, bottom - w * 2.6)]
    f = poly(im.size, fuller)
    im.alpha_composite(solid(grow(f, w * .03), (40, 44, 54)))
    im.alpha_composite(metal(f, w * .1, GOLD))
    stack(im, poly(im.size, guard), GOLD, w * .5, dark=6, shadow=6)
    gem(im, cx, top + w * .62, w * .7, stone)

def finish(im, pad=14):
    im = im.resize((im.width // SS, im.height // SS), Image.LANCZOS)
    b = im.getbbox()
    return im.crop((max(0, b[0] - pad), max(0, b[1] - pad), min(im.width, b[2] + pad), min(im.height, b[3] + pad)))

# ---------------- the versions ----------------

BIG = [1.28] + [1] * 6 + [1.28]
BLUE, RED, GREEN, WHITE, PURPLE = [g[1] for g in GEMS]

def canvas(w, h): return Image.new('RGBA', (w * SS, h * SS), (0, 0, 0, 0))

def version_a():
    """Five stones: carved gold, the gods as gems underneath."""
    W, H = 2100, 900
    im = canvas(W, H)
    m = Image.new('L', im.size, 0)
    text(m, 'GIELINOR', (W - width('GIELINOR', 270, scale=BIG)) / 2, 310, 270, scale=BIG)
    stack(im, m, GOLD, 30, dark=9, rim=9, shadow=14)
    m = Image.new('L', im.size, 0)
    a, b, g = width('GODS', 138, 22), width('OF', 138, 22), 70
    x = (W - a - b - g) / 2
    text(m, 'GODS', x, 120, 138, 22); text(m, 'OF', x + a + g, 120, 138, 22)
    stack(im, m, GOLD, 16, dark=8, shadow=8)
    for n, c in enumerate((BLUE, GREEN, PURPLE, WHITE, RED)):
        k = abs(n - 2)
        gem(im, W / 2 + (n - 2) * 168, 700 - k * 14, (88, 74, 62)[k], c)
    return finish(im)

def version_b():
    """The godsword: it stands through the middle and is the I of Gielinor. Its pommel and four more stones are the gods."""
    W, H = 2100, 1060
    im = canvas(W, H)
    h = 270
    left, right, s1, s2 = 'GIEL', 'NOR', BIG[:4], BIG[5:]
    cx = W / 2 + 40
    m = Image.new('L', im.size, 0)
    text(m, left, cx - 56 - width(left, h, scale=s1), 430, h, scale=s1); text(m, right, cx + 50, 430, h, scale=s2)
    stack(im, m, GOLD, 30, dark=9, rim=9, shadow=14)
    m = Image.new('L', im.size, 0)
    text(m, 'GODS', cx - 205 - width('GODS', 140, 20), 212, 140, 20); text(m, 'OF', cx + 205, 212, 140, 34)
    stack(im, m, GOLD, 16, dark=8, shadow=8)
    for n, c in ((-2, BLUE), (-1, GREEN), (1, WHITE), (2, RED)): gem(im, cx + n * 150, 815 - (abs(n) - 1) * 12, 62 if abs(n) == 1 else 52, c)
    sword(im, cx, 40, 990, 66, PURPLE)
    return finish(im)

def hexframe(im, c, S):
    o = poly(im.size, hexa(c[0], c[1], S * .47))
    im.alpha_composite(solid(grow(o, S * .012), (16, 8, 4)))
    im.alpha_composite(metal(o, S * .055, GOLD, flat=S * .03))
    im.alpha_composite(solid(poly(im.size, hexa(c[0], c[1], S * .4)), (18, 10, 6)))
    return poly(im.size, hexa(c[0], c[1], S * .385))

def ground(im, c, S, inside, inner, outer):
    yy, xx = np.mgrid[0:im.height, 0:im.width] / SS
    t = np.clip(np.hypot(xx - c[0], yy - c[1] + S * .06) / (S * .42), 0, 1)[..., None]
    f = Image.fromarray((np.array(inner) * (1 - t) + np.array(outer) * t).astype(np.uint8)).convert('RGBA')
    f.putalpha(inside); im.alpha_composite(f)

def crest(im, c, S):
    """A hexagon of the board, split between the five gods, with the godsword in front."""
    inside = hexframe(im, c, S)
    fields = Image.new('RGB', im.size); d = ImageDraw.Draw(fields)
    at = lambda deg: ((c[0] + S * math.sin(math.radians(deg))) * SS, (c[1] - S * math.cos(math.radians(deg))) * SS)
    mid = (c[0] * SS, c[1] * SS)
    for n, col in enumerate((PURPLE, (54, 92, 190), (150, 162, 176), (86, 112, 44), (168, 30, 22))):
        d.polygon([mid, at(72 * n - 36), at(72 * n), at(72 * n + 36)], fill=col)
    yy, xx = np.mgrid[0:im.height, 0:im.width] / SS
    rr = np.hypot(xx - c[0], yy - c[1]) / (S * .4)
    g = np.random.default_rng(5)
    n = np.asarray(Image.fromarray((g.random((im.height // 14, im.width // 14)) * 255).astype(np.uint8)).resize(im.size, Image.BICUBIC)) / 255 - .5
    f = Image.fromarray(np.clip(np.asarray(fields) * (np.clip(1.05 - rr * .75, .22, 1.1) * (1 + n * .22))[..., None], 0, 255).astype(np.uint8)).convert('RGBA')
    f.putalpha(inside); im.alpha_composite(f)
    lines = Image.new('L', im.size, 0); d = ImageDraw.Draw(lines)
    for n in range(5): d.line([mid, at(72 * n + 36)], fill=255, width=int(S * .018 * SS))
    lines = Image.composite(lines, Image.new('L', im.size, 0), inside)
    im.alpha_composite(solid(grow(lines, S * .006), (26, 12, 4)))
    im.alpha_composite(metal(lines, S * .009, GOLD))

def version_c():
    """The crest above, the name across it."""
    W, H = 2100, 1300
    im = canvas(W, H)
    crest(im, (W / 2, 520), 880)
    sword(im, W / 2, 40, 1200, 76, RED)
    m = Image.new('L', im.size, 0)
    text(m, 'GIELINOR', (W - width('GIELINOR', 270, scale=BIG)) / 2, 690, 270, scale=BIG)
    stack(im, m, GOLD, 30, dark=9, rim=9, shadow=16)
    m = Image.new('L', im.size, 0)
    text(m, 'GODS', W / 2 - 80 - width('GODS', 140, 20), 490, 140, 20); text(m, 'OF', W / 2 + 80, 490, 140, 34)
    stack(im, m, GOLD, 16, dark=8, rim=6, shadow=10)
    return finish(im)

def icon_a(S=1024):
    """The G on its own."""
    im = canvas(S, S); c = (S / 2, S / 2)
    ground(im, c, S, hexframe(im, c, S), (150, 34, 20), (34, 6, 6))
    m = Image.new('L', im.size, 0); h = S * .46
    text(m, 'G', (S - width('G', h)) / 2 - S * .005, S * .27, h)
    stack(im, m, GOLD, S * .052, dark=S * .016, shadow=S * .02)
    return finish(im, 0)

def icon_b(S=1024):
    """The godsword before the light of the Empty Lord."""
    im = canvas(S, S); c = (S / 2, S / 2)
    ground(im, c, S, hexframe(im, c, S), (170, 92, 250), (26, 8, 52))
    sword(im, S / 2, S * .05, S * .93, S * .115, RED)
    return finish(im, 0)

def icon_c(S=1024):
    im = canvas(S, S); c = (S / 2, S / 2)
    crest(im, c, S)
    sword(im, S / 2, S * .05, S * .93, S * .115, RED)
    return finish(im, 0)

CHOSEN = 'a'

def square(im, s):
    """In the middle of a square, without changing its shape."""
    k = s / max(im.size); im = im.resize((round(im.width * k), round(im.height * k)), Image.LANCZOS)
    o = Image.new('RGBA', (s, s), (0, 0, 0, 0)); o.alpha_composite(im, ((s - im.width) // 2, (s - im.height) // 2)); return o

def install():
    root = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
    logo = globals()['version_' + CHOSEN]()
    small = lambda w: logo.resize((w, round(logo.height * w / logo.width)), Image.LANCZOS)
    logo.save(os.path.join(root, 'brand/logo.png')); small(480).save(os.path.join(root, 'brand/logo-small.png'))
    small(1200).save(os.path.join(root, 'client/Assets/Game/Resources/Logo.png'))
    icon = globals()['icon_' + CHOSEN]()
    square(icon, 1024).save(os.path.join(root, 'brand/icon-1024.png')); square(icon, 512).save(os.path.join(root, 'brand/icon.png'))
    square(icon, 512).save(os.path.join(root, 'client/Assets/Game/Resources/Icon.png'))

if __name__ == '__main__':
    if len(sys.argv) < 2:
        install(); sys.exit()
    out = sys.argv[1]
    os.makedirs(out, exist_ok=True)
    for n, f, i in (('a', version_a, icon_a), ('b', version_b, icon_b), ('c', version_c, icon_c)):
        f().save(os.path.join(out, f'logo-{n}.png'))
        i().save(os.path.join(out, f'icon-{n}.png'))
