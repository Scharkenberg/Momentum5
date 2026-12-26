# UI and UX review, 2026-12-24

Read from XAML and code against Microsoft's Windows app guidance (settings pages, navigation, touch targets, typography, dialogs, radio buttons, accessibility). Then checked with 132 screenshots of the simulator (dark and light, 360 px, 760 px, 1100 px, connected and disconnected).

## Fixed

| Problem | Fix |
|---|---|
| Errors were invisible in the compact window and the tray panel | Each shows its own error bar |
| No way back from a sub-page in the compact window and tray panel; two Back buttons on some pages in the full window | One shared `PageHeader`, one page map, Alt+Left and the mouse Back button |
| Switches had no name for screen readers | `SwitchRow` names its switch and reads its description |
| Segments sounded like separate on/off buttons and took one Tab each | Radio group: one Tab stop, arrow keys, position |
| Rows in lists and icon buttons read as code or as "Delete" without saying what | Spoken names with the item |
| A preset could be picked while disconnected and nothing happened; a failed change kept showing the new preset | The box is off without a headset and returns to the real preset |
| Presets had ten unlabelled icons, and rename shared a box with save | Text buttons, a rename dialog, a More menu, curves instead of numbers |
| Deleting a preset, a profile copy or a place, and forgetting the headset, happened at once | Asks first. Built-in presets are only hidden |
| Shortcuts had to be typed as text and then applied | Press the keys; applies at once. Combinations that would block typing or copying are refused |
| Technical errors ("HiResAudio: No response to Sennheiser:0405") | Plain sentences; the details go to the log |
| Controls were greyed out without a reason | A short reason on the equalizer, anti-wind, head tracking and auto power off |
| Settings mixed the place editor, logs and duplicates of other pages | Places and logs moved to their own pages, duplicates removed |
| Connect did nothing without a chosen headset, and said Disconnect while connecting | Off without a headset; says Cancel while connecting |
| The auto power off warning on Home could not be closed | Can be closed until the next start |
| Text of 11 px, buttons of 28 px | 12 px and 32 px, the Windows minimums for text and for wide buttons |
| "Log detail" had no effect | Removed |
| Disconnected: unknown settings showed "Never", "Off" or "Custom", the headset was called "Unknown", and Sound and Headset did not say why everything was grey | Empty boxes, the paired name, "Not connected" under the title |
| An old error came back when leaving compact mode | Each view keeps only its own errors |
| Disconnected: sliders showed a position, descriptions stayed bright, "Paused until the headset wakes" was shown even when nothing would wake it | Sliders hidden until known, descriptions dimmed (the reason a switch is off stays readable), the text only shows when it is true |
| The low latency log made the page very long | A list of fixed height |
| At 360 px: "No preference" was cut off, the radius box was centered | "Same", left-aligned |
| An empty Tab stop on Sound, Connections, Personal profile and Bluetooth lab | Lists that only show things are no Tab stops |
| Contrast themes: the border of the selected item, the preset curves and the delay light were drawn in the window colour; the battery and the title bar buttons had fixed colours; disabled labels were faded | `MarkBrush`, system colours, solid labels |
| Large text: the headset name on Home was cut to "M5..." | Battery and button move below the name when it doesn't fit |
| When the headset didn't say which entry is this PC, the buttons vanished without a word and turning multipoint off gave the wrong reason | Says so, and offers Refresh |
| Bluetooth addresses under every paired device | Only in developer mode, or without a name |

## Not checked

Real mouse, keyboard and screen reader use, a real contrast theme (only the colour definitions were read) and a real headset. The Tab order was followed from inside the app (`out/keys.txt`), larger text was imitated by enlarging every text by 1.5. Rows use `LabelPanel`: the label gets room for its longest word, then the control moves below it. `run.log` lists every word that still breaks (`CHECK BROKEN`).

 Screenshots: `research/screenshots/shoot.ps1` (build plus run, about 5 minutes; `-SkipBuild` only the run; `-Only Dark-360-Home` one image; `-Pages "Home,LowLatencyPage,offline"` some pages; `lockout` the multipoint guards; `-Text 1.5` larger text; `-Pages clicks` how fast clicks show and go out, with 30 ms per answer).

## Clicks and energy (2026-12-25)

- A click shows at once. Controls stay usable while a change is being sent; the newest choice goes out next (`SettingViewModel`, `NoiseViewModel`, `SoundViewModel`, `PresetBox`). If the headset refuses, the control goes back.
- Sliders send 80 to 100 ms after the last movement (was 250 to 400).
- Noise settings: only what differs is written, and one shared read follows 200 ms after the last write. Equalizer: only the bands that change.
- Connect: `AppServices.Phase` shows the click before the supervisor gets there. The 1.5 s wait only happens when Windows' audio profiles were off. Disconnect also ends an attempt or a retry wait.
- Waiting for the headset: retries after 1, 2, 5, 10, 30, 60 s, then every 5 minutes; Windows reports when it is back. No BLE scan, because the headset only advertises in pairing mode. No countdown timer.
- The parametric EQ values are only read on their page, the device list once per connection and after a change (14xx push).
- Minimised or in the tray: no head position from the headset, no delay test. Trace refreshes only when there are frames. Places: every 5 minutes, and only while connected.

Measured in the simulator on 2026-12-25 (answers after 30 ms): every click shows at once; switches and noise modes are sent after 1 to 13 ms, sliders after about 150 ms. Frames per start 192 before, 160 now. The packaged native build uses 0 ms CPU per second when idle, 11 context switches per second and 89 MB. Idle use was already this low before; the savings while waiting for the headset are not measured.

On the real headset the same day (app services without a window): switches and noise modes sent after 1 to 9 ms, sliders after 110 to 128 ms; the headset confirmed after 47 to 223 ms, Adaptive after 446 ms. No frames in 100 idle seconds.

## Window width (2026-12-25)

- One page column of at most 568 (`PageColumnWidth`), on Home, the lists and every sub-page. The window is at most 800 wide: menu 200, margins 24, column 568, scrollbar 8.
- The view follows the width, by dragging as well as by the button: below 440 the compact view, from 500 on the full window with icons only, from 624 on with the open menu (column at least 400). `CompactMode` is saved along. The page stays open when dragging.
- Before, a compact window could be dragged to 804 and stayed compact: the menu never opened, and Home had no column.
- Maximize gives full height at the same place. `IsMaximizable = false` left a button that looked active and did nothing.
- Checked in the simulator with `shoot.ps1 -Pages layout`: resizing back and forth, maximize, and the column of 16 pages at 804, 640, 624 and 360. The same start and end on every page.

## Left as it is

- Icon buttons are 32 x 32. Microsoft suggests 40 x 40 for touch; 32 keeps the app compact with a mouse.
- Developer pages only got wording fixes.
