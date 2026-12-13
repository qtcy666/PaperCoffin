# PaperCoffin × Muse S Athena 四通道 EEG 接入实测报告

本机完成（2026-12-05）。课程学习用途，未创建任何公开仓库或公开下载链接。
**结论：目标工程内 Demo 联调全部通过；真实 Athena 头环链路本机无设备，标为待现场验证。**

---

## 一、目标工程与交接包核对

| 核对项 | 实际结果 |
|---|---|
| 完整工程 | `D:\Unity_Hub\GameDev\06_Projects\PaperCoffin`（166 个 .cs、4 个场景、2.6 GB，本工作区最完整的一份） |
| 交接包 | `D:\Unity_Hub\纸灵\FearSystemRelease`（含 `README.md`、`Start-Athena.ps1`、`Packages/com.papercoffin.fear-system`、`service/`） |
| `D:\PaperCoffin` | 本机不存在，仅作交接记录，未据此调整任何路径 |
| Unity 版本 | 工程 `ProjectVersion.txt` = `6000.6.6f1 (d20c9ac777da)`；发布包 `package.json` 要求 `unity: 6000.6`，README 记录验收于 `6000.6.6f1`。**版本一致，无需升级；未发现任何不兼容点** |
| 构建场景 | `EditorBuildSettings.asset`：`Calibration` → **`Mansion`** → `Corridor`（三项均 enabled） |
| 正常开始菜单 | `IntroScreen`（`Assets/_Project/Scripts/UI/IntroScreen.cs`），是 **Mansion 场景内的面板**；「新游戏/继续游戏」→ `ModeSelectPanel` 三模式 → 进入宅子。批处理 `Application.isBatchMode` 时游戏按原设计自动跳过菜单 |
| 实际控制恐惧画面与按钮的脚本 | 画面：`AmbientController`（`World/AmbientController.cs`，挂 `[Managers]`，驱动 `Vignette`/`Fog`/`Sky`/`Candle` 四层全屏叠加）与 `StressAmbientBar`（`UI/StressAmbientBar.cs`，挂 `StressBar`，**该对象在场景中默认禁用**）。两者都读 `StressDirector.Stress01`（EEGStress 包）。按钮：`IntroScreen` / `ModeSelectPanel` / `GameplayPolish` 等原有 UI 脚本 |
| 策划原本希望受恐惧影响的效果 | 《剧本_组员融合版v3.1》：「顶部压力条实时反映紧张程度（脑环连接时为真实脑波）……压力超过 70%，宅子会回应你的恐惧——暗角加深、血色晕染、心跳声起」；「两者辅助：脑机压力联动氛围」→ 即 `Stress01 → AmbientController` 这条链 |
| 同名包 / 重复接收器检查 | 工程原有嵌入式包 `com.papercoffin.eegstress`（`PaperCoffin.EEG` 程序集），**不含** `AthenaReceiver` / `FearState` / `FearReading`。其 `StressSource_WebSocket` 指向 `ws://127.0.0.1:8765` 且**场景中禁用**（`activeOldWebSocketSources=0`）；新接收器独占 `18767`。安装脚本实测 `receivers=1`，无重复接收消息 |
| 冻结模型 / 阈值 / 质量规则 / 时效检查 | **完全未改动**：沿用发布包 `service/frozen/model.joblib`、`config.json`（threshold `0.45`、smoothing `none`、20 维 `muse-logpower-v1`）、`AthenaReceiver.cs`（400ms 时效、50ms 未来偏差、mode 校验）。本轮只改目标游戏的绑定代码与必要配置 |

## 二、绑定落点（实际场景 / 对象 / 脚本 / 效果属性）

