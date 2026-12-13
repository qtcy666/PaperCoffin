# 更新日志

本文件记录《纸灵》PaperCoffin 的版本变更。格式参考 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/)。

## [Unreleased]

### Added

- **跨平台脑机联调**（2026-12-03）：桥新增 `--host`（默认仍 127.0.0.1，跨机器用 0.0.0.0）；游戏新增 `bci_endpoint.json`，存在时自动把 StressDirector 切到 `TcpStressSource`，否则保持 Mock。
- `StressDirector.UseSource()` 与 `TcpStressSource.Configure()`，支持运行时切换桥地址并正确迁移连接事件。
- 新增 `B_关卡内容/docs/跨平台脑机联调说明.md`，覆盖同机、跨机器、防火墙与排障。

### Changed

- **合并队友关卡/EEG 分支**（2026-12-11，`b303b8d`）：对峙姿态、正面四阶段突脸、陀螺仪视角、Athena EEG 恐惧状态绑定；保留 main 的跨平台 TCP 接入。
- 合并后重建 Mac 包：`PaperCoffin-macOS-arm64_2026-12-11_merge.zip`（112 MB，SHA256 `61937a48c005575014e98101667f4620e73e55beb5ce397f70d48170f44867a9`）。
- **README 首页改版**（2026-12-13）：首屏改为定位语 + 场景图 + 30 秒上手入口；v3.0–v4.0 的历史段落折叠到本文件与 Releases；移除 8 个指向未入库 `outputs/` 目录的死链；补充技术实现与仓库导航。

### Fixed

- **3D 主干 macOS 构建与实机验收**（2026-11-26）：Unity 6000.6.6f1 arm64 构建成功，校准 → Mansion 全流程通过，包内中文字符缺失 0 次。
- **macOS 中文方框**：运行时字体兜底加入 macOS 中文字体（PingFang / Hiragino / Heiti / Songti），并支持按 CJK 关键字枚举系统字体，命中 `Songti SC`。
- **景深被构建剥离**：关闭 URP `StripUnusedPostProcessingVariantsAndResources`，恢复 `GaussianDepthOfField` 等后处理 shader。
- **骷髅头演出缺素材**：`SkullAshSequence` 改为 Mansion 场景加载后自举，并保留素材库兜底查找。
- 补充默认 Volume Profile（Depth of Field）与 Input Actions 预加载资产，避免 URP / InputSystem 引用缺失。

### Known

- Burst AOT 链接器在 macOS 上被系统拒绝执行（构建摘要 8 条告警），Unity 自动回退，不影响构建与运行。
- Mac 中文字体暂用系统 `Songti SC`，与 Windows 端黑体字形不一致；后续可内置 Noto Sans SC 统一。
- Mac 桥 ↔ Windows 包跨平台脑机联调仍未完成。

## [4.0-main-3d] - 2026-11-18

### Changed

- **主干切换**：`main` 并入郑瑞航的 3D 关卡工程（`B_关卡内容/PaperCoffin`，Unity 6000.6.6f1 / URP 17.6），成为后续开发基线。
- 原 2D 融合版（根目录 `PaperCoffin/`，Unity 2022.3 / URP 14）保留可运行，标记为 legacy。

### Added

- `B_关卡内容/EEG_Bridge/`：脑机桥服务（server / sources / stress_model），兼容主线 TCP 9000 协议。
- `TcpStressSource`：读取桥输出的 fear，自动换算为 0–100 压力值。
- `EEGStress` 改为 embedded package 入仓（17 文件），移除 `manifest.json` 中对本机 `03_EEG` 的外部路径依赖。
- `confrontation_tuning.json` 包外热调参：40 项参数，改完保存约 1 秒生效。
- 仓库转为公开，移除调试日志与本机路径清单（`debug.log`、`viewer*.log`、`manifest.csv`），CI 构建产物检查放行 `Backend/build/` 下的打包脚本源码。

### Fixed

- macOS 端已可在 Unity 6000.6.6f1 下安装并构建 Mac 包。

### Known

- 脑机链路跨平台（Mac 桥 ↔ Windows 包）尚未联调。
- Unity 6000.6.6f1 非 LTS。

## [3.3-fusion] - 2026-11-17

### Added

- **游戏内连接脑机**：新增 `BCIBridgeLauncher` 与 `BCISettingsUI`，开场页「脑机设置」按钮 / 游戏内 `F1` 可一键启动桥、重新扫描、查看实时日志。
- 选择「纯脑机扫描」或「两者辅助」时，未连接会自动尝试启动桥。
- `-mvp-launcher-test` 自动化测试：验证游戏内拉起桥并监听 9000。

### Fixed

- 桥进程残留：PyInstaller 单文件派生的子进程在父进程被杀后仍占用 9000 端口，改为按路径清理整棵进程树。
- 退出游戏时自动结束游戏启动的桥。

## [3.2.1-bci-fix] - 2026-11-17

### Fixed

- 修复 `tools/bci_bridge.py` 在缓冲区不足 1 秒（128–255 样本）时，`np.fft.rfft` 输出与 `np.fft.rfftfreq(WINDOW)` 长度不一致导致的 `IndexError`。真机连上约 0.5 秒即触发，桥进程退出；这是此前没有「真机驱动游戏」成功记录的根因。

### Added

- `tools/latency_probe.py`：离线测量「信号阶跃 → 压力输出稳定」的延迟，不连接头环。
- `outputs/验收/`：延迟实测报告、试玩记录表、沉浸度问卷、8 条验收用例、演示视频分镜、答辩 PPT 大纲。

