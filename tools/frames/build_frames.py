"""Draws the avatar borders (our own art) as PNGs: shapes with a height, lit like metal. Usage: build_frames.py OUT [SHEET]
The avatar's picture fills -1..1; the border lies on its edge and its ornaments reach out to 1.333 (so a PNG is 4/3 of the avatar)."""
import struct, sys, zlib
from pathlib import Path
import numpy as np

N, OUT, REACH = 1024, 512, 4 / 3
ax = (np.arange(N) + 0.5) / N * 2 * REACH - REACH
X, Y = np.meshgrid(ax, -ax)  # y up
PX = 2 * REACH / N


def png(path, rgba):
    a = (np.clip(rgba, 0, 1) * 255 + 0.5).astype(np.uint8)
    raw = b''.join(b'\0' + row.tobytes() for row in a)
    chunk = lambda t, d: struct.pack('>I', len(d)) + t + d + struct.pack('>I', zlib.crc32(t + d))
    Path(path).write_bytes(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', a.shape[1], a.shape[0], 8, 6, 0, 0, 0)) + chunk(b'IDAT', zlib.compress(raw, 9)) + chunk(b'IEND', b''))


def hexa(h): return np.array([int(h[i:i + 2], 16) / 255 for i in (1, 3, 5)])


def blur(a, r):
    k = max(1, int(r / PX))
    for _ in range(3):
        for axis in (0, 1):
            c = np.cumsum(np.pad(a, [(k + 1, k) if i == axis else (0, 0) for i in range(2)], mode='edge'), axis=axis)
            a = (np.take(c, range(2 * k + 1, c.shape[axis]), axis) - np.take(c, range(0, c.shape[axis] - 2 * k - 1), axis)) / (2 * k + 1)
    return a


def noise(scale, seed):
    r = np.random.default_rng(seed)
    out = np.zeros((N, N))
    amp = 1.0
    for o in range(4):
        m = int(scale * 2 ** o) + 2
        g = r.random((m + 1, m + 1))
        t = np.linspace(0, m - 1.001, N)
        i = t.astype(int); f = t - i; f = f * f * (3 - 2 * f)
        a = g[np.ix_(i, i)] * (1 - f)[None, :] + g[np.ix_(i, i + 1)] * f[None, :]
        b = g[np.ix_(i + 1, i)] * (1 - f)[None, :] + g[np.ix_(i + 1, i + 1)] * f[None, :]
        out += amp * (a * (1 - f)[:, None] + b * f[:, None]); amp *= 0.5
    return out / 1.875


# ---- shapes: distance to the edge, positive inside ----
def box(h, r=0.0, x=None, y=None):
    qx, qy = np.abs(X if x is None else x) - h + r, np.abs(Y if y is None else y) - h + r
    return r - (np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0))


def ring(outer, inner, r=0.12): return np.minimum(box(outer, r), -box(inner, max(0.0, r - (outer - inner))))
def disc(cx, cy, r): return r - np.hypot(X - cx, Y - cy)


def poly(points):
    p = np.array(points, float)
    d = np.full((N, N), 1e9); inside = np.zeros((N, N), bool)
    for (ax_, ay), (bx, by) in zip(p, np.roll(p, -1, 0)):
        ex, ey = bx - ax_, by - ay
        t = np.clip(((X - ax_) * ex + (Y - ay) * ey) / (ex * ex + ey * ey + 1e-12), 0, 1)
        d = np.minimum(d, np.hypot(X - ax_ - t * ex, Y - ay - t * ey))
        cross = (ay > Y) != (by > Y)
        with np.errstate(divide='ignore', invalid='ignore'):
            inside ^= cross & (X < (bx - ax_) * (Y - ay) / (by - ay) + ax_)
    return np.where(inside, d, -d)


def turn(points, deg):
    a = np.radians(deg); c, s = np.cos(a), np.sin(a)
    return [(x * c - y * s, x * s + y * c) for x, y in points]


