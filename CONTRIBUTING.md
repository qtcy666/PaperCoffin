# 协作规范 · CONTRIBUTING

《纸灵》PaperCoffin 的**所有**代码、美术、文档与交付物都通过 GitHub 协作。
本文件是团队唯一的协作约定；课程评分依据 GitHub 贡献记录（commit / PR / Issue / review），
因此**每一次有效工作都必须留下可追溯的 GitHub 痕迹**。

- 仓库：<https://github.com/qtcy666/PaperCoffin>
- 主分支：`main`（基线，保持不动）
- 交付方式：**每人一条个人分支，分支即交付，不合并进 `main`**

---

## 一、成员与职责目录

| 成员 | 职责 | 主目录 | 个人交付分支 | GitHub 账号 |
| --- | --- | --- | --- | --- |
| 赵知轩 | A · 核心程序 | `fearness detect v1/` | `赵知轩` | 待补充 |
| 郑瑞航 | B · 关卡内容 | `B_关卡内容/` | `郑瑞航` | 待补充 |
| 吴宇桐 | C · 美术资产 | `C_美术资产/` | `吴宇桐` | 待补充 |
| 刘一鸣 | D · 文档 / 音频 / 集成 | `PaperCoffin/`、`D_文档与交付/`、`outputs/` | `刘一鸣` | 待补充 |

> 「GitHub 账号」一列请各成员自行补齐自己的 `@用户名`，后续 PR、Issue、commit 中统一使用该用户名。

每个人的任务只提交到**自己名字的分支**。跨目录改动（例如改 Unity 场景同时改脚本）也提交在自己分支，
但必须在 Issue 里说明影响范围，并 `@` 受影响的成员确认，不要顺手改别人的目录。

---

## 二、分支模型

```
main                                  基线版本，冻结，不接收任何任务分支的合并
├── 赵知轩    A · 核心程序交付分支
├── 郑瑞航    B · 关卡内容交付分支
├── 吴宇桐    C · 美术资产交付分支
└── 刘一鸣    D · 文档 / 音频 / 集成交付分支
```

规则：

1. **`main` 保持不动**：不直接 push、不合并任务分支、不强推、不删除。`main` 只作为初始基线存在。
   期末归档后 `main` 已包含 `交付/<姓名>/`，它现在是**交付快照**，不再是开发基线。
2. **一人一分支**：分支名固定为成员姓名（已存在），长期保留，不删除、不改名。
3. **各分支互不合并**：不把 A 的分支合进 B 的分支，也不把个人分支合进 `main`。
   需要对方的内容时，用 `git cherry-pick <commit>` 或直接复制文件，并在 Issue 中说明来源。
4. **只提交自己的目录**：仓库已启用 `.githooks/pre-commit` 目录隔离钩子，提交越界文件会被拒绝：

   ```bash
   git config core.hooksPath .githooks     # 每人克隆后执行一次
   ```

5. **命名**：个人分支就是姓名；如确需临时试验，可在本地建 `tmp/<拼音>-<主题>`，**不要推送到远端**。
6. **期末归档是唯一例外**：课程结束后一次性把四条分支合并归档到 `main` 的 `交付/<姓名>/`，
   只追加 `交付/`、不改 `PaperCoffin/`、不删除分支。除此之外 `main` 仍不接收任何合并。
   流程、命令、验收与回滚见 [`docs/final-archive.md`](docs/final-archive.md)。

---

## 三、日常流程（每人每天）

```bash
# 1. 切到自己的分支
git fetch origin
git switch 郑瑞航

# 2. 只提交自己的改动
git status
git add B_关卡内容/ PaperCoffin/Assets/Scenes/Tianjing.unity
git diff --cached --stat         # 确认没有误加依赖/构建产物

# 3. 写清楚的提交信息（见第四节）
git commit -m "feat(关卡): 天井钥匙谜题与提示文本 @zhengruihang"

# 4. 推送
git push origin 郑瑞航
```

