#!/usr/bin/env python3
"""批次总览图：4 列网格，深色底，每格左下标 id。与第 0/1/2 批总览同一版式。"""
import sys
from PIL import Image, ImageDraw, ImageFont

COLS = 4
CELL = 248
GAP = 8
PAD = 8
BG = (38, 32, 29)
CELL_BG = (46, 39, 35)
BORDER = (66, 58, 52)
LABEL = (138, 132, 126)


def main():
    out = sys.argv[1]
    items = sys.argv[2:]
    rows = (len(items) + COLS - 1) // COLS
    W = PAD * 2 + COLS * CELL + (COLS - 1) * GAP
    H = PAD * 2 + rows * CELL + (rows - 1) * GAP
    cv = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(cv)
    try:
        f = ImageFont.truetype("/System/Library/Fonts/Helvetica.ttc", 15)
    except Exception:
        f = ImageFont.load_default()

    for i, path in enumerate(items):
        x = PAD + (i % COLS) * (CELL + GAP)
        y = PAD + (i // COLS) * (CELL + GAP)
        d.rectangle([x, y, x + CELL - 1, y + CELL - 1], fill=CELL_BG, outline=BORDER)
        im = Image.open(path).convert("RGBA")
        im.thumbnail((CELL - 34, CELL - 62), Image.LANCZOS)
        cv.paste(im, (x + (CELL - im.width) // 2, y + 14 + (CELL - 62 - im.height) // 2), im)
        name = path.split("/")[-1].rsplit(".", 1)[0].replace("item_", "").replace("ui_puzzle_", "")
        d.text((x + 10, y + CELL - 26), name, font=f, fill=LABEL)
    cv.save(out)
    print(out, cv.size)


if __name__ == "__main__":
    main()
