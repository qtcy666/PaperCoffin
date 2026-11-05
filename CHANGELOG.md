# 更新日志

本文件记录《纸灵》PaperCoffin 的版本变更。格式参考 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/)。

## [Unreleased]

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
