"""Render concept art for Pantheon Wars units on a local ComfyUI.

Prompts are built from docs/art/style-sheet.html (unit briefs, god palettes,
class silhouettes, kin, base style), the same way its prompt builder does, so
the style sheet stays the single source of truth.

Examples (run with any Python 3.9+, no packages needed):
  python render_concepts.py --list
  python render_concepts.py --units storm_hoplite --count 4
  python render_concepts.py --god zeus --view model
  python render_concepts.py --all --count 2
  python render_concepts.py --units storm_hoplite --view model --ref approved.png  # approved concept -> A-pose sheet for image-to-3D
  python render_concepts.py --units storm_hoplite --view multiview --ref apose_front.png  # left/back/right views for Tripo multiview
  python render_concepts.py --units storm_hoplite --dry-run                         # print prompts only

Output: <out>/<god>/<unit_id>/<view>_<model>_<seed>.png plus a .txt with the prompt.
Multiview: <out>/<god>/<unit_id>/multiview_<seed>/front.png (a copy of --ref), left.png, back.png, right.png.
Models: klein (FLUX.2 klein 4B, default; the only one that takes --ref), zimage (Z-Image Turbo), sdxl.
All three are Apache 2.0 / OpenRAIL++ and allow commercial use of outputs.
"""
import argparse, json, os, re, sys, time, urllib.parse, urllib.request, uuid

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SHEET = os.path.join(ROOT, "docs", "art", "style-sheet.html")


# ---------- style sheet parsing (JS literals -> Python) ----------

def js_str(s):
    return re.sub(r"\\(.)", r"\1", s)

STR = r"'((?:[^'\\]|\\.)*)'"

def const_block(src, name, opener, closer):
    i = src.index(f"const {name} = {opener}")
    depth, j = 0, i + len(f"const {name} = ")
    while True:
        c = src[j]
        if c == "'":
            j = re.compile(STR).match(src, j).end(); continue
        if c == opener: depth += 1
        elif c == closer:
            depth -= 1
            if depth == 0: return src[i:j + 1]
        j += 1

def rows(block):
    """Top-level [..] rows of a JS array of arrays, each as a list of strings / string lists."""
    out = []
    for m in re.finditer(r"^\s*\[(.*)\],?\s*$", block, re.M):
        line, items, j = m.group(1), [], 0
        while j < len(line):
            if line[j] == "'":
                mm = re.compile(STR).match(line, j); items.append(js_str(mm.group(1))); j = mm.end()
            elif line[j] == "[":
                k = line.index("]", j); items.append([js_str(x) for x in re.findall(STR, line[j:k])]); j = k + 1
            else:
                j += 1
        out.append(items)
    return out

def load_sheet():
    src = open(SHEET, encoding="utf-8").read()
    units = [r for r in rows(const_block(src, "U", "[", "]"))]
    heroes = rows(const_block(src, "HEROES", "[", "]"))
    for hid, name, links, cls, look, _emb in heroes:
        units.append([hid, name, "+".join(links), cls, "Hero", "Demigod hero with a laurel wreath and a cape. " + look])
    godp = {k: js_str(v) for k, v in re.findall(r"^\s*(\w+):" + STR, const_block(src, "GODP", "{", "}"), re.M)}
    clsp = {r[0]: r[2].split(".")[0].lower() for r in rows(const_block(src, "CLASSES", "[", "]"))}
    kinp = {r[0]: r[1].split(".")[0].lower() for r in rows(const_block(src, "KIN", "[", "]"))}
    kinp["Hero"] = "heroic demigod with a laurel wreath and a cape"
    base = {"person": js_str(re.search(r"const BASE = " + STR, src).group(1)),
            "creature": js_str(re.search(r"const BASE_CREATURE = " + STR, src).group(1)),
            "creatures": set(re.findall(STR, re.search(r"const CREATURES = new Set\(\[(.*?)\]\)", src).group(1)))}
    pose = {k: js_str(v) for k, v in re.findall(r"^\s*(\w+):" + STR, const_block(src, "POSE", "{", "}"), re.M)}
    neg = js_str(re.search(r"const NEG = " + STR, src).group(1))
    return units, godp, clsp, kinp, base, pose, neg

