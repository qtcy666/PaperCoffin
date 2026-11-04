# 《守灵》（Paper Coffin）Unity 工程交接说明 v1.0

> **2026-11-01 已过时，仅供历史参考。** 当前工程在 `D:\Unity_Hub\GameDev\06_Projects\PaperCoffin`，PlayMode **102 / 102** 通过（`t_v29`），呈现层已改为屏幕空间插画 + UV 热点。请以 [守灵_项目交接.md](守灵_项目交接.md) 为准。

**给**：技术组
**工程根**：`D:\Unity_Hub\GameDev\06_Projects\PaperCoffin`
**当前状态**：场景已由脚本全自动生成，PlayMode **102 / 102 通过**（2026-11-01 验证）

> 本文只讲**工程现状与怎么接手**。玩法规则见 [玩法与游戏逻辑设定.md](玩法与游戏逻辑设定.md)、[MMVP玩法与流程设定.md](MMVP玩法与流程设定.md)，美术规范见 [美术适配方针.md](美术适配方针.md)。
> **核心原则**：场景里的东西**没有一个是在 Scene 视图里手工拖的**，全部来自编辑器脚本。要改布局改脚本，不要拖场景。

---

## 1. 环境与版本

| 项 | 值 |
| --- | --- |
| 引擎 | Unity **6000.6.6f1** |
| 渲染 | URP **17.6.0** |
| 色彩空间 | **Linear** |
| 输入系统 | Active Input Handling = **Both**（`activeInputHandler: 2`） |
| 产品名 / 版本 | `Paper Coffin` / `0.1.0` |
| EEG 接入包 | `com.papercoffin.eegstress`（**本地 UPM**，源码在 `D:\Unity_Hub\GameDev\03_EEG\unity_package\EEGStress`） |
| 字体 | `PaperCoffinSC SDF`（由 `TmpFontBuilder` 生成，源字体在 `Assets/_Project/Art`） |
| 版本控制 | 已 `git init`，`.gitignore` / `.gitattributes` 就位 |

**EEG 服务是独立进程，不在 Unity 工程里**：

```powershell
cd D:\Unity_Hub\GameDev\03_EEG
.\.venv\Scripts\python.exe bridge\server.py --source mock --mode rising
# WebSocket: ws://127.0.0.1:8765
# 开发期可用热键 1..5 模拟不同压力水平
```

> 没有设备、没有服务时，游戏会自动进入**降级模式**（`DegradedBanner` 会提示），玩法流程仍然完整可走。

---

## 2. 打开与运行

```powershell
# GUI 打开
& 'D:\Unity_Hub\Editor\6000.6.6f1\Editor\Unity.exe' -projectPath 'D:\Unity_Hub\GameDev\06_Projects\PaperCoffin'
# 或 Unity Hub → Add → 选目录；首次导入 Library 约 1~2 分钟
```

**跑起来**：打开 `Assets/_Project/Scenes/Mansion.unity` → Play。

| 输入 | 行为 |
| --- | --- |
| `A` / `D` 或 `←` / `→` | 左右转头（110°/s，无俯仰） |
| **鼠标左键** | 点选交互（门 / 物品 / 机关 / 纸条） |
| 鼠标移动 | **不控制视角**，只移动光标 |
| `Esc` | 菜单 / 暂停 |
| `F1` | 调试面板 |
| `F2` | 校准界面切换 |

> **重要**：这个工程**没有 WASD 移动**，是"定点视角 + 点选热点"的设计。玩家站在房间的固定站位点，只能转头和点选。这是与 2D 全屏插画美术方案绑定的，不要"顺手加个自由走"。

---

## 3. 目录结构

