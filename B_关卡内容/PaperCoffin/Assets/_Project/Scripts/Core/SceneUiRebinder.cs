using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PaperCoffin.Game.Core
{
    /// <summary>需要跟随场景重建 UI 的运行期自举组件。</summary>
    public interface ISceneUiRebindable
    {
        void RebindToScene();
    }

    /// <summary>
    /// 常驻（DontDestroyOnLoad）组件需要在换场景后重挂 GameEvents 订阅。
    /// GameStateManager.OnDestroy 会 GameEvents.Clear() 清掉全部静态委托；
    /// 场景内组件随场景重建自然重订阅，但常驻组件不会，于是音效、跳脸、
    /// 血闪等在第二轮场景切换后集体失灵——这是另一类编辑器看不出的发布版差异。
    /// </summary>
    public interface ISceneEventReattachable
    {
        void ReattachSceneEvents();
    }

    /// <summary>
    /// 场景 UI 重绑定器：消除「编辑器里打开正常、直接开 exe 缺一堆界面」的结构性差异。
    ///
    /// 根因：发布版的 level0 是 Calibration.unity，而本工程大量界面层用
    /// RuntimeInitializeOnLoadMethod(AfterSceneLoad) 自举 + DontDestroyOnLoad(自身)。
    /// DontDestroyOnLoad 只保住组件所在的 GameObject，**不保住它在 Awake 时挂到
    /// CalibrationCanvas 下的子 UI，也不保住 Awake 时 FindObjectOfType 缓存的场景管理器引用**。
    /// 换到 Mansion 后这些引用变成 Unity 的「伪 null」，组件靠可空保护静默退场：
    /// 开场旁白、说明书/帮助卡、受伤血闪、死亡叙事卡、骷髅头点击层全部消失。
    /// 编辑器里通常直接从 Mansion 按 Play，首发就是 HudCanvas，所以完全看不出问题。
    ///
    /// 本组件用 BeforeSceneLoad 自举并订阅 sceneLoaded，在场景加载完成后的下一帧
    /// （保证场景内 Awake/Start 都跑完）广播一次 RebindToScene，让各界面层按新场景
    /// 重新找 Canvas、管理器并重建自己的 UI。用注册表而不是 FindObjectsByType 全量扫描，
    /// 避免每次换场景遍历所有 MonoBehaviour。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SceneUiRebinder : MonoBehaviour
    {
        private static SceneUiRebinder instance;
        private static readonly List<ISceneUiRebindable> Targets = new List<ISceneUiRebindable>();
        private static readonly List<ISceneEventReattachable> EventTargets = new List<ISceneEventReattachable>();
        private static string pendingScene;

        /// <summary>最近一次完成重绑定的场景名（诊断 / 自检用）。</summary>
        public static string LastReboundScene { get; private set; } = string.Empty;

        /// <summary>当前注册的重绑定目标数（诊断 / 自检用）。</summary>
        public static int TargetCount => Targets.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            if (instance != null) return;
            Targets.Clear();
            EventTargets.Clear();
            LastReboundScene = string.Empty;
            pendingScene = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            var go = new GameObject("[SceneUiRebinder]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SceneUiRebinder>();
        }

        public static void Register(ISceneUiRebindable target)
        {
            if (target != null && !Targets.Contains(target)) Targets.Add(target);
        }

        public static void Unregister(ISceneUiRebindable target)
        {
            if (target != null) Targets.Remove(target);
        }

        public static void RegisterEvents(ISceneEventReattachable target)
        {
            if (target != null && !EventTargets.Contains(target)) EventTargets.Add(target);
        }

        public static void UnregisterEvents(ISceneEventReattachable target)
        {
            if (target != null) EventTargets.Remove(target);
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.IsValid()) pendingScene = scene.name;
        }

        private void Update()
        {
            if (string.IsNullOrEmpty(pendingScene)) return;
            var scene = pendingScene;
            pendingScene = null;

            var ok = 0;
            for (var i = Targets.Count - 1; i >= 0; i--)
            {
                var target = Targets[i];
                if (target == null)
                {
                    Targets.RemoveAt(i);
                    continue;
                }

                try
                {
                    target.RebindToScene();
                    ok++;
                }
                catch (System.Exception e)
                {
                    Debug.LogError("[PaperCoffin] SCENE_UI_REBIND 目标异常 " + target.GetType().Name + "：" + e);
                }
            }

            var events = 0;
            for (var i = EventTargets.Count - 1; i >= 0; i--)
            {
                var target = EventTargets[i];
                if (target == null)
                {
                    EventTargets.RemoveAt(i);
                    continue;
                }

                try
                {
                    target.ReattachSceneEvents();
                    events++;
                }
                catch (System.Exception e)
                {
                    Debug.LogError("[PaperCoffin] SCENE_EVENT_REATTACH 目标异常 " + target.GetType().Name + "：" + e);
                }
            }

            LastReboundScene = scene;
            Debug.Log("[PaperCoffin] SCENE_UI_REBIND=OK scene=" + scene
                      + " targets=" + ok + " events=" + events);
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }
    }

    /// <summary>运行期 UI 找画布的统一口径：优先 HudCanvas，排除自举的校准屏/提示屏。</summary>
    public static class RuntimeUiCanvas
    {
        public static Canvas Resolve()
        {
            var all = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            Canvas fallback = null;
            for (var i = 0; i < all.Length; i++)
            {
                var canvas = all[i];
                if (canvas == null) continue;
                if (canvas.name == "HudCanvas") return canvas;
                if (canvas.name == "BaselineCalibrationScreen" || canvas.name == "[BaselineNotice]") continue;
                if (fallback == null) fallback = canvas;
            }

            return fallback;
        }
    }
}
