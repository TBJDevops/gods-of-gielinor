"""Makes the logo, icon, banners and Discord pictures in brand/ from the pictures of AutoPilot.Press.
   python tools/press/brand.py <folder with the pictures>"""
import os, sys, math
from PIL import Image, ImageDraw, ImageFont, ImageFilter, ImageChops, ImageEnhance

src = sys.argv[1]
root = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
out = os.path.join(root, 'brand')
GOLD, YELLOW, DARK = (255, 152, 31), (255, 224, 48), (28, 23, 17)


def save(im, name, **kw):
    p = os.path.join(out, name)
    os.makedirs(os.path.dirname(p), exist_ok=True)
    im.save(p, **kw)
    return im


def fit(im, w, h, cx=0.5, cy=0.5):
    s = max(w / im.width, h / im.height)
    im = im.resize((round(im.width * s), round(im.height * s)), Image.LANCZOS)
    x, y = int((im.width - w) * cx), int((im.height - h) * cy)
    return im.crop((x, y, x + w, y + h))


def glow(base, im, at, radius=40, colour=(0, 0, 0), strength=1.0):
    a = Image.new('L', base.size, 0)
    a.paste(im.getchannel('A'), at)
    a = a.filter(ImageFilter.GaussianBlur(radius)).point(lambda v: min(255, int(v * 1.6 * strength)))
    base.paste(Image.new('RGB', base.size, colour), (0, 0), a)
    base.paste(im, at, im)


def hexagon(size, inset):
    c, r = size / 2, size / 2 - inset
    return [(c + r * math.sin(math.radians(60 * i)), c - r * math.cos(math.radians(60 * i))) for i in range(6)]


