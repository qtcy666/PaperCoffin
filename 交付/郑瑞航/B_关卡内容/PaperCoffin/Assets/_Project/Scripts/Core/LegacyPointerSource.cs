using UnityEngine;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// <see cref="IPointerSource"/> 的旧版 Input 实现。
    ///
    /// 依赖 <c>ProjectSettings.asset</c> 的 <c>activeInputHandler == 2</c>（Both）。
    /// 若被改成 1（Input System only），本文件会走 <c>#else</c> 分支：
    /// 只在 Awake 打一次警告并返回安全默认值，**不抛异常**，游戏不会因为缺少输入而崩在启动阶段。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LegacyPointerSource : MonoBehaviour, IPointerSource
    {
#if !ENABLE_LEGACY_INPUT_MANAGER
        // 只在缺旧版输入时声明，避免正常路径下出现「字段已赋值但从未使用」的编译警告。
        private bool warnedMissingInputManager;
#endif

        /// <summary>指针的屏幕坐标（像素，左下为原点）。</summary>
        public Vector2 ScreenPosition
        {
            get
            {
#if ENABLE_LEGACY_INPUT_MANAGER
                return Input.mousePosition;
#else
                return Vector2.zero;
#endif
            }
        }

        /// <summary>本帧是否按下左键。</summary>
        public bool LeftDownThisFrame
        {
            get
            {
#if ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetMouseButtonDown(0);
#else
                return false;
#endif
            }
        }

        /// <summary>本帧是否按下右键。</summary>
        public bool RightDownThisFrame
        {
            get
            {
#if ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetMouseButtonDown(1);
#else
                return false;
#endif
            }
        }

        /// <summary>本帧是否按下 Esc。</summary>
        public bool EscapeDownThisFrame
        {
            get
            {
#if ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetKeyDown(KeyCode.Escape);
#else
                return false;
#endif
            }
        }

        /// <summary>本帧是否按下 F1（开关调试数字层）。</summary>
        public bool DebugLayerDownThisFrame
        {
            get
            {
#if ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetKeyDown(KeyCode.F1);
#else
                return false;
#endif
            }
        }

        /// <summary>本帧是否按下 F2（骨架期强制结束会话）。</summary>
        public bool ForceEndDownThisFrame
        {
            get
            {
#if ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetKeyDown(KeyCode.F2);
#else
                return false;
#endif
            }
        }

        private void Awake()
        {
#if !ENABLE_LEGACY_INPUT_MANAGER
            if (warnedMissingInputManager)
            {
                return;
            }

            warnedMissingInputManager = true;
            Debug.LogWarning(
                "[PaperCoffin] 旧版 Input 管理器被禁用（ProjectSettings 的 activeInputHandler 不是 0/2），" +
                "所有点击操作都会失效。请把 activeInputHandler 改回 2（Both），" +
                "或替换 LegacyPointerSource 为 Input System 实现。",
                this);
#endif
        }
    }
}
