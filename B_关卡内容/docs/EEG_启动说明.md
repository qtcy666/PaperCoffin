# PaperCoffin × Muse S Athena 恐惧检测｜课程组启动说明

> 本机已完成接入与 Demo 联调。所有路径都是本机实际路径；`D:\PaperCoffin` 只是原作者电脑上的交接记录，本机不存在，不要按它找工程。

## 0. 两个目录

| 用途 | 路径 |
|---|---|
| 完整 Unity 工程 | `D:\Unity_Hub\GameDev\06_Projects\PaperCoffin` |
| 私下交接的发布包 | `D:\Unity_Hub\纸灵\FearSystemRelease` |
| 服务启动目录 | `D:\Unity_Hub\纸灵\FearSystemRelease`（含 `Start-Athena.ps1`） |

**已实现开局自动拉起**：正式发布版启动时会检测 127.0.0.1:18767，未监听就自动用 `powershell -ExecutionPolicy Bypass -File Start-Athena.ps1 -Device` 拉起服务（保留服务窗口便于看日志），无需再手动找脚本。脚本查找顺序：环境变量 `ATHENA_RELEASE_DIR` → exe 同级 `FearSystemRelease` → 上级目录 → 本机 `D:\Unity_Hub\纸灵\FearSystemRelease`。日志关键字 `ATHENA_AUTOSTART=OK`（另有 `SKIP already_listening` / `SKIP opt_out` / `FAIL script_dir`）。编辑器与批处理不自动拉起；`-athenaNoAutoStart` 或环境变量 `PAPERCOFFIN_NO_ATHENA_AUTOSTART=1` 可关闭；`-athenaDemo` 可强制演示模式（发布版仍会按 `mode_not_allowed` 拒绝，除非显式 replay opt-in）。真头环模式还需要同机 **Xmuse Direct 的 LSL outlet** 与本目录 `.venv` 中的 `pylsl`（本机已按 `requirements-device.txt` 安装 1.18.6）。

目标工程 `ProjectVersion.txt` = `6000.6.6f1 (d20c9ac777da)`，与发布包验收版本一致，**无需升级工程**。

接收器已静态接在 `Assets/_Project/Scenes/Mansion.unity` 的 `Athena EEG` 对象上：
`AthenaReceiver`（`ws://127.0.0.1:18767`，Allow Development Replay 已勾选）+ `AthenaFearBinding`。
包以**嵌入式 UPM 包**放在 `Packages/com.papercoffin.fear-system`，已写入 `Packages/packages-lock.json`，组员整份复制工程即可解析，不需要各自 Add package from disk。

## 1. 无头环演示（公开合成示例）

1. 打开 **Windows PowerShell**，`Set-Location 'D:\Unity_Hub\纸灵\FearSystemRelease'`。
2. 启动服务（保持这个窗口运行）：
   ```powershell
   & .\Start-Athena.ps1 -Demo
   ```
   看到 `Listening on ws://127.0.0.1:18767 mode=replay simulated=True` 即就绪。
   示例由 `service/server.py` 用确定性正弦波生成，`mode=replay`、`simulated=true`，**不含任何真实脑电或个人录制**。
3. 用 **Unity 6000.6.6f1** 打开上面的完整工程，点 Play。
4. 从**正常开始菜单**进入：`IntroScreen` →「新游戏」→ `ModeSelectPanel` 选模式（只有「纯鼠标」与「两者辅助／二者混合」两档，已删除废弃的「纯脑机」；建议选「两者辅助」，策划里就是「脑机压力联动氛围」）→ 进入宅子 `Mansion` 场景。
   `IntroScreen` 是 Mansion 场景内的面板，不是独立场景；批处理/自动化下游戏会按原设计自动跳过它。
5. 观察既有画面效果：FEAR 时全屏暗角/雾/血色晕染增强（`Vignette` 层 alpha 上升）；NON_FEAR 与 UNKNOWN 退回游戏原有的压力强度。左上角开发叠层显示 `seq / 状态 / UNKNOWN 原因 / 效果值`；按钮「切换独立游戏效果（玩家按钮）」始终可用。
6. 验证信号失效：**关掉服务窗口**，接收器 400ms 时效检查 + 断流判定后进入 UNKNOWN，EEG 贡献撤销；按钮开启的蓝色边条仍在。重新 `& .\Start-Athena.ps1 -Demo`，等约 2 秒预热后效果恢复。

