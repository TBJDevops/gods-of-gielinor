"""Cuts the trailer brand/trailer.mp4 from pictures that the game takes of itself. Needs ffmpeg.
     GodsOfGielinor.exe -autoplay -autoplay-press tools/press/film.txt -autoplay-out GODS
     GodsOfGielinor.exe -autoplay -autoplay-rounds 27 -autoplay-film 3 -autoplay-board infernal_temple,lumbridge_castle -autoplay-out FIGHTS      (any number of these)
     python tools/press/trailer.py GODS FIGHTS/fight_4-2@3 FIGHTS/fight_5-1@2 ...        (@ = the second of the film to start at; another @zoom shows the middle only)"""
import os, subprocess, sys
from PIL import Image, ImageDraw, ImageFont, ImageFilter

root = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
gods, fights = sys.argv[1], [(a.split('@') + ['0', ''])[:3] for a in sys.argv[2:]]
work = os.path.join(gods, 'cut')
os.makedirs(work, exist_ok=True)
QUILL = os.path.join(root, 'client/Assets/Game/Resources/Osrs/osrs_q8.ttf')
MUSIC = os.path.join(root, 'client/Assets/StreamingAssets/osrs/music')


def words(name, lines, y, size=68, logo=False):
    """Text on nothing, as large as the film."""
    im = Image.new('RGBA', (1920, 1080))
    d = ImageDraw.Draw(im)
    d.fontmode = '1'
    f = ImageFont.truetype(QUILL, size)
    if logo:
        l = Image.open(os.path.join(root, 'brand/logo.png')).convert('RGBA')
        l = l.resize((780, round(l.height * 780 / l.width)), Image.LANCZOS)
        im.paste(l, (570, 24), l)
    for i, (text, color) in enumerate(lines):
        w = d.textlength(text, font=f)
        x, at = (1920 - w) // 2, y + i * round(size * 1.25)
        for dx in range(-4, 9, 4):
            for dy in range(-4, 9, 4): d.text((x + dx, at + dy), text, (14, 11, 8), font=f)
        d.text((x, at), text, color, font=f)
    im.save(os.path.join(work, name + '.png'))


FPS = 60  # like AutoPilot.Film
YELLOW, WHITE = (255, 224, 48), (255, 255, 255)
FULL, ZOOM = 'scale=1920:1080', 'crop=1140:641:380:205,scale=1920:1080:flags=lanczos'
shots = [(os.path.join(gods, 'intro'), 0, 5.0, 'intro', FULL)]
words('intro', [], 0, logo=True)
for g, text, color in (('saradomin', 'Saradomin', (110, 165, 255)), ('zamorak', 'Zamorak', (255, 84, 60)), ('bandos', 'Bandos', (216, 190, 90)), ('armadyl', 'Armadyl', (140, 222, 245)), ('zaros', 'Zaros', (190, 125, 255))):
    words(g, [(text, color)], 900, 102)
    shots.append((os.path.join(gods, g), 0.6, 1.7, g, FULL))
texts = ['Raise an army.', 'Take a champion.', 'Place them well.', 'Outlast seven rivals.']
for i, (folder, at, zoom) in enumerate(fights):
    words(f'fight{i}', [(texts[i % len(texts)], WHITE)] if i < len(texts) else [], 700, 85)
    shots.append((folder, float(at), 4.2, f'fight{i}', ZOOM if zoom == 'zoom' else FULL))
words('end', [('Free. In your browser and on Windows.', WHITE)], 930, 68, logo=True)

args, graph, total = [], [], 0.0
for i, (folder, at, seconds, name, view) in enumerate(shots):
    args += ['-framerate', str(FPS), '-start_number', str(round(at * FPS)), '-t', str(seconds), '-i', os.path.join(folder, '%04d.jpg'), '-framerate', str(FPS), '-loop', '1', '-t', str(seconds), '-i', os.path.join(work, name + '.png')]
    graph.append(f'[{2 * i}]{view},setsar=1,trim=duration={seconds}[v{i}];[{2 * i + 1}]format=rgba,fade=in:st=0.15:d=0.25:alpha=1,fade=out:st={seconds - 0.35}:d=0.25:alpha=1[t{i}];[v{i}][t{i}]overlay=shortest=1,fps={FPS},format=yuv420p[s{i}]')
    total += seconds
n = len(shots)
args += ['-framerate', str(FPS), '-loop', '1', '-t', '4', '-i', os.path.join(root, 'brand/hero.jpg'), '-framerate', str(FPS), '-loop', '1', '-t', '4', '-i', os.path.join(work, 'end.png'), '-i', os.path.join(MUSIC, 'scape_main.ogg')]
graph.append(f'[{2 * n}]scale=1920:1080,setsar=1,eq=brightness=-0.12[v{n}];[v{n}][{2 * n + 1}]overlay=shortest=1,fps={FPS},format=yuv420p,fade=out:st=3.2:d=0.8[s{n}]')
total += 4
graph.append(''.join(f'[s{i}]' for i in range(n + 1)) + f'concat=n={n + 1}:v=1[v]')
graph.append(f'[{2 * n + 2}:a]atrim=0:{total},loudnorm=I=-16:TP=-1.5,afade=out:st={total - 2.5}:d=2.5[a]')
out = os.path.join(root, 'brand/trailer.new.mp4')
subprocess.run(['ffmpeg', '-v', 'error', '-y', *args, '-filter_complex', ';'.join(graph), '-map', '[v]', '-map', '[a]', '-c:v', 'libx264', '-preset', 'slow', '-crf', '26', '-c:a', 'aac', '-b:a', '160k', '-ar', '48000', '-t', str(total), '-movflags', '+faststart', out], check=True)
try:
    os.replace(out, out.replace('.new', ''))
    out = out.replace('.new', '')
except PermissionError:
    print('trailer.mp4 is open in another program: the new one stays beside it')
print(f'{out}: {total:.0f} s, {os.path.getsize(out) >> 20} MB')
