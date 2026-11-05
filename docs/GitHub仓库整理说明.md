# GitHub 仓库整理说明

> 生成日期：2026-11-05
> 整理分支：`chore/repo-standards`（未改动 `main`）

## 一、当前分支状态

| 分支 | 远端 HEAD | 相对 `origin/main` | 状态 |
| --- | --- | --- | --- |
| `main` | `59bcc23` | 基准 | 与远端一致，受保护目标 |
| `刘一鸣` | `f50fe44` | 领先 10 / 落后 7 | 有实际产出，需 rebase 后提 PR |
| `吴宇桐` | `495ba29` | 领先 3 / 落后 9 | 有实际产出，需 rebase 后提 PR |
| `赵知轩` | `e685cd2` | 领先 1 / 落后 9 | 需 rebase 后提 PR |
| `郑瑞航` | `dc5ca33` | 领先 1 / 落后 9 | 需 rebase 后提 PR |

本地分支另有两点需要整理：

1. 本地的 `吴宇桐`、`赵知轩`、`郑瑞航` 仍停在旧提交 `46904ac`，且没有设置 upstream，
   与远端实际进度不一致。继续在这些分支上工作会产生大量无意义冲突。
2. `v3-unity6/` 是本仓库的独立 worktree，当前检出的本地分支 `v3-unity6` 跟踪的是
   `origin/郑瑞航`。在该目录里 `git push` 会直接推到 `郑瑞航` 分支，容易误推。

## 二、已完成的整理

- 重写根 `.gitignore`：补齐 macOS/编辑器文件、Python/Node 依赖、Unity 生成目录与构建产物、
  本地凭据、日志缓存、`uploads/recovery_optimistic-user-*/`、`outputs/_work/`、`v3-unity6/`。
- 新增 `CONTRIBUTING.md`：分支模型、五步流程、提交信息与 `@` 归属、Issue/PR 规范、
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

未做的（需要管理员在网页端操作，见第四节）：开启 `main` 分支保护、指派成员、删除无用分支。

## 三、建议的分支收敛顺序

按「风险低 → 影响小」推进，任何一步都不直接改 `main`：

1. 各成员先同步本地引用：

   ```bash
   git fetch origin
   git switch -C 刘一鸣 origin/刘一鸣
   git switch -C 吴宇桐 origin/吴宇桐
   git switch -C 赵知轩 origin/赵知轩
   ```

2. 各自在自己的分支上 rebase 到最新 `main`，解决冲突后强推**自己的分支**（不要动 `main`）：

   ```bash
   git rebase origin/main
   git push --force-with-lease origin <自己的分支>
   ```

3. 每人开一个 PR → `main`，用 **Rebase and merge** 合并。合并后 `main` 就包含了所有人的产出。
4. 修正 `v3-unity6` 工作树的分支跟踪关系，避免误推：

   ```bash
   git -C v3-unity6 switch -c v3-unity6-local    # 脱离 origin/郑瑞航 的跟踪
   ```

   若该工作树已无用，可直接 `git worktree remove v3-unity6`（需先确认无未提交改动）。

## 四、待人工完成

- [ ] Settings → Branches：为 `main` 添加保护规则（要求 PR + 1 approval，禁止强推/删除）。
- [ ] 在 `CONTRIBUTING.md` 第一节补齐 4 位成员的 GitHub 用户名。
- [ ] **统一 Git 身份**：当前 26 次提交作者为 `l <l@example.com>`，不会计入任何人的贡献图。
      每人执行 `git config user.name "姓名"` 与
      `git config user.email "<GitHubID>@users.noreply.github.com"`，此后提交才可归属。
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
