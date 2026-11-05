# 门位热点 UV 对照表

> **2026-11-01 接入方式更新**：现在走 `RoomViewArt.ManualSpots` + `ScreenRoomPresenter` 的屏幕归一化 UV 热点；不再使用 3D `ArtHotspotBinder`。下表 UV 数值仍可作为标注参考，`底部红带/退回热区`已不再作为“退回按钮”使用（改为“进门首屏 = 来路门页”）。

来源：`纸灵场景图/*_hotspots.png`（7 张标注版，1920×1080 PNG-24）。
标注约定（见 `纸灵场景图/README.md`）：

- **亮绿框** = 可点击洞口范围，误差 ±2% 画面宽（±38px）
- **底部红带** = 身后来路 · 退回热区（门槛石，可配置）
- 左上角绿字 = 编号 + 门 id + 去向 + 门扇形态

提取方式：按 `G − max(R,B) > 45` 取绿色掩码，做 4 邻域连通域标记，剔除面积 < 400 的噪点。
门洞框与它上方的标签条（高 50px）不连通，因此可以干净分离。

---

## 1. 门洞热区（10 个）

UV 原点在**左下**，坐标系是 2.5 米处那块插画平面的**可见视野**（不含 overscan 余量）。

| 图 | 房间 id | 朝向 | 门 | 像素框 x0,y0,x1,y1 | uMin | vMin | w | h |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `scene_starting_bedroom_n` | `starting_bedroom` | N | **D01** → 主厅 | 378, 207, 788, 700 | 0.1969 | 0.3509 | 0.2141 | 0.4574 |
| `scene_main_hall_n` | `main_hall` | N | **D14** → 大门（封锁） | 45, 185, 365, 900 | 0.0234 | 0.1657 | 0.1672 | 0.6630 |
| `scene_main_hall_n` | `main_hall` | N | **D17** → 走廊通道 | 1600, 300, 1813, 832 | 0.8333 | 0.2287 | 0.1115 | 0.4935 |
| `scene_main_hall_s` | `main_hall` | S | **D01** → 起始卧室 | 70, 150, 410, 850 | 0.0365 | 0.2120 | 0.1776 | 0.6491 |
| `scene_main_hall_s` | `main_hall` | S | **D14** → 大门（红纸十字封） | 795, 165, 1390, 870 | 0.4141 | 0.1935 | 0.3104 | 0.6537 |
| `scene_central_hall_s` | `central_hall` | S | **D06** → 中央走廊 | 700, 115, 1255, 885 | 0.3646 | 0.1796 | 0.2896 | 0.7139 |
| `scene_skywell_n` | `skywell` | N | **D04** → 祠堂 | 566, 460, 694, 695 | 0.2948 | 0.3556 | 0.0672 | 0.2185 |
| `scene_skywell_n` | `skywell` | N | **D03** → 中央走廊 | 892, 424, 1038, 696 | 0.4646 | 0.3546 | 0.0766 | 0.2528 |
| `scene_skywell_n` | `skywell` | N | **D05** → 书房 | 1234, 461, 1358, 696 | 0.6427 | 0.3546 | 0.0651 | 0.2185 |
| `scene_skywell_s` | `skywell` | S | **D02** → 南走廊 | 668, 446, 830, 697 | 0.3479 | 0.3537 | 0.0849 | 0.2333 |

### 观察

- **天井北墙三门并排**（D04 / D03 / D05），中间那扇 D03 略高略大——和「天井是贯通枢纽」的设定一致。
- **主厅两面都通大门**（D14 在 N 和 S 都有框），符合「大门是永久封死的主出口」。
- **主厅南向的 D14 框明显比北向大**（w 0.31 vs 0.17）：南向是红纸十字封的特写，北向是远景。
- **起始卧室只有一个门** D01，且该图**没有底部退回红带**——出生点没有「来路」，与运行时的 `CanBack == false` 完全吻合。

---

## 2. 退回热区（底部红带）

