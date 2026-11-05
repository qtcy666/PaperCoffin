# GitHub 仓库整理说明

> 生成日期：2026-11-05
> 整理分支：`chore/repo-standards`
> **2026-11-05 已执行历史重写与交付归档；下方「当前分支状态」是整理时的快照，旧哈希已失效。**

## 〇、重写记录（2026-11-05）

已执行全量历史重写，并新增 `main` 的 `交付/` 目录：

| 引用 | 重写前 | 重写后 |
| --- | --- | --- |
| `main` | `13e71fc` | `6891515` |
| `刘一鸣` | `f50fe44` | `f66f063` |
| `吴宇桐` | `a3fefd0` | `3ba67e1` |
| `赵知轩` | `e685cd2` | `8625137` |
| `郑瑞航` | `dc5ca33` | `c664898` |
| `chore/repo-standards` | `2a51bf5` | `cb3b64f` |
| `v2.0-fusion` | `ae810a3` | `a110f93` |

结果：

- 全仓库作者统一为四个身份：刘一鸣、赵知轩、吴宇桐、郑瑞航。
- 占位邮箱 `l@example.com`、`wyt@local`、`wuyutong@example.com`、`zhengruihang@papercoffin.local` 已消除。
- `main` 的 `交付/` 下按人分四个目录，每个目录的提交历史保留本人作者。
- `PaperCoffin/` 主工程未改动。

所有成员需要重新同步本地仓库（**不要重新 clone**）：

```bash
# 有未提交改动先备份
git stash push -u -m "before-rewrite"

git fetch origin --prune
git switch -C main origin/main
git switch -C 刘一鸣 origin/刘一鸣     # 各自换成自己的分支
git stash pop                          # 如冲突，按提示解决

# v3-unity6 worktree
git -C v3-unity6 fetch origin
git -C v3-unity6 reset --hard origin/郑瑞航
```

注意：

- 旧 PR #2 的提交链接指向已不存在的哈希，页面可能显示异常，以 `main` 当前内容为准。
- `v2.0-fusion` 标签已重写，Release 仍按标签名关联。
- 此后任何本地旧历史都不能再 push，否则会把重写结果覆盖回旧版本。

## 一、当前分支状态（整理时快照）

| 分支 | 远端 HEAD | 相对 `origin/main` | 状态 |
| --- | --- | --- | --- |
| `main` | `59bcc23` | 基准 | 与远端一致，冻结不动 |
| `刘一鸣` | `f50fe44` | 领先 10 / 落后 7 | 有实际产出，分支即交付 |
| `吴宇桐` | `495ba29` | 领先 3 / 落后 9 | 有实际产出，分支即交付 |
| `赵知轩` | `e685cd2` | 领先 1 / 落后 9 | 有实际产出，分支即交付 |
| `郑瑞航` | `dc5ca33` | 领先 1 / 落后 9 | 有实际产出，分支即交付 |

本地分支另有两点需要整理：

1. 本地的 `吴宇桐`、`赵知轩`、`郑瑞航` 仍停在旧提交 `46904ac`，且没有设置 upstream，
   与远端实际进度不一致。继续在这些分支上工作会产生大量无意义冲突。
2. `v3-unity6/` 是本仓库的独立 worktree，当前检出的本地分支 `v3-unity6` 跟踪的是
   `origin/郑瑞航`。在该目录里 `git push` 会直接推到 `郑瑞航` 分支，容易误推。

## 二、已完成的整理

- 重写根 `.gitignore`：补齐 macOS/编辑器文件、Python/Node 依赖、Unity 生成目录与构建产物、
  本地凭据、日志缓存、`uploads/recovery_optimistic-user-*/`、`outputs/_work/`、`v3-unity6/`。
- 新增 `CONTRIBUTING.md`：一人一分支（分支即交付、不合并）、日常流程、提交信息与 `@` 归属、
  Issue/评审型 PR 规范、
  禁止提交清单、保密检查、`main` 保护设置、常见问题。
