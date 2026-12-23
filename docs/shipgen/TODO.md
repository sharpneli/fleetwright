# TODO

Open shipgen items, one line each (details in DECISIONS.md, which was shipgen's HANDOFF.md). Keep this in sync: tick off or delete what's done, add what's found.

## After the port
- [ ] The bug fixes held back by "port as is" (Generator bugs, Hidden thresholds below), one per commit, goldens updated
- [ ] Group opacity, nested: the bake draws opacity groups topmost-first in the stencil, which needs opaque children
- [ ] Viewer: turret and height-map shadows darken twice where they overlap (Python takes the max)

## Generator bugs
- [ ] `superfire: {"fore": 1}` with 3 fore turrets: B's sweep hits C (Nelson works around it)
- [ ] Main director 2 placed inside X's barrel sweep (Colorado uses 1 director; `nagato` has it, seen by `verify` 2026-12-23)
- [ ] A raised secondary straddling a raised deck's break (centre over the main deck, reach over the forecastle) is no rider and gets no level 1 (Littorio with wing turrets on the deck)
- [ ] End turrets' barrels at the last degree of traverse dip into the deckhouse roof (Battleship Y by 12 cm; verify passes the fleet, flags Lord Nelson with W3 on the deck)
- [ ] Merchant deck mounts can stand inside the engine house (q_ship mutant fuzz_free_055)
- [ ] Upper belt beyond the citadel ignores a short end belt's `reach`
- [ ] Nassau verify noise at the 0.85 threshold (use 0.845 or a finer raster)

## Hidden thresholds (user: no arbitrary cutoffs; details in DECISIONS.md)
- [ ] Officer share 0.15 under 30 crew, 0.08 from 30: 29 crew get 4 officers, 30 get 2 (`crew.py`)
- [ ] Sickbay only from 15 crew and over 3 days' endurance; +40 m² over 1000 crew (`crew.needs`)
- [ ] Carrier island default tower: 3 levels, 4 from 200 m (only without `tower_levels`)
- [ ] Merchants: 2 boats, 4 from 110 m (`styles/merchant.py`)
- [ ] Slender-hull warning at a hard-coded L/B 12 (the beamy one is `lb_warn` in tuning)
- [ ] Drawing: deck drawn as wood from 150 m regardless of `deck_wood_mm`; undocumented `"deck"` key
- [ ] Drawing: tripod foremast and breakwater from 150 m, depth-charge racks under 140 m, boat deck on roofs of 60 m² or more

## Code structure (review 2026-10-08; details in DECISIONS.md)
- [ ] Ammunition weights found by name: `ordnance.stow` takes the `"Magazine <mount id>"` weights (a field on the Weight, or the mount holding its weight)
- [ ] `armament.side_pairs` defaults torpedo mounts to 25.0 mm armour (carriers, merchants): torpedo mount armour isn't an input
- [ ] Split layout.py: shared primitives (public names) vs the warship's `build_layout` into styles/warship.py
- [x] `Geo.plant` is still a nested dict: typed `PlantPlan` record since the port's cleanup
- [x] Private `_` keys as side channels: `_plate_mm` is the block's typed `PlateMm`, `_clutter` gone with the typed port
- [x] Mount rest bearing stored twice (`lay.mounts`, `lay.spec["turrets"]`): gone with the render spec (2026-10-10)
- [x] Height columns and hitboxes restate the same shapes: the height map is built from the hitboxes (2026-10-10)
- [ ] `finish_layout` places the search radar and computes windage
- [x] Arc helpers reimplemented: the copies were Python-only modules (vidgen, verify, legacy shipgen); C# has one (`Geometry.AngleAllowed`)
- [x] `RAISED_ANCHORS` defined twice: one list in `Style.RaisedAnchors`, `LayoutParts` points to it
- [ ] Small: validators copy the dotted-path walk; merchant/planing import helpers from carrier
- [ ] Carrier's own `_common` layout setup and its "machinery over half the hull" check, which other styles don't make (left over from unifying the styles)

## Speed
- [ ] Re-measure extreme wing-turret pairs (9–15) and 30 deckhouse levels after the 2026-10-08 optimization pass

## Sizing and physics
- [ ] Beam refit after `spread_ends` (deferred by user)
- [ ] Pitch/yaw gyradius in the report (deferred by user)
- [ ] `M_req` undercounts the middle's length need (deferred by user)
- [ ] User-facing sizing parameters: hull form, beam preference, `Style.SIZE` rules, engine efficiency
- [ ] Cruise and fuel-range tuning (early turbine ships run 15–20 % long)
- [ ] Calibration: carriers' full load light, PT boat heavy, T2 tanker underpowered, Duilio and Inflexible +70 % heavy (long armoured middle)
- [ ] Unexplained weight gaps: Mikasa −19 %, Forrestal −27 %, Casablanca −22 %
- [ ] Research a real planing power model (`navarch.planing_power`)
- [ ] stability.py GM uses its own cwp, not the hull form's; cwp doesn't know about transoms
- [ ] Ballast hint for low light-condition GM
- [ ] **Roll damping fit** (docs/battle/balance.md BL1, the user 2026-10-30): none / bilge keels (RN from 1894-95) /
  anti-roll tanks (Frahm, 1909-14) / gyro (1917+) / fins (1936+), each a weight and resistance line and a damping the
  battle's roll reads (`research/simulation/ship-motion/ship-motion-gunnery-research.md` 7.4); bilge keels on every
  ship from 1895 stand in until then (DesignerPlaceholders). The designer's hull tab shows it beside GM and roll.
- [ ] **The hull model refreshed for motion** (the user, 2026-10-30: "the whole hull model is quite old so we need to
  tweak that once roll periods etc are in"): once the battle rolls ships (BL1), check `RollPeriod`, GM by loading,
  freeboard forward (wetness) and casemate sill heights against the research's periods and cases, and refit.
- [ ] Small craft overmanned (PT boat, MTB): better since engineering crew follows the plant's size (2026-10-15: MTB 20 -> 16 against 13, PT boat 31 -> 27 against 17); the rest is gun and deck crews
- [ ] Barbette weight doesn't match the barbette hitbox depth
- [ ] Bulbous bow tickbox (optional)
- [ ] Sizing steps on a lighter ship (seen 2026-10-15, destroyer crunch 1): a design that got lighter came out bigger. Moltke +2.3 % (+5.5 m): on the slightly shorter hull its submerged beam tubes miss their slot once and `FailMid` gives the middle a whole tube length (6.9 m) that then stays. all_forward_flush +1.9 %: a deck secondary misses amidships once (secondary placement, crunch step 3). Both are the sizer's needs-only-grow meeting a step in a placement.

## Powerplant and crew
- [ ] Generator rooms for electric transmission
- [ ] Carrier island crowds out directors when a split boiler plant adds funnels
- [ ] Cruising-turbine choice in the cruise model
- [ ] Funnel gas area not re-planned for raised (taller) funnels
- [ ] Hotel electrical load and distiller energy
- [ ] Crew fills citadel cells first (optional, deferred by user)
- [x] Accommodation spilling into the superstructure as an alternative to hull length: done by `deckhouse_levels` (player knob) and overflow quartering (`crew.quartered_in_superstructure`)
- [x] Crew quartered in tower levels over the bridge (`Tower n`): those levels no longer count as crew space (2026-10-12)
- [ ] Morale inputs in the report: berths in the superstructure (post-1955 the better ones: dry, ventilated)
- [ ] Morale inputs in the report: quarters' surroundings (beside boilers, below waterline, wet ends) per rank
- [ ] Morale inputs in the report: per-rank sleep space and the officer/rating gap (`sleep_m2_per_man` is an all-hands average)

## Armament
- [ ] Default rounds per gun (designer UI default, `TUNING["rounds"]`): 8" gets as many as 18" (100); real treaty cruisers ~150
- [ ] Report: per-battery rounds and magazine tonnes, so the designer UI can show the endurance-vs-weight trade
- [ ] Abreast wing pairs keep full barrel swings apart: Lord Nelson and Danton run 30 % long
- [ ] Torpedo placement full check (Japanese-cruiser-size batteries, funnel spacing, swing room) (deferred by user)
- [ ] Export ammunition per battery (propellant family, flash-reducer salt, bag or cased) for the battle's magazine and fire damage; vidgen guessed it from the navy
- [ ] Undecided (user): should MTB guns become secondaries? Planing craft still have a main battery
- [x] Small ships' magazine protection (user, 2026-10-16): a destroyer has one layer of steel with the magazine straight behind it, so HE hits set off magazines often (DamageTests' destroyer anchor widened to 20% lost in shells-armour-damage.md S1); better protection schemes come with the hull generator's tuning (`protection-plan.md`, H1-H2); H1-H2 done 2026-10-16: no hit sets a destroyer's magazine off any more, the anchor is back to 8 %

## Superstructure
- [ ] Upper levels growing, gated by director/AA roof need, not crew (historically towers grew for director platforms; terraces as the cap, width ≤ bridge width, need carried between sizing passes and only growing)
- [ ] Corner styles per look for polygon blocks (separate session)
- [ ] Big ships' secondary directors sit low (~10 m); check tall-tower roofs too
- [ ] Bridge and aft-control level-1 cores are fixed beam fractions
- [ ] Deckhouse-levels extension runs when level 1 covers under half the middle
- [ ] Tall bridge vs short funnels: check the smoke check doesn't penalise height
- [ ] Deckhouse levels for merchants and carriers
- [ ] Idea: superstructure under superfiring mounts (Fletcher-style)
- [ ] Idea: deckhouses that taper with the hull
- [ ] Idea: `sweep.py` for knob sweeps
- [ ] Gun height has no payoff yet (needs a wetness/seakeeping model)

## Raised decks
- [ ] verify's barrel swing ignores raised decks
- [ ] No raised-deck anchor for wing/midships turrets
- [ ] Aft control's raised-deck break has no 0.75 m margin (bridge's has)
- [ ] Carriers don't take `hull.raised`
- [ ] No-forward-turret ship with a tall forecastle can fail trim

