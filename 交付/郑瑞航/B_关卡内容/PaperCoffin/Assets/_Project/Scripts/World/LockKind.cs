namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 门的锁定类型。骨架期只有「钥匙」一种可解锁定。
    /// </summary>
    public enum LockKind
    {
        /// <summary>随时可通行。</summary>
        None = 0,

        /// <summary>需要 requiredItemId 指定的钥匙；持有则自动开门并通行。</summary>
        Key = 1,

        /// <summary>永久封死（大门 D14，红纸封死），全钥匙也放行不了。</summary>
        Sealed = 2
    }
}
