using System.Collections;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 本轮 7 项修正的回归：发布版/编辑器自举一致性、三块界面布局、去灰框、走神警告。
    /// 全部只读场景里已存在的对象，不改存档与全局事件订阅。
    /// </summary>
    [TestFixture]
    public sealed class ParityRegressionTests
    {
        [UnityTest]
        public IEnumerator Mansion_Loads_AndRebinderFires()
        {
            var op = SceneManager.LoadSceneAsync("Mansion", LoadSceneMode.Single);
            yield return op;
            yield return null;
            yield return null;

            Assert.AreEqual("Mansion", SceneUiRebinder.LastReboundScene,
                "换场景后应广播一次 UI 重绑定，否则发布版会静默丢界面");
            Assert.GreaterOrEqual(SceneUiRebinder.TargetCount, 3,
                "运行期自举 UI 层应注册到重绑定器");
        }

        [UnityTest]
        public IEnumerator ModeSelect_ButtonsAreInsidePanel()
        {
            var op = SceneManager.LoadSceneAsync("Mansion", LoadSceneMode.Single);
            yield return op;
            yield return null;

            var root = GameObject.Find("ModeSelectPanel");
            Assert.IsNotNull(root);
            var panel = root.transform.Find("Panel") as RectTransform;
            var mouse = panel.Find("Mouse") as RectTransform;
            var assist = panel.Find("Assist") as RectTransform;
            Assert.IsNotNull(panel);
            Assert.IsNotNull(mouse);
            Assert.IsNotNull(assist);

            var h = panel.rect.height;
            Assert.Greater(h, 100f);
            Assert.GreaterOrEqual(assist.anchoredPosition.y, 0f, "两者辅助按钮不应掉到面板下边界之外");
            Assert.LessOrEqual(mouse.anchoredPosition.y + mouse.rect.height, h,
                "纯鼠标按钮应完整落在灰框内");
            Assert.LessOrEqual(assist.anchoredPosition.y + assist.rect.height, h,
                "两者辅助按钮应完整落在灰框内");
            Assert.Greater(mouse.anchoredPosition.y, assist.anchoredPosition.y);
        }

        [UnityTest]
        public IEnumerator IntroScreen_UsesTwoColumns()
        {
            var op = SceneManager.LoadSceneAsync("Mansion", LoadSceneMode.Single);
            yield return op;
            yield return null;

            var root = GameObject.Find("IntroScreen");
            Assert.IsNotNull(root);
            var title = root.transform.Find("Title") as RectTransform;
            var newGame = root.transform.Find("NewGame") as RectTransform;
            var volume = root.transform.Find("VolumeSlider") as RectTransform;
            Assert.IsNotNull(title);
            Assert.IsNotNull(newGame);
            Assert.IsNotNull(volume);

            Assert.Less(title.anchoredPosition.x, 0f, "标题应移到左栏");
            Assert.Greater(newGame.anchoredPosition.x, 0f, "按钮应移到右栏");
            Assert.Greater(newGame.anchoredPosition.x - title.anchoredPosition.x, 500f,
                "标题与按钮不再挤在中间同一列");
            Assert.Less(volume.anchoredPosition.y, newGame.anchoredPosition.y,
                "音量条应落在按钮下方，不与选项堆叠");
        }

        [UnityTest]
        public IEnumerator Mansion_HasEscapePauseMenu()
        {
            var op = SceneManager.LoadSceneAsync("Mansion", LoadSceneMode.Single);
            yield return op;
            yield return null;
            yield return null;

            var pause = GameObject.Find("PauseMenu");
            Assert.IsNotNull(pause, "发布版叠加层重建后应存在 ESC 暂停菜单");
            var group = pause.GetComponent<CanvasGroup>();
            Assert.IsNotNull(group);
            Assert.AreEqual(0f, group.alpha, "初始应收起");
            Assert.IsNotNull(pause.transform.Find("继续游戏"));
            Assert.IsNotNull(pause.transform.Find("操作帮助"));
        }

        [UnityTest]
        public IEnumerator Calibration_HidesGreyAltarAndKeepsPhaseAboveRing()
        {
            var op = SceneManager.LoadSceneAsync("Calibration", LoadSceneMode.Single);
            yield return op;
            yield return null;

            var altar = GameObject.Find("Altar");
            Assert.IsNotNull(altar);
            var image = altar.GetComponent<Image>();
            Assert.IsNotNull(image);
            Assert.IsFalse(image.enabled, "灰色矩形方框必须消失");

            var screen = GameObject.Find("BaselineCalibrationScreen");
            Assert.IsNotNull(screen, "开场校准屏应自建可见层");
            var phase = screen.transform.Find("PhaseHeadline") as RectTransform;
            Assert.IsNotNull(phase);

            var ringGO = GameObject.Find("BreathRing");
            var ring = ringGO != null ? ringGO.GetComponent<RectTransform>() : null;
            if (ring != null)
            {
                var p = new Vector3[4]; var r = new Vector3[4];
                phase.GetWorldCorners(p); ring.GetWorldCorners(r);
                Assert.GreaterOrEqual(p[0].y, r[1].y * 0.98f,
                    "阶段大字应在光环上方，不能挡住中间");
            }
        }

    }
}
