# Profiling

CPU profiling with `dotnet-trace` (installed as a global tool: `dotnet tool list -g`), summarized by
`tools/speedscope_top.py`. Works on both exes; the shipgen CLI is the easy target because it exits on its own.

## Recipe

```powershell
# 1. Always Release
dotnet build src/Fleetwright.Shipgen.Cli -c Release

# 2. Trace (samples every thread's stack, ~1 ms). Writes X.nettrace and X.speedscope.json
$p = "$env:TEMP\prof"   # anywhere outside the repo
dotnet-trace collect --format Speedscope -o "$p\shipgen.nettrace" -- `
    src\Fleetwright.Shipgen.Cli\bin\Release\net10.0\shipgen.exe design shipgen/designs/bismarck.json --out "$p\out" --previews

# 3. Summarize: threads, top self CPU, top inclusive Fleetwright frames
python -I tools/speedscope_top.py "$p\shipgen.speedscope.json" -n 25
# drill into one method: CPU time per direct callee
python -I tools/speedscope_top.py "$p\shipgen.speedscope.json" --focus "ShipDesign.Fit("
```

The exe is `shipgen.exe` (not `Fleetwright.Shipgen.Cli.exe`). Other useful targets: `bench bismarck yamato` (build
only, single-threaded), `bake ...` (the GPU bake), `golden-check` (everything, ~25 s).

The game, built `-c DevRelease` (Release has no console): `src\Fleetwright\bin\DevRelease\net10.0\Fleetwright.exe -ship=shipgen/designs/bismarck.json -screenshot=300`
runs 300 frames and exits, so it traces the same way. To trace an already running game:
`dotnet-trace collect -p <pid> --duration 00:00:10 --format Speedscope -o game.nettrace`.

The `.speedscope.json` also opens in https://www.speedscope.app for a flame graph, and the `.nettrace` in PerfView or
Visual Studio.

## The battle sim

`shipgen scenario X --play` plays a scenario to its end with the AI on every side, headless (Jutland by default:
250 ships, 14 game hours, all of it in the fine tier). With one seed it ends on **where the time went**: every probe
(`Probes`, the systems' events and the parts they time inside themselves, nested), each one's share of the play, calls
a game second, the time a call and the longest; and the play's allocations and collections. No profiler, so it's the
truth for totals; trace only to find what inside a probe costs, and time a suspect with a temporary `Stopwatch` sum
printed at the end before trusting a trace's split. Start small (`squadrons` ~9 s, `tsushima` ~25 s), then Jutland
(~2.5 min).

```powershell
src\Fleetwright.Shipgen.Cli\bin\Release\net10.0\shipgen.exe scenario Content\Scenarios\jutland.json --play
# the first 70 s of it traced (the file stays manageable), the sim thread alone, who calls a frame
dotnet-trace collect --format Speedscope --duration 00:01:10 -o "$p\jut.nettrace" -- `
    src\Fleetwright.Shipgen.Cli\bin\Release\net10.0\shipgen.exe scenario Content\Scenarios\jutland.json --play
python -I tools/speedscope_top.py "$p\jut.speedscope.json" -n 40 --thread busiest
python -I tools/speedscope_top.py "$p\jut.speedscope.json" --thread busiest --focus "CaptainLayer.Think("
python -I tools/speedscope_top.py "$p\jut.speedscope.json" --thread busiest --focus "ZeroMemoryInternal" --callers
```

## Frame times in the game

`-frametimes` prints, at exit, each frame's length and its CPU work (from the frame's start to the submit, less the
wait for the swapchain): mean, p50, p95, p99 and max, after the first 60 frames. Frame length alone hides the CPU,
since vsync pads every frame to the display's interval. Pair it with `-screenshot=N` to end the run, and with
scripted input to load it: `F:pan:X0,Y0:X1,Y1:N` pushes a real SDL drag (button down, eight motion events a frame
for N frames, up), which reaches the scenes as a mouse does; the map pans with the middle button (`:2` at the end,
docs/map-ui/input.md), the left draws a box. `F:drag` only reaches ImGui.

```bash
dotnet run --project src/Fleetwright -c DevRelease -- -size=2560x1440 -frametimes -screenshot=1100 -map=50,10,4000     "-input=100:pan:900,500:400,350:80:2;200:pan:400,350:1400,650:80:2"
```

`-speed=fine` starts the clock as § held (the fine tier flat out, `World.FineHeld`): `-scenario=jutland -nopause
-speed=fine -frametimes -screenshot=2400` measures the fine tier's ceiling with the map drawn. The report gives the
run's mean speed and each sim probe's cost a call beside its share, comparable with a headless play's table.

Measure the Debug build too (`dotnet run` without `-c`): it's what runs day to day, and it's 3-5x slower.

## The game against the sim alone

Every world records a replay, so what the game just played can be played again headless, the same battle to the bit (the end's hash
is checked), and the two compared probe by probe over the same stretch:

