"""怪物受伤咆哮合成器。

无外部音频模型，纯 DSP：声门脉冲源 + 三共振峰喉腔 + 粗糙度抖动 +
气息噪声 + 非线性失真 + 短混响。
"""
import numpy as np
from scipy.io import wavfile
from scipy.signal import butter, sosfilt, lfilter

SR = 44100


def band(x, lo, hi, order=2):
    sos = butter(order, [lo, hi], btype="band", fs=SR, output="sos")
    return sosfilt(sos, x)


def lowpass(x, fc, order=2):
    sos = butter(order, fc, btype="low", fs=SR, output="sos")
    return sosfilt(sos, x)


def reverb(x, mix=0.28, decay=0.42):
    """Schroeder 式短混响：4 个并联梳状 + 2 个串联全通。"""
    d = [int(SR * t) for t in (0.0297, 0.0371, 0.0411, 0.0437)]
    wet = np.zeros_like(x)
    for delay in d:
        buf = np.zeros(delay)
        y = np.zeros_like(x)
        idx = 0
        for i in range(len(x)):
            v = buf[idx]
            y[i] = v
            buf[idx] = x[i] + v * decay
            idx = (idx + 1) % delay
        wet += y
    wet /= len(d)
    for g in (0.005, 0.0017):
        delay = int(SR * g * 10)
        if delay < 1:
            continue
        y = np.zeros_like(wet)
        for i in range(len(wet)):
            y[i] = -0.7 * wet[i] + (wet[i - delay] if i >= delay else 0.0) + 0.7 * (y[i - delay] if i >= delay else 0.0)
        wet = y
    return (1 - mix) * x + mix * wet


def formant_source(phase, rng, n):
    """声门源：轻微脉冲化锯齿 + 周期性闭合抖动。"""
    saw = 2.0 * ((phase / (2 * np.pi)) % 1.0) - 1.0
    # 声门闭合脉冲：让谐波更"厚"
    pulse = np.exp(-6.0 * ((phase / (2 * np.pi)) % 1.0)) - 0.35
    return 0.65 * saw + 0.45 * pulse


def make_roar(seed, dur, f_hi, f_low, drop_k, growl_hz, growl_amt,
              formants, breath_amt, drive, tail_hits=0, tail_gap=0.0,
              mix=(0.92, 0.40, 1.15, 1.55)):
    n = int(dur * SR)
    t = np.arange(n) / SR
    rng = np.random.default_rng(seed)

    # 基频：受伤是"往下掉"，指数下坠而不是线性
    f0 = f_low + (f_hi - f_low) * np.exp(-drop_k * t)
    # 抖动（人声/野兽喉咙的不稳）
    jit = lowpass(rng.normal(size=n), 24.0) * 40.0
    jit = 1.0 + np.clip(jit, -0.09, 0.09) + 0.025 * np.sin(2 * np.pi * 5.2 * t)
    phase = 2 * np.pi * np.cumsum(f0 * jit) / SR

    src = formant_source(phase, rng, n)

    # 粗糙度：低频幅度调制 = 撕裂感的核心
    rough = 1.0 + growl_amt * np.sin(2 * np.pi * growl_hz * t + rng.uniform(0, 6.28))
    rough *= 1.0 + 0.35 * growl_amt * np.sin(2 * np.pi * (growl_hz * 1.63) * t)
    src = src * rough

    # 喉腔共振峰
    voiced = np.zeros(n)
    for fc, q_lo, q_hi, gain in formants:
        voiced += gain * band(src, fc * q_lo, fc * q_hi, order=2)
    voiced = lowpass(voiced, 4200.0)

    # 胸腔低频体：怪物咆哮的重量在这里
    chest = lowpass(src, 220.0, order=4)
    sub = lowpass(src, 105.0, order=4)

    # 气息：嘶哑的肺音，随粗糙度呼吸
    breath = band(rng.normal(size=n), 220.0, 3200.0)
    breath_env = 0.55 + 0.45 * np.sin(2 * np.pi * 2.7 * t + 1.1)
    breath = breath * breath_env * breath_amt

    x = mix[0] * chest + mix[1] * sub + mix[2] * voiced + mix[3] * breath

    # 非线性失真：喉咙撕裂
    x = x / (np.max(np.abs(x)) + 1e-9)
    x = np.tanh(drive * x) / np.tanh(drive)

    # 包络：3ms 起音 → 维持 → 尾部抽搐
    a = int(0.004 * SR)
    env = np.ones(n)
    env[:a] = np.linspace(0, 1, a) ** 1.6
    rel = int(0.30 * dur * SR)
    env[-rel:] *= np.linspace(1, 0, rel) ** 1.4
    # 中段抽搐：声音被疼痛打断
    for k in range(2):
        pos = int(dur * (0.42 + 0.13 * k) * SR)
        width = int(0.035 * SR)
        if pos + width < n:
            env[pos:pos + width] *= np.linspace(1, 0.35, width)

    x = x * env

    # 受伤尾音：声带被掐住的短促余吼
    if tail_hits:
        for k in range(tail_hits):
            start = int((dur - tail_gap * (k + 1)) * SR)
            if start <= 0:
                continue
            ln = int(0.11 * SR)
            if start + ln > n:
                ln = n - start
            seg_t = np.arange(ln) / SR
            f_tail = f_low * (0.92 - 0.08 * k)
            ph = 2 * np.pi * f_tail * seg_t * (1 + 0.03 * np.sin(2 * np.pi * 7 * seg_t))
            seg = formant_source(ph, rng, ln)
            seg = np.tanh(4.0 * seg)
            seg_env = np.exp(-seg_t * 26.0) * (1 - np.exp(-seg_t * 400.0))
            x[start:start + ln] += 0.45 * seg * seg_env

    x = reverb(x, mix=0.26, decay=0.40)

    # 轻微软限幅 + 归一化到 -1 dBFS
    x = np.tanh(x * 1.15)
    x = x / (np.max(np.abs(x)) + 1e-9) * 0.891
    return x.astype(np.float32)


