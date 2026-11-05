using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PaperCoffin.MVP
{
    // ======================================================================
    // 完整存档（融合郑瑞航 SaveManager 的设计）
    // - 插香 = 存档点；死亡 = 回到最近一次插香处
    // - 存档为单个 JSON，落在 persistentDataPath，跨会话可「继续游戏」
    // - GameState 里的 Dictionary/HashSet 不能直接 JsonUtility，用 DTO 映射
    // ======================================================================
    [Serializable]
    public class MvpSavePair
    {
        public string k;
        public int v;
    }

    [Serializable]
    public class MvpSaveFloatPair
    {
        public string k;
        public float v;
    }

    [Serializable]
    public class MvpSaveData
    {
        public int version = 3;
        public string savedAt;
        public string spawnRoom;
        public string room;
        public int facing;
        public int heart;
        public int heartMax;
        public float warmth;
        public float warmthBase;
        public bool ghostReleased;
        public bool phoneRinging;
        public bool phonePicked;
        public bool centralHallOpened;
        public bool ritualDone;
        public int confrontTeaching;
        public List<MvpSavePair> items = new List<MvpSavePair>();
        public List<MvpSaveFloatPair> incense = new List<MvpSaveFloatPair>();
        public List<string> doors = new List<string>();
        public List<string> flags = new List<string>();
    }

    public static class MVPSave
    {
        const string FileName = "papercoffin_v3_save.json";

        public static string FilePath
        {
            get { return Path.Combine(Application.persistentDataPath, FileName); }
        }

        public static bool HasSave
        {
            get
            {
                try { return File.Exists(FilePath); }
                catch { return false; }
            }
        }

        public static string LastSavedAt { get; private set; }

        public static void Delete()
        {
            try
            {
                if (File.Exists(FilePath)) File.Delete(FilePath);
                LastSavedAt = null;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SAVE] 删除存档失败：" + e.Message);
            }
        }

        public static void Save(GameState st, string spawnRoom)
        {
            if (st == null) return;
            try
            {
                var data = new MvpSaveData
                {
                    savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    spawnRoom = string.IsNullOrEmpty(spawnRoom) ? st.currentRoom.ToString() : spawnRoom,
                    room = st.currentRoom.ToString(),
                    facing = (int)st.facing,
                    heart = st.heart,
                    heartMax = st.heartMax,
                    warmth = st.warmth,
                    warmthBase = st.warmthBase,
                    ghostReleased = st.ghostReleased,
                    phoneRinging = st.phoneRinging,
                    phonePicked = st.phonePicked,
                    centralHallOpened = st.centralHallOpened,
                    ritualDone = st.ritualDone,
                    confrontTeaching = st.confrontTeaching
                };

                foreach (var kv in st.items)
                    data.items.Add(new MvpSavePair { k = kv.Key.ToString(), v = kv.Value });
                foreach (var kv in st.incenseTimers)
                    data.incense.Add(new MvpSaveFloatPair { k = kv.Key, v = kv.Value });
                foreach (var d in st.doors) data.doors.Add(d);
                foreach (var f in st.flags) data.flags.Add(f);

                var dir = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(FilePath, JsonUtility.ToJson(data, true));
                LastSavedAt = data.savedAt;
                Debug.Log($"[SAVE] 已存档 {data.room} @ {data.savedAt} -> {FilePath}");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SAVE] 存档失败：" + e.Message);
            }
        }

        /// <summary>读档并应用到 GameState。无档 / 旧档 / 已通关档返回 false。</summary>
        public static bool Load(GameState st, out string spawnRoom, out RoomId room, out Direction facing)
        {
            spawnRoom = null;
            room = RoomId.StartingBedroom;
            facing = Direction.North;
            if (st == null || !HasSave) return false;

            try
            {
                var data = JsonUtility.FromJson<MvpSaveData>(File.ReadAllText(FilePath));
                if (data == null || data.version < 3) return false;
                if (data.ritualDone) { Delete(); return false; }
                if (!Enum.TryParse(data.room, out room)) return false;
                if (room == RoomId.Gate) return false;
                if (!Enum.TryParse(data.spawnRoom, out RoomId parsedSpawn)) parsedSpawn = RoomId.StartingBedroom;
                spawnRoom = parsedSpawn.ToString();
                facing = (Direction)Mathf.Clamp(data.facing, 0, 3);

                st.Reset();
                st.currentRoom = room;
                st.facing = facing;
                st.heartMax = Mathf.Clamp(data.heartMax <= 0 ? 3 : data.heartMax, 1, 5);
                st.heart = Mathf.Clamp(data.heart, 1, st.heartMax);
                st.warmth = Mathf.Clamp(data.warmth, 0f, 100f);
                st.warmthBase = Mathf.Clamp(data.warmthBase <= 0f ? 50f : data.warmthBase, 0f, 100f);
                st.ghostReleased = data.ghostReleased;
                st.phoneRinging = data.phoneRinging;
                st.phonePicked = data.phonePicked;
                st.centralHallOpened = data.centralHallOpened;
                st.ritualDone = data.ritualDone;
                st.confrontTeaching = data.confrontTeaching;

                foreach (var p in data.items)
                {
                    if (p == null || string.IsNullOrEmpty(p.k)) continue;
                    if (Enum.TryParse(p.k, out ItemId id) && p.v > 0) st.items[id] = p.v;
                }
                foreach (var p in data.incense)
                {
                    if (p == null || string.IsNullOrEmpty(p.k) || p.v <= 0f) continue;
                    if (Enum.TryParse(p.k, out RoomId _)) st.incenseTimers[p.k] = p.v;
                }
                foreach (var d in data.doors) if (!string.IsNullOrEmpty(d)) st.doors.Add(d);
                foreach (var f in data.flags) if (!string.IsNullOrEmpty(f)) st.flags.Add(f);

                LastSavedAt = data.savedAt;
                Debug.Log($"[SAVE] 已读档 {data.room} @ {data.savedAt}，道具 {st.items.Count} 种，标记 {st.flags.Count} 个");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SAVE] 读档失败：" + e.Message);
                return false;
            }
        }

        /// <summary>开场页用：不改变游戏状态，只读存档摘要。</summary>
        public static bool TryGetSummary(out string summary)
        {
            summary = null;
            if (!HasSave) return false;
            try
            {
                var data = JsonUtility.FromJson<MvpSaveData>(File.ReadAllText(FilePath));
                if (data == null || data.version < 3 || data.ritualDone) return false;
                string room = data.room;
                if (Enum.TryParse(data.room, out RoomId rid) && MapData.Rooms.TryGetValue(rid, out RoomDef def))
                    room = def.displayName;
                summary = $"继续上次进度 · {room} · {data.savedAt}";
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
