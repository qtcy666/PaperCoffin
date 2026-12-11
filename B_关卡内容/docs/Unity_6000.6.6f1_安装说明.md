# Unity 6000.6.6f1 安装说明（2026-11-18）

> 适用分支：`郑瑞航`（Unity **6000.6.6f1** / URP 17.6，主线 `main` 仍为 2022.3）
> 面向对象：组长（macOS，Apple Silicon）+ 需要上手改工程细节的成员
> 配套文档：改数值看《双平台构建与调参说明》，接数据源看《脑机数据源接入说明》

---

## 一、先搞清楚：为什么必须装 6000.6.6f1

Unity 有一条硬规则：**低版本打不开高版本工程**。

- 本分支工程由 `6000.6.6f1` + URP `17.6` 制作；
- 组长机器上的 `2022.3`（URP 14）**打不开**这个工程，强行打开只会报
  `project was created with a newer version`；
- 这与 Release 包无关——Release 只是编译好的成品，**源码一直都在仓库里，随时能改能编译**。

所以：

| 你的目的 | 需要做什么 |
|---|---|
| 只想试玩 / 调数值（雾浓淡、瞬移快慢、灵敏度…） | **不用装 Unity**，解压 Release 包改 `confrontation_tuning.json` 即可（见《双平台构建与调参说明》第二节） |
| 想改源码逻辑 / 重新打包（含 macOS `.app`） | 必须装 **6000.6.6f1**（本说明） |

---

## 二、安装包清单与获取

### 2.1 三个官方直链（revision `d20c9ac777da`）

| 平台 | 安装包文件名 | 精确大小 | 直链 |
|---|---|---|---|
| Windows 64 | `UnitySetup64-6000.6.6f1.exe` | 3,856,567,088 B（≈3.59 GiB） | `https://download.unity3d.com/download_unity/d20c9ac777da/Windows64EditorInstaller/UnitySetup64-6000.6.6f1.exe` |
| **macOS ARM64**（Apple Silicon，本次优先） | `Unity-6000.6.6f1-arm64.pkg` | 5,011,952,487 B（≈4.66 GiB） | `https://download.unity3d.com/download_unity/d20c9ac777da/MacEditorInstallerArm64/Unity-6000.6.6f1.pkg` |
| macOS Intel | `Unity-6000.6.6f1-intel.pkg` | 约 4.7 GiB | `https://download.unity3d.com/download_unity/d20c9ac777da/MacEditorInstaller/Unity-6000.6.6f1.pkg` |

> **选 ARM 还是 Intel？** 组长若是 M1/M2/M3/M4 芯片 → 选 **ARM64**；老款 Intel 芯片 Mac → 选 Intel 版。
> 不确定可在 Mac 上点  → 关于本机：显示「芯片 Apple Mx」= ARM，「处理器 Intel」= Intel。

### 2.2 ⚠️ 大陆 / 香港直连会 404（重要）

Unity CDN 按出口 IP 判定地区：大陆和香港 IP 会被 302 跳到 `download.unitychina.cn`，然后 **404**。
必须用海外出口（正规 VPN / 公司海外节点 / 让海外同学代下后传网盘）才能拉到安装包。

判断方法（在装了 `curl` 的机器上）：

```bash
curl -IL "https://download.unity3d.com/download_unity/d20c9ac777da/Windows64EditorInstaller/UnitySetup64-6000.6.6f1.exe" | grep -iE 'HTTP/|location'
```

- 出现 `unitychina.cn` 或 `404` → 出口不行，换节点；
- 最后一跳 `200 OK` + `Content-Length` → 可以下。

### 2.3 本次下载进度（2026-11-18 15:24，工作机）

安装包落盘目录：`D:\Unity_Hub\_installer\packages\`（下载脚本：同目录 `download_unity.py`）

| 包 | 状态 | 已下 / 目标 |
|---|---|---|
| macOS ARM64 `.pkg` | 🟢 **正在续传（优先）** | 87,098,768 B / 5,011,952,487 B（约 1.7%），断点续传中 |
| Windows `.exe` | ⏸ 暂停，已下部分完整保留 | 273,440,768 B / 3,856,567,088 B（约 7%），可续传 |

> 说明：中途网络中断过一次（curl 56），脚本已加自动重试 + 断点续传，重启后从断点继续、不会重头下。

- 出口带宽约 500 KB/s，单线程与分片聚合速度一致，故保持单线程；
- **一键续传**（脚本已支持识别半成品文件并自动续传，带 20 次自动重试，覆盖网络中断 curl 56）：

```bash
cd D:\Unity_Hub\_installer\packages
python download_unity.py mac-arm --force   # 只下 Mac ARM（优先）
python download_unity.py win --force        # Windows 续传
python download_unity.py win-mac --force    # 两个都下
```

- 手动续传等价命令（关键是要带 `-C -`，否则会从头下）：

```bash
# Windows 续传
curl -L -C - -x http://127.0.0.1:7897 -A "UnityHub/3" \
  -o "D:\Unity_Hub\_installer\packages\UnitySetup64-6000.6.6f1.exe" \
  "https://download.unity3d.com/download_unity/d20c9ac777da/Windows64EditorInstaller/UnitySetup64-6000.6.6f1.exe"

