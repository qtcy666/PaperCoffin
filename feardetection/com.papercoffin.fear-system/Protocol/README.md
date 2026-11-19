# Fear WebSocket protocol v1

A server at ws://127.0.0.1:8765 sends UTF-8 JSON text snapshots. Match the port in the Unity Inspector. Device player builds can require an exact token path. Sequence is monotonic within a session. The receiver ignores an older sequence in the current session and checks host time freshness before using the level.

```json
{
  "protocol_version": 1, "seq": 20, "session_id": "fixture-example",
  "mode": "simulate", "timestamp": 1794879000.01, "sent_at": 1794879000.02,
  "window_start": 1794878999.01, "window_end": 1794879000.01,
  "feature_version": "muse-logpower-v1", "model_version": "unavailable",
  "state": "unknown", "fear_state": "unknown", "decision_score": null,
  "fear_score": null, "fear_level": null, "model_status": "unavailable",
  "unknown_reason": "model_unavailable", "simulated": true, "valid": false,
  "stable": false, "quality_reasons": ["model_unavailable"], "service_ready": true,
  "device_status": "streaming", "signal_status": "valid",
  "score_kind": "raw_decision_not_probability"
}
```

| Fields | Meaning |
| --- | --- |
| protocol_version, feature_version | Wire and pipeline versions used by the Unity acceptance guard |
| session_id, seq | Producer run identifier and sequence for that run |
| mode, simulated | simulate/replay/device and explicit simulation provenance. Replay can carry simulated data |
| timestamp, sent_at | Host Unix seconds at polling and immediately before sending |
| window_start, window_end | Window timestamps in seconds. Zero when absent. Replay re-anchors timestamps |
| state, fear_state | Legacy and canonical state. Current output uses fear, non_fear and unknown. Unity accepts legacy nonfear |
| decision_score, fear_score, score_kind | Legacy alias and raw standardized linear decision score, or null. No calibrated probability |
| fear_level | 0, 1, 2 or null. The backend emits 0/2 from binary inference. Unity handles an explicit 1. Missing/null falls back to valid binary state. Unknown never maps to a numeric level |
| model_version, model_status | Bundle version or fixture/unavailable marker and validity, unavailable or rejection status |
| unknown_reason, quality_reasons | Human-readable rejection or readiness information. Empty unknown_reason for known states |
| valid, stable | Backend readiness of the published decision. Neither flag establishes accuracy |
| service_ready, device_status, signal_status | Service snapshot readiness, recent acquisition state and window quality. Check mode to interpret acquisition state |

The schema describes v1 snapshots and allows legacy messages that omit additive fields. Receiver policy also checks window freshness, supported modes, model marker and simulated input policy.
