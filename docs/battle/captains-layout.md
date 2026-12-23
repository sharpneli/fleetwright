# The captains: fewer reads

Proposed 2026-12-23, after the cache counters (docs/profiling.md "Cache misses") put the captains first among the sim thread's
L2 misses. Follows docs/battle/storage.md: ids and rows, a ship's turn a few big reads, no passes over every ship to look for
the few with something to do. The steps' table says what's built.

## What a think does today

Measured on the Jutland (250 ships), its first 269 game minutes, by day: counted in a scratch copy, times from the samples.
The captains' own methods are 11.5% of our code's cycles and 20% of its L2 misses. Twenty ticks a game second, each captain
thinking once a second.

| A tick | Count |
|---|---|
| Captains who think | 12 |
| Ships and captains looked over to find and serve them | **some 1,470** (every ship slot once, every captain twice, every ship off rails three times) |
| Lookups of a captain by his ship | 68, each a search of 7 captains' records |

| A think | Count |
|---|---|
| Gathering what his guns might fire at | 1.0 |
| Enemies found in reach | 0.4-0.6 over the stretch, about 1.6 in its last 48 minutes |
| Asked how far she can throw a star shell | 1.0 (and once more while preparing), **never in the dark** |

- **The record isn't the trouble.** A `Captain` is 328 bytes, 69 fields in six cache lines, and a think works from most of them.
  But the runtime lays a struct with references in it out by size, so every flag and id shares line 4 whatever it's for.
- **The passes are**: about an eighth of the captains' cycles, all on the sim thread, where nothing else runs beside them.
- **The search** (`Find`) steps from record to record, a cache line a step, for one number in each.
- **The star shell's reach** (`StarShellSystem.ReachM`, over all her mounts and magazines) is 0.8% of our code's cycles and 3% of its
  L2 misses, for nothing by day.
- **The candidates** are thirteen arrays side by side, each reached through the worker's lane at every touch.

## Rules

- CL1-CL5 change nothing in play: squadrons b554775b612a1596, Tsushima 01faa21e2509618d and the Jutland 7ef65ce8d7b669cd (at
  f270ef5c) end as they do now, on any number of workers and shuffled.
- The order of a tick's thinks stays by ship slot: their orders land in it.
- Nothing allocated in a fight.

## Steps

| Step | What | Status |
|---|---|---|
| CL1 | **The star shell asked only in the dark**, in the preparation and the think (one burning at dawn still put out). | done 2026-12-23 |
| CL2 | **An index, not a search**: a captain's row found by his ship's slot, her entity checked. The list in entity order stays, as ids, for the hash. | done 2026-12-23 |
| CL3 | **Who's due, listed**: each phase's ships kept as a list, made again when ships come or go, so a tick reads its dozen. The counts the passes make (captains active, lights held, ships engaged) kept as they change; who fires on whom listed by target when a target changes, and the range to her nearest enemy battery worked out for the ships that think. | done 2026-12-23 |
| CL4 | **A candidate a row**: one array of rows in place of thirteen, the captain's scratch taken once a think and handed on. With nobody in reach the guns' think ends there. | done 2026-12-23 |
| CL5 | **The record in two**: what every think reads (his order, his fire order, what he holds to) in the first lines, the rest (the end's watch on her water, fleeing, a signal, zigzags, the tools') in a row beside it. For its shape: it saves little. | done 2026-12-23 |

CL1 to CL3 come first: most of the gain, least change. After each: the tests, the three battles, the counters again after CL3 and
CL5.

**What to expect:** some 3-5% off a Jutland [a guess from the shares above], more with more ships, as the passes grow with all
of them and the thinks don't share it.

## Open: how often a captain weighs his targets

He weighs every target for every battery once a second. The user's rule (2026-12-23: an AI decides no faster than a person in that
seat would) says a gunnery officer keeps his target until something's new: she's sunk, gone, out of reach or fouled, a nearer
one opens on him, or some tens of seconds have passed. Gathering, ranking and picking targets is about 40% of the captains' own
time, so this would save more than all the steps above. It changes battles: a step of its own, after them, with a light panel.