| 项 | 实际值 |
|---|---|
| 场景 | `Assets/_Project/Scenes/Mansion.unity`（构建场景第 2 项，玩家从开始菜单进入的实际游玩场景） |
| 对象 | 新建 `Athena EEG`（`m_IsActive: 1`），静态挂 `AthenaReceiver` + `AthenaFearBinding` |
| 效果对象 | `[Managers]` 上的 `AmbientController`，其子对象 `Vignette` 的 `Image`（fileID `132730867`） |
| 脚本 | 新增 `PaperCoffin.Game.Core.AthenaFearBinding`；复用包内 `PaperCoffin.EEG.AthenaReceiver`；既有 `PaperCoffin.EEG.StressDirector` 仅增加可撤销贡献分量 |
| 效果属性 | `vignetteLayer.color.a`（暗角不透明度，公式 `Lerp(0.2, 0.5, intensity)`）、`AmbientController.Intensity`、`StressDirector.Stress01`、`StressDirector.BaseStress01` |
| 接线路径 | `AthenaReceiver.StateChanged` → `AthenaFearBinding.Apply` → `StressDirector.EegFearContribution` → `Stress01` → `AmbientController` → 全屏氛围层 |
| 三态语义 | FEAR：写入 `fearContribution=0.35`；NON_FEAR / UNKNOWN：归零（只撤销 EEG 的那一份，`Stress` 与游戏原有 Mock 压力、玩法、按钮一概不动）；UNKNOWN：调试叠层显示 `warmup` / `signal_quality` / `window_expired` / `service_timeout` / `service_disconnected` / `receiver_disabled` 等原因 |
| 按钮并行 | 玩家原有按钮一个未改。开发构建里新增一个独立调试按钮（等价发布包 `BasicFearDemo` 的 independent game stripe），`buttonEffect` 由玩家单独持有，EEG 任何状态都不写它 |
| 生命周期 | `OnEnable` 立即读 `Current` 并订阅，`OnDisable` 退订并立即复位贡献；对象随场景卸载销毁，重进时新建唯一接收器 |

## 三、实测表

测试命令：`Unity.exe -batchmode -nographics -runTests -testPlatform PlayMode -testFilter AthenaFearIntegrationTests`
结果文件：`D:\Unity_Hub\athena_playmode_results.xml` → **Passed 1/1, failed 0**。
**输入来源**：FearSystemRelease 公开发布包自带的合成示例（`service/server.py` 的确定性正弦波，`mode=replay`、`simulated=true`），**没有**使用任何真实脑电、个人录制或私人回放；服务侧另有一次独立抓包（24 秒 / 190 帧）用于核对协议。

| 项目 | 结果 | 实测依据（本次） |
|---|---|---|
| 实际场景 | **通过** | `Mansion.unity`，开始菜单 `IntroScreen` 同场景；`start_menu_new_game` 节点调用 `IntroScreen.StartNewGame()` 后绑定仍在、`receivers=1`、`contribution=0.350` |
| 输入来源 | **通过** | 服务侧抓包首帧 `mode=replay simulated=true`；状态键含 `fear / non_fear / unknown(signal_quality,warmup,stream_timeout)`；冻结阈值 0.450 判定正确（`p=0.601→fear`、`p=0.040→non_fear`） |
| FEAR 画面变化 | **通过** | `seq=18 → FEAR → contribution=0.350`，稳态 `vignetteAlpha=0.368`、`ambientIntensity=0.561`；预热基线 `vignetteAlpha=0.200` |
| NON_FEAR 画面变化 | **通过** | `seq=76 → NON_FEAR p=0.040 → contribution=0.000`（另 `seq=101 / 105`）；游戏原有压力继续驱动画面，`baseStress01` 未被清零 |
| UNKNOWN 撤销 | **通过** | `seq=5 warmup`、`seq=43 stream_timeout`、`seq=108 signal_quality` 及 `window_expired / service_timeout / service_disconnected / receiver_disabled` 全部 `contribution=0.000` 且叠层显示原因；稳态对比 `0.368 → 0.276` |
| 按钮并行（重点） | **通过** | 先 `SetButtonEffect(true)`，再经历 FEAR → UNKNOWN；`button_survives_FEAR_to_UNKNOWN` 节点 `state=UNKNOWN contribution=0.000 buttonEffect=on`。全部 26 条证据行里 `buttonEffect` 始终 `on` |
| 服务重启 | **通过** | 终止后重启，服务换 `session=1256b448-...`，`seq=18 → FEAR → contribution=0.350` 恢复；无旧会话残留 |
| 场景重进 | **通过** | 重进 `Mansion` 后 `receivers=1`，新绑定 `callbacks=2`（旧实例 19），旧对象收到 `receiver_disabled`，无重复回调 |
| 从开始菜单进入 | **通过** | 见「实际场景」行（自动验证）；人工路径见《EEG_启动说明》第 1 节 |
| 游戏画面截图 | **待测** | 本环境为 `-batchmode -nographics`，`ScreenCapture.CaptureScreenshot` 请求已发出但**未产出文件**；无法冒充截图。已改以数值证据 + 日志留存，现场补图步骤见第六节 |
| 真实头环（四通道 EEG / LSL） | **已实测通过（2026-12-13）** | 本机 Xmuse Direct 推流 `郑瑞航.MuseS-1AD8`，服务按结构自动发现并连上，`fear_probability` 正常输出；发布版静息基线 `CALIB_BASELINE=OK` 落档，`FEAR_BASELINE_BOOT=APPLIED`，进入 Mansion 后氛围随真实 p 值实时变化。证据：`eeg_live_fixed.log`、`eeg_live_game2.log`。电极映射仍未验证（`athena_electrode_mapping_verified: false`） |

