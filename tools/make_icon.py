"""Draws the app icon (src/icon.ico) as a tiny ASCII-art eye.

    python tools/make_icon.py
"""
import math
import os
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
CHARS = " .:-=+*xoX#%@"


def draw(size):
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([0, 0, size - 1, size - 1], radius=size // 5, fill=(10, 10, 14, 255))
    cols = 8 if size <= 32 else 12
    cell = size / cols
    try:
        font = ImageFont.truetype("C:/Windows/Fonts/consolab.ttf", max(6, int(cell * 1.15)))
    except OSError:
        font = ImageFont.load_default()
    for y in range(cols):
        for x in range(cols):
            u, v = (x + .5) / cols * 2 - 1, (y + .5) / cols * 2 - 1
            eye = 1 - (u * u + (v * 1.9) ** 2)            # almond shape
            if eye <= 0:
                continue
            r = math.hypot(u, v * 1.2)
            b = max(0.0, min(1.0, eye * 1.3 - (0.9 if r < .22 else 0)))
            ch = CHARS[int(b * (len(CHARS) - 1))]
            hue = (40 + int(180 * (1 - r)), 200 + int(55 * b), 120 + int(100 * (1 - r)))
            d.text((x * cell + cell * .12, y * cell - cell * .1), ch, font=font, fill=hue + (255,))
    return img


if __name__ == "__main__":
    sizes = [16, 24, 32, 48, 64, 128, 256]
    big = draw(256)
    frames = [draw(s) if s <= 64 else big.resize((s, s), Image.LANCZOS) for s in sizes]
    for path in ("src/icon.ico",):
        frames[-1].save(os.path.join(ROOT, path), sizes=[(s, s) for s in sizes], append_images=frames[:-1])
    os.makedirs(os.path.join(ROOT, "build"), exist_ok=True)
    big.save(os.path.join(ROOT, "build", "icon-preview.png"))
    print("icons written")
