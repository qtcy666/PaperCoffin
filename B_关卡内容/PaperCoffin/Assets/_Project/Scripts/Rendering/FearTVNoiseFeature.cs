using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;
using static UnityEngine.Rendering.RenderGraphModule.Util.RenderGraphUtils;

namespace PaperCoffin.Game.Rendering
{
    /// <summary>
    /// 对峙高恐惧时的「老电视黑白抖动」全屏后处理。
    /// 强度由全局 shader 参数 _FearTVAmount 控制（0 不动画面 / 1 满强度），
    /// 由 Ghost3DConfrontationDirector 每帧写入；强度接近 0 时不入队，零成本。
    /// </summary>
    public sealed class FearTVNoiseFeature : ScriptableRendererFeature
    {
        private static readonly int AmountId = Shader.PropertyToID("_FearTVAmount");
        private static readonly int ResId = Shader.PropertyToID("_FearTVResolution");
        private static readonly int TimeId = Shader.PropertyToID("_FearTVTime");
        private static readonly int BlitTexId = Shader.PropertyToID("_BlitTexture");
        private static readonly int BlitScaleBiasId = Shader.PropertyToID("_BlitScaleBias");

        [SerializeField] private Shader shader;
        [SerializeField] private RenderPassEvent injectionPoint = RenderPassEvent.AfterRenderingPostProcessing;

        private Material material;
        private FearTVNoisePass pass;

        public override void Create()
        {
            if (shader == null)
                shader = Shader.Find("Hidden/PaperCoffin/FearTVNoise");

            if (shader == null)
            {
                Debug.LogError("[FearTVNoise] 找不到 Hidden/PaperCoffin/FearTVNoise shader，效果将跳过。");
                return;
            }

            material = new Material(shader) { name = "FearTVNoise (runtime)" };
            pass = new FearTVNoisePass(material, ResId, TimeId, BlitTexId, BlitScaleBiasId)
            {
                renderPassEvent = injectionPoint
            };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (material == null || pass == null) return;
            var camType = renderingData.cameraData.cameraType;
            if (camType == CameraType.Preview || camType == CameraType.Reflection) return;

            // 强度为 0 时完全跳过，不影响 2D 房间画面与其它阶段。
            if (Shader.GetGlobalFloat("_FearTVAmount") <= 0.001f) return;

            renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && material != null)
            {
                Destroy(material);
                material = null;
            }
        }

        private sealed class FearTVNoisePass : ScriptableRenderPass
        {
            private readonly Material mat;
            private readonly int resId, timeId, blitTexId, blitScaleBiasId;
            private readonly ProfilingSampler sampler = new ProfilingSampler("FearTVNoise");
            private readonly MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            private const string PassName = "FearTVNoise";

            public FearTVNoisePass(Material material, int resId, int timeId, int blitTexId, int blitScaleBiasId)
            {
                mat = material;
                this.resId = resId;
                this.timeId = timeId;
                this.blitTexId = blitTexId;
                this.blitScaleBiasId = blitScaleBiasId;
            }

            private class PassData
            {
                public Material material;
                public MaterialPropertyBlock properties;
                public TextureHandle source;
                public TextureHandle destination;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer) return;

                TextureHandle source = resources.cameraColor;
                if (!source.IsValid()) return;

                var desc = renderGraph.GetTextureDesc(source);
                desc.name = "FearTVNoiseSource";
                desc.clearBuffer = false;
                var copy = renderGraph.CreateTexture(desc);

                // 拷一份当前颜色，作为 shader 的 _BlitTexture 输入。
                renderGraph.AddBlitPass(source, copy, Vector2.one, Vector2.zero, passName: "FearTVNoise Copy");

                var destination = resources.activeColorTexture;

                using var builder = renderGraph.AddRasterRenderPass<PassData>(PassName, out var data, sampler);
                data.material = mat;
                data.properties = mpb;
                data.source = copy;
                data.destination = destination;

                builder.UseTexture(copy, AccessFlags.Read);
                builder.SetRenderAttachment(destination, 0, AccessFlags.Write);

                builder.SetRenderFunc((PassData d, RasterGraphContext ctx) =>
                {
                    // source / destination 同尺寸，identity scaleBias 即可。
                    d.properties.Clear();
                    d.properties.SetTexture(blitTexId, d.source);
                    d.properties.SetVector(blitScaleBiasId, new Vector4(1f, 1f, 0f, 0f));
                    ctx.cmd.DrawProcedural(Matrix4x4.identity, d.material, 0, MeshTopology.Triangles, 3, 1, d.properties);
                });
            }
        }
    }
}