def save(name, x):
    pcm = (np.clip(x, -1, 1) * 32767).astype(np.int16)
    wavfile.write(name, SR, pcm)
    rms = np.sqrt(np.mean(x ** 2))
    peak = np.max(np.abs(x))
    print(f"{name}  时长 {len(x)/SR:.2f}s  峰值 {20*np.log10(peak+1e-9):.1f} dBFS  RMS {20*np.log10(rms+1e-9):.1f} dBFS")


if __name__ == "__main__":
    import os
    out = "outputs/audio/monster-hurt-roar"
    os.makedirs(out, exist_ok=True)

    # A：低沉兽类，短促下坠
    a = make_roar(
        seed=11, dur=1.45, f_hi=148.0, f_low=62.0, drop_k=3.1,
        growl_hz=27.0, growl_amt=0.55,
        formants=[(380, 0.72, 1.30, 1.0), (860, 0.80, 1.22, 0.55), (1750, 0.85, 1.18, 0.28)],
        breath_amt=0.30, drive=2.6, tail_hits=2, tail_gap=0.16,
    )
    save(f"{out}/monster_hurt_roar_A_low.wav", a)

    # B：尖厉怨灵，撕裂感强，下坠更快
    b = make_roar(
        seed=23, dur=1.85, f_hi=232.0, f_low=96.0, drop_k=2.2,
        growl_hz=34.0, growl_amt=0.72,
        formants=[(560, 0.74, 1.26, 1.0), (1250, 0.82, 1.20, 0.62), (2650, 0.86, 1.16, 0.34)],
        breath_amt=0.36, drive=3.2, tail_hits=3, tail_gap=0.15,
    )
    save(f"{out}/monster_hurt_roar_B_shriek.wav", b)

    # C：双段怒吼（吼—断气—余吼），洞窟空间感更重
    c = make_roar(
        seed=37, dur=2.35, f_hi=128.0, f_low=54.0, drop_k=2.6,
        growl_hz=23.0, growl_amt=0.62,
        formants=[(340, 0.70, 1.32, 1.0), (780, 0.78, 1.24, 0.58), (1600, 0.84, 1.20, 0.30)],
        breath_amt=0.30, drive=2.8, tail_hits=3, tail_gap=0.22,
    )
    save(f"{out}/monster_hurt_roar_C_double.wav", c)

    # D：电影感均衡版，中频肉感最足，适合当对峙主音效
    d = make_roar(
        seed=41, dur=1.70, f_hi=158.0, f_low=70.0, drop_k=2.9,
        growl_hz=29.0, growl_amt=0.60,
        formants=[(420, 0.70, 1.34, 1.0), (980, 0.76, 1.30, 0.92), (2050, 0.82, 1.22, 0.55)],
        breath_amt=0.32, drive=2.7, tail_hits=2, tail_gap=0.18,
        mix=(0.72, 0.30, 1.50, 1.65),
    )
    save(f"{out}/monster_hurt_roar_D_cinematic.wav", d)
