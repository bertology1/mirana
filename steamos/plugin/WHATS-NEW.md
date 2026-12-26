# Game Atlas for SteamOS: what's in this build

For You now has three tabs: Deals, Discover and You. Steam games only.

## Install (SteamOS or Bazzite, with Decky Loader)

Already have the test build? Do step 3 again; your settings stay as they were.

1. Once, in Desktop Mode: install Decky Loader from https://decky.xyz, then return to Gaming Mode.
2. Press the … button, open Decky (the plug icon), then its settings (the cog). Under General, turn on **Developer mode**.
3. Open **Developer** and choose **Install Plugin from URL**. Enter
   `https://github.com/bertology1/mirana/releases/download/steamos-beta/GameAtlas-SteamOS.zip`
   The link always gives the newest beta.

If anything goes wrong: … › Decky › Game Atlas › turn off **Game Atlas Home** or **Game Atlas Library**, or uninstall the plugin in
Decky's settings.

## Test

The button names below are the Steam Deck's. On a ROG Ally, L1, R1, L2 and R2 are LB, RB, LT and RT.

1. **Version.** … › Decky › Game Atlas: the last line shows this build's version and "Beta". An older one means the
   install didn't take.

New in this build; please try first (on For You, unless it says otherwise):

- **Deals, Coming up:** the column on the right lists Steam's next big sale (large), the two nearest themed fests and the big sale after that, with the days
  until each starts and its dates. It's only to look at: with the D-pad you should never get into it, nor get stuck beside it.
- **Deals, the banner:** it's narrower now and has Steam's own Winter Sale picture. The days left and how many wishlist games are on sale are in the strip along the
  bottom. It can take up to a minute the first time; until then there's a drawing of ours with the name. Is the sale's name whole, not cut off?
- **Deals, the wishlist row:** it ends before Coming up. Press Right to the end and back: an edge fades only where there are more games, and the selected
  game is never faded.
- **Discover, Trending now:** the place ("#5") or the release date is on the picture, and an icon for the genre in the other corner. The selected game's name and
  genre are beside the title.
- **Discover, You might like:** the genre icon too, and for a game on sale the discount, with the new and old price under it. While one is
  selected its name and genre replace "Because you play …".
- **Everywhere, one weight of text:** nothing is bold any more. Look at Home, Library and For You, in both fonts (… › Decky › Game Atlas ›
  Text font): titles, the chosen tab and the selected item should still stand out.
- Not visible: the fests' dates are in the same small file as the sales, so they change without an update. Steam's art is kept on the device. Prices for You
  might like are asked for all popular games at once, so Steam still isn't told what you like. Nothing is asked while a game runs.

New in 0.3.35:

- **Three tabs:** open For You and press R2 and L2: Deals, Discover, You, and round again. Each fits one screen, nothing scrolls down. L1 and R1 still go
  between Home, Library and For You, and B goes Home. Select something halfway a row, go to another tab and come back: it should still be selected.
  Then go everywhere with the D-pad, the sidebar too: you should never get stuck.
- **Deals:** A on the banner opens the sale in Steam's store. After January 4 it shows the Spring Sale with its dates, and A opens today's deals. The row has
  what's on sale from your wishlist, in your currency, the largest discount first; A opens the store page. A message takes the row's place when Steam
  shares no wishlist, it's empty, or nothing is on sale.
- **Discover:** popular games like yours that you don't have, and well-reviewed games like two you play a lot. Tell us if the suggestions make sense. It
  needs 3 games played for 2 hours or more. On both rows Y is Not for me: the game goes for good and the next one is selected. … › Decky ›
  Game Atlas › Hidden suggestions brings them back.
- **You:** installed games you haven't played, with the reason beside the title; Pick up again, Most played and Latest achievement; and Power by game and
  Device health side by side at the bottom.
- **Text size:** set it to 150% and look at the three tabs: nothing should overlap or run off the screen.
- **Opens at once, also offline:** open each tab once, restart Steam, turn Wi-Fi off and look again: rows and pictures should be there. New prices and games
  show the next time you open For You.

New in 0.3.34:

- **One screen:** press L1 and R1 between Home, Library and For You, also a few times fast. The sidebar, the time and the backdrop stay where they are;
  only the middle moves. No loading screen or flash, and each view comes back to the game you had selected.
