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
  only operations that round the same everywhere.
- A judgement allocates nothing once warm, and only reads what's shared (the AI thinks on workers).

## Steps

| Step | What | Checked by | Status |
|---|---|---|---|
| ML1 | The bench on a real battle's sides | - | done 2026-12-23 |
| ML2 | Flat layout: sides packed once a judgement, effects in a grid by range shared by every fight at it, pair tables in a block a gun; the same sums in the same order | the hash, bit for bit; battles' end hashes | |
| ML3 | Batteries alike firing as one, and SIMD | last digits may move: tests, a light balance panel | |

## Log

Best pass, µs a matchup, 7950X3D, one thread, the machine otherwise idle.

| Date | Step | Judgement, bands thought out | Judgement, bands held | Gunfight at four ranges | Hash |
|---|---|---|---|---|---|
| 2026-12-23 | before | 471.9 | 109.9 | 293.9 | ac5eff1fb5f9bd92 |
