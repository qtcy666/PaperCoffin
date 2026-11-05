# 历史重写后同步操作指南

**适用对象**：PaperCoffin 全体成员（赵知轩、郑瑞航、吴宇桐、刘一鸣）  
**版本**：2026-11-05  
**预计耗时**：每人 3–5 分钟  
**前置条件**：能正常 `git fetch` 本仓库（SSH 或 HTTPS 均可）

---

## 0. 一分钟版

在项目目录打开终端，执行：

```bash
git fetch origin --prune --tags --force
git show origin/chore/repo-standards:scripts/sync-after-rewrite.sh > /tmp/sync.sh
bash /tmp/sync.sh 你的分支名
```

把 `你的分支名` 换成 `赵知轩`、`吴宇桐`、`郑瑞航` 或 `刘一鸣`。  
出现 `工作区不干净` 时，先执行 `git stash push -u -m before-rewrite` 再重跑。

---

## 1. 发生了什么

2026-11-05 仓库做了一次**全量历史重写**，目的是把四个人用过的占位邮箱统一成真实身份：

| 原邮箱 | 问题 | 现在 |
| --- | --- | --- |
| `l@example.com` | 未绑定任何账号 | 刘一鸣 |
| `wyt@local` | 假域名 | 吴宇桐 |
| `wuyutong@example.com` | 假域名 | 吴宇桐 |
| `zhengruihang@papercoffin.local` | 假域名 | 郑瑞航 |

同时 `main` 新增了 `交付/` 目录，四个人的任务按人归档：

```text
交付/赵知轩/   16 个文件
交付/吴宇桐/   212 个文件
交付/刘一鸣/   381 个文件
交付/郑瑞航/   905 个文件
```

**没有改变的内容**：`PaperCoffin/` 主工程、每个人分支里的文件、Issue 与文档内容。  
**改变了的内容**：所有提交哈希、提交作者名与邮箱、`main` 的目录结构。

所以每个人本地的旧仓库必须重置一次，否则一 push 就会把重写结果覆盖回旧版本。

---

## 2. 开始前

### 2.1 确认位置

```bash
cd "<你的项目目录>"
git rev-parse --show-toplevel
```

输出应该是你的 PaperCoffin 仓库根目录。

### 2.2 检查未提交改动

```bash
git status --short
```

- 输出为空：可以直接继续。
- 有输出：先备份，二选一：

```bash
# 方式一：暂存（推荐，可恢复）
git stash push -u -m before-rewrite

# 方式二：整仓打包备份
git bundle create ../PaperCoffin-backup-$(date +%F).bundle --all
```

> 暂存后如果忘记恢复，用 `git stash list` 能找到。

### 2.3 不要做的事

- 不要在旧仓库上执行 `git push`。
- 不要重新 clone 到旧目录覆盖当前仓库（会丢本地配置和未推送分支）。
- 不要用 GitHub Desktop 的 “Pull” 强行拉取（历史已分叉，会报错或产生大量冲突）。

---

## 3. 分角色操作

### 3.1 通用：一键脚本

```bash
git fetch origin --prune --tags --force
git show origin/chore/repo-standards:scripts/sync-after-rewrite.sh > /tmp/sync.sh
bash /tmp/sync.sh <你的分支名>
```

脚本会依次：

1. 检查工作区是否干净；
2. 拉取重写后的历史（含标签）；
3. 把 `<你的分支名>` 重置到 `origin/<你的分支名>`；
4. 顺带把本地 `main`、`chore/repo-standards` 指到新历史；
5. 如果存在 `v3-unity6` worktree 且干净，一并重置到 `origin/郑瑞航`。

### 3.2 赵知轩

```bash
git fetch origin --prune --tags --force
git show origin/chore/repo-standards:scripts/sync-after-rewrite.sh > /tmp/sync.sh
bash /tmp/sync.sh 赵知轩
```

预期最后一行（脚本会自动跳过 `chore(钩子)` 提交）：

```text
8625137 赵知轩 <z15253173832@gmail.com> Add files via upload
```

### 3.3 吴宇桐

```bash
git fetch origin --prune --tags --force
git show origin/chore/repo-standards:scripts/sync-after-rewrite.sh > /tmp/sync.sh
bash /tmp/sync.sh 吴宇桐
```

预期最后一行：

```text
3ba67e1 吴宇桐 <dianna0136@users.noreply.github.com> 第3批：瞳眼闭眼态统一为眼睑合拢...
```

### 3.4 郑瑞航

```bash
git fetch origin --prune --tags --force
git show origin/chore/repo-standards:scripts/sync-after-rewrite.sh > /tmp/sync.sh
bash /tmp/sync.sh 郑瑞航
```

预期最后一行：

```text
c664898 郑瑞航 <3490216203@qq.com> W4-B：初版《纸灵》游戏工程与配套文档上传
```

如果 `v3-unity6` 有未提交改动，脚本会跳过并提示，先备份再手动执行：

```bash
git -C v3-unity6 stash push -u -m before-rewrite
git -C v3-unity6 reset --hard origin/郑瑞航
```

### 3.5 刘一鸣

本机已完成，无需操作。核对用：

```bash
git log -1 --format='%h %an <%ae> %s' main
# 6891515 qtcy666 <qtcy666@users.noreply.github.com> docs: 增加交付目录索引
```

---

## 4. 邮箱绑定（必须做）

提交能不能显示成你本人，取决于**提交邮箱是否在你的 GitHub 账号里**。这一步只能本人操作。

### 4.1 每个人的邮箱

