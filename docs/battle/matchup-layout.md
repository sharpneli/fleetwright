# The matchup, data-oriented

The matchup (`Matchup.Judge`, docs/battle/command.md 5.1g) is what every AI layer asks who can fight whom. It was 57-66% of
the sim thread in the Jutland's traces of 2026-12-22, before the force measures were held (docs/profiling.md). The user
picked it on 2026-12-23 as the first system to make data-oriented, for the sake of doing it: a research part of the
project, no payoff promised. Gunnery and damage are next in line if it goes well.

## The bench

`shipgen matchup --captured` times it on 96 matchups kept from a Jutland (`matchup-bench/jutland.txt`, made by `--capture`:
top units against the enemy in sight, and whole fleets; damaged ships are an entry each, so sides run to 64), and prints
a hash of every bit it answers. Judge a layout by the best pass; the hash proves a change changed nothing.

## Rules

- One implementation: the new kernel replaces the old, no copy kept beside it.
- Replays must play the same on every PC, so nothing may depend on the CPU's vector width: a fixed width in the code, and
  only operations that round the same everywhere. `Vector256.FusedMultiplyAdd` does (IEEE 754 rounds it once: a million
  products the same bits on the CPU's own and with FMA, AVX2 or every intrinsic switched off); `MultiplyAddEstimate` doesn't,
  and `Vector256.Sum` promises no order, so sums across a vector are written out.
- A judgement allocates nothing once warm, and only reads what's shared (the AI thinks on workers).

## Steps

| Step | What | Checked by | Status |
|---|---|---|---|
| ML1 | The bench on a real battle's sides | - | done 2026-12-23 |
| ML2 | Flat layout: sides packed once a judgement, effects in a grid by range shared by every fight at it, pair tables in a block a gun; the same sums in the same order | the hash, bit for bit; battles' end hashes | done 2026-12-23 |
| ML3 | Batteries alike firing as one, and SIMD | last digits may move: tests, a light balance panel | done 2026-12-23 |

## Log

Best pass, µs a matchup, 7950X3D, one thread, the machine otherwise idle.

| Date | Step | Judgement, bands thought out | Judgement, bands held | Gunfight at four ranges | Hash |
|---|---|---|---|---|---|
| 2026-12-23 | before | 471.9 | 109.9 | 293.9 | ac5eff1fb5f9bd92 |
| 2026-12-23 | ML2 | 260.2 | 72.0 | 91.0 | ac5eff1fb5f9bd92 |
| 2026-12-23 | ML3 | 166.1 | 53.9 | 68.7 | ae01e0bcf8e81520 |

## ML2: how it lies now

`MatchupFlat` (MatchupSides.cs) is a side laid out: an array a field by entry (ships, toughness, speed, sight), by battery
(rate, rounds) and by class. Each thread keeps two and refills them. What made it faster, besides the layout:

- What a gun does hangs on its class, not its ship's condition: a grid has a row a class's battery, so 64 damaged ships
  of 15 classes need 15 classes' rows.
- A grid hangs on the range alone: the same serves either side closing to it and every style of attack. Eight are kept.
- A torpedo's chance and harm (a `Math.Pow` each) once a class, not once a ship a fight.
- The slices of the lines' fight work out each side's ships left once, not once for each side's fire.
- `Matchup.Engage` over several ranges lays the sides out once, and finds the attackers once (the force measures' four).

Squadrons (3928673c6c2ef902, shuffled too) and Tsushima (18033b0abbcf980b) end as they did, and the Jutland without workers is
the same minute by minute for the 380 minutes both layouts were played (its end on the workers wasn't its own twice, before or
after: a race in a withdrawing unit's course, fixed since, docs/battle/bugs.md "The AI"). The bench's cases are all by day; the
same cases put in six lights down to a moonless night answer the same too.

In the game, ML2: side by side without workers for 400 s, the new layout got 423 minutes into the Jutland, the old 380. Most of a
play isn't the matchup any more.

## ML3: four at a time

- **Batteries alike fire as one**: at the same targets they share their shells out alike, so their shells are added up first
  and shared once a gun, not once a battery a damaged ship.
- `Matchup.Share`, the inner loop, takes four targets at a time with fused multiply-adds; sides are padded with nothing to a
  whole number of vectors, so no loop has a tail.

Set beside ML2 number by number (`--answers`), 115,200 answers by day and in three nights: none further off than 4.3e-14 of
itself. The same bits with FMA and AVX2 off, and with every intrinsic off (`DOTNET_EnableFMA=0`, `DOTNET_EnableAVX2=0`,
`DOTNET_EnableHWIntrinsic=0`). Squadrons (1da09256c6930ae5) and Tsushima (3208ea3b216b508c) the same shuffled; the light
panel's losses the same as before it in every scenario, and the Jutland's too (43 v 47, 7,330 British hits): the last digits
are in the judgements kept, and no battle turned on them.
