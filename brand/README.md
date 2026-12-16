# Brand and press pack

Everything to show Gods of Gielinor to people. The pictures are made from the game itself by `tools/press/brand.py`, so they can be made again after the game changes.

## In this folder

| What | File | For |
|---|---|---|
| Logo | `logo.png`, `logo-small.png` | Gold letters, a gem per god; our own drawing (`tools/press/logo.py`). See-through background. Use on dark pictures |
| Icon | `icon.png` (512), `icon-1024.png`, `icon.ico` | Program, website, app icon |
| Key art | `key-art-1920x1080.jpg`, `hero.jpg` (without logo) | Headline picture |
| Trailer | `trailer.mp4` | 1080p; website, Discord, YouTube |
| Gods | `gods/*.png`, `art/*.jpg` | Emblems, and a scene of each god |
| Boards | `boards/*.jpg` | All 13 |
| Units | `units/*.png` | 50 cut-outs, see-through |
| Real play | `play/*.jpg` | Screenshots with the interface |
| Discord | `discord/` | Server icon, banner, invite picture, welcome picture, emoji |
| Social | `social/` | X header, YouTube banner, share picture, square and story |

Texts: [discord-setup.md](discord-setup.md) and [marketing.md](marketing.md).

## Name

**Gods of Gielinor.** In full the first time, "the game" after that. A season goes after a colon: "Gods of Gielinor: Nightfall".

**Line:** Pick a god. Raise an army. Outlast seven rivals.

**In one sentence:** A free auto battler for eight players, set in Old School RuneScape's Gielinor, in your browser or on Windows.

## Colours

| Name | Code | Use |
|---|---|---|
| Night | `#0e0b08` | Backgrounds |
| Earth | `#1c1711` | Second background |
| Stone | `#3e3529` | Panels and buttons |
| Edge | `#7a6a50` | Thin frames |
| Gold | `#ff981f` | Headings |
| Yellow | `#ffe030` | The one thing to click, names |
| Text | `#ddd3c2` | Running text |
| Wax red | `#6d1206` with edge `#d79a35` | Only the big play button |

| God | Code |
|---|---|
| Saradomin | `#5596ff` |
| Zamorak | `#f04632` |
| Bandos | `#c4aa46` |
| Armadyl | `#78d2eb` |
| Zaros | `#b269ff` |

## Type

Headings and buttons: the game's Quill font (`release/site/fonts/quill.ttf` after a build of the website), with a hard black shadow of one or two pixels, never blurred. Use it at 17, 34 or 51 px where you can, so its pixels stay square. Running text: Segoe UI or the system font. Never whole paragraphs in Quill.

## How to write

Like a friend who plays: short, dry, a little funny, never shouting. Say what happens in the game and leave out words like "epic" and "immersive". Gods and bosses may be joked about; players may not.

## Do and don't

- Do show real pictures of the game. Don't show anything the game can't do.
- Do put the logo on dark, calm parts of a picture. Don't cover faces, tilt it, or change its colours.
- Do say it is a **free fan game**. Don't sell anything, take donations for it or run ads: the permission is for a game without money in it.
- Don't compare it with other auto battlers by name.

## Disclaimer

Use it under every public page, video and store text:

> Gods of Gielinor is not affiliated with, endorsed by or sponsored by Jagex Limited. RuneScape and Old School RuneScape are trademarks or registered trademarks of Jagex Limited in the United Kingdom and/or other countries.

It is also in `website/index.html`, `discord-setup.md`, the game (`MenuScreen.Credit`), `client/Assets/WebGLTemplates/Gielinor/index.html` and `deploy/friends/How to join.txt`. Change all of them together.

## Making the pictures again

```powershell
client\Builds\Windows\GodsOfGielinor.exe -autoplay -autoplay-press "$PWD\tools\press\shots.txt" -autoplay-out C:\temp\press
python tools/press/logo.py            # only after changing the logo: logo and icon here and in the game
python tools/press/brand.py C:\temp\press
python tools/site/build.py --pictures
```

The trailer: see the top of `tools/press/trailer.py`.
