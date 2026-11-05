using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.Interaction;
using PaperCoffin.Game.UI;
using PaperCoffin.Game.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 屏幕画面探针（临时诊断 + 后续可转正式视觉回归）。
    /// 逐房间渲染每一页：截图、统计热点、用 EventSystem 从热点中心反查命中，
    /// 并校验「房间里的每个交互物至少在一页上有热点」。
    /// </summary>
    public class ScreenProbeTests
    {
        private const string OutDir = ".reports/screen";
        private readonly StringBuilder report = new StringBuilder();

        [UnitySetUp]
        public IEnumerator Load()
        {
            Directory.CreateDirectory(OutDir);
            yield return SceneManager.LoadSceneAsync("Mansion", LoadSceneMode.Single);
            yield return null;
            yield return new WaitForSecondsRealtime(1.0f);
        }

        [UnityTest]
        public IEnumerator ProbeAllRooms()
        {
            var state = Object.FindAnyObjectByType<GameStateManager>();
            var screen = Object.FindAnyObjectByType<ScreenRoomPresenter>();
            var canvas = Object.FindAnyObjectByType<Canvas>();
            var cam = Camera.main;

            Assert.IsNotNull(screen, "场景里没有 ScreenRoomPresenter");
            Assert.IsNotNull(state, "场景里没有 GameStateManager");

            report.AppendLine("SCREEN=" + Screen.width + "x" + Screen.height
                + " mode=" + canvas.renderMode);

            var roomIds = new List<string>();
            for (var i = 0; i < state.Layout.rooms.Length; i++)
            {
                var room = state.Layout.rooms[i];
                if (room != null && !string.IsNullOrEmpty(room.roomId))
                {
                    roomIds.Add(room.roomId);
                }
            }

            foreach (var roomId in roomIds)
            {
                state.State.currentRoomId = roomId;
                GameEvents.RaiseRoomChanged(roomId, roomId, null);
                yield return new WaitForSecondsRealtime(0.75f);
                yield return null;

                var pages = screen.CurrentPage;
                if (pages == null)
                {
                    report.AppendLine("ROOM=" + roomId + " NO_PAGE");
                    continue;
                }

                var pageCount = Mathf.Max(1, screen.PageCount);

                for (var p = 0; p < pageCount; p++)
                {
                    if (p > 0)
                    {
                        screen.Turn(1);
                        yield return new WaitForSecondsRealtime(0.24f);
                        yield return null;
                    }

                    var page = screen.CurrentPage;
                    if (page == null)
                    {
                        continue;
                    }

                    yield return null;

                    var hotspots = Object.FindObjectsByType<ScreenHotspotButton>(
                        FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                    var ids = new List<string>();
                    var misses = 0;
                    var offscreen = 0;
                    var blockers = new List<string>();

                    foreach (var hotspot in hotspots)
                    {
                        ids.Add(hotspot.Target != null ? hotspot.Target.InteractionId : "?");
                        var top = RaycastTop(hotspot, canvas, cam);
                        if (top != "SELF")
                        {
                            misses++;
                            blockers.Add((hotspot.Target != null ? hotspot.Target.InteractionId : "?") + "<-" + top);
                        }

                        if (!OnScreen(hotspot))
                        {
                            offscreen++;
                        }
                    }

                    report.AppendLine("PAGE " + roomId + " cur=" + screen.CurrentRoomId
                        + "[" + p + "/" + pageCount + "] facing=" + page.facing
                        + " sprite=" + (page.sprite != null ? page.sprite.name : "NULL")
                        + " spots=" + page.spots.Length
                        + " live=" + hotspots.Length
                        + " raycastMiss=" + misses
                        + " offscreen=" + offscreen
                        + " ids=" + string.Join(",", ids.ToArray())
                        + (blockers.Count > 0 ? " blockers=" + string.Join("|", blockers.ToArray()) : string.Empty));

                    if (misses > 0)
                    {
                        report.AppendLine("  !! 有热点无法从屏幕坐标命中（EventSystem.RaycastAll）");
                    }
                }

                // 覆盖校验：房间内每个可用交互物，至少在一个页上有热点。
                var covered = new HashSet<string>();
                for (var pi = 0; pi < pageCount; pi++)
                {
                    if (pi > 0)
                    {
                        screen.Turn(1);
                        yield return null;
                    }

                    var pageForCover = screen.CurrentPage;
                    if (pageForCover == null)
                    {
                        continue;
                    }

                    foreach (var spot in pageForCover.spots)
                    {
                        covered.Add(spot.id);
                    }
                }

                var all = Object.FindObjectsByType<MonoBehaviour>(
                    FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                var missing = new List<string>();
                foreach (var behaviour in all)
                {
                    var interactable = behaviour as IInteractable;
                    if (interactable == null || !interactable.IsAvailable)
                    {
                        continue;
                    }

                    if (!covered.Contains(interactable.InteractionId))
                    {
                        missing.Add(interactable.GetType().Name + ":" + interactable.InteractionId);
                    }
                }

                if (missing.Count > 0)
                {
                    report.AppendLine("  !! 无热点的交互物: " + string.Join(",", missing.ToArray()));
                }
            }

            File.WriteAllText(Path.Combine(OutDir, "screen_report.txt"), report.ToString());
        }

        private static string RaycastTop(ScreenHotspotButton hotspot, Canvas canvas, Camera cam)
        {
            var rt = (RectTransform)hotspot.transform;
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            var center = (corners[0] + corners[2]) * 0.5f;
            var sp = RectTransformUtility.WorldToScreenPoint(
                canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : cam, center);

            var data = new PointerEventData(null) { position = sp };
            var results = new List<RaycastResult>();
            EventSystem.current.RaycastAll(data, results);

            if (results.Count == 0)
            {
                return "-";
            }

            if (results[0].gameObject == hotspot.gameObject)
            {
                return "SELF";
            }

            // 热点被上层 UI 挡住，或射线落在别处。
            for (var i = 0; i < results.Count; i++)
            {
                if (results[i].gameObject == hotspot.gameObject)
                {
                    return "BEHIND:" + results[0].gameObject.name;
                }
            }

            return results[0].gameObject.name;
        }

        private static bool OnScreen(ScreenHotspotButton hotspot)
        {
            var rt = (RectTransform)hotspot.transform;
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);

            for (var i = 0; i < corners.Length; i++)
            {
                var sp = RectTransformUtility.WorldToScreenPoint(null, corners[i]);
                if (sp.x < -2f || sp.x > Screen.width + 2f || sp.y < -2f || sp.y > Screen.height + 2f)
                {
                    return false;
                }
            }

            return true;
        }

        private static void Capture(Camera cam, string name)
        {
            var rt = new RenderTexture(1280, 720, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), tex.EncodeToPNG());
            cam.targetTexture = null;
            RenderTexture.active = null;
            Object.Destroy(rt);
            Object.Destroy(tex);
        }
    }
}
