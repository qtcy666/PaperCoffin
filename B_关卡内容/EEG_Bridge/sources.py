"""压力信号来源层.

设计原则: 游戏侧(C#)只认 WebSocket 上的 0-100 压力值, 所有"硬件差异"都被这一层吸收.
换头环 = 换一个实现类, 游戏代码零改动.

    MockSource       无硬件, 用可控曲线"演"恐怖节奏 (开发/美术/答辩演示都用它)
    BrainFlowSource  真硬件, 走 BrainFlow 统一 API (Muse / OpenBCI / BrainBit 等都在这条路上)

为什么 Mock 是必需品而不是玩具:
  硬件还没到货, 但恐怖节奏设计、后处理强度、音效触发全都要一个真实的压力输入才能调.
  Mock 让"压力值驱动游戏表现"这条主链路今天就能端到端跑通并被策划调参.
"""

from __future__ import annotations

import math
import random
import threading
import time
from dataclasses import dataclass

import numpy as np

# --------------------------------------------------------------------------- #
# 对外契约
# --------------------------------------------------------------------------- #


@dataclass
class StressSample:
    """一帧压力数据. 这是 Python 侧与 Unity 侧之间唯一的共享概念.

    gyro_* 是可选扩展: 头环带陀螺仪时填, gyro_valid=False 时 to_json_dict
    完全不输出这几个键 —— 旧客户端 / 旧桥收到的帧与扩展前逐字节一致.
    """

    stress: float = 0.0   # 0-100, 游戏侧真正需要的量
    calm: float = 0.0     # 0-100, 放松度(反向指标, 呼吸引导玩法用)
    quality: float = 1.0  # 0-1, 信号可信度; 低质量时游戏侧应降级而不是乱跳
    mode: str = ""        # 当前模式/来源描述, 调试与日志用
    gyro_yaw: float = 0.0    # 头部偏航角(度), 右转为正
    gyro_pitch: float = 0.0  # 头部俯仰角(度), 抬头为正
    gyro_roll: float = 0.0   # 横滚角(度), 预留
    gyro_valid: bool = False # 本帧是否带有效姿态; False = 无陀螺仪 / 已掉线

    def to_json_dict(self, seq: int, t: float, source: str, clients: int = 0) -> dict:
        payload = {
            "seq": seq,
            "t": round(t, 3),
            "stress": round(self.stress, 2),
            "calm": round(self.calm, 2),
            "quality": round(self.quality, 3),
            "mode": self.mode,
            "source": source,
            "clients": clients,
        }
        if self.gyro_valid:
            payload.update({
                "gyroYaw": round(self.gyro_yaw, 2),
                "gyroPitch": round(self.gyro_pitch, 2),
                "gyroRoll": round(self.gyro_roll, 2),
                "gyroValid": True,
            })
        return payload


class StressSource:
    """所有来源的基类. 子类只需实现 read()."""

    name = "base"

    def start(self) -> None:  # noqa: D401
        """打开硬件/初始化状态."""
        return None

    def stop(self) -> None:
        """释放硬件."""
        return None

    def read(self) -> StressSample:
        raise NotImplementedError

    def set_mode(self, mode: str) -> bool:
        """运行时切换模式(Mock 用). 返回是否生效."""
        return False

    def pulse(self, intensity: float = 1.0) -> None:
        """手动触发一次惊吓峰值(Mock 用; 现场彩排/演示很需要)."""
        return None


# --------------------------------------------------------------------------- #
# Mock: 可控的假 EEG
# --------------------------------------------------------------------------- #

MOCK_MODES = ("calm", "rising", "spike", "breath", "noise")


