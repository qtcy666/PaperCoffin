# PaperCoffin × Muse S Athena 恐惧检测｜课程组启动说明

> 本机已完成接入与 Demo 联调。所有路径都是本机实际路径；`D:\PaperCoffin` 只是原作者电脑上的交接记录，本机不存在，不要按它找工程。

## 0. 两个目录

| 用途 | 路径 |
|---|---|
| 完整 Unity 工程 | `D:\Unity_Hub\GameDev\06_Projects\PaperCoffin` |
| 私下交接的发布包 | `D:\Unity_Hub\纸灵\FearSystemRelease` |
| 服务启动目录 | `D:\Unity_Hub\纸灵\FearSystemRelease`（含 `Start-Athena.ps1`） |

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
4. 从**正常开始菜单**进入：`IntroScreen` →「新游戏」→ `ModeSelectPanel` 选模式（建议「两者辅助」，策划里就是「脑机压力联动氛围」）→ 进入宅子 `Mansion` 场景。
   `IntroScreen` 是 Mansion 场景内的面板，不是独立场景；批处理/自动化下游戏会按原设计自动跳过它。
5. 观察既有画面效果：FEAR 时全屏暗角/雾/血色晕染增强（`Vignette` 层 alpha 上升）；NON_FEAR 与 UNKNOWN 退回游戏原有的压力强度。左上角开发叠层显示 `seq / 状态 / UNKNOWN 原因 / 效果值`；按钮「切换独立游戏效果（玩家按钮）」始终可用。
6. 验证信号失效：**关掉服务窗口**，接收器 400ms 时效检查 + 断流判定后进入 UNKNOWN，EEG 贡献撤销；按钮开启的蓝色边条仍在。重新 `& .\Start-Athena.ps1 -Demo`，等约 2 秒预热后效果恢复。

## 2. 戴头环（现场，本机待测）

1. 在 Windows 上连接 Muse S Athena，**Xmuse Direct** 里启动 EEG LSL outlet，确认声明 `EEG1`–`EEG4` 原序、`microvolts`、四通道 256 Hz。默认匹配 outlet 名末段 `MuseS-E85A`；设备不同传 `-LslName '实际名称'`。
2. 在发布包根目录：
   ```powershell
   & .\Start-Athena.ps1 -Install -Device     # 首次，额外安装 pylsl
   & .\Start-Athena.ps1 -Device              # 以后
   ```
   看到 `LSL connected` 与采集时间基准、以 `mode=device` 发布即就绪。
3. 游戏入口同上。有一个真实有效窗口即可验证设备链路；**不需要让佩戴者刻意诱发恐惧，也不要为了凑状态改阈值**。停止送数检查 UNKNOWN 与效果撤销；重新接上等约 2 秒采集预热。
4. 本机**没有** Xmuse Direct、没有 pylsl、没有头环，所以设备链路本次未实测，详见《EEG_接入实测报告》的「待现场验证」。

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