def four(points, start=0): return np.max([poly(turn(points, start + 90 * k)) for k in range(4)], axis=0)
def sides(points): return np.maximum(poly(points), poly([(-x, y) for x, y in points]))
def curve(p0, p1, p2, w0, w1, n=22):
    """A tapering horn or feather along a bend."""
    t = np.linspace(0, 1, n)[:, None]
    c = (1 - t) ** 2 * np.array(p0) + 2 * t * (1 - t) * np.array(p1) + t ** 2 * np.array(p2)
    d = np.gradient(c, axis=0); d /= np.linalg.norm(d, axis=1)[:, None] + 1e-9
    nrm = np.stack([-d[:, 1], d[:, 0]], 1); w = (w0 + (w1 - w0) * t)
    return list(map(tuple, np.vstack([c + nrm * w, (c - nrm * w)[::-1]])))


class Art:
    def __init__(self): self.rgb = np.zeros((N, N, 3)); self.a = np.zeros((N, N))

    def over(self, rgb, a):
        a = np.clip(a, 0, 1); out = a + self.a * (1 - a)
        self.rgb = (rgb * a[..., None] + self.rgb * (self.a * (1 - a))[..., None]) / np.maximum(out, 1e-6)[..., None]
        self.a = out

    def shadow(self, d, r=0.03, k=0.7, dy=-0.02):
        m = blur(np.clip(d / PX + 0.5, 0, 1), r)
        m = np.roll(m, int(-dy / PX), 0)
        self.over(np.zeros((N, N, 3)), m * k)

    def glow(self, d, colour, r=0.07, k=0.9):
        self.over(np.broadcast_to(hexa(colour), (N, N, 3)), blur(np.clip(d / PX + 0.5, 0, 1), r) * k)

    def metal(self, d, colour, bevel=0.035, shine=0.7, bump=None, depth=1.0, shadow=True, line=0.012, rough=0.06, seed=1, flat=False):
        """A raised piece. bevel: how wide its sloping edge is; bump: extra height, e.g. engraving."""
        if shadow: self.shadow(d)
        self.over(np.zeros((N, N, 3)) + 0.02, (d + line) / PX + 0.5)  # dark outline
        t = np.clip(d / bevel, 0, 1)
        h = (t if flat else np.sqrt(np.clip(1 - (1 - t) ** 2, 0, 1))) * bevel * depth
        if bump is not None: h = h + bump
        h = h + noise(90, seed) * 0.0016 * (rough / 0.06)
        gy, gx = np.gradient(h, PX); gy = -gy
        nz = 1 / np.sqrt(1 + gx * gx + gy * gy); nx, ny = -gx * nz, -gy * nz
        light = np.array([-0.45, 0.65, 0.62]); light /= np.linalg.norm(light)
        dif = np.clip(nx * light[0] + ny * light[1] + nz * light[2], 0, 1)
        half = light + [0, 0, 1]; half /= np.linalg.norm(half)
        spec = np.clip(nx * half[0] + ny * half[1] + nz * half[2], 0, 1)
        c = hexa(colour) if isinstance(colour, str) else colour
        sky = 0.5 + 0.5 * np.sin(ny * 3.0 + nx * 1.2 + (X * 0.9 - Y * 0.7) * 2.2)  # what polished metal mirrors
        col = c * (0.22 + 0.95 * dif + 0.28 * sky * shine)[..., None] + (np.array([1, 0.97, 0.9]) * 0.75 + c * 0.25) * (spec ** 26 * 0.75 * shine + spec ** 90 * 0.6 * shine)[..., None]
        self.over(col, d / PX + 0.5)

    def gem(self, cx, cy, r, colour, set_='#d9a93b', sides_=8, squash=1.0):
        if set_: self.metal(disc(cx, cy, r * 1.34), set_, 0.022)
        a = np.arctan2(Y - cy, (X - cx)); d = disc(cx, cy, r); q = np.clip(np.hypot(X - cx, Y - cy) / r, 0, 1)
        c = hexa(colour)
        facet = np.floor((a / (2 * np.pi) + 0.5) * sides_ + (q > 0.55) * 0.5)
        mid = (facet + 0.5 - (q > 0.55) * 0.5) / sides_ * 2 * np.pi - np.pi
        lit = np.where(q > 0.52, 0.55 + 0.55 * np.cos(mid - 2.2), 0.95 + 0.25 * ((Y - cy) - (X - cx)) / r)
        lit = lit + np.clip(0.8 - np.hypot(X - cx - r * 0.15, Y - cy + r * 0.4) / r, 0, 1) * 0.7  # light shining through
        col = c * lit[..., None]
        col = col + np.exp(-(((X - cx + r * 0.3) ** 2 + (Y - cy - r * 0.35) ** 2) / (r * 0.16) ** 2))[..., None] * 0.95
        self.over(np.zeros((N, N, 3)) + 0.02, (d + 0.01) / PX + 0.5)
        self.over(col, d / PX + 0.5)

    def rivets(self, colour, places, r=0.026):
        for x, y in places: self.metal(disc(x, y, r), colour, r, 0.9, line=0.008)

    def done(self):
        k = N // OUT
        p = np.dstack([self.rgb * self.a[..., None], self.a]).reshape(OUT, k, OUT, k, 4).mean((1, 3))
        p[..., :3] /= np.maximum(p[..., 3:], 1e-6)
        return p


