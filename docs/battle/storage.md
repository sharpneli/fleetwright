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
| ST1 | **Guns and launchers.** One table each of mounts, batteries, launchers and rounds, a ship's rows together; what was seven arrays by battery is one row a battery. A ship's row says where hers start. | done 2026-12-23 |
| ST2a | **Damage's arrays** into one block a ship: every array a run in it, those read together beside each other, laid out once a class. | done 2026-12-23 |
| ST2b | **Damage's plain fields** into a row a ship; `ShipCondition` becomes a handle (a store and a slot), as `ShipState` is. | done 2026-12-23 |
| ST3 | **Groups and admirals**: rows and ids; lists of members as runs in a table. | done 2026-12-23 |
| - | Take stock with the user. | next |

## Baseline

At 9784c2b0, 2 workers: squadrons 1da09256c6930ae5, Tsushima 3208ea3b216b508c, the Jutland a46e948206ed5d34.

## How it lies now

- `RunTable<T>` (Sim.Core): rows handed out in runs, a run given back taken again by the next that asks for as many.
  `BlockTable`: blocks of bytes out of a few big pages, a block never moving.
- **`CombatStore`**: tables of mounts, batteries, launchers, rounds and the sea's points; a `Row` a ship says where hers start.
  How many batteries a ship has engaged stays a column of its own: it's swept over the ships.
- **`ShipCondition`** is a handle. Her plain fields are a `ConditionRow`, each asked by its name through a reference; the rest are
  runs of her block, in the order of `Col` (`ConditionLayout`), worked out once a class: what she can still do first (the
  gunnery, the sightings and the AI read it of ships never hit), then her parts, her water, her holes, her fires, her men,
  her structure. Eight arrays were facts of her class copied to every ship (which fire space a part is in, which station
  a group of men): the layout has them once.
- **Groups and admirals**: a group's id is its row (ids are never reused), an admiral's his group's. `Group` and `Admiral` are
  handles; members and the line are a run, read through (`Units`).

## What it cost and gave

Every battle ends as it did (the baseline above) and dc-history's results are the same to the last printed digit. No faster:
the damage bench alone (`dc-history`, old and new side by side) 3-4% slower, a ship's damage one block instead of 118 arrays.
What it gave is one way of storing things: ids and rows, a ship's data together.

**Measured in the caches** (2026-12-23, docs/profiling.md "Cache misses"): a damaged ship's turn is what it was meant to be. The
first touch of her misses, and the flooding after it runs almost wholly from L1 and L2 (1.1 L2 misses in 1,000
instructions, against 3.6 for the sim thread). What misses most now is the captains (the plan: docs/battle/captains-layout.md).

## Traps

- **A handle made with a bare `new()` points nowhere.** `ShipCondition`'s is a compile error; `ShipCondition.Alone()` makes one of
  its own for tests and benches. (ST2 broke the immune zone so: no battle runs it, its tests caught it.)
- **`a.X = f()` finds where `a.X` is before `f()` runs.** Where a table may grow in play (admirals: `f` may make one), a handle has
  setters, not references. Ships' rows grow only at a spawn, so theirs are references.
- **A maybe-missing handle is a `Nullable`** (`Group?`), so `is { } g` still asks. A plain struct would always match.
- **`ReferenceEquals` on a handle is always false** and compiles: `==` instead.
- **A loop that asks by name pays the lookup every time.** `k.JoinMarks[p]` finds the store, the row, the run and then the
  element. Flooding's loop over a ship's edges asked for a dozen so and took six times as long (157 -> 912 ms in a profile);
  with each run taken once at the top it's level again. Elsewhere the names are fine.
- **A handle passed as an `IEnumerable` is boxed**: `List.AddRange(g.Line)` was free with a list, garbage every think with
  `Units`. So `Units` isn't one: what would box doesn't compile, and `ToArray()` says it's a copy.
- What outlives a world (the gas networks' pools) lets go of its handle, or it holds the whole world's pages.
