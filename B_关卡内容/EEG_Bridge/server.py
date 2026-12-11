#!/usr/bin/env python3
"""EEG → 压力值 WebSocket 桥接服务.

为什么做进程外桥接, 而不是 Unity 原生插件:
    1. 不受 Unity 版本升级影响 —— 现在是 6000.6.6f1, 太新, 插件生态普遍没跟上
    2. Windows / macOS 不用分别编译原生库 —— 8 周课程项目没有这个预算
    3. 硬件 SDK 崩了不会带崩游戏: 断线只表现为"压力值回落", 游戏照常跑
    4. 同一份数据可同时喂给 MNE-Python 做录制与分析(你们已有 D:\\MNE 环境)

协议(文本帧 JSON, 默认 20 Hz 下行):
    {"seq":123,"t":12.345,"stress":42.5,"calm":57.5,"quality":0.98,
     "mode":"mock:rising","source":"mock","clients":1}

可选陀螺仪扩展(头环带 IMU 时才有这几个键, 没有时帧与上面完全一致):
    {...,"gyroYaw":12.5,"gyroPitch":-4.0,"gyroRoll":0.0,"gyroValid":true}
    单位「度」; yaw 右转为正, pitch 抬头为正. 超过 1.5s 收不到姿态即视为掉线,
    Unity 侧 GyroLookInput 会自动退回纯鼠标, 视角不跳、玩法不中断.

    真机接入: 启动加 --gyro-udp-port 9001, 头环 SDK 往 127.0.0.1:9001 发
    {"yaw":12.5,"pitch":-4.0,"roll":0.0} 即可, 不需要改 Unity 代码.
    无硬件验收: 启动加 --simulate-gyro, 桥会自己演一段缓慢摆头.

客户端可上行命令(可选, 让游戏事件反过来驱动信号源):
    {"cmd":"pulse","intensity":0.9}     触发一次惊吓峰值
    {"cmd":"mode","mode":"calm"}         切换 Mock 模式

用法:
    python -m bridge.server                       # Mock, 默认 rising
    python -m bridge.server --mode spike --hz 30
    python -m bridge.server --source brainflow --board 39 --serial COM3
    python -m bridge.server --simulate-gyro       # 无硬件验收「有陀螺仪」分支
    python -m bridge.server --gyro-udp-port 9001  # 接真头环姿态(SDK 发 UDP JSON)
运行中热键: 1=平静 2=逼近 3=惊吓 4=呼吸 5=噪声 | 空格=惊吓峰值 | q=退出
"""

from __future__ import annotations

import argparse
import asyncio
import json
import socket
import sys
import threading
import time
from pathlib import Path

if __package__ in (None, ""):                     # 允许 python bridge/server.py 直接跑
    sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
    from bridge import sources as sources_mod     # type: ignore
else:
    from . import sources as sources_mod

try:                                              # websockets >= 14 新 API
    from websockets.asyncio.server import serve as ws_serve
except ImportError:                               # 兼容旧版
    from websockets.server import serve as ws_serve  # type: ignore

from .sources import StressSource

HOTKEYS = {"1": "calm", "2": "rising", "3": "spike", "4": "breath", "5": "noise"}


# --------------------------------------------------------------------------- #
# 可选: 头环陀螺仪姿态入口 (UDP)
# --------------------------------------------------------------------------- #


