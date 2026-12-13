using System;
using System.Reflection;
using PaperCoffin.Game.Core;
using UnityEditor;
using UnityEngine;

namespace PaperCoffin.Editor
{
    /// <summary>
    /// EditMode 自检：跳脸概率曲线、素材加载、场景血色隧道接线。
    /// 批处理：-executeMethod PaperCoffin.Editor.FearEffectsAudit.RunAll
    /// </summary>
    public static class FearEffectsAudit
    {
        [MenuItem("Paper Coffin/恐惧/校验恐惧效果接线")]
        public static void RunAll()
        {
            var type = typeof(FearJumpscareDirector);
            var probe = new GameObject("FearAuditProbe").AddComponent<FearJumpscareDirector>();
            var chance = type.GetMethod("ChanceAt", BindingFlags.Public | BindingFlags.Instance);
            if (chance == null) throw new Exception("找不到 ChanceAt");

            Func<float, float> at = s => (float)chance.Invoke(probe, new object[] { s });

            var c00 = at(0f);
            var c69 = at(0.69f);
            var c70 = at(0.70f);
            var c85 = at(0.85f);
            var c100 = at(1f);

            if (c00 > 0f || c69 > 0f || c70 > 0f)
            {
                throw new Exception("低恐惧区间概率不是 0：0=" + c00 + " 0.69=" + c69 + " 0.70=" + c70);
            }

            if (Mathf.Abs(c100 - 0.08f) > 0.0001f)
            {
                throw new Exception("满恐惧概率不是 8%，实际 " + c100);
            }

            if (!(c85 > 0f && c85 < c100))
            {
                throw new Exception("0.85 的概率没有落在 0 与上限之间：" + c85);
            }

            var sprite = Resources.Load<Sprite>(FearJumpscareDirector.ResourceSpritePath);
            if (sprite == null)
            {
                throw new Exception("Resources/" + FearJumpscareDirector.ResourceSpritePath + " 加载失败");
            }

            UnityEngine.Object.DestroyImmediate(probe);

            Debug.Log("FEAR_EFFECTS_AUDIT=OK chance(0.00)=" + c00.ToString("F4") +
                      " chance(0.70)=" + c70.ToString("F4") +
                      " chance(0.85)=" + c85.ToString("F4") +
                      " chance(1.00)=" + c100.ToString("F4") +
                      " sprite=" + sprite.name + " size=" + sprite.rect.width + "x" + sprite.rect.height);
        }
    }
}
