using System;
using System.Collections.Generic;
using UnityEngine;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 房间画面数据：每个「房间 + 视向」一页全屏插画，页内按 UV 摆放热点。
    ///
    /// 为什么用屏幕 UV 而不是 3D 碰撞体：终稿是固定机位的 16:9 插画，
    /// 画面里画了什么就必须能点到什么。3D 碰撞体的位置由房间几何决定，
    /// 与插画内容没有对应关系，必然出现「看着门点不到、点到空气」。
    /// 改成 UV 热点后，所见即所点，且与美术出图完全解耦。
    ///
    /// UV 约定：原点在**左下**，x/y/w/h 都是画面比例（0~1），与 16:9 画面一致。
    /// </summary>
    [CreateAssetMenu(menuName = "PaperCoffin/Room View Art", fileName = "RoomViewArt")]
    public sealed class RoomViewArt : ScriptableObject
    {
        /// <summary>视向。语义是「玩家面朝哪面墙」，不是门在哪面墙。</summary>
        public static class Facing
        {
            public const int North = 0;
            public const int East = 1;
            public const int South = 2;
            public const int West = 3;

            public static int Opposite(int facing)
            {
                return (facing + 2) % 4;
            }

            /// <summary>门锚点落在房间哪面墙 → 玩家要面朝哪面墙才看得到它。</summary>
            public static int FromAnchor(Vector2 anchor)
            {
                const float eps = 0.02f;
                if (anchor.y >= 1f - eps)
                {
                    return North;
                }

                if (anchor.y <= eps)
                {
                    return South;
                }

                if (anchor.x <= eps)
                {
                    return West;
                }

                if (anchor.x >= 1f - eps)
                {
                    return East;
                }

                return North;
            }

            public static string ToName(int facing)
            {
                switch (facing)
                {
                    case North: return "北";
                    case East: return "东";
                    case South: return "南";
                    default: return "西";
                }
            }
        }

        [Serializable]
        public sealed class Hotspot
        {
            [Tooltip("与 IInteractable.InteractionId 一致：门=doorId，拾取=pickup_itemId，读物=readableId…")]
            public string id;

            [Tooltip("仅用于生成与排查：door / pickup / readable / burner / scale / chest / puzzlebox / phone / ritual")]
            public string kind;

            public Rect uv;
        }

        [Serializable]
        public sealed class Page
        {
            public string roomId;
            public int facing;
            public Sprite sprite;
            public Hotspot[] spots = Array.Empty<Hotspot>();
        }

        [SerializeField]
        private Page[] pages = Array.Empty<Page>();

        public Page[] Pages
        {
            get { return pages; }
        }

        public void SetPages(Page[] value)
        {
            pages = value ?? Array.Empty<Page>();
        }

        /// <summary>取某房间的全部页，按视向（北东南西）排序。</summary>
        public List<Page> PagesFor(string roomId)
        {
            var result = new List<Page>();
            if (string.IsNullOrEmpty(roomId) || pages == null)
            {
                return result;
            }

            for (var i = 0; i < pages.Length; i++)
            {
                var page = pages[i];
                if (page != null && string.Equals(page.roomId, roomId, StringComparison.Ordinal))
                {
                    result.Add(page);
                }
            }

            result.Sort((a, b) => a.facing.CompareTo(b.facing));
            return result;
        }

        public Page Find(string roomId, int facing)
        {
            var list = PagesFor(roomId);
            for (var i = 0; i < list.Count; i++)
            {
                if (list[i].facing == facing)
                {
                    return list[i];
                }
            }

            return null;
        }
    }
}
