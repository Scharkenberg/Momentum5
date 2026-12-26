# ref/10 Official app parity (Smart Control Plus 1.6.3, M5 fw 6.21.5)

Every headset and sound feature the official app offers for the M5 (model 12, `M5AEBT`), and where it is in ours. Sources: decompiled app, phone HCI logs of 2026-10-14/15, app database, screenshots, printed manual.
Vendor is S (0x0495) unless Q (0x001D) is written. **New** = added 2026-12-23; the headset results are at the end.

## In our app

| Feature | Commands | Values and app logic | Before | Now |
|---|---|---|---|---|
| Noise control Adaptive / Custom / Off | 1A00 `[mode,v]`, 1A04, read 1A01 1A05 | Off = adaptive off, then ANC off | present | same |
| ANC to transparency slider | 1A02 / 1A03 | 0..100 | present | same |
| Anti-wind Auto / Max | 1A00 `[1,v]` | 0 off, 1 max, 2 auto; auto reads back as 1 | present | same |
| Transparency on calls | 0805 / 0806 | 0..4 | present | same |
| Pause audio in transparency | 1800 / 1801 | bool | present | same |
| Sound mode | 0803 / 0804 `[00][m]` | 0 off, 1 equalizer, 2 speech clarity ("podcast"), 3 personal | mode 3 blocked | **New**: mode 3 allowed |
| Equalizer | 1001 `[i][dB x 10]`, 1003, config 1000 | 8 bands, -6..+6 dB: 90, 325, 1500, 2500, 4500, 8000, 13000, 16000 Hz | present | same |
| Bass boost | 1008 / 1009 | turning it on while the mode is off sets mode 1 first | rule missing | **New**: rule added |
| Presets | app side, through 1001 | neutral, rock, pop, dance, hip-hop, classical, movie, jazz; hide, restore, sort, own presets, share | own set of four | **New**: all names, sorting, hiding; values approximate, see below |
| Preset for another band count | app side | converted with a message | refused | **New**: converted along the frequency axis |
| Sound check | app side, through 1001 | five A/B questions; gain = sum of the chosen curves, the open question x 1, the others x 2/3; tables in `SoundCheck.cs` | missing | **New** |
| Personal profile on / off | 0803 `00 03`, state 2001 (push 2081) | 0 none, 1 disabled, 2 stored but not in use, 3 in use, 4 calibrating; switching on turns immersive audio off first | "use the phone app" | **New** |
| Personal profile values | 2002/2003 6 x f32 thresholds, 2004/2005 6 x f32 ratios, 2006/2007 3 x f32 gains + grid x, y | order low, middle, high | missing | **New**: shown, saved on the PC, restored |
| Immersive audio | 3604 / 3605 | excludes the personal profile | present | **New**: turns the profile off by itself |
| Head tracking | 3602 / 3603 | needs immersive audio | present | same |
| Head position dial | 3608 start, 3609 stop, push 368D 3 x i16 yaw, pitch, roll | within 10 = facing; above 0 = turned left | missing | **New**; runs only while the switch is on |
| Room simulator | 3600 / 3601 `[on][level]`, push 3681 | 0..100 | raw bytes | **New**, developer mode only: the phone app has the slider in its code but does not show it for the M5 |
| Hi-Res 24 bit / 96 kHz | 0405 / 0406 | **inverted: 0 = on**; needs a restart | wrong ("BtCompatibility"), no UI | **New** |
| aptX Lossless 16 bit / 44.1 kHz | 0407 / 0408 | 1 = on; needs a restart | missing | **New** |
| Restart after a mode change | 060F, no payload | "Apply & restart" | missing | **New**, after a question |
| Codec and sample rate | 0800 (push 0880), 081A (push 089A) | names in `AudioCodecs` | number only, no UI | **New** |
| Microphone codec | 081E (push 089E) `[codec][u32 Hz]` | 255 = not in use | missing | **New** |
| Multipoint switch | Q 0E00 / 0E10, push Q 0E80 | 1 = on | missing | **New** |
| Paired devices | 1409, 140D, 140E `[mac]`, 1413, 1414 | 02 = connected, 01 = paired | read only | **New**: connect 140F, disconnect 1410, forget 1412 (disconnects first); not offered for this PC |
| On-head detection, smart pause, auto-answer | 0400/0401, 080C/080D, 080A/080B | the last two need the first | present | same |
| Auto power off | 0600 / 0601 | never, 15, 30, 60 min | present | same |
| Comfort calls | 0814 / 0815 | bool | present | same |
| Battery and charging, battery protection | 0603, 0602, 060A / 060B | | present | same |
| Tone and voice prompts, volume | 0801 / 0802, 081C / 081D | off, tones, voice; -20..+6 | present | same |
| Prompt language | 0807 | 0 English, 1 German, 2 French, 3 Spanish | not shown | **New**: shown |
| Touch controls | 1606 / 1607 | 1 = locked | present | same |
| Gesture lists General / Playback / Calls | none (fixed on the M5) | from the manual | General only | **New**: all |
| Sound zones | app side | enter and leave: preset and noise control; notification | enter only | **New**: leave actions, adaptive and custom, notification switch, editing. Radius 20 m..50 km (theirs 100 m..1 km) and no limit of 20 zones |
| Find headphones | app side | last place it was connected | missing | **New**: last connected time, and place when places are on. We do not set auto-off to Never as the phone app does |
| Rename, product details | 2801 / 2802, 1200 1201 1206, Q 0003 | 16 bytes | present | same |
| Factory reset, firmware | 0040, Q 0C00.. | | not in the app | never sent; the official app does both |

