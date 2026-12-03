"""Paint repeatable surface swatches for the original MeowDeep models."""
import json
import math
import random
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
DEST = ROOT / "Game/Assets/MeowArt/Surfaces"
DEST.mkdir(parents=True, exist_ok=True)
palette = json.loads(Path(__file__).with_name("palette.json").read_text())
for index, (name, (hex_code, kind)) in enumerate(palette.items()):
    rng = random.Random(107 + index)
    size = 128
    base = bytes.fromhex(hex_code[1:])
    pixels = []
    for y in range(size):
        for x in range(size):
            grain = rng.uniform(-.04, .04)
            if kind == "stone":
                grain += .025 * math.sin(x / 3 + 2 * math.cos(y * math.tau / size * 2))
                grain += .018 * math.sin((x + y) * math.tau / size * 3)
                if rng.random() < .025:
                    grain += rng.choice([-.12, .14])
            elif kind == "wood":
                grain += .075 * math.cos(x * math.tau / size * 9 + math.sin(y * math.tau / size))
            elif kind == "cloth":
                grain += (.035 if x % 3 == 0 else -.005) + (.022 if y % 3 == 0 else -.005)
            elif kind == "metal":
                grain += .025 * math.cos(y * math.tau / size * 23)
            elif kind == "fur":
                grain += .035 * math.cos(x * math.tau / size * 17 + math.sin(y * math.tau / size))
            pixels.append(tuple(max(0, min(255, round(c * (1 + grain)))) for c in base))
    im = Image.new("RGB", (size, size))
    im.putdata(pixels)
    im.save(DEST / (name + ".png"))
