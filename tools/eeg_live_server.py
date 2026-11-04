#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Xmuse / Muse 脑电波实时网页查看器

后台连接头环，浏览器里看四通道实时波形、频带能量、紧张度和接触质量。

用法:
    python3 tools/eeg_live_server.py -a <地址>
    python3 tools/eeg_live_server.py -a <地址> --port 8765
    python3 tools/eeg_live_server.py              # 自动扫描连接

然后打开固定地址 http://127.0.0.1:8850
"""

import argparse
import json
import os
import sys
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from eeg_viewer import Recorder, assess_contact, band_power  # noqa: E402
from bci_bridge import (  # noqa: E402
    CHANNEL_ORDER,
    FS,
    GAME_PORT,
    GameLink,
    connect_device,
    pick_muse,
)

FRAME_POINTS = 260      # 每通道每帧下采样后的点数
WINDOW_SECONDS = 2.0    # 波形窗口长度
TICK = 0.05             # 推送间隔（20 帧/秒）

STATE = {
    "rec": None,
    "device": None,
    "protocol": "-",
    "error": "",
    "started": time.time(),
    "stop": False,
    "attempt": 0,
    "current": "",
}


def build_frame():
    rec = STATE["rec"]
    if rec is None:
        return {"ok": False, "msg": STATE["error"] or "正在连接头环…"}

    data, total = rec.snapshot(WINDOW_SECONDS)
    if data is None or total == 0:
        return {"ok": False, "msg": STATE["error"] or "等待脑电数据…"}

    n = len(data[CHANNEL_ORDER[0]])
    step = max(1, n // FRAME_POINTS)
    series = {}
    for c in CHANNEL_ORDER:
        x = data[c][: n - (n % step)].reshape(-1, step)
        series[c] = [round(float(v), 2) for v in x.mean(axis=1)]

    af = (data["AF7"] + data["AF8"]) / 2.0
    powers = band_power(af) or {}
    msg, rms, bad = assess_contact(data)
    fear = rec.est.estimate()

    return {
        "ok": True,
        "series": series,
        "bands": {k: round(v, 1) for k, v in powers.items()},
        "rms": round(rms, 2),
        "contact": msg,
        "bad": bool(bad),
        "fear": None if fear is None else round(fear, 4),
        "total": total,
        "elapsed": round(time.time() - rec.started, 1),
        "protocol": STATE["protocol"],
        "device": STATE["current"],
    }


PAGE = """<!DOCTYPE html>
<html lang="zh-CN">
<head>
<meta charset="utf-8">
<title>《纸灵》脑电波实时监控</title>
<style>
  :root { --bg:#12100f; --panel:#1d1917; --line:#2f2724; --ink:#ece5df;
          --dim:#8d8079; --accent:#c0392b; --good:#2e9e63; }
  * { box-sizing:border-box; }
  body { margin:0; background:var(--bg); color:var(--ink);
         font:14px/1.5 -apple-system,"PingFang SC",sans-serif; }
  header { display:flex; align-items:baseline; gap:14px; padding:14px 20px;
           border-bottom:1px solid var(--line); }
  h1 { font-size:16px; margin:0; font-weight:600; letter-spacing:.5px; }
  .badge { font-size:12px; color:var(--dim); }
  main { display:grid; grid-template-columns:1fr 300px; gap:16px; padding:16px 20px; }
  #wave { width:100%; height:440px; background:var(--panel);
          border:1px solid var(--line); border-radius:8px; display:block; }
  aside { display:flex; flex-direction:column; gap:12px; }
  .card { background:var(--panel); border:1px solid var(--line);
          border-radius:8px; padding:12px 14px; }
  .card h2 { font-size:12px; margin:0 0 10px; color:var(--dim);
             font-weight:500; letter-spacing:.6px; text-transform:uppercase; }
  .band { display:flex; align-items:center; gap:8px; margin:5px 0; font-size:12px; }
  .band span:first-child { width:44px; color:var(--dim); }
  .track { flex:1; height:6px; background:#2a2320; border-radius:3px; overflow:hidden; }
  .fill { height:100%; width:0%; background:var(--accent); transition:width .1s linear; }
  .val { width:62px; text-align:right; color:var(--ink); font-variant-numeric:tabular-nums; }
  .big { font-size:30px; font-weight:600; font-variant-numeric:tabular-nums; }
  .unit { font-size:12px; color:var(--dim); margin-left:4px; }
  #contact { font-size:12px; line-height:1.6; }
  .ok  { color:var(--good); }
  .err { color:var(--accent); }
</style>
</head>
<body>
<header>
  <h1>《纸灵》脑电波实时监控</h1>
  <span class="badge" id="proto">连接中…</span>
  <span class="badge" id="stat"></span>
</header>
<main>
  <canvas id="wave"></canvas>
  <aside>
    <div class="card">
      <h2>额区 RMS</h2>
      <div class="big"><span id="rms">--</span><span class="unit">µV</span></div>
      <div id="contact" class="err">等待数据…</div>
    </div>
    <div class="card">
      <h2>紧张度 fear</h2>
      <div class="big"><span id="fear">--</span><span class="unit">%</span></div>
      <div class="track" style="margin-top:8px"><div class="fill" id="fearbar"></div></div>
    </div>
    <div class="card">
      <h2>频带能量 µV²</h2>
      <div id="bands"></div>
    </div>
    <div class="card">
      <h2>采样</h2>
      <div id="samples" style="font-size:12px;color:var(--dim)">--</div>
    </div>
  </aside>
</main>
<script>
const ORDER = ["TP9","AF7","AF8","TP10"];
const COLORS = {"TP9":"#5b8db8","AF7":"#c0392b","AF8":"#e07b39","TP10":"#4f9e8f"};
const BAND_ORDER = ["delta","theta","alpha","beta","gamma"];
const cv = document.getElementById("wave");
const ctx = cv.getContext("2d");
let latest = null;

function resize() {
  const r = cv.getBoundingClientRect(), dpr = window.devicePixelRatio || 1;
  cv.width = r.width * dpr; cv.height = r.height * dpr;
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
}
window.addEventListener("resize", resize);

function draw() {
  const w = cv.clientWidth, h = cv.clientHeight;
  ctx.clearRect(0, 0, w, h);
  ctx.fillStyle = "#1d1917"; ctx.fillRect(0, 0, w, h);

  if (!latest || !latest.ok) {
    ctx.fillStyle = "#8d8079"; ctx.font = "14px -apple-system,sans-serif";
    ctx.fillText((latest && latest.msg) || "等待数据…", 24, 34);
    requestAnimationFrame(draw); return;
  }

  const pad = 10, labelW = 46, gap = 12;
  const rowH = (h - pad * 2 - gap * 3) / 4;
  ORDER.forEach((name, i) => {
    const y0 = pad + i * (rowH + gap);
    const x0 = labelW, x1 = w - pad;
    const mid = y0 + rowH / 2;

    ctx.strokeStyle = "#2f2724"; ctx.lineWidth = 1;
    ctx.beginPath(); ctx.moveTo(x0, mid); ctx.lineTo(x1, mid); ctx.stroke();
    ctx.strokeStyle = "#241e1b";
    ctx.beginPath(); ctx.moveTo(x0, y0); ctx.lineTo(x0, y0 + rowH); 
    ctx.moveTo(x1, y0); ctx.lineTo(x1, y0 + rowH); ctx.stroke();

    ctx.fillStyle = "#8d8079"; ctx.font = "11px ui-monospace,monospace";
    ctx.fillText(name, pad, mid + 4);

    const s = latest.series[name];
    if (!s || !s.length) return;
    let peak = 1;
    for (const v of s) peak = Math.max(peak, Math.abs(v));
    const scale = (rowH / 2 - 2) / peak;

    ctx.strokeStyle = COLORS[name]; ctx.lineWidth = 1.1;
    ctx.beginPath();
    s.forEach((v, j) => {
      const x = x0 + (x1 - x0) * j / (s.length - 1);
      const y = mid - v * scale;
      j ? ctx.lineTo(x, y) : ctx.moveTo(x, y);
    });
    ctx.stroke();
  });
  requestAnimationFrame(draw);
}

function updateUI(d) {
  if (!d.ok) {
    document.getElementById("contact").textContent = d.msg || "等待数据…";
    document.getElementById("contact").className = "err";
    return;
  }
  document.getElementById("proto").textContent = "协议 " + d.protocol;
  document.getElementById("stat").textContent = d.elapsed.toFixed(1) + " 秒 / " + d.total + " 样本";
  document.getElementById("rms").textContent = d.rms.toFixed(1);
  const c = document.getElementById("contact");
  c.textContent = d.contact; c.className = d.bad ? "err" : "ok";

  const f = d.fear === null ? 0 : d.fear * 100;
  document.getElementById("fear").textContent = d.fear === null ? "--" : f.toFixed(1);
  document.getElementById("fearbar").style.width = Math.min(100, Math.max(0, f)) + "%";

  const bands = d.bands || {};
  const top = Math.max(...BAND_ORDER.map(k => bands[k] || 0), 1e-9);
  document.getElementById("bands").innerHTML = BAND_ORDER.map(k => {
    const v = bands[k] || 0;
    return `<div class="band"><span>${k}</span>
      <div class="track"><div class="fill" style="width:${(v / top * 100).toFixed(1)}%"></div></div>
      <span class="val">${v.toFixed(1)}</span></div>`;
  }).join("");

  document.getElementById("samples").textContent =
    (d.total / Math.max(d.elapsed, 1)).toFixed(0) + " 样本/秒";
}

const es = new EventSource("/stream");
es.onmessage = e => { latest = JSON.parse(e.data); updateUI(latest); };
es.onerror = () => {
  document.getElementById("stat").textContent = "连接中断，重试中…";
};

resize(); draw();
</script>
</body>
</html>
"""


class Handler(BaseHTTPRequestHandler):
    def log_message(self, fmt, *args):  # 静默 HTTP 日志
        pass

    def do_GET(self):
        if self.path in ("/", "/index.html"):
            body = PAGE.encode()
            self.send_response(200)
            self.send_header("Content-Type", "text/html; charset=utf-8")
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)
            return

        if self.path == "/stream":
            self.send_response(200)
            self.send_header("Content-Type", "text/event-stream; charset=utf-8")
            self.send_header("Cache-Control", "no-cache")
            self.send_header("Connection", "keep-alive")
            self.send_header("X-Accel-Buffering", "no")
            self.end_headers()
            try:
                while True:
                    payload = json.dumps(build_frame(), ensure_ascii=False)
                    self.wfile.write(f"data: {payload}\n\n".encode())
                    self.wfile.flush()
                    time.sleep(TICK)
            except (BrokenPipeError, ConnectionResetError):
                return
            return

        self.send_error(404)


def game_pusher(link):
    """把同一份 EEG 推算出的紧张度持续推给游戏（游戏连到 9000 才开始收）。"""
    while not STATE["stop"]:
        rec = STATE["rec"]
        if rec is not None and rec.last_push and time.time() - rec.last_push < 3:
            fear = rec.est.estimate()
            if fear is not None:
                link.send(fear)
        time.sleep(0.25)


def scan_muses():
    """扫描附近的 muse 设备，返回 [(name, address), ...]。"""
    import contextlib
    import io

    from muselsl import list_muses

    buf = io.StringIO()
    try:
        with contextlib.redirect_stdout(buf):
            found = list_muses() or []
    except Exception as e:
        print(f"[live] 扫描失败: {e}", flush=True)
        return []
    return [(m.get("name") or "", m.get("address") or "") for m in found]


def connect_in_background(address, model):
    """常驻守护线程：负责连接、掉线检测和自动重连，直到进程退出。"""
    rec = Recorder()
    STATE["rec"] = rec

    def on_eeg(data, ts):
        rec.push(data)

    while not STATE["stop"]:
        # ---------- 已连接：做健康检查 ----------
        if STATE["device"] is not None:
            idle = time.time() - max(rec.last_push, rec.started)
            if idle > 8:
                print(f"[live] {idle:.0f} 秒没有数据，判定掉线，准备重连", flush=True)
                STATE["error"] = "头环断开，正在自动重连…"
                try:
                    STATE["device"].stop()
                    STATE["device"].disconnect()
                except Exception:
                    pass
                STATE["device"] = None
                STATE["protocol"] = "-"
                time.sleep(1)
            else:
                time.sleep(0.5)
            continue

        # ---------- 未连接：找设备并尝试 ----------
        STATE["attempt"] += 1
        candidates = []
        if address:
            cached = STATE.get("last_good")
            if cached and cached != address:
                candidates.append(("(上次成功)", cached))
            candidates.append(("(首选)", address))

        for name, addr in scan_muses():
            if addr and all(addr != a for _, a in candidates):
                print(f"[live] 扫描到 {name} {addr}", flush=True)
                candidates.append((name, addr))

        if not candidates:
            STATE["error"] = "没有发现任何 Muse 头环 —— 请确认头环已开机、手机 App 已退出"
            print(f"[live] {STATE['error']}", flush=True)
        else:
            connected = False
            for name, addr in candidates[:5]:
                if STATE["stop"]:
                    return
                try:
                    device = connect_device(addr, model=model, callback_eeg=on_eeg, retries=1)
                    device.start()
                    impl = getattr(device, "_impl", device)
                    STATE["device"] = device
                    STATE["protocol"] = type(impl).__name__
                    STATE["current"] = f"{name} {addr}"
                    STATE["last_good"] = addr
                    STATE["error"] = ""
                    print(f"[live] 已连接 {name} {addr}（协议: {STATE['protocol']}）", flush=True)
                    connected = True
                    break
                except Exception as e:
                    print(f"[live] 连接 {name} {addr} 失败: {e}", flush=True)
            if not connected:
                STATE["error"] = "附近的头环都连不上 —— 请关闭手机 Muse App，或确认头环没有休眠"

        for _ in range(60):  # 6 秒后重试，期间可被中断
            if STATE["stop"]:
                return
            time.sleep(0.1)


def main():
    p = argparse.ArgumentParser(description="脑电波实时网页查看器")
    p.add_argument("-a", "--address", help="头环蓝牙地址")
    p.add_argument("--model", default="auto", choices=("auto", "athena", "legacy"))
    p.add_argument("--port", type=int, default=8850, help="网页端口，默认 8850（固定）")
    p.add_argument("--host", default="127.0.0.1")
    p.add_argument("--no-device", action="store_true", help="只起网页，不连头环（联调前端用）")
    p.add_argument("--no-game", action="store_true", help="不向游戏输出压力数据")
    p.add_argument("--game-port", type=int, default=GAME_PORT, help="游戏端口，默认 9000")
    args = p.parse_args()

    address = args.address
    if not args.no_device:
        if address:
            print(f"[live] 首选地址 {address}", flush=True)
        else:
            print("[live] 未指定地址，启动后在后台自动扫描头环", flush=True)

    try:
        server = ThreadingHTTPServer((args.host, args.port), Handler)
    except OSError as e:
        print(f"[live] 端口 {args.port} 无法绑定: {e}", flush=True)
        print("[live] 换一个端口重试，例如 --port 8771", flush=True)
        return 1

    server.daemon_threads = True
    print(f"[live] 打开 http://{args.host}:{args.port}  （Ctrl+C 结束）", flush=True)

    if not args.no_device and STATE["error"] == "":
        threading.Thread(target=connect_in_background, args=(address, args.model), daemon=True).start()

    # 同一个头环连接同时供网页和游戏使用，避免两边抢占 BLE
    link = None
    if not args.no_game:
        link = GameLink(port=args.game_port)
        threading.Thread(target=game_pusher, args=(link,), daemon=True).start()
        print(f"[live] 同时向游戏输出压力数据（端口 {args.game_port}，游戏里选「辅助模式」）", flush=True)

    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
    finally:
        STATE["stop"] = True
        if link is not None:
            link.running = False
        server.shutdown()
        if STATE["device"] is not None:
            try:
                STATE["device"].stop()
                STATE["device"].disconnect()
            except Exception:
                pass
        if STATE["rec"] is not None:
            STATE["rec"].close()
    return 0


if __name__ == "__main__":
    sys.exit(main())
