using System;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.World;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 存档与回档（P7）断言：插香存档的完整往返、死亡回最近插香处、无档回起点。
    /// 存档路径用临时文件，不碰真实玩家存档。
    /// </summary>
    public sealed class SaveTests
    {
        private GameObject host;
        private GameStateManager gsm;
        private SaveManager save;

        [SetUp]
        public void SetUp()
        {
            var layout = AssetDatabase.LoadAssetAtPath<MansionLayout>("Assets/_Project/Data/MansionLayout.asset");
            Assert.IsNotNull(layout);

            host = new GameObject("SaveTestHost");
            host.SetActive(false);
            gsm = host.AddComponent<GameStateManager>();
            typeof(GameStateManager)
                .GetField("layout", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(gsm, layout);

            save = host.AddComponent<SaveManager>();
            save.Bind(gsm);
            save.SavePath = Path.Combine(Path.GetTempPath(), "pc_test_" + Guid.NewGuid().ToString("N") + ".json");

            host.SetActive(true);
            gsm.SetPhase(Phase.Playing);
        }

        [TearDown]
        public void TearDown()
        {
            if (save != null && save.HasSave())
            {
                save.DeleteSave();
            }

            if (host != null)
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        private void BuildRepresentativeState()
        {
            gsm.State.currentRoomId = "ancestral_hall";
            gsm.AddItem("incense", 2);
            gsm.AddItem("candle", 1);
            gsm.SetDoorOpen("D01", true);
            gsm.SetFlag("phone_answered");
            gsm.State.incenseCount["ancestral_hall"] = 1;
            gsm.State.incenseRemain["ancestral_hall"] = 120f;
            gsm.State.lastIncenseRoomId = "ancestral_hall";
        }

        [Test]
        public void SaveLoad_RoundTrip_RestoresEverything()
        {
            BuildRepresentativeState();
            save.Save();
            Assert.IsTrue(save.HasSave(), "插香后应有存档文件");

            gsm.State.Reset();
            Assert.AreEqual(0, gsm.ItemCount("incense"));

            Assert.IsTrue(save.Load(), "读档应成功");
            Assert.AreEqual("ancestral_hall", gsm.State.currentRoomId);
            Assert.AreEqual(2, gsm.ItemCount("incense"), "背包数量应还原");
            Assert.AreEqual(1, gsm.ItemCount("candle"));
            Assert.IsTrue(gsm.State.doorOpen["D01"], "门开闭状态应还原");
            Assert.IsTrue(gsm.HasFlag("phone_answered"), "流程标志应还原");
            Assert.AreEqual(1, gsm.State.incenseCount["ancestral_hall"], "香火状态应还原");
            Assert.AreEqual("ancestral_hall", gsm.State.lastIncenseRoomId);
        }

        [Test]
        public void Respawn_WithSave_ReturnsToLastIncenseRoom()
        {
            BuildRepresentativeState();
            save.Save();

            gsm.State.currentRoomId = "central_corridor";
            gsm.State.composure = 0;

            save.Respawn();
            Assert.AreEqual("ancestral_hall", gsm.State.currentRoomId, "死亡应回最近插香处");
            Assert.AreEqual(GameState.InitialComposure, gsm.State.composure, "重生心气回初始");
        }

        [Test]
        public void Respawn_WithoutSave_ReturnsToStartRoom()
        {
            gsm.State.currentRoomId = "central_corridor";
            gsm.State.composure = 0;

            save.Respawn();
            Assert.AreEqual("starting_bedroom", gsm.State.currentRoomId, "无档死亡回起始房间");
            Assert.AreEqual(GameState.InitialComposure, gsm.State.composure);
        }

        [Test]
        public void Respawn_WithoutSave_ResetsItemsFlagsAndDoors()
        {
            gsm.AddItem("incense", 2);
            gsm.SetFlag("phone_answered");
            gsm.SetDoorOpen("D01", true);
            gsm.State.currentRoomId = "central_corridor";
            gsm.State.composure = 0;

            save.Respawn();

            Assert.AreEqual(0, gsm.ItemCount("incense"), "无档死亡不应保留背包道具");
            Assert.IsFalse(gsm.HasFlag("phone_answered"), "无档死亡不应保留流程标志");
            Assert.IsFalse(gsm.IsDoorOpen("D01"), "无档死亡不应保留门状态");
            Assert.AreEqual("starting_bedroom", gsm.State.currentRoomId);
        }

        [Test]
        public void PlayerDied_EventTriggersRespawn()
        {
            BuildRepresentativeState();
            save.Save();
            gsm.State.currentRoomId = "central_corridor";

            GameEvents.RaisePlayerDied();
            Assert.AreEqual("ancestral_hall", gsm.State.currentRoomId, "死亡事件应自动回档");
            Assert.AreEqual(GameState.InitialComposure, gsm.State.composure);
        }

        [Test]
        public void Respawn_DeathPenalty_ReducesCapOnePerDeath_FloorsAtOne()
        {
            BuildRepresentativeState();
            save.Save(); // 存档：上限 3

            // 第一次死亡：上限 3 → 2，重生回到新上限 2。
            gsm.State.composure = 0;
            save.Respawn();
            Assert.AreEqual(2, gsm.State.composureCap, "第一次死亡上限应 3→2");
            Assert.AreEqual(2, gsm.State.composure, "重生心气应回到新上限 2");

            // 第二次死亡：上限 2 → 1。
            gsm.State.composure = 0;
            save.Respawn();
            Assert.AreEqual(1, gsm.State.composureCap, "第二次死亡上限应 2→1");
            Assert.AreEqual(1, gsm.State.composure, "重生心气应回到新上限 1");

            // 第三次死亡：已到下限，保持 1 不再降。
            gsm.State.composure = 0;
            save.Respawn();
            Assert.AreEqual(1, gsm.State.composureCap, "上限最低 1，不再降");
            Assert.AreEqual(1, gsm.State.composure, "下限时仍重生到 1");
        }

        [Test]
        public void Load_RejectsStaleRunToken_Save()
        {
            BuildRepresentativeState();
            save.Save();
            var token = save.GetRunToken();
            Assert.IsFalse(string.IsNullOrEmpty(token), "应有 runToken");

            // 伪造一个不同 token 的存档：Load 应拒绝（视为上一局旧档）并回 false。
            // 注意 JsonUtility 美化输出在键与值之间有空格（"runToken": "..."），用正则忽略空白。
            var raw = System.IO.File.ReadAllText(save.SavePath);
            raw = Regex.Replace(raw, "\"runToken\"\\s*:\\s*\"[^\"]*\"", "\"runToken\": \"stale-token\"");
            System.IO.File.WriteAllText(save.SavePath, raw);

            gsm.State.Reset();
            Assert.IsFalse(save.Load(), "token 不匹配应拒绝旧档");
            Assert.AreNotEqual("ancestral_hall", gsm.State.currentRoomId, "旧档不应被载入");
        }
    }
}
