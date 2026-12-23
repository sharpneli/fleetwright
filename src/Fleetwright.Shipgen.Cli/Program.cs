using System.Diagnostics;
using System.Text.Json.Nodes;
using Fleetwright.Shipgen;
using Fleetwright.Shipgen.Golden;
using Fleetwright.Sim;
using Fleetwright.Sim.Ships;
using Fleetwright.Sim.Core;
using Fleetwright.Shipgen.Tools;
using Fleetwright.Shipgen.Render;
using Fleetwright.Shipgen.Render.Bake;
using Fleetwright.Shipgen.Render.Golden;

namespace Fleetwright.Shipgen.Cli;

/// <summary>The shipgen command: the test harness of the port (design.py's data output, validation strings and the
/// golden comparison). Arguments are parsed by hand: a few flags, and AOT-safe.</summary>
public static class Program
{
    const string Usage = """
        shipgen validate DESIGN.json... [--no-limits]
            print the validation strings (shipdesign.validate + looks.validate)
        shipgen design DESIGN.json... [--no-limits] [--out DIR] [--scale S] [--mips N] [--no-sprites] [--previews]
            build each design (design.py): DIR/<id>/report.json, hitboxes.json, ship.json and the summary line; then
            draw and bake it on the GPU (default 10 px/m, 5 mips): sprite.json, hull.png, height.png,
            turrets/<type>.png, each layer's _mips.png; --previews adds preview_rest.png and preview_starboard.png
        shipgen capture [--root DIR] [--out DIR] [--jobs N] [CASE...]
            golden.py's design capture from our side: DIR/<case>.json.gz for each golden case (default all)
        shipgen snapshot --out DIR [--root DIR] [--jobs N] [CASE|PREFIX*...]
            every golden case's output as plain files, for a byte-exact diff -r before and after a refactor:
            DIR/design/<case>.json (the capture, build_s left out), DIR/svg/<case>/ (hull, height, turrets) and
            DIR/sprite/<case>.json, for each case that builds
        shipgen golden-diff GOLDEN OUT [--show N]
            compare two captures (directories of <case>.json.gz, or two files) by the golden rules
        shipgen golden-check [--root DIR] [--jobs N] [--show N] [CASE|PREFIX*...]
            capture and compare against the goldens in one go, printing each failing case's first differences
        shipgen golden-update [--root DIR] [CASE|PREFIX*...]
            after a deliberate change to the output: rewrite the design, SVG and sprite.json goldens of the cases
            that no longer match from ours (the PNGs stay; png-check compares them by coverage)
        shipgen bench [--root DIR] [--repeat N] [CASE|PREFIX*...]
            single-threaded build time per case (best of N), next to Python's from the golden capture, and the
            time to compile the build into a ShipClass
        shipgen draw DESIGN.json... [--out DIR] [--scale S] [--mips N]
            draw each design (default 10 px/m, 5 mips): DIR/<id>/sprite.json and the display lists as SVG (hull.svg,
            height.svg, turrets/<type>.svg)
        shipgen bake DESIGN.json... [--out DIR] [--scale S] [--mips N]
            draw and bake each design on the GPU: DIR/<id>/sprite.json, hull.png, height.png, turrets/<type>.png
            and each layer's _mips.png; for the lighting relief.png (grey to the tallest), normal.png (normal + AO in
            alpha) and normal_mips.png, and each turret type's _relief.png and _normal.png
        shipgen profile DESIGN.json... [--out DIR] [--scale S] [--navy N] [--era E]
            draw and bake each design's profile from the starboard side (default 10 px/m): DIR/<id>/profile.png (the
            full hull) and silhouette.png, and their SVGs; --navy and --era repaint it in another look
        shipgen png-check [--root DIR] [--out DIR] [CASE|PREFIX*...]
            bake every design with a sprite golden and compare its PNGs' coverage (IoU) with Python's; --out keeps
            the PNGs
        shipgen fuzz DESIGN.json... [--cases 150] [--seed 1] [--jobs N] [--mem-gb 3] [--timeout 120] [--slow 30]
                     [--mode all|numbers|choices|structure] [--no-limits] [--out fuzz_out]
            mutate the designs and build every mutant in its own process with a time and memory cap: any valid
            design must build (errors are fine), never crash, hang, blow up memory or publish a NaN. Failures
            (and builds slower than --slow s) are saved to --out as <id>_<case>.json and .txt
        shipgen verify DIR...
            check `design` output: turret sprites against their hitboxes at four angles, raised blocks and funnels
            opaque inside their hitboxes, the hull image against the hull outline, the subdivision and traverses
        shipgen shell-test DESIGN.json... [--shells 200000] [--seed 1] [--show 15] [--gratings] [--no-limits] [--underwater M]
                          [--dump DIR] [--path N]
            toss shells at each design's citadel from every bearing, falling 0-50 degrees, and flag any that reach a
            citadel cell through neither armour nor water (exit 1 if any do); --gratings closes the uptakes'
            openings in the armour decks; --underwater lets a shell go on under water to M m deep (default 0: water
            stops it). Runs on the compiled ShipClass, one random stream per shot. --dump writes
            every shot's outcome to DIR/<id>.txt, to compare two versions of the tracer shot by shot. --path N
            prints the first N shots' paths instead: everything each crossed, in order (the hit query's HitPath)
        shipgen mono-check [DESIGN...] [--steps 4] [--jobs N] [--show 10]
            sweep the designer's trim levers (belt, speed, AA, ...) STEPS steps either way of each design's value and
            build each step: list the reversals (more of a weight-adding input, a lighter ship) and lumps (a step far
            bigger than its neighbours), the biggest SHOW first. DESIGN is a path or a shipped design's name; default a
            spread of types
        shipgen svg-check [--root DIR] [--jobs N] [--show N] [CASE|PREFIX*...]
            every case's SVGs against golden/svg (Python's drawing with the port's RNG)
        shipgen sprite-check [--root DIR] [--jobs N] [--show N] [CASE|PREFIX*...]
            every design's sprite.json against golden/sprite
        shipgen sim [--from 1916-05-31T14:00] [--speed 30000] [--seconds 3] [--seed 1]
            run an empty world on its sim thread at about 60 frames a second, printing twice a second the clock, the
            speed asked and achieved, the subsolar point, and the bytes the sim thread allocated (flat in play)
        shipgen shore [--land Content/World/land-10m.bin] [--points 100000]
            the land index (Shore): build time and memory, IsLand against Land.IsLand, and each query's cost
        shipgen trials DESIGN.json... [--out DIR] [--settings Content/Sim/settings.json]
            each design's sea trials on the ship model, headless: turning circles at hard over and standard rudder,
            0 -> full, coasting, a crash stop, each beside the research's band for its kind; --out writes the circles
            as DIR/<design>_turns.svg
        shipgen duel SHOOTER [TARGET] [--range M] [--fit design|0-8|NAME] [--runs N] [--minutes M] [--speed KN] [--target-speed KN] [--bearing DEG] [--course DEG]
                [--target-policy P] [--own-policy P] [--visibility KM] [--wind FROM,KN] [--night | --at ISO] [--combat X] [--crew trained|0-3] [--work-up 0-1] [--battery B] [--seed S] [--trace] [--damage] [--smoke | --no-smoke]
                [--swell M] [--errors all=0,bias=1,...]
            the fire-control bench (docs/battle/fire-control.md F1): the shooter steams north, the target at a bearing and range on
            a course; a policy is steady, zigzag:AMP:PERIOD, circle:RATE:FROM (°/s, s after the track), chase:AMP:PERIOD (steer for
            the last splash), turn:DEG:AT or crippled; --fit a preset (--level the same) or the battery's own; --combat 1 for
            practice; --wind the way it blows from (the shooter's base course north) and kn; --no-smoke the smoke field off,
            --smoke on (it's on by default; any command reading the sim's settings takes them). Prints hits, straddles, the first hit by salvo, the track's aim error
            as it settles and after manoeuvres. --swell the swell's height, m (0 a flat calm); --errors scales each error the
            chain draws (all, readings, prior, bias, laying, salvo, dispersion, spotting), e.g. all=0,bias=1: the error ladder.
        shipgen fc-converge [--runs N] [--ref]
            the computers alone (the research's tables 5 and 12): each preset's predicted-position error over a 25 s time of
            flight against a crossing target that turns 45° at 300 s, or circles at 1°/s; --ref runs fire_control_ref.py's beside
        shipgen fc-levels [--runs N] [--ref]
            each preset in the research's table of levels (table 6: day, long range, haze, night) and against a manoeuvring target
            (table 11: steady, zigzag, circles)
        shipgen fc-sensors [--runs N]
            the sensors' anchors (fire-control.md F5d), the designer note's cruiser study on the sim: hits against the
            director's base by tech and range (D6) and against the instruments' arrangement (D8), beside the research's
        shipgen fc-history [--runs N] [--case TEXT] [--ref] [--smoke | --no-smoke]
            the historical record's cases (fire-control.md, "The yardstick"), each at its recorded range, weather and target
            behaviour, beside the record's band, then the orderings between them: the bench every fire-control step answers to
        shipgen hits TARGET [--shooter DESIGN] [--battery B] [--kind ap|common|he] [--loadout SPEC] [--range M] [--aspect DEG] [--n N] [--per-ship K] [--seed S] [--show N] [--settle MIN] [--readiness NAME] [--damage-control NAME] [--curve N]
            the damage model alone (docs/battle/fighting.md 4.3a): N hits of the shooter's battery's shell (the one it
            fires, or --kind) at a range, spread over the target as the falling shells see it from --aspect degrees off
            its bow, through the world's damage system: where they struck, the outcome classes, fire, crew and holes a
            hit, the parts most often put out of action, and each ship's state after K hits (--per-ship) and MIN minutes
            of flooding and fire (default 30: the water it took, and lost to its magazine, foundered or capsized); --show prints
            the first N hits' paths; --readiness the target's orders before action for fire (unprepared, prepared, closed
            up: the settings' Readiness; their default else) and --damage-control her crews' doctrine (1916,
            1905, ...: the settings' DamageControl). TARGET and DESIGN are paths or names (shipgen/designs,
            Content/Scenarios/Designs).
            --loadout gives the shooter other shells (docs/battle/shells-armour-damage.md S5): BATTERY:SHELL[@SHARE][+SHELL...]
            with | between batteries; a battery is main, secondary, main[i] or secondary[i], a shell a template's name
            (docs/shipgen/shell-templates.md), a block of the design's, or ap, common or he (the battery's own of that kind)
        shipgen protection DESIGN... [--shells N] [--seed S] [--summary]
            what stands between the sea and each magazine (docs/shipgen/protection-plan.md H0), through the tracer alone:
            its crown against the waterline, the layers a level line from the side and a plumb line from above cross to
            it, and N shells a fall (5, 10, 20, 35 degrees from the beam) aimed inside it: the share meeting the sea first,
            the steel before it, and the share "open" (from above the water through the skin alone); several designs or
            --summary end with a line a ship
        shipgen scheme SCHEME DESIGN... [--write] [--catalogue Content/Templates/protection.json]
            put a protection scheme (docs/shipgen/protection-templates.md; its id or name) on each design: standard
            displacement and length before and after; --write rewrites the design file's armour line
        shipgen contents DESIGN...
            what stands in each room in a shell's path (docs/battle/shell-contents.md C1b): the rows at the ship's
            size, and the chance a beam crossing at a random height meets a solid (damage/09 §2.3's anchors)
        shipgen subdivision DESIGN... [--rooms]
            the main compartments (docs/shipgen/protection-plan.md H7): how many sections and the longest, and how many
            adjacent ones the ship floats with, flooded to the sea, before the margin line (76 mm under the bulkhead
            deck at the side) goes under; the worst run that sinks her (--rooms: the rooms in it). A line a design
        shipgen flood DESIGN [--hole WHERE:Z:AREA[:p],...] [--rooms KIND[:N],...] [--minutes M] [--every S] [--step MS] [--cells]
            the flooding model alone (docs/battle/fighting.md 4.3b): the class's facts (reserve buoyancy, freeboard, TPC,
            MCT, GM), then a ship of it stopped at sea, holed on the side (WHERE mid, bow, stern or x in m; Z m over the
            waterline; AREA m²; :p to port) or with N spaces of a kind flooded (boiler_room:2), the world run on: water,
            reserve left, sinkage, trim, heel, GM and spaces out every S seconds, until it goes down; then the water by
            space (--cells: by cell, with its joins); --step sets FloodMs
        shipgen matchup A[:N][:t0][,C:N...] B[:N][:t0][,...] [--range M] [--share 0.6] [--sight M]
            who can fight whom (docs/battle/command.md 5.1g): each class's profile as the matchup sees it, each battery's
            hit chance and out chance a hit on the other side's classes, the engagement at each candidate (either side's
            gun range, a share of its main guns' reach; either side's torpedo attack) and A's judgement: the range the
            faster side picks and A's confidence (the share of B's tonnage it puts out of the fight for the share of its
            own it loses); :t0 takes a class's torpedoes away; --range fixes the range, --sight the defence's guns'
            opening range on an attack (night)
        shipgen matchup --captured [FILE] [--seconds 3] [--answers FILE] | --capture FILE [SCENARIO] [--hours 14] [--every 15] [--keep 96] [--max-wall 300]
            the matchup's cost on sides kept from a battle (docs/battle/matchup-bench/jutland.txt: damaged ships an entry each)
            and a hash of every bit it answers (--answers: the numbers themselves, to set beside another build's); --capture plays a scenario and keeps them
        shipgen matchup --kinds A[,C...] B[,D...] [--ranges 4000,8000,12000,16000] [--hits K] [--ships 200] [--settle 30]
            the shell kinds (docs/battle/shell-choice.md A0): each of A's batteries, each kind it carries, on each of B's
            classes by range: out of the fight after K hits as the matchup judges it beside the damage model's, and each
            one's best kind (K by B's size unless given); --ships 0 the matchup's alone (a refit against a kept run)
        shipgen torpedo TARGET [--shooter DESIGN] [--at mid|bow|stern|SHARE] [--depth M] [--n N] [--per-ship K] [--settle MIN] [--seed S]
                        [--range M [--aspect DEG] [--target-speed KN] [--spread N] [--runs N]]
            torpedoes (docs/battle/fighting.md 4.6), the shooter's (default destroyer). Without --range, the hit alone: N
            hits at the set depth on the target's starboard side (anywhere along it, or at a share of its length from
            the stern), K a ship, through the world's damage system, then MIN minutes of flooding (default 60): the
            outcomes, the spaces struck, holes and crew, parts put out of action, and each ship's water, list, speed
            and loss. With --range, the attack: the shooter at M m, DEG off the target's bow, fires a spread of N at it
            steaming on (default 15 kn), run after run (default 20): torpedoes fired, hits, the target lost
        shipgen ballistics DESIGN... [--research]
            each battery's range table from the shell it fires (docs/battle/fighting.md 4.2a): range, elevation, time
            of flight, angle of fall and striking velocity from a muzzle 10 m up, and the table's size and build time;
            --research adds the research's 16"/50 against its sourced times and falls
        shipgen smoke facts DESIGN...
            each design's smoke as the smoke field's model makes it (docs/battle/smoke.md Z0): the plant's facts, a
            funnel's output, gas and buoyancy at speeds, the plume's rise and downwash in relative winds, its trail's
            optical depths at 1, 5 and 30 minutes in neutral and stable air, beside the research's 1,500 m²/s
        shipgen smoke run [SCENARIO] [--minutes 30] [--every 5] [--speed 1]
            a scenario (Jutland by default) headless with the smoke field on (docs/battle/smoke.md Z1), in a world of
            water, the clock held through contact: puffs, trails, memory, puffs by age, laid/merged/retired, and the
            field's cost a game second beside the whole sim's; the sight lines (asked, worked out, their cost, the
            index's); one pair's query uncached. A short run never leaves the JIT's first tier: for steady-state
            costs run it with DOTNET_TieredCompilation=0
        shipgen smoke pileup [DESIGN] [--minutes 30]
            the pile-up case: two sides of 20 circling in a 5 km box, the field on; its costs a game second
        shipgen sight DESIGN... [--from DESIGN] [--settings FILE]
            each design's sighting facts as the sim reads them (docs/battle/fire-control.md F4d): its eyes (kind, part,
            height over the sea, horizon, rangefinder, blind arc), its silhouette's top and area above each 10 m, how far
            a lookout in the tallest of the listed classes' eyes (or --from's highest) makes it out, and the reach the world
            derives from them
        shipgen weapons DESIGN... [--research]
            each design's weapon facts as the sim reads them (docs/battle/fighting.md 4.0): batteries, directors and
            fire-control level, a gun's reload, training and elevation, the shells and their shares, the plating; most
            are placeholders until the designer gives them. DESIGN is a path or a shipped design's name. --research
            adds the placeholders beside the research's guns
        shipgen ammo-templates DESIGN.json... [--loadouts] [--dry]
            S1 of docs/battle/shells-armour-damage.md, one-off: switches each design's shells to the templates of its
            navy and year (the loadouts' kinds and shares kept); --loadouts (S2) gives each battery the default loadout
            instead, main 70% AP / 30% HE, secondary 30 / 70 (common for HE in the families before HE); --dry lists it
        shipgen burn [--settings FILE]
            one space burning unfought (docs/battle/fire.md B0) through the game's fire: damage/17 §9 T2's spaces with
            fire_ref.py's flashover, peak and hours beside them, at a 1 s and a 15 s step; then a big space's rooms
            joining one by one, and a weather deck
        shipgen fire-history [--runs N] [--case TEXT] [--hours H] [--trace] [--settings FILE]
            fire's yardstick (docs/battle/fire.md B5; damage/17 §9 T6): the record's cases, a ship of its kind hit by its
            weight of fire at random over its minutes through the world's damage system (parties, the main, smoke,
            magazines), run on for hours (default each case's): ablaze, all out, still burning, water, how she ended;
            N runs a case (default 20), --case a case by name
        shipgen crew-history [--runs N] [--case TEXT] [--settings FILE]
            the crews' yardstick (docs/battle/crew.md N0): the record's cases under their fire, timed: the men out of action
            through the fire and after it by battle station, the batteries' mounts, the conn and the parties
        shipgen night-history [--runs N] [--case TEXT] [--threads N] [--settings FILE]
            the night's yardstick (docs/battle/night.md Q0): the record's night fights as scenarios played by the AI on
            every side (the night-* tests and the Dover Strait): the first sighting, the first salvo's and torpedoes'
            ranges, shells, hits, torpedo hits and losses by side, beside the record and the light; N seeds (default 5)
        shipgen damage-history [--runs N] [--case TEXT] [--settings FILE]
            the battle anchors (docs/battle/shells-armour-damage.md E8): the record's cases, a ship of its kind hit by its
            shells at random over its minutes, each from a range and target angle in the case's bands, at her speed,
            through the world's damage system: the shells on plate over 9" and 6-9"
            (Jutland's count), belt holes, killed and wounded a hit, turret-minutes, directors, steering, water, list, how
            she ended; N runs a case (default 20), --case a case by name
        shipgen dc-history [--runs N] [--case TEXT] [--hours H] [--trace] [--settings FILE]
            damage control's yardstick (docs/battle/damage-control.md DC0): the record's cases and the research's
            mechanism checks, a ship given the case's damage (shell hits, torpedoes, holes, splinters) and speeds through
            the world's damage system, run on for hours (default each case's): water by the hour, worst list, list, trim,
            speed and power at the end, how and when lost; N runs a case (default 20), --case a case by name, --trace
            the first run minute by minute (--trace-run N another)
        shipgen templates
            writes the shell, explosive, material and fittings catalogues (ShellTemplates, Explosives, MaterialTemplates,
            Fittings) out: Content/Templates/shells.json, explosives.json, materials.json and fittings.json,
            docs/shipgen/shell-templates.md, explosive-templates.md, material-templates.md and fittings-templates.md
        shipgen nearmiss TARGET [--shooter DESIGN] [--battery B] [--kind ap|common|he] [--loadout SPEC] [--range M] [--aspect DEG] [--water-ms MS] [--seed S]
                [--at short:1,7,15;over:7;beside:10;under:5 [--n N] [--settle MIN]] [--salvos N --guns G --sigma-range M --sigma-defl M --fc-range M --fc-defl M]
            near misses (docs/battle/shells-armour-damage.md E7; damage/15) through the world's damage system: with --at,
            the shooter's shell bursting in the water short of the target's side, over it, beside it (fired from ahead) or
            under the turn of her bilge, at each distance, N times (15 §4: splinters through her side and into the parts
            above it, waterline holes, killed and wounded; 15 §3: the shock factor, its bands, gear out, sprung seams; with
            --settle her flooding after MIN minutes); else salvos at her with the fire control's error (15 §5)
        shipgen burst [DESIGN --room KIND[:n] --filler KG --explosive NAME --calibre MM]
            a burst's gas in a closed space (docs/battle/shells-armour-damage.md E5): the cascade over the cell graph,
            what ruptured, the doors blown, the spaces reached and what each felt; with no charge, damage/11's cases
        shipgen magazine [DESIGN...] [--runs N] [--doctrine NAME] [--race [--flooded SHARE] [--packaging bag|magazine_case|brass|tank] [--sea SHARE] [--trace]]
            the magazines alone (docs/battle/magazines.md V0): each magazine's tonnes, place against the waterline and
            the mounts it feeds; each mount's ammunition train, the stations a flash runs along down to the magazine;
            --runs (V2): charges lit at each station N times, how often the flame reaches the magazine; --race (V3):
            each magazine set off, the venting race's tier, peak, propellant burned, what gave and when
        shipgen frag [TEMPLATE --calibre MM]
            a burst's pieces (docs/battle/shells-armour-damage.md E1) by the game's generator against damage/13's anchors
            (Okun's 8" HE table, WDR 51's speed and knee, Boise), or one shell template at a calibre
        shipgen pen-check
            the plate model alone (Thompson's limit and its inverse, the catalogue's q) against the armour research's
            range tables and trials (research/simulation/armor/07-*.csv), no rolls
        shipgen upgrade DESIGN.json... [--materials] [--dry]
            design files rewritten to the current format (DesignFormat), each in its own layout; --materials also sets
            each design's materials table to the catalogue's blocks (after a catalogue change); --dry lists them
        shipgen fit DESIGN.json... --main SPEC [--secondary SPEC] [--aa SPEC] [--dry]
            batteries' fire-control fits set (docs/battle/fire-control.md F3): a preset's name or blocks joined by |;
            the design's fire_control_tech then holds the blocks its fits name
        shipgen replay FILE.replay [--to HH:MM[:SS]] [--no-land]
            a game's replay (My Games/Fleetwright/Replays, Sim.Missions/Replay.cs) played headless: what it holds, its
            world made again from it and its commands played to the record's end (or --to, a time of day); at a clean
            end, the world's hash against the recorded one. The game opens one with -replay=FILE[@HH:MM[:SS]]
        shipgen scenario [SCENARIO.json] [--minutes 60] [--every 5] [--threads N] [--at 10] [--no-land] [--replay]
            a scenario headless at full tilt (default Content/Scenarios/jutland.json): its classes' build time (no
            art), the land and the placing, then game minutes on the sim's work alone: ships on the fine tick and on
            rails, the speed it runs at, the share of the sim thread --at x takes, allocations and collections;
            --replay runs the command log again and compares the hashes; --fire-trace logs each battery's target,
            state and phase as they change (the time a new target takes to come under fire)
        shipgen scenario [SCENARIO.json] --play [--seeds N] [--fast 1000] [--tier fine|coarse] [--fine 1] [--threads N] [--no-land]
                         [--watch ID,...] [--every 10] [--salvo-log FILE] [--ammo] [--torpedo-use]
            the scenario played to its end with the AI on every side (docs/battle/command.md 5.0): one seed's
            timeline and result, or a line a seed and the spread; the asked speed is --fine while an encounter is
            open (1x, or 1000x with --tier coarse) and --fast otherwise; --watch prints each side's commander and
            aims and the ships named every --every game minutes; --salvo-log writes every salvo's fall and spot as CSV;
            --torpedo-use every spread by why it was fired and what at (docs/battle/torpedo-use.md TU0; TU_CSV=FILE appends them)
            --ammo the chief batteries' spending: outfit fired, rounds a gun a minute, run dry, the salvos' pace
        shipgen coarse-parity [--panel quick|standard|full] [--layer duels,dodging,fights,scenarios] [--tier both|fine|coarse]
                              [--runs N] [--seeds N] [--threads N] [--only SCENARIO,...] [--out FILE.json] [--fine-from FILE.json]
            the coarse tier against the fine one (docs/battle/coarse.md "The parity bench"): the panel's duels,
            dodging, fights to the end and scenarios played both ways, each measure's means beside the agreed band
            (±15%, absolute floors; the exchange ±10 points), and the seeds a noisy one would need; 300 runs a duel
            and 48 seeds a scenario by default; --threads caps the plays at once (a full panel's Jutlands); --out
            keeps the results, --fine-from takes the fine side from a kept file (only coarse changed)
        --root defaults to the repo's shipgen folder (found from the current directory up).
        """;

