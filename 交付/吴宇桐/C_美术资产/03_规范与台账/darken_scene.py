#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
darken_scene.py —— 把单张场景图确定性地压暗到指定亮度档，并可选去右下角服务端水印、加轻微暗角。

与 match_tone.py 同源（分位数→分位数单调映射，不做直方图均衡、不改构图、不改色相），
额外提供：任意尺寸的水印回填（坐标可传参）、线性光暗角。

用法：
    python3 darken_scene.py --in a.png --out b.png --mean 11.5 --p50 8.6
    python3 darken_scene.py --in a.png --out b.png --mean 11.5 --p50 8.6 \
        --wm 1261,953,1499,990 --vignette 0.30

要点：
  * 黑位保护：亮度 < BLACK_KEEP 的像素保持纯黑，门洞不会被抬亮或染灰。
  * 高光保护：只做单调映射，火焰等高光不会被截断（除非显式传 --clip）。
  * --vignette 0.30 表示画面四角最多压到 70%，中心不变；0 表示不加。
"""
import argparse
import numpy as np
from PIL import Image, ImageFilter

PCTS = [0, 1, 2, 5, 10, 20, 30, 40, 50, 60, 70, 80, 90, 95, 98, 99, 100]
BLACK_KEEP = 2.0

# 「恐怖走廊」曲线：暗部重压、中间调下沉、高光基本保住（油灯/烛火仍是画面唯一亮域）
CURVES = {
    "horror": ([0, 2, 5, 10, 16, 24, 34, 48, 66, 88, 110, 140, 170, 200, 225, 255],
               [0, 0.6, 2.0, 4.6, 7.4, 11.0, 15.6, 22.5, 32.0, 44.0, 58.0, 80.0, 108.0, 142.0, 178.0, 226.0]),
}


def luma(a):
    return 0.2126 * a[..., 0] + 0.7152 * a[..., 1] + 0.0722 * a[..., 2]


def strip_watermark(im, box, feather=26, src_shift=340):
    """用同一行左侧的纹理回填水印区。

    box 给的是水印文字本体 bbox；函数会先向外扩 feather 像素，
    再从扩边后的边界向内羽化，保证文字本体被 100% 覆盖（不会留下上缘残影）。
    """
    a = np.asarray(im).astype(np.float32)
    h, w = a.shape[:2]
    x0, y0, x1, y1 = box
    px0, py0 = max(x0 - feather, 0), max(y0 - feather, 0)
    px1, py1 = min(x1 + feather, w), min(y1 + feather, h)
    pw, ph = px1 - px0, py1 - py0
    if pw <= 0 or ph <= 0 or px0 - src_shift < 0 or x1 > w or y1 > h:
        return im, False

    patch = a[py0:py1, px0 - src_shift:px0 - src_shift + pw].copy()

    ax = np.clip(np.arange(pw) / float(feather), 0.0, 1.0)[None, :]
    ay = np.clip(np.arange(ph) / float(feather), 0.0, 1.0)[:, None]
    alpha = (ax * ay)[..., None]

    a[py0:py1, px0:px1] = a[py0:py1, px0:px1] * (1 - alpha) + patch * alpha
    out = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8))
    blur_box = (px0, py0, px1, py1)
    out.paste(out.crop(blur_box).filter(ImageFilter.GaussianBlur(2.0)), blur_box)
    return out, True


def tone_map(a, want_mean, want_p50, strength=1.0):
    l = luma(a)
    src_pct = np.percentile(l, PCTS)
    cur_mean, cur_p50 = float(l.mean()), float(np.percentile(l, 50))
    g = (want_p50 / cur_p50) if cur_p50 > 0 else 1.0
    ref_pct = src_pct * g
    m = luma(np.clip(a * g, 0, 255))
    if m.mean() > 0 and want_mean > 0:
        gm = np.log(max(want_mean, 1) / 255.0) / np.log(max(m.mean(), 1) / 255.0)
        ref_pct = 255.0 * np.power(np.clip(src_pct * g, 0, 255) / 255.0, gm)
    tgt = np.interp(l, src_pct, ref_pct)
    tgt = l + (tgt - l) * strength
    ratio = np.where(l > 1e-3, tgt / np.maximum(l, 1e-3), 1.0)
    out = np.clip(a * np.clip(ratio, 0.0, 4.0)[..., None], 0, 255)
    out[l < BLACK_KEEP] = 0.0
    return out


def curve_map(a, name, strength=1.0):
    """按预设曲线重映射亮度，RGB 等比缩放保持色相，黑位保持纯黑。"""
    xs, ys = CURVES[name]
    l = luma(a)
    tgt = np.interp(l, np.array(xs, dtype=np.float32), np.array(ys, dtype=np.float32))
    tgt = l + (tgt - l) * strength
    ratio = np.where(l > 1e-3, tgt / np.maximum(l, 1e-3), 1.0)
    out = np.clip(a * np.clip(ratio, 0.0, 4.0)[..., None], 0, 255)
    out[l < BLACK_KEEP] = 0.0
    return out


def vignette(a, amount):
    if amount <= 0:
        return a
    h, w = a.shape[:2]
    yy = (np.linspace(-1, 1, h))[:, None]
    xx = (np.linspace(-1, 1, w))[None, :]
    r = np.sqrt((xx ** 2 + yy ** 2) / 2.0)          # 0 中心 → 1 角
    mask = 1.0 - amount * (r ** 2.2)
    return a * mask[..., None]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--in", dest="src", required=True)
    ap.add_argument("--out", dest="dst", required=True)
    ap.add_argument("--curve", default=None, choices=sorted(CURVES), help="预设曲线（与 --mean/--p50 二选一）")
    ap.add_argument("--mean", type=float, default=None, help="目标平均亮度（0-255）")
    ap.add_argument("--p50", type=float, default=None, help="目标中位亮度（0-255）")
    ap.add_argument("--strength", type=float, default=1.0)
    ap.add_argument("--vignette", type=float, default=0.0)
    ap.add_argument("--wm", default=None, help="水印回填框 x0,y0,x1,y1")
    ap.add_argument("--crop", default=None, help="裁切框 x0,y0,x1,y1（16:9 适配用，先裁后调）")
    ap.add_argument("--resize", default=None, help="归一尺寸 WxH，如 1920x1080")
    args = ap.parse_args()

    im = Image.open(args.src).convert("RGB")
    wm_done = False
    if args.wm:
        box = tuple(int(v) for v in args.wm.split(","))
        im, wm_done = strip_watermark(im, box)

    if args.crop:
        box = tuple(int(v) for v in args.crop.split(","))
        im = im.crop(box)

    a = np.asarray(im).astype(np.float32)
    if args.curve:
        a = curve_map(a, args.curve, args.strength)
    elif args.mean is not None and args.p50 is not None:
        a = tone_map(a, args.mean, args.p50, args.strength)
    else:
        raise SystemExit("需要 --curve 或同时给出 --mean/--p50")
    a = vignette(a, args.vignette)
    out = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8))
    if args.resize:
        w, h = (int(v) for v in args.resize.lower().split("x"))
        out = out.resize((w, h), Image.LANCZOS)
    out.save(args.dst, "PNG", optimize=True)

    l0 = luma(np.asarray(Image.open(args.src).convert("RGB"), dtype=np.float32))
    l1 = luma(np.asarray(out, dtype=np.float32))
    print(
        "[OK] %s -> %s | 水印%s | mean %.1f→%.1f | p50 %.1f→%.1f | p99 %.1f→%.1f | p99.9 %.1f→%.1f"
        % (
            args.src.split("/")[-1], args.dst.split("/")[-1], "已回填" if wm_done else "未处理",
            l0.mean(), l1.mean(), np.percentile(l0, 50), np.percentile(l1, 50),
            np.percentile(l0, 99), np.percentile(l1, 99),
            np.percentile(l0, 99.9), np.percentile(l1, 99.9),
        )
    )


if __name__ == "__main__":
    main()
