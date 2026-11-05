# 发布流程

构建产物**不入库**（`PaperCoffin/Builds/` 已被忽略），统一通过 GitHub Releases 发布。

## 一、版本号

`v<主版本>.<次版本>-<代号>`，例如 `v2.0-fusion`、`v2.1-corridor`。

- 主版本：可完整交付的里程碑
- 次版本：功能增量或大修
- 代号：本次主题，小写英文

打 tag 前先确认：待发布内容已在各自的交付分支通过验收，并已在本地集成验证。

## 二、出包

1. 按 [`D_文档与交付/MVP出包路线图.md`](../D_文档与交付/MVP出包路线图.md) 执行一键出包脚本。
2. 产物目录：`PaperCoffin/Builds/<平台>/`（本地，不提交）。
3. macOS 产物需确认可双击运行；Windows 产物确认无缺失 DLL。
4. 记录构建环境：Unity 版本 `2022.3.62f3c1`、出包人、日期。

## 三、校验和

对每个上传文件生成 SHA256，附在 Release 说明中：

```bash
shasum -a 256 PaperCoffin/Builds/macOS/PaperCoffin.zip
```

## 四、发布

```bash
# 从基线拉出发布分支，把各交付分支合入本地做集成验证（发布分支不合并进 main）
git switch -c release/v2.1-corridor origin/main
git merge --no-ff origin/刘一鸣
git merge --no-ff origin/郑瑞航
git merge --no-ff origin/吴宇桐
git merge --no-ff origin/赵知轩
git push origin release/v2.1-corridor

git tag -a v2.1-corridor -m "v2.1 走廊版本"
git push origin v2.1-corridor
```

在 GitHub → Releases → Draft a new release：

- 选择刚推送的 tag
- 标题：`v2.1-corridor`
- 说明包含：本次变更、已知问题、操作说明链接、SHA256
- 上传构建产物（zip），不要上传 `Library/` 或中间文件

## 五、发布说明模板

```markdown
## 本次变更
- 

## 已知问题
- 

## 下载与校验
| 平台 | 文件 | SHA256 |
| --- | --- | --- |
| macOS | PaperCoffin-mac.zip | |
| Windows | PaperCoffin-win.zip | |

## 操作说明
见 [outputs/纸灵_通关攻略.md](../outputs/纸灵_通关攻略.md)
```

## 六、发布后

- [ ] Release 与 `vX.Y` tag 指向同一提交
- [ ] CHANGELOG 已更新
- [ ] 回填 `docs/team-contribution.md` 的 Issue/PR 表
- [ ] 在群里通知全组，附下载链接