C = [(-1, 1), (1, 1), (1, -1), (-1, -1)]
def corners(r): return [(x * r, y * r) for x, y in C]
def along(at, r): return [p for t in at for p in ((t, r), (t, -r), (r, t), (-r, t))]
AROUND = np.where(np.abs(X) > np.abs(Y), Y, X)  # runs along each side
DEEP = np.maximum(np.abs(X), np.abs(Y))         # runs across it
DIAMOND = [(0, 1), (1, 0), (0, -1), (-1, 0)]
def diamond(cx, cy, w, h): return poly([(cx + x * w, cy + y * h) for x, y in DIAMOND])
def plate(s, cut, r=1.1): return np.max([poly([(sx * r, sy * r), (sx * (r - s), sy * r), (sx * (r - s), sy * (r - cut)), (sx * (r - cut), sy * (r - s)), (sx * r, sy * (r - s))]) for sx, sy in C], axis=0)


def bar(a, colour, trim=None, outer=1.06, inner=0.87, **k):
    a.metal(ring(outer, inner), colour, **{'bevel': 0.05, **k})
    if trim:
        a.metal(ring(inner + 0.03, inner - 0.012, 0.06), trim, 0.02, 0.9, shadow=False)
        a.metal(ring(outer + 0.012, outer - 0.03, 0.13), trim, 0.02, 0.9, shadow=False)


def bronze(a):
    bar(a, '#9a6230', '#6e4220'); a.rivets('#d39a5c', corners(0.965), 0.04); a.rivets('#b87a42', along([0], 0.965), 0.026)

def iron(a):
    bar(a, '#6f6a64', bump=noise(40, 3) * 0.012, shine=0.4); a.metal(plate(0.3, 0.13), '#7d7770', 0.025, 0.5, bump=noise(30, 4) * 0.008)
    a.rivets('#a8a198', corners(0.985) + along([-0.45, 0, 0.45], 0.965), 0.028)

def steel(a):
    bar(a, '#a3abb3', '#6d747b', bevel=0.09, flat=True); a.metal(plate(0.34, 0.12), '#b9c1c9', 0.035)
    a.metal(np.max([diamond(x, y, 0.07, 0.07) for x, y in corners(0.985)], axis=0), '#e2e8ee', 0.05, flat=True)
    a.metal(np.max([diamond(x, y, 0.05, 0.05) for x, y in along([0], 0.965)], axis=0), '#d0d7de', 0.04, flat=True)