## 2. 戴头环（现场，本机待测）

1. 在 Windows 上连接 Muse S Athena，**Xmuse Direct** 里启动 EEG LSL outlet，确认声明 `EEG1`–`EEG4` 原序、`microvolts`、四通道 256 Hz。服务按结构**自动发现**唯一的 4 通道/256Hz EEG outlet，不再依赖写死的设备名——头环序列号（如 `MuseS-1AD8`）或操作者姓名前缀（`郑瑞航.MuseS-1AD8`）变化都能连上；日志打印 `LSL connected: <实际流名>`。仅当同时存在多个 EEG 流时才需用 `-LslName` 精确指定。Xmuse Direct 用中文元素名声明通道标签，服务端已做 XML 容错归一化。
2. 在发布包根目录：
   ```powershell
   & .\Start-Athena.ps1 -Install -Device     # 首次，额外安装 pylsl
   & .\Start-Athena.ps1 -Device              # 以后
   ```
   看到 `LSL connected` 与采集时间基准、以 `mode=device` 发布即就绪。
3. 游戏入口同上。有一个真实有效窗口即可验证设备链路；**不需要让佩戴者刻意诱发恐惧，也不要为了凑状态改阈值**。停止送数检查 UNKNOWN 与效果撤销；重新接上等约 2 秒采集预热。
4. 本机**没有** Xmuse Direct、没有 pylsl、没有头环，所以设备链路本次未实测，详见《EEG_接入实测报告》的「待现场验证」。

## 2.1 开场两段校准（过滤呼吸误判）

冻结模型的 0.450 阈值混入了肌电/呼吸信息，深吸气降、呼气升，用全局固定阈值会随呼吸反复误判。`Calibration.unity` 现在分两段采集**原始 `fear_probability`**（接收器由 `Paper Coffin → EEG → 安装校准基线 (Calibration)` 幂等接入）：

1. **静息段 12 秒**：自然呼吸、保持安静，统计时间加权均值与标准差；
2. **深呼吸段 18 秒**：按 6 秒一次的呼吸环做三次深呼吸，统计 95 分位与峰值，即「呼吸本身最多能把概率推多高」。

结果写入 `FearBaselineProfile`：先得测量值 `measured = clamp(max(0.450, 静息均值 + 2σ + 0.02, 深呼吸 P95 + 0.02), 0.450, 0.80)`，再回让 0.05 得到实际检测阈值 `onset = clamp(measured − 0.05, 0.450, 0.80)`（低精度头环更容易触发紧张，日志同时打印 `measured` 与 `onset`），并要求连续超阈 1 秒（`FearTensionGate`，原 2.5s 因头环精度低 / 数据常中断而放宽）才判为紧张、低于阈值 1 秒才撤销；数据中断 1.5 秒内冻结计时不清零，超过宽限才撤销。`AthenaStressSource` 用 `onset/high` 重新映射压力，`AthenaFearBinding` 的 0.35 叠加贡献也走同一门控。**不改发布包冻结模型与 `config.json`**；无实时概率时（凡人之路 / 模拟源）自动退回旧的 0.450 即时口径。成功日志关键字 `CALIB_BASELINE=OK`，左上角开发叠层末行显示当前档案摘要。

**开场可见性**：`Calibration.unity` 是 BuildSettings 第一个场景，正式构建打开游戏即进入校准。采样界面逐帧显示阶段与倒计时（① 静息 / ② 深呼吸）以及「脑环实时信号：已接入 / 未接入」；结束时明确写出落档后的个体阈值，或「本局未应用个体静息基线」。进入关卡后 `FearBaselineBootstrap` 会在屏幕上方显示约 9 秒的**非调试提示**（`静息基线已应用 · 紧张阈值 X · 需持续 1.0s` 或 `未应用个体静息基线 · 沿用默认阈值 0.450`），这条提示在正式 Release 也绘制，不像左上角开发叠层只在 Editor/Development Build 出现。此外正式构建若不是从 Calibration 启动且没有档案，会被强制拉回校准场景。

编辑器里若直接从 `Mansion` 场景按 Play 会跳过校准（PlayMode 测试也依赖这一点），用菜单 `Paper Coffin → EEG → 从校准场景开始运行（开场即测基线）` 按真实开局顺序验收；`恢复默认 Play 启动场景` 可还原。日志关键字 `FEAR_BASELINE_BOOT=APPLIED / DEFAULT / REDIRECT`。

