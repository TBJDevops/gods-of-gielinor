"""Cuts a gameplay video of about six minutes from a whole game that the game filmed of itself. Needs ffmpeg and numpy.
     GodsOfGielinor.exe -autoplay -autoplay-video DIR -autoplay-name NAME -autoplay-patron zamorak -autoplay-board saradomin_encampment
         -autoplay-out DIR -screen-width 1920 -screen-height 1080 -screen-fullscreen 0
     python tools/press/gameplay.py DIR [seconds]          -> DIR/gameplay.mp4
DIR has game.mp4 (the pictures), marks.txt (what happened at which picture) and sounds.txt (every sound and music track, which
are mixed again here: the game can't record its own sound while it films). The best moments are chosen from the marks: the god,
the first fights, the champion, the Grand Exchange, bosses, a look at the cards and another board, the end; the rest is shortened."""
import os, re, subprocess, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
DIR = sys.argv[1]
TARGET = float(sys.argv[2]) if len(sys.argv) > 2 else 360.0
FPS, RATE = 60, 48000
OSRS = os.path.join(ROOT, 'client/Assets/StreamingAssets/osrs')
QUILL = os.path.join(ROOT, 'client/Assets/Game/Resources/Osrs/osrs_q8.ttf')
PLAIN = os.path.join(ROOT, 'client/Assets/Game/Resources/Osrs/osrs_p12.ttf')
WORK = os.path.join(DIR, 'cut')
os.makedirs(WORK, exist_ok=True)

# ---------------- what happened ----------------
marks = []
for line in open(os.path.join(DIR, 'marks.txt'), encoding='utf8'):
    f, _, text = line.strip().partition(' ')
    if f.isdigit(): marks.append((int(f), text))
END = max(f for f, _ in marks)
sounds = []
for line in open(os.path.join(DIR, 'sounds.txt'), encoding='utf8'):
    w = line.split()
    if len(w) >= 3 and w[0].isdigit(): sounds.append((int(w[0]), w[1], w[2:]))

over = next((f for f, t in marks if t.startswith('game_over')), None)
phases = []  # (kind, round, start, end, notes)
for f, t in marks:
    if t.startswith('phase '):
        w = t.split()
        phases.append([w[1], w[2] if len(w) > 2 else '', f, None, []])
    elif phases and not t.startswith('size'):
        phases[-1][4].append((f, t))
merged = []
for p in phases:  # the Grand Exchange comes as a phase per pick: one piece
    if merged and p[0] == 'exchange' and merged[-1][0] == 'exchange' and merged[-1][1] == p[1]: merged[-1][4] += p[4]
    else: merged.append(p)
phases = [p for p in merged if over is None or p[2] < over or p[0] == 'finished']
for i, p in enumerate(phases): p[3] = phases[i + 1][2] if i + 1 < len(phases) else END
place = next((t.split()[1] for f, t in marks if t.startswith('game_over')), '0')
fight_sounds = [f for f, kind, a in sounds if kind == 'play' and len(a) >= 4 and (a[2] != '0' or a[3] != '1')]


def fight_end(a, b):
    """The last sound of a fight + a moment for the result."""
    inside = [f for f in fight_sounds if a <= f < b]
    return min(b, (inside[-1] if inside else a + 20 * FPS) + int(3.2 * FPS))