def black(a):
    bar(a, '#2b2a30', '#c79a3a', shine=0.9); a.metal(plate(0.4, 0.1, 1.12), '#34333b', 0.03); a.metal(plate(0.33, 0.14, 1.085), '#c79a3a', 0.015); a.metal(plate(0.29, 0.14, 1.065), '#26252b', 0.02)
    a.metal(np.max([diamond(x, y, 0.1, 0.045) if abs(y) > abs(x) else diamond(x, y, 0.045, 0.1) for x, y in along([0], 0.965)], axis=0), '#c79a3a', 0.03, flat=True)

def mithril(a):
    bar(a, '#4d62a8', '#9fb0e0', bevel=0.09, flat=True); a.metal(four([(-1.12, 0.62), (-1.17, 1.17), (-0.62, 1.12), (-0.86, 0.86)]), '#5a70bd', 0.05, flat=True)
    for x, y in corners(1.0): a.gem(x, y, 0.06, '#8fd0ff', '#c3cdf0')
    a.metal(np.max([diamond(x, y, 0.13, 0.05) if abs(y) > abs(x) else diamond(x, y, 0.05, 0.13) for x, y in along([0], 0.97)], axis=0), '#a9b9ea', 0.05, flat=True)

def adamant(a):
    bar(a, '#3f7a4f', '#8fc49b', outer=1.08)
    a.metal(four([(-0.3, 1.02), (-0.2, 1.15), (0.2, 1.15), (0.3, 1.02), (0.2, 0.86), (-0.2, 0.86)]), '#4d9160', 0.045, flat=True)
    a.metal(four([(-1.2, 0.72), (-1.2, 1.1), (-1.1, 1.2), (-0.72, 1.2), (-0.6, 1.03), (-0.82, 0.82), (-1.03, 0.6)]), '#4d9160', 0.05, flat=True)
    for x, y in corners(1.02): a.gem(x, y, 0.075, '#36e06a', '#b8d8b0')
    a.metal(np.max([diamond(x, y, 0.1, 0.05) if abs(y) > abs(x) else diamond(x, y, 0.05, 0.1) for x, y in along([0], 1.005)], axis=0), '#bfe3c2', 0.05, flat=True)

def glyphs(seed, deep=0.965, wide=0.055, pitch=0.16):
    """Strokes like runes along the sides, as a mask."""
    r = np.random.default_rng(seed); m = np.full((N, N), -1.0)
    for x, y in along([-0.48, -0.32, -0.16, 0.16, 0.32, 0.48], deep):
        for _ in range(3):
            p = r.choice([-1, 0, 1], (2, 2)) * wide * 0.8
            if (p[0] == p[1]).all(): p[1] += wide
            m = np.maximum(m, poly(curve((x + p[0][0], y + p[0][1]), (x + p.mean(0)[0], y + p.mean(0)[1]), (x + p[1][0], y + p[1][1]), 0.009, 0.009, 4)))
    return m

def rune(a):
    bar(a, '#3f8ba3', '#a8e6f2', outer=1.08, bevel=0.03); g = glyphs(7); a.glow(g, '#5ff0ff', 0.03, 1.6); a.over(np.zeros((N, N, 3)) + hexa('#d5fbff'), g / PX + 0.5)
    a.metal(four([(-1.22, 0.66), (-1.1, 0.95), (-1.25, 1.25), (-0.95, 1.1), (-0.66, 1.22), (-0.7, 0.98), (-0.83, 0.83), (-0.98, 0.7)]), '#4fa3b8', 0.05, flat=True)
    for x, y in corners(1.0): a.gem(x, y, 0.085, '#3df0ff', '#c9f4fa')
    a.metal(four([(-0.16, 0.9), (0, 0.84), (0.16, 0.9), (0.1, 1.1), (0, 1.22), (-0.1, 1.1)]), '#5fb6cb', 0.05, flat=True)
    for x, y in along([0], 1.0): a.gem(x, y, 0.05, '#3df0ff', '#c9f4fa')