| 图 | 红带范围 | 说明 |
| --- | --- | --- |
| `scene_main_hall_n` | 全宽，y 950→1079 | v ∈ [0, 0.120] |
| `scene_main_hall_s` | 全宽，y 950→1079 | v ∈ [0, 0.120] |
| `scene_central_hall_s` | 全宽，y 950→1079 | v ∈ [0, 0.120] |
| `scene_skywell_s` | 全宽，y 956→1079 | v ∈ [0, 0.115] |
| `scene_skywell_n` | 全宽，y 1032→1079 | v ∈ [0, 0.044]（较窄） |
| `scene_central_hall_n` | 全宽，y 1032→1079 | v ∈ [0, 0.044]（较窄） |
| `scene_starting_bedroom_n` | **无** | 出生点，本来就没有来路 |

红带里还嵌了一个亮框 + 文字「来路 · 退回热区（门槛石，可配置）」，
那是**标注**不是画面内容，接入时应剔除，只取红带本身的纵向范围。

---

## 3. 数据缺口

### `scene_central_hall_n_hotspots.png` 一个绿框都没有（已确认：北墙无门）

图上左右两侧各有一个暗门洞（左侧约 x 0~300、右侧约 x 1600~1900），但**没有标注**。

**结论（用户拍板）：中堂北墙本就不设门，非美术漏标。** 与拓扑台账一致——中堂是**只有 1 扇门的死胡同**（南墙 D06 → 中央走廊），北向两个暗门洞仅为氛围装饰，**无需配门、无需热点**。

> **2026-11-02 v2.8 / 中央走廊更新**：终稿现覆盖 7 个房间（起始卧室 / 主厅 / 天井 / 中堂 / 书房 / 祠堂 / 中央走廊），书房与祠堂的热点见下方第 6 节，中央走廊见第 7 节。v1.0 初版只覆盖 5 个区域；剩余 8 个无终稿房间（主卧、厨房、后院、大门、其余 4 条走廊）仍用程序化占位图；中央走廊已单独接入，其他走廊因没有各自门位图，暂不强行套用。

### v1.0 初版未覆盖范围（历史记录）

终稿只画了 5 个区域（起始卧室 / 主厅 / 天井 / 中堂 / 走廊），
其余房间当时没有插画，也就没有 UV 可对。

---

## 4. 与现有系统的冲突（接入前必须解决）

`DoorDefinition.anchorA / anchorB` 现在的注释写的是「画面内的归一化位置（0-1）」，
但 `MansionBuilder.BuildDoorHotspot` 实际是把它当**「贴在哪面墙」**来解释的：

```csharp
if (anchor.y >= 0.99f)      position.z = -halfDepth + inset;  yaw = 180f;  // 北墙
else if (anchor.y <= 0.01f) position.z =  halfDepth - inset;  yaw = 0f;    // 南墙
else if (anchor.x <= 0.01f) position.x =  halfWidth - inset;  yaw = 90f;   // 西墙
else                        position.x = -halfWidth + inset;  yaw = 270f;  // 东墙
```

美术给的 UV 里，x 在 0.02~0.94、y 在 0.16~0.80 之间——
**全部会落进 `else` 分支，被贴到东墙上**。所以不能直接把 UV 写进 anchor。

真正的语义差别：

| | 现有 anchor | 美术 UV |
| --- | --- | --- |
| 含义 | 房间平面里，门在哪面墙 | 插画画面里，门在哪个像素 |
| 粒度 | 一面墙一扇门 | 一个视野可以有多扇门 |
| 参考系 | 房间矩形（3~4 米宽） | 16:9 画面（2.5 米处的可见视野） |

天井北墙「并排三门」在现有模型里根本表达不出来——那需要一扇门一面墙。

---

## 5. 建议的接入方式

**不改生成器，加一个运行时的定位器**：

