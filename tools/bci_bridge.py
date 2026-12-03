#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Xmuse / Muse 头环 -> 《纸灵》脑机桥

链路:
    Muse 头环 --BLE--> muselsl --> 本脚本(EEG -> 紧张度) --TCP--> 游戏 BCIClient(127.0.0.1:9000)

游戏端协议(已内置, 无需改 Unity):
    每行一个 JSON: {"fear": 0.0~1.0, "target": "left|right|center|none", "blink": bool, "jaw": bool}
    blink/jaw 是睡意之外的单次确认事件；旧版游戏会忽略这两个字段。

支持头环型号:
    - Muse 2 / Muse S (经典协议, 12 行 = 4 通道 x 3 采样)
    - Muse S Athena / Xmuse (Athena 协议, (4 通道, n 采样), 自动探测)

用法:
    python3 tools/bci_bridge.py --simulate           # 无头环: 发送模拟数据, 先验证游戏链路
    python3 tools/bci_bridge.py --simulate --simulate-blink  # 无头环测试纯脑机扫描+确认
    python3 tools/bci_bridge.py --list               # 只扫描, 列出附近头环
    python3 tools/bci_bridge.py                      # 自动扫描并连接头环(自动识别型号)
    python3 tools/bci_bridge.py -a <地址>            # 指定设备地址
    python3 tools/bci_bridge.py --model athena       # 强制按 Athena 协议连接
    python3 tools/bci_bridge.py --host 0.0.0.0       # 跨机器联调：允许局域网游戏连入
