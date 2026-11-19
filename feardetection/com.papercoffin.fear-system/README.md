# PaperCoffin Fear System

An embedded Unity Package Manager package for Muse S Athena EEG acquisition, experimental binary fear inference, and a shared manual/EEG fear display. The supported target is Windows desktop. The package includes the inference interface and requires a separately trained compatible model for device classification.

## Architecture

Muse S Athena → BrainFlow → causal filtering and signal screening → 20 log-power features → optional model and temporal decision → localhost WebSocket → AthenaReceiver → EEGFearLevelAdapter → shared display or game effects. A manual button can call the same display directly. The Python backend is a separate process. Unity handles networking through a single-slot mailbox and applies changes on the main thread. Your game owns scene transitions and process supervision.

## Requirements and installation

The project uses Unity 6000.6.6f1 and Unity UI (uGUI) 2.6.0, declared in package.json. The Windows 11 x64 development environment uses CPython 3.14.7, BrainFlow 5.22.1, NumPy 2.5.4, SciPy 1.18.1 and websockets 15.0.1. Optional training and backend tests use scikit-learn 1.9.1. Optional Windows freezing uses PyInstaller 6.22.3. Real acquisition requires a Muse S Athena and a Windows Bluetooth adapter. Manual and simulation paths require no headband.

PaperCoffin discovers this embedded package from its Packages directory. For a separate Unity project, use Package Manager → Add package from disk and choose this folder's package.json. After the folder is committed and published to the GitHub repository, use Add package from git URL with:

```
https://github.com/qtcy666/PaperCoffin.git?path=/Packages/com.papercoffin.fear-system
```

Append # followed by the published tag, branch or commit to pin a revision. Private repositories require your normal Git authentication. Import Basic Unity Integration from the package's Samples tab, open BasicFearDemo.unity and enter Play mode.

## Python backend

In PowerShell from this package folder:

```powershell
py -3.14 -m venv .venv
$py = '.venv/Scripts/python.exe'
& $py -m pip install './Backend[research]'
& $py -m unittest discover -s Backend/tests -v
& $py -m fear_system.service --mode simulate --demo-states --seconds 60 --record demo.jsonl
& $py -m fear_system.service --mode replay --input demo.jsonl --seconds 60
& $py -m fear_system.service --mode device --mac 'YOUR_DEVICE_MAC' --seconds 60 --model path/to/model.json
```

Run one service at a time. Use a new recording filename each time. Configure the endpoint with --port and the matching receiver Inspector value, which defaults to ws://127.0.0.1:8765. Close other apps connected to the headband. Device mode retries failures without falling back to simulation. Omit --model to check hardware and quality while classification remains unknown. For a packaged player, install './Backend[freeze]' and run Backend/build/freeze.py with the Unity player output directory. The generated EEG/player.json specifies port, mac and model relative to that file. Keep local settings and models private. The device-only player entry takes --config, --token and --parent. The parent game owns startup and shutdown. See [API](Documentation~/API.md) for acquisition and player interfaces.

## Acquisition and model

BrainFlow Board 67 resolves EEG and timestamp rows from its API. EEG is sampled at 256 Hz in microvolts in TP9, AF7, AF8, TP10 order. The backend requests preset p1041 with low latency, uses the native reference and does no digital rereference. AUX streams never enter model input. The device timestamp is the BrainFlow timestamp and received is the host wall clock. Alignment and BLE timing require separate validation.

The pipeline applies a causal order-4 Butterworth 1–45 Hz bandpass in SOS form. Notch is disabled by default. There is a two-second warmup. Nonfinite values, timestamps that reorder or jump, excessive amplitude and flat windows invalidate data. The default 1 s window supports 0.5 and 0.75 s alternatives. The stride is 0.1 s, rounded on the absolute sample grid. Features are ordered channel-major, with bands [1,4), [4,8), [8,14), [14,31), [31,45) Hz. Each feature is log10 integrated power after demeaning, Hann taper and one-sided FFT PSD.