## Left out, with the reason

| Feature | Reason |
|---|---|
| Hearing test and fine-tuning grid of Sound personalization | Uses Fraunhofer IDMT's licensed native library and the app's own audio tracks. The profile it makes can be used, saved and restored here. |
| Exact M5 preset values | They sit in the app's encrypted assets, which were not opened. Ours are the MOMENTUM 4 curves (5 bands, assumed 50/250/800/3000/8000 Hz) spread over 8 bands. To get the real ones: pick each preset in the phone app and read the equalizer here. |
| Low latency / "gaming mode" 0817 | Built, behind a kill switch that is off. See below. |
| Phone Dolby state 3606 | Tells the headset that the phone renders Dolby itself. Never true on this PC. |
| Voice prompt languages | Changing one is a firmware-style download. |
| Preset share links | Go through Sennheiser's server. Ours shares files and text. |
| Parametric EQ write (100A..1011, 1012), crossfeed, hearing enhancement, sidetone levels, fit test, mono, balance, volume limit, Auracast, DAC filter, eco mode 0608, AMBEO, transmitters, soundbars | In the app for other models. The app never asks an M5 for them and shows no screen. |
| Account, news, feedback, tile order, explore features | Not headset or sound features. |

## How the official app uses low latency

- It is called gaming mode in the code: `0817 [0/1]`, `0818` read, push `0898`.
- The audio mode screen offers Standard, High quality and Low latency. Low latency sends Hi-Res off (`0405 01`), Lossless off (`0407 00`), then `0817 01`, each only if the headset supports it. Then it offers the restart (`060F`). Standard and High quality send `0817 00`.
- Support is not asked from the headset. It comes from a `support` list in the product settings that ship with the app (`ecoMode`, `gamingMode`, `aptX96kHz`, `aptXLossless`). That file is encrypted and was not opened. In the phone logs the app reads `0406` and `0408` from the M5 but never `0818`, so `gamingMode` is not in the M5's list in 1.6.3 (inferred).
- **The M5 itself has it.** In our log of 2026-10-15 on fw 6.21.5: `0817 01` was accepted, `0898 01` was pushed and `0818` read 01. Two seconds later it was switched off again and read 00. No audio was playing, Hi-Res was not changed and there was no restart, so whether it lowers the delay is not known.
- A retailer lists low latency audio for the M5 as coming in a firmware update, and Sennheiser says low latency needs an aptX Adaptive source (both read from search results only, 2026-12-24). Over this PC's own Bluetooth the M5 reported plain aptX at 44.1 kHz.
- No automatic off on disconnect or exit was found in the app.

