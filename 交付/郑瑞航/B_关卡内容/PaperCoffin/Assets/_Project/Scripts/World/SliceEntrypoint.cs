using PaperCoffin.Game.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 薄壳场景（<c>Corridor.unity</c>）的入口脚本。
    ///
    /// 存在的理由：游戏需要一个「不是府邸本体」的启动场景，用来做后续的加载/过场；
    /// 而铁律又禁止 <c>FindObjectOfType</c>，薄壳没法直接把起点塞给
    /// <see cref="GameStateManager"/>。所以走 <see cref="BootIntent"/>：
    /// 加载前把意图写进静态槽，府邸那边 <c>Start</c> 时取走一次即清。
    ///
    /// 这个脚本自身不做任何表现层的事，只负责「写意图 + 换场景」。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SliceEntrypoint : MonoBehaviour
    {
        [Header("目标")]
        [Tooltip("要加载的府邸场景名（必须在 Build Settings 里）")]
        [SerializeField]
        private string mansionSceneName = "Mansion";

        [Header("落点")]
        [Tooltip("加载后玩家所在的区域 roomId。留空则回落到 MansionLayout.startRoomId")]
        [SerializeField]
        private string startRoomId = "central_corridor";

        [Tooltip("落点对应的门 id（用于挑选入口点）。留空则落在区域中心附近的默认入口")]
        [SerializeField]
        private string startDoorId = "";

        private void Start()
        {
            BootIntent.Set(startRoomId, startDoorId);

            if (string.IsNullOrEmpty(mansionSceneName))
            {
                Debug.LogError("[PaperCoffin] SliceEntrypoint 未设置 mansionSceneName，无法进入府邸。", this);
                return;
            }

            SceneManager.LoadScene(mansionSceneName);
        }
    }
}
