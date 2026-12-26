# Fleetwright

Fleetwright is a naval game written in C# on .NET 10, rendered with the SDL3 GPU API (via ppy.SDL3-CS). The exe opens the world (the globe of water on its sim thread, `Map/`), with the ship designer and the hitbox, ship and profile viewers (test tools for the ship generator) as further tabs, in a Dear ImGui UI; game code builds on top of it.

## Build and test

```bash
dotnet build          # whole solution (Fleetwright.slnx)
dotnet test
```

## Run: the designer and the viewers

```bash
dotnet run --project src/Fleetwright                                       # the launch screen (docs/map-ui/launch.md): the last scenario played picked; Begin opens the map
dotnet run --project src/Fleetwright -- -launch=jutland -ui -screenshot=200   # the launch screen with a scenario picked (-launch alone: the last played), even with other flags
dotnet run --project src/Fleetwright -- -map=56.7,5.8,0.1 -time=1916-05-31T15:48 [-speed=30000|fine] [-paused]   # map camera: lat,lon,m/px; world start UTC; -speed=fine the fine tier flat out (§ held)
dotnet run --project src/Fleetwright -- -ships=dreadnought:9 -map=56.51,4.02,3 [-select=1]   # dev ships in the North Sea (sprites close, icons far), every other turning to 135°
dotnet run --project src/Fleetwright -- -ships=dreadnought:1:0@59.03,5.50,90,15 -ships=destroyer@59.035,5.5,80 -select=1 -map=59.02,5.6,8 -speed=30   # dev ships placed (lat,lon,heading[,kn]; repeatable): onto Norway, sliding round a headland
dotnet run --project src/Fleetwright -- -ships=dreadnought:1:0@56.5,4.0,0,0 -ships=dreadnought:1:0@56.5,4.13,0,0 -fire=1:56.5,4.13 -map=56.5,4.12,2 -select=1   # a dev salvo (ship[:battery][:ap|common|he]:lat,lon; by the magazine order without a kind); the dev panel's (F1) salvo row arms a click on the sea and picks the kind
dotnet run --project src/Fleetwright -- -ships=lion:1:0@56.5,4.0,0,0 -ships=destroyer:1:1@56.5,4.04,0,0 "-loadout=1:main:he|secondary:RN 1906 light HE (lyddite)" -engage=1:2 -nopause -speed=10   # a dev ship's loadout (docs/battle/shells-armour-damage.md S5): ship:battery:shell[@share][+shell...], | between batteries; a shell a template's name, a block of the design's, or ap|common|he (the battery's own); a scenario's ship or unit takes "loadout"
dotnet run --project src/Fleetwright -- -ships=super_dreadnought:1:0@56.5,4.0,0,0 -ships=super_dreadnought:1:1@56.5,4.23,0,15 -engage=1:2 -select=1 -speed=30 -map=56.5,4.0,0.45   # fire control: ship[:battery]:target engages (the strip's Guns: right-click an enemy, or Engage… then click her; Hold fire)
dotnet run --project src/Fleetwright -- -ships=dreadnought:2 -captain=2:follow:1:800 -select=2   # a captain: follow:target[:m], run:target, keep, none
dotnet run --project src/Fleetwright -- -ships=super_dreadnought:1:0@56.5,4,0,10 -hole=1:stern:-1:3 -flood=1:engine_room:1 -jam=1:0 -wreck=1:funnel -burn=1:20 [-sink=1:foundered] [-ignite=1[:mount]] -select=1 -map=56.5,4,0.3   # dev damage: holes, flooded spaces, a jammed mount (-jam=ship:mount:min clears after min minutes), a wrecked part, a fire, going down; -ignite a magazine set alight in her gas, its race landing over its seconds (docs/battle/workers.md ET)
dotnet run --project src/Fleetwright -- -ships=dreadnought:6 -group=1,2,3,4,5,6:column:500 -select=1   # a group: column, abreast, echelon-s, echelon-p
dotnet run --project src/Fleetwright -- -ships=dreadnought:4:1 -group=1,2,3,4:column:500 -search=1:ladder:10:3:6 -speed=1000   # a search on rails (ladder, square, sector, patrol); :1 the side
dotnet run --project src/Fleetwright -- -scenario=squadrons [-nopause] [-speed=10]   # two squadrons fight (fire at will, Fight); -nopause: the player's encounters don't pause the clock
dotnet run --project src/Fleetwright -- -scenario=flotilla -nopause -speed=30   # torpedo boats attack a battle line (docs/battle/fighting.md 4.6)
dotnet run --project src/Fleetwright -- -ships=destroyer:1:1@56.5,4.05,0,25 -smoke=1[:off] -smokelook=gain:1,lift:1 -select=1 -map=56.5,4.05,2   # the smoke field drawn (docs/battle/smoke.md Z5; Map/Smoke/SmokeFieldLook.cs: on, gain, lift, edge, grain (Z5d), the world view's billow, curl (V3), turn, life and seen (V4: the eddies' turning, their layers' lives), relief, shadow, half (V11: lit at half resolution), cull (0: the whole world's smoke drawn, not the view's alone), clear (the share left out over ships) and clearedge (docs/visuals/hits-and-fires.md V2), parts (1 accumulate, 2 resolve), levels); a dev ship makes smoke (docs/battle/smoke.md Z4: her funnels burn rich, drawn so; the strip's "make smoke" toggles it for the selected ship while the field's on); the smoke field is on by default (docs/battle/smoke.md decision 12), -smokefield=0 turns it off
dotnet run --project src/Fleetwright -- -ships=lion:1:0@56.5,4.0,0,0 -ships=destroyer:1:1@56.5,4.02,180,0 -searchlight=1:on:2 -time=1916-06-01T00:30 -map=56.5,4.012,1.5 -nopause -speed=10   # a dev ship's searchlights (docs/battle/night.md Q4): ship:on:target[:n] (held on a contact of her navy's), ship:search:centre:half[:n] (degrees off her bow), ship:ready, ship:off; the map draws a beam as a placeholder line
dotnet run --project src/Fleetwright -- -ships=nassau:1:0@56.5,4.0,0,0 -ships=destroyer:1:1@56.5,4.04,180,0 -starshell=1:2 -time=1916-06-01T00:30 -map=56.5,4.025,3 -nopause -speed=10   # a dev ship lights a contact with star shell (docs/battle/night.md Q5): ship:target, 0 stops; one mount takes the task, the map draws a flare as a placeholder disc
dotnet run --project src/Fleetwright -- -ships=nassau:1:0@56.5,4.0,0,0 -ships=destroyer:1:1@56.5,4.02,180,0 -challenge=1:2 -time=1916-06-01T00:30 -map=56.5,4.01,3 -nopause -speed=1   # a dev ship challenges a contact (docs/battle/night.md Q6): ship:target; her bridge lamp flashes at her 8 s, the reply's awaited 20 s; unanswered, her navy knows the contact for a foe
dotnet run --project src/Fleetwright -- -ships=super_dreadnought:1:0@56.5,4.0,0,0 -ships=destroyer:1:1@56.5,4.04,0,0 -torpedo=2:1:4 -nopause -speed=10 -map=56.5,4.02,2.2   # a dev spread: ship:target[:n], aimed at the truth (the strip's Torpedoes "Fire at…", then click an enemy)
dotnet run --project src/Fleetwright -- -scenario=jutland [-map=56.82,4.63,4]   # a scenario (Content/Scenarios; also the world tab's picker, or drop the file on the window): the Jutland, 250 ships
dotnet run --project src/Fleetwright -- "-replay=C:/Users/.../My Games/Fleetwright/Replays/20261121-105836 Squadrons.replay@15:45"   # a replay (Sim.Missions/Replay.cs) made again and played to its end or @HH:MM[:SS], then paused: the player's from there (a tester's bug at its moment)
dotnet run --project src/Fleetwright -- -scenario=squadrons -crash=frame:300   # a crash on purpose (frame:N the frame loop throws, thread:N a thread nothing catches after N s): the crash report in My Games/Fleetwright/Logs (AppLog)
dotnet run --project src/Fleetwright -c DevRelease -- -scenario=jutland -paused -builders=4,8 -screenshot=1500   # the load's lines (docs/map-ui/launch.md L0): classes compiled, placed, running, art in, memory; -builders= the class registry's threads beside a running world[,while none runs]
dotnet run --project src/Fleetwright -- -view=designer                    # the designer on bismarck (any designer flag below opens it too)
dotnet run --project src/Fleetwright -- -ship=shipgen/designs/yamato.json [-new] [-section=0-7] [-units=imperial] [-steps=speed:-2,belt:+3]
dotnet run --project src/Fleetwright -- -screenshot=30 [-output=ship.png]   # save frame 30 (default screenshot.png), exit
dotnet run --project src/Fleetwright -c DevRelease -- -scenario=jutland -nopause -speed=240 -follow=1 -map=56.8,5.5,60 -ui -screenshot=@16:15   # a capture by the world's clock (once it passes 16:15; @HH:MM:SS too): side-by-side comparisons of the same moment (docs/map-ui/fire-marks.md)
dotnet run --project src/Fleetwright -- -scenario=squadrons -nopause -speed=1 -screenshot=@16:15 -film=72:0.5 -output=film.png   # a film, to judge motion: 72 captures from the screenshot on, one each 0.5 s of the world's clock (film-000.png ...)
dotnet run --project src/Fleetwright -- -screenshot=30 -ui [-size=1920x1080] # the window as seen, ImGui included
dotnet run --project src/Fleetwright -- -view=hitbox [-camera=bow|quarter|side|internal|plan|ahead|astern|BEARING:ELEVATION] [-show=all|outside|internal|rooms|armour] [-clip=AFT,FORE[,port][,cut][,y=LO:HI][,z=LO:HI]] [-hitray]   # -clip: the clip box at start (the view framed to it; y= a slab across, z= a deck's slice, m over the main deck); -hitray: a right click fires a ray through the tracer
dotnet run --project src/Fleetwright -- -view=hitbox -camera=internal -show=internal -clip=-40,40,port "-hitshot=10,0,0,25,90,0,ap,at=6"   # a shell fired at start through ship point X,Y,Z from RANGE_KM and ASPECT (° off the bow)[,battery index[,ap|common|he]][,at=S: playback held at S s] (HitboxScene.Shot.cs)
dotnet run --project src/Fleetwright -- -view=ship [-navy=kure] [-era=wwii]
dotnet run --project src/Fleetwright -- -view=profile                      # the ship card's side view
dotnet run --project src/Fleetwright -- -lights=roughness:0.5,specular:0   # the ships' light table knobs (ShipLight.cs: roughness scales the looks' materials; gain, the ships' brightness by day; eye, the night eye's gain, below, purkinje, moonsky: docs/visuals/night-lights.md Q10a; lightknee, the eye's response to artificial light, Q10f), for side-by-side captures
dotnet run --project src/Fleetwright -- -view=ship -viewer=sun:300:30,shade:normal,at:10:0:8 [-wear=0.8]   # the viewer for captures: sun, moon, debug view (lit, albedo, normal, ao, ...), centre and zoom, wear:0-1
dotnet run --project src/Fleetwright -- -uiscale=1.25                     # UI size over the window-height scale (1080 px = 1.0), over the player's saved option for this run
dotnet run --project src/Fleetwright -- -map=56.7,5.8,150 -grid=units:nm,squares:100,graticule:300   # the map grid's knobs (docs/visuals/grid.md; Map/GridLook.cs: units (nm, km), hidden, minorfrom, majorfrom, majorat, labelfrom, labelat, minoralpha, majoralpha, minorwidth, majorwidth, squares, graticule (the blend band, m/px at 1080p), reanchordeg, reanchornm, reanchors)
dotnet run --project src/Fleetwright -- -scenario=squadrons -symbols=casing:1.5,motion:0   # the map symbols' knobs (docs/map-ui/symbols.md; Map/SymbolLook.cs: chord (a curve's error, reference px), width (a gain on strokes), casing, casingalpha, labelfade (s), halo (0 the old shadow), motion (0 no eases))
dotnet run --project src/Fleetwright -- -ships=dreadnought:6 -map=56.5,4.0,2 -weather=225,8,2 -haze=gain:1,slant:1   # the world view's haze from the weather's visibility (docs/visuals/haze.md; Map/HazeLook.cs: on, gain, hazescale, fogscale, deepest, back, slant)
dotnet run --project src/Fleetwright -- -ships=nassau:1:0@56.5,4.0,0,0 -ships=destroyer:1:1@56.5,4.025,180,0 -starshell=1:2 -time=1916-06-01T00:30 -map=56.5,4.025,0.6 -nopause -speed=10 -night=gain:1,iris:1 -flares=halo:1,trail:40 -screenshot=@00:31:30   # the world view's night lights (star shell: Map/Night/FlareRenderer.cs via -flares=: on, gain, halo, trail, width, grow; docs/visuals/night-lights.md Q10d) (docs/visuals/night-lights.md Q10b-c; Map/Night/NightLights.cs: on, gain, iris, beam (the beams' glow in the air, BeamRenderer), hull (its share left over the ship held)): flares and beams light the sea, the ships and the smoke, ships' shadows from them, beams seen in the air
dotnet run --project src/Fleetwright -- -scenario=jutland -stupidity=0:hurried   # how far a side goes for the rate of fire (docs/battle/magazines.md "The stack and Stupidity"; settings.json's Stupidity: safe, careful, drill, hurried, rate first), over each ship's doctrine; also on the launch screen's conditions, or a scenario's "stupidity"
dotnet run --project src/Fleetwright -- -worldview=4                       # the map's table-to-world boundary, m/px at 1080p (Map/WorldView.cs; live in the "where" panel with F2)
dotnet run --project src/Fleetwright -- -map=-40,100,2 -time=1916-05-31T05:20 -sea=lowsunrelief:4,nightrelief:5   # the sea's look knobs (Map/SeaView.cs: relief, lowsunrelief, facet, chop, nightrelief, nightshare (the night sky's share given a direction for the swell), glow (phosphorescence's gain), debug (3: the wakes, 4: their foam), wake (the wakes' gain, 0 none), foam (the trails' foam lanes' gain, 0 none)), for side-by-side captures
dotnet run --project src/Fleetwright -- -ships=dreadnought:1:0@56.5,4.0,0,0 -ships=dreadnought:1:0@56.5,4.13,0,0 -fire=1:56.5,4.126 -map=56.5,4.126,0.5 -splash=dye:auto,pitch:45   # the world view's splashes (docs/visuals/splashes.md; Map/Splashes/SplashLook.cs: pitch, floor, knee, power, keep, faint, steps, vivid, vary, on, parts, dye:auto)
dotnet run --project src/Fleetwright -- -ships=super_dreadnought:1:0@56.5,4.0,0,0 -ships=super_dreadnought:1:1@56.5,4.05,0,15 -engage=1:2 -nopause -speed=30 -map=56.5,4.0,0.5 -weather=180,12 -flash=at:0.12 -screenshot=900   # the world view's muzzle flashes, blasts and gun smoke (docs/visuals/muzzle-flashes.md; Map/Flashes/FlashLook.cs: gain, halo, haloscale, knee, peak, offset, scatter, rh, air, frames, pvis, psat, frost, scour, scourk, parts (1 flashes, 2 lights, 4 blast, 8 smoke), on; at:S and blastat:S stills of the newest salvo at that age); -weather=wind_from,kn[,visibility_km[,air_over_sea_k[,cloud[,phosphorescence]]]] the dev world's weather, cloud 0 clear to 1 overcast, phosphorescence 0-1 the stirred sea's glow, docs/visuals/night-lights.md Q10e)
dotnet run --project src/Fleetwright -- -ships=bismarck:1:0@56.5,4.0,90,0 -sink=1:magazine[:mount] -map=56.5025,4.0,1.5 -weather=270,8 -magazine=at:15 -screenshot=40   # the world view's magazine explosions (docs/visuals/magazine-explosions.md; Map/Magazines/MagazineLook.cs: scatterd, scatters, fadefrom, fadeto, skin, cold, hot, soot, opacity, spin, churn, fireevery, firesmoke (a gain on the field's after-smoke), steam, gain, whiten, light, steps, parts (1 body, 2 shadow, 4 jets, 8 debris, 16 light, 32 after-smoke); at:S a still of the newest at that age after the hit)
dotnet run --project src/Fleetwright -- -ships=super_dreadnought:1:0@56.5,4.0,0,0 -ships=destroyer:1:1@56.5,4.04,0,0 -torpedo=2:1:4 -nopause -speed=10 -map=56.5,4.03,1 -tracks=at:40 -screenshot=700   # the world view's torpedoes (docs/visuals/torpedoes.md; Map/Torpedoes/TorpedoLook.cs: fast, slow, life, width, spread, dive, gain, floor, slick, body, bodyfloor, on; at:S every torpedo drawn S s after the newest launch)
dotnet run --project src/Fleetwright -- -ships=dreadnought:1:0@56.5,4.0,90,0 -ships=super_dreadnought:1:0@56.56,4.0,0,0 -hitbench=1:2:3[:SHOT] -nopause -map=56.4995,4.0,0.1 -weather=200,10 -hit=at:0.15 -screenshot=300   # the world view's shell hits (docs/visuals/hits-and-fires.md; Map/Hits/HitLook.cs: scale, open, flash, flashs, through, inside, vent, reach, smoke, ventsmoke, dust, light, pieces, marks, piecemm, fallen, hole, scorch, boil, parts (1 fireballs, 2 plate flashes, 4 vents, 8 lights, 16 smoke, 32 what flies off, 64 marks), on; at:S the newest hits at that age); -hitbench=TARGET:SHOOTER[:every_s[:shot]] strikes the shooter's shells at a still ship in turn (DamageSystem.Shoot: the belt, the upper works, the thin ends, the deck, a turret, a secondary's), each hit's outcome printed
dotnet run --project src/Fleetwright -- -ships=dreadnought:1:0@56.5,4.0,90,0 -ships=super_dreadnought:1:0@56.56,4.0,0,0 "-readiness=0:prepared, cluttered" -damage-control=0:1890 -hitbench=1:2:15:1 -nopause -speed=30 -map=56.5,4.0,0.15 -time=1916-05-31T23:30   # the world view's fires (docs/visuals/hits-and-fires.md I4-I5; Map/Fires/FireLook.cs via -fires=: height, puff, flare, lean, kelvin, hue, day, soot, sheet (MW/m² that burns as a whole sheet), light, smoke (a gain on the field's fire smoke, docs/battle/smoke.md Z4), steam, steams, every, parts (1 flames, 2 lights, 4 smoke), on); -readiness=SIDE:ORDERS and -damage-control=SIDE:DOCTRINE a side's orders before action for fire and its firefighting (settings.json's Readiness and Firefighting), for fire benches; -follow=ENTITY keeps the camera on a ship (benches, captures); -sinking=on:0 turns the sinking off; -funnels= the funnel smoke's knobs (Map/Fires/FunnelSmoke.cs: gain, every, life, spare, on; what a funnel makes is the smoke field's source, docs/battle/smoke.md Z0)
dotnet run --project src/Fleetwright -c Release -- -wakebake=destroyer:16,26,39 [-output=wakes]   # a design's wake bakes (docs/visuals/wakes.md K1) as PNGs: height and lit slopes, bow right, starboard down; exits
dotnet run --project src/Fleetwright -- -section=2 -designer-ui=secsel:1:2,secmenu  # UI state for screenshots (DesignerScene.ApplyDevUi)
dotnet run --project src/Fleetwright -- -section=1 -input=60:click:597,539;80:wheel:1160,559:-1;100:type:150  # scripted clicks, wheel, typing, F:drop:PATH, F:drag:X0,Y0:X1,Y1, F:mclick or F:mright:X,Y (SDL clicks the map gets), F:mmove:X,Y (the cursor over the map) (window px; Engine.ScriptedInput)
dotnet run --project src/Fleetwright -c DevRelease -- -frametimes -screenshot=1100 -input=100:pan:900,500:400,350:80:2   # frame times at exit; F:pan is a real SDL drag (the map's input: :2 the middle button, which pans; the left draws a box), F:hold:D:60 holds a key 60 frames (WASD pans), F:mmiddle:X,Y a middle click (centres, or follows a ship)
dotnet run --project src/Fleetwright -c DevRelease -- -scenario=jutland -nopause -speed=240 -follow=1 -map=56.8,5.5,0.8 -frametimes=@16:20,10 -gputime -screenshot=@16:23   # raced to 16:20, then timed at 10x: the frame times counted from there on, the longest listed
dotnet run --project src/Fleetwright -c DevRelease -- -map=56.5,4,2 -gputime -frametimes -screenshot=600   # the scene's GPU time: drawn in a command buffer of its own and waited for (the display's pacing left out)
FLEETWRIGHT_GPU_DEBUG=1 dotnet run --project src/Fleetwright -- ...   # the GPU device with SDL's debug layer: Vulkan's validation messages on the console (a device lost: run this first)
```

