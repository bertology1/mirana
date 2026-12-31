# What's in this build

**First check:** open **Settings**: on Home press **Left** from the first game, go **Down** to Settings, **A**. Then **System**, into the page, and **RT** to
**About Game Atlas**. **Version** must be **0.30.x.0** (the number in the message with the test link), the same as the
installer's last lines ("Installed Game Atlas 0.30.x.0"). If it still says 0.29, the install didn't take: run
`Install-GameAtlas.ps1` again from this folder and read its last lines. This build installs over the last one and keeps your settings.

## New in this build (0.30)

### ET. Steam installs really start (your report: still fails to install on 0.30.846)
Game Atlas now asks the running Steam to install the game, instead of leaving a file Steam only read when it started.
1. Open Steam and sign in, then open Game Atlas. In **Library**, a small Steam game that isn't installed, **A**, choose the drive, **A**.
   **Check:** "Starting the download…" closes within about 30 seconds, and the bottom left says "Installing" with the game's name.
2. Open Steam's own Downloads page. **Check:** the game is there and downloading. Let it finish. **Check:** it starts with **A**.
3. The same with a big game (Dota 2).
4. **Check:** it's on the drive you chose. Try the other drive or the microSD too. If Steam uses another drive, a message says which.
5. **Check:** no install window of Steam's. Steam's main window may show for a moment; Game Atlas comes back to the front by itself.
6. Exit Steam (its icon by the clock, Exit), then install a game. **Check:** Steam starts in the background and the download begins; this can take a minute.
7. A game that stayed on "Preparing…" in an earlier build. **Check:** its cover no longer says it's installing, or **A** starts it again.
8. **If it fails:** the screen now gives Steam's reason when there is one. Send that, and the lines that start with **Install** from **Settings › System › Activity log**.
- **Note:** a game with its own licence agreement may not show it during the install. Use **Open in Steam** or Steam itself if you want to read it first.