def scales():
    u, v = AROUND * 9, (DEEP - 0.86) * 13; row = np.floor(v); fu = (u + 0.5 * (row % 2)) % 1 - 0.5; fv = v - row
    return np.clip(1 - np.hypot(fu * 1.5, fv - 0.15), 0, 1) * 0.045

def dragon(a):
    for s in (1, -1):
        a.metal(sides(curve((0.78, s * 1.0), (1.12, s * 1.02), (1.27, s * 1.31), 0.085, 0.004)), '#2c2427', 0.06)
        a.metal(sides(curve((1.0, s * 0.72), (1.2, s * 0.78), (1.3, s * 0.98), 0.06, 0.004)), '#2c2427', 0.05)
    bar(a, '#a3201a', '#e0a23a', outer=1.08, bump=scales(), bevel=0.03)
    a.metal(plate(0.36, 0.16, 1.13), '#8a1712', 0.04); a.metal(plate(0.26, 0.15, 1.085), '#e0a23a', 0.02)
    for x, y in corners(1.0): a.gem(x, y, 0.06, '#ff3a20', None)
    a.metal(sides(curve((0.05, 1.03), (0.28, 1.1), (0.36, 1.29), 0.07, 0.004)), '#2c2427', 0.05)
    a.metal(poly([(-0.2, 1.0), (-0.12, 1.16), (0, 1.2), (0.12, 1.16), (0.2, 1.0), (0, 0.8)]), '#a3201a', 0.05, flat=True); a.gem(0, 1.02, 0.085, '#ffb020', '#e0a23a')
    a.over(np.zeros((N, N, 3)), diamond(0, 1.02, 0.018, 0.07) / PX + 0.5)

def shard(x, y, ang, l, w):
    p = turn([(-w, 0), (-w * 0.9, l * 0.7), (0, l), (w * 0.9, l * 0.62), (w, 0)], ang); return [(x + a_, y + b_) for a_, b_ in p]

def shards(a, colour, spots, light):
    for x, y, ang, l, w in spots:
        d = poly(shard(x, y, ang, l, w)); a.shadow(d, 0.02, 0.5)
        t = np.radians(ang); side = (X - x) * np.cos(t) + (Y - y) * np.sin(t); up = (-(X - x) * np.sin(t) + (Y - y) * np.cos(t)) / l
        face = np.where(side < -w * 0.15, 1.15, np.where(side > w * 0.45, 0.5, 0.82)) + up * 0.35
        col = hexa(colour) * face[..., None] + np.clip(up - 0.45, 0, 1)[..., None] * hexa(light) * 0.7 + (np.abs(side + w * 0.15) < 0.006)[..., None] * 0.5
        a.over(hexa(colour) * 0.18 + np.zeros((N, N, 3)), (d + 0.011) / PX + 0.5); a.over(col, (d / PX + 0.5))

def crystal(a):
    a.glow(ring(1.1, 0.85), '#7ff5e0', 0.07, 0.55); r = np.random.default_rng(4); s = []
    for k, (x, y) in enumerate(C):
        base = [45, -45, -135, 135][k]
        for d_, l, w in ((-58, 0.22, 0.045), (58, 0.22, 0.045), (-30, 0.31, 0.06), (30, 0.31, 0.06), (0, 0.42, 0.075)): s.append((x * 0.97, y * 0.97, base + d_, l, w))
    bar(a, '#5fbfb2', '#d8fff6', bevel=0.09, flat=True, bump=np.abs((AROUND * 5 + DEEP * 3) % 1 - 0.5) * 0.05)
    for x, y in along([-0.5, 0.5], 1.0): s.append((x, y, {(0, 1): 0, (0, -1): 180, (1, 0): -90, (-1, 0): 90}[(round(x) if abs(x) > 0.9 else 0, round(y) if abs(y) > 0.9 else 0)] + r.uniform(-14, 14), 0.15, 0.04))
    shards(a, '#6fdccb', s, '#eafffa')
    for x, y in corners(0.97): a.gem(x, y, 0.07, '#a8fff0', '#e6fffa')

