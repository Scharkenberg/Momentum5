# Other remakes, read on 2026-12-25

All three are MIT: copied code needs its notice in `THIRD_PARTY_NOTICES.md`.

| Project | What it is |
|---|---|
| Ariazonaa/momentum-control | C# / WinUI 3 / Native AOT, M4 and partly M5 (fw 6.21.5, checked on hardware under Linux only). Our M5 fixtures come from it. |
| gjabell/momentumctl | Small Rust command line for the M4 |
| Zhengyang-Liu/m4-companion | macOS menu bar app and widget for the M4 |

Built on 2026-12-25, own code:

1. **Battery from Windows** while the app is not connected (`WindowsBattery`). The property is `{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2`. It keeps the last value after a disconnect, so it is read only while Windows says connected.
2. **Start with Windows** in the tray (`Autostart`, a `StartupTask` in the manifest).
3. **Command line through the running app** (`ControlPipe`). Two processes on one RFCOMM channel split the incoming data, so `m5ctl` never opens a second connection.
4. **Less memory in the tray** (`MemoryTrim`): a collection, then the working set goes back to Windows. Private memory is not the same figure.
5. From m4-companion: **switching the second device in one click** (`HeadsetActions.SwitchAsync`), with the old one reconnected when the new one doesn't answer.

Not useful here: the M4 presets (5 bands), their stricter blocks (disconnect, low latency), BTD 700 support without the dongle.