The JSON model has schema_version 1, the exact features contract returned by fear_system.inference.contract(Config()), model_version, dataset, manifest, validation, validity, 20-element mean, scale and weights, intercept and threshold. Scales must be positive. Validity is experimental_athena or validated_athena. These declarations do not establish accuracy. The service rejects mismatches. Use research.fit_baseline and research.export_bundle with an isolated subject, trial and stimulus split. Choose the threshold using development data. The raw score is ((features - mean) / scale) dot weights + intercept. The score has no validated probability interpretation. The service applies EMA and hysteresis to state decisions. Binary inference maps non_fear to 0 and fear to 2. Level 1 can be selected manually or provided by a compatible explicit upstream level. Three physiological intensities have not been validated.

## WebSocket v1

See the [field reference and message example](Protocol/README.md) and [JSON Schema](Protocol/fear_message.schema.json). The backend emits snapshots roughly every 100 ms. The sequence increases within a session. Unknown carries a reason, no level and typically no score, except a valid score awaiting a hysteresis decision. Simulation fixtures explicitly identify their source.

## Unity public API

Use namespace PaperCoffin.EEG. Add AthenaReceiver to a GameObject. Set endpoint and optionally bind atmosphereLight. effectIntensity, transitionSeconds and smoothing configure the light. Enable useLocalThreshold only to override the receiver's local binary visual state from fearThreshold. An explicit wire level still drives the display. Use showOverlay for diagnostics. Simulation is allowed in Editor/development builds and rejected by non-development players.

Add FearLevelDisplayController to a panel and wire indicator, levelLabel and sourceLabel in the Inspector before activation. Add EEGFearLevelAdapter and bind its display. Set its optional source to select a receiver explicitly. Otherwise, it attaches to the first active receiver at enable. Create or activate the receiver first. Use the receiver event directly if your scene needs explicit source selection or a custom effect:

```csharp
using PaperCoffin.EEG;
using UnityEngine;

public sealed class FearEffect : MonoBehaviour
{
    public AthenaReceiver receiver;
    public FearLevelDisplayController display;

    void OnEnable() => receiver.FearLevelReceived += Apply;
    void OnDisable() => receiver.FearLevelReceived -= Apply;

    void Apply(int level, bool simulated)
    {
        if (level < 0) display.SetUnknownFromEEG();
        else display.SetFearLevelFromEEG(level);
        display.SetSimulationLabel(simulated);
    }
}
```

Use either this event subscription or the supplied adapter per display. The receiver exposes State, Level, Mode, Connected, Simulated, DeviceStatus, SignalStatus, ModelStatus, TransmissionMs, ProcessingLatencyMs and VisualTransitionMs. Use SetFearLevelFromButton(int) in a Unity Button event. SetFearLevelFromEEG(int) and the button entry share the same render path. Levels 0/1/2 are green/yellow/red. Unknown uses -1 and gray. There is no source priority. Active EEG heartbeats can overwrite a manual update.

## Manual testing and recovery

Run the sample without a service and press all three buttons. Start simulation with --demo-states to observe scripted EEG changes on the same panel. Stop the service to observe gray unknown and test that manual controls continue afterward. With no model or an incompatible model the backend emits unknown. After about 400 ms without new data, the backend resets the signal pipeline. Unity independently expires stale messages and reconnects. Acquisition must warm up again after reset. See [troubleshooting](Documentation~/Troubleshooting.md).

## Performance and limitations

Stage 5's 40 s synthetic run measured preprocessing batch P95 of 5.30 ms and local socket send-call P95 of 0.34 ms. Those measurements exclude hardware acquisition, classifier execution, network delivery and Unity application. End-to-end latency and real-device classification require separate validation. No real model or weights are bundled.

## License and notices

No applicable first-party redistribution license was established. This package does not grant a license. Confirm publication rights before uploading. External dependencies are installed separately. See [third-party notices](THIRD_PARTY_NOTICES.md).


