# How GameAtlas was made

GameAtlas is a **hobby project**. I built it to learn how far today's AI coding tools can take a real app, from
an idea to a package in the Microsoft Store. It isn't a company product, and there's no team behind it. It's one
person, an AI coding agent, and a lot of trial and error.

This page explains exactly how AI was used, so you can judge the app with that in mind.

## How AI was used

**Nearly all of the code and documentation was written by an AI agent.** I used
[Claude Code](https://claude.com/claude-code), Anthropic's coding agent, running in the cloud on
[claude.ai/code](https://claude.ai/code). My part was:

- deciding what the app should do and how it should look and feel,
- describing each feature, bug or change to the agent in plain language,
- reviewing what it produced, trying the builds, and asking for fixes,
- making the calls the agent couldn't: the name, Store submission, which services to use and which keys to set up.

The agent wrote the C# and XAML, the store scanners, the tests, the CI workflow, the PowerShell install
script, the sound generator, the README, the privacy policy and the Store listing text.

You can see this in the history: every commit is authored by Claude and carries a `Co-Authored-By` and a
`Claude-Session` trailer linking it to the session that produced it.

```bash
git log --format='%h %an  %s'
```

### What AI was *not* used for

- **No AI inside the app.** GameAtlas doesn't call any AI model or service while it runs. It works entirely on
  your PC, apart from the artwork and update requests listed in the [privacy policy](../PRIVACY.md).
- **No AI-generated audio or images in the app.** The UI sounds are synthesized from sine tones and noise by a
  small Python script (`scripts/generate-sounds.py`); see `src/GameAtlas.App/Assets/Sounds/LICENSE.md`.
  Game artwork shown in the app comes from the stores themselves and from [SteamGridDB](https://www.steamgriddb.com/),
  where it's made by its community.

### Limits worth knowing

AI-written code can contain mistakes that look plausible. GameAtlas has automated tests for its store scanners
(`tests/GameAtlas.Core.Tests`) and every change is built in CI, but it hasn't had the kind of review a
professionally maintained app would get. If something breaks, please
[open an issue](https://github.com/bertology1/mirana/issues).

## Other tools and services

| What | Used for |
| --- | --- |
| [Claude Code](https://claude.com/claude-code) (Anthropic) | Writing the code, tests, scripts and docs |
| C#, [.NET 10](https://dotnet.microsoft.com/) | Language and runtime |
| [WinUI 3 / Windows App SDK](https://learn.microsoft.com/windows/apps/windows-app-sdk/) | The app's native UI |
| MSIX | Packaging, the startup task and the Xbox full screen experience integration |
| [xUnit v3](https://xunit.net/) | Tests for the store scanners |
| [GitHub](https://github.com/) and GitHub Actions | Source code, issues, CI builds and test packages |
| Visual Studio | Building and debugging on Windows |
| PowerShell | The test build install script |
| Python (standard library only) | Generating the UI sounds |
| [SteamGridDB](https://www.steamgriddb.com/) API | Covers, backgrounds and logos for games without artwork |
| [Lossless Scaling](https://store.steampowered.com/app/993090/Lossless_Scaling/) | Optional per-game scaling profiles (a separate app, not included) |
| Microsoft Partner Center and the Microsoft Store | Signing, distribution and updates |

GameAtlas isn't affiliated with or endorsed by Anthropic, Microsoft, Valve, Epic Games, GOG, SteamGridDB or
Lossless Scaling.

## Why share this

Partly to be honest about what you're installing, and partly because the project is a learning log: if you're
curious how an app like this comes together with an AI agent, the commit history and its linked sessions show
the whole process, including the dead ends (the app started as a different design and was rewritten as a native
WinUI 3 app along the way).
