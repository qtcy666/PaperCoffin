#!/usr/bin/env python3
"""绿幕 -> 512 透明 PNG（v3）：

相比 keying.py 增加两点：
1. 水印区按"近白低饱和"清除（保留暖色铜/木，不整块挖矩形）
2. 去绿边改为按 alpha 加权的溢色抑制，处理到 alpha<0.95，边缘不再留绿线

用法：key_v3.py <out.png> <in.png> [--wm y,x] [--box x0,y0,x1,y1] [--canvas 512] [--pad 24]
"""
import argparse
import numpy as np
from PIL import Image, ImageFilter


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("dst"); ap.add_argument("src")
    ap.add_argument("--wm", default="")
    ap.add_argument("--box", default="")
    ap.add_argument("--canvas", type=int, default=512)
    ap.add_argument("--pad", type=int, default=24)
    a = ap.parse_args()

    im = Image.open(a.src).convert("RGB")
    arr = np.asarray(im).astype(np.float32)
    bg = arr[0, 0].copy()

    if a.wm:
        y0, x0 = [int(v) for v in a.wm.split(",")]
        reg = arr[y0:, x0:]
        mx = reg.max(-1); mn = reg.min(-1)
        white = (mx > 115) & ((mx - mn) < 58)
        m = Image.fromarray((white * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(9))
        reg[np.asarray(m) > 0] = bg
        arr[y0:, x0:] = reg

    dist = np.linalg.norm(arr - bg, axis=-1)
    alpha = np.clip((dist - 34.0) / (88.0 - 34.0), 0.0, 1.0)

    rgb = arr.copy()
    spill = np.clip(rgb[..., 1] - (np.maximum(rgb[..., 0], rgb[..., 2]) + 8.0), 0, None)
    w = np.clip(1.0 - alpha, 0, 1) * 0.92
    rgb[..., 1] -= spill * w
    # 极边缘再补一刀，避免 1px 绿线
    rim = (alpha > 0.0) & (alpha < 0.35)
    rgb[..., 1][rim] = np.minimum(rgb[..., 1][rim],
                                  np.maximum(rgb[..., 0][rim], rgb[..., 2][rim]) + 6.0)
    # 实体内部的高饱和绿（模型画进去的绿轮廓）：压回中性，铜绿是低饱和青绿，不受影响
    hard = (rgb[..., 1] > rgb[..., 0] * 1.25 + 15) & (rgb[..., 1] > rgb[..., 2] * 1.25 + 15)
    rgb[..., 1][hard] = np.maximum(rgb[..., 0][hard], rgb[..., 2][hard]) + 8.0
    # 轮廓附近的绿幕环境光溢色：只在"透明区外扩 24px"的环带里中和，避免误伤腹地铜绿
    empty = Image.fromarray(((alpha < 0.06) * 255).astype(np.uint8))
    near = np.asarray(empty.filter(ImageFilter.MaxFilter(49))) > 0
    soft = near & (rgb[..., 1] > rgb[..., 0] + 6) & (rgb[..., 1] > rgb[..., 2] + 6)
    rgb[..., 1][soft] = np.minimum(rgb[..., 1][soft], rgb[..., 0][soft] + 10.0)

    img = Image.fromarray(np.dstack([rgb, alpha * 255.0]).astype(np.uint8))
    al = np.array(img.getchannel("A"), dtype=np.uint8)
    al = np.array(Image.fromarray(al).filter(ImageFilter.MedianFilter(3)), dtype=np.uint8)
    al[al < 20] = 0
    img.putalpha(Image.fromarray(al))

    if a.box:
        # 固定框：多状态必须同框，否则切换会跳；不再二次裁 bbox
        img = img.crop(tuple(int(v) for v in a.box.split(",")))
        c = a.canvas - a.pad * 2
        s = min(c / img.width, c / img.height)
        img = img.resize((max(1, round(img.width * s)), max(1, round(img.height * s))), Image.LANCZOS)
        ar = np.array(img); ar[ar[..., 3] < 24, 3] = 0; img = Image.fromarray(ar)
        cv = Image.new("RGBA", (a.canvas, a.canvas), (0, 0, 0, 0))
        cv.paste(img, ((a.canvas - img.width) // 2, (a.canvas - img.height) // 2), img)
        cv.save(a.dst)
        print(f"{a.dst}  {cv.size[0]}x{cv.size[1]}  fixed-box")
        return

    img = img.crop(img.getbbox())

    c = a.canvas - a.pad * 2
    s = min(c / img.width, c / img.height)
    img = img.resize((max(1, round(img.width * s)), max(1, round(img.height * s))), Image.LANCZOS)
    ar = np.array(img); ar[ar[..., 3] < 24, 3] = 0; img = Image.fromarray(ar)
    cv = Image.new("RGBA", (a.canvas, a.canvas), (0, 0, 0, 0))
    cv.paste(img, ((a.canvas - img.width) // 2, (a.canvas - img.height) // 2), img)
    cv.save(a.dst)
    print(f"{a.dst}  {cv.size[0]}x{cv.size[1]}")


if __name__ == "__main__":
    main()
