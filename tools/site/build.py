"""Puts the website together, ready for any web host (docs/16-browser.md):
     python tools/site/build.py            -> release/site, with the browser game from client/Builds/Web in play/
     python tools/site/build.py --pictures -> first makes website/img again from brand/
   Links come from deploy/release.json: server, downloads (shown when installer is true), discord. The old release/site is replaced."""
import json, os, shutil, sys
from PIL import Image

root = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
site, out = os.path.join(root, 'website'), os.path.join(root, 'release', 'site')
GODS = {
    'saradomin': ('85 150 255', 'Order, wisdom and a well placed bolt of lightning. His followers heal, shield and strike back.', 'in every fight, lightning strikes the healthiest enemy for a share of its health.'),
    'zamorak': ('240 70 50', 'Strength through chaos. The more that die, the faster his demons swing.', 'the whole team attacks faster for every enemy that dies.'),
    'bandos': ('196 170 70', 'War for the joy of war. Goblins, orks and giants who stand in front and stay there.', 'the front row starts every fight behind a shield.'),
    'armadyl': ('120 210 235', 'Justice from above. Winged hunters who keep their distance and never stop shooting.', 'the first attack against each of your units misses.'),
    'zaros': ('178 105 255', 'The empty lord, forgotten on purpose. His servants freeze, bleed and refuse to stay dead.', 'the first of your units to die rises again as a shade.'),
}


def load(name):
    with open(os.path.join(root, 'data', name), encoding='utf-8') as f:
        return json.load(f)


def content():
    """What the site shows of the game's data, so that the two never differ."""
    gods = []
    for g, (color, text, power) in GODS.items():
        units = [{'id': u['id'], 'name': u['name'], 'cost': u['cost']} for u in load(f'units/{g}.json')['units']]
        gods.append({'id': g, 'name': g.capitalize(), 'color': color, 'text': text, 'power': power, 'units': units})
    boards = [{'id': b['id'], 'name': b['name'], 'price': b.get('price') if b.get('source') != 'campaign' else None} for b in load('boards.json')['boards']]
    with open(os.path.join(site, 'content.js'), 'w', encoding='utf-8', newline='\n') as f:
        f.write('// Made by tools/site/build.py from /data.\nwindow.CONTENT = ' + json.dumps({'gods': gods, 'boards': boards}, ensure_ascii=False, indent=1) + ';\n')


def picture(source, name, width, **kw):
    im = Image.open(os.path.join(root, source))
    im = im.convert('RGB' if name.endswith('.jpg') else 'RGBA')
    if im.width > width: im = im.resize((width, round(im.height * width / im.width)), Image.LANCZOS)
    to = os.path.join(site, 'img', name)
    os.makedirs(os.path.dirname(to), exist_ok=True)
    im.save(to, quality=kw.get('quality', 84), **({'optimize': True, 'progressive': True} if name.endswith('.jpg') else {}))


def pictures():
    picture('brand/logo.png', 'logo.png', 900)
    picture('brand/icon.png', 'icon.png', 256)
    picture('brand/social/share-1200x630.jpg', 'share.jpg', 1200)
    picture('brand/hero.jpg', 'hero.jpg', 2560, quality=82)
    for folder, kind, width in (('art', 'jpg', 1920), ('boards', 'jpg', 1000), ('gods', 'webp', 160), ('units', 'webp', 340), ('play', 'jpg', 1600)):
        for f in os.listdir(os.path.join(root, 'brand', folder)):
            if f.endswith(('.png', '.jpg')): picture(f'brand/{folder}/{f}', f'{folder}/{os.path.splitext(f)[0]}.{kind}', width)
    picture('brand/key-art-1920x1080.jpg', 'key.jpg', 1600)


if '--pictures' in sys.argv: pictures()
content()
if os.path.exists(os.path.join(out, 'content.js')): shutil.rmtree(out)  # the last one this script made
shutil.copytree(site, out)
# Not in the repository: the game's font and the trailer. Without them the site uses Georgia, and the film doesn't start.
for source, to in (('client/Assets/Game/Resources/Osrs/osrs_q8.ttf', 'fonts/quill.ttf'), ('brand/trailer.mp4', 'trailer.mp4')):
    if os.path.exists(os.path.join(root, source)):
        os.makedirs(os.path.dirname(os.path.join(out, to)), exist_ok=True)
        shutil.copyfile(os.path.join(root, source), os.path.join(out, to))
with open(os.path.join(root, 'deploy', 'release.json'), encoding='utf-8') as f:
    links = json.load(f)
server, downloads = links.get('server', ''), links.get('installer') and links.get('downloads', '')
links = {'server': '' if '127.0.0.1' in server else server, 'play': 'play/', 'windows': downloads + 'GodsOfGielinorSetup.exe' if downloads else '', 'discord': links.get('discord', '')}
with open(os.path.join(out, 'config.js'), 'w', encoding='utf-8', newline='\n') as f:
    f.write('window.SITE = ' + json.dumps(links) + ';\n')
web = os.path.join(root, 'client', 'Builds', 'Web')
ready = os.path.exists(os.path.join(web, 'StreamingAssets', 'start.pack'))  # the last thing WebBuild writes
if ready: shutil.copytree(web, os.path.join(out, 'play'))
files = [os.path.join(d, f) for d, _, fs in os.walk(out) for f in fs]
print(f'{out}: {len(files)} files, {sum(map(os.path.getsize, files)) >> 20} MB, largest {max(map(os.path.getsize, files)) >> 20} MB', '' if ready else '(without the browser game: build it first)')
