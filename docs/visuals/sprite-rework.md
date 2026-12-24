# The sprites reworked: one realistic look

Drafted 2026-12-23, with mockups. **The look is agreed**; the decisions are at the end. The ship sprites go from flat
vector drawings that are lit to small models of ships seen from above: planked decks, chamfered plate, real shadows,
paint that has been to sea. One set of rules draws every navy and era.

**Why:** the lighting (ship-lighting.md) already asked for "realistic, not illustrated", and the sea, splashes, flashes
and fires went that way. The drawing under it is still an illustration: one flat colour a part, ink outlines, a lighter
grey for each level up. Lighting it better doesn't change that; the drawing has to give the light something to work on.

**The anchors:** three battleships the user had made elsewhere (a small Python renderer, 10 px/m). We take their style, not
their method: they are placed by hand, have the sun baked in and know nothing of designs, navies or damage.

## Where to pick up

R1-R8 are done (2026-12-24), carriers and PT boats aside. Nothing is half done.

- Next: the VFX pass on the fire effects (user, 2026-12-24; `hits-and-fires.md` I4-I5).
- With the campaign: a peacetime setup, awnings rigged and the like (user, 2026-12-24). Its first drawing is kept in
  `bench/awning_rigged.cs.txt`.
- Waiting until they enter the game (user): carriers' edges and flight decks, PT boats (R6f).

## The mockups

In `sprite-rework/img/`. **Every ship in them is a real design**, built by our generator (`ShipDesign.Build`, `TopView`,
`Clutter.Plan`, `Looks`) and drawn by a bench (`sprite-rework/bench/`) from that data alone: hitboxes, mounts, turret
types, clutter, palette, dazzle. Nothing is placed by hand.

| Picture | What it shows |
|---|---|
| `before-after-bismarck.jpg` | today's drawing and the new one, same data, same light |
| `before-after-iron-duke.jpg` | the same with dazzle, painted decks and turret bands: a look's paint survives |
| `fleet.jpg` | ten ships, 1902 to WWII, five navies' looks and the generic one, at one scale: the unified look |
| `zooms.jpg` | today and new at 10, 3 and 1 px/m |
| `lights.jpg` | one bake under four lights: two suns, a low sun, a full moon |
| `turrets.jpg` | 18 turret shapes by navy and era, the one hitbox dashed over each |
| `navies.jpg` | seven navies' Great War ships at 3 and 1 px/m: whose ship is that? |
| `bows.jpg`, `sterns.jpg` | nine bows and seven sterns: the hitbox dashed blue, the waterline dotted orange |
| `silhouettes.jpg` | eight hulls' outlines, today and new |
| `wear.jpg` | the wear slider, 0 to 1 |
| `layers.jpg` | what the bake stores: colour, height, normal, roughness |

