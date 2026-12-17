# Browser version, phones and the website

The same game as on Windows, built by Unity for the web. Accounts, friends and games are shared: a player on a phone and one on Windows meet in the same match.

## What it needs

- A browser with WebGL 2: current Chrome, Edge, Firefox, and Safari from version 15.
- About 30 MB to start. Models and music come when they are first needed, about 120 MB if somebody sees and hears everything. The browser keeps them.
- On a phone the game wants to lie on its side, and says so. The first touch switches to full screen where the browser allows it. iPhones don't: there a tip tells to add the page to the home screen.

## How it differs

| | Windows | Browser |
|---|---|---|
| Files | `StreamingAssets` next to the game | `start.pack` unpacked into memory, the rest one by one (`State/Files.cs`, `Plugins/WebGL/files.jslib`) |
| Animations | all pictures | every second one, shown twice as long |
| Sound | Ogg | AAC, which every browser and iPhone plays |
| Quality at first | High | Medium; Low on phones |
| Size of the interface at first | 100% | 130% on phones and tablets |
| Chat | Enter | Enter; on phones a Send button, because Enter there only puts the keyboard away |
| Settings | | no window size; no list of keys on phones |
| Mouse wheel, right click | | Two fingers zoom; holding a finger on a unit, trait or item for half a second is a right click |
| Saves | a folder of the user | the browser's storage for that page. Clearing it removes chapters left halfway; stars and rewards are with the account on the server |

Rules, protocol and single-player are the same code. A browser can't open a plain TCP port, and doesn't need to: everything is https and WebSockets already.

## Building it

Needs Unity's *Web Build Support* module and `ffmpeg` on the PATH (for the sounds). About 15 minutes.

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.3.8f1\Editor\Unity.exe" -batchmode -quit -projectPath client -buildTarget WebGL -executeMethod Pantheon.Client.EditorTools.WebBuild.Build -logFile client\Logs\web.log
python tools/site/build.py        # puts website and game together in release/site
```

`deploy/release.json` must have the right `server` **before** the build: the address is inside the game.

The page around the game is `client/Assets/WebGLTemplates/Gielinor`. On `localhost` it takes the game's arguments after the question mark: `?-autoplay&-autoplay-rounds&4`.

## Putting it online

`release/site` is a plain folder of files: the website, and the game in `play/`. Any static host does. Recommended: **Cloudflare Pages**, which is free and doesn't charge for traffic. Its limits (25 MB a file, 20,000 files) are far away: the largest file has 13 MB.

1. Make a Cloudflare account. **Workers & Pages → Create → Pages → Upload assets**, give it a name, and drop the folder `release\site`. You get an address like `https://name.pages.dev`.
2. Own domain: **Custom domains** there. The game server then lives on a subdomain, like `play-server.example.com`, and the website on `example.com`.
3. Tell the platform which page may talk to it: in Railway set `Platform__WebOrigins__0` to the website's address, without a slash at the end. With two addresses (`www` and without) also `Platform__WebOrigins__1`. Without this the browser version says that the server can't be reached.
4. Every new version: a tag makes GitHub build and upload both (doc 15). By hand: build both, upload again. Files have names made from their content, so nobody gets a mix of old and new. Release the Windows version and the server at the same moment if the protocol changed.

Not on Railway: traffic costs money there, and 30 MB for each new visitor adds up.

## The website

`website/` is plain HTML, CSS and one script, without a framework or anything from other servers. It sets no cookies.

- **Links** (server, Windows download, Discord) come from `deploy/release.json`. Whatever is empty there hides its buttons.
- **Gods, units and boards** come from `/data` at every `tools/site/build.py`.
- **Players online** and the **top 10** come from the platform: `GET /v1/info` and `GET /v1/top`. If it can't be reached, the page leaves them out.
- **News:** copy an `<article class="news">` in `index.html`.
- **Pictures:** `tools/site/build.py --pictures` makes them from `brand/`.
- `privacy.html` says what the server keeps. Change it whenever that changes.
- `_headers` is read by Cloudflare Pages: safety headers and how long browsers may keep files.

## Tested

On 2026-12-16 in Chromium on the development PC, also at the sizes of a phone and a tablet: loading, the login screen, registering by touch with the phone's text field, staying signed in after a reload, friends, chat, a party and its match against a local platform, matches against bots, sound. **Not tested: a real phone or tablet, Safari and Firefox.** Try these first, above all memory (older iPhones close a page that needs too much) and typing with the on-screen keyboard.

If phones run out of memory: fewer frames (`WebBuild.Thin`), smaller ground textures for the web, and a limit on kept models in `OsrsFiles`.
