# API

Python: fear_system.core.Config, Pipeline.push(timestamps, eeg), features(filtered, config), fear_system.inference.Bundle(path, config).score(x), Temporal.update(score), and fear_system.research.extract_trial, validate_split, fit_baseline and export_bundle. Pipeline.push expects N timestamps in seconds and N × 4 values in microvolts. It returns windows containing start, end, valid, reasons and, for extracted windows, feature.

Use python -m fear_system.annotate --output events.jsonl --subject SUBJECT --session SESSION to mark start/end neutral or fear_related intervals, stimulus_onset and subjective_fear_onset. Enter each event with trial and stimulus identifiers. The annotation clock is the operator's host clock. Use python -m fear_system.export_recording --record raw.jsonl --events events.jsonl --output labeled.jsonl to retain intervals, incomplete trials and quality. Batch-to-interval matching uses host receipt time and requires alignment review before training.

The Windows player endpoint uses ws://127.0.0.1:PORT/TOKEN. A matching client can send the text shutdown command. The Python process also exits when the supplied parent handle is signaled. Keep the token local. The normal development endpoint has no token and binds only to loopback.

Unity public methods and event signatures are in the package README.