```powershell
Fleetwright.exe -scenario=jutland -nopause -speed=fine -frametimes=@15:30 -ui -screenshot=@16:16   # figures from 15:30 on, the speed by quarter hour
shipgen.exe replay "...\Replays\X Jutland.replay" --from 15:30 --cost --full-speed [--workers 2]     # the log's "replay:" line names the file
```

They should cost the same a call (2026-12-26: within 5%). What makes them differ, and runs differ from one another:

- **Windows 11 slows a process whose window isn't in front, or that has none** (power throttling): 20-30% off the sim, evenly over
  every probe. On purpose the game lets it (the user, 2026-12-26: out of focus they're doing something else, and the sim gives way),
  so **keep its window in front while it's measured**. `shipgen` is throttled too, unless it's told `--full-speed`: use that to set
  it beside the game in front, never to compare with the headless figures in the log below, which were taken throttled.
- **The first minutes of a fight at 3,000x are a release's slowest** (some 700x where it then does 1,150x): its precompiled code
  is compiled again as it runs hot. 2-3 s, once. Leaving the sim out of the precompiled image only moves it. Don't time a release
  over a short stretch just after contact, or a build against another there.
- Left to itself Windows spreads the sim's threads over both halves of a two-die processor: 5-15% slower than pinned to one,
  headless. The user's machine pins the game (Process Lasso).

## The GPU

Measure at the size and rate the game is played at (the user: 4K, 120 Hz), and **in watts, not ms alone**. Paced by the display, the GPU
sinks its clock till the frame just fits, so a view that costs a third can show the same milliseconds: `-gputime` compares only
between runs at the same clock (`nvidia-smi --query-gpu=power.draw,clocks.gr --format=csv -l 1` beside it). Asking SDL for an unpaced
present mode changed nothing in a window here. `tools/gpuwatts.sh` samples the board over a steady stretch:

```bash
tools/gpuwatts.sh smoke 1500 -ships=lion:4:0@56.5,4.0,90,12 -group=1,2,3,4:column:400 -smoke=1 -smoke=2 -smoke=3 -smoke=4 -weather=265,16 -follow=2 -map=56.5,4.0,0.35 -nopause -time=1916-05-31T15:00 -speed=60 -frametimes=@15:04,0.01
```

Race the world to a moment and all but stop it there (`-frametimes=@HH:MM,0.01`): in a moving battle runs differ by 30 W. **Knock parts out before
believing a suspect** (`-smokefield=0`, `-flash=parts:7`, `-sea=wake:0,foam:0`, a shader stubbed in a copy of the build), down to the bare sea: the smoke was
blamed for what the ships' shadows cost. Prove an exact change by stills with `-paused` (equal to the last pixel) or by both versions in one
shader, painting where they part. A covered window presents nothing: no frame times, and a low wattage that means nothing.

**The rule (the user, 2026-12-26): only what's on the screen may cost the GPU anything**, as the global game will have thousands of ships live, and
low-end machines should run it. Whatever is laid per ship, shell or puff drops what's off the view where it's gathered: `ShipDrawList`, the
effects' books, `SmokeOnScreen`, `FoamTrails` (every quad), `MapLines` and `MapSymbols` (every piece). Check a new effect by a Jutland off the screen
(`-map=53.0,3.0,0.8`) against the bare sea: 67 W both. The planning table is 52.

## Reading the numbers

- dotnet-trace ends every stack in a pseudo-frame: `CPU_TIME` (in managed code) or `UNMANAGED_CODE_TIME` (native
  code, waiting, idle). The script charges `CPU_TIME` to the method above it and drops idle time from self time.
  Inclusive time still includes waiting.
- **Parallel code is badly overstated.** Times are summed over threads, and `CPU_TIME` means "the sampled thread was
  in managed code", not "on a core": `Preview.ShadowMask`'s `Parallel.For` showed 1.9 s while its wall time was
  ~60 ms per call. Trust the main thread's inclusive times; for anything parallel, time it with a temporary
  `Stopwatch` + `Console.Error.WriteLine` and remove it before committing.
- One `design` run is cold: most of `ShipDesign.Build`'s ~0.9 s there is JIT. `bench --repeat 5` gives warm build
  times (~0.17 s for Bismarck) and allocations; profile `bench` for the design side.
- The first run of a method includes its JIT; tiny methods can look odd. Compare runs, not single samples.
- `PollGCWorker` time is threads parked for a GC: allocation pressure, look for the allocating loop. The CPU trace
  charges it to whoever triggered the GC, not to who allocated: use an allocation trace (below) to find the garbage.
  **Unless nothing is collected:** the sampler itself stops every thread for each sample, and a thread caught on its
  way back from native code parks there. In the battle sim (no collections in play) a third of the sim thread showed as
  `PollGCWorker` under the probes' `Stopwatch.GetTimestamp` calls (`World.Advance`, `SmokeSystem.Tau`): the sampler's
  cost, not the sim's. `--callers` shows where; count it as unattributed.

## A load: cold code

A scenario's load runs everything once, so what it costs is mostly not in a warm bench. `shipgen load [SCENARIO] [--repeat N]
[--slowest N]` times its parts one design after another, the best of the repeats with the first (cold) one beside it, and hashes
the ballistic tables' bits; the game's own lines (`-scenario=jutland -paused -screenshot=800`) give the real thing, with
what the JIT compiled. What keeps a load off the JIT's slow first code:

- **A release is compiled ahead** (ReadyToRun, composite with the runtime: `Fleetwright.csproj`, when published for a
  `RuntimeIdentifier`); what runs hot is compiled again in play, so a long battle is as fast as before.
- **Everything else** (`dotnet build`, and `release.bat ... fast`, 11 s after a code change where the compiled-ahead takes 27) has `System.Runtime.TieredCompilation.CallCountingDelayMs` 0: by default a method called
  often waits for 100 ms with nothing new called before it's optimized, which a load never gives.
- **Hot loops over `Vector256`** aren't compiled ahead and start in the slow code: `AggressiveOptimization` on the loop's method.
- Not `TieredCompilation` or `QuickJit` off: as fast a load, but a Jutland took 14% longer to play (2026-12-26).

## Allocations

The game is soft real time, so garbage matters as much as CPU time. `bench` prints MB allocated per build; to see
who allocates, take a `gc-verbose` trace (an AllocationTick event with its stack per ~100 KB) and sum it with
`tools/alloctop`:

```powershell
dotnet build tools/alloctop -c Release
dotnet-trace collect --profile gc-verbose -o "$p\alloc.nettrace" -- `
    src\Fleetwright.Shipgen.Cli\bin\Release\net10.0\shipgen.exe bench bismarck yamato --repeat 3
tools\alloctop\bin\Release\net10.0\alloctop.exe "$p\alloc.nettrace" -n 25      # by method, by type, by both
tools\alloctop\bin\Release\net10.0\alloctop.exe "$p\alloc.nettrace" --focus "Navarch.Solve("            # by callee
tools\alloctop\bin\Release\net10.0\alloctop.exe "$p\alloc.nettrace" --focus "Pt].AddWithResize" --callers # who grows lists
```

Methods show as the innermost `Fleetwright` frame; lambdas and local functions show by their compiler names
(`<BuildLayout>b__135`): `--focus` on that name shows what it calls, `--callers` who calls it.

How the hot loops avoid garbage (`Fleetwright.Shipgen`):

- `Scratch<T>.Rent(out var list)` lends a per-thread list for the length of a `using`; it comes back cleared. Hot
  helpers have an overload that appends to a caller's list (`RoofSpots`, `CirclePolygon`, `Footprint.Points`,
  `FpIntervals`).