需要跟进 `main` 的基线更新（例如基线修了引擎版本）时，可以把自己的分支变基到 `main`，
但这只影响自己的分支，**不会改动 `main`**：

```bash
git fetch origin
git rebase origin/main
git push --force-with-lease origin 郑瑞航
```

> 课程要求「每周有产出」：即使只写文档，也要有 commit，并在 Issue 里留一条进度评论。

---

## 四、提交信息规范

格式：

```
<type>(<scope>): <一句话中文摘要> @自己的GitHub用户名

<可选：为什么这么改 / 影响范围 / 验证方式>
Refs #<Issue 编号>
```

`type` 取值：

| type | 用途 |
| --- | --- |
| `feat` | 新功能、新关卡、新美术资源 |
| `fix` | 修复 bug |
| `docs` | 文档、PRD、说明 |
| `art` | 场景图、立绘、UI 素材 |
| `refactor` | 重构，不改变行为 |
| `test` | 测试脚本、自动化验收 |
| `build` | 构建、打包、依赖调整 |
| `chore` | 仓库治理、配置 |

示例：

```
feat(交互): 交互点改为整件物品热区 @zhaozhixuan

- 重写点击判定，按道具包围盒取最大热区
- 自测：9 房间全部可拾取；非 16:9 分辨率无偏移
Refs #18
```

**归属要求（评分相关）**：

- 提交者本人必须是 commit author（不要共用一台电脑的同一个 git 身份）。
- 协作完成的工作，在 commit body 或 PR 描述中 `@` 协作者；如有共同作者，追加：

  ```
  Co-authored-by: 吴宇桐 <wuyutong@users.noreply.github.com>
  ```

- Issue 的负责人、PR 的 reviewer 都要在页面上指派，不要只在群里说。

---

## 五、Issue 与 PR

分支不合并，但 Issue 和 PR 仍然是**必须留下的协作记录**。

### Issue（每个任务一张）

- 开工前先建 Issue，标题格式：`[W<周次>-<角色>] 任务名`，例如 `[W8-B] 天井机关联调`。
- 使用 `.github/ISSUE_TEMPLATE/` 中的模板（任务 / Bug）。
- 指派 Assignee，打标签：`A-程序` `B-关卡` `C-美术` `D-文档`，以及 `bug` `enhancement` `blocked`。
- 任务完成时由负责人自己评论结论并 Close，不依赖 PR 自动关闭。

### Pull Request（评审用，不合并）

- 用途：让评审人看代码、留 review 记录。**不是**用来把分支合进 `main` 的。
- 标题：`[W8-B] 天井机关联调`，目标分支填 `main`。
- 必须填写 `.github/PULL_REQUEST_TEMPLATE.md` 的检查清单，并 `@` 评审人。
- 评审通过后：在 PR 里写明结论 → **Close pull request**（不要点 Merge）→ 分支保留。
- 评审不通过：直接在该 PR 继续改、继续 push，PR 会自动更新。
- 仓库设置里不要开启「合并后自动删除分支」。

---

## 六、禁止提交的内容

以下内容**永远不要**进仓库（已在 `.gitignore` 中拦截，仍请提交前自查）：

| 类别 | 示例 |
| --- | --- |
| 依赖库 | `node_modules/`、`.venv*/`、`venv/`、`vendor/` |
| Unity 生成目录 | `Library/`、`Temp/`、`Obj/`、`Logs/`、`UserSettings/` |
| 构建产物 | `Builds/`、`*.app`、`*.exe`、`*.apk`、`*.unitypackage` |
| IDE / 系统文件 | `.idea/`、`.vscode/`、`.DS_Store`、`*.csproj`、`*.sln` |
| 日志与缓存 | `*.log`、`__pycache__/`、`.pytest_cache/` |
| 本地配置与凭据 | `cookies.txt`、`.env`、密钥、token、账号密码 |
| 会话临时文件 | `uploads/recovery_optimistic-user-*/`、`outputs/_work/` |

