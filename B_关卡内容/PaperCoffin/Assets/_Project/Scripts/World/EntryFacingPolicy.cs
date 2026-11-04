using System;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 进门首屏视向规则（2026-11-03 走查修订）。
    ///
    /// <see cref="UI.ScreenRoomPresenter.RenderRoom"/> 的通用算法是「找到画着来路门的那一页，
    /// 显示它的反面视向」。这在没有同一扇门出现在多张视向页时是对的，
    /// 但中央走廊四向定稿里每扇门会在 3 张页里出现（正面 + 两侧墙），
    /// 通用算法只取数组里第一张，首屏会随页序漂移，和来路门的物理位置不再对应。
    ///
    /// 本表是明确的例外规则：命中时直接给定 facing；返回 -1 表示交回通用算法。
    /// 规则来源：走查要求 ——
    ///   · 书房 → 中央走廊：西视角；祠堂 → 中央走廊：东视角；天井 → 中央走廊：北视角；
    ///   · 无论从哪扇门进祠堂：统一北视角；
    ///   · 中央走廊 → 书房：北视角（2026-11-04 补）。
    /// 中央走廊四向定稿（outputs/imagegen/corridors/final）的构图与世界方位一致：
    ///   北墙=中堂 D06 / 东墙=书房 D16 / 南墙=天井 D03 / 西墙=祠堂 D15，
    /// 因此「显示来路门所在墙的对面」= 背对来路门往屋里看，正好得到上述四个视向。
    /// </summary>
    public static class EntryFacingPolicy
    {
        /// <summary>
        /// 进门首屏应显示的视向。返回 -1 表示没有例外，沿用通用算法。
        /// </summary>
        /// <param name="roomId">进入的目标区域。</param>
        /// <param name="viaDoorId">来路门（GameEvents.RoomChanged 的 viaDoorId）。</param>
        public static int Resolve(string roomId, string viaDoorId)
        {
            if (string.IsNullOrEmpty(roomId))
            {
                return -1;
            }

            // 祠堂：不论从天井 D04 / 西廊下 D07 / 中央走廊 D15 哪扇门进来，
            // 统一先显示北视角（正对祖龛与供桌），避免进门朝向随来路漂移。
            if (string.Equals(roomId, "ancestral_hall", StringComparison.Ordinal))
            {
                return RoomViewArt.Facing.North;
            }

            // 从中央走廊经 D16 进书房：固定北视角。
            // 书房只有北/南两页，且两页都画了 D16；通用算法会取第一张（北页）
            // 再翻到反面（南页），正好与要求相反。其余来路（天井 D05 / 东廊下 D09）
            // 仍走通用算法，不一并钉死。
            if (string.Equals(roomId, "study", StringComparison.Ordinal)
                && string.Equals(viaDoorId, "D16", StringComparison.Ordinal))
            {
                return RoomViewArt.Facing.North;
            }

            // 中央走廊：首屏 = 来路门所在墙的对面。
            if (string.Equals(roomId, "central_corridor", StringComparison.Ordinal))
            {
                switch (viaDoorId)
                {
                    case "D16": // 书房在东墙 → 面朝西
                        return RoomViewArt.Facing.West;
                    case "D15": // 祠堂在西墙 → 面朝东
                        return RoomViewArt.Facing.East;
                    case "D03": // 天井在南墙 → 面朝北
                        return RoomViewArt.Facing.North;
                    case "D06": // 中堂在北墙 → 面朝南
                        return RoomViewArt.Facing.South;
                    default:
                        return -1;
                }
            }

            return -1;
        }
    }
}
