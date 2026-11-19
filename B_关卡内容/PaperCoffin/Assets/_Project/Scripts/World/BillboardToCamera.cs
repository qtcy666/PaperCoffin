using UnityEngine;

namespace PaperCoffin.Game.World
{
    /// <summary>
    /// 世界空间「纸片」的朝向修正（标签、道具色块、眼睛、书、机关盒）：每帧把自身世界旋转对齐主相机，
    /// 让纸片平面与成像平面平行。
    ///
    /// 为什么需要：占位期文字和道具都是单面 quad，斜视时会被压成一条线 —— 第一人称固定机位下，
    /// 站在门口看侧墙上的区域名几乎不可读，侧对着的尸体也只剩一条红边。
    /// 「永远正对成像平面」比「永远正对房心」稳得多，转头时也不会跟着扫过去。
    ///
    /// 不适用于贴在墙上的门板：门要跟着墙走，转过来就飘了。
    ///
    /// 朝向约定：TMP 的可读面在自身 -Z 侧，复制相机 rotation 后 forward 与视线同向，
    /// 正好落在可读面上（与 <see cref="WorldHintLabel"/> 的飘字一致）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BillboardToCamera : MonoBehaviour
    {
        private Camera cam;

        private void OnEnable()
        {
            // 场景重新加载后相机引用会失效，这里先清空，交给 LateUpdate 惰性重取。
            cam = null;
        }

        private void LateUpdate()
        {
            if (cam == null)
            {
                cam = Camera.main;
                if (cam == null)
                {
                    return;
                }
            }

            transform.rotation = cam.transform.rotation;
        }
    }
}