- 新增 `.github/PULL_REQUEST_TEMPLATE.md` 与 `.github/ISSUE_TEMPLATE/{task,bug_report}.md`。
- `README.md` 增加「协作方式」入口。
- 参考课程示例仓库（bear-run、binary-repair）补齐：
  - `.gitattributes`：统一换行，Unity 序列化资源与二进制资源不做文本转换。
  - `CHANGELOG.md`：按 Keep a Changelog 记录 v0.1 / v1.0-mvp / v2.0-fusion。
  - `LICENSE`：MIT（代码），美术资源版权归团队。
  - `.github/workflows/repo-check.yml`：PR 自动拦截依赖库、构建产物、凭据、>50MB 大文件、缺失 `.meta`。
  - `docs/team-contribution.md`：四人各 25% 的分工、验收口径、每周贡献证据要求。
  - `docs/review-checklist.md`：评审人逐项清单。
  - `docs/release.md`：版本号、出包、SHA256、Release 流程。
  - `docs/README.md`：文档索引。
  - `.mailmap`：把旧提交的占位身份 `l <l@example.com>` 在本地归并为刘一鸣。
  - `docs/team-contribution.md` 第七节：26 条旧提交的逐条归属与 Issue 认领模板（不改写历史）。

未做的（需要管理员在网页端操作，见第四节）：锁定 `main` 分支、指派成员、补齐成员 GitHub 账号。

## 三、分支即交付（不合并）

本仓库采用「一人一分支、分支即交付」：

- `main` 是冻结基线，**不接收任何任务分支的合并**。
- 每个人的产出只存在自己名字的分支上；评分与验收看该分支的 commit / Issue / PR 记录。
- 分支之间也不互合并；需要别人的内容时用 `git cherry-pick <commit>`，并在 Issue 里记录来源。

### 1. 同步本地引用

```bash
git fetch origin
git switch -C 刘一鸣 origin/刘一鸣
git switch -C 吴宇桐 origin/吴宇桐
git switch -C 赵知轩 origin/赵知轩
```

### 2. 按需跟进基线（可选）

只有需要 `main` 上的基线修复时才做，且**只变基自己的分支**：

```bash
git rebase origin/main
git push --force-with-lease origin <自己的分支>
```

### 3. 评审用 PR（不合并）

从个人分支向 `main` 发起 PR，评审人按 `docs/review-checklist.md` 检查，
通过后由作者写结论并 **Close pull request**，不要点 Merge，也不删除分支。
这样既留下了 review 记录，又保证 `main` 不被改动。

### 4. 集成验收

由 D 在**本地临时分支**把各人的分支合到一起联调，结果写进 Issue 与 `D_文档与交付/`，
临时分支不推送、不合并进 `main`。

### 5. 修正 `v3-unity6` 工作树

```bash
git -C v3-unity6 switch -c v3-unity6-local    # 脱离 origin/郑瑞航 的跟踪
```

若该工作树已无用，可直接 `git worktree remove v3-unity6`（需先确认无未提交改动）。

## 四、待人工完成

- [ ] Settings → Branches：把 `main` 设为 **Lock branch（只读）**，禁止强推与删除。
      （不要求「PR 后才能合并」，因为本仓库不合并任务分支。）
- [ ] 关闭「Automatically delete head branches」，避免评审 PR 关闭后误删分支。
- [ ] 在 `CONTRIBUTING.md` 第一节补齐 4 位成员的 GitHub 用户名。
- [x] **统一 Git 身份**：本机已设置 `user.useConfigOnly=true`，作者固定为
      `qtcy666 <qtcy666@users.noreply.github.com>`；旧的 26 条提交已在
      `docs/team-contribution.md` 第七节逐条登记，不改写历史。
- [ ] 其余成员各自执行 `git config user.name "姓名"` 与
      `git config user.email "<GitHubID>@users.noreply.github.com"`。
- [ ] 发布「历史提交归属说明」Issue 并 `@qtcy666`（模板见第七节）。
- [ ] 结课后执行期末归档：四条分支合并到 `main` 的 `交付/`，见 `docs/final-archive.md`。
- [ ] 在 Issues 中为本周任务建卡并指派负责人。
- [ ] 确认仓库为 Private，且协作者权限为 Write。
- [ ] 保密复核：`uploads/` 中的课程资料是否可留在仓库内。
- [ ] Settings → Actions：确认允许运行工作流（`repo-check` 需要在 PR 上执行）。

## 五、提交前自查（复制到 PR 描述）

- 没有 `node_modules/`、`.venv*/`、`vendor/`
- 没有 `Library/`、`Temp/`、`Builds/`、`*.app`、`*.exe`
- 没有 `cookies.txt`、`.env`、密钥、日志
- Unity 资源与 `.meta` 成对
- 单文件不超过 50 MB
- 无受限资料与未脱敏个人信息
