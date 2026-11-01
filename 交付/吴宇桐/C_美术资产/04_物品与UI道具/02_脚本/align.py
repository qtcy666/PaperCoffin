#!/usr/bin/env python3
"""把 edit 出来的道具图对齐到参考图（同一主体、同一构图、同一尺度）。

原理：按"到背景色的距离"取实体掩码，腐蚀掉细长元素（香气、香烟），
只留主体块，用主体块的 bbox 与质心做相似变换。

用法：align.py <in.png> <ref.png> <out.png> [--bg 0,255,0]
"""
import argparse
import numpy as np
from PIL import Image, ImageFilter


def body(img, bg, thresh=60.0, erode=9):
    arr = np.asarray(img.convert("RGB")).astype(np.float32)
    m = (np.linalg.norm(arr - bg, axis=-1) > thresh).astype(np.uint8) * 255
    m = Image.fromarray(m)
    for _ in range(erode):
        m = m.filter(ImageFilter.MinFilter(3))
    a = np.asarray(m) > 128
    ys, xs = np.where(a)
    if len(ys) == 0:
        raise SystemExit("no body found")
    return (xs.min(), ys.min(), xs.max() + 1, ys.max() + 1), (xs.mean(), ys.mean())


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("src"); ap.add_argument("ref"); ap.add_argument("dst")
    ap.add_argument("--bg", default="auto")
    a = ap.parse_args()

    im = Image.open(a.src).convert("RGB")
    rimg = Image.open(a.ref).convert("RGB")
    if a.bg == "auto":
        bg = np.array(rimg.getpixel((0, 0)), dtype=np.float32)
    else:
        bg = np.array([int(v) for v in a.bg.split(",")], dtype=np.float32)
    bb_s, c_s = body(im, bg)
    bb_r, c_r = body(rimg, bg)

    s = ((bb_r[2] - bb_r[0]) / (bb_s[2] - bb_s[0]) + (bb_r[3] - bb_r[1]) / (bb_s[3] - bb_s[1])) / 2
    new = im.resize((max(1, int(round(im.width * s))), max(1, int(round(im.height * s)))), Image.LANCZOS)

    cx, cy = c_s[0] * s, c_s[1] * s
    dx, dy = int(round(c_r[0] - cx)), int(round(c_r[1] - cy))
    canvas = Image.new("RGB", rimg.size, tuple(int(v) for v in bg))
    canvas.paste(new, (dx, dy))
    canvas.save(a.dst)
    print(f"scale={s:.4f} shift=({dx},{dy}) size={canvas.size[0]}x{canvas.size[1]}")


if __name__ == "__main__":
    main()