def build_prompt(unit, godp, clsp, kinp, base, pose, view, with_ref):
    uid, name, god, cls, kin, brief = unit
    creature = "Beast" in cls.split(", ") or uid in base["creatures"]
    base = base["creature" if creature else "person"]
    gs = god.split("+")
    god_p = (f"cloth in the {gs[0]} palette ({godp[gs[0]]}); armour trim in the {gs[1]} palette ({godp[gs[1]]})"
             if len(gs) > 1 else godp[god])
    # Creatures take only the Beast silhouette: other class lines (shield, robe, staff) make them stand upright.
    cls_p = (clsp["Beast"] + "; horizontal body, never standing upright on two legs, no held weapons" if creature
             else "; ".join(clsp[c] for c in cls.split(", ")))
    if with_ref:
        # Reference mode: redraw an approved concept of this unit in another view, keeping its design.
        view_p = pose[view]
        if creature and view == "model":  # "A-pose, arms away from body" stands beasts up on two legs
            view_p = ("single creature, full body, standing on all fours in a neutral stance, head forward, "
                      "front view, even flat lighting, plain light grey background, centred")
        return (f"Redraw the creature from image 1 ({name}) keeping its anatomy, number of heads and legs, design, colours, "
                f"patterns, proportions and art style exactly (colours: {god_p}). Show only one figure: {view_p}. {base}." if creature else
                f"Redraw the character from image 1 ({name}) keeping its design, armour, weapon, colours, "
                f"proportions and art style exactly (colours: {god_p}). Show only one figure: {view_p}. {base}.")
    return f"{base}. {name}: {brief} Silhouette: {cls_p}. Body: {kinp[kin]}. Colour: {god_p}. {pose[view]}."


# ---------- ComfyUI ----------

class Comfy:
    def __init__(self, url): self.url = url.rstrip("/")
    def get(self, path): return json.load(urllib.request.urlopen(self.url + path))
    def post(self, path, obj):
        req = urllib.request.Request(self.url + path, json.dumps(obj).encode(), {"Content-Type": "application/json"})
        return json.load(urllib.request.urlopen(req))
    def upload(self, path):
        boundary = uuid.uuid4().hex
        name = os.path.basename(path)
        body = (f"--{boundary}\r\nContent-Disposition: form-data; name=\"image\"; filename=\"{name}\"\r\n"
                f"Content-Type: image/png\r\n\r\n").encode() + open(path, "rb").read() + \
               f"\r\n--{boundary}\r\nContent-Disposition: form-data; name=\"overwrite\"\r\n\r\ntrue\r\n--{boundary}--\r\n".encode()
        req = urllib.request.Request(self.url + "/upload/image", body, {"Content-Type": f"multipart/form-data; boundary={boundary}"})
        return json.load(urllib.request.urlopen(req))["name"]
    def run(self, wf):
        pid = self.post("/prompt", {"prompt": wf})["prompt_id"]
        while True:
            h = self.get(f"/history/{pid}")
            if pid in h:
                st = h[pid].get("status", {})
                if st.get("status_str") == "error":
                    raise RuntimeError(json.dumps(st.get("messages"))[:1500])
                imgs = [i for o in h[pid]["outputs"].values() for i in o.get("images", [])]
                return [urllib.request.urlopen(self.url + "/view?" + urllib.parse.urlencode(
                    {"filename": i["filename"], "subfolder": i["subfolder"], "type": i["type"]})).read() for i in imgs]
            time.sleep(0.5)