### Changed

- `docs/release.md` 对齐 v3.2 / v3.2.1 实际流程：ASCII 附件名、桥打包步骤、脑机包结构。
- `README.md` 增加 v3.2.1 段并更新当前版本号。

## [3.2-bci-ready] - 2026-11-16

### Added

- 发布包内置 `bci_bridge` 单文件（PyInstaller，约 58MB）与 `启动脑机.command`，玩家无需安装 Python 或手动取脚本。
- 包内新增 `脑机使用说明.md`：三步启动、30 秒校准、断线重连、常见故障排查。
- 开场页脑机状态提示：未检测到桥时引导「先双击启动脑机」，已连接时提示可用眨眼选择模式。

### Changed

- 版本号 `3.1.0` → `3.2.0`，开场页显示「融合版 v3.2」。
- 开场页每 0.3 秒刷新脑机连接状态，桥启动或断开后无需重开游戏。

### Notes

- Windows 版脑机桥需在 Windows 机器上用 PyInstaller 重新打包，见 `Windows_脑机打包说明.md`。
- 玩法内容与 v3.1 一致，本次仅补齐脑机交付链路。

### Added

- GitHub 协作模板：Issue（任务 / Bug）、PR 评审模板、模板选择配置。
- `CONTRIBUTING.md`：分支模型、提交信息、Issue/PR、Unity 资源、保密检查。
- `.github/workflows/repo-check.yml`：依赖库、构建产物、凭据、大文件、`.meta` 配对检查。
- `.gitattributes`、`.mailmap`、`LICENSE`。
- `docs/`：文档索引、分工与贡献、评审清单、发布流程、GitHub 设置清单。

### Changed

- `README.md` 增加项目概览、快速开始、文档导航、协作方式、团队贡献与许可说明。
- `.gitignore` 补齐 IDE、Python/Node 依赖、会话临时目录、worktree 等规则。
- `.githooks/pre-commit` 白名单与当前成员目录对齐；新增 `.githooks/commit-msg` 提交信息检查。

## [3.1-fusion] - 2026-11-05

### Added

- 交互点呼吸亮点：每个当前视向的可交互物中心显示暖色光圈 + 光点，约 1.4 秒一次呼吸，相位错开。
- `H` 键显示 / 隐藏亮点（默认开）；隐藏后完全回到无提示状态。
- 亮点覆盖物品、门、人物、仪式点、机关；`raycastTarget = false`，不拦截点击。
- 纯脑机扫描焦点框继续优先，与亮点不冲突。

### Changed

- 版本号升级为 `3.1.0 / 融合版 v3.1`。
- 说明书与操作说明补充亮点规则；开场/说明书版本同步。
- v3.1 Mac / Windows 构建输出到 `Builds/v3.1/`。

### Verified

- Unity 编译通过。
- 全链路自动通关：`PLAYTEST_PASS`。

## [3.0-fusion] - 2026-11-05

### Added

- 全屏阅读面板：纸条 / 日记 / 花名册摊开为纸页，长文本自动分页，支持翻页、`Esc` / 右键 / 点暗背景合上（融合郑瑞航 `ReadablePanel`）。
- 压力驱动音频分层：BGM 低通、音量 / 音高随压力变化，压力 > 70% 加入程序生成双拍心跳（融合郑瑞航音频分层设计）。
- 接入吴宇桐第 4 批纸灵形象：8 种缝线脸谱、全崩开 / 血泪、剪影、纸人跳脸。
- 4 个氛围交互点的正反面纸页短文：抽屉口诀、主厅纸条、书房花名册、中堂长明烛。
- `MVPVersion` 版本常量与 `MVPBuilder` 的 v3 Mac / Windows 构建入口。
- v3 融合说明、操作说明、通关攻略。

### Changed

- 开场副标题与说明书显示「融合版 v3.0」及融合来源。
- 阅读面板打开期间冻结背后热点、背包与转身输入。
- 纯脑机扫描把阅读面板的翻页 / 合上按钮纳入扫描环。
- `bundleVersion` 更新为 `3.0.0`。

### Verified

- Unity 编译通过（仅 2 条既有未使用字段警告）。
- macOS / Windows 构建成功，各约 156 MB / 134 MB。
- 全链路自动通关：`PLAYTEST_PASS`。
- 纯脑机扫描烟雾测试：`BCI_SMOKE_PASS`。

## [2.0-fusion] - 2026-11-04

### Added

- 9 房间主线、双结局。
- 12 格图标物品栏。
- 四类瞳眼机关。
- 脑机自动重连与鼠标降级。
- macOS / Windows 双平台构建包。

### Changed

- 交互点改为整件物品热区。
- 道具叠图改为 `props.json` 配置驱动。
- 素材并入 `main`，修复非 16:9 屏幕点击偏移。

### Fixed

- 瞳眼闭眼态造型统一为眼睑合拢。
- 钥匙、物灵考、抽屉内册子、骨粉、电话响铃态、机关盒等美术返工。
- 瞳眼素材去绿边。

## [1.0-mvp] - 2026-10

### Added

- 初版《纸灵》Unity 工程与配套文档。
- 基础拾取、机关、场景切换与对话系统。
- 脑机恐惧检测原型与验收脚本。

## [0.1] - 2026-10

### Added

- 项目立项书、MVP PRD、技术设计初稿。
- 场景美术规范与第一批场景图。