- Unity 资源必须 **`.meta` 与资源文件成对提交**，否则队友拉下来会引用丢失。
- 单个文件超过 **50 MB** 请走 GitHub Releases 或 Git LFS，不要直接 commit。
- 安装包统一发布到 Releases（参考已有的 `v2.0-fusion`）。

---

## 七、保密检查（上传前必做）

1. 课程/学校内部资料、企业提供的素材、未公开的测评数据，**未经书面许可不得上传**。
2. 含个人信息的内容（姓名、学号、联系方式、被试脑电数据）先脱敏。
3. `uploads/` 只保留可公开的原始资料；不确定的先问指导教师，再决定是否入库。
4. 私有仓库也不等于可以随意上传，评阅和协作期间仍按保密要求执行。
5. 一旦误传：立即在群里说明，删除文件并清理历史（需全组配合），不要只提交一个「删除」了事。

---

## 八、分支设置（管理员一次性完成）

GitHub → Settings → Branches → Add branch protection rule：

- Branch name pattern：`main`
- 勾选：**Lock branch**（只读，任何人不能直接 push）
- 勾选：Do not allow bypassing the above settings
- 取消：Allow force pushes / Allow deletions

> 锁定后 `main` 不再接受任何提交，这正符合「分支不进入主干」的约定。
> 如果以后确需更新基线，临时解锁 → 提交 → 再锁回，并在 Issue 中说明。
> 期末归档（见第二节第 6 条）需要临时解锁一次；归档完成、验收通过后立即锁回。

---

## 九、常见问题

**push 被拒绝（non-fast-forward）**

说明远端有你在另一台机器推的提交，先拉后推：

```bash
git pull --rebase origin 郑瑞航
git push origin 郑瑞航
```

**rebase 冲突**

```bash
git status                 # 看冲突文件
# 手动解决后：
git add <冲突文件>
git rebase --continue
# 放弃本次 rebase：
git rebase --abort
```

**不小心把别人的目录也提交了**

```bash
git restore --staged <别人的文件>
git commit --amend          # 只修正还没推送的提交
```

**提交到了错误的分支**

```bash
git switch -c tmp/救援       # 先保住提交
git branch -f <原分支> origin/<原分支>
```

**误 add 了大文件**

```bash
git restore --staged <文件>
```

**本地分支落后于远端**

```bash
git fetch origin
git switch -C 吴宇桐 origin/吴宇桐    # 用远端覆盖本地旧引用（会丢本地未推送提交，先确认）
```

---

## 十、参考

- 课程示例仓库：<https://github.com/gf199lin/bear-run>、<https://github.com/chenfanaichifan/binary-repair>
- 网页版操作（不需要命令行）：[`outputs/GitHub_Web_Guide.md`](outputs/GitHub_Web_Guide.md)
- 本仓库现状与待办：[`docs/GitHub仓库整理说明.md`](docs/GitHub仓库整理说明.md)

---

## 十、期末归档之后（当前状态）

`main` 已归档四个 `交付/<姓名>/` 目录，规则随之调整：

1. **新文件只交到自己的分支**，不要交 `main`。
2. **不要再 `rebase` / `merge` `main` 到个人分支**：`main` 里是归档副本，拉进来会污染分支历史。需要基线更新时找刘一鸣。
3. **`交付/` 是冻结快照**：不要在里面追加或修改文件；新工作写回原始目录。
4. **四条分支的入口目录**：

| 成员 | 分支 | 新文件提交目录 |
| --- | --- | --- |
| 赵知轩 | `赵知轩` | `fearness detect v1/` |
| 郑瑞航 | `郑瑞航` | `B_关卡内容/` |
| 吴宇桐 | `吴宇桐` | `C_美术资产/`（`场景美术/` 为 main 上的终稿快照，不再追加） |
| 刘一鸣 | `刘一鸣` | `PaperCoffin/`、`D_文档与交付/`、`outputs/` |

5. 期末若需刷新 `交付/`，由刘一鸣统一重跑归档流程，组员不用操作。
