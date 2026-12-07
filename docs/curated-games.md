# Curated game data (#78)

Analytics (#76, #77) needs a few facts that stores don't provide. They live in a curated list:

- shipped with the app: `src/GameAtlas.App/Assets/curated-games.json`;
- your own additions: `curated-games.json` in Game Atlas's data folder
  (`%LOCALAPPDATA%\Packages\<GameAtlas package>\LocalState`). An entry there replaces the shipped entry with the same `id`.

```jsonc
{
  "version": 1,
  "games": [
    {
      "id": "steam:1234567",                  // Game Atlas game id: "<store>:<store game id>"
      "chapters": ["ACH_CH1", "ACH_CH2"],     // achievement api names that unlock as each chapter ends, in story order
      "endings": ["ACH_END_A", "ACH_END_B"],  // achievement api names that unlock on an ending: any one marks the game Beaten
      "endingCount": 5,                       // optional: endings in total, when not one achievement per ending
      "mainStoryHours": 22,                   // optional: hours to the first ending, from a source we're allowed to use
      "multiplayerOnly": false,               // true: left out of the beat rate ("Not tracked"); X › Track anyway overrides
      "source": "where these facts came from"
    }
  ]
}
```

How Analytics uses it:

| Shown | Rule |
|---|---|
| Beaten | Set automatically when any `endings` achievement is unlocked. |
| Completed | Only at 100 % of the game's achievements. |
| N of M endings | Unlocked `endings` of `endingCount` (or the number of `endings`). Never above 100 %. |
| % to the first ending | Unlocked `chapters` ÷ all `chapters`. Without chapters: play time ÷ `mainStoryHours`, labelled "Estimated" and never 100 %. |
| Not tracked | `multiplayerOnly`, unless you chose Track anyway. |

## Still open

- **Filling the list.** It ships empty: achievement api names per game have to be checked game by game (Steam's
  public schema lists them; which ones mark chapters and endings needs a person who knows the game).
- **Completion-time estimates.** HowLongToBeat data is offered for licensing through TollBit. Until a licence or
  permission is in place, Game Atlas doesn't scrape it, so `mainStoryHours` stays empty unless a publisher or another
  permitted source provides it.
