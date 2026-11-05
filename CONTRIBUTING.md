# 协作规范 · CONTRIBUTING

《纸灵》PaperCoffin 的**所有**代码、美术、文档与交付物都通过 GitHub 协作。
课程评分依据 GitHub 贡献记录（commit / Issue / PR / review），因此**每一次有效工作都必须留下可追溯的 GitHub 痕迹**。

- 仓库：<https://github.com/qtcy666/PaperCoffin>
- 默认分支：`main`（交付快照，冻结）
- 交付方式：**每人一条个人分支，分支即交付，不合并进 `main`**
- 贡献记录：commit、Issue、PR 中必须 `@` 到实际负责人

---

## 一、成员与职责目录

| 成员 | 职责 | 主目录 | 个人分支 | GitHub |
| --- | --- | --- | --- | --- |
| 赵知轩 | A · 核心程序与 BCI | `fearness detect v1/`、`A_核心代码/` | `赵知轩` | @BCIgodhttt |
| 郑瑞航 | B · 关卡与剧情 | `B_关卡内容/` | `郑瑞航` | @XingXiana123 |
| 吴宇桐 | C · 美术资产 | `C_美术资产/`、`场景美术/` | `吴宇桐` | @dianna0136 |
| 刘一鸣 | D · 文档 / 音频 / 集成 | `PaperCoffin/`、`D_文档与交付/`、`outputs/`、`docs/`、`tools/` | `刘一鸣` | @qtcy666 |

> 「GitHub」一列必须与本人账号一致；账号或成员变更时同步更新本表。四人均已绑定：@BCIgodhttt、@XingXiana123、@dianna0136、@qtcy666。
> 提交邮箱必须绑定到该 GitHub 账号，否则不会计入个人贡献图；绑定方法见
> [`docs/team-contribution.md`](docs/team-contribution.md)。

每个人的任务只提交到**自己名字的分支**。跨目录改动（例如改 Unity 场景同时改脚本）也提交在自己分支，
但必须在 Issue 里说明影响范围，并 `@` 受影响的成员确认，不要顺手改别人的目录。

---

## 二、首次配置（每人克隆后执行一次）

```bash
# 1. 身份必须是本人 GitHub 账号与已绑定邮箱
git config user.name  "你的名字"
git config user.email "你的GitHub邮箱"

# 2. 启用目录隔离与提交信息检查
git config core.hooksPath .githooks

# 3. 确认当前分支
git switch 你的名字
```

检查身份是否生效：

```bash
git config user.name
git config user.email
git log -1 --format='%an <%ae>'
```

> 共用电脑时尤其注意：**不要沿用别人的 git 身份提交**，否则贡献会记到别人头上。

---

## 三、分支模型

```
main                                  交付快照，冻结，不接收任务分支合并
├── 赵知轩    A · 核心程序交付分支
├── 郑瑞航    B · 关卡内容交付分支
├── 吴宇桐    C · 美术资产交付分支
└── 刘一鸣    D · 文档 / 音频 / 集成交付分支
```

规则：

1. **`main` 保持不动**：不直接 push 任务内容、不合并任务分支、不强推、不删除。
2. **一人一分支**：分支名固定为成员姓名（已存在），长期保留，不删除、不改名。
3. **各分支互不合并**：不把 A 的分支合进 B 的分支，也不把个人分支合进 `main`。
   需要对方的内容时，用 `git cherry-pick <commit>` 或直接复制文件，并在 Issue 中说明来源。
4. **只提交自己的目录**：仓库已启用 `.githooks/pre-commit` 目录隔离钩子，提交越界文件会被拒绝。
5. **命名**：个人分支就是姓名；临时试验可在本地建 `tmp/<拼音>-<主题>`，**不要推送到远端**。
6. **仓库治理是唯一例外**：`.github/`、根目录规范文件（README、CONTRIBUTING、CHANGELOG、LICENSE）、
   `docs/` 治理文档由集成者以 `chore(repo)` 提交到 `main`，并在提交信息中说明原因。

---

## 四、日常流程

```bash
# 1. 切到自己的分支并同步
git fetch origin
git switch 郑瑞航
git pull --rebase origin 郑瑞航

# 2. 只提交自己的改动
git status
git add B_关卡内容/ PaperCoffin/Assets/Scenes/Tianjing.unity
git diff --cached --stat         # 确认没有误加依赖/构建产物

# 3. 写清楚的提交信息（见第五节）
git commit -m "feat(关卡): 天井钥匙谜题与提示文本 @XingXiana123" -m "Refs #12"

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

## 五、提交信息规范

格式：

```
<type>(<scope>): <一句话中文摘要> @自己的GitHub用户名

<可选：为什么这么改 / 影响范围 / 验证方式>
Refs #<Issue 编号>
```

`type` 取值：

| type | 用途 |
| --- | --- |
| `feat` | 新功能、新关卡、新交互 |
| `fix` | 修复 bug |
| `docs` | 文档、PRD、说明 |
| `art` | 场景图、立绘、UI 素材 |
| `refactor` | 重构，不改变行为 |
| `test` | 测试脚本、自动化验收 |
| `build` | 构建、打包、依赖调整 |
| `chore` | 仓库治理、配置 |
| `deliver` | 交付归档 |

示例：

```
feat(交互): 交互点改为整件物品热区 @qtcy666

