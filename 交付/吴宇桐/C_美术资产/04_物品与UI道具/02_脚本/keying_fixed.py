#!/usr/bin/env python3
"""同一道具的多帧/多状态：用同一个固定裁剪框输出，保证叠加时位置严格一致。

用法：keying_fixed.py <out.png> <canvas> <pad> <x0,y0,x1,y1> <in1.png> [in2.png ...]
所有输入按同一框裁剪，再按统一比例缩放到 canvas 内（pad 为四周留白）。
"""
import sys
import numpy as np
from PIL import Image, ImageFilter


def load(src, box, bg):
    im = Image.open(src).convert("RGB")
    arr = np.asarray(im).astype(np.float32)
    arr[930:, :] = bg                      # 统一擦掉底部水印带
    im = Image.fromarray(arr.clip(0, 255).astype(np.uint8))
    return im.crop(box)


def keyed(img, bg):
    arr = np.asarray(img).astype(np.float32)
    dist = np.linalg.norm(arr - bg, axis=-1)
    alpha = np.clip((dist - 34.0) / (88.0 - 34.0), 0.0, 1.0)
    rgb = arr.copy()
    edge = (alpha > 0.02) & (alpha < 0.55)
    idx = int(np.argmax(bg))
    others = [i for i in range(3) if i != idx]
    cap = (rgb[..., others[0]] + rgb[..., others[1]]) * 0.5 + 6.0
    rgb[..., idx] = np.minimum(rgb[..., idx], cap)
    out = Image.fromarray(np.dstack([rgb, alpha * 255]).astype(np.uint8))
    al = np.array(out.getchannel("A"), dtype=np.uint8)
    al = np.array(Image.fromarray(al).filter(ImageFilter.MedianFilter(3)), dtype=np.uint8)
    al[al < 20] = 0
    out.putalpha(Image.fromarray(al))
    return out


def main():
    dst = sys.argv[1]
    canvas_n = int(sys.argv[2]); pad = int(sys.argv[3])
    box = tuple(int(v) for v in sys.argv[4].split(","))
    srcs = sys.argv[5:]
    bg = np.array(Image.open(srcs[0]).convert("RGB").getpixel((0, 0)), dtype=np.float32)

    frames = [keyed(load(s, box, bg), bg) for s in srcs]
    # 用最宽帧确定统一缩放
    cw = box[2] - box[0]; ch = box[3] - box[1]
    c = canvas_n - pad * 2
    s = c / cw

    for src, fr in zip(srcs, frames):
        out = fr.resize((c, max(1, int(round(ch * s)))), Image.LANCZOS)
        ar = np.array(out); ar[ar[..., 3] < 24, 3] = 0
        out = Image.fromarray(ar)
        cv = Image.new("RGBA", (canvas_n, canvas_n), (0, 0, 0, 0))
        cv.paste(out, (pad, (canvas_n - out.height) // 2), out)
        name = dst.replace("{f}", src.split("/")[-1].rsplit(".", 1)[0])
        cv.save(name)
        print(f"{name}  {cv.size[0]}x{cv.size[1]}  crop={box}  scale={s:.3f}")


if __name__ == "__main__":
    main()