| 成员 | 提交邮箱 | 账号 |
| --- | --- | --- |
| 刘一鸣 | `qtcy666@users.noreply.github.com` | @qtcy666 |
| 赵知轩 | `z15253173832@gmail.com` | @BCIgodhttt |
| 吴宇桐 | `cvbnm098@qq.com`、`dianna0136@users.noreply.github.com` | @dianna |
| 郑瑞航 | `3490216203@qq.com` | @XingXiana123 |

### 4.2 检查

1. 打开仓库 Commits 页面；
2. 看每条提交左侧：有头像和用户名 = 已关联；灰色默认头像 = 没关联；
3. 或直接进 **Settings → Emails** 看列表。

### 4.3 没绑定怎么办

Settings → Emails → **Add email address**，填入上表中的邮箱，收验证码并确认。  
添加成功后，**旧提交会自动关联到账号**，不需要再改历史。

### 4.4 本地以后提交

```bash
git config user.name "真实姓名"
git config user.email "<上表中的邮箱>"
git config user.useConfigOnly true
```

`useConfigOnly` 的作用：缺少配置时直接报错，不会偷偷退回 `l@example.com` 之类的占位身份。

---

## 5. 验证清单

每个人同步后逐项确认：

- [ ] `git log -1` 的哈希与第 3 节预期一致
- [ ] `git log -1 --format='%an <%ae>'` 显示本人
- [ ] `git status` 与同步前一致（暂存的改动已恢复）
- [ ] `ls 交付` 能看到四个目录
- [ ] `git log --oneline -- 交付/<姓名>` 能看到自己的提交
- [ ] Unity 2022.3 打开 `PaperCoffin/` 正常（郑瑞航另用 Unity 6 打开 `交付/郑瑞航/B_关卡内容/`）
- [ ] GitHub Commits 页面显示本人头像
- [ ] 个人主页贡献图在 24 小时内出现新记录

---

## 6. 常见问题

**Q1：脚本提示“工作区不干净”**

```bash
git stash push -u -m before-rewrite
bash /tmp/sync.sh <分支名>
git stash pop
```

`git stash pop` 有冲突时，按提示解决；解决不了就先把冲突文件另存，再执行 `git checkout -- <文件>` 后手工合并。

**Q2：`git switch` 报 “Your local changes would be overwritten”**

说明还有未暂存改动，先 `git stash push -u`，切换后再 `git stash pop`。

**Q3：GitHub Desktop 显示 “diverged / 1 ahead, 30 behind”**

正常，因为历史被重写。不要点 Pull/Merge，直接在终端执行第 3 节命令；或 Desktop 里 **Repository → Discard changes** 后重新拉取。

**Q4：push 被拒绝（non-fast-forward）**

说明本地还是旧历史。执行 `git fetch origin` + `git reset --hard origin/<分支>`，**不要** `git push --force` 旧历史。

**Q5：找不到 `scripts/sync-after-rewrite.sh`**

先执行 `git fetch origin --prune`，脚本在 `chore/repo-standards` 分支上，用 `git show origin/chore/repo-standards:scripts/sync-after-rewrite.sh` 读取。

**Q6：`v3-unity6` 报错或目录被占用**

```bash
git worktree list
git -C v3-unity6 status
```

确认没有未提交改动后再 `reset --hard origin/郑瑞航`。

**Q7：邮箱添加失败**

- QQ 邮箱要先去 QQ 邮箱设置里开启 SMTP/接收 GitHub 验证邮件；
- 公司/学校邮箱可能拦截验证信；
- 实在加不上，联系刘一鸣改用 noreply 地址重新归档。

**Q8：贡献图没有马上变化**

GitHub 有延迟，通常 24 小时内回填；只统计 `main`，分支提交不算。

---

## 7. 禁止事项

1. 禁止从任何旧克隆执行 `git push`。
2. 禁止 `git push --force` 到 `main`（除非刘一鸣确认）。
3. 禁止删除 `交付/` 下的目录。
4. 禁止把 `v3-unity6/` 提交进仓库（已在忽略规则里）。
5. 禁止再用 `@example.com`、`@local` 之类的占位邮箱提交。

---

## 8. 出问题时

把以下三项发给刘一鸣：

```bash
git status --short
git log -1 --format='%h %an <%ae> %s'
git remote -v
```

以及完整报错截图。旧历史有 bundle 备份，可以恢复。

---

## 附录 A：手工命令（不用脚本）

### 赵知轩

```bash
git fetch origin --prune --tags --force
git switch -C 赵知轩 origin/赵知轩
```

### 吴宇桐

```bash
git fetch origin --prune --tags --force
git switch -C 吴宇桐 origin/吴宇桐
```

### 郑瑞航

```bash
git fetch origin --prune --tags --force
git switch -C 郑瑞航 origin/郑瑞航
git -C v3-unity6 reset --hard origin/郑瑞航
```

### 刘一鸣

```bash
git fetch origin --prune --tags --force
git switch -C main origin/main
git switch -C 刘一鸣 origin/刘一鸣
```

## 附录 B：新哈希对照

| 引用 | 重写前 | 重写后 |
| --- | --- | --- |
| `main` | `13e71fc` | `6891515` |
| `刘一鸣` | `f50fe44` | `f178987` |
| `吴宇桐` | `a3fefd0` | `3ba67e1` |
| `赵知轩` | `e685cd2` | `3837fd0` |
| `郑瑞航` | `dc5ca33` | `c664898` |
| `v2.0-fusion` | `ae810a3` | `a110f93` |

`chore/repo-standards` 会继续更新，以远端为准。

> 赵知轩、刘一鸣分支各多一条 `chore(钩子)` 提交（修正目录白名单），分支头分别是 `3837fd0`、`f178987`；作品提交仍是 `8625137`、`f66f063`。