"Today" is our own SVGs lit by the bench (the height map's columns, turrets as plateaus with round barrels), so it is
close to the game but not a capture of it. The bench's sea is a backdrop, not ours. The bench also flatters a little: it
lights at 30 px/m and averages down, sharpens the lit picture (`light.py`, `sharp=.35`) and raises the light by 1.28. The
game does none of these, so judge a step by captures from the game, never against the mockups alone.

Captures from the ship viewer after R2 and R3 (2026-12-23): `r2-before-after.jpg`, `r2-fleet.jpg` (the destroyer at the
foot at wear 1), `r2-wear.jpg` (0, 0.3, 0.6, 1). After R2b: `r2b-fleet.jpg` (eight navies' hulls: Iron Duke, Derfflinger,
Courbet, Kongo, Bismarck, Richelieu, Iowa, Yamato), `r2b-1px.jpg` (the same at 1 px/m). After R4: `r4-turrets.jpg` (the shapes close up),
`r4-navies.jpg` (seven navies' ships to 1918 at 3 and 1 px/m), `r4-fleet.jpg` (R2b's eight again). After R5: `r5-masts.jpg` (a tripod,
a cage, a lattice, a merchant's derricks), `r5-funnels.jpg`, `r5-game.jpg` (Dreadnought on the map, listing, her masts' shadows
on the sea).

**The mockups are a direction, not a specification** (user, 2026-12-23). They were made without our source, on purpose, so
that today's drawing wouldn't anchor the style, and checked against the code once. What fits the game best wins as we
learn more; the aim is **rugged realism**. A choice that isn't clear is settled over reference pictures.

Checked on the mockups: the new drawing covers the same ground as today's (intersection over union of the two outlines at
10 px/m: 0.996-0.998 on Bismarck, Mikasa, Derfflinger and Iron Duke with the new turrets; 0.957-0.991 with the new hulls,
Bismarck's the furthest off for her flared bow).

## The look: rules

1. **No ink.** Edges come from the relief: a chamfer that catches the light, a dark foot where a wall meets a deck.
2. **Height is shown by shadow, not by paint.** Today each level up is a lighter grey. A ship is one paint; the four
   `levels` greys close to about a third of their spread.
3. **Everything has a thickness.** Bulwarks round open platforms, coamings, a hollow funnel with its grating, boats you
   can see into, barrels in steps with their blast bags.
4. **Surfaces at true scale.** Planks 26 cm wide and 7 m long, each its own tone; steel plates 6 x 1.6 m; linoleum in
   strips under brass edging where a look has it. A texture never changes the look's colour: its mean is the palette's.
5. **Used, by era.** Dirt in corners, soot aft of the funnels, bleached wood, a little rust at the hawse and the deck
   edge. Victorian ships are clean and polished, the coal-burning Great War the sootiest, the WWII ones the most worn.
6. **The look keeps its say.** Navies and eras still differ by palette, turret and funnel shape, dazzle, bands, brass,
   deck finish. The rules above are how a ship is drawn, never what colour she is.
7. **Whose ship is it?** The styles are there so a glance tells. What survives at 1 px/m does the work: the deck's colour,
   turret shape, bands and sides. Detail that blurs two navies together goes.
8. **Reads at 1 px/m.** Fine texture averages out by itself in the mips; what's left is the deck's colour, turrets,
   funnels and shadows, with more contrast than today.

## What stays

- **One physical model.** Parts come from `Ship.Hitboxes` through `TopView`, dressing from `Dressing` and `Clutter.Plan`.
  How far a drawing may stray from its hitbox is under "Leeway". Designs, hitboxes, `ShipDesign.Version`, design
  hashes and replays don't move, so nothing here can upset a playtest's replay.
- **The renderer.** Same single forward pass, same four textures a layer (colour, normal + AO, material, height), same
  mips, turrets as sprites of their own turned at runtime, no light baked in. Damage, drowning, wakes, fires, star shell
  and searchlights go on as they are.
- **Placement and its random streams**, and `looks.jsonc` as the one place for colours.
- **The profile** (`SideView`, `SideArt`) keeps its inks on purpose (decision 5). It takes its turrets from
  `TurretArt.LookTurretBody` and the looks' `turrets` names today, so R4 leaves it a copy of its own.

## Leeway: how far a drawing may leave its hitbox

Decided 2026-12-23. The rule was "a little over or under, never reshaped". From playing: the view is far out and nobody
aims a shell by eye, so a shell through a drawn corner is never seen. The allowance is **relative**: big parts get metres,
small ones stay strict.

| Part | Off the hitbox's outline, at most |
|---|---|
| Turrets | a quarter of the turret's radius, never over 1.5 m |
| The deck's edge along the sides | out 7.5% of the beam, at most 2 m (40% more over a flared bow); in 5%, at most 1.5 m |
| The deck's ends | 1.8% of the length, at most 4 m |
| The waterline | nothing: it never moves |
| Superstructure, funnels | 0.5 m |
| Directors, AA, masts, casemates, small gear | 0.2 m (a topmast tapers inside its hitbox by more) |

Positions, pivots, heights, barrels' lengths and the number of things never change. The hitbox doesn't move for a drawing. (Limits set here on 2026-12-23.)

**A limit, not a habit:** `fit` draws any point past the limit back to it, so a new shape can't break the rule on a big
turret. CLAUDE.md's sentence on this says so since R2b; the `verify` command wants 0.75 of a
mount's outline shared with its hitbox since R4 (0.85 of everything else's).

