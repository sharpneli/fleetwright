# Shipgen goldens

Python shipgen's output, captured by `../shipgen/tools/golden.py` at the shipgen tag `golden-capture`
(commit `b867f6bf`). The C# port must reproduce it (PORTING.md, Step 1). Don't edit these by hand. A capture
is replaced only on purpose: after the port, when a bug fix changes the output, one fix per commit.

Since the port the C# side owns them: a deliberate change rewrites the cases it changes with
`shipgen golden-update` (design records, SVGs and sprite.json; the PNGs stay as visual references). Rewritten so far:

- 2026-10-09, idiomatic C# cleanup: Python's numerics (compensated sum, CPython's hypot, correctly rounded
  `round(x, n)`) gave way to .NET's (`Enumerable.Sum`, `double.Hypot`, `Math.Round`). Last-digit drift in most
  cases, rounding ties going .NET's way, and a few ties among equal values (crew remainders, the order of equal
  height columns) settling differently.
- 2026-10-09, typed design input (System.Text.Json): a lone secondary battery is echoed back as a list of one, and a
  few validation messages read differently (numbers as C# prints them, `null` for Python's `None`, the battery index
  on a lone secondary's missing keys).

- 2026-10-10, one physical model (step 1): the hitboxes gained `bow`, `stern`, `turret_types`, a `mast` component
  per mast, a block's `level`, a funnel's `pipes`, an AA mount's `rest_deg` and the deck-edge elevators' `role`; the
  render spec's masts carry their resolved `top`. Checked: with those removed, every case equals the old capture
  (within the comparer's 1e-9).
- 2026-10-10, the sprites drawn from the hitboxes (step 2): the same drawing, read from the physical model's rounded
  values. 78 SVG cases and 67 sprite.json files rewritten. Checked: every difference was hitbox rounding (at most
  0.003 m in the drawing, 0.01 in `top_m`), height columns of the same grey swapping order, or one grey step (0.25 m)
  flipping on a rounded top in three cases.
- 2026-10-10, the drawing follows the physical model (step 3), on purpose: a look no longer reshapes the hull
  (`bow_power`, `bow_flare`, `transom` are gone; tumblehome draws the deck narrower inside the hull instead of the hull
  wider), the conning tower and casings above the deck are drawn and cast height, AA mounts on a high-pass roof draw
  over it (q_ship, seaplane_carrier), the canvas fits deck-edge elevators, and the height map's deck datum is the
  hitboxes' freeboard. 286 SVG cases and 2 sprite.json files rewritten. `png-check`'s hull and height columns no
  longer compare like with like (Python drew the look's hull): about 0.97, 0.93 with tumblehome, 0 for the two
  carriers whose canvas grew; turrets unchanged.
- 2026-10-10, the render data gone (step 4): `build.render` became `build.dressing` (only what has no physical
  effect; mast dressing by the mast's id), and the style's summary lines moved to `report.summary`. Checked: the
  hitboxes and the rest of the report are unchanged, and the dressing and summary hold exactly the old values.
- 2026-10-10, tumblehome (`hull.section`), on purpose: `bouvet`, `brennus`, `babel` and `danton` got a physical
  tumblehome in place of the look's. Their hitboxes, reports, SVGs and sprite.json changed (narrower deck, sponsons
  under the side guns, lighter topsides, the hull form's extra rows); every other case is unchanged.
- 2026-10-10, the drawing reads the tumblehome (step 4), on purpose: the look's `tumblehome` key is gone; the deck is
  drawn from the hull form (narrower where the sides lean in), the height map steps up the leaning side, and the
  hitboxes carry `vertical.knuckle`. 4 design and 24 SVG cases rewritten: the four tumblehome designs, `courbet`
  (wall-sided, it lost the look's drawn tumblehome) and the 19 fuzz mutants of the French Victorian designs.
- 2026-10-10, tumblehome physics, on purpose: side armour and the side shell weigh as long as the leaning side,
  armoured bulkheads as wide as the hull up their height, and side guns' barbettes stay inside the deck edge.
  `bouvet` and `babel` go to strength 0.6, `brennus` to 0.4 (at 1 the barbette rule widened her to 34 m). 4 design,
  4 SVG and 4 sprite.json cases rewritten; every other case unchanged.
- 2026-10-10, the citadel bulkheads thinner under the belt, on purpose: half `bulkhead_mm` from the belt's lower edge
  down to the inner bottom. Every armoured design is lighter: standard median −1% (Yamato −7.8%, Bismarck −5.4%), and
  the hitboxes' bulkheads carry `lower_mm`/`lower_top`. 238 design, 477 SVG and 51 sprite.json cases rewritten.
- 2026-10-10, the tumblehome flush with the hull below, on purpose: the side above the waterline is the wall-sided
  ramp (waterline out to the planform at the main deck) leaned in by the topside, not a ramp out to the planform at
  the knuckle, which put a nearly flat shelf just above the water toward the ends. Only the four tumblehome designs'
  hull-form stations (between the waterline and the deck, off the midbody) and their height-map side bands changed;
  the deck edge, layout, weights and sprites are unchanged. 4 design and 4 SVG cases rewritten.
- 2026-10-11, tumblehome shading, on purpose: where the sides lean in, the plan lightens them in five bands from the
  knuckle to the deck (`TopView.ShadeBands`), as the profile shades its side. Only the hull drawing of the four
  tumblehome designs changed (5 white overlays each); the height map and sprite.json are unchanged. 4 SVG cases
  rewritten.
- 2026-10-11, submerged torpedo tubes in the designs that had them, on purpose: `dreadnought` (2 a side, stern,
  5 torpedoes a tube), `nassau` and `seydlitz` (beam, bow, stern), `kongo` (4 a side, 2 a tube), `invincible` (2 a side;
  her stern tube would have to clear the single rudder out of the water), `lion`, `nelson`, `colorado` (1 a side). All
  533 mm. Lengths within 0.1 m, standard displacement up 39-149 t, crew up 9-31. 8 design, SVG and sprite cases
  rewritten.
- 2026-10-11, stern tubes beside the rudder stock, on purpose: a stern tube now steps past a centreline rudder's
  stock instead of rising over the whole rudder, rises only while gear hangs aft of where it leaves the hull, and its
  room may stand a deck up over the steering gear; bow and stern rooms are placed before the beam rooms. `dreadnought`
  gets her twin rudders, `invincible` her stern tube back. 4 design, SVG and sprite cases rewritten.
- 2026-10-12, no berths over the bridge, on purpose: a command stack's levels over its bridge or aft control
  (`Bridge upper`, `Tower n`, `Aft control upper`, island towers) no longer count as crew space. Most cases change
  only `crew.space_usable_m3`/`space_free_m3`; `daring` and `destroyer` grow 1.3 m (+11 t), `fubuki`, `impetuoso`,
  `karlsruhe`, `victory_1944` and some fuzz cases move by centimetres.
- 2026-10-12, unique component ids (battle plan step 2.1), on purpose: the hangar bay is `Hangar bay`, not
  `Hangar`, which the seaplane carrier's hangar block is too. 20 carrier cases change only that id.
- 2026-10-12, the casemate flag (battle plan step 2.1), on purpose: a casemate gun carries `casemate: true` instead
  of `mount: "casemate"`, so a component's `mount` is only a barbette's link to its gun. 83 design cases change only
  that key, on 249 guns; `sprite.json` keeps its `mount: "casemate"`.
- 2026-10-14, the `kronstadt` navy (Russia), on purpose: `sverdlov` moved to `kronstadt`/`cold_war` (its design record's
  look echo and 3 SVGs: the colours), and `borodino` added, the first case since the port (`golden-update` writes a new
  case's goldens; it has no PNGs). Every other case unchanged.
- 2026-10-14, the plan's ink outlines at half weight (docs/visuals/ship-lighting.md L2: `Shapes.Outline`, default
  `Looks.DefaultOutline` 0.5, settled by side-by-side captures), on purpose: the hull and turret SVGs of 313 cases
  draw `Painter.Ln`'s strokes at 0.75 of their width and 0.5 opacity. The side view, design records and sprite.json are
  unchanged. `golden-update` no longer takes a fuzz case missing from the sprite capture for a new one (only the
  shipped designs have sprite goldens; it was drawing them and failing on the unbuildable).
- 2026-10-14, the painted light taken out of the turrets (docs/visuals/ship-lighting.md L3: the lighting carries it
  now), on purpose: the barrels' and tubes' highlight strokes, the roof insets, the face plates' dark shade (the body's
  colour now), the cupolas' highlight dots, the casemate shield's lighter disc and the champignon's lightened rings
  are gone from 317 cases' turret SVGs. Hulls, design records and sprite.json unchanged.
- 2026-10-14, brass (docs/visuals/ship-lighting.md L4: materials), on purpose: the Victorian looks have a `brass`
  palette colour, and a capstan's drum is drawn in it where the look has one (`Painter.Or`), so 44 cases' hull SVGs
  change only those circles' fill (98 of them). Other looks have no brass and draw as before; design records and
  sprite.json unchanged. The material keys colours now carry (`Rgb.Keyed`) aren't written to the SVG.
- 2026-10-15, lighter plants at full rating (docs/shipgen/DECISIONS.md, "Destroyer crunch" 1), on purpose: the
  designs carrying ST5 or ST6 plants have their `stress_floor` lowered (0.35 → 0.30, 0.42 → 0.33). Those 28 design
  cases change by their rating (tb_destroyer -19 %, fubuki -17 %, battleships under 2 %); every other case unchanged.
- 2026-10-15, deck secondaries clear what stands beside them (docs/shipgen/DECISIONS.md, "Destroyer crunch" 3), on
  purpose: whether a position has room is read where it stands instead of from the widest block anywhere. 87 cases
  change (19 designs and 68 fuzz cases): positions on narrow decks, beams (Dunkerque 30.95 -> 26.67 m, Impetuoso
  14.6 -> 10.7 m) and what follows from them; where the deck is wide the mounts stand where they did.
- 2026-10-15, engineering crew follows the plant's size (docs/shipgen/DECISIONS.md, "Destroyer crunch" 4), on
  purpose: `crew_k * (MW * stress_mult)^0.75`. 293 cases change, every design with a rating over 0: fewer men below,
  less crew weight and space, and where crew space set the length a shorter ship (destroyer 124.5 -> 112.1 m, Fubuki
  137 -> 122 m); capital ships about -0.2 %.
- 2026-10-16, the magazines weigh the real shells (docs/battle/shells-armour-damage.md S3), on purpose: a battery's
  rounds weigh its outfit's mean shell (the templates' k·D³, or the default 1912 standard family's) times AmmoMult,
  instead of the 16" Mk 8's W/D³ for every gun; ready-use rounds the same. 315 cases change (68 designs, 247 fuzz):
  every shipped design lighter, median -1.5 % standard (victory_1944 -5.3 %, doom -4.7 %, duilio -3.6 %, colorado
  -2.8 %), and the SVGs and sprite.json of the 311 and 69 whose hulls moved. One valid fuzz mutant grows by a sizing
  jump (fuzz_lim_014 +5.8 %, 256 -> 269 m) and one invalid one (fuzz_lim_139).
- 2026-10-16, magazines under the waterline (docs/shipgen/protection-plan.md H1), on purpose: crowns 0.4 m under the
  design waterline, longer instead of taller, platform decks over them and handling rooms above. 293 design cases
  change (median 0.0 %, -1.4 to +2.4 % standard: victory_1944 +2.4 %, Daring and Impetuoso -1.7 m), and the SVGs and
  sprite.json of the 126 and 29 whose trim or sizes moved.
- 2026-10-16, magazine wings (docs/shipgen/protection-plan.md H2), on purpose: a wing of stores 0.1 B wide between each
  magazine and the side, magazines narrower and a little longer. 286 design cases change (median 0.0 %, -2.1 to +1.4 %
  standard), and the SVGs and sprite.json of the 170 and 37 whose sizes or trim moved.
- 2026-10-16, bulkheads by kind and TDS layers (docs/shipgen/protection-plan.md H3), on purpose: collision bulkheads
  1.5 × the gauge, main and armoured ones with a 1.3 × lowest strake (`plate_low_mm`, `plate_low_top`). 326 design
  cases' hitboxes change; sizes, SVGs and sprite.json don't (one TDS layer by default: as before).
- 2026-10-16, armour widths exported (docs/shipgen/protection-plan.md H5b), on purpose: armour decks and bulkheads
  narrower than the hull carry `w` (the steering gear's box, the end belts' stern faces). 131 design cases' hitboxes
  change; nothing else.
- 2026-10-16, TDS cells are the TDS's own, a bug fix: a room whose box reached past the holding bulkhead took the TDS
  cells there (Richelieu's engine room 3, the carriers' aviation fuel; with layers, a boiler room took the innermost
  layer, so a hit that flooded it flooded the boiler room through an open join). 14 design cases' hitboxes change
  (rooms' cells, battle crew); nothing else.
- 2026-10-16, subdivision checks (docs/shipgen/protection-plan.md H7), on purpose: a room is one compartment however
  long (a station merged a few cm off a room's end had split engine rooms and long magazines in two), the report gains
  `compartment_standard` and, where she floats with fewer adjacent compartments flooded than her type should, a
  warning; the hitboxes gain `doors_below`. 326 design cases change; no size moves. ShipDesign.Version 16.
- 2026-10-16, the shipped designs on their protection schemes (docs/shipgen/protection-plan.md H8a), on purpose: 30
  designs' armour moves (slopes, inclined and internal belts, inner bulkheads, Kent's boxes, KGV's zones), and they grow
  (docs/shipgen/protection-templates.md has the table); the hull girder counts a sloped deck's flat over its share.
  30 design cases with their SVGs and sprite.json change. ShipDesign.Version 17.
- 2026-10-18, fire control as tech blocks (docs/battle/fire-control.md F3), on purpose: design format 6 (each battery's
  `fit`, the design's `fire_control_tech`), so the 326 design cases' design echo changes (version, the fits, the
  blocks); nothing built moves. ShipDesign.Version 30; then the real fits on 10 shipped designs (their echo only), 31.
- 2026-10-18, masts and tops from the design (docs/battle/fire-control.md F4a), on purpose: `masts` gives each mast's
  kind and top (the shipped warships' written from what their looks drew), tops are hitbox parts (`top`) at the
  heights the rule gives (2.25 x the highest gun over the water), mast weights go by kind, and the plan and profile
  draw the kind and the tops from the ship. 326 design cases change (median 0.0 %, at most +2.5 % standard: fubuki's
  two-tier tops), with 247 SVG and 46 sprite.json cases. ShipDesign.Version 32.
- 2026-10-18, directors in tops (docs/battle/fire-control.md F4b), on purpose: the Great War capital ships' main director
  stands on the foremast's top (`masts[0].director`). 13 design cases change (at most +0.08 % standard), with their SVGs
  and sprite.json. ShipDesign.Version 33.
- 2026-10-18, turret rangefinders (docs/battle/fire-control.md F4b), on purpose: a battery's `rangefinder_m` gives its
  gunhouses a hood spanning the base; the fixed bar every armoured turret carried at 1.02 r goes, so turrets reach less
  aft and pack closer: 241 design cases change (median 0.0 %, -1 to -4 % standard where the bars set the spacing:
  dreadnought -2.5 %, doom -3.9 %; gangut's 260 kt -5.8 %), with 241 SVG and 49 sprite.json (the rangefinder turrets'
  ids gain `_rf`). The 50 capital ships from the Great War on carry them (2.7 or 4.6 m; later, the director's base).
  ShipDesign.Version 34.
- 2026-10-18, control positions' rangefinders (docs/battle/fire-control.md F4b), on purpose: the Great War capital ships
  with after control carry a 2.7 m rangefinder in a hood on its roof (a block of role `rangefinder`). 14 design cases change
  (at most +0.03 % standard), with their SVGs and sprite.json. ShipDesign.Version 35.
- 2026-10-18, the transmitting station (docs/battle/fire-control.md F4c), on purpose: design format 7 drops `computer_t`;
  each battery with directors gets a `transmitting_station` room under the protective deck, weighing its computer
  block's mass, with its crew at battle stations. 326 design cases change (the design echo in all; standard
  displacement median +1 t, the fuzz designs' random `computer_t` of up to 500 t gone), with their SVGs and sprite.json.
  ShipDesign.Version 36.
- 2026-10-18, the crow's nest (docs/battle/fire-control.md F4d), on purpose: a mast's `top` may be `crows_nest`, a
  lookout's barrel at the masthead; `destroyer`'s foremast carries one (the sim's masthead lookout placeholder went).
  1 design case changes (the destroyer: 116.3 to 113.6 m and 2,084 to 2,064 t standard, the sizer's bistable layout:
  docs/battle/bugs.md), with its SVGs and sprite.json. ShipDesign.Version 37.
- 2026-10-18, a battery's sights (docs/battle/fire-control.md, the short-range bug hunt), on purpose: `fire_control.BATTERY.sights`
  names the sights its guns lay by when no director fires them, written into every shipped design by gun and period, and
  the catalogue's sight blocks carry the gunlayer study's elevation errors. 153 design cases change (the design echo
  only), no SVG or sprite.json. ShipDesign.Version 38.
- 2026-10-20, the guns' housing (docs/battle/magazines.md V1), on purpose: design format 12 gives each battery a `housing`
  (barbette, gunhouse or shield) where the calibre chose it before, written into every design as the calibre gave it.
  Then the Great War's open guns are shields: the destroyers' and light cruisers' guns, the capital ships' and armoured
  cruisers' 3-4″. All 372 design cases change (the design echo); 18 shipped designs' SVGs and sprite.json (their guns
  drawn as shields on pedestals, no barbettes), and tb_destroyer's windage warning (67 to 66 kn). ShipDesign.Version 46.
- 2026-10-20, the charges' packing (docs/battle/magazines.md V3), on purpose: design format 13 gives each gun block a
  `packaging` (bag, magazine_case, brass, tank), written into every design by its propellant (double-base in magazine cases,
  single-base in tanks, the later ones in brass); the German designs fire the catalogue's brass-cased blocks. All 372
  design cases change (the design echo only), no SVG or sprite.json. ShipDesign.Version 47.
- 2026-10-20, magazine sprinklers (docs/battle/magazines.md V6), on purpose: the outfit block gains
  `magazine_sprinklers` (the interwar and post-Savo templates true, the earlier ones false). 254 design cases change
  (the outfit in the design echo and the report's inputs), no SVG or sprite.json. ShipDesign.Version 48.
- 2026-10-21, the smoke's facts (docs/battle/smoke.md Z0), on purpose: the plant report gains `gas_temp_k`,
  `gas_m3_per_kg`, `smoke_m2_per_kg`, `fuel_shares` and `fuel_kg_s` (the fuel burnt at shares of the rated power, by
  `Powerplant.FuelRate`). 326 design cases change (the plant report only), no SVG or sprite.json. ShipDesign.Version 49.
- 2026-10-29, searchlights in the design (docs/battle/night.md Q3), on purpose: design format 14 gives each design a
  `searchlights` block (SearchlightTemplates, by navy and plant year), and shipgen sites the lights itself (the bridge's
  wings, platforms on the funnels' sides, after control, the masts' tops, the other roofs, the deck last), each a
  `searchlight` hitbox component with its mirror and its men, its weight booked as equipment. Capital ships gain about
  0.1% standard and 15-30 men, destroyers 0.5-1% (the destroyer 113.6 to 114.7 m) and 3-8 men; carriers and merchants
  place none. 326 design cases change; the clutter no longer draws searchlights of its own, and the lights are drawn
  from the hitboxes in both views: 282 cases' SVGs and 61 sprite.json.
  ShipDesign.Version 50.
- 2026-10-29, star shell (docs/battle/night.md Q5), on purpose: design format 15 gives a light gun (under 160 mm) whose
  shells are a family that had star shell (ShellTemplates.StarOf) 5% of it, the others scaled to make room; the shell
  report gains the star's flare (`star_cd`, `star_burn_s`, `star_fall_ms`, star shell only). Every case's version
  changes; the designs that gained star shell shift by 0.005-0.02% of standard displacement (the magazines' mean round),
  their hulls by a hair: 39 cases' SVGs and 37 sprite.json. ShipDesign.Version 51.
- 2026-10-29, the searchlight templates to the research (docs/battle/night.md Q3b), on purpose: the plain arcs 1.6e4
  cd/cm² at 3°, the continental Victorian 90 cm and an RN Victorian 24-inch, the RN's twin 24-inch for plant years
  1910-1915, Russia's remote 75 cm, the USN's high-intensity arcs from 1915; design format 16 moves the blocks still as a
  template gave them. Every case's version changes; 62 cases' standard displacements move by -0.55% to +0.07% (the
  lights' mirrors, weights and housings), their hulls by a hair: 79 cases' SVGs and 17 sprite.json. ShipDesign.Version 52.
- 2026-10-29, star shell to the research (docs/battle/night.md Q5b), on purpose: the star block's `velocity_share` (the
  German and Russian 1911 rounds fired at 0.6 of the full velocity, burning 15 s), a main battery's 15% of star shell and
  a secondary's 4% (was 5%); design format 17 moves the blocks and shares still as format 15 gave them. Every case's
  version changes; the designs with star shell shift by their magazines' mean round, their hulls by a hair: 38 cases'
  SVGs and 33 sprite.json. ShipDesign.Version 53.
- 2026-11-05, the interwar single-base told from the early (docs/battle/magazines.md "Too safe"), on purpose: design
  format 20 gives Treaty and Second War blocks on single-base `"propellant": "stabilised single-base"`. Every case's
  version changes and nothing built: no SVG or sprite.json moves. ShipDesign.Version 56.
- 2026-11-05, ammunition passages (docs/battle/magazines.md "Ammunition passages"), on purpose: a gun far from its magazine
  gets a `passage` room, sharing the cells it runs through. 228 cases' rooms change; no weight, SVG or sprite.json moves.
  ShipDesign.Version 57.
- 2026-11-10, the stern gear under the ship (`Propulsion.Gear`, `Propulsion.Hang`), on purpose: a pair's screws stand
  inside the deck's outline at their own station (clear of the centreline and the pair inside; further forward where the
  stern is too fine, which moves the keel's cut with them), rudders no further out than halfway to the deck's edge, and
  every rudder's top at the hull's bottom over its stock (a single screw's left as it was). 302 cases' shafts, alleys,
  propellers and rudders move, about 30 of them their waterplane figures with the cut; no weight, SVG or sprite.json moves.
  ShipDesign.Version 62.
- 2026-11-10, the stern's lines and rooms (the review's keel cut), on purpose: the keel comes up to the screws' clearance at
  the aftmost pair, not the foremost (`HullForm`: the cut-up starts a stagger further aft, 5% of the length on four
  shafts, and the after magazines keep their depth: 15 wedge magazines of the shipped designs' to 2); `Propulsion.Hang`
  seats each pair under the hull as built (in toward the deadwood until the hull over its discs is within half a
  diameter, the rudders following the inner pair: 55 of 111 screws more than a diameter under the hull to 25); the
  steering gear's flat reaches up to the first deck at or over the waterline (`Ordnance.SteeringSpan`: the rudders' heads
  are under it, its armour box the two deck spaces under that deck); a stern torpedo room stands in the flat's stretch
  (the flat no obstacle to it) and any torpedo room needs the hull's bottom under its floor; beam tubes short of room ask
  the sizer for one pair's length, not the whole battery's. 304 cases' design records, 47 SVGs, 12 sprite.json. Of the
  shipped designs `kongo` grows 249 -> 256 m (her after beam-tube rooms no longer stand in the finer stern at their
  depth), `daring` and `impetuoso` shorten 1.6-1.9 m, `battleship`, `battleship_layered` and `yamato` move 0.1-0.4 m of
  beam; the rest keep their size. mono-check 28 reversals, 21 lumps (30, 21). ShipDesign.Version 63.
- 2026-11-10, the screws back at their spread, on purpose: `Propulsion.Hang` no longer seats the pairs under the hull
  (the entry above), only hangs the rudders. Seated under the V of the after body the pairs stood within a torpedo's
  reach of each other: `shipgen torpedo --at 0.06` and `0.1` took both of mikasa's shafts every time (speed 11% for
  85%) and put lion out of the fight 89% of the time for 26%; a seat at one diameter did no better. 215 cases' shafts,
  alleys, propellers and rudders; no size, SVG or sprite.json moves. 57 of 111 screws stand more than a diameter under
  the hull again: the spread is what a hit meets, the struts aren't modelled. ShipDesign.Version 64.
- 2026-11-15, `iowa` and `montana` added (new cases, written by `golden-update`; no PNGs). Every other case unchanged.
- 2026-11-15, `brooklyn` redrawn (docs/shipgen/DECISIONS.md, "`brooklyn` redrawn"), on purpose: the US look's five eras
  repainted and partly reshaped (turrets, funnels, blocks, awnings, turret bands). The hull and turret SVGs of its 21
  cases change (colorado, connecticut, des_moines, iowa, montana, pennsylvania and 15 fuzz cases); design records and
  sprite.json unchanged.
- 2026-12-23, maths of our own (docs/battle/maths.md: `Maths` for the library's sines, exponentials and powers), on purpose:
  the same bits on every PC. A last bit stops the sizing a round sooner or later: 40 designs, 28 SVGs and 8 sprite.json
  rewritten, the displacement by 0.02% at most, `colorado` a bulkhead fewer; the rest within the goldens' tolerance.
  mono-check 28 reversals, 21 lumps, as before. ShipDesign.Version 66.
- 2026-12-23, one part, one solid (docs/visuals/sprite-rework.md R1), on purpose: the hull's parts are drawn lowest first,
  each in a group of its own, and carry their heights as `data-relief`; the height map is baked from them, so
  `height.svg.gz` is gone. Every SVG case rewritten (328); design records and sprite.json unchanged. Changed to the eye:
  wing turrets' sponsons drawn (danton), raised decks on tumblehome hulls at their own outline, gear over the roof it
  stands on (tanker, seaplane_carrier).
- 2026-12-23, finishes, edges and wear (docs/visuals/sprite-rework.md R2, R3), on purpose: no inks, plank lines or rims on the
  plan; solids chamfered, finishes as `data-finish`, bulwarks, hollow funnels, soot and rust marks. Every SVG case rewritten
  (328), and every sprite.json (73: `wear`). `png-check` is gone, and with it the last use of Python's PNGs.
- 2026-12-23, hulls by navy (docs/visuals/sprite-rework.md R2b), on purpose: the drawn deck's bow and stern in the look's shape,
  gear on deck placed by that edge, the canvas 3 m past it; the default wear 0.45. 304 cases' hull SVGs and every sprite.json
  (73). Design records unchanged; carriers and planing boats keep their hulls.
- 2026-12-23, guns by navy (docs/visuals/sprite-rework.md R4), on purpose: armoured turrets in 18 shapes (`TurretShape`), stepped
  barrels, the other mounts redrawn; Pola's, Ferrol's, Tersane's and Weihaiwei's hulls from 1920 without rams. 319 cases' SVGs, one
  sprite.json (`impetuoso`, a larger turret canvas). The profile is as it was.
- 2026-12-23, upperworks (docs/visuals/sprite-rework.md R5), on purpose: masts, funnels' skirts and pipes, derricks, guardrails; what
  hangs clear marked so in `data-relief`. Every case's hull SVG (328); every sprite.json (73: the height map's note, now two
  channels).
- 2026-12-23, turrets' own heights (docs/visuals/sprite-rework.md R5b), on purpose: barrels and rangefinder tubes marked as hanging
  in the turrets' `data-relief` (319 cases), each turret type's `tall_m` in sprite.json (71).
- 2026-12-23, the deck gear anew (docs/visuals/sprite-rework.md R6a), on purpose: `GearPlan` and `GearArt` in place of the clutter:
  308 SVG cases; design and sprite.json records unchanged. capture.json's `clutter` count is now `gear`.
- 2026-12-23, the deck gear by navy (docs/visuals/sprite-rework.md R6b), on purpose: `navy_gear`; 300 SVG cases; then the Great War kits toned down a little.
- 2026-12-23, casemate guns (docs/visuals/sprite-rework.md R6c), on purpose: the barrel and its sleeve, no shield; 84 cases.
- 2026-12-23, casemate guns pivot inside the hull (docs/shipgen/DECISIONS.md, Version 67), on purpose: 84 design, 84 SVG and 19 sprite.json
  records.
- 2026-12-23, warships' own pair of boats gone from the layout (Version 68), merchants' deck gear (docs/visuals/sprite-rework.md R6e), on
  purpose: 279 design (the dressing; four layouts moved), 26 SVG and 1 sprite.json records.
- 2026-12-24, awnings struck and hull numbers clear of the capstans (docs/visuals/sprite-rework.md R7), on purpose: 42 SVG cases.
- 2026-12-24, merchants' lifeboats held over their house (docs/shipgen/DECISIONS.md, Version 69), on purpose: 17 design and 17 SVG cases.

## Layout

```
../designs/*.json             the 74 designs (71 copied from ../shipgen/designs, the rest added since)
../designs/fuzz/*.json        300 fuzz mutants (fuzz.mutate, mode all): fuzz_lim_* drawn inside the input
                              limits (seed 1), fuzz_free_* without them (seed 2)
cases.json                    every case: name, design file, base design, limits flag, the mutations
design/<case>.json.gz         design side, Windows Python 3.14.8 (the target libm: UCRT, same as .NET)
design/capture.json           platform, commit, job count, build seconds per case
sprite/<design>/              WSL (cairosvg), scale 10 px/m, mips 5, no previews:
  sprite.json.gz                compared: integers exact, floats 1e-9 relative, shadow.max_height_m within the
                                tallest piece of deck gear
  hull.png, height.png, turrets/*.png, hull.svg.gz    visual references only, never compared pixel by pixel
sprite/capture.json           which designs rendered (murica fails validate with limits, so design.py skips it)
svg/<case>/                   WSL, every case that builds (325), 10 px/m, mips 5, drawn with PortRandom, the
                              C# port's RNG (ShipRng), for the dazzle; the deck gear is ours alone:
  hull.svg.gz, turrets/<type>.svg.gz                  compared as drawings (SvgDiff): element trees in order,
                                clip paths resolved, colours canonical, solids (data-relief) too, numbers within 1.5e-3 (f()'s 3 decimals)
svg/capture.json              which cases were drawn, with max_height_m and the count of deck gear (shipgen tag
                              golden-svg-capture, commit 2b168877)
```

A design case file holds `validate_limits`, `validate_no_limits` and `looks_validate` (exact strings), then,
when `validate(limits=False)` passes, `build` (the whole ship dict: design, report, hitboxes, render, with the
private `_` keys), `hint` (`length_m` and whether `build(design, hint=length_m)` equals the unhinted build) and
`build_s`. A raise is recorded as `{"raised": {"type", "message"}}`; none occurred.

Totals: 325 cases build, 46 mutants fail validation, no raises. The hinted build differs in 13 cases (fleet_carrier
and 12 mutants). That is allowed: `build()` promises the same result only up to the search's half-percent
tolerance. The C# port should reproduce the same 13.

## Capture checks (2026-10-09)

- **Hash seed:** WSL with `PYTHONHASHSEED=0` and `=1` gave identical output in all 371 cases.
- **Windows vs WSL (glibc):** floats differ by at most 1.0e-13 relative. One discrete difference:
  `fuzz_free_057` (seaplane_carrier with 8 tower levels). `crew.spread()` hands the command party's last man to the
  largest remainder, and the two bridge towers (Tower 5 and Tower 7, the same 3 x 3 m rounded rectangle and 2.6 m
  tall) have volumes equal up to an ulp of the rounded-corner trig in `block_outline`. Windows gives `battle_crew`
  to Tower 5, glibc to Tower 7. If C# disagrees here, check the volume computation's operation order before
  anything else. It's a candidate for an explicit tie-break after the port.

## Performance baseline

Windows, 16 workers in parallel on 32 threads, unhinted build: the 71 designs take median 1.14 s and at most
3.0 s (87.8 s in total); the 254 buildable mutants take median 1.27 s and at most 18.3 s (fuzz_lim_004).

## Regenerating

From `../shipgen` at the tag, with `PYTHONHASHSEED=0`:

```
python tools/golden.py mutants                              # Windows; libm draws the mutant numbers
python tools/golden.py design --platform windows            # Windows
~/.venv/bin/python tools/golden.py sprites                  # WSL
~/.venv/bin/python tools/golden.py svgs                     # WSL, at golden-svg-capture
~/.venv/bin/python tools/golden.py design --platform wsl --golden /tmp/wsl
python tools/golden.py diff --tolerant design /tmp/wsl      # the platform check above
```
