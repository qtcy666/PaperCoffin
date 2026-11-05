# PaperCoffin · 纸灵

以纸扎文化与守灵习俗为背景的第一人称恐怖解谜游戏（Unity + EEG 脑机增强）。

[![仓库规范检查](https://github.com/qtcy666/PaperCoffin/actions/workflows/repo-check.yml/badge.svg)](https://github.com/qtcy666/PaperCoffin/actions/workflows/repo-check.yml)

## 融合版 v2.0（2026-11-04）

- 下载：[GitHub Releases · v2.0-fusion](https://github.com/qtcy666/PaperCoffin/releases/tag/v2.0-fusion)
- 平台：macOS（`.app` / `.zip`）、Windows（`.exe` 目录 / `.zip`）
- 内容：9 房间主线、12 格图标物品栏、四类瞳眼机关、脑机自动重连、双结局
- 说明：[融合说明](outputs/纸灵_融合版_v2_说明.md) · [操作说明](outputs/纸灵_融合版_v2_操作说明.md) · [通关攻略](outputs/纸灵_通关攻略.md)

## 项目概览

| 项目 | 说明 |
| --- | --- |
| 类型 | 2.5D 第一人称恐怖解谜 |
| 单周目时长 | 10–20 分钟 |
| 核心玩法 | 拾取与组合道具、解开纸扎仪式谜题、双结局 |
| 脑机增强 | EEG 压力值驱动环境反馈，可完全降级为鼠标游玩 |
| 引擎 | Unity 2022.3.62f3c1 |
| 团队 | 4 人（程序 / 关卡 / 美术 / 测试交付） |

## 快速开始

**直接试玩**：从 [Releases](https://github.com/qtcy666/PaperCoffin/releases) 下载对应平台包，解压后运行。

**从源码运行**：

1. 安装 Unity `2022.3.62f3c1`（Unity Hub → Add project）。
2. 打开 `PaperCoffin/` 工程，等待资源导入完成。
3. 打开场景 `PaperCoffin/Assets/Scenes/MVPMain.unity`，点击 Play。
4. 没有脑机设备时使用模拟输入，不影响主线通关；脑机相关说明见 [docs/脑机知识说明.md](docs/脑机知识说明.md)。

> 首次克隆后执行一次 `git config core.hooksPath .githooks`，启用个人分支目录隔离检查。

## 目录导航

| 目录 | 内容 |
| --- | --- |
| `PaperCoffin/` | Unity 工程（场景、脚本、资源） |
| `场景美术/` | **美术工作记录**：终稿、废稿、规范与台账 |
| `A_核心代码/` | A · 核心程序与 BCI 交付目录 |
| `B_关卡内容/` | B · 关卡与剧情交付目录 |
| `C_美术资产/` | C · 美术交付目录 |
| `D_文档与交付/` | 出包路线图、任务整合、协作手册、合并工具 |
| `outputs/` | 策划与设计文档（PRD、执行计划、人物流程、台词剧情） |
| `docs/` | 协作规范、分工与贡献、评审清单、发布流程 |
| `uploads/` | 资料原件 |

## 文档导航

- [文档索引](docs/README.md)
- [协作规范 CONTRIBUTING](CONTRIBUTING.md)（分支、提交信息、Issue/PR、保密检查）
- [分工与贡献记录](docs/team-contribution.md)
- [PR 评审清单](docs/review-checklist.md)
- [发布流程](docs/release.md)
- [更新日志](CHANGELOG.md)

## 协作方式

**一人一分支，分支即交付**：`main` 是冻结基线，不接收任务分支的合并。

```bash
git fetch origin
git switch <你的名字>            # 赵知轩 / 郑瑞航 / 吴宇桐 / 刘一鸣
# 只提交自己目录的文件，推送后再按需开「评审用 PR」
```

评审用的 PR 从个人分支指向 `main`，评审通过后 **Close 而不是 Merge**，分支保留。

- 协作规范：[CONTRIBUTING.md](CONTRIBUTING.md)
- 分工与验收口径：[docs/team-contribution.md](docs/team-contribution.md)
- 仓库现状与分支说明：[docs/GitHub仓库整理说明.md](docs/GitHub仓库整理说明.md)
- PR / Issue 模板：`.github/`

## 美术进度（2026-10-29）

最终版本目前只完成 **5 个区域**：起始卧室、主厅、天井、中堂、走廊，共 10 张场景图（1920×1080）。

在此之前生成的所有图片（第一版合集 12 张、第二版其余 21 张场景、过程预览 14 张）**均已作废**，统一归档在 `场景美术/02_废稿_DEPRECATED/`，仅作过程留档。

- 终稿入口：[`场景美术/01_终稿/`](场景美术/01_终稿/)
- 废稿说明：[`场景美术/02_废稿_DEPRECATED/README.md`](场景美术/02_废稿_DEPRECATED/README.md)
- 制作规范：[`场景美术/03_规范与台账/`](场景美术/03_规范与台账/)

## 许可

代码以 [MIT License](LICENSE) 开源；场景、立绘、音频等美术资源版权归团队成员所有，未经许可不得单独复用。