- **B and Steam's buttons:** go to the Library with R1, press X on a game, then B: you should be back in the Library on that game. Then press the Steam
  button and choose Home, and once more with Library: each should open the view it's named after. Please try Home while the Library view is open too.
- **Fixed, Steam's top bar on For You:** open For You with L1/R1 and from the sidebar, and come back to it from a game's page. Steam's own bar at the top
  should not show.
- Not visible: everything kept on the device stays under about 100 MB. The bug report line has "views", "store" and "kept".

New in 0.3.33 (Stage Left: … › Decky › Game Atlas › Home layout):

- **Stage Left, info column:** the description has three lines (two with Text size at 150%), and the days under the chart end level with the bottom of
  the sidebar. Try Text size at 100, 125 and 150%: nothing should overlap.
- **Stage Left, no play to show:** a game without play in the last 7 days shows dashed outlines and why: "Play to see your play time" when it was never
  played, "No play in the last 7 days", or "Nothing recorded here" when Steam knows of recent play that this plugin didn't see, such as on another
  device or before 0.3.29. Play one of them for a few minutes: real bars should take their place.
- **Faded edges:** scroll down in Stage Left, Wall of Fame and the Library: tiles fade out at the top and the bottom where they're cut off. The first
  row is whole before you scroll, and the last one at the end. In Top Shelf and Footlights the row fades out at the right edge until you reach the
  last game. The selected game should never be faded. Hold a direction too: scrolling should be as smooth as before.
- **Stage Left, games to install:** they fill the screen and stop there: no row that shows for less than half. Try with Square artwork on and off.

Fixed in 0.3.32:

- **Stage Left, last 7 days:** the text in the chart uses the font you chose. Look at the day letters under the bars with … › Decky › Game Atlas › Text
  font on each of its choices: they should match the text above the chart. The same goes for all other text on Home, Library and For You.

Changed in 0.3.31:

- **Device health** is on For You, in the tab You: battery health, charge cycles, and free space on the internal storage and the SD card.
- **Power by game** is in the same tab. It starts empty; play one game on battery for 30 minutes in all, then open For You again.

New in 0.3.30:

- **Device health**: compare the space with Steam's Settings › Storage. A figure your device doesn't report isn't shown, so tell us which are missing.
- **Power by game** lists average watts and how long a full charge lasts. Compare the watts with Steam's performance overlay (… › Performance, level 2
  or higher) while you play. A on a game opens its page. Nothing is recorded on the charger, asleep, or without a game.
- **Please send us** the part "power" of the line "For a bug report" (… › Decky › Game Atlas, at the bottom) after playing on battery for a minute or two.
  It has what your battery tells and the last reading.
- **Stage Left: game logos start level with the top of the tiles**, tall or wide, and so do names in text. Move through the games: the play time and
  the text below stay where they are. Look for a logo that still sits lower than the tiles, and tell us which game.

Not visible: the plugin now has a small Python part that reads the battery and the storage. It needs no root, does nothing while no game runs, and
what it records stays on the device.

New in 0.3.29, all in the Stage Left layout (… › Decky › Game Atlas › Home layout):

- **Fewer words.** The two panels are gone. Under the game's description, now two lines at most, is one line with its latest update and how old it is
  (2d, 5mo), and one with a trophy, a bar and your achievements (18/40, the same numbers as on the game's page, X). A line with nothing to show isn't
  there. Rest on a game for a second to see them. Move quickly through the games: never another game's lines. While the selected game downloads, the
  first line says Updating or Installing with the percentage.
- **Games that aren't installed** have a round download badge instead of the word Install; one that's downloading says Installing. The bar at the bottom
  still says A Install, and A opens Steam's own question: say no once, and check that nothing downloads. They show with fewer than 12 games installed (16
  with square artwork). After an install, the game joins the installed ones and the D-pad still works.
- **Last 7 days.** Play a game for five minutes or more and close it: within a minute its page on Home has a chart, with today the brightest, the week's
  total on top and a value on the best day. Restart Steam: it's still there. It starts empty, as it only knows what's played on this device from now on.