class GyroUdpReceiver:
    """接收头环 SDK 发来的姿态 JSON; 超时没数据即视为「没有陀螺仪」.

    不写死某一家 SDK: 不同头环输出欧拉角 / 四元数 / 角速度的格式都不同,
    统一接入点定为「谁都能发的一行 UDP JSON」, 厂商适配留在 SDK 侧的小脚本里.
    """

    def __init__(self, port: int | None, stale_after: float = 1.5):
        self._stale = float(stale_after)
        self._latest = (0.0, 0.0, 0.0)
        self._last = -1e9
        self._lock = threading.Lock()
        self._sock = None
        self._thread = None
        if not port:
            return
        sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        sock.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
        sock.bind(("127.0.0.1", int(port)))
        sock.settimeout(0.5)
        self._sock = sock
        self._thread = threading.Thread(target=self._loop, daemon=True)
        self._thread.start()
        print(f"[bridge] 陀螺仪 UDP 入口: 127.0.0.1:{port}")

    def _loop(self) -> None:
        while self._sock is not None:
            try:
                data, _addr = self._sock.recvfrom(2048)
            except socket.timeout:
                continue
            except OSError:
                return
            try:
                obj = json.loads(data.decode("utf-8"))
                yaw = float(obj.get("yaw", 0.0))
                pitch = float(obj.get("pitch", 0.0))
                roll = float(obj.get("roll", 0.0))
            except (ValueError, TypeError, AttributeError):
                continue
            with self._lock:
                self._latest = (yaw, pitch, roll)
                self._last = time.perf_counter()

    def read(self):
        """返回 (yaw, pitch, roll, valid)。超过 stale_after 无新包则 valid=False。"""
        with self._lock:
            if self._thread is None or time.perf_counter() - self._last > self._stale:
                return 0.0, 0.0, 0.0, False
            yaw, pitch, roll = self._latest
            return yaw, pitch, roll, True

    def stop(self) -> None:
        sock, self._sock = self._sock, None
        if sock is not None:
            try:
                sock.close()
            except OSError:
                pass


# --------------------------------------------------------------------------- #
# 桥接核心
# --------------------------------------------------------------------------- #


class Bridge:
    def __init__(self, source: StressSource, hz: float = 20.0,
                 gyro: GyroUdpReceiver | None = None):
        self.source = source
        self.period = 1.0 / max(0.5, float(hz))
        self.clients: set = set()
        self.seq = 0
        self.t0 = time.perf_counter()
        self._stop = asyncio.Event()
        self.gyro = gyro

    # -- 连接 --------------------------------------------------------------- #

    async def handler(self, websocket, *_ignored):
        """同时兼容新版 handler(ws) 与旧版 handler(ws, path)."""
        self.clients.add(websocket)
        print(f"[bridge] 客户端接入: {getattr(websocket, 'remote_address', '?')} "
              f"(当前 {len(self.clients)} 个)")
        try:
            async for message in websocket:
                self._on_command(message)
        except Exception as exc:                      # 客户端异常断开是常态
            print(f"[bridge] 客户端断开: {exc!r}")
        finally:
            self.clients.discard(websocket)
            print(f"[bridge] 剩余客户端: {len(self.clients)}")

    def _on_command(self, message) -> None:
        """处理 Unity 侧上行命令, 失败一律忽略(不能因为一条坏消息打断推流)."""
        try:
            cmd = json.loads(message)
        except (TypeError, ValueError):
            return
        if not isinstance(cmd, dict):
            return
        name = cmd.get("cmd")
        if name == "pulse":
            self.source.pulse(float(cmd.get("intensity", 1.0)))
            print("[bridge] 收到 pulse -> 手动惊吓峰值")
        elif name == "mode":
            ok = self.source.set_mode(str(cmd.get("mode", "")))
            print(f"[bridge] 收到 mode={cmd.get('mode')!r} -> {'成功' if ok else '不支持'}")

    # -- 推流 --------------------------------------------------------------- #

    async def ticker(self) -> None:
        nxt = time.perf_counter()
        while not self._stop.is_set():
            sample = self.source.read()
            if self.gyro is not None:
                gy, gp, gr, ok = self.gyro.read()
                if ok:
                    sample.gyro_yaw = gy
                    sample.gyro_pitch = gp
                    sample.gyro_roll = gr
                    sample.gyro_valid = True
            payload = json.dumps(
                sample.to_json_dict(self.seq, time.perf_counter() - self.t0,
                                    self.source.name, len(self.clients)),
                ensure_ascii=False,
            )
            self.seq += 1
            if self.clients:
                await asyncio.gather(
                    *(self._send(c, payload) for c in list(self.clients)),
                    return_exceptions=True,
                )
            nxt += self.period
            await asyncio.sleep(max(0.0, nxt - time.perf_counter()))

    @staticmethod
    async def _send(client, payload: str) -> None:
        try:
            await client.send(payload)
        except Exception:
            pass                                       # handler 里的 finally 会清理

    def stop(self) -> None:
        self._stop.set()