## 3. 正式构建对设备模式的要求（务必保留）

- Demo / 回放（`mode=replay`、`simulated=true`）**只有 Unity 编辑器或 Development Build 且勾选 Allow Development Replay 才接收**。
- 非开发（正式）构建**只接收 `mode=device` 且 `simulated=false`** 的消息。
- 所以课程展示真机必须走 `-Device`；演示合成示例请用编辑器 Play Mode 或 Development Build。
- 服务和 Unity 必须同机（端点写死 `127.0.0.1:18767`）；如用 `-Port` 改了端口，接收器的 `endpoint` 也要一致。

## 4. 本机 Python 版本说明（如实记录）

- 发布包验收环境是 **CPython x64 3.14.7**；本机默认 `python` 是 **3.13.14**，没有 3.14，且 Windows Installer 在本机受环境限制装不上（MSI 1606）。
- 因此 `& .\Start-Athena.ps1 -Install -Demo` 在本机会被**脚本自身的版本断言**拒绝（已实测并记录）。
- 本机已用 3.13.14 建立发布包目录下的 `.venv`，并用 `--only-binary=:all:` 装齐 `service/requirements.txt` 的 8 个**固定版本**（numpy 2.5.4 / scipy 1.18.1 / scikit-learn 1.9.1 / joblib 1.6.0 / threadpoolctl 3.7.0 / websockets 15.0.1 / cloudpickle 3.1.3 / narwhals 2.30.0）。脚本只在 `-Install` 时校验版本，所以 `& .\Start-Athena.ps1 -Demo` 可**原样运行**，走的是发布包自己的 `Start-Athena.ps1` → `service/server.py`，**没有改动发布包任何源码或配置**。
- 若课程组机器装好 64 位 Python 3.14，`-Install -Demo` 可原样执行，无需任何适配。

## 5. 排障：连着头环，却显示「未应用个体静息基线 · 沿用默认阈值 0.450」

校准落档的**唯一数据源**是 `AthenaReceiver.Current.Probability`（服务下发的原始 `fear_probability`）。`CalibrationOverlay.Succeed()` 要求静息段累计 ≥5 秒有效概率、深呼吸段 ≥20 帧，且整窗可用信号 ≥15 秒；不满足就 `FearBaselineProfile.Clear()`，退回服务冻结阈值 0.450。日志关键字 `CALIB_BASELINE=SKIP`，并附带 `reason=` 与实际采样秒数/帧数。

导致「设备连着却还是 SKIP」的四个已确认原因（按出现概率）：

1. **服务没启动**：发布版现在会在开局自动拉起服务（见文首说明），异常时看 `ATHENA_AUTOSTART=...` 判断是 `script_dir` / `no_script` / `no_runtime` / `process` 哪种失败。若手动排查，`AthenaReceiver` 收到的是 `not_connected` / `service_disconnected` / `service_timeout`，可在 `D:/Unity_Hub/纸灵/FearSystemRelease` 跑 `& .\Start-Athena.ps1 -Device` 并保持窗口不关。
2. **服务启动成了 Demo / Replay**：`Start-Athena.ps1` 不带参数默认是 `-Demo`，`server.py` 会以 `mode=replay, simulated=true` 发布。正式 Release 的 `AthenaReceiver` 只信任 `mode=device && !simulated`，这些帧被判 `mode_not_allowed` 全部丢弃 —— 表现就是「服务在跑、头环也戴着，但校准界面写未接入」。**必须用 `-Device`**（需要 Xmuse Direct 的 LSL outlet）。
3. **发布版默认拒绝回放是刻意设计**：`allowDevelopmentReplay` 只在 `Application.isEditor || Debug.isDebugBuild` 生效，防止课程验收误把合成数据当真头环证据。若只是要在正式包上排障/展示 demo，可显式开 `PAPERCOFFIN_ALLOW_REPLAY=1` 环境变量或给 exe 加 `-athenaAllowReplay`，日志会打 `RELEASE_REPLAY=ON` 警告并明确标注「不是真头环信号」。默认关闭，不改冻结协议。
4. **服务在预热 / 暂时断流**：`waiting_for_device` / `connecting` / `warmup` / `stale_window` 期间没有有效概率。校准界面现在会显示具体原因和对应操作提示，不再一律写「未接入」；设备数据流稳定后会自动重试（最多 3 次）。

