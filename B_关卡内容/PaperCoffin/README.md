# Paper Coffin 《守灵》— Unity 工程

EEG 生物反馈驱动的恐怖游戏，8 周 / 4 人学生团队项目。本目录是 Unity 工程根（`Assets` / `Packages` / `ProjectSettings` 所在处）。

---

## 现状（2026-10-22）

| 项 | 状态 |
|---|---|
| 引擎 | Unity **6000.6.6f1**，URP 17.6.0（模板 `com.unity.template.urp-blank-17.2.6`） |
| 许可证 | Unity Personal（`%LOCALAPPDATA%\Unity\licenses\UnityEntitlementLicense.xml`） |
| EEG 接入包 | `com.papercoffin.eegstress` — **本地 UPM 包**，源码在 `D:\Unity_Hub\GameDev\03_EEG\unity_package\EEGStress` |
| 包编译 | 已产出 `Library/ScriptAssemblies/PaperCoffin.EEG.dll` |
| 运行期测试 | **PlayMode 37/37 通过**（真实帧循环，见 `D:\Unity_Hub\GameDev\_Download\testresults_fp13.xml`） |
| 场景 | `Mansion.unity` 由脚本**全量生成**：**15 房间 / 17 门 / 435 个生成对象**（`wire_fail=0`、`mismatch=0`） |
| 相机 | 进门朝向 = 入口墙对立面 + **25° 斜角**；转头限位 房间 **±15°** / 走廊与天井 **±30°**；画面下边缘有"退回上一处"热区 |
| 输入系统 | Active Input Handling = **Both** |
| 版本控制 | 已 `git init`，`.gitignore` / `.gitattributes`（含 LFS 规则注释）已就位 |

## 打开工程

```powershell
# 直接打开（编辑器 GUI）
& 'D:\Unity_Hub\Editor\6000.6.6f1\Editor\Unity.exe' -projectPath 'D:\Unity_Hub\GameDev\06_Projects\PaperCoffin'
```

或 Unity Hub → Add → 选择本目录。首次打开会重新导入 `Library`（约 1-2 分钟）。

## 目录约定

```
Assets/
  _Project/          <- 我们自己的东西全部放这里，与第三方资产隔离
    Scripts/         玩法与系统脚本
    Tests/PlayMode/  PlayMode 测试 + 其 asmdef
    Scenes/          场景
    Prefabs/         预制体
    Art/  Audio/  Data/  Settings/
  TutorialInfo/      <- URP 模板自带，可删
Library/             <- Unity 生成，不入库
Packages/manifest.json
ProjectSettings/
```

命名空间约定：`PaperCoffin.<模块>`（EEG 包用 `PaperCoffin.EEG`）。

## 重建场景（不要手工拖场景）

场景里的所有物体都来自编辑器脚本，**全工程没有一处是在 Scene 视图里手工摆放的**。

```
PaperCoffin/Data/Reseed All        -> MansionDataSeeder.SeedAll
PaperCoffin/Scene/Rebuild Mansion  -> MansionBuilder.Rebuild
```

命令行（batchmode）重建与测试的完整脚本见 `outputs/Unity工程交接说明.md` 第 7、8 节。

## 接手前必读

- `outputs/Unity工程交接说明.md` —— 工程结构、脚本职责、构建流程、已知坑
- `outputs/玩法与游戏逻辑设定.md` —— 完整玩法规则
- `outputs/MMVP玩法与流程设定.md` —— 两个月交付版的裁剪范围

## 用 EEG 压力源（无需硬件）

1. 新建场景，建一个空物体（如 `EEG`）。
2. `Add Component` → **PaperCoffin / EEG / Mock Stress Source**。
3. 直接运行：组件会以 20Hz 产出 `stress` 0-100 的压力值。
4. 调试热键（Inspector 里 `enableHotkeys` 默认开）：

   | 键 | 作用 |
   |---|---|
   | `Space` | 手动触发一次惊吓峰值 |
   | `M` | 循环切换 Mock 模式（Calm / Rising / Spike / Breath / Noise） |

