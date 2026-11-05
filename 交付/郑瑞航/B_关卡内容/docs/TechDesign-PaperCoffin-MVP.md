# TechDesign — Paper Coffin（《纸灵》）· MVP

> 本文档按 Vibe-Coding 工作流的技术设计模板补齐，正文语言为中文，保留英文术语、文件名与标识符以便直接用于编码助手。
> 目标读者：以 AI（Cursor / Claude）为主要工程师、人类担任架构师与导演的 4 人学生团队。
> 配套文档：`docs/PRD-PaperCoffin-MVP.md`。两份文档的命名 stem 一致（`PaperCoffin`），便于 AI 编码助手互相引用。
> 口径：垂直切片 10-20 分钟；项目周期 8 周；压力值统一为 0-100。

---

## 1. How We'll Build It｜我们怎么构建

### Recommended Approach｜推荐方案：「AI 原生」路径

**Primary Recommendation: Unity（URP）+ C# + Cursor AI**

- **Why it's perfect for you｜为什么最适合你们：** ① Unity 的 API 是全世界文档最丰富的，遇到错误时 Cursor 很可能立刻就知道修法；② URP 让高质量的「仪式感恐惧」光照无需高端工作站即可实现；③ EEG 厂商 SDK 对 Unity 支持最完善；④ 团队不手写代码，C# 的公开语料密度直接决定 AI 一次生成即可用的比例。
- **What it costs｜费用：** 低。Unity 个人版免费；预算主要投向 EEG 硬件（200-500 美元）与 AI 订阅（约 50 美元 / 月）。
- **Time to learn｜学习时间：** 3-5 天（Unity 基础操作 + C# 语法熟悉）。
- **Limitations to know｜必须知道的限制：** ① 工程体积与编辑器资源占用较大；② 引擎不会替你解决 EEG 信号噪声，滤波必须自己实现；③ 完全依赖 AI 生成代码意味着**必须尽早建立中心化架构**（见下方架构铁律），否则第 4 周后集成会失控。

**成功率判断：** 高，前提是「平滑滤波」逻辑尽早实现。

**核心数据流（唯一需要被理解透彻的链路）：**

```text
EEG 硬件 (USB/蓝牙)
   ↓  厂商 SDK / API
BCIManager.cs（原始 float 读取 + 10 样本滑动平均滤波 + 基线归一化）
   ↓  StressLevel (float, 0-100)，固定频率刷新，超时沿用上一有效值
StressEnvironmentController.cs（压力 → 视觉参数）
AudioManager.cs（压力/专注 → 音频层）
UIManager.cs（HUD、校准界面、结束画面、理智值心电图）
   ↑  只读
SessionRecorder.cs（本地会话摘要，供结束画面读取）
```

**架构铁律（针对「集成落差」风险）：** 所有脚本不得互相直接引用，一律通过中心化管理器通信。任何跨模块需求都写成「向管理器订阅事件 / 读取公开属性」，绝不写 `FindObjectOfType` 式的隐式耦合。

**分工（人人都扮演「AI 编排者」）：**

| 角色 | 定位 | 关键任务 |
| --- | --- | --- |
| BCI 与系统负责人 | 桥梁 | 硬件到 Unity 的连接；用提示词驱动 AI 编写数据解析器与信号平滑逻辑。 |
| 玩法开发者 | 架构师 | 用 Cursor AI 提示所有游戏机制；管理 AI 生成脚本在 Unity 层级中的集成。 |
| 技术美术 | 世界搭建者 | Midjourney 制作贴图；用提示词驱动 AI 完成着色器 / 光照设置；组装 2.5D 环境。 |
| 体验与音频负责人 | 导演 | 叙事设计；驱动 ElevenLabs 生成配音；管理氛围与 UX / UI 反馈。 |

**8 周路线图：**

- 第 1-2 周｜建立连接：完成 BCI 的「Hello World」。里程碑：玩家能在空房间里行走，屏幕上的数字随其脑波变化。
- 第 3-5 周｜反应式闭环：让世界对数据做出反应。里程碑：可玩 Demo，玩家紧张时灯光闪烁或雾气出现。
- 第 6-8 周｜打磨与演示：确保 Demo 稳定且可展示。里程碑：一段打磨完善的、可演示的 10-20 分钟体验。

### 1.1 Assumptions｜继承自 PRD 与研究的假设

- **噪声假设**：假设原始 EEG 数据不可直接使用。缓解措施：立即实现 `MovingAverageFilter` 类。
- **延迟假设**：视觉变化必须在尖峰出现后 <500 毫秒内发生。缓解措施：使用 Unity 的 `Update()` 循环直接映射变量，而非重量级事件系统。
- **配合风险**：玩家可能觉得戴头环「不沉浸」。缓解措施：把「仪式」校准阶段包装成玩法机制（例如「纸灵需要与你的心神同步」）。

---

## 2. Alternative Options Compared｜备选方案对比

| 方案 | 优点 | 缺点 | 费用 | 到 MVP 时间 | 结论 |
| --- | --- | --- | --- | --- | --- |
| Unity（URP）+ C# | AI 知识储备庞大；BCI SDK 支持最好。 | 引擎略重。 | 免费（个人版） | 8 周（既定周期） | **胜出** |
| Godot + GDScript | 轻量；迭代极快。 | AI 对 GDScript 不够「专家」；BCI 插件较少。 | 免费 | 8-9 周（调试折损） | 备选 |
| Unreal + 蓝图 | 画面惊艳（Lumen / Nanite）。 | 学习曲线巨大；更难通过文本「凭感觉编码」。 | 免费（分成条款） | 12 周以上 | 避免 |

**关键决策（DR-01）：** AI 曾建议采用 Godot，理由是更轻量、迭代更快。团队改用 Unity + C#——LLM 对 C# 的公开资料密度远高于 GDScript，在团队不手写代码、完全依赖 AI 调试的前提下，这一差异是决定性的。验证方式：搭建后用同类提示词对比两边的生成与调试质量。

**其他已决策项：**

- **交互方式（DR-03）**：团队曾倾向 SSVEP，AI 曾建议 P300；最终 MVP 选择「鼠标完成操作、BCI 负责情绪检测」。P300 需要额外训练与较长刺激序列，SSVEP 需要稳定注视与专用刺激呈现，两者成本都高，且操作功能可由鼠标平替；操作类 BCI 留待有余力再做（列为 P1 候选）。
- **恐怖范式（DR-02）**：AI 建议采用「规则怪谈」。团队保留中式仪式与规则感，同时引入西式「无规则残暴」的不可预测性。原因是项目需要的是**实时**恐怖——对玩家当下的生理状态作出反应；纯规则怪谈偏静态解谜，同时必须保留中式丧葬风格以避免做成通用西方恐怖。

**被否决的方案（明确不做）：**

- BCI 直接驱动角色移动 / 攻击（P0 阶段）。
- 云端个性化档案与跨设备同步（与 BR-07 冲突）。
- 使用生成式 AI 在运行时生成叙事或惊吓（不可控、有延迟、有隐私风险，见第 7 节）。

---

## 3. Project Setup Checklist｜项目搭建清单

### Step 1: Create Accounts｜第 1 步：创建账号（Day 1）

只创建与既定方案真正相关的账号。本项目是**纯本地单机应用**，因此**不需要**托管服务账号、数据库账号或后端账号。

- [ ] Unity 账号（Unity Hub 登录用）— https://id.unity.com
- [ ] GitHub 账号（仓库与备份）— https://github.com
- [ ] EEG 厂商账号（下载 SDK / 桌面应用；候选 Emotiv / Muse / NeuroSky，选型见附录 A）— 待定，随选型确定
- [ ] Cursor 账号（AI 编码助手，付费档建议）— https://cursor.com
- [ ] （可选，第 8 周才需要）itch.io 账号 — https://itch.io
- [ ] **无需**：托管平台账号、数据库 / 后端账号、分析服务账号（与 BR-07「脑电数据仅本地」一致）

### Step 2: AI Assistant Setup｜第 2 步：AI 助手与工具链配置（Day 1）

- [ ] 安装 **Cursor AI**，并设为主要 IDE（Unity → Preferences → External Tools → External Script Editor）。
- [ ] 用所选工具的受支持账号登录 Cursor；确认订阅档位（重使用建议付费档）。
- [ ] 安装 Unity Hub 与 **Unity 2022.3 LTS**（选择 **URP** 模板）。
- [ ] 在 Cursor 中打开工程根目录（让 AI 建立项目结构索引，这对生成质量影响很大）。
- [ ] 硬件检查：连接 EEG 头环 → 用厂商桌面应用验证连接稳定。
- [ ] SDK 集成：下载 EEG 厂商提供的 `.unitypackage` 或 C# 封装（选型见附录 A）。

