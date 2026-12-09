# Lossless Scaling Settings.xml: schema for 3.2.2.0 (#124)

Where: `%LOCALAPPDATA%\Lossless Scaling\Settings.xml`. LS writes it the first time it runs and reads it only when it starts.
It keeps no backup. Game Atlas reads it with `XDocument` and writes only through `LsSettingsWriter` (#125).

Source: a real file written by Lossless Scaling 3.2 (`tests/GameAtlas.Core.Tests/Fixtures/LosslessScaling-Settings.xml`).
It has the default profile and one user profile with a filter. Items marked **to confirm** still need checking against a
file from the ROG Xbox Ally X with Auto Scale and frame generation on, as part of the #130 test matrix.

## File

- UTF-8 with `<?xml version="1.0" encoding="utf-8"?>`, 2-space indentation, CRLF line ends (as written by .NET's
  `XmlSerializer`). The BOM is kept as found.
- Root `<Settings>` with `xmlns:xsi` and `xmlns:xsd` declarations. Element names are PascalCase and case-sensitive.
- Booleans are `true` / `false`. Numbers use `.` as the decimal point (`ScaleFactor` `1.5`, `WindowWidth` `814.4000000000001`).

## Global elements (children of `Settings`)

| Element | Example | Game Atlas |
|---|---|---|
| `WindowMaximized`, `WindowHeight`, `WindowWidth`, `ProfileListWidth` | `true`, `640` | never touched |
| `Hotkey` | `S` | required; read; #132 writes its own chord and keeps the user's |
| `HotkeyModifierKeys` | `Alt Control` (space-separated) | required; as above |
| `GpuPreference` | `0` | never touched |
| `StartAsAdmin` | `false` | required; read |
| `StartAtWindowsStartup` | `false` | required; #123 sets `false` (Game Atlas starts LS) |
| `MinimizeToTray`, `CloseToTray` | `false` | required; #123 sets `true` |
| `Language`, `Theme` | `English`, `System` | never touched |
| `GameProfiles` | | required; holds the `Profile` elements |

## Profile elements (`Settings/GameProfiles/Profile`)

The first profile is LS's default. Its `Title` is stored localised (`Default`, seen as `預設` in Chinese), so it's matched
by position, never by title. It has no `Filter`.

| Element | Values seen | Required | Notes |
|---|---|---|---|
| `Title` | `Default`, `My own profile` | yes | Atlas profiles: `GameAtlas · <game>` (#126) |
| `Filter` | `mygame.exe` | no | exe name, full path or window title; `;`-separated |
| `AutoScale` | `false` | yes | Auto Scale on a filter match |
| `AutoScaleDelay` | `0` | yes | **to confirm** unit (seconds or ms) in #130 |
| `ScalingMode` | `Auto` | | |
| `ScalingFitMode` | `AspectRatio` | | |
| `ScaleFactor` | `1.5` | | |
| `ResizeBeforeScaling`, `WindowedMode` | `false` | | |
| `ScalingType` | `Off`, `FSR` | | upscaler (#258): Game Atlas writes `Off`, `LS1`, `FSR`, or a value already in the file |
| `FSRType`, `LS1Type`, `Anime4kType` | `ORIGINAL`, `BALANCED`, `S` | | |
| `LSFG2Mode` | `X2` | | LSFG 2 only |
| `FrameGeneration` | `LSFG3`, `Off` | yes | Atlas profiles: `LSFG3` on, `Off` off |
| `LSFG3Mode1` | `FIXED` | yes | `FIXED` / `ADAPTIVE` (**to confirm** the adaptive spelling) |
| `LSFG3Multiplier` | `2` | yes | 2, 3, 4 in Fixed |
| `LSFG3Target` | `120` | yes | adaptive target fps |
| `LSFGFlowScale` | `100` | yes | 25–100 |
| `LSFGSize` | `PERFORMANCE` | yes | Performance Mode on; `BALANCED` off (**to confirm**) |
| `Sharpness`, `LS1Sharpness`, `VRS` | `5`, `1`, `false` | | #258: sharpness 1–10 goes to `LS1Sharpness` for LS1, `Sharpness` for FSR |
| `ClipCursor`, `AdjustCursorSpeed`, `HideCursor`, `ScaleCursor` | | | |
| `SyncMode` | `DEFAULT` | | |
| `MaxFrameLatency` | `3` | | |
| `GsyncSupport`, `HdrSupport`, `DrawFps` | | | |
| `CaptureApi` | `DXGI` | | `DXGI` / `WGC` |
| `QueueTarget`, `PreferredGpuId`, `OutputDisplayId` | `1`, `0`, `0` | | |
| `CropInput`, `CropInputLeft/Top/Right/Bottom` | | | |
| `MultiDisplayMode` | `true` | | |

Elements Game Atlas doesn't know are kept as they are. An unknown value (say `LSFG3Mode1` = `TURBO`) is read as a plain
string and never stops the rest from being read.

## Gate

`LsSchema.TestedVersions = { "3.2.2.0" }`. On that version, with every required element present, the file is
**Writable**. An untested version with a valid schema is **ReadOnly** (the hidden developer setting can allow writes). A
missing required element is **ReadOnly** and the paths are logged. An empty, truncated or unparseable file, or one with no
root, is **Corrupt** (LS resets every setting when it meets such a file); Game Atlas offers its newest backup.

To add a version: open its Settings.xml, check every row above, update this file and `TestedVersions`.
