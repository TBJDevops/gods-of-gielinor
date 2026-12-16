"""Turns the OSRS bitmap fonts in an exported ui.gui into TrueType files (each pixel becomes a square), so Unity's
UI Toolkit and TextMesh can use them. Standard library only.

    python -I tools/osrs-export/build_fonts.py <ui.gui> <output folder>

The TTFs are cache-derived: they are generated files like the rest of the export.
One font pixel is 1/16 em, so text is sharpest at font sizes that are multiples of 16.
"""
import struct
import sys
from pathlib import Path

PX, EM = 64, 1024


def read_fonts(data):
    sprites, o = struct.unpack_from("<H", data, 8)[0], 10
    for _ in range(sprites):
        o += 1 + data[o]
        w, h = struct.unpack_from("<HH", data, o)
        o += 4 + w * h * 4
    count = struct.unpack_from("<H", data, o)[0]
    o += 2
    for _ in range(count):
        name = data[o + 1:o + 1 + data[o]].decode()
        o += 1 + data[o]
        line = data[o]
        cells = [tuple(data[o + 1 + i * 5:o + 6 + i * 5]) for i in range(256)]
        o += 1 + 256 * 5
        glyphs = []
        for adv, x, y, w, h in cells:
            glyphs.append((adv, x, y, w, h, data[o:o + w * h]))
            o += w * h
        yield name, line, glyphs


def outline(glyph, baseline):
    """Horizontal runs of set pixels, as clockwise rectangles."""
    _, gx, gy, w, h, alpha = glyph
    rects = []
    for row in range(h):
        col = 0
        while col < w:
            if alpha[row * w + col] < 128:
                col += 1
                continue
            start = col
            while col < w and alpha[row * w + col] >= 128:
                col += 1
            top = (baseline - gy - row) * PX
            rects.append(((gx + start) * PX, top - PX, (gx + col) * PX, top))
    return rects


def glyf(rects):
    if not rects:
        return b""
    box = (min(r[0] for r in rects), min(r[1] for r in rects), max(r[2] for r in rects), max(r[3] for r in rects))
    out = struct.pack(">hhhhh", len(rects), *box)
    out += b"".join(struct.pack(">H", i * 4 + 3) for i in range(len(rects))) + struct.pack(">H", 0)
    pts = [p for l, b, r, t in rects for p in ((l, b), (l, t), (r, t), (r, b))]
    out += b"\x01" * len(pts)
    for axis in (0, 1):
        last = 0
        for p in pts:
            out += struct.pack(">h", p[axis] - last)
            last = p[axis]
    return out + b"\0" * (-len(out) % 4)


def checksum(b):
    b += b"\0" * (-len(b) % 4)
    return sum(struct.unpack(f">{len(b) // 4}I", b)) & 0xFFFFFFFF


def build(name, line, glyphs):
    a = glyphs[ord("A")]
    baseline = a[2] + a[4]
    chars = []  # (unicode, glyph)
    for code, g in enumerate(glyphs):
        if code < 32 or g[0] == 0:
            continue
        try:
            chars.append((ord(bytes([code]).decode("cp1252")), g))
        except UnicodeDecodeError:
            pass
    chars.sort()
    outlines = [b""] + [glyf(outline(g, baseline)) for _, g in chars]
    metrics = [(8 * PX, 0)] + [(g[0] * PX, g[1] * PX if g[3] else 0) for _, g in chars]
    offsets, pos = [0], 0
    for g in outlines:
        pos += len(g)
        offsets.append(pos)
    ascent = baseline * PX
    descent = -max(2, max((g[2] + g[4] for _, g in chars)) - baseline) * PX
    counts = [len(g) and struct.unpack(">h", g[:2])[0] for g in outlines]

    segs = [(u, u, i + 1 - u) for i, (u, _) in enumerate(chars)] + [(0xFFFF, 0xFFFF, 1)]
    n = len(segs)
    sr = 2 ** (n.bit_length() - 1) * 2
    sub = struct.pack(">HHHHHHH", 4, 16 + 8 * n, 0, n * 2, sr, n.bit_length() - 1, n * 2 - sr)
    sub += b"".join(struct.pack(">H", s[1]) for s in segs) + b"\0\0" + b"".join(struct.pack(">H", s[0]) for s in segs)
    sub += b"".join(struct.pack(">H", s[2] & 0xFFFF) for s in segs) + b"\0\0" * n

    family = "OSRS " + name
    names = [(1, family), (2, "Regular"), (3, family), (4, family), (5, "1.0"), (6, family.replace(" ", "").replace(".", ""))]
    strings, records = b"", b""
    for i, s in names:
        e = s.encode("utf-16-be")
        records += struct.pack(">HHHHHH", 3, 1, 0x409, i, len(e), len(strings))
        strings += e
    tables = {
        b"OS/2": struct.pack(">HhHHHhhhhhhhhhhh10s4I4sHHHhhhHH2I2hHHH", 4, 8 * PX, 400, 5, 0, 650, 600, 0, 75, 650, 600, 0, 350, 50, 250, 0,
                             b"\0" * 10, 1, 0, 0, 0, b"OSRS", 0x40, chars[0][0], chars[-1][0], ascent, descent, 0, ascent, -descent, 1, 0,
                             5 * PX, a[4] * PX, 0, 32, 1),
        b"cmap": struct.pack(">HHHHI", 0, 1, 3, 1, 12) + sub,
        b"glyf": b"".join(outlines),
        b"head": struct.pack(">IIIIHHQQhhhhHHhhh", 0x10000, 0x10000, 0, 0x5F0F3CF5, 0x0B, EM, 0, 0, 0, descent, 20 * PX, ascent, 0, 8, 2, 1, 0),
        b"hhea": struct.pack(">IhhhHhhhhhhhhhhhH", 0x10000, ascent, descent, 0, max(m[0] for m in metrics), 0, 0, 20 * PX, 1, 0, 0, 0, 0, 0, 0, 0, len(metrics)),
        b"hmtx": b"".join(struct.pack(">Hh", *m) for m in metrics),
        b"loca": struct.pack(f">{len(offsets)}I", *offsets),
        b"maxp": struct.pack(">IHHHHHHHHHHHHHH", 0x10000, len(outlines), max(counts) * 4, max(counts), 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0),
        b"name": struct.pack(">HHH", 0, len(names), 6 + 12 * len(names)) + records + strings,
        b"post": struct.pack(">IIhhIIIII", 0x30000, 0, -PX, PX, 0, 0, 0, 0, 0),
    }
    n = len(tables)
    sr = 2 ** (n.bit_length() - 1) * 16
    head = struct.pack(">IHHHH", 0x10000, n, sr, n.bit_length() - 1, n * 16 - sr)
    pos, body = 12 + 16 * n, b""
    for tag, t in sorted(tables.items()):
        head += struct.pack(">4sIII", tag, checksum(t), pos + len(body), len(t))
        body += t + b"\0" * (-len(t) % 4)
    font = bytearray(head + body)
    at = font.index(struct.pack(">I", 0x5F0F3CF5)) - 4
    struct.pack_into(">I", font, at, (0xB1B0AFBA - checksum(bytes(font))) & 0xFFFFFFFF)
    return bytes(font)


out = Path(sys.argv[2])
out.mkdir(parents=True, exist_ok=True)
for font_id, line_height, cells in read_fonts(Path(sys.argv[1]).read_bytes()):
    path = out / ("osrs_" + font_id.split(".")[-1] + ".ttf")
    path.write_bytes(build(font_id, line_height, cells))
    print(path, "line", line_height)