### Step 3: Project Initialization｜第 3 步：项目初始化

- [ ] Git 仓库：初始化 GitHub 仓库，`.gitignore` 忽略 `Library/`、`Temp/`、`Obj/`、`Build/`、`Logs/`、`UserSettings/`。
- [ ] 分支策略：`main` 永远可运行；功能分支 `feature/<简短名>`；合并前必须本地跑通一次演示流程。
- [ ] 按下方骨架建立目录与空脚本，然后才向 AI 提第一个功能请求。

### 仓库骨架（建议目录）

```text
/Assets
  /Scripts
    /BCI          BCIManager.cs, MovingAverageFilter.cs, SimulatedDataSource.cs
    /Environment  StressEnvironmentController.cs
    /Audio        AudioManager.cs
    /UI           UIManager.cs, CalibrationOverlay.cs, EndScreen.cs
    /Data         BaselineProfileStore.cs, SessionRecorder.cs
  /Scenes         Calibration.unity, Corridor.unity
  /Art            Backgrounds, Props, Effigies
  /Audio          Ambience, Whispers, SFX
/agent_docs       project_brief.md, tech_stack.md, testing.md
AGENTS.md         ← 项目约束（含「脑电数据不得上传」）、常用命令、验证预期
docs/             PRD-PaperCoffin-MVP.md, TechDesign-PaperCoffin-MVP.md, research-PaperCoffin.md
```

### 五分钟冒烟测试（每次合并前执行，Verification）

- [ ] 打开工程无编译错误。
- [ ] `SimulatedDataSource` 打开时，HUD 上压力值在 0-100 之间平滑变化，无闪烁。
- [ ] 校准流程可走完 30 秒并生成基线。
- [ ] 主体场景能从起点走到结束画面，无报错。
- [ ] 拔掉（或关闭）设备后游戏不崩溃。

**常用命令 / 操作（当前可用的部分）：**

```text
# 版本控制
git clone <repo-url>            # 初始化后按需
git checkout -b feature/bci-bridge

# 运行
Unity Hub → 打开项目 → 打开 Scenes/Corridor.unity → Play
模拟数据模式：勾选 BCIManager 上的 "Use Simulated Source" 开关（无设备时必须打开）

# 构建（Windows）
Unity Editor → File → Build Settings → Windows Standalone → Build
可选自动化（待实现，需先补 Editor/BuildScript.cs 的 PerformBuild 方法）：
Unity.exe -batchmode -quit -projectPath <path> -executeMethod BuildScript.PerformBuild
```

---

## 4. Building Your Features｜功能构建（Vibe-Coding 工作流）

### Feature 1: BCI 数据桥（FR-01）

1. 创建脚本 `BCIManager.cs`。
2. 给 Cursor 的提示词：「为 Unity 创建一个 C# 脚本，通过蓝牙 / 串口连接 [硬件名称]。它接收一个原始 float 值，应用 10 个样本的滑动平均滤波以平滑噪声，并输出归一化到 0 到 100 的 `StressLevel`。」
3. 创建「模拟数据」模式，以便在没有头环时也能测试游戏（`SimulatedDataSource.cs`）。
4. 实现业务规则：#BR-02 钳制到 0-100 并记录日志；#BR-03 超时沿用上一有效值；#BR-05 会话开始前确定模式，模拟数据不写入基线档案。
5. **验收：** 在 Unity 中成功解析实时的压力百分比数值（真机日志 + 模拟模式运行记录）。

### Feature 2: 反应式环境（FR-03）

1. 在 Unity URP 中设置一个包含暗角（Vignette）与雾（Fog）的 Volume Profile。
2. 给 Cursor 的提示词：「编写脚本 `StressEnvironmentController.cs`，从 `BCIManager` 获取 `StressLevel`。当 `StressLevel` 从 0 增至 100 时，将 Vignette 强度从 0.2 增至 0.5，雾密度从 0.01 增至 0.08。使用 `Mathf.Lerp` 实现平滑过渡。」
3. 禁止单帧突变；所有表现参数变化必须经过插值。
4. **验收：** 压力 >70% 时可见效果被触发；压力 0→100 的录屏逐帧延迟比对 <500 毫秒。

### Feature 3: 仪式（校准系统，FR-02）

1. 创建一个名为「仪式」的 UI 覆盖层（`CalibrationOverlay.cs`）。
2. 实现计时器。计时期间，采样 EEG 共 30 秒，以计算 `BaselineMin` 与 `BaselineMax`。
3. 用这两个值来缩放之后所有的压力读数。
4. 实现失败路径（#BR-01）：无有效信号 → 停留本界面提示重试；连续 2 次失败 → 显示「以凡人之路前行」，进入无 BCI 模式（#BR-06 例外）。
5. **验收：** 一段 30 秒的基线阶段，为不同的人正确建立 0-100 量表。

### Feature 4: 音频映射（FR-03 的听觉面）

1. 创建 `AudioManager.cs`，管理环境风声、低频嗡鸣、高频低语、心跳四个图层。
2. 图层音量由压力与专注驱动，同样使用插值平滑。
3. 低专注 / 注意力涣散时触发随机 3D 空间音频片段（低语、脚步），制造方位错觉。

### Feature 5: 垂直切片（FR-04）

1. 关卡按「一页流程图」评审后搭建：明确的起点、若干紧张节点、明确终点。
2. 场景数量与节点在 PRD 第 13 节（第 2-4 周）锁定。
3. 结束画面（界面 C）：黑屏 + 收束文案 + 本次会话摘要（最高压力点、持续时间）+ 重新开始 / 退出；进入后停止采样并释放设备句柄（#BR-08）。
4. **验收：** 一条可玩、有明确起止的 10-20 分钟关卡，端到端记录完整。

### P1 Features（有余力再做）

- **FR-05 动态难度**：检测到「挫败」（低专注 / 高压力）时高亮关键道具或放宽谜题要求。
- **FR-06 角色具象化**：压力骤升时角色生理性发抖或屏幕模糊；角色「理智值」下降，HUD 右下角以心电图呈现。

### 每项功能的完成判据（统一 Verification）

1. 在模拟数据模式下可复现。
2. 在真机下可复现（若设备已就位）。
3. 异常路径被覆盖：数据越界、数据超时、设备断开、不校准直接进关卡。
4. 已写入 PRD 的需求可追溯性表。

---

## 5. Design Implementation｜设计实现（「恐惧」系统）

### Matching Your PRD Vision: 「仪式感的恐惧」｜对齐 PRD 的视觉愿景

PRD 第 8 节给出的设计词是「肃穆、仪式、失控」。落地方式：**不写复杂着色器，而用参数映射**——把压力值直接接进 URP 的 Volume 参数与音频图层，让「失控」由玩家的生理状态驱动，而不是由脚本动画表演。

**视觉变量映射表：**

| 压力值 | 视觉效果（URP） | 音频效果（空间） |
| --- | --- | --- |
| 0-30% | 视野清晰，灯光昏暗。 | 环境风声，远处的寂静。 |
| 31-70% | 轻微暗角，雾气变浓。 | 低频嗡鸣（次低频）。 |
| 71-100% | 重度暗角，屏幕模糊，红色调。 | 高频低语，心跳声。 |

**表现层约束：**

- 全部过渡使用 `Mathf.Lerp`，禁止单帧跳变（否则「特性」变成 bug）。
- 「屏幕模糊 / 红色调」在 PRD 中标注为「待定」，实现前需在真机上评估是否加重眩晕；若影响可读性则降级为温和版本。
- 光源（油灯、红蜡烛）的闪烁幅度随压力变化，但要有下限，避免光敏风险。
- 2.5D 视差按背景 / 中景 / 前景三层拆分，移动速度差制造纵深感与幽闭感。

**表现与叙事的结合点（沿用《纸灵》设定）：** 台词与提示写在环境里，不用弹窗。例如拿到香火后的提示文案为：**「游戏的难度和表现将会与您的恐惧程度有关，如有能力，请尽量保持镇定。」**；香炉旁的纸条内容为：**「香火不能断，灵不会去燃着香火的地方。」** 这类文案既是氛围，也是玩家理解 BCI 机制的唯一天然入口——MVP 阶段只保留其「教学」功能，不实现对应的完整玩法。

---

## 6. Database & Data Storage｜数据与存储

### Simple Setup for Your Needs｜适合本项目的简单方案

**结论：不需要数据库。** 本项目是单机游戏，只有两类纯本地小数据（校准基线、会话摘要），用 JSON 文件放在 `Application.persistentDataPath` 即可；不引入数据库服务、账号体系或云同步。