```
PaperCoffin/
├─ Assets/
│  └─ _Project/                 <- 我们自己的东西全在这里
│     ├─ Art/                  14 prefab + 5 asset + 字体（占位美术与 UI 资源）
│     ├─ Audio/                （空，待接入）
│     ├─ Data/                 85 个 ScriptableObject
│     │   ├─ Rooms/    15 个
│     │   ├─ Doors/    17 个
│     │   ├─ Items/     3 个
│     │   ├─ Puzzles/   1 个
│     │   └─ Readables/ 1 个
│     ├─ Editor/               6 个编辑器脚本（生成流水线）
│     ├─ Prefabs/              （空）
│     ├─ Scenes/               3 个场景
│     ├─ Scripts/              45 个运行时脚本
│     └─ Tests/PlayMode/       3 个测试文件（37 条断言）
├─ Packages/manifest.json
├─ ProjectSettings/
└─ README.md
```

**三个 asmdef**（编译隔离）：

| asmdef | 位置 |
| --- | --- |
| `PaperCoffin.Game` | `Assets/_Project/Scripts/` |
| `PaperCoffin.Editor` | `Assets/_Project/Editor/` |
| `PaperCoffin.Tests.PlayMode` | `Assets/_Project/Tests/PlayMode/` |

命名空间约定：`PaperCoffin.<模块>`（EEG 包用 `PaperCoffin.EEG`）。

---

## 4. 场景

| 场景 | 大小 | 说明 |
| --- | --- | --- |
| **`Mansion.unity`** | 890 KB | **主场景**。全宅 15 房间 / 17 门 / 全部热点与 UI，由 `MansionBuilder.Rebuild` 全量生成 |
| `Calibration.unity` | 23 KB | 校准界面 A（EEG 信号检查、降级说明） |
| `Corridor.unity` | 7.9 KB | 走廊测试场景（早期验证用，可留可删） |

### Mansion.unity 的结构

```
Mansion
├─ Main Camera
├─ Player（PlayerLook + 相机挂点）
├─ Rooms/            <- 15 个房间根节点，每个下面是墙体/地板/门/热点
│   ├─ Room_starting_bedroom/
│   ├─ Room_main_hall/
│   └─ ...
├─ Managers/         <- GameStateManager / InteractionManager / RoomPresenter / AmbientController ...
├─ Canvas_RT/        <- 渲染到 RenderTexture 的 UI（暗角、烛光、天色、淡黑层、退回热区）
└─ Canvas_Main/      <- 主 UI（压力条、阅读面板、机关面板、结束画面）
```

> `Canvas_RT` 是**渲染到 RenderTexture** 的，所以**不能**用 `ScreenCapture` 直接截到。要截图验证 UI，走 `Canvas_Main` 或直接读 RenderTexture。

---

## 5. 运行时脚本（45 个，按模块）

### 5.1 Core — 状态与会话

| 脚本 | 行数 | 职责 |
| --- | --- | --- |
| `GameStateManager` | 241 | **全局状态机**。房间切换 `MoveTo(roomId, viaDoorId)`、Phase 流转、事件广播 |
| `GameState` | 60 | 状态数据（当前房间、已获物品、门锁状态、压力值） |
| `GameEvents` | 101 | 事件定义（房间变化、交互、压力变化、结束） |
| `Phase` | 13 | 阶段枚举（苏醒 / 校准 / 游玩 / 结束） |
| `BootIntent` | 51 | 启动意图（从哪个阶段进） |
| `IPointerSource` / `LegacyPointerSource` | 32 / 115 | 指针抽象与旧输入实现（鼠标点选） |
| `SessionClock` / `SessionRecorder` / `SessionSummary` | 50 / 129 / 29 | 会话计时、实验数据记录、汇总（EEG 实验用） |

### 5.2 Interaction — 交互

| 脚本 | 行数 | 职责 |
| --- | --- | --- |
| `InteractionManager` | 200 | 射线拾取 + 悬停 + 点击派发 |
| `IInteractable` | 26 | 交互接口（`Interact()`） |
| `DoorInteractable` | 205 | 门：锁判定、钥匙消耗、触发换房 |
| `KeyPickupInteractable` | 93 | 拾取物品 |
| `PuzzleBoxInteractable` | 80 | 机关盒（打开机关面板） |
| `ReadableInteractable` | 69 | 可读物（打开阅读面板） |
| `HoverHighlight` / `CursorFeedback` / `CursorState` | 96 / 130 / 33 | 悬停高亮、光标反馈、光标状态 |