## Damage model and hitboxes
- [ ] Cells list barbettes, uptakes and casings passing through
- [ ] Double-bottom contents (oil, water)
- [ ] Merchants' holds still span the full height of the deck stack (carriers' magazines and avgas were lowered)
- [ ] Component ids repeat across kinds (seaplane carrier's `Hangar` block and hangar bay): the game must key by kind and id, or ids become unique
- [ ] TDS layers in detail: layers, holding and layer walls done (protection-plan.md H3, `tds_layers`); their fill done (`tds_fill`, and an oil-fired ship's fuel where her plant stows it: docs/battle/explosions.md EX5c); left: the double bottom's contents for coal-fired ships, and **the protection's own compartments** (the user, 2026-11-07: from shipgen, with bulges and more bottom layers). Today a protection's cell is a section long (about 17 m) and its full height, so one torpedo whose protection holds floods about 4,000 t against the record's 500-1,500 (North Carolina's 970 t was 22 voids and 12 tanks): the physics reporting a coarse protection, as it should. The torpedo model's holing every layer at once is gone (EX5: the near field walks through what it opens)
- [ ] Clean up remaining shared cells
- [ ] Links and flags: engine room → shaft, generators → power networks, grouped vs alternating machinery, fuel type, bottom layers, riveted/welded, centreline bulkhead, TDS depth along length
- [ ] Carrier extras: flight-deck segments, lifts, hangar bays, avgas fore and aft
- [ ] Systems session: radar, power and hydraulic networks, director armour material (masts and tops: fire-control.md F4a; the plotting room as a room: the transmitting station, F4c)
- [ ] Reload torpedoes, depth charges and boats as hitboxes
- [ ] Mines (battle module step 4.7, `docs/battle/plan.md`): mine stowage and rails as an armament with a count (minelayers, and cruisers and destroyers fitted for minelaying), its magazine as a room; sweeping gear for sweepers
- [ ] Destroyer has 18 sections (research: 12–16; 20 before protection-plan.md H7, which stopped splitting a room in two). The rest: a magazine compartment per mount (A, B, W, X, Y; real destroyers grouped them fore and aft) and the 0.07 L splits in empty stretches
- [ ] Long magazine compartments at the bow (H1 made magazines longer, not taller): two flooded sink many battleships past the margin line (protection-plan.md H7's warning); a magazine group split by a bulkhead, per mount or at a length, would hold
- [ ] A class's own weak points (the user, 2026-11-08: "we should look at these in the shipgen side"; docs/battle/explosions.md EX7): Lion goes out to 15 German 12" AP hits 20% of the time, not lost but her steering (16%) and speed (7%), where Iron Duke and Derfflinger don't (`shipgen hits lion --shooter derfflinger --battery 0 --kind ap --range 12000 --per-ship 15`). First where her steering gear and its leads sit and what covers them in the design, then whether other designs carry the same gap. 2026-11-10: the steering flat now stands at the rudders' heads with its armour box round it (it stood in the hold, mostly outside the hull, the box round the sea); the same run gives steering 7%, out of the fight 11%. Still to look at: the leads, and whether that is all of the gap
- [ ] Side subdivision for asymmetric flooding (shelved by the user 2026-10-14 until the shipgen pass; `docs/battle/fighting.md` 4.6, question 8): most spaces span the beam, so torpedoes don't list battleships. `machinery.centreline_bulkhead` splits the cells but keeps one room with an open join, so it does nothing to the flooding. Made watertight, a split QE lists ~9° a torpedo and capsizes on the 2nd-3rd (history: 3-6°, 3-5 to sink). Options: wing compartments wider than a torpedo's blast reaches (~4 m), or the split plus counterflooding (4.5); a choice per design or navy, not everywhere

## Stern (review 2026-11-10; shipgen/golden/README.md's two entries of that day have what was done)
- [ ] Propeller diameter ignores rpm (`Propulsion.Gear`: 1.2 x MW^0.4 a shaft): slow reciprocating ships get tiny screws (liberty 1.45 m against about 5.6, mikasa 2.3 against about 5, connecticut 2.45, devastation 1.44). Tried 2026-11-10 and taken back out: Gerr's rule D = 16.07 x SHP^0.2 / rpm^0.6 m with `ShaftRpm` (liberty 3.8, mikasa 4.7, connecticut 5.5, dreadnought 3.3, bismarck 5.8, yamato 5.3; no design changes size) is the right form, but the stern can't take the screws yet:
  - the keel's cut lifts over every screw's tip on the centreline, so big screws bring the wedge magazines back (15 again). Lifting it only for a screw whose disc reaches in over the keel's flat fixes the twin and four-shaft ships (7 left), but a centre screw (babel, bouvet: 4-5 m in 7 m of draught) then cuts the stern away to the waterline and Magazine Y is 2 m3: a centre screw wants an aperture in the deadwood, the single screw's item below
  - the cruisers' outer pair (des_moines, heavy_cruiser, kent, sverdlov: 4.4-4.8 m screws, 0.73 of the draught) no longer fits inside the outline at its stagger, goes 15 m further forward and stands inside the hull there: the discs need the hull's bottom checked over them, not only the deck's outline round them
  - `ShaftRpm` goes by the ship's size alone; the cruisers' and the fast battleships' screws come out 15-25% big (kgv 5.1 against 4.4, bismarck 5.8 against 4.7): the rpm want the power a shaft too
- [ ] A single screw has no aperture: the post stands at the rudder's after end and the hull's deadwood runs through the screw and the rudder (liberty, tanker, tramp_1914, q_ship, victory_1944); `Propulsion.Hang` leaves that gear alone
- [ ] The after body is a V at its least fullness (the area curve gives it little, `CMin`): the screws at their spread stand far under it on bare shafts (57 of 111 more than a diameter; seated under it they came within a torpedo's reach of each other, so they aren't: `Propulsion.Hang`), where the ships of the era carried the outer pair wide under a flat run. A flat run would take the keel's line from the sections' area, and the after turret's magazine a deck higher
- [ ] The masts' radius is 0.7 m on every design (the mtb's stands 1.4 m thick on her wheelhouse)
- [ ] An after peak shorter than the least section pushes the steering flat's after bulkhead forward of the rudders' stocks (bouvet); a stern torpedo room two decks tall leaves the flat only the hold under it (seydlitz)
- [ ] Hull depth unused inside the citadel: nelson has 24 m of full-section stores between C magazine and the secondary magazines (about 5,600 m3): the deck's layout sets the length, nothing fills the hull under it

## Looks
- [ ] Victorian pass: `generic` and `portsmouth` still close
- [ ] Carriers, destroyers and merchants differ little between navies
- [ ] Merchant liveries: victorian all generic; treaty portsmouth/kure use wwii colours
- [ ] Older navies don't use the new features (dazzle, awnings, lattice masts)
- [ ] Toulon's blue-grey sits near the sea colour
- [ ] Brooklyn hull numbers crossed by anchor chains
- [ ] Fighting tops and two-tier tops hard to see
- [ ] Turret drawings not adjustable by numbers; `faceted` fits tightest (0.853)
- [ ] True mack (funnel and mast in one)
- [ ] Merchants' own deck gear, awning stanchions, signal lamps (docs/visuals/sprite-rework.md R6c)
- [ ] Height map: columns only, clips above 63.75 m
- [ ] Baked light rim on blocks and funnels
- [ ] Missiles, helicopters and electronics for Cold War ships