# macOS ARM 续传（在 Mac 上，改好路径；不需代理）
curl -L -C - -A "UnityHub/3" -o "<路径>/Unity-6000.6.6f1-arm64.pkg" \
  "https://download.unity3d.com/download_unity/d20c9ac777da/MacEditorInstallerArm64/Unity-6000.6.6f1.pkg"
```

### 2.4 下载完成后先校验

**先看字节数是否等于上表精确值**（差一个字节都不行）：

```bash
# Windows（PowerShell）
(Get-Item "UnitySetup64-6000.6.6f1.exe").Length   # 应为 3856567088

# macOS / Linux
stat -f%z "Unity-6000.6.6f1-arm64.pkg"           # 应为 5011952487
```

再算 SHA256 与 Unity 官方 Release 校验值比对（若官方提供）：

```bash
# Windows
certutil -hashfile "UnitySetup64-6000.6.6f1.exe" SHA256
# macOS
shasum -a 256 "Unity-6000.6.6f1-arm64.pkg"
```

> 若大小不符或安装报「镜像已损坏」，删除文件重新下载，不要强行安装。

---

## 三、Windows 安装步骤

1. 双击 `UnitySetup64-6000.6.6f1.exe`（建议右键「以管理员身份运行」）。
2. 安装路径保持默认即可（`C:\Program Files\Unity\Hub\Editor\6000.6.6f1`）。
3. 组件勾选：
   - ✅ **Unity 6000.6.6f1**（编辑器本体）
   - ✅ **Windows Build Support (IL2CPP)**（打 Windows 包用；默认已含）
   - 如需在 Windows 上打 Mac 包，另勾 **Mac Build Support (IL2CPP)**（见第五节）
4. 完成后会一并装上 **Unity Hub**。打开 Hub → 登录（可用免费 Personal 许可证）。
5. Hub → `Installs` 里应能看到 `6000.6.6f1`。

---

## 四、macOS 安装步骤（组长重点）

### 4.1 安装编辑器

1. 双击 `Unity-6000.6.6f1-arm64.pkg`（Apple Silicon）或 Intel 版 `.pkg`。
2. 一路「继续」；安装器会把编辑器放到
   `/Applications/Unity/Hub/Editor/6000.6.6f1`（同时安装 Unity Hub）。
3. 若 macOS 提示「无法打开，因为来自身份不明的开发者」：
    → `系统设置 → 隐私与安全性 → 仍要打开`，或右键 pkg →「打开」。
4. 打开 Unity Hub → 登录 / 申请免费 Personal 许可证。
5. Hub → `Installs` 确认 `6000.6.6f1` 已列出；若未列出，点 `Add` → 手动定位到上面的安装目录。

### 4.2 补装 Mac Build Support（打 `.app` 必须）

Hub → `Installs` → `6000.6.6f1` 右侧 `⚙` → `Add Modules` → 勾选：

- ✅ **Mac Build Support (IL2CPP)**（打 macOS `.app` 必需）

> 只装编辑器本体、不装这个模块，构建菜单会报 `no target support installed`。

### 4.3 常见坑

| 现象 | 处理 |
|---|---|
| `project was created with a newer version` | 用的不是 6000.6.6f1，回 4.1 确认版本 |
| pkg 双击无反应 | 终端 `sudo installer -pkg <路径>.pkg -target /` |
| Hub 找不到已装编辑器 | Hub → Installs → Add，手动选 `/Applications/Unity/Hub/Editor/6000.6.6f1` |
| Apple Silicon 上跑 Intel 版卡顿 | 用 ARM64 版（Rosetta 转译性能差） |

---

## 五、导入工程并构建

1. **拉源码**（若还没拉）：

   ```bash
   git clone https://github.com/qtcy666/PaperCoffin.git
   cd PaperCoffin
   git checkout 郑瑞航
   ```

   工程根目录：`B_关卡内容/PaperCoffin/`（内含 Assets、Packages、ProjectSettings）。

2. **打开工程**：Unity Hub → `Open` → 选 `B_关卡内容/PaperCoffin`。首次导入约 5~6 分钟。

3. **确认 URP**：导入后若材质全粉，说明 URP 没装好——本分支 manifest 已锁定 `com.unity.render-pipelines.universal@17.6.0`，联网让 Package Manager 解析即可。EEGStress 已作为内嵌包放在 `Packages/com.papercoffin.eegstress/`，无需外链、无需额外操作。

4. **构建**：

   - Windows：菜单 `Paper Coffin → 构建 Windows 版本`
   - macOS：菜单 `Paper Coffin → 构建 macOS 版本（需 Mac Build Support）`
   - 命令行等价：

     ```bash
     Unity -batchmode -projectPath "B_关卡内容/PaperCoffin" \
       -executeMethod PaperCoffin.Editor.BuildScript.BuildMac -quit
     ```

5. **产物**：`B_关卡内容/PaperCoffin/Builds/` 下生成 `PaperCoffin.exe`（Win）或 `PaperCoffin.app`（Mac），同级自动放一份 `confrontation_tuning.json`。

6. **分发**：把可执行文件 + 配置 JSON 一起压缩，`不要只发 .app / .exe`（否则对方没配置可改）。

> 改数值、改 BCI 数据源、评审核对说明，分别见《双平台构建与调参说明》《脑机数据源接入说明》《评审问题回复》。

---

## 六、从 GitHub Release 下载安装包（组长走这条）

安装包超过 GitHub 单文件 2GiB 上限，已切成分片放在仓库 `qtcy666/PaperCoffin` → Releases。
**两个平台各一个 Release**，按需下载：

| 平台 | Release Tag | 安装包 | 分片 |
|---|---|---|---|
| macOS ARM64 | `v0.4-unity-6000.6.6f1-mac-arm` | `Unity-6000.6.6f1-arm64.pkg`（4.66 GiB） | 6 片（part01–05 各 900MB + part06 280MB） |
| Windows x64 | `v0.4-unity-6000.6.6f1-win64` | `UnitySetup64-6000.6.6f1.exe`（3.59 GiB） | 5 片（part01–04 各 900MB + part05 78MB） |

每个 Release 均含对应分片 + `manifest.json`（每片及整包 sha256）+ 合并说明。

### 6.1 macOS：终端合并 `.pkg`

1. 下载 `v0.4-unity-6000.6.6f1-mac-arm` 里的全部文件
   （`Unity-6000.6.6f1-arm64.part01` ~ `part06`、`manifest.json`、`合并说明.txt`），放到**同一个文件夹**。
2. 打开「终端」，`cd` 到该文件夹，执行合并：

   ```bash
   cat Unity-6000.6.6f1-arm64.part* > Unity-6000.6.6f1-arm64.pkg
   ```

3. 校验完整性（输出 hash 应与 `manifest.json` 的 `sha256_full` 一致）：

   ```bash
   shasum -a 256 Unity-6000.6.6f1-arm64.pkg
   ```

4. 校验无误后双击 `.pkg` 安装，回到本说明第四节继续。

### 6.2 Windows：cmd 合并 `.exe`

1. 下载 `v0.4-unity-6000.6.6f1-win64` 里的全部文件
   （`UnitySetup64-6000.6.6f1.part01` ~ `part05`、`manifest.json`、`合并说明.txt`），放到**同一个文件夹**。
2. 打开「命令提示符」(cmd)，`cd` 到该文件夹，执行合并：

   ```cmd
   copy /B UnitySetup64-6000.6.6f1.part01 + UnitySetup64-6000.6.6f1.part02 + UnitySetup64-6000.6.6f1.part03 + UnitySetup64-6000.6.6f1.part04 + UnitySetup64-6000.6.6f1.part05 UnitySetup64-6000.6.6f1.exe
   ```

3. 校验完整性（输出 hash 应与 `manifest.json` 的 `sha256_full` 一致）：

   ```cmd
   certutil -hashfile UnitySetup64-6000.6.6f1.exe SHA256
   ```

4. 校验无误后双击 `.exe` 安装，回到本说明第三节继续。

> 分片上传由工作机自动化完成，组长无需关心；下载完成后按上面对应平台 4 步操作即可。
> 注：Release 里名为 `default.txt` 的小文件就是《合并说明.txt》（中文名在上传时被处理），内容一致。

---

## 七、给组长的最短路径（TL;DR）

0. **安装包走仓库 Release（推荐）**：Mac 下 `v0.4-unity-6000.6.6f1-mac-arm`、Windows 下 `v0.4-unity-6000.6.6f1-win64`，按第六节合并校验。若校园网能直连海外，也可走下面直链省去合并。
1. 用**能访问海外**的网络下 `Unity-6000.6.6f1-arm64.pkg`（4.66 GiB）。
2. 双击装 → Hub 登录 → `Installs` 里给 6000.6.6f1 装 **Mac Build Support (IL2CPP)**。
3. `git clone` 仓库 → `git checkout 郑瑞航` → Hub 打开 `B_关卡内容/PaperCoffin`。
4. 菜单 `Paper Coffin → 构建 macOS 版本` → 拿 `Builds/PaperCoffin.app` + `confrontation_tuning.json`。
5. 只想调数值不想编译？跳过以上全部，改 Release 包里的 `confrontation_tuning.json` 即可。
