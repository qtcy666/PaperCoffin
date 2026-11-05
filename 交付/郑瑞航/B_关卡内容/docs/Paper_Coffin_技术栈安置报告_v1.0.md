# 《守灵》技术栈安置报告 v1.0

> 日期：2026-10-20
> 范围：按"先搭基础设施、重型工具晚点再说"的决定，本阶段只落地**能立刻验证**的部分

---

## 一、结论：EEG 主链路已经不用等硬件了

最要紧的一件事先说：**"压力值驱动恐怖表现"这条链路现在就能跑通**，不需要买头环。

```
假信号(Mock) → Python 桥接 → WebSocket → Unity → 压力值 0-100 → 后处理/音效/关卡
     ↑
 已经端到端测试通过
```

这意味着头环到货前的所有工作 —— 恐怖节奏、后处理强度、音效触发时机、关卡张力曲线 ——
都可以现在就开始调。**头环到货后，游戏侧代码一行都不用改。**

---

## 二、现在就能验证的三件事

**1. 起一个假 EEG 信号源**（不需要任何硬件）

```powershell
cd D:\Unity_Hub\GameDev\03_EEG
.venv\Scripts\python.exe -m bridge.server --source mock --mode rising
```

会看到压力值以 60 秒为一周期从 20 爬到 88 再回落。控制台热键
`1`~`5` 切换曲线（平静 / 逼近 / 惊吓 / 呼吸 / 噪声），`空格` 手动触发一次惊吓峰值。
**彩排和答辩演示就靠这个** —— 不用真的被吓到，也能把节奏演出来。

**2. 跑一遍端到端测试**

```powershell
.venv\Scripts\python.exe tests\smoke_test.py
```

真启服务、真连一个客户端，验证帧格式、取值范围、序号单调、上行命令、模式切换、
非法数据不打断推流。**当前：全部通过。**

**3. 在 Unity 里看压力值动起来**（需要 Unity 许可证先激活）

把 `D:\Unity_Hub\GameDev\03_EEG\unity_package\EEGStress` 拖进工程 `Assets/` 下，
新建空物体挂 `Mock Stress Source` + `Stress Director`，运行即可 ——
连 Python 都不用开，纯 Unity 假数据。

---

## 三、需要你本人操作的两件事（助手做不了）

| # | 事项 | 为什么必须你来 | 影响 |
|---|---|---|---|
| 1 | **华硕奥创中心 → 切 GPU 模式 → 重启** | 涉及 BIOS/硬件模式切换 | 现在 RTX 5060 是"幽灵设备"（`CM_PROB_PHANTOM`），独显用不了。不修的话，本地 AI（ComfyUI / TTS）只能 CPU 跑，慢到不可用 |
| 2 | **Unity Hub → 登录账号 → 激活 Personal 许可证** | 需要你的账号 | 现在 Unity 编辑器未激活，无法创建工程，也无法用命令行做编译验证 |

另外请确认一下：**大模型权重（几十 GB 级别）放 E 盘可以吗？** E 盘还有 289 GB，C 盘只剩 40 GB。

---

## 四、已安置清单

| 项目 | 位置 | 状态 |
|---|---|---|
| uv 0.13.3 | `D:\Unity_Hub\GameDev\00_Toolchain\uv` | 已完成 |
| Python 3.12.15（独立副本） | `D:\Unity_Hub\GameDev\00_Toolchain\python` | 已完成 |
| EEG 环境（brainflow / numpy / pylsl / websockets） | `D:\Unity_Hub\GameDev\03_EEG\.venv` | 已完成 |
| EEG 桥接服务（Python） | `D:\Unity_Hub\GameDev\03_EEG\bridge` | **测试通过** |
| EEG Unity 接入包（C#） | `D:\Unity_Hub\GameDev\03_EEG\unity_package\EEGStress` | **编译通过（0 错误 0 警告）** |
| 工具链环境脚本 | `D:\Unity_Hub\GameDev\00_Toolchain\env.ps1` | 已完成 |
| 并行下载器 | `D:\Unity_Hub\GameDev\_Download\dl_parallel.ps1` | 已完成 |
| Unity 工程 Git 模板 | `D:\Unity_Hub\GameDev\06_Projects\_templates\Unity` | 已完成 |
| 技术文档 | `D:\Unity_Hub\GameDev\README.md`、`08_Docs\技术栈.md`、`03_EEG\README.md` | 已完成 |
| **Rider 2026.2.3.1** | `D:\Unity_Hub\GameDev\02_IDE\Rider` | **下载中（1.85 GB，约 1.1 MB/s）** |

**为什么 Python 用 3.12 而不是系统里的 3.14**：3.14 太新，PyTorch 没有对应轮子，
部分科学计算库也一样。所以用 uv 装了一份独立的 3.12.15，系统 Python 3.14 原封不动。

**为什么 EEG 走"进程外桥接"而不是把插件塞进 Unity**：Unity 6000.6.6f1 太新，
EEG 插件生态普遍没跟上。桥接方案同时给了三个好处 —— 不受版本耦合影响、
Windows/Mac 不用分别编译原生库、桥接进程崩了游戏也不会崩（只表现为压力值回落）。
附带好处：同一份数据可以直接喂给你已有的 MNE 环境做分析。

---

## 五、空间占用

| 盘 | 可用 | 说明 |
|---|---|---|
| C: | 39.8 GB | 只放了系统自带软件与 Git/Node，未新增大型工具 |
| D: | 95.0 GB | 技术栈主体；Rider 装完后还会再少约 6 GB |
| E: | 289.0 GB | 建议放大模型权重 |

所有软件统一在 `D:\Unity_Hub\GameDev` 下，每样自带文件夹，不往盘根堆。
唯一例外是 `D:\Unity_Hub`（Unity + Hub 的原位置）—— 它的注册信息被 Unity Hub 记录在案，
移动会打断刚修好的编辑器识别，而且它本来就在 D 盘，所以不动。

---

## 六、下一步建议

**Rider 装完后可以立刻做**
1. 建 Unity 工程骨架（URP + ProBuilder + EEGStress 包），跑通"压力值 → 画面/音效"的最小闭环
2. 补 `windows-il2cpp` 模块（约 271 MB，打 Windows IL2CPP 包需要）

**等工作推进到相应阶段再做**
3. ComfyUI + Krita（视觉层）—— 注意依赖独显，**必须先修好 RTX 5060**
4. Blender（3D 层）
5. 中文 TTS（音频层）

**建议但还没做**
6. EEG 数据录制/回放（`--csv`）—— 有了它才能用你的 MNE 环境做真实分析，也能让演示可复现
7. Git 仓库初始化（模板已备好）

---

## 附：技术栈替换速查

| 层 | 原方案 | 现方案 |
|---|---|---|
| 编码助手 | Cursor AI（$20/月） | DeepWorks 助手 + Rider（非商业免费） |
| EEG | Emotiv / NeuroSky | **BrainFlow + LSL + Mock 优先**（首选 Muse 2） |
| 视觉 | Midjourney + Photoshop（订阅） | ComfyUI + Krita（免费本地） |
| 3D | Spline / Asset Store | Blender + ProBuilder |
| 音频 | ElevenLabs（订阅） | 开源中文 TTS + 免费音效库 + 已有 YuE |

**总成本 0 元。** 详细决策依据见 `D:\Unity_Hub\GameDev\08_Docs\技术栈.md`。
