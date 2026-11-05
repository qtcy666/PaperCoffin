# GitHub 网页端设置清单

> 这些设置无法通过 Git 提交完成，需要仓库管理员在 GitHub 网页操作一次。
> 路径以 2026 年 GitHub 界面为准；不同套餐名称可能略有差异。

仓库：<https://github.com/qtcy666/PaperCoffin>

## 当前配置状态（2026-11-05）

| 项目 | 状态 | 说明 |
| --- | --- | --- |
| About 描述 / Topics | 已配置 | 描述与 8 个 Topics 已写入 |
| Issues | 已开启 | Wiki 保持关闭 |
| Labels | 已创建 | `task`、`blocked`、`docs`、`A-程序`、`B-关卡`、`C-美术`、`D-文档` |
| Actions | 已启用 | `仓库规范检查` 已在 PR 与 main push 上运行并通过；workflow 权限为只读 |
| Issue / PR 模板 | 已生效 | 新建 Issue/PR 会自动带模板 |
| 分支保护 / Rulesets | **未启用** | 私有仓库 + GitHub Free 调用 API 返回 403，需 GitHub Pro 或改为公开仓库 |
| 示范 Issue / PR | 已创建 | Issue #3、评审型 PR #4 |

> 由于当前套餐不支持分支保护，`main` 的「不直接推送」暂时靠三层约束：
> 本地 `.githooks` 目录隔离、CI 检查、以及组内评审约定。升级 Pro 或改为公开仓库后，
> 再按第四节开启保护规则即可。


## 一、成员与权限

**Settings → Collaborators and teams**

- [ ] 四位成员都已被邀请，角色为 **Write**（能推自己的分支、开 Issue/PR）。
- [ ] 只保留 **1 名 Admin**（通常是集成者），避免误改仓库设置。
- [ ] 不把 `main` 的直接推送权限给普通成员。

## 二、About 与仓库信息

仓库首页右上角 **⚙️ About**

- [ ] Description：`纸扎题材第一人称恐怖解谜游戏 · Unity + EEG 脑机增强`
- [ ] Website：填演示视频或课程页面（没有可留空）
- [ ] Topics：`unity` `game` `horror` `puzzle` `eeg` `bci` `papercraft` `student-project`
- [ ] 勾选 **Releases**、**Packages**（如使用）

## 三、General 功能开关

**Settings → General**

- [ ] **Issues**：开启（课程要求 Issue 贡献记录）
- [ ] **Pull requests**：开启
- [ ] **Discussions**：可选；如果开启，用于答疑而不是替代 Issue
- [ ] **Wikis**：建议关闭，避免文档分散在 Wiki
- [ ] **Projects**：可选，用于看板管理
- [ ] Default branch：`main`

## 四、分支保护 / Rulesets

**Settings → Rules → Rulesets**（旧界面为 **Branches → Add branch protection rule**）

对 `main` 建议：

- [ ] **Require a pull request before merging**
  - Required approvals：`1`
  - Dismiss stale pull request approvals：开启
- [ ] **Require status checks to pass**
  - 选择 `仓库规范检查`
  - 勾选 `Require branches to be up to date before merging`
- [ ] **Require conversation resolution before merging**
- [ ] **Block force pushes**
- [ ] **Restrict deletions**
- [ ] 不勾选 **Lock branch**（否则仓库治理提交也要临时解锁；冻结靠流程约束）
- [ ] 不勾选 **Allow bypassing the above settings**（或只允许 Admin 绕过）

> 本仓库的约定是「个人分支即交付、评审型 PR 不 Merge」。分支保护的作用是防止误推 `main`，
> 不是强迫大家合并 PR。评审型 PR 通过后由作者 Close，不需要 Merge 权限。

> 如果当前 GitHub 套餐不支持 Rulesets，改用 **Branches → Branch protection rule**，
> 勾选同样的选项即可。私有仓库的部分保护能力可能需要升级套餐，按学校账号实际情况处理。