def wf_klein(text, seed, w, h, refs):
    wf = {
        "unet": {"class_type": "UNETLoader", "inputs": {"unet_name": "flux-2-klein-4b.safetensors", "weight_dtype": "default"}},
        "clip": {"class_type": "CLIPLoader", "inputs": {"clip_name": "qwen_3_4b.safetensors", "type": "flux2"}},
        "vae": {"class_type": "VAELoader", "inputs": {"vae_name": "flux2-vae.safetensors"}},
        "pos0": {"class_type": "CLIPTextEncode", "inputs": {"text": text, "clip": ["clip", 0]}},
        "neg0": {"class_type": "ConditioningZeroOut", "inputs": {"conditioning": ["pos0", 0]}},
        "sampler": {"class_type": "KSamplerSelect", "inputs": {"sampler_name": "euler"}},
        "sched": {"class_type": "Flux2Scheduler", "inputs": {"steps": 4, "width": w, "height": h}},
        "latent": {"class_type": "EmptyFlux2LatentImage", "inputs": {"width": w, "height": h, "batch_size": 1}},
        "noise": {"class_type": "RandomNoise", "inputs": {"noise_seed": seed}},
        "decode": {"class_type": "VAEDecode", "inputs": {"samples": ["run", 0], "vae": ["vae", 0]}},
        "save": {"class_type": "SaveImage", "inputs": {"images": ["decode", 0], "filename_prefix": "pantheon/concept"}},
    }
    pos, neg = "pos0", "neg0"
    for i, name in enumerate(refs):
        wf[f"img{i}"] = {"class_type": "LoadImage", "inputs": {"image": name}}
        wf[f"scale{i}"] = {"class_type": "ImageScaleToTotalPixels", "inputs": {"image": [f"img{i}", 0], "upscale_method": "lanczos", "megapixels": 1.0, "resolution_steps": 1}}
        wf[f"enc{i}"] = {"class_type": "VAEEncode", "inputs": {"pixels": [f"scale{i}", 0], "vae": ["vae", 0]}}
        wf[f"pos{i+1}"] = {"class_type": "ReferenceLatent", "inputs": {"conditioning": [pos, 0], "latent": [f"enc{i}", 0]}}
        wf[f"neg{i+1}"] = {"class_type": "ReferenceLatent", "inputs": {"conditioning": [neg, 0], "latent": [f"enc{i}", 0]}}
        pos, neg = f"pos{i+1}", f"neg{i+1}"
    wf["guider"] = {"class_type": "CFGGuider", "inputs": {"model": ["unet", 0], "positive": [pos, 0], "negative": [neg, 0], "cfg": 1.0}}
    wf["run"] = {"class_type": "SamplerCustomAdvanced", "inputs": {"noise": ["noise", 0], "guider": ["guider", 0], "sampler": ["sampler", 0], "sigmas": ["sched", 0], "latent_image": ["latent", 0]}}
    return wf

def wf_zimage(text, seed, w, h, _refs):
    return {
        "unet": {"class_type": "UNETLoader", "inputs": {"unet_name": "z_image_turbo_int8_convrot.safetensors", "weight_dtype": "default"}},
        "clip": {"class_type": "CLIPLoader", "inputs": {"clip_name": "qwen_3_4b.safetensors", "type": "lumina2"}},
        "vae": {"class_type": "VAELoader", "inputs": {"vae_name": "ae.safetensors"}},
        "shift": {"class_type": "ModelSamplingAuraFlow", "inputs": {"model": ["unet", 0], "shift": 3.0}},
        "pos": {"class_type": "CLIPTextEncode", "inputs": {"text": text, "clip": ["clip", 0]}},
        "neg": {"class_type": "ConditioningZeroOut", "inputs": {"conditioning": ["pos", 0]}},
        "latent": {"class_type": "EmptySD3LatentImage", "inputs": {"width": w, "height": h, "batch_size": 1}},
        "run": {"class_type": "KSampler", "inputs": {"model": ["shift", 0], "positive": ["pos", 0], "negative": ["neg", 0], "latent_image": ["latent", 0],
                "seed": seed, "steps": 8, "cfg": 1.0, "sampler_name": "res_multistep", "scheduler": "simple", "denoise": 1.0}},
        "decode": {"class_type": "VAEDecode", "inputs": {"samples": ["run", 0], "vae": ["vae", 0]}},
        "save": {"class_type": "SaveImage", "inputs": {"images": ["decode", 0], "filename_prefix": "pantheon/concept"}},
    }

def wf_sdxl(text, seed, w, h, _refs, neg=""):
    return {
        "ckpt": {"class_type": "CheckpointLoaderSimple", "inputs": {"ckpt_name": "sd_xl_base_1.0.safetensors"}},
        "pos": {"class_type": "CLIPTextEncode", "inputs": {"text": text, "clip": ["ckpt", 1]}},
        "neg": {"class_type": "CLIPTextEncode", "inputs": {"text": neg, "clip": ["ckpt", 1]}},
        "latent": {"class_type": "EmptyLatentImage", "inputs": {"width": w, "height": h, "batch_size": 1}},
        "run": {"class_type": "KSampler", "inputs": {"model": ["ckpt", 0], "positive": ["pos", 0], "negative": ["neg", 0], "latent_image": ["latent", 0],
                "seed": seed, "steps": 30, "cfg": 6.5, "sampler_name": "dpmpp_2m", "scheduler": "karras", "denoise": 1.0}},
        "decode": {"class_type": "VAEDecode", "inputs": {"samples": ["run", 0], "vae": ["ckpt", 2]}},
        "save": {"class_type": "SaveImage", "inputs": {"images": ["decode", 0], "filename_prefix": "pantheon/concept"}},
    }