- 重写点击判定，按道具包围盒取最大热区
- 自测：9 房间全部可拾取；非 16:9 分辨率无偏移
Refs #18
```

**归属要求（评分相关）**：

- 提交者本人必须是 commit author（不要共用一台电脑的同一个 git 身份）。
- 协作完成的工作，在 commit body 或 PR 描述中 `@` 协作者；如有共同作者，追加：

  ```
  Co-authored-by: 吴宇桐 <dianna0136@users.noreply.github.com>
  ```

- Issue 的负责人、PR 的 reviewer 都要在页面上指派，不要只在群里说。
- `.githooks/commit-msg` 会检查第一行是否包含 `type(scope):` 与 `@用户名`；不符合会被拒绝。

---

## 六、Issue 与 PR

分支不合并，但 Issue 和 PR 仍然是**必须留下的协作记录**，也是课程评估贡献的主要依据。

### Issue（每个任务一张）

- 开工前先建 Issue，标题格式：`[W<周次>-<角色>] 任务名`，例如 `[W9-B] 天井机关联调`。
- 使用 `.github/ISSUE_TEMPLATE/` 中的模板（任务 / Bug）。
- 指派 Assignee，打标签：`A-程序` `B-关卡` `C-美术` `D-文档`，以及 `bug` `enhancement` `blocked`。
- 每周至少在自己负责的 Issue 下评论一次：**本周完成 / 下周计划 / 阻塞**。
- 任务完成时由负责人自己评论结论并 Close，不依赖 PR 自动关闭。

### Pull Request（评审用，不合并）

- 用途：让评审人看代码/资源、留 review 记录。**不是**用来把分支合进 `main` 的。
- 标题：`[W9-B] 天井机关联调`，来源为个人分支，目标分支填 `main`。
- 必须填写 `.github/PULL_REQUEST_TEMPLATE.md`，关联 Issue，并 `@` 评审人与协作者。
- 评审通过后：在 PR 里写明结论 → **Close pull request**（不要点 Merge）→ 分支保留。
- 评审不通过：直接在该 PR 继续改、继续 push，PR 会自动更新。
- 仓库设置里不要开启「合并后自动删除分支」。

### 标签建议

| 标签 | 用途 |
| --- | --- |
| `task` | 计划内的任务 |
| `bug` | 缺陷 |
| `enhancement` | 增强或优化 |
| `blocked` | 被依赖阻塞 |
| `A-程序` `B-关卡` `C-美术` `D-文档` | 归属模块 |
| `docs` | 纯文档改动 |

---

## 七、Unity 与资源规范

- **`.meta` 必须与资源成对提交**，否则队友拉取后会丢引用；CI 会检查。
- 场景/预制体冲突时，**不要强行覆盖**：先在 Issue 里说明，由该场景负责人合并，再让其他人同步。
- 大图、音频、字体等二进制资源不要重复提交多份；同一资源只保留一个权威路径。
- 构建产物（`.app`、`.exe`、`.zip`）统一放 GitHub Releases，不提交进仓库。
- 资源命名与目录遵循 `场景美术/03_规范与台账/`；新增目录先在 Issue 中说明。

---

## 八、禁止提交的内容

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

- 单个文件超过 **50 MB** 请走 GitHub Releases 或 Git LFS，不要直接 commit。
- 安装包统一发布到 Releases（参考已有的 `v2.0-fusion`）。
- 依赖库和构建产物即使只提交一次，也会永久留在 Git 历史里；发现误提交要立即说明并处理。

---

## 九、保密检查（上传前必做）

1. 课程/学校内部资料、企业提供的素材、未公开的测评数据，**未经书面许可不得上传**。
2. 含个人信息的内容（姓名、学号、联系方式、被试脑电数据）先脱敏。
3. `uploads/` 只保留可公开的原始资料；不确定的先问指导教师，再决定是否入库。
4. 私有仓库也不等于可以随意上传，评阅和协作期间仍按保密要求执行。
5. 一旦误传：立即在群里说明，删除文件并清理历史（需全组配合），不要只提交一个「删除」了事。
6. PR 模板中的保密检查项必须逐条勾选，评审人负责复核。

---

## 十、贡献记录与身份绑定

课程按 GitHub 记录统计贡献。请确保：

1. 本地 `git config user.email` 是**已绑定到本人 GitHub 账号**的邮箱（推荐使用
   `GitHub → Settings → Emails → Keep my email addresses private` 提供的
   `ID+用户名@users.noreply.github.com`）。
2. commit、Issue、PR、review 中使用 `@用户名`，不要只写中文姓名。
3. 所有任务都能在 Issue 中找到负责人和验收结论。
4. 参考 [`docs/team-contribution.md`](docs/team-contribution.md) 的映射表与每周证据要求。

> `.mailmap` 只能修正**本地** `git log` 的显示，不能让 GitHub 网页重新归属历史提交。
> 历史提交的归属说明见 [`outputs/文件归属台账.md`](outputs/文件归属台账.md)。

---

## 十一、常见问题

**push 被拒绝（non-fast-forward）**

说明远端有你在另一台机器推的提交，先拉后推：

```bash
git pull --rebase origin 你的名字
git push origin 你的名字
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

**提交信息被钩子拒绝**

按第五节的格式补上 `type(scope): 摘要 @用户名`；确需跳过时用 `git commit --no-verify`，
但不要用它绕过目录隔离或保密检查。

---

## 十二、参考

- 课程示例仓库：<https://github.com/gf199lin/bear-run>、<https://github.com/chenfanaichifan/binary-repair>
- 网页版操作（不需要命令行）：[`outputs/GitHub_Web_Guide.md`](outputs/GitHub_Web_Guide.md)
- 仓库设置清单：[`docs/github-settings.md`](docs/github-settings.md)
- 贡献记录：[`docs/team-contribution.md`](docs/team-contribution.md)
- 评审清单：[`docs/review-checklist.md`](docs/review-checklist.md)
- 发布流程：[`docs/release.md`](docs/release.md)