> **本仓库实测（2026-11-05）**：私有仓库 + GitHub Free 下，Rulesets 与传统 Branch protection
> 均返回 `403 Upgrade to GitHub Pro or make this repository public`。因此当前未启用分支保护。
> 可选方案：
> 1. 升级到 GitHub Pro（推荐，成本最低，不影响私有性）；
> 2. 把仓库改为公开（仅在确认代码与素材均可公开后）；
> 3. 保持现状，依赖本地钩子 + CI + 人工 review 约束 `main`。


## 五、Actions

**Settings → Actions → General**

- [ ] Actions permissions：**Allow all actions and reusable workflows**
- [ ] Workflow permissions：**Read repository contents and packages permissions**
- [ ] 取消 **Allow GitHub Actions to create and approve pull requests**
- [ ] 确认 `.github/workflows/repo-check.yml` 在 Actions 页面可见并已运行

> 首次推送 workflow 后，Actions 可能需要手动启用一次。检查
> `Actions → 仓库规范检查 → Run workflow` 是否能手动触发。

## 六、标签（Labels）

**Issues → Labels → New label**

建议创建：

| 标签 | 颜色（参考） | 用途 |
| --- | --- | --- |
| `task` | `#1D76DB` | 计划内任务 |
| `bug` | `#D73A4A` | 缺陷 |
| `enhancement` | `#A2EEEF` | 增强或优化 |
| `blocked` | `#B60205` | 被依赖阻塞 |
| `docs` | `#0075CA` | 纯文档 |
| `A-程序` | `#5319E7` | 赵知轩 |
| `B-关卡` | `#0E8A16` | 郑瑞航 |
| `C-美术` | `#FBCA04` | 吴宇桐 |
| `D-文档` | `#C2E0C6` | 刘一鸣 |

## 七、里程碑（Milestones）

**Issues → Milestones**

- [ ] 建立 `W9`、`W10`、`期末验收` 等里程碑。
- [ ] 每个任务 Issue 关联里程碑，便于按周检查产出。

## 八、Issue 模板验证

- [ ] 新建 Issue 时能看到「任务 / 功能」和「Bug 报告」两个模板。
- [ ] 「空白 Issue」已被 `config.yml` 禁用。
- [ ] PR 模板在新建 PR 时自动出现。

> 模板文件只有在**默认分支 `main`** 上才会生效；如果刚合并到其他分支，需要先同步到 `main`。

## 九、Releases

- [ ] 已有 `v2.0-fusion` Release，附件包含 macOS / Windows 包与 `SHA256SUMS.txt`。
- [ ] Release 说明中使用 `@` 列出贡献成员。
- [ ] 新版本流程见 [release.md](release.md)。

## 十、安全与保密

**Settings → Code security and analysis**

- [ ] 开启 **Secret scanning**（公开仓库默认开启；私有仓库按套餐）。
- [ ] 开启 **Push protection**（如可用），阻止误推 token/密钥。
- [ ] 不把 `.env`、`cookies.txt`、设备密钥、被试数据放进仓库。
- [ ] 如果仓库包含受限材料，改为私有并只邀请课程成员。

## 十一、一次性检查清单

完成以上设置后，逐项确认：

- [ ] 首页 About 有描述和 Topics
- [ ] Issues 能新建，且模板可选
- [ ] 新建 PR 自动带模板
- [ ] `main` 不能直接 push（或至少不能强推/删除）
- [ ] CI 在 PR 和 main push 时都会运行
- [ ] 四人都有 Write 权限
- [ ] Release 可下载
- [ ] 至少有一条 Issue 和一条 PR 作为流程样例

## 十二、常见问题

**仓库页面 404**

私有仓库在未登录或未授权时返回 404，这是正常现象；确认账号已被邀请且已接受邀请。

**Actions 不运行**

检查 Settings → Actions 是否启用；检查 workflow 是否在默认分支；检查 YAML 缩进。

**分支保护无法开启**

私有仓库的部分保护能力依赖 GitHub 套餐；可先用 Rulesets 的简化规则，或让管理员在合并前人工检查。

**模板不出现**

模板必须位于默认分支的 `.github/` 目录；确认文件名与路径大小写正确。
