using UnityEngine;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 输入的唯一出口。骨架期是「点选式」操作，所以只需要四件事：
    /// 指针屏幕位置、左键、右键、Esc。
    ///
    /// 存在的意义：交互层只依赖这个接口，不直接写 <c>Input.xxx</c>。
    /// 将来若改装 Input System，只替换实现即可，其余代码零改动。
    /// </summary>
    public interface IPointerSource
    {
        /// <summary>指针的屏幕坐标（像素，左下为原点）。</summary>
        Vector2 ScreenPosition { get; }

        /// <summary>本帧是否按下左键。</summary>
        bool LeftDownThisFrame { get; }

        /// <summary>本帧是否按下右键。</summary>
        bool RightDownThisFrame { get; }

        /// <summary>本帧是否按下 Esc。</summary>
        bool EscapeDownThisFrame { get; }

        /// <summary>本帧是否按下 F1（开关调试数字层）。</summary>
        bool DebugLayerDownThisFrame { get; }

        /// <summary>本帧是否按下 F2（骨架期强制结束会话，见界面 C）。</summary>
        bool ForceEndDownThisFrame { get; }
    }
}