校准屏底部现在会显示 `脑环实时信号：已接入 · 当前概率 X.XXX` 或带原因的诊断行；`AthenaReceiver.LastRejectReason` 与 `Current.UnknownReason` 是同一口径，可直接从日志核对。

**间歇性「没采到信号」与满屏「冲突/报错堆栈」的真相（2026-12-13 已修）**：命令行持续刷 `state=FEAR/NON_FEAR probability=...` 却偶尔在校准屏看到「未接入」，多为 Xmuse Direct 偶发丢一个 LSL 样本，冻结模型按严格的 `max_timestamp_gap_seconds=0.0078125`（1/256s）判 `timestamp_discontinuity`，服务端输出约一帧 `UNKNOWN`；校准屏现在有 2 秒显示宽限（`signalDisplayGrace`），曾读到有效值就显示「已接入·短暂波动，正在恢复」，只有连续 2 秒无信号才显示「未接入」——**宽限只影响文字，落档仍逐帧只用真实概率**。而服务窗口里满屏的 `EOFError / AssertionError / opening handshake failed` traceback，是游戏接收器/端口探测建立 TCP 后未完成 websocket 握手就断开引起的 websockets 库噪声，无害；现已在 `server.py` 用 logging 过滤器收敛为 0 条。若误开第二个服务撞端口，不再甩一大段 `OSError [10048]` 堆栈，而是一行 `PORT_CONFLICT`：关掉该窗口即可，游戏会自动连已存在的那个服务。**只需要一个服务 + 一个游戏进程**：游戏开局先查 18767，已监听就 `ATHENA_AUTOSTART=SKIP already_listening`，不会重复拉起。

## 6. 编辑器 Play 与直接开 exe 的差异清单（已修复）

发布版 `level0` 是 `Calibration.unity`，编辑器通常从 `Mansion` 直接 Play —— 所有用 `RuntimeInitializeOnLoadMethod(AfterSceneLoad)` + `DontDestroyOnLoad` 自举的界面层，在发布会**先**挂到 CalibrationCanvas、缓存到校准场景的管理器；换场景后子 UI 被销毁、引用变成伪 null，组件靠可空保护静默退场。这解释了「开场剧情/说明没了、ESC 相关帮助面板不出现、高恐惧发红变弱、骷髅头只剩文字提示」等一整类差异。

| 差异点 | 根因 | 处理 |
| --- | --- | --- |
| 开场八句分镜与后续说明消失 | `StoryNarrator` 字幕层挂在 CalibrationCanvas 下 | `SceneUiRebinder` 广播后按新场景 HudCanvas 重建字幕层并补回当前行 |
| 帮助/快速返回/死亡卡/受伤血闪/暗角预警失效（含 ESC/H 相关面板） | `GameplayPolish.Awake` 在校准场景取不到 `GameStateManager`/`UIManager`，`Update` 首行直接 return；叠加层也随旧 Canvas 销毁 | 每次换场景重取管理器与画布并重建叠加层 |
| 骷髅头只有文字、没有可点击贴图 | `SkullAshSequence` 缓存的 `phone`/`uiManager` 为 null，`Update` 直接 return | 重绑定重新取 `PhoneEventController` 并重建点击层；另有 0.5s 一次的引用兜底 |
| 对峙导演读不到真实恐惧值 / 随机跳脸失准 | `Ghost3DConfrontationDirector` / `FearJumpscareDirector` 缓存的 `StressDirector` 随校准场景销毁 | 换场景重取压力源与当前阶段 |
| 换一轮场景后音效、跳脸、血闪集体静默 | `GameStateManager.OnDestroy` 会 `GameEvents.Clear()` 清掉全部静态委托，常驻组件不会自动重订阅 | 新增 `ISceneEventReattachable`，换场景后对 3 个常驻组件重挂订阅 |
| 高恐惧时发红被一团烛火光亮顶掉 / 中间发黄 | 红烛暖黄核心乘旧染色目标仍是橙色，血色隧道中心又完全透明 | `candleFearSuppression` 拉满 + 染成血红、雾层高压转暗红、`RadialFearVignette` 中心保留 7% 红雾（2026-12-13 彻底修掉） |
| 主菜单/模式面板布局 | 纯场景 RectTransform 数据，两个平台一致；旧布局只是拥挤/越框 | 场景数据与运行时布局同时修正 |
| 悬停热点时手形光标 `cursor_hand` 在 exe 里变成默认箭头 | 导入设置 `isReadable: 0`，正式构建的贴图不可 CPU 访问，`Cursor.SetCursor(..., CursorMode.Auto)` 报 `was not CPU accessible` 后静默回退；编辑器源贴图可读所以正常 | `cursor_hand.png.meta` 改 `isReadable: 1`；`CursorFeedback.MakeReadableHandCursor()` 另做一层运行时兜底（按 `sprite.textureRect` 裁出可读副本，不会把整张 UI 图集当光标），并在 `OnDisable` 释放副本 |

