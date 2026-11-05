# 期末归档方案：分支 → `main` 的 `交付/` 目录

> 状态：**已于 2026-11-05 执行**（作者重写 + 四条分支归档到 `交付/`），本文保留作参考。
> 执行后的哈希与同步方法见 `docs/GitHub仓库整理说明.md` 第〇节。
> 原则：只在 `main` 上追加一个 `交付/` 目录，不修改 `PaperCoffin/` 本体，不删除任何分支。

## 一、目标与非目标

**目标**

1. 四位成员的分支内容在 `main` 的 `交付/<姓名>/` 下一眼可见，作为最终交付总入口。
2. 分支上的提交成为 `main` 的历史祖先，作者的 commit 记录不再只停留在分支里。
3. 归档动作本身可追溯：一条合并提交对应一位成员，出问题能单独回退。

**非目标**

- 不把四个人的内容拼成一个可运行游戏。`郑瑞航` 的关卡工程是 Unity `6000.6.6f1`，与主工程 `2022.3.62f3c1` 不能合并成一个项目。
- 不删除、不改名任何成员分支。
- 不修改 `PaperCoffin/` 下的工程文件与 `ProjectSettings`。

## 二、为什么不能直接复制文件

| 做法 | `main` 上的作者 | 分支历史 | 结论 |
| --- | --- | --- | --- |
| `cp` 文件到 `交付/` 再提交一次 | 全部变成提交人 | 丢失 | 贡献归零，禁止 |
| `git merge` 分支后把内容落到子目录 | 保留原作者 | 成为 `main` 祖先 | 采用 |

`git merge -s ours --no-commit` 只建立合并关系、不动工作区；随后把文件放进 `交付/` 前缀再提交，得到的是一条双亲提交：
第一个父是原 `main`，第二个父是该成员分支。分支提交因此进入 `main` 的可达历史。

> 该机制已在本机用一个临时仓库验证：合并提交为双亲，分支提交仍在图中，文件落在前缀目录下。

## 三、目录结构

```text
交付/
├── 赵知轩/      A · 脑机检测与核心程序
├── 郑瑞航/      B · 关卡内容（Unity 6000 独立工程）
├── 吴宇桐/      C · 美术资产
└── 刘一鸣/      D · 文档、音频、剧情与集成
```

约定：

- 每位成员一个文件夹，**只放该分支相对 `main` 的独有内容**，不复制整个仓库。
- 原本位于 `PaperCoffin/Assets/...` 的产出，归档时保留相对路径，例如
  `交付/刘一鸣/PaperCoffin/Assets/Resources/Audio/...`，方便对照原工程。
- `郑瑞航` 的工程必须保持 `Assets/` + `ProjectSettings/` 的完整结构，子目录本身就是 Unity 工程根，用 Unity 6 单独打开。
- 排除项：`__pycache__/`、`*.pyc`、`*.log`、`*.joblib`、`*.npz`、`outputs/_work/`。
- 大于 20MB 的打包件（例如 `吴宇桐` 的 44MB 终稿 zip）建议**不进 `main`**，在 `交付/吴宇桐/README.md` 里链接到分支，避免所有人克隆体积变大。

## 四、执行前检查（缺一不可）

```bash
# 1. 全员已停止推送，四条分支都是最新
git fetch origin --prune
for b in 赵知轩 郑瑞航 吴宇桐 刘一鸣; do
  printf '%s ' "$b"; git log -1 --format='%h %ad %s' --date=short "origin/$b"
done

# 2. 工作区干净（有未提交改动就先提交或 stash）
git status --short

# 3. 不在 v3-unity6 worktree 里执行
#    该目录的本地分支跟踪 origin/郑瑞航，push 会误推
git worktree list

# 4. 全量备份
git bundle create "../PaperCoffin-$(date +%F)-before-archive.bundle" --all

# 5. 记录当前 main，回滚用
git rev-parse origin/main | tee ../main-before-archive.txt

# 6. 确认 交付/ 尚不存在
git ls-tree --name-only origin/main | grep '^交付$' || echo "OK: 交付/ 不存在"
```

## 五、方案 A：不重写历史（默认执行）

适用：老师按仓库内容与 Issue 评审，不要求贡献图完全归属。
结果：四条分支的提交进入 `main` 历史，作者保持原样；旧的 26 条 `l` 提交仍显示 `l`。

### 5.1 逐条分支归档

以 `刘一鸣` 为例，其余三条把姓名替换后重复。

```bash
git switch main
git pull --ff-only

# 建立合并关系，不动工作区
git merge --no-ff --no-commit -s ours origin/刘一鸣

# 先看要归档哪些文件，确认没有垃圾
git diff --name-only origin/main...origin/刘一鸣 | sed -n '1,40p'
git diff --name-only origin/main...origin/刘一鸣 | wc -l

# 只导出该分支存在、且不在 main 的独有文件
mkdir -p 交付/刘一鸣
git diff --name-only -z origin/main...origin/刘一鸣 |
while IFS= read -r -d '' p; do
  case "$p" in
    */__pycache__/*|*.pyc|*.log|*.joblib|*.npz) continue ;;
  esac
  git cat-file -e "origin/刘一鸣:$p" 2>/dev/null || continue   # 跳过在分支上删除的文件
  mkdir -p "交付/刘一鸣/$(dirname "$p")"
  git show "origin/刘一鸣:$p" > "交付/刘一鸣/$p"
done
git add 交付/刘一鸣

# 提交（此时是双亲合并提交）
git commit -m "deliver: 归档 刘一鸣 分支到 交付/刘一鸣/"

# 核对：两个父提交、文件数
git log -1 --format='%h %p%n%an <%ae>%n%s'
git show --stat --oneline HEAD | tail -3
```