**存储策略：**

- 本地模式（MVP）：使用 `PlayerPrefs` 或简单的 JSON 文件，保存玩家的「基线压力档案」。
- 隐私约束：脑电数据仅保存在本机，不上传、不采集可识别个人身份的信息（#BR-07、PRD 第 9/10 节）。
- 全局模式（可选 P1，默认停用）：Supabase 的「全球恐惧计」与「仅本地存储」的承诺冲突，启用前必须先更新隐私条款（PRD 第 13 节）。

**数据模型（MVP 最小集）：**

| 实体 | 字段 | 说明 |
| --- | --- | --- |
| BaselineProfile | deviceId、capturedAt、baselineMin、baselineMax、sampleCount | 一次校准产生一条；用于把原始读数归一到 0-100 压力值。 |
| SessionSummary | startedAt、endedAt、peakStress、peakTimestamp、durationSec、bciEnabled | 一次会话一条；供演示结束画面（界面 C）读取。 |
| StressSample（内存态） | timestamp、rawValue、smoothedValue、isValid | 仅运行时存在，默认不落盘。 |

**存储实现要求：**

- 落盘位置：`Application.persistentDataPath`，文件名固定（如 `baseline_profile.json`、`session_summary.json`）。
- 写入时机：基线在采样结束写入一次；会话摘要在进入结束画面时写入一次；不做高频写盘。
- 异常处理：文件缺失 / 损坏时按「无档案」处理并重新校准，不崩溃。
- `deviceId` 使用设备序列号或本地生成的匿名标识，**不得**使用姓名、学号、邮箱等可识别信息。
- 模拟数据模式产生的记录必须打标或不落盘（#BR-05）。

---

## 7. Product AI Features｜产品内 AI 功能（Optional）

**结论：MVP 不包含任何产品内生成式 AI 功能。** 本节记录这一决策的理由与未来候选设计，以满足模板要求，同时避免范围膨胀。

**模板字段对照（与 PRD 第 10 节一致）：**

| 字段 | 本项目的取值 |
| --- | --- |
| Product AI | **无**（不引入任何产品内 AI / 自动化功能） |
| User Outcome | 不适用（无产品内 AI）。要玩家感知到的结果是「游戏在回应我的状态」，由确定性算法实现 |
| Data Access | 运行时无 AI 组件。开发期 AI 助手只能接触代码与工程结构，不得接触脑电原始数据或 PII |
| Provider / Retention | 运行时无云端供应商。开发期 Cursor / Midjourney / ElevenLabs 的留存与训练设置**待核实**（第 5-6 周） |
| Output Contract | 压力值 float，0-100 归一化；固定频率刷新；超时沿用上一有效值；越界 / NaN 钳制并记日志 |
| Human Confirmation | 降级模式由玩家明确选择；结束 / 退出 / 重启由玩家触发；涉真人数据与合规的决定由人确认 |
| Evaluation | 抖动、延迟（<500ms）、拔线故障安全、超时 / 越界注入、3 人基线差异、断网无请求、无 BCI 模式走查 |
| Telemetry / Cost | 无网络遥测（仅本地会话摘要，无 PII）；AI 订阅约 50 美元 / 月；不引入按调用计费 API |

### 7.1 为什么 MVP 不做

| 候选用法 | 为什么不做 |
| --- | --- |
| LLM 实时生成个性化惊吓文案 | 延迟不可控（与 <500ms 的承诺冲突）；效果不可预测；离线要求难满足。 |
| LLM 生成动态旁白 / 剧情分支 | 需要联网或本地大模型，成本与工程量都远超 8 周预算；且分支内容质量无法保证。 |
| 云端情绪档案与个性化模型 | 与 #BR-07（脑电仅本地）直接冲突。 |
| 用 ML 模型替代阈值判断 | 缺少标注数据（无被试数据集），无法在 8 周内验证；规则 + 滤波已能达成验收指标。 |

### 7.2 若未来要做（P1+ 候选设计草案）

**候选功能：基于状态的提示系统（AI Hint）**

- 触发条件：低专注 + 高压力持续 N 秒（N 待定，建议 15-20 秒）。
- 形态优先级：① 环境暗示（光照引导、音频方位）→ ② 文字提示。首选规则触发的预写文案，**不调用大模型**。
- 若确需生成式能力，必须满足以下约束：本地 / 离线推理；输入不得包含脑电原始数据或任何 PII；生成结果需经预写模板约束（不自由发挥）；单次成本上限与超时降级路径明确；失败时回退到预写文案。
- 评测：提示是否被玩家感知为「破坏沉浸」（问卷 + 观察），以及提示后卡关时长是否下降。
- 成本上限：不引入按 token 计费的线上 API；如需本地模型，须单独评估硬件要求并重估预算。

### 7.3 边界声明

- 本产品不做诊断、不做情绪评估报告、不向用户呈现「你的心理状态分析」。游戏只把生理信号用于**表现层**反馈。
- 不宣称能读出情绪真值；压力值是工程化的相对数值，不是医学指标。

---

## 8. Builder Exit Review｜构建者退出评估

> 什么时候应该停止「继续用 AI 敲提示词」，改为人工介入、换方案或降低目标。

**六项交付前必查（Builder Exit 清单）：**

- **Source ownership｜代码归属：** 全部源码在团队自己的 GitHub 仓库中（`main` 永远可运行），无任何部分锁在 AI 工具或第三方构建器内；任何人 clone 后可用 Unity 直接打开。
- **Local verification｜本地可验证：** 冒烟测试（第 3 节）+ 每项功能的完成判据都在本机可复现，且不依赖任何在线服务。
- **Secrets｜密钥与凭据：** 项目**不需要**任何 API key 即可运行与构建（无云端调用）；若未来引入需要密钥的服务，密钥不得写进仓库，走 `.gitignore` 的本地配置。
- **Data-scope / privacy rules｜数据边界：** 脑电数据不出本机（#BR-07）；无账号体系、无用户数据表、无云端权限配置需要维护——这是本项目最简单也最不能破的一条。
- **Deployment owner｜发布负责人：** 团队内指定一人（建议 BCI 与系统负责人）持有 Unity / GitHub / itch.io 账号与构建流程，避免「只有某个人的机器能打包」。
- **Exit plan｜退出计划：** 换工具不需要重写文档——`docs/PRD-PaperCoffin-MVP.md` 与 `docs/TechDesign-PaperCoffin-MVP.md` 是完整交接面；若团队解散或延期，任何接手者可从这两份文档 + 仓库继续。

**触发退出的信号（任一出现即停工评审）**

| 信号 | 判断标准 | 处理方式 |
| --- | --- | --- |
| 集成反复失败 | 同一集成问题连续 3 次提示仍未解决 | 停止提示，改为人工梳理脚本依赖关系图，先修架构再写代码。 |
| 数据层不可信 | 真机压力值长期无法稳定在合理范围（无论怎么调滤波） | 考虑更换 EEG 设备 / SDK（见附录 A），或降级为「仅模拟数据 + 说明性演示」。 |
| 性能不达标 | 中端机器无法稳定 60 FPS，或延迟无法压到 1 秒内 | 砍表现层：减少 Volume 效果与音频层数，优先保住延迟指标。 |
| 隐私红线被触碰 | 任何方案要求上传脑电数据 | 立即否决该方案，不做例外。 |
| 范围失控 | 第 5 周末仍无一条可走通的端到端流程 | 冻结功能，只做「走廊 + 一个反应 + 结束画面」的最小闭合。 |
| 时间触底 | 第 7 周结束时存在崩溃或必须修的核心 bug | 停止打磨，进入「稳定优先」模式：宁可少一个效果，不可留一个崩溃。 |

**退出后的人工职责：** 架构决策、性能优化方向、叙事与氛围判断、以及任何涉及真人数据与合规的决定，**必须由人来做**。AI 只负责实现。

**退出评估记录表（每次评审填写）**

| 日期 | 触发信号 | 观察到的事实 | 决定 | 负责人 |
| --- | --- | --- | --- | --- |
| 待填 | 待填 | 待填 | 待填 | 待填 |

---

## 9. Agent Orchestration Decision｜Agent 编排决策

> 这个项目要不要用多个 AI agent 协作（编排 / 子代理 / 自动流水线）？

**结论：MVP 阶段不使用多 agent 编排。采用「单编码助手（Cursor）+ 中心化管理器架构」即可。**

**需求 → 是否编排 对照表（模板要求的判断面）：**