# ---------------- choosing ----------------
pieces = []  # [start, end, priority, title]
rounds = [p[1] for p in phases if p[0] == 'planning']
last_rounds = set(rounds[-3:])
seen_stage, titled = set(), set()
for kind, rnd, a, b, notes in phases:
    text = ' '.join(t for _, t in notes)
    stage = rnd.split('-')[0] if rnd else ''
    if kind == 'patron_pick':
        pieces.append([a, min(b + 60, a + 13 * FPS), 10, ('Choosing a god', a)])
    elif kind == 'planning':
        title = None
        at_of = lambda word: next((f for f, t in notes if t.startswith(word)), a)
        if 'champion' in text: title = ('A champion joins', a)
        elif 'look board' in text: title = ('Scouting a rival', at_of('look board'))
        elif 'look card' in text: title = ('Reading the cards', at_of('look card'))
        elif stage not in seen_stage: title = (f'Stage {stage}', a)
        seen_stage.add(stage)
        imp = 10 if rnd in ('1-1', '1-2') or rnd in last_rounds or 'champion' in text or 'look' in text or 'favor' in text or 'item' in text else 4
        e = min(b, a + (26 if imp == 10 else 16) * FPS)
        if title and title[1] > e - 4 * FPS: e = min(b, title[1] + 7 * FPS)
        pieces.append([a, e, imp, title])
    elif kind == 'combat':
        fight = next((t for _, t in notes if t.startswith('fight')), '')
        won = next((t for _, t in notes if t.startswith('result')), '')
        pve = 'pve=True' in fight
        boss = pve and stage >= '3'
        e = fight_end(a, b)
        imp = 10 if boss or rnd in ('1-1', '2-1') or rnd in last_rounds else 3
        title = ('Boss fight', a) if boss else (('Monsters', a) if pve and rnd == '1-1' else None)
        pieces.append([a, e, imp, title])
    elif kind in ('exchange',):
        pieces.append([a, min(b, a + 22 * FPS), 9, ('The Grand Exchange', a) if 'exchange' not in titled else None])
        titled.add('exchange')
if over is not None: pieces.append([over, END, 10, None])
pieces = [p for p in pieces if p[1] - p[0] >= FPS]


def total(ps): return sum(p[1] - p[0] for p in ps) / FPS


budget = TARGET - 6 - 6.5  # intro and end card
# Too long: the ordinary fights first lose their middle, then ordinary turns go, then ordinary fights.
for p in pieces:
    if total(pieces) <= budget: break
    if p[2] == 3 and (p[1] - p[0]) > 14 * FPS:
        p[0] = p[0] + int((p[1] - p[0]) * 0.5) - 3 * FPS
        p[1] = p[0] + 11 * FPS
