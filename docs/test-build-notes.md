# What's in this build

**First check:** press **View** to open the Device drawer. The version shown there must be **0.5.x.0**, the same as
the installer's last lines ("Installed GameAtlas 0.5.x.0"). If it still says 0.4, the install didn't take: run
`Install-GameAtlas.ps1` again from this folder and read its last lines. This build installs over the last one and
keeps your settings.

## Top bar (#84, #73, #76)
- The top right shows your profile picture only, in a circle, with no name next to it. With no Windows or Steam
  picture it shows a plain user silhouette.
- The sections are now **LB Home · Library · Apps · Analytics RB**. LB/RB walk through all four, and bump at
  either end.

## Tile shadows (#72)
- On Home, move along the row. The focused tile's shadow is soft all round and is never cut off at the top or bottom.

## Game options rows (#75)
- Press **X** on a game. Rows are plain: no boxes, just a dark highlight behind the focused row.

## Apps (#73, #74)
- Press **RB** twice from Home. **Apps** shows programs that aren't games, on the same tiles as the Library.
- Steam and Epic "application" entries (e.g. Wallpaper Engine) are here, not in the Library or on Home.
- **Microsoft Store** is already there, marked "Added for you".
- The last tile is **Add app**. Press **A**: a list of the apps in your Start menu, with their icons. **A** adds one.
  **Y** opens search (type on a keyboard, or use the on-screen letters). The last row, **Browse for a program**,
  picks any .exe. **B** closes the list.
- **A** on an app opens it. **X** gives Open, and Remove from Apps (or Move to Games for a store's app).
- In the Library, **X › Move to Apps** moves a program there.

## Font style (#82)
- **Settings › Home screen › Font style** opens a page with five cards: Atlas (default), Pixel Modern, Arcade,
  CRT Terminal and Clear. Each card previews its own fonts.
- Pick one with **Left/Right** and press **A**: the whole app restyles straight away. Pixel fonts are used for titles
  and big numbers only; everything you read stays in a clear font.
- Pixel fonts should look crisp (no blurry half-pixels) at 100 %, 125 % and 150 % Windows scaling.
- Set it back to **Atlas** when you're done.

## Analytics (#76, #77, #79, #80, #81)
Press **RB** three times from Home. **LT/RT** switch between Overview, Games, Device health and Expedition.

What it reads:
- Play time and sessions that Game Atlas itself records, from launch until you're back in Game Atlas. **It starts
  empty**: play a game from Game Atlas for a few minutes, then come back.
- Achievements from your Steam profile's public page. If your Steam game details are private, the Latest
  achievement card says how to change that.
- Battery health from Windows' own battery report (no drivers).

Checks:
- **Overview** cards: Most played, Beat rate, Latest achievement, Device health (with an hours-on-battery chart) and
  Expedition. Move between them with the D-pad. **A** opens one, **Y** shares.
- **Games**: filter chips (Playing, Not started, Beaten, Completed, Abandoned, Not tracked). The focused game's
  details are on the right, including "~N sessions left" on battery once there's drain data. **X** sets a status by
  hand (Abandoned › Playing › Not started › automatic).
- **Device health**: battery health %, charge cycles, capacity by month, this week's battery use, and drain by game.
  **X** changes the sort.
- **Expedition**: **A** opens the recap. **A** goes to the next card, **Y** shares the card and **B** exits. With less
  than a year of history it says "since you installed".
- **Share** (Y): a preview card and four actions. **Send to my phone** shows a QR code: scan it with your phone on the
  same Wi-Fi and the image opens. Windows may ask to allow Game Atlas on private networks. **Share with Windows…**,
  **Post to X** (opens the browser, nothing is posted for you) and **Save image to Screenshots** (Pictures ›
  Screenshots). The checkboxes turn play time and the chapter name on or off.

## Known limits
- Endings, chapters and "% to the first ending" need the curated game list (#78), which ships empty for now. Until a
  game is in it, Games shows play time and the achievement Completion %.
- Completion-time estimates (HowLongToBeat) need a licence first, so there are none yet.