The world tab (`Map/`, `docs/battle/plan.md` step 1.2) is first and the default: `WorldSession` owns the world and
its sim thread for the app (the engine's `FrameStarted` reports real time every frame, whatever tab is open), and
`MapScene` draws the globe from orbit to 10 px/m (`MapCamera` and `MapView`: straight down, north up, zoom in metres
per pixel; projection, picking, the grid and the land's clip in double, so nothing jitters), the land from
`Content/World/` (Natural Earth, a rough first Earth: `LandView`), under the HUD of `docs/map-ui/battle-hud.md`
(`MapScene.Hud.cs`: the top bar with the clock's controls, space pauses, + and - change speed, 1-5 the gears (1x, 10x, 60x, 240x, 3,000x; a paused clock runs; the bar has every speed), § held fast-forwards, Shift+Space runs until it matters, Ctrl+Space a coarse step: docs/map-ui/input.md; the briefing, from the
menu, or `-brief` at start; Esc shuts the topmost thing, else opens the app's menu:
the briefing, the result, restart, Scenarios… (the launch screen), Controls (`MapScene.Controls.cs`), the clock's rules on contact, the options (`SceneSwitcher.Options`: the UI's size, 50-200% over the window's own scale, applied on release, kept in My Games/Fleetwright/options.json by `AppOptions`; a capture run neither reads nor writes it), the designer, quit. Esc never quits).
The app opens on the launch screen (`Map/LaunchScene.cs`, docs/map-ui/launch.md L1) unless the command line asks for
a world (`-scenario=`, `-ships=`, `-map=`, `-view=` or a designer flag), a workstation in the designer's look
(docs/ui-language.md; drawn with the shared pieces `Ui/Pieces.cs`, colours only from `Ui/Theme.cs`): a menu bar and a resource
bar of the pick's figures, the scenarios as an outliner by era over Your setups, the opening drawn as a plan from its top
units (`LaunchScene.Opening.cs`, overlays C R L G), tabs 1–3 under it (order of battle, standing orders, conditions), and
at the right Play as, the strength ledger, the brief, the remarks and the Begin box (`LaunchScene.Right.cs`); picking
asks for the classes and places the world (`WorldSession.Select`), Begin (Enter) swaps it in. `SceneSwitcher` shows it in place of the map until a scenario begins. What the player changes is a setup
(`Sim.Missions/ScenarioSetup.cs`, L2): the scenario as written plus its changes, listed with an undo each, saved by
Save setup… as a scenario file with `"from"` in My Games/Fleetwright/Setups and listed under Your setups. The body's
first tab is each side's ships (`LaunchScene.Ships.cs`, L3): a tree table, a row a design drawn to scale with its
figures, the selected one's particulars and captains beside it, and its ▾ (or P) opens the design picker
(`LaunchScene.Picker.cs`): every design the scenario can name, built without art for
their figures, used for a unit, one ship or every ship of the design; a copy goes to the designer and comes back listed
unsaved for the run (`WorldSession.UnsavedFolder`), yours once saved there or with a setup that uses it.
A row's ◀ n ▶ strikes or adds ships, a unit's ✕ strikes it (undo in place), and + Add a unit… (N) opens the picker's add
mode (`LaunchScene.Add.cs`, L3b): a new squadron joined to a force, or placed on the opening (a left press for her head,
a drag for the course, a right click cancels). The opening has the battle map's controls (`LaunchScene.View.cs`, docs/map-ui/input.md: one
grammar everywhere): WASD (`PanKeys`, the map's own) and the middle drag pan, a middle click centres, the wheel zooms at
the cursor, a left click on a unit's mark selects her. Ships (`MapScene.Ships.cs`, step 2.3a): a click
selects (twice: her squadron takes the orders; Tab steps through your ships), the strip at the bottom
(`MapScene.Strip.cs`, docs/map-ui/strip.md: docked panes under the rail, every order a button with its key from one table,
`Def`) gives the orders: ORDERS TO, the chain as radio rows (Q up, Shift+Q down), HELM (← → 10°, Shift 90°, Enter types a
course, ↑ ↓ the telegraph, O hard over, C the conn, Del clear route, M smoke), GUNS (G at will, E engage…, X hold fire,
R shells: the main guns' shell for the selection, by target or a kind held, docs/battle/shell-choice.md; Shift+E
torpedoes; the night's row, docs/battle/night.md Q9: Shift+R star shell… on a contact or the sea, Shift+X dark, Shift+G
beams), TASK (B fight, F follow…, H hold, Withdraw a button (no key: keys are for what's used often), I the AI; Task ▾ or T opens the task menu,
`MapScene.Tasks.cs`, docs/battle/admirals-orders.md O9: what the unit is for, every order by what it's about, each armed
and given by a click (docs/map-ui/input.md: the left selects, a drag a box, but completes an armed action; the right acts on its release, or cancels an armed action), and organising the unit (detach or rejoin, divide, merge, disband, add the picked), letters picking while it's open), FORMATION for a unit (its whole line in one click, Line ahead, Columns or Abreast: L, K, ⇧L, docs/map-ui/battle-hud.md P1; Turn ▾ U, Deploy… N and deploy to port or starboard: comma, period; this level's formation ▾ Z);
Alt with any order's key gives it to the ship alone; an enemy selected shows her as held and the orders against her (E, Alt+E, Shift+E); a status bar along the bottom (`StatusBar`, MapScene.Hud.cs) says what the mouse does or the armed pick, the map's keys, the grid's legend, the scale and the position; ctrl+click ships, or units in the rail, and orders go to each; the selection's tree
draws each squadron's station, its task and a screen's arc, `MapScene.TaskMarks.cs`, and an armed order its shape); the HELM column's Conn (or C) takes the conn of the unit picked (docs/battle/command.md "The conn": nothing but the player's helm orders moves it, the lookouts call torpedo tracks on the ticker, a green ring marks it); the cursor names what a right-click does: on an enemy engage, on one of yours follow (screen, for a flotilla or a screen),
on the sea steer for it (shift: add a waypoint); the click opens her card at the right (`MapScene.Card.cs`, U3b, redrawn on the UI
language's pieces in docs/map-ui/card.md: her condition as a damage plate drawn from her class, profile over plan, and a
clinometer, `MapScene.Plate.cs`; guns, fire control, damage control, hits taken as title strips a click folds; V shuts it, P pins it as a tab); the rail at the left (docs/map-ui/rail.md) is three docked panes: FORCES, your units and ships as a tree table (a twisty folds a unit, a unit's bar a segment a ship; a click: her card),
ENEMY, the picture grouped by type with your ships firing at each (a click: hers as held), LOG, the newest events (J the whole log); the Commander's On · Off lets the side's commander fight every unit you haven't taken, and a unit's AI / you chip hands it over or takes it: docs/battle/command.md decision 14; a falling-out notice offers to order her
back (the player overrules the captain); the scenario's result opens when its judge calls the end (`SimHost.Judge`, U7); the dev panel (F1, or `-dev` open at start: the scenario picker, the sides, truth and the spawner) spawns where you click, one ship or a group already on its
stations (count, formation, spacing, heading, speed, side), the designer's design as it is now ("From designer", the
default: an edit spawned is a new class, ships already out keep theirs) or a shipped one; pressed and dragged, they head
the way of the drag (a ghost shows them until the release), and a spawn looks round at once (`ShipSystem.LookNow`). `ShipBatchRenderer` draws them inside the
globe's pass (sprites from `ShipArtLibrary`, a stand-in icon when small). Without `-view`, a designer-only flag (`-section`,
`-steps`, `-new`, `-designer-ui`, `-units`) opens the designer instead.

The designer and the viewers are one half of the app, opened from the map's top-bar menu (or F3): the designer, the
hitbox viewer, the ship viewer and the profile as tabs at the right of its menu bar (F3 steps them; Map goes back).
They are on one design. `-ship=` picks the design; without it, it is `Content/Designs/bismarck.json` next to the exe (a game
asset, below). `-ship=` also takes the path without `.json`, or just a shipped design's name (`-ship=yamato`). All of them show `DesignSession`'s design: an edit in the designer shows in the viewers, and a design
picked in the ship viewer's list opens in the designer.

The designer (`Designer/`, `docs/designer-ui/designer-plan.md`) edits the design, or the empty 8 kn hull with `-new`,
with knobs, templates (plant, hull construction, crew standard, armour schemes, shell families, material names) and a style (View
menu: navy, era, pennant number), tried on every view or kept in the design. The layout is the dense one in
`docs/designer-ui/bureau.html`: outliner and templates, plan and profile with overlays (A R M T), section tabs (0-7),
ledger, particulars and remarks. The name and type label edit in place in the resource bar. The Main battery tab is its own pane (`docs/designer-ui/mainbattery.md`): a battery table, a
clickable turret arrangement (`+` slots add, the step between turrets toggles superfiring, right-click for battery,
move and split), guns bearing by bearing, and presets. The Secondary · AA · TT tab is too
(`docs/designer-ui/secondary.md`): a battery table whose position (deckhouse, deck, upper or lower casemate) is one
click, the broadside strip (a half-plan over one schematic track per position, a + at each track's head), the
secondaries' guns bearing, and AA, torpedo and selected-battery panels. Both battery tables have a SHELLS column (`docs/designer-ui/shells.md`): the
loadout's kinds and shares, and a picker for the family (a tree by navy, the design's first) and each load's block and
share; the Templates panel's Shells row sets every battery's family. Its Guns, Torpedoes, Shock and Outfit rows pick
the design's tech blocks from their catalogues, a tooltip giving each entry's numbers for this design
(`docs/designer-ui/tech-blocks.md`, `TechEdits`: one gun block for every battery, copied in, the unnamed dropped), and the
Fire control tab each battery's fit (preset, optics, computer, mount) and sights, plain rows until its own tab. The Hull & upperworks
tab sets the masts (kind, top, its director, height, tiers), the joints and doors below. The Protection tab (`docs/designer-ui/protection.md`,
the layers in `protection-layers.md`) is the elevation (the side deck by deck, heights stretched, every built plate, `+`
ghosts where a missing part goes, Rooms and Compartments toggles, two flags for the sections' cuts), two half-sections at
their own stations to scale (`ProtectionSection`, from the build's cells, walls and armour; a Whole section toggle locks
them), a table of the parts the ship has with sub-rows for zones and slopes (a `+` in each group's header adds one with
values from the belt, `x` removes), the selected plate's facts and Shape, and the sub-bar's coverage presets, Layout
templates and Materials; brass handles drag belt edges and lean, reach, decks, a slope's knee and the torpedo, wing and
inner walls, and a drag edits once, on release. Its dev hooks: `-designer-ui=protsel:ID,protcut:K:STOP,protlink,protlayout,
prottip:layout:N,protcomp,protrooms:0` (`DesignerScene.ApplyProtDevUi`). The right column's second tab is the Immune zone
(`docs/designer-ui/immune-zone.md`, `DesignerScene.Immune.cs`, `ImmuneWorker`): against her own main battery at a calibre,
the plates picked on the left (a click, ctrl+click for several; the main belt and her thickest deck by default) tested at
their centres, or her magazines or machinery, on a half-polar chart by range and target angle: whether shells get
through, never what they do after (the booms are found in play); `-designer-ui=immune[:CALIBRE[:PLATE+PLATE...]]`. The Overview tab (`docs/designer-ui/overview.md`) is a trim sheet of
18 broad-stroke levers, each with what one step down and up does to the standard displacement, measured by real builds
in the background (`DesignProbes`: validate and build only, on several threads, a newer batch supersedes); limits
(mocked in `DesignLimits` until the gameplay layer hands them in) only report, never refuse; Fit is greyed out until the
autodesigner. `-steps=` applies knob steps at startup (knob ids from `Knobs`: `speed:-2`, `topside:tumblehome`,
`distiller:off`), for screenshots of edited states in any view. Saves go to Documents/My Games/Fleetwright/Designs.
The game uses the designer's other constructor: a design in, the edited one out through a callback, with a worker of
its own.

The hitbox viewer (`-view=hitbox`) shows the design's hitbox model in 3D (`HitView/`, the live `hitview.py`). In the
map's grammar (docs/map-ui/input.md): the middle drag orbits (with shift it pans), WASD pans, wheel zooms; hovering names a
prism and a left click selects it and lists its fields, a right click fires (a ray, or a shell as the panel picks). Its
panel picks the view, the projection, which kinds are drawn, and a clip box: whole prisms that overlap it (a tier
button gives that tier's rooms, `hitbox_cells.png` live) or a per-pixel cut. A right click fires a ray through the tracer, or fires a
shell (`HitboxScene.Shot.cs`): through the point clicked from the range and the view's bearing (or a fixed aspect), by
this ship's or another design's battery, through the world's own damage system on a ship of the design (`ShotRange`,
with a `TerminalTrace` listening to `Terminal.Resolve`). The Shot window lists the walk plate by plate (obliquity,
speed in and out, V_L, what it made of the plate), the fuze, the burst and what the hit did (parts made worse, holes,
fires), and plays it back over the view; a seed, again and re-roll, and a ship that keeps her damage across shots.
`docs/battle/hit-view.md` has what's next (battle hits replayed, the effects' own trace, a hit-cam for players).

The ship viewer (`-view=ship`) shows the design from the baked textures (mips, turrets through their arcs,
height-map shadows), lit as on the map; its panel switches design, look, mip level, turrets, sun and moon, the
lighting's debug views (albedo, normal, AO, ...) and the light table. Wheel zooms, WASD and the middle drag pan.

The profile (`-view=profile`, `ProfileScene`) is the ship card, a poster of the session's ship in its look: the name,
a black and white aerial photograph of her
(`AerialPhoto`: the lit sprite on a sea of its own) over the profile (`ShipProfile`) at one scale with a scale bar, the
recognition silhouette small, and the headline figures in big type over the particulars (`ShipCard`), in the designer's
units (`DesignSession.Units`). No controls: the design and look are picked in the designer or the ship viewer. Right-click
saves the poster as a PNG in Documents/My Games/Fleetwright/Cards (`FrameCapture`: a scene asks, the engine captures
the window as seen a couple of frames later, cropped to the poster). The profile is made only while the tab is open,
off the render thread with a baker of its own, at the scale nearest above the poster's.

F2 shows the stats window, Alt+Enter toggles borderless fullscreen, Esc shuts the topmost thing or opens the app's menu (never
quits). The menu's Controls (`MapScene.Controls.cs`) lists every control of the map, the strip's orders read from its key
table: a key changed in the code shows there by itself, but a new map control is a row to add.

