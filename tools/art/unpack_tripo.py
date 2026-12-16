"""Unpack Tripo FBX export zips into the Unity art folders.

Looks for <unit_id>.zip (or "<unit_id> (1).zip" etc.) in art-staging/tripo/<unit_id>/,
art-staging/tripo/incoming/ and the user's Downloads folder. Each zip holds
tripo_convert_<guid>.fbx and <name>.fbm/<name>_basecolor.jpg; they are copied to
client/Assets/Art/Units/<god>/<unit_id>/<unit_id>.fbx and <unit_id>_basecolor.<ext>.
The unit -> god folder mapping comes from art-staging/tripo/tripo_ids.txt.

Then run the Unity batch method Pantheon.Client.EditorTools.UnitArtImporter.Run.

    python -I tools/art/unpack_tripo.py            # unpack everything found
    python -I tools/art/unpack_tripo.py --force    # overwrite units already in Unity
"""
import os
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
STAGING = ROOT / "art-staging" / "tripo"
UNITS = ROOT / "client" / "Assets" / "Art" / "Units"


def find_zip(unit: str):
    dirs = [STAGING / unit, STAGING / "incoming", Path.home() / "Downloads"]
    hits = []
    for d in dirs:
        if d.is_dir():
            hits += [p for p in d.glob(f"{unit}*.zip")
                     if p.stem == unit or p.stem.startswith(unit + " (")]
    return max(hits, key=lambda p: p.stat().st_mtime) if hits else None


def main():
    force = "--force" in sys.argv
    done, missing, skipped = [], [], []
    for line in (STAGING / "tripo_ids.txt").read_text().splitlines():
        if not line.strip():
            continue
        unit, god, _ = line.split()
        dst = UNITS / god / unit
        if (dst / f"{unit}.fbx").exists() and not force:
            skipped.append(unit)
            continue
        z = find_zip(unit)
        if z is None:
            missing.append(unit)
            continue
        with zipfile.ZipFile(z) as zf:
            names = zf.namelist()
            fbx = [n for n in names if n.lower().endswith(".fbx")]
            tex = [n for n in names if "basecolor" in n.lower()]
            if len(fbx) != 1 or not tex:
                print(f"!! {unit}: unexpected zip contents {names}")
                continue
            dst.mkdir(parents=True, exist_ok=True)
            (dst / f"{unit}.fbx").write_bytes(zf.read(fbx[0]))
            ext = os.path.splitext(tex[0])[1].lower()
            (dst / f"{unit}_basecolor{ext}").write_bytes(zf.read(tex[0]))
        done.append(unit)
        print(f"ok {unit} <- {z}")
    print(f"\nunpacked {len(done)}, already in Unity {len(skipped)}, no zip yet {len(missing)}")
    if missing:
        print("missing: " + " ".join(missing))


if __name__ == "__main__":
    main()