| 需求 | 是否需要编排 | 决定 |
| --- | --- | --- |
| 从数据模型自动生成代码 / 迁移 | 否 | 本项目无数据库，无此需求 |
| 多步骤的调研 / 抓取 / 解析流水线 | 否 | 研究已在 PRD 阶段完成 |
| 定期自动生成内容或批量媒体生产 | 否（MVP）/ 是（后期批量出图） | 第 8 周前手动执行；若进入内容层再评估 |
| 对代码库做端到端测试并自动修复 | 否 | 规模与收益不匹配，改为人工跑冒烟测试 |
| 需要跨多应用的协调（邮件 / 日程 / IM） | 否 | 无此需求 |

**理由：**

- 项目规模小：约 10-15 个脚本、2 个场景，单会话上下文完全装得下。
- 编排带来的收益（并行、自动分工）在这个体量上小于其成本（上下文漂移、重复实现、相互覆盖文件）。
- 风险点不是「写得不够快」，而是「架构不一致」——这恰恰是编排会放大的问题。
- 团队 4 人各自使用自己的 AI 会话，天然就存在多 agent 的协作面；真正的解法是文档与约定，而不是自动编排。

**团队层面的「轻编排」约定（必须遵守）：**

1. `docs/TechDesign-PaperCoffin-MVP.md` 与 `AGENTS.md` 是所有 AI 会话的共同事实来源；提示词开头附上相关章节。
2. 一人一分支；同一脚本同一时间只由一人负责修改。
3. 跨模块需求先在文档里写清接口（属性和事件签名），再让 AI 实现。
4. 每次合并前跑第 3 节 Step 3 的冒烟测试。
5. 谁提出架构变更，谁负责更新文档；文档不同步视为未完成。

**什么时候升级为真正的编排（后续版本的判据）：**

- 脚本数量超过 40 个，或出现 3 个以上并行功能线且接口频繁变动；
- 出现需要长流程自动化的重复工作（例如批量生成关卡数据、批量出图）；
- 团队引入第 2 个 AI 助手并需要统一产出风格。
满足上述任一条件时，再评估是否引入任务编排工具；否则维持现状。

---

## 10. AI Assistance Strategy｜AI 辅助策略

| 任务 | AI 工具 | 提示词策略 |
| --- | --- | --- |
| 逻辑 / C# | Cursor（Claude 3.5 Sonnet） | 「扮演一位资深 Unity 开发者。重构这段代码使其性能更好，并确保 EEG 尖峰期间不掉帧。」 |
| 2.5D 资产 | Midjourney | `Japanese horror paper effigy, traditional funeral style, desaturated colors, cinematic lighting, 2D concept art --ar 16:9` |
| 音频 / 配音 | ElevenLabs | `Whispering, eerie, ancient Chinese female voice, breathy, terrifying.` |
| 关卡设计 | ChatGPT / Claude | 「为一款涉及纸扎祭品与仪式感恐惧的 2.5D 游戏，描述一段 10-20 分钟的恐怖关卡推进。」 |

*注：图像与音频的提示词保留英文原文，便于直接复制到对应工具中使用。*

**使用纪律：**

- 不允许把被试的原始脑电数据、姓名或任何个人信息粘贴进任何 AI 工具（PRD 第 10 节「补充说明 B」）。
- AI 生成的每一段代码都必须能解释「它为什么会这样工作」；解释不通就重写，不要堆叠。
- 资产生成（Midjourney / ElevenLabs）需在第 5-6 周确认商用许可是否覆盖 itch.io 发布。
- 生成的资产文件名统一小写 + 连字符，并在 `agent_docs/tech_stack.md` 记录来源与许可状态。

---

## 11. Prompt Templates for Your Features｜功能实现的提示词模板

> 直接复制使用。`<>` 内为需要替换的内容。每条模板末尾附「验收提示」，用于判断 AI 的产出是否达标。

**通用模板 A｜功能实现（Feature Implementation）：**

```text
I need to build <feature name> for my Unity 2022.3 (URP) horror game.
Requirements:
- <Requirement from PRD>
- <Requirement from PRD>
Tech stack: Unity 2022.3 LTS + C# + URP; all scripts communicate only through managers.
Please provide step-by-step implementation.
```

**通用模板 B｜调试（Debugging）：**

```text
Error in <feature>:
<Error message>
Current code: <paste relevant code>
Expected behavior: <what should happen>
Constraints: no FindObjectOfType; no new dependencies; EEG data must never leave the machine.
Please fix and explain the issue.
```

### 模板 1｜EEG 数据桥

```text
You are a senior Unity developer. Create a C# script BCIManager.cs for Unity 2022.3 (URP).
Requirements:
- Connect to <device name> via <Bluetooth/serial/USB> using <SDK name>.
- Receive a raw float EEG-derived value and apply a <10>-sample moving average filter.
- Normalize to a 0-100 StressLevel using BaselineMin/BaselineMax from a calibration step.
- Expose: public float StressLevel { get; }, public bool IsDeviceConnected { get; }, event Action<float> OnStressChanged.
- Clamp out-of-range/NaN values to 0-100 and log a warning; reuse the last valid value if no new data for <1> second.
- Include a "Use Simulated Source" mode that generates smooth synthetic values and never writes to the player's baseline profile.
- No singleton magic: expose an Instance or let the scene wire it. No FindObjectOfType anywhere.
```
**验收提示：** 打开模拟模式后数值在 0-100 间平滑变化；拔掉设备不抛异常；HUD 读数与日志一致。

### 模板 2｜平滑滤波（可单独迭代）

```text
You are a Unity/C# performance engineer. Implement MovingAverageFilter as a standalone class:
- Constructor takes windowSize (<10>).
- float Add(float sample) returns the smoothed value; O(1) memory, no LINQ, no per-frame allocations.
- Handles cold start (fewer samples than windowSize) and rejects NaN/Infinity by returning the last valid value.
- Add an optional exponential smoothing factor for experimentation.
Then tell me: what window size you recommend for a signal sampled at <rate> Hz, and why.
```
**验收提示：** `Add()` 在 Profiler 中不产生 GC 分配；冷启动阶段无 NaN 输出。

### 模板 3｜环境映射控制器

```text
You are a senior Unity developer. Write StressEnvironmentController.cs for URP:
- Read StressLevel (0-100) from BCIManager (no direct coupling: subscribe to OnStressChanged).
- Map 0 -> <0.2> and 100 -> <0.5> for Vignette intensity; 0 -> <0.01> and 100 -> <0.08> for Fog density.
- Use Mathf.Lerp with a configurable smoothing time so there is never a single-frame jump.
- Expose all endpoints as [SerializeField] so designers can tune them in the Inspector without code changes.
- Never drive the Volume directly from Update() raw data; buffer and interpolate.
```
**验收提示：** 抖动测试中雾与暗角平滑移动，不出现「坏灯泡」式闪烁；Inspector 可调参数后无需改代码。

### 模板 4｜校准界面（「仪式」）

```text
You are a senior Unity UI developer. Create CalibrationOverlay.cs + a Canvas prefab:
- A centered paper-effigy altar silhouette, a breathing ring that contracts over <30> seconds, and a minimal status line.
- No player input during sampling; show a subtle signal-quality indicator.
- On success: ring collapses, ambience pans toward the corridor, then raise OnCalibrationComplete.
- On failure (<no valid signal>): stay on this screen, prompt retry. After <2> consecutive failures, show the option "以凡人之路前行" which switches to non-BCI mode and raises OnCalibrationSkipped.
- Persist BaselineProfile (deviceId, capturedAt, baselineMin, baselineMax, sampleCount) to Application.persistentDataPath as JSON. Never include name, student ID or email.
```
**验收提示：** 30 秒后正确产出基线文件；连续 2 次失败出现降级选项；降级后不显示任何压力数据。

### 模板 5｜音频分层管理器

```text
You are a senior Unity audio programmer. Write AudioManager.cs:
- Four layers: ambience wind, low-frequency hum, whispered voices, heartbeat.
- Each layer's volume is driven by StressLevel (0-100) through a configurable curve, interpolated with Mathf.Lerp.
- At low focus, randomly trigger 3D spatial one-shots (whispers, footsteps) near the player using an AudioMixer snapshot.
- Expose master volume and per-layer volume so accessibility settings (PRD §9) can control them.
- No AudioSource allocation at runtime; pool everything.
```
**验收提示：** 压力升高时能听出分层变化；无爆音、无运行时分配；音量设置可独立调节。

### 模板 6｜降级与容错

```text
You are a senior Unity developer. Implement graceful degradation for EEG loss:
- Detect device disconnect; within 1 second smoothly return to "standard horror" mode: keep current visual/audio state, stop BCI-driven changes, show a low-distraction notice.
- Pause freezes stress sampling; resume continues from the frozen value.
- On quit, release the device handle so re-entering does not fail.
- The game must never crash, hang or spam errors while the device is unplugged. Log once, not per frame.
```
**验收提示：** 拔线测试中游戏正常继续；重新插上后可恢复；日志不刷屏。

