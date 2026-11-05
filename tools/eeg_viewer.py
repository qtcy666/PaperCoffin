#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Xmuse / Muse 头环 脑电波实时查看器

在终端里直接看四通道原始脑电波形、频带能量和紧张度，也可以存成 CSV / PNG。

用法:
    python3 tools/eeg_viewer.py                    # 自动扫描并连接头环，终端实时波形
    python3 tools/eeg_viewer.py --list             # 只列出附近头环
    python3 tools/eeg_viewer.py -a <地址>          # 指定设备
    python3 tools/eeg_viewer.py --seconds 20       # 采 20 秒后自动退出
    python3 tools/eeg_viewer.py --csv eeg.csv      # 同时记录原始数据
    python3 tools/eeg_viewer.py --seconds 20 --png eeg.png   # 存波形图

说明:
    - 电极贴在皮肤上、头发拨开，信号才干净；波动过大通常是接触不良
    - TP9/TP10 在耳后，AF7/AF8 在额头两侧，顺序与 muselsl 一致
"""

import argparse
import csv
import os
import shutil
import sys
import threading
import time
from collections import deque

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from bci_bridge import (  # noqa: E402
    CHANNEL_ORDER,
    FS,
    StressEstimator,
    connect_device,
    pick_muse,
    split_eeg,
)

BANDS = (
    ("delta", 1, 4),
    ("theta", 4, 8),
    ("alpha", 8, 13),
    ("beta", 13, 30),
    ("gamma", 30, 45),
)

HIDE_CURSOR = "\033[?25l"
SHOW_CURSOR = "\033[?25h"
CLEAR = "\033[2J\033[H"


class Recorder:
    """线程安全地收集四通道样本，供终端绘制和导出使用。"""

    def __init__(self, keep_seconds=30):
        self.lock = threading.Lock()
        self.buf = {c: deque(maxlen=int(FS * keep_seconds)) for c in CHANNEL_ORDER}
        self.t = deque(maxlen=int(FS * keep_seconds))
        self.total = 0
        self.started = time.time()
        self.last_push = 0.0
        self.est = StressEstimator()
        self.csv_writer = None
        self.csv_file = None

    def open_csv(self, path):
        os.makedirs(os.path.dirname(os.path.abspath(path)) or ".", exist_ok=True)
        self.csv_file = open(path, "w", newline="", encoding="utf-8")
        self.csv_writer = csv.writer(self.csv_file)
        self.csv_writer.writerow(["time", *CHANNEL_ORDER])

    def push(self, data):
        chans = split_eeg(data)
        if chans is None:
            return
        n = len(next(iter(chans.values())))
        now = time.time()
        with self.lock:
            for name in CHANNEL_ORDER:
                self.buf[name].extend(float(v) for v in chans[name])
            for _ in range(n):
                self.t.append(now)
            self.total += n
            self.last_push = now
            self.est.feed(chans)
            if self.csv_writer:
                for i in range(n):
                    self.csv_writer.writerow(
                        [f"{now:.4f}"] + [f"{chans[c][i]:.3f}" for c in CHANNEL_ORDER]
                    )

    def snapshot(self, seconds):
        with self.lock:
            n = min(len(self.buf[CHANNEL_ORDER[0]]), int(FS * seconds))
            if n <= 0:
                return None, 0
            data = {c: np.fromiter(list(self.buf[c])[-n:], dtype=float, count=n) for c in CHANNEL_ORDER}
            return data, self.total

    def close(self):
        if self.csv_file:
            self.csv_file.close()


def band_power(sig):
    """返回各频带功率（µV²），基于 1 秒窗 Hann + FFT。"""
    x = sig[-int(FS):]
    if len(x) < FS // 2:
        return None
    x = x - x.mean()
    spec = np.abs(np.fft.rfft(x * np.hanning(len(x)))) ** 2
    freqs = np.fft.rfftfreq(len(x), 1.0 / FS)
    return {name: float(spec[(freqs >= lo) & (freqs <= hi)].mean()) for name, lo, hi in BANDS}


def bar(value, vmax, width=12):
    filled = int(round(min(max(value / (vmax + 1e-12), 0.0), 1.0) * width))
    return "█" * filled + "·" * (width - filled)


def render_wave(rec, seconds, width, rows, span_uv):
    """把四通道最近 seconds 秒画成 rows 行高的字符波形。"""
    data, total = rec.snapshot(seconds)
    if data is None:
        return ["", "  等待数据…", "  (确认头环已开机、未连接手机 App)"]

    span = max(float(np.percentile(np.abs(np.concatenate([data[c] for c in CHANNEL_ORDER])), 99)) * 1.3, 5.0)
    span = max(span, span_uv * 0.3)  # 参数只作为下限保护，避免把噪声放大成满屏

    out = []
    for name in CHANNEL_ORDER:
        x = data[name]
        edges = np.linspace(0, len(x), width + 1).astype(int)
        grid = [[" "] * width for _ in range(rows)]
        zero_row = rows // 2
        for j in range(width):
            seg = x[edges[j]:max(edges[j + 1], edges[j] + 1)]
            if len(seg) == 0:
                continue
            lo, hi = float(seg.min()), float(seg.max())
            r_lo = int(round((1 - (hi + span) / (2 * span)) * (rows - 1)))
            r_hi = int(round((1 - (lo + span) / (2 * span)) * (rows - 1)))
            r_lo, r_hi = sorted((max(0, min(rows - 1, r_lo)), max(0, min(rows - 1, r_hi))))
            for r in range(r_lo, r_hi + 1):
                grid[r][j] = "█"

        rms = float(np.sqrt(np.mean(x ** 2)))
        for r in range(rows):
            line = "".join(grid[r])
            if r == zero_row:
                line = "".join(c if c != " " else "·" for c in line)
            if r == 0:
                out.append(f"  {name:<5}{line}  RMS {rms:6.1f} µV")
            else:
                out.append(f"  {'':<5}{line}")
    out.append(f"  共 {total} 个样本 / {time.time() - rec.started:.0f} 秒")
    return out


def assess_contact(data):
    """判断电极接触状况。Athena 满量程约 ±725µV，静息脑电只有 10~50µV。"""
    af = np.concatenate([data["AF7"], data["AF8"]])
    rms = float(np.sqrt(np.mean(af ** 2)))
    sat = float((np.abs(af) > 590.0).mean())
    if sat > 0.15:
        return f"电极悬空/饱和（{sat * 100:.0f}% 削顶）—— 请把头环戴上并贴紧皮肤", rms, True
    if rms < 1.0:
        return "接触不良，信号过弱 —— 拨开头发、擦干皮肤后重戴", rms, False
    if rms > 120.0:
        return "幅度异常，可能有眨眼或运动伪迹 —— 保持静止", rms, False
    return "接触良好", rms, False


def render_status(rec):
    data, _ = rec.snapshot(2.0)
    if data is None:
        return ["  -- 无信号 --"]

    af = (data["AF7"] + data["AF8"]) / 2.0
    powers = band_power(af)
    lines = ["  频带能量 (AF7/AF8 平均, 条长按本帧最大值归一)"]
    if powers:
        top = max(powers.values()) + 1e-9
        for name, _, _ in BANDS:
            v = powers[name]
            lines.append(f"    {name:<6}{bar(v, top)} {v:9.2f} µV²")
    fear = rec.est.estimate()
    lvl = "未知" if fear is None else f"{fear * 100:4.1f}%"
    lines.append(f"  紧张度 fear = {lvl}   (推向游戏压力条的值)")
    msg, rms, _bad = assess_contact(data)
    lines.append(f"  额区 RMS = {rms:6.1f} µV   {msg}")
    return lines


def run_terminal(rec, seconds, span_uv):
    start = time.time()
    sys.stdout.write(HIDE_CURSOR)
    try:
        while True:
            if seconds and time.time() - start >= seconds:
                break
            cols = max(40, shutil.get_terminal_size((100, 40)).columns - 10)
            width = min(cols, 110)
            frame = ["  《纸灵》脑电波实时查看  (Ctrl+C 停止)"]
            frame.append("")
            frame += render_wave(rec, 3.0, width, 4, span_uv)
            frame.append("")
            frame += render_status(rec)
            sys.stdout.write(CLEAR + "\n".join(frame) + "\n")
            sys.stdout.flush()
            time.sleep(0.15)
    except KeyboardInterrupt:
        pass
    finally:
        sys.stdout.write(SHOW_CURSOR + "\n")


def save_png(rec, path, seconds=10.0):
    try:
        import matplotlib
        matplotlib.use("Agg")
        from matplotlib import font_manager
        import matplotlib.pyplot as plt
    except ImportError:
        print("[viewer] 未安装 matplotlib，跳过 PNG。安装: pip install matplotlib")
        return False

    # 让图里的中文正常显示（macOS 自带 Arial Unicode，覆盖面足够）
    for cand in (
        "/System/Library/Fonts/Supplemental/Arial Unicode.ttf",
        "/System/Library/Fonts/Hiragino Sans GB.ttc",
        "/Library/Fonts/Arial Unicode.ttf",
    ):
        if os.path.exists(cand):
            try:
                font_manager.fontManager.addfont(cand)
                matplotlib.rcParams["font.family"] = font_manager.FontProperties(fname=cand).get_name()
                break
            except Exception:
                pass

    data, _ = rec.snapshot(seconds)
    if data is None:
        print("[viewer] 没有数据，无法出图")
        return False

    fig, axes = plt.subplots(5, 1, figsize=(12, 9), gridspec_kw={"height_ratios": [1, 1, 1, 1, 1.4]})
    n = len(data[CHANNEL_ORDER[0]])
    t = np.arange(n) / FS - n / FS
    for ax, name in zip(axes[:4], CHANNEL_ORDER):
        ax.plot(t, data[name], lw=0.7, color="#c0392b" if name.startswith("AF") else "#2c3e50")
        ax.set_ylabel(f"{name} (µV)", fontsize=9)
        ax.grid(alpha=0.25, lw=0.5)
        ax.set_xlim(-seconds, 0)

    af = (data["AF7"] + data["AF8"]) / 2.0
    x = af - af.mean()
    spec = np.abs(np.fft.rfft(x * np.hanning(len(x)))) ** 2
    freqs = np.fft.rfftfreq(len(x), 1.0 / FS)
    mask = freqs <= 45
    axes[4].semilogy(freqs[mask], spec[mask] + 1e-9, lw=0.7, color="#8e44ad")
    for name, lo, hi in BANDS:
        axes[4].axvspan(lo, hi, alpha=0.08)
        axes[4].text((lo + hi) / 2, axes[4].get_ylim()[1] * 0.3, name, ha="center", fontsize=7, alpha=0.8)
    axes[4].set_xlabel("Frequency (Hz)")
    axes[4].set_ylabel("Power")
    axes[4].set_title("AF7/AF8 average spectrum", fontsize=9)

    msg, rms, bad = assess_contact(data)
    fig.suptitle(
        f"PaperCoffin - EEG recording    RMS {rms:.1f} uV    {msg}",
        fontsize=10,
        color="#c0392b" if bad else "#1e8449",
    )
    fig.tight_layout()
    os.makedirs(os.path.dirname(os.path.abspath(path)) or ".", exist_ok=True)
    fig.savefig(path, dpi=130)
    plt.close(fig)
    print(f"[viewer] 波形图已保存: {path}")
    return True


def main():
    p = argparse.ArgumentParser(description="Xmuse/Muse 脑电波实时查看器")
    p.add_argument("-a", "--address", help="头环蓝牙地址")
    p.add_argument("--model", default="auto", choices=("auto", "athena", "legacy"),
                   help="协议: auto 自动探测(默认) / athena / legacy")
    p.add_argument("--list", dest="list_only", action="store_true", help="只扫描并列出附近头环")
    p.add_argument("--seconds", type=float, default=0, help="采集时长，0 表示一直跑到 Ctrl+C")
    p.add_argument("--csv", help="把原始四通道数据存成 CSV")
    p.add_argument("--png", help="采集结束后保存波形图 PNG")
    p.add_argument("--span", type=float, default=100.0, help="波形纵轴范围 µV（默认 100）")
    args = p.parse_args()

    target = pick_muse(args.address)
    if target is None:
        print("[viewer] 未发现头环。请确认：头环开机 / 未连接手机 App / 距离 Mac 1 米内")
        return 1
    if args.list_only:
        return 0

    rec = Recorder()
    if args.csv:
        rec.open_csv(args.csv)
        print(f"[viewer] 记录到 {args.csv}")
    if args.png:
        try:
            import matplotlib  # noqa: F401
        except ImportError:
            print("[viewer] 提示: 装 matplotlib 才能出 PNG 图")

    address = target["address"]
    print(f"[viewer] 连接 {target.get('name', '')} {address} (model={args.model}) ...")
    try:
        device = connect_device(address, model=args.model, callback_eeg=lambda d, ts: rec.push(d))
    except Exception as e:
        print(f"[viewer] 连接失败: {e}")
        print("[viewer] 常见原因：设备已被手机 App / 其他电脑占用，或头环未开机")
        rec.close()
        return 1
    device.start()
    impl = getattr(device, "_impl", device)
    print(f"[viewer] 已连接（协议: {type(impl).__name__}）")

    try:
        run_terminal(rec, args.seconds, args.span)
    finally:
        try:
            device.stop()
            device.disconnect()
        except Exception:
            pass
        rec.close()

    if args.png:
        save_png(rec, args.png)
    return 0


if __name__ == "__main__":
    sys.exit(main())