## 四、证据链：seq → Unity 状态 → 实际游戏效果

同一会话 `session=14759771-6d4f-4df3-84e5-ea4348e84704`（PlayMode 联调内由测试启动的服务，公开合成示例）：

| 服务 seq | Unity 状态 | EEG 贡献 | 实际游戏效果（稳态） | 按钮 |
|---|---|---|---|---|
| `5` | `UNKNOWN / warmup` | `0.000` | `vignetteAlpha=0.200`，`baseStress01=0.200` | on |
| `18` | `FEAR` (`p=0.744`) | `0.350` | `vignetteAlpha=0.368`，`ambientIntensity=0.561` | on |
| `76` | `NON_FEAR` (`p=0.040`) | `0.000` | 退回游戏原有压力驱动（`baseStress01=0.294`） | on |
| `108` | `UNKNOWN / signal_quality` | `0.000` | EEG 贡献撤销，叠层显示质量拒绝原因 | on |
| 本地撤销 `seq=0` | `UNKNOWN / window_expired` | `0.000` | 稳态 `vignetteAlpha=0.276`（对比 FEAR 的 0.368） | on |

重点验收「按钮已开启 → EEG 从 FEAR 变 UNKNOWN」对应节点：
`ATHENA_PROBE button_survives_FEAR_to_UNKNOWN ... state=UNKNOWN reason=window_expired eegContribution=0.000 ... buttonEffect=on`。
重启后新会话 `session=1256b448-7941-4f18-99f6-5d85e9e75fa4`：`seq=18 → FEAR → contribution=0.350`。

原始可核对文件：
- `Docs/EEG_实测证据.log`（42 行：26 条 `[Athena sample]` + 16 条 `ATHENA_PROBE`，从 Unity 日志原样导出）
- `D:\Unity_Hub\athena_playmode.log`、`D:\Unity_Hub\athena_install.log`、`D:\Unity_Hub\athena_playmode_results.xml`

## 五、修改文件的实际路径

**目标游戏侧（本轮改动集中在这里）**
- 新增 `Assets/_Project/Scripts/Core/AthenaFearBinding.cs` — 绑定脚本
- 新增 `Assets/_Project/Editor/InstallAthenaBinding.cs` — 场景接线（菜单 `Paper Coffin → EEG → 安装 Athena 绑定 (Mansion)`，可复跑）
- 新增 `Assets/_Project/Tests/PlayMode/AthenaFearIntegrationTests.cs` — 可复跑联调自检
- 修改 `Packages/com.papercoffin.eegstress/Runtime/StressDirector.cs` — 增加 `[NonSerialized] EegFearContribution` 与 `BaseStress01`；`Stress01` 叠加 EEG 分量，`Stress` 不变
- 修改 `Assets/_Project/Scripts/PaperCoffin.Game.asmdef`、`Assets/_Project/Editor/PaperCoffin.Editor.asmdef`、`Assets/_Project/Tests/PlayMode/PaperCoffin.Tests.PlayMode.asmdef` — 各加一条 `PaperCoffin.FearSystem` 引用
- 修改 `Assets/_Project/Scenes/Mansion.unity` — 新增 `Athena EEG` 对象及注入引用

**包与配置**
- 新增（从发布包原样复制，**接收器源码一字未改**）`Packages/com.papercoffin.fear-system/`（含 `Runtime/EEG/AthenaReceiver.cs`、`PaperCoffin.FearSystem.asmdef`、`package.json`、`Samples~`）
- `Packages/packages-lock.json` 由 Unity 自动写入 `com.papercoffin.fear-system : file:com.papercoffin.fear-system`；`manifest.json` 无需条目（嵌入式包）