### 5.3 World — 空间与表现

| 脚本 | 行数 | 职责 |
| --- | --- | --- |
| `RoomPresenter` | 415 | **房间切换核心**：淡入淡出、站位、**进门朝向（入口墙对立面 + 25° 斜角）**、**转头限位（房间 ±15°/走廊天井 ±30°）**、`CanGoBack` / `TryGoBack` |
| `PlayerLook` | 119 | 转头（A/D），`SetView(base, limit)` 限位 |
| `RoomView` | 113 | 单个房间节点（`RoomId` / `GetCenter` / `GetEntryPoint`） |
| `MansionLayout` | 99 | 房间/门查询（`FindRoom` / `FindDoor`） |
| `AmbientController` | 309 | 氛围：暗角、烛光、天色、压力联动 |
| `DoorStateVisual` | 158 | 门的状态表现（开/关/锁/封印） |
| `WorldHintLabel` | 163 | 世界空间提示标签 |
| `BillboardToCamera` | 43 | 广告牌朝向相机 |
| `SliceEntrypoint` | 47 | 场景入口引导 |
| `RoomDefinition` / `DoorDefinition` / `ItemDefinition` / `PuzzleDefinition` / `ReadableDefinition` | 53/42/30/41/28 | 数据类定义 |
| `RoomKind` / `LockKind` / `AlertMode` / `EyeKind` / `EyeKindText` | 15/17/17/25/29 | 枚举与枚举文本（睛的种类：竖/圆/闭/无） |

### 5.4 UI — 界面

| 脚本 | 行数 | 职责 |
| --- | --- | --- |
| `UIManager` | 218 | UI 总控 |
| `PuzzleBoxPanel` | **708** | 机关面板（瞳眼交换）——**最复杂的 UI** |
| `CalibrationOverlay` | 303 | 校准界面 A |
| `EndScreen` | 292 | 结束画面（黑幕与文案的层级已修正） |
| `ReadablePanel` | 286 | 阅读面板（纸条/书/日记，支持自动翻面） |
| `EcgGraph` | 245 | 生理信号曲线 |
| `DebugOverlay` | 235 | 调试面板（F1） |
| `StressAmbientBar` | 159 | **压力条（心气 HUD 的雏形）** |
| `DegradedBanner` | 194 | 降级模式提示（无 EEG 设备时） |
| `AudioStatusLabel` / `StatusLabel` | 99 / 101 | 状态标签 |
| `ProceduralTextures` | 111 | 程序化贴图（占位美术） |
| **`BackHotspot`** | 88 | **画面下边缘的"退回上一处"热区** |

---

## 6. 数据资产（ScriptableObject）

| 目录 | 数量 | 说明 |
| --- | --- | --- |
| `Data/Rooms` | **15** | 每个房间：`roomId` / 显示名 / `kind` / 尺寸 / 位置 / `canIncense` 等 |
| `Data/Doors` | **17** | 每扇门：`doorId` / `roomA` / `roomB` / 双向锚点 / `lock` |
| `Data/Items` | 3 | `key_bedroom` / `key_chest` / `key_hall` |
| `Data/Puzzles` | 1 | `Puzzle_organbox_ancestral_hall`（祠堂瞳眼机关盒） |
| `Data/Readables` | 1 | `book_dressing_room`（起始卧室的书） |

### 房间与门（当前数据）

