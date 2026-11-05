#!/usr/bin/env python3
"""UI 素材程序绘制 v2：暗红漆 + 黑边 + 铜钉，2x 超采样抗锯齿。

输出：
  ui_heart_bar_bg.png    400×24  心气条底槽
  ui_heart_bar_fill.png  400×24  心气条填充（横向裁剪表示比例）
  ui_heart_pip.png        96×96  单个心气格
  ui_slot_frame.png      128×128 物品栏格子边框（九宫格 border=32，内部透明）
  ui_puzzle_frame.png   1024×768 机关盒谜题四位置框（内部透明）
"""
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

SS = 2  # 超采样倍数
RNG = np.random.default_rng(20261101)

INK = (20, 17, 15)
LAC_HI = np.array([176, 48, 40], float)
LAC_LO = np.array([96, 24, 21], float)
BRASS_HI = (166, 132, 76)
BRASS_LO = (86, 64, 34)


def lacquer_rgb(w, h):
    yy = np.linspace(0, 1, h)[:, None, None]
    xx = np.linspace(0, 1, w)[None, :, None]
    base = (np.zeros((h, w, 3)) + LAC_HI * (1 - yy) * 0.85 + LAC_LO * yy
            + (0.5 - xx) * 10)          # 左亮右暗
    coarse = RNG.normal(0, 1, (max(2, h // 6), max(2, w // 6)))
    coarse = np.array(Image.fromarray(((coarse - coarse.min()) / (np.ptp(coarse) or 1) * 255)
                                      .astype(np.uint8)).resize((w, h), Image.BICUBIC), float) / 255 - 0.5
    base += coarse[..., None] * 26 + RNG.normal(0, 4, (h, w, 1))
    return base


def rounded_alpha(w, h, r):
    m = Image.new("L", (w, h), 0)
    ImageDraw.Draw(m).rounded_rectangle([0, 0, w - 1, h - 1], radius=r, fill=255)
    return m


def filled_shape(w, h, r, rgb_func):
    mask = rounded_alpha(w, h, r)
    rgb = rgb_func(w, h)
    out = np.dstack([np.clip(rgb, 0, 255), np.asarray(mask, float)]).astype(np.uint8)
    return Image.fromarray(out, "RGBA")


def ring_shape(w, h, r, thick, rgb_func, inner_alpha=0):
    """描边框：厚度 thick，内部填充 inner_alpha 的透明度。"""
    mask = rounded_alpha(w, h, r)
    inner = Image.new("L", (w, h), 0)
    ImageDraw.Draw(inner).rounded_rectangle([thick, thick, w - 1 - thick, h - 1 - thick],
                                            radius=max(1, r - thick), fill=255)
    ring = np.asarray(mask, float) - np.asarray(inner, float) * (1 - inner_alpha)
    rgb = rgb_func(w, h)
    out = np.dstack([np.clip(rgb, 0, 255), np.clip(ring, 0, 255)]).astype(np.uint8)
    return Image.fromarray(out, "RGBA")


def with_ink_edge(img, width):
    """在 alpha 外缘压一圈黑边（向内收）。"""
    a = np.asarray(img.getchannel("A"), float)
    inner = np.asarray(Image.fromarray(a.astype(np.uint8)).filter(ImageFilter.MinFilter(width * 2 + 1)), float)
    edge = np.clip((a - inner) / 255.0, 0, 1)[..., None]
    arr = np.asarray(img).astype(float)
    arr[..., :3] = arr[..., :3] * (1 - edge) + np.array(INK, float) * edge
    return Image.fromarray(arr.astype(np.uint8), "RGBA")


def brass_stud(size=9):
    im = Image.new("RGBA", (size * 4, size * 4), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    r = size * 2
    d.ellipse([0, 0, 2 * r - 1, 2 * r - 1], fill=BRASS_LO + (255,))
    d.ellipse([1, 1, 2 * r - 3, 2 * r - 3], fill=BRASS_HI + (255,))
    d.ellipse([r * 0.55, r * 0.45, r * 1.25, r * 1.15], fill=(186, 154, 96, 255))
    return im.resize((size, size), Image.LANCZOS)


def heart_bar_bg(W=400, H=24):
    w, h = W * SS, H * SS
    img = filled_shape(w, h, 7 * SS, lambda w_, h_: np.zeros((h_, w_, 3)) + np.array([40, 33, 28], float))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([2 * SS, 2 * SS, w - 1 - 2 * SS, h - 1 - 2 * SS], radius=5 * SS,
                        outline=(14, 12, 10, 255), width=2 * SS)
    img = img.resize((W, H), Image.LANCZOS)
    return with_ink_edge(img, 1)


def heart_bar_fill(W=400, H=24):
    w, h = W * SS, H * SS
    img = filled_shape(w, h, 6 * SS, lacquer_rgb)
    yy = np.linspace(-1, 1, h)[:, None, None]
    glow = np.exp(-(yy ** 2) / 0.5) * 30
    arr = np.asarray(img).astype(float)
    arr[..., :3] += glow * np.array([1.0, 0.6, 0.35])
    img = Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), "RGBA")
    img = img.resize((W, H), Image.LANCZOS)
    return with_ink_edge(img, 1)


def heart_pip(S=96):
    s = S * SS
    img = filled_shape(s, s, 14 * SS, lacquer_rgb)
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([8 * SS, 8 * SS, s - 1 - 8 * SS, s - 1 - 8 * SS], radius=11 * SS,
                        outline=(158, 124, 70, 235), width=3 * SS)
    d.rounded_rectangle([10 * SS, 10 * SS, s - 1 - 10 * SS, s - 1 - 10 * SS], radius=9 * SS,
                        outline=(70, 50, 26, 200), width=SS)
    img = img.resize((S, S), Image.LANCZOS)
    img = with_ink_edge(img, 2)
    stud = brass_stud(8)
    for xy in [(9, 9), (S - 17, 9), (9, S - 17), (S - 17, S - 17)]:
        img.alpha_composite(stud, xy)
    return img


def slot_frame(S=128, border=32):
    s = S * SS
    img = ring_shape(s, s, 10 * SS, border * SS, lacquer_rgb)
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([border * SS // 2, border * SS // 2, s - 1 - border * SS // 2, s - 1 - border * SS // 2],
                        radius=5 * SS, outline=(12, 10, 9, 255), width=max(1, SS))
    img = img.resize((S, S), Image.LANCZOS)
    img = with_ink_edge(img, 2)
    stud = brass_stud(7)
    for xy in [(border // 2 - 4, border // 2 - 4), (S - border // 2 - 3, border // 2 - 4),
               (border // 2 - 4, S - border // 2 - 3), (S - border // 2 - 3, S - border // 2 - 3)]:
        img.alpha_composite(stud, xy)
    return img


def puzzle_frame(W=1024, H=768):
    """最终画布尺寸直接合成，避免整体 SS 缩放与偏移混淆。"""
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    bw, bh, gap = 440, 300, 40
    gx = (W - (bw * 2 + gap)) // 2
    gy = (H - (bh * 2 + gap)) // 2
    for i in range(2):
        for j in range(2):
            cell = ring_shape(bw * SS, bh * SS, 20 * SS, 22 * SS, lacquer_rgb, inner_alpha=0.15)
            d = ImageDraw.Draw(cell)
            d.rounded_rectangle([4 * SS, 4 * SS, bw * SS - 1 - 4 * SS, bh * SS - 1 - 4 * SS],
                                radius=12 * SS, outline=(12, 10, 9, 255), width=max(1, SS))
            cell = cell.resize((bw, bh), Image.LANCZOS)
            cell = with_ink_edge(cell, 2)
            x0 = gx + i * (bw + gap)
            y0 = gy + j * (bh + gap)
            img.alpha_composite(cell, (x0, y0))
            stud = brass_stud(13)
            for cx, cy in [(x0 + 7, y0 + 7), (x0 + bw - 20, y0 + 7),
                           (x0 + 7, y0 + bh - 20), (x0 + bw - 20, y0 + bh - 20)]:
                img.alpha_composite(stud, (cx, cy))
    return img


if __name__ == "__main__":
    heart_bar_bg().save("items/ui_heart_bar_bg.png")
    heart_bar_fill().save("items/ui_heart_bar_fill.png")
    heart_pip().save("items/ui_heart_pip.png")
    slot_frame().save("items/ui_slot_frame.png")
    puzzle_frame().save("items/ui_puzzle_frame.png")
    print("done")