def cracks(seed):
    n = noise(9, seed); return np.clip(1 - np.abs(n - 0.5) * 22, 0, 1)

def infernal(a):
    a.glow(ring(1.1, 0.85), '#ff5a10', 0.1, 0.85)
    rock = four([(-1.27, 1.27), (-1.05, 1.13), (-0.72, 1.2), (-0.8, 0.8), (-1.2, 0.72), (-1.13, 1.05)])
    for p in ([(-0.5, 1.05), (-0.42, 1.2), (-0.3, 1.05)], [(0.3, 1.05), (0.42, 1.2), (0.5, 1.05)], [(-0.16, 1.05), (0, 1.3), (0.16, 1.05)]): rock = np.maximum(rock, four(p))
    for d, s in ((rock, 5), (ring(1.09, 0.85), 8)):
        c = cracks(s); a.metal(d, '#3a2c2a', 0.045, 0.35, bump=noise(26, s) * 0.03 - c * 0.02)
        a.over(hexa('#ff7a1a') * (0.8 + c[..., None] * 1.2) + np.array([0, 0.25, 0]) * c[..., None], np.clip(c * 1.3, 0, 1) * np.clip(d / PX + 0.5, 0, 1) * np.clip(d / 0.02, 0, 1))
    for x, y in corners(0.98): a.gem(x, y, 0.075, '#ff8a1a', '#4a3833')

def rope(): return 0.02 * np.sin((AROUND * 11 + (DEEP - 0.965) * 5) * 2 * np.pi * 0.9)

def gilded(a):
    for s in (1, -1):
        a.metal(sides(curve((0.6, s * 1.03), (0.95, s * 1.1), (1.2, s * 1.2), 0.05, 0.012)), '#d9a93b', 0.04); a.metal(sides(curve((1.03, s * 0.6), (1.1, s * 0.95), (1.2, s * 1.2), 0.05, 0.012)), '#d9a93b', 0.04)
    bar(a, '#d9a93b', '#fff0a8', outer=1.07, bevel=0.08, bump=rope())
    for x, y in corners(1.06): a.metal(np.maximum(disc(x, y, 0.15), np.maximum(diamond(x, y, 0.23, 0.08), diamond(x, y, 0.08, 0.23))), '#e8bc4e', 0.04); a.gem(x, y, 0.08, '#e02038', '#fff0a8')
    crown = poly([(-0.26, 1.0), (-0.3, 1.24), (-0.16, 1.13), (0, 1.31), (0.16, 1.13), (0.3, 1.24), (0.26, 1.0)]); a.metal(crown, '#f0c654', 0.035)
    for x, c in ((-0.15, '#2f7dff'), (0, '#e02038'), (0.15, '#2f7dff')): a.gem(x, 1.06, 0.045, c, '#fff0a8')
    for x, y in ((0, -1.0), (1.0, 0), (-1.0, 0)): a.metal(diamond(x, y, 0.17, 0.09) if x == 0 else diamond(x, y, 0.09, 0.17), '#e8bc4e', 0.05, flat=True); a.gem(x, y, 0.045, '#2f7dff', '#fff0a8')

def flames(seed, n, l):
    r = np.random.default_rng(seed); out = []
    for k in range(n):
        t = (k + 0.5) / n * 4; side = int(t); u = (t - side) * 2 - 1; h = l * r.uniform(0.55, 1.15); b = r.uniform(-0.12, 0.12)
        out.append(turn(curve((u, 0.98), (u + b, 1.02 + h * 0.5), (u - b * 0.8, 1.02 + h), 0.062, 0.002, 14), -90 * side))
    return np.max([poly(p) for p in out], axis=0)

