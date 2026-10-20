# 《纸灵》项目 GitHub 使用指南（完整版）

| | |
| --- | --- |
| 适用项目 | Paper Coffin（《纸灵》）四人课程团队 |
| 文档版本 | 1.0 |
| 仓库地址 | https://github.com/qtcy666/PaperCoffin（私有） |
| 当前状态 | 仓库已建好、SSH 已配置、已有 3 次提交 |
| 使用人群 | 队长（成员 A）与队友（B/C/D） |

> 本指南把"建仓库 → 邀请队友 → 队友接入 → 日常协作 → 集成点合流"全流程写在一份里，按角色看对应章节即可。

---

## 一、快速导航（按角色看）

| 角色 | 要看 |
| --- | --- |
| 队长（成员 A） | 第 2 章（邀请队友）、第 4 章（日常）、第 5 章（合流） |
| 队友（成员 B/C/D） | 第 3 章（接入）、第 4 章（日常） |
| 所有人 | 第 6 章（每周节奏）、第 7 章（常见问题） |

---

## 二、队长：邀请队友（还没做的做这个）

**注意： 不要点"创建一个组织"横幅**——那是 GitHub 广告，我们用的是仓库自带协作者功能，免费且够用。

1. 打开仓库页面 → 点页面顶部标签栏最右边的 **「设置」**（英文 Settings）
2. 左侧菜单往下找 **「协作者」**（英文 Collaborators）
3. 页面中部 **「添加人员」** 输入框：
   - 输入队友的 GitHub 用户名（或注册邮箱）
   - 权限选 **「写」/ Write**
   - 点 **「添加到本仓库」** 绿色按钮
4. 重复 3 次（B、C、D 各一人）
5. 若提示重新验证密码/二次验证：照做（GitHub 安全机制）

**邀请发出后**：把第 3 章内容（或《队友接入流程》文档）发群，让队友点邮件里 **Accept invitation** 接受。

---

## 三、队友：从零接入（一次性，15-20 分钟）

### 第 0 步：接受邀请
- 有 GitHub 账号：点邀请邮件里的 **Accept invitation**
- 没有账号：先到 github.com 注册（免费），再点邮件链接

### 第 1 步：装 Git
- **macOS**：终端输入 `git --version`，提示未找到则运行 `xcode-select --install`
- **Windows**：安装 [Git for Windows](https://git-scm.com/download/win)，之后用 **Git Bash**

### 第 2 步：生成 SSH 密钥（把电脑"认领"给 GitHub）
```bash
ssh-keygen -t ed25519 -C "papercoffin"
cat ~/.ssh/id_ed25519.pub   # 复制输出的整行公钥
```

### 第 3 步：把公钥贴到自己账号
打开 [github.com/settings/ssh/new](https://github.com/settings/ssh/new)：
- Title：`PaperCoffin`
- Key：粘贴第 2 步复制的公钥
- 点 **Add SSH key**

### 第 4 步：克隆仓库
```bash
cd ~/Desktop
git clone git@github.com:qtcy666/PaperCoffin.git
cd PaperCoffin
```

### 第 5 步：设置身份（只一次）
```bash
git config user.name "你的名字"
git config user.email "你的邮箱"
```

---

## 四、日常协作（所有人，每天）

**每天收工前，在 `PaperCoffin` 文件夹里执行：**

```bash
git add .
git commit -m "W2-B：完成钥匙谜题"    # 提交信息写人话：周-成员-内容
git pull --rebase                      # 先拉别人的更新，防止覆盖
git push                               # 推上云端
```

| 规则 | 说明 |
| --- | --- |
| 频率 | 每天收工前 push；**每周五 09:00 前必须 push**（联检用最新版） |
| 提交信息 | `W2-B：完成钥匙谜题` 这种格式 |
| 每天早上 | `git pull` 先看别人改了什么 |

**减少冲突：每人只管自己的文件**

| 成员 | 只管 |
| --- | --- |
| 成员 A | Scripts / 核心代码 |
| 成员 B | Scenes / 关卡配置 |
| 成员 C | Assets / Art / 贴图 |
| 成员 D | docs / 文档 / 数据 |

---

## 五、集成点合流（把大家的活合到一起）

### 方案 A：全用 main（最简单，4 人够用）
所有人都在 `main` 干活，靠"每天 pull + 提交前 pull --rebase"避免冲突。

### 方案 B：每人一个分支（推荐，更稳）
```bash
git checkout -b dev_B        # 建自己的分支
git push origin dev_B        # 推自己的分支
```
集成点时合并到 main：
```bash
git checkout main
git merge dev_B
git push
```
或在 GitHub 网页点 **Compare & pull request → Merge**（更直观）。

### 冲突处理
两人同时改同一文件时：
1. 打开文件找 `<<<<<<<` 标记
2. 双方一起看，保留该留的，删掉标记符号
3. `git add .` → `git commit -m "解决冲突"` → `git push`

---

## 六、团队每周节奏

| 时间 | 动作 |
| --- | --- |
| 每天收工 | add + commit + push |
| 每天早上 | git pull |
| 每周五 09:00 | 所有人 push 到 main → 联检演示 |
| 集成点前 2 天 | 合并测试，提前解决冲突 |

---

## 七、常见问题速查

| 问题 | 解决办法 |
| --- | --- |
| `Permission denied (publickey)` | 公钥没贴对：重做"生成密钥 + 贴公钥"两步 |
| `git push` 被拒绝 | 先 `git pull --rebase` 再 `git push` |
| 忘了改什么 | `git status` |
| 提交信息写错 | `git commit --amend -m "新信息"`（未 push 时） |
| 误删文件 | `git checkout -- <文件名>` |
| 不认识命令 | 截图发群，队长帮忙 |

---

## 八、仓库当前内容（3 次提交）

| 提交 | 内容 |
| --- | --- |
| `23184ff` | 项目文档与交付物首次入库（33 个文件） |
| `e6d3f40` | 团队 Git 协作指南 |
| `8f09c1e` | 队友自助接入 Git 流程指南 |

---

*本文档与《四人任务看板》《成员具体流程》《执行方案 v3》配套使用；仓库已就绪，开工吧。*