for prio in (4, 3):
    plain = [p for p in pieces if p[2] == prio]
    while total(pieces) > budget and plain:
        drop = plain.pop(len(plain) // 2)  # from the middle of the game outwards
        pieces.remove(drop)
pieces.sort(key=lambda p: p[0])
for p, q in zip(pieces, pieces[1:]): p[1] = min(p[1], q[0])  # no picture twice
print(f'{len(pieces)} pieces, {total(pieces):.0f} s of play')

# ---------------- sound ----------------
_clips = {}


def clip(folder, name):
    key = folder + '/' + name
    if key not in _clips:
        path = os.path.join(OSRS, folder, name + '.ogg')
        if not os.path.exists(path): _clips[key] = None
        else:
            raw = subprocess.run(['ffmpeg', '-v', 'error', '-i', path, '-f', 'f32le', '-ac', '2', '-ar', str(RATE), '-'], capture_output=True, check=True).stdout
            _clips[key] = np.frombuffer(raw, np.float32).reshape(-1, 2)
    return _clips[key]


music_list = {}
for line in open(os.path.join(OSRS, 'audio.txt'), encoding='utf8'):
    k, _, v = line.strip().partition('=')
    if k != 'sounds': music_list[k] = v.split(',')
track_place = {t: k for k, v in music_list.items() for t in v}

# Music: what played when (the menu's tune was on before filming began).
music = [(0, 'scape_main', 0.0, 0.5)] + [(f, a[0], float(a[1]), float(a[2])) for f, k, a in sounds if k == 'music']
jingles = [(f, a[0], float(a[1])) for f, k, a in sounds if k == 'jingle']
effects = [(f, a[0], float(a[1]), float(a[2]), float(a[3])) for f, k, a in sounds if k == 'play']


def music_at(n0, n):
    """The music from sample n0 on, n samples long, crossfading at each change and stepping back for jingles."""
    out = np.zeros((n, 2), np.float32)
    fade = int(1.0 * RATE)
    for i, (f, name, at, vol) in enumerate(music):
        start = f * RATE // FPS
        stop = music[i + 1][0] * RATE // FPS + fade if i + 1 < len(music) else 1 << 62
        if stop <= n0 or start >= n0 + n: continue
        # the track, then the next of its place after two seconds, and so on
        place = track_place.get(name)
        names = music_list.get(place, [name])
        k = names.index(name) if name in names else 0
        pos, cursor, first = start - int(at * RATE), start, True
        while pos < min(stop, n0 + n):
            c = clip('music', names[k % len(names)])
            if c is None: break
            s0, s1 = max(pos, n0, start), min(pos + len(c), stop, n0 + n)
            if s1 > s0:
                seg = c[s0 - pos:s1 - pos] * vol
                t = np.arange(s0, s1)
                g = np.clip((t - start) / fade, 0, 1) * np.clip((stop - t) / fade, 0, 1)
                out[s0 - n0:s1 - n0] += seg * g[:, None].astype(np.float32)
            pos += len(c) + 2 * RATE
            k += 1
    duck = np.ones(n, np.float32)
    for f, name, vol in jingles:
        c = clip('sound', name)
        if c is None: continue
        s, e = f * RATE // FPS, f * RATE // FPS + len(c)
        s0, s1 = max(s, n0), min(e, n0 + n)
        if s1 > s0: duck[s0 - n0:s1 - n0] = 0.3
    # the volume moves, it doesn't jump
    k = int(0.4 * RATE)
    duck = np.convolve(duck, np.ones(k) / k, mode='same').astype(np.float32)
    return out * duck[:, None]


def mix(a, b):
    """The sound of frames a to b."""
    n0, n = a * RATE // FPS, (b - a) * RATE // FPS
    out = music_at(n0, n)
    for f, name, vol in jingles:
        c = clip('sound', name)
        if c is None: continue
        s = f * RATE // FPS - n0
        if s >= n or s + len(c) <= 0: continue
        seg = c[max(0, -s):min(len(c), n - s)] * vol
        out[max(0, s):max(0, s) + len(seg)] += seg
    for f, name, vol, pan, pitch in effects:
        c = clip('sound', name)
        if c is None: continue
        if pitch != 1:
            idx = np.arange(0, len(c) - 1, pitch)
            c = np.stack([np.interp(idx, np.arange(len(c)), c[:, ch]) for ch in (0, 1)], 1).astype(np.float32)
        s = f * RATE // FPS - n0
        if s >= n or s + len(c) <= 0: continue
        seg = c[max(0, -s):min(len(c), n - s)] * vol
        seg = seg * np.array([min(1, 1 - pan), min(1, 1 + pan)], np.float32)
        out[max(0, s):max(0, s) + len(seg)] += seg
    return np.tanh(out * 0.95)  # a soft limit instead of clipping


# ---------------- titles ----------------
def card(path, lines, size=(1920, 1080)):
    im = Image.new('RGBA', size)
    d = ImageDraw.Draw(im)
    d.fontmode = '1'
    for text, font, px, color, y in lines:
        f = ImageFont.truetype(font, px)
        w = d.textlength(text, font=f)
        x = (size[0] - w) // 2
        o = max(2, px // 22)
        for dx in range(-o, 2 * o + 1, o):
            for dy in range(-o, 2 * o + 1, o): d.text((x + dx, y + dy), text, (14, 11, 8), font=f)
        d.text((x, y), text, color, font=f)
    im.save(path)


def chapter(path, text):
    """A small title, low on the left, on a dark band."""
    im = Image.new('RGBA', (1920, 1080))
    band = Image.new('RGBA', (760, 92))
    bd = ImageDraw.Draw(band)
    for x in range(760): bd.line([(x, 0), (x, 92)], (12, 9, 6, int(200 * max(0, 1 - x / 760) ** 0.8)))
    im.paste(band, (0, 840), band)
    d = ImageDraw.Draw(im)
    d.fontmode = '1'
    d.rectangle([0, 840, 6, 931], (255, 196, 40, 255))
    f = ImageFont.truetype(QUILL, 58)
    for dx in (-3, 0, 3):
        for dy in (-3, 0, 3): d.text((40 + dx, 852 + dy), text, (14, 11, 8), font=f)
    d.text((40, 852), text, (255, 224, 48), font=f)
    im.save(path)


YELLOW, WHITE, GREY = (255, 224, 48), (255, 255, 255), (200, 190, 170)
logo = Image.open(os.path.join(ROOT, 'brand/logo.png')).convert('RGBA')


def with_logo(path, width, y, lines):
    card(path, lines)
    im = Image.open(path)
    l = logo.resize((width, round(logo.height * width / logo.width)), Image.LANCZOS)
    im.paste(l, ((1920 - width) // 2, y), l)
    im.save(path)


name = next((t.split()[1] for f, t in marks if t.startswith('patron ')), '')
with_logo(os.path.join(WORK, 'intro.png'), 900, 250, [('Gameplay', QUILL, 64, WHITE, 640)])
ending = {'1': 'Victory!', '2': 'Second place', '3': 'Third place'}.get(place, f'Finished {place}th' if place not in ('0', '') else '')
with_logo(os.path.join(WORK, 'end.png'), 820, 170, [
    ('Free to play, in your browser and on Windows', QUILL, 54, WHITE, 560),
    ('godsofgielinor.com', QUILL, 70, YELLOW, 650),
    ('Gods of Gielinor is not affiliated with, endorsed by or sponsored by Jagex Limited.', PLAIN, 22, GREY, 960),
    ('RuneScape and Old School RuneScape are trademarks or registered trademarks of Jagex Limited.', PLAIN, 22, GREY, 990)])

# ---------------- cutting ----------------
GAME = os.path.join(DIR, 'game.mp4')
X264 = ['-c:v', 'libx264', '-preset', 'slow', '-crf', '17', '-pix_fmt', 'yuv420p', '-r', str(FPS)]
AAC = ['-c:a', 'pcm_s16le']
parts = []


def piece(i, a, b, title, fade_in, fade_out, overlay=None, over_until=None, blur=False):
    start = 0.0
    if title: title, start = title[0], max(0.0, (title[1] - a) / FPS)
    seconds = (b - a) / FPS
    wav = os.path.join(WORK, f'{i:03}.f32')
    mix(a, b).astype(np.float32).tofile(wav)
    out = os.path.join(WORK, f'{i:03}.mkv')
    args = ['ffmpeg', '-v', 'error', '-y', '-ss', f'{a / FPS:.4f}', '-t', f'{seconds:.4f}', '-i', GAME,
            '-f', 'f32le', '-ar', str(RATE), '-ac', '2', '-i', wav]
    v = '[0:v]setpts=PTS-STARTPTS'
    if fade_in: v += ',fade=in:st=0:d=0.25'
    if fade_out: v += f',fade=out:st={seconds - 0.25:.3f}:d=0.25'
    if blur: v += f',split[s][o];[o]gblur=sigma=34,eq=brightness=-0.32:saturation=0.8,format=rgba,fade=out:st={over_until - 0.2:.2f}:d=0.9:alpha=1[bl];[s][bl]overlay'  # the menu's own logo hides behind the blur
    v += '[v0]'
    graph, last = [v], 'v0'
    img = overlay or (os.path.join(WORK, f'title{i:03}.png') if title else None)
    if title and not overlay: chapter(img, title)
    if img:
        until = over_until or start + 3.4
        args += ['-loop', '1', '-t', f'{seconds:.4f}', '-i', img]
        graph.append(f'[2:v]format=rgba,fade=in:st={start + 0.35:.2f}:d=0.35:alpha=1,fade=out:st={until:.2f}:d=0.4:alpha=1[t]')
        graph.append(f'[{last}][t]overlay=shortest=1[v1]')
        last = 'v1'
    a_f = 'afade=in:st=0:d=0.12,' if fade_in else ''
    a_f += f'afade=out:st={seconds - 0.15:.3f}:d=0.15' if fade_out else 'anull'
    graph.append(f'[1:a]{a_f}[a]')
    subprocess.run(args + ['-filter_complex', ';'.join(graph), '-map', f'[{last}]', '-map', '[a]', *X264, *AAC, '-t', f'{seconds:.4f}', out], check=True)
    os.remove(wav)
    parts.append(out)


# the intro: the menu with the logo, then on into the game
first = pieces[0][0]
menu_start = max(0, first - int(7 * FPS))
piece(0, menu_start, first, None, True, False, overlay=os.path.join(WORK, 'intro.png'), over_until=max(2.0, (first - menu_start) / FPS - 1.6), blur=True)
for i, (a, b, prio, title) in enumerate(pieces):
    prev_end = pieces[i - 1][1] if i > 0 else first
    nxt = pieces[i + 1][0] if i + 1 < len(pieces) else None
    piece(i + 1, a, b, title, abs(a - prev_end) > 2, nxt is None or abs(nxt - b) > 2)
    print(f'  {i + 1}/{len(pieces)}  {a / FPS:7.1f}-{b / FPS:7.1f}  {title[0] if title else ""}')

# the end card over a still of the last picture, with the menu's tune
end = os.path.join(WORK, 'end.mkv')
still = os.path.join(WORK, 'still.png')
subprocess.run(['ffmpeg', '-v', 'error', '-y', '-ss', f'{(END - 30) / FPS:.3f}', '-i', GAME, '-frames:v', '1', still], check=True)
tune = clip('music', 'scape_main')
seg = (tune[:int(6.5 * RATE)] * 0.5).astype(np.float32)
seg *= np.clip(np.arange(len(seg))[::-1] / (2.5 * RATE), 0, 1)[:, None].astype(np.float32)
seg *= np.clip(np.arange(len(seg)) / (0.5 * RATE), 0, 1)[:, None].astype(np.float32)
seg.tofile(os.path.join(WORK, 'end.f32'))
subprocess.run(['ffmpeg', '-v', 'error', '-y', '-loop', '1', '-t', '6.5', '-i', still, '-loop', '1', '-t', '6.5', '-i', os.path.join(WORK, 'end.png'),
                '-f', 'f32le', '-ar', str(RATE), '-ac', '2', '-i', os.path.join(WORK, 'end.f32'),
                '-filter_complex', '[0:v]gblur=sigma=14,eq=brightness=-0.22:saturation=0.8,fade=in:st=0:d=0.5[b];[1:v]format=rgba,fade=in:st=0.4:d=0.6:alpha=1[t];[b][t]overlay,fade=out:st=5.6:d=0.9[v]',
                '-map', '[v]', '-map', '2:a', *X264, *AAC, '-t', '6.5', end], check=True)
parts.append(end)

listing = os.path.join(WORK, 'parts.txt')
with open(listing, 'w') as f:
    for p in parts: f.write(f"file '{p.replace(os.sep, '/')}'\n")
out = os.path.join(DIR, 'gameplay.mp4')
subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 'concat', '-safe', '0', '-i', listing, '-c:v', 'copy',
                '-af', 'loudnorm=I=-15:TP=-1.5:LRA=11', '-c:a', 'aac', '-b:a', '192k', '-ar', str(RATE), '-movflags', '+faststart', out], check=True)
length = float(subprocess.run(['ffprobe', '-v', 'error', '-show_entries', 'format=duration', '-of', 'csv=p=0', out], capture_output=True, text=True).stdout)
print(f'{out}: {length / 60:.1f} min, {os.path.getsize(out) >> 20} MB, placed {place}')