**Logs, crash reports and replays** (for the playtests): `AppLog` tees the console into Documents/My Games/Fleetwright/Logs
(a file a run, the newest 20 kept), and an exception nothing caught, the engine's error or the sim thread's stop writes a
`crash-*.txt` there (the build, the scenario and world time, the log and the replay); Release shows a message box saying
where. Every scenario world records a replay (`Fleetwright.Sim.Missions/Replay.cs`, `WorldSession`) in
My Games/Fleetwright/Replays, a line a record flushed as it goes: the scenario's files and setup, the designs, the
doctrine and settings, the seed, then every command from outside with its stamp (from `SimHost.TakeApplied`), the
game's progress and its end's hash. `shipgen replay FILE` checks one headless, `-replay=FILE@HH:MM` opens it in the game.
The world's hash names ships' classes by design hash, never registry id, so a replay's own registry hashes the same.
The build's commit is in the informational version (`Directory.Build.props`), in the log's header and the replay's. `-screenshot` captures the scene alone; with `-ui` it is the window as seen,
ImGui on top. Both go through the window's blit shader, and a capture run reads no `imgui.ini` and writes none, so
the UI shows its defaults. `-size=WxH` sets the window size.

## Release and game assets

Three configurations:

- **Debug** - the everyday build: console, Tracy.
- **Release** - what players get: optimized, no console window (`WinExe`), no Tracy (`TracyWrapper` isn't referenced
  and `ProfilerStubs.cs` stands in for its calls as no-ops). Console output goes to the log file alone (`AppLog`), and a
  crash shows a message box saying where the report, the log and the replay are.