class MockSource(StressSource):
    """无硬件的压力信号发生器.

    模式:
      calm    守夜静坐: 缓慢低幅波动 ~18-28
      rising  恐怖逼近: 60s 一周期, 20 -> 88 再回落(用来调"张力爬升"曲线)
      spike   惊吓: 平时 ~25, 每 8-15s 随机一个 ~95 峰值, 2s 内衰减
      breath  呼吸引导: 4s 一次正弦, 40 ± 25
      noise   随机游走: 压测客户端/断线重连用
    """

    name = "mock"

    def __init__(self, mode: str = "rising", seed: int | None = None, tau: float = 0.8,
                 simulate_gyro: bool = False):
        if mode not in MOCK_MODES:
            raise ValueError(f"未知 mock 模式: {mode!r}, 可选: {MOCK_MODES}")
        self._mode = mode
        self._rng = random.Random(seed)
        self._tau = float(tau)          # 一阶低通时间常数(秒): 越大越平滑
        self._value = 20.0
        self._t0 = time.perf_counter()
        self._last = self._t0
        self._next_spike = 0.0          # spike 模式下下一次峰值的时间戳
        self._spike_peak_t = -999.0     # 最近一次峰值时间
        self._spike_peak_v = 0.0
        self._manual = 0.0              # 手动 pulse 的剩余强度
        self._simulate_gyro = simulate_gyro  # 无硬件时验证「有陀螺仪」分支
        self._lock = threading.Lock()

    # -- 内部 ------------------------------------------------------------- #

    def _target(self, t: float) -> float:
        if self._mode == "calm":
            return 23.0 + 5.0 * math.sin(2.0 * math.pi * t / 25.0)

        if self._mode == "rising":
            phase = (t % 60.0) / 60.0
            if phase < 0.6:
                return 20.0 + 68.0 * (phase / 0.6) ** 1.4
            return 88.0 - 68.0 * ((phase - 0.6) / 0.4)

        if self._mode == "spike":
            base = 25.0 + 4.0 * math.sin(2.0 * math.pi * t / 17.0)
            age = t - self._spike_peak_t
            if age < 1.5:
                # 峰值指数衰减 + 一点过冲抖动
                return base + (self._spike_peak_v - base) * math.exp(-age / 0.45)
            if t >= self._next_spike:
                self._spike_peak_t = t
                self._spike_peak_v = 92.0 + self._rng.uniform(0.0, 8.0)
                self._next_spike = t + self._rng.uniform(8.0, 15.0)
            return base

        if self._mode == "breath":
            return 40.0 + 25.0 * math.sin(2.0 * math.pi * t / 4.0)

        # noise
        return 50.0 + self._rng.uniform(-35.0, 35.0)

    # -- 接口 ------------------------------------------------------------- #

    def read(self) -> StressSample:
        now = time.perf_counter()
        t = now - self._t0
        with self._lock:
            dt = max(1e-3, now - self._last)
            self._last = now

            target = self._target(t)
            if self._manual > 0.0:
                target = max(target, 100.0 * self._manual)
                self._manual = max(0.0, self._manual - dt / 1.5)

            alpha = min(1.0, dt / self._tau)
            self._value += (target - self._value) * alpha
            value = max(0.0, min(100.0, self._value))
            mode = self._mode

        # Mock 信号永远"可信", 但刻意留一点抖动, 让客户端必须真实处理 quality 字段
        sample = StressSample(
            stress=value,
            calm=100.0 - value,
            quality=0.97 + 0.03 * self._rng.random(),
            mode=f"mock:{mode}",
        )
        if self._simulate_gyro:
            sample.gyro_yaw = 22.0 * math.sin(t * 0.55)
            sample.gyro_pitch = 12.0 * math.sin(t * 0.37 + 0.8)
            sample.gyro_valid = True
        return sample

    def set_mode(self, mode: str) -> bool:
        if mode not in MOCK_MODES:
            return False
        with self._lock:
            self._mode = mode
            self._next_spike = 0.0
        return True

    def pulse(self, intensity: float = 1.0) -> None:
        with self._lock:
            self._manual = max(self._manual, min(1.0, max(0.05, float(intensity))))


# --------------------------------------------------------------------------- #
# 真硬件: BrainFlow
# --------------------------------------------------------------------------- #


class BrainFlowSource(StressSource):
    """真硬件来源, 经 BrainFlow 统一 API.

    硬件到货后要改的只有两处: board_id 与 serial_port.
    桥接协议与 Unity 侧代码都不用动 —— 这正是进程外桥接的价值.

    用法示例:
        BrainFlowSource(board_id=BoardIds.MUSE_2_BOARD.value)
        BrainFlowSource(board_id=BoardIds.CYTON_BOARD.value, serial_port="COM3")
    """

    name = "brainflow"

    def __init__(self, board_id: int | None = None, serial_port: str = "",
                 window_sec: float = 2.0, baseline_sec: float = 20.0):
        # 延迟导入: 没有硬件/依赖时也能 import 本模块跑 Mock
        from brainflow.board_shim import BoardIds, BoardShim, BrainFlowInputParams

        from .stress_model import StressEstimator

        if board_id is None:
            board_id = BoardIds.MUSE_2_BOARD.value   # ← 换硬件只改这一行的默认值
        self._board_id = int(board_id)

        self._params = BrainFlowInputParams()
        if serial_port:
            self._params.serial_port = serial_port

        self._BoardShim = BoardShim
        self._board = None
        self._fs = float(BoardShim.get_sampling_rate(self._board_id))
        self._eeg_channels = list(BoardShim.get_eeg_channels(self._board_id))
        self._window = max(16, int(self._fs * float(window_sec)))
        self._estimator = StressEstimator(fs=self._fs, baseline_sec=baseline_sec)

        if not self._eeg_channels:
            raise RuntimeError(f"board {self._board_id} 没有 EEG 通道, 请检查 board_id")

    def start(self) -> None:
        self._board = self._BoardShim(self._board_id, self._params)
        self._board.prepare_session()
        self._board.start_stream()
        print(f"[bridge] BrainFlow 已启动 board={self._board_id} fs={self._fs:g}Hz "
              f"eeg_channels={len(self._eeg_channels)}")

    def stop(self) -> None:
        if self._board is None:
            return
        try:
            self._board.stop_stream()
        finally:
            self._board.release_session()
            self._board = None

    def read(self) -> StressSample:
        if self._board is None:
            return StressSample(stress=0.0, calm=0.0, quality=0.0, mode="brainflow:stopped")

        data = self._board.get_current_board_data(self._window)   # shape (channels, samples)
        if data is None or data.shape[1] < 16:
            return StressSample(stress=self._estimator.value, calm=100.0 - self._estimator.value,
                                quality=0.0, mode="brainflow:no-data")

        # 取通道数最多的一组电极(单通道头环也走得通)
        rows = [r for r in range(data.shape[0]) if r < len(data)]
        eeg_rows = [c for c in self._eeg_channels if c < data.shape[0]]
        if not eeg_rows:
            eeg_rows = rows[:1]

        signals = np.vstack([np.asarray(data[r], dtype=float) for r in eeg_rows])
        stress, quality = self._estimator.update(signals)
        return StressSample(
            stress=stress,
            calm=100.0 - stress,
            quality=quality,
            mode=f"brainflow:board{self._board_id}",
        )
