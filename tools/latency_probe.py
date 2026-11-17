#!/usr/bin/env python3
"""离线测量《纸灵》脑机压力链路的算法延迟。

不连接头环、不修改发布包，只复用 tools/bci_bridge.py 的 StressEstimator。
测量口径：
  1. 阶跃响应：信号从低唤醒突变为高唤醒，记录 fear 输出首次过阈 / 达到 63% / 90% 的时间
  2. 本机 TCP RTT：127.0.0.1 回环，测 9000 同级别链路的网络段
用法：
  .venv-bci/bin/python tools/latency_probe.py
"""

import json
import socket
import statistics
import sys
import threading
import time
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).parent))
import bci_bridge as bb

FS = int(bb.FS)
WIN = bb.WINDOW
CHUNK = 64


def make_signal(seconds, alpha_amp, beta_amp):
    t = np.arange(int(seconds * FS)) / FS
    return alpha_amp * np.sin(2 * np.pi * 10.0 * t) + beta_amp * np.sin(2 * np.pi * 20.0 * t)


def step_response():
    est = bb.StressEstimator()
    low = make_signal(4.0, 3.0, 0.5)    # alpha 主导 -> 低唤醒
    high = make_signal(8.0, 0.5, 3.0)   # beta 主导 -> 高唤醒
    rows = []

    n_low = len(low) // CHUNK
    for i in range(n_low):
        seg = low[i * CHUNK:(i + 1) * CHUNK]
        est.feed({"AF7": seg, "AF8": seg})
        rows.append((i * CHUNK / FS, est.estimate()))

    t0 = n_low * CHUNK / FS
    n_high = len(high) // CHUNK
    for i in range(n_high):
        seg = high[i * CHUNK:(i + 1) * CHUNK]
        est.feed({"AF7": seg, "AF8": seg})
        rows.append((t0 + i * CHUNK / FS, est.estimate()))

    vals = [(t, v) for t, v in rows if v is not None]
    final = statistics.mean([v for _, v in vals[-8:]])
    base = statistics.mean([v for _, v in vals[:8]])

    def first_at(level):
        for t, v in vals:
            if t >= t0 and v >= level:
                return round(t - t0, 3)
        return None

    return {
        "baseline": round(base, 4),
        "final": round(final, 4),
        "step_time_s": t0,
        "first_cross_0_5_s": first_at(0.5),
        "first_cross_63pct_s": first_at(base + 0.63 * (final - base)),
        "first_cross_90pct_s": first_at(base + 0.90 * (final - base)),
        "window_s": round(WIN / FS, 3),
        "sample_chunk_s": round(CHUNK / FS, 3),
    }


def tcp_rtt(port=9101, rounds=300, payload=b"x" * 256):
    srv = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    srv.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    srv.bind(("127.0.0.1", port))
    srv.listen(1)
    ready = threading.Event()

    def serve():
        ready.set()
        conn, _ = srv.accept()
        conn.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
        try:
            while True:
                data = conn.recv(4096)
                if not data:
                    break
                conn.sendall(data)
        finally:
            conn.close()
            srv.close()

    t = threading.Thread(target=serve, daemon=True)
    t.start()
    ready.wait(2.0)
    c = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    c.connect(("127.0.0.1", port))
    c.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)

    samples = []
    for _ in range(rounds):
        start = time.perf_counter()
        c.sendall(payload)
        c.recv(4096)
        samples.append((time.perf_counter() - start) * 1000.0)
    c.close()

    samples.sort()
    return {
        "rounds": rounds,
        "mean_ms": round(statistics.mean(samples), 3),
        "p50_ms": round(samples[len(samples) // 2], 3),
        "p95_ms": round(samples[int(len(samples) * 0.95)], 3),
    }


if __name__ == "__main__":
    step = step_response()
    rtt = tcp_rtt()

    send_interval = 0.25  # bridge 主循环 time.sleep(0.25)
    theory = {
        "fft_window_s": step["window_s"],
        "window_mean_delay_s": round(step["window_s"] / 2, 3),
        "send_interval_s": send_interval,
        "ema_tau_s": round(send_interval / 0.15, 2),
    }

    report = {
        "step_response": step,
        "tcp_loopback": rtt,
        "theory": theory,
        "note": "离线算法测量；不含头环 BLE、Unity 渲染与生理延迟",
    }
    print(json.dumps(report, ensure_ascii=False, indent=2))
