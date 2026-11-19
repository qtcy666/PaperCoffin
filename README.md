# PaperCoffin · 纸灵

以纸扎文化与守灵习俗为背景的第一人称恐怖解谜游戏（Unity + EEG 脑机增强）。

[![仓库规范检查](https://github.com/qtcy666/PaperCoffin/actions/workflows/repo-check.yml/badge.svg)](https://github.com/qtcy666/PaperCoffin/actions/workflows/repo-check.yml)

## 项目概览

| 项目 | 说明 |
| --- | --- |
| 类型 | 2.5D 第一人称恐怖解谜 |
| 单周目时长 | 10–20 分钟 |
| 核心玩法 | 拾取与组合道具、解开纸扎仪式谜题、双结局 |
| 脑机增强 | EEG 压力值驱动环境反馈，可完全降级为鼠标游玩 |
| 引擎（主干） | Unity 6000.6.6f1 · URP 17.6 |
| 引擎（旧版保留） | Unity 2022.3.62f3c1 · URP 14 |
| 团队 | 4 人（程序 / 关卡 / 美术 / 测试交付） |

## 快速开始

**直接试玩**：从 [Releases](https://github.com/qtcy666/PaperCoffin/releases) 下载对应平台包，解压后运行。

**从源码运行（主干 · 3D 关卡）**：

1. 安装 Unity `6000.6.6f1`（需勾选 Mac/Windows Build Support 模块）。
2. 打开 `B_关卡内容/PaperCoffin/` 工程，等待资源导入完成。
3. 打开场景 `B_关卡内容/PaperCoffin/Assets/_Project/Scenes/Mansion.unity`，点击 Play。
4. 默认 Mock 数据源即可游玩；接入脑机见 [`B_关卡内容/docs/脑机数据源接入说明.md`](B_关卡内容/docs/脑机数据源接入说明.md)。

**从源码运行（旧版 · 2D 融合版）**：

1. 安装 Unity `2022.3.62f3c1`。
2. 打开 `PaperCoffin/` 工程，场景 `PaperCoffin/Assets/Scenes/MVPMain.unity`。
3. 没有脑机设备时使用模拟输入，不影响主线通关。

> 首次克隆后执行一次 `git config core.hooksPath .githooks`，启用目录隔离与提交信息检查。

## 主干切换 v4.0 · 3D 关卡工程（2026-11-18）

主干由 2D 融合版切换为郑瑞航的 3D 关卡工程。

| 项 | 变更 |
| --- | --- |
| 主干工程 | `B_关卡内容/PaperCoffin/`（Unity 6000.6.6f1 · URP 17.6） |
| 旧版工程 | `PaperCoffin/`（Unity 2022.3 · URP 14）保留可运行，标记 legacy |
| 脑机数据源 | `B_关卡内容/EEG_Bridge/` + `TcpStressSource`，兼容主线 TCP 9000 |
| 可运行包 | [v0.3 Windows x64](https://github.com/qtcy666/PaperCoffin/releases/tag/v0.3-confrontation-tunable-win64)（包外 `confrontation_tuning.json` 可热调参） |

**已知限制**：

- macOS 版需在装有 Unity 6000.6.6f1 的 Mac 上自建；编辑器安装包分片见 [v0.4 Release](https://github.com/qtcy666/PaperCoffin/releases/tag/v0.4-unity-6000.6.6f1-mac-arm)（补齐 `part02` 后可安装）。
- 脑机链路跨平台（Mac 桥 ↔ Windows 包）尚未联调。
- Unity 6000.6.6f1 非 LTS，长期支持结束后需评估升级。

## 融合版 v3.3 · 游戏内连接脑机（2026-11-17）

- 平台：macOS（`.app` / `.zip`）
- **不用再开终端**：开场页右下角「脑机设置」，游戏内按 `F1`，一键启动桥、查看日志、重新扫描
- 退出游戏自动结束桥，不再残留 9000 端口
- 下载：[GitHub Releases · v3.3-fusion](https://github.com/qtcy666/PaperCoffin/releases/tag/v3.3-fusion)
- 交付目录：[outputs/纸灵_融合版_v3.3](outputs/纸灵_融合版_v3.3)
- 说明：[版本说明](outputs/纸灵_融合版_v3.3/纸灵_融合版_v3.3_说明.md) · [脑机使用说明](outputs/纸灵_融合版_v3.3/脑机使用说明.md)

## 融合版 v3.2.1 · 脑机修复版（2026-11-17）

- 平台：macOS（`.app` / `.zip`）
- **修复：脑机桥在真机连上约 0.5 秒后因短窗 FFT 索引越界崩溃**
- 游戏内容与 v3.2 相同：9 房间主线、双结局、真实脑机 + 纯脑机扫描
- 下载：[GitHub Releases · v3.2.1-bci-fix](https://github.com/qtcy666/PaperCoffin/releases/tag/v3.2.1-bci-fix)
- 交付目录：[outputs/纸灵_融合版_v3.2.1](outputs/纸灵_融合版_v3.2.1)
- 说明：[版本说明](outputs/纸灵_融合版_v3.2.1/纸灵_融合版_v3.2.1_说明.md)
- 验收材料：[outputs/验收](outputs/验收)（延迟报告 / 试玩表 / 问卷 / 用例 / 分镜 / PPT 大纲）

## 融合版 v3.2 · 脑机交付版（2026-11-16）

> ⚠️ 真机脑机桥存在短窗崩溃问题，请使用 v3.2.1。

- 平台：macOS（`.app` / `.zip`）
- 内容与 v3.1 一致：9 房间主线、双结局、真实脑机 + 纯脑机扫描
- **v3.2 新增：发布包内置 `bci_bridge` 单文件与 `启动脑机.command`，玩家无需安装 Python**
- **v3.2 新增：开场页脑机状态提示，未连接时引导先启动脑机桥**
- 下载：[GitHub Releases · v3.2-bci-ready](https://github.com/qtcy666/PaperCoffin/releases/tag/v3.2-bci-ready)
- 交付目录：[outputs/纸灵_融合版_v3.2](outputs/纸灵_融合版_v3.2)
- 说明：[版本说明](outputs/纸灵_融合版_v3.2/纸灵_融合版_v3.2_说明.md) · [脑机使用说明](outputs/纸灵_融合版_v3.2/脑机使用说明.md)
- 已知限制：Windows 包暂不含脑机桥，需在 Windows 机器上重新打包

## 融合版 v3.1（2026-11-05）

- 平台：macOS（`.app` / `.zip`）、Windows（`.exe` 目录 / `.zip`）
- 底座：可通关 9 房间 MVP + 真实脑机 TCP 9000 + 纯脑机扫描
- 融合：郑瑞航关卡工程的阅读面板 / 音频分层 / 存档 / 会话记录；吴宇桐第 4 批纸灵形象；全员配音与双 BGM
- 内容：9 房间主线、12 格图标物品栏、四类瞳眼机关、压力音频分层、全屏纸页阅读、双结局
- **v3.1 新增：交互点呼吸亮点，`H` 键开关；不画整件轮廓、不显示名称**
- 验证：macOS / Windows 构建成功；`PLAYTEST_PASS`、`BCI_SMOKE_PASS`
- 交付目录：[outputs/纸灵_融合版_v3.1](outputs/纸灵_融合版_v3.1)
- 说明：[融合说明](outputs/纸灵_融合版_v3.1_说明.md) · [操作说明](outputs/纸灵_融合版_v3.1_操作说明.md) · [通关攻略](outputs/纸灵_融合版_v3.1_通关攻略.md)
- 构建入口：Unity 菜单 `PaperCoffin/Build/v3 Mac Build` / `v3 Windows Build`

## 历史版本 · 融合版 v3.0（2026-11-05）

- 平台：macOS（`.app` / `.zip`）、Windows（`.exe` 目录 / `.zip`）
- 底座：可通关 9 房间 MVP + 真实脑机 TCP 9000 + 纯脑机扫描
- 融合：郑瑞航关卡工程的阅读面板 / 音频分层 / 存档 / 会话记录；吴宇桐第 4 批纸灵形象；全员配音与双 BGM
- 内容：9 房间主线、12 格图标物品栏、四类瞳眼机关、压力音频分层、全屏纸页阅读、双结局
- 验证：macOS / Windows 构建成功；`PLAYTEST_PASS`、`BCI_SMOKE_PASS`
- 交付目录：[outputs/纸灵_融合版_v3](outputs/纸灵_融合版_v3)（历史包）
- 说明：[融合说明](outputs/纸灵_融合版_v3_说明.md) · [操作说明](outputs/纸灵_融合版_v3_操作说明.md) · [通关攻略](outputs/纸灵_融合版_v3_通关攻略.md)
- 构建入口：Unity 菜单 `PaperCoffin/Build/v3 Mac Build` / `v3 Windows Build`

## 历史版本 · 融合版 v2.0（2026-11-04）

- 下载：[GitHub Releases · v2.0-fusion](https://github.com/qtcy666/PaperCoffin/releases/tag/v2.0-fusion)
- 平台：macOS（`.app` / `.zip`）、Windows（`.exe` 目录 / `.zip`）
- 内容：9 房间主线、12 格图标物品栏、四类瞳眼机关、脑机自动重连、双结局
- 说明：[融合说明](outputs/纸灵_融合版_v2_说明.md) · [操作说明](outputs/纸灵_融合版_v2_操作说明.md) · [通关攻略](outputs/纸灵_通关攻略.md)

## 目录导航

| 目录 | 内容 |
| --- | --- |
| `PaperCoffin/` | Unity 主工程（场景、脚本、资源） |
| `场景美术/` | **美术工作记录**：终稿、废稿、规范与台账 |
| `A_核心代码/` | A · 核心程序与 BCI 交付入口 |
| `B_关卡内容/` | B · 关卡与剧情交付入口 |
| `C_美术资产/` | C · 美术交付入口 |
| `D_文档与交付/` | 出包路线图、任务整合、协作手册、合并工具 |
| `outputs/` | 策划与设计文档（PRD、执行计划、人物流程、台词剧情） |
| `docs/` | 协作规范、分工与贡献、评审清单、发布流程 |
| `交付/` | 四位成员的期末交付归档快照 |
| `uploads/` | 可公开的资料原件（上传前必须做保密检查） |

## 文档导航

- [文档索引](docs/README.md)
- [协作规范 CONTRIBUTING](CONTRIBUTING.md)（分支、提交信息、Issue/PR、保密检查）
- [分工与贡献记录](docs/team-contribution.md)
- [PR 评审清单](docs/review-checklist.md)
- [发布流程](docs/release.md)
- [GitHub 网页端设置清单](docs/github-settings.md)
- [更新日志](CHANGELOG.md)

## 协作方式

**一人一分支，分支即交付**：`main` 是冻结的交付快照，不接收任务分支的合并。

```bash
git fetch origin
git switch <你的名字>            # 赵知轩 / 郑瑞航 / 吴宇桐 / 刘一鸣
# 只提交自己目录的文件
git add <你的目录>
git commit -m "feat(关卡): 天井机关联调 @XingXiana123" -m "Refs #12"
git push origin <你的名字>
```

每个任务先开 Issue，再推分支；需要评审时从个人分支向 `main` 开**评审型 PR**，
评审通过后写结论并 **Close**，分支保留。

- 协作规范：[CONTRIBUTING.md](CONTRIBUTING.md)
- 分工与验收口径：[docs/team-contribution.md](docs/team-contribution.md)
- PR / Issue 模板：`.github/`
- 贡献记录规则：commit / Issue / PR 中必须 `@` 实际负责人

## 团队与贡献

| 成员 | 负责模块 | 主要交付 | GitHub |
| --- | --- | --- | --- |
| 赵知轩 | A · 核心程序与 BCI | 脑机恐惧检测原型、压力管线、验收脚本 | @BCIgodhttt |
| 郑瑞航 | B · 关卡与剧情 | 9 房间流程、谜题链、转场、双结局 | @XingXiana123 |
| 吴宇桐 | C · 美术 | 场景终稿、道具图标、HUD 与仪式界面 | @dianna0136 |
| 刘一鸣 | D · 集成与交付 | 主工程集成、台词配音、出包与 Release | @qtcy666 |

> 贡献以 GitHub 记录为准：本人 commit、Issue 评论、PR 描述与 review 中的 `@mention` 都是证据。
> 提交前请确认 `git config user.email` 已绑定到本人 GitHub 账号，详见
> [docs/team-contribution.md](docs/team-contribution.md)。

## 版本与发布

- 当前版本：`v4.0-main-3d`
- 版本记录：[CHANGELOG.md](CHANGELOG.md)
- 发布流程：[docs/release.md](docs/release.md)
- 构建产物只放 Releases，不提交进仓库

## 美术进度（2026-10-29）

最终版本目前只完成 **5 个区域**：起始卧室、主厅、天井、中堂、走廊，共 10 张场景图（1920×1080）。

在此之前生成的所有图片（第一版合集 12 张、第二版其余 21 张场景、过程预览 14 张）**均已作废**，统一归档在 `场景美术/02_废稿_DEPRECATED/`，仅作过程留档。

- 终稿入口：[`场景美术/01_终稿/`](场景美术/01_终稿/)
- 废稿说明：[`场景美术/02_废稿_DEPRECATED/README.md`](场景美术/02_废稿_DEPRECATED/README.md)
- 制作规范：[`场景美术/03_规范与台账/`](场景美术/03_规范与台账/)

## 许可与保密

- 代码以 MIT 许可发布，详见 [LICENSE](LICENSE)。
- 美术、音频、字体、剧情文本等素材版权归团队各自作者所有，未经许可不得单独复用或再分发。
- 上传任何资料前必须完成保密检查：不含学校/企业受限材料、未脱敏个人信息或被试数据。
- 发现问题请按 [CONTRIBUTING.md](CONTRIBUTING.md) 第九节流程处理，不要只提交删除。
