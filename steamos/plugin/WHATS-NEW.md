# Game Atlas for SteamOS: what's in this build

The first test build. It answers one question: can Game Atlas stand in for Steam's Home on a real device?
Steam games only. Everything else (Library, For You, more settings) waits for the answer.

## Install (SteamOS or Bazzite, with Decky Loader)

1. Once, in Desktop Mode: install Decky Loader from https://decky.xyz, then return to Gaming Mode.
2. Press the … button, open Decky (the plug icon), then its settings (the cog). Under General, turn on **Developer mode**.
3. Open **Developer** and choose **Install Plugin from URL**. Enter
   `https://github.com/bertology1/mirana/releases/download/steamos-beta/GameAtlas-SteamOS.zip`
   The link always gives the newest beta: use it again to update.
4. Turn off any other plugin that changes Home for the first round. Try them together afterwards.

If anything goes wrong: … › Decky › Game Atlas › turn off **Game Atlas Home**, or uninstall the plugin in Decky's settings.

## Test

1. **Version.** … › Decky › Game Atlas: the last line shows this build's version and "Beta". An older one means the
   install didn't take.
2. **Home.** Press the STEAM button and choose Home. One row of recently played games, the last played first. The focused
   one has a white ring and a glow, with its name and play time under the row.
3. **Only our Home.** Move left, right, up and down, past both ends of the row. Focus never disappears, and nothing of
   Steam's own Home reacts.
4. **Game page.** Press X on the third game: Steam's page for it opens. Press B: the third game is focused again.
5. **Play.** Press A on the third game: it starts as usual. Quit it: the same game is focused, and it's now first.
6. **Sleep.** Focus the third game, sleep the device, wake it: it's still focused, and the first press moves by one. Then
   sleep and wake with a game running, and quit the game.
7. **Off and on.** On Home, press … and turn **Game Atlas Home** off: Steam's Home is back without a restart, and works.
   Turn it on: ours is back.
8. **An error.** … › Decky › Game Atlas › **Make Home fail once**, open Library, then Home: Steam's Home shows, and the
   panel says why. Restart Steam: ours is back.
9. **Two errors.** Choose **Make Home fail twice**, open Library, then Home: Steam's Home shows. Restart Steam: Steam's
   Home again, and the panel says it stays off. Restart once more: still off, until you turn it on.
10. **Always reachable.** The STEAM menu, Store, Downloads, Settings and Power work as before.

**Go** if 3 to 7 pass every time over a few days of use. **No-go** if focus gets lost, or Steam's Home reacts behind ours.

Not visible: the plugin checks at every start that the parts of Steam it needs are there, and leaves Steam alone if not.