### 模板 7｜调试与性能

```text
You are a senior Unity developer. Refactor this code for better performance and make sure it does not drop frames during EEG spikes: <paste code>. Explain each change briefly, and list any assumption you made.
```
**验收提示：** Profiler 中无每帧分配；EEG 尖峰期间帧率不掉。

### 模板 8｜文档与交接（面向 AI 助手）

```text
Read docs/PRD-PaperCoffin-MVP.md and docs/TechDesign-PaperCoffin-MVP.md, then update <file>.
Constraints: EEG data must never leave the machine; all scripts communicate only through managers;
keep existing public APIs stable; do not add new dependencies.
Output the complete updated file, then list what changed and why.
```
**验收提示：** 产出不引入新依赖；公开 API 未破坏；变更说明与实际 diff 一致。

---

## 12. Deployment Plan｜部署计划

### Recommended Platform｜推荐平台：itch.io

#### Why itch.io｜为什么是它：

- **零成本托管**：免费上传，无服务器与运维成本（与「无云端」的隐私承诺天然一致）。
- **受众对口**：实验性 / 独立恐怖游戏的聚集地，正是本项目「BCI 垂直切片」的目标人群。
- **直接分发可执行文件**：支持 Windows / Mac 构建包下载，无需应用商店审核流程。
- **页面可承载必要声明**：隐私（脑电仅本地）、非医疗用途、无 BCI 降级模式、光电敏感警示都可以写在页面里。
- **无需 CI/CD**：手动上传构建包即可，符合 8 周内「不做自动化」的取舍。

#### Deployment Steps｜发布步骤：

1. **构建：** Unity Editor → File → Build Settings → Windows Standalone（或 macOS）→ Build。
2. **本地验证：** 在另一台干净电脑上安装运行，确认 SDK 运行库与设备驱动链路完整。
3. **上传：** itch.io → New project → 上传 zip → 填写页面说明（隐私 / 非医疗 / 无 BCI 模式 / 光电敏感警示）。
4. **分发：** 课程评审用私密链接；若对外发布则切换为公开页，并附反馈问卷入口。

### 内部分发节奏（第 8 周前）

1. **内部 Alpha：** 构建 Windows `.exe`。测试 BCI 延迟。
2. **压力测试：** 让朋友试玩，但不告诉他 BCI 如何工作。观察「魔法时刻」是否出现。
3. **最终构建：** 通过 Unity Build Settings → Windows Standalone 导出。
4. **分发：** Itch.io（最适合实验性 / 独立恐怖游戏）。

**发布前必须完成：**

- [ ] 拔线 / 断连故障安全测试通过。
- [ ] 断网运行无功能缺失，构建不产生网络请求。
- [ ] 无 BCI 模式可完整游玩，并在页面与构建内说明。
- [ ] 光电敏感警示已放置（itch.io 页面 + 首次启动画面）。
- [ ] 素材商用许可确认结论已记录。
- [ ] 隐私说明：脑电数据仅本地存储，不上传、不采集可识别信息。
- [ ] 版权与致谢：使用的 Unity Asset Store 资源、字体、音频来源与许可写入页面。
- [ ] 构建包内含 README（运行方式、设备要求、无设备降级说明）。

**Mac 说明：** 目标是 Windows / Mac 双平台；若硬件与时间只允许一个平台，优先 Windows（itch.io 独立游戏的主要受众），Mac 构建作为加分项并需处理 EEG SDK 的 macOS 兼容性。

### Backup Options｜备选方案

- **GitHub Releases：** 如果 itch.io 页面审核或账号出现问题，用 GitHub Release 附上构建包 + README 分发，适合课程内部交付。
- **本地 / U 盘直传：** 如果完全不需要公开（例如只交作业或只做评审演示），直接把构建包交给评审者——最省事、零依赖，也是本项目的兜底路径。

---

## 13. Cost Breakdown｜成本明细

> **Note：** 所有价格在编列预算前必须直接向各家厂商核实——费用随地区、套餐与用量变化。**最后核实时间：待核实（预计第 1-2 周完成）。** 下表中未核实的项已标注。

### Development Phase (Building)｜开发阶段（第 1-8 周）

| 服务 | 是否有免费档 | 说明 |
| --- | --- | --- |
| Unity 2022.3 LTS（个人版） | 是 | 免费；注意收入门槛条款（学生项目不触及） |
| Git / GitHub | 是 | 私有仓库免费 |
| EEG 头环（硬件） | 否 | 200 - 500 美元 — **本项目最大且唯一不可逆支出**，型号待定（附录 A）。价格未核实 |
| Cursor AI | 有限 | 约 20 美元 / 月；重使用建议付费档。价格未核实 |
| Midjourney / ElevenLabs | 有限 | 合计约 30 美元 / 月。价格未核实 |
| 数据库 / 后端 | **不需要** | 无（单机本地应用，见第 6 节） |
| 托管 | 是 | 免费（离线开发，无需部署环境） |
| **合计** | — | **约 300 - 600 美元**（其中硬件占 200 - 500） |

### Production Phase (After Launch)｜生产阶段（发布后）

| 服务 | 说明 |
| --- | --- |
| itch.io 托管 | 0 美元（可自愿打赏分成）— 需查看厂商定价页确认当前政策 |
| 数据库 / 后端 | 不适用（无云端组件） |
| 邮件 / 分析服务 | 不适用（无账号体系、无遥测采集） |
| AI 工具订阅 | 若停止开发可立即取消；发布后默认取消以归零月成本 |
| **合计（发布后月成本）** | **约 0 美元**（仅保留 itch.io 页面） |

**成本控制规则：**

- 不引入按调用计费的服务（含 LLM API），所有 AI 工具使用固定月费订阅（见第 7.2 节）。
- EEG 硬件是全项目最大支出，也是唯一的「一旦选错就返工」的支出——选型必须在第 1-2 周做真机连通测试后再下单（附录 A）。
- 若预算必须再压缩：优先选择低档位设备（NeuroSky MindWave）作为兜底，但需接受单通道的抗噪与精度限制。

---

## 14. Scaling Path｜扩展路径

> 每一阶段都有明确的触发条件，未达到条件不做下一步。

### When You Hit These Milestones｜达到这些里程碑时再考虑升级

| 里程碑信号 | 含义 | 该做什么 |
| --- | --- | --- |
| 试玩人数超过 30 人、且被反复问「能不能有更多房间」 | 内容量成为瓶颈，不是技术 | 进入阶段 2（内容层），优先扩关卡数据而非新技术 |
| 需要两人以上同时维护关卡内容 | 硬编码场景不可持续 | 先把关卡数据驱动化（ScriptableObject / JSON），再进阶段 1 |
| 开始有人愿意付费或要求上 Steam | 已越出课程项目边界 | 进入阶段 3 评估，且必须重做法律 / 隐私评审 |
| 月成本超过 50 美元 | 固定订阅已不再匹配需求 | 取消闲置 AI 订阅；重新评估是否真的需要云端能力 |
| 出现第 2 个 AI 助手或第 3 条并行功能线 | 接口开始漂移 | 先升级文档与接口约定，再考虑编排（第 9 节） |

### 阶段 0 → MVP（当前，第 1-8 周）

- 交付：10-20 分钟垂直切片；一条通路 + 反应式环境 + 校准 + 结束画面。
- 触发下一阶段的条件：真机闭环稳定、延迟 <500ms、试玩者能自发说出「游戏在回应我」。

### When You'll Need to Upgrade｜什么时候需要升级

满足任一条件时才升级，未满足就维持现状：

- MVP 闭环已稳定，且试玩者能自发说出「游戏在回应我」→ 可以投入玩法层（阶段 1）。
- 内容量而非技术成为瓶颈（被反复问「还有别的房间吗」）→ 可以投入内容层（阶段 2）。
- 需要对外发行并承担售后责任 → 才考虑平台与规模化（阶段 3），且必须先重做法律 / 隐私评审。

### 阶段 1 → 玩法层（+4-6 周，条件允许时）

- 引入《纸灵》设定中的第一层玩法（PRD 第 6 节列为 Out of Scope，此处为后续候选）：
  - **心气值**：把已有的「理智值」正式化为可被 UI 呈现的核心资源，替代 MVP 的心电图占位表现。
  - **插香存档**：以「插香」为存档点，死亡回到最近一次插香时的房间与时刻（怪物位置随机但与重生点保持距离）。
  - **香火机制**：一支提阈值、两支常驻安抚、三支驱逐；串联「聚气 / 安抚 / 存档」三用；需要房间级的香火状态管理与一个「三香房间」的关卡规则。
  - **纸灵行为**：从「阈值触发一次追逐」升级为完整行为树（听觉优先游荡、碰面缓慢靠近、恐惧阈值逐次收紧、追逐中速度与玩家恐惧负相关、岔路口甩脱概率随岔路数上升且上限 20%）。
