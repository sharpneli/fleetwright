# The captains: fewer reads

Done 2026-12-23, after the cache counters (docs/profiling.md "Cache misses") put the captains first among the sim thread's
L2 misses. Follows docs/battle/storage.md: ids and rows, a ship's turn a few big reads, no passes over every ship to look for
the few with something to do. All of it is built.

## What a think did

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

**What it gave:** the Jutland 343 to 328 s beside the old one, the same battle bit for bit; the captains 89.0 to 71.5 µs a tick,
the preparation 11.0 to 0.5.

## CL6 How often a captain weighs his targets - done 2026-12-23

The user (2026-12-23): "After all the decision makers are humans and not autonomous computers." Every target was weighed for
every battery once a second. Now **a battery holds to its target**, and each second its captain looks only at what he'd see
at a glance: she's still in his navy's picture and one to fire on, the battery can fire on her now, no friend in the way
(`CaptainLayer.Holds`). He weighs them all again (`Pick`, as before)

- every `FireThinkS` (30 s [EST]),
- when something's new: another contact in reach, one better made out or known for a foe (a challenge unanswered), or a
  ship nearer than his target opening on him,
- at a new fire order,
- for a battery that can't fire on the one it has: it has nothing to lose by looking round.

A battery that found nobody worth firing on looks again every `FireLookS` (5 s [EST]) or when something's new, and with nobody
in view there's nothing to weigh. Counted over a Jutland's first stretch, that was most of it: 91% of the guns' thinks had
nobody in view, and of the weighings with somebody there four in five were for a battery without a target.

`FireThinkS` and `FireLookS` 0 are the old way. A line's fire spreads over the enemy's at its second weighing, some 40 s in, where it was 30.

**The challenge has its own look.** It asked every second for the nearest ship he can't tell for a foe or a friend, by gathering
and ranking every candidate: more time than the picking itself, and it undid what holding saves. Now it's a glance over the
contacts, a known foe passed by.

**What it gave:** a guns' think with somebody in reach costs about half (34.5 to 17.8 µs with 1-5, docs/profiling.md). That's little of
a whole battle: nine thinks in ten have nobody in reach. It's here because it's how a gunnery officer works.