### ES. Steam installs say what Steam is doing (your report: stuck on Preparing)
1. **Library**, a big Steam game that isn't installed (Dota 2 is best), **A**, choose the drive, **A**. Watch the bottom left.
   **Check:** "Preparing…" is short, then **"Reserving space… · 60 GB"** (the game's own size). For a big game on a slow drive this can take several minutes.
2. **Check:** then **"Downloading… · 60 GB"**, and within about a minute and a half the percentage, the size so far and the time left, with the bar moving. Steam reports its
   speed only about once a minute, so the numbers are an estimate: compare them with Steam's own Downloads page; a few percent apart is fine. They never go back.
3. **Check:** at the end **"Putting files in place…"**, then the game is installed and its percentage is gone from the cover.
4. While it downloads, install a second, small game. **Check:** it says **"Next in Steam's queue"** and starts by itself after the first; no message that Steam hasn't started.
5. Pause the download in Steam. **Check:** "Download paused". Resume it. **Check:** it goes on from the same percentage.
6. If you can, close Steam during a download. **Check:** "Waiting for Steam to open".
7. **If it still stays on "Preparing…"**: note what Steam's Downloads page shows for the game, and send the lines that start with Install and Activity from **Settings › System › Activity log**.
- **Not visible:** if Steam stops because the drive is full, the line is "Download stopped" with the reason. Only the text Steam adds to its log is read, not the whole file.

### DL. Lossless Scaling is taken out for now (#465)
Install over the build you have. Do this on a device where Lossless Scaling was set up from Game Atlas, and if you can also on one where it never was.
1. **Set up before:** open Game Atlas and wait on Home. **Check:** a question asks to remove the Lossless Scaling start task. Choose **Later** and
   start Game Atlas again. **Check:** it asks again, three times at most.
2. **Settings › System**, go down to *Start-up and crash reports*. **Check:** the row **Remove the Lossless Scaling start task** is there. **A**, **Remove**, then allow it
   in Windows' prompt. **Check:** a message says it's removed, and the row is gone. Start again. **Check:** nothing is asked.
3. Open **Lossless Scaling** itself. **Check:** its settings and profiles are as they were.
4. **Never set up:** **Check:** no question and no such row.
5. **Game options** (X on a game). **Check:** no Frame generation row; Tuning is still there. **Settings.** **Check:** no Game improvements category; **System › Controls**
   has the pause screen, the shortcut and, on a ROG Xbox Ally X, **Auto SR**.
6. Start a game. **Check:** Lossless Scaling doesn't start. (It only does if you open it yourself.)
7. No question about the Beta Terms after the update.

### DM. The pause screen, simpler (#465)
1. In a game, hold **View + Menu** (or press Library). **Check:** a large cover on the left; the game's logo or name, how long you've played, **Resume game**
   (focused) and **Quit game** on the right. Nothing is cut off, also with the largest text and on a TV.
2. **Down**, then hold **A**: the bar fills, and the game quits when it's full. Let go early. **Check:** nothing happens. **Up** and **A**, or **B**: back in the game.
3. **Check:** one line under the rows says View + LB is the sound. Turn **In-game shortcuts** off in Settings › System › Controls and pause again. **Check:** the line is gone.
4. In a game, hold **View + LB**. **Check:** the sound goes off, again and it's on. **View + RB** does nothing now.
- **Not visible:** your frame generation values stay in the settings file, unused.

### DN. Epic Games and GOG are taken out for now (#467)
Best on a device that had Epic or GOG games in Game Atlas, with one of them a favourite or in a collection.
1. Open Game Atlas and wait on Home. **Check:** when the first sync is done, the Epic and GOG games are gone from Home, Library, Search and For You.
2. **Check:** one message, with both stores' logos: "These stores aren't supported for now. Your games are still installed." **A** or **B** closes it.
   Start Game Atlas again. **Check:** it doesn't come back. On a device that never had those games it doesn't show at all.
3. **Settings › Accounts.** **Check:** only Steam and Xbox. **Library**, press **Left**, then **A** on Library for the categories. **Check:** no Epic or GOG.
4. **Library › Installed › Add a game**, pick the program of one of those games. **Check:** two steps (program, details), then **Add**; it shows a card with its name
   and starts with **A**. **Game options › Edit details** and **Remove** still work.
5. **Check:** Epic's and GOG's own apps still have the games.

### DO. Artwork without SteamGridDB (#466)
1. **Home, Library, Search, For You** and the pause screen. **Check:** games with art look as before; every game without art has a coloured card with its name.
2. A game whose cover you picked yourself in an earlier build. **Check:** it still shows your cover. **Game options**, **Up** from Play. **Check:** the icons are
   Favourite and **Reset artwork** (only on such a game); there is no Change artwork.
3. If you used **Square artwork on Home**: **Check:** Home shows posters now, in all four layouts.
4. **Settings › Appearance** and **System**. **Check:** no rows about SteamGridDB, an API key or square artwork.
- **Not visible:** Game Atlas no longer contacts SteamGridDB, and a key you had entered is deleted from Windows.

### DP. Each game's details from its own store (#468)
Be online, and give it a few minutes on Home after the first sync: games are looked up one at a time.
1. A **Steam** game on Home. **Check:** a description in Windows' language, with "From" and the Steam logo under it. **Game options › About this game.** **Check:** the
   whole text, genre, year and developer.
2. An **Xbox** game (Game Pass or bought). **Check:** the same, with the Xbox logo, and a poster and background from the Microsoft Store when it has them.
   Please note one Xbox game that stays without text or art, if there is one.
3. A game from **Other platforms**. **Check:** "From Wikipedia".
4. **Game options › Description**, write a line. **Check:** Home shows your words, without a source. On the same row press **X**. **Check:** the store's text is back.
5. Turn on airplane mode and start Game Atlas again. **Check:** what was found is still there.
- **Not visible:** answers are kept for half a year, nothing is looked up while a game is in front, and the IGDB service is no longer asked about games.

### DQ. One scale for everything, regular text (#463, #449)
1. Look at **Home, Library, Apps, For You, Settings**, Game options and the pause screen. **Check:** nothing overlaps or is cut off, and no text is hard to read.
2. **Windows Settings › Display › Scale**: 100 %, then 125 %, then 150 %, opening Game Atlas each time. **Check:** Home and the Library look exactly the same.
3. **Settings › Appearance › Text size**, the largest, and go through the same pages. **Check:** still nothing cut off.
4. **Settings › Appearance › Font style**: Bitcount, Atlas, Famicom. **Check:** no bold text anywhere. **Bitcount** is now drawn at any size: is it still sharp?
5. **Settings › Library › Clear saved artwork**. **Check:** the question is as large as the rest, and **A** and **B** work.
6. If you can, on a TV or a 4K monitor. **Check:** the same picture, larger and sharp.

### DR. The sidebar is icons only (#382)
This replaces DD.
1. **Home**, on the first game, press **Left**. **Check:** the focus moves to the Home icon; no panel opens and the page doesn't dim. The prompt says
   **A Open Home**.
2. **Up/Down.** **Check:** the prompt names each icon ("Open Library"). **A** opens it. **Right** or **B** goes back to the same game.
3. **Hold Left** from the middle of a row. **Check:** it stops at the first game.
4. **LB / RB.** **Check:** Home, Library, Apps, For You, and no further. **Settings** opens from the sidebar only, and LB/RB do nothing there; **B** leaves it.
5. **Check:** the space left of the sidebar, above it, above the prompts and to the page looks the same.
6. Tap an icon; with the focus in the sidebar, tap the page. **Check:** the page opens; the second tap gives the focus back.

### DS. Tile size (#447), and the page beside the sidebar (#384, #415)
This replaces DF. Tile spacing is gone.
1. **Settings › Appearance › Tile size**: Large, Medium, Small. **Check** after each: the **Library** and Home's **Wall of Fame** have 6, 8 and 10 covers in a row,
   **Stage Left** 4, 5 and 6, and **Top Shelf** and **Footlights** get smaller covers. Apps follows too.
2. In the Library pick a game in the middle, change the size and go back. **Check:** the same game has the focus, and its white ring and glow aren't cut off
   in the first and last column.
3. At **Small**, a game without artwork. **Check:** its name shows only while it's selected.
4. **Tile size on an external display** is Medium. Plug the handheld into a TV or monitor. **Check:** the covers change size without a restart, and
   change back when you unplug it.
5. Home, **Stage Left**. **Check:** the space between the sidebar and the game's details is the same as between the details and the first cover, also with
   the largest text.

Steps further down about Tile spacing, frame generation, scaling, View + RB, Settings › Game improvements, Lossless Scaling, SteamGridDB, Change artwork, Wrong game?,
square artwork, Epic and GOG no longer apply.

### DT. The Library: covers and genres (#383)
This replaces DE and CO. Stay online for a few minutes first, so the genres of your games are known.
1. **Library.** **Check:** only covers, no names under them. Above them one row of icons, level with the clock, and beside it "All genres". Nothing touches the clock.
2. **Up** from the first row. **Check:** the focus is on an icon, with a white ring; **Left/Right** change the name beside them. **A** shows only that genre: the icon is
   filled and the focus stays on it. **Down** or **B** goes to the games.
3. **Hold Up** from far down. **Check:** it stops at the first row of games. Press **Up** again for the genres. **Left** from the first icon goes to the sidebar.
4. **Left** from the first column, then **A** on Library (or tap the name beside the icons). **Check:** a menu opens beside the sidebar: **Sort**, the categories with their
   number of games, Not played / In progress / Beaten, the stores as logos, your collections, **Update all** when there are updates, and **New collection**.
5. **A** on **Sort**. **Check:** the order changes and the menu stays. **A** on a category. **Check:** the menu closes and its games show; a genre you chose stays chosen
   (or goes back to All genres when that category has no such games). **B** closes the menu without a change.
6. **X** on one of your collections in the menu. **Check:** Edit collection. Then **B**. **Check:** you're back in the menu, on the same row.
7. **LT / RT** do nothing in the Library now.

### DU. Menu, Y and X on a game (#448)
1. On **Home**, in the **Library** and on a **Search** result, press **Menu (☰)** (keyboard: **M**; mouse: right-click; touch: hold a tile). **Check:** a small window with the cover, name,
   store logo and state, and the rows Play or Install, Add to favourites, Add to collection, Hide from Home, and Uninstall at the bottom. **B** or **Menu** closes it, on the same game.
2. Try each row. **Add to collection** opens a list in the same window; **A** ticks, **B** goes back.
3. **Check:** nothing happens on Menu in Settings, For You, Apps, on an icon in the sidebar or while another window is open.
4. **Y** opens Search on Home, in the Library and in Apps. **X** opens the game's page (it was called Game options).
5. In a game hold **View + Menu**, and keep holding when the pause screen opens. **Check:** the game menu doesn't open behind it.

### DV. Signs on the covers (#464)
1. Find a game that isn't installed and one with an update. **Check:** one dark icon in a white circle, top left; the store's logo top right. They never touch, also with
   **Tile size** Small and the largest text.
2. Start an installation. **Check:** a white pill with the percentage, and the bar under the cover. The menu and the game's page say it in words.

### DW. Home: the selected game stands out (#461)
1. **Home**, move through the games in each of the four **Home layouts**. **Check:** every other tile is darker, its signs still bright; the selected one is at full brightness.
2. With **Down** to Play. **Check:** the selected game is still bright. The Library isn't darkened.
3. **Settings › Appearance › Reduce motion** on. **Check:** the change is instant.

### DX. Accent colour (#456)
1. **Settings › Appearance › Accent colour**, **Left/Right** through the six colours. **Check:** the page changes at once: the sidebar, the frame of the choices, toggles.
2. Choose **Amber**, then go through **Home** (also Stage Left), **Library**, **Apps**, a game's page and menu, and the pause screen in a game. **Check:** no violet left, and the
   text on amber is dark and easy to read. The white focus ring, and green, yellow and red for states, are as before.
3. Start Game Atlas again. **Check:** the colour stayed.

### DY. Sort and hide the sidebar's pages (#457)
1. **Settings › Appearance › Sidebar.** **A** hides or shows a page. **X** picks one up, **Up/Down** move it, **A** drops it, **B** puts it back.
2. Close the window. **Check:** the sidebar follows, and so do **LB/RB**, without the hidden pages. Hide all three. **Check:** Home, Settings and your picture are left.
3. With touch: tap the lines at the end of a row, then tap where it should go. Start again. **Check:** the order stayed.

### DZ. Hidden games (#462)
1. **Home**, **Menu** on a game, **Hide from Home**. **Check:** it's gone, the game beside it has the focus, and it's still in the Library but not on For You.
2. **Settings › Appearance › Hidden games.** **Check:** it's in the list, with games you hid in earlier builds. **A** shows one again; **Show all** shows every one.

### EA. Dark logos glow (#458)
1. **Home**, a game whose logo is black or very dark without a light edge. **Check:** a soft white glow follows its shape, and it's easy to read. The glow is there when the logo
   appears, not after it. Try all four Home layouts (Wall of Fame shows names, not logos).
2. Start that game, then open the pause screen. **Check:** the glow is there too. **Check:** bright logos look as before.

### EB. Stage Left: latest update, achievements, last 7 days (#459)
1. **Settings › Appearance › Home screen › Stage Left**, then a Steam game you played this week. Rest on it for a second. **Check:** under Play and Options: its latest update with
   its age, a bar with your achievements, and a bar for each of the last seven days that ends level with the sidebar. Your Steam profile's game details must be Public for achievements.
2. Hold **Right** through the tiles, then stop. **Check:** the lines are the stopped game's, never another's, and nothing jumps.
3. A game you didn't play this week. **Check:** dashed outlines and one line why. An Xbox game has no update line.
4. **Text size** 150%. **Check:** nothing overlaps; without room the chart goes first. The other three layouts still have Your sessions.

### EC. Stage Left: games to install (#460)
1. **Stage Left** with fewer games installed than fit. **Check:** the free spots hold games you own with a download sign, only whole rows, and the page doesn't scroll. Games you hid
   or played before aren't among them.
2. **A** on one: the install screen opens. Start it. **Check:** the tile says Installing or the percentage, and so does the line under the details. When it's done, the focus is still on it.
3. Uninstall a game. **Check:** the focus stays in the grid. With one row of games only (nothing to suggest), it's in the middle.

### ED. Privacy window (#455, first part)
1. **Settings › System › About Game Atlas › Privacy.** **Check:** one entry per service (Steam, Microsoft, Wikipedia and Wikidata, GitHub), each with what is sent. Steam's names your public
   account number, for achievements and the profile picture. **Up/Down** scroll to the end.

### EE. Stage Left from the sidebar's top to its bottom (#469, and your report on 836)
1. **Settings › Appearance › Home layout › Stage Left**, with the tile size you use. Go Home. **Check:** the logo starts level with the sidebar's **Home** button, the first
   row of covers just under the clock at the top right, also with few games. The letters under the 7-day chart, the last whole row and the sidebar end at the same height.
   Set **Text size** to the largest and go Home. **Check:** the logo starts at the same height as before; the covers start a little lower, under the larger clock.
2. Tile size **Large**, **Medium** and **Small**. **Check:** two, three and four rows of whole covers, and the details fill what's left beside them. With more games a next row shows faintly
   at the bottom. **Down** through the grid and back up. **Check:** the white ring and its glow are never cut off. **Left** from the first column opens the sidebar.
3. **Settings › Appearance › Hidden games**: hide games until one row is left (show them again after). **Check:** the row stays at the top, at the left and at the same size.

### EP. Stage Left's information: one size, one gap, genre icons (#475)
1. Home, **Stage Left**: go through a few games, with a wide logo, a tall logo and no logo. **Check:** the space between the logo, the play time and genres, the description, the update, the
   achievements and **Last 7 days** is the same everywhere, and all the text has the same size (only a name shown instead of a logo is bigger).
2. **Check:** the genres are up to three icons, the same ones as in the Library, after a clock and the hours. No icon shows twice. Tell me if an icon isn't clear without its name.
3. **Check:** the lines of the description have space between them and never touch, in every **Font style**, and the hours over the tallest bar are well clear of **Last 7 days**.
4. **Text size** at the largest. **Check:** the space stays the same, the chart gets lower and the description shorter, and nothing overlaps.
5. The other Home layouts. **Check:** they look as before: the genre with its name.

### EQ. Wi-Fi, battery and the time are back at the top right (#473 undone)
1. Home in all four layouts, Library, Apps, For You and Settings. **Check:** the network, the battery with its percentage and the time are at the top right, and no longer in the sidebar.
2. **Check:** no cover, tab or heading touches them, also with the largest **Text size**.
3. Plug the charger in and out. **Check:** the battery changes.

### ER. Your Steam picture first (#474)
1. With Steam signed in, open Game Atlas. **Check:** the picture in the sidebar is your Steam picture.
2. **Settings › Accounts & profile › Profile picture**. **Check:** on **Automatic** the line says Steam, then Windows. **Right** to **Windows account**: the sidebar changes and keeps it after a
   restart. Put it back on **Automatic**.

### EO. The glow around the selected cover
1. **Library**, any layout of **Home**, and **For You › You**: move through the covers. **Check:** the soft glow in your accent colour is the same on all four sides of the white ring, never
   above it or to the left. Change the accent colour (**Settings › Appearance**). **Check:** the glow follows.

### EF. Letters in the middle of their marks, and none in the sidebar (#470, #382)
1. Look at the bar at the bottom of any page. **Check:** A, B, X and Y sit in the middle of their circles, across and down, and the names beside them are level with the letters.
2. **Settings › Appearance › Font style**: the same in **Bitcount**, **Atlas** and **Famicom**. With a keyboard: press a key and look at the keycaps. With a PlayStation controller: the shapes.
3. The percentage on a cover while a game installs, and the number on your profile picture. **Check:** in the middle.
4. The sidebar. **Check:** no LB and RB marks any more; **LB** and **RB** still change the page.

### EG. Home shows each thing once (#471)
1. Home, **Stage Left**, any game. **Check:** no Play and Game page buttons under the details (the bar at the bottom has them; on a game that isn't installed it says **Install**), no
   "From" line under the description, and no store logo beside the play time while the covers show it.
2. **Settings › Appearance**, turn **Store icons on tiles** off. **Check:** now the store's logo is beside the play time.
3. **X** on a game › **About this game**. **Check:** where the description comes from is here (the store's logo, or "From Wikipedia").

### EH. Tap the names in the bar (#472)
1. With touch, on Home: tap **Game page**. **Check:** the focused game's page opens, and nothing behind the bar is touched. Tap **Back**. Tap **Menu**, then **Close**. Tap **Search**.
2. The same in the Library, Apps, For You, Settings and the windows with their own names at the bottom (Collections, Uninstall, About this game). **Check:** a name gets lighter while you
   press it.
3. **Hold View + Menu** in a game, go **Down** to **Quit game** and press and hold **Hold to quit** with a finger. **Check:** the bar fills and the game quits; letting go early does nothing.
4. Move with the controller afterwards. **Check:** the focus is where it was.

### EI. For You: three tabs (#450)
1. Go to **For You**. **Check:** three icons at the top left, Deals open with its name and how old the prices are beside it. **RT** goes to Buzz, You and round to Deals; **LT** goes back.
   The page itself never scrolls up or down.
2. Move somewhere in a tab, change tabs and come back. **Check:** the focus is where it was. **B** goes to Home, **LB** and **RB** change page, **Left** in the first column goes to the sidebar.
3. Touch: tap a tab, then a game. **Check:** each does what **A** does. With Narrator on, **RT** reads "Buzz, tab 2 of 3".
4. Airplane mode, then start Game Atlas and open For You. **Check:** what was there before still shows, with its age. An empty row says why.
5. With the largest **Text size**, and on a TV. **Check:** no text is cut in half or runs over another.

### EJ. Deals (#451)
Needs a public Steam wishlist (Steam › your profile › Edit profile › Privacy: Game details public).
1. **Deals**, half a minute after starting. **Check:** a large banner with the sale that is on and the days left, or the next one with its dates. Only our own line shows at its bottom, with none of the art's words behind it. **A** opens Steam on it.
2. Below: games on your wishlist that are on sale, the biggest discount first, with both prices in your currency. **A** opens the store page in Steam.
3. On the right: **Coming up**, the next sales with their dates. **Check:** the focus never goes there.
4. A private or empty wishlist. **Check:** a line says so in place of the row.

### EK. Buzz (#452)
1. **Check:** three lists, Trending, Most played and Top sellers, seven games each. Most played shows the number of players; the others the price and discount.
2. **Left** and **Right** go to the same height in the next list. **A** opens the store page.
3. **Check:** green arrows for games going up, "New" for new ones, and a small sign for the kind of game on Trending.

### EL. You: all the cards, and You might like (#453, and your report)
Needs three games played for 2 hours or more, and half a minute online after starting.
1. **For You**, then **LT** once. **Check:** two rows side by side: **Owned, not played yet** and **You might like**. The top says how old the suggestions are.
2. On the left row, **A** plays or installs and **X** opens the game page. **Right** past its last game goes to You might like.
3. **You might like. Check:** beside the title it says **Like** and one of your own games, with its cover. Covers have a sign for the kind of game, and the discount when it's on sale. None is a game you own.
   **A** opens the store page.
4. **Y** on one. **Check:** it goes at once, the next one has the focus and the others keep their places. Do the same on the left row. Close Game Atlas and start it again.
   **Check:** both are still gone. **Settings › For You** brings them back.
5. With fewer than three such games. **Check:** a line says what it needs. Offline before the first time: a line says that.
6. **Down**: three cards, always. **Pick up again**: **A** plays; with a download sign on the cover, **A** installs. **Most played, last 2 weeks**: play a game started from Steam itself
   for 15 minutes or more, close it, and open For You again the next day. **Check:** it counts. **Latest achievement** has its own picture. **A** on those two opens the game page.
7. A card without anything yet. **Check:** it keeps its title and says what fills it, and the focus skips it.
8. **Down**: Power by game, once you've played on battery for 30 minutes in all, and **Device health** beside it. **Check:** a microSD card shows as **SD card**. **A** on Device health opens
   **Battery details**: health by month, this week, and the drain of every game. **X** sorts, **B** goes back.
9. On a PC without a battery. **Check:** Device health has the drives only, and nothing says "unknown".
- **Not visible:** play time from Steam builds up from the first start of this build, unless your Steam already keeps a two-week figure. Suggestions are worked out on the device.

### EM. Where the old For You pages went (#450)
1. Sidebar, down to your **profile picture**, **A**. **Check:** a small menu: Updates (only when some wait), **Expedition 2026** and Your profile. Expedition is the yearly recap; **Y** in it shares a card.
2. **X** on a game, section **Library**. **Check:** **Status** says how far you are. **A** changes it: Abandoned, Playing, Not started, automatic. The Library's categories follow.
   **Share your progress** opens the picture to share.
3. **Settings › System › Clean up & get ready to play** opens the clean-up page, and **B** comes back.
4. Games marked Not for me, set statuses and play sessions from before. **Check:** they're all still there.

### EN. Privacy window (#455)
1. **Settings › System › About Game Atlas › Privacy.** **Check:** Steam's entry names your wishlist, charts, popular games and prices, and GitHub's the list of sale dates.
- **Not visible:** the store is asked a few times a day, and never while a game is in front.

Older steps that say **Game options** now mean the **game page** (X). Older steps about For You's Highlights, Your games, Your handheld and Expedition no longer apply (see EM).

## New in 0.29.825: the Game Bar widget is gone (#378)

### DK. The Game Bar widget is gone (#378)
Install over the build you have, so the update itself is tested. Before that, note the frame generation settings of one game (Game options).
1. **First start after the update.** **Check:** a message says the Game Bar widget is gone and to hold View and Menu in a game. Close Game Atlas and
   start it again. **Check:** the message doesn't come back.
2. Press the **Xbox button** to open Game Bar and look through its widget list, also in compact mode and with favourites. **Check:** no Game Atlas.
   **Restart the device** and look again.
3. Task Manager › Details. **Check:** no GameAtlas.Widget.exe or GameAtlas.Broker.exe.
4. **Game options** of the game from before. **Check:** its frame generation settings are the same. Then open **Lossless Scaling**: its profile is still there.
5. Start that game from Game Atlas and hold **View + Menu** (or press Library). Change **Multiplier**, then **A** on Resume game. **Check:** the
   pause screen shows the game's settings, and Lossless Scaling uses the new value. This matters more now: it's the only way to change them while you play.
6. **Settings › Game improvements.** **Check:** the first row points to the pause screen, nothing mentions Game Bar, and **Start Lossless Scaling with
   every game** is as you had In-game controls (On if it was on). Turn it on, start a game with frame generation **off**, turn it on from the
   pause screen and Resume. **Check:** it starts without a long wait.
7. **If you had changed the picture on the widget's Image tab:** those values stay in the AMD driver. Change or reset them in AMD Software › Display.
- **Not visible:** the package no longer has the widget, its helper or the C++ runtime they needed, so `Install-GameAtlas.ps1` no longer installs it and the
  Dependencies folder is gone. The files the widget left (widget.log, broker.log) are deleted. The "Turn on in-game controls?" question is gone;
  on a new install, Lossless Scaling's own setup is offered straight after the Beta Terms.

Steps further down that use the Game Bar widget no longer apply.

## New in 0.29: the sidebar and the Store changes (#373–#377, #382–#384)

Where older steps below say "the cog", "the top bar" or "Up from Home", use the sidebar.

### DD. Sidebar (#382)
1. On **Home**, on the first game, press **Left**. **Check:** the sidebar opens with names (Home, Library, Apps, For You; Settings and your
   profile at the bottom), the page behind it dims, and the focus is on Home.
2. **Up/Down** moves, **A** opens a page. **B** or **Right** goes back to the same game.
3. **Hold Left** from the middle of the row. **Check:** it stops at the first game; only a new press opens the sidebar.
4. Do 1 and 2 in the **Library, Apps, For You** and **Settings**. **Check:** it opens from the first column of each, and you're never stuck.
5. **LB / RB** on every page. **Check:** Home, Library, Apps, For You, Settings, in that order. In Settings, **LB/RB now change page**; go through the
   categories with **Up/Down**.
6. **Touch:** tap an icon, then the dimmed page while the sidebar is open. **Check:** the page opens; the second tap closes the sidebar.
7. A on your **profile picture**. **Check:** the picture chooser opens, and the number of unread notifications is on the picture.
8. Start a game and pause it. **Check:** no sidebar on the launch splash or the pause screen.
9. Settings › **Appearance** › **Reduce motion** on. **Check:** the sidebar opens at once, without sliding.

### DE. Library categories (#383)
1. **Library:** press **RT** and **LT**. **Check:** one category a press, and the heading shows the one you're in between the two buttons.
2. **Left** from the first column, then **A** on Library. **Check:** the list of categories opens with counts and your collections. **A** picks one; **B** goes back to the games.
3. **Tap the heading.** **Check:** the same list.
4. **Check:** six covers in a row, chips, sort and collections as before.

### DF. Pages beside the sidebar (#384)
- **Home** in all four layouts (Settings › Appearance › Home layout) and each **Tile spacing**. **Check:** nothing is under the sidebar, the focused
  game's glow isn't cut off, and the art still fills the whole screen.
- **Apps, For You, Settings:** the same left edge. Repeat with the **largest text** and, if you can, on a TV or monitor.

### DG. Uninstall an Xbox game in Windows Settings (#373)
1. Game options › **Manage** › **Uninstall** on an Xbox game. **Check:** it says Windows Settings opens and that you may need the touch screen.
2. **Open Windows Settings.** **Check:** Windows shows **that game's** page, never Game Atlas's. If Windows can't tell, the list of installed apps
   opens and a message names the game.
3. Uninstall it there and come back. **Check:** the game leaves the library within a few seconds. Try once without uninstalling: nothing changes.

### DH. Lossless Scaling settings (#374)
1. Turn **Frame generation** on for a game, then open **Lossless Scaling** itself. **Check:** the game's profile is there with the same values.
- **If the message says "Windows kept the change away from Lossless Scaling":** copy the Activity log (Settings › System › About Game Atlas) and send it. This
  is the one thing only a real device can tell: whether Windows lets Game Atlas write that file now that the capability is gone.

### DI. Add app and the maker's app (#375)
1. **Apps › Add app.** **Check:** Store and desktop apps are listed with names and icons. Add one of each and open them.
2. Apps you added before still open.
3. **For You › Your handheld**, the power or battery row. **Check:** Armoury Crate, Legion Space or MSI Center M opens; without one, Windows' battery settings.

### DJ. In-app updates of test builds (#377)
- When the next test build is out: Settings › **Updates**. Without the old permission Windows may not let Game Atlas install it by itself; its own
  installer then opens, and you choose **Update** there. **Please note** which of the two happens.

**Not visible:** the app no longer asks Windows for the three permissions the Microsoft Store denied. Still in the build: the old drawer's code (#379);
it goes after you've passed the pause screen (CZ).

## New in 0.28: pause screen, in-game shortcuts, Library rail and collections (#366–#372, #379–#381)

"The button" below is **View + Menu** (Create + Options) held for half a second, on every device. On a ROG Xbox Ally, pressing **Library** does the same.
The pause screen replaces the in-game drawer: CQ, CR, CT and CX below describe the drawer and no longer apply; where CS and CW say drawer, it's the pause screen.

### DC. Flicker with windowed and exclusive full screen games (reported on 0.28.821.0)
1. Set a game to **Windowed**, start it from Game Atlas and hold **View + Menu** (or press Library). **Check:** the game goes, the screen is
   plain dark for a moment, and the pause screen fades in. No flash of Home, no flicker.
2. **A** on Resume game. **Check:** the page goes dark, then the game is back. What you see around the window stays plain dark.
3. The same in **exclusive full screen**, also at a lower resolution than the screen's. **Check:** at most **one** black moment each way: that's
   Windows changing the display mode, which can't be avoided. No repeated flicker, and the page doesn't jump in size.
4. **Borderless**. **Check:** as good as before: it still opens straight away.
5. Leave the game with Alt+Tab and pick Game Atlas. **Check:** Game Atlas shows normally, not a dark screen. The same after the game has closed.
- **If it still flickers:** note whether it's on opening, while open or on Resume, then Settings › **System** › **RT** to About Game Atlas › **Activity log** › **Copy**.

### DB. The pause screen didn't show up (reported on 0.28.820.0)
Start a game **from Game Atlas** and wait until you can play. Try each of these, going back with **A** on Resume game in between:
1. **Hold View + Menu** for half a second. **Check:** the pause screen opens. On a ROG Xbox Ally this did nothing in 0.28.820.0.
2. On a ROG Xbox Ally, press **Library**. **Check:** the pause screen opens, also if the Xbox app or Armoury Crate SE flashes up first.
3. A game you **haven't started from Game Atlas before**, or one with its own launcher. **Check:** both work there too.
4. Resume straight after the pause screen opens. **Check:** Game Atlas doesn't come back to the front by itself.
5. With the **Bitcount** font style, look at the button labels on the pause screen. **Check:** they're solid and readable, not thin dots.
- **If nothing opens:** Settings › **System** › **RT** to About Game Atlas › **Activity log** › **Copy**. Each press now has a line that says why it opened nothing.
- **Note:** View + Menu reaches the game too, so a game that uses both buttons may also react.

### CZ. Pause screen (#379, and the device test for #380)
Do this with **at least three games**: one in **exclusive full screen**, one **windowed**, one **borderless**. Start each from Game Atlas.
1. In the game, press **the button**. **Check:** the game minimises and a full-screen page opens: the cover on the left, **Resume game**
   focused on the right. Nothing is drawn over the game, and the screen doesn't flicker (one black flash is normal in exclusive full screen).
2. Press **A** on Resume game. **Check:** the game is back in front at the same size and mode, it reacts to the controller straight away, and
   no button is stuck or pressed twice. Do it again with **B**, then with **the button**. Ten times in all, some of them fast.
3. Pause, press **Down** to **Frame generation**, change it with **Left/Right**, then the **Multiplier**. Resume. **Check:** Lossless Scaling
   restarts and uses the new values after a few seconds (its counter shows them). In exclusive full screen it can't scale: that's expected.
4. Pause, press **Up** from Resume: **Quit game** is focused. Press **A** briefly: nothing happens. **Hold A**: the game closes and Game Atlas says so.
   In a game that asks to save first, a message comes up after 8 seconds; **Keep playing** goes back to the game.
5. **Online game:** pause it for a minute. It is **not** paused: note whether it disconnects or you're still in the match.
6. Pause, then open the game from the taskbar or Alt+Tab. **Check:** it counts as Resume. Press the button again: the pause screen opens.
- **Check:** the prompts at the bottom match the controller (Xbox letters or PlayStation shapes), and everything works with the D-pad, A and B alone.
- **If a game doesn't come back:** the pause screen stays and says so in amber. Try Resume again.
- **Afterwards:** Settings › **System** › **RT** to About Game Atlas › **Activity log** › **Copy** and send it. The "Pause screen" lines have each
  game's mode and size before and after, and how long it took. That and your notes answer #380: **go or no-go**.
- **Changed:** there is no Minimise row: the game is already minimised. To use the rest of Game Atlas during a game, leave the game with Alt+Tab
  or the Xbox button's task switcher, as before.

### DA. In-game shortcuts (#381)
- In a **borderless** game with Lossless Scaling set up, hold **View + RB** (Create + R1) for half a second. **Check:** a sound and a small message
  ("Turning frame generation on"), then frame generation starts. Hold it again: it stops. The game never loses the controller.
- Hold **View + LB** (Create + L1). **Check:** the sound goes off, with a message; again, and it's back, with a sound.
- **Exclusive full screen:** the message can't be seen. Frame generation can't start there, so you hear the low "no" sound.
- **A game with anti-cheat:** View + RB never turns frame generation on.
- The pause screen lists both shortcuts under the cover.
- **Settings › System › Controls › In-game shortcuts:** Off. **Check:** neither does anything, and the pause screen no longer lists them.
- **Please note in each game:** what the game itself does with View + RB and View + LB, because it gets the buttons too.

**Not visible:** the Game Bar widget is still in this build. It goes after the pause screen has passed (#378). The old drawer's code is still there, but nothing opens it.

### CO. Library rail and chips (#371)
- Open the **Library** (RB from Home). On the first column press **Left**.
- **Check:** a rail opens on the left: All games, Installed, Updates (when there are any), Favourites, the stores by their
  logo, Other platforms, then your collections, each with a count. **Up/Down** moves, **A** opens a category, **B** goes back to the games.
- **Check LT and RT:** each press moves exactly one category, with the rail open or closed. Hold Left in the grid: it stops
  at the first column and doesn't open the rail; a new press does.
- Press **Up** from the top row: the chips **All, Not played, In progress** and **Beaten**. **A** picks one. Going to another category puts the chip back on All.
- **Check at 150 % text** (Settings › Appearance › Text size, the largest): names, counts and chips don't overlap.
- **Changed:** Left on the first column used to go to the end of the row above.
- **Check at 150 % text or display scale:** press **Down** through the Library to the last row and back up. Every poster
  stays drawn and the focused one is clear of the faded edges. There is no black block above a poster.

### CY. ROG Xbox Ally: the Library button opens the pause screen (#367, #379)
Where this says drawer, it's now the pause screen.
- **Before testing:** leave the Library button's own action **on** in Armoury Crate SE (Settings › Shortcuts & Mapping › Button Actions).
- **In a game, its own action goes away again:** press **Library** to open the drawer and again to close it, three times. **Check:** the Xbox app
  (or Armoury Crate) may flash for a moment, then it's minimised and the drawer, or the game, is in front. Do it once with the Xbox app closed beforehand.
- **Not in a game:** close the game, press **Library**. **Check:** it does what it always did. The same with Game Atlas in front while the game runs.
- Start a game from Game Atlas. Press **Library** once. **Check:** the drawer opens. Press **Library** again, or **B**: it closes and the game has the controller.
- Hold **View + Menu** in the game. **Check:** the drawer doesn't open any more; the game's own shortcut works.
- With Game Atlas in front, or without a game started from it, Library doesn't open the drawer.
- Settings › Controls has the row **In-game drawer: the Library button**.
- Other handhelds still hold View + Menu.
- **If nothing opens, or something stays in front:** copy the Activity log. "The Library button also opened …" names the program, and the line
  "Codes seen from the handheld's own buttons" says what the button sends (147 is expected).
- Below, "hold View + Menu" means the Library button on a ROG Xbox Ally.

### CX. The in-game drawer in exclusive full screen and windowed (#367)
- Start a game set to **exclusive full screen**, then hold **View + Menu**. **Check:** the screen may go black once while the
  game lets go of it; then the drawer is there on a plain black screen, without flicker. Game Atlas doesn't come forward.
- **B**. **Check:** the game is back on the whole screen by itself and reacts to the controller. Open and close it three times.
- The same with the game **windowed**: the drawer opens at once, on black, and the window is back where it was after **B**.
- **Borderless** is unchanged: the drawer slides in and the game stays visible.
- **Quit game** and **Minimise game** from the drawer still work in all three.
- **Changed:** in exclusive full screen Lossless Scaling's hotkey isn't pressed any more to start scaling: it needs Borderless or Windowed.
- **If it still glitches:** copy the Activity log (System › About Game Atlas). The "Held" line has the screen mode and whether Lossless Scaling was scaling.

### CW. The in-game drawer sees the hold on a handheld's own controls (#366)
- Start a game from Game Atlas and wait until you're playing. Hold **View + Menu** for a full second.
- **Check:** the drawer slides in on the right. **B** closes it and the game reacts again. Try Borderless first, then exclusive full screen.
- **If nothing opens:** hold it twice more, leave the game, then Settings › System › About Game Atlas › **Activity log** › **Copy**.
  The "Stopped watching" line now says which buttons reached Game Atlas, so it shows where it stops.
- **Not visible, fixed:** an error noted when the handheld wakes from sleep ("StartResumeClock").

### CV. Activity log in Settings
- Settings › **System**, then **RT** until **About Game Atlas** › **Activity log**, **A**. **Check:** a sheet opens with Game Atlas's version and
  its latest notes, newest first. **Up/Down**, **LB/RB** and the right stick scroll.
- Press **A** (or tap **Copy**). **Check:** the button says **Copied**. Paste it into a message: the same text is there.
- **Check:** your account names and Windows user name aren't in it. Game titles are.
- **To report a problem in a game:** make it happen, leave the game, then copy the log straight away.
- **Fixed:** RT to About Game Atlas used to land on Exit Game Atlas; it now lands on Version.
- **Not visible:** a log that gets too long keeps its newest half; it used to be emptied.

### CU. The Device drawer is gone
- On Home and in the Library press **View**. **Check:** nothing opens. Swiping in from the left edge opens nothing either.
- **Where its rows are now:** Settings has Sync library, Updates, Profile, Exit and, new, **Version** under System › About Game Atlas.
- **No longer in Game Atlas:** brightness, volume, power mode, Wi-Fi, Bluetooth, restart, sleep, hibernate and Desktop
  Mode. Use the handheld's own quick settings or Windows. Tuning can still set the power mode.
- Holding **View** while a notification says "Hold View to open" still opens it.
- **Not visible:** Game Atlas no longer asks Windows for access to Wi-Fi and Bluetooth.

### CP. Collections (#372)
- Rail › **+** at the top: **New collection**. Type a name on the on-screen keys (**X** delete, **Y** space, **☰ Menu** create).
- **Check:** the list of your games opens; **A** ticks and unticks, **B** closes it. The collection is in the rail with its count.
- On a collection in the rail press **X**: Rename, Add or remove games, Delete. Delete has to be **held** for a second.
- **Check:** after deleting, every game in it is still in the Library.
- On any game: **X** › **Add to collection**: ticks for Favourites and each collection, and New collection. **B** goes back to
  the same row in Game options.
- **Check:** restart Game Atlas and sync the Library: the collections and their games are still there.

### CQ. In-game drawer (#366, #367)
- Start a game **from Game Atlas** and wait until you're playing. Hold **View + Menu** (Create + Options) for half a second.
- **Check:** a drawer slides in on the right over the game, with its art, "IN GAME" and the tabs **Game** and
  **Improvements** (LB/RB). Resume game is highlighted. The Game Atlas window doesn't come forward.
- **B**, or the same hold again, closes it. **Check:** the game reacts to the controller straight away.
- With **Reduce motion** on, it appears at once.
- **Check nothing opens** over a game started outside Game Atlas, or on the desktop.
- **Please note for three games** (one from a store with an overlay, one other store game, one from Other platforms):
  1. Does the game move or react behind the drawer when you use the D-pad or A?
  2. Is it Borderless, Windowed or exclusive full screen, and does the drawer show?
  3. Does the controller work in the game again after closing?
  4. With a PlayStation controller: does the hold open it?
  Then send the activity log (CV). Its "In-game drawer" lines have the same points as Game Atlas saw them.

### CR. The Game tab (#368)
- **Check:** the clock under THIS SESSION counts up, with "Started <time>" under it.
- **Resume game**, **A**: back in the game.
- **Minimise game**, **A**: Game Atlas comes forward on Now playing. **Resume** puts the game back in front.
- **Quit game**: press **A** once: nothing happens. **Hold A**: the bar fills, the game closes and Game Atlas comes forward.
- **Check:** Your sessions on Home shows about the time the clock had.

### CS. Quit closes everything it started (#369)
- Try it with a store game, a game you added and one from Other platforms, from the drawer and from Game options
  (Game Atlas in front while the game runs) › **Quit game**.
- **Check:** "<Game> closed" shows only when it has closed. The store itself stays open.
- With a game that asks to save first: leave its question unanswered. After about 8 seconds "<Game> didn't close" shows, with
  **Keep playing** highlighted. **Force quit** has to be held.
- With a program set to run as administrator: "Can't close this program", with **Back to game** and **Minimise**.

### CT. The Improvements tab (#370)
- Needs Lossless Scaling. In the drawer press **RB**. **Left/Right** changes a value, **A** switches On/Off.
- **Check:** after closing the drawer the change applies within a few seconds. Lossless Scaling restarts for some
  changes, so the screen may flicker once.
- **Check both ways:** a change here shows in the Game Bar widget and in Game options, and theirs show here.
- **Check:** a game with anti-cheat asks you to hold **A** for frame generation. Without Lossless Scaling the tab says so.

**Not visible:** Game Atlas looks for the hold ten times a second only while a game you started is running, and draws
nothing while the drawer is closed.

## Earlier in 0.27: Other platforms (#306, #307, #308)

Games that open with a program you've already installed. Game Atlas never downloads or offers programs or game
files: to test, use a program and games you already have on the device.

### AG. Settings › Other platforms (#306)
- **Check:** open Settings (cog in the top bar). The rail has a new category **Other platforms** under the stores,
  with **Add launcher**, "Your launchers" (empty at first) and **Good to know**.
- **Check the wording:** nothing says emulator, ROM, BIOS or core; it says **program** and **game files**.

### AH. Add launcher, six steps (#306)
- **Check:** **A** on Add launcher opens a full page: "ADD LAUNCHER · 1 OF 6", a step list on the left (Program,
  Platform, Game folder, File types, Launch options, Test and add) and, at the bottom, "Game Atlas doesn't install
  programs or provide game files…".
- **Step 1, Program:** **A** opens a file browser: drives, then folders; **A** goes in, **B** goes up a folder. Pick the
  program's .exe. A known program (e.g. DuckStation) fills in the platform, file types and launch options for you.
- **Check Y and B:** **Y** goes to the next step; if something's missing, an amber line says what (e.g. "Pick a
  platform first."). **B** goes back a step; on step 1 it asks "Leave Add launcher?".
- **Step 2, Platform:** a list (PS1, PS2, PSP, NES, SNES…); the suggested one is already picked.
- **Step 3, Game folder:** browse to the folder with the game files, **A** on "Use this folder". It shows how many
  files it found ("This PC · 44 files found").
- **Step 4, File types:** ticks on the types that count as games (e.g. .cue, .chd, .m3u). **A** ticks/unticks.
- **Step 5, Launch options:** "\"{file}\"" by default; **A** lets you type something else.
- **Step 6, Test and add:** **A** on Test opens the first game with the program for a few seconds, then closes it
  and says whether it worked. Then "Scan and add N games" adds them all.
- **Check the list:** back in Settings, the launcher shows as "PS1 · Opens with DuckStation", with the folder and
  "42 games". **A** on it: Edit, Rescan or Remove (Remove asks first; the games leave the Library).

### AI. Library: Other platforms pill, platform filter and badges (#307)
- **Check:** in the Library, a new pill **Other platforms** with its count, after the stores. Under it, when you have
  more than one platform, a row of chips: **All 169**, **PS1 42**, **SNES 61**… The chosen chip is outlined purple.
- **Check LT/RT:** on Other platforms, **RT** steps All → PS1 → SNES… one chip at a time; **LT** goes back, and from
  All it goes to the previous pill. Coming back with **LT** from the right starts on the last platform. Tapping a
  chip picks it.
- **Check the tiles:** each game has a small text badge bottom-left with its platform (PS1, SNES…), never a console
  logo. A game without art is its title on the platform's colour (every PS1 tile the same colour).
- **Check the hint:** with a game from Other platforms focused, the hint bar starts with "Opens with DuckStation".
  The same on Home, with a platform chip (PS1) where the store logo would be.
- **Check play:** **A** opens the game in its program, with the usual splash ("Opening with DuckStation…"). Quit the
  program: you're back in Game Atlas.
- **Check missing files:** rename or move a game file, then Rescan the launcher in Settings: the tile stays but is
  dimmed with an amber **!** top-right. **A** on it says "Game files not found. Expected at …".
- **Check Game options:** **X** shows "Opens with DuckStation"; no Uninstall, Move or Check for updates rows.

### AJ. Games on several discs (#308)
- **Check:** a game with "(Disc 1)" and "(Disc 2)" files (or a .m3u playlist) is **one** tile with "▤ 2 discs" in the
  top-right corner.
- **Check A:** **A** opens **Choose disc** ("PS1 · OPENS WITH DUCKSTATION"), with Disc 1, Disc 2. Up/Down, **A** starts
  that disc, **B** closes without starting. After playing Disc 2, it's marked "Last played" and the focus starts there.
- **Check Game options:** **X** on the game has a **Choose disc** row that opens the same dialog.
- **Not visible:** the launchers and the last disc per game are saved in settings.json; log.txt notes each launcher
  added, edited or removed and each test ("Other platforms: Test launch: worked").

### AK. Home: Store icons on tiles (#309)
- **Check:** Settings › Appearance has a new row **Store icons on tiles**, under Square artwork on Home, **On**, with
  "The store's icon in the corner of each Home tile. The Details panel always shows it."
- **Check off:** **A** turns it **Off**. Go to Home: the tiles show only artwork, no store icon top-right. The store
  still shows in the details under the row, in Game options (**X**) and on the launch splash.
- **Check the Library:** open the Library: store icons are still on every tile.
- **Check a badge:** a game with an update (or installing) shows its badge in the top-right corner, with no gap.
- **Check Other platforms:** PS1, SNES… badges stay on Home tiles either way.
- **Check it stays:** restart the device: Home tiles still have no icons. Turn it **On** again: they come back at once.
- **Not visible:** a screen reader reads the store with the tile's name either way ("Starfall Tactics, Steam").

### AL. Update a game without starting it (#310)
This uses a way of asking Steam to update that Steam doesn't document, so it may not work first time: whatever happens,
Steam's window must never appear. If it doesn't work, note what the screen said and send log.txt.
- **Find one:** a Steam game with the yellow **↻ Update available** badge on its tile (Steam has an update waiting).
- **Check Game options:** **X** on it. Play keeps the focus and says **Update available** (with the size when Steam
  knows it). Right under Play is **Update now**, a yellow ↻, "Downloads in the background". **Check for updates** is
  gone from Manage.
- **Check Update now:** **▼**, **A**. The row says "Starting the update…" with a spinner, then a toast "Updating …".
  Steam doesn't appear (if Steam wasn't running, it starts hidden). The bottom bar shows "Updating …" with the %, and
  the tile shows "↻ 42%" with a bar along the bottom.
- **Check A while it updates:** **A** on the tile: nothing starts; a toast says "… is updating · 42%". Holding View
  opens Game options.
- **Check the end:** when it's done, the badge clears and a toast says "… is up to date".
- **Check the Library:** while any game has an update waiting or running, the Library has an **Updates** pill after
  Installed, with the count and "N games · X GB to download" under it (the size only when Steam knows every one). The
  hints there are A Update, Y Update all, X Game options. **Y** starts every Steam update, one after another. The pill
  goes when none are left.
- **Check when it doesn't start:** if Steam hasn't taken the update after about a minute (two tries), a toast says
  "Steam didn't start the update" and Update now shows the reason with **Ⓐ Try again**. Steam is never opened instead.
- **Other stores:** an Xbox, Epic or GOG game with an update waiting has **Updates in [store logo]**, which opens that
  store's downloads only when you press A.
- **Not visible:** Game Atlas changes only the StateFlags number in the game's Steam file (appmanifest), only if the file
  hasn't changed since it read it, and puts it back if Steam never took it. log.txt notes each step ("Update: …").
  Game Atlas never starts an update by itself.

### AM. Test launch with DuckStation (fix #311, reported on 0.27)
- **Check:** Settings › Other platforms › Add launcher with DuckStation and your PS1 folder. On the last step the test
  opens the game (full screen), closes it again and shows **Test launch worked**.
- **If DuckStation was already open:** the game opens in that window and the test says **Sent to the open
  DuckStation**; Game Atlas leaves it open.
- **Check a real failure:** go back to Launch options, type something wrong (for example `-nosuchflag`), and test.
  The failure shows, **Test launch again** is the focused purple button, **Add anyway** is a plain row under it, and
  **Advanced** shows the exact command that was run.
- **After it works:** "Scan and add N games" is the focused purple button again, as before.
- **Not visible:** log.txt notes the exact command, the folder it ran in, and whether the program handed the game to
  another copy of itself ("Other platforms: Test launch: …").

### AN. Apps and launchers survive a restart; no error at every start (fix #313, #314, reported on 0.27)
- **Check apps:** Apps tab › Add app, add any program. Restart the Ally X (Start › Power › Restart), open Game Atlas ›
  Apps: the program is still there, next to Microsoft Store.
- **Check the start:** after the restart Game Atlas opens on Home with **no** "Something went wrong while starting"
  message. Restart once more: still no message.
- **Apps you lost before this build:** they can't come back (the old build had already saved over them). Add them
  once more; from now on they're kept twice, so a restart can't lose them.
- **Check launchers too:** a launcher added under Settings › Other platforms is still there after a restart, with
  its games in the Library's Other platforms pill.
- **If a part of Game Atlas does fail at start:** the message now names that part ("Part of Game Atlas (Sync) didn't
  start…"), everything else still works, and the same message isn't shown again at the next start.
- **Not visible:** if settings.json is busy at sign-in, Game Atlas waits up to 5 s, then uses the last good copy
  instead of stopping. Nothing is saved before the settings have loaded, so a start that couldn't read them can no
  longer save the defaults over them. Your apps and launchers are also kept in kept-lists.json, and put back if
  settings.json ever loses them (log.txt: "Settings: Put back 2 apps…").

### AO. Game Bar widget › Image: Brightness, Contrast and Gamma (#312)
- **Check:** start a borderless game, open the widget (Game Bar), RT to **Image**. The first group is now
  **Picture**: Brightness, Contrast, Gamma, Saturation, then the Sharpening group as before.
- **Brightness:** ◀▶ moves from −10 to +10, 0 is the default; the picture's black level changes straight away. With
  Brightness focused, the line under it says "Black level, not the screen backlight. 0 is the default."
- **Contrast:** ◀▶ in steps of 5%, 100% is the default.
- **Gamma:** ◀▶ in steps of 0.05 from 0.70 to 1.50, 1.00 is the default; higher lifts the dark areas.
- **Reset to driver defaults** (A): Brightness 0, Contrast 100%, Gamma 1.00, Saturation 100%, sharpening off.
- **Check they stay:** close the game, open the widget on the desktop: the values are the same. Restart the Ally X:
  still the same. Sleep and wake the Ally X with Gamma at 1.30: the picture keeps it (please say if it doesn't).
- **AMD Software:** change Brightness in AMD Software › Display › Custom Color, open the widget's Image tab again:
  the new value shows.
- **HDR on:** rows the driver doesn't support there (often Gamma and Saturation) aren't shown at all.
- **Not visible:** Gamma is the driver's re-gamma curve: 1.00 and Reset put the screen back on the standard sRGB
  curve. broker.log notes each value read ("Image: brightness 0 (-100–100), contrast 100 (0–200), gamma 1.00, …").
  If Gamma doesn't change the picture or misbehaves, tell me and it comes out of this release.

### AP. Settings › About › Performance: Game Atlas measures itself (#315)
- **Check:** Settings › About › **Performance**. Before anything is measured it says it measures as you use Game
  Atlas, on battery and plugged in, and that nothing is sent anywhere.
- **Take the numbers** (the full steps are in docs/performance.md): on battery, restart the Ally X and open Game Atlas;
  leave Home alone for a minute and a half; hold the D-pad right through the Home row and down through the Library;
  Settings › Library › Sync library now; play a game for two minutes; sleep and wake the device; close and open Game
  Atlas again. Then plug in and do the same.
- **Look:** press A on Performance. Each measure shows its number on battery and plugged in, ✓ or ✗ against its
  target, and how many of the 24 numbers are still to measure. **Start over** clears them.
- **Send me:** `performance-report.md` from Game Atlas's data folder (Collect-GameAtlasLogs.ps1 picks it up with the
  logs), so the numbers go into docs/performance.md and the targets can be agreed.
- **Not visible:** each number is also a line in log.txt ("Performance: Cold start …: 2.41 s (battery)"). Measuring
  costs nothing noticeable: a timestamp, a 10 s look at Game Atlas's own counters, or frame times only while a
  direction is held.

### AQ. Native AOT trial build (#316, a separate download)
- **What it is:** the same build compiled ahead of time (GameAtlas-test-aot-x64). Its version ends in **.1**
  (Device drawer: 0.27.x.1); the normal test build ends in .0.
- **Check:** install it with Install-GameAtlas.ps1 from its own folder, restart the Ally X, open Game Atlas and time it
  to Home. Then go through Home, Library, Apps, Settings, Other platforms, start a game, open the Game Bar widget
  (both tabs), and take the Performance numbers as in AP.
- **Compare:** if every screen works and cold start and idle memory are better than the .0 build, AOT can replace
  ReadyToRun; otherwise the release stays on ReadyToRun. Reinstall the .0 build afterwards to go back.
- **Known, AOT build only:** the Device drawer has no screen brightness slider (it reads it through WMI, which AOT
  can't use), and Updates doesn't list Windows updates (they need late-bound COM). Both work in the .0 build.
- **Not visible, both builds:** Your sessions, achievements, curated games, the frame gen notice and the broker's
  "Open in Game Atlas" now read and write their files without reflection, so they work in the AOT build too. The
  files are unchanged, so nothing is lost.

### AR. Native AOT trial stays open (fix #317, reported on 0.27.738.1)
- **Check:** install the AOT build (GameAtlas-test-aot-x64); the Device drawer shows 0.27.x.**1**. Restart the Ally X
  and open Game Atlas: it stays open on Home.
- **Check the parts that failed before:** a toast shows (Settings › Library › Sync library now), the Home and Library
  view pills switch with LB/RB, and Analytics opens with its cards.
- **Not visible:** three controls (toasts, view pills, Analytics cards) are now built so Windows can use them in an
  AOT build. The AOT build now fails in CI, before anything is uploaded, if any control would break this way again.
- **If it still closes:** send crash.txt again; the AOT build stays a trial and the release stays on ReadyToRun.

### AS. Native AOT trial: the Library shows its games (fix #318, reported on 0.27.741.1)
- **Check:** install the AOT build (Device drawer: 0.27.x.**1**) and open Library: the filter pills and every game
  tile show. LB/RB moves between the pills, the D-pad moves through the grid, A starts a game.
- **Check the artwork picker:** Game options › Artwork › Change: the images show.
- **Not visible:** the grids now get their games in a form an AOT build can hand to Windows. The normal build (.0)
  works as before.

### AT. Other platforms games start from the Library and Home (fix #319, reported on 0.27.744)
- **Check:** Library › Other platforms pill › pick a game › A. The splash shows, then the program opens with the game.
  Do the same from Home if the game is on a Home row, and with Game options › Choose disc for a game with several discs.
- **Both builds:** check it on the normal build (.0) and the AOT trial (.1).
- **If the program closes by itself:** the splash now says "<program> closed straight away (code N) without opening
  <game>…" instead of staying on "Starting". A goes back. Then Settings › Other platforms › the launcher › Test launch.
- **If nothing happens at all:** run Collect-GameAtlasLogs.ps1 and send the zip; crash.txt now has the exact command
  ("Other platforms: Launch: …") and whether the program kept running.
- **Not visible:** the Library and Home now start the program the same way as the Test launch (directly, not through the
  Windows shell). Steam, Epic, GOG, Xbox games and apps on the Apps tab start as before.

### AU. Test builds update themselves from GitHub (#320)
- **Only once the fixed test certificate is set up** (repo secrets TEST_SIGNING_PFX and TEST_SIGNING_PASSWORD). Until
  then builds are signed with a throwaway certificate as before, and Settings › Updates says no newer test build.
- **First install:** the first build signed with the fixed certificate is installed the usual way, with
  Install-GameAtlas.ps1. That's the last manual install.
- **Check the update:** after the next build is published, bring Game Atlas to the front. Within a moment the Updates
  dot and "Updates need your attention" show. Settings › Updates › the Game Atlas row says "Install test build x.y.z".
  Press A: it shows the download percentage, then Game Atlas closes and opens again on the new build. The Device
  drawer shows the new version; your library and settings are as they were.
- **What's in test build …:** the row under it opens the build's page on GitHub.
- **If it doesn't reopen by itself:** open Game Atlas from Start, check the Device drawer, and say so.
- **AOT trial (.1):** the row says to install trial builds by hand; it isn't updated to the normal build.
- **Not visible:** each test build is also published as a GitHub pre-release (test-<version>); the newest 15 are kept.
  The Store package has none of this.

### AV. Steam: owned games read again (fix #321, reported on 0.27.747)
- **Check:** Settings › Store accounts: the Steam card shows your Steam name and how many games you own, not
  "Couldn't read Steam's app cache" and Problem.
- **Check the Library:** Library › Steam shows your owned games that aren't installed (dimmed, A installs). Installed
  games show as before.
- **Check the install screen:** pick a Steam game that isn't installed › A: the install screen shows its download and
  disk sizes.
- **Not visible:** Steam changed its app cache in November 2026 from one file to 256 smaller files in a new format.
  Game Atlas now reads both. A damaged entry is skipped instead of failing the whole Steam card.

### AW. Add launcher: Program setup (#322)
- **Check:** Settings › Other platforms › Add launcher. Step 3 of 7 is now **Program setup**, after Platform.
- **DuckStation without system files:** pick DuckStation, then Platform. Program setup says "DuckStation has no system
  files yet" (or "hasn't been set up yet" if it was never opened). "Open DuckStation" is highlighted.
- **Finish the setup:** A on Open DuckStation: DuckStation opens on its own, without a game. Add the system files in its
  first-time setup (or its Settings › BIOS), then close it. Back in Game Atlas the row says "DuckStation is set up" ✓.
  "Check again" also re-checks.
- **Move on:** Continue (or Y) goes to Game folder; with the program not set up it says "Continue anyway".
- **Test launch:** if the program still isn't set up, the failed test says "The program isn't set up yet" and what to
  do. After setup, the test launch should open Xenogears.
- **Another program** (e.g. PPSSPP): the step only explains that some programs have a first-time setup, with Open.
- **Not visible:** Game Atlas only looks in the program's own folders; it never provides or copies system files.

### AX. One tile for a game on several discs, and A asks which disc (#323)
- **Check:** after the library syncs (or Rescan in Settings › Other platforms › the launcher), Xenogears shows once on
  Home and in Library › Other platforms, not twice. Its Disc badge/tag shows it has 2 discs.
- **Choose disc:** A on Xenogears opens Choose disc with **Disc 1** highlighted the first time. D-pad down › A starts
  Disc 2. B closes without starting anything.
- **Remembers:** close the game and press A on Xenogears again: Choose disc opens with **Disc 2** highlighted.
- **Game options › Choose disc** still works the same way.
- **Single-disc games** start straight away as before.
- **Not visible:** discs kept in folders of their own ("Xenogears (USA) (Disc 1)\…") and names like "Game - Disc 1"
  now group into one game. A merged game is new to the Library, so its art may need picking again.

### AY. Updates moved into Settings, and the Game Atlas row updates in two steps (#324)
- **Where:** Settings (cog) › **Updates**, just above About in the category rail. The separate Updates page is gone.
  The Device drawer's **Updates** row (View button) and the "Updates need your attention" toast open Settings ›
  Updates. A yellow dot sits on Updates in the rail while something waits.
- **Header:** under "Game Atlas, Windows and drivers. Nothing installs or restarts unless you choose it." an accent
  line says "Checking…", then "1 update waiting · checked 3:10 PM" or "Everything is up to date · checked 3:10 PM".
  **X** checks again. **B** goes back to the categories.
- **Sections:** Game Atlas, Windows Update, Drivers (the same Windows Update and driver rows as before).
- **Game Atlas row (test builds), always first, never a pop-up.** Once a newer test build is on GitHub:
  1. "Update to Game Atlas 0.27.x · 70 MB · Game Atlas restarts when it's done", with a yellow ↻. Press **A**.
  2. "Downloading Game Atlas 0.27.x", "18 of 70 MB · B leaves this page; it keeps going", a percent and a thin bar.
     The bottom bar's activity area shows the download too. Press **B** and come back: it's still going.
  3. "Restart to finish updating · Game Atlas closes and opens again on 0.27.x (about 10 s)". Press **A** (Restart now):
     Game Atlas closes and opens on the new build. Check the Device drawer shows the new version.
  4. If Windows refuses: "Couldn't install the update" with the reason in plain words, amber; **A** tries again.
- With nothing newer: "Game Atlas 0.27.x · Up to date · checked 3:10 PM" with a green ✓.
- Under it: **What's new in 0.27.x** (the new build's test steps on GitHub) while an update waits, else **What's new
  in 0.27**, which opens the notes in a sheet.

### AZ. Settings › About: a version card and short rows (#325)
- **Version card** at the top: the Game Atlas icon, "Game Atlas 0.27.x", "Test build · up to date" (or the update
  status), "Updates ›" on the right. Press **A** on it: Settings › Updates opens.
- Rows: **What's new in 0.27** (A opens the notes in a sheet), **Performance** (as before).
- **Credits:** Artwork from SteamGridDB; **Fonts** ("SIL Open Font License 1.1 · Bitcount, Atlas, Famicom"; A opens
  each font's copyright line and the licence).
- **The small print:** **Trademarks**, **Privacy** ("What Game Atlas sends, and what stays on this handheld") and
  **Beta terms** ("Agreed 11 Dec 2026", your own date). A on each opens the full text in a scrolling sheet over a
  dimmed page: Up/Down scroll, LB/RB scroll a page, **B** closes it.
- Nothing in the About list runs past two lines; the old Updates row and the long trademark paragraph are gone.

### BA. A test update that Windows refuses explains why in plain words (#326)
- **Not visible on a normal update:** only when Windows refuses a test build's certificate. The Game Atlas row then
  says "Couldn't install the update · The update's certificate isn't trusted on this device. Run
  Install-GameAtlas.ps1 once; after that, updates install here." instead of Windows' raw "0x80073CF0 … 0x800B0109"
  message. Builds from 0.27.751 on share one certificate, so updating between them shouldn't hit this.

### BB. Settings in seven categories, with section chips (#327)
- **Rail:** Settings (cog) shows seven categories: Accounts & profile, Library, Appearance, For You, Game improvements,
  System, Updates. About and Online services are gone as categories. **LB/RB** still switch categories; the yellow
  dot still sits on Updates while something waits.
- **Library** now holds Other platforms too (stores, sync, then Other platforms and Add launcher).
- **Appearance:** chips under the title read **Home screen · Artwork · Text & motion · Accessibility**. Press **RT**:
  focus jumps to the first row of Artwork (square artwork, missing artwork and the SteamGridDB key live here now) and its chip gets the accent outline.
  RT again: Text & motion (font style, reduce motion). **LT** goes back. At either end you hear a bump. Tapping a chip jumps there too. On the
  rail, RT goes straight into the page at the next section. On a keyboard, **Z/C** do the same as LT/RT.
- **Game improvements** holds Frame Generation too.
- **System:** Controls, Sounds, Notifications, Start-up and crash reports, **About Game Atlas** (Performance,
  SteamGridDB, Fonts, Trademarks, Privacy, Beta terms), and **Exit** is the last row.
- The About version card and "What's new" row from AZ are gone; What's new is under Updates.
- Shortcuts still land on the right row: Device drawer › Updates opens Settings › Updates; "Add your key" messages
  point to Settings › Appearance › Artwork.

### BC. Square artwork stays on after a restart (#328)
- Settings › Appearance › Artwork › **Square artwork on Home**. Close Game Atlas fully and open it again: Home opens
  with square tiles straight away, and Settings still shows the row on. Change another setting (e.g. a sound) and
  restart again: still square.
- **Not visible:** the app now logs which shape Home opened with, and a setting saved from an old copy can no longer
  turn square artwork off.

### BD. Xbox games don't vanish after a restart (#329)
- With Xbox (Game Pass) games installed, restart the handheld and open Game Atlas straight after boot: the Xbox games
  are still on Home and in Library. A game you uninstalled (its folder gone) disappears after the next sync.
- **Not visible:** when the Xbox scan misses a game whose folder is still there, the game is kept and the library
  syncs again a minute later.

### BE. No Xbox cover art in the logo spot (#330)
- Open an Xbox game's details on Home and start one: the title above the details and on the launch splash is the
  game's real logo or its name in text, never a small copy of the cover. Xbox games look up a proper logo once after
  this update.

### BF. Home layouts: Top Shelf, Footlights and Wall of Fame (#331)
- **Where:** Settings (cog) › Appearance › Home screen › **Home layout**, the first row. Three picture cards, each with
  a small drawing of the layout, its name and a radio dot. **◀ ▶** outlines a card (the hint says **A Switch**), **A**
  switches to it; tapping a card switches too. Press **B** twice to go back to Home and see it.
- **Footlights:** the game's logo (a little larger), chips and Your sessions sit at the top of Home; the game row runs
  along the bottom, just above the hint bar, on the smoke. ◀ ▶, A, X and Y work as before.
- **Wall of Fame:** Home becomes a poster grid, seven across, recently played first, then the rest A–Z. Above it a
  slim strip shows the focused game's name and "Last played yesterday · 64 h played". The backdrop is blurred and
  darker. D-pad moves around the grid and it scrolls; Up from the top row goes to the top bar; **B** jumps back to the
  first game; the mouse wheel scrolls the grid. Square artwork doesn't apply here: always posters.
- **Top Shelf** is today's Home and the default.
- Switching keeps the same game focused and fades over in a quarter of a second (at once with Reduce motion).
- **Restart:** pick Wall of Fame, close Game Atlas fully and reopen it: Home opens as the wall.

### BG. Footlights and Wall of Fame show the games (#333)
- **Fix for 0.27.760:** switching to Footlights or Wall of Fame left Home with no tiles and the details in the corner.
- Settings › Appearance › Home screen › Home layout › **Footlights** (◀ ▶, then A), then B twice: the details are at
  the top, the game row along the bottom. Then **Wall of Fame**: a poster grid with the strip above it. Then
  **Top Shelf**: Home as before. Each time the same game stays focused.
- Restart Game Atlas on Footlights and on Wall of Fame: Home opens in that layout with its tiles showing.
- **Not visible:** the change is also saved now; before, the failed switch could stop the setting being written.

### BH. A short description on Home, from Wikipedia (#332)
- On Home, focus a story game (Xenogears, The Witcher 3, Hollow Knight): under its details, up to two lines describe
  it, with **From Wikipedia** under them. The first time a game is focused it can take a second to appear.
- Focus a game Wikipedia has no article for, or one whose article is about something else: no description, nothing
  else moves.
- Y › Game options › Wrong game? › **Write your own description**, type a line, OK: Home shows yours, without
  "From Wikipedia". **Use Wikipedia's** brings the other back.
- Airplane mode, then focus a game never focused before: no description, no error; back online it appears.
- **Not visible:** descriptions are kept for 180 days, so each game is looked up once.

### BI. AI chip rules (#335, not visible)
- **Not visible:** the rules for when AI features may run (AI chip when idle; graphics chip only while idle and
  charging; never during a game) are in place for #336 and #337. Nothing uses them yet.

### BJ. Info ticker on Home (#334)
- On Home with nothing downloading, look at the bottom-left: a card with an icon tile, for example
  **Internal drive: 212 GB free of 1 TB** with a bar under it and your other drives on the second line.
- Keep pressing the D-pad now and then and wait: every 10 s it cross-fades to the next card (storage → updates
  waiting → play time today → battery time left → release reminders), only the cards with something to say. Dots
  at the right show which card you're on.
- Leave the controller alone for a minute: it stops changing. Press anything and it starts again.
- Start a download or update: the bottom-left switches to it at once; when it ends the ticker comes back.
- Unplug the charger after playing on battery at least three times: **About 2 h 10 m left** appears. Plug it in:
  that card goes.
- If the internal drive has under 10 GB free, an amber **Internal drive is almost full · 8 GB free** card stays
  until there's room again.
- Settings › Appearance › Home screen › **Info ticker**: Off hides it; the **Ticker: …** rows hide single cards.
- Settings › Text & motion › Reduce motion On: the ticker no longer changes by itself, only when you move along
  the row on Home.
- Tap the ticker on the touch screen: storage opens Library, updates open Settings › Updates, play time, battery
  and releases open Analytics.

### BK. Footlights and Wall of Fame appear (#338)
- **Fix for 0.27.762:** the new layouts still didn't appear. The layout is switched while Settings covers Home, and
  Home now lays itself out again when it comes back.
- Settings › Appearance › Home screen › Home layout › **Footlights** (◀ ▶, then A), B twice: details at the top,
  the games along the bottom. Then **Wall of Fame**: a poster grid, recently played first, with the focused game's
  name and play time above it. Then **Top Shelf** again.
- **Not visible:** each switch now writes "Home layout" lines to log.txt in the app's LocalState folder; if it still
  doesn't change, that file says why.

### BL. Add a game from any program (#339)
- Library › **Installed** (LT/RT to the pill), go to the end of the grid: a dashed **Add a game** tile. A opens it.
- Step 1 of 3: **Browse for a program**, open the folders with A, pick a game's .exe (a port or a standalone game).
  It goes straight to step 2 with the name filled in (from the program, or its file name tidied).
- Step 2: A on **Name** or **Launch options** opens the keyboard; **Start in** picks a folder (X puts back the
  program's folder). The note under it says Game Atlas only starts programs you already have. Y: next.
- Step 3: **Choose from SteamGridDB** (with a key) or **Title tile**, then **Add [name]**. With SteamGridDB the
  artwork picker opens for it. B goes back a step at any time; nothing is saved until Add.
- It shows on Home and in Library › Installed with **▣** in the corner (hidden with Store icons on tiles Off on
  Home). A starts it with its launch options; play, quit, and Your sessions shows the session.
- Pick a program that's already a game (a Steam game's .exe, or one added before): **Already in your library**,
  Go to it opens its Game options.
- X on it › **Edit details**: same fields, then Save. **Remove from Game Atlas**: asks, then it leaves; the program
  and its files stay.
- Rename or move the .exe in Explorer, then Library › Sync: the tile is dimmed with an amber !; A says **Program
  not found**, **Find it** lets you pick it again.
- Restart the device: the added game is still there.
- **Not in this build:** "Show programs from the Start menu" in step 1.

### BM. Widget fits Game Bar's narrowest compact width (#341)
- Start a game, Win+G (or the Xbox button) for Game Bar in compact mode, select Game Atlas. The card is tighter: 16 px
  edges and 8 px between rows.
- LT/RT through Lossless Scaling and Image: both tab names fit on one line, no "…", and each tab fits without
  scrolling in its usual state. If a tab is taller, the D-pad keeps the focused row fully in view.
- Image tab with sharpening on while Lossless Scaling uses FSR or LS1: the amber note now reads **Lossless Scaling
  (FSR) is also sharpening this game.**

### BN. AMDNR tab in the widget, without any download (#340)
Experimental. Only on a Z1 Extreme, Z2 Extreme, 780M, 880M or 890M; an Intel or base-Z1 device shows no AMDNR tab.
- Start a game, open Game Atlas in Game Bar, RT until **AMDNR** (the tab after Image). At the top: **AMDNR
  (third-party)** with "AMDNR by 3zwr1 · Experimental", then the amber note "Unofficial mod, not made by AMD or Game
  Atlas…". A game with anti-cheat adds a second amber line: "This game uses anti-cheat. AMDNR may get you banned."
- Adrenalin older than 26.9.1: the Device row says **Needs a driver update** and nothing else is offered.
- No launcher saved yet: **AMDNR Launcher: Not on this device** and **Get AMDNR Launcher**. A on it opens the official
  release page on the desktop (Game Atlas downloads nothing). Save AMDNR-Launcher.exe in Downloads.
- Open Game Bar again: the row shows the launcher's version and **Open AMDNR Launcher**. A opens it on the desktop,
  not as administrator.
- Quit the game, install AMDNR into it with the launcher, start the game again: **In <game>** shows AMDNR's version (or
  Installed), and a **While playing** group appears.
- **Toggle Neural Rendering**, then close Game Bar: AMDNR toggles (Home key). **Open AMDNR menu**, then close Game
  Bar: the menu opens (Insert); the D-pad moves in it, A selects, B closes it. Note the game also sees those presses.
- **Not visible:** the widget log (GameAtlas data folder, broker log) has an "AMDNR:" line with the chip, driver and
  what was found.

### BO. Wikipedia descriptions show on Home (#342, reported on 0.27.772.0)
- Home: move through several of your games, pausing a moment on each the first time. Most now show one or two lines
  with **From Wikipedia** under them. Games whose article has no story section show what the game is ("… is a 2020
  roguelike action game developed by …").
- A game whose store title differs from its article (a "Remastered" title, or one with ™ or ®) can now show one too.
- Games that showed nothing before are looked up again once.
- The main cause: Home had no room for it, even at 1920×1080, so it was always hidden. Now Home makes room: the
  seven-session bars are left out first, then the gaps under the logo tighten, then the logo gets smaller, then the description drops to one line
  ending in "…", and only then does it hide. Expect the bars under "Last session" to be missing when a description
  shows.
- **Not visible:** when it has to hide, log.txt gets a "Synopsis: hidden: no room" line with the sizes.

### BP. Non-Steam games from Steam show as games (#343)
- **Set up:** in Steam (desktop mode), use **Games › Add a Non-Steam Game to My Library** to add a game you have that
  isn't on a store (a PC port, say) and an app such as a browser. Optional: in Steam, set a custom cover for the game.
  Then open Game Atlas and wait for the library to sync (or Settings › Library › Sync).
- **Check Home and Library:** the game shows on Home and in Library › Installed with the **Steam** icon in the
  corner. If you set a cover in Steam, it uses that; otherwise SteamGridDB's art, or its title on colour.
- **Check Apps:** the browser is in the **Apps** tab, not on Home.
- **Check play:** **A** on the game starts it through Steam: your Steam controller layout for it works, and the Steam
  overlay opens. Quit: you're back in Game Atlas, and Your sessions shows the session.
- **Check Game options:** **X** shows "Added in Steam" under Play, **Launch directly** (Off), Change artwork and Move to
  Apps. No Uninstall or Update rows. Turn Launch directly **On** and play again: the game starts without Steam (no
  Steam overlay).
- **Check no doubles:** a Steam game you also added as a shortcut (or a game added with Add a game) shows once.
- **Check removal:** remove the shortcut in Steam and sync again: it leaves Home and the Library.
- **Check a moved program:** move the game's folder, then sync: the tile stays, dimmed with an amber **!**; **A** says
  "Program not found".

### BQ. Wall of Fame uses square artwork (reported on 0.27.768.0)
- Settings › Appearance: turn **Square artwork on Home** on, and pick **Wall of Fame** as the Home layout.
- **Check:** the wall's tiles are square, with the focus glow fitting (BR says how big). Turn square artwork off: the
  wall goes back to 2:3 posters, seven to a row, at once.

### BR. Wall of Fame: larger square tiles that fill the screen (#347, reported on 0.27.777.0)
- Settings › Appearance: **Square artwork on Home** on, Home layout **Wall of Fame**. Go back to Home.
- **Check:** the square tiles are clearly bigger than before: five or six to a row, and the rows fill the screen down
  to the hint bar (about one and a third rows show, the next row peeking in). Move down: the wall scrolls a row at a
  time and the focused tile is never cut off.
- Try it at the device's lower resolution too (Windows display settings): still no empty band under the tiles.
- Square artwork off: 2:3 posters, seven to a row, as before.

### BS. Beta Terms mention Clean up and Windows settings (#346)
- Settings › About › Beta Terms: the version reads **beta-1.1**, updated 20 December 2026. Section 3 has a new
  paragraph: Clean up removes only the kinds of files it lists, never your saves, screenshots or personal files, and
  Windows settings open their Windows Settings page or change only after you say OK.
- **Not visible:** you are not asked to agree again; the first-run consent screen's "Works with your other apps" card
  has the same sentence, which only new installs see.

### BT. Clean up & get ready to play (#344, #345)
- For You (LT/RT to **Your handheld**): the hint bar shows **Y Clean up & get ready**. Press **Y**.
- **Check the page:** "Clean up & get ready to play" with "For You › Your handheld" above it. At the top, your C:
  drive: a bar with used space in grey, the part Clean up would free in purple, then free space, and "N GB used of
  N GB · N GB free · Found N that's safe to remove". It says "Measuring…" for a few seconds first.
- **Free up space rows:** Leftovers from uninstalled games, Old temporary files, Crash dumps (ticked at first), Shader
  caches and Game Atlas artwork cache (not ticked; each says what happens: games may stutter while they rebuild
  them / downloads again when needed). Each shows its size. On Leftovers, the help under the list names the folders.
  **A** ticks and unticks; the purple part of the bar and the total follow.
- **Clean up:** focus **Hold A to clean up N** and hold A: a ring fills for a second; let go early and nothing
  happens. When it's full: "Cleaning up…", then a toast "Freed N" (or how many items in use were kept), and the page
  measures again: the bar and free space go up. Check a game you play still starts, and your saves and screenshots
  are still there.
- **Get ready to play rows**, each with a coloured dot (green fine, amber worth a look, grey for information):
  Windows power mode (plugged in and on battery), Game Mode, Apps running in the background, Apps that start with
  Windows, Graphics driver (with its version), Storage Sense. **A** on Power, Game Mode, Startup apps and Storage
  Sense opens that Windows Settings page; nothing is changed by Game Atlas. **A** on Graphics driver opens your
  device maker's app (Armoury Crate, Legion Space or MSI Center M); without it, Windows Update's optional updates.
- **Close before games:** **A** on "Apps running in the background" turns it **On**; a "Close before games" list of
  the apps using the most memory appears. Tick one you can close safely (a browser, say). Start any game from Home
  while that app is open: a dialog asks "Close apps before playing?" naming it. **Keep open** leaves it; **Close**
  asks it to close the way its own close button would (it can ask you to save). Windows' own processes, drivers and
  Game Atlas are never in the list.
- **Y** measures again; **B** goes back to Your handheld.
- **Not visible:** log.txt gets "Clean up" lines with every file kind's count and size, and each item removed or kept.

### BU. Home shows each fact once (#349)
- Home: move through your games. Under the logo, one line: the **genre** (with a tag icon, for example "Action
  role-playing"), then "**14 h played**" (or "45 min played"), then the store's logo. There's no "Yesterday" chip any more.
- The genre comes from Wikipedia's Wikidata, looked up once per game in the background. Games looked up before this
  build are looked up once more, so the genre can appear a moment after you first stop on a game. Games with no
  Wikipedia article show no genre.
- **Your sessions** for a game you've only played in its store: "Last played yesterday", with no store logo after it and
  no hours line under it. For a game you've played from Game Atlas: "Last session: …", then "6 sessions · usually about
  50 min", without an hours total.
- Wall of Fame's strip: the game's name, then "Action role-playing · 14 h played" and the store's logo.
- Other platforms games: genre · play time · the platform as text, never a logo.

### BV. Home layout: Stage Left (#348)
- Settings › Appearance › Home screen: the fourth card, **Stage Left** (its picture shows details on the left and a
  grid on the right). Pick it and go back to Home.
- **Check:** the left 2/5 shows the focused game's logo (or its name), the facts line, Your sessions, the Wikipedia
  line, and **Play** and **Options** buttons. The right 3/5 is a grid of your games: 4 posters per row (3 with Square
  artwork on Home), the next row peeking in at the bottom.
- Move through the grid with the D-pad: the left side changes to the focused game. **A** plays, **X** opens Game
  options, **Y** searches, **B** jumps back to the first game, **Up** from the top row goes to the top bar. Move down:
  the grid scrolls only as far as it needs to.
- Turn Square artwork on Home on or off: the grid changes at once and keeps the focused game.
- Switch back to another layout: it keeps the focused game.

### BW. Home: no lines where the page meets the bars (#351)
- Settings › Appearance › Home screen: pick **Wall of Fame**, go back to Home and press Down a few times so the grid
  scrolls. **Check:** tiles fade out softly under the top strip and above the button hints, with no hard edge cutting
  them. The focused tile always stops clear of the fades, so it's never half-faded.
- Do the same in **Stage Left**: the grid on the right fades at the top and bottom the same way.
- Top Shelf and Footlights: look along the top bar and the bottom hints. There should be no thin line or band where
  the page meets them.
- **Not visible:** the wall's scroller moved into the shared soft-edge wrapper the Home row already used.

### BX. Tile spacing (#350)
- Settings › Appearance › Home screen › **Tile spacing**: Roomy (40 px, as before), Cozy (24), Snug (16), Tight (8).
  Press ▶ from Roomy to Tight. Each step applies at once.
- Go back to Home: the row's tiles sit closer. In **Wall of Fame** and **Stage Left** the tiles are closer and bigger,
  with the same number per row. On Tight, move along: the focused tile has its white outline and glow, sits on top of
  its neighbours and doesn't cover them; its glow is smaller.
- Check **Library** and **Apps** too: closer and bigger tiles, the same columns, the focused game or app still focused.
- Restart Game Atlas: the setting is kept. Set it back to Roomy: everything is as in the last build.

### BY. Home's bottom-left on one line (#352)
- On Home, watch the bottom-left as the info ticker cycles. **Check:** each card is **one line**, level with the button
  hints, with space above and below: a small icon, the title, a short bar for storage, the value and the dots. For
  example "Internal SSD ▬ 212 GB free of 1 TB ••••".
- If a value doesn't fit, it loses "of 1 TB" first, and only then ends in "…". The title is never cut.
- Start a game install or update: "Installing [game] ▬ 42% · 12 min left" on one line, with the game's small icon. With
  two at once, "+1" sits at the end of the line (the second game's icon no longer peeks out behind).
- A low-storage warning is amber (icon and title) on the same one line.
- **Not in this build:** the "Ⓐ Manage" action on problem cards. A on Home plays the game and the ticker can't take
  controller focus, so a button prompt there would be wrong. Tap the card to open it, as before.

### BZ. One badge per tile, and an accent focus glow (#354)
- Find an Other platforms game with 2 discs, on Home and in the Library. **Check:** one pill bottom-left reads
  "PS2 · ◎ 2". Nothing in the top-right corner except the store icon (when Settings › Appearance › Store icons on tiles
  is on). A one-disc game shows just "PS2". Game options still says "2 discs" and has Choose disc.
- Move focus onto a bright cover (a white or yellow one). **Check:** a white 4 px outline and a tight purple glow, with
  the art's edges sharp. No wide white bloom, and the tiles beside it aren't washed out.
- Set Tile spacing to Tight: the glow gets smaller still.

### CA. Top bar: matching icons, a count on the avatar, readable status (#355)
- On Home, focus a game with bright art. **Check:** the settings gear is a plain white icon like Wi-Fi and the battery;
  it gets its round fill only when you press Up and land on it.
- Battery and time are bigger (22 px), bold and white with a soft shadow, easy to read at arm's length. A soft dark
  fade sits behind the top bar, with no line or band where it ends.
- When Game Atlas, Windows or a driver has an update waiting (or a restart is needed), the avatar shows a **number**
  in place of the old lone dot. Press Up, move to the avatar and press A: it opens Settings › Updates and the number
  goes. With nothing waiting, A on the avatar opens your profile as before.
- **Not visible:** Narrator reads the avatar as "[name], 2 unread notifications".

### CB. Stage Left: details on the left third, 5 posters across (#348, updated)
- Settings › Appearance › Home screen › **Stage Left** (its picture now shows five posters across). Go back to Home.
- **Check:** the game's details take the left **third** of the screen (about 640 px), and the grid takes the right
  two-thirds with **5 posters per row**, or **4** with Square artwork on Home.
- The logo is no bigger than about 520 × 200 px. The Wikipedia line can run to three lines; Play and Options stay below it.
- A game without a logo shows its name, wrapping to two lines, then "…".
- Settings › Appearance › Text size 150 %: the details side stays readable (at least 600 px wide), and the grid takes the rest.

### CC. Stage Left: no edge under the top bar (#351)
- Settings › Appearance › Home screen › **Stage Left**, then back to Home. **Check:** right under the top bar, above the
  grid, there's no line or step in darkness: the whole screen is evenly dimmed (a little less than Wall of Fame), from
  the very top to the button hints. The grid has no dark box of its own any more.
- Wall of Fame: the same, no line under the top bar.

### CD. Game descriptions from Steam and IGDB (#356)
- Focus a Steam game on Home. **Check:** the short description under the title is the one from its Steam store page,
  with **From Steam** under it (it used to be Wikipedia's). Games you'd already seen are looked up again once, so the
  first time each is focused it can take a second to change.
- Focus an Epic, GOG or Xbox game. **Check:** a description with **Data from IGDB** under it, or, where IGDB has
  none, **From Wikipedia** as before. *Until the metadata service is set up (see the owner steps in
  services/metadata/README.md), this build has no service address: these games show Wikipedia's text, as before.*
- Focus a game from Other platforms (PS1, SNES…). **Check:** Wikipedia's description, as before (IGDB isn't asked).
- Wrong game? › Description: **Write your own description**, then back to Home: your words, no credit line. Open it
  again: the second row is now **Use the found description**; A brings back the Steam/IGDB/Wikipedia text.
- Settings › System › About: a new row **Game data from IGDB** (igdb.com) under "Artwork from SteamGridDB".
- **Not visible:** the IGDB keys stay on the service; the app only knows the service's public address and never
  contacts IGDB or Twitch. The genre on Home's facts line comes from IGDB when the service answers.

### CE. Home description: loading, empty and two whole lines (#357)
- Focus a game Home hasn't described yet (or one you haven't focused since this install). **Check:** under Your
  sessions, two grey bars hold the space for a moment, then the text fades in without anything below it jumping.
- **Check the text:** 22 px, at most two lines (three in Stage Left), whole sentences only: never cut mid-sentence and
  never "…". The source is directly under it, 16 px, light grey: **From Steam**, **Data from IGDB** or **From Wikipedia**.
- Focus a game with no description anywhere. **Check:** nothing under Your sessions, no gap, no "No description yet".
- Focus a non-Steam shortcut (#343) once the metadata service is set up: its genre appears on the facts line.
- **Not visible:** offline, Home shows the saved text or nothing, and tries again later.

### CF. About this game (#358)
- On Home, press **X** on a game for Game options, then **About this game** (Library section; its second line shows
  genre · year · developer when known). **Check:** a sheet opens at once: the game's title, the whole description in
  big text, then genre · release year · developer (missing ones left out), then the source (**Data from IGDB**,
  **From Steam** or **From Wikipedia**).
- **Check scrolling:** on a long description, push the **right stick** down: the text scrolls smoothly; Up/Down on the
  D-pad and LB/RB scroll too.
- A game with no description: **No description yet** in grey. A game not looked up yet: the text fades in after a moment.
- **B** closes the sheet and you're back in Game options; B again closes them.
- Year and developer come from IGDB, so they show once the metadata service is set up.

### CG. Wall of Fame and Library: deeper soft edges (#359)
- Settings › Appearance › Home screen › **Wall of Fame**, then on Home move **down two rows**. **Check:** the tiles at
  the top melt away over about 120 px, the same as at the bottom, with no hard edge or line under the top bar.
- Go back **up to the first row**. **Check:** the fade goes away (150 ms) and the first row is fully bright.
- **Check focus:** while moving around the wall, the focused tile and its glow are never inside a fade.
- Library: the same, 120 px soft edges while there's more to scroll.

### CH. Stage Left: soft edges on the grid, the same everywhere (#360)
- Settings › Appearance › Home screen › **Stage Left**, then on Home move **down two rows** in the grid. **Check:** the
  tiles at the top melt away over about 160 px, right up to the top bar, on a smooth curve (no visible start or end);
  the bottom too, with no dark band. The game's details on the left are never dimmed.
- Back to the **first row**: the fade goes away and the first row is fully bright, where it was before.
- **Check focus:** the focused tile and its glow are never inside a fade.
- Wall of Fame, the Library and For You use the same fade now (160 px, eased).

### CI. Artwork with the AI chip (#336)
- Settings › Appearance › Artwork: three new rows: **Smart square crops**, **Logo cut-outs**, **Sharpen small
  covers**, each On, with the level under it: **Uses the AI chip**, or **Not available on this device: uses the
  normal artwork**. *Write down which one the Ally X shows: that's the device check #335 needs.*
- If it says Uses the AI chip: turn on Square artwork on Home for a game without square art (a poster). **Check:**
  after a moment the crop moves to show the character's face, not just the top of the poster. Next time it's
  already there.
- A game with no logo (some Xbox games): Home shows a cut-out title only if it's clearly lettering, otherwise the
  name in text, never the cover.
- A small cover (Other platforms, older games): it looks sharper on its tile after the first time.
- A cover you picked yourself (Change artwork) is never changed. Nothing runs while a game is in front.

### CJ. Auto SR row (#337)
- On the **ROG Xbox Ally X** only: Game options (X on a game) › Game improvements has **Auto SR (Windows)**; A opens
  Windows Settings › Display › Graphics, where Auto SR is set per game. Settings › Game improvements has the same row.
- On other handhelds: no such row.
- **Not visible:** Game Atlas changes nothing in Auto SR itself (Windows has no way for apps to). Findings in
  docs/ai.md.

### CK. Huge Steam games start installing (#363, reported on 0.27.777.0)
- Pick an uninstalled Steam game of 100 GB or more, Game options (X) › Install, choose a drive, A. **Check:** after
  "Starting the download…" (it can take up to a few minutes for a huge game) the screen closes and the game's tile
  shows it installing, with progress in the bottom bar. Before, it gave up after 30 s and said Steam didn't start it.
- **Not visible:** Game Atlas now waits 30 s plus 15 s for every 20 GB (at most 3 min) before it decides Steam
  didn't take the install.

### CL. PlayStation controllers work (#361)
- Connect a **DualSense** (or DualShock 4) by USB, with nothing else running (no DS4Windows, no Steam Input in front).
  **Check:** the d-pad, left stick, Cross, Circle, Square, Triangle, L1/R1, L2/R2 and Create all work on Home,
  Library, a game's Details, Settings and dialogs. Circle always goes back. Options does nothing, like ☰ on Xbox.
- Unplug it, then pair it over **Bluetooth** and do the same walk. If a button does the wrong thing on one of the two,
  please send log.txt: it has a "Controller:" line with the controller's buttons, switches and axes.
- Settings › Controls › **Controllers** lists what's connected, e.g. "DualSense Wireless Controller (PlayStation)".
  Plug or unplug one with that page open: the line changes without a restart.
- With the handheld's own controls and the DualSense both on, either one drives Game Atlas.
- With DS4Windows or Steam Input running: each press counts once.
- **Not visible:** unknown controllers (8BitDo in its own mode, generic pads) show "not supported yet" and their
  vendor and product IDs go to log.txt. A Switch Pro Controller is read through a layout not yet checked on a device.

### CM. Button prompts follow the controller (#362)
- Press a button on the DualSense. **Check:** every prompt (bottom bar, Home's Play and Options, the L1/R1 by the
  page tabs, dialogs like Uninstall and Install, the About sheet) shows the PlayStation shapes drawn in colour on a
  dark button with a light ring, and L1, R1, L2, R2, Create instead of LB, RB, LT, RT, View.
- Press a button on the handheld's own controls. **Check:** the prompts switch back to the Xbox letters straight away.
- Type a key: keycaps, as before. Press the DualSense again: PlayStation shapes.
- **Not visible:** a screen reader says "Cross", "Circle", "L1", "Create" while the PlayStation set is shown.

### CN. DualSense in the Game Bar widget (#365, reported on 0.27.800.0)
- With a DualSense connected (no DS4Windows or Steam Input), start a game, open Game Bar (the handheld's Xbox button or
  Win+G) and put focus on the Game Atlas widget. **Check:** on the DualSense, the d-pad and left stick move between
  rows, Left/Right change a value, Cross presses a row (and held on Frame generation in an anti-cheat game), Square
  saves, Triangle undoes, and L2/R2 switch between the widget's tabs.
- **Not visible / limits:** Game Bar's own controls (opening and closing it, B to close, moving between widgets, LB/RB)
  are Game Bar's and still answer only Xbox-class controllers; Windows gives a widget no way to change them. The
  widget log (widget.log) says "Controller: DualSense Wireless Controller (PlayStation)" and "Pad … on …" for each press.

## Earlier in 0.26

### AE. Game Bar widget tabs: Lossless Scaling and Image (#304)
- **Check:** start a borderless game, press the Xbox button and open the Game Atlas widget. At the top is a tab row:
  **LT · Lossless Scaling | Image · RT**, the active tab a white pill. Focus starts on Frame generation as before.
- **Check LT/RT:** press **RT**: the Image tab opens, focus on its first row. Press **LT**: back to Lossless Scaling,
  focus on Frame generation. LB and RB still switch Game Bar's widgets.
- **Check the tab row:** press Up from the first row to reach the tab row; **Left/Right** there switch tabs and focus
  stays on the row; Up again leaves the widget to Game Bar's header. Tap a tab with a finger: it opens.
- **Check it remembers:** leave it on Image, close Game Bar and open the widget again: it opens on Image.
- **Check X/Y:** on Image, X and Y do nothing (Save profile and undo belong to Lossless Scaling).
- **On an Intel handheld (MSI Claw):** no tab row; the widget works as before.

### AF. Image tab: Saturation and Radeon Image Sharpening (#305)
- **Check:** on the Image tab: "Every game and the desktop · changes apply straight away", then **Colour ›
  Saturation 100%**, **Sharpening › Image sharpening** and **Sharpening strength**, and **Reset to driver defaults**.
- **Check saturation:** Right on Saturation a few times (5% a press): colours get stronger in the game straight away.
  Close the game: the desktop keeps the new saturation.
- **Check sharpening:** A on Image sharpening turns it On (edges sharpen, also in a borderless game: Sharpen Desktop is
  turned on with it). Sharpening strength is dimmed while sharpening is off and changes it with Left/Right.
- **Check the note:** in Lossless Scaling, set Scaling type to **FSR** or **LS1**, go to Image and turn on Image
  sharpening: an amber note says "Lossless Scaling is also sharpening <game> (FSR)…". It goes when either is off.
- **Check reset:** Reset to driver defaults: Saturation back to 100%, Image sharpening off ("Driver defaults restored").
- **Check AMD Software:** change saturation in AMD Software, then open the widget: Image shows the new value.
- **Not visible:** the values are read from and written to AMD's driver by Game Atlas's background helper (ADLX);
  broker.log lists what the driver supports ("Image: saturation …, sharpening …") and every change.

## Fixes in this build (reported on 0.25.674.0)

### V. Steam installs don't stay on Preparing (#296)
- **Check:** in the Library, press Install on a Steam game that isn't installed, pick a drive, press **A**. Within about
  a minute the bottom bar shows a percentage and sizes for it. Steam's window never appears.
- **Check with Steam closed:** exit Steam (Steam › Exit), then install the same way. Steam starts hidden, the dialog
  waits ("Starting the download…") and then closes, and the download shows in the bottom bar.
- **Check when Steam only queues it:** if nothing downloads for 2 minutes, the bottom bar says "Waiting for Steam to
  start · hold View" instead of an endless "Preparing…", and a toast says "Steam hasn't started the download".
  **Hold View**: Steam's Downloads page opens, where the download can be started. Steam never opens by itself.
- **Not visible:** a download folder left from an earlier try no longer counts as "started", and the log now notes
  what Steam did with the install every 30 s ("Install: … not moving yet (StateFlags …)"). If it still sticks, send
  the log (Settings › About).

### W. No crash notice after restarting the device (#297)
- **Check:** with Game Atlas open, restart the Ally X (Start › Power › Restart). When Game Atlas opens again there is
  no "Game Atlas closed unexpectedly last time" notice. Do the same with Shut down and power on.
- **Not visible:** a session Windows ended by shutting down or restarting is no longer counted as a crash; a real crash
  before a restart is still offered as a report.

### AC. Square artwork on Home stays on after a restart (#302)
- **Check:** Settings › Appearance › Square artwork on Home: press **A** and wait until Home switches to square tiles
  ("Square artwork is on"). Restart the Ally X and open Game Atlas: Home opens with square tiles, and the bottom bar
  shows no "Getting square artwork". Close Game Atlas (Device drawer › Close) and open it again: still square.
- **Check off:** turn it off (Home goes back to posters at once), restart: Home opens with posters.
- **Not visible:** the choice is now also kept in a small file of its own (`once\square-tiles.choice`) the moment it
  changes; if settings.json comes back without it, Game Atlas puts it back. log.txt says "Square artwork: Loaded: …"
  at every start, and "The settings file had lost the choice" when it had to put it back: send the log if it resets.

### AD. The smoke on Home drifts again (#303)
- **Check:** plug in the Ally X, open Home with Reduce motion off and Settings › Appearance › Bottom shadow on Smoke.
  The smoke just above the button prompts drifts slowly to the left (one loop every 40 s).
- **Check after a game:** launch a game, quit it: back on Home the smoke drifts again. Same after opening and closing
  Settings, opening and closing a drawer, and after sleep (press power, wait, wake it).
- **Check the charger:** unplug: the smoke stops within a second. Plug in again: it drifts again without leaving Home.
- **Still on purpose:** on battery, with Reduce motion, with Windows energy saver on or Windows animation effects off,
  and after 90 s with no input (any button starts it again).
- **Not visible:** a paused drift is now started afresh where it stopped instead of resumed (the resume could leave it
  stuck after sleep or a game), and coming back to Game Atlas ends the idle pause. log.txt says "Smoke: Drifting" or
  "Smoke: Still: <why>" each time it starts or stops: send it if the smoke doesn't move.

### AB. The Game Bar widget is never blank (#301)
- **Check:** start a game, press the Xbox button for Game Bar and open the Game Atlas widget. It shows the game with
  Frame generation (or "Starting Game Atlas…" for a moment first). Close Game Bar, open Game Atlas itself, then open
  the widget again: it still shows its content. Restart the device and repeat once.
- **If it is still blank:** send `widget.log` and `broker.log` from
  `%LOCALAPPDATA%\Packages\mshroom.GameAtlas_*\LocalState`: the widget now logs each Game Bar activation and any
  drawing error.
- **Not visible:** a Game Bar activation that arrives when the widget's process is already running now makes the widget
  (before, the panel stayed empty); a connected helper answers at once; a drawing error shows "Game Atlas couldn't
  show this" with Try again instead of nothing.

### AA. No crash notice after a restart, for real this time (#300)
- **Check:** with Game Atlas open on Home, restart the Ally X (Start › Power › Restart). When Game Atlas opens again
  there is no "closed unexpectedly" / crash report prompt. Repeat once with a toast on screen (for example right
  after a library sync finishes) and once with Shut down and power on.
- **Not visible:** errors written in the minutes before a restart or shutdown are left out of crash reports even when
  the app closed cleanly (Windows closes it at a restart). A toast that can't play because the desktop isn't available
  (shutting down, locked, asleep) is noted in log.txt instead of being reported as a crash (Sentry MIRANA-8).

### Y. Uninstall never closes the store (#298)
- **Check:** with Steam open, choose a small installed Steam game › X (Game options) › Uninstall. The dialog has Cancel,
  Uninstall and the store's dialog button, and says nothing about closing or restarting the store. Hold A on Uninstall.
- **Look for:** the bottom bar shows "Removing files", never "Closing the store". Steam stays open the whole time,
  and the game shows as not installed in Steam and in Game Atlas.

### Z. Hold to uninstall works with the keyboard and the mouse (#299)
- **Check (keyboard):** open the uninstall dialog, press → to Uninstall and hold Enter. The hint reads "Hold Enter to
  uninstall", and the fill runs all the way across, then the game is removed. Let go early: the fill resets.
- **Check (mouse):** open the dialog again and press and hold the left mouse button on Uninstall. The fill runs to the
  end. Let go early: it resets. Esc, or a click on the dimmed page, closes the dialog.

### X. Store listing screenshots (not visible in the app)

Nothing changes on the device. The CI screenshots (the GameAtlas-screenshots artifact) now include `store-01` to
`store-08`: 1920x1080 shots for the Microsoft Store listing, without the two test tiles and with controller buttons
in the hints. The other CI screenshots open Game options, Search and the other X and Y screens again (since 0.25
those keys are F and /). The demo's last-session line now matches its last-played chip.

## New in 0.25: keyboard and mouse, dialogs over a dimmed page, and fixes for 0.24

### P. The Beta Terms stay agreed after a restart (#289, reported on 0.24)
- **Check:** if the terms screen shows after installing, agree (A). Restart the Ally X (Start › Power › Restart),
  then open Game Atlas: it goes straight to Home. Close Game Atlas and open it again: Home again.
- **Check not agreeing:** this only shows on a PC that never agreed. There, press **B** on the terms screen (Game
  Atlas closes), open it again: the terms screen shows again.
- **Not visible:** agreeing now also writes a small marker beside the settings file, and the settings file keeps a
  last good copy (settings.json.bak). If the settings file is ever lost or unreadable, the agreement and every other
  choice come back from them. The log (Settings › About › log) says where the agreement was found at start
  ("Terms: Loaded: agreed to beta-1.0 …").

### Q. Installing a Steam game never brings up Steam's window (#291, reported on 0.24)
- **Check:** in the Library, pick a Steam game that isn't installed, press **A** (Install), pick a drive, press
  **A**. Steam's window never appears. Within about 30 seconds the dialog closes and the bottom bar shows the
  download.
- **Check the microSD:** do the same and pick the microSD: the game downloads there (Steam › Storage shows it there).
- **Check when Steam doesn't take it** (hard to force; most likely with Steam just started): after up to a minute the
  dialog shows "Steam didn't start the download. Nothing was installed." with **Ⓐ Try again**, **Ⓧ Open in Steam**
  and **Ⓑ Close**. A tries again; only X opens Steam's own window.
- **Not visible:** it now waits 30 s for Steam (it was 10 s), writes the install request once more, and never opens
  Steam's install window by itself.

### R. Dialogs over a dimmed page with a soft shadow (#290)
- **Check:** press Install on a Steam game that isn't installed: the dialog sits over a darker Home (the bottom bar
  too) with a soft shadow under it. The darkening fades in quickly; closing it (B) fades it out.
- **Check the uninstall dialog:** Game options › Uninstall: the same dim and shadow.
- **Check tapping outside:** tap the dimmed area (touch screen): the dialog closes, as B does.
- **Check Reduce motion:** with Settings › Accessibility › Reduce motion on, the dim appears and goes at once.

### S. Menu (☰) does nothing any more; Reset to store art is a button (#294)
- **Check:** press **☰ Menu** on Home, Library, Apps, Settings, Updates and Change artwork: nothing happens. No
  screen shows a ☰ hint.
- **Check Reset:** Game options › Change artwork for a game whose art you changed: after the style chips (All styles
  … Animated) there is a **↺ Reset to store art** chip. Press **Up** to reach the chips, move **Right** to it and
  press **A**: the art goes back to the store's and the chip disappears. For a game with no changes the chip isn't
  there.

### T. Keyboard and mouse (#292)
- **Check the keys** (plug in a keyboard): **Q** / **E** switch sections, arrows or **W A S D** move, **Enter** or
  **Space** select, **Esc** or **Backspace** go back, **F** on a game opens Game options, **Ctrl+F** or **/** opens
  Search, **Z** / **C** switch the Library views, **`** (backquote) opens the Device drawer, **Ctrl+,** opens
  Settings, **Page Up** / **Page Down** scroll Settings and long lists. **X**, **Y** and **Tab** do nothing.
- **Check Search:** open Search (Ctrl+F) and type "fez": it types fez (F doesn't open Game options). Backspace deletes.
- **Check the mouse:** move the mouse over a tile on Home or in the Library: the focus moves to it. Left-click the
  focused tile: it plays. Right-click a tile: Game options for that game. The mouse's back button goes back. The
  wheel moves along Home's row and scrolls lists. Settings rows take the focus when the mouse is over them; click to
  change them. Tabs, view pills and the cog can be clicked.
- **Check the focus doesn't jump:** leave the mouse still over the row and move with the arrow keys: the focus
  follows the keys, not the pointer.

### U. Hints follow the input: controller, or keyboard and mouse (#293)
- **Check:** on Home with the controller, the hints show the controller's buttons (Ⓨ Ⓧ Ⓐ). Press **Enter** on a
  keyboard: they fade to keycaps: **Ctrl+F** Search, **F** + right-click mouse Game options, **Enter** + left-click
  mouse Play. The LB/RB beside the sections read Q/E.
- **Check mouse and keyboard together:** type, then move the mouse: the hints don't change.
- **Check back to the controller:** press **A** or push a stick: controller buttons again. A resting stick never
  switches.
- **Check the cursor:** moving the mouse shows the cursor; pressing a key or the controller hides it.
- **Check the dialogs:** the install and uninstall dialogs show keycaps too while you use the keyboard.
- **Check at start:** start Game Atlas with no controller connected (a desktop PC): keycaps from the start.
- **Not visible:** screen readers read a hint as the action and the key ("Play, Enter or left click").

## Earlier in 0.24: posters on Home, square artwork as a setting

### N. Home tiles are posters by default (#287)
- **Check Home:** the row shows tall 2:3 posters (the same art as the Library), not squares. No poster sits inside a
  square on a blurred background.
- **Check the details still fit:** the logo, chips and Your sessions sit above the button prompts with room to
  spare. Then set Settings › Accessibility › Text size to 150% and look again: the posters get a little smaller and
  nothing runs into the prompts.
- **Not visible:** with the setting off, Game Atlas asks SteamGridDB for no square art at all.

### O. Square artwork on Home (#287)
- **Check the row:** Settings › Appearance › **Square artwork on Home**, Off, "Square tiles from SteamGridDB for
  installed games. Library keeps posters." Without a SteamGridDB key it's greyed with "Needs SteamGridDB. Add a key
  in Online services."
- **Check the sync:** press **A**. The row gets a spinner and a dashed purple outline, and reads "Getting square
  artwork · 3 of 48 games. Turns on when every game is done. Ⓐ Cancel"; the count goes up about one game a second.
  The bottom bar shows "Getting square artwork · 3 of 48 games" with "SteamGridDB" under it and a grid icon.
- **Check Home during the sync:** press **B** to leave Settings (the sync carries on) and look at Home: still posters,
  never a mix.
- **Check the switch:** when the last game is done, Home changes to square tiles all at once (a quick fade) and a
  toast says "Square artwork is on". A game SteamGridDB has no square art for shows its poster cropped from the
  top, filling the square.
- **Check Cancel:** turn it off (A), then A again to start, then **A** once more during the sync: it stops, the row
  says Off, Home keeps posters.
- **Check going offline:** start the sync and turn Wi-Fi off. The row reads "Couldn't finish: 12 of 48 · Ⓐ Try
  again" and stays Off. Turn Wi-Fi on and press **A**: it carries on from where it stopped.
- **Check turning it off and on:** with it On, press **A**: Home is posters again at once. Press **A** again: it
  finishes within a second or two (everything is saved on the PC) and Home is square again.
- **Check after a restart:** a setting that never finished is still Off after restarting Game Atlas.
- **Check the Library:** always posters, whatever the setting.

## Earlier in 0.23: Your sessions on Home, and RAWG removed for now

### L. Your sessions in place of the description (#284)
- **Check a game you've played in Game Atlas:** on Home, move to a game you've launched from Game Atlas before and
  let go of the D-pad. Under the chips, where the description used to be, you see **"Last session: 1 h 12 m,
  yesterday evening"** (your own numbers), a second line like **"7 h total · 9 sessions · usually about 45 min"**
  ("usually" only from 3 sessions), a row of 7 small bars and a caption **"last 7 sessions"** (or "3 of last 7").
  The newest bar is purple with a soft glow; the others are grey; empty slots are dashed outlines.
- **Check the animation:** after a short pause on a game, the two lines rise in and their numbers count up from 0,
  then the bars grow up from the bottom one after another, then the glow and caption fade in (under a second).
  It plays once per game: moving away and back plays it again; nothing else replays it.
- **Check holding the D-pad:** hold **Right** along the row. The panel shows each game's final numbers at once, with
  no counting and no growing bars, and the game you stop on also shows its final numbers straight away. Tap once
  more after a pause: that one animates.
- **Check a game played only in its store:** a game with store play time but never launched from Game Atlas shows
  **"Last played 3 weeks ago, on"** followed by the store's **logo**, "N h total on" + logo, 7 dashed slots and
  **"Your sessions show here after you play"**.
- **Check a game never played:** an installed game with no play time shows **"Not played yet"**, then (after a moment)
  **"Installed 3 days ago · 38.4 GB on <drive>"**, dashed slots and **"Play to start your history"**.
- **Check a game not installed and never played:** no panel; just the chips.
- **Check Reduce motion:** Settings › Accessibility › Reduce motion on: every game shows its final state at once.
- **Check after playing:** play a game for more than 2 minutes and come back: its newest bar and "Last session" are
  that session. Sessions under 2 minutes don't count.

### M. RAWG is gone for now (#285)
- **Check Home:** no description text, and no genre, year or critic-score chips: only time played, last played and
  the store logo.
- **Check Settings › Online services:** only SteamGridDB is listed; no RAWG row and no RAWG credit.
- **Check Wrong game?:** on a game, **X** › **Wrong game?** opens the artwork picker's **Show images for** search
  (pick the right game for its art). **B** goes back to Game options.
- **Check For You** (Analytics): where the suggestions and upcoming games were, one card says **"More here soon"**;
  the four cards from your own play follow as before.
- **Not visible:** the RAWG key is no longer built into the app and nothing is sent to RAWG.

## Earlier in 0.22: install Steam games without Steam's window, and real install progress

Use a small Steam game you own but haven't installed. Keep Steam signed in.

### J. Game Atlas's own install screen (#281)
- **Check:** on a Steam game that isn't installed, press **A** (or **X** › **Install**). Game Atlas's install screen
  opens over the page: the game's art, **INSTALL**, its name, the download size (when Steam lists it) and the Steam
  logo. Under **Install to** there is one row per Steam library: drive name and letter, "Steam library · default"
  on Steam's own, a bar (used space, then this game in purple) and "212 GB free → 138 GB after".
- **Check focus:** the default library has the white ring. **Up/Down** move between libraries and stop at the ends;
  the ring never leaves the screen. **B** closes it from anywhere and nothing is installed.
- **Check a full drive:** a library without room is greyed and says **"Not enough space: needs … GB"** in amber.
  **A** on it does nothing (a bump sound).
- **Check the install:** with Steam running in the tray, pick the internal SSD and press **A**. The screen shows a
  spinner, "Starting the download…" and "Steam is running in the background", then closes by itself within a few
  seconds. **No Steam window appears.** The bottom bar shows "Installing <Game>" (see K) and the tile shows as
  installing. **B** during the spinner hides the screen; the install carries on.
- **Check with Steam closed:** exit Steam (tray icon › Exit), then install. The spinner stays a little longer while
  Steam starts hidden; the download starts, and Steam is **still running** afterwards (tray icon).
- **Check the microSD:** if you have a second library, install there: the game's folder appears in that library.
- **If Steam doesn't take it** within 10 s: Steam's own install window comes to the front and a toast says **"Finish
  installing in Steam"** (hold View: Show Steam). Please note when this happens: it means Steam ignored the request.
- **Not signed in to Steam:** a toast says "Sign in to Steam to install"; nothing is written.
- **Not visible:** Game Atlas writes a small appmanifest_<id>.acf in the library; it never overwrites one and removes
  only one Steam never touched. log.txt notes "Install: <Game>: manifest written …" and "Steam started the download"
  or "didn't pick it up". No Steam password or token is read.

### K. Install progress that moves (#282, reported on 0.21)
- **Check:** during a Steam install, the bottom-left shows **"Installing <Game>"** and a second line
  **"42% · 31.2 of 74 GB · 18 min left"**, with the % rising about once a second and the thin bar filling. The tile's
  bar matches.
- **Check the start:** before Steam knows how far it is, the line says **"Preparing… · 74 GB"** (or "Preparing…") and
  a short purple segment slides along the bar instead of no bar.
- **Check two at once:** with two installs, **"+1"** sits right after the title, not at the far right.
- **Not visible:** besides the manifest, Game Atlas now reads the total Steam logs when a download starts
  (logs\content_log.txt) and the size of steamapps\downloading\<id>. log.txt records all of them ("Activity: Steam
  <id> Installing: … log …, folder …"). If the % still doesn't move, please send log.txt.

## Earlier in 0.21: Home's bottom edge, the activity picture, and a regrouped Game options

### G. Game options: Play first, sections, and icons over the art (#279)
- **Check:** on Home press **X** on an installed game. The first row is a purple **Play** button, slightly larger,
  with "Last played …" (or "Not played yet") under it. Below it, under headings: **Game improvements** (Frame
  generation, Tuning), **Library** (Hide from Home with On/Off, Move to Apps, Wrong game?) and **Manage** (Check for
  updates, Uninstall). There is no "About this game", "Change artwork", "Reset artwork" or "Favourite" row any more.
- **Check the icons:** top right, over the art, are a **heart** (Favourite) and a **pencil** (Change artwork), plus
  a **reset** icon if you changed this game's art before. From Play press **Up**: the white ring moves to the heart and
  its name shows under the icons. **Left/Right** move between them, **A** uses one, **Down** goes back to Play. The
  list has no ring while you are on the icons.
- **Check Y:** **Y** anywhere on the main page favourites or un-favourites the game: a toast says so and the heart
  fills (purple) or empties. The bottom bar shows **▲ Art & favourite · Y Favourite · B Close · A Select**.
- **Check the other states:** a game that isn't installed shows **Install** as the purple button, then Wrong game?
  and Move to Apps. While a game is running, its Game options show **Resume** (purple), Close game, then the
  improvements, and no icons.
- **Check B:** B on the icons or on the list closes Game options, as before.

### H. The bottom bar shows the game's own picture for downloads and installs (#276)
- **Check:** start an install or update (Steam is easiest). The bottom bar shows the **game's icon** (or a crop of its
  art) where the plain icon was, with a small round **badge** at its corner showing what's happening (download,
  install, update) and a soft shadow. A game with no art shows its store's logo on a dark tile. With two
  things going on at once, a second, faded picture peeks out behind the first.
- **Check a problem:** if a download stops with an error, the badge turns **amber** with a warning sign and the title
  is amber.
- A game Game Atlas doesn't know (not in the library), and library syncs, keep the plain icon, as before.

### I. Home's bottom edge: one soft fade, and drifting smoke (#277, #278)
- **Check:** on Home, look at the bottom of the screen behind the button hints. The art darkens smoothly into the
  bottom bar, with no visible band or second darker strip where the bar starts. The hints stay easy to read on
  bright art too.
- **Check the smoke:** with the device **plugged in**, watch the bottom of Home for half a minute: a faint smoke
  slowly drifts sideways over the fade. It's subtle on purpose.
- **Check it stops:** unplug the device (or turn on Energy saver, or Settings › Accessibility › Reduce motion): the
  smoke stays but no longer moves. It also stops on other pages, while a game is running and when Home is idle.
- **Check the setting:** Settings › Appearance › **Bottom shadow**: **Smoke** (default) or **Smooth** (the fade
  without smoke). With Backdrop Off there is no fade or smoke.
- **Not visible:** the fade is now drawn into the art itself under its film grain, so it matches the grain; when the
  art can't reach the bottom edge (some very wide art), a plain fade is drawn instead.

## Fixes in this build (the bugs reported on 0.20)

### A. No Menu on Home, Library or Apps (#270)
- **Check:** on Home the bottom bar shows **Y Search · X Game options · A Play**, with no Menu. Same in the Library
  (no Menu) and on the Apps tab.
- **Check:** press **Menu** on Home and in the Library: nothing opens. **X** opens Game options, which has everything the
  old drawer had (Play, Wrong game?, and the art and favourite icons over the art, see G).
- **Touch:** swiping in from the right edge on Home opens Game options for the highlighted game.

### B. Steam is left running after an uninstall (#271)
- **Check:** with Steam open, Uninstall a Steam game. The dialog's buttons are **Cancel**, **Uninstall** (hold A) and
  **Use the store's dialog**; the text says the store restarts and stays open. Hold A on Uninstall: the bottom bar says
  "Closing the store", the game is removed, then Steam starts again in the background (its tray icon comes back,
  no window over Game Atlas). Open Steam: the game shows as not installed.

### C. No thick shadow beside the right-most tile on Home (#272)
- **Check:** on Home, move through the row from the first game to the last. The tile at the right screen edge fades
  softly with a normal soft shadow, never a thick black band. Check at the start, the middle and the end of the row.

### D. The splash keeps the art's drop shadow (#273)
- **Check:** press **A** on a game on Home. The art flies to the splash card with a soft drop shadow under it, like on
  Home but bigger. Also from the Library.

### E. Install progress (#274)
- **Check:** start a Steam install from Game Atlas (or in Steam). The bottom bar says **"Installing <Game>"** with
  "Downloading" until Steam reports a count, then the percent and the bar grow. It should never sit at "0%" all along.
- **Not visible:** log.txt records Steam's own counts whenever they change ("Activity: Steam <id> Installing: …
  downloaded, … staged"). If the bar still doesn't move, please send log.txt: it shows which numbers Steam writes.

### F. The app is called "Game Atlas" everywhere in Windows
- **Check:** after installing, the installer's last line says "Installed Game Atlas …". Open Start: the app is listed as
  **Game Atlas** (with a space), not "GameAtlas". Same in Settings › Apps › Installed apps, in Settings › Apps ›
  Startup, and in Settings › Gaming › Full screen experience › Home app.
- **Not visible:** the package ID, the data folder and the process names stay "GameAtlas", so your settings, library
  and Lossless Scaling profiles carry over.

## New in 0.20: uninstall inside Game Atlas, with hold A to confirm, and a crash reports test

Don't uninstall Game Atlas itself: that deletes its settings and library. Use a small game you can download again
for the uninstall checks.

### 1. The uninstall dialog: hold A (#267)
- **Check:** on an installed game press **X** (Game options) › Manage › **Uninstall**. A dialog opens over the
  screen: the store's **logo** beside **"Uninstall <Game>?"** (no store name anywhere), **"Frees …"** with the size,
  and "Saves in the cloud stay. Saves stored only in the game's folder will be deleted."
- **Check focus:** the white ring starts on **Cancel**. **A** on Cancel closes it; **B** closes it from anywhere.
- **Check the hold:** **Right** to **Uninstall** (red). Press **A** once and let go: the button starts to fill and
  empties again; nothing happens. **Hold A** for about a second: the fill reaches the end and the uninstall starts.
  Moving **Left** while holding stops it.
- **Check after:** the bottom bar shows **"Uninstalling <Game>…"** with progress, then a toast with the store's logo
  says "<Game> was uninstalled". The tile becomes not installed and leaves Home's installed shelves; its artwork and
  play time stay in the Library.
- **Not visible:** log.txt lists what was removed ("Uninstall: <Game>: removed N files (… GB) …"). Game Atlas only
  deletes inside the store's own library folder; a folder outside it, a drive root, your user folder, Program Files,
  Windows or Game Atlas's own folders, or anything reached through a link, is refused and nothing is deleted.

### 2. Xbox / Game Pass games uninstall without Windows Settings (#264, fix #263)
- **Before (0.19):** Uninstall on an Xbox game opened Windows Settings on **Game Atlas's own page**, where Uninstall
  would have removed Game Atlas.
- **Check:** Uninstall on a Game Pass game, hold A. No Settings page and no store window open; the bottom bar shows
  the progress and the game is removed. Windows' Installed apps no longer lists it.
- **Check the safety:** if Game Atlas can't find the game's own package, it says "Couldn't find this game in Windows'
  apps" and opens nothing. It never opens Game Atlas's own page.
- **If Windows refuses** (the game is running, or a policy): the reason shows, then "Uninstall <Game> in the store?"
  › **Open the store** opens the game's own page in Windows Settings (never Game Atlas's).

### 3. Steam games uninstall without Steam's touch-only dialog (#265)
- **Check with Steam closed:** fully exit Steam (tray icon › Exit). Uninstall a Steam game, hold A. The files go,
  the tile shows not installed. Open Steam: the game shows as **not installed**, with no "verify files" or repair
  prompt (please check this one in particular).
- **Check with Steam open:** see B above: **Uninstall** (hold A) closes Steam, removes the game and starts Steam again.
  Everything with the controller only.
- **Use the store's dialog:** **A** opens Steam's own uninstall dialog, as in 0.19.
- **Not visible:** the game's workshop content (steamapps\workshop\content\<id>) goes too.

### 4. GOG games uninstall with their own uninstaller (#266)
- **Check:** Uninstall a GOG game, hold A. No installer window shows (Windows may ask for permission if the game is
  in Program Files). The bottom bar says "The game's uninstaller is running"; when it's done the tile shows not
  installed and a toast says so.
- **Check the fallback:** a GOG game without an uninstaller in its folder opens GOG Galaxy's page for the game with a
  toast "This game has no uninstaller: finish in the store".

### 5. Crash reports are asked on the first-run screen
- **To see it:** the screen shows only before you've agreed to the Beta Terms. On a device that already agreed, it
  won't show again: uninstalling Game Atlas resets it but also deletes its settings and library, so only do that on
  a test device.
- **Check:** under **"I agree to the Beta Terms and Privacy Policy"** there is a second box, **"Send crash reports
  automatically"**, unticked, with "No names, accounts, game titles, folders or keys. You can change this in
  Settings."
- **Check the controller:** from "I agree", **Down** moves the white ring to the crash reports box and **Up** moves it
  back. **A** ticks or unticks it, and the ring stays there. **Right** goes to **Let's go** once "I agree" is ticked.
- **Check the answer is kept:** tick both boxes, **Let's go**, then Settings › System › **Crash reports** shows
  **Always send**. Leave the crash box unticked and it shows **Never**. You can still change it there.
- **Removed:** the Settings › System rows **Test crash reports** and **Close with a test crash** are gone (Sentry
  received the test reports, so they're no longer needed).
- **Not visible:** each CI build still sends one test event to Sentry and prints whether it was accepted.

## Earlier in 0.19: the Beta Terms, agreed once on first launch

No permission prompt. Don't uninstall Game Atlas: that deletes its settings and library.

#### 1. Welcome to the Game Atlas beta (#261)
- **Check:** open Game Atlas after installing. Before Home, a full screen says **"Welcome to the Game Atlas beta"**,
  with four cards (It's still in beta, Works with your other apps, Their rules still apply, You're in control of
  your data), each with a large faint icon in its corner. You see it once because you haven't agreed yet; a new
  install sees it the same way.
- **Check the box comes first:** the white ring is on **"I agree to the Beta Terms and Privacy Policy"**, unticked.
  **Let's go** is grey. **Right** doesn't reach it.
- **Check A:** **A** ticks the box (purple, ✓) and moves the ring to **Let's go**, now purple. **Left**, **A**
  unticks it and Let's go is grey again.
- **Check Y:** **Y** opens the full Beta Terms. **Down/Up** scroll, **LB/RB** a page at a time. A QR code on the right
  opens the terms on your phone (scan it with the camera). **B** comes back with the ring on the box.
- **Check B:** **B** on the screen closes Game Atlas without agreeing. Open it again: the screen is back.
- **Check Let's go:** tick the box, **A** on Let's go: Home opens. Nothing else (Game options, drawers, Settings)
  opens before that, and the in-game controls card or a crash report prompt only shows after it.
- **Check it stays agreed:** close and reopen Game Atlas, restart the device, sleep and wake it: the screen never
  shows again. It won't show after the next update either.
- **Touch:** tapping the box, Let's go, Y Read the terms and B Quit works; tapping **Beta Terms** or **Privacy
  Policy** opens them in the browser (without ticking the box).
- **Not visible:** settings.json now has TermsAcceptedVersion "beta-1.0", the time you agreed (UTC) and the Game
  Atlas version; log.txt notes "Terms: Agreed to beta-1.0".

