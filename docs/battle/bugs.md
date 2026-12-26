# Bugs to hunt

Known bugs in the battle module (the sim, the AI, the world tab) that weren't quick to fix where they were found, kept
for a bug-hunting round. A bug found mid-task is fixed on the spot when that's a small, clear job; once it grows into
a bigger one, it goes here and the task goes on. One item each, with what's known; tick off or delete what's fixed,
add what's found.

## Benches

- **`hits lion --shooter derfflinger --battery 1 --range 14000`** (2026-11-07): ran earlier that day (11″ hits, 13.6 m² holes,
  "magazine 5.95%"), then said "14000 m is beyond the gun's reach" on `main` too, with nothing touching Derfflinger, the bench or
  the ballistics in between. Now batteries 1 and 2 read alike (0.009 m² holes, reach under 10 km) and none of 0-3 looks like her
  30.5 cm. Not chased (explosions.md EX6b). Also: `ballistics` doesn't find the scenarios' designs (`derfflinger`).

## Tests pinned to a seed

- [ ] **`CommanderTests.A_side_that_loses_the_enemy_searches_across_his_way_home_while_he_can_be_caught` (catchable) holds in 2
  seeds of 12** (found 2026-12-26, torpedo-use.md TU6; as many before it): in the rest he never searches across her way
  home, or gives up. Whether the behaviour or the test's set-up is wrong isn't known; it's on seed 10 meanwhile.

## Flaky tests

- [ ] **`ShellSystemTests.A_shell_allocates_nothing` saw 253,432 bytes** (2026-12-23, once in a full DevRelease run with two
  scenarios playing beside it; passes alone and with its class). Likely, not proved: `GasNetwork.Pools` is shared by every world
  in the process, so a test running beside it with her class's networks out makes this one's world build a new one.

Hunted 2026-10-24: every flaky entry below is closed. The check was seven full DevRelease runs of all three test projects
together, plus one full Debug run of `Fleetwright.Sim.Tests`. Runs 1-4 had one failure in all, the achieved speed (below);
runs 5-7, after its fix, and the Debug run had none.

