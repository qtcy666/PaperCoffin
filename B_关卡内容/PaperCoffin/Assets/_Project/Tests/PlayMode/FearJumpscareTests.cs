using System.Collections;
using PaperCoffin.EEG;
using PaperCoffin.Game.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 恐惧跳脸联调：概率曲线、低恐惧不触发、高恐惧可触发、祖书让位、素材加载。
    /// </summary>
    public class FearJumpscareTests
    {
        private const string SceneName = "Mansion";

        [UnitySetUp]
        public IEnumerator Setup()
        {
            yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(SceneName);
            yield return new WaitForSeconds(0.6f);
        }

        private static StressDirector FindStress()
        {
            return Object.FindFirstObjectByType<StressDirector>();
        }

        [UnityTest]
        public IEnumerator 恐惧跳脸_概率曲线与低恐惧不触发()
        {
            var director = FearJumpscareDirector.Instance;
            Assert.IsNotNull(director, "自举 FearJumpscareDirector 不存在");

            var stress = FindStress();
            Assert.IsNotNull(stress, "找不到 StressDirector");

            // 纯映射
            Assert.AreEqual(0f, director.ChanceAt(0f), 0.0001f);
            Assert.AreEqual(0f, director.ChanceAt(0.7f), 0.0001f);
            Assert.AreEqual(0.08f, director.ChanceAt(1f), 0.0001f);
            Assert.Greater(director.ChanceAt(0.85f), 0f);
            Assert.Less(director.ChanceAt(0.85f), 0.08f);

            // 低恐惧：即使掷 100 次也不该触发
            director.DebugStressOverride = 0f;
            var before = director.TriggerCount;
            for (var i = 0; i < 100; i++)
            {
                director.TryRoll("test:low:" + i);
            }
            Assert.AreEqual(before, director.TriggerCount, "低恐惧区间竟然触发了跳脸");
            Assert.AreEqual(0f, director.LastChance, 0.0001f);

            Debug.Log("[Fear jumpscare test] low stress count=" + director.TriggerCount +
                      " chance=" + director.LastChance);
            yield break;
        }

        [UnityTest]
        public IEnumerator 恐惧跳脸_满恐惧可触发且素材存在()
        {
            var director = FearJumpscareDirector.Instance;
            Assert.IsNotNull(director, "自举 FearJumpscareDirector 不存在");

            var stress = FindStress();
            Assert.IsNotNull(stress);

            var sprite = Resources.Load<Sprite>(FearJumpscareDirector.ResourceSpritePath);
            Assert.IsNotNull(sprite, "跳脸素材未作为 Sprite 导入");
            Assert.AreEqual(1536, (int)sprite.rect.width);
            Assert.AreEqual(1024, (int)sprite.rect.height);

            // 用测试钩子覆盖压力读数，避免 AthenaFearBinding 在 UNKNOWN 时把贡献清零。
            director.DebugStressOverride = 1f;
            director.DebugCooldownOverride = 0f;
            yield return new WaitForSeconds(0.2f);

            Assert.AreEqual(0.08f, director.ChanceAt(1f), 0.0001f);

            // 掷足够多次验证一定会出现触发（8% 概率，200 次几乎必然）
            var before = director.TriggerCount;
            for (var i = 0; i < 200; i++)
            {
                director.TryRoll("test:high:" + i);
            }
            Assert.Greater(director.TriggerCount, before, "满恐惧 200 次仍未触发，概率链路有问题");

            Debug.Log("[Fear jumpscare test] high stress triggered=" +
                      (director.TriggerCount - before) + " lastChance=" + director.LastChance +
                      " sprite=" + sprite.name);
            yield break;
        }

        [UnityTest]
        public IEnumerator 恐惧跳脸_祖书剧情让位()
        {
            var director = FearJumpscareDirector.Instance;
            Assert.IsNotNull(director);

            director.DebugStressOverride = 1f;
            yield return new WaitForSeconds(0.1f);

            var before = director.TriggerCount;
            // 模拟 UIManager 对 book_ancestral 的通知
            GameEvents.RaiseReadableOpened(FearJumpscareDirector.ScriptedBookId);
            Assert.AreEqual(before, director.TriggerCount, "祖籍书剧情跳脸被随机跳脸叠加了");
            Debug.Log("[Fear jumpscare test] scripted book skip ok, count=" + director.TriggerCount);
            yield break;
        }
    }
}
