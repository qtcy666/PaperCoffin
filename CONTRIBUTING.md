# 协作规范 · CONTRIBUTING

《纸灵》PaperCoffin 的**所有**代码、美术、文档与交付物都通过 GitHub 协作。
本文件是团队唯一的协作约定；课程评分依据 GitHub 贡献记录（commit / PR / Issue / review），
因此**每一次有效工作都必须留下可追溯的 GitHub 痕迹**。

- 仓库：<https://github.com/qtcy666/PaperCoffin>
- 主分支：`main`（受保护，禁止直接 push）
- 快速上手：读完第三节「五步流程」即可开始提交

---

## 一、成员与职责目录

| 成员 | 职责 | 主目录 | 个人集成分支 | GitHub 账号 |
| --- | --- | --- | --- | --- |
| 赵知轩 | A · 核心程序 | `A_核心代码/`、`PaperCoffin/Assets/Scripts/` | `赵知轩` | 待补充 |
| 郑瑞航 | B · 关卡内容 | `B_关卡内容/`、`PaperCoffin/Assets/Scenes/` | `郑瑞航` | 待补充 |
| 吴宇桐 | C · 美术资产 | `C_美术资产/`、`场景美术/` | `吴宇桐` | 待补充 |
| 刘一鸣 | D · 文档 / 音频 / 集成 | `D_文档与交付/`、`outputs/`、`docs/` | `刘一鸣` | 待补充 |

> 「GitHub 账号」一列请各成员自行补齐自己的 `@用户名`，后续 PR、Issue、commit 中统一使用该用户名。

跨目录改动（例如改 Unity 场景同时改脚本）请走**任务分支 + PR 评审**，不要直接推个人分支。

---

## 二、分支模型

```
main                     稳定可交付版本，只接受 PR 合并
├── 赵知轩 / 郑瑞航 / 吴宇桐 / 刘一鸣   个人集成分支（已有，长期存在）
└── feat/<拼音>-<主题>                 任务分支（短期，用完即删）
    fix/<拼音>-<问题>
    docs/<主题>
```

规则：

1. **`main` 不动手**：任何人不得直接 `git push origin main`，也不得强推、删除该分支。
   合并只能通过 Pull Request 完成。
2. **个人集成分支**：日常小改动直接提交到自己名字的分支。
   仓库已启用 `.githooks/pre-commit` 目录隔离钩子，提交越界文件会被拒绝：

   ```bash
   git config core.hooksPath .githooks     # 每人克隆后执行一次
   ```

3. **任务分支**：跨目录、跨成员或需要评审的改动，从最新的 `main` 拉出：

   ```bash
   git fetch origin
   git switch -c feat/zhengruihang-tianjing-puzzle origin/main
   ```

4. **命名**：全小写英文 + 连字符，例如 `feat/wuyutong-corridor-art`、`fix/liuyiming-audio-loop`。
5. **生命周期**：合并后立即删除任务分支；个人分支保留，每周至少向 `main` 提一次 PR，避免长期分叉。

---

## 三、五步流程（每人每天）

```bash
# 1. 同步远端
git fetch origin
git switch 郑瑞航                 # 切到自己的分支
git rebase origin/main           # 主干有新提交时变基（冲突见第九节）

# 2. 只提交自己的改动
git status
git add B_关卡内容/ PaperCoffin/Assets/Scenes/Tianjing.unity
git diff --cached --stat         # 确认没有误加依赖/构建产物

# 3. 写清楚的提交信息（见第四节）
git commit -m "feat(关卡): 天井钥匙谜题与提示文本 @zhengruihang"

# 4. 推送
git push origin 郑瑞航

# 5. 开 PR：GitHub 页面会提示 Compare & pull request，按模板填写后请求评审
```

> 课程要求「每周有产出」：即使只写文档，也应提交并开 PR，不要攒到最后一周。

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

### Issue

- 每个任务开工前先建 Issue，标题格式：`[W<周次>-<角色>] 任务名`，例如 `[W8-B] 天井机关联调`。
- 使用 `.github/ISSUE_TEMPLATE/` 中的模板（任务 / Bug）。
- 指派 Assignee，打标签：`A-程序` `B-关卡` `C-美术` `D-文档`，以及 `bug` `enhancement` `blocked`。
- 完成后在 PR 描述里写 `Closes #12`，合并时自动关闭。

### Pull Request

- 标题与 commit 同级清晰：`[W8-B] 天井机关联调`。
- 目标分支默认 `main`；个人分支之间不要互开 PR 做「搬运」。
- 必须填写 `.github/PULL_REQUEST_TEMPLATE.md` 的检查清单。
- 至少 1 名其他成员 Approve 才能合并；作者不能自审自合。
- 合并方式：
  - 个人集成分支 → **Rebase and merge**（保留每个成员的真实 commit 归属）
  - 任务分支 → **Squash and merge**（一条 commit 对应一个任务）
- 合并后删除任务分支。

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

## 八、仓库保护设置（管理员一次性完成）

GitHub → Settings → Branches → Add branch protection rule：

- Branch name pattern：`main`
- 勾选：Require a pull request before merging（至少 1 个 approval）
- 勾选：Dismiss stale pull request approvals
- 勾选：Require conversation resolution before merging
- 勾选：Do not allow bypassing the above settings
- 取消：Allow force pushes / Allow deletions

等价命令（需本机已 `gh auth login`）：

```bash
gh api -X PUT repos/qtcy666/PaperCoffin/branches/main/protection \
  -F required_pull_request_reviews.required_approving_review_count=1 \
  -F enforce_admins=true \
  -F allow_force_pushes=false \
  -F allow_deletions=false
```

---

## 九、常见问题

**push 被拒绝（non-fast-forward）**

```bash
git fetch origin
git rebase origin/main
git push origin <你的分支>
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

**提交到了错误的分支**

```bash
git switch -c feat/xxx      # 先保住提交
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