**放弃本次归档**（提交前）：

```bash
git merge --abort
git reset --hard origin/main
```

### 5.2 四条分支的顺序

建议按「内容最少 → 最多」：`赵知轩` → `吴宇桐` → `刘一鸣` → `郑瑞航`。
`郑瑞航` 的工程文件最多（905 个），放最后，出问题只影响最后一条提交。

### 5.3 推送

```bash
git push origin main          # 普通推送，不要 force
```

推送后 `main` 上会多出 4 条合并提交；`git log --first-parent` 仍然是一条直线。

## 六、方案 B：先重写作者再归档

适用：必须让 26 条旧提交在 GitHub 上显示为 `@qtcy666`。
代价：全部哈希变化、所有分支 force push、全员重新同步、旧链接失效。**必须全员同意。**

顺序不能反：先重写，再按方案 A 归档；否则合并进 `main` 的还是旧作者。

```bash
# 0. 备份（同第四节第 4 步）

# 1. 安装 filter-repo（未安装时）
python3 -m pip install --user git-filter-repo

# 2. 镜像克隆，在副本里重写，不动工作仓库
git clone --mirror git@github.com:qtcy666/PaperCoffin.git ../PaperCoffin-rewrite.git
cd ../PaperCoffin-rewrite.git

# 3. 用根目录的 .mailmap 统一作者
git filter-repo --mailmap ../项目制课程-脑机小游戏/.mailmap --force

# 4. 强制推送全部引用
git push --force --all origin
git push --force --tags origin
```

重写后全员执行（**不要重新 clone**，保留本地未推送内容要先导出）：

```bash
git fetch origin --prune
git switch -C main origin/main
git switch -C 刘一鸣 origin/刘一鸣     # 各自替换成自己的分支
git reset --hard origin/<自己的分支>
```

注意：`v3-unity6` worktree 的分支跟踪会失效，需要重新 `git branch --set-upstream-to`。

## 七、验收清单

- [ ] `git log --first-parent --oneline -6` 显示 4 条 `deliver:` 合并提交
- [ ] `git log --graph --oneline -20` 能看到各分支汇入
- [ ] `git ls-tree -d --name-only HEAD 交付` 列出四个姓名
- [ ] 每个 `交付/<姓名>/` 的文件数与预期一致，无 `__pycache__`、`*.log`、`*.joblib`
- [ ] `PaperCoffin/ProjectSettings/ProjectVersion.txt` 仍为 `2022.3.62f3c1`
- [ ] 主工程用 Unity `2022.3.62f3c1` 能打开、能进 Play
- [ ] `交付/郑瑞航/B_关卡内容/` 用 Unity `6000.6.6f1` 能打开
- [ ] `.github/workflows/repo-check.yml` 通过（无 >50MB 文件、无凭据）
- [ ] `git status` 干净；`git rev-parse HEAD` 已记录
- [ ] 贡献图在推送后 24 小时内核对（GitHub 有延迟）

## 八、回滚

| 阶段 | 操作 |
| --- | --- |
| 合并未提交 | `git merge --abort` |
| 已提交未推送 | `git reset --hard <main-before-archive.txt 里的 hash>` |
| 已推送 | `git revert -m 1 <merge-hash>`（保留历史，贡献不丢） |
| 彻底恢复 | 用第四节的 bundle：`git clone <bundle> recovered` |

## 九、时间与分工

| 时间 | 事项 | 负责人 |
| --- | --- | --- |
| 结课前 3 天 | 发通知：停止推送、各自确认分支最新 | 刘一鸣 |
| 结课前 1 天 | 跑第四节检查、生成 bundle 备份 | 刘一鸣 |
| 结课当天 | 方案 A 归档四条分支 → 验收 → push | 刘一鸣 |
| 当天 | 群内通知：`main` 已归档，分支保持不动 | 刘一鸣 |
| 次日 | 核对贡献图、发 Release、更新 README 的交付入口 | 刘一鸣 |

## 十、常见问题

**合并后主工程会不会坏？**
不会。归档只写 `交付/`，`PaperCoffin/` 的文件一个都不动；`-s ours` 不取分支上的工程改动。验收时仍要实开一次。

**分支要不要删？**
不删。归档提交的第二个父指向分支，删了分支提交仍可达，但评审时看不到分支页面，保留更稳妥。

**为什么不用 `git read-tree --prefix` 整棵树？**
整棵树会把 `PaperCoffin/` 和文档在 `交付/` 下再复制一份，`main` 检出文件数翻几倍。只导出独有文件更干净。

**可以只归档、不合并吗？**
可以，但那就只是一次普通提交，作者的 commit 不会进入 `main` 历史，等于放弃归属。要归属就必须保留合并父提交。

**归档后还能继续开发吗？**
可以。`main` 作为交付快照冻结；后续修改走各自分支或新的 `release/<版本>` 分支。
