# 03_EEG —— EEG 桥接层

《守灵》/ Paper Coffin 的脑电（EEG）接入层。**当前只做 Mock**：EEG 头环还没买，但"压力值驱动
恐怖表现"这条主链路从第一天起就要能端到端跑通，否则关卡、后处理、音效都没法调。

## 架构：为什么是进程外桥接

```
[EEG 头环]  --BrainFlow/LSL-->  [Python 桥接进程]  --WebSocket JSON-->  [Unity C# 客户端]  --> 压力值 0-100
                                        ^
                                [MockSource]  <-- 无硬件时用它
```

不在 Unity 里直接嵌 EEG 原生插件，原因：

1. Unity 现在是 **6000.6.6f1**，太新，EEG 插件生态普遍还没跟上（版本耦合风险）
2. Windows / macOS 不用分别编译原生库 —— 8 周课程项目没有这个预算
3. 硬件 SDK 崩了不会带崩游戏：断线只表现为"压力值回落"，游戏照常跑
4. 同一份数据可以同时喂给 MNE-Python 做录制分析（你们已有 `D:\MNE` 环境）

## 环境

| 项 | 值 |
|---|---|
| 解释器 | `D:\GameDev\03_EEG\.venv`（**Python 3.12.15**） |
| 为什么是 3.12 | 系统里的 3.14 没有 PyTorch / 部分科学计算轮子；brainflow / pylsl 也以 3.12 最稳 |
| Python 来源 | `D:\GameDev\00_Toolchain\python\`（uv 管理的独立副本，不动系统 Python） |
| 已装 | `brainflow 5.23.0` / `numpy 2.5.4` / `pylsl 1.18.6` / `websockets 17.3` |

## 快速启动

```powershell
cd D:\GameDev\03_EEG
.venv\Scripts\python.exe -m bridge.server --source mock --mode rising
```

输出示例：

```
[bridge] source=mock hz=20 监听 ws://127.0.0.1:8765
[bridge] 热键: 1=平静 2=逼近 3=惊吓 4=呼吸 5=噪声 | 空格=惊吓峰值 | q=退出
[bridge] 客户端接入: ('127.0.0.1', 51234) (当前 1 个)
```

常用参数：

```powershell
# 更快的惊吓节奏，用于联调
.venv\Scripts\python.exe -m bridge.server --mode spike --hz 30

# 固定随机种子，让演示可复现
.venv\Scripts\python.exe -m bridge.server --mode rising --seed 42

# 接真硬件（头环到货后）
.venv\Scripts\python.exe -m bridge.server --source brainflow --board 39 --serial COM3 --baseline 20

# 陀螺仪视角：无硬件验收「有陀螺仪」分支
.venv\Scripts\python.exe -m bridge.server --simulate-gyro

# 陀螺仪视角：真头环 SDK 往 UDP 9001 发 {"yaw":12.5,"pitch":-4.0,"roll":0.0}（度）
.venv\Scripts\python.exe -m bridge.server --gyro-udp-port 9001
```

> 陀螺仪是**可选扩展**：不开上述两个开关时，下发帧只有
> `{seq,t,stress,calm,quality,mode,source,clients}`，与旧客户端完全兼容。
> 开启后帧里多 `gyroYaw/gyroPitch/gyroRoll/gyroValid`；超过 1.5s 收不到姿态即视为掉线，
> Unity 侧自动退回纯鼠标。详见 `docs/脑机数据源接入说明.md`。

## Mock 模式

| 模式 | 曲线 | 用途 |
|---|---|---|
| `calm` | 缓慢低幅波动 ~18-28 | 守夜静坐的基线表现 |
| `rising` | 60s 一周期，20 → 88 再回落 | 调"张力爬升"节奏（默认） |
| `spike` | 平时 ~25，每 8-15s 一个 ~95 峰值，2s 内衰减 | 调惊吓反馈与阈值 |
| `breath` | 4s 一次正弦，40 ± 25 | 呼吸引导玩法 |
| `noise` | 随机游走 | 压测客户端 / 断线重连 |

运行中热键：`1`~`5` 切模式，`空格` 手动惊吓峰值，`q` 退出。
**现场彩排和答辩演示都靠这个** —— 不需要真的被吓到，也能把节奏演出来。

## 文件

```
03_EEG/
├─ bridge/
│  ├─ sources.py        StressSource 接口 + MockSource + BrainFlowSource
│  ├─ stress_model.py   频带功率、信号质量、压力估算（含诚实的研究边界说明）
│  └─ server.py         WebSocket 服务 + 控制台热键 + 上行命令
├─ tests/
│  └─ smoke_test.py     端到端冒烟测试（协议级，12 项断言）
├─ unity_package/
│  └─ EEGStress/        Unity 侧接入包，直接拖进 Assets 即可（见其 README）
├─ requirements.txt
└─ .venv/               Python 3.12 环境
```

## 测试

```powershell
cd D:\GameDev\03_EEG
.venv\Scripts\python.exe tests\smoke_test.py
```

它会真启一个服务、真连一个 WebSocket 客户端，验证：帧格式、取值范围、seq 单调性、
`pulse` 上行命令生效、模式切换生效、发送非法数据不打断推流。**当前状态：全部通过**。

## 头环到货后要改什么

只有两处，游戏侧一行都不用动：

1. 装驱动，确认串口/蓝牙可见
2. 起服务时换参数：`--source brainflow --board <id> --serial <COMx>`

`BoardIds` 的取值由 BrainFlow 决定（Muse 2 是 39、Cyton 是 0、Ganglion 是 1 等，
用 `python -c "from brainflow.board_shim import BoardIds; print([b.name for b in BoardIds])"` 查）。
改默认值的位置在 `bridge/sources.py::BrainFlowSource.__init__`。

推荐的备选硬件（按"能拿到原始 EEG + 有 Python/C# 生态"筛选）：

| 设备 | 通道 | 说明 |
|---|---|---|
| Muse 2 / Muse S | 4 | 最便宜的可开发选项，BrainFlow 官方支持，有 LSL 桥 |
| OpenBCI Cyton | 8 | 数据质量最好，贵，适合研究用途 |
| NeuroSky MindWave | 1 | 只有单一"注意力/放松"值，**不建议**：拿不到原始信号，玩法上限很低 |

## 已知限制（诚实标注）

- **仅用 EEG 推断"压力"是近似代理指标**，不是临床应激测量。本项目的 0-100 值服务于玩法调参，
  不应对外宣称是心理/生理学测量结论（同 PRD 中的研究状态标注）。
- 真硬件路径**尚未实机验证**（头环还没买）。`BrainFlowSource` 的代码路径已按官方 API 写好，
  但校准阈值（`signal_quality` 的经验区间）必须按实际设备重新标定。
- 尚未做数据录制/回放。若需要，请加 `--csv` 落盘（下一阶段的事）。
