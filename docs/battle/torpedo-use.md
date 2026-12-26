# Torpedo use: torpedoes for the ships worth them

Agreed with the user 2026-11-22. Steps TU0-TU5; TU6, TU7 2026-12-26.

**The complaint (the user):** "destroyer flotillas tend to spam their torps quite readily against individual small targets
such as destroyers. What I'd prefer: they should try to use their guns and be careful especially when escorting a force
of heavier ships. Flotilla torpedo attack should be a specific command which the player or a layer above can order
against an enemy formation, and those should happen mostly against formations of heavier ships."

**How we decide (the user):** "We need to make decisions based on data. Anecdotes give a reason to gather the data to
base the decision on." So TU0 measures first, by cause, across the shipped scenarios; each later step is decided on it
and measured again with the same tally.

## The paths that fire torpedoes (as read 2026-11-22, before TU1 and TU6)

1. **Torpedoes at will** (`CaptainLayer.Torpedoes`, `CaptainLayer.Fire.cs`): with doctrine's `Torpedoes` at will (the
   default, `Content/Sim/doctrine.json`), a captain fires at the ship he's engaging, else at any foe in reach whose
   `TorpedoChance` is `TorpedoMinChance` (0.1) or more, the bigger first (`TorpedoSized`). Size ranks targets but never
   turns one down. The chance counts the target's line within `TorpedoLineM` (3 km) as presented length, so a column of
   destroyers presents as much as a battle line. By day the reach is `TorpedoDayShare` of the slow setting's range.
2. **A captain's own attack** (`FightThink`): in Fight, with torpedoes left, he presses an attack if ordered to, in his
   flotilla's attack, or when his unit's matchup has his torpedoes as the better weapon (`MatchupJudge.Attacks`). The
   spread itself still goes through path 1.
3. **The flotilla's attack together** (`AdmiralLayer.AttackStep`, docs/battle/command.md 5.1b): on an Attack order (the
   player's Attack…, A; a task; or `FlotillaAttacks.SendIn`, the side's commander or a force's admiral), or taken up by the
   admiral himself under doctrine's `TorpedoAttack` together when the matchup has the attack worth making. The boats hold
   their torpedoes for his signal.

## What we want

- Torpedoes are scarce: a WW1 boat has two to four tubes and few reloads. One spent on a destroyer is one fewer for the
  battle line. Against light craft the guns do the work.