- 工作量提示：这一层需要关卡数据从「硬编码场景」转为**数据驱动**（房间、香火点、道具、纸灵巡逻点用 ScriptableObject 或 JSON 描述）。架构上现在就要预留这个扩展点（第 1 节的架构铁律 + 第 6 节的数据模型），否则阶段 1 会变成重写。

### 阶段 2 → 内容层（+6-10 周）

- 完整宅院地图（后院 / 主卧室 / 厨房 / 中宫 / 厅堂等区块）、11 件道具、四处「眼睛」收集物、中堂开启后的常驻嗔怒状态。
- 双结局：以「画眼睛」的方式二选一（画圆睛 / 画闭睛）。
- 分支叙事与多结局管理、更完整的存档系统。

### 阶段 3 → 平台与规模化（远期，需重新评估）

- 发布到 itch.io / Steam，考虑商业化与发行。
- 探索康复方向：把「被动产生信号」的思路做成独立的、可评估的产品形态（需要伦理审查、临床合作与完全不同的验收标准）。
- 多设备支持：抽象设备适配层已预留，可扩展到新的头环型号。
- 硬性前置条件：跨过阶段 3 前必须重新评估法律与隐私（脑电数据的属主、留存、跨境、知情同意），并取得必要的外部评审。

### 明确不扩张的方向

- 不做移动端（BCI 依赖桌面端设备链路）。
- 不做多人在线。
- 不把游戏改造成「心理健康 App」——除非另立项目与新团队。

---

## 15. Maintenance & Updates｜维护与更新

**毕业 / 结课后的现实前提：** 这是一个学生项目，维护强度取决于是否有人继续推动。以下规则的目的，是让「半年后回来还能跑起来」。

**必须做的：**

- `README.md` 只保留一件事：怎么在一台干净电脑上跑起来（Unity 版本、SDK 版本、设备要求、无设备降级方式、常见错误）。
- 锁定版本：在 README 与 `agent_docs/tech_stack.md` 记录 Unity 版本、URP 版本、SDK 版本、以及所有付费工具的订阅状态。
- 分支保护：`main` 永远是可演示版本；任何实验在分支上做。
- 资产许可台账：`agent_docs/tech_stack.md` 记录每个外部资产的来源与许可状态（IT + 商用），避免发布后被下架。
- 依赖变更检查：EEG 厂商 SDK 更新往往破坏兼容——升级前先备份可运行的工程快照。
- 代码复核节奏：每 2-4 周抽查一处由 AI 生成的核心脚本（`BCIManager` / `StressEnvironmentController`），确认能被解释清楚、没有悄悄堆叠的临时代码；解释不通就重写。

**发布后的维护策略：**

- 发布版本视为「冻结版」：只做崩溃与安装问题的修复，不加功能。
- 收集反馈的入口（itch.io 评论 / 问卷链接）写进页面，但明确不做持续迭代承诺。
- 若团队决定继续，第一个动作是补 `MEMORY.md`（记录踩过的坑：滤波参数、设备怪癖、Cursor 踩雷提示词），避免第二次踩同样的坑。

**谁维护：** 默认由 BCI 与系统负责人持有「可运行性」责任；文档由各模块负责人更新，`AGENTS.md` 与 `docs/` 的差异视为不完整交付。

---

## 16. Important Limitations｜重要局限

### What This Approach CAN'T Do｜这套做法做不到的事

必须在演示、页面与团队内部都说清楚：

1. **不是医疗设备** — *Workaround:* 不做诊断、治疗与康复效果承诺；页面上明确写「非医疗用途、不做情绪评估报告」。压力值只是工程化的相对数值。
2. **不读心** — *Workaround:* BCI 只提供粗粒度唤醒度估计，无法区分恐惧 / 兴奋 / 紧张 / 用力，也无法被玩家主动控制。所有文案避免暗示它能识别具体情绪。
3. **设备依赖强** — *Workaround:* 无头环时降级为普通恐怖游戏（BR-01）；必须保证降级版本身完整可玩，演示前先确认设备可用。
4. **个体差异大** — *Workaround:* 30 秒校准 + 连续 2 次失败即提供降级选项（BR-06）；演示时优先用做过校准演练的成员。
5. **信号噪声天生存在** — *Workaround:* 在「平滑到不抖」与「平滑到没反应」之间取折中；窗口大小做成 Inspector 可调，现场按人微调。
6. **范围有限** — *Workaround:* MVP 只有一条通路的 10-20 分钟内容，没有存档、物品栏、分支与战斗；对外一律称「垂直切片」，不称「完整游戏」。
7. **不能联网** — *Workaround:* 无云端档案、排行榜、跨设备同步。这是主动选择的隐私代价（#BR-07），须在页面解释而非道歉。
8. **临时团队与临时承诺** — *Workaround:* 学生项目结束后不承诺持续维护；itch.io 版本可能长期停留在当前状态，README 必须写清「如何自己跑起来」。
9. **不覆盖临床场景** — *Workaround:* 即使未来转向康复方向，也必须另立项目、另设团队与验收标准，不得沿用本项目结论。

**什么时候需要引入人类专家（而不是继续靠 AI）：**

- 需要评估临床 / 康复效果 → 需要医学与伦理专家。
- 需要大幅优化渲染性能或写自定义着色器 → 需要图形工程师。
- 需要处理真实用户的脑电数据合规问题 → 需要法务与数据保护顾问。
- 需要商业化发行并承担售后 → 需要发行与运营支持。

---

## 17. Learning Resources｜学习资源

> 说明：为避免提供过时或错误的链接，本清单给出**资源名称与检索关键词**，由使用者自行确认最新地址；唯一已核实的链接为第 7 项。团队应在第 1 周把确认过的链接补写进 `agent_docs/tech_stack.md`。

### Essential Tutorials for Unity + C#｜Unity 与 C# 必备教程

| 主题 | 资源 | 用途 |
| --- | --- | --- |
| Unity 基础 | Unity Learn 官方课程（关键词：Unity Essentials、URP Lighting） | 3-5 天入门路径，覆盖 URP 与场景搭建。 |
| URP 后处理 | Unity 官方文档 URP Post-processing（Volume、Vignette、Fog） | 实现压力驱动的视觉映射（第 5 节）。 |
| C# 语法 | Microsoft C# 官方文档（关键词：C# programming guide、events、delegates） | 读懂 AI 生成的代码，理解事件与委托（中心化管理器的通信方式）。 |
| 信号处理 | 关键词：moving average filter、low-pass filter、EEG artifact rejection | 实现与调参 `MovingAverageFilter`，理解为什么要滤波。 |
| EEG / BCI 入门 | 关键词：EEG 101、consumer EEG headset developer guide、Emotiv / Muse / NeuroSky 官方开发者文档 | 设备选型、SDK 集成、理解通道数与采样率的实际影响。 |
| BCI + 恐怖游戏参考 | *Adaptive Audio Engine for EEG-Based Horror Game* — https://www.aes.org/e-lib/browse.cfm?elib=18676 （访问日期 2026-10） | 唯一已核实的同类工作参考，用于确认技术路径可行。 |
| 恐怖设计的氛围参考 | 关键词：环境叙事、中式民俗恐怖美术参考、空间音频设计 | 氛围与美术方向（PRD 第 8 节）。 |
| 素材生成 | Midjourney / ElevenLabs 官方文档与许可条款 | 生成资产并确认商用许可。 |

### AI Assistant Tutorials｜AI 助手使用教程

| 主题 | 资源 | 用途 |
| --- | --- | --- |
| AI 编码工作流 | Cursor 官方文档（关键词：Cursor rules、.cursorrules、context、@codebase） | 提高提示命中率，减少「集成落差」。 |
| 上下文管理 | 关键词：context window management、AI coding agent best practices | 学会在长会话里保持架构一致性（对应第 9 节的轻编排约定）。 |
| 代码理解 | 用本文件第 11 节的「通用模板 B｜调试」反向追问 AI | 确保每段生成代码都能被解释清楚，再合入 `main`。 |

### Community Support｜社区支持

