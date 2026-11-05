# 重写后同步指南（2026-11-05）

仓库已在 2026-11-05 完成全量历史重写：作者统一、假邮箱清除、`main` 新增 `交付/` 目录。
**旧的提交哈希全部失效**，所有人必须把本地分支重置到新历史，不能再用旧提交推送。

## 一、一键脚本

```bash
git fetch origin --prune --tags --force
git show origin/chore/repo-standards:scripts/sync-after-rewrite.sh > /tmp/sync.sh
bash /tmp/sync.sh 你的分支名
```

脚本会：

1. 检查工作区是否干净（不干净会提示先 `git stash`）；
2. 拉取重写后的历史；
3. 把你的本地分支重置到 `origin/<你的分支>`；
4. 如果存在 `v3-unity6` worktree，一并重置到 `origin/郑瑞航`。

## 二、手工命令

有未提交改动时，先执行：

```bash
git stash push -u -m before-rewrite
```

### 赵知轩

```bash
git fetch origin --prune --tags --force
git switch -C 赵知轩 origin/赵知轩
```

### 郑瑞航

```bash
git fetch origin --prune --tags --force
git switch -C 郑瑞航 origin/郑瑞航
git -C v3-unity6 fetch origin --prune
git -C v3-unity6 reset --hard origin/郑瑞航
```

### 吴宇桐

```bash
git fetch origin --prune --tags --force
git switch -C 吴宇桐 origin/吴宇桐
```

### 刘一鸣

```bash
git fetch origin --prune --tags --force
git switch -C main origin/main
git switch -C 刘一鸣 origin/刘一鸣
```

## 三、身份与邮箱

重写后的作者身份：

| 成员 | 提交邮箱 | GitHub 账号 |
| --- | --- | --- |
| 刘一鸣 | `qtcy666@users.noreply.github.com` | @qtcy666 |
| 赵知轩 | `z15253173832@gmail.com` | @BCIgodhttt |
| 吴宇桐 | `cvbnm098@qq.com` / `dianna0136@users.noreply.github.com` | @dianna |
| 郑瑞航 | `3490216203@qq.com` | @XingXiana123 |

每个人去 GitHub → Settings → Emails 确认自己的邮箱在列表里。
如果不在，**添加并验证即可**，GitHub 会把旧提交自动关联到账号，不需要再改历史。

本地后续提交使用：

```bash
git config user.name "真实姓名"
git config user.email "<上表中的邮箱>"
git config user.useConfigOnly true
```

## 四、新哈希

| 引用 | 重写后 |
| --- | --- |
| `main` | `6891515` |
| `刘一鸣` | `f66f063` |
| `吴宇桐` | `3ba67e1` |
| `赵知轩` | `8625137` |
| `郑瑞航` | `c664898` |
| `chore/repo-standards` | `a9f34a3` |
| `v2.0-fusion` | `a110f93` |

## 五、注意

- **旧克隆不能再 push**，否则会把重写结果覆盖回旧版本。
- PR #2 的提交链接指向已不存在的哈希，页面可能显示异常，以 `main` 为准。
- 贡献图会在推送后 24 小时内逐步回填。
- 主工程 `PaperCoffin/` 没有被改动，四个人的内容在 `交付/<姓名>/` 下。
