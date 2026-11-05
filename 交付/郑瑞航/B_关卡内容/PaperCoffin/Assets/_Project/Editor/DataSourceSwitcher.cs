using PaperCoffin.EEG;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// 一键切换 <c>Mansion.unity</c> 的压力数据源：Mock（默认）↔ WebSocket 桥接。
    ///
    /// 为什么需要它：走查第 ⑦ 步（停掉 Python 桥接 → 顶部降级细条出现）必须让
    /// <see cref="StressDirector"/> 指向 <see cref="WebSocketStressSource"/>，而场景里
    /// 桥接对象默认是失活的。手拖 Inspector 容易拖错对象、或在演示前忘了切回来，
    /// 所以做成两条可逆的菜单命令：点一下切换 + 保存，点另一下切回。
    ///
    /// 只改接线，不重建场景、不动其它节点。
    /// </summary>
    public static class DataSourceSwitcher
    {
        public const string MansionScenePath = "Assets/_Project/Scenes/Mansion.unity";

        private const string EegRootName = "EEG";
        private const string BridgeObjectName = "StressSource_WebSocket";
        private const string SourceFieldName = "source";

        [MenuItem("PaperCoffin/数据源/使用 Mock（默认，无需 Python）", false, 20)]
        public static void UseMockMenu()
        {
            Apply(false);
        }

        [MenuItem("PaperCoffin/数据源/使用 WebSocket 桥接（先启动 server.py）", false, 21)]
        public static void UseBridgeMenu()
        {
            Apply(true);
        }

        [MenuItem("PaperCoffin/数据源/查看当前接线", false, 22)]
        public static void ReportMenu()
        {
            if (!EnsureMansionScene())
            {
                return;
            }

            Debug.Log("[PaperCoffin] 当前数据源：" + DescribeCurrent());
        }

        /// <summary>
        /// 批处理自检入口：切换 → 校验 → 切回 → 校验，全程不保存场景。
        /// 用法：<c>-executeMethod PaperCoffin.Editor.DataSourceSwitcher.Verify</c>
        /// </summary>
        public static void Verify()
        {
            var scene = EditorSceneManager.OpenScene(MansionScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                Debug.LogError("[PaperCoffin] SWITCHER_VERIFY=FAIL 打不开 " + MansionScenePath);
                return;
            }

            var director = FindDirector();
            var bridge = FindBridge();
            var mock = FindMock();
            if (director == null || bridge == null || mock == null)
            {
                Debug.LogError(string.Format(
                    "[PaperCoffin] SWITCHER_VERIFY=FAIL 缺组件 director={0} bridge={1} mock={2}",
                    director != null, bridge != null, mock != null));
                return;
            }

            bool ok = true;

            ok &= Wire(true) && CheckWire(director, bridge, mock, true, "bridge");
            ok &= Wire(false) && CheckWire(director, bridge, mock, false, "mock");

            Debug.Log("[PaperCoffin] SWITCHER_VERIFY=" + (ok ? "OK" : "FAIL") +
                      "（场景未保存，磁盘内容不变）");

            // 不保存：批处理退出时 Unity 丢弃改动。
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        private static void Apply(bool useBridge)
        {
            if (!EnsureMansionScene())
            {
                return;
            }

            if (!Wire(useBridge))
            {
                return;
            }

            var scene = SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log(useBridge
                ? "[PaperCoffin] 数据源已切到 WebSocket 桥接并保存。请确认 " +
                  "D:\\GameDev\\03_EEG 下的 Python 桥接正在运行（bridge\\server.py），否则压力值会走兜底。"
                : "[PaperCoffin] 数据源已切回 Mock 并保存。全程不会出现降级细条。");
        }

        /// <summary>按目标状态改接线（不保存）。返回是否成功。</summary>
        private static bool Wire(bool useBridge)
        {
            var director = FindDirector();
            var bridge = FindBridge();
            var mock = FindMock();

            if (director == null)
            {
                Debug.LogError("[PaperCoffin] 场景里找不到 StressDirector（应在 [Managers]/" + EegRootName + "）。");
                return false;
            }

            if (bridge == null || mock == null)
            {
                Debug.LogError("[PaperCoffin] 场景里缺数据源组件（Mock 在 [Managers]/" + EegRootName +
                               "，桥接在 [Managers]/" + BridgeObjectName + "）。");
                return false;
            }

            bridge.gameObject.SetActive(useBridge);
            mock.enabled = !useBridge;

            var so = new SerializedObject(director);
            var prop = so.FindProperty(SourceFieldName);
            if (prop == null)
            {
                Debug.LogError("[PaperCoffin] StressDirector 上找不到字段 " + SourceFieldName + "。");
                return false;
            }

            prop.objectReferenceValue = useBridge ? (Object)bridge : mock;
            so.ApplyModifiedPropertiesWithoutUndo();

            return true;
        }

        private static bool CheckWire(StressDirector director, WebSocketStressSource bridge,
            MockStressSource mock, bool expectBridge, string label)
        {
            var expected = expectBridge ? (Object)bridge : mock;
            bool sourceOk = director.Source == expected;
            bool activeOk = bridge.gameObject.activeSelf == expectBridge;
            bool mockOk = mock.enabled != expectBridge;

            if (sourceOk && activeOk && mockOk)
            {
                Debug.Log("[PaperCoffin] switch " + label + " = OK");
                return true;
            }

            Debug.LogError(string.Format(
                "[PaperCoffin] switch {0} = FAIL source={1} bridgeActive={2} mockEnabled={3}",
                label, director.Source != null ? director.Source.name : "null", activeOk, mockOk));
            return false;
        }

        private static bool EnsureMansionScene()
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.IsValid() && scene.path == MansionScenePath)
            {
                return true;
            }

            Debug.LogError("[PaperCoffin] 请先打开 " + MansionScenePath + " 再切换数据源（当前：" +
                           (scene.IsValid() ? scene.name : "无") + "）。");
            return false;
        }

        private static string DescribeCurrent()
        {
            var director = FindDirector();
            if (director == null)
            {
                return "找不到 StressDirector";
            }

            var src = director.Source;
            return (src == null ? "null" : src.GetType().Name) +
                   "，桥接对象 " + (FindBridge() != null && FindBridge().gameObject.activeSelf ? "已启用" : "未启用");
        }

        private static StressDirector FindDirector()
        {
            return Object.FindAnyObjectByType<StressDirector>(FindObjectsInactive.Include);
        }

        private static WebSocketStressSource FindBridge()
        {
            return Object.FindAnyObjectByType<WebSocketStressSource>(FindObjectsInactive.Include);
        }

        private static MockStressSource FindMock()
        {
            return Object.FindAnyObjectByType<MockStressSource>(FindObjectsInactive.Include);
        }
    }
}
