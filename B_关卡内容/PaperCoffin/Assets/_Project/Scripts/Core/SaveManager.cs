using System;
using System.Collections.Generic;
using System.IO;
using PaperCoffin.Game.UI;
using UnityEngine;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 存档与回档（MMVP 4.3 / 5.9.3）：插香 = 存档；死亡 = 回到最近插香处。
    ///
    /// GameState 的 Dictionary/HashSet 不能直接 JsonUtility，故用 DTO 映射。
    /// 存档为单个 JSON（persistentDataPath/mmvp_save.json），每次插香覆盖。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SaveManager : MonoBehaviour
    {
        [Serializable]
        public sealed class StringIntPair
        {
            public string key;
            public int value;
        }

        [Serializable]
        public sealed class StringFloatPair
        {
            public string key;
            public float value;
        }

        [Serializable]
        public sealed class StringBoolPair
        {
            public string key;
            public bool value;
        }

        [Serializable]
        public sealed class PuzzleLayoutPair
        {
            public string key;
            public int[] layout;
        }

        [Serializable]
        public sealed class SaveData
        {
            public string currentRoomId;
            public string lastIncenseRoomId;
            public List<string> keys = new List<string>();
            public List<StringIntPair> items = new List<StringIntPair>();
            public List<string> flags = new List<string>();
            public List<StringBoolPair> doorOpen = new List<StringBoolPair>();
            public List<string> visitedRooms = new List<string>();
            public List<PuzzleLayoutPair> puzzleLayouts = new List<PuzzleLayoutPair>();
            public List<string> solvedPuzzles = new List<string>();
            public int composure;
            public float warmth;
            public float warmthBaseline;
            public int composureCap;
            public string runToken;
            public List<StringIntPair> incenseCount = new List<StringIntPair>();
            public List<StringFloatPair> incenseRemain = new List<StringFloatPair>();
        }

        [SerializeField]
        private GameStateManager stateManager;

        [SerializeField]
        private UIManager uiManager;

        [SerializeField]
        private string saveFileName = "mmvp_save.json";

        /// <summary>本局唯一令牌。写入存档，读档时若不匹配当前局则视为旧档（防跨会话读档）。</summary>
        private string runToken = System.Guid.NewGuid().ToString();

        /// <summary>当前局的 runToken（跨会话脏档判定用，测试可读取）。</summary>
        public string GetRunToken()
        {
            return runToken;
        }

        /// <summary>存档完整路径（测试可覆写，避免污染真实存档）。</summary>
        public string SavePath { get; set; }

        public void Bind(GameStateManager manager)
        {
            stateManager = manager;
        }

        private void Awake()
        {
            if (string.IsNullOrEmpty(SavePath))
            {
                SavePath = Path.Combine(Application.persistentDataPath, saveFileName);
            }
        }

        private void OnEnable()
        {
            // 只有「主动插香」写存档；燃尽只改变香火状态，不覆盖回档点。
            GameEvents.IncensePlaced += HandleIncensePlaced;
            GameEvents.PlayerDied += HandlePlayerDied;
        }

        private void OnDisable()
        {
            GameEvents.IncensePlaced -= HandleIncensePlaced;
            GameEvents.PlayerDied -= HandlePlayerDied;
        }

        private void HandleIncensePlaced(string roomId)
        {
            Save();
        }

        private void HandlePlayerDied()
        {
            Respawn();
        }

        public bool HasSave()
        {
            return !string.IsNullOrEmpty(SavePath) && File.Exists(SavePath);
        }

        /// <summary>把当前 GameState 写盘。</summary>
        public void Save()
        {
            var state = stateManager != null ? stateManager.State : null;
            if (state == null || string.IsNullOrEmpty(SavePath))
            {
                return;
            }

            var data = Capture(state);
            try
            {
                var dir = Path.GetDirectoryName(SavePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                File.WriteAllText(SavePath, JsonUtility.ToJson(data, true));
            }
            catch (Exception e)
            {
                Debug.LogError("[PaperCoffin] 存档写入失败：" + e.Message, this);
            }
        }

        /// <summary>读档并应用到 GameState。无档、或档属上一局（runToken 不匹配）返回 false。</summary>
        public bool Load()
        {
            return LoadInternal(false);
        }

        /// <summary>
        /// 主菜单「继续游戏」专用：跨会话读档。
        ///
        /// <see cref="Load"/> 会拒绝 runToken 不匹配的存档（防止死亡时把上一局进度读回来），
        /// 但主菜单的「继续」本来就该读上一次运行留下的档——这里放宽令牌检查，
        /// 并把该档的令牌接管为本局令牌，后续死亡回档仍然读写同一份存档。
        /// </summary>
        public bool LoadForContinue()
        {
            return LoadInternal(true);
        }

        private bool LoadInternal(bool allowCrossSession)
        {
            var state = stateManager != null ? stateManager.State : null;
            if (state == null || !HasSave())
            {
                return false;
            }

            try
            {
                var data = JsonUtility.FromJson<SaveData>(File.ReadAllText(SavePath));
                // 跨会话隐患修复：上局残留的存档若被本局死亡读回，玩家会凭空获得上一局进度。
                // runToken 不匹配当前局 → 视为旧档，删掉并当作无档处理。
                if (!string.Equals(data.runToken, runToken, System.StringComparison.Ordinal))
                {
                    if (!allowCrossSession)
                    {
                        DeleteSave();
                        return false;
                    }

                    // 继续游戏：沿用存档里的令牌，让本局的死亡回档落在同一份档上。
                    runToken = data.runToken;
                }

                Apply(state, data);
                GameEvents.RaiseSaveLoaded();
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[PaperCoffin] 读档失败：" + e.Message, this);
                return false;
            }
        }

        /// <summary>
        /// 只读取存档内容（不应用、不改令牌），供主菜单显示「继续」摘要。
        /// 无档或解析失败返回 null。
        /// </summary>
        public SaveData Peek()
        {
            if (!HasSave())
            {
                return null;
            }

            try
            {
                return JsonUtility.FromJson<SaveData>(File.ReadAllText(SavePath));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PaperCoffin] 存档摘要读取失败：" + e.Message, this);
                return null;
            }
        }

        /// <summary>删除存档（重新开始）。</summary>
        public void DeleteSave()
        {
            if (HasSave())
            {
                File.Delete(SavePath);
            }
        }

        /// <summary>
        /// 死亡回档：有档读档回最近插香处，无档回起始房间。
        /// 重生心气回初始、积温回基态（死亡惩罚是丢失插香后的进度）。
        /// </summary>
        public void Respawn()
        {
            var state = stateManager != null ? stateManager.State : null;
            if (state == null || stateManager == null)
            {
                return;
            }

            var loaded = Load();
            if (!loaded)
            {
                // 没有存档 = 回到原点：不能只搬房间而保留钥匙 / 道具 / 门状态，
                // 否则无档死亡反而能带着进度重来。先清回初始态，再落到起始房间。
                state.Reset();
                GameEvents.RaiseSaveLoaded();
            }

            // 死亡惩罚（重做）：
            // ① 每次死亡心气上限永久 −1（最低 1），不再免费满血到 3；
            // ② 重生回到「新的上限」，而非初始值——死亡只让你「回退一格」的天花板，
            //    不再像旧版那样死亡等于一次免费满血回档。
            var previousCap = state.composureCap;
            state.composureCap = Mathf.Max(1, state.composureCap - 1);
            state.composure = state.composureCap;
            state.warmth = state.warmthBaseline;

            var roomId = loaded && !string.IsNullOrEmpty(state.lastIncenseRoomId)
                ? state.lastIncenseRoomId
                : stateManager.Layout.startRoomId;
            stateManager.MoveTo(roomId, null);

            // 死亡惩罚（上限 −1）必须落盘，否则下次读档会拿回旧上限、惩罚不累积。
            // 只在确有存档时回写（无档死亡走 Reset，不该凭空造一个存档点）。
            if (loaded)
            {
                Save();
            }

            if (uiManager != null)
            {
                // 死亡时可能还开着书 / 背包 / 天平；不让旧面板跨回档继续存在。
                uiManager.CloseAllPanels();
                if (previousCap > state.composureCap)
                {
                    uiManager.ShowNotice("你猛地惊醒。心气上限 −1，如今最多 " + state.composureCap + " 格。");
                }
                else
                {
                    uiManager.ShowNotice(loaded ? "你猛地惊醒，回到香火旁。" : "你猛地惊醒，一切又回到了原点。");
                }
            }
        }

        private SaveData Capture(GameState state)
        {
            var data = new SaveData
            {
                currentRoomId = state.currentRoomId,
                lastIncenseRoomId = state.lastIncenseRoomId,
                composure = state.composure,
                warmth = state.warmth,
                warmthBaseline = state.warmthBaseline,
                composureCap = state.composureCap,
                runToken = runToken
            };

            data.keys.AddRange(state.keys);
            data.flags.AddRange(state.flags);
            data.visitedRooms.AddRange(state.visitedRooms);
            data.solvedPuzzles.AddRange(state.solvedPuzzles);

            foreach (var pair in state.items)
            {
                data.items.Add(new StringIntPair { key = pair.Key, value = pair.Value });
            }

            foreach (var pair in state.doorOpen)
            {
                data.doorOpen.Add(new StringBoolPair { key = pair.Key, value = pair.Value });
            }

            foreach (var pair in state.puzzleLayouts)
            {
                var eyes = pair.Value;
                var ints = new int[eyes.Length];
                for (var i = 0; i < eyes.Length; i++)
                {
                    ints[i] = (int)eyes[i];
                }

                data.puzzleLayouts.Add(new PuzzleLayoutPair { key = pair.Key, layout = ints });
            }

            foreach (var pair in state.incenseCount)
            {
                data.incenseCount.Add(new StringIntPair { key = pair.Key, value = pair.Value });
            }

            foreach (var pair in state.incenseRemain)
            {
                data.incenseRemain.Add(new StringFloatPair { key = pair.Key, value = pair.Value });
            }

            return data;
        }

        private static void Apply(GameState state, SaveData data)
        {
            state.currentRoomId = data.currentRoomId;
            state.lastIncenseRoomId = data.lastIncenseRoomId;
            state.composure = data.composure;
            state.warmth = data.warmth;
            state.warmthBaseline = data.warmthBaseline;
            // 旧存档可能不含 composureCap（字段新增前的存档）：回落到上限，避免被 0 卡死。
            state.composureCap = data.composureCap > 0 ? data.composureCap : GameState.MaxComposure;

            state.keys.Clear();
            foreach (var id in data.keys)
            {
                state.keys.Add(id);
            }

            state.flags.Clear();
            foreach (var id in data.flags)
            {
                state.flags.Add(id);
            }

            state.visitedRooms.Clear();
            state.visitedRooms.AddRange(data.visitedRooms);

            state.solvedPuzzles.Clear();
            foreach (var id in data.solvedPuzzles)
            {
                state.solvedPuzzles.Add(id);
            }

            state.items.Clear();
            foreach (var pair in data.items)
            {
                state.items[pair.key] = pair.value;
            }

            state.doorOpen.Clear();
            foreach (var pair in data.doorOpen)
            {
                state.doorOpen[pair.key] = pair.value;
            }

            state.puzzleLayouts.Clear();
            foreach (var pair in data.puzzleLayouts)
            {
                var eyes = new World.EyeKind[pair.layout.Length];
                for (var i = 0; i < pair.layout.Length; i++)
                {
                    eyes[i] = (World.EyeKind)pair.layout[i];
                }

                state.puzzleLayouts[pair.key] = eyes;
            }

            state.incenseCount.Clear();
            foreach (var pair in data.incenseCount)
            {
                state.incenseCount[pair.key] = pair.value;
            }

            state.incenseRemain.Clear();
            foreach (var pair in data.incenseRemain)
            {
                state.incenseRemain[pair.key] = pair.value;
            }
        }
    }
}