"""

import argparse
import json
import queue
import socket
import sys
import threading
import time

import numpy as np

GAME_HOST = "127.0.0.1"
GAME_PORT = 9000
FS = 256.0          # Muse 采样率
WINDOW = int(FS)    # 1 秒分析窗口


# --------------------------------------------------------------------------
# 游戏连接（TCP 服务端，游戏作为客户端连入，断线自动等待重连）
#
#   方向很重要：Unity 端 BCIClient 用 TcpClient 主动连 127.0.0.1:9000，
#   所以这里必须是监听方（TcpListener）。两边都当客户端会永远连不上。
# --------------------------------------------------------------------------
class GameLink:
    def __init__(self, host=GAME_HOST, port=GAME_PORT):
        self.host, self.port = host, port
        self.q = queue.Queue(maxsize=50)
        self.conn = None
        self.running = True
        threading.Thread(target=self._run, daemon=True).start()

    def send(self, fear, target="none", blink=False, jaw=False):
        item = (float(fear), target, bool(blink), bool(jaw))
        try:
            self.q.put_nowait(item)
        except queue.Full:
            try:
                self.q.get_nowait()
            except queue.Empty:
                pass
            try:
                self.q.put_nowait(item)
            except queue.Full:
                pass

    def _run(self):
        srv = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        srv.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
        try:
            srv.bind((self.host, self.port))
        except OSError as e:
            print(f"[bridge] 端口 {self.port} 无法监听: {e}")
            print("[bridge] 是否已有另一个脑机桥在运行？先关掉它再试")
            self.running = False
            return
        srv.listen(1)
        srv.settimeout(1.0)
        print(f"[bridge] 已监听 {self.host}:{self.port}，等待游戏连入（游戏里选「辅助模式」）", flush=True)

        while self.running:
            try:
                if self.conn is None:
                    try:
                        conn, addr = srv.accept()
                    except socket.timeout:
                        continue
                    conn.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
                    self.conn = conn
                    print(f"[bridge] 游戏已连接（{addr[0]}）", flush=True)
                try:
                    fear, target, blink, jaw = self.q.get(timeout=1.0)
                except queue.Empty:
                    continue
                line = json.dumps({
                    "fear": round(fear, 4),
                    "target": target,
                    "blink": bool(blink),
                    "jaw": bool(jaw),
                }) + "\n"
                self.conn.sendall(line.encode("utf-8"))
            except Exception as e:
                if self.conn is not None:
                    print(f"[bridge] 游戏连接断开，等待重连: {e}", flush=True)
                try:
                    if self.conn is not None:
                        self.conn.close()
                except Exception:
                    pass
                self.conn = None
                time.sleep(0.5)
        try:
            srv.close()
        except Exception:
            pass


# --------------------------------------------------------------------------
# EEG 数据格式适配
#   经典 Muse 2 / Muse S: callback 给 (12, 3) = 4 通道 x 3 采样
#   Muse S Athena / Xmuse: callback 给 (4, n)  = 4 通道 x n 采样
# --------------------------------------------------------------------------
CHANNEL_ORDER = ("TP9", "AF7", "AF8", "TP10")


def split_eeg(data):
    """整理成 {通道名: 该包样本数组}；无法识别时返回 None。"""
    arr = np.asarray(data, dtype=float)
    if arr.ndim != 2:
        return None
    if arr.shape[0] == 12:
        return {n: arr[i * 3:(i + 1) * 3].reshape(-1) for i, n in enumerate(CHANNEL_ORDER)}
    if arr.shape[0] == 4:
        return {n: arr[i] for i, n in enumerate(CHANNEL_ORDER)}
    return None


# --------------------------------------------------------------------------
# EEG -> 紧张度
#   arousal = beta(13-30Hz) / (alpha(8-13Hz) + beta)   —— 越高越紧张
#   映射到 0~1 并做指数平滑；游戏侧还会再叠滑动平均 + 基线校准
# --------------------------------------------------------------------------
class StressEstimator:
    def __init__(self):
        self.buf = {c: [] for c in ("AF7", "AF8", "TP9", "TP10")}
        self.smoothed = 0.3
        self.last = 0.3
        self.pending_blink = False
        self.last_blink_at = 0.0

    def feed(self, channels):
        for name, values in channels.items():
            if name not in self.buf:
                continue
            self.buf[name].extend(float(v) for v in values)
            if len(self.buf[name]) > WINDOW * 2:
                del self.buf[name][:-WINDOW * 2]
        self._detect_blink()

    def _detect_blink(self):
        """用 AF7/AF8 的短时高幅伪迹检测眨眼；只产生一次边沿，0.5s 不应期。"""
        now = time.time()
        if now - self.last_blink_at < 0.5:
            return
        chunks = []
        for name in ("AF7", "AF8"):
            x = self.buf.get(name, [])
            if len(x) >= 16:
                chunks.append(np.asarray(x[-64:], dtype=float))
        if not chunks:
            return
        x = np.concatenate(chunks)
        x = x[np.isfinite(x)]
        if x.size < 16:
            return
        med = float(np.median(x))
        mad = float(np.median(np.abs(x - med))) + 1e-6
        peak = float(np.max(np.abs(x - med)))
        # 经验阈值：正常 EEG 起伏通常远低于 90；超过基线 8×MAD 也视为眨眼。
        if peak > max(90.0, 8.0 * mad):
            self.pending_blink = True
            self.last_blink_at = now

    def consume_blink(self):
        hit = self.pending_blink
        self.pending_blink = False
        return hit

    def estimate(self):
        # 注意：缓冲区刚起步时长度不足 WINDOW，频率轴必须按实际长度计算，
        # 否则 spec 与 freqs 长度不一致会 IndexError（真机连上约 0.5 秒即崩）。
        chunks = []
        for name in ("AF7", "AF8"):
            x = np.asarray(self.buf[name][-WINDOW:], dtype=float)
            if len(x) < WINDOW // 2:
                continue
            if not np.all(np.isfinite(x)):
                continue
            x = x - x.mean()
            if np.abs(x).max() == 0:
                continue
            chunks.append(x)
        if not chunks:
            return None
        n = min(len(x) for x in chunks)
        spectra = []
        for x in chunks:
            seg = x[-n:]
            spectra.append(np.abs(np.fft.rfft(seg * np.hanning(n))) ** 2)
        spec = np.mean(spectra, axis=0)
        freqs = np.fft.rfftfreq(n, 1.0 / FS)
        alpha = spec[(freqs >= 8) & (freqs <= 13)].mean()
        beta = spec[(freqs >= 13) & (freqs <= 30)].mean()
        ratio = float(beta / (alpha + beta + 1e-12))
        fear = (ratio - 0.40) / 0.30            # 经验映射, 后续可用基线调
        fear = float(min(max(fear, 0.0), 1.0))
        self.smoothed = 0.85 * self.smoothed + 0.15 * fear
        self.last = self.smoothed
        return self.last


# --------------------------------------------------------------------------
# 模拟数据源（无头环也能验证整条游戏链路）
# --------------------------------------------------------------------------
def run_simulate(link, simulate_blink=False):
    print("[bridge] 模拟模式：不需要头环，向游戏发送模拟紧张度")
    print("[bridge] 游戏里选「纯脑机扫描」即可测试扫描；--simulate-blink 会模拟眨眼确认")
    t = 0.0
    try:
        while True:
            # 缓慢呼吸节律 + 随机波动，模拟放松/紧张交替
            base = 0.35 + 0.22 * np.sin(t * 0.15) + 0.08 * np.sin(t * 0.7)
            noise = float(np.random.normal(0, 0.02))
            fear = min(max(base + noise, 0.02), 0.98)
            # 每 3 秒触发一次确认，方便无头环走通扫描流程。
            blink = simulate_blink and int(t / 3.0) != int(max(t - 0.25, 0.0) / 3.0)
            link.send(fear, "none", blink=blink)
            if int(t * 4) % 8 == 0:
                print(f"[bridge] fear={fear:.2f}" + ("  blink" if blink else ""))
            t += 0.25
            time.sleep(0.25)
    except KeyboardInterrupt:
        print("\n[bridge] 已停止")


# --------------------------------------------------------------------------
# 真实头环
# --------------------------------------------------------------------------
def scan_muses(timeout=10.0):
    """直接用 bleak 扫描 Muse。

    不用 muselsl.list_muses：它的 BleakBackend 在 PyInstaller 打包后会卡死
    （事件循环创建方式与冻结环境不兼容），而直接调用 bleak 在包内正常。
    """
    import asyncio

    from bleak import BleakScanner

    async def run():
        devs = await asyncio.wait_for(BleakScanner.discover(timeout=timeout), timeout=timeout + 20)
        found = []
        for d in devs:
            name = getattr(d, "name", "") or ""
            if "muse" not in name.lower():
                continue
            item = {"name": name, "address": d.address}
            rssi = getattr(d, "rssi", None)
            if rssi is not None:
                item["rssi"] = rssi
            found.append(item)
        return found

    return asyncio.run(run())


def pick_muse(address=None):
    print("[bridge] 扫描头环（约 10 秒，请确保头环开机且未被手机占用）...")
    try:
        muses = scan_muses() or []
    except Exception as e:  # 扫描偶尔会因蓝牙栈抖动失败，不应直接中断
        print(f"[bridge] 扫描出错: {e}")
        muses = []
    for m in muses:
        print(f"[bridge] 发现: {m.get('name')}  {m.get('address')}")
    if address:
        for m in muses:
            if str(m.get("address", "")).lower() == address.lower():
                return m
        # 头环刚被连接过时会短暂停止广播，此时仍可直接按地址连接
        print(f"[bridge] 扫描未见 {address}，直接尝试连接该地址")
        return {"address": address, "name": "(指定地址)"}
    return muses[0] if muses else None


def connect_device(address, model="auto", callback_eeg=None, preset=None, retries=2):
    """连接头环，返回已连接但未 start 的设备对象。

    model='auto' 时按 athena -> legacy 依次尝试：
    本项目用的 Xmuse 即 Muse S Athena，所以优先 Athena；
    不用 muselsl 自带 auto 探测，因为它会先连一次经典 Muse 特征并在部分固件上抛错，
    把设备的连接状态搞乱，反而影响随后的 Athena 重连。

    retries 是每种协议内的重试次数；头环被上一次连接占用后会短暂拒绝重连。
    """
    from muselsl.devices import create_device

    attempts = ["athena", "legacy"] if model == "auto" else [model]

    kwargs = {}
    if callback_eeg is not None:
        kwargs["callback_eeg"] = callback_eeg
    if preset:
        kwargs["preset"] = preset

    last = None
    for name in attempts:
        for attempt in range(max(1, retries)):
            try:
                dev = create_device(address, model=name, **kwargs)
                if dev.connect():
                    return dev
                last = f"{name}: connect() 返回 False"
            except Exception as e:
                last = f"{name}: {type(e).__name__}: {e}"
            if attempt + 1 < retries:
                time.sleep(3)
        print(f"[bridge] {name} 模式连接失败（{last}）", flush=True)
    raise RuntimeError(f"无法连接头环，最后错误: {last}")


def run_muse(args, link):
    target = pick_muse(args.address)
    if target is None:
        print("[bridge] 未发现头环。请确认：头环开机 / 未连接手机 App / 距离 Mac 1 米内")
        return 1

    if args.list_only:
        return 0

    est = StressEstimator()
    address = target["address"]
    print(f"[bridge] 连接 {target.get('name', '')} {address} (model={args.model}) ...")

    def on_eeg(data, timestamps):
        chans = split_eeg(data)
        if chans is not None:
            est.feed(chans)

    muse = connect_device(address, model=args.model, callback_eeg=on_eeg, preset=args.preset)
    muse.start()
    impl = getattr(muse, "_impl", muse)
    print(f"[bridge] 已连接（协议: {type(impl).__name__}），开始推算紧张度（Ctrl+C 停止）")

    last_print = 0.0
    try:
        while True:
            fear = est.estimate()
            blink = est.consume_blink()
            if fear is not None:
                link.send(fear, "none", blink=blink)
                now = time.time()
                if now - last_print > 2.0:
                    print(f"[bridge] fear={fear:.2f}")
                    last_print = now
            time.sleep(0.25)
    except KeyboardInterrupt:
        print("\n[bridge] 正在断开...")
    finally:
        try:
            muse.stop()
            muse.disconnect()
        except Exception:
            pass
    return 0


def main():
    p = argparse.ArgumentParser(description="Xmuse/Muse -> 纸灵 脑机桥")
    p.add_argument("--simulate", action="store_true", help="模拟模式（无头环）")
    p.add_argument("--simulate-blink", action="store_true", help="模拟模式每 3 秒发一次眨眼确认")
    p.add_argument("--list", dest="list_only", action="store_true", help="只扫描并列出附近头环")
    p.add_argument("-a", "--address", help="头环蓝牙地址")
    p.add_argument("--model", default="auto", choices=("auto", "athena", "legacy"),
                   help="协议: auto 自动探测(默认) / athena / legacy")
    p.add_argument("--preset", default=None, help="Muse preset（默认自动）")
    p.add_argument("--port", type=int, default=GAME_PORT, help="游戏端口，默认 9000")
    p.add_argument("--host", default=GAME_HOST,
                   help="监听地址；跨机器联调用 0.0.0.0，默认仅本机 127.0.0.1")
    args = p.parse_args()

    link = GameLink(host=args.host, port=args.port)
    if args.simulate:
        run_simulate(link, simulate_blink=args.simulate_blink)
        return 0
    try:
        return run_muse(args, link)
    except ImportError as e:
        print(f"[bridge] 缺少依赖: {e}")
        print("[bridge] 安装: pip install muselsl numpy")
        return 2


if __name__ == "__main__":
    sys.exit(main())