15 个房间：`backyard`(后院) / `master_bedroom`(主卧) / `kitchen`(厨房) / `north_corridor`(北走廊) / `central_hall`(中堂) / `ancestral_hall`(祠堂) / `central_corridor`(中央走廊) / `study`(书房) / `west_corridor_lower`(西廊·下) / `east_corridor_lower`(东廊·下) / `skywell`(天井) / `south_corridor`(南走廊) / `main_hall`(主厅) / `starting_bedroom`(起始卧室) / `gate`(大门)

17 扇门：`D01`\~`D17`（完整连接表见玩法文档 1.4）。

> **部分门故意不居中**（祠堂南墙 0.4 / 厨房南墙 0.4 / 主卧南墙 0.3 / 主卧东墙 0.65 / 侧廊那端 0.12）。这是美术出图的依据，`断言34` 会守住，**不要改回中点**。

---

## 7. 构建流水线（全自动，无需拖场景）

| 脚本 | 行数 | 作用 |
| --- | --- | --- |
| **`MansionDataSeeder`** | 553 | 生成/刷新 15 房间 + 17 门 + 物品 + 谜题 + 可读物（一次性写完 `Data/`） |
| **`MansionBuilder`** | **2246** | **从数据全量重建 `Mansion.unity`**：房间几何、门、热点、UI、Managers 全部生成并接线 |
| `PlaceholderArtFactory` | 1068 | 生成占位美术（程序化贴图、占位 prefab、文字标签） |
| `PlaceholderSpec` | 389 | 占位参数常量（墙高 3.6 / 门宽 1.7 / 门高 2.6 / 眼高 1.55 / FOV 62 / 入口内缩 1.6 等） |
| `TmpFontBuilder` | 338 | 生成 `PaperCoffinSC SDF` 中文字体 |
| `DataSourceSwitcher` | 206 | 切换 EEG 数据源（真实 / Mock） |

### 在编辑器里重建

菜单里执行（或命令行 `-executeMethod`）：

```
PaperCoffin/Data/Reseed All          -> MansionDataSeeder.SeedAll
PaperCoffin/Scene/Rebuild Mansion    -> MansionBuilder.Rebuild
```

### 命令行（batchmode）全量重建

```powershell
$unity = 'D:\Unity_Hub\Editor\6000.6.6f1\Editor\Unity.exe'
$proj  = 'D:\Unity_Hub\GameDev\06_Projects\PaperCoffin'
$log   = 'D:\Unity_Hub\GameDev\_Download\mansionbuild.log'

foreach ($p in @(Get-Process Unity -ErrorAction SilentlyContinue)) { Stop-Process -Id $p.Id -Force }
Start-Sleep -Seconds 3

Start-Process -FilePath $unity -PassThru -WindowStyle Hidden -ArgumentList @(
  '-batchmode','-projectPath',$proj,
  '-executeMethod','PaperCoffin.EditorTools.MansionBuilder.Rebuild',
  '-logFile',$log
)
```

重建完成会在 `D:\Unity_Hub\GameDev\_Download\build_mansion_result.txt` 写出报告，首行应为：

```
MANSIONBUILD_RESULT=OK
rooms=15
entry_points=34
door_hotspots=34
gen_objects=435
wire_fail=0
mismatch=0
```

> `wire_fail=0` / `mismatch=0` 是**接线校验**：任何一个引用没接上都会在这里报出来。看到非 0 就说明生成器有问题，别在场景里手动补。

---

## 8. 自动化测试（37 条，PlayMode）

| 文件 | 行数 | 内容 |
| --- | --- | --- |
| `MansionLayoutTests` | 546 | 数据与拓扑：可达性、门数与房间数、走廊、偏心锚点 |
| `MansionSceneTests` | 719 | 场景验收：几何、门、热点、射线、UI、朝向、限位、退回 |
| `MockStressSourceTests` | 152 | Mock 数据源回归 |

**跑测试**：

