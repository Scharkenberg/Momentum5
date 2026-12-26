# Safety

Every frame to the headset passes `SafetyGate`. There is no way around it, in the app or in `m5ctl` (exit code 3).

| Class | Rule |
|---|---|
| Read | Always allowed. |
| Write | Needs firmware the app knows (Verified or Compatible), or developer mode. The value is read back. |
| Gated | Like Write, but Compatible is not enough. |
| Unknown | Read only, in developer mode, from the Advanced page. |
| Dangerous, Blocked | Never sent. |

**Model.** The model must start with `M5AEBT`, otherwise the app disconnects.

**Firmware** (`M5Profile`): Verified is an exact match with a version tested on the headset (6.21.5). Compatible is the same major.minor with a higher patch. Anything else is read-only unless developer mode is on. To add a tested version, add one line to `M5Profile.Verified`.

**Low latency** (`S:0817 01`) needs its own switch, off by default: firmware 6.21.5 is suspected of draining the battery in that mode. Turning it off is always allowed.

## Never sent

| Command | Why |
|---|---|
| `S:0040` factory reset | Use the button on the headset or the phone app. |
| `S:1403`, `S:1405`, `S:1406` | Remove pairings by index; the app uses `1412` with an address instead. |
| `S:1604` | Resets the touch controls; not understood. |
| `S:0607`, `S:0613`, `S:0685` | Not understood; may cut the connection. |
| `Q:0C00` to `0C03`, `S:0630` to `0634`, `S:0200`, `S:0201`, `Q:0009`, `Q:000A`, `Q:000D` | Firmware update. An unfinished installer was removed on 2026-12-25: no official update has been captured to check it against. It is in the git history (commit 0f02671); the notes are in [PROTOCOL-upgrade](PROTOCOL-upgrade.md) and [fw-format](fw-format.md). |