另外几处**预期内**的分支，不属于 bug：`DisplayBootstrap.ApplyStartupResolution` 只在非编辑器生效；`FearBaselineBootstrap` 只在非编辑器强制重定向校准；`AthenaFearBinding.OnGUI` 开发叠层只在 Editor / Development Build 绘制（关卡内的基线提示已改用 Canvas+TMP，Release 可见）；`SessionLogWriter` 在编辑器默认不落盘；`ConfrontTuning` 按平台选热调参 JSON 目录。

自检：菜单 `Paper Coffin → Audit → 编辑器与发布版一致性自检`，或批处理 `-executeMethod PaperCoffin.Editor.ParityAndLayoutAudit.Run`；日志关键字 `PARITY_AUDIT=OK`、`SCENE_UI_REBIND=OK`、`SKULL_REVEAL=OK`。

---

## 7. F8 一键演示恐惧信号（录像用）

进入关卡后按 **F8**，向 `AthenaReceiver` 注入一段标准恐惧概率曲线（0.30 升至 0.98 → 0.94 保持 15 秒 → 回落 4 秒，共 22 秒）；再按一次 F8 提前停止。所有恐惧反馈（压力灯、心电图、暗角/雾/血红天、心跳、随机跳脸、对峙黑白化）都通过既有链路自然触发，画面参数一个没改。保持段概率高于个体阈值上限 0.80，因此校准与否都能稳定演示。

- 屏幕顶部会显示「演示注入 · 标准恐惧脑电信号 · F8 停止 · 剩余 Ns」，日志 `[DemoFear] INJECT_START / INJECT_STOP`。
- **这是合成演示数据，不是真实脑机信号**，请勿用于课程验收取证；真实取证按上面第 2 节戴头环、走开场校准。
- 校准场景按 F8 无效（防止污染个体档案）；F9 仍是「减少闪烁」，两者不冲突。
- 排障：若按 F8 没反应，确认已在关卡场景（不是校准屏），且日志没有「当前场景没有 AthenaReceiver」。

---

## 8. 录像辅助键与本次反馈修正（2026-12-13）

- **F6**：切换「高恐惧翻物 100% 跳脸」，并临时跳过跳脸冷却；低压力区不触发，演出链路不变。无屏幕提示，日志 `[Fear jumpscare] DEMO_FORCE_CHANCE=...`。
- **F7**：无视遭遇冷却立刻开一场普通 3D 对峙；已在场中则无操作，结算走原路径。无屏幕提示，日志 `[DemoShortcut] STANDOFF_FORCE=OK`。
- 两个键都只在关卡场景的游玩阶段生效，校准场景禁用；都不改脑机冻结模型、服务协议与阈值判定，不能作为真实取证。
- 右下角心电图已真正启用：场景节点从隐藏改为常驻，补 `CanvasRenderer` 兜底与深色底衬。
- 纸灵高恐惧逼近：≥0.75 时 16s 一轮（原 8s 太频繁，已翻倍），响亮咆哮 + 3 声渐进脚步，随后每隔 1s 靠近两次；袭击后冷却 30s→15s（场景值已同步）。同一压力档下积温按 2.0/s 快速下降，优先于香火房聚气回血。
- 音频：BGM 音量不变、满压音高 0.87；心跳 0.42~0.94 音量、0.95~0.34s 间隔、音调更低；耳语 0.12→0.28 并拉大动态。
- 高恐惧「中间发黄」已修：红烛染成血红、雾转暗红、血色隧道中心保留淡红；回归断言 `断言45_高恐惧是红色不是中心发黄`。