# --------------------------------------------------------------------------- #
# 控制台热键(现场彩排/演示用)
# --------------------------------------------------------------------------- #


def console_loop(source: StressSource, bridge: Bridge) -> None:
    print("[bridge] 热键: 1=平静 2=逼近 3=惊吓 4=呼吸 5=噪声 | 空格=惊吓峰值 | q=退出")
    try:
        import msvcrt                                   # Windows
    except ImportError:
        msvcrt = None                                   # type: ignore

    while not bridge._stop.is_set():
        try:
            if msvcrt is not None:
                if not msvcrt.kbhit():
                    time.sleep(0.05)
                    continue
                ch = msvcrt.getch().decode("utf-8", "ignore")
            else:
                ch = sys.stdin.read(1)
                if not ch:
                    break
        except Exception:
            return

        if ch == "q":
            print("[bridge] 收到 q, 退出")
            bridge.stop()
            return
        if ch == " ":
            source.pulse(1.0)
            print("[bridge] 手动惊吓峰值")
            continue
        if ch in HOTKEYS and source.set_mode(HOTKEYS[ch]):
            print(f"[bridge] 模式 -> {HOTKEYS[ch]}")


# --------------------------------------------------------------------------- #
# 入口
# --------------------------------------------------------------------------- #


def build_source(args) -> StressSource:
    if args.source == "brainflow":
        src = sources_mod.BrainFlowSource(board_id=args.board, serial_port=args.serial,
                                          baseline_sec=args.baseline)
    else:
        src = sources_mod.MockSource(mode=args.mode, seed=args.seed, tau=args.tau,
                                     simulate_gyro=args.simulate_gyro)
    return src


async def main_async(args) -> int:
    source = build_source(args)
    source.start()
    gyro = GyroUdpReceiver(args.gyro_udp_port)
    bridge = Bridge(source, hz=args.hz, gyro=gyro)

    print(f"[bridge] source={source.name} hz={args.hz:g} "
          f"监听 ws://{args.host}:{args.port}")
    threading.Thread(target=console_loop, args=(source, bridge), daemon=True).start()

    async with ws_serve(bridge.handler, args.host, args.port,
                        ping_interval=20, ping_timeout=20, max_size=None):
        ticker = asyncio.create_task(bridge.ticker())
        try:
            await ticker
        except asyncio.CancelledError:
            pass
        finally:
            ticker.cancel()

    source.stop()
    gyro.stop()
    print(f"[bridge] 已停止, 共推送 {bridge.seq} 帧")
    return 0


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description="EEG → 压力值 WebSocket 桥接服务")
    parser.add_argument("--source", choices=["mock", "brainflow"], default="mock")
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=8765)
    parser.add_argument("--hz", type=float, default=20.0, help="下行推流频率, 默认 20")
    env = parser.add_argument_group("Mock")
    env.add_argument("--mode", choices=list(sources_mod.MOCK_MODES), default="rising")
    env.add_argument("--seed", type=int, default=None)
    env.add_argument("--tau", type=float, default=0.8, help="平滑时间常数(秒)")
    hw = parser.add_argument_group("BrainFlow 真硬件")
    hw.add_argument("--board", type=int, default=None, help="BrainFlow board_id, 默认 Muse 2")
    hw.add_argument("--serial", default="", help="串口, 如 COM3")
    hw.add_argument("--baseline", type=float, default=20.0, help="静息校准秒数")
    imu = parser.add_argument_group("陀螺仪视角（可选，不开启则游戏走纯鼠标）")
    imu.add_argument("--simulate-gyro", action="store_true",
                     help="无硬件时模拟缓慢摆头，用于验收「有陀螺仪」分支")
    imu.add_argument("--gyro-udp-port", type=int, default=None,
                     help="头环 SDK 往 127.0.0.1:该端口发 {yaw,pitch,roll}（度）")
    args = parser.parse_args(argv)

    try:
        return asyncio.run(main_async(args))
    except KeyboardInterrupt:
        print("\n[bridge] Ctrl+C 退出")
        return 0


if __name__ == "__main__":
    raise SystemExit(main())
