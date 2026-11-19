"""压力值估算 (EEG → 0-100) 与频带功率计算.

诚实边界(已同步到技术栈文档与 PRD):
    仅凭 EEG 频带功率推断"压力/应激"是**近似代理指标**, 不是临床意义的应激测量.
    本项目 MVP 只需要一个 0-100、可复现、可被策划调参的量, 所以采用:

      唤醒度代理 = beta / (alpha + theta)         警觉/紧张时 beta 相对升高
      自适应校准 = 启动后前 N 秒记录静息基线       个人差异巨大, 不校准根本没法用
      线性映射   = 高于基线 1 个标准差 ≈ +25 分    策划能直接看懂并调参
      一阶低通   = 抑制单帧抖动
      quality    = 电极接触/信号幅度是否可信      低质量时应降级, 而不是让画面乱跳

    若要更严格的应激指标, 后续应做多模态融合(HRV 心电/PPG + 皮肤电 EDA + EEG),
    这在 8 周课程项目里不现实, 已在文档中标注为研究限制.
"""

from __future__ import annotations

import math
import time

import numpy as np

#: 频带定义 (Hz)
BANDS: dict[str, tuple[float, float]] = {
    "delta": (1.0, 4.0),
    "theta": (4.0, 8.0),
    "alpha": (8.0, 13.0),
    "beta": (13.0, 30.0),
    "gamma": (30.0, 45.0),
}

EPS = 1e-9


def band_powers(signal: np.ndarray, fs: float) -> dict[str, float]:
    """单通道功率谱频带能量 (numpy FFT 实现, 不依赖 scipy).

    参数
        signal: 1D 或 2D (channels, samples); 2D 时逐通道求平均
        fs: 采样率 Hz
    返回
        {band: power}
    """
    x = np.asarray(signal, dtype=float)
    if x.ndim == 2:
        x = x.mean(axis=0)
    x = x[np.isfinite(x)]
    n = x.size
    if n < 16:
        return {k: 0.0 for k in BANDS}

    x = x - x.mean()
    window = np.hanning(n)
    spectrum = np.abs(np.fft.rfft(x * window)) ** 2
    freqs = np.fft.rfftfreq(n, d=1.0 / float(fs))

    out: dict[str, float] = {}
    for name, (lo, hi) in BANDS.items():
        mask = (freqs >= lo) & (freqs < hi)
        out[name] = float(spectrum[mask].sum())
    return out


def signal_quality(signal: np.ndarray) -> float:
    """粗糙的接触质量估计: 幅度落在合理区间且非饱和 / 非死线.

    这里的经验阈值需要按实际硬件标定(BrainFlow 输出单位随 board 不同).
    返回 0-1; 0.15 表示明显不可信.
    """
    x = np.asarray(signal, dtype=float)
    x = x[np.isfinite(x)]
    if x.size < 16:
        return 0.0
    rms = float(np.sqrt(np.mean(np.square(x))))
    if not math.isfinite(rms) or rms <= EPS:
        return 0.0
    if rms < 1.0 or rms > 5000.0:   # 电极脱落 / 饱和
        return 0.15
    if rms < 5.0:                   # 接触不良
        return 0.5
    return 1.0


class StressEstimator:
    """把连续 EEG 片段映射成 0-100 压力值.

    线程安全性: 仅在单线程(采集循环)中调用 update().
    """

    def __init__(self, fs: float = 256.0, baseline_sec: float = 20.0,
                 tau: float = 2.0, sd_span: float = 25.0):
        self.fs = float(fs)
        self.baseline_sec = float(baseline_sec)
        self.tau = float(tau)          # 低通时间常数(秒)
        self.sd_span = float(sd_span)  # 1 个标准差对应多少压力分
        self.value = 20.0              # 当前压力值(0-100), 校准期给个偏低初值

        self._calib_ratios: list[float] = []
        self._ratio_mean: float | None = None
        self._ratio_std: float | None = None
        self._last_ts: float | None = None

    # -- 状态 --------------------------------------------------------------- #

    @property
    def calibrated(self) -> bool:
        return self._ratio_mean is not None and self._ratio_std is not None

    @staticmethod
    def arousal_ratio(bands: dict[str, float]) -> float:
        """beta / (alpha + theta): 唤醒度代理指标."""
        return float(bands.get("beta", 0.0)) / (
            float(bands.get("alpha", 0.0)) + float(bands.get("theta", 0.0)) + EPS
        )

    # -- 主流程 ------------------------------------------------------------- #

    def update(self, signal: np.ndarray) -> tuple[float, float]:
        """喂入一段 EEG, 返回 (stress 0-100, quality 0-1)."""
        now = time.perf_counter()
        if self._last_ts is None:
            self._last_ts = now
        dt = max(1e-3, now - self._last_ts)
        self._last_ts = now

        quality = signal_quality(signal)
        if quality < 0.3:
            # 信号不可信: 保持当前值但明显降级, 让游戏侧自己决定怎么处理
            return self.value, quality

        bands = band_powers(signal, self.fs)
        ratio = self.arousal_ratio(bands)

        # 1) 校准期: 收集静息基线
        if not self.calibrated:
            self._calib_ratios.append(ratio)
            if len(self._calib_ratios) * dt >= self.baseline_sec and len(self._calib_ratios) >= 4:
                arr = np.asarray(self._calib_ratios, dtype=float)
                self._ratio_mean = float(arr.mean())
                self._ratio_std = float(arr.std() + EPS)
            return self.value, quality * 0.5      # 校准期报半可信

        # 2) z 分数 -> 线性映射
        z = (ratio - self._ratio_mean) / (self._ratio_std * 3.0 + EPS)
        target = max(0.0, min(100.0, 25.0 + self.sd_span * z))

        # 3) 一阶低通
        alpha = min(1.0, dt / self.tau)
        self.value += (target - self.value) * alpha
        self.value = max(0.0, min(100.0, self.value))
        return self.value, quality

    def reset_calibration(self) -> None:
        self._calib_ratios.clear()
        self._ratio_mean = None
        self._ratio_std = None
        self.value = 20.0
