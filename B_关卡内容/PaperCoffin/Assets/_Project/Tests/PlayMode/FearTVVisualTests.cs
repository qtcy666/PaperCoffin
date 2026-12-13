using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using PaperCoffin.EEG;
using PaperCoffin.Game.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 真实对峙 + 高恐惧下的黑白电视抖动截图。
    /// 加载 Mansion → 触发 3D 对峙 → 强制满恐惧 → 相机 Render 到 RT 抓图。
    /// 输出 .workbuddy/tmp/feartv/confront_*.png
    /// </summary>
    public class FearTVVisualTests
    {
        private const string OutDir = "D:/Unity_Hub/.workbuddy/tmp/feartv";
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        [UnitySetUp]
        public IEnumerator Load()
        {
            Directory.CreateDirectory(OutDir);
            yield return SceneManager.LoadSceneAsync("Mansion", LoadSceneMode.Single);
            yield return new WaitForSecondsRealtime(1.5f);
        }

        [UnityTest]
        public IEnumerator Confront_WhiteBlackDither_ProducesImage()
        {
            var standoff = Object.FindAnyObjectByType<StandoffController>(FindObjectsInactive.Include);
            Assert.IsNotNull(standoff, "找不到 StandoffController");

            // 强制开启 3D 对峙形态并触发。
            var use3D = typeof(StandoffController).GetField("use3DConfrontation", Flags);
            if (use3D != null) use3D.SetValue(standoff, true);
            var begin = typeof(StandoffController).GetMethod("BeginStandoff", Flags);
            Assert.IsNotNull(begin, "找不到 BeginStandoff");
            begin.Invoke(standoff, new object[] { "ancestral_hall", true });

            yield return new WaitForSecondsRealtime(2.5f);

            var ghost = Object.FindAnyObjectByType<Ghost3DConfrontationDirector>(FindObjectsInactive.Include);
            var stress = Object.FindAnyObjectByType<StressDirector>();
            if (stress != null) stress.EegFearContribution = 1f;

            // 让 fearSmooth 平滑上升到满值。
            yield return new WaitForSecondsRealtime(2.0f);

            var cam = Camera.main;
            Assert.IsNotNull(cam, "找不到主相机");

            Shader.SetGlobalFloat("_FearTVAmount", 1f);
            yield return null;
            yield return null;
            Capture(cam, OutDir + "/confront_on.png");

            Shader.SetGlobalFloat("_FearTVAmount", 0f);
            yield return null;
            yield return null;
            Capture(cam, OutDir + "/confront_off.png");

            if (stress != null) stress.EegFearContribution = 0f;
            Shader.SetGlobalFloat("_FearTVAmount", 0f);
            Debug.Log("[FearTVVisual] 截图完成 ghost=" + (ghost != null) + " amount=1/0");
        }

        private static void Capture(Camera cam, string path)
        {
            const int W = 1280, H = 720;
            var prevTarget = cam.targetTexture;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = prevTarget;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
        }
    }
}
