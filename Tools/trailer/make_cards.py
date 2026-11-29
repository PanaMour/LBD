"""Title cards for the LBD trailer (1920x1080 PNGs).

Usage: python make_cards.py <out_folder>
Each card is a dark labyrinth background with glowing text.
"""
import os
import random
import sys

from PIL import Image, ImageDraw, ImageFilter, ImageFont

W, H = 1920, 1080
FONTS = "C:/Windows/Fonts/"
CYAN = (0, 210, 230)
GOLD = (255, 200, 60)


def maze_background(seed):
    """Dark backdrop with a faint maze pattern and a vignette."""
    rnd = random.Random(seed)
    img = Image.new("RGB", (W, H), (8, 10, 14))
    d = ImageDraw.Draw(img)
    cell = 60
    for x in range(0, W, cell):
        for y in range(0, H, cell):
            if rnd.random() < 0.5:
                d.line([(x, y), (x + cell, y)], fill=(22, 40, 48), width=6)
            else:
                d.line([(x, y), (x, y + cell)], fill=(22, 40, 48), width=6)
    # vignette
    vig = Image.new("L", (W, H), 0)
    vd = ImageDraw.Draw(vig)
    for i in range(40):
        a = int(255 * (i / 40) ** 2)
        vd.ellipse([-W * 0.2 + i * 18, -H * 0.3 + i * 12, W * 1.2 - i * 18, H * 1.3 - i * 12], fill=a)
    vig = vig.filter(ImageFilter.GaussianBlur(60))
    black = Image.new("RGB", (W, H), (0, 0, 0))
    return Image.composite(img, black, vig)


def glow_text(img, text, font, color, center, glow=18):
    layer = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    box = d.textbbox((0, 0), text, font=font)
    tw, th = box[2] - box[0], box[3] - box[1]
    pos = (center[0] - tw // 2 - box[0], center[1] - th // 2 - box[1])
    d.text(pos, text, font=font, fill=color + (255,))
    halo = layer.filter(ImageFilter.GaussianBlur(glow))
    img.paste(halo, (0, 0), halo)
    img.paste(halo, (0, 0), halo)
    img.paste(layer, (0, 0), layer)


def card(name, lines, seed, out):
    img = maze_background(seed).convert("RGBA")
    for text, font, color, y, glow in lines:
        glow_text(img, text, font, color, (W // 2, y), glow)
    img.convert("RGB").save(os.path.join(out, name))


def main(out):
    os.makedirs(out, exist_ok=True)
    big = ImageFont.truetype(FONTS + "impact.ttf", 300)
    mid = ImageFont.truetype(FONTS + "impact.ttf", 110)
    small = ImageFont.truetype(FONTS + "bahnschrift.ttf", 54)

    card("title.png", [
        ("LBD", big, GOLD, 470, 30),
        ("SUMMON  \u2022  NAVIGATE  \u2022  CONQUER", small, CYAN, 700, 12),
    ], 1, out)
    card("t_maze.png", [("EVERY MOVE", mid, CYAN, 470, 20), ("COUNTS", mid, GOLD, 600, 20)], 2, out)
    card("t_outsmart.png", [("OUTSMART", mid, CYAN, 470, 20), ("YOUR OPPONENT", mid, GOLD, 600, 20)], 3, out)
    card("t_cpu.png", [("CHALLENGE", mid, CYAN, 470, 20), ("THE CPU", mid, GOLD, 600, 20)], 4, out)
    card("end.png", [
        ("LBD", big, GOLD, 430, 30),
        ("VS CPU  \u2022  HOST  \u2022  JOIN", small, CYAN, 660, 12),
        ("Play now", ImageFont.truetype(FONTS + "bahnschrift.ttf", 40), (200, 200, 200), 760, 6),
    ], 5, out)
    print("cards written to", out)


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else "cards")