**环境与交付物（非源码）**
- `D:\Unity_Hub\纸灵\FearSystemRelease\.venv\`（本机 Python 3.13.14 建立，装齐 8 个固定依赖）
- 新增 `Docs/EEG_启动说明.md`、`Docs/EEG_接入实测报告.md`、`Docs/EEG_实测证据.log`

## 六、待现场验证与队友下一步

**真实头环（本机无设备，标记待测）**
1. 安装 Xmuse Direct 并接上 Muse S Athena，开启四通道 EEG 的 LSL outlet，确认 `EEG1–EEG4` 原序、`microvolts`、256 Hz；服务自动发现唯一的 4 通道/256Hz 流，记录日志里的 `LSL connected: <流名>` 即可（多流并存时才用 `-LslName` 指定）。**2026-12-13 已在本机真实头环上实测打通**：实际流名 `郑瑞航.MuseS-1AD8`（旧文档写死的 `MuseS-E85A` 已失效），服务按结构发现并连上，`fear_probability` 正常输出、静息基线成功落档（见 `eeg_live_fixed.log` / `eeg_live_game2.log`）。
2. 在 `D:\Unity_Hub\纸灵\FearSystemRelease` 运行 `& .\Start-Athena.ps1 -Install -Device`（首次装 pylsl），确认 `LSL connected` 与采集时间基准、`mode=device`。
3. 从游戏开始菜单进入 Mansion，记录首个有效状态、游戏内对应的 `vignetteAlpha` / `AmbientController.Intensity`、以及 `seq`；**有一个真实有效窗口即可**，无需刻意诱发恐惧，不要为了凑齐两个状态调整 0.450 阈值。
4. 停止送数，确认 Unity 进入 UNKNOWN 并撤销 EEG 贡献；重新送数等约 2 秒预热。
5. 补一张**游戏画面截图**（FEAR 时和 UNKNOWN 后各一张），附到本课程报告。本环境 batchmode 无图形输出，无法代拍。
6. 电极映射仍是未验证项（`config.json` 中 `athena_electrode_mapping_verified: false`，运行时使用流的原始四列顺序）。

**正式构建要求**：Demo/回放只被编辑器或 Development Build 接收；正式构建只接收 `mode=device` 且 `simulated=false`。课程展示真机必须走 `-Device`。

## 七、本次实测耗时（只填本次测得值）

| 环节 | 本次实测 |
|---|---|
| PlayMode 联调自检 | `29.0522595 s`（`athena_playmode_results.xml` duration，1 个测试 Passed） |
| Unity 批处理编译 + 场景安装 | 脚本编译 `3.61 s`，退出码 0，零 `error CS` |
| 补测编译（修正后） | 脚本编译 `4.24 s`，退出码 0，零 `error CS` |
| 固定依赖安装（`--only-binary=:all:`） | `66 s`（8/8 版本精确匹配 requirements） |
| 服务侧协议抓包 | `24 s` / 190 帧 |
| Python 3.14.7 安装包下载 | `6 s`（安装被本机 MSI 1606 拒绝，未计入服务耗时） |

> 发布包 README 里的 CPython 3.14.7 / Windows PowerShell 5.1 等验收环境信息和任何耗时，都是**旧包历史结果**，未作为本次目标工程实测值填写。

## 八、课程展示用的一句准确说明

> 四通道 EEG 已接入的范围以本次实测为准；模型在 SEED-IV 固定划分上的试次级平衡准确率为 51.04%，目前没有可验证 player01 个人准确率的同步标签。

补充口径：`51.04%` 是**发布包声明的历史内部复测指标**，本轮未复训、未复测；本次实测范围是**桌面 Unity 完整工程 + 本机 WebSocket + 公开合成示例**驱动的既有压力氛围效果与三态撤销/按钮并行/服务重启/场景重进，**真实头环设备链路尚未验证**。

## 九、如实标注的其他限制

- `& .\Start-Athena.ps1 -Install -Demo` 在本机**执行失败**（脚本断言 64 位 Python 3.14；本机只有 3.13.14，且本机 Windows Installer 静默安装返回 1606/67）。已改用预置 `.venv` 后的 `& .\Start-Athena.ps1 -Demo` 原样运行同一服务，未修改发布包。
- 自动化验证走 `-batchmode`（游戏按原设计自动跳过开始菜单），并额外用 `IntroScreen.StartNewGame()` 验证菜单开局不丢绑定；**人工从菜单点按的完整视觉流程**仍建议现场走一遍。
- 游戏画面截图未产出，见第六节。
- 服务侧抓包完成后，为给 PlayMode 联调腾出 `18767`，本机按流程主动终止了那次外部 Demo 服务（监听 PID 26300，随后 `PORT_FREE`）；对应的后台 PowerShell 任务因此以 `exit code 1` 结束，属于**预期的人为停止**，不是服务启动失败或崩溃。该任务的进度通知延迟送达，其记录已清理，端口与进程终态已复核：无监听、无残留 `service/server.py`。
- 未创建公开仓库、未推送、未生成任何公开下载链接；发布包保持私下交接状态。