- **Unity 官方社区与 Discord**：引擎层面的 API / 报错求助（检索关键词：Unity Discussions、Unity Discord）。
- **Stack Overflow**：标签 `unity3d`、`c#`、`signal-processing`；提问前先贴最小复现代码（AI 生成的最小复现通常需要人再删减）。
- **Reddit**：`r/Unity3D`、`r/gamedev`、`r/BCI` 与 `r/neuroscience`（后者适合问消费级 EEG 的现实限制）。
- **校内资源（优先级最高）**：课程导师、BCI 相关实验室的学长学姐——设备与伦理问题在这里得到的答复比任何网上社区都准确，也最省时间。 

---

## 18. Success Checklist｜成功检查清单

### Before Starting｜开始前

- [ ] 我是否有可用的 EEG 头环及其 SDK？
- [ ] 我的电脑是否足以运行 Unity + BCI 中间件（中端游戏本及以上）？
- [ ] `AGENTS.md` 与 `docs/` 下的三份文档是否已就位（PRD / TechDesign / research）？
- [ ] 是否已完成模板选择并看过完整技术设计（本文档）？
- [ ] 开发环境是否已搭好并验证可用（Unity 2022.3 LTS + URP + Cursor + Git）？
- [ ] EEG 头环是否已实际连接测试过一次（不只在文档里选型）？
- [ ] 备份方案是否就绪（GitHub 仓库 + 本地工程快照）？

### During Development｜开发中

- [ ] **抖动测试**：雾是平滑移动，还是像坏灯泡一样闪烁？（若闪烁 → 增强平滑滤波。）
- [ ] **延迟测试**：视觉变化是否在压力尖峰后 0.5 秒内发生？
- [ ] **降级测试**：模拟数据模式下是否可完整走查全流程？
- [ ] **隐私检查**：是否有任何代码路径会外发数据？（默认应为零。）
- [ ] **性能检查**：中端机器上是否稳定 60 FPS，EEG 尖峰期间不掉帧？
- [ ] **范围检查**：是否按 PRD 的 must-have / nice-to-have 推进，没有偷偷加功能？

### Before Launch｜发布前

- [ ] **「故障安全」测试**：拔掉头环后，游戏是崩溃，还是像普通恐怖游戏一样运行？（必须是：普通恐怖。）
- [ ] **校准测试**：「仪式」能否为不同的人准确设定基线？
- [ ] **端到端测试**：10-20 分钟流程连续 3 次无崩溃、无卡死。
- [ ] **离线测试**：断网状态下全流程无功能缺失。
- [ ] **合规检查**：素材许可、光电敏感警示、隐私说明、非医疗用途声明。
- [ ] **成本检查**：实际月支出是否仍在预算内（≤50 美元 / 月）？
- [ ] **维护检查**：README 是否写清「如何在一台干净电脑上跑起来」？
- [ ] **分发检查**：itch.io 上传与下载安装是否已验证通过？

---

## 19. Definition of Technical Success｜技术成功定义

本项目在技术上「成立」需要同时满足：

| # | 条件 | 验证方式 | 状态 |
| --- | --- | --- | --- |
| 1 | EEG 头环在 Unity 中被成功识别，并稳定输出 0-100 压力值 | 真机连接日志 + 连续 10 分钟采样无掉线 | 待填 |
| 2 | 校准可为不同个体建立可用基线 | 3 名被试各自的基线差异记录 | 待填 |
| 3 | 压力峰值 → 视觉变化延迟 <500 毫秒 | 录屏逐帧比对 | 待填 |
| 4 | 中端游戏本上稳定 60 FPS | Profiler 记录（EEG 尖峰期间不掉帧） | 待填 |
| 5 | 画面无抖动式闪烁 | 抖动测试观察记录 | 待填 |
| 6 | 设备断开后 1 秒内降级，且不崩溃 | 拔线测试 | 待填 |
| 7 | 无设备（模拟数据）环境可完整走查 | 端到端走查记录 | 待填 |
| 8 | 断网可运行、构建无网络请求 | 断网运行 + 抓包检查 | 待填 |
| 9 | 至少 2 种可区分的环境变化由脑波触发 | 演示录像 | 待填 |
| 10 | 10-20 分钟切片有明确起止与结束画面 | 端到端演示记录与截图 | 待填 |
| 11 | 新增一项视觉映射不需要改动数据解析层 | 改动范围评估（可维护性验收） | 待填 |
| 12 | 构建连续 3 次启动与运行均无崩溃、无卡死 | 端到端走查 3 次记录 | 待填 |
| 13 | 月运营成本不超预算（≤50 美元 / 月），且无按调用计费服务 | 订阅与账单核对 | 待填 |
| 14 | 团队可自行更新与重建：不依赖任何外部 AI 会话历史 | 一名成员在干净环境按 README 重现工程并成功构建 | 待填 |

**技术失败的定义（触发即降级目标）：** 任意一条 1-4 项无法达成，则本项目只能作为「带说明的普通恐怖游戏演示」，必须在演示中明确说明 BCI 部分未成立，不得含糊带过。

---

*Technical Design for: Paper Coffin（《纸灵》）*
*Approach: Unity 2022.3 LTS（URP）+ C# + Cursor AI，单编码助手 + 中心化管理器架构*
*Estimated Time to MVP: 8 周*
*Estimated Cost: 开发期约 300-600 美元一次性（含硬件）；发布后 0 美元 / 月*

---

## 附录 A｜EEG 设备选型评估（待决）

最终型号尚未确定。下表需在第 1-2 周内补齐，结论同步写入决策记录与 PRD 非功能需求（兼容性条目）。

| 候选 | 优点 | 缺点 | 成本档位 | 结论 |
| --- | --- | --- | --- | --- |
| Emotiv EPOC X / Insight | SDK 与文档最成熟，开发者社区活跃；通道数多（EPOC X 14 通道 / Insight 5 通道）。 | 价格最高；佩戴与准备时间较长。 | 高 | 首选，需询价确认 |
| Muse S / Muse 2 | 消费级产品，佩戴舒适、上手快。 | 官方开发者接口受限，多依赖第三方库；4 通道 EEG，精度一般。 | 中 | 备选 |
| NeuroSky MindWave | 价格最低，集成简单。 | 单通道，抗噪与精度有限；SDK 较旧。 | 低 | 最低成本兜底 |

- 待补齐的评估维度：Unity 支持方式、采样率、通道数、抗噪表现、单次佩戴时间、是否可输出原始数据、价格与供货周期。
- 预算参考：EEG 头环 200-500 美元（第 13 节）。
- 决策判据：**能稳定输出可用于本项目的压力估计**优先于通道数；集成难度与供货周期其次；价格最后。

## 附录 B｜AI 决策与验证记录

按指南要求记录「AI 建议、团队回应与理由」三类信息。

| ID | AI 建议或初始主张 | 团队决定 | 理由 | 验证方式 |
| --- | --- | --- | --- | --- |
| DR-01 | 采用 Godot：更轻量、迭代更快，适合小团队。 | 改用 Unity + C#。 | LLM 对 C# 的公开资料密度远高于 GDScript；在团队不手写代码、完全依赖 AI 调试的前提下，这一差异是决定性的。 | 备选方案对比；搭建后用同类提示词对比两边的生成与调试质量。 |
| DR-02 | 恐怖范式偏向「规则怪谈」（有明确规则、违反即受罚）。 | 保留中式仪式与规则感，同时引入西式「无规则残暴」的不可预测性。 | 项目需要的是实时恐怖——对玩家当下的生理状态作出反应；纯规则怪谈偏静态解谜。同时必须保留中式丧葬风格，避免做成通用西方恐怖。 | 关卡流程评审；试玩时观察「不可预测感」是否成立。 |
| DR-03 | 采用 P300 范式实现脑机操作。 | 团队曾倾向 SSVEP，最终 MVP 选择「鼠标完成操作、BCI 负责情绪检测」。 | P300 需要额外训练与较长的刺激序列，SSVEP 需要稳定注视与专用刺激呈现，两者成本都高，且操作功能可由鼠标平替；MVP 应优先验证差异化最大的情绪检测闭环。 | 先跑通情绪闭环；操作类 BCI 列为 P1 候选，按 8 周路线图评估余量。 |
| DR-04 | AI 建议为运行时引入 LLM 生成个性化惊吓与提示。 | MVP 不引入任何生成式 AI 进运行时（见第 7 节）。 | 延迟不可控、效果不可预测、与离线与隐私承诺冲突、8 周内无法验证。 | 以规则触发 + 预写文案替代，用问卷验证沉浸感是否受损。 |

## 附录 C｜需求可追溯性表（开发中填写）

