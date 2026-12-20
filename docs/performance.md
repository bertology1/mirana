# Performance on the ROG Xbox Ally X (#315)

Before rewriting anything for speed, measure where Game Atlas spends time, memory and power on the device it's made
for, and set targets from the numbers.

## Method

Game Atlas measures itself in the Release build (the test build from CI), with nothing extra installed. Every number
is taken on battery or plugged in and kept for both. Nothing is sent anywhere: the numbers stay in the data folder
(`perf.jsonl`, and `performance-report.md` with the table below), and **Settings › About › Performance** shows them.

| Measure | How Game Atlas takes it |
|---|---|
| Cold start | The first start since the device started: from the process starting to the first frame of Home with the library shown. |
| Warm start | The same, for any later start. |
| Resume from sleep | From Windows resuming to the first frame drawn with Game Atlas in front. |
| Idle on Home | After 60 s on Home with nothing pressed: CPU over the next 10 s (share of all cores), then private bytes and working set. The note says whether smoke, grain and square art were on. |
| Scrolling | While a direction is held on Home or in the Library: every frame's time; the share over 16.7 ms (a missed refresh at 60 Hz) and the slowest frame. |
| Library sync | Time for a full sync, and the highest working set during it, with the number of games. |
| While a game runs | After 60 s with a game in front: Game Atlas's CPU over 10 s and its working set. |

GPU use isn't measured by Game Atlas itself. For idle GPU, read Task Manager › Performance › GPU with Game Atlas on Home
(smoke on and off) and note it in the table by hand.

### Taking the numbers

1. Install the test build. Restart the Ally X **on battery** and open Game Atlas (cold start).
2. Leave Home alone for a minute and a half (idle). Turn the smoke off in Settings › Appearance and leave Home alone
   again; then turn it back on.
3. Hold the D-pad right through the Home row for a few seconds, then hold down through the Library grid (scrolling).
4. Settings › Library › Sync library now (sync).
5. Start a game and play for two minutes (while a game runs). Back in Game Atlas, put the device to sleep and wake it
   (resume).
6. Close and open Game Atlas again (warm start).
7. Plug in and repeat 1–6.
8. Settings › About › Performance shows what's measured and what's left; the full table is in
   `performance-report.md` in the data folder. Paste it under **Results**.

## Proposed targets

Every target is a ceiling, to agree once the first numbers are in.

| Measure | Target |
|---|---|
| Cold start (first start after a restart) to Home | ≤ 3 s (design rule) |
| Warm start to Home | ≤ 1.5 s |
| Resume from sleep to Home | ≤ 1 s |
| Idle on Home: CPU | ≤ 2% |
| Idle on Home: private memory | ≤ 300 MB |
| Idle on Home: working set | ≤ 350 MB |
| Scrolling: frames over 16.7 ms | ≤ 2% |
| Scrolling: slowest frame | ≤ 50 ms |
| Library sync (200+ games) | ≤ 60 s |
| Library sync: peak working set | ≤ 600 MB |
| While a game runs: CPU | ≤ 0.5% |
| While a game runs: working set | ≤ 250 MB |

## Results

Not measured yet. Paste `performance-report.md` here for battery and plugged in, list the three worst hot spots, and
open an issue for each measure that misses its target.

## Native AOT (#316)

The release package stays on ReadyToRun. CI can also build a Native AOT trial package (GameAtlas-test-aot-x64; paused for now, see the `aot` job in ci.yml) to
compare: install it, take the numbers above, and keep AOT only if every screen works and cold start and idle memory
improve. The outcome goes here.
