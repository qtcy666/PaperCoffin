Shader "Hidden/PaperCoffin/FearTVNoise"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        ZWrite Off Cull Off ZTest Always

        Pass
        {
            Name "FearTVNoise"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            // 全局强度：0 = 完全不动画面，1 = 满强度。
            float _FearTVAmount;
            float2 _FearTVResolution;
            float  _FearTVTime;

            // 8x8 Bayer 有序抖动矩阵——用于亮部的粗网纹，不是雪花。
            static const float BAYER8[64] = {
                 0,32, 8,40, 2,34,10,42,
                48,16,56,24,50,18,58,26,
                12,44, 4,36,14,46, 6,38,
                60,28,52,20,62,30,54,22,
                 3,35,11,43, 1,33, 9,41,
                51,19,59,27,49,17,57,25,
                15,47, 7,39,13,45, 5,37,
                63,31,55,23,61,29,53,21
            };
            float bayer8(int x, int y)
            {
                return BAYER8[(y & 7) * 8 + (x & 7)] / 64.0;
            }
            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            half4 Frag(Varyings input) : SV_Target0
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float amount = saturate(_FearTVAmount);
                float2 uv = input.texcoord.xy;

                if (amount <= 0.001f)
                    return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0);

                // ---- 像素化网格：只用于决定抖动网点的粗度，不用于重新采样画面 ----
                // 直接按原 uv 采样，避免吸附到格心时把稀疏的亮部采空。
                float cellSize = 4.0;
                int2 cell = int2(floor(uv.x * _FearTVResolution.x / cellSize),
                                 floor(uv.y * _FearTVResolution.y / cellSize));
                float2 pixUv = uv;
                half4 src = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, pixUv, 0);
                float3 raw = float3(src.r, src.g, src.b);
                // _BlitTexture 是 HDR 线性色；转成显示空间再判断亮度，阈值才与预期一致。
                float3 col = pow(max(raw, 0.0), float3(1.0 / 2.2, 1.0 / 2.2, 1.0 / 2.2));

                float lum = dot(col, float3(0.299, 0.587, 0.114));

                // ---- 血色：只在极强纯红处保留（口腔/血丝），例图里红色是零星点缀 ----
                float redMask = saturate((col.r - max(col.g, col.b) * 1.6 - 0.18) * 4.0);

                // ---- 亮度门控：暗部直接纯黑，只有被光照亮的地方才有画面 ----
                // 参考图 = 一束光打在脸上，四周/阴影全黑。用 smoothstep 做柔和但明确的阈值。
                float shadowCut = lerp(0.0, 0.12, amount);   // 低于此亮度完全黑
                float lit = smoothstep(shadowCut, shadowCut + 0.14, lum);

                // 亮部做 1-bit 有序抖动（粗网点），保留五官结构而非随机雪花。
                float threshold = bayer8(cell.x, cell.y) - 0.5;
                float dithered = step(0.0, lum - 0.40 + threshold * 0.55);
                float3 mono = float3(dithered, dithered, dithered);

                // 极稀疏的血色噪点，仅出现在亮部，模拟例图里零星红线。
                float speck = hash21(float2(cell.x, cell.y) + floor(_FearTVTime * 9.0) * 7.3);
                float bloodSpeck = (speck > 0.994) ? lit : 0.0;
                mono = lerp(mono, float3(0.72, 0.06, 0.05), bloodSpeck * 0.8);
                mono = lerp(mono, float3(0.66, 0.05, 0.04), redMask * 0.7);

                // 暗部纯黑：lit=0 处输出 (0,0,0)，亮部才是抖动画面。
                float3 shaded = mono * lit;

                // 极偶发的横向撕裂：只挪动被照亮处，暗部依旧黑。
                float frame = floor(_FearTVTime * 14.0);
                float band = hash21(float2(floor(uv.y * 70.0), frame));
                float tear = (band > 0.96) ? (hash21(float2(band, frame)) - 0.5) * 0.05 * lit : 0.0;
                if (abs(tear) > 0.0001)
                {
                    float2 tuv = clamp(pixUv + float2(tear, 0.0), 0.0, 1.0);
                    half4 ts = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, tuv, 0);
                    float tl = dot(float3(ts.r, ts.g, ts.b), float3(0.299, 0.587, 0.114));
                    float tlit = smoothstep(shadowCut, shadowCut + 0.14, tl);
                    float td = step(0.0, tl - 0.46 + threshold * 0.55);
                    shaded = float3(td, td, td) * tlit;
                }

                // 强度混合：amount=1 时完全是"黑底+亮部网点"的恐怖画面。
                float3 finalCol = lerp(col, shaded, amount);
                return half4(finalCol, src.a);
            }
            ENDHLSL
        }
    }
}
