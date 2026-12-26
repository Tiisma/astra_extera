"""Build an offline design study from the packaged artwork. Run with python3 tools/celestial-textures/gallery.py."""

import base64
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
ASSETS = ROOT / "assets/astraextera"
OUTPUT = ROOT / "dist/parent-planets.html"


def main():
    manifest = json.loads((ASSETS / "config/celestial-textures.json").read_text())
    images = {}
    for item in manifest["textures"]:
        if item["kind"] not in {"giant", "ring"}:
            continue
        png = (ASSETS / "textures/celestial" / item["file"]).read_bytes()
        images[item["id"]] = {
            **item,
            "src": "data:image/png;base64," + base64.b64encode(png).decode("ascii"),
        }

    template = Path(__file__).with_name("gallery.html").read_text()
    OUTPUT.parent.mkdir(exist_ok=True)
    OUTPUT.write_text(template.replace("/* ARTWORK */", json.dumps(images)))
    print(OUTPUT)


if __name__ == "__main__":
    main()