- `KeyedSort` sorts `(key, index)` pairs in a scratch list: `OrderBy`'s order (ties by index) without its arrays.
  `List.Sort` alone is not stable and can change a layout.
- LINQ's `Min`/`Max` on doubles have NaN rules (`Min`: a NaN wins; `Max`: leading NaNs are skipped); a loop that
  replaces one keeps them (`SpanMath.Min`), or golden-check may catch it one day.

## Cache misses

`tools/cachetop` samples the processor's own counters (cycles, instructions, L1 reads and misses, L2 misses) by method, through
Windows' tracing. uProf's counters don't run while WSL2 is enabled; these do. Recording needs an administrator's prompt
(Windows' one kernel trace); reading what was recorded doesn't:

```powershell
dotnet build tools/cachetop -c Release
$x = "tools\cachetop\bin\Release\net10.0\cachetop.exe"
& $x record "$p\chase.json" --for 25 -- $x chase        # administrator: memory of known sizes, what each counter counts
& $x record "$p\jutland.json" --from 45 --for 60 -- src\Fleetwright.Shipgen.Cli\bin\Release\net10.0\shipgen.exe scenario Content\Scenarios\jutland.json --play   # administrator
& $x report "$p\jutland.json" -n 40                     # by thread, by method: cycles, L1 misses, L2 misses
& $x report "$p\jutland.json" --lines Flooding.Step      # a method's lines (a sample lands a few instructions late)
```

On the 7950X3D (2026-12-23) `DcacheMisses` counts the reads not in L1 and `CacheMisses` ("deep") those not in L2 either, L3 and
memory alike. A read costs 1 ns from L1, 4 from L2, 17 from L3, 110 from memory, one waiting on another; in real code they
overlap, so misses times nanoseconds is far more than what they cost.

## After an optimization

Speed changes must not change output. Check, all `-c Release`:

- `Fleetwright.Shipgen` (design side): `golden-check` stays 371/371.
- The battle sim: a `scenario --play` prints the same lines but for the timings (the timeline, the result, the main
  guns' tally): diff its output, less the "played in" and probe lines, before and after, on the scenarios that run the
  code changed (Jutland for anything the AI or a big fight touches). A deterministic sim moves on the slightest change,
  so the same output is a strong check.
- `Fleetwright.Shipgen.Render`: `svg-check`, `sprite-check`, `png-check`; `dotnet test` covers the rest.
- Previews (`Bake/Preview.cs`): no golden; compare the preview PNGs byte for byte before and after
  (`design ... --previews --out before` / `after`).

## Log

| Date | Target | Finding | Result |
|---|---|---|---|
| 2026-10-09 | `design bismarck --previews` | `Preview.ShadowMask` "1.9 s" (really ~60 ms wall per call, see above), `ShipDesign.Build` ~0.9 s cold, `GpuBaker` device ~0.2 s, `Preview.Rotate` 0.16 s | baseline, ~2.3 s wall untraced |
| 2026-10-09 | `Preview` | ShadowMask marched every ray to full length, also over the sea | rays only visit steps inside the height map's bounding box and stop once hmax can't beat the best; rotated turrets cached per (type, angle). ShadowMask 56-75 -> 30-49 ms, Rotate 161 -> 57 ms; previews byte-identical |
| 2026-10-09 | `bench bismarck yamato` | warm 0.17 s per build, 229-278 MB allocated each; top self: `Layout.Clear` (linear scan of all sweep polys), int sort with a `Comparison`, `PolygonsIntersect`, `AddDeckhouseLevels.Runs`, LINQ in `DeckLevel` | not done: next candidates are a spatial index for `Layout.Sweeps` and cutting allocations; gate is `golden-check` |
| 2026-10-10 | `bench bismarck yamato` | the row above misread `Layout.Clear`: `Sweeps` holds one poly per main turret (2-6), an index can't help, and `Clear` was <1% of CPU. GC was 41% of CPU; an allocation trace put the garbage in `AaSlots`/`RoofSpots`, `LevelOutline`, `FireControl.Place`, `Slabs`, `Navarch.Solve`'s weight list, LINQ in `DeckLevel`, `BarrelFootprint`, the deckhouse width search | scratch lists, keyed sorts and loops in place of LINQ, outputs unchanged (golden/svg/sprite-check 371/371). Allocated per build 230 -> 65 MB (Bismarck), 278 -> 76 MB (Yamato); warm build ~25-35% faster, same machine back to back |
| 2026-10-10 | (left) | the weight iteration (`Navarch.Solve`: `ArmourGeometry`, `ArmourWeights`, `HullStructure`, up to 60 passes) makes new layouts and `Weight`s per pass, ~35% of what remains; a fresh `Footprint` per probe (`AddDeckhouseLevels.Ok`, `Footprint.Rect`/`Circle`) ~12% | needs a design change (sums-only passes, or footprint checks that take a box without an object), not pooling |
| 2026-10-11 | `bench` on 11 designs | after the sizing rework (fewer, consistent layout passes but more weight solves): `Navarch.Solve` damped 50/50 over up to 60 passes, cloning every placed weight per call; `HullForm` 400 stations, root tolerance 2^-40; GC ~30% of CPU | secant on the displacement (tolerance 0.5 -> 0.05 t), placed weights cloned once at the end, `Stability` sums in loops, `HullForm` 240 stations / 2 rounds / 2^-24 (hydrostatics within 1.1%, displacements unchanged). 11 designs 0.84 -> 0.66 s, Bismarck 67 -> 20 MB per build. Left: ~4-5 full layouts per build (~29 ms), `Settle` ~15 ms, interior ~13 ms |
| 2026-10-24 | `scenario jutland --play` | 185 s for 14 game hours, no collections in play: ships' step 25%, sighting 21%, captains 20%, smoke 11%, admirals and commander 10%, gunnery 6%, damage 5.5%. The registry's lock on every class read, inflated by the builders' contention (7 s of a 70 s trace); the line of fire's grid visited every ship round a fall, enemies included, sorted, twice a gun; `Matchup.Judge` worked out the attackers 3-6 times and the chosen engagement twice, and a gun's pair tables were a hash asked 516 M times; a captain's fall-back rebuilt the enemy side for every force it weighed, all of them; a battery's pick asked every candidate's line of fire | registry reads lock-free (published arrays); a line-of-fire grid a side, unsorted, one query for a gun's fall; attackers once and the chosen engagement kept; pair tables in an array by the profile's number; fall-back's enemy built once, forces weighed nearest first; the line of fire asked only of a candidate that would be the best yet. 185 -> 139 s, output identical. Left: the ships' step 40 s (arithmetic: 160 ns a ship a tick), sighting 32 s (9.6 s of it the smoke's sight lines), smoke upkeep 18 s, captains 18 s, judgements ~9 s, gunnery 9 s, damage 9 s: per-ship and per-pair work, linear in ships (Tsushima to Jutland), for the job system (docs/battle/plan.md 2.7d) |
| 2026-10-26 | the fine tier flat out in the game (Jutland, 2 workers) | the user's ~300x is not the rendering: the sim thread is 97% busy advancing, the snapshots' fill and publish 4% of it, the render thread ~1.8 ms a frame on its own core; probe costs a call match the headless play (game 473x over its first 2.4 game hours, headless 379x over the same span). Inline headless split: the ships' step 33% (57.5 µs a tick, ~230 ns a ship), sighting 20%, AI 22%, smoke 15%, gunnery 6%. A trace's self times are flat (no method over ~10%), and the sampler's stops (`PollGCWorker`) swallow a third of the samples, the step's tight loop's among them. Interleaved A/B runs inline (`--workers 0`: ±2%; with workers the same build varies 20% run to run) put three clearing fixes (`CubeIndex`'s buckets, the census, `Fires.Fight`'s `FireFlow`) within noise: reverted | options: exact-output passes (sighting's grid a side, `Matchup.Guns`, the step, smoke's index: ~10-20% in all, est.), W5 (the AI's reads on workers), a coarser fine tick (`ShipTickMs` 50, output changes), or the coarse tier's fire (4.8-4.9) for real speed in a fleet action |
| 2026-11-01 | `scenario jutland --play`, 2 workers | 281 s (115 s on 2026-10-24): the AI 49% (captains 40%, admirals 5%, commander 5%: 15 ms a think), sighting 20%, gunnery 8%, the step 8% (23 µs a tick, unchanged). A trace's first 90 s: `Matchup.Judge` 21% of the sim thread, the captains' fall-back 8.6 s of it (every own force within 150 km judged, a moment's cache), `JudgedNear` 3.4 s, the commander 4.9 s | the AI on workers planned (`docs/battle/workers.md` W9-W15): thinks from state to commands, outputs only, spread over the ticks; the force's judgement the admiral's |
| 2026-11-02 | `scenario jutland --play`, 0-8 workers, after W9-W14 | 299.9 / 269.5 / 211.2 / 185.3 / 163.7 s on 0 / 1 / 2 / 4 / 8 workers, one hash. Every tick a moment since W12: knowledge built once a moment was built 20x a second (the tactical picture 6.3 of 117 s traced); a captain's scratch read before written leaked the previous ship's doctrine; an inline job's shuffled order overwritten by one started inside it | the tactical picture and held groups keyed by `Picture.Version` and a period; each ship's scratch seeded; `Workers.CanDispatch`. `shipgen scenario --hashes` finds where two runs part. Left serial: the admirals' thinks (29% at 8 workers), smoke upkeep (11%) |
| 2026-12-22 | `scenario jutland --play`, 2 workers; three 12 s trace windows; the game drawn | 815.8 s (211 s on 2026-11-02), hour by hour 273x down to 36x: the admirals 70% (565 µs a tick, was 50), captains 8%, the step, contacts and sighting 7.5%, the commander 5%, damage 3.5%, gunnery 3%, smoke 2%. 82-89% of the admirals' time is `DeployStep` -> `TacticalPicture.MainBody` -> `ForceMeasures.Enemy`: since AL5 (c346ad8d, 2026-11-17) each build of the tactical picture (one a side a game second) measures its groups through `ForceMeasures.Ref`, both fleets' references, kept for one moment only. Counted: about nothing before contact (the cache holds), then ~4.2 ms a `Ref` and ~5.5 ms a build in the fight, ~33 cache misses a build, the key holding every ship's rounds and condition. The step and sighting cost a call what they did. The game: 273x over its first 78 min, the render thread's CPU p50 0.66 ms a frame | not fixed. Candidate: the references kept for a period (the allocation's own is 60 s) rather than a moment, about 45% of the fight's sim thread; the groups' own strengths another 12-15%. Changes the battle: the balance panel after |
| 2026-12-23 | the row above, fixed | `ForceMeasures.Yardstick`: the references the enemy's groups are measured by held for `AllocationPeriodMs` (60 s), worked out again when a ship or a group comes or goes | the Jutland 815.8 -> 360.1 s (another battle; a light balance panel beside it for the first 81 s), the slowest hour 36x -> 83x. The admirals 565 -> 103 µs a tick (50 on 2026-11-02), 29% of the play; the ships 19%, captains 17%, the commander 12%, damage 8%, gunnery 7%, smoke 5%. Left: what remains in the admirals, not traced |
| 2026-12-23 | `scenario squadrons --play --workers 0` traced; `roll --cost`; the Jutland | gunnery 30% of squadrons, 12% of the Jutland (449 µs a call): 58% of it was the sea's motion (`RollSea`: roll, pitch, the sea against a ship's points), a sine or five a wave over 768-2,304 waves, 12% the shells' falls (`BallisticTable.Fall`) | `Wide` (Sim.Core): four at a time, sines of our own on exact FMA (the runtime's vector ones estimate, and differ by CPU); a wave and its opposite share their sines. Roll 28.6 -> 4.1 µs, pitch 37.4 -> 4.5, against all her points 291 -> 23, a fall 0.055 -> 0.025; the same bits with FMA, AVX or every intrinsic off; the old answers to 4e-15 once both take the series near 0 (the old took 1 there: up to 2e-10 off). The Jutland: gunnery 12.5 -> 4.4% (174 µs a call), damage 10.3 -> 7.0% (flooding asks the same sea). The same question is still asked 2-5 times over (sister ships in line): a cache would now save under 1% of a battle, left |
| 2026-12-23 | the admirals: two 12 s samples of the Jutland, and calls counted and timed over a whole one | 27% of the play (98 µs a tick), some 90 s. **The refuge of a unit turned away** (`MatchupJudge.FallBackShip`): 32 s, 117,137 searches, 910,707 groups judged (7.8 a search), every second for as long as she runs, 78% of them the refuge she had a second before. Each unit's own judgement (`JudgedNear`) 24-42% of the samples, the deployment's look at the enemy's main body 11-15%, disposing 7-23% (regrouping's `ForceMeasures.Of` reckons both fleets afresh at each force's moment, every 10 s: the 2026-12-22 row's fault again), the torpedo watch 7-8%. **A trap:** the samples put 21-30% on `Monitor.Enter_Slowpath`, under methods that take no lock; the one lock asked often (`AttackerAgainst`, 15.5 million times) timed at 1.1 s of the whole play: count before believing it | the torpedo watch asks whether a contact runs in before whether she's an attacker (every battle bit for bit the same). Not done, each changes the battle a little: the refuge kept while it's still a match and searched for afresh every 15 s; regrouping by the held yardstick |
| 2026-12-23 | the row above's refuge, fixed | the force a unit falls back on held for `FallBackThinkMs` (10 min; command.md 5.1c item 4), the search in order, its job on the workers gone | a Jutland's searches 117,137 -> 311 (the ones after a unit's first: 81 by the period, 19 for an enemy on the way); three Jutlands side by side with three of the old rule: 542 s against 612 s on average (11% less, other battles, both slowed by the load) |
| 2026-12-23 | regrouping (`Regrouping.Pass`) by the held yardstick; an old and a new Jutland side by side, the fleets' references counted and timed | `ForceMeasures.Likeness`: a squadron's strength a ship and speed alone, against the references held for 60 s, in place of all its measures against fresh ones | references worked out afresh 6,978 -> 2,739 (18.2 -> 5.0 s), the held ones 1,764 -> 1,771; the Jutland 291 -> 275 s, the same battle bit for bit (state b647d4faa022bd7f; 6 regroupings both); the admirals 51.1 -> 40.9 µs a tick |
| 2026-12-23 | the processor's cache counters (`tools/cachetop`), a minute of the Jutland from 45 s in | nothing changed: **a flat profile, no hot spot.** The sim thread runs 2.05 instructions a cycle; of 1,000 instructions 12.5 reads miss L1 and 3.6 miss L2. What misses cost, by a fit over the methods: some 15% of our code's cycles (rough). A Jutland held to the 96 MB L3 half of the 7950X3D got no further in 70 s than on the 32 MB half (253 and 260 game minutes), so the L3's size doesn't matter. **A damaged ship's turn is a few big reads** (storage.md): `DamageSystem.Step`'s first touch of her misses L2 109 times in 1,000 instructions, `Flooding.Step` after it 1.1. The most L2 misses: the captains (13% of the sim thread's, 18% of the workers'), then `MatchupGun.Chosen` (6%). **Windows' maths library (`ucrtbase.dll`) is 11% of the sim thread**, `exp` about a third of it, `atan2`, `log`, `sin`, `cos` next. The workers are waiting in the runtime for 59% of their cycles (0.1 instructions a cycle: their 250 µs spin between dispatches) |
| 2026-12-23 | the row above's maths library, replaced (`Maths`, docs/battle/maths.md): 883 calls in the sim and the ship generator | done for the same bits on every PC; a call costs about what the library's does or less (ns, ours and Windows': `Sin` 3.4 and 4.8, `Exp` 3.2 and 3.4, `Cbrt` 4.7 and 10.9, `Pow` 8-11 and 11, `Atan2` 6.5 and 8.7; `Asin` and `Acos` slower) | an old and a new Jutland side by side 385 and 357 s (not the same battle: the last digits differ) |
| 2026-12-23 | the captains (docs/battle/captains-layout.md): work counted, then CL1-CL5; an old and a new Jutland side by side | the passes over every ship gone (who's due, who fires on whom kept as lists), a captain found by index, star shell asked in the dark only, a candidate a row, the record in two (328 bytes to 192 and 136) | the Jutland 343 -> 328 s, the same battle bit for bit; the captains 89.0 -> 71.5 µs a tick, their preparation 11.0 -> 0.5 |
| 2026-12-23 | how often a captain weighs his targets (CL6): the guns' think (`Aim`) timed by how many are in reach | targets held 30 s or till something's new; the challenge's own quick look for a stranger, where it had gathered and ranked every candidate each second (19 µs of a think with somebody in reach, more than the picking's 17) | a guns' think with 1-5 in reach 34.5 -> 17.8 µs, 6-20 63.5 -> 24.5, over 20 72.0 -> 49.6; with nobody, nine thinks in ten, 2.9 as before. Little of a Jutland: 332 and 348 s, another battle. **The samples had said choosing targets was 40% of the captains' time: timed, it wasn't** |
| 2026-12-23 | **the coarse tier:** `scenario jutland --play --tier coarse`, 2 workers; every event timed by kind and by whether it falls on the minute, then the AI, the damage step and the fleets' measures in parts (stopwatches in a scratch copy, the same battle bit for bit) | nothing changed. 82.7 s for the 14 hours, 610x (414x to 1,085x by the hour); 39.2 s on 2026-10-27 (J7, another battle: the AI then 13% of it, 5 s, now 36%, 30 s). **Only 29% of it falls on the minute marks** (26 s, 31 ms a minute); the rest is work at a finer rhythm between them. By part, of a timed 88-91 s: **the fleets measured afresh 13 s** (the allocation thought over 989 times at 12 ms, 729 by its clock and 260 as units came or went; the fleets' references worked out 3,894 times, 8 s of it); the commanders' own thinks 8.5 s (1,679 at 5 ms, some of those measures in them); **the water 13 s** (767,000 steps, 81% of them 1 s after the last though J6 lets them stretch: 31% of the steps kept to a second are within twice `FloodSteadyShare`'s allowance, 24% over 20 times it; the sea coming in is mostly the largest flow, not looked into); the smoke 14.7 s (the young steps every 3 s, the minute's 5.6 of it); gunnery 7.3 s; star shell 2.4 s (a lay solved every tick of a task, 240 µs); waking the AI every 50 ms for a commander who thinks once a minute some 3.5 s (1.01 million wakes) | 0, 2 and 4 workers side by side 127, 108 and 97 s: they help little here. **The samples put 9 s on clearing memory in the flooding and the firefighting: timed, 0.2 s** |
| 2026-12-23 | the row above, acted on (coarse.md "Coarse made coarse") | a commander woken when he's due, the jobs thought over every 5 minutes (60 s) or when the units or their tasks change, the water at longer steps in coarse | the coarse Jutland 82.7 -> 58.0 s, each alone (870x; another battle, bloodier: 50 v 71 lost, so rough); side by side 104 and 72 s. The commanders' probe 24% -> 12%, the allocation 989 -> 371 times (one before the water's last change), the water's steps 767,000 -> 291,000. Fine: 316 and 319 s side by side, no faster, in a bloodier battle (its commanders' probe 20 s -> 6 s, its damage steps 15 -> 24 a game second). **Next in coarse, of 58 s:** the damage 14 s (470,000 steps of ships burning, one a second), the smoke 12 s, gunnery 7 s, the commanders 7 s |
| 2026-12-23 | coarse: a burning ship's fires every 5 s, not every second (`FireCoarseMs`; coarse.md) | the row above's next; the fire's model already went by its step's length | the coarse Jutland 58.0 -> 50.9 s, each alone (990x; another battle), side by side 69.9 and 62.6 s; damage steps 14.4 -> 6.4 a game second, 26% -> 16% of the run. The smoke is now the most of it, 25% |
| 2026-12-23 | coarse: the smoke laid in longer pieces, filed every 6 s, merged sooner (coarse.md "The smoke in coarse, cheaper"); copies of the field beside the one played, fed and asked the same | the lines' light as far from the fresh smoke's as fine's is | the smoke system 13.6 -> 4.8 s of a coarse Jutland (27% -> 8%); in the same battle, its questions with it, 16.9 -> 7.3 s. **The whole hardly shows it yet:** four seeds side by side 274 and 268 s, 50.6 and 60.3 s for the first alone, the new battles being bigger fights (more shells, hits and damage steps); one battle's size swings the time more than this. Next in coarse: the damage, the AI and gunnery, by the size of the fight |
| 2026-12-25 | the GPU at 4K, 120 Hz, in watts, parts knocked out | the hull's shadow marched up to 256 steps a pixel through empty air (238 W for one ship lying still); the smoke's noise worked out ~21 times a pixel for each puff over it | ceilings over the height map (`Mips.Ceilings`, the same picture), the noise baked once a frame (`FlowTile`), the smoke field lit at half resolution: a deck fire close in 271 -> 135 W, the Jutland 212 -> 130, a ship lying still 238 -> 101. Left: the puffs' overdraw at 8 samples; bare sea is ~78 W |
| 2026-12-26 | **a scenario's load** (the Jutland in the game, paused): the game's own lines, a trace, `shipgen load`, stopwatches in a scratch copy | since 2026-10-25 a load had gone from 2.6-3.5 to 7.4-8.8 s. **Most of it was the JIT's first code**: the 53 designs build in 1.6 s of one thread warm, 4.7 cold, and the guns' tables were made one by one while placing. In the work itself: `TopView.FloorAt` held each gear spot against every edge of every deck; `HullForm`'s end stations took two powers each, one at a time; a flight's integration one at a time; the matchups' profiles and tables on one thread. **Traps:** the sampler put 40% on `PollGCWorker`: GC settings changed nothing; more builder threads than 8 still don't help | the JIT kept off a load ("A load: cold code" above); four flights and four stations at a time (`Maths.Exp`, `Maths.Pow` on vectors, the same bits); floors by height and edges by row (`FloorMap`); section exponents shared between hulls; each class's tables, girder and gas made as soon as it's compiled (`ScenarioLoader.Prepare`); matchups on all cores. The Jutland asked for to running 8.3 -> 1.36 s (`dotnet build`) and 0.84 s (release), its art in 8.4 -> 1.95 and 1.6; Tsushima 1.8 -> 0.63 and 0.31. Designs, SVGs, bakes and the tables byte for byte the same; a whole Jutland the same battle at the same speed (state 2b30542810352c49). A release is 154 MB, 51 more. Left: the bakes wait on the GPU; `HullForm`'s nested search is the most of a warm design |
| 2026-12-26 | **the art of a load** (the row above's left-over): each part of a bake timed in the game and with no window, stub shaders | a bake's submissions waited in the game's own queue behind its frames: on one thread 8 ms to submit a tile and 12 for its fence, against 0.6 and 1.3-2.4 with no window. `shipbake.frag` held every sample against every edge of its outline (a deck's has some 500). Every op was drawn in every tile. **Trap:** the card starts a load at its idle clock (780 MHz of 2,805) and gets to speed half way through it, and waits differ threefold by it: alternate the builds, a pause before | the bakers have a device of their own (`GpuBaker.DeviceForBakes`: what they bake comes back through the CPU anyway); long outlines' edges filed by strips (`GpuBaker.File`); ops clear of a tile skipped; the resolve kept to what's read back; the mips a pixel or more at once (`Mips`). The Jutland's art in 1.85 -> 1.58 s (`dotnet build`) and 1.56 -> 1.25 (release), a third less thread time; all 161 ships' bakes byte for byte the same. Not done then (the next row pipelines it instead): a ship's tiles in one submission (art loads while a battle runs, and long submissions would hold its frames up). Stubbing the resolve's AO or the noise saves next to nothing now. `SDL_SetGPUScissor` stops SDL's debug layer now and then with several bakers at once: a viewport does the same |
| 2026-12-26 | the row above's round trips: all of the Jutland's art on one thread, no window, by how it's submitted | waiting on every tile 605-670 ms, never waiting 255-270, four or sixteen tiles a submission no faster. **The submit call is 0.04 ms; the round trip is 0.7**, and the GPU keeps up with one thread recording | the bakes pipelined (`GpuBaker`): one baker for the app, a thread that records and submits and one that waits and copies out, six tiles in flight; the builders hand a ship over and take the next, her mips made when she's back (`ShipClassRegistry.Hold`). One recording thread that copied out as well was no faster than eight bakers: it was the bottleneck, 0.65 s of work. The Jutland's art in 1.23 -> 1.09 s (release, four runs each), the builders' thread time 4.9 -> 3.15 s, one set of render targets for eight; the world runs some 0.05 s later, the builders busy beside its placing. The same bakes byte for byte (161 ships). More than 8 builders still don't help. Left, all of it work: recording 270 ms, copying out 250, both threads busy most of the 0.45 s; the mips made on the GPU would spare the builders theirs |
| 2026-12-26 | **the game itself** against the sim alone, one Jutland replayed headless probe by probe; plain build and release, 1440p and 4K, the table and close to a ship, pinned and not, fine and 3,000x | the user saw less of the sim's gains in play than the benches showed. The drawing isn't it: a snapshot's filling and publishing is 2% of the sim thread, the render thread 1-2 ms of a frame on its own core, 4K costs the sim 5%, a tiny window saves nothing. **Windows throttled it**: the same exe did 15:15-15:30 at 243x in one run and at 189x kept out of focus, a run that lost the focus on its way fell from the one to the other, and headless benches always ran throttled. **Traps:** single runs before that was found differed by 30% with no cause in the code; a release looked 40% slower than a plain build over a stretch that was only its warm-up | Asked not to throttle: unfocused 189 -> 233x over that quarter hour, headless 14:00-15:31 301 -> 398x. **Taken back out of the game the same day** (the user: out of focus it should give way); `shipgen --full-speed` asks, for measuring. `shipgen replay --cost --from --workers`; `-frametimes=@` restarts the world's figures too and waits for the scenario; the speed by quarter hour. Left, of the fight 15:30-15:50 (217x, 2 workers, so short of the 240x gear at its worst): the admirals' thinks 32% (serial, 72 us a tick), the captains' 28%, the ships 9% and sighting 9%; 4 workers 247x, 6 254x (all at full speed) |