- **Please check the chart for us:** play a game, put the device to sleep in it for ten minutes or more, wake it, play on and close it. Wait a minute, open
  … › Decky › Game Atlas and send us the line "For a bug report" at the bottom, the part "last session". It has the minutes by the clock and by Steam's
  counter: the second should be without the sleep.
- **The D-pad** goes through the games as before: none of the lines can be selected. Try this with large text too: nothing overlaps.

If the update line never shows, send us the part "news" of that same line.

Not visible: for the update, Steam's public news is asked with the game's number only, nothing about you. The play history stays on the device.

Changed in 0.3.27:

- **The black fog is gone.** There is no smoke or dark band at the bottom any more, on any page. The backdrop runs on to the bottom edge of the
  screen, behind Steam's button names. Look at Home in all four layouts, the Library and For You; then go to Steam's Settings and back, open a
  game's page and back, and put the device to sleep and wake it: it looks the same every time. The names of the buttons can still be read.
  Tiles in the Library, Wall of Fame and Stage Left still fade out just above the button names; that's the tiles themselves, not a dark layer.
- **Coming back from Settings.** Steam's own bar could turn black after Settings and stay so. If a black strip is there now, open … › Decky ›
  Game Atlas right then and send us the line "For a bug report" at the bottom, the part "bottom bar".

Fixed in 0.3.26:

- **Black smoke after waking.** On Home, put the device to sleep and wake it, with and without a lock screen, a few times: the page still runs
  on behind Steam's button names, as before. Give it up to five seconds. The same on the Library and For You, and after a game. If it's black
  and stays black, open … › Decky › Game Atlas right then and send us the line "For a bug report" at the bottom, the part "bottom bar".

Fixed in 0.3.25:

- **Proton counts too.** Start a download of Proton or another tool (or an update of one) beside a game: the number on Downloads is the same as
  on Steam's Downloads page. Also with only Proton downloading: the number is 1. If it isn't, open … › Decky › Game Atlas while it downloads and
  send us the line "For a bug report" at the bottom, from "downloads:" on.

New in 0.3.25:

- **Even space around the sidebar.** The same room on its left, above it, below it down to Steam's button names, and between it and the page.
  Look at Home in all four layouts, the Library and For You. All its icons fit, and nothing jumps sideways as you swipe between the pages. The
  tiles in the Library and Wall of Fame are a touch smaller for it.

Fixed in 0.3.24:

- **Nothing under the sidebar.** On Home in Top Shelf, go right until the row moves, then back left. The games on the left fade out before they
  reach the sidebar, without an edge, and the selected game always stays whole. The same in Footlights, in For You, and for the row of
  filters in the Library. The sidebar itself is solid now.
- **Footlights sits higher.** The games have clear room above Steam's button names. Try it with the largest text too: the text stays above them.
- **Number on Downloads is centred.** Look at it with one and two digits, in Bitcount and in Inter.

Fixed in 0.3.23:

- **The Downloads icon.** Start two downloads and look at the sidebar on Home: within a few seconds the icon of the game that's downloading is
  there with a 2 on it, also when the downloads were running before you opened Home. Pause: the sign is back, with the number. If the sign
  doesn't change, open … › Decky › Game Atlas while they download and send us the line "For a bug report" at the bottom, from "downloads:" on.

Changed in 0.3.22:

- **No launch splash.** The test is over: Steam's own launch screen came up over ours, so you'd see two. The switch is gone from For testing.
  Start a game from Home, the Library and For You: only Steam's screen shows, and closing the game brings you back to the same game.

New in 0.3.21:

- **Downloads shows the game.** Start two downloads and look at the sidebar on Home: in place of the download sign is the icon of the game
  that's downloading, with the number of downloads, the one downloading and those queued. When the next one starts, its icon takes over. Pause
  it: the download sign is back, still with the number. When all are done, only the sign is left.

Fixed in 0.3.20:

- **Steam's time over ours.** Lock the device and unlock it on Home: while Steam's own bar shows at the top, our network, battery and time are
  gone; when Steam's goes, ours come back. Never both on top of each other, no flicker. Try it on the Library and For You too, after sleep, and
  when you come back from a game or from the STEAM menu. If you do see both, send us a screenshot.

New in 0.3.20:

- **The selected game stands out.** On Home the other games are darker. Go along the tiles in all four layouts, and with square artwork: the
  light goes with the focus, smoothly. Go to the sidebar: all games are dark. The Library and For You stay fully lit. Tell us if dark covers
  become too hard to see.
- **Store and Downloads in the sidebar**, under a thin line. Go down to them: Steam's bar says "Open Store" and "Open Downloads". A opens
  Steam's own page. Press B there and count how many presses bring you back, also after looking around in the Store. L1 and R1 still go only
  between Home, Library and For You.
- **Number on Downloads.** Start two downloads: the sign shows 2, as many as are downloading or queued on Steam's Downloads page. It goes down
  as they finish or you remove them, and is gone at none. Downloads planned for later shouldn't count; tell us if they do.
- **The cog opens Steam's Settings.** B comes back. Our own settings are under … › Decky › Game Atlas, as before.
- **A little more space between games**, 24 px on every page (was 16). Six in a row as before.
- **Softer bottom.** The smoke has the app's own dark tint. The button names should be easy to read on a bright backdrop, without a line or band.

Fixed in 0.3.17:

- **The swipe between pages.** On Home press R1, then L1; then go the same way with the sidebar. The page moves up or down with a short blur
  while the sidebar, backdrop, status and bottom bar stay still. Try all three pages in both directions. If nothing moves, or it stutters,
  send us the line "For a bug report" at the bottom of the panel right after: it now tells how the last swipe went.
- **Settings panel.** … › Decky › Game Atlas: Home layout, Text font, Text size and Hidden suggestions have their name above and a full-width
  button below. Go down through every row with the D-pad, once with Bitcount and once with Inter: nothing overlaps, and no row is skipped.
  Choose Stage Left to see Square artwork too.

New in 0.3.17:

- **Less space between artworks.** The gap is 16 px on every page, was 40. Look at all four Home layouts, For You and the Library: six in
  a row as before, and larger. The game in focus stands out and isn't cut off. Hold Down in a large Library: it scrolls as smoothly as before.

Fixed in 0.3.16:

- **No line above the bottom bar.** Look just above Steam's button names on Home in all four layouts, in the Library and in For You, with a
  dark and a bright backdrop: one smooth fade, no line or edge. Scroll the Library: the tiles fade out just above the button names. If you
  still see a line, send us a screenshot and the line "For a bug report" at the bottom of the panel.

New in 0.3.16:

- **Network, battery and time.** At the top right of Home, the Library and For You. Compare them with Steam's own (press the STEAM or …
  button). Plug the charger in: a bolt shows. Below 20 % on battery it turns red. In flight mode the network sign is struck
  through. The time follows Steam's 24-hour clock setting. You can't move onto any of it. If Steam shows its own time there, ours stays away:
  tell us if you ever see two, or none. Try 100, 125 and 150 % text: nothing overlaps.
- **One swipe between pages.** Press R1 and L1 to go between Home, Library and For You: the page moves up or down as in the sidebar, while the
  sidebar, backdrop, status and bottom bar stay still. Press a direction right away: the new page responds. Tell us if it stutters or flashes.
- **Backdrop in the Library.** On Home rest on a game, then open the Library: that game's picture is behind it, darker. It stays the same and
  still while you move and scroll. The names stay readable and scrolling is as smooth as before.
- **Sidebar.** The L1 and R1 signs are gone (the buttons work as before) and Settings is a cog.

Fixed in 0.3.15:

- **SteamGridDB's Change artwork in the ☰ menu.** With the SteamGridDB plugin for Decky installed, press ☰ on a game: its change artwork
  choice is there. Choose it: the plugin's page for that game opens, and B comes back. If the choice or the page isn't there, send us the
  line "For a bug report" at the bottom of the panel, right after opening the menu.

New in 0.3.14:

- **No Play and Game page buttons on Home.** A plays the game in focus and X opens its page, as Steam's bar says. In all four layouts, move
  through the games and into the sidebar and back. At 150 % text there's room for more of the description.
- **The sidebar stays narrow.** Press Left into it: icons only, nothing opens out or goes dim. Steam's bar says what A opens, such as "Open
  Library". B or Right goes back to the same game.

New in 0.3.13:

