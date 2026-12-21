# On-device AI (#335)

Rules every AI feature in Game Atlas follows, and what we know about Windows' AI on each handheld.

## Levels
| Level | When | Runs |
|---|---|---|
| AI chip (NPU) | the device has one Windows lets apps use | whenever Game Atlas is idle, never during a game |
| Graphics chip / CPU | no usable NPU (ROG Xbox Ally, Legion Go, MSI Claw) | only while charging, never during a game |
| Off | the player turned the feature off, or neither works | never: the normal non-AI behaviour |

`GameAtlas.Core.Ai.AiRules` picks the level, decides when a job may run, and gives Settings its line ("Uses the AI
chip", "Runs while charging (slower on this device)"). Results are cached the same way at every level, so after the
first run every device looks the same. No feature needs AI for anything to work.

## Still to confirm on the ROG Xbox Ally X (50 TOPS NPU)
Microsoft documents the Windows AI APIs as needing a Copilot+ PC. To check on the device, with Microsoft's AI Dev
Gallery app first:

| API | Works? | Speed | Memory | Power |
|---|---|---|---|---|
| Imaging: Image Super Resolution | not tried | | | |
| Imaging: Image Segmentation / Object Extractor | not tried | | | |
| Imaging: Object Extractor | not tried | | | |
| Phi Silica (text) | not tried | | | |
| Text recognition | not tried | | | |

Until this is filled in on the device, the features below are built to fall back on their own: where Windows says an
API isn't supported, Settings shows "Not available on this device" and the normal artwork is used.

## Artwork (#336)
- **Smart square crops:** `ImageObjectExtractor` (hint: the picture less a 4 % border) on the poster (at most 512 px wide); the crop is centred on the
  foreground's centre of mass (`ArtAi.CropTop`), else the top as before.
- **Logo cut-outs:** foreground of the key art (at most 1600 px wide), kept only if it's clearly a wordmark
  (`ArtAi.IsWordmark`: at least 2.2 : 1, a quarter of the width, 15–85 % filled); else the name in the display font.
- **Sharpen small covers:** `ImageScaler` up to the tile's display width, at most 4×, only when the cover is more than
  10 % smaller (`ArtAi.UpscaleTarget`).
- Local files only, one image at a time, never while a game is in front, cached in `ai-art.json` and `ai-art\`
  (a changed file is processed again). The player's own picks are never altered. Needs the `systemAIModels`
  capability (Package.appxmanifest).

## Auto SR (#337): findings
- Windows gives apps **no supported API** to read or change Automatic Super Resolution per game. It's set by the
  player in Windows Settings › System › Display › Graphics (per app) and in Game Bar while playing.
- Microsoft lists it as a preview NPU feature on the ROG Xbox Ally X among handhelds; it applies to games running
  below the display's resolution, and should not be stacked with Lossless Scaling's own scaling on the same game.
- So Game Atlas shows **Auto SR (Windows)** in Game options › Game improvements and Settings › Game improvements, only
  on the ROG Xbox Ally X (`AutoSr.Supported`); A opens Windows' Graphics page (`ms-settings:display-advancedgraphics`).
  It changes nothing itself.
