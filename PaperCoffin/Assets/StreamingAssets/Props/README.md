# 道具叠图配置说明（props.json）

程序侧已实现配置驱动的道具叠图层（MVPGame.RefreshProps），美术侧锚点表
（`C_美术资产/04_物品与UI道具/03_文档/道具锚点表-v1.md`）可直接导出为该 JSON。

## 文件位置
- `PaperCoffin/Assets/StreamingAssets/Props/props.json`（运行时读取）
- 道具贴图放 `PaperCoffin/Assets/Resources/Art/Items/item_<id>.png`

## 字段
| 字段 | 必填 | 说明 |
| --- | --- | --- |
| room | ✅ | 房间 id，snake_case：starting_bedroom / main_hall / south_corridor / skywell / central_corridor / ancestral_hall / study / central_hall |
| view | ✅ | "n"（北视向）/ "s"（南视向）/ "any"（两视向都显示） |
| item_id | ✅ | 道具 id；贴图默认取 `item_<item_id>.png` |
| bbox | ✅ | `[x, y, w, h]`，1920×1080 像素坐标，**左上原点**（与锚点表一致） |
| mode | ✅ | `overlay`＝直接叠加（原位是空的）；`replace`＝压暗至 0.20 覆盖原画（原画已画死该道具） |
| image | 可选 | 覆盖默认贴图名，用于状态变体（如 `item_scale_2`、`item_phone_ring`） |
| hide_when | 可选 | 显隐联动：`item:<ItemId>`＝持有该物品后隐藏（拾取即消失）；`flag:<flagKey>`＝标记置位后隐藏 |

## ItemId 可用值（hide_when 用）
BrokenKey, BedroomKey, FullKey, Incense, SpiritEye, Skull, RedPaper, Candle,
BonePowder, Brush, Letter, ScaleItem, Phone, SealPaper（以 MVPData.cs 中枚举为准）

## 示例
```json
{
  "props": [
    { "room": "skywell", "view": "n", "item_id": "incense",
      "bbox": [1296, 432, 256, 256], "mode": "overlay", "hide_when": "item:Incense" }
  ]
}
```

## 程序侧约定
- 叠图层夹在背景与热点之间（SortingOrder 5），**raycastTarget=false**，绝不挡热点点击
- 画布常驻、每次 RefreshRoom 只重建子物体（同热点画布教训）
- 贴图缺失只记 `[PROP] MISS` 日志，不影响运行
