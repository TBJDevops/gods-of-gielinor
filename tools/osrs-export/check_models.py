"""Draws every exported unit model up close, front and back, and marks holes: spots where the nearest face is seen from
behind, so the game shows nothing there. Usage: check_models.py <npc folder> <out folder> [part of an id ...]"""
import gzip, os, struct, sys
import numpy as np
from PIL import Image, ImageDraw

SIZE = 300


def load(path):
    d = open(path, 'rb').read()
    if d[:2] == b'\x1f\x8b': d = gzip.decompress(d)
    assert d[:4] == b'GSNP', path
    _, flags, n, frames, anims = struct.unpack_from('<HHIIH', d, 4)
    o = 18
    col = np.frombuffer(d, np.uint8, n * 4, o).reshape(n, 4).copy(); o += n * 4
    layer = np.frombuffer(d, np.uint16, n * 3, o).reshape(n, 3)[:, 2]; o += n * 6
    pos = np.frombuffer(d, np.int16, frames * n * 3, o).reshape(frames, n, 3).astype(float); o += frames * n * 6
    o += frames * n * 3
    clips = {}
    for _ in range(anims):
        k = d[o]; name = d[o + 1:o + 1 + k].decode(); o += 1 + k
        first, count = struct.unpack_from('<II', d, o); o += 8 + 2 * count
        clips[name] = (first, count)
    alpha = np.frombuffer(d, np.uint8, frames * n, o).reshape(frames, n) if flags & 1 else None
    return col, layer, pos, clips, alpha


def draw(col, layer, p, yaw, pitch=0.35, size=SIZE):
    """Returns the picture and the number of hole pixels."""
    c, s = np.cos(yaw), np.sin(yaw)
    x, z = p[:, 0] * c - p[:, 2] * s, p[:, 0] * s + p[:, 2] * c
    y = p[:, 1]
    cp, sp = np.cos(pitch), np.sin(pitch)
    sy, depth = y * cp + z * sp, -y * sp + z * cp   # the viewer is on the negative side
    q = np.stack([x, sy], 1)
    lo, hi = q.min(0), q.max(0)
    k = (size - 12) / max(1, (hi - lo).max())
    q = (q - (lo + hi) / 2) * k + size / 2
    q[:, 1] = size - q[:, 1]
    zb = np.full((size, size), 1e9); owner = np.full((size, size), -1)
    zf = np.full((size, size), 1e9); img = np.full((size, size, 3), (150, 138, 112), float)
    t = q.reshape(-1, 3, 2); dz = depth.reshape(-1, 3); w = p.reshape(-1, 3, 3)
    area = (t[:, 1, 0] - t[:, 0, 0]) * (t[:, 2, 1] - t[:, 0, 1]) - (t[:, 2, 0] - t[:, 0, 0]) * (t[:, 1, 1] - t[:, 0, 1])
    nrm = np.cross(w[:, 1] - w[:, 0], w[:, 2] - w[:, 0]); nrm /= np.maximum(1e-9, np.linalg.norm(nrm, axis=1))[:, None]
    a3 = col[:, 3].reshape(-1, 3).min(1)
    for i in np.nonzero(np.abs(area) > 1e-6)[0]:
        if a3[i] < 128: continue
        v = t[i]
        x0, y0 = np.maximum(0, np.floor(v.min(0)).astype(int)); x1, y1 = np.minimum(size - 1, np.ceil(v.max(0)).astype(int))
        if x1 < x0 or y1 < y0: continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        b1 = ((gx - v[0, 0]) * (v[2, 1] - v[0, 1]) - (v[2, 0] - v[0, 0]) * (gy - v[0, 1])) / area[i]
        b2 = ((v[1, 0] - v[0, 0]) * (gy - v[0, 1]) - (gx - v[0, 0]) * (v[1, 1] - v[0, 1])) / area[i]
        inside = (b1 >= 0) & (b2 >= 0) & (b1 + b2 <= 1)
        if not inside.any(): continue
        d = dz[i, 0] + b1 * (dz[i, 1] - dz[i, 0]) + b2 * (dz[i, 2] - dz[i, 0])
        front = area[i] * FRONT > 0
        win = np.s_[y0:y1 + 1, x0:x1 + 1]
        m = inside & (d < zb[win] - (0 if front else 1.5))
        zb[win][m] = d[m]; owner[win][m] = 1 if front else 0
        if front:
            m = inside & (d < zf[win])
            zf[win][m] = d[m]
            img[win][m] = np.minimum(255, col[i * 3:i * 3 + 3, :3].mean(0) * (0.72 + 0.35 * abs(nrm[i, 1]) + 0.15 * abs(nrm[i, 0])) + 8)
    hole = (owner == 0) & (zf > zb + 12)
    img[hole] = (255, 0, 255)
    return Image.fromarray(img.astype(np.uint8)), int(hole.sum()), int((owner >= 0).sum())


FRONT = 1
if __name__ == '__main__':
    folder, out, want = sys.argv[1], sys.argv[2], sys.argv[3:]
    os.makedirs(out, exist_ok=True)
    files = sorted(f for f in os.listdir(folder) if f.startswith('model.unit.') and f.endswith('.gnpc') and (not want or any(w in f for w in want)))
    cells, report = [], []
    for f in files:
        col, layer, pos, clips, alpha = load(os.path.join(folder, f))
        first = clips.get('idle', (0, 1))[0]
        if alpha is not None: col[:, 3] = alpha[first]
        pics, holes = [], 0.0
        for yaw in (0.45, np.pi + 0.45):
            im, h, total = draw(col, layer, pos[first], yaw)
            pics.append(im); holes = max(holes, h / max(1, total))
        name = f[len('model.unit.'):-5]
        cell = Image.new('RGB', (SIZE * 2, SIZE + 18), (30, 28, 24))
        cell.paste(pics[0], (0, 18)); cell.paste(pics[1], (SIZE, 18))
        ImageDraw.Draw(cell).text((4, 3), f'{name}  holes {holes:.1%}', fill=(255, 230, 120))
        cells.append(cell); report.append((holes, name))
    for page in range(0, len(cells), 15):
        part = cells[page:page + 15]
        sheet = Image.new('RGB', (3 * SIZE * 2, 5 * (SIZE + 18)), (30, 28, 24))
        for i, cell in enumerate(part): sheet.paste(cell, (i % 3 * SIZE * 2, i // 3 * (SIZE + 18)))
        sheet.save(os.path.join(out, f'models_{page // 15:02}.png'))
    for h, name in sorted(report, reverse=True)[:60]: print(f'{h:6.1%}  {name}')