- **DevRelease** - for us: optimized like Release, with the console and Tracy (the `TRACY` define).

```bash
release.bat              # release/Fleetwright/            (gitignored)
release.bat DevRelease   # release/Fleetwright-DevRelease/
release.bat DevRelease fast   # the same folder, not compiled ahead: 11 s after a code change, not 27; for iterating
```

Each holds Fleetwright.exe, the .NET runtime, the native DLLs and the game assets: a self-contained win-x64 publish
that runs on a stock Windows 11 with nothing installed, except the VC++ runtime (`vcruntime140`, `msvcp140`;
SDL3_image and TracyClient import them), which is assumed present. It's compiled ahead (ReadyToRun, for processors with
AVX2; `Fleetwright.csproj`), so a scenario loads without waiting for the JIT; `fast` leaves that out, as `dotnet build` does.
The user tests from `release/`: it's theirs, build elsewhere (`src/*/bin`, a scratch folder).

Game assets are the data the game ships with, listed as `GameAsset` items in `src/Fleetwright/Fleetwright.csproj`:
each lands in the build and publish output under its `Link` path and is read through `AppContext.BaseDirectory`, so a
dev build and a release find it the same way. Today the assets are the designs, `shipgen/designs/*.json` ->
`Content/Designs/` (not `fuzz/`, which is test data). Code must not reach into the repo for data a release needs.

## Shipgen CLI

The ship generator's command line, the port's test harness (`PORTING.md`):