- **Start (☰) opens Steam's game menu.** On Home, the Library and For You, put the focus on a game and press ☰: Steam's own menu for that
  game opens. It also works on For You's cards. Try Properties and Add to favourites; B closes the
  menu and the focus is back on the game. If you get a menu with only Play, Game page, favourites, Properties and Uninstall, that's our
  spare one: send us the line "For a bug report" at the bottom of the panel, right after opening it.
- **Not for me is on Y.** On a For You suggestion press Y, as ☰ is Steam's menu now.
- **Your photo in the sidebar.** The Profile button shows your Steam photo as a rounded square. A still picture, also
  when yours moves. Without a photo the drawn figure stays.

New in 0.3.12:

- **See-through bottom bar.** On Home and For You the backdrop and the smoke run to the bottom edge of the screen, behind Steam's button
  names. In Wall of Fame, Stage Left and the Library the tiles fade out just above them. Check that you can read the names over a bright
  backdrop. Open a game's page, the Store and Settings: there Steam's bar looks as it always did. If the bar is still black on Home, send
  us the line "For a bug report" at the bottom of the panel.

New in 0.3.11:

- **Check for updates.** Panel › Updates › **Check for updates**, with **Beta updates** on: it says "Up to date". Press it several times: the
  same. In flight mode it says it couldn't reach GitHub. If it fails while online, send us the line "For a bug report" at the bottom of the
  panel: it now says why.

New in 0.3.10:

- **Square artwork in Stage Left.** Panel › **Home layout**: Stage Left. Below it is now **Square artwork**: turn it on. All tiles are
  square; tall posters are cut to fit. Off goes back to the shape most of your artwork has. The row only shows with Stage Left.
- **Less smoke.** On Home and For You the smoke is about half as high, just above Steam's bar.
- **Shorter details.** Under the logo: the clock with the time ("41 h") and the tag with the genre, on one line, also at 150 % text. When
  you last played is gone. From 1,000 on, hours and the Library's number of games are short: 1.2k, 34k, 1.5m, rounded down.

New in 0.3.9:

- **Copy download link.** Panel › Updates › **Copy download link**: it says "Copied". Then Decky's settings › Developer › Install Plugin
  from URL, and paste it there. Please tell us how you
  pasted, and whether it was the right link. If it says Steam didn't allow copying, the link is shown there instead.

Fixed in 0.3.8:

- **Square artwork.** Turn on square artwork in SteamGridDB, then open Home, the Library, a game's page and Home again. Restart Steam and
  open Home once more. Each time our page shows, with square tiles. If not, send a photo of the screen.
- **Bottom bar.** At the bottom of Home, For You and the Library the picture and smoke fade into the bar without a line or a change of
  colour. If you still see one, send a photo and the line "For a bug report", at the bottom of the Game Atlas panel.
- **Drop shadows.** Posters have a soft shadow below them, as on Windows. Easiest to see over a bright backdrop.

New in 0.3.7:

- **Installed games only.** Look through Home in all four layouts: no game that isn't installed. Uninstall a small game, open Home again:
  it's gone. In the Library, "Installed" shows the same games, and All games still has everything.
- **Kept details.** After installing this build, leave Steam on for a few minutes without a game running. Then move along the row: logo
  and description are there at once. Restart Steam, also in flight mode: still there. Choose another logo for a game in Steam, go back to
  Home and rest on it for two seconds: the new logo shows.

Fixed in 0.3.6:

- **Backdrop.** Open Home and rest on a game: its picture fills the background in two of the game's own colours, slightly soft and with fine
  film grain, as on Windows. Move on: the next picture fades in over it. A game without a wide picture shows its poster, blurred.
- **Bottom bar.** Look at the bottom of Home, For You and the Library: the page runs into Steam's bar without a line. On Home and For You
  there's a faint band of smoke above it. Plugged in, the smoke drifts slowly to the left; unplug and it stands still.
- **Square artwork.** Turn on square artwork in SteamGridDB and open Home, then the Library. In Top Shelf and Footlights each game takes
  its picture's shape. Wall of Fame, Stage Left and the Library turn square once most of your artwork is; the rest is shown whole, not cut
  off. The first time, Home may be empty for a second or two before it comes back. If it still breaks, please send a photo.