**Room to turn.** Over the 160 designs, 97% of the 358 main turrets can reach 1.25 of their radius without touching
anything fixed. The rest are midships turrets hard against a funnel (Iron Duke's Q, Orion's, König's) and a few wing
turrets, down to 1.03. So each turret type's reach is also capped by the room its tightest mount has.

## Hulls

Every ship has the same outline today: one pointed bow, one round stern, only longer or fuller. It is the biggest shape on
screen, and what is left of a ship at 1 px/m.

**The deck's edge is not the waterline.** From above we see the deck. What floats, what the wakes are baked from
(`WakeBake` reads the hull form at the waterline) and what floods is the section at the sea, and in our own hull form that is
already 0.6-3 m inside the deck's edge a side and starts 2-3 m behind the stem. So the deck's edge can take a navy's shape
while the waterline stays put. A flared bow then does what a real one does: it hides the first metres of its own bow wave.

A shape is an offset to the design's own planform, by distance from the end in beams, plus how far the end moves and how
round it is (`HullShape`; the mockups' `bench/hulls.py`). Which navy has which is `hull_ends` in `looks.jsonc`. The player's bow and stern numbers still show through it.

| Bow | Look | | Stern | Look |
|---|---|---|---|---|
| straight | generic, Great War; Portsmouth, treaty | | round | Kiel |
| plough | Portsmouth, Great War | | oval | Portsmouth to 1936; La Spezia to 1918 |
| ram | Kiel and La Spezia to 1918; the Victorians | | canoe | Toulon to 1918; Kure to 1936; Kronstadt |
| bluff | Toulon, Great War; Portsmouth, WWII | | counter | Brooklyn to 1936 |
| clipper | Kure, Great War; Brooklyn to 1936; La Spezia, treaty on | | broad | Brooklyn, WWII; La Spezia, treaty on |
| spoon | Kure, treaty; Kronstadt; Karlskrona | | transom | Portsmouth and Toulon, WWII; late destroyers |
| atlantic | Kiel, WWII; Toulon, treaty on | | narrow | Kure, WWII |
| needle | Brooklyn, WWII | | | |
| wave | Kure, WWII | | | |

- **Two of them uncover something.** A square transom cuts up to 3.5 m off the hitbox's round end: a shell can hit water there and
  do damage. A flared or raked stem reaches up to 4 m past it, where a shell does nothing. Both are past 1-2 m,
  at the very tips only, and that's fine (decision 1). A ram uncovers nothing: the shortened deck shows the hull's own stem ahead of it.
- **What stands on deck keeps its footing.** The edge never comes inside a turret, a gun, a block or a piece of gear. Checked
  on 157 designs (all but the three carriers, which keep their hulls, and `gangut`, whose file builds 874 m long): nothing
  newly hangs over the side, casemates and sponsons included since R2b (the edge stays within 0.2 m of the hull's own by them and
  eases away over some 15 m). True distance from the hitbox: 1.1 m out and 1.5 m in at the median design, 4.0 m at most.
- **Merchants** have their own, whatever the navy: a straight stem and a counter stern, from WWII a raked stem and an oval one
  (`style_hull_ends`). Carriers and planing boats keep the design's hull.
- **Torpedo craft** (under 16 m of beam) get no rams or needles: a straight or raked stem, and a square stern in the late eras.

What follows the drawn edge in the game: the colour, the height map (so the shadow has the new shape too), raised decks, the
rail, the hawse and bollards, and the canvas (3 m past the drawn ends). What doesn't: `Hull`, `HullForm`,
the hitboxes, rooms, wakes. The table's ship icons keep their one shape: at 6-40 px long a bow is two or three pixels.

## Turrets

One hitbox (a flat front, straight sides, a round back) under 18 drawn shapes. In `bench/turrets.py` a shape is half an
outline in units of the radius, a slope for its front, cheek, side and rear plates, roof gear, canvas and a barrel profile.
In the game that is `TurretShape` and `TurretArt`; which navy has which is `turret_shapes` in `looks.jsonc`. (A look's own
`turrets` is the inked profile's drawing now, a copy of its own in `SideArt`.)

| Shape | Look | What tells it |
|---|---|---|
| horseshoe | Portsmouth, Great War | round back, three sighting hoods along the front |
| box | Portsmouth, treaty on | a plain rectangle, wide flat face |
| hexagon | Kiel, to 1918 | six sloped sides round a small flat roof, bare gun ports, hooped barrels |
| facet | Kiel, treaty on | the same grown long, rangefinder ears at the back |
| slab, longslab | Brooklyn | straight sides, black gun covers; later longer, with big ears |
| egg | Kure, to 1918 | an oval with sloped edges all round, pale gun covers |
| octagon | Kure, treaty on | a rangefinder tube lying across the roof |
| twin | Toulon | widest forward, tapering aft, a wall down the middle |
| oval | La Spezia, Great War; Brooklyn, Victorian | smooth, no corners, no covers |
| wedge | La Spezia, treaty on | a pointed prow, a square back |
| pill | Kronstadt | straight sides, two round ends, one big cupola |
| spade | Pola | round front, narrow tail, a long hump on the roof |
| shield | Karlskrona, Suomenlinna | short, one large dome |
| drum, barbette, mushroom | the Victorians (Portsmouth, Karlskrona, Weihaiwei, Ferrol, Tersane, generic; La Spezia; Toulon) | a domed drum; a hood in an open ring; a cone under a sighting hood |
| plain | generic | what we have now, with plates |

`tegetthoff` wears the generic look; in Pola's she has the spade. Kiel's Victorian ships share the hexagon for now. The mockups gave
the small navies one shape for every era; in the game their later eras differ (Ferrol and Weihaiwei buy Portsmouth's, Tersane
Kiel's), and so do their later hulls, which had kept a ram to 1970.

## Wear: one smooth slider

`wear`, 0 to 1: 0 is fresh from the yard, 1 the end of a long war, **0.45 the default** (user, 2026-12-23: a bit worn, not shabby, in the scenario battles; 0.6 before). It scales everything at once (dirt,
soot, rust, bleaching, paint gone to primer) over the era's own table, so a Victorian at 0.6 is still cleaner than a
coal burner at 0.6.

**What it's for** (user, 2026-12-23): later, a sign that a ship is due for a refit or maintenance. So wear belongs to the
**ship**, not to her class's bake, and rust says it more than grime does.

- **How** (built 2026-12-23): the bake stores *where* wear shows, in the material texture's last two channels: dirt (the light
  it takes at wear 0.6, a little below 0 where wood has bleached) and rust (the wear it breaks out at). The ship
  shaders scale both by the ship's own number (`Include/shipwear.glsl`, `applyWear`), so one bake serves every ship of a
  class at any wear, and the slider is live.
- **Nothing jumps:** dirt grows evenly with the slider, and each rust spot has its own point on it where it breaks out.
- **Where it's set:** the design (`look.wear`, the designer's View > Style), through `SpriteMeta.Wear` into each ship's quad
  (`ShipQuad.Look`), 0.45 when unset; `-wear=` for captures. **For upkeep later:** the draw list needs only a number a ship from
  the snapshot in place of the design's.
- **By era:** `era_wear` in `looks.jsonc` (grime, soot, rust, weathered wood).
- **Cost:** 137 MB more at Jutland by the sum of the layers (the material layer is RGBA now); no GPU time that measures
  (nine Bismarcks, 3.6 ms a frame before and after).

## What changes

| Piece | Today | New |
|---|---|---|
| A part | drawn in the colour scene, and again as a `HeightColumn`; the relief is put together from both | one **solid**: outline, height profile, paint key, finish. Colour, relief, height and material all come from it |
| Edges | ink strokes at half weight | a **chamfer** profile (width, drop), a new `Relief` kind |
| Hollows | dark fills | a **well**: a fill that lowers the relief (funnels, tubs, boats, bulwarks) |
| Decks and plates | vector lines, planks 1.25 m wide | a **finish** worked out per pixel in `shipbake.frag`: planks, plates, linoleum, canvas |
| Wear | none | marks of dirt, soot and rust drawn with the parts, hollows from the AO, scaled in the ship shader ("Wear") |
| Height map | R8, a solid column under every pixel | RG8: the tallest solid, and the top of what **hangs clear** over it (yards, a mast's legs, struts and tops, derricks, jibs, a director's arms) |
| Sampling | colour 8x MSAA, but its shader runs once a pixel; relief one sample a pixel | every layer baked at 2-3x and averaged down: a rail or a chamfer under a pixel wide survives, and a plank's seam (0.4 px at 10 px/m) doesn't shimmer |

**What hangs** (built in R5) is what makes masts and yards throw thin shadows with light under them instead of walls. In
`hullShadow`'s march a sample then blocks the ray only when the ray passes within half a metre under its top, and less the further
the shadow falls (the sun's half degree). That's one more fetch a step. If the march ever costs too much: the bench keeps the tallest height of each 16 x 16 block and
skips blocks the ray is already over, which made it several times faster.

**Two heights, not three.** The first plan kept the top and the underside and forgot the deck under a yard. Built, the first
channel is the solid as it always was, so the damage, the drowning and a heeled hull read what they read before, and the
underside is taken as a fixed thickness: everything that hangs is thin. In the mips the solid keeps the tallest and what hangs goes
once it fills less than half a pixel (`Mips.Heights`), or a yard would grow to a pixel's width. Heights come in 0.25 m steps,
which shows as teeth in the shadow of something that slopes gently, so derricks and jibs lie level.

**Cost to check, not yet measured.** Bismarck's bake is 0.19 s (2026-12-23, DevRelease); at 3x every layer has nine times the
pixels, and the normals and AO are made on the CPU. The load must not grow by much: measure in R2, and move the averaging, normals
and AO to the GPU if it does. Four textures a layer stay four; the height map doubles (about 1.2 MB more a
Bismarck, against the 736 MB of all the art at Jutland on 2026-10-14). The finish and wear run once a class, on the
bake's threads. The frame's cost should not move apart from the march's extra compare. BC compression is still the
lever if memory bites.

## What the anchors do that we don't take

- The sun baked in, and shadow PNGs: ours turn with the ship and the time of day.
- Their filmic tone curve: the game's shoulder stays. The mockups are lit with `LightTable`'s own sun and sky.
- Seaplanes, catapults and cranes placed by hand: these need the generator to know them first.

## Steps

Each is visible on its own and could be the last for a while. Each ends with captures at 10, 3 and 1 px/m, a high sun, a
low sun and night, set beside the step before.

**R0. The look agreed.** Done 2026-12-23.

**R1. One part, one solid.** Done 2026-12-23: `Parts` lays the hull's parts lowest first, each part's nodes carry its
heights (`Style.Relief`), and the colour, relief, height map and material are all baked from that one drawing
(`HeightColumn` and the second scene are gone; what hangs clear, the yards, is marked `Hangs` and stays out of the height map
until R5's underside). The colour moved by 0.01% of a hull's pixels at the median design; where the two copies had
disagreed the physical model won: wing turrets' sponsons are drawn now, raised decks on leaning sides keep to their own
outline, and gear no longer vanishes under the roof it stands on (the tanker's boats). Round heads and boats cast round
shadows. The bake takes 7.3 s for 73 designs, from 7.8. `png-check` was already broken (Python's turret names have no
rangefinder in them) and goes for good in R4. The step as planned: `HullArt`, `TurretArt`, `Clutter` and `HeightColumns` emit solids; the four layers are drawn
from them. No visible change meant. *Done when* `svg-check`, `sprite-check` and `png-check` pass, or differ only where
the two old copies of a part disagreed.

**R2. Finishes and edges.** Done 2026-12-23. The bake is one pass at 3 x 3 samples a pixel drawing every layer together
(`shipbake.frag`), then a resolve that averages them down and makes the normals and AO (`shipresolve.frag`): no MSAA and no
layer work on the CPU any more. `Finish` (planks, plates, linoleum, roofs) and `Relief.BevelW` are the new node attributes; a
well is a later, lower plateau. Inks, plank lines and rims are gone from the plan (`Painter.Ink`: the profile keeps
its own), the greys closed up (`Painter.Level`), open platforms stand inside bulwarks, funnels are hollow under gratings,
guns take the ship's grey but for the Victorians' (`black_guns`). *Measured:* 0.03 s a ship's bake from 0.1; Jutland's 53
classes' art 17 s of thread time from 33. Tests: every finish keeps its colour within 2 levels (linoleum 4, for its brass),
the default wear moves an open deck's mean by under 5%, tiles don't show. `png-check` went with the inks: there is nothing of
Python's left to compare. Done along with it: most of R5's bulwarks, funnels, AA tubs, searchlights and directors, and R6's
ground tackle and breakwater. The step as planned: chamfers, wells, the finishes in the bake shader, the flattened greys, the outline at 0, the
finer relief. The biggest change for the work: decks and plating go realistic on every ship at once. *Done when* a
finish's mean colour is the palette's within 2 levels, on every look, and the bake's time is measured beside today's.

**R2b. Hulls.** Done 2026-12-23. `HullShape` bends the design's planform to its navy's bow and stern inside the leeway, and
`TopView`'s hull, deck, raised decks and tumblehome steps all take it, so colour, relief, height map and gear follow by
themselves; a ram's stem is a ridge falling from the deck to the waterline. The limits blend in rather than cut, or the edge
kinks. `HullShapeTests` holds every shape on every design (gangut too): sides 2.2 m out at most (over a flared bow) and 1.5 m
in, tips 4.05 m, nothing newly over the side, 0.2 m at casemates, no kinks. The ships' goldens didn't move, so neither did
what the wakes are baked from. The step as planned: the bow and stern shapes as an offset planform in the drawing, `bow` and `stern` in the looks, the canvas's
margin. Early, because it changes recognition at every zoom and touches little code. *Done when* a test over every design
finds no edge past its leeway and nothing off the deck, and the wakes' bakes are bit for bit the same. **Casemates count**:
the bench's check left them out, and on a narrowed stern (Courbet's canoe) they stick out further than they did.

**R3. Wear.** Done 2026-12-23, with R2 ("Wear" says how it was built: live in the shader, not worked into the bake). As
planned: the wear pass, the era table and the slider ("Wear"), with its row in the designer's Style menu. *Done when*
dragging it from 0 to 1 shows no pop, and wear's own darkening has a limit: at the default 0.6 a deck's mean stays within 5%
of the palette's (a sunlit strip of the mockup's Derfflinger came out about 10% darker than today's).

**R4. Guns.** Done 2026-12-23. `TurretShape` holds the 18 shapes, fitted to the leeway and to the room each type's tightest mount
has; its plates are cut where their planes meet, so the hips are true. `TurretArt` draws them: barrels in their navy's steps,
canvas or bare ports where the guns come out of the plate, roof gear, the long rangefinders' hoods at the hitbox bar's ends;
dual-purpose houses, open shields, casemates and torpedo tubes redrawn too, one way for every navy. `TurretShapeTests`, every
shape on all 126 armoured turret types: 1.48 m out at most and 0.89 m in, 15 types held short by their room. Bismarck's, Kongo's
and the rest tell apart at 3 px/m; at 1 px/m a turret is a light or a dark dot and its bands, and the deck and hull do the work.
The step as planned: the turret shapes with `fit` and the room cap, the looks' new `turrets` names, DP and open mounts, casemates,
torpedo tubes. The profile and the ship card keep their own drawing. *Done when* a test over every design finds no
turret past its leeway or its room, and `navies.jpg` made from game captures still tells the navies apart.

**R5. Upperworks.** Done 2026-12-23. The height map's second channel for what hangs clear ("What hangs"), and the march's test. Masts
redrawn: a pole with a thinner topmast (1 m thick for 1.4), tapered yards, a tripod's sloping legs, a cage's crossed struts, a
lattice's braced legs, tops you can see light under. Funnels stand in a skirt of casing with steam pipes up their sides, in all four
shapes and both caps. Derricks and jibs with their lacing, guardrails round the decks (paint only: too thin for a shadow).
AO and normals no longer see what hangs, so the deck under a yard isn't outlined. Bulwarks, directors, searchlights and AA tubs
came with R2. *Measured:* no GPU time that shows (nine Dreadnoughts, medians 1.6-2.2 ms before and after); Jutland's art 16.7 s of
thread time, as before; the height map's second byte is about 60 MB more there, by the sum of the layers. The step as planned: bulwarks, guardrails, funnels (four shapes, two caps), mast kinds, directors, searchlights, AA. The
underside channel and the march go in here.

**R5b. Turrets as tall as they are.** Done 2026-12-23. Asked for by the user on R4's pictures: the shadows made the turrets look fully
flat. The reason was theirs too: the shadow was the turret's silhouette at its roof's height, slid along the deck, which is
what a sheet of paper casts. Now it is cast by the solid: the bake keeps each turret's own height map (over its foot, in steps of
1/16 m; the house as tall as its hitbox, its plates and hoods where they are, the barrels hanging clear at their own height), and
the shader follows each point's ray toward the light through it (`turretShadow` in shipshadow.glsl). The same map lets a turret
shade itself: hoods and cupolas its roof, plates turned from a low sun, the house its barrels (`turretSelfShadow`). Casemates no
longer throw a disc on the sea. Pictures: `r5b-shadows.jpg` (before, after). *Measured:* nine Dreadnoughts' GPU medians about 2.1 ms
before and after by day; too scattered to tell at a low sun. The same day, turrets shading each other: each takes
the shadow of the nearest whose guns stand over its roof (`ShipArt.CastersOf`), through that one's height map in its own draw;
`r5b-over.jpg`, off and on. Only one other, and only a higher one: two on a level don't shade each other. *Still open:* the CLI's
`Preview` sheet still slides silhouettes.

**R6. Deck gear.** Replanned with the user 2026-12-23: the old clutter (`Clutter.cs`) goes whole, placement and drawings, since it
reads as bad random numbers: even spacing, mirrored dots, everything one size. Pictures: `img/r6-before-after.jpg` (Iron Duke,
Kongo, Iowa), `img/r6-close.jpg`, `img/r6-fleet.jpg`.

Rules:
- **Drawing only.** No weight, no hitbox, nothing in the design or the damage (user). It keeps off the ship's own parts.
- **Everything is there for a reason**, placed by what it serves, the biggest first: cowls or intakes round each funnel;
  skylights over the real engine rooms; the big boats side by side within reach of a derrick or a pair of cranes; sea boats at
  davits; ready-use lockers behind each light gun; nets, scuttles, bitts, booms and the degaussing cable along the deck's
  edge; capstan, anchor, reels and the ways below at the ends; lockers and hoses against the walls.
- **Three sizes.** Boats of 9-15 m and light deckhouses of 4-8 m, then skylights, winches and floats, then vents and lockers.
- **Free ground is known**: a 0.4 m grid of every surface, its height, what stands on it, and how low a gun trains over it.
  A group takes the free spot that costs least by its own rule. Chance only varies the rule's wishes, seeded by the design.
- **Broken symmetry** (user: the eye is extremely sensitive to it): only what a real ship pairs is paired (vents at a funnel, sea
  boats, cranes, floats). Stowed boats, deckhouses, hatches, winches and lockers stand to one side or the other.
- **Era and navy choose.** Eras: cowls, nets and coal, wooden boats (to 1920); mushroom vents (treaty); trunks, floats,
  lockers, cable, motor boats (WWII); raft canisters (after). Navies: R6b.
- **Great War ships are busy amidships, later ones cleaner** (user: a fair start; Iowa's first mockup was a bit too busy, so
  `busy` and the floats and lockers of the WWII kit came down;
  the Great War midships were toned down a little afterwards too: a boat or two fewer, `busy` 0.7).

Steps:
- **R6a. In place of the old clutter.** Done 2026-12-23: `GearPlan` places, `GearArt` draws, the kits are `gear_kits` in
  looks.jsonc (by era; merchants have two of their own through `style_gear`, with the design's own boats at davits).
  `GearPlanTests` tries every kit on all 161 designs: 112,000 pieces, none in another, in a part of the ship, across a step, over
  the side or in a main gun's way. Placing takes 11-18 ms a battleship. A Jutland loads in the same time (8.5 s against 8.4), but
  its art takes about 30 s of thread time against 23: more to place, draw and bake. The random order of a row of boats
  was first drawn inside a LINQ sort, which the CLI (built for AOT, LINQ for size) ran differently from the game: chance is
  drawn in plain loops.
- **R6b. Navies.** Done 2026-12-23 (`img/r6b-navies.jpg`, one Great War hull in eight navies' looks; `img/r6b-wwii.jpg`, Bismarck
  in four): `navy_gear` in looks.jsonc, a few lines a navy laid over the era's kit. It sets the boats and how they are stowed
  (abreast, two wide in line, or nested one in another), derrick or cranes, the share under canvas, the colours of wood, canvas
  and cowl mouths, the form of cowls (bell, square scoop, broad mushroom), intakes, deckhouses and rafts, nets or none, and
  rolled hammocks round Kure's bridges. Impressions of each navy, not researched ship by ship. Cranes now stand by the ship's
  sides, each jib over its own side's boats and clear of guns, funnels and masts.
- **R6c. Casemate batteries.** Done 2026-12-23 (`img/r6c-done.jpg`). The half ball on the ship's side is gone (user): the gun stands
  inside, its barrel out of the side through a sleeve that runs back under the deck, so no angle shows water behind it. The user
  picked it from `img/r6c-casemates.jpg` (option A; bays over the guns scalloped the ship's edge from afar). Then the pivot itself moved
  inside, in the ship's model (user; docs/shipgen/DECISIONS.md, Version 67): a trained gun leaves the side at its own spot.
- **R6d. The ship card as an aerial photograph.** Done 2026-12-23 (`img/r6d-card.jpg`, `img/r6d-photos.jpg`): `AerialPhoto` prints the
  lit sprite, her shadows with it, on a sea and wake of its own shader (`aerial.frag`), as a vertical photograph of her under way: film
  that sees blue and not red (Kure's linoleum goes dark), a soft lens, grain, dust, fiducial marks, a white border. It is to scale
  with the profile, which stays inked. The sea and wake are the picture's own, not the map's; every ship gets the same speed.
- **R6e. Merchants and the card's side view.** Done 2026-12-23 (`img/r6e-merchants.jpg`, `img/r6e-sides.jpg`). Merchants have a working
  ship's gear (`GearPlan.Merchant`): a pair of winches to each hatch at the masts, hold ventilators, timber, crates or a covered load
  lashed to one side of a hatch, a windlass and a warping winch; from WWII liferafts on skids at the shrouds; a tanker her pipes,
  manifold, hose posts, tank lids and catwalk. The profile draws the same gear list from the side (`GearSide`), so the card's two views
  show one ship. The layout's own boats went from the warships: nothing drew them, and they took room on deck.
- **R6f. Carriers' edges and the smallest craft** (PT boats): later, when they are properly introduced into the game (user, 2026-12-23).
- **Later**: a say in the designer (how much, which boats), once the defaults look right (user).

**R7. The rest of the fleet.** Flight decks and their markings (with the carriers, later: R6f), awnings, recognition
stripes, hull numbers, tumblehome sides. None of these is in the mockups. Then the scorches, shell holes and torn ends
over the new decks.
- **Damage over the new decks.** Done 2026-12-24 (`img/r7-damage.jpg`, before and after). Burns were a flat brown laid over the
  drawing with a random value a pixel, and holes had ribs every 0.6 m, which over the new decks read as planking. Now
  (`shipmap.frag`) a burn darkens her own sprite, wear and all, so planks, plates, boats and gear show through it; a wrecked part
  burns only on what stands over its foot, in patches when damaged and whole when destroyed, with rust where the paint is gone; a
  shell's mark throws its soot in rays; a hole has a torn edge with bare steel at its lip, dark below, the sun reaching in, and in a
  wide one beams every 1.2 m, some gone. Tears are measured in metres off their edge, so a wide one isn't ragged in lobes. The
  noise is smooth and each octave goes when the pixels are wider than it. The GPU time wasn't measured. Ends
  off and ships broken in two needed nothing (`img/r7-breaks.jpg`). Found on the way: a shell's gas threw whole superstructures off
  (docs/visuals/destruction.md decision 2), fixed the same day.
- **Awnings.** Done 2026-12-24 (`img/r7-awnings.jpg`: before, A rigged, B struck). They were a flat sheet with the hatches and
  vents standing on the canvas. The user picked B for now: struck for action, each bay's canvas rolled and lashed along the
  quarterdeck's rails, cut short of the bollards and gear there (`HullArt.AwningsStruck`).
- **Hull numbers.** Done 2026-12-24 (`img/r7-numbers.jpg`). They lay under the capstans; now between the breakwater and the capstans,
  the deck gear keeping off them (`HullArt.NumberSpot`, `GearPlanTests`). A small ship with no room there keeps hers over the
  ground tackle; a merchant has hers on the bow alone.
- **Recognition stripes** stay as they are: R2's paint and R3's wear already show the planks through them.

**R8. Tuned by eye** at a Jutland and in the ship viewer; memory, bake time and frame time against today's.

- **Costs, measured 2026-12-24** against the build before R1 (`385d65eff`), a paused Jutland at 1080p, DevRelease, two runs each:
  art 18-19 s of thread time (23-26 before), all in 7.7-8.0 s after asking (7.7-8.2); the graphics card's memory about
  2.9 GB over idle (5.6 before; the cause not looked into); the scene's GPU time the same within the noise, at 3 m/px and with
  six ships at 0.3 m/px. R7's damage shader against the old one on a Bismarck under fire at 0.13 m/px: 2.5 ms a frame both
  (0.05-0.08 ms more at the median).
- **The light** (decision 3; `img/r8-light.jpg`): the rework's wear and gear made decks 4-16% darker by day than before (six
  ships, mean linear luminance; to 20% at a 5° sun), on top of the mid sun's dimming. `LightTable.ShipGain` (`-lights=gain:1.28`)
  is a gain by day on the ships alone, gone by night: 1.28, the user's pick over 1 and 1.5 (2026-12-24). The ship card's
  photograph keeps 1: its print has an exposure of its own, and the gain washed out the turret roofs.
- **Seen:** steaming with the wind behind them, the battlecruisers at 16:15 all but vanish at 1.2 m/px under their own
  funnel smoke; without the smoke field they read well. The smoke's look, not the sprites'.

**When:** this is drawing only, so it can't disturb the alpha: R1 can start any time (nothing shows). R2 and R3 should land together, since
fresh planks without wear look like a model kit. If the alpha should show the new look early, R1-R3 alone carry most of
it.

**Checks.** `svg-check` compares display lists, which can't hold a per-pixel finish. The solids and their finish
parameters go in the goldens as text; what the shader makes of them is judged on a contact sheet of about 20 ships.

## Seen on the way

- ~~**Ships look dim under a mid-height sun.**~~ Settled in R8. `LightTable` is set so a deck shows its palette colour with the sun
  overhead; at 46° it is about a fifth darker. The mockups raise the light by 1.28. Today's flat ships need this as much
  as the new ones do (decision 3).
- ~~**Bare midships.**~~ Filled by R6. On the dreadnoughts the new decks show how little stands between the funnels and turrets: Iron Duke
  has two boats and some vents where the real one was crowded. Dressing can fill it (boat stowage, derricks, coaling
  gear) with no hitbox. A job of its own, after R6.
- **Crowded directors.** Bismarck's rangefinders overlap one another by the funnel. That is the layout, and flat drawing
  hid it.

- **Kongo and Mikasa share a turret shape** (both Kure before 1918), and both are close to La Spezia's oval at range. The
  deck colour keeps them apart; a sharper Kure shape is cheap if it doesn't.

## Decisions

1. **Leeway** (2026-12-23): 1-2 m between a hitbox and its drawing is fine for turrets and the hull, less for smaller parts,
   as a relative error; more at a flared bow, whose deck is far wider than its waterline. **The very tips may go past
   it** (raked stems up to 4 m out, cut transoms up to 3.5 m in): what counts is the error against the part's size, and 4 m
   is under 2% of a ship's length. The numbers above are mine, inside that.
2. **Wear** (2026-12-23): relatively worn, on a smooth slider in the generator.
3. **The light at a mid sun** (2026-12-24): 1.28, as the mockups use, settled in the game (R8).
4. **Dazzled decks** (2026-12-23): milder, tuned in the game. The mockups now paint decks at half the look's `dazzle_decks`;
   sides, upperworks and turret bands keep their full strength, since they are what tells a navy at a glance.
5. **The profile and the ship card** (2026-12-23): the profile stays inked on purpose, for now: a stylised drawing there.
   The card's plan is the baked sprite and takes the new look; the old drawing isn't kept for it. An idea for the card (user):
   the plan as a black and white photograph from above.
6. **The style is ours to change** (2026-12-23) as the work shows what fits the game: rugged realism; reference pictures
   where it isn't clear.

## Open

- The profile's stem: it stays inked, but a ram or a clipper drawn from the side should agree with the plan some day.