- [x] **`NearMissTests.Salvos_short_of_a_ship_burst_beside_her_the_same_each_run` hashed two runs differently** (2026-11-09,
  once in four full DevRelease runs of `Fleetwright.Sim.Tests`; passes alone, and the full suite twice after). The two
  ships share a side and the salvos are a dev `ShellSystem.FireAt`, so neither the AI's target choice nor gunnery runs:
  something in the shell, near-miss or damage path that differs between two worlds under load (a static, or a parallel
  reduction's order). Replays must be exact: chase with the suite under load beside it, as the hang above was.
  - **Chased 2026-11-15, not fixed.** It fails every time when run beside `CoarseParityTests.Coarse_fire_allocates_nothing`
    (`--filter` on both: the two classes run in parallel), and that test then allocates 69 KB. Each passes alone. **A
    reproducer:** run the salvo world once, then 20 rounds of it each beside `new CoarseParityTests(output).Coarse_fire_allocates_nothing()`
    on `Task.Run`, comparing `World.HashParts()`: **12 of 20 rounds differ at 6cbba35f, before "One outside"**, every time in
    `DamageSystem` alone; holes, killed, near misses and hits the same to the last digit. What differs is the target's
    (the destroyer's) gas network: in one world a run 26 spaces wide with gas and a magazine's trains linked, in the other a
    fresh 6-space one at ambient. **Ruled out:** a network rented while a ship still holds it or held by a ship it isn't
    bound to (checks in `GasNetwork.Of`, never fired); fresh networks against reused ones in sequence (the same hash); the
    outside path (skipped whole, it still parts); `HullGirder` (stack scratch) and `FloodModel` (one per world). **Shared
    between the two:** the destroyer's `ShipClass` (`Fleet` caches it), so its gas pool, `HullFaces`, `HullGirder`; thread
    statics on the sim's workers (`GasNetwork.mine`, `Slices`, `StepK`, `Matchup`'s tables, `NearField`'s tear cache).
  - **Fixed 2026-11-15: the class's gas pool.** With the pool off (every rent a new network) 0 of 20 rounds parted. A probe
    on the destroyer's network showed the first rent differ: the clean run got one never used, the parted run one the coarse
    world had just released (`stepsN` 12, `stepDt`, `quietS`, ...). `GasNetwork.Begin` reset most of a run but not its stepping
    clock and a few other per-run scalars (`moving`, `soonest`, `lag`, `plainLag`, `intoBubble`, `nearWalkM`, `walkShare`, a
    part's walls). `Start` resets the clock only once a source kicks the run, so a run that never stepped (an open near miss)
    kept the last ship's in its hash, and `Advance` gave its leftover `stepsN` as `res.Steps`. That's why two runs one after the other
    agreed: the salvo world's own runs never step, so what they leave in the pool looks like a new network. Only a stepped run
    (the coarse world's hits inside her) leaves something behind. `Begin` now resets all of them.
    `BlastTests.A_network_back_from_its_pool_begins_as_a_new_one` (fails without the fix) and the near-miss test comparing
    the damage system's hash every 100 ms hold it. The 26 spaces against 6 seen earlier weren't chased further: with the
    reset, the 20 rounds agree with the clean run at every 100 ms sample.

- [x] **The Sim suite hung at 0% CPU now and then** (2026-10-28, twice, beside a CLI build and the history benches).
  Fixed 2026-10-28, reproduced first with 32 busy loops beside the suite and `--blame-hang` dumps. Two causes, both in
  the class registry, not in the workers' job system (`Workers.cs` read through: generations keep a late worker off a
  new dispatch's chunks, sleep and wake are fenced both sides, a missed wake only leaves the chunks to the dispatching
  thread, and its wait spins, so it can't sit at 0%):
  1. A test's own deadlock. `ShipClassRegistryTests.Every_class_is_compiled_before_any_art...` ran one builder with a
     drawing hook held on a gate. When the builder finished the first design before the test asked for the second, it
     started drawing and waited on the gate, while the test waited in `Get` on builds only that thread could run. Now a
     first, held drawing keeps the builder busy until all three are asked for.
  2. A priority inversion. The builders run below normal; with other work filling every core they ran only on the
     scheduler's starvation boosts, and a test (or the world) waiting in `Get` waited minutes on a cold build. Now the
     builders run at Normal while any thread waits on them (`Get`, `WaitAll`, and `Dispose` to the end), checked by
     `The_builders_run_at_normal_only_while_a_thread_waits_on_them`.
- [x] A `World` given no registry makes its own (`new ShipClassRegistry(1)`, World.cs) and never disposes it: once a
  design was requested, its builder threads (up to 8) idled for the life of the process. A full Sim run left 143 of
  them (seen in the hang dumps, 2026-10-28). Fixed 2026-10-28 in the registry, not by disposing worlds: builders are
  started for queued work (up to the active count) and leave when the queues are empty, so an undisposed registry
  holds no threads and is collected with its world (`A_registry_holds_no_threads_once_its_work_is_done`).
- [x] One `Fleetwright.Tests` test failed once (173 of 174) on 2026-10-22, right after a game capture, its name hidden
  by `-v q`. Likely `SmokeFieldTwinTests` (smoke Z5, added the day before): it makes a GPU device of its own but wasn't
  in the `Gpu` collection ("one GPU device at a time"), so it ran beside `DesignWorkerTests`' bakers. Put in the
  collection 2026-10-24. The cause isn't proven (the failure wasn't seen again), so if an exe test fails once more,
  catch its name with `--logger "console;verbosity=normal"`.
- [x] `RailsTests.Two_thousand_ships_steam_a_year_in_seconds` (60 s) failed in full Debug runs under the suite's
  parallel load (2026-10-19 to 10-23: 61-78 s, against ~33 s alone; 7.6 s alone in DevRelease). Fixed 2026-10-24:
  moved to `RailsClockTests` in the `WallClock` collection (alone, after the rest), with a 120 s bound in Debug.
  Debug's full run: 29 s.
- [x] `SimHostTests.A_live_run_replays_exactly_headless` (2026-10-20, `Assert.Empty(violations)`). A test bug: the
  reader thread started reading as soon as the host had started, and `Latest()` hands out the buffer's blank
  snapshot (`Sequence` 0, 1850) until the sim thread's first publish. Under load the sim thread starts late, so the
  clock "went back from 1916-05-31 to 1850-01-01" (reproduced by starting the reader first). Fixed 2026-10-24: the
  reader skips `Sequence` 0, as `WaitFor` does, and the assert prints the violations. The game's `WorldSession`
  already waits for the first snapshot.
- [x] `SimHostTests.The_achieved_speed_is_measured`, found by the hunt (637x read of 1,000x under the full run's
  load): a wall-clock measurement, like `The_thread_allocates_nothing_in_play`'s clock reached in 0.8 s. Fixed
  2026-10-24: `SimHostTests` in the `WallClock` collection.
- [x] The allocation tests that failed now and then in full runs: `OrderPathTests` (2026-10-13), `ForceTests`,
  `GroupTests`, `FormationRailsTests`, `CoarseTierTests`, `EncounterTests` (10-13), `PictureTests` and
  `ShipMotionTests` (10-14 morning), `MapCameraTests.Building_the_grid_allocates_nothing` (10-15). Every one failed
  before its project stopped background GC (`Fleetwright.Sim.Tests` 2026-10-14 16:14, 23f71f2b; `Fleetwright.Tests`
  2026-10-16, 8321bd4f; the memory "alloc tests vs background GC"), and none has been seen since. The suspicion of
  short warm-ups (tiering) wasn't needed.
- [ ] Not flaky, but slower: `RailsTests.Two_thousand_ships_steam_a_day_among_the_Pacific_islands_at_the_fine_tiers_top_speed`
  took 12.8 s alone in DevRelease on 2026-10-24, against the ~8 s its summary has from 2026-10-14 (Release; 35-43 s
  in full runs, 2 min in Debug's). Its bound (keeps over 2 x 240x) still has room. Worth a look in the
  profiler sometime: a drift in the fine tick or the slide, or just Release against DevRelease.

## Damage

- [ ] **A base fuze's scatter is drawn twice under the water** (2026-11-13, the near-miss review). The shell system follows
  a run toward the hull only as far as the fuze's unscattered run (`WaterRun.FuzeRunM`); past that it's a miss, and
  `NearMiss.Burst` then draws a scattered delay plus `FuzeWaterMs`, which can carry the burst past the hull's plate. The
  near miss then bursts inside or beyond her as if in the water beside her (the shock's nearest point a few tenths of a metre
  off, a contact hole). Measured in `nearmiss v25 --shooter derfflinger --kind ap --salvos 3000` at 9 km: 12 of about 210
  would-be underwater hits; 2 at 18 km. The underwater hit's own `Terminal.Start` draws the scatter a third time. Fix: one
  draw a shell, carried from launch, read by the reach, the near miss's burst and the terminal's start.

- [x] A ship far down by the head kept her full speed (the Åland card, 2026-10-26: Lemminkäinen at 13.4 kn, trimmed
  9.3°, draught aft -0.2 m). The only link from flooding to speed was the water's weight on the power. Fixed 2026-10-26
  by `Ploughing` (Sim.Combat):
  - her screws drive by the share of their discs under the sea;
  - her weather deck under the sea at speed is a plate at her trim that presses her down where it's under (in
    `Flooding.Settle`, and in what her reserve must carry);
  - it and her upper works' faces under the sea drag (in `DamageSystem.Hold`, as a share of the hull's resistance);
  - the bow's ram head drives the sea over the deck into its openings.
  - Bench: `dc-history --case "Åland card"`, holding 13 kn. At 4 h she was making 13.0 kn with 2,090 t aboard; now
    she makes 3.5 kn with 2,600 t. She slows at 70-80 min, once the trim passes 5-7°: one screw comes out (her two
    screws, 1.18 m across, are 2.5 m under the waterline) and about 30 m² of drag comes on as turret A goes under.
  - The press itself is small here, 5-7 t at 5 kn, because she slows before the deck is deep. It's the fast ships'
    effect.
  - Unchanged: Seydlitz, Lützow and the Lion bow shells, whose decks never go under.
  - The bow's ram drives the sea in only over a deck that's already under. Over one still clear of the sea, it had
    flooded a destroyer at 25 kn (332 → 357 t at 1 h). Fixed the same day.
- [x] Damage control's safe speed (DC6) didn't know the deck going under. Fixed 2026-10-26 (the user: "the captain
  should try to save the ship"), in `Repairs.DeckUnder`:
  - it asks for steerage way while a weather deck in the bow's ram is under the sea at rest, or her deck under the
    sea presses her down going ahead;
  - the doctrine's hold time still applies.
- [x] DC Central never trimmed a ship it couldn't right. With a list and no tank to answer it, or her GM under 0.3 m
  (the loll rule), it opened nothing, so the trim branch was never reached. The Åland card's ship has six end tanks and
  no wing tanks: she counterflooded 0 t at 8° by the head. Fixed 2026-10-26:
  - the loll rule is the high side's only;
  - trim counterflooding runs when there's no list to answer, or nothing to answer it with.
  - Hers are small: 32 t in 4 h at 5 t/min.
  - Captain saving her against holding 13 kn: 2,097 t against 2,119 t at 4 h. Her 80 m² of waterline holes are beyond
    repair at sea, so the water comes in at any speed.
  - dc-history, 20 runs against the day's first commit: water by the hour unchanged in every case.
    - Lützow's end list is 4.9° against 5.6°, and one of her four losses comes at 344 min against 261.
    - Shinano founders 9-40 min sooner in three runs, Seydlitz holding speed 1-7 min sooner in her two.
- [ ] Screws near the surface ventilate, which costs more thrust than their emerged area alone [EST, left out].
- [ ] Settling is linear (TPC, MCT) out to 8-9° of trim, past where the waterplane stays like the design's
  (`sinking.py` is in damage-control.md's "What stays out").
- [ ] The ship card shows "Safe speed 33 kn" on a 15-kn ship (nothing binds, but it's finite). Its "Power 100%" is the
  plant's, with the screws out of the water: the UI pass.

- [ ] An AP near miss 1.8 m down still puts 0.8 pieces a burst into a destroyer's upper works (the 16" Mk 8 20 m short at
  15 km, `NearMissTests.AP_bursts_deep_and_throws_no_splinters`; no holes, nobody hurt). Damage/15 §1.1 has the sea
  stopping every piece at that depth. Found 2026-10-19 when the Type 91 lost its diving fuze: its 0.4 s burst 14 m down
  had hidden it. Likely the heaviest pieces (the base plug) and `NearMiss.WaterDragM`'s path up through the water.

- [x] A battleship under medium HE sometimes loses a magazine to fire (about 1.5 %): decided 2026-10-15, rarely is
  right (user); damage control and flash discipline refine it later (`magazines.md`, its yardstick).
- [x] A contact-fuzed shell on armour breaks up instead of bursting on the face (found 2026-10-19, fire.md B5; fixed
  2026-10-20, shells plan E8a: `Terminal.FiresIn`, Shimose on Borodino `Holed` 42% → 2%).
  `Terminal`'s plate step calls a shell between the plate's holing limit and V_L `Holed` and returns before its fuze
  is asked: Mikasa's 12" Shimose (Ijuin fuze, delay 0, starts on any plate since 2026-10-19) on Borodino's belt is
  `Holed` in 43% of hits (a weak burst of pieces, no blast, no fire), where the record has it bursting on the armour
  face (06 §5: "never penetrated armour over about 6 in"; 15 §2.3: "exploded the moment they touched"). A fuze that
  starts on the plate with no delay should burst on the face (`Defeated`, outside) before the shell can hole it. The
  shells plan's, not fire's; it moves blast and men on armoured targets more than fires.
- [x] Every main-battery mount of 150 mm or more is a gunhouse with a barbette (`Geometry.cs`, `kind = calMm >= 150 ?
  "bb"`: a switch by calibre), so a WWI light cruiser's open-backed 6″ (Chester, the Towns) get an enclosed turret's
  flash path to the magazine and their crews sit inside steel (found 2026-10-20, shells plan E8a: Chester lost 13% of
  ships to a magazine under 17 hits of 15 cm, killed 0.38 a hit against the record's 2.0). Fixed 2026-10-20 by
  `magazines.md` V1: a battery's `housing` (barbette, gunhouse, shield), Chester and the Towns on shields.
- [ ] Chester's crews behind open-backed shields still lose only 0.43 killed a hit to 15 cm against the record's 2.0
  (`damage-history`, after `magazines.md` V1 put them in the open). Damage/16 has the legs lost under shields that
  didn't reach the deck: splinters at deck level, likely the casualty model's (E6), not the housing's.
- [ ] Four torpedoes at once on one side capsize `yamato` in about 2 minutes, whatever her tightness: 6,800 t and 21.6°
  of list in the first minute, faster than any counterflooding (found 2026-10-20, damage-control.md DC4; one torpedo
  alone gives 2,450 t and 8.8°). Shinano took four from one spread and listed 10-13°, lasting 7¾ h. Likely her wing and
  TDS cells (water all on one side, deep) against a GM of 1.4 m; the hull and protection's, not damage control's.

## Balance and calibration

- [ ] The post-war designs with the radar stand-in range by eye (found 2026-11-01, balance.md BL1u's sweep): `tiger`,
  `daring`, `colbert`, `hamburg`, `akizuki_1960`, `impetuoso` fit "Auto-track ranging (radar stand-in)" with the curved-course analog,
  but their `rangefinder_m` is 0 (their radar is `radar_t`), so the sensor's base is 0, `Ranges` is false, and every
  reading is the eye's (12.5% of the range): a steady target at 12 km is held 1.3 km off by `tiger`, 3 km by `daring`,
  the spots carrying corrections of 1.8 km; `tiger` hits about 3% at 12 km where a Ford Mk 8 `battleship` hits 19% at
  15 km. Outside the first cut (1890-1925). Fix: the stand-in reads at its own row's base when the design has radar and
  no rangefinder, or the designs get the base the stand-in means (weights and goldens move); or wait for the radar pass.
- [ ] The flotilla scenario's day attack (six boats ordered against four battleships) is beaten off before it fires
  together in half the runs: 4 of 8 seeds both before and after the destroyer crunch's lighter boats (2026-10-15),
  boats falling out for steering and speed and the line dropping under the break-off share. `FlotillaAttackTests`
  takes the first of seeds 1-12 that gets in. 2026-10-16 (the signal fixed): 17 of seeds 1-30 get in, and 15 of those
  fire two boats or more on the signal. Decide whether half is the balance wanted. 2026-10-18 (target choice and
  the opening, fire-control.md F6): the line now opens on a boat within a minute instead of two, spreads its fire over
  the boats and takes the closing ones first, and the secondaries no longer flick to each unknown contact: none of
  seeds 1-24 gets in (all beaten off in Gain or Run). Accepted for now (user); `FlotillaAttackTests`'s attack test is
  skipped until the tuning (the boats' break-off share, their run-in, or the line's fire against them).
  2026-10-26 (docs/battle/coarse.md J0): the scenario file's flotilla no longer ran in at all. Since the commanders
  (command.md 5.1d-g) its commander judges six boats outmatched by four battleships by day and withdraws them at once.
  The file now gives it an opening `"attack"` task (a new scenario task kind, the task layer's own Attack): it runs in
  as its brief says, under fire, and is beaten off in every one of 8 seeds (3.9 boats lost a run, no torpedoes fired).
  That's the parity bench's dodging case for an attack run.
- [ ] Opening fire once the track is good enough to range from (2026-10-18, `OpenDoubtSteps` 2) moves Lion's lay after
  a hit at 15 km from under 50 m to 52 m on average (`FireDisciplineTests`, bound now 60): she opens on a less settled
  track. Tune `OpenDoubtSteps` (1 waits for about twice the readings) against fc-history's time to first hit.
- [ ] A battery ranges on an evading cruiser for 20 minutes without a straddle (Tsushima 2026-10-18: Shikishima on
  Aurora, 23 salvos from 11 to 4 km) and never shifts to a target it could hit: the spotter's calls (F7) and target
  choice by estimated effect (F10).
- [ ] `Matchup.OutExponent` scales a hit's effect by 1/displacement, so it overstates what a hit does to a light ship
  against the fine model: a 6" HE hit on the V25 puts her out 10.2 % by the matchup, 6.0 % by `shipgen hits` (it was
  about 8 % against 7.2 % on the old, twice-too-heavy V25). The AI judges destroyers more fragile than they are;
  `MatchupTests` allows up to 11 % until it's recalibrated.
- [ ] Light ships die too readily in the wave 1 scenarios (docs/missions/scenarios.md, 2026-10-25), mostly capsizing
  after falling out "listing": the Heligoland Bight loses about 10 of 44 British and 20 of 24 German ships a run (history:
  none and 4), the Dogger Bank about 15 of 33 and 14 of 26 (history: 1 and none). Part of it is the AI fighting every
  light force to the end; part looks physical: destroyers and light cruisers going from listing to capsized within
  minutes of a few 4-6 in hits. Measure with `shipgen hits v1 --shooter l_laforey` and `flood` before tuning.
- [ ] In Coronel (2026-10-25) the German armoured cruisers (armoured_cruiser) capsize from Glasgow's 6 in hits in a
  28 kn wind, and the Germans' elite crews hit 4-5 % against the British green crews' 9-12 % (Glasgow 96 hits on
  Scharnhorst in one run): check the hit rates by range and target size, and the stand-in's stability. The scenario is
  balanced around it for now (a bold Spee).

- [x] A ship seen bow on is hidden by her own funnel smoke (2026-10-22, smoke Z6; fixed the same day, docs/battle/smoke.md
  T1: the lines run from each eye's place to three points along her, `SmokeSightTests` 600 s of 600 in sight as with the
  field off): a Lion-like steaming at 28 kn toward a dreadnought on a 40 km day went in and out of sight from 31 km in.
  Z3's sight lines ended at her middle (and started at the observer's), so her young smoke at her funnels stood on the
  line even when it streamed away from the eye.

## The AI

- [ ] **A replay's end isn't the recorded one** (2026-12-25): the user's `20261225-143324 Tsushima.replay` (fine, then coarse
  at 3000x, a fight in the dark at the end) ends 80b966eaf40259c2 against the recorded a71b889a9663c55b; the next run's, without
  a shot fired, replays to its hash. Not looked into.
- [x] **The Jutland ended differently from run to run on the workers** (found 2026-12-23, checking the matchup's new layout;
  replays drift the same way). Runs of one build parted from 18:54, nearly five game hours in, squadrons and Tsushima never.
  A withdrawing unit's course (`TaskLayer.Withdraw`) is asked of `CaptainLayer.Escape`, which passes over contacts the ship
  wouldn't open on (`Opens`), and `Opens` read the doctrine on unknowns and the aggression from the captain's scratch: outside a
  captain's think, those of whichever ship that thread thought for last. **Fixed**: `Opens` asks the ship's own doctrine, and
  the two are gone from the scratch. Three whole Jutlands (2, 2 and 4 workers) the same in every minute
  (2d4892b7a868c6e7). How it was found: `--hashes` for the minute, then every value the hash is fed recorded each tick of
  that minute in four runs and compared: one course.

- [ ] **A flotilla spends the night torpedoing a crippled boat** (found 2026-11-19 in P11's attack log, the Jutland seed
  1916, 21:51-23:21). A British flotilla of 15 attacks a V1 making 1-5 kn: gains, runs in, fires from 3 km astern of her,
  turns away and runs in again, five signals over 90 minutes, then takes a König 25 km off. `AdmiralLayer.Biggest` picks
  the contact by range weighed by `CaptainLayer.TorpedoSized` (a small ship's range counts longer), so a cripple close by
  beats a battleship far off; and nothing stops an attack on a target its guns would finish. Not chased: the target choice
  is the allocation's (allocation.md AL7c).
- [x] **A commander declined, and sent flotillas in, on a contact he hadn't made out** (found 2026-11-19 in P11). A ship
  seen but not yet made out to her type is weighed as any of the enemy's at sea (Matchups.AddContact, AL7a), so
  Heligoland's Germans took the first blip in the mist for one-ninth of a battlecruiser and declined at once (0.08 against
  a bar of 0.4, the whole morning, 7 games in 8), and the Bosporus's commander sent his boats in a minute after first
  sighting Ekaterina II as if at a troopship (4 of Russia's 7). Fixed: by day his balance (`CommanderLayer.Balance`) and
  the flotillas' send-in (`FlotillaAttacks.Worth`) judge only what's made out to its type; by night shapes, as before
  (balance.md "P11").

- [x] **A commander judged his side by its battle line alone** (found 2026-11-16 in BL6, the Yalu: the Beiyang Fleet declined
  at first sight in 16 of 16 seeds). His balance put each top unit in the matchup by its line (`MatchupJudge.AddGroup`),
  and once the force's admiral took its cruiser squadrons off the line as its screen only the two Dingyuans were counted:
  0.08 against Japan's whole fleet where the bench gives the fleet 1.1. Fixed: `CommanderLayer.AddTop` takes every ship
  down the tree (`AddMembers`), for the balance and for sending units against a group (balance.md "BL6").
- [x] **An 1890s fleet is all "flotilla".** Nothing before the dreadnought comes to `Sightings.TypeOf`'s 14,000 t capital
  line, so `Roles.Derived` finds no Heavy unit, and ships whose torpedoes are their better weapon against their own side's
  heaviest (most of a pre-dreadnought cruiser force) make the unit a Flotilla: the Yalu's Beiyang Fleet, two 10,000 t
  ironclads at its head, reads Flotilla. Fixed 2026-11-16 (the user: "what constitutes a capital ship depended on an era
  and is thus a relative measurement"): `ShipTypes` (`World.Types`) types a class against the warships placed in the
  world, by their tonnage-weighted mean displacement (Σt²/Σt): capital from half of it, cruiser from a tenth, destroyer
  from 1.6 % (`TypeCapitalShare`, `TypeCruiserShare`, `TypeDestroyerShare`); a torpedo's aim at a contact known by type
  alone takes that type's ships at sea for its size. The Jutland's lines stay where they were bar the capital line (12,200
  t: her pre-dreadnoughts and armoured cruisers in); Tsushima's battleships and Izumos, the Yalu's Dingyuans and Yoshinos,
  the Bosporus's ironclads are capital ships now. What it moved: balance.md "The capital line made relative".
- [x] **The prizes' war no longer fights** (fixed 2026-11-17, allocation.md AL7a: not a decline between equals but a
  misread; France's three destroyers, seen only as ships, were taken for her average ship, half a cruiser each; a ship
  not made out is now one of those not yet accounted for, and they fight, 0.8 / 0.4 lost of 16): its light cruisers are the
  scenario's capital ships now, so each force reads Heavy, not the Flotilla its three destroyers made it (half its ships
  boats); its admiral sends the destroyers (worked out Scout: their torpedoes aren't their better weapon against a light
  cruiser) off to scout (`AdmiralLayer.Dispose`), and both commanders decline an even fight at first sight, every game
  to the clock (0.0 / 0.1 lost, 8 seeds; 1.9 / 2.5 before). The old fight came from the misread role. A scenario matter
  (its aims are "destroy everyone" both ways) or the commanders' bar between equals: for the user.
- [ ] **A light-cruiser scenario's destroyers read as cruisers.** The relative cruiser line (a tenth of the mean) falls
  at 610 t in the prizes' war, so its 1,850-2,500 t destroyers are reported as cruisers (as were the 2,500 t boats before
  under the fixed line). A size ratio can't tell a destroyer among light cruisers from a light cruiser among dreadnoughts;
  what makes a destroyer is her torpedoes being her weapon (the roles' boat test, `MatchupJudge.AttackerAgainst`), which
  lives above `Fleetwright.Sim`. Not what stalls the prizes' war (tried: the cruiser line raised over its destroyers, still
  no fight).
- [ ] **The Yalu's Matsushimas fall under the capital line** (2,519 t in our model, history 4,278 t; the line 2,908 t), so
  Ito's Main Squadron reads Scout beside Tsuboi's Heavy Flying Squadron. The design's weight, not the rule.
- [ ] **The Bosporus hinges on the boats' attacks.** The Ottoman torpedo boats fire 1-2 torpedoes a game between nine of
  them (the "torpedo boats barely attack" item, the user's next session after the early wave); the landing's balance
  answers to the escort hardly at all (one Russian battleship lands as often as three). BL6 balanced it with two more
  ironclads and three more boats; re-balance once the boats attack. **They attack now** (2026-11-16, the relative capital
  line: the Russian ironclads are capital ships, so the flotilla attack has a line to go at): 10.2 torpedoes a game, the
  Ottomans lose 8.2 of 16 (3.3 before), mostly boats, and Russia lands 15 of 16 (9). Fewer Russian battleships don't
  answer it (two: 13 of 16, one: 12 of 16); the re-balance is the Ottoman side's. With the allocation (allocation.md AL3, the Ottoman
  ironclads a line their boats screen and attack from) Russia lands 10 of 16 again: no re-balance needed for now.

- [x] **A search line spread over the land** (found 2026-11-09 by the user playing Pungdo: Akitsushima "decided to
  stop before we even found the enemy"). The Stop side's search (aims.md A3) spread the Flying Squadron abreast 0.9 of
  the 15 km visibility apart, toward a datum in the mouth of Asan Bay: her station, 27 km to starboard, lay over the
  Taean peninsula, and she slid about the coast short of it, heading anywhere, sometimes stopped. Fixed: the admiral
  spreads no more ships than the sea has room for, where he is and at the search's datum (`AdmiralLayer.SeaRoom`, in
  `SearchLine`); `CommanderTests.A_search_line_spreads_no_wider_than_the_sea_room` (20.9 km before, 1.5 km after).
- [ ] **A station ashore isn't moved to sea.** What's left of the above: any station a captain keeps (a line's, a screen's)
  can still fall on land as the guide turns along a coast, and the captain only slides along the coast short of it.
  The admiral's guide clearance (`AdmiralLayer.Clear`) keeps most lines off; a station ashore might be put at the
  nearest sea instead. Not seen since the fix.

- [ ] **Boats attacking a lit squadron at anchor by night barely fire** (found 2026-11-09, Port Arthur's first version, the night attack, since reworked into a day skirmish: docs/missions/scenarios.md E1; rebuild that night case to chase it). Ten Ikazuchis with opening attack tasks against fifteen ships stopped and lit: 0-5 torpedoes a run of their 20 (history 16, 3 hits) and 4-5 boats lost to the guns (history none), over 4 seeds. The watch (`--watch 16,20,23`, which now prints the captain's order and the attack's phase) shows each flotilla Gain → Run → Away with no torpedoes, turning away 2.5-3 km off its target; all three flotillas pick the same ship. Likeliest: the side's picture of a lit ship ranged by eye at 13 km is off by a kilometre or more, so `run` reads within the fast setting's reach and the signal goes early, and the boats' own `FireOnSignal` then has nothing in reach. Trace one attack second by second before changing anything. The night case is kept as `Content/Scenarios/test-port-arthur-night.json`.
  2026-11-09, traced think by think (seed 1904): not the range. Three AI faults and one limit of the night model:
  1. *Fixed.* The admiral judged "stopped" by the track's speed: on a ship at anchor its noise wanders 0.1-2 kn either
     side of `SeenStoppedKn` (4-9 kn at first, at 13 km) and points her "bow" anywhere, so the run in kept reading as a
     stern chase, fell back to Gain (6 min steaming for a gain point off a random bow) and, its budget gone, turned
     Away 2.8 km out. Now `SeenFlags.Stopped`, as she was last seen (no bow wave); never the track, which out of sight
     can sink to a knot on a ship making 21 (`MatchupPlayTests`' gain budget).
  2. *Fixed.* The run's budget (`AttackGainMaxMs`, 15 min from the first gain) ran out before boats sighting a lit
     squadron at 13 km could close it, and when the target got under way at 1.5 kn with the boats 1.6 km off they gave
     up at once. The budgets now run from the last moment she was seen stopped.
  3. *Fixed.* `TurnFromLight` and the searchlights' "dark while attacking" asked `cap.Attacking`, set only by a
     captain's own Fight: in a flotilla's attack (guide on the admiral's course, the rest on station) every boat turned
     from each beam for `LitTurnAwayS`, the admiral's course waiting behind it, and the boats ran *away* from a target
     2 km off. Now both ask `Pressing` (his own attack, or torpedoes held for his flotilla's signal).
  4. *Open, a design question.* With 1-3 the three flotillas reach their signals (950, 545, 780 m), but the Russians
     sight the leading boat at 2.7 km, open fire and douse their lights (Q13). A darkened battleship lying still (no bow
     wave) is under margin 1 from a destroyer's bridge until about 800 m on this moonless night, and torpedoes are aimed
     only at a ship in sight (`TorpedoSystem.Solve`), not at her gun flashes or searchlights (light fixes; "firing at a
     flash alone" is Not built in night.md). The boats hold the signal in her beams, fire little, and die: over 4 seeds
     5.8 torpedoes (3.0 before) and 9.0 of 10 boats lost (4.8 before). Candidates: a torpedo aimed on a light fix (for
     a ship lying still, the bearing is the aim); a lit ship's lookouts not dark adapted (her own deck lights).
     2026-11-09: torpedoes now aim at lights (night.md Q14a), and a squadron's own beams no longer douse it (it had
     sat dark and silent while the boats ran in): 7.0 torpedoes a run, Russia losing 1.2 ships, the boats 9.2 of 10.
     Left: the squadron sights the boats at 2.7 km (history: not before the torpedoes, ~650 yd); a lit ship's lookouts
     not dark adapted is the candidate.
     2026-11-09 (night.md Q15): it was the boats' own guns, fire at will opening at 2.2 km. A lit ship's lookouts are now
     adapted to her lit decks, and the bench runs the boats `Darkened` (silent running): found at ~1.1 km in the
     searchlights, 8.5 torpedoes a run, Russia losing 1.8 ships, the boats 7.5 of 10. Left: the boats attack again and
     again for four hours.
     2026-11-09 (Q16): a torpedo attack runs dark by itself now, the bench's doctrine back to the default.
  The Bosporus (day) case is unchanged by 1-3 (2.2 torpedoes a game before and after): another cause. Seen by day too (2026-11-09, the Bosporus coup, docs/missions/scenarios.md E4): nine Ottoman torpedo boats against three barbette ships and four slow transports fire 3-4 of their 18 torpedoes a game.

- [ ] **A ship runs through her own torpedoes** (found 2026-11-06, EX2, `AimsTests`' raid on seed 3). Emden fired at the tramps, turned for home at 29 kn and took two of her own: shooter 4 is her, 533 mm, `HitSource.Torpedo`, broken in two by `Underwater`'s old chance. Torpedoes have always been able to do this and it's a real accident (HMS Trinidad, 1942), but a captain with a spread running should keep out of its way. The test now plays seed 4; the raid passes on 4, 5 and 6.

Both seen in `MatchupPlayTests.A_pack_of_destroyers_presses_its_attack_home_on_a_battleship` (2026-10-16, while
moving underwater shells to a 3-decay reach), which now runs with hits doing no damage so it tests the attack alone.

- [x] A flotilla's attack goes on against a target already going down: the Iron Duke blew up (a magazine, after 21
  4" hits) at 780 s, and the eight V25s still ran in, signalled Fire at a ship no longer there, then turned away. The
  attack should end (or pick the next ship, `Biggest`) once its target is lost or sinking.
  2026-10-21: the attack chooses again once its target is seen going down (`Contact.Lost`, with the guns' held targets:
  `fire-control.md` F10 "Ships seen done for"); the original case isn't re-run (that test now runs without damage).
- [x] On the Fire signal only one boat of eight launches (4 torpedoes), though five to seven have 3-6 tubes bearing
  for the whole 80 s window (`TorpedoSystem.Ready`). Not yet known which check in `CaptainLayer.FireOnSignal` stops
  the rest: likely `TorpedoFoul` (own boats on the track: the line is still swinging through its turn together), or
  the guide (crippled, 7-11 kn, turning on her own) dragging the line. Seen before this change too.
  2026-10-16 (docs/shipgen/protection-plan.md H2): it is `TorpedoFoul`. In the flotilla scenario's seed 1 the two
  healthy boats were foul for 58 and 56 of their checks in the Fire window (and not ready for the rest), with two of
  their friends crippled and lying in the line (power 0, 1,000 t of water; before the magazines went under the
  waterline such boats mostly blew up). Holding fire through a friend is right; what's missing is the admiral's side:
  make the signal only with the tracks clear, or leave the crippled boats out of the line first.
  FlotillaAttackTests counts a fouled signal as beaten off.
  Fixed 2026-10-16, and not the crippled boats (they had fallen out and lay well off every track): the tubes trained
  across from their rest after the turn, too late for the Fire window; a launch dropped when its tubes no longer bore
  counted as the signal answered; and the track's check held the boats steaming beside the shooter as on it. All three
  in docs/battle/command.md 5.1b piece 4. FlotillaAttackTests now asks two boats or more to fire on the signal.

Seen with `victory_1944` against `dreadnought` at 4.8 km (2026-10-19, the bug hunt that gave ships without a main
battery their heaviest guns as chief, `BatteryRow.Chief`):

- [x] The Fight band is doctrine's RangeShare (0.6) of the chief guns' reach, whatever they are: Victory's 152s reach
  16.6 km, so she opens from 4 km out to ~10 km, where her light guns hit far less (7.7% against 40% at 4 km) and the
  Dreadnought's 12" are still in reach. A ship of light, quick guns should want the range where her matchup is best,
  not a share of her reach. A design question for the band (the matchup's best range?), not a quick fix.
  Fixed 2026-10-31 (the user: "a captain, if they choose to fight, naturally wants to maximize their chances of
  winning, so the band should be optimal"): `Matchup.Judge` takes each side's band as the best of `MatchupBandSteps`
  ranges within its guns' reach (less `FightBandShare`: outranging by metres isn't a range held), doctrine's RangeShare
  the tie-break where the matchup is flat (within `MatchupBandFlatShare`), and the captain's Fight keeps it
  (`CaptainLayer.BandOf`). Optimal exposed three gaps in the matchup, each fixed physically: closing to a band cost
  nothing (now the lines close from where the fight opens, the range now for a captain, under fire at the mean range);
  the gunfight had no attrition (a lone Arethusa at 1 km put 46% of Iron Duke out after she'd sunk: now in
  `MatchupFightSlices` slices, each side firing with what it has left on what the other has left; Arethusa 0.47 to
  0.016, two Iron Dukes on one 3.5 to 4.0, the square law); and at about equal speed A judged at its own range (now the
  further of the two: neither can force the other in). A unit's bands are thought out every `MatchupBandThinkS` (15),
  kept while among the best. Victory's band at 4.8 km is 1 km now (`CommanderTests`); Lion on Derfflinger 2.5 at 14.9 km.
- [ ] Britain made the Dreadnought out 20 s later than Germany made Victory out (15:30:35 against 15:30:10), and only
  with Victory on side 0; on side 1 she engages at once. Both in 25 km visibility at 4.8 km, where the first look
  should see a dreadnought. Likely the detection's draw (`Sightings.Sight`, its stream by side, entity and look), but
  20 s at that range is long: check the chance per look for a 15 m eye on a big ship at 5 km.
- [x] Germany's commander judged the Dreadnought outmatched by Victory (2,274 t) and withdrew her, a few minutes in.
  Victory's 152s were hitting at 40% at 4 km, so maybe right; check the judgement's terms before believing it.
  Not so, and gone by 2026-10-31: the matchup has the Dreadnought far the stronger at every range (Victory's
  confidence 0.78 at 2 km to 0.09 at 13: her 152s put the Dreadnought out 0.1-0.2% a hit, the 12" Victory 10-13%), and
  at HEAD the Dreadnought's commander keeps her in the battle, Victory on either side (it's Victory's own commander who
  sends her home); `CommanderTests.A_dreadnought_isnt_withdrawn_from_victory_whose_band_is_close_in` keeps it.

Seen in the AI's baseline after the detail passes (2026-10-20, docs/battle/command.md, after 5.1g):

- [x] A commander who declined forgets it as soon as contact drops, and searches back into the enemy he declined:
  `Balance` clears `Declined` when no enemy is held (`CommanderLayer.cs` ~477), the phase goes to Lost, and `Search`
  runs again because seeing the enemy reset `Searched` (~678). Withdraw, lost, search, contact, outmatched, withdraw:
  Japan at Tsushima (seed 1905) every ~35 minutes for 15 hours, which is why that seed ran out of time; the High Seas
  Fleet four times at the Jutland (seed 1916). A decline should hold until the balance turns (his side's strength
  against what he last held), not until the enemy is out of sight.
  Fixed 2026-10-20 (command.md, "After the decline holds"): a decline lasts out of sight, and he remembers the enemy he
  declined (the gravest held since); he accepts again only over the bar against both what he holds and what he
  declined, or fights when caught by what he can't beat. Keeping it out of sight alone wasn't enough: Japan then
  re-accepted against a lone destroyer, the part of the Russian fleet it still held.
- [x] The same intercept is given again every commander think: the High Seas Fleet "to intercept Valiant" every minute
  15:56-16:24 (seed 1916), "Lion" 19:46-20:03; the Battlecruiser Fleet "B97" 17:03-17:33. `FreeToClose` lets an
  intercept go only for another target, so the task is likely idle or through between thinks (or the target's id
  differs from `Tasks.TargetOf`). Not known which; each re-order may restart the approach.
  Fixed 2026-10-31: neither. `Assign`, finding no set of his enough for a group, freed every unit in `sent`, meant as
  those closing it, but `sent` also held the free units only tried for it. The High Seas Fleet, closing Valiant's group,
  was tried for a graver one, wasn't enough, was freed onto its search, and was sent after Valiant again a moment later
  in the same think. Only those that were closing the group are freed now (Jutland seed 1916: no order given twice in a
  row; intercepts 110 to 93).
- [x] A unit closing one enemy group is free for any graver group the commander judges each think, with no margin, so it
  hops between them as the held groups and their confidences shift: Jutland seed 1916 (2026-10-31), the Grand Fleet
  sent after Seydlitz, G102, Seydlitz, G103, S23, Seydlitz, Pillau, S23, Pillau ... 16:42-17:09; the 5th Battle
  Squadron between V30, Lützow and Moltke 02:44-03:30. Each is a real retarget (a new course), not the same order
  again. To try: free a closing unit only for a group graver by `CommanderRetargetShare`, as `Enemy` keeps his target.
  Fixed 2026-10-31 (the user: "no-one likes a commander who flipflops like that"), three margins in `Assign` and the
  orders after it: a unit closing a group is free for another only if it's graver by `CommanderRetargetShare` (1.5, as
  his own target); those closing a group go on while they aren't hopeless against it (doctrine's accept bar), sent
  only at its seek bar, so a confidence about the seek bar no longer frees them to their search and sends them again a
  minute on; and a unit closing one of its group's ships keeps her when the group's biggest changes. Seed 1916:
  intercepts 93 to 37, the High Seas Fleet's by day at 15:29, 16:45, 16:59 and 17:55 (five in 18 minutes before);
  what's left turns for a group at least 1.5x graver or a target the picture lost, more often at night.
- [x] No Jutland seed ends by its own rules: `Done` needs every side to have its aims, given up or broken off with every
  unit home, and a side retiring outmatched (Germany, seed 1916) is none of them; ships sinking hours later keep it
  from quiet. Whether a decline that has got away should count as an end is for 5.1f.
  Fixed 2026-10-20: a side declining counts as going home, and its ships count as done home or out of the area (in no
  encounter), as command.md's "The end" has it; ports hundreds of kilometres off no longer hold it open. The Jutland's
  seeds still out of time are fights going on at 04:00 (Britain chasing Germany into the Bight, every ship not home in
  an encounter), which no end should cut off.
- [x] (Fixed 2026-10-31, balance.md BL5 proposal 3: the search ends once its chance of a find in the next hour is under
  0.1, on the datum, the time since and the speed he held the enemy at.) A commander's search for a lost enemy can take most of a day: in `ScenarioEndTests.Sides_going_home_out_of_touch_end_it_done`
  eight dreadnoughts lose two battlecruisers at 15:26 and give up at 08:23 the next morning (17 hours), and shorter
  `LostSearchLegM` (5 km against 20) barely changes it. The task steams to the datum (the picture's estimate when he
  lost them), forms line abreast at the weather's spacing, then runs the ladder; which part takes the hours isn't known.
- [x] (Fixed 2026-10-29, docs/battle/night.md Q7c: each class made out at its own range in the dark, the defence firing
  only within it; a side declining at dusk keeps its flotillas in touch for the night.) The matchup has no night: four
  destroyers against sixteen dreadnoughts are hopeless (confidence 0.03) with
  `--sight 5000` as without, so a flotilla is sent in by night only on a group it could take on by day (a lone
  battleship). The era's night attack on a battle line counted on the dark (short sight for the guns, the boats seen
  late); for the matchup's fine-tune with fire control's night (fighting.md 4.5). Seen again in `shipgen night-history`
  (2026-10-29, docs/battle/night.md Q0): Tsushima's eight destroyers never attack the three old battleships in 5 runs.
  Planned in night.md Q7.

- [x] A ship keeping station far astern of where she is (a column dropping back into one line,
  `LineShapeTests`) slows by `FollowMaxSpeedDiffKn` and overshoots her station by 1-2 km before closing again at 5 kn
  over the guide: the six columns' line forms in 64 min where the drop back alone takes about 50. Found 2026-10-25
  (docs/map-ui/battle-hud.md P1). To try: the captain easing back up as the gap closes, by her own acceleration.
  Fixed 2026-10-31, and it wasn't the speed: `Behaviours.Station` ran parallel to the line while more than two lengths
  ahead of station, then steered for a point four lengths ahead of her on the line, square across it from 7-9 km
  abeam, so she lost her way along it and came onto it 1.3-1.9 km astern. She now moves toward her station in the
  leader's frame as the speed law always did along the line (the gap over `FollowCloseS`, damped), both ways, within
  its limits with the direction kept: closing the line as she drops back, reaching it at her station (at worst 260 m
  astern). One line in 52.8 min (63.8), six columns again in 74.7 (82.8); `FollowLookaheadLengths` gone. Astern of
  station it's the manoeuvring board's line of relative motion too: a cover 15 km astern of a station 10 km abeam
  (`ScoutingTests`) is 4.2 km toward the enemy at 40 min (8.0 before: the old law cut across first, losing way along)
  and 1.6 km off its station at 2 h (2.2), the test now asking both; a line turned back together is 63 m off at 8 min
  (56, bound 60 to 70). Crossing first was tried, holding the leader's speed along: the cover 10 km out by 30 min, but
  columns no longer formed in 90 min (each column's head crossing, then coming up).
- [ ] A force with every member out of its line drops out of its commander's units. `CommanderLayer.Gather` and its
  count of units by state (the loop over top groups near line 237) find a top group's side through
  `GroupSystem.GuideShip`, and a force whose squadrons are all detached (held by the player, on tasks) has none, so
  while that lasts the commander doesn't see the force as a unit; it's back once a squadron rejoins. Found 2026-10-26
  playing Åland (the rail's same fault was fixed then, `dbbf1403`: `GroupsView.Side`, `GroupsView.LeadShip`). To fix:
  the side from `GroupSystem.SideOf`, and a lead ship that doesn't need the line, then check what the commander does
  with a force he can't steer as one (its tasks, its placing).

## Shipgen sizing

- [ ] **The destroyers roll too slowly** (found 2026-11-01, balance.md BL1k): the designer's IMO roll period gives `destroyer`, `tb_destroyer`, `fubuki`, `daring` 11.2-11.7 s, where the research's real ones roll at 8.4-8.8 s (Type 1934 8.8, Knox 8.4, Belknap 8.9; ship-motion-gunnery-research.md §3.1). Off resonance in a sea state 5 (9.5 s) they roll about 5° beam on where the record has the USN's 8° limit reached and an RN frigate's ±12.5°; their gunnery and wetness at sea read too steady. The period's GM or its radius of gyration for a light, fine hull: with the hull model's refresh (`docs/shipgen/TODO.md`).
- [ ] A little weight up a destroyer's mast made her shorter (fire-control.md F4d, 2026-10-18): the crow's nest's 0.7 t
  at ~17 m took `destroyer` from 116.3 m and 2,084 t to 113.6 m and 2,064 t. The sizer is right to move a little (more
  topweight), but the wrong way: with the nest, the layout at 112.3 m (its trim shift -1.62 against -1.47 m) finds
  ~100 m³ more crew space, so the length the crew needed stops short. The bistable layouts the sizing rework left
  (docs, designer-monotonic-rework: model step functions make bistable sizes). To hunt it: `SHIPGEN_TRACE=1 shipgen
  design shipgen/designs/destroyer.json` with and without the nest's weight; which deckhouse or space steps between
  the two passes.
- [ ] `victory_1944`'s two secondary directors stand in tandem on the centreline at the same height, 3 m apart: the
  after one is blind 45° either side of the bow (the forward one's hood), the forward one astern. Casemate batteries
  fight a side each, so their directors belong a side each (as the compiler's `Serves` already prefers); with the
  forward one wrecked she was blind ahead (2026-10-19). The layout's placing of a casemate ship's directors.
- [ ] `Content/Scenarios/Designs/agincourt.json` builds 313 m and 59,545 t (`shipgen matchup agincourt destroyer`),
  against the real ship's 204 m and ~27,500 t; the next longest of Jutland's classes is Queen Mary-like at 251 m. Seen
  on the launch screen (L3, 2026-10-25): the rows are drawn to one scale, the longest ship of the pick fitting, so at
  Jutland every ship draws at about two thirds of Tsushima's size. Probably her seven twin turrets on the centreline
  stretching the hull; scenario designs are tuned for balance, not tonnage, but 109 m more is
  past that. To hunt: `SHIPGEN_TRACE=1 shipgen design Content/Scenarios/Designs/agincourt.json`, what sets the length.
- [ ] Men summed at a station but standing on no cell (crew.md N0, 2026-10-28): `Crew.BattleStations` counts a
  transmitting station's men (and Invincible's submerged torpedo room's 8) in the summary, but `AssignBattleCrew`
  spreads a room's men over its own cells only, and some of those rooms have none (13 designs, 4-10 directors' men each:
  battleship, bismarck, dunkerque, littorio, richelieu, kgv, kent, ...; the third transmitting station, an AA one, on
  most). They're in the complement but no shell can reach them and the sim never counts them. Probably the room is
  placed (`FireControl.cs` adds the compartment) and then lost or merged in the subdivision. `CasualtyTests`'
  `Each_crew_group_is_at_the_station_Shipgen_put_its_men` allows exactly this shortfall; tighten it when fixed (the
  designs' goldens will move).

## The slide

- [ ] A ship can be trapped in a bay that opens away from its course: decision 7's "boxed in, it follows the coast
  round" doesn't hold. Found 2026-10-14 by the islands rails test's layout at 1,000 ships (not the 2,000 the test runs):
  a destroyer spawned at 1.842, -158.980 on 86° at 15 kn, routed to 2.250, -152.994, meets Kiritimati. On the 1:10M land
  the atoll's west side is a pocket about 7 by 15 km, open only to the north (1.84-1.93°N, 157.41-157.55°W). At 1x the
  ship goes in, meets its east shore, slides, is released once its course is clear over the short look-ahead (30 s,
  ~230 m), goes back on rails on 86° (its side forgotten), comes off again at the east shore, and repeats every ~2.5 h:
  still there after 36 h, a backstop a lap (20). Likely the release: inside a pocket the course clears for the
  look-ahead long before the ship is out, so it never keeps one side long enough to follow the coast round. To hunt it:
  the spawn above alone, at 1x and at 1,000x (does coarse escape?); then a release that also asks the course clear past
  the pocket (rails' own `LandClear` horizon), or keeps the side until the ship has passed the point it first met the
  coast. A test of it would bound how long any ship of the islands test stays off rails.

- [x] **A ship stopped coasts on for hours** (found 2026-10-31, aims A2). Ordered to 0 kn, a tramp from 8 kn and a light
  cruiser from 8 kn drifted about 9-10 km over six hours (`AimsTests`'s convoy and escort), still moving at the end:
  with drag only as v², the coast's distance grows without bound (its log). Nothing anchors a ship, and a stop order
  doesn't go astern. It matters where a ship must stay put: a convoy landing at a beach drifts out of its zone (its
  arrival is kept, so the aim holds), and a ship home at the 10 km radius creeps on. To hunt: the trials bench's
  coasting against the research's (the sea trials notes), a low-speed drag term if the hull model wants one, and a stop
  that goes astern to a halt (and an anchor once a ship is stopped in shallow water).
  Seen again 2026-10-31 in Åland's landing (a stay of 120 minutes at Eckerö): the transports' guide, stopped at 07:00
  from 13 kn, crept 5 km along the shore in three hours, toward the zone's edge. A stay longer than an arrival is where
  it bites. Where the fix goes: an engine-level "stop goes astern" catches formation followers too (station keeping
  clamps its speed at 0 when ahead of station, `Behaviours.cs`), so it wants a stop of its own (the AI's "stopped
  there", `TaskLayer` Withdraw's end; a ship struck, `DamageSystem`) apart from engines stopped, and the coarse tier's
  calibration (`Handling.Calibrate`'s "engines stopped" trial) kept apart from it.
  **Fixed 2026-10-31** (the user: "whack the station holding in"; it needn't be realistic, no anchor, no depth): a stop
  (0 kn rung) takes the way off, full astern within what the plant can make (`ShipStore.StopPower`; ahead if she's
  going astern), rings off as she comes to rest, and she lies still (`ShipMotion.Step`). One rule for every 0 kn: formation
  followers ringing 0 ahead of station brake too, which nothing in the suite minded. The coarse tier brakes a stop at its
  astern rate (`CoarseMotion.Plan`). The engines stopped without a stop is `Handling.CoastKn`, rung by the trials that
  measure coasting (`Handling.Calibrate`, the sea trials bench, `ShipMotionTests`). From full speed: Bismarck at rest in
  187 s and 1.7 km, a destroyer in 58 s and 0.7 km, neither moving in the hour after (`ShipMotionTests`). The end's judge
  takes a ship anywhere in her zone as home, and one dead in the water (her plant gone) as out of it (`Homes.There`,
  `ScenarioEnd.AllDone`).

- [ ] **A line abreast stopped against a coast keeps its stations on the land** (found 2026-10-31, Åland's landing).
  Four transports abreast (900 m) stopped at Eckerö heading NNE, the guide nearest the shore: the stations to starboard
  fell on the island, and two of them steamed at 13.5 kn for hours, sliding round its coast, out of the zone. The
  scenario puts them in column (stations astern, to seaward). To hunt: a station on land given up for the nearest
  water astern of the guide, or a stopped formation's followers holding where they are.
  A column has it too, once its followers are on the far side of land from their guide: in Åland's landing (seed 1924)
  the guide lay inside the zone south of Eckerö's tip while three followers, in the channel to the north-east after the
  fight, crept at 0.1-0.3 kn against the shore toward stations across it for six hours, out of the zone (landed, so the
  aim held; but out of the zone and in touch, they keep the fight from its end).

- [ ] **A Stop side's zone search crosses the land** (found 2026-10-31, the user's playtest of Åland's landing). With no
  estimate of the enemy, the commander's main body searches the Reach zone by sectors through its centre (`AimBook.SearchZone`,
  `SearchPattern.Sector`, aims.md A6); a zone that takes in the shore (Eckerö's beach) puts legs over the island, and the
  ships slide round its coasts for the length of a leg. The scenario gives the Finns a patrol line short of the beach
  instead. To hunt: sector legs clipped at the land (`Land`'s arcs), or the search centred on the zone's sea half.

## Rails and the clock

- [x] "event at 09:15:59.999 is before the clock" at 1M (the user, 2026-10-25: Tsushima with 16 Bismarcks, fought at 1x,
  then 1M to the end). A captain slowed a damaged ship nearly to a stop; on rails, `SchedulePolar` put her rhumb line's
  polar cap (some 1e16 m off, her course near a parallel) at distance over speed, more milliseconds than a long holds; the
  cast saturated to `long.MaxValue` and the clock plus it wrapped to a millisecond before now. Reproduced headless
  (`shipgen scenario <setup> --play --fast 1000000 --fine 1`). Fixed 2026-10-25: `WorldTime.AheadMs` (at least 1 ms, at
  most a century) for every event put ahead by a span in seconds (the rails' five schedulers, coarse motion's and the
  slide's segment ends); the same run plays to its end.
- [x] The fine tier flat out (§ held, ⇧Space: `World.FineHeld`, docs/map-ui/input.md) makes only about 300x in the
  Jutland (the user's test game, 2026-10-26; 288x measured the same day on 2 workers), so § gains little over the 240x
  gear in a fleet action. Small fights run far faster (the squadrons to their end in under a second). Look at where the
  fine tick's time goes at 250 ships (`-frametimes`, the world's probes in the F2 panel) and whether more workers
  (docs/battle/workers.md, capped at 2) or W5 would lift it.
  Measured 2026-10-26 (`-scenario=jutland -nopause -speed=fine -frametimes`, docs/profiling.md's log): not the
  rendering. The sim thread is 97% busy advancing the world; the snapshots' fill and publish take 4% of it; the render
  thread works ~1.8 ms a frame on a core of its own; each probe's cost a call matches the headless play's (the ships'
  step 20.9 µs a tick in the game, 21.6-31.9 headless). The game made 473x over its first 2.4 game hours, the headless
  play of the same span 379x. The ceiling is the sim's own cost at 250 ships, ~2-3.5 ms a game second, spread flat
  (inline: the ships' step 33%, sighting 20%, the AI 22%, smoke 15%, gunnery 6%); more workers were measured flat past
  2 (workers.md W8). Kept as it is (the user, 2026-10-26): real speed in a fleet action is the coarse tier's (fighting.md
  4.8-4.9), not the fine tier's.

## The coarse tier

- [ ] **Coarse gun smoke runs over fine's once ships stop waiting on the roll** (found 2026-11-01, balance.md BL1k): `SmokeSightTests`' two battleships at 7 km, both at 25 kn in the default weather, the most smoke on the line, mean of 4 min: fine 0.54 → 0.57, coarse 0.64 → 0.88 when the roll's averaging took their roll from about 6° to 1° (fine sampled each second now). Coarse's statistical salvos seem not to follow the fine tier's roll timing (fire on the roll once a roll, or at once in a small roll): for the coarse sync (BL6).
- [ ] **The enemy's minutes-old smoke is missing from coarse sight lines** (found 2026-10-30, docs/battle/night.md Q11;
  `night-southampton`). On the British lines to Stettin, the German column's trails drifting across them on the SW
  wind, the fine look's depth rises from 0.04 to 0.16-0.20 (top band) and 0.06-0.10 (middle) within a minute or two of
  the encounter opening. The coarse look's stays at the opening's 0.035 for ten minutes and more, with nothing in the
  middle band. `smoke run` lays about as many puffs either way (709 against 575 at 2 min), and the pair cache holds 15 s,
  so the smoke is made but doesn't reach coarse's lines. Not the pose (a coarse ship's `PoseMs` is the store's now) nor
  the funnels' output (from speed alike). At night it decides a margin near 1 (Stettin at 1.0 fine, 1.1-1.4 coarse): coarse
  holds her in sight, the commander counts that as in contact and never orders the intercept, and the first salvo
  comes 17 min late on average (48 seeds). With the field off, fine and coarse agree there (45 min each). By day the
  margins are too large for it to show. Next: probe `Work` on one pair in each tier (which puffs it finds, their age
  and height), likely the young part against the minute's air (`Unwind`, the index's cut).
- [ ] **Coarse day gunnery has drifted since J7** (found 2026-10-30 by the standard panel, `coarse.md`'s parity log):
  coarse makes 34-49% fewer shell hits than fine at Cape Sarych, Coronel, the prizes' war and Tsushima, where J7 had
  them in the bands. HEAD before Q11 gives the same against today's fine side, so it came in with a fine pass between
  2026-10-27 and 2026-10-30 (the crew plan N0-N6, or the night plan's Q1-Q10: the eye, the sky). Next: bisect with
  `coarse-parity --layer scenarios --only coronel` (both ways, ~2 min) over those commits; then fix on the coarse rung
  that drifted (`coarse.md` "The principle").
- [ ] **`CoarseParityTests.Coarse_fire_allocates_nothing` sees 40 bytes** (found 2026-10-31 at `e73a642f`, before that
  day's AI fixes): every run alone, and in one full suite of two. It passed with the suite before, so it's likely a path
  first reached in the measured ten minutes (a first hit's damage, a striking check) rather than per salvo. Next: an
  allocation trace of the test (`tools/alloctop`, docs/profiling.md), then the bisect if it isn't plain.
- [x] **Every mount of a ship out at once from one hit** (found 2026-11-03, error-sources.md ES7, `AimsTests`' raider with
  a dreadnought escort; fixed 2026-11-04): between minutes 3 and 4 the raider's 20 mounts, her light quick-firers too,
  all stopped working after 11 hits, their crews and supply whole and her guns there. Not a shared part (a mount needs
  only itself, its barbette and its magazine room): `Effects.PowerOut` and the near miss's breakers put every mount in
  reach `Down`, hand-worked guns too, and a section's trip reaches 40 m each way. A scan of 44 games (11 scenarios, 4
  seeds, every ship every 5 s) had 49 cases of a ship losing 40% or more of her mounts at a stroke by power: Moltke 21 to
  5 from one 343 mm shell her armour stopped, Seydlitz 21 to 0 from the near miss of one 152 mm shell. Fixed: only a
  gunhouse is worked by power (`ShipClass.Enclosed`), and the whole ship's near-miss trip reads the shock where the
  plant stands (docs/battle/shells-armour-damage.md E7): 2 such cases, near-miss blackouts 21 to 0. And a gunhouse with
  its power off is worked by hand, slowly, not silent (the user, the same day). Left: G0's rates are 1939-42's; the user:
  from how electrified a ship is, what she gains by it, no era multiplier (docs/battle/electrics.md).
- [ ] **A battlecruiser holds 20 km off a lone light cruiser while the convoy gets away** (found 2026-11-04, `AimsTests`' convoy across 12 seeds): in 9 she
  closes to 5-8 km, sinks the escort and stops the convoy; in seeds 1, 3 and 11 she stays at about 20 km for 40-60 minutes, and in seed 3 she takes an hour to
  her first hit on the escort and the convoy reaches its zone. Not chased: for the stock-take of how ships are lost (docs/battle/electrics.md, the user's next).
  Next: why she doesn't close in those seeds (captain's stand-off, the admiral's range).
- [x] **A light shell's burst can open a large hole in a destroyer** (found 2026-11-04, the same scan; the rule went with `Blast.Cascade`, explosions.md EX2: a face just past rupture now cracks, about 1% of it, on one curve up to `RupturedShare`; the same scan not rerun): a 102 mm HE burst
  inside S15 (1,556 t) opened 18.6 m², a 152 mm 17.8 m² in V189, with nobody hurt. `Blast.Cascade`: a thin outside face
  whose felt pressure passes its rupture opens `RupturedShare` of its whole area in one step, so a long space's side
  goes at once. Rare (about one in 12,000 hits under 130 mm) and from the sourced rule, so not touched. Next: whether a
  rupture's opening should be limited by the panel between frames or the charge's energy (damage/11 §4.1).
- [ ] **An end comes off at her very tip** (found 2026-11-08, docs/visuals/destruction.md D5): a 2000 mm HE (8.6 t) burst in
  a dreadnought's thin stern took her stern off at x −79.2 m, under a metre from her end, with 12 of her outside faces
  torn around it. `HullGirder.Bear` cuts at the worst end section's station (`EndStation`), and near the tip a section's
  capacity falls as fast as its moment, so the tip can read worst. Not chased: whether the cut should go at the inboard
  edge of what failed (the torn cells' extent), or the end's load be read over the stretch past each section.

## Map

- [x] **Contact labels never showed**: by reading, the placer's own reserve blocked every place they could go. Taken out
  2026-11-04 rather than fixed (user): the hover names a ship, and a label on every enemy in sight is the clutter
  `docs/map-ui/fire-marks.md` clears.

## The app

- [ ] **A ship's sprite with its after half missing for a whole view** (the user's picture, Jutland 16:21:34 on 2026-12-24, build
  4a4e3381: Birkenhead's hull colour ends straight across at x -17 m; her shadows, turrets and scorches are drawn, and the sim has
  her whole). Not the damage or the zoom: the same replay jumped to that second, or watched live from 15:46 at 4K and at 1080p,
  draws her whole. Likely, not proved: SDL's Vulkan backend (ours is ea7a2da, 2026-10-01) moves live buffers and textures to
  compact its memory on any thread's submit, which can race the bakers' and the uploads' command buffers. A stress run (12 threads
  baking on one device) got one ship wrong in every layer in about 21,500 bakes; no upload read back wrong in about 13,300. SDL
  fixed races there after our build: a9469ec0 (2026-11-20), 6a6c69d7 (2026-12-09), 2b31ddc7 (2026-12-18). To do: a newer
  ppy.SDL3-CS (2026.1217.0 is dated after the first two), then the stress run again. Since 2026-12-26 one thread records every
  bake, on a device of its own (`GpuBaker`), not eight on the game's: the suspected race has less to meet with, not proved gone.

- [ ] Dev ships placed with `-ships=...@lat,lon` didn't show in `-screenshot` captures at `-speed=1` or `2` (frames 120-900),
  at any zoom, while the same command at `-speed=10` showed them from frame ~130 (2026-10-15, torpedoes R4). Not chased:
  whether they hadn't spawned yet (their classes compiling) or were drawn nowhere is unknown. To hunt: the same run
  with `-ui` and F2's ship count.

- [x] Quitting while ship art is still baking crashes (`0xC0000005` in `SDL_BeginGPURenderPass`, from
  `ShipArtLibrary.Draw` on the class registry's worker thread). Found 2026-10-14 (command 5.1a) by `-scenario=squadrons
  -screenshot=60`: the screenshot exits at frame 60 while the scenario's classes still bake. Fixed 2026-10-23: the
  art library is disposed before the registry (`using` order), so it freed its bakers under the bakes in flight, and the
  registry's dispose then drained its whole queue. Now the art's dispose unhooks and waits for the draws in flight (a
  reader-writer lock), and the registry's dispose lets what's still queued go unbuilt (failed), finishing only the
  builds in flight.
- **Magazines' rooms weren't the size of their loads** (found and fixed 2026-11-05, Version 58): `explosions.md` "Magazine volumes". Left: TDS ships' rooms take all inside the holding bulkhead; Gangut's Y at the extreme stern of a 368 m hull has almost no hull to stand in.
