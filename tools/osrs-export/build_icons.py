"""Writes the inventory pictures in icons.gatlas as transparent PNGs: build_icons.py <icons.gatlas> <output folder>.

Each picture becomes <output folder>/<key>.png, e.g. item.abyssal_whip.png and favor.coin_pouch.png (36 x 32 pixels).
"""
import struct
import sys
import zlib
from pathlib import Path


def png(width, height, rgba):
    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))

    rows = b"".join(b"\0" + rgba[y * width * 4:(y + 1) * width * 4] for y in range(height))
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b""))


def main(atlas, out):
    data = Path(atlas).read_bytes()
    magic, version, _flags, width, height, count = struct.unpack_from("<4s5H", data)
    if magic != b"GSIC" or version != 1:
        sys.exit(f"{atlas}: not an icon atlas this script knows ({magic}, version {version})")
    at, keys = 14, []
    for _ in range(count):
        size = data[at]
        keys.append(data[at + 1:at + 1 + size].decode())
        at += 1 + size
    out = Path(out)
    out.mkdir(parents=True, exist_ok=True)
    for old in out.glob("*.png"):
        old.unlink()
    step = width * height * 4
    written = 0
    for i, key in enumerate(keys):
        if "@" in key:  # the same item in a larger stack
            continue
        (out / f"{key}.png").write_bytes(png(width, height, data[at + i * step:at + (i + 1) * step]))
        written += 1
    print(f"{written} icons -> {out}")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
