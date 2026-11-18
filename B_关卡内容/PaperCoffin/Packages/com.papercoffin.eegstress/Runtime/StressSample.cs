using System;

namespace PaperCoffin.EEG
{
    /// <summary>
    /// 一帧压力数据。字段与 Python 侧 <c>03_EEG/bridge/sources.py</c> 的 StressSample 一一对应，
    /// 协议变更必须两侧同步改，否则会静默丢字段。
    /// </summary>
    [Serializable]
    public struct StressSample
    {
        /// <summary>帧序号，严格递增。用于检测丢帧与断线。</summary>
        public int seq;

        /// <summary>服务端启动以来的秒数。</summary>
        public float t;

        /// <summary>压力值 0-100 —— 玩法真正需要的量。</summary>
        public float stress;

        /// <summary>放松度 0-100（反向指标，呼吸引导玩法用）。</summary>
        public float calm;

        /// <summary>信号可信度 0-1。低于 0.3 时应降级表现，而不是让画面跟着噪声乱跳。</summary>
        public float quality;

        /// <summary>当前模式或来源描述，例如 "mock:rising"、"brainflow:board39"。</summary>
        public string mode;

        /// <summary>"mock" 或 "brainflow"。</summary>
        public string source;

        /// <summary>服务端当前连接的客户端数，调试用。</summary>
        public int clients;

        /// <summary>该帧是否可用于驱动玩法。</summary>
        public bool IsUsable => quality >= 0.3f;

        /// <summary>压力归一化到 0-1，方便直接喂给插值/后处理权重。</summary>
        public float Stress01 => stress <= 0f ? 0f : (stress >= 100f ? 1f : stress * 0.01f);

        public static StressSample Empty => new StressSample
        {
            seq = -1, t = 0f, stress = 0f, calm = 100f, quality = 0f,
            mode = "none", source = "none", clients = 0
        };

        public override string ToString()
        {
            return $"stress={stress:F1} calm={calm:F1} q={quality:F2} mode={mode} seq={seq}";
        }
    }
}