    public static int Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            Console.WriteLine(Usage);
            return args.Length == 0 ? 1 : 0;
        }
        Console.OutputEncoding = System.Text.Encoding.UTF8;   // ships' names: Lützow, Fürst Bismarck
        var a = new Args(args.Skip(1));
        try
        {
            return args[0] switch
            {
                "validate" => Validate(a),
                "design" => Design(a),
                "capture" => Capture(a),
                "snapshot" => Snapshot(a),
                "golden-diff" => GoldenDiffCmd(a),
                "golden-check" => GoldenCheck(a),
                "golden-update" => GoldenUpdate(a),
                "bench" => Bench(a),
                "draw" => Draw(a),
                "fuzz" => FuzzCmd(a),
                "fuzz-one" => FuzzOne(a),
                "verify" => VerifyCmd(a),
                "shell-test" => ShellTestCmd(a),
                "mono-check" => MonoCheck(a),
                "bake" => BakeCmd(a),
                "profile" => ProfileCmd(a),
                "png-check" => PngCheck(a),
                "svg-check" => Check(a, RenderGolden.CheckSvgs),
                "sprite-check" => Check(a, RenderGolden.CheckSprite),
                "sim" => SimCmd(a),
                "replay" => ReplayRun.Run(a.Positional.FirstOrDefault() ?? throw new ArgumentException("replay: give a .replay file"),
                    a.Get("land") ?? Path.Combine(Root(a), "..", "Content", "World", "land-10m.bin"), a.Get("to"), !a.Has("no-land")),
                "workers" => WorkersBench.Run(a.Int("items", 250), D(a, "item-ns", 160), D(a, "gap-us", 100), a.Int("dispatches", 20_000)),
                "shore" => ShoreBench.Run(a.Get("land") ?? Path.Combine(Root(a), "..", "Content", "World", "land-10m.bin"), a.Int("points", 100_000)),
                "scenario" when a.Has("play") && (ScenarioPlay.Hashes = a.Has("hashes")) is var _ && (ScenarioPlay.SalvoLog = a.Get("salvo-log")) is var _ && (ScenarioPlay.Ammo = a.Has("ammo")) is var _ && (ScenarioPlay.TorpedoUse = a.Has("torpedo-use")) is var _ => ScenarioPlay.Run(a.Positional.FirstOrDefault() ?? Path.Combine(Root(a), "..", "Content", "Scenarios", "jutland.json"),
                    a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"),
                    a.Get("land") ?? Path.Combine(Root(a), "..", "Content", "World", "land-10m.bin"), Path.Combine(Root(a), "designs"),
                    a.Int("threads", 0), !a.Has("no-land"), a.Int("seeds", 1), D(a, "fast", 1000), D(a, "fine", TierSpeed(a)), SmokeSwitch(a),
                    a.Int("workers", -1), (ulong)a.Int("shuffle", 0), D(a, "spin", 250), a.Has("fire-table"),
                    a.Get("watch")?.Split(',').Select(int.Parse).ToArray(), a.Int("every", 10)),
                "scenario" => ScenarioRun.Run(a.Positional.FirstOrDefault() ?? Path.Combine(Root(a), "..", "Content", "Scenarios", "jutland.json"),
                    a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"),
                    a.Get("land") ?? Path.Combine(Root(a), "..", "Content", "World", "land-10m.bin"), Path.Combine(Root(a), "designs"),
                    double.Parse(a.Get("minutes", "60")!, System.Globalization.CultureInfo.InvariantCulture), a.Int("threads", 0), a.Int("every", 5),
                    double.Parse(a.Get("at", "10")!, System.Globalization.CultureInfo.InvariantCulture), !a.Has("no-land"), a.Has("replay"),
                    a.Get("watch")?.Split(',').Select(int.Parse).ToArray(),
                    double.Parse(a.Get("speed", "0")!, System.Globalization.CultureInfo.InvariantCulture), a.Has("fire-trace"), SmokeSwitch(a)),
                "allocation" when (AllocationBench.Explain = a.Has("explain")) is var _ => AllocationBench.Run(Root(a), a.Positional, Settings(a), a.Get("land") ?? Path.Combine(Root(a), "..", "Content", "World", "land-10m.bin"),
                    D(a, "minutes", 240), !a.Has("no-land")),
                "duel" => DuelCmd(a),
                "coarse-parity" => CoarseParity.Run(Settings(a), Root(a), n => Class(a, n), new CoarseParity.Options(a.Get("panel", "standard")!,
                    a.Get("layer")?.Split(','), a.Get("tier", "both")!, a.Int("runs", 0), a.Int("seeds", 0), a.Get("out"), a.Get("fine-from"),
                    a.Get("land") ?? Path.Combine(Root(a), "..", "Content", "World", "land-10m.bin"), a.Int("threads", 0),
                    a.Get("only")?.Split(','))),
                "balance" => BalancePanel.Run(Settings(a), Root(a), n => Class(a, n), new BalancePanel.Options(a.Int("seeds", 8), a.Get("only")?.Split(','),
                    a.Int("fc-runs", 12), a.Int("threads", 0), a.Get("land") ?? Path.Combine(Root(a), "..", "Content", "World", "land-10m.bin"), a.Get("out"))),
                "losses" => LossBench.Run(Settings(a), Root(a), a.Positional.Count > 0 ? a.Positional : ["dogger-bank"], new LossBench.Options(a.Int("seeds", 4), a.Int("threads", 0),
                    a.Get("land") ?? Path.Combine(Root(a), "..", "Content", "World", "land-10m.bin"), a.Get("out"), a.Get("spare"), a.Get("follow"), a.Get("stupidity"), a.Get("doctrine"))),
                "fc-converge" => FcLevels.Converge(Settings(a), a.Int("runs", 30), a.Has("ref") ? Root(a) : null, n => Class(a, n)),
                "fc-levels" => FcLevels.Run(Settings(a), a.Int("runs", 20), a.Has("ref") ? Root(a) : null, n => Class(a, n)),
                "fc-sensors" => FcSensors.Run(Settings(a), a.Int("runs", 12), Root(a), n => Class(a, n)),
                "fc-history" => FcHistory.Run(Settings(a), a.Int("runs", 12), a.Get("case"), a.Has("ref") ? Root(a) : null, n => Class(a, n)),
                "immune" when a.Has("anchors") => ImmuneBench.RunAnchors(Root(a), LoadDesign, Settings(a),
                    new ImmuneBench.Options(true, 0, double.NaN, null, null, a.Int("shells", 128), a.Int("threads", 0), a.Int("seed", 1), false)),
                "immune" => ImmuneBench.Run(a.Positional.ElementAtOrDefault(0) ?? "bismarck", n => LoadDesign(Resolve(a, n)), Settings(a),
                    new ImmuneBench.Options(a.Get("battery") != "secondary", a.Int("index", 0), D(a, "calibre", double.NaN), a.Get("kind"), a.Get("vitals"),
                        a.Int("shells", 128), a.Int("threads", 0), a.Int("seed", 1), a.Has("passes"), a.Get("cell"),
                        a.Int("anger", 0), a.Int("per-ship", 10), D(a, "settle", 30), a.Get("json"), a.Int("refine", 0), a.Get("plate"))),
                "hits" => HitsBench.Run(a.Positional.ElementAtOrDefault(0) ?? "dreadnought", n => LoadDesign(Resolve(a, n)),
                    a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"),
                    new HitsBench.Options(a.Get("shooter"), a.Int("battery", 0), a.Get("kind"), D(a, "range", 12_000), D(a, "aspect", 90), a.Int("n", 2000),
                        a.Int("per-ship", 1), a.Int("seed", 1), a.Int("show", 0), D(a, "settle", 30), a.Get("loadout"), a.Get("readiness"), a.Get("damage-control"),
                        a.Int("curve", 0))),
                "nearmiss" => NearMissBench.Run(a.Positional.ElementAtOrDefault(0) ?? "destroyer", n => LoadDesign(Resolve(a, n)),
                    a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"),
                    new NearMissBench.Options(a.Get("shooter"), a.Int("battery", 0), a.Get("kind"), a.Get("loadout"), D(a, "range", 15_000), D(a, "aspect", 90),
                        a.Get("at"), a.Int("n", 200), a.Int("salvos", 2000), a.Int("guns", 0), D(a, "sigma-range", double.NaN), D(a, "sigma-defl", double.NaN),
                        D(a, "fc-range", 150), D(a, "fc-defl", 40), D(a, "water-ms", double.NaN), a.Int("seed", 1), D(a, "settle", 0))),
                "scheme" => SchemeCommand.Run(a.Get("catalogue") ?? Path.Combine(Root(a), "..", "Content", "Templates", "protection.json"),
                    a.Positional.ElementAtOrDefault(0) ?? "", [.. a.Positional.Skip(1).Select(n => Resolve(a, n))], a.Has("write")),
                "contents" => ContentsBench.Run(a.Positional.Count > 0 ? a.Positional : ["m_class"], n => Class(a, n), Settings(a)),
                "roll" when a.Has("cost") => SeaBench.Run(a.Positional.Count > 0 ? a.Positional : ["destroyer", "arethusa", "lion", "iron_duke"], n => Class(a, n), Settings(a),
                    D(a, "seconds", 1.5), a.Get("answers")),
                "roll" => RollBench.Run(a.Positional.Count > 0 ? a.Positional : ["dreadnought", "destroyer"], n => Class(a, n), Settings(a), a.Int("ss", 0), D(a, "wind", 0),
                    D(a, "wind-from", 0), D(a, "swell", 1), D(a, "swell-s", 12), D(a, "swell-from", double.NaN),
                    [.. a.Get("speeds", "0,15,25")!.Split(',').Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture))], a.Has("developed"), a.Has("wet"), a.Has("held")),
                "subdivision" => SubdivisionBench.Run(a.Positional.Count > 0 ? a.Positional : ["destroyer"], n => LoadDesign(Resolve(a, n)), a.Has("rooms")),
                "protection" => ProtectionBench.Run(a.Positional.Count > 0 ? a.Positional : ["destroyer"], n => LoadDesign(Resolve(a, n)), a.Int("shells", 400),
                    a.Int("seed", 1), a.Has("summary")),
                "torpedo" => TorpedoBench.Run(a.Positional.ElementAtOrDefault(0) ?? "super_dreadnought", n => LoadDesign(Resolve(a, n)),
                    a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"),
                    new TorpedoBench.Options(a.Get("shooter") ?? "destroyer", a.Get("at") switch
                        {
                            null => double.NaN, "mid" => 0.5, "bow" => 0.9, "stern" => 0.1,
                            var v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture),
                        }, D(a, "depth", 0), a.Int("n", 200), a.Int("per-ship", 1), a.Int("seed", 1), D(a, "settle", 60), D(a, "range", 0), D(a, "aspect", 90),
                        D(a, "target-speed", 15), a.Int("spread", 4), a.Int("runs", 20), a.Has("trace"), a.Int("store", -1))),
                "flood" => FloodBench.Run(a.Positional.ElementAtOrDefault(0) ?? "destroyer", n => LoadDesign(Resolve(a, n)),
                    a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"),
                    new FloodBench.Options(a.Get("hole"), a.Get("rooms"), D(a, "minutes", 60), D(a, "every", 120), a.Int("step", 0), a.Has("cells"))),
                "ballistics" => BallisticsBench.Run(a.Positional, a.Has("research"), n => LoadDesign(File.Exists(n) ? n : Path.Combine(Root(a), "designs", n + ".json"))),
                "ammo-templates" => AmmoTemplates.Run(a.Positional, a.Has("dry"), a.Has("loadouts")),
                "templates" => TemplatesWriter.Run(Path.Combine(Root(a), "..")),
                "upgrade" => DesignUpgrade.Run(a.Positional, a.Has("dry"), a.Has("materials")),
                "fit" => DesignFit.Run(a.Positional, new[] { "main", "secondary", "aa" }.Where(k => a.Get(k) is not null).ToDictionary(k => k, k => a.Get(k)!),
                    new[] { "main", "secondary", "aa" }.Where(k => a.Get(k + "-sights") is not null).ToDictionary(k => k, k => a.Get(k + "-sights")!),
                    a.Has("dry")),
                "pen-check" => PenCheck.Run(Path.Combine(Root(a), "..")),
                "burst" => BurstBench.Run(a.Positional.ElementAtOrDefault(0) ?? "destroyer", n => LoadDesign(Resolve(a, n)),
                    a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"),
                    new BurstBench.Options(a.Get("room"), D(a, "filler", 0), a.Get("explosive") ?? "TNT", D(a, "calibre", 152))),
                "explode" => ExplodeBench.Run(a.Positional, n => LoadDesign(Resolve(a, n)),
                    a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"),
                    new ExplodeBench.Options(a.Get("room"), D(a, "kg", 0), a.Get("explosive") ?? "TNT", D(a, "calibre", 152), a.Get("magazine"), a.Get("packaging"),
                        D(a, "flooded", 0), a.Get("doctrine"), D(a, "keep", -1), D(a, "tear", -1), D(a, "panel", -1), D(a, "rupture", -1), D(a, "step", -1), a.Has("trace"), a.Has("cells"), a.Int("salvo", 0), a.Has("girder"), D(a, "whip", -1), a.Has("volumes"), a.Has("slices"), a.Int("sliced", 0))),
                "magazine" => MagazineBench.Run(a.Positional, n => LoadDesign(Resolve(a, n)),
                    a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"), a.Int("runs", 0), a.Has("race"),
                    D(a, "flooded", 0), a.Get("packaging"), a.Has("trace"), D(a, "sea", 0), a.Get("doctrine")),
                "burn" => BurnBench.Run(a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json")),
                "fire-history" => FireHistory.Run(a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"), a.Int("runs", 20),
                    a.Get("case"), a.Get("hours") is null ? null : D(a, "hours", 4), n => LoadDesign(Resolve(a, n)), a.Has("trace")),
                "damage-history" => DamageHistory.Run(a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"), a.Int("runs", 20),
                    a.Get("case"), n => LoadDesign(Resolve(a, n)), a.Int("trace-run", -1)),
                "night-history" => NightHistory.Run(a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"), Root(a),
                    a.Get("land") ?? Path.Combine(Root(a), "..", "Content", "World", "land-10m.bin"), a.Int("runs", 5), a.Get("case"), a.Int("threads", 0)),
                "crew-history" => CrewHistory.Run(a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"), a.Int("runs", 20),
                    a.Get("case"), n => LoadDesign(Resolve(a, n))),
                "dc-history" => DcHistory.Run(a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"), a.Int("runs", 20),
                    a.Get("case"), a.Get("hours") is null ? null : D(a, "hours", 4), n => LoadDesign(Resolve(a, n)), a.Has("trace") || a.Get("trace-run") != null,
                    a.Int("trace-run", 0)),
                "frag" => FragBench.Run(a.Positional.Count > 0 ? [.. a.Positional, "--calibre", a.Get("calibre") ?? "152"] : []),
                "weapons" => Weapons.Run(a.Positional, a.Has("research"), n => LoadDesign(File.Exists(n) ? n : Path.Combine(Root(a), "designs", n + ".json"))),
                "matchup" when a.Get("capture") is { } to => MatchupBench.Capture(to,
                    a.Positional.FirstOrDefault() ?? Path.Combine(Root(a), "..", "Content", "Scenarios", "jutland.json"),
                    a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"),
                    a.Get("land") ?? Path.Combine(Root(a), "..", "Content", "World", "land-10m.bin"), Path.Combine(Root(a), "designs"),
                    D(a, "hours", 14), D(a, "every", 15), a.Int("keep", 96), D(a, "max-wall", 300)),
                "matchup" when a.Has("captured") => MatchupBench.Captured(a.Positional.FirstOrDefault() ?? Path.Combine(Root(a), "..", "docs", "battle", "matchup-bench", "jutland.txt"),
                    a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"),
                    n => Path.Combine(Root(a), "..", "Content", "Scenarios", "Designs", n + ".json") is var own && File.Exists(own) ? LoadDesign(own) : LoadDesign(Resolve(a, n)),
                    D(a, "seconds", 3), a.Get("answers")),
                // --kinds takes A as its value when it comes first: matchup --kinds A B
                "matchup" when a.Has("kinds") => MatchupBench.Kinds(a.Get("kinds") ?? a.Positional.ElementAtOrDefault(0) ?? "iron_duke",
                    a.Positional.ElementAtOrDefault(a.Get("kinds") != null ? 0 : 1) ?? "v25",
                    n => LoadDesign(Resolve(a, n)), a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"),
                    [.. (a.Get("ranges") ?? "4000,8000,12000,16000").Split(',').Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture))],
                    a.Int("hits", 0), a.Int("ships", 200), D(a, "settle", 30), a.Int("seed", 1)),
                "matchup" => MatchupBench.Run(a.Positional.ElementAtOrDefault(0) ?? "arethusa", a.Positional.ElementAtOrDefault(1) ?? "v25",
                    n => LoadDesign(Resolve(a, n)), a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"), D(a, "range", 0),
                    D(a, "share", 0.6), D(a, "sky", double.PositiveInfinity), D(a, "vis", 20_000)),
                "searchlight" => SearchlightBench.Run(Class(a, a.Positional.ElementAtOrDefault(0) ?? "lion"), Class(a, a.Positional.ElementAtOrDefault(1) ?? "v25"),
                    SimSettings.Load(a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json")),
                    D(a, "sky", double.NaN), D(a, "consort", 1000)),
                "electrics" => ElectricsBench.Run(a.Positional, n => LoadDesign(Resolve(a, n))),
                "sight" => SightList.Run(a.Positional, n => LoadDesign(Resolve(a, n)),
                    a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"), a.Get("from") is { } f ? Resolve(a, f) : null),
                "smoke" => SmokeBench.Run(a.Positional, n => Class(a, n), Path.Combine(Root(a), "..", "Content", "Scenarios", "jutland.json"),
                    a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"), Path.Combine(Root(a), "designs"),
                    double.Parse(a.Get("minutes", "30")!, System.Globalization.CultureInfo.InvariantCulture),
                    double.Parse(a.Get("every", "5")!, System.Globalization.CultureInfo.InvariantCulture),
                    double.Parse(a.Get("speed", "1")!, System.Globalization.CultureInfo.InvariantCulture), SmokeSwitch(a)),
                "trials" => SeaTrials.Run(a.Positional, a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"), a.Get("out")),
                _ => Fail($"unknown command {args[0]}\n\n{Usage}"),
            };
        }
        catch (ArgumentException e)
        {
            return Fail(e.Message);
        }
    }

    static int Fail(string msg)
    {
        Console.Error.WriteLine(msg);
        return 2;
    }

    sealed class Args
    {
        public readonly List<string> Positional = [];
        readonly Dictionary<string, string?> flags = new(StringComparer.Ordinal);

        public Args(IEnumerable<string> args)
        {
            var list = args.ToList();
            for (int i = 0; i < list.Count; i++)
            {
                string s = list[i];
                if (!s.StartsWith("--", StringComparison.Ordinal))
                {
                    Positional.Add(s);
                    continue;
                }
                int eq = s.IndexOf('=');
                if (eq > 0)
                    flags[s[2..eq]] = s[(eq + 1)..];
                else if (s is "--no-limits" or "--cost" or "--captured" or "--no-sprites" or "--previews" or "--gratings" or "--no-land" or "--replay" or "--research" or "--trace" or "--damage" or "--cells" or "--play" or "--dry" or "--loadouts" or "--summary" or "--rooms" or "--write" or "--materials" or "--fire-trace" or "--race" or "--smoke" or "--no-smoke" or "--fire-table" or "--developed" or "--hashes" or "--wet" or "--held" or "--girder" or "--volumes" or "--slices" or "--passes" or "--anchors" or "--explain" or "--ammo" or "--torpedo-use")   // the switches
                    flags[s[2..]] = null;
                else if (i + 1 < list.Count)
                    flags[s[2..]] = list[++i];
                else
                    throw new ArgumentException($"{s} needs a value");
            }
        }

        public bool Has(string k) => flags.ContainsKey(k);
        public string? Get(string k, string? def = null) => flags.TryGetValue(k, out var v) ? v : def;
        public int Int(string k, int def) => flags.TryGetValue(k, out var v) && v != null ? int.Parse(v) : def;
    }

    static string Root(Args a)
    {
        if (a.Get("root") is string r)
            return r;
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "shipgen", "golden")))
            dir = dir.Parent;
        return dir != null ? Path.Combine(dir.FullName, "shipgen")
            : throw new ArgumentException("no shipgen/golden folder above the current directory: give --root");
    }

    static Shipgen.Design LoadDesign(string path) => Shipgen.Design.Load(path);

    /// <summary>A design by path, or by name among the shipped designs and then the scenarios'.</summary>
    static string Resolve(Args a, string n)
    {
        if (File.Exists(n))
            return n;
        string shipped = Path.Combine(Root(a), "designs", n + ".json");
        return File.Exists(shipped) ? shipped : Path.Combine(Root(a), "..", "Content", "Scenarios", "Designs", n + ".json");
    }

    static double D(Args a, string k, double def) => a.Get(k) is { } v ? double.Parse(v, System.Globalization.CultureInfo.InvariantCulture) : def;

    /// <summary>A design file as plain JSON data, for the fuzzer to mutate.</summary>
    static JsonObject LoadRaw(string path) => JsonFile.Load(path)!.AsObject();

    static int Validate(Args a)
    {
        bool limits = !a.Has("no-limits");
        int bad = 0;
        foreach (var p in a.Positional)
        {
            var d = LoadDesign(p);
            var errs = ShipDesign.Validate(d, limits).Concat(Looks.Validate(d)).ToList();
            Console.WriteLine(errs.Count == 0 ? $"{p}: ok" : $"{p}: invalid input:\n  " + string.Join("\n  ", errs));
            bad += errs.Count > 0 ? 1 : 0;
        }
        return bad > 0 ? 1 : 0;
    }

    static int Design(Args a)
    {
        bool limits = !a.Has("no-limits");
        string outDir = a.Get("out", "out_designs")!;
        double scale = double.Parse(a.Get("scale", "10")!, System.Globalization.CultureInfo.InvariantCulture);
        int mips = a.Int("mips", 5);
        GpuBaker? gpu = null;
        int crashed = 0;
        foreach (var p in a.Positional)
        {
            var design = LoadDesign(p);
            var errs = ShipDesign.Validate(design, limits).Concat(Looks.Validate(design)).ToList();
            if (errs.Count > 0)
            {
                Console.WriteLine($"{p}: invalid input:\n  " + string.Join("\n  ", errs));
                continue;
            }
            Ship ship;
            try
            {
                ship = ShipDesign.Build(design);
            }
            catch (NotImplementedException e)
            {
                Console.WriteLine($"{p}: not ported yet ({e.Message})");
                return 1;
            }
            catch (Exception e)
            {
                Console.WriteLine($"{p}: the generator broke on this design: {e.GetType().Name}: {e.Message}");
                crashed++;
                continue;
            }
            string dir = Path.Combine(outDir, design.Id!);
            var rep = ship.Report;
            var json = ShipgenJson.Default;
            JsonFile.Save(Path.Combine(dir, "report.json"), rep, json.Report, 2);
            JsonFile.Save(Path.Combine(dir, "hitboxes.json"), ship.Hitboxes, json.Hitboxes);
            JsonFile.Save(Path.Combine(dir, "ship.json"), ship, json.Ship);
            Console.WriteLine(Summary(design, rep));
            foreach (var e in rep.Errors)
                Console.WriteLine("      ERROR: " + e);
            foreach (var w in rep.Warnings)
                Console.WriteLine("      warn:  " + w);
            if (a.Has("no-sprites"))
                continue;
            gpu ??= new GpuBaker();
            var sp = ShipSprites.Build(ship, scale, mips);
            var baked = ShipBake.Bake(sp, gpu);
            ShipBake.Save(sp, baked, dir);
            if (a.Has("previews"))
            {
                Png.Save(Path.Combine(dir, "preview_rest.png"), Preview.Rest(sp, baked));
                Png.Save(Path.Combine(dir, "preview_starboard.png"), Preview.Starboard(sp, baked));
            }
        }
        gpu?.Dispose();
        return crashed > 0 ? 1 : 0;
    }

    /// <summary>design.py's one-line summary.</summary>
    static string Summary(Shipgen.Design design, Report rep)
    {
        var res = rep.Results;
        return $"{design.Id,14}: {(rep.Valid ? "OK " : "BAD")} " +
               $"{res.LengthM,5:F1} x {res.BeamM,4:F1} m  " +
               $"std {res.StandardDisplacementT,6:N0} t " +
               $"full {res.FullDisplacementT,6:N0} t  T {res.DraughtM,5} m  " +
               $"{res.PowerShp,9:N0} shp  " +
               $"GM {res.GmFullM,5}  trim {res.TrimM:+0.00;-0.00}  " +
               $"shift {res.LayoutShiftM:+0.0;-0.0}";
    }

    static List<GoldenCase> SelectCases(string root, IReadOnlyList<string> pats)
    {
        var all = GoldenCases.Load(root);
        if (pats.Count == 0)
            return all;
        return all.Where(c => pats.Any(p => p.EndsWith('*') ? c.Name.StartsWith(p[..^1], StringComparison.Ordinal)
                                                             : c.Name == p)).ToList();
    }

    static int Capture(Args a)
    {
        string root = Root(a);
        string outDir = a.Get("out", "capture")!;
        var cases = SelectCases(root, a.Positional);
        var sw = Stopwatch.StartNew();
        int n = 0;
        Parallel.ForEach(cases, new ParallelOptions { MaxDegreeOfParallelism = a.Int("jobs", Environment.ProcessorCount / 2) },
            c =>
            {
                var rec = GoldenCases.Capture(LoadDesign(c.DesignPath), Looks.Validate);
                JsonFile.Save(Path.Combine(outDir, c.Name + ".json.gz"), rec);
                Console.WriteLine($"[{Interlocked.Increment(ref n),3}/{cases.Count}] {c.Name}");
            });
        Console.WriteLine($"{cases.Count} cases in {sw.Elapsed.TotalSeconds:F1} s -> {outDir}");
        return 0;
    }

    /// <summary>Every case's output as plain files (the golden rules' tolerance left out): a refactor that must not
    /// change the output diffs two snapshots byte for byte.</summary>
    static int Snapshot(Args a)
    {
        string root = Root(a);
        string outDir = a.Get("out") ?? throw new ArgumentException("snapshot --out DIR");
        var cases = SelectCases(root, a.Positional);
        var sw = Stopwatch.StartNew();
        Parallel.ForEach(cases, new ParallelOptions { MaxDegreeOfParallelism = a.Int("jobs", Environment.ProcessorCount / 2) },
            c =>
            {
                var rec = GoldenCases.Capture(LoadDesign(c.DesignPath), Looks.Validate);
                rec.Remove("build_s");
                JsonFile.Save(Path.Combine(outDir, "design", c.Name + ".json"), rec);
                if (rec["build"] is not JsonObject b || b.ContainsKey("raised"))
                    return;
                var sp = RenderGolden.Draw(c);
                string dir = Path.Combine(outDir, "svg", c.Name);
                Directory.CreateDirectory(Path.Combine(dir, "turrets"));
                File.WriteAllText(Path.Combine(dir, "hull.svg"), SvgWriter.Write(sp.Hull));
                File.WriteAllText(Path.Combine(dir, "height.svg"), SvgWriter.Write(sp.Height));
                foreach (var (tid, sc) in sp.Turrets)
                    File.WriteAllText(Path.Combine(dir, "turrets", tid + ".svg"), SvgWriter.Write(sc));
                JsonFile.Save(Path.Combine(outDir, "sprite", c.Name + ".json"), sp.Meta, RenderJson.Default.SpriteMeta);
            });
        Console.WriteLine($"{cases.Count} cases in {sw.Elapsed.TotalSeconds:F1} s -> {outDir}");
        return 0;
    }

    static int GoldenDiffCmd(Args a)
    {
        if (a.Positional.Count != 2)
            throw new ArgumentException("golden-diff GOLDEN OUT");
        string g = a.Positional[0], o = a.Positional[1];
        int show = a.Int("show", 5);
        var pairs = new List<(string Name, string G, string O)>();
        if (File.Exists(g))
            pairs.Add((Path.GetFileName(g), g, o));
        else
            foreach (var f in Directory.GetFiles(g, "*.json.gz").Order(StringComparer.Ordinal))
                pairs.Add((Path.GetFileName(f)[..^8], f, Path.Combine(o, Path.GetFileName(f))));
        int bad = 0;
        foreach (var (name, gf, of) in pairs)
        {
            if (!File.Exists(of))
            {
                Console.WriteLine($"{name}: missing in {o}");
                bad++;
                continue;
            }
            var gr = JsonFile.Load(gf)!.AsObject();
            var orr = JsonFile.Load(of)!.AsObject();
            gr.Remove("build_s");
            orr.Remove("build_s");
            var diffs = Shipgen.Golden.GoldenDiff.Compare(gr, orr, show);
            if (diffs.Count > 0)
            {
                bad++;
                Console.WriteLine($"{name}: differs");
                foreach (var d in diffs)
                    Console.WriteLine("  " + d.ToString().Replace("\n", "\n  "));
            }
        }
        Console.WriteLine($"{bad} of {pairs.Count} cases differ");
        return bad > 0 ? 1 : 0;
    }

    static int Bench(Args a)
    {
        string root = Root(a);
        var cases = SelectCases(root, a.Positional);
        int repeat = a.Int("repeat", 3);
        var pyTimes = JsonFile.Load(Path.Combine(root, "golden", "design", "capture.json"))!["build_s"]!.AsObject();
        double totC = 0, totP = 0;
        foreach (var c in cases)
        {
            var design = LoadDesign(c.DesignPath);
            if (ShipDesign.Validate(design, false).Count > 0)
                continue;
            double best = double.MaxValue, bestC = double.MaxValue;
            long alloc = 0, allocC = 0;
            for (int i = 0; i < repeat; i++)
            {
                long a0 = GC.GetAllocatedBytesForCurrentThread();
                var sw = Stopwatch.StartNew();
                var ship = ShipDesign.Build(design);
                best = Math.Min(best, sw.Elapsed.TotalSeconds);
                alloc = GC.GetAllocatedBytesForCurrentThread() - a0;
                // and compiled for the sim (battle plan step 2.1)
                a0 = GC.GetAllocatedBytesForCurrentThread();
                sw.Restart();
                ShipClassCompiler.Compile(ship);
                bestC = Math.Min(bestC, sw.Elapsed.TotalSeconds);
                allocC = GC.GetAllocatedBytesForCurrentThread() - a0;
            }
            double p = (double?)pyTimes[c.Name] ?? double.NaN;
            totC += best;
            if (!double.IsNaN(p))
                totP += p;
            Console.WriteLine($"{c.Name,-24} {best,8:F3} s   python {p,8:F3} s   x{p / best,6:F1}" +
                              $"   {alloc / 1e6,6:F0} MB allocated   ShipClass {bestC * 1000,6:F1} ms {allocC / 1e6,5:F1} MB");
        }
        Console.WriteLine($"total {totC:F2} s, python {totP:F2} s (x{totP / totC:F1})");
        return 0;
    }

    /// <summary>The sim's settings (--settings FILE, else Content/Sim/settings.json); --no-smoke turns the smoke field off
    /// and --smoke on (docs/battle/smoke.md: on by default since 2026-10-21), for runs with it and without.</summary>
    static SimSettings Settings(Args a)
    {
        var s = SimSettings.Load(a.Get("settings") ?? Path.Combine(Root(a), "..", "Content", "Sim", "settings.json"));
        return SmokeSwitch(a) is bool on ? s with { Smoke = on } : s;
    }

    /// <summary>--smoke or --no-smoke, else the settings' own.</summary>
    static bool? SmokeSwitch(Args a) => a.Has("no-smoke") ? false : a.Has("smoke") ? true : null;

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, ShipClass> classes = new();

    /// <summary>A design compiled once by name or path (shipgen/designs, then Content/Scenarios/Designs).</summary>
    static ShipClass Class(Args a, string name) =>
        classes.GetOrAdd(name, n => ShipClassCompiler.Compile(ShipDesign.Build(LoadDesign(Resolve(a, n)))));

    static int DuelCmd(Args a)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string shooter = a.Positional.ElementAtOrDefault(0) ?? "super_dreadnought", target = a.Positional.ElementAtOrDefault(1) ?? shooter;
        var c = new FcCase
        {
            Shooter = Class(a, shooter), Target = Class(a, target), Battery = a.Int("battery", 0),
            Fit = Duel.ParseFit(a.Get("fit") ?? a.Get("level")), RangeM = D(a, "range", 16 * FcBench.Kyd), BearingDeg = D(a, "bearing", 90),
            CourseDeg = D(a, "course", 0), OwnKn = D(a, "speed", 25), TargetKn = D(a, "target-speed", 25),
            Own = Policy.Parse(a.Get("own-policy", "steady")!), Behaviour = Policy.Parse(a.Get("target-policy", "steady")!),
            VisibilityM = D(a, "visibility", 0) * 1000, Combat = D(a, "combat", double.NaN), Minutes = D(a, "minutes", 15),
            Start = a.Has("night") ? FcCase.Night : a.Get("at") is { } at ? WorldTime.FromUtc(DateTime.Parse(at, inv, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal)) : FcCase.Day,
            Experience = Experience.TryParse(a.Get("crew", "trained"), out double xp) ? xp : throw new ArgumentException("--crew: green, average, trained or elite, or 0 to 3"),
            WorkUp = D(a, "work-up", 1), Damage = a.Has("damage"), Discipline = a.Get("discipline"), Stupidity = a.Has("stupidity") ? D(a, "stupidity", 0) : null,
            WindFromDeg = a.Get("wind") is { } wf ? double.Parse(wf.Split(',')[0], inv) : double.NaN,
            WindKn = a.Get("wind") is { } wk ? double.Parse(wk.Split(',')[^1], inv) : double.NaN,
            SwellM = D(a, "swell", double.NaN),
            Speed = TierSpeed(a),
        };
        var settings = Settings(a);
        if (a.Get("errors") is { } errors)
            settings = settings with { GunneryErrors = GunneryErrorScale.Parse(errors) };
        return Duel.Run(c, settings, a.Int("runs", 20), a.Int("seed", 1), a.Has("trace"));
    }

    /// <summary>The asked speed <c>--tier fine|coarse</c> picks (docs/battle/coarse.md J0): 1x, or
    /// <see cref="CoarseParity.CoarseSpeed"/>.</summary>
    static double TierSpeed(Args a) => a.Get("tier", "fine") switch
    {
        "fine" => 1,
        "coarse" => CoarseParity.CoarseSpeed,
        var t => throw new ArgumentException($"no tier '{t}' (fine, coarse)"),
    };

    static int SimCmd(Args a)
    {
        var from = DateTime.ParseExact(a.Get("from", "1916-05-31T14:00")!, ["yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd"],
            null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal);
        double speed = double.Parse(a.Get("speed", "30000")!), seconds = double.Parse(a.Get("seconds", "3")!);
        var world = new World(WorldTime.FromUtc(from), (ulong)a.Int("seed", 1));
        using var host = new SimHost(world);
        host.Start();
        host.Send(Command.SetSpeed(speed));
        var sw = Stopwatch.StartNew();
        double last = 0, nextPrint = 0.5;
        long? alloc0 = null;
        while (sw.Elapsed.TotalSeconds < seconds)
        {
            Thread.Sleep(16);
            double now = sw.Elapsed.TotalSeconds;
            host.Elapse(now - last);
            last = now;
            var s = host.Latest();
            if (s.Error != null)
                return Fail(s.Error);
            if (now < nextPrint)
                continue;
            nextPrint += 0.5;
            alloc0 ??= s.SimAllocatedBytes;
            var (lat, lon) = Earth.LatLon(s.Sun);
            Console.WriteLine($"{s.Time}  asked {s.Speed,7:G5}x  achieved {s.AchievedSpeed,9:F0}x  " +
                              $"sun overhead {lat,6:F2}, {lon,7:F2}  sim thread +{s.SimAllocatedBytes - alloc0} B");
        }
        return 0;
    }

    static int GoldenCheck(Args a)
    {
        string root = Root(a);
        var cases = SelectCases(root, a.Positional);
        int show = a.Int("show", 3);
        var sw = Stopwatch.StartNew();
        var results = new (GoldenCase C, List<Difference>? D, string? Err)[cases.Count];
        Parallel.For(0, cases.Count, new ParallelOptions { MaxDegreeOfParallelism = a.Int("jobs", Environment.ProcessorCount / 2) },
            i =>
            {
                try
                {
                    results[i] = (cases[i], GoldenCases.Check(root, cases[i], Looks.Validate, show), null);
                }
                catch (Exception e)
                {
                    results[i] = (cases[i], null, $"{e.GetType().Name}: {e.Message}\n{e.StackTrace}");
                }
            });
        int ok = 0;
        foreach (var (c, d, err) in results)
        {
            if (err != null)
            {
                Console.WriteLine($"FAIL {c.Name}: {err.Split('\n').Take(6).Aggregate((x, y) => x + "\n     " + y)}");
                continue;
            }
            if (d!.Count == 0)
            {
                ok++;
                continue;
            }
            Console.WriteLine($"DIFF {c.Name}");
            foreach (var x in d)
                Console.WriteLine("     " + x.ToString().Replace("\n", "\n     "));
        }
        Console.WriteLine($"{ok} of {cases.Count} cases match ({sw.Elapsed.TotalSeconds:F1} s)");
        return ok == cases.Count ? 0 : 1;
    }

    static int GoldenUpdate(Args a)
    {
        string root = Root(a);
        var cases = SelectCases(root, a.Positional);
        var design = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(cases, new ParallelOptions { MaxDegreeOfParallelism = a.Int("jobs", Environment.ProcessorCount / 2) }, c =>
        {
            if (GoldenCases.Update(root, c, Looks.Validate))
                design.Add(c.Name);
        });
        var (svg, sprite) = RenderGolden.Update(root, cases);
        Console.WriteLine($"rewritten: {design.Count} design, {svg.Count} svg, {sprite.Count} sprite.json of {cases.Count} cases");
        foreach (var (kind, names) in new[] { ("design", design.Order(StringComparer.Ordinal).ToList()), ("svg", svg), ("sprite", sprite) })
            if (names.Count > 0)
                Console.WriteLine($"  {kind}: {string.Join(" ", names)}");
        return 0;
    }

    static int Draw(Args a)
    {
        string outDir = a.Get("out", "out_sprites")!;
        double scale = double.Parse(a.Get("scale", "10")!, System.Globalization.CultureInfo.InvariantCulture);
        int mips = a.Int("mips", 5);
        foreach (var path in a.Positional)
        {
            var design = LoadDesign(path);
            var sp = ShipSprites.Build(ShipDesign.Build(design), scale, mips);
            string dir = Path.Combine(outDir, design.Id!);
            Directory.CreateDirectory(Path.Combine(dir, "turrets"));
            JsonFile.Save(Path.Combine(dir, "sprite.json"), sp.Meta, RenderJson.Default.SpriteMeta, 2);
            File.WriteAllText(Path.Combine(dir, "hull.svg"), SvgWriter.Write(sp.Hull));
            File.WriteAllText(Path.Combine(dir, "height.svg"), SvgWriter.Write(sp.Height));
            foreach (var (tid, sc) in sp.Turrets)
                File.WriteAllText(Path.Combine(dir, "turrets", tid + ".svg"), SvgWriter.Write(sc));
            var size = sp.Meta.SizePx;
            Console.WriteLine($"drew {design.Id}: {size[0]}x{size[1]} px, {sp.Turrets.Count} turret types, " +
                              $"{sp.Clutter.Count} clutter items -> {dir}");
        }
        return 0;
    }

    /// <summary>Run a per-case check over the selected cases in parallel and print each failing case.</summary>
    static int Check(Args a, Func<string, GoldenCase, int, List<string>> check)
    {
        string root = Root(a);
        var cases = SelectCases(root, a.Positional);
        int show = a.Int("show", 3);
        var sw = Stopwatch.StartNew();
        var results = new (GoldenCase C, List<string>? D, string? Err)[cases.Count];
        Parallel.For(0, cases.Count, new ParallelOptions { MaxDegreeOfParallelism = a.Int("jobs", Environment.ProcessorCount / 2) },
            i =>
            {
                try
                {
                    results[i] = (cases[i], check(root, cases[i], show), null);
                }
                catch (Exception e)
                {
                    results[i] = (cases[i], null, $"{e.GetType().Name}: {e.Message}\n{e.StackTrace}");
                }
            });
        int ok = 0;
        foreach (var (c, d, err) in results)
        {
            if (err != null)
            {
                Console.WriteLine($"FAIL {c.Name}: {err.Split('\n').Take(8).Aggregate((x, y) => x + "\n     " + y)}");
                continue;
            }
            if (d!.Count == 0)
            {
                ok++;
                continue;
            }
            Console.WriteLine($"DIFF {c.Name}");
            foreach (var x in d)
                Console.WriteLine("     " + x.Replace("\n", "\n     "));
        }
        Console.WriteLine($"{ok} of {cases.Count} cases match ({sw.Elapsed.TotalSeconds:F1} s)");
        return ok == cases.Count ? 0 : 1;
    }

    static int BakeCmd(Args a)
    {
        string outDir = a.Get("out", "out_sprites")!;
        double scale = double.Parse(a.Get("scale", "10")!, System.Globalization.CultureInfo.InvariantCulture);
        int mips = a.Int("mips", 5);
        using var gpu = new GpuBaker();
        Console.WriteLine($"GPU: {gpu.Driver}, {gpu.Samples}");
        foreach (var path in a.Positional)
        {
            var design = LoadDesign(path);
            var sw = Stopwatch.StartNew();
            var sp = ShipSprites.Build(ShipDesign.Build(design), scale, mips);
            double tBuild = sw.Elapsed.TotalSeconds;
            var baked = ShipBake.Bake(sp, gpu);
            double tBake = sw.Elapsed.TotalSeconds - tBuild;
            string dir = Path.Combine(outDir, design.Id!);
            ShipBake.Save(sp, baked, dir);
            Console.WriteLine($"baked {design.Id}: {baked.Hull.Width}x{baked.Hull.Height} px, {sp.Turrets.Count} turret types " +
                              $"(build+draw {tBuild:F2} s, bake {tBake:F2} s, save {sw.Elapsed.TotalSeconds - tBuild - tBake:F2} s) -> {dir}");
        }
        return 0;
    }

    static int ProfileCmd(Args a)
    {
        string outDir = a.Get("out", "out_profiles")!;
        double scale = double.Parse(a.Get("scale", "10")!, System.Globalization.CultureInfo.InvariantCulture);
        string? navy = a.Get("navy"), era = a.Get("era");
        var look = navy != null || era != null ? new LookInput { Navy = navy, Era = era } : null;
        using var gpu = new GpuBaker();
        foreach (var path in a.Positional)
        {
            var design = LoadDesign(path);
            var sw = Stopwatch.StartNew();
            var p = ShipProfile.Build(ShipDesign.Build(design), scale, look);
            double tDraw = sw.Elapsed.TotalSeconds;
            var (full, sil) = ProfileBake.Bake(p, gpu);
            string dir = Path.Combine(outDir, design.Id!);
            ProfileBake.Save(dir, full, sil);
            File.WriteAllText(Path.Combine(dir, "profile.svg"), SvgWriter.Write(p.Full));
            File.WriteAllText(Path.Combine(dir, "silhouette.svg"), SvgWriter.Write(p.Silhouette));
            Console.WriteLine($"profiled {design.Id}: {full.Width}x{full.Height} px, silhouette {sil.Width}x{sil.Height} px " +
                              $"(build+draw {tDraw:F2} s, bake {sw.Elapsed.TotalSeconds - tDraw:F2} s) -> {dir}");
        }
        return 0;
    }

    static int PngCheck(Args a)
    {
        string root = Root(a);
        string? keep = a.Get("out");
        var cases = SelectCases(root, a.Positional)
            .Where(c => (string?)RenderGolden.State(root, "sprite", c.Name) == "ok")
            .Where(c => File.Exists(Path.Combine(root, "golden", "sprite", c.Name, "hull.png"))).ToList();   // cases since the port have no PNGs
        using var gpu = new GpuBaker();
        Console.WriteLine($"GPU: {gpu.Driver}, {gpu.Samples}; {cases.Count} designs");
        // build and draw in parallel, bake one at a time on the one device
        var sprites = new ShipSprites[cases.Count];
        Parallel.For(0, cases.Count, i => sprites[i] = RenderGolden.Draw(cases[i], outline: 1));   // Python's inks
        double worst = 1;
        var sw = Stopwatch.StartNew();
        Console.WriteLine($"{"case",-22} {"hull",7} {"height",7} {"turret",7} {"colour",7}");
        for (int i = 0; i < cases.Count; i++)
        {
            var c = cases[i];
            var b = ShipBake.Bake(sprites[i], gpu);
            if (keep != null)
                ShipBake.Save(sprites[i], b, Path.Combine(keep, c.Name));
            string gdir = Path.Combine(root, "golden", "sprite", c.Name);
            double hull = ShipBake.CoverageIoU(Png.Load(Path.Combine(gdir, "hull.png")), b.Hull);
            double height = ShipBake.CoverageIoU(Png.Load(Path.Combine(gdir, "height.png")), b.Height);
            double tur = b.Turrets.Count == 0 ? 1 : b.Turrets.Min(t => ShipBake.CoverageIoU(Png.Load(Path.Combine(gdir, "turrets", t.Key + ".png")), t.Value));
            double col = ShipBake.ColourDiff(Png.Load(Path.Combine(gdir, "hull.png")), b.Hull);
            double m = Math.Min(hull, Math.Min(height, tur));
            worst = Math.Min(worst, m);
            Console.WriteLine($"{c.Name,-22} {hull,7:F4} {height,7:F4} {tur,7:F4} {col,7:F2}{(m < 0.98 ? "  LOW" : "")}");
        }
        Console.WriteLine($"worst IoU {worst:F4} over {cases.Count} designs (bake {sw.Elapsed.TotalSeconds:F1} s)");
        return worst >= 0.98 ? 0 : 1;
    }

    /// <summary>The child of `fuzz`: build one mutant (IN.json) and write the outcome to OUT.txt, its first line the
    /// outcome and the rest the detail.</summary>
    static int FuzzOne(Args a)
    {
        var (outcome, detail) = Fuzz.Check(LoadRaw(a.Positional[0]), !a.Has("no-limits"));
        File.WriteAllText(a.Positional[1], outcome + "\n" + detail);
        return 0;
    }

    static int FuzzCmd(Args a)
    {
        int cases = a.Int("cases", 150), jobs = a.Int("jobs", Environment.ProcessorCount);
        int timeout = a.Int("timeout", 120);
        double memGb = double.Parse(a.Get("mem-gb", "3")!, System.Globalization.CultureInfo.InvariantCulture);
        double slowS = double.Parse(a.Get("slow", "30")!, System.Globalization.CultureInfo.InvariantCulture);
        bool limits = !a.Has("no-limits");
        string mode = a.Get("mode", "all")!, outDir = a.Get("out", "fuzz_out")!;
        var rng = new Random(a.Int("seed", 1));
        var bases = a.Positional.Select(p => (Path: p, D: LoadRaw(p))).ToList();
        if (bases.Count == 0)
            throw new ArgumentException("fuzz DESIGN.json...");
        var choices = Fuzz.CorpusChoices(bases.Select(b => b.D));
        var work = Directory.CreateTempSubdirectory("shipgen_fuzz_").FullName;
        var muts = Enumerable.Range(0, cases).Select(i =>
        {
            var (src, b) = bases[i % bases.Count];
            var (d, ch) = Fuzz.Mutate(b, rng, limits, choices, mode);
            return (Case: i, Src: src, D: d, Changes: ch);
        }).ToList();
        var counts = new System.Collections.Concurrent.ConcurrentDictionary<string, int>();
        var slow = new System.Collections.Concurrent.ConcurrentBag<(double S, int Case, string Src)>();
        int bad = 0;
        object print = new();
        string self = Environment.ProcessPath!;
        bool viaDotnet = Path.GetFileNameWithoutExtension(self).Equals("dotnet", StringComparison.OrdinalIgnoreCase);
        Parallel.ForEach(muts, new ParallelOptions { MaxDegreeOfParallelism = jobs }, m =>
        {
            string inPath = Path.Combine(work, $"{m.Case}.json"), resPath = Path.Combine(work, $"{m.Case}.txt");
            JsonFile.Save(inPath, m.D);
            var psi = new ProcessStartInfo(self) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
            if (viaDotnet)
                psi.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "shipgen.dll"));
            foreach (var x in new[] { "fuzz-one", inPath, resPath })
                psi.ArgumentList.Add(x);
            if (!limits)
                psi.ArgumentList.Add("--no-limits");
            var sw = Stopwatch.StartNew();
            using var p = Process.Start(psi)!;
            var err = p.StandardError.ReadToEndAsync();
            string outcome, detail;
            long cap = (long)(memGb * (1L << 30)), peak = 0;
            while (true)
            {
                if (p.WaitForExit(100))
                    break;
                try
                {
                    p.Refresh();
                    peak = Math.Max(peak, p.PeakWorkingSet64);
                }
                catch (InvalidOperationException)   // it exited just now
                {
                }
                if (peak > cap || sw.Elapsed.TotalSeconds > timeout)
                {
                    try { p.Kill(true); } catch (InvalidOperationException) { }
                    p.WaitForExit();
                    break;
                }
            }
            double dt = sw.Elapsed.TotalSeconds;
            if (File.Exists(resPath))
            {
                var t = File.ReadAllText(resPath);
                int nl = t.IndexOf('\n');
                (outcome, detail) = (t[..nl], t[(nl + 1)..]);
            }
            else if (dt > timeout)
                (outcome, detail) = ("hang", $"no result after {timeout} s");
            else if (peak > cap)
                (outcome, detail) = ("memory", $"over {memGb} GB");
            else
                (outcome, detail) = ("crash", $"exit {p.ExitCode}: {err.Result}");
            counts.AddOrUpdate(outcome, 1, (_, n) => n + 1);
            bool fail = outcome is "crash" or "memory" or "hang";
            if (!fail && dt > slowS)
            {
                slow.Add((dt, m.Case, m.Src));
                detail = $"{dt:F0} s ({outcome})";
                outcome = "slow";
            }
            if (fail || outcome == "slow")
            {
                Directory.CreateDirectory(outDir);
                string stem = Path.Combine(outDir, $"{(string?)m.D["id"]}_{m.Case}");
                JsonFile.Save(stem + ".json", m.D);
                File.WriteAllText(stem + ".txt", $"{m.Src}, changed: {string.Join("; ", m.Changes)}\n\n{outcome}: {detail}\n");
            }
            if (fail)
            {
                Interlocked.Increment(ref bad);
                lock (print)
                    Console.WriteLine($"{outcome.ToUpperInvariant(),7} {(string?)m.D["id"]}_{m.Case}.json  ({string.Join("; ", m.Changes)})\n" +
                                      $"        {detail.Split('\n')[0]}");
            }
        });
        Directory.Delete(work, true);
        Console.WriteLine("outcomes: " + string.Join(", ", counts.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key} {kv.Value}")));
        foreach (var (sec, c, src) in slow.OrderByDescending(x => x.S).Take(10))
            Console.WriteLine($"   slow: case {c} ({src}) {sec:F0} s");
        return bad > 0 ? 1 : 0;
    }

    static int VerifyCmd(Args a)
    {
        double worst = 1;
        foreach (var dir in a.Positional)
        {
            var r = Verify.Check(dir);
            Console.WriteLine(r.Text);
            worst = Math.Min(worst, r.Worst);
        }
        Console.WriteLine(worst > 0.85 ? "\nALL OK" : "\nSOME MISMATCH");
        return worst > 0.85 ? 0 : 1;
    }

    static readonly string[] MonoDefault =
    [
        "bismarck", "yamato", "dreadnought", "kongo", "heavy_cruiser", "light_cruiser", "destroyer", "fubuki", "nelson",
        "dunkerque", "armoured_cruiser", "mikasa", "fleet_carrier", "pt_boat", "tanker",
    ];

    static int MonoCheck(Args a)
    {
        string root = Root(a);
        int steps = a.Int("steps", 4), show = a.Int("show", 30);
        var names = a.Positional.Count > 0 ? a.Positional : [.. MonoDefault];
        var designs = names.Select(n => (Name: Path.GetFileNameWithoutExtension(n),
            Design: LoadDesign(File.Exists(n) ? n : Path.Combine(root, "designs", n + ".json")))).ToList();
        var work = designs.SelectMany(d => Levers.Trim(d.Design).Select(t => (d.Name, d.Design, t.Lever))).ToList();
        var sweeps = new List<Monotone.Sweep>?[work.Count];
        var sw = Stopwatch.StartNew();
        Parallel.For(0, work.Count, new ParallelOptions { MaxDegreeOfParallelism = a.Int("jobs", Environment.ProcessorCount) },
            i => sweeps[i] = Monotone.Check(work[i].Name, work[i].Design, steps, [work[i].Lever]));
        var all = sweeps.SelectMany(s => s!).ToList();
        int builds = all.Sum(s => s.Steps.Count), nRev = all.Sum(s => s.Reversals.Count), nLump = all.Sum(s => s.Lumps.Count);
        // one line per finding: the step, how far it went against the usual step, and what the hull did
        var found = new List<(double Size, string Line)>();
        foreach (var s in all)
        {
            var abs = Enumerable.Range(1, s.Steps.Count - 1).Select(i => Math.Abs(s.Steps[i].StdT - s.Steps[i - 1].StdT)).Order().ToList();
            double median = Math.Max(1, abs[abs.Count / 2]);
            foreach (int i in s.Reversals.Union(s.Lumps).Order())
            {
                var (p, q) = (s.Steps[i - 1], s.Steps[i]);
                long dt = q.StdT - p.StdT;
                found.Add((Math.Abs(dt) / (double)p.StdT, $"{s.Design,-16} {s.Lever,-13} {p.Value,7}->{q.Value,-7} {dt,+7} t " +
                    $"({100.0 * dt / p.StdT,+5:F1}%, {dt / median,+5:F1} x the usual {median:F0} t)  L {q.LengthM - p.LengthM,+6:F2}  " +
                    $"B {q.BeamM - p.BeamM,+5:F2}  {(s.Reversals.Contains(i) ? "reversal" : "lump")}"));
            }
        }
        foreach (var (_, line) in found.OrderByDescending(f => f.Size).Take(show))
            Console.WriteLine(line);
        foreach (var g in all.GroupBy(s => s.Lever))
            Console.WriteLine($"{g.Key,-14} {g.Sum(s => s.Reversals.Count),3} reversals {g.Sum(s => s.Lumps.Count),3} lumps");
        Console.WriteLine($"{nRev} reversals, {nLump} lumps over {all.Count} sweeps ({builds} builds, {sw.Elapsed.TotalSeconds:F0} s)");
        return nRev + nLump > 0 ? 1 : 0;
    }

    static int ShellTestCmd(Args a)
    {
        int shells = a.Int("shells", 200000), seed = a.Int("seed", 1), show = a.Int("show", 15), leaky = 0;
        foreach (var p in a.Positional)
        {
            var design = LoadDesign(p);
            if (ShipDesign.Validate(design, !a.Has("no-limits")) is { Count: > 0 } errs)
            {
                Console.WriteLine($"{p}: invalid input:\n  " + string.Join("\n  ", errs));
                continue;
            }
            var sw = Stopwatch.StartNew();
            var cls = ShipClassCompiler.Compile(ShipDesign.Build(design));
            if (a.Int("path", 0) is > 0 and int paths)
            {
                // the first shots' paths, drawn as the run draws them
                var st = new ShellTest(cls, a.Has("gratings"), Underwater(a));
                var path = new HitPath();
                var stream = RandomStream.FromSeed((ulong)seed);
                for (int k = 0; k < paths && st.CitadelCells.Length > 0; k++)
                {
                    var shot = st.Draw(stream.Derive((ulong)k));
                    var o = st.Trace(shot, out var lk, path);
                    Console.WriteLine($"{design.Id ?? p} shot {k}: bearing {shot.BearingDeg:F1}°, fall {shot.FallDeg:F1}° into {cls.CellId(shot.Cell)}: {o}" +
                                      (o == ShellTest.Outcome.Leak ? $" ({st.CauseText(lk)})" : ""));
                    Console.Write(path.Text(cls));
                }
                continue;
            }
            var outcomes = a.Get("dump") is null ? null : new ShellTest.Outcome[shells];
            var r = ShellTest.Run(cls, shells, (ulong)seed, a.Has("gratings"), outcomes, Underwater(a));
            Console.Write(ShellTest.Text(design.Id ?? p, r, show));
            if (outcomes != null)
                DumpShots(a.Get("dump")!, design.Id ?? Path.GetFileNameWithoutExtension(p), outcomes, r);
            Console.WriteLine($"  ({sw.Elapsed.TotalSeconds:F1} s)");
            leaky += r.Leaks.Count > 0 ? 1 : 0;
        }
        Console.WriteLine(leaky == 0 ? "\nNO LEAKS" : $"\n{leaky} DESIGN(S) LEAK");
        return leaky == 0 ? 0 : 1;
    }

    static double Underwater(Args a) => double.Parse(a.Get("underwater", "0")!, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>shell-test --dump DIR: every shot's outcome, and a leak's cause and faces, one line a shot, in
    /// DIR/ID.txt: the record a new version of the tracer is compared against shot by shot.</summary>
    static void DumpShots(string dir, string id, ShellTest.Outcome[] outcomes, ShellTest.Result r)
    {
        Directory.CreateDirectory(dir);
        var leaks = r.Leaks.ToDictionary(l => l.Shot);
        using var w = new StreamWriter(Path.Combine(dir, id + ".txt"));
        for (int k = 0; k < outcomes.Length; k++)
            w.WriteLine(leaks.TryGetValue(k, out var l) ? $"{k} {outcomes[k]} {l.Cause} | {l.HoleFace} | {l.EntryFace}" : $"{k} {outcomes[k]}");
    }
}