def dragonfire(a):
    a.glow(ring(1.14, 0.9), '#ff5a10', 0.11, 0.9)
    for s, n, l, c in ((1, 46, 0.3, '#d8330c'), (2, 40, 0.22, '#ff7a14'), (3, 34, 0.13, '#ffd23a')):
        f = flames(s, n, l); a.over(hexa(c) * np.ones((N, N, 1)), f / PX + 0.5)
    bar(a, '#5b1410', '#f0b040', bump=scales(), bevel=0.03)
    a.metal(plate(0.34, 0.15, 1.12), '#e8a838', 0.03); a.metal(plate(0.27, 0.15, 1.085), '#6b1712', 0.03)
    for x, y in corners(0.99): a.gem(x, y, 0.075, '#ff6a1a', '#ffd78a')
    for x, y in along([0], 0.97): a.gem(x, y, 0.05, '#ffb52e', '#f0b040')

def empty_shadow(a):
    w = noise(7, 11); d = box(1.12, 0.2); m = np.clip(1 - np.abs(d) / 0.22 - w * 0.75 + 0.25, 0, 1) * (d < 0.1)
    a.over(hexa('#4a1a7a') * (0.5 + w[..., None]), blur(m, 0.012) * 1.1); a.glow(ring(1.08, 0.86), '#8a3cff', 0.06, 0.6)
    bar(a, '#2a1838', '#8d62c9', outer=1.07)
    a.metal(four([(-1.29, 1.29), (-1.02, 1.12), (-0.6, 1.1), (-0.84, 0.84), (-1.1, 0.6), (-1.12, 1.02)]), '#34204a', 0.06, flat=True)
    for x, y in corners(1.0): a.gem(x, y, 0.085, '#a24cff', '#9d78d0')
    for k in range(4):
        x, y = turn([(0, 1.0)], 90 * k)[0]; a.metal(np.maximum(diamond(x, y, 0.2, 0.06), diamond(x, y, 0.06, 0.2)), '#b79be0', 0.04, flat=True); a.gem(x, y, 0.04, '#c88cff', None)

def frostbound(a):
    a.glow(ring(1.1, 0.85), '#9fe0ff', 0.08, 0.6); r = np.random.default_rng(2)
    s = [(x, 1.0, r.uniform(-8, 8), r.uniform(0.12, 0.22), 0.045) for x in np.linspace(-0.8, 0.8, 9)] + [(x, -0.98, 180 + r.uniform(-4, 4), r.uniform(0.16, 0.34), 0.05) for x in np.linspace(-0.92, 0.92, 11)]
    s += [(x * 0.98, y, (-90 if x > 0 else 90) + r.uniform(-12, 12), r.uniform(0.1, 0.2), 0.045) for x in (-1, 1) for y in (-0.6, -0.2, 0.2, 0.6)]
    for k, (x, y) in enumerate(C): s += [(x * 0.95, y * 0.95, [45, -45, -135, 135][k] + d_, l, 0.07) for d_, l in ((-32, 0.27), (32, 0.27), (0, 0.4))]
    shards(a, '#8fcdf2', s, '#ffffff'); bar(a, '#9fd0ee', '#f2fbff', bump=noise(22, 6) * 0.03, bevel=0.06)
    snow = np.minimum(box(1.09, 0.14), Y - 0.965 - 0.03 * np.sin(X * 14) - 0.02 * np.sin(X * 31)); a.metal(snow, '#f4faff', 0.05, 0.2)
    for x, y in corners(0.97): a.gem(x, y, 0.07, '#4fb4ff', '#f2fbff')

