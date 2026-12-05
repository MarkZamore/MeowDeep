"""Print the guild's control chart on linen. Unity fills the key cartouches from the player's bindings."""
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
ART = ROOT / "Game/Assets/MeowdeepLobby"
FONT = ROOT / "Game/Assets/MeowArt/Resources/Forum-Regular.ttf"


def print_canvas():
    n = 1024
    y, x = np.mgrid[:n, :n]
    rng = np.random.default_rng(412)
    thread = (2.2 * np.sin(x * 1.7) + 1.9 * np.sin(y * 1.5) + rng.normal(0, 1.8, (n, n)))
    edge = np.minimum.reduce([x, y, n - 1 - x, n - 1 - y])
    shade = thread - 13 * np.exp(-edge / 21)
    rgb = np.clip(np.array([229, 211, 169]) + shade[:, :, None], 0, 255).astype('uint8')
    image = Image.fromarray(rgb)
    draw = ImageDraw.Draw(image)
    ink, ochre, red = '#352b27', '#987746', '#754435'
    draw.rectangle((27, 27, 996, 996), outline=ochre, width=3)
    draw.rectangle((37, 37, 986, 986), outline=ochre, width=1)
    for xx, sx in ((39, 1), (984, -1)):
        for yy, sy in ((39, 1), (984, -1)):
            draw.polygon([(xx, yy), (xx + sx * 41, yy), (xx, yy + sy * 41)], fill=red)
    # Guild mark: a cat silhouetted against a crescent.
    draw.ellipse((473, 56, 551, 134), fill=ochre)
    draw.ellipse((490, 52, 553, 116), fill=(229, 211, 169))
    draw.polygon([(487, 100), (486, 76), (500, 86), (515, 84), (528, 73), (528, 100)], fill=red)
    draw.ellipse((487, 89, 529, 116), fill=red)
    for side in (-1, 1):
        a = 512 + side * 58
        draw.line((a, 99, 512 + side * 158, 99), fill=ochre, width=2)
        draw.polygon([(a, 94), (a+5, 99), (a, 104), (a-5, 99)], fill=ochre)
    title = ImageFont.truetype(str(FONT), 82)
    body = ImageFont.truetype(str(FONT), 49)
    draw.text((512, 183), "Управление", font=title, fill=ink, anchor="mm")
    draw.line((80, 250, 944, 250), fill=red, width=3)
    actions = ["Ходьба", "След лап к цели", "Уронить / бросить", "Прыжок",
               "Левая лапа", "Правая лапа", "Взаимодействие"]
    for i, action in enumerate(actions):
        row = 311 + i * 94
        draw.rounded_rectangle((84, row-30, 321, row+30), radius=8, outline=ochre, width=2)
        draw.text((365, row), action, font=body, fill=ink, anchor="lm")
        if i < len(actions)-1:
            draw.line((365, row+47, 931, row+47), fill='#baa77f')
    for x in (486, 512, 538):
        r = 7 if x == 512 else 3
        draw.polygon([(x-r, 946), (x, 946-r), (x+r, 946), (x, 946+r)], fill=red)
    image.save(ART / "EaselCanvas.png")


if __name__ == '__main__':
    print_canvas()