1. 新建静态数据类 `SceneHotspots`，把上面 10 条 UV 硬编码进去
   （不走 ScriptableObject：数据只有 10 条，硬编码零序列化风险，也不会因为资产丢失而静默失效）。
2. 新建 `ArtHotspotBinder`，挂在 `[Managers]` 下：
   - `LateUpdate` 里（排在 `RoomArtBackdrop` 之后）取当前房间 + 朝向；
   - 有插画时，把当前房间根下的 `RoomDoor_Dxx` 按 UV 摆到插画平面上：
     ```
     world = plane.position
           + plane.right * ((u - 0.5) * viewWidth)
           + plane.up    * ((v - 0.5) * viewHeight)
     ```
     其中 `viewWidth/Height = 2 * distance * tan(fov/2) * aspect`，**不含 overscan**
     （overscan 只是把平面放大出余量，UV 仍然相对可见视野）。
   - 碰撞体尺寸改成 `w * viewWidth × h * viewHeight`，朝向对齐平面法线。
   - 没有插画的房间整段跳过，回落到原来的贴墙逻辑。
3. `断言26`（射线命中）需要同步改成「按插画 UV 命中」，否则会红。

---

## 6. 2026-11-02 补充：书房 / 祠堂门位（无美术标注版）

v2.8 终稿新增了书房 / 祠堂，但没有对应的 `*_hotspots.png`。下表 UV 由画面里的门洞黑洞实测，
已同时写入 `SceneHotspots.cs` 与 `RoomViewArtFactory.ManualSpots`（两处数值一致）。

| 图 | 房间 id | 朝向 | 门 | uMin | vMin | w | h |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `scene_study_n` | `study` | N | **D16** → 中央走廊 | 0.0400 | 0.1800 | 0.1400 | 0.5600 |
| `scene_study_n` | `study` | N | **D09** → 东廊·下 | 0.8450 | 0.1600 | 0.1400 | 0.6250 |
| `scene_study_s` | `study` | S | **D05** → 天井（中央） | 0.4050 | 0.2450 | 0.1950 | 0.4950 |
| `scene_study_s` | `study` | S | **D16** → 中央走廊（左） | 0.1000 | 0.1600 | 0.1050 | 0.4150 |
| `scene_study_s` | `study` | S | **D09** → 东廊·下（右） | 0.8000 | 0.1600 | 0.1150 | 0.4150 |
| `scene_ancestral_hall_n` | `ancestral_hall` | N | **D07** → 西廊·下 | 0.0450 | 0.1950 | 0.1150 | 0.3200 |
| `scene_ancestral_hall_n` | `ancestral_hall` | N | **D15** → 中央走廊 | 0.8500 | 0.1900 | 0.1100 | 0.3150 |
| `scene_ancestral_hall_s` | `ancestral_hall` | S | **D04** → 天井（中央） | 0.4050 | 0.2300 | 0.1800 | 0.5900 |
| `scene_ancestral_hall_s` | `ancestral_hall` | S | **D07** → 西廊·下（左） | 0.1000 | 0.1600 | 0.1050 | 0.4150 |
| `scene_ancestral_hall_s` | `ancestral_hall` | S | **D15** → 中央走廊（右） | 0.7850 | 0.1600 | 0.1100 | 0.4200 |

> 这里的 N / S 是**插画构图方向**，不是世界方位；侧墙门会同时出现在 N 和 S 两页里，属正常现象。

## 7. 2026-11-02 中央走廊单图接入（**已被第 9 节取代，仅作历史记录**）

> ⚠️ 本节是 2026-11-02 的旧稿：当时只有一张 `scene_corridor_main_n`，南向页靠镜像复用。
> 2026-11-03 已接入 `outputs/imagegen/corridors/final/` 的六张 16:9 新定稿（中央走廊四向 + 南走廊两向），
> 全部热点按新画面重新标定，**本节的 UV 数值不再生效**。现行数值见第 9 节。

