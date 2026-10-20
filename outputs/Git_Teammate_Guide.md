# 《纸灵》队友自助接入 Git 流程

| | |
| --- | --- |
| 适用对象 | 成员 B / C / D（没有 Git 经验也能照做） |
| 文档版本 | 1.0 |
| 预计耗时 | 15-20 分钟（一次性） |
| 前置条件 | 队长已把您加为仓库协作者（收到 GitHub 邮件邀请） |

> 目标：让您电脑能"上传/下载"团队项目文件。只需做一次，之后每天就是"提交 + 推送"两件事。

---

## 第 0 步：确认您已被邀请

队长在 GitHub 仓库 `PaperCoffin` 的 **Settings → Collaborators** 邀请您后，您会收到一封 GitHub 邀请邮件。

- **如果您已有 GitHub 账号**：打开邮件点 **Accept invitation** 即可。
- **如果您还没有账号**：先去 [github.com](https://github.com) 注册（免费），注册完再点邮件里的邀请链接。

---

## 第 1 步：安装 Git（只装一次）

| 系统 | 做法 |
| --- | --- |
| **macOS** | 打开"终端"（Launchpad → 其他 → 终端），输入 `git --version`。有版本号 = 已装好，跳过；提示未找到 = 运行 `xcode-select --install` 按提示安装 |
| **Windows** | 下载安装 [Git for Windows](https://git-scm.com/download/win)，一路"下一步"默认安装即可。之后用 **Git Bash**（开始菜单里搜）当终端 |

---

## 第 2 步：生成 SSH 密钥（把自己电脑"认领"给 GitHub）

在终端（macOS）/ Git Bash（Windows）里**逐行**输入（回车键一路按到底）：

```bash
ssh-keygen -t ed25519 -C "papercoffin"
```

看到一大串艺术字符（randomart）就成功了。然后**显示公钥内容**：

```bash
cat ~/.ssh/id_ed25519.pub
```

屏幕上会输出一行 `ssh-ed25519 AAAA...` 开头的内容——**这就是公钥，全选复制它**。

---

## 第 3 步：把公钥贴到您自己的 GitHub

1. 打开 [github.com/settings/ssh/new](https://github.com/settings/ssh/new)（需登录您的账号）
2. 填表：

| 字段 | 填什么 |
| --- | --- |
| Title | `PaperCoffin` |
| Key | 粘贴第 2 步复制的整行公钥 |

3. 点绿色 **Add SSH key**

---

## 第 4 步：克隆仓库（把项目拉到您电脑）

选一个存放位置（如桌面），在终端里进入该目录：

```bash
cd ~/Desktop
```

克隆（把下面整行粘进去回车）：

```bash
git clone git@github.com:qtcy666/PaperCoffin.git
```

看到 `PaperCoffin` 文件夹出现在桌面即成功。进入它：

```bash
cd PaperCoffin
```

---

## 第 5 步：设置您的身份（只一次）

```bash
git config user.name "你的名字（如：郑瑞航）"
git config user.email "你的邮箱"
```

> 以后每次提交都会带上这个名字，方便团队认人。

---

## 第 6 步：开始干活（日常动作）

**每天收工前，在 `PaperCoffin` 文件夹里执行：**

```bash
git add .
git commit -m "W2-B：完成钥匙谜题"     # ← 换成你当天干的活
git pull --rebase                        # 先拉别人的更新
git push                                 # 推上云端
```

- 提交信息**写人话**：`W2-B：完成钥匙谜题`（周-成员-内容）
- **每天早上**先执行 `git pull` 一次，看看别人改了什么
- **每周五 09:00 前**必须 push 一次（联检演示用最新版）

---

## 常见问题速查

| 问题 | 解决办法 |
| --- | --- |
| `Permission denied (publickey)` | 公钥没贴对：重做第 2、3 步，确认粘贴的是 `cat ~/.ssh/id_ed25519.pub` 的完整输出 |
| `git push` 被拒绝 | 先 `git pull --rebase`，再 `git push` |
| 忘了改什么文件 | `git status` 查看 |
| 两人同时改同一文件报冲突 | 打开文件找 `<<<<<<<` 标记，保留该留的删掉标记，再 `git add .` → `git commit` → `git push` |
| 不认识命令 | 截图发群里，队友/队长帮你 |

---

## 一句话总结

**一次性**：装 Git → 生成密钥 → 贴公钥 → 克隆 → 设身份
**每天**：`add` → `commit` → `pull` → `push`

---

*有任何一步卡住，把终端报错截图发群里，A 会帮你解决。*
