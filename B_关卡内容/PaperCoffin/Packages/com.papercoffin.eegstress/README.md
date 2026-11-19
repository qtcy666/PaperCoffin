# EEGStress —— Unity 侧压力信号接入包

把 EEG 得到的「压力值 0-100」变成 Unity 里的一个普通浮点数，让关卡、后处理、音频、AI
都能直接消费，而不必关心信号从哪来。

> **验证状态**（2026-10-20，Unity 6000.6.6f1）：
> - Roslyn 静态编译（CoreModule / InputLegacyModule / JSONSerializeModule + netstandard 2.1）：**0 error / 0 warning**
> - 在 Unity 工程内被编译器接受，产出 `Library/ScriptAssemblies/PaperCoffin.EEG.dll`
> - PlayMode 运行期测试（真实帧循环）：**5 / 5 通过** —— 覆盖产出样本、基类 `Update()` 广播连接状态、
>   脉冲拉高压力值、模式循环切换、组件停用自动断开

## 文件

| 文件 | 作用 |
|---|---|
| `Runtime/StressSample.cs` | 一帧压力数据，字段与 Python 侧一一对应 |
| `Runtime/IStressSource.cs` | 来源接口 + 所有来源共同的 Unity 基类 |
| `Runtime/MockStressSource.cs` | 纯 Unity 假数据源：不用 Python、不用硬件 |
| `Runtime/WebSocketStressSource.cs` | 连 Python 桥接服务的客户端，含自动重连 |
| `Runtime/StressDirector.cs` | 压力值唯一出口：平滑 + 阈值滞回 + UnityEvent |
| `Runtime/EEGStress.asmdef` | 独立程序集，不污染工程全局编译 |

## 安装

**方式 A（推荐）**：把整个 `EEGStress` 文件夹拖进 Unity 工程的 `Assets/` 下。

**方式 B（UPM 本地包）**：Unity → `Window → Package Manager` → `+` → `Add package from disk`
→ 选中本目录的 `package.json`。

## 快速开始（不需要 EEG 硬件，不需要 Python）

1. 新建空 GameObject，命名 `EEG`。
2. 挂上 `Mock Stress Source`（菜单 `PaperCoffin → EEG`），模式先选 `Rising`。
3. 同一个物体再挂 `Stress Director`，它会自动找到来源。
4. 在 `Stress Director` 的 `On Stress Changed` 列表里挂一个方法来消费压力值：

   ```csharp
   using UnityEngine;
   using UnityEngine.Rendering;

   public class StressPostFx : MonoBehaviour
   {
       [SerializeField] private VolumeProfile profile;

       // 直接在 Inspector 里把 StressDirector.OnStressChanged 指到这里
       public void Apply(float stress)
       {
           profile.TryGet<Vignette>(out var v);
           if (v != null) v.intensity.value = Mathf.Lerp(0.2f, 0.65f, stress / 100f);
       }
   }
   ```

5. 运行。按 `空格` 手动触发惊吓峰值，按 `M` 循环切换模式。

## 接 Python 桥接服务

```powershell
cd D:\GameDev\03_EEG
.venv\Scripts\python.exe -m bridge.server --source mock --mode rising
```

然后把场景里的 `Mock Stress Source` 换成 `WebSocket Stress Source`，URL 保持
`ws://127.0.0.1:8765`。服务端控制台的热键 `1`~`5` 会实时改变压力曲线，方便对着游戏画面调节奏。

将来接真硬件时，**Unity 侧一行都不用改** —— 只把 Python 侧的 `--source` 换成 `brainflow`。

## 协议对照（两侧必须同步修改）

Python `bridge/sources.py::StressSample.to_json_dict()` ↔ C# `StressSample`：

| 字段 | 类型 | 含义 |
|---|---|---|
| `seq` | int | 帧序号，严格递增；用于检测丢帧与服务端重启 |
| `t` | float | 服务端启动以来的秒数 |
| `stress` | float | **压力值 0-100**（玩法真正需要的量） |
| `calm` | float | 放松度 0-100（呼吸引导玩法用） |
| `quality` | float | 信号可信度 0-1，`< 0.3` 视为不可用 |
| `mode` | string | 当前模式，如 `mock:rising` |
| `source` | string | `mock` / `brainflow` |
| `clients` | int | 服务端在册客户端数 |

客户端可选上行命令（让游戏事件反过来驱动信号源）：

```json
{"cmd": "pulse", "intensity": 0.9}
{"cmd": "mode",  "mode": "spike"}
```

## 三个必须知道的约定

**1. 断线不保持强度。** `StressDirector` 在 `IsConnected == false` 或 `quality < 0.3` 时，
按 `fallbackRate` 把压力值平滑回落到 `fallbackStress`（默认 20）。
理由：保持最后一帧会让恐怖效果永久卡在高位，玩家会以为游戏坏了。

**2. 后台线程绝不碰 Unity API。** `WebSocketStressSource` 的网络收发在后台 Task，
收到的帧先入无锁队列，再由主线程 `Update()` 出队解析。要扩展时请保持这个边界。

**3. `Update()` 必须 `override`。** 基类 `Update()` 负责连接状态判定与事件广播；
子类若用 `private void Update()` 隐藏它（CS0114），`ConnectionChanged` 将永不触发。
本次开发中该问题已被 Roslyn 编译校验抓出并修复，现在由一条 PlayMode 测试
（`Mock_基类Update真的执行并广播连接状态`）长期守住。

**4. 热键依赖旧输入系统。** 调试热键用的是 `UnityEngine.Input`。若工程把
`Project Settings > Player > Active Input Handling` 设为 `Input System Package (New)`，
调用它会在**运行期**抛 `InvalidOperationException`（编译期查不出来）。
包内已用 `#if ENABLE_LEGACY_INPUT_MANAGER` 做编译期保护：未启用旧输入时热键自动跳过，
并在 `Awake` 给一次提示，**不会崩**。要用热键就把该选项设为 `Both`。

## 验证

工程内测试位于 `Assets/_Project/Tests/PlayMode/MockStressSourceTests.cs`（asmdef：
`PaperCoffin.Tests.PlayMode`）。命令行运行：

```powershell
& 'D:\Unity_Hub\Editor\6000.6.6f1\Editor\Unity.exe' -batchmode -nographics `
  -projectPath 'D:\GameDev\06_Projects\PaperCoffin' `
  -runTests -testPlatform PlayMode `
  -testResults 'D:\GameDev\_Download\testresults.xml' `
  -logFile 'D:\GameDev\_Download\unity_tests.log'
```

（`-runTests` 不可与 `-quit` 同用。）GUI 里则用 `Window > General > Test Runner > PlayMode`。

## 排查

| 现象 | 检查 |
|---|---|
| `Stress` 一直是 20 且不动 | 桥接服务没起，或 URL/端口不对；看 Console 有没有"已连接" |
| Console 报帧解析失败 | 两侧协议字段改了但没同步 |
| 压力值能变但 `IsPanic` 不触发 | `panicEnter` 阈值高于实际峰值；用 `rising` 模式确认能到 88 |
| `DroppedFrames` 持续增长 | 链路乱序或服务端重启；重启后会自动恢复，不必手动处理 |