```bash
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- golden-check          # every golden case, ~25 s
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- golden-check bismarck fuzz_lim_*
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- golden-update         # after a deliberate output change
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- snapshot --out DIR    # every case's output as plain files: diff -r two of them to prove a refactor byte-identical (the goldens allow 1e-9)
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- design shipgen/designs/bismarck.json --out out --previews
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- validate shipgen/designs/*.json
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- bench bismarck yamato
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- load Content/Scenarios/jutland.json [--repeat 3]   # what a scenario's load costs, part by part (docs/profiling.md "A load: cold code"): designs built, compiled, drawn, the world placed; best and first (cold), a hash of the ballistic tables
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- draw shipgen/designs/bismarck.json --out out   # sprite.json + SVGs
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- bake shipgen/designs/bismarck.json --out out   # PNGs on the GPU
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- profile shipgen/designs/bismarck.json --out out [--scale 10]   # the side: profile.png, silhouette.png + SVGs
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- svg-check             # every case's SVGs, ~20 s
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- fuzz shipgen/designs/*.json --cases 1600   # robustness
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- verify out_designs/*  # sprites vs hitboxes
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- sprite-check          # every design's sprite.json
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- shell-test shipgen/designs/bismarck.json [--gratings] [--underwater 4] [--path 5] [--dump DIR]   # shells at the citadel through the hit query's tracer: leaks through neither armour nor water
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- mono-check [bismarck ...] [--steps 4]   # trim levers swept: more weight in, never a lighter ship
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- replay "My Games/Fleetwright/Replays/X.replay" [--to 16:40] [--from 15:30 --cost] [--workers N] [--full-speed] [--no-land]   # a game's replay made again and played headless: what it holds, its commands to the record's end (or --to), the end's hash against the recorded one; --cost where the time went from --from on, beside the game's own -frametimes=@15:30 (docs/profiling.md "The game against the sim alone"); --full-speed (any command) asks Windows not to slow a process with no window in front, for measuring
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- sim [--from 1916-05-31T14:00] [--speed 30000] [--seconds 3]   # the world on its thread: clock, speed asked/achieved, sun, sim allocations
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- shore [--points 100000]   # the land index: build time, memory, IsLand vs Land, query costs
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- trials shipgen/designs/yamato.json [--out out]   # sea trials on the ship model: turning circles, 0 -> full, coasting, crash stop, beside the research's bands
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- scenario Content/Scenarios/squadrons.json [--minutes 30] [--every 2] [--no-land] [--watch 1,5] [--replay]   # a scenario headless: speed, probes, hash, and the fight (who fired at whom, hits)
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- scenario Content/Scenarios/tsushima.json --play [--seeds 5] [--tier coarse] [--fire-table] [--workers N] [--shuffle SEED] [--hashes] [--ammo]   # played to its end with the AI on every side (docs/battle/command.md 5.0, the commanders 5.1d): the timeline (the commanders' phases and orders too), the result and the AI layers' cost; or a line a seed and the spread; --tier coarse plays the encounters at 1000x (the coarse tier); --fire-table every seed's shells and hits by calibre, range band and point blank (docs/battle/balance.md BL1g); --workers and --shuffle the sim's workers (docs/battle/workers.md), --hashes each system's hash part every game minute (where two runs part); --ammo the chief batteries' spending (outfit fired, rounds a gun a minute over the action and while firing, ships run dry, shells by phase, a gun's cycle in fire for effect, targets taken, the spots, what's fired with under a third left); --torpedo-use every spread by why, at what, on which setting and what became of it (docs/battle/torpedo-use.md; TU_CSV=FILE a line a spread); --first-seed K the seeds from K on, to split a panel over processes
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- coarse-parity [--panel quick|standard|full] [--layer duels,dodging,fights,scenarios,night] [--only flotilla,...] [--seeds 48] [--runs 300] [--threads N] [--out FILE.json] [--fine-from FILE.json]   # the coarse tier against the fine one (docs/battle/coarse.md "The parity bench"): duels, dodging, fights to the end, scenarios and the night's (the night-* scenarios: lights, first salvo and torpedoes, hits on ships lit; docs/battle/night.md Q11) played both ways, each measure beside its band (ok, FAIL, noisy and the seeds it would need); --out keeps the results, --fine-from reuses a kept fine side (docs/battle/coarse-parity/)
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- balance [--seeds 8] [--only coronel,...] [--fc-runs 12] [--threads N] [--out FILE.json]   # the balance round's panel (docs/battle/balance.md BL0): the scenarios played to their end in the fine tier, AI on every side, each side's losses beside the record's (within about 2x), the record's loser losing more, how ships went; fc-history judged (cases and orderings out of band listed); ~6 min with the Jutland; --fc-runs 0 leaves fc-history out
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- losses dogger-bank jutland [--seeds 4] [--threads N] [--spare home|boat-guns|screen|gap:3.5, joined by +] [--follow SEED:NAME,...] [--stupidity SIDE:NAME] [--doctrine FIELD=VALUE,...] [--out DIR]   # how ships are lost (docs/battle/loss-stock-take.md): the scenarios played as the balance panel plays them, a post-mortem of each loss's last half hour, the causes by side, where the fire went; --spare a counterfactual, those hits doing nothing; --follow a ship cell by cell with her parties; --doctrine fields over every side's preset (FallOutGunsShare=0: none fall out for guns); --out keeps losses.csv, postmortems.txt, fire.txt, trace.txt
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- roll dreadnought destroyer [--ss 5 | --wind KN --wind-from DEG --swell M --swell-s S --swell-from DEG] [--speeds 0,15,25]   # ships' roll in a sea (docs/battle/balance.md BL1a, RollSea): by heading to the waves and speed, the significant roll, peak roll rate and mean period, beside GM, natural period and damping; --ss N a fully developed wind sea of the research's sea state, no swell
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- roll --cost [DESIGN...] [--seconds 1.5] [--answers FILE]   # what the sea's sums (roll, pitch, the sea against a ship's points) and the shells' falls cost, with a hash of every bit (the same on any CPU: Sim.Core/Wide.cs)
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- duel super_dreadnought [lion] [--range 14630] [--fit 3|argo|design] [--discipline german] [--runs 20] [--minutes 15] [--trace] [--damage] [--wind FROM,KN] [--smoke] [--tier coarse] [--stupidity 0-1]   # fire control's bench: one battery on a ship, run after run; hit and straddle %, time to first hit, the fire discipline (ranging, fire for effect, the spotter's calls), cost a battery-second (hits do nothing unless --damage); --trace each salvo's phase, spot and bracket; --smoke the smoke field on (docs/battle/smoke.md Z3; any command reading the sim's settings takes it: fc-history, scenario too)
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- ballistics dreadnought [--research]   # each battery's range table (range, elevation, time of flight, fall, striking velocity); the research's 16"/50 beside its sourced figures
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- templates   # the shell, explosive, material, fittings, outfit, drainage and fire-control catalogues (ShellTemplates.cs, Explosives.cs, MaterialTemplates.cs, Fittings.cs, Outfits.cs, DrainageTemplates.cs, FireControlTemplates.cs) out to Content/Templates/shells.json, explosives.json, materials.json, fittings.json, outfits.json, drainage.json, fire-control.json and docs/shipgen/*-templates.md
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- upgrade shipgen/designs/*.json Content/Scenarios/Designs/*.json [--materials] [--dry]   # design files rewritten to the current format (DesignFormat) in their own layout; --materials also refreshes their materials tables from the catalogue
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- fit shipgen/designs/kgv.json --main table [--secondary "Stereo, long base (O3)|Admiralty Fire Control Clock|Director, power drive"] [--main-sights "Telescopic sights, fired on the roll"] [--dry]   # batteries' fire-control fits set (docs/battle/fire-control.md F3): a preset's name or tech blocks joined by |; --BATTERY-sights the sights its guns lay by in local control; fire_control_tech follows
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- electrics tiger_1914 seydlitz   # what a ship's plant feeds (docs/battle/electrics.md EL3): each consumer's kW connected and in battle, by her drives (fittings.turret_drive, fittings.auxiliaries), beside the plant her namesake carried
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- sight lion derfflinger [--from lion]   # sighting facts as the sim reads them (docs/battle/fire-control.md F4d): each class's eyes (kind, height, horizon, rangefinder, blind arc), silhouette by height, how far a lookout (--from's highest eye) makes it out and first sights it closing, the world's derived reach
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- searchlight lion v25 [--sky CD_M2] [--consort M]   # searchlights in the fight (docs/battle/night.md Q4): a class's lights and their blind arcs, its biggest's light on a ship by range and haze, its reach, the target lit as the operator (his view veiled by his beam) and a consort see her, the lamp seen in its beam, off it and from beside; a moonless night unless --sky
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- smoke facts dreadnought lion   # the smoke field's model on designs (docs/battle/smoke.md Z0): the plant's smoke facts, a funnel's output, gas and buoyancy by speed, rise and downwash by relative wind, a trail's optical depths at 1/5/30 min in neutral and stable air
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- smoke run [Content/Scenarios/squadrons.json] [--minutes 30] [--every 5] [--speed 1]   # the smoke field's store on a scenario (Jutland by default; docs/battle/smoke.md Z1), a world of water, the field on, the clock held through contact: puffs, trails, MiB, puffs by age, laid/merged/retired, the field's ms a game second; the sight lines (Z2: asked, worked out, µs each, the index's cost; Z3: the looks' lines by side and against the wind, how much smoke, what's lost to it, whose smoke; T2: the lag, each looked-at pair's answer against every puff as it is now, the verdicts it flips); `smoke pileup [DESIGN]` the 2 x 20 in a 5 km box case; `smoke screen [LINE] [SCREEN]` the USNI case (Z4: a target behind destroyers making smoke, the field off, on, and screening); `smoke facts` also lists each battery's smoke a salvo and a fire's; `smoke contacts [SCENARIO] [--minutes N] [--no-smoke]` smoke on the horizon (Z6: the AI on every side, each side's first holds on enemy ships by their smoke and by sight, the ranges' quartiles, the contacts held by smoke alone over time). Short runs stay in the JIT's first tier: steady-state costs with DOTNET_TieredCompilation=0
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- weapons dreadnought [--research]   # weapon facts: batteries, fire-control level, guns' working numbers, shells, plating (placeholders beside the research's guns)
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- immune bismarck [--calibre 305] [--kind ap|common|he] [--battery secondary] [--vitals belt|barb|deck|mag|mach] [--plate belt|upper|end-fore|end-aft|zone|bulkheads|deck:N|slopes|barbettes|turrets|ct] [--shells 8] [--refine 32] [--passes] [--cell belt:20:90] [--anger 8 [--per-ship 10] [--settle 30]] | --anchors   # the designer's immune zone (docs/designer-ui/immune-zone.md, ImmuneZone): shells at her belt, main barbettes and main deck (through them whole) and at her magazines and machinery (in through the side or deck), from her own battery (any calibre: her own shells at it), by range and target angle; the edges and the plates setting them, the cost; --cell one cell's walks; --anger shells fired in anger (AngerRun): ships hit by range band, lost, guns out, slowed; --anchors the record's zones beside ours (shipgen/anchors: bench-only designs)
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- hits v25 --shooter lion --battery 1 --range 6000 [--kind he] [--n 2000] [--per-ship 10] [--show 3] [--settle 30] [--readiness "closed up"] [--damage-control 1916]   # the damage model alone: hits spread over a design as falling shells see it, through the damage system; outcomes, parts lost, killed and wounded (16's hit classes, flashes aside, the shape), ships' state after K hits and MIN minutes of flooding and fire (the fires still burning, the crew out), the target's orders before action for fire by --readiness (docs/battle/fire.md B1) and her crews' firefighting by --damage-control (B4)
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- scheme belt_and_slope dreadnought [--write]   # a protection scheme (docs/shipgen/protection-templates.md) on designs: displacement before and after; --write rewrites the design's armour
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- subdivision destroyer yamato [shipgen/designs/*.json] [--rooms]   # the main compartments (docs/shipgen/protection-plan.md H7): sections, the longest, how many adjacent ones she floats with flooded, the worst run that sinks her
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- protection v25 destroyer [shipgen/designs/*.json --summary] [--shells 400]   # what stands between the sea and each magazine (docs/shipgen/protection-plan.md H0): crown on the waterline, the layers in from the side and down from above, shells at 5-35° falls (sea first, steel before it, open)
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- pen-check   # the plate model alone (Thompson's limit and its inverse, the materials' q; the early trials with the shells' caps and shatter) against research/simulation/armor/07-*.csv: range tables, NPG 1946-47, the Italian obliquity tables, the early trials, Okun's M79 decks; no rolls
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- frag ["US 1941 HC (Explosive D)" --calibre 406]   # a burst's pieces (docs/battle/shells-armour-damage.md E1, Fragments.cs): Gurney, Mott, drag and THOR against damage/13's anchors (Okun's 8" HE table, WDR 51's speed and splinter knee, Boise), or one template at a calibre
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- burst [destroyer --room accommodation[:n] --filler 9.7 --explosive "Explosive D" --calibre 203]   # a burst's gas in a closed space (docs/battle/explosions.md, GasNetwork.cs): what ruptured, the doors blown, the spaces reached and what each felt; with no charge, damage/11's cases on our ships
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- magazine iron_duke v25 [--runs 4000] [--race [--flooded 0.9] [--packaging bag|clarkson|brass|tank] [--trace]]   # the magazines alone (docs/battle/magazines.md V0): each magazine's tonnes, place against the waterline and the mounts it feeds; each mount's ammunition train, the stations a flash runs along down to the magazine; --runs (V2): charges lit at each station N times through Magazines.Light, how often the flame reaches the magazine; --race (V3): each magazine set off on a fresh ship through Magazines.SetOff (the gas network, docs/battle/explosions.md), the tier it comes to, peak, propellant burned, what gave and when
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- explode [DESIGN --magazine ROOM|all [--sliced MS] [--slices] [--packaging bag|clarkson|brass] [--flooded 0.95] | --kg K --explosive E --room KIND | --salvo N] [--keep --tear --panel --rupture --step --whip] [--trace] [--cells]   # one explosion's gas and what it leaves of the girder (docs/battle/explosions.md, the game's GasNetwork and HullGirder; the flags move a setting for the run, --step the solver's step for the convergence check); no arguments: the plan's anchors; --salvo N bursts along her side on one ship, each finding what the last opened; DESIGN... --girder the sections intact (one design: its profile); DESIGN... --volumes each magazine's room against what its load needs
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- nearmiss destroyer --shooter yamato --kind he [--at "short:1,7,15;over:7;beside:10;under:5" --n N --settle MIN] [--salvos N --fc-range M --fc-defl M] [--water-ms MS]   # near misses (docs/battle/shells-armour-damage.md E7, NearMiss.cs): a burst placed in the water off the target (splinters through her side and upper works, waterline holes, men, the shock factor, gear out, sprung seams) or salvos with the fire control's error, through the world's damage system
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- matchup arethusa:4 iron_duke [--range M] [--share 0.6] [--sky CD_M2] [--vis M]   # who can fight whom (command.md 5.1g): profiles, hit and out chances, the engagements, A's confidence; NAME:N:t0 strips torpedoes; --sky judges in a night sky (night.md Q7: each class made out at its range)
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- matchup --captured [FILE] [--seconds 3] [--answers FILE]   # the matchup's cost on 96 matchups kept from a Jutland (docs/battle/matchup-layout.md) and a hash of every bit it answers (a layout change moves none; --answers writes the numbers, to set beside another build's); --capture FILE [SCENARIO] [--hours 14] [--every 15] [--keep 96] [--max-wall 300] plays a scenario and keeps them
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- torpedo super_dreadnought [--shooter v25] [--at mid|bow|stern|SHARE] [--n 200] [--per-ship K] [--settle 60] [--range M --aspect DEG --spread N --runs N]   # torpedoes: the hit alone (outcomes, water, list, lost and how), or with --range the attack (hit %)
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- flood destroyer [--hole mid:-1:0.5,bow:-1:2:p] [--rooms boiler_room:2] [--minutes 120] [--every 600] [--step 1000] [--cells]   # the flooding model alone: reserve buoyancy, TPC, GM; holes or flooded spaces, then water, sinkage, trim, heel, GM until it goes down
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- burn   # one space burning unfought (docs/battle/fire.md B0, Fires.Advance): damage/17's T2 spaces beside fire_ref.py's flashover, peak and hours, at a 1 s and a 15 s step; a big space's rooms joining, a weather deck
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- fire-history [--runs 20] [--case Suvorov] [--hours 4] [--trace]   # fire's yardstick (docs/battle/fire.md B5; damage/17 §9 T6): the record's cases (Santiago, the Yalu, Tsushima, Jutland; Savo for later cuts), a ship hit by the case's weight of fire over its minutes through the world's damage system and run on for hours: ablaze, all out, still burning, water, how she ended; --trace one run minute by minute
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- dc-history [--runs 20] [--case Lützow] [--hours 8] [--trace] [--trace-run N]   # damage control's yardstick (docs/battle/damage-control.md DC0): the record's flooding cases and the research's mechanism checks, a ship given the case's shell hits, torpedoes, holes and speeds through the world's damage system and run on for hours: water by the hour, worst list, list, trim, speed and power at the end, how and when lost (and which runs); --trace the first run minute by minute (--trace-run N another): water, list, trim, GM, holes, counterflooding, the parties' jobs
dotnet run --project src/Fleetwright.Shipgen.Cli -c Release -- damage-history [--runs 20] [--case Seydlitz] [--trace-run N]   # the battle anchors (docs/battle/shells-armour-damage.md E8): the record's cases, a ship hit by the case's shells over its minutes, each from a range and target angle in the battle's bands, at her speed, through the world's damage system: the shells on plate over 9" and 6-9" (Jutland's count), belt holes, killed and wounded a hit (flashes aside), turret-minutes lost, directors, steering, the most water, list, how she ended (and what set a magazine off); --trace-run N one run's hits and its state every 10 min
```