SIZES = {"concept": (1344, 768), "model": (768, 1152), "icon": (1024, 1024), "multiview": (768, 1152)}

# Views for image-to-3D multiview input (Tripo: front, left, back, right). "left" shows the character's own left side.
ANGLES = {
    "left": "seen from its left side: a strict side profile, the character's left arm and left leg nearest to the camera, its face pointing to the LEFT edge of the image",
    "back": "seen directly from behind: the back of the character faces the camera, its face is hidden",
    "right": "seen from its right side: a strict side profile, the character's right arm and right leg nearest to the camera, its face pointing to the RIGHT edge of the image",
}

def multiview_prompt(unit, base, angle, godp):
    uid, name, god, cls, _kin, _brief = unit
    god_p = "; ".join(godp[g] for g in god.split("+"))
    creature = "Beast" in cls.split(", ") or uid in base["creatures"]
    pose = "standing on all fours in exactly the same stance" if creature else "standing in exactly the same A-pose, arms away from the body"
    return (f"Show the same {'creature' if creature else 'character'} as image 1 ({name}) {ANGLES[angle]}. Keep it {pose}, with the same proportions, "
            f"design, armour, weapon, colours ({god_p}), patterns and art style; it must be the same model turned around, not a "
            f"new character. Single figure, full body, even flat lighting, plain light grey background, centred. "
            f"{base['creature' if creature else 'person']}.")
GROUPS = ["zeus", "poseidon", "hades", "ares", "neutral", "hero"]