```powershell
$unity = 'D:\Unity_Hub\Editor\6000.6.6f1\Editor\Unity.exe'
$proj  = 'D:\Unity_Hub\GameDev\06_Projects\PaperCoffin'
$xml   = 'D:\Unity_Hub\GameDev\_Download\testresults.xml'
$log   = 'D:\Unity_Hub\GameDev\_Download\playmode.log'

Start-Process -FilePath $unity -PassThru -WindowStyle Hidden -ArgumentList @(
  '-batchmode','-projectPath',$proj,
  '-runTests','-testPlatform','PlayMode',
  '-testResults',$xml,'-logFile',$log
)
```

当前基线：**`total=37 passed=37 failed=0`**（`D:\Unity_Hub\GameDev\_Download\testresults_fp13.xml`）。

**主要断言**：

| 断言 | 守什么 |
| --- | --- |
| 01 | 可达集合（14 个房间） |
| 02 | 可通行门数（按数据推导） |
| 08 | 五条走廊 |
| 27 | 北向门链：主厅→南走廊→天井→中央走廊→中堂 |
| 32 | 天井北墙并排三门 + 南墙通南走廊 |
| **34** | 6 处偏心锚点 + 走廊 20m |
| **35** | 进门朝向 = 入口墙对立面 + 25°（205°） |
| **36** | 转头限位：房间 15° / 走廊天井 30° |
| **37** | `BackHotspot` 存在 + `TryGoBack` 原路退回 |

---

## 9. 已实现 / 占位 / 未实现

### 9.1 已实现（可用）

| 系统 | 状态 |
| --- | --- |
| 全宅 15 房间 / 17 门几何与连通 | ✅ |
| 房间切换（淡入淡出、站位、来路记录） | ✅ |
| 进门朝向（对立面 + 25° 斜角） | ✅ |
| 转头限位（15° / 30°） | ✅ |
| 画面下边缘"退回上一处" | ✅ |
| 门：锁判定 / 钥匙消耗 / 封印 | ✅ |
| 物品拾取、阅读面板、机关面板 | ✅ |
| 压力条（心气 HUD 雏形）、暗角、烛光、天色 | ✅ |
| EEG 接入（WebSocket + Mock + 降级） | ✅ |
| 校准界面 A、结束画面 | ✅ |
| 全量生成流水线 + 37 条自动化测试 | ✅ |
| **美术终稿接入（5 区域 / 10 张插画）** | ✅ 见第 13 章 |

### 9.2 占位（等美术替换）

| 内容 | 现状 |
| --- | --- |
| 房间画面 | **程序化生成的纯色/渐变占位贴图**（`PlaceholderArtFactory`），不是插画 |
| 门 | 占位 prefab + 文字标签 |
| 物品 / 机关 | 占位 prefab |
| 音效 | **完全没有**（`Audio/` 是空目录） |

> 换美术时**只替换贴图与 prefab 外观**，不要动房间节点结构与热点位置（测试会守）。

### 9.3 未实现（按玩法文档要做）

| 内容 | 见 |
| --- | --- |
| **凝视对峙（SSVEP 注视序列 + 缝合口崩解）** | 玩法文档 5.10 / MMVP 7 |
| **心气 = 格 + 积温**（当前只有压力条雏形） | 玩法文档 2 |
| 香火系统（插香、1/2/3 支效果、相邻互斥、存续时长） | 玩法文档 3 |
| 存档（插香即存档 + 死亡回退） | 玩法文档 4 |
| 纸灵 AI（游荡 / 接近 / 遭遇） | 玩法文档 5 |
| 追逐战（`chaseEnabled`，完整版才用） | 玩法文档 5.5 |
| 电话事件 | MMVP 5.5 |
| 天平置换 / 残缺的书 / 完整的书 | MMVP 6.2 |
| 中堂仪式 | 玩法文档 8.8 |
| 结局二选一 | 玩法文档 10 |

---

## 10. 已知限制与坑（踩过的，别重复踩）

### 10.1 编码（最容易翻车）

