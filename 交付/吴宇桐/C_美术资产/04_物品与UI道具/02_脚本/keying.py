#!/usr/bin/env python3
"""绿幕道具图 -> 512x512 透明 PNG（v2：距离判据，避免铜绿被误判）。

流程：擦水印 -> 按"到背景色的距离"求 alpha -> 过渡带去绿边 -> 裁外接框 -> 居中缩放
用法：keying.py <in.png> <out.png> [--bg 0,255,0] [--wm x0,y0,x1,y1] [--canvas 512] [--pad 24]
"""
import argparse
import numpy as np
from PIL import Image, ImageFilter


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("src"); ap.add_argument("dst")
    ap.add_argument("--bg", default="auto")
    ap.add_argument("--wm", default="")
    ap.add_argument("--canvas", type=int, default=512)
    ap.add_argument("--pad", type=int, default=24)
    ap.add_argument("--t0", type=float, default=34.0, help="低于此距离判为背景")
    ap.add_argument("--t1", type=float, default=88.0, help="高于此距离判为实体")
    ap.add_argument("--body-crop", action="store_true",
                    help="按腐蚀后的主体块裁剪，切掉向上延伸的烟，上边额外留 18%%")
    a = ap.parse_args()

    src_img = Image.open(a.src).convert("RGB")
    if a.bg == "auto":
        bg = np.array(src_img.getpixel((0, 0)), dtype=np.float32)
    else:
        bg = np.array([int(v) for v in a.bg.split(",")], dtype=np.float32)
    arr = np.asarray(src_img).astype(np.float32)

    if a.wm:
        x0, y0, x1, y1 = [int(v) for v in a.wm.split(",")]
        arr[y0:y1, x0:x1] = bg

    dist = np.linalg.norm(arr - bg, axis=-1)
    alpha = np.clip((dist - a.t0) / (a.t1 - a.t0), 0.0, 1.0)

    rgb = arr.copy()
    # 只对过渡带做去绿边，实体内部一律保留原色
    edge = (alpha > 0.02) & (alpha < 0.55)
    idx = int(np.argmax(bg))                       # 幕布主通道（绿幕=G，品红幕=最高通道）
    others = [i for i in range(3) if i != idx]
    cap = (rgb[..., others[0]] + rgb[..., others[1]]) * 0.5 + 6.0
    rgb[..., idx] = np.minimum(rgb[..., idx], cap)

    img = Image.fromarray(np.dstack([rgb, alpha * 255.0]).astype(np.uint8))

    al = np.array(img.getchannel("A"), dtype=np.uint8)
    al = np.array(Image.fromarray(al).filter(ImageFilter.MedianFilter(3)), dtype=np.uint8)
    al[al < 20] = 0
    img.putalpha(Image.fromarray(al))

    bbox = img.getbbox()
    if bbox is None:
        raise SystemExit("empty matte")
    if a.body_crop:
        m = (np.linalg.norm(arr - bg, axis=-1) > 60.0)
        mimg = Image.fromarray((m * 255).astype(np.uint8))
        for _ in range(9):
            mimg = mimg.filter(ImageFilter.MinFilter(3))
        mb = mimg.getbbox()
        if mb:
            grow = int((mb[3] - mb[1]) * 0.18)
            bbox = (mb[0], max(0, mb[1] - grow), mb[2], mb[3])
    img = img.crop(bbox)

    c = a.canvas - a.pad * 2
    w, h = img.size
    s = min(c / w, c / h)
    img = img.resize((max(1, int(round(w * s))), max(1, int(round(h * s)))), Image.LANCZOS)

    ar = np.array(img)
    ar[ar[..., 3] < 24, 3] = 0
    img = Image.fromarray(ar)

    canvas = Image.new("RGBA", (a.canvas, a.canvas), (0, 0, 0, 0))
    canvas.paste(img, ((a.canvas - img.width) // 2, (a.canvas - img.height) // 2), img)
    canvas.save(a.dst)

    out = np.asarray(canvas)
    print(f"{a.dst}  {canvas.size[0]}x{canvas.size[1]}  bbox={bbox}  "
          f"cov={(out[..., 3] > 0).mean():.1%}  alpha_max={out[..., 3].max()}")


if __name__ == "__main__":
    main()
