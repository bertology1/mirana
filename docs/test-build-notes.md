# What's in this build

**First check:** press **View** to open the Device drawer. The version shown there must be **0.6.x.0**, the same as
the installer's last lines ("Installed GameAtlas 0.6.x.0"). If it still says 0.5, the install didn't take: run
`Install-GameAtlas.ps1` again from this folder and read its last lines. This build installs over the last one and
keeps your settings.

## Library posters (#92)
- Press **RB** for the Library. Installed games show their store poster, not a tile with the title written on it.
  Only games with no poster anywhere fall back to the title.

## Room around the focused tile (#93, #94)
- **Library:** posters are 224 px wide with 40 px between columns and 48 px between rows. The focused poster grows a
  little (1.04×), gets a 3 px white ring and a soft glow; nothing next to it is covered and the glow isn't cut off.
- **Change artwork** (X › Change artwork) uses the same spacing and focus.
- **Home:** the row has 32 px gaps. The focused tile grows a little and the tiles either side move 16 px out of the
  way, smoothly. The glow is never cut off at the top or bottom.

## Home details (#95)
- Under the row: logo (or the title in large type), one line of facts, tags, and up to 4 lines of description.
  There are **no** Play / Game options / Change artwork buttons any more: **A** plays, **X** opens Game options.
- For a game that isn't installed, the hint bar says **A Install**.

## Apps tiles (#96)
- Press **RB** twice. Each app is a 224 px tile with the app's own icon on a round-cornered plate in the middle, and
  its name underneath (bold and brighter when focused; long names end in "…").
- Store apps show the store's logo before the name. There are no text tags.
- The last tile is **Add app**, the same size, with "Add app" under it.

## For You (#76–#82)
Press **RB** three times. The tab is now called **For You**. **LT/RT** switch between **Highlights**, **Your games**,
**Your handheld** and **Expedition**.
- **Highlights › You might like:** real portrait posters (from SteamGridDB, the same source as Library art; fixed:
  they were cropped landscape screenshots that didn't fill their space). The white focus ring hugs the poster.
  Coming soon uses the same posters. They load the first time you open For You, then come from the cache. Posters with a one-line reason each ("Because you played …"). **X** = Not for
  me (it disappears and similar games are less likely), **Y** = Why this? (what it was matched on), **A** opens the
  game's store page in the browser. It needs at least 3 games with some play time; with fewer it asks you to play or
  favourite a few first.
- **Coming soon for you:** upcoming games from series and studios you play, with a date or a season. **X** sets or
  clears a release-day reminder; on the day, Game Atlas tells you when you open it.
- The cards below use "you" sentences (e.g. "Your go-to game").
- **Your handheld:** the drain table shows the profile you played with (e.g. "18 W · FSR on") once you've saved a
  Tuning profile; until then it shows Windows' power mode.
- **Settings › For You:** content-rating limit for suggestions, forget Not for me, clear reminders, the frame-rate
  logging switch, and where each number comes from (Data sources).
- Suggestions need game details from RAWG.io; without a RAWG key in this build or in Settings it says so.

## Font style (#82)
- **Settings › Appearance › Font style** (it moved from Home screen). With **Arcade** or **CRT Terminal**, titles are
  in capitals. Set it back to **Atlas** when you're done.

## Game Tuning (#97, #98)
- In the Library, press **X** on a game, then **Tuning** (below About this game). The screen is "Find the sweet spot":
  frame rate by power limit (bar = average fps, dark line = 1% low), the recommended limit, average · 1% low, the
  battery estimate, and how it compares with the profile you use now.
- **LB/RB** change the goal: Longest battery, Balanced, Best performance. The recommendation and the setup change.
- **A** (Apply) saves the profile for this game (on battery and plugged in are kept apart), sets Windows' power mode
  to match, and shows where to set the power limit and frame cap in your handheld's app (Armoury Crate SE, Legion
  Space or MSI Center M). **A** there opens that app; **B** closes it.
- **Y** shows the same guide at any time. **X** starts the game for a 10-minute auto-test.
- **It starts empty.** Frame rates are logged while a game you started from Game Atlas is in front. Windows only
  allows this for administrators and members of the **Performance Log Users** group; Settings › For You › Frame-rate
  logging says whether you can. Game Atlas does not change this for you.
- **Not visible:** the logging itself (once a second, only while the game is in front). To check it doesn't cost
  battery: play the same game for 20 minutes with Frame-rate logging on and 20 with it off, and compare the drain in
  For You › Your handheld.

## Motion (#99–#101)
- Each screen eases in **once per session**: Home tiles slide in, the details rise; Library posters rise row by row;
  Apps plates settle; For You numbers count up and bars grow. The whole entrance is under 0.6 s.
- Press any button during it: it jumps to the end and the press still works.
- Turn on **Settings › Accessibility › Reduce motion** (or battery saver): screens just fade in quickly.
- Changing the Library filter crossfades; posters fade in as they load.

## Known limits
- Fit badges and community results (other players' tuning) need an online service that doesn't exist yet.
- Game Atlas can't set the power limit or frame cap itself: Windows has no way to do it without a driver. It sets
  Windows' power mode and tells you where to set the rest.
- No per-game in-game settings guides yet ("No settings guide for this game yet").
- Endings and chapters still need the curated game list, which ships empty.
