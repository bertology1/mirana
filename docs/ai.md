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
| Imaging: Foreground Extractor | not tried | | | |
| Phi Silica (text) | not tried | | | |
| Text recognition | not tried | | | |

Until this is filled in, #336 (artwork) and #337 (Auto SR) wait.