`mono-check` (about 15 s) lists where adding weight gave a lighter ship (reversals) or one step jumped far more than its
neighbours (lumps); a sizing change shouldn't add to them. `golden-check` must stay at 374 of 374 for any change to `Fleetwright.Shipgen` that isn't a deliberate fix (fixes
update the goldens on purpose with `golden-update`, one per commit, and bump `ShipDesign.Version`, so compiled ships
know they're stale). `svg-check` and `sprite-check` do the same for
`Fleetwright.Shipgen.Render`: a deliberate drawing change rewrites them with `golden-update` too, noted in
`shipgen/golden/README.md`.

The sprites are drawn from the physical model: `TopView` reads every part with a hitbox from `Ship.Hitboxes`, and only
dressing with no physical effect (boats, fittings, hatches, cranes, deck markings) from elsewhere. A look may draw a
part off its hitbox by the leeway of `docs/visuals/sprite-rework.md` and no more: turrets and the deck's edge by a share of
their size (`HullShape`, `TurretShape`: by navy and era, `hull_ends` and `turret_shapes` in looks.jsonc), small parts hardly at all; positions, the
waterline and the hitboxes never move. Don't add geometry the
drawing needs anywhere but the hitbox model.

## Profiling

`dotnet-trace` is installed; `docs/profiling.md` has the recipe (trace a Release exe, summarize with
`python -I tools/speedscope_top.py X.speedscope.json [--focus Method]`), allocation traces (`tools/alloctop`: the game
is soft real time, so garbage counts), how to read the numbers, the checks after an optimization, and a log of past
findings. GPU cost is measured in watts at 4K (`tools/gpuwatts.sh`; "The GPU" there): ms alone hide it.

## Project Structure

```
Fleetwright.slnx
release.bat                   # builds release/Fleetwright/ (see "Release and game assets")
Directory.Build.props         # net10.0, nullable, InvariantGlobalization; warnings as errors in Fleetwright.Shipgen*
Directory.Packages.props      # central package versions (PackageReference has no Version)
src/
  Fleetwright/                # the game exe
    Program.cs                #   entry point, command-line parsing
    Map/                      #   the world tab: WorldSession (the app's world and sim thread), MapCamera/MapView
                              #   (double projection), WorldView (the one boundary between the planning table
                              #   and the world: ships' icons or sprites, the grid or its edge ticks, the sea;
                              #   docs/visuals/sea.md), SeaSim (the FFT waves: two compute dispatches and mips) and
                              #   SeaView (the sea's camera-relative frame and clock), GlobeRenderer (the sphere per
                              #   pixel, the sea in the world view, then MapLines), Graticule (the lat/lon levels;
                              #   docs/visuals/grid.md), SquareGrid (the battle zooms' squares, anchored),
                              #   GridLook (the grid's knobs), MapUnits (nm or km),
                              #   LandView (the finest land level, brought inside a cap around the view per frame),
                              #   LandMesh (the coarse levels baked once: tiled fans and a coast mesh), CapRetraction,
                              #   MapScene (input, clock controls, HUD; MapScene.Ships.cs: selection, orders, dev
                              #   spawn; MapScene.Groups.cs: ctrl+click picks, forming groups, labels, collapsed
                              #   markers; MapScene.Damage.cs: fires, wrecks, losses, what contacts show), ShipArt (ShipArtLibrary: each class's sprites drawn on the class
                              #   registry's threads, uploaded here), ShipBatchRenderer (ShipDrawList on the CPU,
                              #   instanced quads in the globe's pass: sprites, shadows, icons; damage drawn through the height map;
                              #   the wakes' stamps into the wake target before it), Wakes/ (docs/visuals/wakes.md: WakeBake, the
                              #   Kelvin field by FFT from the hitbox model's waterline; WakeLibrary, bakes shared by hull size
                              #   and speed bucket, baked on threads of its own and pooled on the GPU; WakeTrail, each ship's stern path:
                              #   the table's line and the world's foam lane, FoamTrails), Splashes/ (docs/visuals/splashes.md:
                              #   SplashBook, the splashes seen and their display clocks; SplashRenderer, columns through the
                              #   3/4 effects camera, shadows, foam into the wake target, dye stains; SplashLook, the knobs),
                              #   Flashes/ (docs/visuals/muzzle-flashes.md: flashes, their lights, blasts on the water, gun
                              #   smoke), Magazines/ (docs/visuals/magazine-explosions.md: MagazineBook, MagazineRenderer: the
                              #   fireball and its cloud marched through the effects camera, their shadow; MagazineLook),
                              #   Hits/ (docs/visuals/hits-and-fires.md: HitBook, the shell hits seen; HitMarks, holes on the sprites; HitEffects, bursts,
                              #   plate flashes, vents and smoke through the magazine's body and jets; HitLook)
                              #   Smoke/ (docs/battle/smoke.md Z5: SmokeFieldRenderer, the sim's smoke; SmokeOnScreen, what of it the view can show; SmokeLayers; FlowTile, the eddies' noise
                              #   worked out once a frame, which the field and the drawn puffs read: hits-and-fires.md V11)
    Engine.cs                 #   Sdl3GpuEngine: init, resources, render loop, PbrMaterial
    GltfLoader.cs             #   glTF/GLB loader (SharpGLTF), not wired to the command line
    ImGuiRenderer.cs          #   Dear ImGui backend on SDL3 GPU
    Camera.cs                 #   FPS camera (unused; to become the top-down Earth camera)
    DesignSession.cs          #   the picked design and its newest DesignResult, shared by the viewers (they watch Version)
    DesignWorker.cs           #   builds designs off the render thread: ship, hitbox mesh, sprites baked and mipped
                              #   (on the game's device, its own command buffers); the newest request wins
    ShipSpriteRenderer.cs     #   a baked ship sprite into any RenderTarget (hull, turrets at given bearings, shadows)
    ShipLight.cs              #   the ships' lights: LightTable (set by eye, one place), ShipLights (a frame's light, shadows
                              #   by the stronger of sun and moon); shaded by Content/Shaders/Source/Include/shiplight.glsl
    IScene.cs                 #   a full-window view with its own UI; the engine draws the current one (see Views)
    ShipViewer.cs             #   the ship viewer, a test tool for Shipgen
    ProfileScene.cs, ShipCard.cs   # the profile tab: the ship card poster (drawings, silhouette, figures)
    AerialPhoto.cs            #   the card's view from above, printed as an aerial photograph
    SceneSwitcher.cs          #   several scenes behind one IScene: the map, the designer's tabs (F3), the app's menu (Esc)
    UiFonts.cs                #   the game UI's fonts (Content/Fonts) in ImGui's atlas
    Ui/                       #   the UI language (docs/ui-language.md) for every game screen: Theme (the colour tokens,
                              #   ImGui style), Pieces (panes, tables, steppers, drop-downs, buttons, chips, tabs, bars)
    Designer/                 #   the ship designer: DesignerScene (design in, design out), DesignDoc (history, save),
                              #   Knobs (every control over the design), Templates, Units
    HitView/                  #   the hitbox viewer: HitboxMesh (hitboxes as triangles, CPU), HitboxRenderer (into any
                              #   RenderTarget), HitboxCamera and HitboxViewState (what it shows), HitboxScene (UI)
    ProfilerStubs.cs          #   no-op Tracy stand-ins for Release
  Fleetwright.Gpu/            # GPU helpers for the game exe
    GpuTypes.cs               #   buffers, textures, samplers, DrawContext, SceneNode, MeshNode, materials
    GpuPipelineBuilder.cs     #   fluent pipeline builder
    GpuMath.cs                #   math helpers (perspective, lookAt)
    ShaderTypes.cs            #   vertex layout, uniforms, scene data
    RenderTarget.cs           #   colour (+MSAA resolve) and depth a view draws into: the main target or offscreen
    GpuShader.cs              #   SPIR-V loading from a device alone
    GpuUpload.cs              #   static buffer uploads, and DynamicGpuBuffer (refilled within a frame)
  Fleetwright.Numerics/       # Maths: sines, exponentials, powers with the same bits on every PC (docs/battle/maths.md); the sim and
                              #   Shipgen use it, never Math.Sin and its kin (a test checks). No references.
  Fleetwright.Shipgen/        # ship design library (ported, see below). No package references.
    Model/                    #   the typed data: Design (the input), Ship (the output), the JSON context and JsonFile,
                              #   Kinds (the closed sets as enums: rooms, components, extents; the sim shares them)
    Layout/                   #   layout.py: the Layout object, parts, superstructure levels, the warship layout
                              #   (BuildLayout: its stages, each in Warship/ with its inputs and outputs)
    Styles/                   #   the style hooks and the warship, carrier, merchant and planing styles
    Golden/                   #   the golden comparer and case runner
    Tools/                    #   the fuzz mutator
  Fleetwright.Shipgen.Render/ # the drawing side: reads only the built Ship (its hitboxes and dressing)
    TopView.cs                #   the ship from above: the hitboxes' parts in drawing shapes, plus the dressing
    SideView.cs, SideArt.cs   #   the ship from the side (the card's profile), drawn by the plan's rules
    ShipProfile.cs            #   the profile and recognition silhouette as scenes (docs/shipgen/profile-plan.md)
    Dazzle.cs                 #   the dazzle scheme both views paint from, so panels meet across the deck edge
    Data/looks.jsonc          #   every navy and era's colours and shapes (the documented table)
    Looks.cs                  #   resolving a design's look: from-chains, adjust, era muting
    Scene.cs                  #   the display list (paths, circles, rects, lines, text, clipped groups) and SvgWriter
    Painter.cs, HullArt.cs, TurretArt.cs   # the drawing (from shipgen.py)
    GearPlan.cs, GearArt.cs, GearSide.cs   # the deck gear, from above and (GearSide) on the card's profile (boats, vents, lockers, nets), drawing only: placed by what it serves, kits by era and navy in looks.jsonc
    Parts.cs                  #   the hull's parts laid lowest first, each with its own heights (one drawing: colour, relief, height map)
    HullShape.cs              #   the deck's bow and stern in the navy's shape, inside its leeway off the hull
    TurretShape.cs            #   an armoured turret's outline and plates in the navy's shape, inside its leeway and room (TurretArt draws it)
    Sprite.cs                 #   sprite.json (ShipSprites.Build)
    ShipRng.cs                #   the drawing's seeded RNG (per feature)
    RenderTypes.cs            #   Palette, Shapes and the sprite.json records
    Bake/                     #   the GPU bake: Lower (scene -> triangles), Stroker, Glyphs, GpuBaker (SDL_GPU: every
                              #   layer in one pass at 3x3 samples, then the resolve: normals, AO, height map), PNG, mips
    Golden/                   #   the SVG comparer and the drawing's golden checks
  Fleetwright.Shipgen.Cli/    # `shipgen` command, the port's test harness (and `sim`, an empty world on its thread)
  Fleetwright.Sim.Core/       # the sim's lowest layer, pure values (docs/battle/plan.md "Inside Fleetwright.Sim"):
                              #   Vec3d, Earth (the sphere), ShipFrame (left-handed: +x bow, +y starboard, up),
                              #   WorldTime (ms since 1850), Sun, RandomStream, StateHash, SimSettings, Track (a
                              #   constant-velocity Kalman track on the sphere and a range-and-bearing fix: pictures and
                              #   fire control), CubeIndex (the one "what is near here" grid), Land (rings,
                              #   IsLand), RunTable and BlockTable (rows handed out in runs, blocks in pages: docs/battle/storage.md,
                              #   read it before adding per-ship state), CubeSphere (the cube's faces, gnomonic), Shore (the land index the sim asks:
                              #   IsLand, Clearance, FirstContact along great circles and rhumb lines; World.Shore)
  Fleetwright.Sim.Ships/      # the ships' data: ShipClass (a built Ship's hitboxes and report as read-only, int-indexed
                              #   tables: Rows.cs), ShipClassCompiler (strict: every kind an enum, every link an index),
                              #   ShipSolids and ShipTracer (the one tracer: a segment through a ship into a HitPath),
                              #   ContentHash (design and layout hashes), ShellTest (shell-test on a class, a tracer caller),
                              #   the weapon facts (batteries, shell types, the guns' working numbers, plating), Fragments (a shell's burst:
                              #   Gurney, Mott, drag, THOR; compiled per shell type, queried at the burst),
                              #   DesignerPlaceholders (facts the designer doesn't give yet: the one place they live),
                              #   ShipClassRegistry (classes by design hash, built on threads of its own, ids for commands)
  Fleetwright.Sim.Combat/     # ships at sea: ShipStore (slots, state in columns), ShipState (a handle), Handling (a
                              #   class's numbers for moving), ShipMotion (the step: Nomoto turning, forces on the
                              #   power curve, arcs on the sphere; the helmsman: courses and routes), Slide (ships and
                              #   the land: the feeler slides a ship along a coast at its standoff, the backstop
                              #   refuses land, spawns and waypoints go to sea; docs/world/terrain-plan.md), HitQuery (a world
                              #   segment into a ship's frame and attitude, through the tracer; a miss's fall), Ballistics
                              #   (the shells' flight on the sphere: tables by elevation x speed x density x time, and
                              #   the range table: falls by elevation x speed x muzzle height), CombatStore (each ship's
                              #   mounts as analytic train/elevation anchors, loading clocks, rounds), FireControl (the
                              #   chain's pure models: reading errors, dispersion, laying a gun with its ship's motion, the
                              #   spotting ladder), Condition (Hit; ShipCondition, a handle: a ship's plain fields a row, the rest runs of one block,
                              #   ConditionLayout and ConditionStore), Terminal (penetration:
                              #   Thompson's limit and its inverse; the fuze, the outcome), Effects (what a hit wrecks, holes, fire, crew; every burst's one path, `Effects.Site`: within her, or outside her, Effects.Outside.cs, docs/battle/explosions.md "One outside"), GasNetwork (any explosion's gas through her cells and what it tears: docs/battle/explosions.md), HullGirder (her section from those same boundaries, the moments on it; broken, or an end off, after every explosion and as she floods), NearMiss (a missed
                              #   shell's burst in the water: its fuze, who's near, the water's shock; the rest the one outside path), Underwater (a torpedo's
                              #   warhead at the hull on the one outside path: a dud, whether a protection held), TorpedoAim (the intercept,
                              #   the setting), Functions (what the
                              #   ship can still do, from the class's function table), Flooding (FloodModel: the cells as
                              #   water sees them; the sea in, across the cell graph, pumps, settling, founder and
                              #   capsize), Fires (burning, spreading, put out, cooking off magazines), Magazines (the ammunition trains: charges lit at a
                              #   station, the flame past the open doors; docs/battle/magazines.md), Fitness (what a
                              #   ship can still do; FallOutRule, doctrine's fall-out), Matchup (who can fight whom: a
                              #   class's profile, two sides' engagement and A's confidence; docs/battle/command.md 5.1g)
  Fleetwright.Sim.Ai/         # the AI above the world: AiSystem (layers of command, top-down, each at its rate:
                              #   Commanders/ (CommanderLayer: each side's C-in-C, his aims and phases, tasks to his top
                              #   units by their roles; docs/battle/command.md 5.1d), Tasks/ (TaskLayer: a unit's task
                              #   and its plan, tasks queued one after another), admirals, captains),
                              #   Knowledge/ (IPicture: the navy's picture; SeenContacts: its contacts in sight, gridded;
                              #   TacticalPicture and HeldGroups: the enemy in groups, in sight and held; Matchups and
                              #   MatchupJudge: the matchup's sides from the world, the one judgement every layer asks),
                              #   Captains/ (CaptainLayer, Behaviours: keep course, follow, run, station, fight;
                              #   CaptainLayer.Fire: fire at will, engage, hold fire, torpedoes, a torpedo craft's attack), Admirals/ (AdmiralLayer: formations
                              #   as captains' stations, fire distributed over the enemy's line); admiralties go beside them
  Fleetwright.Sim/            # the world: World (clock, speed, events, commands in, snapshot out), Scheduler,
                              #   IWorldSystem, ShipSystem (every ship, the ship tick, ship commands), GroupSystem
                              #   (groups: members, guide first, formation, spacing), ShellSystem (shells in flight: two events
                              #   each, the danger window through the hit query; splashes), GunnerySystem (engaged batteries:
                              #   measure, track, solve, lay and fire, spot; docs/battle/fighting.md 4.2b), CombatLog (who
                              #   fired, what hit), DamageSystem (hits in: terminal, effects, functions; each wet or burning
                              #   ship's flooding and fire steps; going down; docs/battle/fighting.md 4.3a, 4.3b), TorpedoSystem
                              #   (launches, torpedoes as tracks checked in pieces, hits; 4.6), GivenHits (the hits and torpedo
                              #   benches), ShipIndex (every ship on a CubeIndex, built when asked), SimHost (the sim
                              #   thread), TripleBuffer; no GPU or UI, runs headless
tests/
  Fleetwright.Tests/          # xUnit for the game exe: the hitbox mesh over every design, the map camera's maths
  Fleetwright.Sim.Tests/      # xUnit, headless: the sphere, the sun, the streams, replays and slicing, the sim thread,
                              #   every golden build compiled into a ShipClass, shell-test
  Fleetwright.Shipgen.Tests/  # xUnit: design input, every golden case, concurrent builds, the drawing, the
                              #   bake (trait Gpu: needs a GPU)
shipgen/                      # the port's test data
  designs/                    #   the 74 designs, and fuzz/ (300 mutants)
  golden/                     #   Python's output (README.md there)
Content/                      # copied into the game's output folder; the bake shaders are embedded in Shipgen.Render
                              #   (the output's Content/Designs/ comes from shipgen/designs, see GameAsset)
  Fonts/                      #   UI fonts (OFL), game assets
  World/                      #   the land at 1:110M, 1:50M, 1:10M (game assets), from tools/land_bake.py (README.md)
  Sim/settings.json           #   SimSettings: every tuning number of the sim (game asset; strict, every key)
  Templates/                  #   the designer's template catalogues (game assets); shells, explosives, materials, fittings and fire control from `shipgen templates`, the rest from tools/designer_templates.py:
                              #   plants, hulls, crew from docs/shipgen/*-templates.md; armour from the designs' maps
  Shaders/Source/             #   GLSL sources
  Shaders/Compiled/           #   SPIR-V binaries (checked in)
docs/shipgen/                 # the ship designer: inputs, outputs, conventions, decisions, TODO, its research notes
docs/battle/plan.md           # the battle module (a deliverable: the whole ship sim on the world map + missions):
                              #   what done means, ship counts, the build order from a world of water up, the ships' data
docs/world/architecture.md    # the world: tiers of time on one clock, the sim thread, commands/snapshot, the scene stack
docs/missions/plan.md         # missions, the battle module's stand-in for politics and manufacturing (format, objectives, UI, generator)
docs/missions/scenarios.md    # the shipped scenarios: candidates real and hypothetical, 1894-1923, in waves; wave 1 built 2026-10-25 for the playtest alpha
docs/visuals/grid.md          # the map's grid: lat/lon levels fading by zoom, a square grid at battle zooms, lat/lon to the margin (agreed 2026-10-23; G0-G2)
docs/visuals/sea.md           # the sea: the table/world boundary, the FFT ocean in the globe's pass (W0-W4 done; foam later)
docs/visuals/wakes.md         # wakes: the Kelvin field baked per class and speed into the sea's slopes, the trail as foam (agreed 2026-10-15; K1-K4 done: the bake, the library, the stamps, the foam lanes)
docs/visuals/magazine-explosions.md   # magazine explosions in the world view: the sim's record, the event per class, the analytic body, jets, debris, the blast and light, the after-smoke (X0-X7 done and approved 2026-10-15)
docs/visuals/torpedoes.md     # torpedoes in the world view: the bubble track as foam, the torpedo, launches, the hit's column on the splash model (agreed 2026-10-15; R0-R5 built, R6 cost measured, tuning by eye next)
docs/visuals/splashes.md      # shell splashes in the world view: columns through the 3/4 effects camera, foam, shadow, dye, time compression (P0-P5 done 2026-10-15)
docs/visuals/destruction.md   # destruction in the world view: effects ride with the ship, plating blown out, gas venting, magazine columns, thrown parts, ends off, ships broken in two (D0-D7 built 2026-11-08; D8 by eye next)
docs/visuals/ship-lighting.md # the ship sprites lit: relief and normals, materials, the sun and moon, in the one forward pass (L1 done)
docs/visuals/sprite-rework.md # the sprites reworked to one realistic look: the rules, the leeway off the hitboxes, turrets and hulls by navy, the wear slider (look agreed, R1-R5 done 2026-12-23: finishes, chamfers, wear a ship, hulls and turrets by navy, masts with light under them, shadows from the turrets' own heights; R6a-b the deck gear anew and by navy; R6c casemates, R6d the ship card's aerial photograph; R6e merchants and the card's side view; R7 damage over the new decks, awnings struck, hull numbers, 2026-12-24; next R8 by eye, carriers and PT boats when they enter the game; mockups in sprite-rework/img, their code and numbers in sprite-rework/bench)
research/                     # research notes, see below
```

Namespaces follow the project names: `Fleetwright`, `Fleetwright.Gpu`, `Fleetwright.Shipgen`, ...

The sim's layers are projects, so the compiler keeps their direction: `Fleetwright.Sim.Core` references only `Fleetwright.Numerics`,
`Fleetwright.Sim.Ships` references Core and `Fleetwright.Shipgen` (the only sim layer that does), the world
(`Fleetwright.Sim`) references Core and `Fleetwright.Sim.Combat` (ships at sea, step 2.2), which references Core
and Ships. Ships steaming steady go on the rails clock tier (step 2.5); off rails the asked speed picks the tier,
coarse (kinematic segments, `CoarseMotion`, decided once a coarse step) at 240x and up, fine below (step 2.8): every
rule for which tier is in `ShipSystem.Tiers.cs`. Read a ship's pose through `ShipState` (it evaluates rails and coarse
segments at the world's time), never the store's columns, and take a ship off rails before changing it
(`ShipSystem.Derail`; every command does, unless the clock is fast enough to snap it on rails: `ShipSystem.Snap`). Opposing
sides (a side per ship) within the encounter range are off rails, solved from the rails (`ShipSystem.Contacts.cs`). Zoom bands (the map's Globe ... Tactical, Ship: drawing only) and clock tiers (the sim's Routine, Rails,
Coarse, Fine: how time advances) are different things (`docs/world/architecture.md` "Terms"); nothing in the sim reads the map. The world
rests its clock only on a moment's boundary, so commands replay exactly; a world system is an `IWorldSystem` with its
events as plain structs, and nothing in a step allocates (the tests check it).

The coarse tier approximates the fine one, never history (`docs/battle/coarse.md`: the ladder decides how each piece keeps
matching). `CoarseParityTests` keep a small duel panel and the coarse invariants in the suite: that's all a change
runs. `shipgen coarse-parity` runs only at sync points: the standard panel at the end of a coarse plan step and around a
balancing pass (both ways if fine moved, ~14 min; else coarse only with `--fine-from` the latest kept baseline, ~4 min),
with a row in coarse.md's parity log. The full panel runs when the coarse tier is released to players. A band never
widens without the user's approval.

Content paths in code (`"Content/Shaders/Compiled/..."`) resolve against `AppContext.BaseDirectory`, not the working directory.

## UI look

All UI follows `docs/ui-language.md`: the designer's workstation look (panes docked edge to edge with title strips,
an outliner, ledgers, numbered tabs, a status bar; the Dunkelgrau skin, naval grey with a very mild sheen on strips and buttons: `Theme` tokens, Saira Extra Condensed
title strips, Barlow Condensed and Red Hat Mono), never
landing-page habits (hero titles, cards, badges, big call-to-action buttons). New screens mock up from
`docs/map-ui/launch-bureau.html`'s CSS and are set beside a designer screenshot before porting.