def write_gallery(out, units):
    """index.html in <out>: one row per unit with every image rendered for it, for picking favourites."""
    import html
    parts = ["<!DOCTYPE html><meta charset=utf-8><title>Pantheon concepts</title><style>"
             "body{background:#1c1a22;color:#eee;font:14px system-ui;margin:20px}h2{margin:28px 0 6px;color:#e8c35a}"
             ".u{margin:10px 0 18px}.u b{font-size:15px}.u span{color:#999;margin-left:8px}.row{display:flex;flex-wrap:wrap;gap:8px;margin-top:6px}"
             "figure{margin:0}figure img{height:240px;border-radius:6px;display:block;background:#333}"
             "figcaption{font-size:11px;color:#aaa;margin-top:2px}</style><h1>Pantheon Wars concept renders</h1>"
             "<p>Click an image to open it full size. Copy your favourites to the project as described in docs/06.</p>"]
    for g in GROUPS:
        rows = []
        for u in units:
            if ("hero" if u[4] == "Hero" else u[2]) != g: continue
            folder = os.path.join(out, g, u[0])
            imgs = sorted(f for f in os.listdir(folder) if f.endswith(".png")) if os.path.isdir(folder) else []
            for sub in sorted(d for d in (os.listdir(folder) if os.path.isdir(folder) else []) if d.startswith("multiview_")):
                imgs += [f"{sub}/{v}.png" for v in ("front", "left", "back", "right") if os.path.exists(os.path.join(folder, sub, v + ".png"))]
            if not imgs: continue
            figs = "".join(f'<figure><a href="{g}/{u[0]}/{f}" target=_blank><img loading=lazy src="{g}/{u[0]}/{f}"></a>'
                           f"<figcaption>{html.escape(f)}</figcaption></figure>" for f in imgs)
            rows.append(f'<div class=u><b>{html.escape(u[1])}</b><span>{html.escape(u[3])} · {html.escape(u[4])} · {u[0]}</span>'
                        f"<div class=row>{figs}</div></div>")
        if rows: parts.append(f"<h2>{g.capitalize()}</h2>" + "".join(rows))
    path = os.path.join(out, "index.html")
    open(path, "w", encoding="utf-8").write("".join(parts))
    return path


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sel = ap.add_mutually_exclusive_group()
    sel.add_argument("--units", help="comma-separated unit ids")
    sel.add_argument("--god", help="zeus, poseidon, hades, ares, neutral or hero")
    sel.add_argument("--all", action="store_true")
    ap.add_argument("--list", action="store_true", help="list unit ids and exit")
    ap.add_argument("--view", choices=list(SIZES), default="concept")
    ap.add_argument("--model", choices=["klein", "zimage", "sdxl"], default="klein")
    ap.add_argument("--count", type=int, default=4, help="images per unit (different seeds)")
    ap.add_argument("--seed", type=int, default=1000, help="first seed")
    ap.add_argument("--ref", action="append", default=[], help="approved image of this unit to redraw in --view (klein only, up to 3)")
    ap.add_argument("--gallery", action="store_true", help="only rebuild <out>/index.html")
    ap.add_argument("--out", default=r"E:\AI\concepts")
    ap.add_argument("--server", default="http://127.0.0.1:8188")
    ap.add_argument("--dry-run", action="store_true")
    a = ap.parse_args()

    units, godp, clsp, kinp, base, pose, neg = load_sheet()
    if a.list:
        for u in units: print(f"{u[0]:22} {u[2]:16} {u[3]:18} {u[4]}")
        return
    if a.gallery:
        print(write_gallery(a.out, units)); return
    if a.units:
        want = a.units.split(","); pick = [u for u in units if u[0] in want]
        missing = set(want) - {u[0] for u in pick}
        if missing: sys.exit(f"unknown unit ids: {', '.join(sorted(missing))} (see --list)")
    elif a.god:
        pick = [u for u in units if (u[4] == "Hero") == (a.god == "hero") and (a.god == "hero" or u[2] == a.god)]
    elif a.all:
        pick = units
    else:
        ap.error("choose --units, --god, --all or --list")
    if a.ref and a.model != "klein": ap.error("--ref needs --model klein")
    if len(a.ref) > 3: ap.error("use at most 3 --ref images")
    if a.view == "multiview" and (len(a.ref) != 1 or not a.units or "," in a.units):
        ap.error("--view multiview needs one --units id and exactly one --ref (the approved A-pose front image)")

    comfy = Comfy(a.server)
    refs = [] if a.dry_run else [comfy.upload(r) for r in a.ref]
    w, h = SIZES[a.view]
    total, start = len(pick) * a.count, time.time()
    done = 0
    if a.view == "multiview":
        import shutil
        u = pick[0]
        folder = os.path.join(a.out, "hero" if u[4] == "Hero" else u[2], u[0])
        for s in range(a.seed, a.seed + a.count):
            sub = os.path.join(folder, f"multiview_{s}")
            if not a.dry_run:
                os.makedirs(sub, exist_ok=True); shutil.copyfile(a.ref[0], os.path.join(sub, "front.png"))
            for angle in ANGLES:
                text = multiview_prompt(u, base, angle, godp)
                if a.dry_run: print(f"== {angle}\n{text}\n"); continue
                for data in comfy.run(wf_klein(text, s, w, h, refs)):
                    open(os.path.join(sub, f"{angle}.png"), "wb").write(data)
                with open(os.path.join(sub, f"{angle}.txt"), "w", encoding="utf-8") as f:
                    f.write(text + "\nreference: " + a.ref[0] + "\n")
            if not a.dry_run: print(f"[{s - a.seed + 1}/{a.count}] {sub}  ({time.time() - start:.0f}s)", flush=True)
            if a.dry_run: break
        return
    for u in pick:
        text = build_prompt(u, godp, clsp, kinp, base, pose, a.view, bool(refs or a.ref))
        folder = os.path.join(a.out, "hero" if u[4] == "Hero" else u[2], u[0])
        if a.dry_run:
            print(f"== {u[0]}\n{text}\n"); continue
        os.makedirs(folder, exist_ok=True)
        for s in range(a.seed, a.seed + a.count):
            if a.model == "klein": wf = wf_klein(text, s, w, h, refs)
            elif a.model == "zimage": wf = wf_zimage(text, s, w, h, refs)
            else: wf = wf_sdxl(text, s, w, h, refs, neg)
            stem = os.path.join(folder, f"{a.view}_{a.model}{'_ref' if refs else ''}_{s}")
            for k, data in enumerate(comfy.run(wf)):
                open(stem + (f"_{k}" if k else "") + ".png", "wb").write(data)
            with open(stem + ".txt", "w", encoding="utf-8") as f:
                f.write(text + ("\nreferences: " + ", ".join(a.ref) if a.ref else "") + "\n")
            done += 1
            print(f"[{done}/{total}] {u[0]} seed {s}  ({time.time() - start:.0f}s)", flush=True)
    if not a.dry_run:
        print(f"done: {done} images in {a.out}; review them in {write_gallery(a.out, units)}")


if __name__ == "__main__":
    main()
