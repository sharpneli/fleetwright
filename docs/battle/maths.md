# Maths with the same bits on every PC

Built 2026-12-23 (the user: "repeatability is the most important part"). A replay is the commands and the seed, made again; one
bit different and the battle is another. `Math.Sin` and its kin ask Windows' library, which picks its code by the
processor (with FMA off 1% of its sines and 3% of its tangents end in another bit) and may change with Windows. So the sim
and the ship generator ask `Maths` (`src/Fleetwright.Numerics`) instead.

## Rules

- **`Maths.`, not `Math.`**, for sines, arcs, exponentials, logarithms, powers and cube roots, in every `Fleetwright.Sim*`
  project and `Fleetwright.Shipgen`. `MathsTests.Nothing_in_the_sim_asks_the_library` reads the built code and fails on the
  library's. `Math.Sqrt`, `Abs`, `Floor`, `Min` and the like are exact everywhere and stay.
- **Only what IEEE 754 rounds one way**: sums, products, quotients, square roots, `Math.FusedMultiplyAdd` and
  `Vector256.FusedMultiplyAdd` (the same bits in hardware or software). Never the runtime's vector functions or its
  "estimate" operations.
- Drawing (the game's effects, `Shipgen.Render`) may use the library: nothing there comes back into the sim.
- `MathsTests.The_same_bits_everywhere` pins a hash of a million answers. A PC it fails on would play a replay differently.

## How they work

- Tables from 70 digits (`tools/maths_tables.py` writes `Maths.Tables.cs`), then short polynomials.
- `Exp`: a 32nd of a doubling looked up. `Log`: the nearest 128th looked up; `Pow`, `Log10` and `Log2` carry the logarithm in two
  doubles, so whole powers come out whole. `Atan2`: the nearest sixteenth looked up; `Asin`, `Acos` and `Atan` through it.
  `Cbrt`: FreeBSD's. `Sin` and `Cos`: fdlibm's polynomials, bit for bit what `Wide.SinCos` gets four at a time.
- `Exp` and `Pow` go four at a time too (`Maths.Wide.cs`), and `LogPair` with `PowOfLog` raises numbers to one power after another:
  the bits of one alone, which `MathsTests.Four_at_a_time_are_the_bits_of_one` holds them to.
- Within one unit in the last place of the library's, `Tan` three, the arcs of a sine, `Cbrt` and the hyperbolics two. `ExpM1` is
  far better than .NET's near 0 (that one is e^x less 1).
- Past a billion radians a sine is exact for a double's 2π only: the same everywhere, but not the true one.

## The ship generator

Its sizing goes round until it settles, and a last bit can stop it a round sooner or later: of the 374 reference ships 40
came out otherwise when the library was swapped (at most 0.02% of the displacement; *Colorado* a bulkhead fewer). Two PCs
could have built two different ships of one design. The references were rewritten with it (`ShipDesign.Version` 66), and all
374 come out byte for byte alike with FMA on or off.