**切到真硬件**时无需改任何玩法代码：把组件换成 `WebSocket Stress Source`，并先启动 Python 桥接服务（见 `D:\Unity_Hub\GameDev\03_EEG\README.md`）。两者都实现 `IStressSource`，压力值语义一致，所以"在 Mock 上调好的手感"换到真头环不会突变。

## 跑测试

```powershell
& 'D:\Unity_Hub\Editor\6000.6.6f1\Editor\Unity.exe' -batchmode -nographics `
  -projectPath 'D:\Unity_Hub\GameDev\06_Projects\PaperCoffin' `
  -runTests -testPlatform PlayMode `
  -testResults 'D:\Unity_Hub\GameDev\_Download\testresults.xml' `
  -logFile 'D:\Unity_Hub\GameDev\_Download\unity_tests.log'
```

注意：`-runTests` 不要和 `-quit` 同用（会中断测试）。GUI 里则用 `Window > General > Test Runner > PlayMode`。

## 验证记录（2026-10-20）

| 验证项 | 方法 | 结果 |
|---|---|---|
| EEG 包 C# 静态编译 | csc + Unity 真实 DLL（netstandard 2.1 参照集） | 0 error / 0 warning |
| EEG 包被 Unity 编译 | 检查 `Library/ScriptAssemblies/PaperCoffin.EEG.dll` | 已生成 22,528 B |
| 本地包被识别 | `Packages/packages-lock.json` → `source: local` | 已识别 |
| Mock 每帧产出合法样本 | PlayMode 测试 | 通过 |
| 基类 `Update()` 真的执行、广播连接状态 | PlayMode 测试 | 通过 |
| 脉冲能拉高压力值 | PlayMode 测试 | 通过 |
| 模式循环切换 | PlayMode 测试 | 通过 |
| 组件停用时自动断开 | PlayMode 测试 | 通过 |

`Unity -batchmode -runTests` 汇总：`total=5 passed=5 failed=0`。

## 本工程踩过的坑（别再踩）

1. **`Active Input Handling`**：URP 模板默认设为 `Input System Package (New)`，此时调用 `UnityEngine.Input` 会在**运行期**抛 `InvalidOperationException` —— 编译期查不出来。已改为 `Both`；EEG 包里的热键代码同时用
   `#if ENABLE_LEGACY_INPUT_MANAGER` 做了编译期保护，换到别的工程也不会崩。
2. **`manifest.json` 里 `file:` 相对路径的基准是 `Packages` 目录**，不是工程根。从 `Packages/` 上溯到 `D:\Unity_Hub\GameDev` 需要 `../../../`。
3. **UPM 直连会被重置**：`packages.unity.com` / `download.packages.unity.com` 直连报 `ECONNRESET`。跑 Unity 前设
   `$env:HTTP_PROXY='http://127.0.0.1:7897'`（UPM 读这两个环境变量）。
4. **含中文的 `.cs` 必须是 UTF-8 with BOM**，否则 Windows 上可能被按 ANSI(936) 解析导致乱码或语法错误。
5. **不要在 `MonoBehaviour` 里写 `private void Update()` 隐藏基类实现**（CS0114）—— 编译能过，但基类逻辑永不执行。本项目已因此写过一条专门的 PlayMode 测试守住它。

## 下一步

- [ ] 创建首个游戏场景骨架（压力值驱动的后处理/音效闭环）
- [ ] `git` 首次提交 v0 骨架
- [ ] 清理模板自带的 `Assets/TutorialInfo`
- [ ] 视需要补装 `windows-il2cpp` 模块（出 IL2CPP 发行包时）
- [ ] EEG 头环到货后，切到 `WebSocket Stress Source` 并用真信号复测