New in 0.3.5. **Logos:** on Home, move along the row: each game shows its logo where its name was, and the details under it stay
in place. A game without a logo shows its name in text. A logo you set yourself in Steam is the one you see. Look at all four Home
layouts and at For You, and tell us of any logo that's hard to read.

Fixed in 0.3.4, please try first: restart Steam and don't touch the screen. On Home, move with the directional buttons: Right and Down
work from the first poster at once. Press Left into the sidebar, then Up, Down and Right: all respond. The same in the Library and For You,
and with the stick.

New since 0.2:

2. **Sidebar.** STEAM button › Home. Hold Left to the first poster: the focus stops there. Press Left again: the focus is in
   the sidebar. Move Up and Down through Home, Library, For You, Settings and Profile. B, or Right, goes back to the same poster.
3. **Sidebar items.** Open Library with A. Go to the sidebar there and press A on Library: a menu with your categories. Settings opens
   Quick Access on Decky, and Profile your Steam profile. Please tell us if either opens something else. Try the icons by touch too.
4. **L1 and R1.** They step between Home, Library and For You, and stop at the ends. Please tell us if Steam does something
   of its own on L1 or R1 at the same time.
5. **Home layout.** Panel › **Home layout**, press it for each of the four: Top Shelf, Footlights (row at the bottom), Wall of Fame (all
   installed games, played ones first) and Stage Left (details left, four posters across). In each: the same game stays focused; move
   around; A plays; X opens the game's page, and after B the same game is focused. Also after the device has slept.
6. **Text.** Read the names, facts and description at 100 % and at 150 % (panel › **Text size**). Press **Text font** for Inter and
   again for Bitcount. The panel changes too, except perhaps Steam's own rows: tell us which text there doesn't change.
7. **For You › You.** Up to six installed games you haven't played, with the reason beside the title. A plays, X opens the game's page.
   With fewer than 3 games played for 2 hours or more, beaten or marked as favourites, it says so instead. With nothing left to
   suggest, only the cards show.
8. **Not for me.** On a suggestion press Y and choose **Not for me**: it goes, and the one next to it is focused. In the panel,
   **Hidden suggestions** brings it back; that row only shows while something is hidden.
9. **For You's cards.** Down from the posters. A on Pick up again plays; on Most played and Latest achievement it opens the game's
   page. A card without anything to show is left out. Please check the hours and the achievement against Steam's.
10. **Library, fixed.** Restart Steam, open the Library first and hold Down for a few seconds, then let go: the focused row is in the
    middle, not cut off at the top.
11. **Off means off.** Turn **Game Atlas Home** off with Home open: Steam's own Home is back, without our sidebar. Turn it on again.

From the last build, if you haven't tested it yet:

12. **Search.** On Home, then in the Library, press Y: Steam's search opens.
13. **Categories and filters.** In the Library, R2 and L2 step through All games, Installed, Updates (only when a game has one),
    Favourites, then your own collections. Try Not played, In progress, Beaten and Deck Verified. Beaten means: all achievements
    earned, or in a Steam collection of yours named Beaten, Completed or Finished.
14. **Not installed.** In All games, A on a game that isn't installed opens its Steam page, where you can install it.
15. **SD card.** With games on an SD card: take it out. In Installed, those games stay, dimmed, with "SD card not in".
16. **Backdrop motion.** Plugged in, Home's picture drifts slowly. Unplug: it stands still.
17. **Updates.** In the panel turn on **Beta updates**: it says "Up to date", or offers a newer beta. When one is offered, choose
    it: Decky asks, then installs it, and your settings are kept.
18. **An error in the Library.** Panel › **Make Library fail once**, open Home, then the Library: Steam's Library shows, the panel says
    why, and Home is still ours. Restart Steam: ours is back.
19. **Always reachable.** The STEAM menu, Store, Downloads, Settings and Power work as before.

Please note the device, and the SteamOS, Steam and Decky versions (STEAM › Settings › System; Decky's settings › General).

Not visible: descriptions and logos are gathered one game at a time, never while a game runs. A description is asked again after a week.
They go when the game is uninstalled. Suggestions are worked out on the device and nothing about your play is sent anywhere. For You is only worked out when
you open it, so it doesn't slow Home. While a game runs nothing of Game Atlas moves or checks for updates.