def emblem(size, unit, zoom, cx, cy, inner, outer):
    """A unit's head in the board's hexagon."""
    S = 1024
    im = Image.new('RGBA', (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    d.polygon(hexagon(S, 6), fill=(20, 12, 5, 255))
    d.polygon(hexagon(S, 22), fill=(255, 196, 60, 255))
    d.polygon(hexagon(S, 50), fill=(176, 92, 14, 255))
    d.polygon(hexagon(S, 66), fill=(30, 18, 8, 255))
    ground = Image.new('RGB', (S, S))
    g = ground.load()
    for y in range(0, S, 4):
        for x in range(0, S, 4):
            t = min(1, math.hypot(x - S / 2, y - S * 0.42) / (S * 0.52))
            c = tuple(int(a + (b - a) * t) for a, b in zip(inner, outer))
            for j in range(4):
                for i in range(4): g[x + i, y + j] = c
    m = Image.new('L', (S, S), 0)
    ImageDraw.Draw(m).polygon(hexagon(S, 78), fill=255)
    im.paste(ground, (0, 0), m)
    u = Image.open(os.path.join(src, f'cut_{unit}.png')).convert('RGBA')
    u = u.crop(u.getbbox())
    w = int(S * zoom)
    u = u.resize((w, int(u.height * w / u.width)), Image.LANCZOS)
    layer = Image.new('RGBA', (S, S), (0, 0, 0, 0))
    layer.alpha_composite(u, (max(0, int(S / 2 - cx * u.width)), max(0, int(S / 2 - cy * u.height))), (max(0, int(cx * u.width - S / 2)), max(0, int(cy * u.height - S / 2))))
    a = ImageChops.multiply(layer.getchannel('A'), m)
    shade = a.filter(ImageFilter.GaussianBlur(18)).point(lambda v: int(v * 0.8))
    im.paste(Image.new('RGBA', (S, S), (0, 0, 0, 255)), (0, 0), ImageChops.multiply(shade, m))
    im.paste(layer, (0, 0), a)
    return im.resize((size, size), Image.LANCZOS)


def art(name):
    return Image.open(os.path.join(src, name + '.png')).convert('RGB')


def darken(im, top=0.0, bottom=0.0, sides=0.0):
    w, h = im.size
    m = Image.new('L', (64, 64))
    p = m.load()
    for y in range(64):
        for x in range(64):
            ty, tx = y / 63, abs(x / 31.5 - 1)
            v = max(top * max(0, 1 - ty * 2), bottom * max(0, ty * 2 - 1), sides * max(0, tx * 1.5 - 0.5))
            p[x, y] = int(255 * min(1, v))
    im.paste(Image.new('RGB', im.size, (12, 9, 6)), (0, 0), m.resize((w, h), Image.BICUBIC))
    return im


def banner(name, w, h, share, pic='key', cy=0.75, at=0.07, quality=92, strip=None, left=None):
    im = darken(fit(art(pic), w, h, 0.5, cy), top=0.5, bottom=0.45, sides=0.4)
    l = big.resize((int(w * share), int(big.height * w * share / big.width)), Image.LANCZOS)
    glow(im, l, (int(w * left) if left else (w - l.width) // 2, (h - l.height) // 2 if left else int(h * at)), radius=max(8, w // 60))
    if strip:
        d = ImageDraw.Draw(im)
        f = ImageFont.truetype('C:/Windows/Fonts/georgiab.ttf', int(h * 0.045))
        tw = d.textlength(strip, font=f)
        d.text(((w - tw) / 2 + 2, h * 0.9 + 2), strip, (0, 0, 0), font=f)
        d.text(((w - tw) / 2, h * 0.9), strip, YELLOW, font=f)
    return save(im, name, quality=quality)


big = Image.open(os.path.join(out, 'logo.png')).convert('RGBA')  # from logo.py; run that first

icon = Image.open(os.path.join(out, 'icon-1024.png')).convert('RGBA')
icon.resize((256, 256), Image.LANCZOS).save(os.path.join(out, 'icon.ico'), sizes=[(s, s) for s in (16, 24, 32, 48, 64, 128, 256)])
# Discord cuts server pictures round: the hexagon fits into the circle, on nothing.
sq = Image.new('RGBA', (512, 512), (0, 0, 0, 0))
sq.alpha_composite(icon.resize((500, 500), Image.LANCZOS), (6, 6))
save(sq, 'discord/server-icon.png')

gods = {  # unit, zoom, centre of the face, inner and outer colour
    'saradomin': ('commander_zilyana', 1.5, 0.43, 0.17, (120, 160, 235), (20, 32, 90)),
    'zamorak': ('kril_tsutsaroth', 1.5, 0.42, 0.35, (190, 60, 30), (50, 6, 6)),
    'bandos': ('general_graardor', 1.35, 0.5, 0.2, (170, 140, 70), (50, 38, 14)),
    'armadyl': ('kreearra', 1.5, 0.47, 0.17, (170, 190, 205), (44, 56, 72)),
    'zaros': ('nex', 1.9, 0.46, 0.14, (150, 80, 200), (34, 10, 58)),
}
for n, g in gods.items():
    e = emblem(512, *g)
    save(e, f'gods/{n}.png')
    save(e.resize((128, 128), Image.LANCZOS), f'discord/emoji/{n}.png')

save(fit(art('key'), 2560, 1440), 'hero.jpg', quality=88) # no logo: for the website
banner('key-art-1920x1080.jpg', 1920, 1080, 0.43, at=0.04)
banner('discord/server-banner-960x540.png', 960, 540, 0.44, at=0.04)
banner('discord/invite-splash-1920x1080.jpg', 1920, 1080, 0.43, at=0.04)
banner('social/share-1200x630.jpg', 1200, 630, 0.42, at=0.04, strip='Pick a god. Raise an army. Outlast seven rivals.')
banner('social/x-header-1500x500.jpg', 1500, 500, 0.32, 'side', cy=0.72, left=0.04)
banner('social/youtube-2560x1440.jpg', 2560, 1440, 0.22, 'side', cy=0.6, left=0.2)
banner('social/square-1080.jpg', 1080, 1080, 0.82, at=0.07)
banner('social/story-1080x1920.jpg', 1080, 1920, 0.86, at=0.1)
banner('discord/welcome-1200x400.png', 1200, 400, 0.32, 'side', cy=0.72, left=0.04)
for g in ('saradomin', 'zamorak', 'bandos', 'armadyl', 'zaros'):
    save(fit(art(g), 1920, 1080), f'art/{g}.jpg', quality=90)
for f in sorted(os.listdir(src)):
    if f.startswith('board_'): save(fit(art(f[:-4]), 1600, 900), f'boards/{f[6:-4]}.jpg', quality=86)
    if f.startswith('cut_'):
        c = Image.open(os.path.join(src, f)).convert('RGBA')
        save(c.crop(c.getbbox()), f'units/{f[4:]}')

# The launcher and the page around the browser version.
os.makedirs(os.path.join(root, 'launcher/art'), exist_ok=True)
Image.open(os.path.join(out, 'icon.png')).save(os.path.join(root, 'launcher/art/icon.ico'), sizes=[(s, s) for s in (16, 24, 32, 48, 64, 128, 256)])
im = darken(fit(art('side'), 1140, 495, 0.5, 0.72), top=0.3, sides=0.3)
l = big.resize((370, int(big.height * 370 / big.width)), Image.LANCZOS)
glow(im, l, (50, 90), radius=16)
im.save(os.path.join(root, 'launcher/art/splash.png'))
web = os.path.join(root, 'client/Assets/WebGLTemplates/Gielinor')
Image.open(os.path.join(out, 'icon.png')).save(os.path.join(web, 'icon.png'))
big.resize((1120, int(big.height * 1120 / big.width)), Image.LANCZOS).save(os.path.join(web, 'logo.png'))
darken(fit(art('key'), 1280, 720, 0.5, 0.7), top=0.3, sides=0.3).save(os.path.join(web, 'splash.jpg'), quality=82)