| 需求 | 组件 / 模块 | 验证证据 | 最终状态 |
| --- | --- | --- | --- |
| FR-01 BCI 数据桥 | `BCIManager.cs`、`SimulatedDataSource.cs` | 真机连接日志 + 模拟数据模式运行记录 | 待填 |
| FR-02 校准系统 | 「仪式」校准 UI、`BaselineProfileStore.cs` | 3 名被试的基线差异记录 | 待填 |
| FR-03 反应式环境 | `StressEnvironmentController.cs`、`AudioManager.cs`、URP Volume Profile | 压力 0→100 的录屏逐帧延迟比对 | 待填 |
| FR-04 垂直切片 | `Scenes/Corridor.unity` | 10-20 分钟端到端演示记录与结束画面截图 | 待填 |
| 非功能：隐私与安全 | 本地存储模块、构建配置 | 断网运行记录 + 构建网络请求检查 | 待填 |
| BR-01 / BR-06 降级路径 | `CalibrationOverlay.cs` | 连续 2 次校准失败后的降级走查记录 | 待填 |
| BR-03 数据超时 | `BCIManager.cs` | 回放 EEG 样本确定阈值的记录 | 待填 |
| BR-04 断连容错 | `BCIManager.cs`、降级逻辑 | 拔线测试记录 | 待填 |
| BR-08 资源释放 | `SessionRecorder.cs`、设备句柄管理 | 暂停 / 恢复 / 退出的重复进出测试 | 待填 |

---

*Document created: 2026-10-18*
*Status: Draft — Ready for Build*

**Document status：** 草稿 / 可用于开发（Ready for build）
**Author：** 技术负责人（与产品经理共同整理）
**Date：** 2026-10-18
**Version：** 1.0（在 v1.1 合并稿基础上按技术设计模板补齐）
**Source files：** 用户 v1.1 设计文档；`docs/prd.md`；`docs/research.md`；`docs/tech_design.md`；用户自写《纸灵》设定与剧情

---

## Handoff Context
<!-- Summary for the next workflow step. Keep this block with the saved document. -->

- **Stage:** techdesign
- **App name:** Paper Coffin（《纸灵》）— 文件名 stem：`PaperCoffin`
- **User level:** A（vibe-coder；团队不手写代码，AI 是主要实现者，人是架构师与导演）
- **Target platform:** 桌面端 Windows（优先）/ Mac；Unity 2022.3 LTS + URP；EEG 通过 USB / 蓝牙接入
- **Budget:** 约 300-600 美元一次性（EEG 硬件 200-500 占主要部分）；开发期约 50 美元 / 月（Cursor 20 + Midjourney & ElevenLabs 30）；发布后 0 美元 / 月
- **Timeline:** 8 周（学生项目，4 人团队）
- **AI in product scope:** 否（MVP 运行时不含任何产品内 AI / 生成式功能，见第 7 节）；AI 仅用于开发期
- **Chosen stack:** Unity 2022.3 LTS（URP）+ C#；Cursor AI 为编码助手；Midjourney + Photoshop（2.5D 背景）、Spline / Asset Store（3D 道具）、ElevenLabs（配音）；EEG 厂商 SDK（候选：Emotiv EPOC X / Insight、Muse S / Muse 2、NeuroSky MindWave，型号待定）；本地 JSON 存储，无数据库、无后端、无托管
- **AI coding tool:** Cursor（主要）；辅助 ChatGPT / Claude 做设计讨论，Midjourney / ElevenLabs 做资产
- **Architecture rule:** 所有脚本通过中心化管理器通信（`BCIManager` / `StressEnvironmentController` / `AudioManager` / `UIManager` / `SessionRecorder`），禁止 `FindObjectOfType` 式隐式耦合
- **Commands:** 当前无 CLI 构建脚本——`git checkout -b feature/<name>`；Unity Hub 打开工程后运行 `Scenes/Corridor.unity`；模拟数据模式开关在 `BCIManager`（"Use Simulated Source"）；Windows 构建走 Unity Build Settings；可选批处理构建需先实现 `Editor/BuildScript.PerformBuild`（尚未创建）
- **Verification expectations:** 抖动测试（雾平滑无闪烁）、延迟测试（<500ms，录屏逐帧）、拔线故障安全测试、3 人基线差异记录、断网 + 无网络请求检查、模拟数据模式端到端走查
- **Repository convention:** `AGENTS.md` 位于仓库根（含「脑电数据不得上传」铁律与验证预期）；`agent_docs/project_brief.md`、`agent_docs/tech_stack.md`、`agent_docs/testing.md`；`docs/` 存放 PRD / TechDesign / research；`_work/` 存放检查脚本等非交付文件
- **Constraints:** 8 周；4 人；预算约 300-600 美元；EEG 型号未定且阻塞 FR-01；脑电数据仅本地存储（BR-07）；真人采集需确认伦理与知情同意；AI 生成资产商用许可待确认；不引入按调用计费的 AI 服务
- **Decisions:** Unity + C#（DR-01）；鼠标操作 + BCI 情绪检测（DR-03）；中式仪式感 + 西式不可预测性（DR-02）；MVP 运行时无生成式 AI（DR-04）；统一口径 10-20 分钟 / 8 周；P0 = FR-01~FR-04
- **Open questions:** EEG 型号；伦理审查与知情同意；压力超时阈值；切片场景数与节点；AI 资产商用许可；「全球恐惧计」是否启用；Mac 构建是否投入；《纸灵》完整设定是否纳入阶段 1
- **Research status:** Partial research — 用户 v1.1 设计文档 + 用户自写《纸灵》设定与剧情 + 1 篇已核实学术文献（AES e-lib，2026-10 访问）；竞品调研缺失，无市场规模 / 用户数 / 定价数据
- **Source files:** 用户输入 Paper_Coffin（纸灵）设计文档 v1.1、纸灵设定与剧情；`docs/prd.md`、`docs/research.md`、`docs/tech_design.md`（kit 推定稿） → `docs/TechDesign-PaperCoffin-MVP.md`

```json
{
  "schemaVersion": "1.0",
  "documentType": "techdesign",
  "appName": "Paper Coffin",
  "stack": {
    "engine": "Unity 2022.3 LTS (URP)",
    "language": "C#",
    "aiCodingTool": "Cursor AI",
    "eegIntegration": "厂商 SDK / API（候选：Emotiv EPOC X / Insight、Muse S / Muse 2、NeuroSky MindWave；型号待定）",
    "art": "Midjourney + Photoshop（2.5D 分层背景）、Spline / Unity Asset Store（3D 道具）",
    "audio": "ElevenLabs（配音）、Unity AudioMixer（分层与空间音频）",
    "storage": "本地 JSON / PlayerPrefs（Application.persistentDataPath），无服务端",
    "targetPlatforms": ["Windows", "Mac"]
  },
  "commands": [
    "git checkout -b feature/<name>",
    "Unity Hub → 打开项目 → 运行 Scenes/Corridor.unity（模拟数据模式：BCIManager → Use Simulated Source = true）",
    "Unity Editor → File → Build Settings → Windows Standalone → Build",
    "（待实现）Unity.exe -batchmode -quit -executeMethod BuildScript.PerformBuild"
  ],
  "aiScope": {
    "runtimeGenerativeAI": false,
    "runtimeAIComponents": [
      "滑动平均滤波 + 基线归一化 + 阈值映射（确定性算法，非生成式 AI）"
    ],
    "developmentAITools": ["Cursor (Claude 3.5 Sonnet)", "Midjourney", "ElevenLabs", "ChatGPT / Claude"],
    "dataBoundary": "脑电数据仅本地内存与本地文件；不进入任何第三方服务、不进提示词、不做日志上报；AI 助手不得接触被试原始数据或任何 PII",
    "humanInTheLoop": "自动化仅调整表现层（雾气/暗角/音频/灯光），不做玩法或不可逆决策；降级路径由玩家选择",
    "costCap": "AI 工具固定订阅约 50 美元/月（Cursor 20 + Midjourney/ElevenLabs 30）；不引入按调用计费 API",
    "evaluation": ["抖动测试", "延迟测试（<500ms）", "拔线故障安全测试", "3 人基线差异记录", "断网与网络请求检查"],
    "compliance": "非医疗设备声明；不上传脑电数据；不采集 PII；不宣称读心或康复效果"
  },
  "verification": {
    "definitionOfTechnicalSuccess": "真机稳定输出 0-100 压力值；校准可跨个体使用；延迟 <500ms；稳定 60 FPS；无抖动闪烁；断连 1 秒降级不崩溃；模拟模式可完整走查；断网可运行且无网络请求；至少 2 种环境变化由脑波触发；10-20 分钟切片有明确起止；新增映射不改动数据解析层",
    "testingChecklist": ["抖动测试", "延迟测试", "故障安全测试（拔线）", "校准测试", "端到端 3 次连续走查", "断网运行检查", "漂移与资源释放测试"]
  }
}
```
