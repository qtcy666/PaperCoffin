namespace PaperCoffin.Game.Interaction
{
    /// <summary>
    /// 可交互物的统一契约。骨架期实现者：门、钥匙、可阅读物、机关盒。
    ///
    /// <see cref="InteractionManager"/> 只认这个接口，不认识任何具体类型，
    /// 因此新增交互物不需要改动管理器。
    /// </summary>
    public interface IInteractable
    {
        /// <summary>交互物 id（门用 doorId，物品用 itemId，其余用同名字段）。用于统计与日志。</summary>
        string InteractionId { get; }

        /// <summary>当前是否可交互。为 false 时不会被悬停命中，也不会被点击。</summary>
        bool IsAvailable { get; }

        /// <summary>执行交互（左键点击时调用）。</summary>
        void Interact();

        /// <summary>指针进入。</summary>
        void OnHoverEnter();

        /// <summary>指针离开。</summary>
        void OnHoverExit();
    }
}
