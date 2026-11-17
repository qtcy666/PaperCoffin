# 发布流程

> 适用范围：macOS / Windows 构建包、GitHub Releases、版本说明与校验和。
> 构建产物**不进 Git 仓库**，只作为 Release 附件上传。

## 一、版本号

格式：`v<主版本>.<次版本>[-<标记>]`

| 版本 | 含义 | 示例 |
| --- | --- | --- |
| 主版本 | 玩法/流程发生不兼容变化 | `v3.0` |
| 次版本 | 新增房间、机关、结局 | `v2.1` |
| 标记 | 里程碑或融合版本 | `v2.0-fusion` / `v3.2-bci-ready` |

当前版本：`v3.2-bci-ready`（2026-11-16）。

## 二、发布前检查

- [ ] `main` 或指定交付分支的代码已通过仓库规范检查
- [ ] 9 房间主线可完整通关，双结局均可触发
- [ ] 无脑机设备时可降级为鼠标模式
- [ ] macOS / Windows 构建均实际启动过，不是只编译成功
- [ ] 版本号已同步到 README、CHANGELOG、构建产物命名
- [ ] 台词、字体、音频授权与来源已确认
- [ ] 构建包内不含本地配置、日志、测试账号或未脱敏数据

## 三、构建

1. Unity Hub 打开 `PaperCoffin/`，确认版本 `2022.3.62f3c1`。
2. `File → Build Settings`，确认场景列表顺序正确，`MVPMain` 在首位。
3. 分别构建：
   - macOS：`StandaloneOSX`，架构按课程要求选择（Intel / Apple Silicon / Universal）。
   - Windows：`StandaloneWindows64`。
4. 产物命名：

   ```
   PaperCoffin_Fusion_v3.2_Mac.zip
   PaperCoffin_Fusion_v3.2_Windows.zip
   ```

   > 附件名统一用 ASCII。中文文件名经 `gh release create` 上传后会被编码成
   > `_._v3.2_Mac.zip`、`default.md` 这类乱码，必须避免。

5. 在本机解压后启动一次，确认不是「能构建但不能运行」。

## 四、校验和

```bash
shasum -a 256 PaperCoffin_Fusion_v3.2_Mac.zip
shasum -a 256 PaperCoffin_Fusion_v3.2_Windows.zip
```

把输出写入 `SHA256SUMS.txt`，与构建包一起上传。

## 五、创建 GitHub Release

1. 打开仓库 → **Releases → Draft a new release**。
2. Tag：`v3.2-bci-ready`（已存在则选择该 tag；新版本先创建 tag）。
3. Target：交付分支或 `main`（与验收口径一致）。
4. 标题：`《纸灵》融合版 v3.2 · 脑机交付版`。
5. 说明使用以下模板：

   ```markdown
   ## 本次更新
   - 

   ## 下载
   - macOS：`PaperCoffin_Fusion_v3.2_Mac.zip`
   - Windows：`PaperCoffin_Fusion_v3.2_Windows.zip`
   - 说明：`PaperCoffin_Fusion_v3.2_Notes.md`
   - 脑机指引：`PaperCoffin_BCI_Guide.md`
   - 校验：`SHA256SUMS.txt`

   ## 运行要求
   - macOS 12+ / Windows 10+
   - 无脑机设备时可使用鼠标模式

   ## 校验和
   见 `SHA256SUMS.txt`

   ## 已知问题
   - 

   ## 贡献
   @qtcy666 @dianna0136 @XingXiana123 @BCIgodhttt
   ```

6. 上传两个平台包、说明文档与 `SHA256SUMS.txt`。
7. 勾选 `Set as the latest release`，发布。
8. 回到 README，确认 Release 链接可点击。

## 五½、v3.2 起：脑机包结构

从 v3.2 起，macOS 包除游戏本体外还包含脑机桥：

```
纸灵_融合版_v3.2_Mac/
├── PaperCoffin_Fusion_v3.2.app   # 游戏
├── bci_bridge                    # PyInstaller 单文件，约 58MB
├── 启动脑机.command               # 双击启动桥
└── 脑机使用说明.md                # 玩家指引
```

打包步骤：

```bash
# 1. 构建 app
Unity -batchmode -quit -projectPath PaperCoffin \
  -executeMethod PaperCoffin.EditorTools.BuildScript.BuildMacCLI -logFile -

# 2. 打包桥
.venv-bci/bin/pyinstaller -F tools/bci_bridge.py -n bci_bridge

# 3. 组装并压缩（保留符号链接与可执行权限）
ditto PaperCoffin/Builds/macOS/PaperCoffin.app  stage/纸灵_融合版_v3.2_Mac/PaperCoffin_Fusion_v3.2.app
cp dist/bci_bridge                             stage/纸灵_融合版_v3.2_Mac/
chmod +x stage/纸灵_融合版_v3.2_Mac/启动脑机.command
cd stage && zip -r -y ../PaperCoffin_Fusion_v3.2_Mac.zip 纸灵_融合版_v3.2_Mac -x "*.DS_Store"
```

Windows 桥的 `bci_bridge.exe` 必须在 Windows 机器上用同一份 `bci_bridge.py`
重新执行 PyInstaller，不能交叉编译。

## 六、发布后验证

- [ ] Release 页面两个附件都可下载
- [ ] 下载后解压可启动，版本号显示正确
- [ ] 开场页脑机提示与包内桥一致（已连接显示「●」，未连接显示「○」）
- [ ] README 的「快速开始」与实际包一致
- [ ] CHANGELOG 已记录本次版本
- [ ] 在对应 Issue 中评论发布结论并 Close

## 七、回滚

- 发现严重问题时，先编辑 Release 说明标注「已知问题」，不要删除用户已下载的版本。
- 需要撤回时：把 Release 改为 Draft 或取消 `Latest`，重新发布修复版本。
- 不要强推 tag；已发布的 tag 视为不可变，修复走新版本号。

## 八、常见问题

**构建包太大**

- 检查是否把 `Library/`、`Logs/`、测试截图打进了包。
- 压缩时排除 `.DS_Store`、`__MACOSX`。

**macOS 提示无法打开**

- 未签名/未公证时，在说明中给出「右键 → 打开」的临时方案。
- 不要把开发者证书、密码或公证凭据提交到仓库。

**Release 附件超过 2GB**

- GitHub 单文件上限 2GB；超过时拆分压缩包或改用外部存储并在 Release 中说明。
