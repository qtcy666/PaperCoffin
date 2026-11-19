# Troubleshooting

- A missing or rejected model produces unknown. Compare the complete feature contract before retrying.
- If the server port is busy, choose a new port and update the Unity endpoint. Do not start multiple copies on the same port.
- If device status stays disconnected, check the Athena Bluetooth link, board version and configured MAC, and close other clients. Wait for the signal warmup after reconnect.
- Fixture messages require Editor or a development player. The Stage 7 game-specific development scene continues to support the test fixture on port 18767.
- The adapter searches for a receiver when enabled. Start the receiver first or subscribe to a selected instance using the public event.
- Headless check commands are PaperCoffin.FearSystem.Editor.PackageChecks.Run (with -quit) and PaperCoffin.EditorTools.AthenaChecksCli.Run (without -quit, with the scripted backend running on port 8765).