中央走廊只有一张 `scene_corridor_main_n`（另有 tension 版），没有南向图。现接入 facing 0/2 两页：
北向页按画面标 D06 远端 / D15 左侧 / D16 右侧；南向页复用同一张图并镜像左右，补 D03 天井门。
电话是主线必用交互，终稿没有画出实体，暂在两侧墙根保留可点区域。

| 图 | 房间 id | 朝向 | 门 / 道具 | uMin | vMin | w | h |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `scene_corridor_main_n` | `central_corridor` | N | **D06** → 中堂（远端） | 0.4000 | 0.3400 | 0.1200 | 0.3400 |
| `scene_corridor_main_n` | `central_corridor` | N | **D15** → 祠堂（左） | 0.1400 | 0.2000 | 0.0900 | 0.6600 |
| `scene_corridor_main_n` | `central_corridor` | N | **D16** → 书房（右） | 0.7050 | 0.1000 | 0.1350 | 0.8200 |
| `scene_corridor_main_n` | `central_corridor` | N | **phone**（右墙根） | 0.8550 | 0.2000 | 0.0600 | 0.1400 |
| `scene_corridor_main_n` | `central_corridor` | S | **D03** → 天井（远端） | 0.4000 | 0.3400 | 0.1200 | 0.3400 |
| `scene_corridor_main_n` | `central_corridor` | S | **D16** → 书房（左） | 0.1400 | 0.2000 | 0.0900 | 0.6600 |
| `scene_corridor_main_n` | `central_corridor` | S | **D15** → 祠堂（右） | 0.7050 | 0.1000 | 0.1350 | 0.8200 |
| `scene_corridor_main_n` | `central_corridor` | S | **phone**（左墙根） | 0.0650 | 0.1900 | 0.0650 | 0.1500 |

> 南向页不是独立美术图，而是同一张北向图的镜像布局；左右门位按“面朝南”交换。
> 这样 D03 有页可回，四扇门在任意入口都不会断；真正南向图到位后可直接替换，不改门表。

## 8. 2026-11-02 收尾校验

- `MansionPipeline.RunAll` 已重建 **28 页**画面数据（7 个终稿房间 + 15 页占位图）。
- 本次热点叠加图新导出 **28 张**，输出在 `D:\Unity_Hub\GameDev\06_Projects\PaperCoffin\.reports\overlay`；目录里残留的旧版 `central_corridor_1/3.png` 是占位图时代文件，不是当前页。
- 祠堂第 0 页原先残书 / 香炉 / 香互相遮挡，现已拆为独立 UV；当前 7 个终稿房间（含中央走廊）的屏幕探针全部 `raycastMiss=0`。
- 完整 PlayMode 回归 **106 / 106 通过**（`D:\Unity_Hub\GameDev\_Download\testresults_central_corridor.xml`）。
- 仍保留占位图的 8 个房间不属于本轮范围；其中其余 4 条走廊等待美术按各自门位重绘后才能替换。

---

## 9. 2026-11-03 南走廊 / 中央走廊新定稿接入与热点重校准

### 9.1 资源来源与接入方式

新定稿资源位于 `D:\Unity_Hub\outputs\imagegen\corridors\`（**不是** `纸灵场景图/场景美术-终稿-v2.8`，也不是 `_Download` 里的占位图）：

```
outputs/imagegen/corridors/
├─ _work/size_probe.png            1536×1024 过程参考图（3:2）
├─ central_e_v1.png / central_w_v1.png / central_s_v1.png
│  south_n_v1.png  / south_s_v1.png   1536×1024 过程稿（3:2）
├─ manifest.jsonl                  生成提示词 / 模型 / 状态台账
└─ final/                          ✅ 正式定稿，1920×1080（16:9）
   ├─ central_n.png  central_e.png  central_s.png  central_w.png
   └─ south_n.png   south_s.png
