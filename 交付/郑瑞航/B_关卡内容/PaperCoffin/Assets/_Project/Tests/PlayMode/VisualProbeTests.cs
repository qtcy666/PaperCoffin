using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using PaperCoffin.Game.Core;
using PaperCoffin.Game.Interaction;
using PaperCoffin.Game.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PaperCoffin.Tests
{
    /// <summary>
    /// 视觉/交互诊断探针（临时）。逐房间真实运行后输出：
    /// 相机姿态、门热点屏幕坐标、屏幕网格射线命中、相机截图。
    /// 输出到 .reports/visual_report.txt 与 probe_<room>.png。
    /// </summary>
    public class VisualProbeTests
    {
        private const string OutDir = @".reports/visual";
        private readonly StringBuilder report = new StringBuilder();

        [UnitySetUp]
        public IEnumerator Load()
        {
            Directory.CreateDirectory(OutDir);
            yield return SceneManager.LoadSceneAsync("Mansion", LoadSceneMode.Single);
            yield return null;
            yield return new WaitForSecondsRealtime(1.2f);
        }

        [UnityTest]
        public IEnumerator ProbeRooms()
        {
            var state = Object.FindAnyObjectByType<GameStateManager>();
            var presenter = Object.FindAnyObjectByType<RoomPresenter>();
            var cam = Camera.main;
            var look = Object.FindAnyObjectByType<PlayerLook>();

            report.AppendLine("SCREEN=" + Screen.width + "x" + Screen.height
                + " cam_aspect=" + cam.aspect.ToString("F3")
                + " fov=" + cam.fieldOfView);

            var chain = new[]
            {
                new[] { "starting_bedroom", "D01" },
                new[] { "main_hall", "D01" },
                new[] { "south_corridor", "D17" },
                new[] { "skywell", "D02" },
                new[] { "central_corridor", "D03" },
                new[] { "central_hall", "D06" },
                new[] { "ancestral_hall", "D04" },
                new[] { "study", "D05" },
            };

            foreach (var stop in chain)
            {
                if (!string.IsNullOrEmpty(stop[1]) && presenter == null)
                {
                    yield break;
                }

                if (!string.IsNullOrEmpty(stop[1]))
                {
                    state.State.currentRoomId = stop[0];
                    GameEvents.RaiseRoomChanged(stop[0], stop[0], stop[1]);
                    yield return new WaitForSecondsRealtime(0.9f);
                }

                yield return null;
                yield return null;

                ProbeOne(stop[0], cam, look);
                yield return null;
            }

            File.WriteAllText(Path.Combine(OutDir, "probe_report.txt"), report.ToString());
        }

        private void ProbeOne(string roomId, Camera cam, PlayerLook look)
        {
            report.AppendLine("==================================================");
            report.AppendLine("ROOM=" + roomId
                + " player=" + (look != null ? look.transform.position.ToString("F2") : "?")
                + " baseYaw=" + (look != null ? look.BaseYaw.ToString("F1") : "?")
                + " yawLimit=" + (look != null ? look.YawLimit.ToString("F1") : "?")
                + " cam_pos=" + cam.transform.position.ToString("F2")
                + " cam_fwd=" + cam.transform.forward.ToString("F2"));

            // 1) 门热点：世界坐标 → 屏幕坐标
            var doors = Object.FindObjectsByType<DoorInteractable>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (var d in doors)
            {
                var col = d.GetComponent<Collider>();
                var box = col as BoxCollider;
                var sp = cam.WorldToScreenPoint(d.transform.position);
                report.AppendLine("  DOOR " + d.InteractionId
                    + " world=" + d.transform.position.ToString("F2")
                    + " screen=" + sp.ToString("F0")
                    + " onScreen=" + (sp.z > 0 && sp.x >= 0 && sp.x <= Screen.width && sp.y >= 0 && sp.y <= Screen.height)
                    + " col=" + (col != null ? (col.enabled ? col.GetType().Name : "disabled") : "none")
                    + (box != null ? " size=" + box.size.ToString("F2") : ""));
            }

            // 2) 其他交互物（拾取、读物、香炉、机关盒）
            var all = Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (var mb in all)
            {
                if (mb is DoorInteractable)
                {
                    continue;
                }

                if (!(mb is IInteractable))
                {
                    continue;
                }

                var sp = cam.WorldToScreenPoint(mb.transform.position);
                var col = mb.GetComponent<Collider>();
                report.AppendLine("  ITEM " + mb.GetType().Name + " id=" + ((IInteractable)mb).InteractionId
                    + " world=" + mb.transform.position.ToString("F2")
                    + " screen=" + sp.ToString("F0")
                    + " onScreen=" + (sp.z > 0 && sp.x >= 0 && sp.x <= Screen.width && sp.y >= 0 && sp.y <= Screen.height)
                    + " available=" + ((IInteractable)mb).IsAvailable
                    + " col=" + (col != null ? (col.enabled ? col.GetType().Name : "disabled") : "none"));
            }

            // 3) 屏幕网格射线：看画面各处点到谁
            var hits = new List<string>();
            for (var gy = 1; gy <= 3; gy++)
            {
                for (var gx = 1; gx <= 5; gx++)
                {
                    var sx = Screen.width * gx / 6f;
                    var sy = Screen.height * gy / 4f;
                    var ray = cam.ScreenPointToRay(new Vector3(sx, sy, 0f));
                    RaycastHit hit;
                    if (Physics.Raycast(ray, out hit, 60f, ~0, QueryTriggerInteraction.Collide))
                    {
                        var it = hit.collider.GetComponentInParent<IInteractable>();
                        hits.Add("(" + gx + "," + gy + ")=" + (it != null ? it.InteractionId : hit.collider.name));
                    }
                    else
                    {
                        hits.Add("(" + gx + "," + gy + ")=-");
                    }
                }
            }

            report.AppendLine("  GRID " + string.Join(" ", hits.ToArray()));

            // 4) 截图
            var rt = new RenderTexture(1280, 720, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(OutDir, "probe_" + roomId + ".png"), tex.EncodeToPNG());
            cam.targetTexture = null;
            RenderTexture.active = null;
            Object.Destroy(rt);
            Object.Destroy(tex);
        }
    }
}