- **At will, only where a torpedo is worth what it would take kept** (TU1; first written as "where torpedoes are the
  better weapon", which TU0 finding 3 turned down): relative to the enemy held, never a tonnage cut-off or a type switch.
- **Point blank, by the forecast** (the user, 2026-11-22: yes): a night mêlée or a sudden meeting at a few hundred metres
  leaves no time to dodge (Dover Strait 1917). Only a short run makes a light ship worth a torpedo kept for heavier ones
  (TU1). No ship-type rule.
- **Attacks only when sent.** No self-started attack, neither the admiral's by doctrine nor the captain's by his matchup:
  the player or a layer above (`FlotillaAttacks`, the task layer) sends a flotilla in. An uncommanded flotilla is
  judged by `FlotillaAttacks`' `CommanderPhase.None`.
- **Escorts keep their torpedoes for the force.** A unit screening holds them for its admiral's order; its
  counter-attack on enemy boats is a gunfight.
- **The player may overrule** (docs/battle/command.md): his Attack and his "Fire at…" go on any target.

## Steps

- **TU0 The measure.** `shipgen scenario X --play --torpedo-use` (`ScenarioPlay.TorpedoUse.cs`): every spread by why it
  was fired (`CaptainLayer.LaunchOf`: at will, engaged, own attack, ordered attack, the flotilla's signal and whether its
  attack was ordered: `AdmiralLayer.AttackOrderedOf`), the shooter's task, day or night, what she is and what she fired
  at; the chance her captain saw, the range, whether the matchup has her torpedoes as the better weapon against the
  target ("better"), whether such a target was in sight within `FightCompareM` when she fired at another ("near"); the
  hits on the target and on others. `TU_CSV=FILE` appends a line a spread for the panel's totals. Built 2026-11-22;
  baseline below.
- **TU1 At will by the torpedo's worth** (revised by TU0's findings 3 and 4; the user, 2026-11-22: "Opportunity cost is
  the right call. We want the heavy ships to use them if someone brings the battlelines too close"). **Built 2026-11-22**,
  below.
- **TU2 Attacks only when sent**: the two self-starts removed; every AI-held flotilla confirmed to reach
  `FlotillaAttacks`. Measured, with the flotilla and night scenarios watched for attacks that no longer happen.
- **TU3 Escorts hold for orders.** Measured.
- **TU4 The player's side:** the Attack cursor says when the target is one the boats' torpedoes aren't the better weapon
  against.
- **TU5 The panel again** (balance.md's), each scenario's losses beside the baseline; a row in plan.md's status.
- **TU6 Too long a range** (the user, 2026-12-26: "I still regularly see ships firing torpedoes from too long of a range.
  Probably using the fast mode when slow one ought to be used"). **Built 2026-12-26**, below.
- **TU7 Long shots on order** (the user, 2026-12-26: "Let's have them as option for the commander, and thus for the player.
  As in if I want I want to be able to do so to support retreat etc. But they should not be shot willy nilly").
  **Built 2026-12-26**, below.

## TU0 baseline (2026-11-22)

`scenario X --play --seeds 6 --torpedo-use` (the Jutland 3) over every shipped scenario but the ladders and tests: 22
scenarios, 1,964 spreads, 2,873 torpedoes, 158 hits on the target aimed at and 52 on others. The tonne bands go by the
target's full displacement (WW1 destroyers are about twice the record's, docs/battle/bugs.md "destroyer crunch"). The
types are relative to each scenario (`ShipTypes`: Dover Strait's leaders and the Southampton's light cruisers count as
"Capital"), so the cuts are by tonnes:

| path | target | torpedoes | of all | hit % | t struck a torpedo | a better target near |
|---|---|---|---|---|---|---|
| at will | under 1,500 t | 285 | 10% | 6.0% | 63 | 5% |
| at will | 1,500-6,000 t | 1,520 | 53% | 3.6% | 98 | 9% |
| at will | 6,000-15,000 t | 245 | 9% | 6.1% | 543 | 36% |
| at will | 15,000 t and over | 335 | 12% | 11.9% | 4,041 | 9% |
| attack | 6,000-15,000 t | 170 | 6% | 8.8% | 1,045 | 8% |
| attack | 15,000 t and over | 307 | 11% | 4.9% | 1,081 | 28% |

What it says:

1. **The spam is at will.** 83% of the torpedoes went at will. Only 1.4% went in attacks the boats started themselves
   (the captain's own attack, the admiral's by doctrine): TU2 alone would change almost nothing.
2. **Most torpedoes go at light ships, for little.** 63% went at will at ships under 6,000 t, for under 100 t struck a
   torpedo. At will at ships of 15,000 t and over they took about 4,000 t a torpedo, some 40 times as much.
   Heligoland Bight (745 torpedoes, 29 hits) and Åland (262 torpedoes, 1 hit at a median 5.2 km) are nearly all of this kind.
3. **"Better weapon" is the wrong gate for at will.** The matchup's test (torpedoes do more than her guns) is right for
   whether a unit *attacks*. For a spread fired beside the guns it shuts out a heavy ship's own tubes at a heavy ship.
   "Capital at Capital" was 422 torpedoes with 44 hits, the most productive use in the game, and it reads 3% "better"
   because her guns are better still. The question for at will is the torpedo's opportunity cost: what this target is
   worth to a torpedo against what the torpedo is worth kept for the heavy enemy.
4. **The captain's chance doesn't measure hits.** At will, by the `TorpedoChance` the captain saw (day): under 0.2, 1.4%
   hits a torpedo; 0.2-0.3, 4.0%; 0.3-0.4, 1.4%; 0.4-0.5, 5.9%; 0.5 and over (median 0.67), 7.7%. The range says far
   more: under 1 km 30% (night 20%), 1-2 km 16% (8.5%), 2-4 km 6% (3.4%), 4-6 km 1%, 6 km and over none. So a
   point-blank floor on `TorpedoChance` would not pick out point blank. The matchup's forecast (`Matchup.TorpedoHit`,
   fitted in balance.md P11 against `ScenarioPlay.TorpedoTally`) is a second model of the same thing; the captain should
   use that one (one model behind each).
5. **Escorts.** Screening units fired 358 torpedoes. Of their spreads at targets torpedoes weren't the better weapon
   against, 51% were fired with a target worth them in sight.
6. **Ordered attacks at night** were sometimes aimed at a contact made out only as a shape (the Jutland's night, 92
   torpedoes): "better" reads under 0.5 for her estimate, not for what she is.

## TU1 built (2026-11-22)

`CaptainLayer.WorthKeeping`, at will only (not in an attack, nor at the ship he's ordered on under doctrine's "on
order"), beside the old tests:

- **Worth:** what one torpedo fired now is likely to take from her (`TorpedoWorth`): the matchup's forecast of a hit
  (`Matchup.TorpedoHit`, the one model the judgement reads) on her speed as held and her length, less duds, times the
  tonnes a hit puts out as her navy takes her size (`Matchup.OutShare` of `Matchup.TorpedoExponent`).
- **Kept:** that of the heaviest enemy her side holds (`HeaviestOf`, once a side a moment), fired from where an attack
  fires (`MatchupProfile.AttackRangeM`'s range). She fires at will where the worth is at least `TorpedoKeepShare` (0.5)
  of it: a heavy ship's tubes at a heavy ship within reach; a boat at a destroyer only close in while a battle line is
  held; with none held, light ships are what there is.
- **Floor:** a forecast hit of `TorpedoMinHit` (0.04) or better, whatever she is: the long shots at the edge of the
  reach. `TorpedoMinChance` stays for attacks and the flotilla's signal (until TU6).

Measured with the TU0 panel at each step (22 scenarios, 6 seeds, the Jutland 3). The Jutland's 3 seeds swing too far to
read alone (71, 61, 100 and 60 hits across the runs below), so the totals are given without it too:

| run | torpedoes | hits on the target | t struck | without the Jutland: torpedoes, hits, t struck | at will at ships under 6,000 t (no Jutland) |
|---|---|---|---|---|---|
| TU0 | 2,873 | 158 | 2.16 Mt | 1,930, 87, 0.46 Mt | 1,464, 63 hits |
| the worth gate, keep 0.5 | 2,549 | 154 | 1.88 Mt | 1,803, 93, 0.76 Mt | 1,353, 59 |
| keep 1 | 2,290 | 134 | 1.17 Mt | | |
| keep 0.5, floor 0.02 | 2,375 | 198 | 2.57 Mt | 1,622, 98, 0.87 Mt | 1,162, 53 |
| **keep 0.5, floor 0.04** | **1,943** | **166** | **1.67 Mt** | **1,336, 106, 0.84 Mt** | **891, 67** |

1. **The gate alone works where a battle line is held** (the Dogger Bank 114 torpedoes for 2 hits → 66 for 7), and by
   design does little where light ships are all there is (Åland, the Heligoland Bight before the battlecruisers).
2. **Keep 1 is too strict:** the heavy ships' own hits on heavy ships at will fell from 40 to 16. 0.5 kept them.
3. **What was left was long shots:** day torpedoes at will from 4 km out hit 1% (1,040 of them in TU0), often at the
   heaviest enemy held, which no opportunity gate turns down. **The forecast is calibrated** on these spreads (at will,
   both floor runs): forecast under 0.01 hit 0.9%, 0.01-0.03 0.7% (3 in 419), 0.03-0.05 4.0% (forecast 4.1%), 0.05-0.1
   3.6% (7.4%), 0.1-0.2 11.2% (13.8%), 0.2 and over 25.2% (29.5%). So 0.04 is the knee: the day's at-will torpedoes from
   4 km out fell from 1,040 to 211, hitting 3.8%.
4. **Losses** move little; the biggest: Åland's Finns 6.5 → 4.2 of 13 lost (the Swedes' cruisers no longer throw their
   torpedoes away at 5 km), the Heligoland Bight's Germans 6.2 → 4.5 of 16, Cape Sarych's Russians 1.7 → 3.0 of 7. The
   balance panel is TU5's.

**The panel after TU1** (2026-11-29, `torpedo-use/tu1-panel.txt`, before TU2-TU4): 6 of 14 sides within 2x against 8
at the last run (2026-11-21, `allocation/way-home/`), the two out at their bands' edges and within their seeds (Coronel's
Britain 0.8 of 3 against 1.0, the Jutland's Britain 33.8 against 28.0 of a band to 28, four seeds 23-43); the record's loser
lost more in 26 of 44 (25); the Jutland's torpedo hits 11.5 v 8.0 (18.3 v 11.0). The coarse panel the same day
(coarse.md's parity log): 12 fails (27 at BL6), one TU1's own: Åland's Finnish torpedo hits 1.71 coarse against 0.17 fine.
5. **Not touched yet:** the escorts (TU3): the Jutland's screens still fire at will within the gate; and the flotillas'
   own attacks (TU2).

## TU6 built (2026-12-26): too long a range

`--torpedo-use` now also gives each spread's setting, how much of its range the run needed, what became of its torpedoes
(ran out with the target still ahead, or past her) and what the navy's picture held of her; `--first-seed K` splits a
panel's seeds over processes. Before: of 1,394 torpedoes 158 were fired on the fast setting at ships truly out of its
reach (1 hit on the target), and 230 on a true forecast under 2%, past the 4% floor. Four causes:

1. **The tracks were too sure of a steady course** (`SightManoeuvreMs2` 0.05 → 0.3; every contact's, not torpedoes' alone).
   A ship turning, watched by an eye's 20% ranges and sharp bearings: the bearings outvoted the readings and dragged her
   range as far as halfway in (held at 2.0 km, read and truly at 4.1). At 0.3 the tracks' errors match their own sigmas.
2. **The captain took the track as exact.** Smoke or a light starts a track at no speed, unknown, and he read a ship lying
   still, a sure hit at 7 km. He now reckons with her speed and range and their errors (`SpeedAsHeld`, `RangeAsHeld`).
3. **Attacks and the flotilla's signal skipped the floor.** They fired on `TorpedoChance`, which TU0 found doesn't measure
   hits: the flotilla scenario's boats at 7 km, forecast 0. One forecast (`TorpedoForecast`) and one floor
   (`TorpedoMinHit`) for all now, `TorpedoChance` and its settings gone, and an attack closes in to where a torpedo is
   worth firing (`Matchup.TorpedoReachM`). An attack losing boats on the way in signals from wherever one can still get
   to her: without it every boat died with its tubes full (since
   TU7 only once one more boat lost would have it beaten off).
4. **The fast setting was taken to the last metre of its range**, nothing left for her turning away. Now within
   `TorpedoFastShare` (0.65) of it, else the slow one.

| build (20 scenarios, 6 seeds) | torpedoes | hits, others' too | ran out short | fast, out of reach | forecast under 2% | from 4 km out |
|---|---|---|---|---|---|---|
| before | 1,394 | 148 | 9.5% | 158 | 230 | 249 |
| 1 | 1,527 | 124 | 7.1% | 98 | 195 | 312 |
| 1, 2 | 1,428 | 144 | 4.8% | 66 | 133 | 138 |
| 1, 2, 3 | 1,382 | 127 | 4.2% | 66 | 74 | 72 |
| **all, as built** | **1,259** | **125** | **1.4%** | **7** | **75** | **101** |
| the Jutland, 3 seeds, before | 792 | 111 | 6.4% | 41 | 204 | 286 |
| the Jutland, as built | 702 | 79 | 1.0% | 2 | 105 | 217 |

The hits' differences are within chance (seeds swing them by tens); the shares that ran out short aren't. The whole in
`torpedo-use/tu6-panel.txt`.

- **Against BL5's long shots** (since TU7 an order of their own)**:** a Great War 21" torpedo (41 kn or 28) is now worth firing by day at a battleship making 18 kn
  from 2.3 km, 12 kn from 3.7, lying still from 6.4 (a line counts no more than its target); BL5's test had it at 5 km at 18 kn. By day none of 112 torpedoes at heavy ships from 5 km out hit, 2 of 27 from 4-5.
- **The battles moved with the tracks (1):** Tsushima is fought to a decision in 5 games of 6 (2), about twice the hits, Japan
  losing 6.0 (3.2) and Russia 10.0 (8.2); the Dogger Bank sees half the hits. The balance and coarse panels are the final
  balance pass's.
- **The Jutland's night signals** fell from 307 torpedoes (48 hits) to 133 (10) over its three seeds, Germany losing 53.0 ships
  a game (42.0): not told apart from its seeds' swing; look again at the final balance pass.
- **Open:** the matchup still forecasts a day attack fired from `AttackRangeM`'s 4.5 km, where the boats now go in to 2-4.
  Brought in line, it kept the flotillas out of night fights (the 4th flotilla's 144 torpedoes against 237, one game with no
  fight; the Dover Strait's 26 against 100), so it's left as P11 fitted it until its forecast is refitted.

## TU7 built (2026-12-26): long shots, on order only

TU6 ended the captains' own long shots. They're an order now, the player's or a side's commander's; no captain and no
flotilla's admiral fires one by himself.

- **The order** (`UnitOrders.LongShots`: `AiCommand.Attack` with X 1): one spread a boat (`TorpedoSpread`) from as far as the
  slow setting runs (`TorpedoFireShare` of its range, she going on as she is), no forecast asked. A flotilla doesn't run in:
  it turns together only as far as brings the aim on the beam, each boat fires as her tubes bear, and once every spread has
  gone it turns away and the order is done (`AdmiralLayer.EndFar`), the torpedoes left the boats' own again under TU6's
  rule. None gone in `TorpedoTurnAwayMs`, it tries again until `AttackGainMaxMs`. A force hands it to its squadrons; a ship
  alone does the same by herself.
- **The player:** the task menu's *Long shots…* (T, then Y), then a click on an enemy; any unit with a torpedo left, a
  flotilla or not. Shift+E on one ship fires at any range the torpedoes reach, as before.
- **The side's commander, and a force's admiral for its flotillas** (`FlotillaAttacks.Pressing`, `CommanderWhy.LongShots`):
  only while the side retires, by day, once a flotilla, at a heavy ship made out to her type that's coming on at one of his
  heavy units within the range the enemy would fight at and the torpedoes' own.

**What they do:** they don't hit, they buy room. Four dreadnoughts and eight destroyers running from six super-dreadnoughts
3 knots faster, the default doctrine's combing and turning away on both sides, 8 seeds each:

| enemy astern at the start | battleships lost of 4, without > with | destroyers of 8 | range after 45 min, km | torpedoes, hits |
|---|---|---|---|---|
| 8 km | 3.0 > 1.2 | 3.8 > 5.4 | 6.9 > 14.3 | 12.5, 0.1 |
| 12 km | 2.0 > 1.9 | 3.8 > 3.4 | 5.2 > 6.8 | 10.5, 0 |
| 16 km (sent in 3 of 8) | 0.9 > 0.8 | 2.8 > 2.2 | 11.2 > 10.5 | 4.9, 0.5 |

Sent as soon as the enemy's guns reached (the first build), they went at 14 km for nothing: hence the torpedoes' own range.
**In the scenarios** the AI hardly uses them: one spread in 120 games over TU6's 20 scenarios, none in three Jutlands.

**And two of TU6's leaks shut** (found in the Jutland's list of what was still fired from beyond 5 km):

- **A long column fired on one signal.** Its guide near enough, two dozen boats astern of him fired too, the rear ones from
  7-9 km on forecasts of 0. Each captain now fires on the signal only if the shot's worth a torpedo from where he is, unless
  it's to fire anyhow (long shots, or an attack's last chance).
- **An attack fired from anywhere once it had lost one boat**, however many it had. Now only when one more would have it
  beaten off. The flotilla scenario's six boats against four dreadnoughts by day get 12 torpedoes away over 8 games (18) and
  hit nothing either way.

| | torpedoes | hits, others' too | ran out short | forecast under 2% |
|---|---|---|---|---|
| 20 scenarios, 6 seeds, TU6 > TU7 | 1,259 > 1,253 | 125 > 125 | 1.4% > 1.2% | 75 > 53 |
| the Jutland, 3 seeds, TU6 > TU7 | 702 > 643 | 79 > 90 | 1.0% > 0.0% | 105 > 20 |

The whole in `torpedo-use/tu7-panel.txt`.
