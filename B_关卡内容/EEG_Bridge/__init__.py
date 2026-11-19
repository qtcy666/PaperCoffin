"""EEG → 压力值 桥接层 (《守灵》/ Paper Coffin).

进程外桥接:
    [EEG 硬件] --BrainFlow/LSL--> [本包] --WebSocket--> [Unity C# 客户端] --> 压力值 0-100
                                      ^
                              [MockSource] 无硬件时的可控假信号

对外只有一个契约: WebSocket 文本帧 JSON, 20 Hz, 字段见 sources.StressSample.to_json_dict().
"""

__all__ = ["sources", "stress_model", "server"]
