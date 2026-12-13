# 纸灵 · PaperCoffin

> 以纸扎民俗与守灵习俗为背景的第一人称恐怖解谜。
> **你越紧张，屋子越不安静**——脑电压力值会驱动灯光、纸人和环境音。

[![仓库规范检查](https://github.com/qtcy666/PaperCoffin/actions/workflows/repo-check.yml/badge.svg)](https://github.com/qtcy666/PaperCoffin/actions/workflows/repo-check.yml)
[![Release](https://img.shields.io/github/v/release/qtcy666/PaperCoffin)](https://github.com/qtcy666/PaperCoffin/releases)
[![License](https://img.shields.io/github/license/qtcy666/PaperCoffin)](LICENSE)
![Unity](https://img.shields.io/badge/Unity-6000.6.6f1-black)

![主厅](场景美术/01_终稿/02_主厅/scene_main_hall_n.png)

<table>
  <tr>
    <td width="50%"><img src="场景美术/01_终稿/03_天井/scene_skywell_n_blood.png" alt="天井"></td>
    <td width="50%"><img src="场景美术/01_终稿/04_中堂/scene_central_hall_n.png" alt="中堂"></td>
  </tr>
  <tr>
    <td width="50%"><img src="场景美术/01_终稿/05_走廊/scene_corridor_main_n_tension.png" alt="走廊"></td>
    <td width="50%"><img src="场景美术/01_终稿/01_起始卧室/scene_starting_bedroom_n.png" alt="起始卧室"></td>
  </tr>
</table>

> **不知道从哪看起？** 主工程只有一个：**`B_关卡内容/PaperCoffin/`**（3D，当前开发）。
> 根目录的 `PaperCoffin/` 是 legacy 2D 版，`交付/` 是期末归档快照——两者只读保留，不是入口。完整地图见下方[仓库地图](#仓库地图)。

## 30 秒上手

| 平台 | 版本 | 说明 |
| --- | --- | --- |
| Windows x64 | [**最终答辩版 v4.1**](https://github.com/qtcy666/PaperCoffin/releases/tag/v4.1-final-win64) | 解压双击 `PaperCoffin.exe` 即玩，默认模拟数据；`confrontation_tuning.json` 可热调参 |
| macOS | [融合版 v3.3](https://github.com/qtcy666/PaperCoffin/releases/tag/v3.3-fusion) | 开箱即玩，游戏内 `F1` 一键启动脑机桥 |
| macOS | [3D 主干](https://github.com/qtcy666/PaperCoffin/releases/tag/v0.4-unity-6000.6.6f1-mac-arm) | 需自建（Unity 6000.6.6f1），安装方式见 [安装说明](B_关卡内容/docs/Unity_6000.6.6f1_安装说明.md) |

**没有脑机设备也能完整通关**：默认 Mock 数据源，压力值由脚本模拟。

**从源码运行（主干 · 3D 关卡）**：

1. 安装 Unity `6000.6.6f1`（勾选 Mac/Windows Build Support）。
2. 打开 `B_关卡内容/PaperCoffin/`，等待资源导入。
3. 打开场景 `B_关卡内容/PaperCoffin/Assets/_Project/Scenes/Mansion.unity`，点击 Play。
4. 接脑机见 [`B_关卡内容/docs/脑机数据源接入说明.md`](B_关卡内容/docs/脑机数据源接入说明.md)。

> 首次克隆后执行一次 `git config core.hooksPath .githooks`，启用目录隔离与提交信息检查。

## 它特别在哪

- **脑电驱动演出**：实时压力值直接影响灯光闪烁、纸人行为与音频分层；断线自动重连，可完全降级为鼠标游玩。
- **纸扎仪式谜题链**：9 个房间、12 格物品栏、四类瞳眼机关、全屏纸页阅读，两个结局。
- **一键脑机桥**：开场页「脑机设置」或游戏内 `F1` 启动桥、看日志、重新扫描，退出自动释放 9000 端口。
- **可调参的恐惧节奏**：`confrontation_tuning.json` 40 项参数，改完保存约 1 秒生效，不用重新打包。
- **跨平台链路**：桥支持 `--host` 与 `bci_endpoint.json`，同一套协议跑 Mac 桥 ↔ Windows 包。

## 项目概览

| 项目 | 说明 |
| --- | --- |
| 类型 | 第一人称恐怖解谜 |
| 单周目时长 | 10–20 分钟 |
| 核心玩法 | 拾取与组合道具、解开纸扎仪式谜题、双结局 |
| 脑机增强 | EEG 压力值驱动环境反馈，可完全降级为鼠标游玩 |
| 引擎（主干） | Unity 6000.6.6f1 · URP 17.6 |
| 引擎（legacy） | Unity 2022.3.62f3c1 · URP 14 |
| 团队 | 4 人（程序 / 关卡 / 美术 / 测试交付） |

## 技术实现

| 层 | 实现 |
| --- | --- |
| 游戏 | Unity 6000.6.6f1 · URP 17.6，固定视角场景 + 3D 纸人 |
| 脑机桥 | `B_关卡内容/EEG_Bridge/`，Python 服务，TCP 9000，Mac 端提供单文件可执行 |
| 接入层 | `EEGStress`（embedded package）+ `TcpStressSource`；无设备时回落 Mock |
| 通信协议 | `feardetection/com.papercoffin.fear-system/Protocol/fear_message.schema.json` |
| 工程检查 | GitHub Actions 仓库规范检查（构建产物 / 凭据 / 大文件） |

## 仓库地图

顶层有三个 Unity 工程目录，**只有一个是当前入口**：

| 路径 | 状态 | 内容 |
| --- | --- | --- |
| `B_关卡内容/PaperCoffin/` | **当前主干 · 开发中** | 3D 关卡工程（Unity 6000.6.6f1），游戏代码只进这里 |
| `B_关卡内容/EEG_Bridge/` | 活跃 | 脑机桥服务与压力模型 |
| `PaperCoffin/` | **归档 · 只读** | legacy 2D 融合版工程（Unity 2022.3），保留可运行 |
| `交付/` | **冻结快照** | 四位成员的期末交付归档，不再更新 |
| `场景美术/01_终稿/` | 定稿 | 场景终稿 10 张（1920×1080），`02_废稿_DEPRECATED/` 为过程留档 |
| `C_美术资产/` | 定稿 | 道具图标、HUD 与仪式界面 |
| `feardetection/` | 活跃 | 脑机恐惧检测原型、Unity 包与验收脚本 |
| `docs/` | 活跃 | 协作规范、评审清单、发布流程、贡献记录 |
| `outputs/` | 定稿 | 策划、设计与各版本交付说明 |

## 团队与贡献

| 成员 | 负责模块 | 主要交付 | GitHub |
| --- | --- | --- | --- |
| 赵知轩 | A · 核心程序与 BCI | 脑机恐惧检测原型、压力管线、验收脚本 | @BCIgodhttt |
| 郑瑞航 | B · 关卡与剧情 | 9 房间流程、谜题链、转场、双结局 | @XingXiana123 |
| 吴宇桐 | C · 美术 | 场景终稿、道具图标、HUD 与仪式界面 | @dianna0136 |
| 刘一鸣 | D · 集成与交付 | 主工程集成、台词配音、出包与 Release | @qtcy666 |

> 贡献以 GitHub 记录为准：本人 commit、Issue 评论、PR 描述与 review 中的 `@mention` 都是证据。

## 文档

- [文档索引](docs/README.md) · [协作规范 CONTRIBUTING](CONTRIBUTING.md)
- [分工与贡献记录](docs/team-contribution.md) · [PR 评审清单](docs/review-checklist.md)
- [发布流程](docs/release.md) · [GitHub 网页端设置清单](docs/github-settings.md)
- [更新日志 CHANGELOG](CHANGELOG.md)（v1.0 → v4.0 全部版本记录）

## 版本与已知限制

- 当前发布：`v4.1-final-win64`（Windows 最终答辩版），主干源码为 `v4.0-main-3d`；历史版本与变更见 [CHANGELOG.md](CHANGELOG.md) 与 [Releases](https://github.com/qtcy666/PaperCoffin/releases)。
- 构建产物只放 Releases，不提交进仓库；macOS 版需在 Unity 6000.6.6f1 中自建（方法见工程内安装说明）。
- 脑机链路跨平台（Mac 桥 ↔ Windows 包）尚未联调完成。
- Unity 6000.6.6f1 非 LTS，长期支持结束后需评估升级。

## 许可与保密

- 代码以 MIT 许可发布，详见 [LICENSE](LICENSE)。
- 美术、音频、字体、剧情文本等素材版权归团队各自作者所有，未经许可不得单独复用或再分发。
- 上传资料前必须完成保密检查：不含学校/企业受限材料、未脱敏个人信息或被试数据。
