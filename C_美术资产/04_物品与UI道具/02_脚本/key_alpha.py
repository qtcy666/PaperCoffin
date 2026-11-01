#!/usr/bin/env python3
"""绿幕 -> 512 透明 PNG（沿用 keying.py 的距离判据，补两点：

1. --wm x0,y0,x1,y1 直接把水印区的 alpha 置 0（不改颜色，避免背景不纯绿时留残影）
2. --box x0,y0,x1,y1 固定裁剪框：同一道具的多状态用同一个框，保证叠加时严格对齐

用法：key_alpha.py out{/f}.png a.png [b.png ...] [--bg auto] [--box ...] [--wm ...] [--canvas 512] [--pad 24]
"""
import argparse
import numpy as np
from PIL import Image, ImageFilter


def key(src, bg_arg, wm, box):
    im = Image.open(src).convert("RGB")
    arr = np.asarray(im).astype(np.float32)
    bg = np.array(im.getpixel((0, 0)), dtype=np.float32) if bg_arg == "auto" else \
        np.array([int(v) for v in bg_arg.split(",")], dtype=np.float32)

    dist = np.linalg.norm(arr - bg, axis=-1)
    alpha = np.clip((dist - 34.0) / (88.0 - 34.0), 0.0, 1.0)

    rgb = arr.copy()
    edge = (alpha > 0.02) & (alpha < 0.55)
    idx = int(np.argmax(bg))
    others = [i for i in range(3) if i != idx]
    cap = (rgb[..., others[0]] + rgb[..., others[1]]) * 0.5 + 6.0
    rgb[..., idx] = np.minimum(rgb[..., idx], cap)

    if wm:
        x0, y0, x1, y1 = [int(v) for v in wm.split(",")]
        alpha[y0:y1, x0:x1] = 0.0

    a = (alpha * 255).astype(np.uint8)
    a = np.array(Image.fromarray(a).filter(ImageFilter.MedianFilter(3)), dtype=np.uint8)
    a[a < 20] = 0
    img = Image.fromarray(np.dstack([rgb, a]).astype(np.uint8))
    return img.crop(box) if box else img


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("dst")
    ap.add_argument("srcs", nargs="+")
    ap.add_argument("--bg", default="auto")
    ap.add_argument("--box", default="")
    ap.add_argument("--wm", default="")
    ap.add_argument("--canvas", type=int, default=512)
    ap.add_argument("--pad", type=int, default=24)
    a = ap.parse_args()
    box = tuple(int(v) for v in a.box.split(",")) if a.box else None

    frames = [key(s, a.bg, a.wm, box) for s in a.srcs]
    if box:
        frames = [f for f in frames]
        # 固定框：统一按框尺寸缩放
        cw, ch = box[2] - box[0], box[3] - box[1]
        for src, fr in zip(a.srcs, frames):
            c = a.canvas - a.pad * 2
            s = min(c / cw, c / ch)
            out = fr.resize((max(1, int(round(fr.width * s))),
                             max(1, int(round(fr.height * s)))), Image.LANCZOS)
            ar = np.array(out); ar[ar[..., 3] < 24, 3] = 0
            out = Image.fromarray(ar)
            cv = Image.new("RGBA", (a.canvas, a.canvas), (0, 0, 0, 0))
            cv.paste(out, (a.pad, (a.canvas - out.height) // 2), out)
            name = a.dst.replace("{f}", src.split("/")[-1].rsplit(".", 1)[0].replace("raw_", ""))
            cv.save(name)
            print(f"{name}  {cv.size[0]}x{cv.size[1]}  box={box}  scale={s:.3f}")
        return

    for src, fr in zip(a.srcs, frames):
        bb = fr.getbbox()
        if bb is None:
            raise SystemExit(f"empty matte: {src}")
        fr = fr.crop(bb)
        c = a.canvas - a.pad * 2
        s = min(c / fr.width, c / fr.height)
        out = fr.resize((max(1, int(round(fr.width * s))),
                         max(1, int(round(fr.height * s)))), Image.LANCZOS)
        ar = np.array(out); ar[ar[..., 3] < 24, 3] = 0
        out = Image.fromarray(ar)
        cv = Image.new("RGBA", (a.canvas, a.canvas), (0, 0, 0, 0))
        cv.paste(out, ((a.canvas - out.width) // 2, (a.canvas - out.height) // 2), out)
        name = a.dst.replace("{f}", src.split("/")[-1].rsplit(".", 1)[0].replace("raw_", ""))
        cv.save(name)
        cov = (np.asarray(cv)[..., 3] > 0).mean()
        print(f"{name}  {cv.size[0]}x{cv.size[1]}  bbox={bb}  cov={cov:.1%}")


if __name__ == "__main__":
    main()
