# 《纸灵》团队 Git 协作指南

| | |
| --- | --- |
| 适用项目 | Paper Coffin（《纸灵》）四人课程团队 |
| 文档版本 | 1.0 |
| 配套文档 | 四人任务看板、成员具体流程、执行方案 v3 |
| 使用人群 | 成员 A-D（A=赵知轩，B=郑瑞航，C=吴宇桐，D=刘一鸣；无 Git 经验也可上手） |

---

## 一、共享仓库是什么

把**团队 4 台电脑的项目代码放在一个"云端公共文件夹"**里，谁改了都能同步。
推荐平台：**GitHub**（国际主流）或 **Gitee 码云**（国内，速度快，无需翻墙）。

仓库里放什么：

| 内容 | 说明 |
| --- | --- |
| Unity 工程 | Scripts、Scenes、贴图等（将来建了工程后加入） |
| docs 文档 | 设计文档、任务看板、周报、测试数据 |
| outputs 交付物 | 已交付的 md / pdf |

---

## 二、建仓库 + 拉人（一次性操作）

由**成员 A（赵知轩，程序）**执行：

1. 在 GitHub / Gitee 注册账号 → 点 **New repository**
2. 仓库名 `PaperCoffin`，**选 Private（私有）**，初始化时选 Unity 的 `.gitignore` 模板（若建文档仓库则选空模板，按下方示例补 .gitignore）
3. 进入仓库 → **Settings → Collaborators** → 把 B、C、D 的账号加为协作者
4. 各成员电脑安装 Git：
   - macOS：自带（`git --version` 可查）
   - Windows：装 [Git for Windows](https://git-scm.com/download/win)
5. 各人把仓库克隆到本地：
   ```bash
   git clone https://github.com/<团队账号>/PaperCoffin.git
   ```

**首次配置身份（每人一次）**：
```bash
git config user.name "你的名字"
git config user.email "你的邮箱"
```

---

## 三、日常入库（每天的动作）

**入库 = 把今天的成果同步到云端**：

```bash
git add .                                  # ① 把改动装进"待提交"区
git commit -m "W2-B：完成钥匙谜题，场景一可玩"  # ② 打标签：这次干了啥
git pull --rebase                          # ③ 先拉别人的更新（防覆盖）
git push                                   # ④ 推上云端
```

规则：

| 规则 | 说明 |
| --- | --- |
| 频率 | **每天收工前 push 一次**；每周五 09:00 前必须 push（联检用最新版） |
| 提交信息写人话 | 例：`W2-B：钥匙谜题完成`、`W3-C：走廊贴图两轮迭代` |
| 提交前先 pull | 防止 push 被拒 / 产生多余冲突 |

---

## 四、集成点合流（把大家的活合到一起）

### 方案 A：全用 main 主干（最简单，4 人小项目够用）
所有人都在 `main` 干活，靠"每天 pull + 提交前 pull --rebase"避免冲突。周五联检时 push 后即为最新版。

### 方案 B：每人一个分支（推荐，更稳）

```bash
git checkout -b dev_B        # 成员 B 建自己的分支
# ... 干活、提交（同上三步）...
git push origin dev_B         # 推自己的分支
```

**合并到 main（集成点时）**：

- 命令行方式：
  ```bash
  git checkout main
  git merge dev_B
  git push
  ```
- 网页方式（更直观）：GitHub 仓库页点 **Compare & pull request** → 创建 PR → 点 **Merge** 合并。

### 冲突怎么办

两人同时改了同一文件时会出现冲突：

1. 打开提示的文件，看到 `<<<<<<<` 与 `=======` 标记
2. **双方一起看**，保留该留的，删掉标记符号
3. 执行：
   ```bash
   git add .
   git commit -m "解决 W4 场景合并冲突"
   git push
   ```

**减少冲突的技巧**：

| 成员 | 只管自己的文件 |
| --- | --- |
| 成员 A（赵知轩） | Scripts / 核心代码 |
| 成员 B | Scenes / 关卡配置 |
| 成员 C | Assets / Art / 贴图 |
| 成员 D | docs / 文档 / 数据 |
| 公共 | 同一天改同一文件时先打招呼 |

---

## 五、团队建议节奏

| 时间 | 动作 |
| --- | --- |
| 每天收工 | add + commit + push（写清干了啥） |
| 每天早上 | `git pull`（先看别人动了什么） |
| 每周五 09:00 | 所有人 push 到 main → 联检 |
| 集成点前 2 天 | 合并测试，提前解决冲突 |

---

## 六、常见问题速查

| 问题 | 解决办法 |
| --- | --- |
| `git push` 被拒绝 | 先 `git pull --rebase` 再 `git push` |
| 忘了改哪个文件 | `git status` 查看红色/绿色文件列表 |
| 提交信息写错了 | `git commit --amend -m "新信息"`（仅未 push 时用） |
| 误删文件 | `git checkout -- <文件名>` 恢复 |
| 想撤销某个提交 | `git reset --soft HEAD~1`（仅未 push 时用） |

---

*本文档供团队日常协作使用；远程仓库建立后，把本仓库 push 到云端即可开始四人协作。*