| 规则 | 说明 |
| --- | --- |
| 含非 ASCII 的 `.cs` / `.ps1` **必须 UTF-8 with BOM** | 无 BOM 会被按 ANSI 解析 → 中文乱码或语法错误 |
| `.md` / `.json` / `.py` / `.asmdef` **不要 BOM** | 加 BOM 反而破坏工具链 |
| 行尾不统一 | `MansionBuilder.cs` / `PlaceholderSpec.cs` / `BillboardToCamera.cs` 是 **CRLF**；其余脚本是 **LF**。批量改文件时留意，别把整个文件的行尾翻掉（git diff 会炸） |

### 10.2 Unity batchmode

| 坑 | 处理 |
| --- | --- |
| `-logFile` 被独占 | 用 `[System.IO.File]::Open($log,'Open','Read','ReadWrite')` + StreamReader 轮询，别直接 `Get-Content` |
| 任务完成后 Unity **不退出** | 轮询产物文件（报告/XML）出现后再 `$p.Kill()` |
| **不能加 `-nographics`** | 会 RenderTexture 崩溃（0xC0000005） |
| 连续跑任务 | 先 `Stop-Process Unity` + `Start-Sleep 2` |
| `-executeMethod` 的退出码**不可靠** | 判断"报告文件首行 + 日志关键字"，别看 exit code |
| `-runTests` **不能**和 `-quit` 同用 | 会漏掉测试 |

### 10.3 其他

| 坑 | 说明 |
| --- | --- |
| `ScreenSpaceOverlay` 的 UI 截不到 | 相机 `targetTexture` 截不到 Overlay 层，只能靠断言或实机确认 |
| 场景 YAML 把中文存成 `\uXXXX` | `grep 中文 Mansion.unity` 返回 0 是正常的，不是文件坏了 |
| 未装 `windows-il2cpp` | 只能跑编辑器 / Mono，**不能出 Windows 独立包**。要发版必须先装 |
| 没有可用的 Python | 系统 `python` 是 Microsoft Store 别名桩；`D:\Unity_Hub\GameDev\03_EEG\.venv` 里也没有图像库。图片处理请用 Node 或其他工具 |
| TMP `enableWordWrapping` 已废弃 | 改用 `text.textWrappingMode = TextWrappingModes.NoWrap` |
| `FindObjectsByType` | Unity 6000.6 用 `FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None)` |

---

## 11. 接手顺序建议

| 步骤 | 内容 | 验证方式 |
| --- | --- | --- |
| 1 | 装 Unity 6000.6.6f1，打开工程，跑 `Mansion.unity` | 能进房间、能转头、能点门 |
| 2 | 跑一遍 PlayMode 测试 | 应看到 `total=37 passed=37` |
| 3 | 执行一次 `Rebuild Mansion` | `MANSIONBUILD_RESULT=OK`、`wire_fail=0` |
| 4 | 读玩法文档第 2 章（心气）与 5.10 章（凝视对峙） | — |
| 5 | 先做**心气（格 + 积温）** | 数值最独立，改 `GameState` 与 `StressAmbientBar` |
| 6 | 再做**凝视对峙** | 需要 EEG 桥接的单次判定接口，先做降级版本（视角 ±8° 保持 3s） |
| 7 | 最后做**香火 / 存档** | 依赖心气，且要改 `GameStateManager` |

> **建议先做降级版对峙**：不用 EEG 也能跑通整条链路（注视用视角代替），这样美术和关卡可以并行推进，EEG 校准后面再替换。

---

## 12. 美术终稿接入（2026-10-29 完成）

### 12.1 接了什么

美术交付 5 个区域、10 张 1920×1080 插画，已全部接入：

| 美术区域 | 工程房间 | 文件 | 视向 |
| --- | --- | --- | --- |
| `starting_bedroom` | 起始卧室 | `bedroom_n` | 单视向 |
| `main_hall` | 主厅 | `hall_n` / `hall_s` | 双视向 |
| `skywell` | 天井 | `skywell_n` / `skywell_s` / `skywell_n_blood` | 双视向 + 血红变体 |
| `central_hall` | 中堂 | `hall_n` / `hall_s` | 双视向 |
| `corridor_main` | **5 条走廊共用** | `corridor_n` / `corridor_n_tension` | 常态 / 高压 |