## Renderer

- HDR R16G16B16A16 color target, 8x MSAA, resolved and blitted to the swapchain
- The engine's main `RenderTarget` holds it; the current `IScene` draws into it. Without a scene the
  engine draws its scene graph instead (meshes with a base color
  texture and spherical-harmonics ambient light, `PbrMaterial` in Engine.cs), but nothing fills the scene today
- Dear ImGui overlay; Tracy zones in the frame loop (not in Release, see above)

## Views

Every view is built in layers joined by interfaces, so each runs on its own and none needs engine changes:

- a CPU step from the ship's data (the hitbox model) to what is drawn (a mesh), with no GPU;
- a renderer that draws into any `RenderTarget` (the main one, or a small offscreen one shown with `ImGui.Image` or
  on a game UI quad), driven by plain camera/state structs. It takes a device, never the engine; it reads the
  target's format and sample count to build its pipelines, and knows nothing of input, ImGui or the window;
- an `IScene`: input and its own ImGui UI around a renderer. The engine owns the window, the frame loop and the main
  target and calls the current scene each frame.

## Shaders

GLSL sources live in `Content/Shaders/Source/` and compile to SPIR-V in `Content/Shaders/Compiled/`. Shared code lives in `Source/Include/` (pulled in with `#include` under `GL_GOOGLE_include_directive`; the batch file compiles only the top folder). The compiled `.spv` files are checked in, so recompile after editing a shader. Requires `glslangValidator` from the Vulkan SDK:

```bash
compile_shaders.bat
```

## Dependencies

- ppy.SDL3-CS - SDL3 C# bindings
- ppy.SDL3_image-CS - texture decoding (glTF images) and PNG saving
- SharpGLTF.Toolkit - glTF/GLB loading
- ImGui.NET - Dear ImGui bindings
- TracyWrapper - Tracy profiler integration (Debug and DevRelease only)

## Research Notes

Research lives in `research/` and is produced by a separate research companion (Claude in the Claude app), which writes files directly into this folder.

- Before designing a non-trivial feature, check `research/` for an existing note on the topic.
- To ask for research, add an entry to `research/REQUESTS.md` (template inside) and tell the user. Don't block on it; continue with other work.
- Research notes are advisory: verify against the actual code before applying. Builds, tests, and git stay with Claude Code.
- Imported research from other projects lives in subfolders (e.g. `research/naval/`).

## Porting shipgen

The Python ship generator in `../shipgen` (frozen) has been ported here as `Fleetwright.Shipgen` (done 2026-10-09). `PORTING.md` holds the plan, the decisions and how each step went. `HANDOFF.md` has the latest session's notes and next steps: read it first. The shipgen docs live in `docs/shipgen/`.
