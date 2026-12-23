# How the sim stores things

Agreed 2026-12-23 (the user): an entity component system in all but name. A thing is an index, its data rows in tables, and
nothing a ship has is an object of its own reached by a pointer. Written by hand, no ECS library: the stores that move are
there already, and replays need the order of everything in our hands. Done for the sake of doing it well
(docs/battle/matchup-layout.md was the first); steps 1-3 now, then take stock.

## What stays

**The events stay.** Work comes a ship at a time (about one damaged ship a tick in the Jutland), and a sparse problem is best
served sparsely (the user): no passes over every ship to look for the few with something to do, and no shared ticks. So
what a layout is for here is the reads of one ship's turn: **a few big runs of cache lines, not a scatter of small ones**.

That decides the shape. A column a field across all ships (as `ShipStore`'s motion, which is swept every tick) would put one
ship's hundred fields in a hundred places. What is swept over ships is a column over ships; **what is read a ship at a time
is a block a ship**.

## Where it was (2026-12-23)

| Data | Storage | Step |
|---|---|---|
| Ships' motion | columns by slot, dense lists of the active (`ShipStore`) | done |
| Shells, torpedoes, smoke puffs, fire-control records, captains, tasks, contacts | flat arrays of structs | done |
| Ship classes | read-only tables linked by index | done |
| Mounts, launchers, rounds, batteries' records (`CombatStore`) | twelve small arrays a ship, each its own object | ST1 |
| Damage (`ShipCondition`) | an object a ship of some 110 plain fields and 118 arrays | ST2 |
| Groups, admirals | an object each, with lists | ST3 |

A ship's damage, measured: destroyer 88 KB, light cruiser 96, Iron Duke 160, Yamato 256, Lion 344 (her cells' edges); a
quarter to a tenth of the arrays are a cache line or less. A Jutland's is some 29,500 arrays.

## Rules

- **Nothing changes in play**: every step ends squadrons, Tsushima and a whole Jutland in the state they ended in before
  it (hashes below). A step that can't isn't one of these.
- **Rows don't move while they're used.** A table may grow at a spawn; nothing keeps a reference or a span across one.
- **Nothing allocated in play**, as ever: a ship's rows are taken when she spawns, and a lost ship's are used again.
- **Callers see names, not layout**: `k.WaterM3[cell]` stays `k.WaterM3[cell]`. Loops that ask often take the span once.
- One implementation: the old storage goes with the step that replaces it.

## Steps

| Step | What | Status |
|---|---|---|
| ST1 | **Guns and launchers.** One table each of mounts, batteries, launchers and rounds, a ship's rows together; what was seven arrays by battery is one row a battery. A ship's row says where hers start. | |
| ST2a | **Damage's arrays** into one block a ship: every array a run in it, those read together beside each other, laid out once a class. | |
| ST2b | **Damage's plain fields** into a row a ship; `ShipCondition` becomes a handle (a store and a slot), as `ShipState` is. | |
| ST3 | **Groups and admirals**: rows and ids; lists of members as runs in a table. | |
| - | Take stock with the user. | |

## Baseline

At 9784c2b0, 2 workers: squadrons 1da09256c6930ae5, Tsushima 3208ea3b216b508c, the Jutland a46e948206ed5d34.