> **`corridor_main` 是美术层面唯一没有对应房间 id 的区域**（工程有 5 条独立走廊）。导入时这张图被同时喂给 `north_corridor` / `central_corridor` / `south_corridor` / `west_corridor_lower` / `east_corridor_lower`。

### 12.2 怎么接的

| 项 | 位置 |
| --- | --- |
| 插画源文件 | `Assets/_Project/Art/SceneArt/<区域>/` |
| 导入设置 | `Editor/SceneArtImporter.cs`（Sprite / PPU 100 / 无 mipmap / CompressedHQ / Clamp） |
| 映射资产 | `Assets/_Project/Art/SceneArt/SceneArtLibrary.asset`（9 条映射） |
| 运行时表现 | `Scripts/World/RoomArtBackdrop.cs` |
| 场景节点 | `###GEN###/ArtBackdrop`（由 `MansionBuilder` 生成） |

**重新导入**：菜单 `PaperCoffin/Art/Import Scene Art`，然后跑一次 `Rebuild Mansion`。

### 12.3 为什么是「相机前方的一块平面」而不是「贴在房间北墙上」

终稿插画是 **16:9**，而房间墙面普遍是 **3~4:1**。直接贴墙会被纵向压扁或裁掉一半。所以改成：

- 平面放在相机正前方 `14m` 处，按 FOV 算出尺寸并放大 `1.25` 倍（`overscan`），保证转头 `±30°` 不露边；
- 平面**不随 yaw 旋转**，只做**横移**（`parallaxPerDegree = 0.011`）——所以转头看起来像是"看向插画的不同位置"，而不是"一块图片跟着你转"；
- 没有插画的房间（10 个）自动隐藏这一层，回落到原来的占位外壳。

★ 三个手感旋钮都在 `ArtBackdrop` 组件上：`distance` / `overscan` / `parallaxPerDegree`，**不用改代码**。

### 12.4 还没接的

| 项 | 说明 |
| --- | --- |
| 10 个未覆盖房间 | 走位、书房、厨房、主卧、北/东/西走廊、后院、大门 —— 仍是占位纯色 |
| 热点对位 | **门/物品热点仍是 3D 世界坐标**，没有按插画重排。需要按美术的 `*_hotspots.png` 标注版逐张对位 |
| 天井血红联动 | `AmbientController.CurrentAlert == SkyBlood` 时才切 `_blood`，目前压力系统还没接 |
| 走廊高压联动 | `AmbientController.Intensity >= 0.6` 时切 `_tension` |

> **热点对位是下一步最该做的事**。美术给了 7 张 `*_hotspots.png`（亮绿框=门、红色=身后来路），把它们和现有 3D 热点坐标逐一对齐，或者干脆改成 2D 点击区域。

## 13. 验证记录

| 日期 | 项 | 结果 |
| --- | --- | --- |
| 2026-10-20 | 数据生成 | `MANSIONDATA_RESULT=OK`（rooms=15 / doors=17） |
| 2026-10-22 | 场景重建 | `MANSIONBUILD_RESULT=OK`（entry_points=34 / door_hotspots=34 / gen_objects=435 / wire_fail=0 / mismatch=0） |
| 2026-10-22 | PlayMode | `total=37 passed=37 failed=0` |
| 2026-10-22 | 斜向构图 | 断言 35/36/37 通过（朝向 205° / 限位 15°·30° / 原路退回） |

产物位置：`D:\Unity_Hub\GameDev\_Download\`（`mansionbuild.log`、`build_mansion_result.txt`、`testresults_fp13.xml`、`playmode_fp13.log`、`shots\`）。