```

接入到 Unity 工程 `D:\Unity_Hub\GameDev\06_Projects\PaperCoffin`，与现有走廊**完全一致的目录 / 命名 / 加载方式**：

| 环节 | 位置 |
| --- | --- |
| 图片落地 | `Assets/_Project/Art/SceneArt/central_corridor/{central_n,central_e,central_s,central_w}.png`、`Assets/_Project/Art/SceneArt/south_corridor/{south_n,south_s}.png`（含 `.meta`，Sprite / Single / PPU 100 / Clamp / Bilinear / max 2048） |
| 目录→房间映射 | `Assets/_Project/Editor/SceneArtImporter.cs` 的 `RegionToRooms`：`central_corridor` / `south_corridor` 两个新区域；`corridor_main` 只留 `north/west/east_corridor_lower` 三条未出图走廊 |
| 插画库 | `Assets/_Project/Art/SceneArt/SceneArtLibrary.asset`：`central_corridor` 四向 n/e/s/w 各一条 GUID，`south_corridor` 两向 n/s 各一条 GUID |
| 画面页 + 热点 | `Assets/_Project/Editor/RoomViewArtFactory.cs` 的 `ManualSpots`（**唯一真源**）→ 生成 `Assets/_Project/Data/RoomViewArt.asset` |
| 运行时加载 | `Mansion.unity` 的 `ScreenRoomPresenter.art` 引用 `RoomViewArt.asset`（GUID `e5abfc8baa804944f9ea91f2c763e50f`），换页只换 `background.sprite` 并按 UV 重建 `ScreenHotspotButton` |

六张 `final/` 与工程内 `SceneArt/` 的 PNG **MD5 逐一一致**（同一份文件），未改动 `Mansion.unity` / `Corridor.unity` 的场景引用。

### 9.2 校准方法（不沿用旧稿坐标）

旧稿是 3:2 过程图 + "单图镜像"的通用居中门（第 7 节），而 `final/` 是 16:9 重新构图，门洞位置、宽高、透视全部变了，因此**逐张重新实测**：

1. 在 1920×1080 定稿上叠 5%/10% 归一化网格（x 自左、y 自顶）；
2. 暗部用 gamma 提亮 + 反相图复核，左右各 1/3 裁剪放大定位侧门洞；
3. 逐列计算竖直梯度峰值定位门框木柱（客观交叉验证左右门边界）；
4. 用「仅描边、无填充」的候选框叠回原画逐框核对命中，微调 3 处；
5. 换算为 Unity UV：`u = x0`，`v = 1 − y1`，`w = x1 − x0`，`h = y1 − y0`（v 自画面**底部**起算）。

### 9.3 现行热点 UV 表（全部为新稿实测值）

像素框为 1920×1080 画面**左上原点**；UV 为 Unity **左下原点**。`层级` = `spots` 数组顺序 = UI 创建顺序，序号越大越靠上、越优先接收点击；每页把大门放底层、电话放顶层。

| 图 | roomId | facing | id → 去向 | 像素框 x0,y0,x1,y1 | u | v | w | h | 层级 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `central_n` | `central_corridor` | 0 N | **D15** → 祠堂（左侧门洞） | 115,151,518,972 | 0.060 | 0.100 | 0.210 | 0.760 | 1 |
| `central_n` | `central_corridor` | 0 N | **D06** → 中堂（远端） | 806,292,1133,799 | 0.420 | 0.260 | 0.170 | 0.470 | 2 |
| `central_n` | `central_corridor` | 0 N | **D16** → 书房（右侧门洞） | 1421,173,1632,972 | 0.740 | 0.100 | 0.110 | 0.740 | 3 |
| `central_n` | `central_corridor` | 0 N | **phone** → 右墙壁挂电话 | 1651,356,1824,551 | 0.860 | 0.490 | 0.090 | 0.180 | 4 |
| `central_e` | `central_corridor` | 1 E | **D06** → 中堂（左侧门洞） | 38,86,384,1048 | 0.020 | 0.030 | 0.180 | 0.890 | 1 |
| `central_e` | `central_corridor` | 1 E | **D16** → 书房（远端） | 826,324,1133,842 | 0.430 | 0.220 | 0.160 | 0.480 | 2 |
| `central_e` | `central_corridor` | 1 E | **D03** → 天井（右侧门洞） | 1594,108,1824,994 | 0.830 | 0.080 | 0.120 | 0.820 | 3 |
| `central_e` | `central_corridor` | 1 E | **phone** → 右墙壁挂电话 | 1344,378,1498,562 | 0.700 | 0.480 | 0.080 | 0.170 | 4 |
| `central_s` | `central_corridor` | 2 S | **D16** → 书房（左侧门洞） | 307,65,576,950 | 0.160 | 0.120 | 0.140 | 0.820 | 1 |
| `central_s` | `central_corridor` | 2 S | **D03** → 天井（远端） | 826,292,1056,918 | 0.430 | 0.150 | 0.120 | 0.580 | 2 |
| `central_s` | `central_corridor` | 2 S | **D15** → 祠堂（右侧门洞） | 1344,162,1632,994 | 0.700 | 0.080 | 0.150 | 0.770 | 3 |
| `central_s` | `central_corridor` | 2 S | **phone** → 左墙壁挂电话 | 115,356,288,572 | 0.060 | 0.470 | 0.090 | 0.200 | 4 |
| `central_w` | `central_corridor` | 3 W | **D03** → 天井（左侧门洞） | 211,22,461,1004 | 0.110 | 0.070 | 0.130 | 0.910 | 1 |
| `central_w` | `central_corridor` | 3 W | **D15** → 祠堂（远端） | 845,302,1123,778 | 0.440 | 0.280 | 0.145 | 0.440 | 2 |
| `central_w` | `central_corridor` | 3 W | **D06** → 中堂（右侧门洞） | 1382,54,1622,929 | 0.720 | 0.140 | 0.125 | 0.810 | 3 |
| `central_w` | `central_corridor` | 3 W | **phone** → 右墙壁挂电话 | 1632,378,1766,562 | 0.850 | 0.480 | 0.070 | 0.170 | 4 |
| `south_n` | `south_corridor` | 0 N | **D02** → 天井（正前方木门） | 864,292,1104,842 | 0.450 | 0.220 | 0.125 | 0.510 | 1 |
| `south_s` | `south_corridor` | 2 S | **D17** → 主厅（正前方木门） | 854,313,1110,805 | 0.445 | 0.255 | 0.133 | 0.455 | 1 |

拓扑校验（与 `Assets/_Project/Data/Doors/` 一致）：中央走廊四门 `D03`(南/天井) `D06`(北/中堂) `D15`(西/祠堂) `D16`(东/书房)；南走廊两门 `D02`(北/天井) `D17`(南/主厅)。南走廊左右墙按定稿**无门洞**，因此两页只有 1 个门热点，不设电话热点（`Room_south_corridor.propIds` 为空）。

### 9.4 校准辅助产物

`outputs/imagegen/corridors/_work/grid/` 下保存本次校准证据（非交付资源）：

- `grid_*.png` 10% 归一化网格；`grid_*_bright.png` gamma 提亮版；`grid_*_inv.png` 反相版
- `crop_*_left/right.png` 左右 1/3 暗部放大；`zoom_*_phone.png` 电话区域带全局坐标放大
- `outline_*.png` 最终候选框「仅描边」叠回定稿的命中核对图（六张，逐框确认命中）

### 9.5 生效方式

`RoomViewArt.asset` 是生成产物，会被 `MansionPipeline.RunAll` 覆盖；**只改 asset 不改 `RoomViewArtFactory.ManualSpots` 会在下次重建时回退**。本次两处同步：`ManualSpots`（真源）+ 运行流水线重生成 `RoomViewArt.asset`。`SceneHotspots.cs` 是旧的 3D 平面热点表，不含走廊条目，屏幕空间热点不读它，本次无需改动。