def four_diamonds(a):
    bar(a, '#b9b4cc', '#f4f1ff', bevel=0.09, flat=True); a.metal(plate(0.3, 0.1, 1.1), '#cfcadf', 0.04, flat=True)
    a.metal(np.max([diamond(x, y, 0.06, 0.06) for x, y in corners(0.99)], axis=0), '#fff6d8', 0.05, flat=True)
    for (x, y), c in zip(((0, 1), (1, 0), (0, -1), (-1, 0)), ('#d81e2c', '#49b8ff', '#8b8f98', '#8238e0')):
        a.glow(diamond(x * 1.06, y * 1.06, 0.22, 0.22), c, 0.05, 0.8); a.metal(diamond(x * 1.05, y * 1.05, 0.275, 0.275), '#e9e4f7', 0.05, flat=True)
        d = diamond(x * 1.05, y * 1.05, 0.2, 0.2); u, v = X - x * 1.05, Y - y * 1.05; inner = np.abs(u) + np.abs(v) < 0.1
        lit = np.where(inner, 1.2, np.where(v > 0, np.where(u < 0, 1.5, 0.95), np.where(u < 0, 0.7, 0.45)))
        a.over(hexa(c) * lit[..., None] + (np.exp(-((u + 0.05) ** 2 + (v - 0.05) ** 2) / 0.0006) * 0.9)[..., None], d / PX + 0.5)

def armadylean(a):
    for s in (1, -1):
        for k in range(6):
            t = k / 5; p0 = (0.98, 0.2 + 0.1 * k); p2 = (1.31 - 0.06 * abs(t - 0.6), 0.16 + 0.22 * k); a.metal(poly([(s * x, y) for x, y in curve(p0, (1.2, p0[1] - 0.06), p2, 0.065, 0.012)]), '#dfe7ee' if k % 2 else '#f4f8fb', 0.045, 0.4)
    for k in (0, 1, 2): a.metal(sides(curve((0.06, 1.02 + 0.02 * k), (0.25 + 0.09 * k, 1.05), (0.34 + 0.13 * k, 1.29 - 0.07 * k), 0.05, 0.01)), '#f4f8fb', 0.04, 0.4)
    bar(a, '#d5dde4', '#d9b04a', outer=1.07); a.metal(plate(0.34, 0.13, 1.1), '#e9eff4', 0.03); a.metal(plate(0.25, 0.13, 1.06), '#d9b04a', 0.02)
    for x, y in corners(0.98): a.gem(x, y, 0.055, '#6fb8ff', '#fff0c0')
    a.metal(poly([(-0.15, 1.08), (0, 1.2), (0.15, 1.08), (0.09, 0.9), (0, 0.8), (-0.09, 0.9)]), '#d9b04a', 0.05, flat=True); a.gem(0, 1.02, 0.065, '#6fb8ff', '#fff0c0')


ALL = [bronze, iron, steel, black, mithril, adamant, rune, dragon, crystal, infernal, gilded, dragonfire, empty_shadow, frostbound, four_diamonds, armadylean]
if __name__ == '__main__':
    out = Path(sys.argv[1]); out.mkdir(parents=True, exist_ok=True); done = []
    for f in ALL:
        a = Art(); f(a); p = a.done(); png(out / (f.__name__ + '.png'), p); done.append(p)
    if len(sys.argv) > 2:
        sheet = np.zeros((4 * 320, 4 * 320, 4)) + np.array([0.28, 0.25, 0.21, 1])
        for i, p in enumerate(done):
            k = np.linspace(0, OUT - 1, 300).astype(int); q = p[np.ix_(k, k)]; y, x = i // 4 * 320 + 10, i % 4 * 320 + 10
            s = sheet[y + 37:y + 263, x + 37:x + 263]; s[..., :3] = [0.2, 0.3, 0.45]
            s = sheet[y:y + 300, x:x + 300]; s[..., :3] = s[..., :3] * (1 - q[..., 3:]) + np.clip(q[..., :3], 0, 1) * q[..., 3:]
        png(sys.argv[2], sheet)