## Low latency in our app

Joe suspects firmware 6.21.5 caused the trouble of the first attempt and that Sennheiser did not deliver the promised update in 2026. So it is built but off.

- **Kill switch:** Headset > Low latency > Allow low latency (`LowLatencyAllowed`, off by default). While it is off, `SafetyGate` refuses `0817 01`, whoever sends it, and `0818` is never read. `0817 00` always passes, so the headset can't get stuck. The m5ctl tool has no switch and stays blocked.
- **On:** saves Hi-Res and Lossless, turns both off, sends `0817 01`, reads it back, offers a restart. A failure puts everything back.
- **Off:** `0817 00`, then the saved Hi-Res and Lossless. Turning the kill switch off does the same, or at the next connection if the headset is away. Turning Hi-Res or Lossless on also leaves the mode.
- **Firmware:** a compatible newer 6.21.x works with the kill switch alone. A firmware the app does not know (another major or minor version) needs developer mode, or a new entry in `M5Profile.Verified`.
- **Reminder:** when the headset reports a firmware other than 6.21.5, the Headset page says so and links to Low latency.
- **Log:** `logs\lowlatency.jsonl`, only while allowed: raw frames of the commands involved, every step with its time, codec and rate changes, connection changes, what survived a restart, battery drops with the time they took. The page shows battery use per hour and the measured delay, with the mode on and off. The export contains this file and `connection.log`.
- **Delay test:** a click every second and a light the user shifts until both match. Includes Windows' own start-up time, so compare, don't quote.
- Checked in the simulator only. Nothing was sent to the headset.

## Tested on the headset (2026-12-24, fw 6.21.5, over this PC)

All values were restored; a full read before and after differs only in the wear sensor and the device order.

| What | Result |
|---|---|
| Sound mode 0..3, personal profile on/off | accepted, read back, push `0884` |
| Profile values 2002 / 2004 / 2006, same values back | accepted. The state goes to 1 after the first write and back to 2 after the third, so always write all three |
| Immersive audio, head tracking, room 3600 | accepted. Push `3681` does not follow the setting and is no longer used |
| Head position 3608 / 3609 | about 2 to 3 pushes a second, stops at once. All zero in silence; real values while audio plays, up to -37 seen with the head turning, so degrees fit |
| Hi-Res 0405, Lossless 0407 | accepted, pushes `0486` / `0488`, both survive the restart. Effect on the codec not seen: this PC only offers aptX 44.1 kHz |
| Restart 060F | the link was back 5 s later, by itself |
| Multipoint Q 0E00 | accepted, 1409 goes from 1 to 2, this PC stays connected |
| Connect 140F | acknowledged at once; the outcome comes as `1491`. The phone's Bluetooth was off, so it did not answer (state 1 after 8 s). The app now waits for it and says so |
| Disconnect 1410 | accepted, push `1491 [mac][01]` |

Fixed because of this: sound mode, Hi-Res and Lossless now follow changes made elsewhere; Q and filter type showed the band number instead of the value; the connect result.

Two devices (tested later the same evening): with multipoint on, `140F [phone]` connected the phone while this PC stayed, and `1410 [phone]` disconnected it again. The earlier failed attempts, when Windows listed the headset as not connected, stay unexplained.

Against locking this PC out:

- `140F` is refused while multipoint is off, and multipoint can't be turned off while another device is connected. Both checked in the simulator.
- While the headset doesn't say which entry is this PC (`1413` empty, zero or not in the list), no device can be changed. Checked in the simulator with a zero `1413`.
- Disconnect in the app switches the Windows audio profiles off. `SoundOff` in the settings remembers that, and the app switches them on again when it exits, or at its next start after a crash or a shutdown. Checked in the simulator without the Windows call itself; needs one try with the headset. On the headset on 2026-12-25: Disconnect, 4 s later Connect: ready after 4.5 s. Disconnect and quit at once: all profiles on and connected again after 7 s.

Still open: forget 1412, restoring a different profile, Hi-Res and Lossless from an aptX Adaptive source, and 0817 (only when Joe wants it).
