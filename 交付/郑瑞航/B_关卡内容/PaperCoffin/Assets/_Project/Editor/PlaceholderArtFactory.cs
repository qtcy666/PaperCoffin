using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PaperCoffin.Game.Interaction;
using PaperCoffin.Game.World;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 占位美术工厂：把全部占位视觉做成 prefab 资产，并把引用回填进数据 asset。
    ///
    /// 产出（全部由脚本生成，零人工拖拽）：
    /// <list type="bullet">
    /// <item><c>Art/Placeholders/Sprites/*.asset</c>：4 张纹理+sprite（无 PNG，纯 .asset）</item>
    /// <item><c>Art/Placeholders/*.prefab</c>：14 个占位 prefab</item>
    /// <item>回填 <see cref="RoomDefinition.backgroundPrefab"/>、<see cref="DoorDefinition.propPrefab"/>、
    /// <see cref="ItemDefinition.pickupPrefab"/>、<see cref="PuzzleDefinition.boxPrefab"/>、
    /// <see cref="ReadableDefinition.bookPrefab"/></item>
    /// </list>
    ///
    /// 幂等：sprite 与 prefab 已存在则**就地覆盖**（<c>SaveAsPrefabAsset</c> 保留 GUID），
    /// 因此重跑不会让已生成场景里的引用失效。
    ///
    /// 所有占位 sprite 都是 1×1 世界单位（PPU = 纹理边长），尺寸一律用 localScale 表达。
    ///
    /// 用法：<c>-executeMethod PaperCoffin.Editor.PlaceholderArtFactory.Run -quit</c>
    /// </summary>
    public static class PlaceholderArtFactory
    {
        /// <summary>prefab 与图集根目录。</summary>
        public const string ArtRoot = "Assets/_Project/Art/Placeholders";

        /// <summary>sprite 资产目录。</summary>
        public const string SpriteRoot = ArtRoot + "/Sprites";

        /// <summary>交互物所在层名。生成器会把 <c>InteractionManager</c> 的层遮罩设成这一层。</summary>
        public const string InteractableLayerName = "Interactable";

        /// <summary>子物体命名约定——Phase 6 的 <c>MansionBuilder</c> 依赖这些名字找零件。</summary>
        public const string QuadChildName = "Quad";
        public const string BlockChildName = "Block";
        public const string PupilChildName = "Pupil";
        public const string LabelChildName = "Label";

        /// <summary>sprite 资产名。</summary>
        public const string SpriteWhite = "PlaceholderWhite";
        public const string SpriteFalloffV = "PlaceholderFalloffV";
        public const string SpriteCircle = "PlaceholderCircle";
        public const string SpriteRing = "PlaceholderRing";

        private const string FontAssetPath = "Assets/_Project/Art/Fonts/PaperCoffinSC SDF.asset";
        private const string DataRoot = "Assets/_Project/Data";
        private static readonly string ResultPath =
            Path.Combine(Application.dataPath, "../.reports/placeholder_result.txt");

        // 渲染层次序：背景 < 眼睛 < 道具 < 门 < 掉落物 < 全部标签
        private const int OrderBackground = -100;
        private const int OrderEye = 0;
        private const int OrderProp = 5;
        private const int OrderDoor = 10;
        private const int OrderPickup = 20;
        private const int OrderLabel = 60;

        private const int TextureSize = 64;
        private const int WhiteTextureSize = 4;

        /// <summary>编辑器菜单入口。与批处理 <c>-executeMethod</c> 调用同一个实现（幂等，可重复点）。</summary>
        [MenuItem("PaperCoffin/生成占位美术")]
        public static void Run()
        {
            var log = new StringBuilder();
            var ok = false;

            try
            {
                ok = Build(log);
            }
            catch (Exception e)
            {
                log.AppendLine("EXCEPTION: " + e.GetType().Name + ": " + e.Message);
                log.AppendLine(e.StackTrace);
            }

            var report = new StringBuilder();
            report.AppendLine("PLACEHOLDER_RESULT=" + (ok ? "OK" : "FAIL"));
            report.Append(log);

            try
            {
                var dir = Path.GetDirectoryName(ResultPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                File.WriteAllText(ResultPath, report.ToString(), new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                Debug.LogError("[PlaceholderArtFactory] 报告写入失败：" + e.Message);
            }

            if (ok)
            {
                Debug.Log(report.ToString());
            }
            else
            {
                Debug.LogError(report.ToString());
            }
        }

        private static bool Build(StringBuilder log)
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
            if (font == null)
            {
                log.AppendLine("FAIL: 找不到 TMP 字体资产 " + FontAssetPath + "，请先跑 PaperCoffin/生成中文字体");
                return false;
            }

            EnsureFolder(ArtRoot);
            EnsureFolder(SpriteRoot);

            var interactableLayer = EnsureLayer(InteractableLayerName);
            log.AppendLine("interactable_layer=" + interactableLayer);

            var sprites = BuildSprites(log);
            if (sprites == null)
            {
                return false;
            }

            var prefabs = BuildPrefabs(log, font, sprites, interactableLayer);
            if (prefabs == null)
            {
                return false;
            }

            AssetDatabase.SaveAssets();

            var assigned = AssignPrefabs(log, prefabs, out var assignOk);
            if (!assignOk)
            {
                return false;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            return Verify(log, prefabs, assigned, font);
        }

        // ---------------------------------------------------------------- sprite 资产

        private sealed class PlaceholderSprites
        {
            public Sprite White;
            public Sprite FalloffV;
            public Sprite Circle;
            public Sprite Ring;
        }

        private static PlaceholderSprites BuildSprites(StringBuilder log)
        {
            var sprites = new PlaceholderSprites
            {
                White = EnsureSprite(SpriteWhite, WhiteTextureSize, (x, y) => new Color32(255, 255, 255, 255), log),
                FalloffV = EnsureSprite(SpriteFalloffV, TextureSize, FalloffSampler, log),
                Circle = EnsureSprite(SpriteCircle, TextureSize, CircleSampler, log),
                Ring = EnsureSprite(SpriteRing, TextureSize, RingSampler, log),
            };

            if (sprites.White == null || sprites.FalloffV == null || sprites.Circle == null || sprites.Ring == null)
            {
                log.AppendLine("FAIL: sprite 生成不完整");
                return null;
            }

            log.AppendLine("sprites=_/_");
            return sprites;
        }

        /// <summary>竖直衰减：顶行不透明、底行全透明（供氛围灯式全宽覆盖使用）。</summary>
        private static Color32 FalloffSampler(int x, int y)
        {
            var t = TextureSize <= 1 ? 1f : y / (float)(TextureSize - 1);
            return new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * t));
        }

        /// <summary>柔和圆点。</summary>
        private static Color32 CircleSampler(int x, int y)
        {
            var half = TextureSize * 0.5f;
            var dx = (x + 0.5f) - half;
            var dy = (y + 0.5f) - half;
            var d = Mathf.Sqrt(dx * dx + dy * dy) / half;
            var a = Mathf.Clamp01((0.98f - d) / 0.06f);
            return new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * a));
        }

        /// <summary>圆环（内外都透明）。</summary>
        private static Color32 RingSampler(int x, int y)
        {
            var half = TextureSize * 0.5f;
            var dx = (x + 0.5f) - half;
            var dy = (y + 0.5f) - half;
            var d = Mathf.Sqrt(dx * dx + dy * dy) / half;
            var outer = Mathf.Clamp01((0.94f - d) / 0.06f);
            var inner = Mathf.Clamp01((d - 0.64f) / 0.06f);
            var a = Mathf.Min(outer, inner);
            return new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * a));
        }

        private static Sprite EnsureSprite(string name, int size, Func<int, int, Color32> sampler, StringBuilder log)
        {
            var path = SpriteRoot + "/" + name + ".asset";
            var existing = LoadSprite(path);
            if (existing != null)
            {
                log.AppendLine("sprite=" + name + " reused");
                return existing;
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.name = name;

            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    pixels[(y * size) + x] = sampler(x, y);
                }
            }

            texture.SetPixels32(pixels);
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.Apply(false, false);

            AssetDatabase.CreateAsset(texture, path);

            // PPU = 边长 → 每个占位 sprite 都是 1×1 世界单位，尺寸改用 localScale 表达。
            var sprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                size,
                0,
                SpriteMeshType.FullRect);
            sprite.name = name;
            AssetDatabase.AddObjectToAsset(sprite, texture);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            var loaded = LoadSprite(path);
            log.AppendLine("sprite=" + name + " created " + (loaded != null ? "ok" : "FAIL"));
            return loaded;
        }

        private static Sprite LoadSprite(string path)
        {
            var all = AssetDatabase.LoadAllAssetsAtPath(path);
            if (all == null)
            {
                return null;
            }

            for (var i = 0; i < all.Length; i++)
            {
                var sprite = all[i] as Sprite;
                if (sprite != null)
                {
                    return sprite;
                }
            }

            return null;
        }

        // ---------------------------------------------------------------- prefab

        private sealed class PlaceholderPrefabs
        {
            public GameObject RoomBackgroundRoom;
            public GameObject RoomBackgroundCorridor;
            public GameObject RoomBackgroundCentralHall;
            public GameObject RoomLabel;
            public GameObject DoorHotspot;
            public GameObject KeyPickup;
            public GameObject BookReadable;
            public GameObject PuzzleBox;
            public GameObject PropLabeled;
            public GameObject PropRound;
            public readonly Dictionary<EyeKind, GameObject> Eyes = new Dictionary<EyeKind, GameObject>();

            public GameObject BackgroundFor(RoomDefinition room)
            {
                var name = PlaceholderSpec.BackgroundPrefabNameFor(room);
                if (name == PlaceholderSpec.PrefabNames.RoomBackgroundCorridor)
                {
                    return RoomBackgroundCorridor;
                }

                if (name == PlaceholderSpec.PrefabNames.RoomBackgroundCentralHall)
                {
                    return RoomBackgroundCentralHall;
                }

                return RoomBackgroundRoom;
            }
        }

        private static PlaceholderPrefabs BuildPrefabs(StringBuilder log, TMP_FontAsset font, PlaceholderSprites sprites, int interactableLayer)
        {
            var prefabs = new PlaceholderPrefabs
            {
                RoomBackgroundRoom = BuildRoomBackground(PlaceholderSpec.PrefabNames.RoomBackgroundRoom, PlaceholderSpec.RoomFill, sprites, log),
                RoomBackgroundCorridor = BuildRoomBackground(PlaceholderSpec.PrefabNames.RoomBackgroundCorridor, PlaceholderSpec.CorridorFill, sprites, log),
                RoomBackgroundCentralHall = BuildRoomBackground(PlaceholderSpec.PrefabNames.RoomBackgroundCentralHall, PlaceholderSpec.CentralHallFill, sprites, log),
                RoomLabel = BuildRoomLabel(font, log),
                DoorHotspot = BuildDoorHotspot(font, sprites, interactableLayer, log),
                KeyPickup = BuildKeyPickup(font, sprites, interactableLayer, log),
                BookReadable = BuildBookReadable(font, sprites, interactableLayer, log),
                PuzzleBox = BuildPuzzleBox(font, sprites, interactableLayer, log),
                PropLabeled = BuildProp(font, sprites, PlaceholderSpec.PrefabNames.PropLabeled, false, log),
                PropRound = BuildProp(font, sprites, PlaceholderSpec.PrefabNames.PropRound, true, log),
            };

            var eyeKinds = (EyeKind[])Enum.GetValues(typeof(EyeKind));
            for (var i = 0; i < eyeKinds.Length; i++)
            {
                prefabs.Eyes[eyeKinds[i]] = BuildEye(eyeKinds[i], font, sprites, log);
            }

            var expected = 10 + eyeKinds.Length;
            var built = CountPrefabs(prefabs);
            log.AppendLine("prefabs=" + built + "/" + expected);

            if (built != expected)
            {
                log.AppendLine("FAIL: prefab 生成不完整");
                return null;
            }

            return prefabs;
        }

        private static int CountPrefabs(PlaceholderPrefabs prefabs)
        {
            var count = 0;
            count += prefabs.RoomBackgroundRoom != null ? 1 : 0;
            count += prefabs.RoomBackgroundCorridor != null ? 1 : 0;
            count += prefabs.RoomBackgroundCentralHall != null ? 1 : 0;
            count += prefabs.RoomLabel != null ? 1 : 0;
            count += prefabs.DoorHotspot != null ? 1 : 0;
            count += prefabs.KeyPickup != null ? 1 : 0;
            count += prefabs.BookReadable != null ? 1 : 0;
            count += prefabs.PuzzleBox != null ? 1 : 0;
            count += prefabs.PropLabeled != null ? 1 : 0;
            count += prefabs.PropRound != null ? 1 : 0;

            foreach (var pair in prefabs.Eyes)
            {
                count += pair.Value != null ? 1 : 0;
            }

            return count;
        }

        private static GameObject BuildRoomBackground(string name, Color fill, PlaceholderSprites sprites, StringBuilder log)
        {
            var root = new GameObject(name);
            AddSprite(root.transform, PlaceholderArtFactory.QuadChildName, 0, sprites.White, fill, Vector2.one, OrderBackground);
            return SavePrefab(root, name, log);
        }

        private static GameObject BuildRoomLabel(TMP_FontAsset font, StringBuilder log)
        {
            var root = new GameObject(PlaceholderSpec.PrefabNames.RoomLabel);
            AddLabel(root.transform, font, "区域名", 0f, 0, OrderLabel);
            return SavePrefab(root, PlaceholderSpec.PrefabNames.RoomLabel, log);
        }

        private static GameObject BuildDoorHotspot(TMP_FontAsset font, PlaceholderSprites sprites, int layer, StringBuilder log)
        {
            const string name = PlaceholderSpec.PrefabNames.DoorHotspot;
            var root = new GameObject(name);
            root.layer = layer;

            var block = AddSprite(
                root.transform,
                BlockChildName,
                layer,
                sprites.White,
                PlaceholderSpec.DoorLockedColor,
                PlaceholderSpec.DoorHotspotSize,
                OrderDoor);

            AddLabel(root.transform, font, "D01 通行", PlaceholderSpec.DoorLabelOffsetY, layer, OrderLabel);
            AddBoxCollider(root, PlaceholderSpec.DoorHotspotSize);

            var hover = root.AddComponent<HoverHighlight>();
            Wire(hover, "spriteRenderer", block, log);
            Wire(hover, "normalColor", PlaceholderSpec.DoorLockedColor, log);
            Wire(hover, "highlightColor", Lighten(PlaceholderSpec.DoorLockedColor), log);

            var door = root.AddComponent<DoorInteractable>();
            Wire(door, "highlight", hover, log);

            var stateVisual = root.AddComponent<DoorStateVisual>();
            Wire(stateVisual, "cursorStateSource", door, log);
            Wire(stateVisual, "highlight", hover, log);
            Wire(stateVisual, "block", block, log);

            return SavePrefab(root, name, log);
        }

        private static GameObject BuildEye(EyeKind kind, TMP_FontAsset font, PlaceholderSprites sprites, StringBuilder log)
        {
            var name = PlaceholderSpec.EyePrefabName(kind);
            var root = new GameObject(name);

            AddSprite(root.transform, BlockChildName, 0, sprites.Circle, PlaceholderSpec.EyeFillColor, PlaceholderSpec.EyeSize, OrderEye);

            var pupilSize = PlaceholderSpec.PupilSize(kind);
            if (pupilSize != Vector2.zero)
            {
                AddSprite(root.transform, PupilChildName, 0, sprites.White, PlaceholderSpec.EyePupilColor, pupilSize, OrderEye + 1);
            }

            AddLabel(root.transform, font, EyeKindText.Describe(kind), PlaceholderSpec.EyeLabelOffsetY, 0, OrderLabel);
            return SavePrefab(root, name, log);
        }

        private static GameObject BuildKeyPickup(TMP_FontAsset font, PlaceholderSprites sprites, int layer, StringBuilder log)
        {
            const string name = PlaceholderSpec.PrefabNames.KeyPickup;
            var root = new GameObject(name);
            root.layer = layer;

            var block = AddSprite(
                root.transform,
                BlockChildName,
                layer,
                sprites.White,
                new Color(0.87f, 0.82f, 0.36f, 1f),
                PlaceholderSpec.ItemPickupSize,
                OrderPickup);

            AddLabel(root.transform, font, "钥匙", PlaceholderSpec.ItemLabelOffsetY, layer, OrderLabel);
            AddBoxCollider(root, new Vector2(0.8f, 0.8f));

            var hover = root.AddComponent<HoverHighlight>();
            Wire(hover, "spriteRenderer", block, log);
            Wire(hover, "normalColor", block.color, log);
            Wire(hover, "highlightColor", Lighten(block.color), log);

            var pickup = root.AddComponent<KeyPickupInteractable>();
            Wire(pickup, "highlight", hover, log);

            return SavePrefab(root, name, log);
        }

        private static GameObject BuildBookReadable(TMP_FontAsset font, PlaceholderSprites sprites, int layer, StringBuilder log)
        {
            const string name = PlaceholderSpec.PrefabNames.BookReadable;
            var root = new GameObject(name);
            root.layer = layer;

            var block = AddSprite(
                root.transform,
                BlockChildName,
                layer,
                sprites.White,
                PlaceholderSpec.ReadableColor,
                PlaceholderSpec.ReadableSize,
                OrderPickup);

            AddLabel(root.transform, font, PlaceholderSpec.ReadableLabel, PlaceholderSpec.ReadableLabelOffsetY, layer, OrderLabel);
            AddBoxCollider(root, new Vector2(1.2f, 0.9f));

            var hover = root.AddComponent<HoverHighlight>();
            Wire(hover, "spriteRenderer", block, log);
            Wire(hover, "normalColor", block.color, log);
            Wire(hover, "highlightColor", Lighten(block.color), log);

            var readable = root.AddComponent<ReadableInteractable>();
            Wire(readable, "highlight", hover, log);

            return SavePrefab(root, name, log);
        }

        private static GameObject BuildPuzzleBox(TMP_FontAsset font, PlaceholderSprites sprites, int layer, StringBuilder log)
        {
            const string name = PlaceholderSpec.PrefabNames.PuzzleBox;
            var root = new GameObject(name);
            root.layer = layer;

            var block = AddSprite(
                root.transform,
                BlockChildName,
                layer,
                sprites.White,
                PlaceholderSpec.PuzzleBoxColor,
                PlaceholderSpec.PuzzleBoxSize,
                OrderPickup);

            AddLabel(root.transform, font, PlaceholderSpec.PuzzleBoxLabel, PlaceholderSpec.PuzzleBoxLabelOffsetY, layer, OrderLabel);
            AddBoxCollider(root, new Vector2(1.6f, 1.6f));

            var hover = root.AddComponent<HoverHighlight>();
            Wire(hover, "spriteRenderer", block, log);
            Wire(hover, "normalColor", block.color, log);
            Wire(hover, "highlightColor", Lighten(block.color), log);

            var box = root.AddComponent<PuzzleBoxInteractable>();
            Wire(box, "highlight", hover, log);

            return SavePrefab(root, name, log);
        }

        private static GameObject BuildProp(TMP_FontAsset font, PlaceholderSprites sprites, string name, bool round, StringBuilder log)
        {
            var root = new GameObject(name);
            AddSprite(root.transform, BlockChildName, 0, round ? sprites.Circle : sprites.White, Color.white, Vector2.one, OrderProp);
            AddLabel(root.transform, font, "道具", 0.7f, 0, OrderLabel);
            return SavePrefab(root, name, log);
        }

        private static SpriteRenderer AddSprite(Transform parent, string name, int layer, Sprite sprite, Color color, Vector2 size, int order)
        {
            var go = new GameObject(name);
            go.layer = layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);

            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = color;
            renderer.sortingOrder = order;
            return renderer;
        }

        private static TextMeshPro AddLabel(Transform parent, TMP_FontAsset font, string text, float localY, int layer, int order)
        {
            var go = new GameObject(LabelChildName);
            go.layer = layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, localY, 0f);

            var label = go.AddComponent<TextMeshPro>();
            label.font = font;
            label.text = text;
            label.fontSize = PlaceholderSpec.LabelFontSize;
            label.alignment = TextAlignmentOptions.Center;
            label.color = PlaceholderSpec.LabelColor;
            label.sortingOrder = order;

            // 矩形给够宽，避免长门名被折行（世界文字不设自动换行开关，跨版本 API 名不同）。
            label.rectTransform.sizeDelta = new Vector2(14f, 2f);
            return label;
        }

        private static void AddBoxCollider(GameObject root, Vector2 size)
        {
            var collider = root.AddComponent<BoxCollider2D>();
            collider.size = size;
            collider.offset = Vector2.zero;
            collider.isTrigger = true;
        }

        private static GameObject SavePrefab(GameObject root, string name, StringBuilder log)
        {
            var path = ArtRoot + "/" + name + ".prefab";
            PrefabUtility.SaveAsPrefabAsset(root, path);
            UnityEngine.Object.DestroyImmediate(root);

            var saved = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            log.AppendLine("prefab=" + name + " " + (saved != null ? "ok" : "FAIL"));
            return saved;
        }

        // ---------------------------------------------------------------- 引用回填（替换契约）

        private static bool AssignPrefabs(StringBuilder log, PlaceholderPrefabs prefabs, out bool ok)
        {
            ok = false;

            var layout = AssetDatabase.LoadAssetAtPath<MansionLayout>(DataRoot + "/MansionLayout.asset");
            if (layout == null)
            {
                log.AppendLine("FAIL: 找不到 " + DataRoot + "/MansionLayout.asset，请先跑 PaperCoffin/生成宅院数据");
                return false;
            }

            var roomsAssigned = 0;
            if (layout.rooms != null)
            {
                for (var i = 0; i < layout.rooms.Length; i++)
                {
                    var room = layout.rooms[i];
                    if (room == null)
                    {
                        continue;
                    }

                    room.backgroundPrefab = prefabs.BackgroundFor(room);
                    EditorUtility.SetDirty(room);
                    roomsAssigned += room.backgroundPrefab != null ? 1 : 0;
                }
            }

            var doorsAssigned = 0;
            if (layout.doors != null)
            {
                for (var i = 0; i < layout.doors.Length; i++)
                {
                    var door = layout.doors[i];
                    if (door == null)
                    {
                        continue;
                    }

                    door.propPrefab = prefabs.DoorHotspot;
                    EditorUtility.SetDirty(door);
                    doorsAssigned += door.propPrefab != null ? 1 : 0;
                }
            }

            var itemsAssigned = 0;
            if (layout.items != null)
            {
                for (var i = 0; i < layout.items.Length; i++)
                {
                    var item = layout.items[i];
                    if (item == null)
                    {
                        continue;
                    }

                    item.pickupPrefab = prefabs.KeyPickup;
                    EditorUtility.SetDirty(item);
                    itemsAssigned += item.pickupPrefab != null ? 1 : 0;
                }
            }

            var puzzlesAssigned = 0;
            if (layout.puzzles != null)
            {
                for (var i = 0; i < layout.puzzles.Length; i++)
                {
                    var puzzle = layout.puzzles[i];
                    if (puzzle == null)
                    {
                        continue;
                    }

                    puzzle.boxPrefab = prefabs.PuzzleBox;
                    EditorUtility.SetDirty(puzzle);
                    puzzlesAssigned += puzzle.boxPrefab != null ? 1 : 0;
                }
            }

            var readablesAssigned = 0;
            if (layout.readables != null)
            {
                for (var i = 0; i < layout.readables.Length; i++)
                {
                    var readable = layout.readables[i];
                    if (readable == null)
                    {
                        continue;
                    }

                    readable.bookPrefab = prefabs.BookReadable;
                    EditorUtility.SetDirty(readable);
                    readablesAssigned += readable.bookPrefab != null ? 1 : 0;
                }
            }

            log.AppendLine("rooms_assigned=" + roomsAssigned + "/" + SafeLength(layout.rooms));
            log.AppendLine("doors_assigned=" + doorsAssigned + "/" + SafeLength(layout.doors));
            log.AppendLine("items_assigned=" + itemsAssigned + "/" + SafeLength(layout.items));
            log.AppendLine("puzzles_assigned=" + puzzlesAssigned + "/" + SafeLength(layout.puzzles));
            log.AppendLine("readables_assigned=" + readablesAssigned + "/" + SafeLength(layout.readables));

            ok = roomsAssigned == SafeLength(layout.rooms)
                 && doorsAssigned == SafeLength(layout.doors)
                 && itemsAssigned == SafeLength(layout.items)
                 && puzzlesAssigned == SafeLength(layout.puzzles)
                 && readablesAssigned == SafeLength(layout.readables);

            if (!ok)
            {
                log.AppendLine("FAIL: 有资源未回填 prefab");
            }

            return ok;
        }

        private static int SafeLength<T>(T[] array)
        {
            return array != null ? array.Length : 0;
        }

        /// <summary>
        /// "Assets/..." 资产路径 → 磁盘绝对路径。
        /// 不要写成 path.Replace("Assets", ...)：那会拼出 "PaperCoffin//_Project/..."，
        /// 双斜杠在 .NET Framework 的 File.Exists 下会被判为不存在（不是 .NET Core 的宽松规则）。
        /// </summary>
        private static string ToAbsolutePath(string assetPath)
        {
            return Application.dataPath + assetPath.Substring("Assets".Length);
        }

        // ---------------------------------------------------------------- 自检

        private static bool Verify(StringBuilder log, PlaceholderPrefabs prefabs, bool assigned, TMP_FontAsset font)
        {
            var ok = assigned;
            var layout = AssetDatabase.LoadAssetAtPath<MansionLayout>(DataRoot + "/MansionLayout.asset");

            // prefab 资产确实落盘，且都在交互层约定的位置。
            var names = new List<string>
            {
                PlaceholderSpec.PrefabNames.RoomBackgroundRoom,
                PlaceholderSpec.PrefabNames.RoomBackgroundCorridor,
                PlaceholderSpec.PrefabNames.RoomBackgroundCentralHall,
                PlaceholderSpec.PrefabNames.RoomLabel,
                PlaceholderSpec.PrefabNames.DoorHotspot,
                PlaceholderSpec.PrefabNames.KeyPickup,
                PlaceholderSpec.PrefabNames.BookReadable,
                PlaceholderSpec.PrefabNames.PuzzleBox,
                PlaceholderSpec.PrefabNames.PropLabeled,
                PlaceholderSpec.PrefabNames.PropRound,
            };

            var eyeKinds = (EyeKind[])Enum.GetValues(typeof(EyeKind));
            for (var i = 0; i < eyeKinds.Length; i++)
            {
                names.Add(PlaceholderSpec.EyePrefabName(eyeKinds[i]));
            }

            var missing = 0;
            for (var i = 0; i < names.Count; i++)
            {
                var path = ArtRoot + "/" + names[i] + ".prefab";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null
                    && File.Exists(ToAbsolutePath(path)))
                {
                    continue;
                }

                missing++;
                log.AppendLine("MISSING_PREFAB=" + names[i]);
            }

            if (missing > 0)
            {
                ok = false;
            }

            log.AppendLine("prefab_files_missing=" + missing);

            // propId 覆盖自检：数据里出现过的 propId 必须都有归属（专属 prefab 或道具表）。
            var unhandled = new List<string>();
            if (layout != null && layout.rooms != null)
            {
                for (var i = 0; i < layout.rooms.Length; i++)
                {
                    var room = layout.rooms[i];
                    if (room == null || room.propIds == null)
                    {
                        continue;
                    }

                    for (var p = 0; p < room.propIds.Length; p++)
                    {
                        var propId = room.propIds[p];
                        if (IsHandledPropId(propId))
                        {
                            continue;
                        }

                        if (!unhandled.Contains(propId))
                        {
                            unhandled.Add(propId);
                        }
                    }
                }
            }

            log.AppendLine("unhandled_prop_ids=" + unhandled.Count + " [" + string.Join(", ", unhandled.ToArray()) + "]");
            if (unhandled.Count > 0)
            {
                ok = false;
            }

            // 字形自检：走查要显示的每一个字，字体里都得有，否则画面是方块。
            var probe = CollectGlyphProbe(layout);
            var probeChars = new HashSet<char>();
            for (var i = 0; i < probe.Count; i++)
            {
                var s = probe[i];
                if (string.IsNullOrEmpty(s))
                {
                    continue;
                }

                for (var c = 0; c < s.Length; c++)
                {
                    probeChars.Add(s[c]);
                }
            }

            var missingGlyphs = new List<char>();
            foreach (var c in probeChars)
            {
                // tryAddCharacter = true：字体资产是 Dynamic 模式、图集初始为空，
                // 不带这个参数 HasCharacter 会对所有字都返回 false（运行时渲染时才按需入图集）。
                if (font.HasCharacter(c, false, true))
                {
                    continue;
                }

                missingGlyphs.Add(c);
            }

            log.AppendLine("glyph_probe_chars=" + probeChars.Count + " missing=" + missingGlyphs.Count);
            if (missingGlyphs.Count > 0)
            {
                log.AppendLine("MISSING_GLYPHS=" + new string(missingGlyphs.ToArray()));
            }

            log.AppendLine("VERIFY=" + (ok ? "OK" : "FAIL"));
            return ok;
        }

        private static bool IsHandledPropId(string propId)
        {
            if (string.IsNullOrEmpty(propId))
            {
                return false;
            }

            EyeKind kind;
            if (PlaceholderSpec.TryParseEyePropId(propId, out kind))
            {
                return true;
            }

            if (string.Equals(propId, "organbox", StringComparison.Ordinal)
                || string.Equals(propId, "readable_book", StringComparison.Ordinal)
                || string.Equals(propId, "phone", StringComparison.Ordinal)
                || string.Equals(propId, "skull_visual", StringComparison.Ordinal)
                || string.Equals(propId, "ritual_site", StringComparison.Ordinal)
                || propId == "key_bedroom_pickup")
            {
                return true;
            }

            // MMVP 玩法道具与各房间读物由 MansionBuilder 专项构建
            // （天平 / 上锁盒 / 通用拾取 / 读物），不需要本工厂生成 prefab，但属于合法 propId。
            if (propId.StartsWith("pickup_", StringComparison.Ordinal)
                || propId.StartsWith("chest_", StringComparison.Ordinal)
                || propId.StartsWith("readable_", StringComparison.Ordinal)
                || string.Equals(propId, "scale", StringComparison.Ordinal))
            {
                return true;
            }

            PlaceholderSpec.PropSpec spec;
            return PlaceholderSpec.TryGetProp(propId, out spec);
        }

        private static List<string> CollectGlyphProbe(MansionLayout layout)
        {
            var probe = new List<string>();

            if (layout == null)
            {
                return probe;
            }

            var eyeKinds = (EyeKind[])Enum.GetValues(typeof(EyeKind));
            for (var i = 0; i < eyeKinds.Length; i++)
            {
                probe.Add(EyeKindText.Describe(eyeKinds[i]));
            }

            for (var i = 0; i < PlaceholderSpec.PropIds().Length; i++)
            {
                PlaceholderSpec.PropSpec spec;
                if (PlaceholderSpec.TryGetProp(PlaceholderSpec.PropIds()[i], out spec))
                {
                    probe.Add(spec.DisplayName);
                }
            }

            probe.Add(PlaceholderSpec.PuzzleBoxLabel);
            probe.Add(PlaceholderSpec.ReadableLabel);

            if (layout.rooms != null)
            {
                for (var i = 0; i < layout.rooms.Length; i++)
                {
                    if (layout.rooms[i] != null)
                    {
                        probe.Add(layout.rooms[i].displayName);
                    }
                }
            }

            if (layout.doors != null)
            {
                for (var i = 0; i < layout.doors.Length; i++)
                {
                    probe.Add(PlaceholderSpec.DoorLabel(layout.doors[i], layout));
                }
            }

            if (layout.items != null)
            {
                for (var i = 0; i < layout.items.Length; i++)
                {
                    if (layout.items[i] != null)
                    {
                        probe.Add(layout.items[i].displayName);
                        probe.Add(layout.items[i].description);
                    }
                }
            }

            if (layout.readables != null)
            {
                for (var i = 0; i < layout.readables.Length; i++)
                {
                    var readable = layout.readables[i];
                    if (readable == null || readable.pages == null)
                    {
                        continue;
                    }

                    for (var p = 0; p < readable.pages.Length; p++)
                    {
                        probe.Add(readable.pages[p]);
                    }
                }
            }

            // 走查里会看到的固定文案（HUD / 面板 / 结束画面）。
            probe.Add("应用退出");
            probe.Add("信号不稳，请重试");
            probe.Add("EEG 信号中断 · 已切换模拟模式");
            probe.Add("盒中有一把钥匙");
            probe.Add("红纸封死，撕不开");
            probe.Add("点两颗瞳眼交换位置");
            probe.Add("缺：");
            probe.Add("重新开始");
            probe.Add("退出");
            probe.Add("背包是空的。选择一件物品查看说明。关闭物品钥匙 ×B");
            probe.Add("香火断了。");
            probe.Add("宅子里又空静下来。");

            // MMVP 面板与提示字库：天平 / 盒子 / 拾取 / 香炉提示（读物与物品名已在上方覆盖）。
            probe.Add("天平置换关闭左盘右盘（空）得到了一张白纸糊住了你的视线");
            probe.Add("拾取：无法拾取。盒子已经空了。盒子锁着。需要：打开了，得到：、×卧室盒子主厅盒子");
            probe.Add("口诀：置等价之筹于衡之一端，以所欲得之物之一分置于他端。两端需要放不同的物品。两端各放一件物品，才能置换。这两件物品不能置换。口诀说：一端放灵眼，另一端放想要之物的碎片。材料不足。这件物品不属于天平，放上去也没有意义。你还没有这件物品。两端都已放了物品，先取下一端。无法放置。天平还无法使用。");
            probe.Add("这里无法插香。这里没有香炉。香炉已插满（/ 支）。没有香了。香可以在祠堂、天井等地找到。隔壁（）燃着香，这里点不着——香火跳到隔壁去了。插了一支香（本室/ 支）。这里现在是你的存档点与聚气点。");

            // P5-P7 对峙 / 电话 / 仪式 / 结局面板字库。
            probe.Add("举起蜡烛画圆睛画闭睛开启再想想为纸人点睛。你想画怎样的眼睛？瞳它扑了上来仪式台电话骷髅头");
            probe.Add("←→");
            probe.Add("不要闭眼。看着它。盯住每一处闪烁，直到它崩开。别眨眼，撑住。看别处了！盯住闪烁区！纸灵退去了。电话安静得反常。中央走廊的电话响了。铃声里，像有什么在很低地吼。你接起电话。听筒里没有声音，可走廊那头，有什么正慢慢走过来。电话下方的地上，多了一颗骷髅头。骷髅头在你眼前碎成了粉。有什么东西，从关着它的房间里出来了。纸灵退去了，地上留下一张红纸。好像还少了点东西（还缺：）。仪式已经完成。打开禁忌之门，将致纸灵嗔怒无常，是否开启？你猛地惊醒，回到香火旁。一切又回到了原点。你为纸人点上圆睛。宅子里，响起了第一声笑。你为纸人点上闭睛。香火升起，宅子终于安静。30 s这里过不去电话在响，先接电话。");
            return probe;
        }

        // ---------------------------------------------------------------- 小工具

        private static Color Lighten(Color color)
        {
            return new Color(
                Mathf.Lerp(color.r, 1f, 0.25f),
                Mathf.Lerp(color.g, 1f, 0.25f),
                Mathf.Lerp(color.b, 1f, 0.25f),
                color.a);
        }

        /// <summary>写私有 <c>[SerializeField]</c> 字段。生成器零拖拽的唯一手段。</summary>
        private static void Wire(UnityEngine.Object target, string fieldName, UnityEngine.Object value, StringBuilder log)
        {
            if (target == null)
            {
                log.AppendLine("WIRE_FAIL=" + fieldName + " target_null");
                return;
            }

            var so = new SerializedObject(target);
            var property = so.FindProperty(fieldName);
            if (property == null)
            {
                log.AppendLine("WIRE_FAIL=" + target.name + "." + fieldName + " no_such_field");
                return;
            }

            property.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Wire(UnityEngine.Object target, string fieldName, Color value, StringBuilder log)
        {
            var so = new SerializedObject(target);
            var property = so.FindProperty(fieldName);
            if (property == null)
            {
                log.AppendLine("WIRE_FAIL=" + target.name + "." + fieldName + " no_such_field");
                return;
            }

            property.colorValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                return;
            }

            var parent = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(parent))
            {
                parent = parent.Replace('\\', '/');
            }

            var leaf = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            {
                EnsureFolder(parent);
            }

            AssetDatabase.CreateFolder(parent, leaf);
        }

        /// <summary>确保工程里有这个层，返回层号。层已存在则直接返回。</summary>
        private static int EnsureLayer(string layerName)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0)
            {
                return 0;
            }

            var so = new SerializedObject(assets[0]);
            var layers = so.FindProperty("layers");
            if (layers == null)
            {
                return 0;
            }

            for (var i = 0; i < layers.arraySize; i++)
            {
                if (layers.GetArrayElementAtIndex(i).stringValue == layerName)
                {
                    return i;
                }
            }

            // 0–7 是 Unity 内置层，只能从 8 开始占。
            for (var i = 8; i < layers.arraySize; i++)
            {
                var property = layers.GetArrayElementAtIndex(i);
                if (!string.IsNullOrEmpty(property.stringValue))
                {
                    continue;
                }

                property.stringValue = layerName;
                so.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
                return i;
            }

            return 0;
        }
    }
}
