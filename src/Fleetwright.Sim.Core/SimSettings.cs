using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Fleetwright.Sim.Core;

/// <summary>Every tuning number of the sim, in one place (docs/world/architecture.md, "No magic values"). Immutable:
/// a world is made with one and keeps it, and a replay records it, since settings change results. The game reads them
/// from data (<c>Content/Sim/settings.json</c>, <see cref="Load"/>); the defaults here fill any key the file leaves
/// out, and are what a world gets when it's given none (low-level tests).</summary>
public sealed record SimSettings
{
    public static readonly SimSettings Default = new();

    /// <summary>The fastest the clock may be asked to run, game seconds per real second.</summary>
    public double MaxSpeed { get; init; } = 1_000_000;

    /// <summary>The slowest, above zero (zero is a pause).</summary>
    public double MinSpeed { get; init; } = 0.1;

    /// <summary>How far ahead of the clock the target may run, in real seconds at the asked speed. A sim slower than
    /// asked drops its achieved speed instead of building a backlog to catch up on later.</summary>
    public double MaxLagRealSeconds { get; init; } = 0.25;

    /// <summary>How often the sim thread publishes a snapshot while it's behind, wall milliseconds.</summary>
    public double PublishIntervalMs { get; init; } = 8;

    /// <summary>Events the sim thread runs between looks at the wall clock and the stop flag.</summary>
    public int EventsPerSlice { get; init; } = 4096;

    /// <summary>Room made up front, so play doesn't grow it: the event queue, the command queue and the command log.</summary>
    public int EventCapacity { get; init; } = 16_384;
    public int CommandCapacity { get; init; } = 256;
    public int CommandLogCapacity { get; init; } = 16_384;

    // ------------------------------------------------------------------ ships at sea (docs/battle/plan.md step 2.2)

    /// <summary>The ships' fixed tick, ms: every ship's pose moves on it, on a grid of world time.</summary>
    public int ShipTickMs { get; init; } = 50;

    /// <summary>Room made up front: ships, and waypoints per ship's route.</summary>
    public int ShipCapacity { get; init; } = 64;
    public int RouteCapacity { get; init; } = 32;

    /// <summary>Of the shaft power, what pushes the ship (the quasi-propulsive coefficient): thrust = η·P/U.</summary>
    public double PropulsiveEfficiency { get; init; } = 0.6;

    /// <summary>Thrust per watt at a standstill, N/W, which caps η·P/U at low speed (0.1 N/W is ~7.6 kgf per shp).</summary>
    public double BollardThrustPerWatt { get; init; } = 0.1;

    /// <summary>The water moved with the hull going ahead, as a fraction of its displacement.</summary>
    public double AddedMassFraction { get; init; } = 0.07;

    /// <summary>The power a plant makes astern, as a fraction of its ahead power.</summary>
    public double AsternPowerFraction { get; init; } = 0.5;

    /// <summary>The steady turning radius at hard over, as a fraction of the tactical diameter
    /// (research/simulation/fire-control-research/manoeuvring.md §3: 0.43-0.47).</summary>
    public double SteadyRadiusOverTd { get; init; } = 0.45;

    /// <summary>Nomoto's dimensionless time constant T' = T·U/L (manoeuvring.md §3: 1.0-1.5 for warships), and the
    /// factor a single rudder puts on it.</summary>
    public double NomotoTPrime { get; init; } = 1.25;
    public double SingleRudderTFactor { get; init; } = 1.1;

    /// <summary>The speed below which T stops growing, m/s: a ship barely moving still answers its helm slowly, not
    /// never.</summary>
    public double NomotoMinSpeedMs { get; init; } = 1;

    /// <summary>The fraction of speed lost in a steady hard-over turn at the same shaft power (manoeuvring.md §3: 0.25
    /// liners and old battleships, 0.35 battleships, 0.40 destroyers), by length over beam: the first at L/B 7 or
    /// less, the second at 10 or more, linear between.</summary>
    public double TurnSpeedLossBeamy { get; init; } = 0.3;
    public double TurnSpeedLossSlender { get; init; } = 0.4;

    /// <summary>The rudder a helmsman uses for an ordinary change of course, degrees (manoeuvring.md §4: 10-15°).</summary>
    public double StandardRudderDeg { get; init; } = 15;

    /// <summary>The helmsman: rudder degrees per degree of heading error ahead, and how far ahead he looks, as a
    /// multiple of the ship's Nomoto T (he meets the swing before it carries him past).</summary>
    public double HelmGain { get; init; } = 1.5;
    public double HelmLeadOverT { get; init; } = 1.2;

    /// <summary>Within this latitude of either pole a held course means steering straight: a compass course spirals
    /// into the pole and can't be held there, so the helmsman takes his course from the heading, and rails run on the
    /// great circle. Leaving, the ship holds the heading it leaves with.</summary>
    public double PolarCapDeg { get; init; } = 89;

    /// <summary>A route's last waypoint counts as reached inside this, metres.</summary>
    public double ArrivalRadiusM { get; init; } = 300;

    // ------------------------------------------------------------------ ships and the land (docs/world/terrain-plan.md)

    /// <summary>The minimum: how close to the coast a ship's side may come, metres, beyond half its beam. The backstop
    /// holds it; nothing comes closer.</summary>
    public double CoastMinClearanceM { get; init; } = 30;

    /// <summary>The standoff, where a sliding ship keeps: the minimum plus this many of its lengths, within the bounds,
    /// metres (close, as in Rule the Waves: ~100 m for a torpedo boat, ~300 m for a battleship).</summary>
    public double CoastStandoffLengths { get; init; } = 1.5;
    public double CoastStandoffMinM { get; init; } = 80;
    public double CoastStandoffMaxM { get; init; } = 400;

    /// <summary>The feeler's look-ahead: the ship's turning radius at its course rudder plus this many seconds of its
    /// speed (its answer to the helm, the Nomoto lag, inside it).</summary>
    public double SlideLookaheadS { get; init; } = 30;

    /// <summary>Released only once the wanted course is clear this many look-aheads on, so it doesn't dither.</summary>
    public double SlideReleaseFactor { get; init; } = 1.5;

    /// <summary>A sliding ship is let go only with the wanted course within this many degrees of its heading (and
    /// clear): a longer turn back to it would sweep through the coast beside it, so it follows the coast until the
    /// coast turns toward its course.</summary>
    public double SlideReleaseDeg { get; init; } = 60;

    /// <summary>A wanted course within this many degrees of square to the coast slides to starboard of it, whichever way
    /// is a little nearer: so a small difference in where a ship meets the coast doesn't send it the other way.</summary>
    public double SlideSquareDeg { get; init; } = 15;

    /// <summary>Along the coast, the most a sliding ship turns off its line toward the sea (or back toward the
    /// standoff), degrees: all of it at the coast itself, none at the standoff.</summary>
    public double SlideCorrectionDeg { get; init; } = 30;

    /// <summary>Sliding with the coast a turning radius ahead nearer than this many standoffs, the helmsman may put
    /// the rudder hard over: the coast closes in tighter than his ordinary rudder turns.</summary>
    public double SlideHardOverStandoffs { get; init; } = 0.75;

    /// <summary>Sliding, a corner ahead (where its heading would come inside its standoff) nearer than this many of
    /// its ordinary turning radii: hard over too.</summary>
    public double SlideHardOverRadii { get; init; } = 1.5;

    /// <summary>Hard over for the land, the helmsman holds it, not easing it as the swing builds, while he's more than
    /// this many degrees off the slide's course.</summary>
    public double SlideHardOverErrDeg { get; init; } = 20;

    /// <summary>The feeler counts land only where the wanted course comes this much closer than the ship already is,
    /// metres, inside its standoff: a ship that isn't heading for the coast is left alone.</summary>
    public double SlideToleranceM { get; init; } = 10;

    /// <summary>A new course this far from the last, degrees, forgets which way along the coast a ship slides.</summary>
    public double SlideResetDeg { get; init; } = 30;

    /// <summary>Slower than this, m/s, the feeler is off (a ship stopped or going astern has only the backstop).</summary>
    public double SlideMinSpeedMs { get; init; } = 0.5;

    /// <summary>How far the backstop, a spawn or a waypoint looks for the sea from a point on land, metres.</summary>
    public double CoastSearchM { get; init; } = 100_000;

    // ------------------------------------------------------------------ the rails clock tier (docs/battle/plan.md 2.5)

    /// <summary>Ships steaming steady go on rails (false: everything stays on the fine tick, for comparing).</summary>
    public bool RailsEnabled { get; init; } = true;

    /// <summary>How often the fine tick looks for ships to put on rails, ms (a multiple of the tick).</summary>
    public int RailsCheckMs { get; init; } = 5000;

    /// <summary>Steady enough for rails: the swing, the rudder, the heading off the course (or a group's ships off their
    /// guide's), the speed off what the engines give (or off the guide's).</summary>
    public double RailsMaxYawRateDegS { get; init; } = 0.02;
    public double RailsMaxRudderDeg { get; init; } = 0.5;
    public double RailsMaxCourseErrDeg { get; init; } = 0.5;
    public double RailsMaxSpeedErrKn { get; init; } = 0.1;

    /// <summary>A group's other ships go on rails with their guide within this of its speed (their captains keep station
    /// with a deadband; a ship still closing up runs faster).</summary>
    public double RailsGroupSpeedErrKn { get; init; } = 0.5;

    /// <summary>A group's ships go on rails with their guide within this of its heading, degrees: more than the captains'
    /// course deadband (<see cref="CaptainCourseDeadbandDeg"/>), which a ship in station may sit off by. On rails they
    /// take the guide's heading.</summary>
    public double RailsGroupHeadingDeg { get; init; } = 2;

    /// <summary>A group's ships go on rails only within this of their stations, m: rails hold their offsets as they are.</summary>
    public double RailsGroupStationM { get; init; } = 50;

    /// <summary>Rails and the land (docs/world/terrain-plan.md S2): a unit's track on rails is traced this far ahead
    /// for land when its rails are laid or anchored again (and again when it's steamed that far), metres.</summary>
    public double RailsLandHorizonM { get; init; } = 500_000;

    /// <summary>A unit on rails comes off this far, metres, plus its guide's look-ahead, short of where its track
    /// comes within its standoff (and its widest station abeam) of the coast, so the fine tick's slide takes over.</summary>
    public double RailsLandMarginM { get; init; } = 2_000;

    /// <summary>A unit goes on rails only with its track clear of land for this many of those distances: never for a
    /// few minutes' steaming before it would come off again.</summary>
    public double RailsLandOnFactor { get; init; } = 2;

    /// <summary>Sliding on rails (S3, at <see cref="RailsSnapMinSpeed"/> and up): the slide's course is taken again at
    /// least this often along a coast, metres, and sooner where its leg would come near the minimum (half the way
    /// there, but never less than the least step).</summary>
    public double SlideRailsStepM { get; init; } = 2_000;
    public double SlideRailsMinStepM { get; init; } = 20;

    /// <summary>At this asked speed and above, a unit is placed on rails from its orders and an order to a ship or group
    /// on rails (a course, a speed, a route) is carried out at once on rails: the turn and the change of speed are
    /// instantaneous and a group's ships jump to their stations on the new heading. Below it the order takes them off
    /// rails and the turn plays out (coarse or fine, by the speed), and a unit goes on rails only once it's steady. The
    /// user's rule (2026-10-13): a manoeuvre that takes about a rendered frame or less may be taken as done at once; at
    /// 10,000× a frame is ~2.8 game minutes, about a standard turn. The speed is world state, so this is
    /// deterministic, and nothing here reads the map (the zoom's rule went in docs/battle/plan.md step 2.8e).</summary>
    public double RailsSnapMinSpeed { get; init; } = 10_000;

    /// <summary>A rendered frame, real seconds, for the user's rule above: a unit is placed on rails and its orders
    /// snap only where its own manoeuvre takes about this long or less at the asked speed. A ship's turn is
    /// <see cref="RailsSnapMinSpeed"/>'s; a line ahead's turn in succession (its last ship in the guide's wake reaching
    /// where the guide turned) is longer, so a long column snaps only at higher speeds (ShipSystem.Tiers.cs). A constant,
    /// not the display's: the sim never reads the display.</summary>
    public double RailsFrameS { get; init; } = 1.0 / 60;

    /// <summary>At this asked speed and above, every ship that isn't on rails is in the coarse clock tier: kinematic
    /// motion (constant acceleration, turns as arcs of the turning circle), decided for every
    /// <see cref="CoarseStepMs"/>; below it they're on the fine tick (docs/world/architecture.md "The speed picks the
    /// tier"). Just over 240× (the user, 2026-10-14; 240× 2026-10-13): 240× itself stays fine, the clock's fastest fine
    /// notch; a coarse frame is 4 game seconds or more, so the rudder and the swing left out aren't seen.
    /// The asked speed, never the achieved one: it's world state, so this is deterministic.</summary>
    public double CoarseMinSpeed { get; init; } = 241;

    /// <summary>The coarse step, ms (a multiple of <see cref="RailsCheckMs"/>): how often coarse ships' captains and
    /// admirals decide, and contacts, encounters, the rails check and sighting are looked at. Coarse motion is exact
    /// between steps, so the step doesn't change where ships go, only when they decide.</summary>
    public int CoarseStepMs { get; init; } = 60_000;

    /// <summary>How many of a coarse guide's past segments it keeps, so its group's ships ride its track (a column turns
    /// where its guide turned): enough to reach back down a long line through a few turns. Past the oldest the track
    /// runs straight back.</summary>
    public int CoarseTrackSegments { get; init; } = 16;

    /// <summary>A coarse ship's captain keeping station steers for where it will be this many coarse steps on, at the
    /// speed that gets him there: two, so a change of speed taking longer than a step isn't overshot (a column spawned
    /// 400 m out of station closes without passing it).</summary>
    public double CoarseRendezvousSteps { get; init; } = 2;

    /// <summary>A coarse ship within this of its course, degrees, takes it at once rather than turning for it (what's
    /// left at a turn's end: the meridians converging along the arc).</summary>
    public double CoarseSnapDeg { get; init; } = 0.01;

    /// <summary>The fine model's sea trials that give each class its coarse accelerations: their step, s, and the
    /// longest a trial runs, s (Handling).</summary>
    public double CoarseCalibrationStepS { get; init; } = 1;
    public double CoarseCalibrationMaxS { get; init; } = 7200;

    // ------------------------------------------------------------------ contacts (docs/battle/plan.md 2.5, ahead of 3.1)

    /// <summary>The least encounter range, metres. Opposing ships within the encounter range of each other are in the fine
    /// tier, and ships on rails come off at the moment it's crossed; the range is the sight reach of the ships at sea (the
    /// tallest eye's and silhouette's horizons, docs/battle/fire-control.md F4d: Sim's SightReach), so the fine tier owns
    /// everything that could be seen, and never under this. It was a fixed 50 km.</summary>
    public double EncounterRangeMinM { get; init; } = 0;

    /// <summary>Ships go back on rails only this much further apart than the encounter range, metres, so a pair
    /// steaming along its edge doesn't flicker between the tiers.</summary>
    public double EncounterMarginM { get; init; } = 10_000;

    /// <summary>An encounter closes once its sides have been further apart than the range and margin for this long, ms
    /// (docs/battle/plan.md step 3.1b): its ships are held in the fine tier until then.</summary>
    public int EncounterCloseMs { get; init; } = 600_000;

    /// <summary>A scenario with no <c>"until"</c> of its own ends this long after its start, ms (docs/battle/command.md
    /// "The end").</summary>
    public long PlayLimitMs { get; init; } = 24 * 3_600_000L;

    /// <summary>A scenario whose sides have met ends once no encounter has been open for this long, ms: a stalemate, or
    /// sides that have gone their ways (docs/battle/command.md "The end").</summary>
    public long QuietEndMs { get; init; } = 2 * 3_600_000L;

    /// <summary>How often every pair of opposing rails is solved afresh, ms: the horizon a solve looks ahead to. A
    /// ship's rails changing (a waypoint, an order) solves it again at once.</summary>
    public int ContactScanMs { get; init; } = 3_600_000;

    /// <summary>The most steps one solve of a pair takes before it looks again later from where it got to.</summary>
    public int ContactTraceSteps { get; init; } = 64;

    // ------------------------------------------------------------------ weather (docs/battle/plan.md step 3.2b)

    /// <summary>The visibility of a world whose scenario gives none, metres: a clear day at sea.</summary>
    public double DefaultVisibilityM { get; init; } = 40_000;

    /// <summary>The wind of a world whose scenario gives none: the way it blows from (degrees) and its speed (m/s). A
    /// moderate breeze, Beaufort 4, so the sea (docs/visuals/sea.md) isn't glassy.</summary>
    public double DefaultWindFromDeg { get; init; } = 250;

    public double DefaultWindMs { get; init; } = 7.9;

    // ------------------------------------------------------------------ sighting (docs/battle/plan.md step 3.2c)

    /// <summary>The refraction factor on the Earth's radius for sight lines (the standard 7/6: d = 3.86 √h km).</summary>
    public double SightRefraction { get; init; } = 7.0 / 6.0;

    /// <summary>A grey warship's inherent contrast against the horizon sky by day (0 none, 1 black on white).</summary>
    public double SightContrastDay { get; init; } = 0.35;

    /// <summary>Its contrast silhouetted against the bright horizon toward a low sun.</summary>
    public double SightContrastSilhouette { get; init; } = 0.8;

    /// <summary>The contrast a searching eye needs to pick out a large object (Koschmieder's 0.02 is for one looked at
    /// where it's known to be; searching for it asks a few times more).</summary>
    public double SightThresholdContrast { get; init; } = 0.05;

    /// <summary>The threshold contrast rises as an object's solid angle (as magnified) shrinks: Cₜ = C∞ (1 + √(Ω꜀ / Ω))
    /// (between Riccò's law for the smallest and none for the largest), sr. About (14 mrad)².</summary>
    public double SightCriticalSolidAngle { get; init; } = 2e-4;

    /// <summary>What a visibility means (the logs' sense, not the meteorologist's): a ship showing this much side on,
    /// m², is made out by a lookout's binoculars at exactly the visibility; the haze's extinction follows from it. About a
    /// capital ship's side (Lion's 2,965 m²): re-fitted in fire-control.md F4d on the ships' real tops, where 1,000 m² had
    /// Lion first sight Derfflinger at a median 30 km in Jutland's 25 km against the record's ~24.</summary>
    public double SightReferenceAreaM2 { get; init; } = 3000;

    /// <summary>The detection rate, per second, once an object is plainly visible (<see cref="SightFullMargin"/> times its
    /// threshold): a lookout's sweep comes round to it in this.</summary>
    public double SightRatePerS { get; init; } = 1.0 / 30;

    /// <summary>The margin over the threshold contrast at which the rate is full; between 1 and this it rises with the
    /// margin's logarithm.</summary>
    public double SightFullMargin { get; init; } = 3;

    /// <summary>The dark (docs/battle/night.md Q1, Q1b): the eye's threshold rises as the light it sees falls (L, the
    /// horizon sky's luminance through the eye's glass, cd/m²) by Blackwell's measured shape (Crumey 2014's fits to
    /// Blackwell 1946, as ratios over their values at <see cref="SightWeberCdM2"/>, exactly none brighter): the large
    /// object's threshold contrast C∞ (×13 at 10⁻³ cd/m²) and Riccò's summation area (×28 there: small and distant things
    /// fade first). The searching eye's field factor over the laboratory's (the day's C∞ of 0.05 is 18.4 times Blackwell's)
    /// eases below <see cref="SightDarkFieldCdM2"/> as the <see cref="SightDarkFieldPower"/> power of L over it: the
    /// research's fit to the record's night ranges (night-fighting.md §7.4 [INFERRED]: a destroyer made out at about 0.4 km
    /// on a black overcast night, 0.8 moonless and clear, a battleship at 1.2 km across the sky from Jutland's midnight
    /// twilight and 3.4 toward it).</summary>
    public double SightDarkFieldCdM2 { get; init; } = 1.8e-3;
    public double SightDarkFieldPower { get; init; } = 0.25;
    public double SightWeberCdM2 { get; init; } = 30;

    /// <summary>A ship's contrast against the horizon sky when no sun lights her sides (after sunset, in twilight, under an
    /// overcast, at night: lit by the sky alone, her upper works stand dark against it; a hull of reflectance 0.1-0.2 lit
    /// only by the sky, night-fighting.md §7.4 [EST]), under a sky of
    /// <see cref="SightContrastNightCdM2"/> or less; the day's <see cref="SightContrastDay"/> under
    /// <see cref="SightContrastDayCdM2"/> or more, between on the luminance's log (a clear sky's at sunset and with the sun
    /// 5° up).</summary>
    public double SightContrastNight { get; init; } = 0.9;
    public double SightContrastNightCdM2 { get; init; } = 150;
    public double SightContrastDayCdM2 { get; init; } = 2000;

    /// <summary>A bow wave shows (docs/battle/night.md Q1): white water at her stem, its height
    /// <see cref="SightBowWaveHeight"/> of her speed's head (v² / 2g) and its length <see cref="SightBowWaveLength"/> of
    /// hers along her side, at a contrast of <see cref="SightFoamContrast"/> against her dark hull and the sea [EST: the
    /// research's numbers to come]. Seen side on, and both sheets bow on; not from astern.</summary>
    public double SightBowWaveHeight { get; init; } = 0.3;
    public double SightBowWaveLength { get; init; } = 0.15;
    public double SightFoamContrast { get; init; } = 1.0;

    /// <summary>Lights (docs/battle/night.md Q2). A ship lit by a light near her shines back at this albedo (grey paint)
    /// [EST]. A light seen alone (a salvo's flash, a funnel's glow) gives a contact on its bearing, its range's 1-sigma
    /// this share of the range (no rangefinder takes a flash; the flash to the report's sound is the best of it) [EST],
    /// its speed unknown (1-sigma, m/s). Her own salvo leaves her eyes adapted as to <see cref="SightDazzleCdM2PerCd"/>
    /// cd/m² a candela of its light, fading over <see cref="SightDazzleS"/> s [a 15" turret's ~2.5·10⁷ cd as deep twilight's
    /// sky (EST); its fading by the flash-blindness record, night-fighting.md §7.3: 2-7 s back to a lit target, 15-30 s to
    /// a silhouette near the threshold (docs/battle/night.md Q5b)]. A ship forcing her fires shows a glow and flare at her
    /// funnel tops, coal or oil (Q5b: the oil-fired boats of the Dover Strait fought by each other's funnel flare),
    /// <see cref="SightFunnelGlowCd"/> a funnel at her rated power, growing as the smoke's forcing does [EST]. A ship not
    /// darkened, her deck, anchor and side lights and open scuttles showing (docs/battle/night.md Q13: Port Arthur's roads,
    /// 1904), is a lamp all round of <see cref="SightShownLightsCd"/> [EST: a few hundred candela, a 6 nm masthead light's
    /// 94 cd and her deck lights and scuttles beside it], and her decks and upperworks lit all round by them at
    /// <see cref="SightShownLightsLux"/>, made out as a lit ship is [EST].</summary>
    public double SightHullAlbedo { get; init; } = 0.3;
    public double SightLightRangeShare { get; init; } = 0.3;
    public double SightLightSpeedSigmaMs { get; init; } = 8;

    /// <summary>A ship seen only by her lights (docs/battle/night.md Q14: a searchlight, a salvo's flash, a funnel's glow)
    /// is aimed at for this long after they were last seen, s: the bearing taken on them, the track where the picture has
    /// her [EST: a torpedo officer firing on the bearing of the last flash; a quick-firer flashes every few seconds, a big
    /// gun every half minute or so].</summary>
    public double LightAimS { get; init; } = 30;
    public double SightDazzleCdM2PerCd { get; init; } = 1.2e-9;
    public double SightDazzleS { get; init; } = 2.5;
    public double SightFunnelGlowCd { get; init; } = 10;
    public double SightShownLightsCd { get; init; } = 300;
    public double SightShownLightsLux { get; init; } = 0.2;

    /// <summary>Searchlights in the fight (docs/battle/night.md Q4) [EST, every number until the research]. Ordered to burn,
    /// the arc is struck and steady behind its shutter in <see cref="SearchlightStrikeS"/> s (from cold: the USN's arcs
    /// burned 20 min behind closed shutters, night-fighting.md §1.3); ordered on a bearing from there, it's trained in
    /// <see cref="SearchlightTrainS"/> s and its iris opened in <see cref="SearchlightExposeS"/> s ("rapid", Q3b), the
    /// training already done on a ship it was made ready on. Held on a ship, its beam wanders off her by
    /// <see cref="SearchlightPointingDeg"/> (1-sigma; by its control: local, remote, director); searching, it sweeps its
    /// arc at <see cref="SearchlightSweepDegS"/>, about a beam's width a look. The lamp shows outside its beam by
    /// <see cref="SearchlightStrayShare"/> of its peak (the front glass, forward of it only). Its beam is seen from the side
    /// as the light its first <see cref="SearchlightColumnM"/> scatter (through the haze, and at least
    /// <see cref="SearchlightClearAirPerM"/>: clear air's own, Rayleigh's at 550 nm), and its own light scattered back
    /// (<see cref="SearchlightBackscatter"/>: the haze's phase function at 180° over an even one's) veils the beam to the
    /// eyes beside it. A beam in an eye veils what's near it by Stiles and Holladay, <see cref="SearchlightGlareK"/> E/θ²
    /// cd/m² (E lux at the eye, θ degrees off the lamp, at least <see cref="SearchlightGlareMinDeg"/>). A ship lights a
    /// target with <see cref="SearchlightsOnOne"/> of her lights that bear.</summary>
    public double SearchlightStrikeS { get; init; } = 10;
    public double SearchlightTrainS { get; init; } = 3;
    public double SearchlightExposeS { get; init; } = 1;
    public double[] SearchlightPointingDeg { get; init; } = [0.5, 0.35, 0.15];
    public double SearchlightSweepDegS { get; init; } = 1.5;
    public double SearchlightStrayShare { get; init; } = 1e-5;
    public double SearchlightColumnM { get; init; } = 2000;
    public double SearchlightClearAirPerM { get; init; } = 1.2e-5;
    public double SearchlightBackscatter { get; init; } = 0.3;
    public double SearchlightGlareK { get; init; } = 10;
    public double SearchlightGlareMinDeg { get; init; } = 1;
    public int SearchlightsOnOne { get; init; } = 2;

    /// <summary>A captain lights a contact (docs/battle/night.md Q4, to fire) within this share of his lights' reach
    /// (<c>SearchlightModel.ReachM</c>: where the operator makes out the reference ship by them), and douses past
    /// <see cref="SearchlightDouseShare"/> of it.</summary>
    public double SearchlightOpenShare { get; init; } = 0.9;
    public double SearchlightDouseShare { get; init; } = 1.2;

    /// <summary>Star shell (docs/battle/night.md Q5) [EST, every number until the research]. An illuminating mount bursts
    /// its shells <see cref="StarBurstM"/> over a point <see cref="StarBeyondM"/> beyond its target (so she stands dark
    /// against the lit sea for the firer), laid by sight with <see cref="StarDispersionMil"/> of error each way on top of
    /// its fuze's own; it fires the next to burst as the last has <see cref="StarOverlapS"/> left to burn, looking every
    /// <see cref="StarCheckMs"/>. The sea under a flare shines back at <see cref="StarSeaReflectance"/> of its light (the
    /// diffuse and the flare's glitter path together) behind a ship between it and the eye.</summary>
    public double StarBurstM { get; init; } = 300;
    public double StarBeyondM { get; init; } = 600;
    public double StarDispersionMil { get; init; } = 2;
    public double StarOverlapS { get; init; } = 3;
    public int StarCheckMs { get; init; } = 1000;
    public double StarSeaReflectance { get; init; } = 0.1;

    /// <summary>A time fuze's longest setting, s [EST: the Great War's mechanical and powder-train fuzes]: no star shell
    /// bursts later, which bounds its reach.</summary>
    public double StarFuzeMaxS { get; init; } = 25;

    /// <summary>The night's challenge (docs/battle/night.md Q6) [EST, every number until the research]: a signal lamp on
    /// the bridge flashes the challenge at a contact for <see cref="ChallengeSignalS"/> s (a two-letter group), a beam of
    /// <see cref="ChallengeLampCd"/> (its flashing's effective light), <see cref="ChallengeLampDeg"/> wide from a
    /// <see cref="ChallengeLampMirrorM"/> mirror; the reply is awaited <see cref="ChallengeReplyS"/> s after it, and given
    /// by the same lamp. A ship that answers it rightly is taken for a friend for <see cref="ChallengeTrustS"/> s, unless
    /// she gives herself away first.</summary>
    public double ChallengeSignalS { get; init; } = 8;
    public double ChallengeReplyS { get; init; } = 20;
    public double ChallengeLampCd { get; init; } = 3e4;
    public double ChallengeLampDeg { get; init; } = 10;
    public double ChallengeLampMirrorM { get; init; } = 0.25;
    public double ChallengeTrustS { get; init; } = 600;

    /// <summary>A bold captain (docs/battle/night.md Q6: his aggression a over 0) opens on a ship he can't make out, under a
    /// doctrine that would challenge her or hold, where no friend of his (but his own unit's, whom he sees in station) is
    /// within this many metres × (1 − a) of her: at a = 1 on any shape [EST]. At most <see cref="LineOfFireCellM"/>.</summary>
    public double UnknownFriendM { get; init; } = 5_000;

    /// <summary>The captains at night (docs/battle/night.md Q7) [EST]. A ship counts herself lit when the light on her from
    /// others' beams and flares is <see cref="LitShare"/> times the night sky's or more; doctrine turning her away, she holds
    /// away from it until <see cref="LitTurnAwayS"/> s after she was last lit. Searching, her lights sweep
    /// <see cref="SearchHalfDeg"/> either side of the nearest contact her navy holds.</summary>
    public double LitShare { get; init; } = 10;
    public double LitTurnAwayS { get; init; } = 120;
    public double SearchHalfDeg { get; init; } = 45;

    /// <summary>A darkened ship (docs/battle/night.md Q9) fights by her orders from when she or her squadron is fired upon
    /// until this long after the last time, s; then she holds again, creeping on [EST].</summary>
    public double DarkenedFreeS { get; init; } = 600;

    /// <summary>The strain of being found and fired on (docs/battle/night.md Q8; crew.md N3b; CUF R2-R3): a salvo that
    /// straddles a ship, or falls while she's lit, adds <see cref="DuressStraddle"/> at every station of a civilian crew
    /// (CUF R2's full weight), <see cref="DuressStraddleGreen"/> of it for green men, fading out by average (her greenness,
    /// 1 less her men's experience), on the burst's 30 s channel [EST].</summary>
    public double DuressStraddle { get; init; } = 0.04;
    public double DuressStraddleGreen { get; init; } = 0.5;

    /// <summary>A moon low enough silhouettes a ship toward it as the low sun does, as strongly as its path on the sea
    /// outshines the sky (<see cref="NightMoonPathShare"/>), fading as it climbs to this elevation, degrees [EST].</summary>
    public double SightSilhouetteMoonHighDeg { get; init; } = 40;

    // ------------------------------------------------------------------ the night's light (docs/battle/night.md Q1)

    /// <summary>The share of the sky's light an overcast passes [EST: overcast moonless nights ~10⁻⁴ lux against a clear
    /// one's 10⁻³].</summary>
    public double NightOvercastShare { get; init; } = 0.15;

    /// <summary>The share of the moon's light clear air scatters into the horizon sky: its luminance is this of the
    /// moon's level illuminance over π [EST: Krisciunas and Schaefer's moonlit sky near the horizon].</summary>
    public double NightMoonSkyShare { get; init; } = 0.25;

    /// <summary>The moon's path on the sea, as a luminance: this of the moon's illuminance over π [EST].</summary>
    public double NightMoonPathShare { get; init; } = 0.1;

    /// <summary>The twilight's sky on the horizon (Koomen et al. 1952, night-fighting.md §7.2): a floor all round of
    /// <see cref="NightTwilightFloor"/> times the twilight's level illuminance over π (Sacramento Peak's absolute
    /// luminances against this table's illuminance), and a glow toward the sun's bearing over it, falling as
    /// e^(k (cos Δ − 1)), k this; how strong the glow is over the floor goes by the sun's depth (NightLight's table:
    /// toward against away 11 at −6° to −9°, 6 at −12°, 3 at −15°; there before sunset). An overcast spreads it all round.</summary>
    public double NightTwilightArch { get; init; } = 3.2;
    public double NightTwilightFloor { get; init; } = 1;

    /// <summary>The starlit sky's horizon over its level illuminance over π (the zenith's): the airglow brightens toward
    /// the horizon, 2-3 times the zenith (night-fighting.md §7.1).</summary>
    public double NightStarHorizon { get; init; } = 2.5;

    /// <summary>A target against the bright horizon (silhouetted): the sun between this and <see cref="SightSilhouetteHighDeg"/>
    /// of elevation, and within <see cref="SightSilhouetteArcDeg"/> of the line of sight's bearing beyond the target.</summary>
    public double SightSilhouetteLowDeg { get; init; } = -10;
    public double SightSilhouetteHighDeg { get; init; } = 6;
    public double SightSilhouetteArcDeg { get; init; } = 50;

    /// <summary>The binoculars' magnification at a masthead and on the bridge, and the conning tower's slits'.</summary>
    public double SightLookoutMagnification { get; init; } = 7;
    public double SightSlitsMagnification { get; init; } = 1;

    /// <summary>A searching eye covers this share of the horizon: a director's or rangefinder's narrow field searches
    /// slower than a lookout's binoculars.</summary>
    public double SightDirectorSearchFactor { get; init; } = 0.3;

    /// <summary>How often each navy's sighting is looked at in an encounter, ms (the plan's ~1 Hz).</summary>
    public int SightingMs { get; init; } = 1000;

    /// <summary>The coarse tier's watch (docs/battle/coarse.md J5): every <see cref="SightWatchMs"/> between its looks,
    /// the engaged batteries' targets are looked for again (fire control reads her being in sight every second; 5 s kept
    /// the haze duel's parity at a fifth of the watch's cost at 1 s).</summary>
    public int SightWatchMs { get; init; } = 5000;

    /// <summary>A look ordered at once (ShipSystem.LookNow, after a dev spawn) is over this many seconds: as if the ships
    /// had been there a while, so anything plainly visible is found (a 1 s look finds it one time in eight).</summary>
    public double SightLookNowS { get; init; } = 300;

    // ------------------------------------------------------------------ pictures (docs/battle/plan.md step 3.2d)

    /// <summary>How many of a side's ships nearest a target look for it each time.</summary>
    public int SightObservers { get; init; } = 6;

    /// <summary>How many of an observer's eyes (highest first, those bearing on the target) look.</summary>
    public int SightEyes { get; init; } = 4;

    /// <summary>The looks' grid in an encounter's tangent plane, m a cell.</summary>
    public double SightGridM { get; init; } = 8_000;

    /// <summary>A contact's track allows for manoeuvre: its acceleration's 1-sigma, m/s² (white, over a second). A ship under
    /// helm at 20 kn turns with 0.2-0.3. Measured on the tracks' error against their own sigma (docs/battle/torpedo-use.md
    /// TU6): at 0.3 a ranged contact is out by over 1 and 2 sigma 34% and 9% of the time (32% and 5% ideal), at 0.05 57% and
    /// 42%: too sure of a steady course, a turning ship's bearings pulled her range as far as halfway in against the eye's
    /// own readings of it.</summary>
    public double SightManoeuvreMs2 { get; init; } = 0.3;

    /// <summary>The first report's course and speed, judged by eye: their 1-sigma errors, degrees and m/s.</summary>
    public double SightCourseSigmaDeg { get; init; } = 20;
    public double SightSpeedSigmaMs { get; init; } = 3;

    /// <summary>The margins at which a contact's type and its class are made out, and the range within which its
    /// name is (with the class's margin).</summary>
    public double SightTypeMargin { get; init; } = 2;
    public double SightClassMargin { get; init; } = 4;
    public double SightNameM { get; init; } = 6_000;

    /// <summary>Whose a ship is (docs/battle/night.md Q12e): by day her colours tell it with her type, in the dark only her
    /// build with her class; the margin it's made out at runs from <see cref="SightTypeMargin"/> to
    /// <see cref="SightClassMargin"/> across the eye's mesopic range, on the log of the sky's luminance between these two,
    /// cd/m² (CIE 191: photopic above 5, scotopic below 0.005, colour fading between).</summary>
    public double[] SightColoursCdM2 { get; init; } = [5, 0.005];

    /// <summary>The chance a class first made out is taken for the most similar class in the world (a battlecruiser
    /// for a battleship), if one's like enough (its unlikeness under <see cref="SightSimilarScore"/>: funnels and masts
    /// one each, main mounts a half, length five per ratio).</summary>
    public double SightMisidentify { get; init; } = 0.3;
    public double SightSimilarScore { get; init; } = 1.5;

    /// <summary>A lookout's error on a ship's size (her bulk, what she displaces as the eye takes it from her length,
    /// freeboard and upperworks) when he's made her out to her type and no more, the log's standard deviation
    /// (docs/battle/allocation.md AL7b, Contact.SizeT): about a third either way [EST]; shrinking as he makes her out
    /// better, none once he's made out her class. Her kind he has right: the types' bands are five times apart.</summary>
    public double SightSizeSigma { get; init; } = 0.35;

    /// <summary>The least spread, in the log of her size, her side's classes are weighed by around a ship's estimated size
    /// (docs/battle/allocation.md AL7b): a contact made out well is still any of the classes about her size, a tenth either
    /// way [EST].</summary>
    public double SightSizeFloor { get; init; } = 0.1;

    /// <summary>A contact out of sight this long is forgotten, ms.</summary>
    public long SightForgetMs { get; init; } = 6 * 3_600_000L;

    /// <summary>Smoke on the horizon (docs/battle/smoke.md Z6): smoke shows as a mass where the eye looks through more than
    /// <see cref="SightSmokeTau"/> of it (the plan's ~0.5); its contrast against the horizon sky by tint (coal, oil,
    /// powder, fire, chemical) [EST: coal and fire black, oil brown, powder and chemical white against a bright sky].</summary>
    public double SightSmokeTau { get; init; } = 0.5;
    public double[] SightSmokeContrast { get; init; } = [0.8, 0.5, 0.3, 0.8, 0.3];

    /// <summary>A sighting of smoke alone: its range's 1-sigma as a share of the range (no rangefinder takes a cloud on the
    /// horizon) [EST]; its bearing's from the eye and this share of the plume's spread across the line (the ships are
    /// somewhere at its head) [EST]; a first report's speed unknown, its 1-sigma, m/s. The errors of one sighting after
    /// another of the same smoke go together: over <see cref="SightSmokeRangeS"/> they count for one [EST].</summary>
    public double SightSmokeRangeS { get; init; } = 300;
    public double SightSmokeRangeShare { get; init; } = 0.25;
    public double SightSmokeBearingShare { get; init; } = 0.5;
    public double SightSmokeSpeedSigmaMs { get; init; } = 8;

    // ------------------------------------------------------------------ shadowing (docs/battle/plan.md step 3.2f)

    /// <summary>A shadower given no range keeps this share of how far he can see (the visibility, or the dark's reach),
    /// between the least and the most, m: inside sight, outside the guns' best.</summary>
    public double ShadowVisibilityShare { get; init; } = 0.7;
    public double ShadowMinM { get; init; } = 3_000;
    public double ShadowMaxM { get; init; } = 20_000;

    /// <summary>A shadower keeps his range for the light this far ahead too, s (the lesser sight of now and then): at dusk
    /// he closes ahead of the dark instead of falling out of touch as it falls (docs/battle/night.md Q12f) [EST: the time
    /// a boat takes to close from the day's range to the night's, 10 km at 20 kn].</summary>
    public double ShadowAheadS { get; init; } = 1_200;

    // ------------------------------------------------------------------ the AI (docs/battle/plan.md step 2.3b)

    /// <summary>How often an AI layer thinks while every ship it commands is on rails, ms: nothing about them changes
    /// but by events then, and thinking each second would hold the clock to about a hundred thousand times.</summary>
    public int AiRailsPeriodMs { get; init; } = 60_000;

    /// <summary>How often captains think, ms of world time (on a grid of it).</summary>
    public int CaptainPeriodMs { get; init; } = 1000;

    /// <summary>A captain re-gives an order only when what he wants differs from what's ordered by more than this.</summary>
    public double CaptainCourseDeadbandDeg { get; init; } = 1;
    public double CaptainSpeedDeadbandKn { get; init; } = 0.3;

    /// <summary>Following: the station astern of the leader when the order gives none, in the follower's lengths; how fast
    /// he closes a gap to his station, along the line and across it, seconds to make it good; and the most he goes over or
    /// under the leader's speed along the line.</summary>
    public double FollowDistanceLengths { get; init; } = 3;
    public double FollowCloseS { get; init; } = 90;
    public double FollowMaxSpeedDiffKn { get; init; } = 6;

    /// <summary>A ship keeping station more than StationFarM astern of it (a scout sent 20 km ahead, a screen taking its
    /// place) rings all she makes until she's within it, not the leader's speed and <see cref="FollowMaxSpeedDiffKn"/>
    /// (docs/battle/admirals-orders.md O7). m.</summary>
    public double StationFarM { get; init; } = 2_000;

    /// <summary>How much of the rate the gap is closing at a follower takes off what he rings, so he eases off before
    /// he's on station rather than overshooting it (his engines answer in minutes): 0 rings on the gap alone.</summary>
    public double FollowSpeedDamping { get; init; } = 2;

    /// <summary>Following in line ahead (a follow, or a station with nothing abeam): the follower keeps the track the ship
    /// ahead steamed, so he turns where it turned. Its points a step apart, m; as many as are kept (enough for the
    /// longest gap astern, at 50 m a step 512 make 25 km); how far along the track ahead of himself he takes the heading
    /// he steers, in his lengths (where his helm will have answered: swept 0.5 to 5 on a battle line's 90° turn, 2 best;
    /// further, he turns before the ship ahead did); and how far off the track he may be before he joins its line the
    /// plain way, in his lengths.</summary>
    public double FollowTrackStepM { get; init; } = 50;
    public int FollowTrackPoints { get; init; } = 512;
    public double FollowTrackLookaheadLengths { get; init; } = 2;
    public double FollowTrackJoinLengths { get; init; } = 4;

    /// <summary>Steering the track: how many degrees off the track's heading he steers per metre he's off it, toward
    /// it, and at most (swept 0.05 to 0.5: 0.3 holds a line within ~130 m through a 90° turn; more rings speed more).</summary>
    public double FollowTrackCrossDegPerM { get; init; } = 0.3;
    public double FollowTrackCrossMaxDeg { get; init; } = 30;

    /// <summary>Steering the track: he corrects for where he'll be off it a while on at the rate he's closing or opening
    /// it, not where he is, looking ahead this multiple of his ship's Nomoto T (damped: his helm answers late, so on the
    /// offset alone he swings across, and down a line each ship passes the swing on a little larger): 0 steers on the
    /// offset alone.</summary>
    public double FollowTrackCrossLeadOverT { get; init; } = 1.25;

    /// <summary>How often admirals think, ms of world time; and how far under the slowest member's designed speed they
    /// hold their guide, so the others have speed in hand to keep station.</summary>
    public int AdmiralPeriodMs { get; init; } = 1000;
    public double GroupSpeedMarginKn { get; init; } = 2;

    /// <summary>A straggler (<c>GroupSystem.Straggle</c>): a ship another of her line keeps station on, more than this many of
    /// her station's spacings off it and not closing it, is out of the line's chain (the ships astern close up on the one
    /// ahead of her, the user, 2026-11-20: the line mustn't stop behind her); while the line passes her she's hauled out
    /// this many spacings to the side she's on, turned this many degrees off its course to get there (at what she makes, a
    /// station abeam she'd make only as she dropped back).</summary>
    public double StragglerSpacings { get; init; } = 0.5;
    public double StragglerHaulOutSpacings { get; init; } = 0.5;
    public double StragglerTurnOutDeg { get; init; } = 30;

    // ------------------------------------------------------------------ shells (docs/battle/fighting.md 4.2a)

    /// <summary>The top of a shell's danger window, metres over the sea: nothing at sea is taller, so only the flight
    /// below it can hit a ship (docs/battle/plan.md "Shells").</summary>
    public double ShellWindowTopM { get; init; } = 60;

    /// <summary>The shells in flight the world starts with room for (it grows past it), and the splashes it keeps for
    /// the screens: how many, and for how long, ms.</summary>
    public int ShellCapacity { get; init; } = 512;
    public int SplashCapacity { get; init; } = 4096;
    /// <summary>The mounts fired kept for the screens (docs/visuals/muzzle-flashes.md), for <see cref="SplashLifeMs"/>.</summary>
    public int ShotCapacity { get; init; } = 2048;
    public int SplashLifeMs { get; init; } = 20_000;
    /// <summary>The magazines set off kept for the screens (docs/visuals/magazine-explosions.md), how many and for how
    /// long, ms: the pall drifts for minutes.</summary>
    public int BlastCapacity { get; init; } = 64;
    public int BlastLifeMs { get; init; } = 900_000;

    /// <summary>The world's ship index (docs/battle/fighting.md, "One index of where things are"): its cubes' width, m,
    /// and how old it may get before a query rebuilds it, ms (a query's reach grows by the fastest ship's run since).</summary>
    public double ShipIndexCellM { get; init; } = 5000;
    public int ShipIndexMaxAgeMs { get; init; } = 2000;

    // ------------------------------------------------------------------ fire control (docs/battle/fighting.md 4.2b)

    /// <summary>The engaged batteries' fire-control tick, ms, on a grid of world time: readings taken and taken in, the
    /// mounts ordered, the next salvo timed.</summary>
    public int FireControlMs { get; init; } = 1000;

    /// <summary>The coarse tier's fire-control tick, ms (docs/battle/coarse.md J7, rung 2): the same chain every few
    /// seconds. Readings are taken as they fall due on it, and salvos still fire at their own moments. The parity
    /// duels held at 2 s and 3 s, at half the gunnery's cost at 3 s.</summary>
    public int FireControlCoarseMs { get; init; } = 3000;

    /// <summary>Battle against practice: the multiplier on the salvo-to-salvo, laying, rangetaking and spotting errors
    /// (fire_control_ref.py Conditions.combat, calibrated there at 1.5 against battles' records). 1 (the user,
    /// 2026-10-18): the sim is the ideal case, and what the 1.5 lumped together comes as its own systems (the weather,
    /// smoke and sea; crew fatigue), which will take this knob's place.</summary>
    public double GunneryCombat { get; init; } = 1;

    /// <summary>The fire-control chain's errors, each source scaled (a bench's switch, 1 in play: the error ladder, the
    /// user, 2026-11-02, "we have many moving knobs here so we need to isolate the issues"). Each scales only the error
    /// drawn, never what the computer or the gunnery officer believes of it, nor a draw's place in the stream.</summary>
    public GunneryErrorScale GunneryErrors { get; init; } = new();

    /// <summary>The share of the wave slope that heels a ship beam-on to it (docs/battle/balance.md BL1a, Sim.Combat's RollSea):
    /// 0.85, the research's linear roll model's, which gives an RN frigate her ±12° in sea state 5 at ζ 0.10
    /// (research/simulation/ship-motion/ship-motion-gunnery-research.md §3.2) [EST].</summary>
    public double RollExcitation { get; init; } = 0.85;

    /// <summary>Continuous aim (docs/battle/balance.md BL1b; Scott's, research §4.2): the guns' layers follow the roll with
    /// their elevating gear when it lays faster than this many times her peak roll rate (the research's 1.1), firing at any
    /// point of it with the gear's lag, s, in place of the timing lag at the key (0.05 [EST]); else they fire as the roll
    /// brings the sight on, once a roll.</summary>
    public double ContinuousAimMargin { get; init; } = 1.1;
    public double ContinuousAimTauS { get; init; } = 0.05;

    /// <summary>Stress on the layers and rangetakers (docs/battle/balance.md BL1d): a station's duress against its men's nerve
    /// (docs/battle/crew.md N3b) raises their errors (the laying error, the timing lag at the roll, a reading's) by
    /// 1 + this x min(duress / nerve, 1): up to twice as their station comes to the edge of breaking, nothing at a ship
    /// firing unopposed. The research's battle factor was x1.5, x2 in a first battle (manual-gunnery-research.md §6.2): a
    /// green crew's lower nerve reaches it sooner [EST].</summary>
    public double StressGain { get; init; } = 1;

    /// <summary>An enemy done fighting (docs/battle/balance.md BL2a, doctrine's <c>Finish</c>): quiet once her guns haven't
    /// been seen firing for this long, s, and making away at this much of her own speed opening the range, m/s (each a
    /// share to 1 at it, multiplied) [EST: about 8 kn away; quiet longer than a leg or two turned away under fire, her guns
    /// off the bearing (docs/battle/balance.md BL1af: at 90 s she read done fighting as she dodged, and the fire flipped
    /// between her and the next ship each minute), where a ship going home holds away].</summary>
    public double CrippleQuietS { get; init; } = 240;


    /// <summary>A turret of hers is read as silenced once it hasn't fired for this many of its reloads (docs/battle/balance.md
    /// BL5e: a lookout watching her salvos misses its flash in two of them), to whole over as long again [EST].</summary>
    public double SilentMountReloads { get; init; } = 2;

    /// <summary>Pitch (docs/battle/balance.md BL1h): a hull's natural pitch period, s, as this times the square root of her
    /// draught, m (about her heave's: 4.5 s at 3.5 m, 7 s at 8.5 m), and its damping ratio, heavy (the hull's own wave
    /// making) [EST].</summary>
    public double PitchPeriodK { get; init; } = 2.4;
    public double PitchDamping { get; init; } = 0.3;

    /// <summary>The sea coming aboard (docs/battle/error-sources.md ES4; Sim.Combat's RollSea.Relative), each [EST] at the
    /// gunner's end (the user, 2026-11-03: mild, in place): her bow wave at the stem as a share of her speed's stagnation
    /// head, V²/2g (a fine bow's crest stands lower than the head: 0.15, some 1.6 m at 28 kn), falling to none
    /// <see cref="SprayBowWaveSpan"/> of her length aft; the height her flare meets the sea at, a share of her freeboard at
    /// the stem; the sheet it throws, rising at a share of her speed (the water her bow parts, turned up her flare) and
    /// at a gain on the sea's own rate as it rises against her (the jet a flare's impact makes, Wagner's: faster than
    /// the impact); the seconds a wetted glass takes to clear (wiped), and a gun's crew to take up after the sea's come
    /// through its ports; and the patch of her a point takes the sea over, a share of her length (her flare's run, a
    /// gunhouse's front: some 6 m in a destroyer, 11 m in a battleship).</summary>
    public double SprayBowWave { get; init; } = 0.15;
    public double SprayBowWaveSpan { get; init; } = 0.15;
    public double SprayFlareShare { get; init; } = 0.5;
    public double SpraySpeedShare { get; init; } = 0.5;
    public double SprayJetGain { get; init; } = 2;
    public double SprayClearS { get; init; } = 5;
    public double GreenWaterClearS { get; init; } = 10;
    public double SprayPatch { get; init; } = 0.05;

    /// <summary>An unstabilised instrument in a seaway (docs/battle/error-sources.md ES5, FireControl.Held): its man
    /// follows her by hand this far behind, s [EST: a hand on a handwheel, a fast one at the gunner's end], and its field
    /// is this apparent field over its magnification, degrees (the Bismarck trials' 1.5° at ×40 [SRC], stabilisation-tech.md
    /// Q4).</summary>
    public double InstrumentFollowS { get; init; } = 0.5;
    public double InstrumentFieldDeg { get; init; } = 60;

    /// <summary>The smoke's flicker on a gun's or an instrument's line (docs/battle/error-sources.md ES6,
    /// SmokeModel.Flicker): the spread of the logarithm of its depth about the field's mean, and the seconds one state of
    /// it lasts (a plume's eddies passing the line) [EST: a path-integrated concentration's fluctuation of order its mean
    /// near the source, its eddies some tens of metres in a wind of a few metres a second].</summary>
    public double SmokeFlickerLn { get; init; } = 0.8;
    public double SmokeFlickerS { get; init; } = 4;

    /// <summary>A salvo's dispersion by its flight (docs/battle/error-sources.md ES7, FireControl.Dispersion): each gun's
    /// jump, the angle its shell leaves at off its laid elevation, 1σ, mil [EST], and the elevation its design's pattern
    /// holds at, degrees (the battle ranges the quoted patterns are of [EST]).</summary>
    public double DispersionJumpMil { get; init; } = 0.5;
    public double DispersionReferenceDeg { get; init; } = 10;
    /// <summary>The salvo a design's pattern is quoted for, shells (FireControl.Dispersion): the full salvos of the
    /// sources' patterns, the Great War's 8-gun broadsides [EST] (fire-control-research/dispersion-and-hits.md §1.2). Each
    /// shell's own scatter is set by it, whatever the salvo fired.</summary>
    public double PatternReferenceGuns { get; init; } = 8;

    /// <summary>A salvo's charges' common departure from the muzzle velocity its machine has, 1σ, % (docs/battle/
    /// error-sources.md ES7): one salvo's charges share their lot, their magazine's and hoist's warmth and the guns' heat
    /// as they fire, so their mean moves salvo to salvo by more than the round-to-round spread over √n, and no spot
    /// takes it out (fire-control-research.md §0 item 4: "salvo-to-salvo error is the floor, and spotting cannot remove
    /// it"). Each salvo's draw, through its own flight [EST: sized to the USN's measured MPI error in practice, about 1%
    /// of the range a salvo for WWII optical fire, against what the rest of the chain makes at 10 and 20 kyd].</summary>
    public double SalvoMvPct { get; init; } = 0.4;

    /// <summary>Vibration at speed (BL1h; research §1.1): an instrument's and a gun sight's random error grows by
    /// 1 + a (v / v_max)², a by what it stands on (a turret, a deck or a tower 0.3, a tripod, cage or lattice 0.6, a pole
    /// 1.0), rising toward 1 on a light, powerful hull (by her plant's power a tonne, from <see cref="VibrationLightShpT"/>
    /// over <see cref="VibrationLightSpanShpT"/>), times 1.3 in her after third (Iowa's) [EST, the research's uncalibrated
    /// values].</summary>
    public double VibrationLightShpT { get; init; } = 3;
    public double VibrationLightSpanShpT { get; init; } = 12;
    public double VibrationAft { get; init; } = 1.3;
    public double CrippleOpenMs { get; init; } = 4;

    /// <summary>A stable vertical in her turns (docs/battle/fc-ladder-check.md FL7; ship-motion/own-motion-inputs.md §4,
    /// recommendation 6): its mercury erection "cannot distinguish between gravity and acceleration forces", so it's cut out
    /// while her turn's acceleration (her speed times her rate of turn) passes <see cref="StableVerticalCutMs2"/> [EST
    /// 0.05 m/s², ~0.3°], the gyro left "free to drift until the acceleration disappeared" at
    /// <see cref="StableVerticalDriftArcminMin"/> arc-minutes a minute, one way drawn a turn [EST 2-3: the free gyro of
    /// 1921 "three minutes of arc per minute of time"], and erected again after, its tilt falling off over
    /// <see cref="StableVerticalErectS"/> [EST: "over minutes"]. A 450° turn of 4-5 minutes leaves some 12′ of level, ~200 yd
    /// at 20-25 kyd (North Carolina 1945: "several hundreds of yards at battle ranges").</summary>
    public double StableVerticalCutMs2 { get; init; } = 0.05;
    public double StableVerticalDriftArcminMin { get; init; } = 2.5;
    public double StableVerticalErectS { get; init; } = 120;

    /// <summary>How long after a battery's track starts (its first reading in the computer) it opens fire at the latest,
    /// s (fire_control_ref.py Scenario.t_open). It opens sooner once its computer's doubt of where the shells must go is
    /// within <see cref="OpenDoubtSteps"/> of its first step (twice the sigma) [EST: about two ranging salvos' worth, so
    /// waiting for more readings would buy no more than ranging does], and at once point blank (the layers' own sight).
    /// A fixed two minutes made every shift of target, a destroyer at 3 km as much as a battleship at 15, cost two
    /// minutes of silence (Tsushima, 2026-10-18).</summary>
    public double GunneryOpenS { get; init; } = 120;
    public double OpenDoubtSteps { get; init; } = 2;

    /// <summary>A mount bears when trained and elevated within this of its order, degrees.</summary>
    public double LayToleranceDeg { get; init; } = 1;

    /// <summary>Spotting: the judgement comes this long after a salvo's last shell lands, ms; a splash is judged over or
    /// short with an error of k·R²/h rad (h the spotter's height; fire-control-research.md §9), and the deflection seen
    /// to this many mil, a share of it corrected (half: one salvo's fall carries its random error, so full corrections
    /// chase noise) once it's over a quarter of the pattern across (its own, not the range's: 2.5 times wider, it
    /// left 40 m off the line at 15 km uncorrected, a whole end-on target's beam).</summary>
    public int SpotDelayMs { get; init; } = 6000;
    public double SpotOpticK { get; init; } = 4e-5;
    public double SpotDeflectionMil { get; init; } = 1;
    public double SpotDeflectionGain { get; init; } = 0.5;

    /// <summary>Line first (the user, 2026-10-18): a splash is judged over or short only in line with the target, against
    /// her hull (hidden behind it, or in front of it), within her width across the line of sight (her length and beam by
    /// her aspect) and this margin, m [EST: a heavy splash's column]; a salvo with none in line is doubtful, and only its
    /// line is corrected. The line's correction is an angle, so it holds as the range changes.</summary>
    public double SpotLineMarginM { get; init; } = 25;

    /// <summary>Whose splash (docs/battle/balance.md BL1c, fire-control.md F7, shell-consumption.md SC2;
    /// research/simulation/fire-control-research/whose-salvo.md): a spotter tells his own fall from the others about the
    /// target with the chance 1/(1 + Σc), a c for each other ship's salvo of its calibre band (within
    /// <see cref="SplashCalibreBand"/> of its calibre either way) that comes down within <see cref="SplashNearM"/> of her and
    /// within his window of his own: <see cref="SplashConfusion"/> for one of the same colour (plain splashes all are one),
    /// <see cref="SplashConfusionDyed"/> for one of another dye. A fall of fewer than <see cref="SalvoPatternShells"/> shells
    /// is no group to look for, so each other shell counts. His own ship's guns firing independently he reads as one group.
    /// His window is the uncertainty of when his own is due: <see cref="SplashWindowS"/> either way by the watch, down to
    /// <see cref="SplashWindowClockS"/> as far as his computer's fall-of-shot clock times it and his crew use it
    /// (<see cref="GunneryCrew.ClockUse"/>); falls after his call don't count. Not told apart, his spot is doubtful, or a
    /// <see cref="SplashMisreadShare"/> of the time read from the other's fall as if his own (Tiger on Lion's, KGV ranging on
    /// Rodney's: a consort's straddle read as one's own holds the wrong range) [SRC: no salvo told by its pattern alone, and
    /// confusion in every case of near calibres without a timing scheme (whose-salvo.md §2, §5); Bernotti's 15-20 s between
    /// ships' salvos without a clock, the USN's 5 s with one, a heavy column standing 10-15 s; c 0.6 checked against the RN's
    /// 1922 war-game factors for 2-4 ships (§6 S3); with dye about 0.1, colours fading at long range and in poor light (§6
    /// rec. 6). The band, reach and misread share EST].</summary>
    public double SplashConfusion { get; init; } = 0.6;
    public double SplashConfusionDyed { get; init; } = 0.1;
    public int SalvoPatternShells { get; init; } = 3;
    public double SplashWindowS { get; init; } = 15;
    public double SplashWindowClockS { get; init; } = 5;
    public double SplashCalibreBand { get; init; } = 0.15;
    public double SplashNearM { get; init; } = 1000;
    public double SplashMisreadShare { get; init; } = 0.3;

    /// <summary>Fire discipline (docs/battle/fire-control.md F6): the spots' bracket is never narrower than this many of
    /// the salvo's patterns (the USN's "never below the pattern"), nor than <see cref="BracketFloorM"/>, m. A ranging
    /// salvo waits for the spots it's due, or this long past its time of flight and the spot's delay, ms (a spot that
    /// never came). Firing for effect, own ship's turn past this yaw rate, °/s, sends a battery back to ranging when its
    /// computer takes own ship's motion in (<see cref="OwnCourseStaleDeg"/> of turn when it doesn't). The rest is the
    /// side's doctrine (<see cref="FireDisciplines"/>).</summary>
    public double BracketFloorPatterns { get; init; } = 1;
    public double BracketFloorM { get; init; } = 92;

    /// <summary>Firing for effect, the spots' running mean never steps less than this, m [EST: 50 yd, the RN's spotting
    /// corrections in fifties and hundreds]: the spots must follow what moves under them, a plain clock's drift on a crossing
    /// target the most (BL1y: at 23 m the mean lagged a closing range by 50-250 m; at 92 it rocked across a target smaller
    /// than its step).</summary>
    public double SpotStepFloorM { get; init; } = 46;

    /// <summary>Firing for effect, the range is lost only after this many calls the same way in a row, at least [EST: by
    /// chance one in eight; the RN's three misses came of the salvos' scatter as often as of a lost range].</summary>
    public int RangeLostCalls { get; init; } = 4;
    public int RangingWaitMarginMs { get; init; } = 15_000;

    /// <summary>A reading more than this many sigma off the computer's own prediction is set aside, unless the next is too.</summary>
    public double ReadingGateSigmas { get; init; } = 3;

    /// <summary>How many of an instrument's last cuts the plotter judges its offset from the others by (BL1ab) [INFERRED: a
    /// plot sheet's few minutes, at two readings a minute]: its errors are held for a target, so this only follows what the
    /// range changes in them.</summary>
    public int PlotCuts { get; init; } = 5;

    /// <summary>After a spot's correction, the next salvo waits this long for the layers to lay on again, s (fire-control.md
    /// F6d: New York's main battery spent 10 s of its 66 at the director, the USN's secondaries of 1929 fired every 7-10 s,
    /// computing.md §2.5; salvos at unchanged settings go as the guns load, Bismarck's ladder 2 s apart). A battery whose
    /// reload is this short or less fires independently inside its discipline's range for it (a quick-firer), s.</summary>
    public double LayerSettleS { get; init; } = 7;
    public double QuickFirerReloadS { get; init; } = 16;

    /// <summary>The fire disciplines a side may follow (fire-control.md F6, decision 3: the side's doctrine, as its crews
    /// are; a scenario's <c>"fire_discipline"</c>): the first is every side's until it's told otherwise. The research's
    /// (computing.md §2.5, fire-control-research.md §6, §9): the RN of 1914 ranging by single half-salvos, each after the
    /// last one's fall, and alternating halves in fire for effect; the RN after Jutland with two in flight; the German
    /// ladder, successive turrets ~400 yd apart (a turret a rung), three salvos before the first falls; the USN's ladder spotted salvo by
    /// salvo, full salvos in fire for effect; before salvo firing (1905-08, manual-gunnery-research.md §5), quick-firers
/// independent within 5.5 km (the pre-dreadnoughts' shift at 5-6 km), the heavy guns by single salvos.</summary>
    public FireDiscipline[] FireDisciplines { get; init; } =
    [
        new() { Name = "rn-1914", InFlight = 1, GunsShare = 0.5, GunsMin = 4, EffectHalves = true },
        new() { Name = "rn-1917", InFlight = 2, EffectInFlight = 2, GunsShare = 0.5, GunsMin = 4, EffectHalves = true },
        new() { Name = "german", InFlight = 3, LadderStepM = 366, GunsShare = 0.2, GunsMin = 2, EffectHalves = true },
        new() { Name = "usn", InFlight = 1, GunsShare = 0.5, GunsMin = 4 },
        new() { Name = "independent", InFlight = 1, GunsShare = 0.5, GunsMin = 4, IndependentWithinM = 5_500 },
    ];

    /// <summary>Slow fire's spot reaching the guns (docs/battle/shell-consumption.md SC4): after the spotter's judgement
    /// (<see cref="SpotDelayMs"/>) his call goes to the transmitting station, is set on the table and sent to the sights
    /// before the next salvo held for it may go, s, besides the layers' settle on a correction (<see cref="LayerSettleS"/>)
    /// [EST: Iron Duke's spotted salvos at Jutland 35-50 s apart at about 11 km, a 13.5" flight of about 16 s
    /// (whose-salvo.md §6, Brooks), leave 19-34 s from the fall, 13 of them past the spot and the settle at the middle;
    /// New York's 66 s of 1930-31 with 31 s loading and 10 s at the director (computing.md §2.5), at a long range's
    /// 35-38 s flight, 12-15].</summary>
    public double SpotPassS { get; init; } = 12;

    /// <summary>A shell's dispersion across the line of fire as a share of its dispersion along it (Gun.defl_ratio).</summary>
    public double DispersionDeflectionRatio { get; init; } = 0.4;

    /// <summary>Rangefinding (fire-control-research.md §3.2): a reading's unit of error is the optics' (their acuity,
    /// rigid base and flex: the fit's tech block, F3); an instrument's own bias after calibration, in units of error. Its
    /// bearing's error is its post's (SightModel.BearingSigmaRad, fire-control.md F5). The rangetaker's own error is
    /// drawn once as he's put on a target and holds for her: the same man reads her all through (the user, 2026-10-18, a
    /// fresh error each reading would be a different man at each; 2026-11-02, "once per fresh target": a wander moved the
    /// guns as much).</summary>
    public double RangefinderBiasUnits { get; init; } = 1.5;

    /// <summary>The air on a rangefinder (fire-control.md F5c): a rangetaker reads at his trained acuity while the target's
    /// contrast through the instrument is this many times the eye's threshold (the sighting model's margin) or more; under
    /// it his error, his instrument's bias and his bearing's (by the square root) grow as (this / margin) to a power, a
    /// coincidence set's (two half-images' edges brought into line) more than a stereo set's (two whole images fused).
    /// Coated glass takes this share of the excess. [EST]: the margin is about 4 on a capital ship at 15 km in clear air,
    /// and the powers give the reference's Jutland haze, a stereo set's k 1.4 and a coincidence set's 2.2 on a low-contrast
    /// target (fire_control_ref.py's Conditions, designer §3.1: stereo ×0.8 on the excess, coincidence ×1.5 at low
    /// contrast).</summary>
    public double RangingClearMargin { get; init; } = 4;

    /// <summary>The air on the layer's sight and the spotter's eye (docs/battle/balance.md BL1i): their errors grow as the
    /// rangefinders' do, (RangingClearMargin / margin) to these powers, under the clear margin: a cross-wire laid on an
    /// indistinct shape between a stereo set's and a coincidence set's, over or short judged of a splash low in haze as a
    /// coincidence set's edges [EST].</summary>
    public double AimHazePower { get; init; } = 0.6;
    public double SpotHazePower { get; init; } = 0.8;
    public double RangingPowerCoincidence { get; init; } = 0.8;
    public double RangingPowerStereo { get; init; } = 0.4;
    public double RangingCoatedShare { get; init; } = 0.8;

    /// <summary>A range by eye (fire-control-research.md §3.1: "σ ≈ 20% of range untrained, 10-15% practised", the whole
    /// error of one estimate, a trained crew's 12.5%): a man's own bias, the same in every estimate he makes, and his
    /// misjudgement of this target, drawn once as he's put on her (the user, 2026-10-18: spotting walks out a steady
    /// error, no walking follows a fresh 19% a minute; 2026-11-02: once per fresh target). Together √(0.10² + 0.075²) =
    /// 12.5%; battle (the combat factor) and the crew (its Operator: green ×2) multiply the misjudgement. Its bearing's
    /// error, mil.</summary>
    public double EyeRangeShare { get; init; } = 0.075;
    public double EyeRangeBiasShare { get; init; } = 0.10;
    public double EyeBearingMil { get; init; } = 5;

    /// <summary>A plain computer's (one that doesn't take her motion in) Dumaresq has her course set on it by hand: once
    /// she has turned this many degrees from it, its rates are stale and its battery firing for effect goes back to ranging,
    /// her new course set (docs/battle/balance.md BL1o: the Mk IV kept the enemy's relative direction "within a few degrees"
    /// during own turns, research fire-control-research/computing.md) [EST]. A machine that takes her motion in isn't put
    /// out by her turns (BL1t): their cost is what their own course and speed inputs lag (docs/battle/fc-ladder-check.md FL1).</summary>
    public double OwnCourseStaleDeg { get; init; } = 5;


    /// <summary>The gunnery officer's worth of a salvo (docs/battle/balance.md BL1p): he judges its chance a shell from what
    /// he knows (his aim's doubt, her own motion, the pattern, the target's hitting space as he sees her). While her turn
    /// takes the chance now under this share of what it'd be steady, he holds the salvo for a steadier moment, up to
    /// <see cref="FireWorthWaitReloads"/> of its guns' reload, then fires it [EST].</summary>
    public double FireWorthSteadyShare { get; init; } = 0.5;
    public double FireWorthWaitReloads { get; init; } = 1;

    /// <summary>A shell's worth, % a shell: fire for effect from here (his aim at the bracket's floor, steady) under this, and
    /// he pares back the same way; under <see cref="FireWorthHoldShare"/> of it, he holds fire (not worth a shell) (the
    /// user, 2026-11-01: "shell usage should be reasonably optimized") [EST].</summary>
    public double FireWorthFloorPct { get; init; } = 1;
    public double FireWorthHoldShare { get; init; } = 0.25;

    /// <summary>Ammunition as a command concern (docs/battle/shell-consumption.md SC3): the worth he holds fire under rises
    /// as the battery's magazines empty, steadily (in proportion) from the full magazines' (<see cref="FireWorthHoldShare"/>
    /// of <see cref="FireWorthFloorPct"/>) to <see cref="FireCloseInPct"/> a shell, close in, at
    /// <see cref="FireConserveRounds"/> of its rounds left, and stays there; while straddling (firing for effect, the last
    /// call a straddle or a hit) the full magazines' holds [SRC: the research companion, 2026-11-18: "with a full magazine,
    /// ships fire for a reasonable chance of hits; below about a third left, they fire only while straddling or at close
    /// range"; after the Heligoland Bight an order to take more care before using ammunition; a ship engaged all day ends it
    /// with about half her ammunition, only a Falklands-style chase empties her. Close in as a shell's worth, 25% [EST]: in
    /// the sim's gunnery (about 3.5 times the record's, error-sources.md) Lion hits Derfflinger with 50% of her shells at
    /// 7 km, 23% at 11, 15% at 14 (shell-consumption.md SC4's duel), so about 10 km for her; closer for older fire control
    /// or a smaller target. A shell's worth, not a range: it follows the guns, the fire control and the target].</summary>
    public double FireConserveRounds { get; init; } = 1.0 / 3;
    public double FireCloseInPct { get; init; } = 25;

    /// <summary>A station keeper whose chief battery fires for effect holds his course for the guns while the correction
    /// his station wants is under this, degrees (docs/battle/balance.md BL1q: at 20 kn about 100 m off the line) [EST].</summary>
    public double SteadyForGunsDeg { get; init; } = 5;

    /// <summary>A side's gun crews, anchors at the whole numbers of the gunnery level (docs/battle/crew.md decision 6: a row
    /// for each of <see cref="Experience.Names"/> in order), read between them linearly (<see cref="GunneryCrewAt"/>): the
    /// rangetakers' error (Conditions.
    /// operator: 2 green, 1.5 average, 1 trained, 0.85 elite), the layers' (a guess, the same way), and the chance a spot is
    /// applied to the correction in force rather than the one its salvo was fired with (pyramiding, fire-control.md F6:
    /// "a common error", NO&amp;G ch. 18C; the numbers [EST]), and the battle's factor on the drill reload (fire-control.md
    /// F6d: the loaders' fatigue, heat and fumes, the handling in a seaway; [EST]: with the hoists, the director's cycle and
    /// the ranging waits, battle rates come to the research's 30-60% of drill, predreadnought-tech.md §3).</summary>
    public GunneryCrew[] GunneryCrews { get; init; } =
    [
        new() { Name = "green", Operator = 2, Lay = 1.3, Pyramid = 0.25, Load = 1.5 },
        new() { Name = "average", Operator = 1.5, Lay = 1.15, Pyramid = 0.1, Load = 1.35 },
        new() { Name = "trained", Operator = 1, Lay = 1, Pyramid = 0.03, Load = 1.2 },
        new() { Name = "elite", Operator = 0.85, Lay = 0.9, Pyramid = 0, Load = 1.1 },
    ];

    /// <summary>The share of her men's experience a crew new to the ship shoots at (docs/battle/crew.md decision 6:
    /// gunnery level = experience × (0.3 + 0.7 × work-up) [EST: Chester, long-service men some weeks into a new ship,
    /// shot green to average; CUF §9's "new to the ship: down one for gunnery"]).</summary>
    public double WorkUpGunneryShare { get; init; } = 0.3;

    /// <summary>A crew's gunnery level from her side's experience (0-3) and her work-up (0-1): the experience itself when
    /// worked up (written so that's exact, the rows' anchors read as they are).</summary>
    public double GunneryLevel(double experience, double workUp) => experience * (1 - (1 - WorkUpGunneryShare) * (1 - workUp));

    /// <summary>The gun crews at a gunnery level, read linearly between the <see cref="GunneryCrews"/> at the whole
    /// numbers (an anchor exactly on one), held at the ends.</summary>
    public GunneryCrew GunneryCrewAt(double level)
    {
        var rows = GunneryCrews;
        int i = Math.Clamp((int)Math.Floor(level), 0, rows.Length - 1);
        double t = Math.Clamp(level - i, 0, 1);
        if (t == 0 || i == rows.Length - 1)
            return rows[i];
        ref readonly var a = ref rows[i];
        ref readonly var b = ref rows[i + 1];
        return new()
        {
            Name = "", Operator = a.Operator * (1 - t) + b.Operator * t, Lay = a.Lay * (1 - t) + b.Lay * t,
            Pyramid = a.Pyramid * (1 - t) + b.Pyramid * t, Load = a.Load * (1 - t) + b.Load * t, RollTiming = a.RollTiming * (1 - t) + b.RollTiming * t,
        };
    }

    // ------------------------------------------------------------------ fire orders (docs/battle/fighting.md 4.2c)

    /// <summary>Fire at will: a battery takes contacts in sight within its reach (the range table at its highest
    /// elevation) times <see cref="FireReachShare"/>, so it tracks one a little before it can fire, and keeps one to
    /// <see cref="FireKeepShare"/> of it (no flicking at the edge); it keeps its target until the contact is unseen for
    /// <see cref="FireLostMs"/>, or another is worth the shift (<see cref="FireHorizonS"/>). Nearer is the range
    /// she'll be at <see cref="FireLeadS"/> on, as the picture has her moving [EST: a destroyer's run of 1.5-2 km], so
    /// one closing comes before one turning away (Tsushima, 2026-10-18: the line kept hammering a destroyer already
    /// running while the others closed). The fire already on her is weighed by his share of it, not by range
    /// (docs/battle/shell-consumption.md SC1).</summary>
    public double FireReachShare { get; init; } = 1.1;
    public double FireKeepShare { get; init; } = 1.25;
    public long FireLostMs { get; init; } = 30_000;

    /// <summary>How long a captain holds to his batteries' targets before he weighs every target again, s [EST]: as a
    /// person would (docs/battle/captains-layout.md CL6). Sooner when something's new: another
    /// contact in reach, one better made out or known for a foe, a ship nearer than his target opening on him; and for a battery whose target
    /// is gone, fouled, out of reach or off its arcs. 0: every think.</summary>
    public double FireThinkS { get; init; } = 30;

    /// <summary>How often he looks again for a battery that found nobody worth firing on, s [EST]; sooner when something's new,
    /// as above.</summary>
    public double FireLookS { get; init; } = 5;

    /// <summary>A shift of target costs the ranging (docs/battle/balance.md BL1ae): the captain weighs each target's fire
    /// over this horizon, s, the new one's less the time to range her [EST: ten minutes, in which the ranges change enough
    /// to choose again]; the time to range her is the battery's own record (its track's settling, its cycles ranging), and
    /// before it has one these: the settling, s [EST: the gunnery's open wait is 120 s at most; the BL1ad ladder's Lion
    /// at 15 km fired her first salvo about a minute in], and the cycles [S: practice hit from the 2nd to the 5th salvo,
    /// fire-control-research.md §10].</summary>
    public double FireHorizonS { get; init; } = 600;
    public double RangingOpenPriorS { get; init; } = 60;
    public double RangingCyclesPrior { get; init; } = 3.5;
    public double FireLeadS { get; init; } = 120;

    /// <summary>A secondary battery's range to a contact counts longer by this share for each step of her type's rank,
    /// small craft 0 to capital ships 4 [EST] (the user, 2026-10-27: the rank once came before the range, and a battleship's
    /// 6" left one alongside for a destroyer 8 km off). A capital ship counts as at three times her range, a destroyer one
    /// and a half: a boat 8 km off before a battleship beyond 4, a battleship at 1.5 km before a boat beyond 4.5.</summary>
    public double FireSizeShare { get; init; } = 0.5;

    /// <summary>A chief battery fighting to win (doctrine's Targets, docs/battle/balance.md BL5g) counts a contact's range
    /// longer by this share for each step of her type's rank under a capital ship's (a cruiser one, a destroyer three, a small
    /// craft four), the steps fading as she comes on [EST]: a destroyer holding off counts as at four times her range, so a
    /// battle line 13 km off comes before a boat at 3.5 km; one closing to attack, as near as she is.</summary>
    public double FireHeavyShare { get; init; } = 1;

    /// <summary>Whom torpedoes are for, the biggest first (docs/battle/allocation.md AL7c): a contact's run (or range) counts
    /// longer by this share for each step of her size's rank under a capital ship's (Knowledge.SizeRank: a cruiser one, a
    /// destroyer three) [EST]; a battleship at 8 km before a destroyer beyond 2, a cruiser at 4 km before a battleship
    /// beyond 5. Smooth in her size: the ranks' old order kept, the nearer of two alike first.</summary>
    public double TorpedoSizeShare { get; init; } = 1;

    /// <summary>The shell by target (docs/battle/shell-choice.md A3): a captain changes a battery's load only for a kind
    /// whose rounds do this many times the one loaded [EST], since each change costs the round in the gun.</summary>
    public double ShellSwitchGain { get; init; } = 1.25;

    /// <summary>An admiral distributing fire: the enemy's line is the contacts in sight chained to the target, each
    /// within this of the next, m.</summary>
    public double FireLineGapM { get; init; } = 3_000;

    /// <summary>Fight (a captain's minimal fighting manoeuvre): how far either side of the range he keeps is near enough
    /// (a share of it); the angle off the line of sight he closes or opens at, degrees; the radius the enemy round him is
    /// judged in (the matchup, docs/battle/command.md 5.1g), m; and turned away, the share of doctrine's bar he must be
    /// over again to turn back (the bar over it). The range and the bar are doctrine's (RangeShare, OutgunnedRatio).
    /// Closing, he turns in further when that angle wouldn't close on an enemy running away by this many knots [EST]
    /// (40° in from the beam at 22 kn closed 0.3 kn on a 12 kn runner and never reached the band).</summary>
    public double FightBandShare { get; init; } = 0.15;
    public double FightCloseDeg { get; init; } = 40;
    public double FightMinCloseKn { get; init; } = 3;
    public double FightCompareM { get; init; } = 30_000;
    public double FightRallyShare { get; init; } = 0.75;

    /// <summary>A fighting unit whose matchup against the enemy round it is this confident or more, and which expects to
    /// lose under FightFinishLostShare of its tonnage, can hardly be hurt (a cripple, silent or stopped; not torpedo boats,
    /// whose torpedoes can): it closes to FightFinishShare of its band to finish him (docs/battle/command.md 5.1g).</summary>
    public double FightFinishConfidence { get; init; } = 10;
    public double FightFinishLostShare { get; init; } = 0.02;
    public double FightFinishShare { get; init; } = 0.4;

    /// <summary>A clear line of fire (docs/battle/command.md 5.1a): a gun's is foul while a friend is within FireFoulM of
    /// where its shells come down (from FireFoulBeforeM short of the target to FireFoulM past it), a torpedo's while one
    /// will come within TorpedoFoulM of the torpedoes on their run, each going on as she is (and her margin growing with
    /// TorpedoFoulTurnDeg); neither counts the first
    /// FireFoulNearM off the shooter. m; the grid's cube.</summary>
    public double FireFoulM { get; init; } = 400;

    /// <summary>A torpedo craft holds steady (stops evading) within this share of her attack range, to fire
    /// (docs/battle/command.md 5.1a; the evasion research's 30 s before the launch).</summary>
    public double EvadeSteadyShare { get; init; } = 1.25;
    public double FireFoulBeforeM { get; init; } = 2_000;
    public double FireFoulNearM { get; init; } = 300;
    public double TorpedoFoulM { get; init; } = 200;

    /// <summary>A friend's margin from a torpedo grows with the time it takes to reach her: as far as she could have
    /// turned off her course by this much (a ship manoeuvres; a flotilla's boat astern is passed in seconds, a ship in a
    /// mêlée minutes on). Degrees.</summary>
    public double TorpedoFoulTurnDeg { get; init; } = 20;
    public double LineOfFireCellM { get; init; } = 5_000;

    /// <summary>Torpedoes seen (docs/battle/command.md 5.1a): a wake is seen within TorpedoSeenM of a ship by day, less in
    /// the dark as the eye's law has it (<c>SightModel.TrackSeenM</c>, docs/battle/night.md Q1); one passing within her
    /// half-length and TorpedoCombMarginM is coming at her; she holds the comb TorpedoCombAfterS after it's past. m, s.</summary>
    public double TorpedoSeenM { get; init; } = 2_000;

    /// <summary>A track's solid angle to a lookout's naked eye at its day's reach, sr [EST: some 200 m of foam a few metres
    /// wide, foreshortened from 15 m up at 2 km, ~4 m² showing]: how small it is sets how the dark shortens its reach.</summary>
    public double TorpedoTrackSolidAngle { get; init; } = 1e-6;
    public double TorpedoCombMarginM { get; init; } = 100;
    public double TorpedoCombAfterS { get; init; } = 20;

    /// <summary>A ship out of the fight going home stops this near it, m (docs/battle/command.md 5.1a).</summary>
    public double HomeRadiusM { get; init; } = 10_000;

    /// <summary>Manoeuvres (docs/battle/command.md 5.1b): a turn together is done when every ship of the line is within
    /// ManoeuvreDoneDeg of the new course (the stations are given again then), or after ManoeuvreMaxMs whatever; turning
    /// the rear ship first, each puts her helm over BattleTurnStepS after the one astern of her. Degrees, ms, s.</summary>
    public double ManoeuvreDoneDeg { get; init; } = 5;
    public long ManoeuvreMaxMs { get; init; } = 600_000;
    public double BattleTurnStepS { get; init; } = 10;

    /// <summary>A torpedo attack coming at a line (docs/battle/command.md 5.1b): enemy torpedo craft within
    /// TorpedoThreatM of a ship of it and running in at her (their own speed toward her) faster than TorpedoThreatRunInMs,
    /// or a ship of it combing a track; a line turned away (doctrine's TurnAwayDeg) turns back once it has seen none for
    /// TurnBackS. m, m/s, s. The run in is a boat's own: 6 m/s is a 25-knot boat heading within some 60° of her, an
    /// attack's, not one crossing or lying ahead of a line that steams at it (2026-10-25, the user's playtest).</summary>
    public double TorpedoThreatM { get; init; } = 8_000;
    public double TorpedoThreatRunInMs { get; init; } = 6;
    public double TurnBackS { get; init; } = 180;

    /// <summary>A flotilla's attack (docs/battle/command.md 5.1b): it first gains a point AttackGainDeg off the target's bow,
    /// AttackGainShare of its torpedoes' fast range from it, on the side it's on; it runs in from there (or once it's that far
    /// round the target's bow, or once AttackGainMaxMs has gone since the attack first began gaining: a new target, or a run
    /// fallen back to gaining when he turned away, doesn't start it over; past it a target turned away ends the attack).
    /// Degrees, a share, ms.</summary>
    public double AttackGainDeg { get; init; } = 50;
    public double AttackGainShare { get; init; } = 1.5;

    /// <summary>In the dark a flotilla attacks from the side of the target's bow that has him against a twilight sky this
    /// many times as bright as the other side's, or against the moon's path (docs/battle/night.md Q7) [EST].</summary>
    public double AttackSkyRatio { get; init; } = 1.5;
    public long AttackGainMaxMs { get; init; } = 900_000;

    /// <summary>A flotilla's signal to fire holds this long: each boat fires once as her tubes bear, s.</summary>
    public double AttackFireS { get; init; } = 60;

    /// <summary>A screen (docs/battle/command.md 5.1b) keeps ScreenM off the unit it screens unless told otherwise, and is
    /// given a new station only when the bearing to the enemy moves it more than ScreenMoveM. m.</summary>
    public double ScreenM { get; init; } = 5_000;
    public double ScreenMoveM { get; init; } = 1_000;

    /// <summary>A unit's screens share its arc (docs/battle/admirals-orders.md O1c): one sits on the bearing screened on,
    /// two or more spread evenly to ScreenArcDeg either side of it (two: four points on either bow). Degrees.</summary>
    public double ScreenArcDeg { get; init; } = 45;

    /// <summary>A squadron alone on the arc it screens on, with this many ships or more in its line, is divided into two
    /// divisions by its admiral to cover both bows (unless its order is the player's by hand; 0: never). Ships.</summary>
    public int ScreenDivideShips { get; init; } = 4;

    /// <summary>A screen's distance by the enemy's guns (docs/battle/balance.md BL5f; the user, 2026-11-01: "protect their
    /// own battleline... far enough to be safe(ish) but at minimum on the enemy's side of the formation... if the lines are
    /// far enough the destroyers should be further to defend against enemy torpedo attack"): with the enemy's heavy ships in
    /// sight of the unit it screens, its station lies toward them only so far that none of their secondary guns would take
    /// one of its ships as a target by doctrine's floors (HitFloor of its shells landing, RoundFloor's worth a round: past
    /// it, they let her be; never past what can be seen of them), nor their chief guns once those have fallen near one of
    /// its ships within UnderBigGunsS (the user: "the destroyers don't need to be too scared of them, unless they
    /// actually start shooting at the destroyers"), its ordered distance at most and ScreenMinM off the screened guide
    /// at least; judged again every SafeRangeEveryS (a flotilla gaining bearing for its attack too, BL5h) [EST]. m, s.</summary>
    public double ScreenMinM { get; init; } = 1_000;
    public double UnderBigGunsS { get; init; } = 120;
    public double SafeRangeEveryS { get; init; } = 10;

    /// <summary>Tasks (docs/battle/command.md 5.1c): the task layer thinks every ForcePeriodMs while any unit on a task is
    /// on the fine tick; a GoTo is there within ArrivedM; a Join takes its unit in within JoinM of it; a task a fight
    /// interrupted goes on once its unit has seen no enemy for TaskResumeS. ms, m, m, s.</summary>
    public int ForcePeriodMs { get; init; } = 10_000;
    public double ArrivedM { get; init; } = 2_000;
    public double JoinM { get; init; } = 3_000;
    public double TaskResumeS { get; init; } = 300;

    /// <summary>The scouting tasks (docs/battle/command.md 5.1c): a scout keeps ScoutM ahead of its unit; a search steams
    /// legs SearchLegM long, a group spread abreast SearchSpacingShare of the visibility apart (in sight of each other); a
    /// covering unit keeps CoverM off the one it covers. m, a share.</summary>
    public double ScoutM { get; init; } = 20_000;
    public double SearchLegM { get; init; } = 60_000;
    public double SearchSpacingShare { get; init; } = 0.9;
    public double CoverM { get; init; } = 20_000;

    /// <summary>The tactical picture (docs/battle/command.md 5.1c): enemy contacts within TacticalGapM of each other are one
    /// group. A force deploys (doctrine's Deploy) when the enemy's main body is within DeployM of its guide; it's deployed
    /// when every ship is within DeployFormedM of her station in the one line, or after DeployMaxMs. m, m, m, ms.</summary>
    public double TacticalGapM { get; init; } = 6_000;
    public double DeployM { get; init; } = 30_000;
    public double DeployFormedM { get; init; } = 1_000;
    public long DeployMaxMs { get; init; } = 1_800_000;

    /// <summary>Falling back on the main body (docs/battle/command.md 5.1c): a unit turned away from a stronger enemy runs
    /// for the nearest own force within FallBackM that's a match for him, if that's within FallBackDeg of straight away.
    /// m, degrees.</summary>
    public double FallBackM { get; init; } = 150_000;
    public double FallBackDeg { get; init; } = 100;

    /// <summary>How long he holds the force he falls back on before he thinks again, ms: minutes, as an admiral would, sooner
    /// only when something's new (more of the enemy within FallBackWayDeg of the way there, or the force gone); the one held
    /// then counts as FallBackKeepShare times nearer than it is [EST].</summary>
    public long FallBackThinkMs { get; init; } = 600_000;
    public double FallBackWayDeg { get; init; } = 30;
    public double FallBackKeepShare { get; init; } = 1.5;

    /// <summary>A withdrawal in touch steers the cripple's way out (docs/battle/aims.md A2), its course given again once
    /// the way out has turned more than this from the one given, degrees.</summary>
    public double WithdrawTurnDeg { get; init; } = 10;

    /// <summary>A contact of a kind his side's aim wants sunk first (docs/battle/aims.md A3: a convoy's transports, a
    /// breaker) counts this many times nearer in a battery's choice of target; another by as much as she endangers him
    /// (1 + this less 1, times her threat), so an escort that can put him out is fought on even terms.</summary>
    public double WantedShare { get; init; } = 3;

    /// <summary>A contact's threat to a ship: what she's expected to put out of him over an action this many minutes
    /// long, her guns on him (and a salvo of her torpedoes in their reach), read against <see cref="WantedThreatOuts"/>.</summary>
    public double WantedThreatMin { get; init; } = 60;

    /// <summary>The outs expected of a contact (<see cref="WantedThreatMin"/>) that make most of a full threat: threat 1 -
    /// exp(-outs / this), so a dreadnought at 8 km is a clear threat to a battlecruiser (about 0.9), a light cruiser
    /// hardly (about 0.2).</summary>
    public double WantedThreatOuts { get; init; } = 0.15;

    /// <summary>On a wanted target, a ship's fight course is bent away from the enemies that endanger him: at this range a
    /// full threat pushes as hard as the course pulls, more nearer (by the inverse square), m.</summary>
    public double WantedAvoidM { get; init; } = 8000;

    /// <summary>The most that bend takes him off his fight course, degrees.</summary>
    public double WantedBendDeg { get; init; } = 60;

    /// <summary>The side's commander (docs/battle/command.md 5.1d) thinks every CommanderPeriodMs. A contact out of sight
    /// longer than ContactFreshMs is lost: an intercept gives it up, and he holds nothing by it. His target (his phases,
    /// his search) is the biggest ship of the enemy group he's least confident against (5.1g), kept until another group
    /// is CommanderRetargetShare times graver; he sends a flotilla in on an enemy group within CommanderAttackM of it that
    /// its matchup has it attacking. ms, ms, a ratio, m.</summary>
    public int CommanderPeriodMs { get; init; } = 60_000;
    public long ContactFreshMs { get; init; } = 1_800_000;
    public double CommanderRetargetShare { get; init; } = 1.5;
    public double CommanderAttackM { get; init; } = 25_000;

    /// <summary>He declines battle once his side's matchup against all he holds is under doctrine's bar by this share
    /// (whatever his speed, balance.md BL5), and accepts it again once it's over the bar by this share: his margin either way.</summary>
    public double CommanderMarginShare { get; init; } = 0.25;

    /// <summary>The rearguard (docs/battle/balance.md BL5, the user 2026-11-10): a force running from pursuers that close on
    /// it, its boldest escort's captain stays to fight them with this chance at a temper of 0 (his side's Aggression, his
    /// admiral's temper and his own), times e^(<see cref="RearguardTemperGain"/> x temper), drawn once a run [EST].</summary>
    public double RearguardChance { get; init; } = 0.3;

    /// <summary>How much a captain's temper moves his chance of staying as a rearguard: e^(gain x temper) [EST: 1.2 makes
    /// the boldest about three times as likely, the most timid a third].</summary>
    public double RearguardTemperGain { get; init; } = 1.2;

    /// <summary>The enemy lost, his main body searches where he was last held on legs this long (m), and gives up after (or once it's no longer worth it: <see cref="LostSearchMinChance"/>).</summary>
    public double LostSearchLegM { get; init; } = 20_000;

    /// <summary>The search for a lost enemy goes on while its chance of a find in the next this many ms is at least
    /// <see cref="LostSearchMinChance"/> (docs/battle/balance.md BL5, the user's 2026-10-31: on what he knows): Koopman's
    /// random search, his line's sweep against the circle the enemy could be in since he was last held, at the speed he was
    /// held at. [EST] an hour, a share of 0.1.</summary>
    public int LostSearchAheadMs { get; init; } = 3_600_000;
    public double LostSearchMinChance { get; init; } = 0.1;

    /// <summary>It's night to the AI (doctrine's NightAction and NightAttack, night's close order; docs/battle/night.md Q12d)
    /// where the sky is darker than this, cd/m² (a clear sky's with the sun 6° down, civil twilight's end: 2.8 by
    /// <see cref="NightLight"/>).</summary>
    public double NightSkyCdM2 { get; init; } = 3;

    /// <summary>A side declining battle by day keeps its flotillas in touch with the enemy, for their night attack, while
    /// the night falls within this many seconds (docs/battle/night.md Q7) [EST].</summary>
    public double CommanderNightWaitS { get; init; } = 5400;

    /// <summary>What doctrine's Aggression (-1 timid to +1 bold) does: each listed field is read as its value x (1 + shift
    /// x aggression). Bold: worse odds taken (OutgunnedRatio up) and sought (SeekRatio down), losses borne longer
    /// (BreakOffShare, AttackBreakOffShare up), nearer (RangeShare down), in the line longer (the fall-out thresholds), a
    /// smaller turn from torpedoes.</summary>
    public Dictionary<string, double> AggressionShift { get; init; } = new()
    {
        ["OutgunnedRatio"] = 0.5, ["BreakOffShare"] = 0.5, ["AttackBreakOffShare"] = 0.4, ["RangeShare"] = -0.3,
        ["FallOutSpeedShare"] = -0.3, ["FallOutGunsShare"] = -0.3, ["FallOutListDeg"] = 0.3, ["FallOutWaterShare"] = 0.3,
        ["TurnAwayDeg"] = -0.5, ["SeekRatio"] = -0.5,
    };

    /// <summary>The salvos the world keeps in flight for spotting (it grows past it), and the combat log's ring.</summary>
    public int SalvoCapacity { get; init; } = 256;
    public int CombatLogCapacity { get; init; } = 4096;

    // ------------------------------------------------------------------ damage (docs/battle/fighting.md 4.3a)
    // research/simulation/damage-research/gunfire_ref.py and 08-gunfire-effects.md: the [INFERRED] numbers are its
    // tuning values, fitted to the war-damage cases it names.

    /// <summary>Whether hits do anything (the damage system's). Off, they're counted and logged only, as before 4.3a: a
    /// bench calibrating fire control on its own (the duel, the gunnery tests) turns it off.</summary>
    public bool HitsDoDamage { get; init; } = true;

    /// <summary>A filler that doesn't detonate fully (its explosive's rate with the shell's booster) goes low-order with
    /// this chance, else it's a dud (damage/12 §4 stage 2 [EST]); a low-order burst has <see cref="LowOrderK"/> of the
    /// blast. The shell's own numbers decide the rest: its fuze's start, delay and blinds, its explosive's bursts in the
    /// plate (docs/battle/shells-armour-damage.md P3, which replaced the outcome table's rows).</summary>
    public double LowOrderShare { get; init; } = 0.75;

    /// <summary>A two-plate fuze adds up the thin plates it meets within this many calibres of the last (in quick
    /// succession: a superstructure's decks and walls) [EST].</summary>
    public double FuzeSumCalibres { get; init; } = 10;

    /// <summary>The shell's state on the plates (docs/battle/shells-armour-damage.md P2; armor/00 §5.3, 02 §3.1, 05
    /// §4g): a face-hardened plate that shatters the shell holds as if ShatterBonus times thicker at normal (Okun's
    /// +30% on velocity; the early trials fit ×1.4 in thickness), fading to none at ShatterToDeg; neither a bare nose
    /// shatters nor a body breaks near its limit on a plate under BreakFromTD calibres (armor_pen_ref.py's gate). A body
    /// getting through under NearLimitBand times the plate's limit breaks with NearLimitBreakFloor's chance under 30° and
    /// past 60°, NearLimitBreakPeak's at 45° [INFERRED]. A body past its proof's obliquity breaks on face-hardened plate
    /// with a chance rising to sure BreakSpanDeg past it (RN 1914 APC broke at 15-20°, armour-and-damage.md §3.1).</summary>
    public double ShatterBonus { get; init; } = 1.4;
    public double ShatterToDeg { get; init; } = 55;
    public double BreakFromTD { get; init; } = 0.25;
    public double NearLimitBand { get; init; } = 1.1;
    public double NearLimitBreakFloor { get; init; } = 0.1;
    public double NearLimitBreakPeak { get; init; } = 0.5;
    public double BreakSpanDeg { get; init; } = 5;

    /// <summary>Penetration: a common shell's capability as a share of AP's; an HE shell's nose fuze punches this many
    /// calibres (times the square root of the obliquity's cosine) and bursts.</summary>
    public double CommonPenShare { get; init; } = 0.6;
    public double HePenCalibres { get; init; } = 0.2;

    /// <summary>A plate's quality on a ship, drawn once for each plate of hers (its lot: a normal draw of this sigma
    /// about 1, on its limit velocity), and each shot's scatter about it (docs/battle/shells-armour-damage.md P7;
    /// armor/00 §3: 7% through at 0.9 of the limit, 50% at it, 93% at 1.1).</summary>
    public double PlateLotSigma { get; init; } = 0.06;
    public double PlateShotSigma { get; init; } = 0.03;


    /// <summary>A whole shell may glance off a plate from this obliquity, degrees (the biting angle: below it the nose
    /// digs in; docs/battle/shells-armour-damage.md P5): when its motion across the plate is under this share of what
    /// the plate stops square on (Terminal.Glances). It skids off this many degrees off the plate's face.</summary>
    public double RicochetFromDeg { get; init; } = 65;
    public double GlanceShare { get; init; } = 1;
    public double GlanceLiftDeg { get; init; } = 1;

    /// <summary>A shell striking yawed (its axis off its line: one that skipped off the sea, docs/battle/shells-armour-damage.md
    /// E7's ricochet; research damage-research/16-water-ricochet.md §5, armor/00 §5): up to <see cref="YawObliqueDeg"/> its yaw
    /// adds <see cref="YawObliqueShare"/> of itself to every plate's obliquity [SRC armor/05 §4c, Okun]; past that its cap
    /// does nothing and the plate's limit grows <see cref="YawLimitPerDeg"/> a degree (the NPG's 1944 firings of yawed .50 AP:
    /// 0.5-0.7% a degree up to 30° [SRC]); past <see cref="YawTumbleDeg"/> it's tumbling and gets through no plate of
    /// <see cref="YawTumbleTD"/> calibres or more [EST].</summary>
    public double YawObliqueDeg { get; init; } = 10;
    public double YawObliqueShare { get; init; } = 0.5;
    public double YawLimitPerDeg { get; init; } = 0.006;
    public double YawTumbleDeg { get; init; } = 25;
    public double YawTumbleTD { get; init; } = 0.3;

    /// <summary>A plate's turn of a shell through it (Terminal.Turn) bends the hit's path from this many degrees; a
    /// smaller one only costs it speed.</summary>
    public double NormaliseMinDeg { get; init; } = 0.5;



    /// <summary>A shell under the water (water is a crossing, not a stop; WaterRun) slows as e^(−x/L), L this many
    /// calibres: a pointed shell, its tumbling folded in (a stable ogive ~150, armor/05 §6; 25 fits 08 §3.8's 30-50% of
    /// its velocity a few metres down and Tosa's 76 mm), and a diving one's flat nose (~45-60).</summary>
    public double UnderwaterDecayCalibres { get; init; } = 25;
    public double UnderwaterDecayCalibresDiving { get; init; } = 50;

    /// <summary>A shell's decay length through a granular or distributed solid (coal; a boiler's tube banks, a turbine's
    /// blading, stacked charges: their metal and water per m³) is this over the medium's density, in calibres
    /// (docs/battle/shell-contents.md; damage/09 §1.1): 96,000 is 120 calibres in coal at 800 kg/m³, fitted to "2 ft of
    /// coal ≈ 1 in of armour" at 6-12" ([INFERRED]; a stable shell's in water, scaled by density, would be ~215). A liquid
    /// inside the hull is the sea's physics: <see cref="UnderwaterDecayCalibres"/> × 1,025 over its density.</summary>
    public double GranularDecayC { get; init; } = 96_000;

    /// <summary>The share of a full load of fuel a ship goes into battle with, where the scenario gives her side none
    /// (docs/battle/shell-contents.md C2): 0.8, ships coaled or oiled before a sortie (damage/09 §4: about 0.9 just after
    /// coaling, 0.3-0.5 after a week at sea). What's left of it stands in her tanks and bunkers, and a shell meets it.</summary>
    public double FuelShareDefault { get; init; } = 0.8;

    /// <summary>The protective side spaces (wing bunkers, TDS layers) kept full and the others burnt first, the period's
    /// practice (damage/09 §4, a doctrine: [UNCERTAIN] as a found rule); off, every fuel space falls alike.</summary>
    public bool ProtectiveBunkersLast { get; init; } = true;

    /// <summary>A burst's fragments through coal slow 1/e every this·m^⅓ m (docs/battle/shell-contents.md C3b; damage/09
    /// §4: a tumbling splinter's e-fold about 15 of its own sizes [EST], a steel cube's side 0.050·m^⅓): coal is
    /// "quite effective at catching fragments". Through a liquid the sea's <see cref="WaterDragL1"/>, by density.</summary>
    public double CoalFragmentDragL1 { get; init; } = 0.75;

    /// <summary>The hit query follows a shell this many decay lengths on under the water (3: down to 5% of its speed; a
    /// 15" shell 29 m). Physical, not tuned to historical loss rates: without damage control more ships flood and sink
    /// than history saw, and that's accepted (user, 2026-10-16). The fuze started on the water
    /// (<see cref="FuzeStartsOnWater"/>) is what ends an ordinary shell's run sooner.</summary>
    public double UnderwaterReachDecays { get; init; } = 3;

    /// <summary>A base fuze starts on the water, its delay running from there (armor/04 §3.5; P6's scaffold, on since P3
    /// of docs/battle/shells-armour-damage.md; off, only plates and machinery start it).</summary>
    public bool FuzeStartsOnWater { get; init; } = true;

    /// <summary>The burst's radii, m, times the cube root of its TNT kg: equipment wrecked by its shock and fragments, in
    /// the open and in the near zone of a burst inside (docs/battle/shells-armour-damage.md E5; damage/11 §3.3, §5.1: was
    /// 1.6, an internal number); a contact burst's hole in plating, times the square root of 6 mm over the plate (11 §3.1:
    /// unbiased against 13 holes; with the blast and the water's pulse, <c>NearField.TearM</c>). People are E6's
    /// (<see cref="CasualtyS"/>). The same with water backing the charge (<c>NearField</c>, docs/battle/explosions.md EX4): how far
    /// inboard it wrecks (a 300 kg charge 4.7 m, the depth of a TDS rated for it; damage-model-research.md §3.4, A6), and how deep
    /// it's whole, m a kg^⅓ [EST: where the surface no longer vents it].</summary>
    public double WreckRadiusK { get; init; } = 1.0;
    public double HoleRadiusK { get; init; } = 0.45;
    public double TampedReachK { get; init; } = 0.7;
    public double TampDepthK { get; init; } = 0.5;

    /// <summary>A plate tears at its supports when the impulse it takes reaches Nurick's threshold, I* = v₀·√(ρ/σ) ≈ 2.2: about this
    /// much a mm of mild steel, kPa·s [SRC damage/11 §1.1] (docs/battle/explosions.md "The near field's hole").</summary>
    public double TearKPaSMm { get; init; } = 3;

    /// <summary>What a light plate takes of a charge's pulse under water after it, over Taylor's flat plate's share (the water closing
    /// on it as it kicks off; at most a rigid plate's twice the free field) [FIT: Seydlitz's 12 × 4 m, 48 m², from a ~200 kg charge
    /// on 12 mm of plating, the torpedo's 1.4·W^⅔ m²; 4.5-5.0 for 9-15 mm] (<c>NearField.WaterImpulseKPaS</c>).</summary>
    public double WaterTakeK { get; init; } = 4.77;

    /// <summary>A burst in a closed space (E5; damage/11 §1.2-§4): the gas pressure P = <see cref="BlastHeatK"/>·η·[Q_d +
    /// φ·(Q_c − Q_d)]·W/V MPa (W the filler's kg, V the space's gas, φ = 1/(1 + W·air/V) the afterburn its air allows);
    /// a panel takes it up over <see cref="PanelMs"/> to <see cref="BlastLoadFactor"/> of it as it flows on (the gas network, docs/battle/explosions.md),
    /// none at all once α·A ≥ <see cref="OpenVentRatio"/>·V^⅔ (open). A boundary deforms from a fifth of what it ruptures at, <see cref="RuptureMPaMm"/> per
    /// mm of plate (riveted × <see cref="RivetedK"/>); a door goes at
    /// <see cref="DoorShare"/> of its bulkhead's, at least <see cref="DoorMinMPa"/>, opening <see cref="DoorM2"/>; a
    /// ruptured boundary opens <see cref="RupturedShare"/> of its area to the flooding (all of it to the gas).</summary>
    public double BlastHeatK { get; init; } = 0.28;
    public double AtmosphereMPa { get; init; } = 0.101;
    public double VentAlpha { get; init; } = 0.6;
    public double PanelMs { get; init; } = 15;
    public double BlastLoadFactor { get; init; } = 1.3;
    public double OpenVentRatio { get; init; } = 0.6;
    public double RuptureMPaMm { get; init; } = 0.06;
    /// <summary>How far a boundary bends before it tears, m (docs/battle/explosions.md EX5b): its bend goes as D/5 of this, and past
    /// yield its bulge takes room from the space in front [EST: research 13 §2's joint "well open" at 0.3 m; a bare plate's membrane
    /// would go past 1 m, its joints first]. How fast it bends is its mass's (<see cref="PanelMs"/>).</summary>
    public double PanelTearM { get; init; } = 0.3;
    /// <summary>A torpedo protection's walls (the holding bulkhead, its layers, the walls between its own spaces) against a pressure, as many
    /// times <see cref="RuptureMPaMm"/> (its joint in it, in place of <see cref="RivetedK"/>), riveted and continuous welded: built to
    /// stretch into the space behind, they hold a membrane's σ_f·t·√(24ε)/a, a their height between supports (docs/battle/explosions.md
    /// EX5) [EST from research 14 §2, recommendation 1: K 0.7-1.4 riveted, seams opening at a tenth of the span; 1.1-2.1 welded].</summary>
    public double[] TdsMembraneK { get; init; } = [1.0, 1.5];
    public double RivetedK { get; init; } = 0.85;
    public double DoorShare { get; init; } = 0.5;
    public double DoorMinMPa { get; init; } = 0.08;
    public double DoorM2 { get; init; } = 1.2;
    public double RupturedShare { get; init; } = 0.25;

    /// <summary>A deformed boundary's seam leak (E5; damage/17 leakage §3.2, <c>leak_ratio</c>): D = felt/deform; none below
    /// <see cref="LeakWeepD"/>, <see cref="LeakR1"/>·D² cm²/m² to D 1, then log-linear to <see cref="LeakR5"/> at D 5;
    /// lognormal about it (σ <see cref="LeakSigma"/>), welded × <see cref="LeakWeldedK"/>.</summary>
    public double LeakWeepD { get; init; } = 0.3;
    public double LeakR1 { get; init; } = 0.3;
    public double LeakR5 { get; init; } = 100;
    public double LeakSigma { get; init; } = 0.8;
    public double LeakWeldedK { get; init; } = 0.4;

    /// <summary>A space's vents to the outside by its room kind (as RoomKind's list: stores, accommodation, double
    /// bottom, magazine, bunker, boiler room, engine room, steering, TDS, torpedo room, fuel tank, cargo tank, hold,
    /// handling, hangar), as a share of V^⅔ [EST until the designer emits them: a boiler room's uptakes, vent trunks];
    /// a part's by its component kind (as PartVital's), 1 and over open (an open mount, a mast, a funnel); the free
    /// share of a part's box [EST].</summary>
    public double[] RoomVentShare { get; init; } = [0.01, 0.02, 0, 0.005, 0.01, 0.15, 0.03, 0.01, 0, 0.02, 0, 0, 0.02, 0.02, 0.1];
    public double[] PartVentShare { get; init; } = [0.05, 0.1, 1, 1, 0.02, 0.15, 0.05, 1, 1, 0.3, 0.2, 1, 0, 0.01, 1, 1, 1, 1, 0.1, 0.1, 1];
    public double PartAirShare { get; init; } = 0.7;

    /// <summary>What a space's or a part's gear takes from the gas, MPa (11 §4.3 [EST]: fittings 0.03, electrical 0.10,
    /// auxiliary 0.25, machinery 0.6), by room kind and component kind: out of action from it, damaged from
    /// <see cref="BlastDamagedShare"/> of it.</summary>
    public double[] RoomBlastMPa { get; init; } = [0.03, 0.03, 0.25, 0.25, 0.6, 0.25, 0.25, 0.25, 0.6, 0.25, 0.6, 0.6, 0.03, 0.25, 0.03];
    public double[] PartBlastMPa { get; init; } = [0.10, 0.10, 0.25, 0.10, 0.25, 0.03, 0.10, 0.25, 0.25, 0.25, 0.10, 0.25, 0.6, 0.6, 0.6, 0.6, 0.25, 0.03, 0.03, 0.03, 0.10];
    public double BlastDamagedShare { get; init; } = 0.5;

    /// <summary>A burst's force as a share of one inside: in the plate, and low-order. One outside on a plate goes off whole: what it
    /// does there is its place's (docs/battle/explosions.md "One outside").</summary>
    public double BurstInPlateK { get; init; } = 0.4;
    public double LowOrderK { get; init; } = 0.3;

    /// <summary>A part within this share of the wreck radius is destroyed, within it disabled.</summary>
    public double DestroyedShare { get; init; } = 0.5;

    /// <summary>A space's vitals as a share of its floor, by its kind (stores, accommodation, double bottom, magazine,
    /// bunker, boiler room, engine room, steering, TDS, torpedo room, fuel tank, cargo tank, hold): a burst inside it
    /// reaches them with this chance and its wreck area's share of the floor (times its force), a shell passing
    /// through with this chance; a burst's fragments through a bulkhead reach the next space's at
    /// <see cref="NeighbourShare"/> of that. Boilers and engines fill their rooms; propellant lies low in its magazine,
    /// in cases.</summary>
    public double[] RoomVital { get; init; } = [0.3, 0.3, 0.3, 0.15, 0.3, 0.5, 0.5, 0.6, 0.3, 0.3, 0.3, 0.3, 0.3];

    /// <summary>A part's vitals as a share of it, by its kind (main, secondary and torpedo mounts, AA, barbette,
    /// superstructure, conning tower, funnel, uptake, casing, sponson, mast, shaft, shaft alley, propeller, rudder,
    /// torpedo tube, flight deck, hangar bay, a mast's top, searchlight): a burst's fragments that get into it damage it
    /// at this share of their count (docs/battle/shells-armour-damage.md E1, the user's choice: like RoomVital). A funnel
    /// or uptake holed by splinters keeps its draught; an open mount's crew and sights, a conning tower's instruments, a
    /// tube's torpedoes and a searchlight's mirror don't [EST].</summary>
    public double[] PartVital { get; init; } = [0.3, 0.3, 0.5, 0.5, 0.2, 0.2, 0.5, 0.05, 0.05, 0.1, 0.1, 0.1, 0.05, 0.2, 0.05, 0.05, 0.5, 0.1, 0.2, 0.2, 0.5];

    /// <summary>A boiler room keeps this share of its steam with every funnel it draws through wrecked (the draught
    /// lost; 08-gunfire-effects.md §8: funnel hits cost draught, not the boilers).</summary>
    public double DraughtFloor { get; init; } = 0.7;

    /// <summary>The fewest men a gun is fought with (docs/battle/crew.md N2): one a barrel per 1/GunMinMenPerMm mm of
    /// calibre, 1 to <see cref="GunMinMenMax"/> [EST: a heavy gun's layer, loader and rammer, 3; a 3-pdr's layer and
    /// loader, 1-2]; a mount with fewer is silent, and with more fires at its men over its crew of the reload.</summary>
    public double GunMinMenPerMm { get; init; } = 0.02;
    public int GunMinMenMax { get; init; } = 3;

    /// <summary>The control shifting aft when the conn forward is lost, s (docs/battle/crew.md N2) [EST: CUF §4's 5-10 min;
    /// Marlborough 9 min]: she isn't conned meanwhile.</summary>
    public double ConnShiftS { get; init; } = 420;

    /// <summary>A boiler room's steam by its stokers (docs/battle/crew.md N2): this share kept with nobody there, the rest
    /// by its men over its crew [EST: the fires burn on, the water and the draught still go]; and a drop comes only after
    /// what's already in the fires has burned, s [EST: a fire's charge lasts minutes].</summary>
    public double StokeholdFloor { get; init; } = 0.3;
    public double StokeholdHoldS { get; init; } = 600;

    /// <summary>A relief's walk to a station (docs/battle/crew.md N3a) [EST: CUF R10, 20-60 s between adjacent guns, 1-2
    /// min within a section, 3-6 min end to end below the armour deck]: this many s, and this many a section between.</summary>
    public double ReliefWalkS { get; init; } = 45;
    public double ReliefWalkSectionS { get; init; } = 12;

    /// <summary>A station's duress (docs/battle/crew.md N3b; all [EST] from CUF R1-R4, in station units: 1 = its whole
    /// crew hit at once), what has landed at and around it, held in channels each fading by its half-life, s: a near
    /// burst's, a hit inside it, flash or fire there, its casualties (and its officer hit, its neighbours' casualties), and
    /// the share of its casualties held longer.</summary>
    public double[] DuressHalfLifeS { get; init; } = [30, 90, 120, 240, 900];
    public double DuressHeldShare { get; init; } = 0.3;

    /// <summary>What adds to a station's duress (N3b): its officer hit; the casualties at a neighbouring open station (as a
    /// share of theirs, open stations within <see cref="DuressNeighbourM"/> of each other); a shell through it; flash in it,
    /// or a fire while it burns there; a burst within <see cref="DuressNearM"/> of it, by how its men are covered (open,
    /// shielded, a casemate, a turret or below the armour); a relief officer come (taken off).</summary>
    public double DuressOfficerHit { get; init; } = 0.15;
    public double DuressNeighbourShare { get; init; } = 0.3;
    public double DuressNeighbourM { get; init; } = 15;
    public double DuressInside { get; init; } = 0.3;
    public double DuressFire { get; init; } = 0.4;
    public double DuressNearBurst { get; init; } = 0.08;
    public double DuressNearM { get; init; } = 15;
    public double[] DuressNearCover { get; init; } = [1, 0.6, 0.4, 0.3];
    public double DuressOfficerCome { get; init; } = 0.15;

    /// <summary>The men's nerve by their experience (N3b, decision 6: a row for each of <see cref="Experience.Names"/>, read
    /// between them; work-up doesn't enter) [EST: CUF R1-R4]: the threshold in duress; the most of an open station's and an
    /// enclosed one's men (a turret, a casemate, below the armour) who go on their own; how long after the duress falls
    /// below <see cref="NerveBackShare"/> of the nerve they come back, s; and how fast duress fades for them.</summary>
    public NerveRow[] Nerves { get; init; } =
    [
        new() { Name = "green", Nerve = 0.30, GoingOpen = 0.35, GoingEnclosed = 0.15, BackS = 360, Fade = 0.67 },
        new() { Name = "average", Nerve = 0.45, GoingOpen = 0.20, GoingEnclosed = 0.08, BackS = 180, Fade = 1 },
        new() { Name = "trained", Nerve = 0.60, GoingOpen = 0.10, GoingEnclosed = 0.04, BackS = 90, Fade = 1.2 },
        new() { Name = "elite", Nerve = 0.75, GoingOpen = 0.05, GoingEnclosed = 0.02, BackS = 45, Fade = 1.5 },
    ];

    /// <summary>The men's nerve at an experience, the rows read between the whole numbers.</summary>
    public NerveRow NerveAt(double experience)
    {
        var rows = Nerves;
        int i = Math.Clamp((int)Math.Floor(experience), 0, rows.Length - 1);
        double t = Math.Clamp(experience - i, 0, 1);
        if (t == 0 || i == rows.Length - 1)
            return rows[i];
        ref readonly var a = ref rows[i];
        ref readonly var b = ref rows[i + 1];
        return new()
        {
            Name = "", Nerve = a.Nerve * (1 - t) + b.Nerve * t, GoingOpen = a.GoingOpen * (1 - t) + b.GoingOpen * t,
            GoingEnclosed = a.GoingEnclosed * (1 - t) + b.GoingEnclosed * t, BackS = a.BackS * (1 - t) + b.BackS * t, Fade = a.Fade * (1 - t) + b.Fade * t,
        };
    }

    /// <summary>How the men go (N3b) [EST: CUF R1]: the share going rises as a logistic in duress about the nerve, this
    /// share of the nerve wide; and they come back once the duress is under this share of it.</summary>
    public double NerveWidth { get; init; } = 0.15;
    public double NerveBackShare { get; init; } = 0.6;

    /// <summary>A station's officer (N3b, decision 7) [EST: CUF R4]: there and unhurt, the nerve and the share going by
    /// these; hit, the nerve and the time to come back by these until a relief officer walks in. The ship's spare officers,
    /// a share of her battle crew (at least one).</summary>
    public double OfficerNerve { get; init; } = 1.25;
    public double OfficerGoing { get; init; } = 0.5;
    public double OfficerHitNerve { get; init; } = 0.8;
    public double OfficerHitBack { get; init; } = 1.75;
    public double OfficersSpare { get; init; } = 0.01;

    /// <summary>The frozen men (N3b) [EST: CUF §1.6, Semenov]: at a green station (by how far its experience is under 1)
    /// with its officer hit, after a shell through it or a fire in it, this share of its men present and not working until
    /// an officer comes.</summary>
    public double FrozenShare { get; init; } = 0.3;

    /// <summary>A station sensitised (N3b) [EST: CUF R2]: each time it goes over its nerve, the nerve falls by this share,
    /// this much of it back with this half-life, s.</summary>
    public double SensitiseLoss { get; init; } = 0.13;
    public double SensitiseBackShare { get; init; } = 0.5;
    public double SensitiseBackS { get; init; } = 600;

    /// <summary>How often the stations whose men are shaken, frozen or over their nerve are looked at again, s (N3b).</summary>
    public double NerveCheckS { get; init; } = 10;

    /// <summary>How often a captain looks over where his ship's men stand (docs/battle/crew.md N3a: her posture, her
    /// reliefs), s [EST: a crew walks to its gun in 45 s or more anyway].</summary>
    public double CrewPlanS { get; init; } = 5;

    /// <summary>The outages a captain waits out in the line, minutes (docs/battle/command.md 5.1a item 2; the user,
    /// 2026-10-20): his fall-out reads his ship as she'll be once what ends within this is back (a blackout, a tripped
    /// breaker, a stunned crew, a short jam), not what's down for a while. 13 §1.3's short jams are under 15 min, the
    /// trips 1-5 [EST].</summary>
    public double FallOutWaitMin { get; init; } = 15;
    public double NeighbourShare { get; init; } = 0.5;

    /// <summary>Holes: a shell that passes through plating leaves a hole this many calibres across [SRC: Prince of Wales at Denmark
    /// Strait, a 15″ shell's "~15in clean hole" (damage/16's records); the armour research's holing, "a calibre-sized hole"], drawn
    /// out along its line as an ellipse by 1/cos of its obliquity there, at most to this cosine's (a shell at a steeper slant breaks
    /// up or glances: P5's) [EST].</summary>
    public double ShellHoleCalibres { get; init; } = 1.0;
    public double ShellHoleCosMin { get; init; } = 0.3;

    /// <summary>A belt that held still leaks (docs/battle/shells-armour-damage.md E4; damage/13 §2, <c>belt_leak</c>): the
    /// chance by where it struck against the waterline now (within <see cref="BeltWaterlineM"/> of it, higher, or within
    /// <see cref="BeltLowerEdgeM"/> of the plate's lower edge), over 1 + <see cref="BeltJointShare"/>·(joint − 1), times
    /// size(I)·margin(r) as a turret's, on a plate joint (within <see cref="BeltJointM"/> of a butt or seam of plates
    /// <see cref="BeltPlateM"/> long and high from the row's corner [EST]) by <see cref="BeltJointK"/>, near a leak before
    /// (within <see cref="BeltRepeatM"/>: the plate loosened) by <see cref="BeltRepeatK"/>, behind a welded skin by
    /// <see cref="WeldedSkinK"/>, at most <see cref="BeltLeakMax"/>. A loosened plate defends at
    /// <see cref="LoosenedPlate"/> of itself.</summary>
    public double[] BeltLeakChance { get; init; } = [0.50, 0.25, 0.80];
    /// <summary>How far behind the plate the cell it leaks into begins, at most (its backing and the skin between) [EST].</summary>
    public double BeltBehindM { get; init; } = 2;
    public double BeltWaterlineM { get; init; } = 1;
    public double BeltLowerEdgeM { get; init; } = 1;
    public double[] BeltPlateM { get; init; } = [5, 2.5];
    public double BeltJointM { get; init; } = 0.2;
    public double BeltJointShare { get; init; } = 0.25;
    public double BeltJointK { get; init; } = 1.5;
    public double BeltRepeatM { get; init; } = 3;
    public double BeltRepeatK { get; init; } = 2;
    public double WeldedSkinK { get; init; } = 0.6;
    public double BeltLeakMax { get; init; } = 0.95;
    public double LoosenedPlate { get; init; } = 0.85;

    /// <summary>A leak's regime (13 §2.3 [FIT]): seep, moderate, major, lost by these shares, the worse two times (0.5 +
    /// size·margin), by <see cref="LeakJointK"/> on a joint and <see cref="LeakRepeatK"/> near a leak before; its opening
    /// into the cell behind, m², uniform in log space between each regime's pair. Damage control's rows (caulked, wedged,
    /// matted) and the reopening at speed wait for damage control.</summary>
    public double[] LeakRegimeShare { get; init; } = [0.55, 0.30, 0.12, 0.03];
    public double[] LeakRegimeM2 { get; init; } = [2e-4, 2e-3, 3e-3, 2.5e-2, 0.05, 0.2, 0.5, 2];
    public double LeakJointK { get; init; } = 1.6;
    public double LeakRepeatK { get; init; } = 1.5;

    /// <summary>A leak into a fuel tank or the double bottom (feed water, oil) fouls the nearest boiler or engine room's
    /// supply with this chance, for <see cref="FeedCasualtyMin"/> minutes, log-uniform (13 §2.3: Lion's port engine,
    /// Malaya's A boiler room [FIT]; the length [EST]).</summary>
    public double FeedCasualtyChance { get; init; } = 0.15;
    public double[] FeedCasualtyMin { get; init; } = [10, 60];

    /// <summary>Shock through the structure from a heavy hit that held on a belt, a barbette, a turret or a conning tower
    /// (docs/battle/shells-armour-damage.md E4; damage/13 §3.4 [EST]): per hit, times (I / NonPenImpulseRef)^0.7 to at most
    /// ShockSizeMax, the chances by the ship's shock grade: G0 the first (13's 1939-42 column, gear unsecured), G1 the
    /// second (its 1943- column, after the securing alterations), G2 and G3 the second times <see cref="ShockGradeK"/>'s.
    /// Zone A the struck structure and what's within <see cref="ShockZoneAM"/> of the hit, B within
    /// <see cref="ShockZoneBM"/>, C the ship. Rows: local power tripped (A), a section's power (B), the ship's power
    /// cascading out (C), a director's gyro (A and B), a rangefinder knocked out of adjustment (A). The power rows go by her
    /// battle load, a rate at each of <see cref="ShockLoadKw"/> (docs/battle/electrics.md EL6: electric-plant.md's anchors [EST],
    /// 13's columns moved to the loads of the ships behind them), times <see cref="ShockPowerGradeK"/> for how well her gear is
    /// secured (G1 about 13's 1943 column over its 1939-42 one, G2 and G3 half and a quarter of that). What's on the plant is
    /// worked by hand while it's off. How long each lasts: (share, low, high minutes) triples, log-uniform, a high of 0 for the
    /// rest of the battle; half of a local loss is a severed lead, mended in 20-60 min [EST], not a trip (electric-plant.md §7).</summary>
    public double[] ShockLoadKw { get; init; } = [100, 300, 1000, 5000];
    public double[] ShockLocalTrip { get; init; } = [0.25, 0.30, 0.40, 0.50];
    public double[] ShockSectionPower { get; init; } = [0.02, 0.04, 0.06, 0.15];
    public double[] ShockCascade { get; init; } = [0, 0.002, 0.005, 0.02];
    public double[] ShockPowerGradeK { get; init; } = [1, 0.45, 0.22, 0.11];
    public double[] ShockDirectorGyro { get; init; } = [0.12, 0.06];
    public double[] ShockRangefinder { get; init; } = [0.20, 0.12];
    public double[] ShockGradeK { get; init; } = [1, 1, 0.5, 0.25];
    public double ShockZoneAM { get; init; } = 12;
    public double ShockZoneBM { get; init; } = 40;
    public double[] LocalTripMin { get; init; } = [0.45, 0.17, 3, 0.05, 3, 15, 0.5, 20, 60];
    public double[] SectionPowerMin { get; init; } = [0.8, 1, 5, 0.2, 5, 20];
    public double[] CascadeMin { get; init; } = [0.9, 1, 5, 0.1, 5, 45];
    public double[] DirectorGyroMin { get; init; } = [0.7, 5, 30, 0.3, 30, 60];
    public double[] RangefinderMin { get; init; } = [0.5, 5, 20, 0.3, 120, 240, 0.2, 0, 0];

    /// <summary>The ship's own main battery shaking its breakers (13 §3.4, South Dakota's ABT): per 20 minutes of fire, by
    /// grade as the shock's columns, a section's power out round the firing mount (<see cref="SectionPowerMin"/>).</summary>
    public double[] OwnGunBreaker { get; init; } = [0.05, 0.02];

    /// <summary>A burst's single pieces (docs/battle/shells-armour-damage.md E1; damage/13 §2.5), walked on through the
    /// ship from the burst like a shell: an AP or common shell's nose slug, a blunt broken penetrator SlugCalibres of the
    /// calibre across, and the base plug, PlugCalibres across (Ralph Talbot's 8" plugs 5.6" across), both of
    /// PieceQuality (a plate is that share as hard to them as to a whole shell) [EST]; slower than PieceMinMs a piece
    /// falls where it is.</summary>
    public double SlugCalibres { get; init; } = 0.75;
    public double PlugCalibres { get; init; } = 0.7;
    public double PieceQuality { get; init; } = 0.6;
    public double PieceMinMs { get; init; } = 30;

    /// <summary>E2: a shell that holed a plate in pieces (holed, shattered through, or broken just over the limit) bursts
    /// weakly at the plate: its fragments (E1's field) at this share of a full burst's, from just behind the plate at its
    /// pieces' speed, no blast and no fire (damage/16 §4.3: "about 0.15×"). Into an enclosed turret or its barbette, a
    /// flash source for the magazine as a burst there is (Seydlitz at Dogger Bank).</summary>
    public double BrokenShare { get; init; } = 0.15;

    /// <summary>E3, spall behind a plate that held (damage/14): a heavy shell (the plate under SpallRoofTD of its
    /// calibre) glancing off a turret roof drives it in with this chance (Dunkerque, one case [EST]); charges in a cloud's
    /// way (a gunhouse, a working chamber, a handling room, a magazine) light with SpallFlashChance at severity 0.5 and up
    /// (14 §6.3 [EST]; in proportion below, the ramp the code's), a flash source for the magazine chain as E2's pieces
    /// are (MagazineFlashChance in a magazine, StationLightChance at a station of a train); a boundary of SpallStopMm or more stops
    /// the flakes unless THOR lets them through (14 §4.3). What a flake or the big piece must carry to harm a part, J, by
    /// its kind (as PartVital's list), and a space's vitals (pipes, cables, gauges) [EST, 14 §5.2: instrument or sight
    /// ~100 J, cable or pipe ~500 J, a machine's casing ~5 kJ].</summary>
    public double SpallRoofTD { get; init; } = 0.4;
    public double SpallRoofChance { get; init; } = 0.3;
    public double SpallFlashChance { get; init; } = 0.2;
    public double SpallStopMm { get; init; } = 5;
    public double[] PartFragilityJ { get; init; } = [100, 100, 500, 100, 5000, 100, 100, 5000, 5000, 5000, 5000, 500, 5000, 500, 5000, 5000, 500, 500, 500, 500, 100];
    public double RoomFragilityJ { get; init; } = 500;

    /// <summary>Fire: a burst's chance by the shell's kind (AP, common, HE; 08 §3.9's WWII bursts), as a rate times its
    /// filler's fire over <see cref="FireFillerRef"/> (damage/12 §4.1: TNT's, the WWII shells' the chances were read from;
    /// black powder 4 times it), times the fire load where it bursts over
    /// <see cref="FireStartLoadMJm2"/> (the space's, from the design's outfit: docs/battle/fire.md B0; at most
    /// <see cref="FireStartLoadCap"/>; 560 MJ/m² reads a Great War messdeck as Fire v0's hull did, 0.8), times the burst's
    /// size (0.5 + 0.5 times the cube root of W over 10 kg, at most 1.5), and this share when it bursts outside; the seat
    /// it lights, MW by kind (damage/17 §1: HE 0.1-0.5 MW [EST]; fire_ref.py's SHELL_Q0); fragments reaching a mount's
    /// ready ammunition light it with this chance, its seat that.</summary>
    public double[] FireChance { get; init; } = [0.15, 0.30, 0.45];
    public double FireFillerRef { get; init; } = 0.25;
    public double FireStartLoadMJm2 { get; init; } = 560;
    public double FireStartLoadCap { get; init; } = 2;
    public double[] FireSeatMW { get; init; } = [0.1, 0.4, 0.3];
    public double FireOutsideShare { get; init; } = 0.4;
    /// <summary>A burst outside lights the weather deck only this close under its top, m, or above it (one on the side
    /// lower down lights nothing).</summary>
    public double FireDeckBurstM { get; init; } = 0.5;
    /// <summary>A burst outside the hull up to this high over its section's weather deck showers it with its burning pieces
    /// and products (as one outside), m [EST: a deckhouse's tier or two] (fire.md B5).</summary>
    public double FireDeckReachM { get; init; } = 5;
    public double ReadyAmmoFireChance { get; init; } = 0.3;
    public double ReadyAmmoSeatMW { get; init; } = 1;

    /// <summary>What a turret or barbette that held does (docs/battle/shells-armour-damage.md E4; damage/13 §1.4
    /// <c>turret_nonpen</c>): by where it struck (rows: exposed barbette near the ring, barbette at or under the deck,
    /// face, side and rear, roof), the chances of a jam in train, stiff, one gun out, sights out and a stun with nothing
    /// lasting [FIT], times size(I) = min(<see cref="NonPenSizeMax"/>, (I / <see cref="NonPenImpulseRef"/>)^0.5) and
    /// margin(r) = clamp(1.3 − 0.3·r, 0.4, 1), r the plate over what the shell beats there (the stun only by half of
    /// them); a nose-fuzed shell bursting on it by <see cref="TurretBurstK"/>; a barbette under <see cref="ThinTurretMm"/> by
    /// <see cref="ThinBarbetteK"/> (Savo, Boise).</summary>
    public double NonPenImpulseRef { get; init; } = 4e5;
    public double NonPenSizeMax { get; init; } = 1.15;

    /// <summary>A belt that held: the struck plate and its bay, what a shell drives in (<c>NonPen.BayKg</c>, <c>BeltSizeK</c>): about
    /// this many tonnes for the record's belts [SRC damage/13 §3.4 and nonpen_ref.py: "struck plate and its bay (50-150 t)", 100 t,
    /// a 15″'s 4×10⁵ N·s at 4 m/s], which were of about this thickness, mm [EST: Lion's 229, Moltke's 270, Derfflinger's 300,
    /// Grosser Kurfürst's and Markgraf's 350; the cases of 13 §2.1]; and the skin, backing and frames behind each m² of plate, kg
    /// [EST: a 16-25 mm skin, 50-100 mm of teak, the frames; 13 §2.2].</summary>
    public double BeltBayT { get; init; } = 100;
    public double BeltBayRefMm { get; init; } = 280;
    public double BeltBayStructureKgM2 { get; init; } = 300;
    public double[] TurretNonPen { get; init; } =
    [
        0.38, 0.06, 0.05, 0.03, 0.10,
        0.22, 0.10, 0.03, 0.00, 0.05,
        0.14, 0.04, 0.33, 0.08, 0.15,
        0.12, 0.04, 0.12, 0.12, 0.08,
        0.08, 0.02, 0.22, 0.30, 0.15,
    ];
    public double[] TurretBurstK { get; init; } = [0.6, 0.8, 0.8, 1.5, 1.2];
    public double ThinTurretMm { get; init; } = 152;
    public double ThinBarbetteK { get; init; } = 1.5;

    /// <summary>A jam's cause by where it struck (rows as <see cref="TurretNonPen"/>'s: debris, deck, ring shares), and
    /// how long each lasts, minutes, log-uniform: debris cleared by the crew, deck or glacis cut free; the ring
    /// distorted is for the battle (13 §1.3: 44% of jams last it). Stiff trains at <see cref="StiffTrain"/> of its
    /// rate, for the battle with <see cref="StiffBattleShare"/>, else <see cref="StiffMin"/>; a gun out likewise; a stun
    /// <see cref="StunS"/> seconds.</summary>
    public double[] JamCause { get; init; } =
    [
        0.45, 0.10, 0.45,
        0.20, 0.55, 0.25,
        0.35, 0.05, 0.60,
        0.50, 0.00, 0.50,
        0.60, 0.00, 0.40,
    ];
    public double[] JamDebrisMin { get; init; } = [3, 40];
    public double[] JamDeckMin { get; init; } = [60, 600];
    public double StiffTrain { get; init; } = 0.4;
    /// <summary>A gunhouse worked by hand, its power off (<see cref="HandReload"/>: damage-research/02, a reload 2-4 times
    /// as long, its hoists too [UNCERTAIN: no published figure]): the power at its cranks, W, six men at 100 W (06's hand
    /// fallback), the share its gears pass [EST: no source gives men, ratio or rate for any heavy turret], and its rollers'
    /// friction [EST]; 0.08°/s on a 606 t turret (electric-plant.md EL4: 0.04-0.08 over 500 t).</summary>
    public double HandTrainW { get; init; } = 600;
    public double HandGearShare { get; init; } = 0.5;
    /// <summary>Past this list a gunhouse by hand trains at this share (electric-plant.md EL4), and how long an electro-hydraulic
    /// one stands on its brakes before its hand gear is engaged, s [EST: a few minutes, not sourced].</summary>
    public double HandListDeg { get; init; } = 5;
    public double HandListShare { get; init; } = 0.5;
    public double HandChangeoverS { get; init; } = 180;
    /// <summary>Past this list a steam-hydraulic turret's training engines stop and she trains by hand [EST: Renown's stopped at
    /// angles "far less than the designed failure angle", no figure; electric-plant.md appendix f].</summary>
    public double HydraulicListDeg { get; init; } = 10;
    /// <summary>What a loss of power does to the fire control (docs/battle/electrics.md EL5): a table with a motor worked by hand
    /// reads slower by this (the Dreyer's "7 (+1 if motor breaks)": [EST]); gyros take this long to settle once the power's back,
    /// min (electric-plant.md: 5-20 after a short outage [EST]).</summary>
    public double TableHandLatency { get; init; } = 1.5;
    /// <summary>A generating set's space this full of water and the set's out (docs/battle/electrics.md EL7) [EST].</summary>
    public double GeneratorFloodShare { get; init; } = 0.3;
    public double GyroSettleMin { get; init; } = 10;
    public double RollerFriction { get; init; } = 0.007;
    public double HandReload { get; init; } = 3;
    public double StiffBattleShare { get; init; } = 0.5;
    public double[] StiffMin { get; init; } = [20, 180];
    public double GunOutBattleShare { get; init; } = 0.5;
    public double[] GunOutMin { get; init; } = [30, 240];
    public double[] StunS { get; init; } = [10, 120];

    /// <summary>The crew stunned by a heavy hit that held, with a lasting outcome on a turret (a stun with nothing
    /// lasting is the table's own), or on a conning tower (13 §3.4 [FIT]), times the shock's (I / NonPenImpulseRef)^0.7 to
    /// at most <see cref="ShockSizeMax"/>: out <see cref="StunS"/> seconds, and with <see cref="KeyManShare"/> a key man
    /// out <see cref="KeyManMin"/> minutes [EST: "5+ min"].</summary>
    public double ShockSizeMax { get; init; } = 1.3;
    public double TurretStunChance { get; init; } = 0.6;
    public double TowerStunChance { get; init; } = 0.7;
    public double KeyManShare { get; init; } = 0.1;
    public double[] KeyManMin { get; init; } = [5, 30];


    /// <summary>The ammunition trains (docs/battle/magazines.md V2; research/simulation/damage-research/10 §3), by a
    /// station's kind [gunhouse, working chamber, casemate, handling room]:
    /// <list type="bullet">
    /// <item>StationLightChance: a burst, its spall or its gas at a station lights each charge lying there with this
    /// chance, the station if any lights (<c>Magazines.LightChance</c>): fitted at V8 to the record's turret and barbette
    /// bursts, 1914-16, about 9 lit in 12 (Seydlitz, Derfflinger C and D, Lion Q, the three battlecruisers, Blücher,
    /// Malaya's battery; not Princess Royal's or Tiger's X) with ~2 charges a station [EST, 10 §3.2];</item>
    /// <item>the doors and the charges lying at the stations are the side's flash discipline's
    /// (<see cref="FlashDisciplines"/>, V5).</item>
    /// </list></summary>
    public double[] StationLightChance { get; init; } = [0.5, 0.5, 0.5, 0.5, 0.5];

    /// <summary>A magazine alight, as a source for the gas network (docs/battle/explosions.md, magazines.md V3; research/
    /// simulation/damage-research/10 §6):
    /// <list type="bullet">
    /// <item>MagazineHeatKeep: the share of the impetus left as pressure in a cold steel room [EST: losses, mixing].</item>
    /// <item>MagazinePackageR [bag, magazine case, brass case, tank]: how many neighbours one burning charge lights in its
    /// package before it burns out, a branching process, times its propellant's Sensitivity (docs/battle/magazines.md
    /// "Too safe" [EST, until research/REQUESTS.md's 2026-11-05 answers]: magazine case 32, brass 28, tank 24 on cordite, so
    /// 10 §1.3's fits of 1.4 and 1.2 for 1942's cool propellants at 10 §1.2's about 20 times less sensitive); bags alone
    /// light together, within MagazineBagSpreadS of the flash [EST: 0.2-1 s].</item>
    /// <item>The way out: the magazine's door or scuttle to its handling room gives at MagazineScuttleKPa [EST, 10 §6:
    /// 40 kPa]; a gunhouse's roof at MagazineRoofShare of its lift [EST, 10 §2.3: 0.3-0.5], the gunhouse itself at its
    /// lift (<see cref="Fleetwright.Sim.Ships.ShipClass.LiftKPa"/>); either opens its trunk, MagazineTrunkShare of the
    /// barbette's bore [EST, 10 §2.2: 2-6 m² for a heavy turret]; a mount without a barbette has its hoist,
    /// MagazineHoistM2 [EST], at the scuttle's pressure. Its other boundaries give as any boundary does, at their own plate.</item>
    /// </list></summary>
    /// <summary>The magazines' flooding (docs/battle/magazines.md V6; research 10 §4): a flash in a train orders its
    /// magazine flooded, the order and the walk to the valves the median MagazineOrderS later, lognormal of sigma
    /// MagazineOrderSigma, within MagazineOrderRangeS [EST: research 11 §2.2]. With the space over the magazine in smoke the
    /// men get through with MagazineThroughChance, in MagazineThroughS, or are driven back until it clears [EST: research 11
    /// recommendation 3, Seydlitz through; Liberté, Imperatritsa Mariya partly not]. Its valves fill it in FireMagazineFloodS;
    /// sprinklers, where fitted, wet MagazineSprinkleShare of the stow in MagazineSprinkleS [EST].</summary>
    public double MagazineOrderS { get; init; } = 120;
    /// <summary>A magazine this full has no dry layer left. Under it, what's dry over the water can still go up (the user,
    /// 2026-11-05; Leonardo da Vinci, flooding "almost completed", lost to her unflooded top layer; research 11 §2.3).</summary>
    public double MagazineFullShare { get; init; } = 0.995;
    public double MagazineOrderSigma { get; init; } = 0.6;
    public double[] MagazineOrderRangeS { get; init; } = [30, 360];
    /// <summary>How far a side's men will go for the rate of fire (docs/battle/magazines.md; the user, 2026-11-05), a doctrine
    /// of its own: the settings on the launch screen, each a share from the safest <see cref="FlashDisciplines"/> row (0) to
    /// the last (1), read between the rows. Not given, a ship's doctrine says.</summary>
    public StupidityStep[] Stupidity { get; init; } =
    [
        new("safe", 0), new("careful", 0.25), new("drill", 0.5), new("hurried", 0.75), new("rate first", 1),
    ];
    public double MagazineThroughChance { get; init; } = 0.4;
    public double[] MagazineThroughS { get; init; } = [180, 900];
    public double MagazineSprinkleS { get; init; } = 60;
    public double MagazineSprinkleShare { get; init; } = 0.95;
    public double MagazineHeatKeep { get; init; } = 0.5;
    /// <summary>A ragged opening's discharge coefficient, for any explosion's gas [EST].</summary>
    public double GasVentCd { get; init; } = 0.7;
    /// <summary>Charges lit by hot gas (GasNetwork.Ignite; research 15 §3.1, docs/battle/explosions.md EX6b): a propellant's surface lights
    /// at ChargeIgniteK [SRC 460-500 K, AD0472135], reached when Σq²·dt passes ChargeDose, (kW/m²)²·s [INFERRED: (π/4)·kρc·(480−300)²
    /// for cordite, within ~50% of conduction from 550 K up], q = ChargeGasW·(T−T_s) + GasEmissivity·σ·(T⁴−T_s⁴) onto it [EST: h 20-60
    /// in a space, 200 in a jet through a door; emissivity 0.3].</summary>
    public double ChargeIgniteK { get; init; } = 480;
    public double ChargeDose { get; init; } = 13_900;
    public double ChargeGasW { get; init; } = 40;
    public double GasEmissivity { get; init; } = 0.3;
    public double[] MagazinePackageR { get; init; } = [0, 32, 28, 24];
    public double MagazineBagSpreadS { get; init; } = 0.5;
    public double MagazineScuttleKPa { get; init; } = 40;
    public double MagazineRoofShare { get; init; } = 0.4;
    public double MagazineTrunkShare { get; init; } = 0.05;
    public double MagazineHoistM2 { get; init; } = 0.25;
    /// <summary>A part thrown off her by her gas (docs/visuals/destruction.md decision 2: a record for the screens): its weight
    /// is its plating's (its box's surface at its plate) times ThrownWeightK for what's in and on it [EST], and the gas under its
    /// footprint lifts it as the gunhouses' rule does; it leaves at the speed the excess gives it over its own height, at most
    /// ThrownMostMs [EST: Queen Mary's turret roof, seen ~ 100 m up].</summary>
    public double ThrownWeightK { get; init; } = 2;
    public double ThrownMostMs { get; init; } = 60;
    /// <summary>The moment on her hull as shares of shipgen's design moment (docs/battle/explosions.md EX3): still water, the
    /// waves in a seaway [EST, 07 §3.1].</summary>
    public double[] GirderMoment { get; init; } = [0.35, 0.6];
    /// <summary>What's vertical and in phase of an explosion's impulse on her hull (HullGirder.Whip) [EST: 0.2 gives Lion 0.2 of a
    /// design moment from 20 t of cordite in a second and about 0.6 from her bags' whole rush; to the research, EX5's bubble will
    /// test it].</summary>
    public double GirderWhipK { get; init; } = 0.2;
    /// <summary>The sea on her girder is the wind's share of this (a moderate gale) [EST].</summary>
    public double GirderSeawayMs { get; init; } = 15;
    /// <summary>What breaks within this share of her length from an end takes the end off, and she may live (07 §3.2).</summary>
    public double GirderEndShare { get; init; } = 0.12;
    /// <summary>The longest an explosion's gas runs, s, from the newest explosion in her (docs/battle/workers.md ET3).</summary>
    public double GasRunS { get; init; } = 180;
    /// <summary>A ship's gas is stepped on this lattice of world time, ms, and what it did lands on her each time (docs/battle/workers.md
    /// ET, decision 1): a divisor of <see cref="FloodMs"/>.</summary>
    public int GasSliceMs { get; init; } = 100;
    /// <summary>A space whose gas is within this of the atmosphere, kPa, with no load on its walls, leaves her gas's stepped set: its
    /// episode over (docs/battle/workers.md ET, decision 4) [EST].</summary>
    public double GasLeaveKPa { get; init; } = 1;
    /// <summary>How a side's crews handle charges (docs/battle/magazines.md V5, decision 2; research/simulation/
    /// damage-research/10 §3): a doctrine row names one (<see cref="DamageControlDoctrine.Flash"/>).
    /// <list type="bullet">
    /// <item><b>safe:</b> interlocked doors and revolving scuttles, never open through (the RN from 1917, KGV's, the USN's
    /// later); half a charge a gun at a station; the hoists slower for their interlocks (KGV, Prince of Wales).</item>
    /// <item><b>drill:</b> the flash doors in the turret's train don't stop a burning charge (10 §3.1, §3.3: "too weak to
    /// resist the pressure" [SRC: Brown]; the record's flames ran the train, Seydlitz, Derfflinger, Lion's Q), so the flame
    /// goes down to the handling room; the magazine's own door opens as the charge passes, about 10% of the time, and holds
    /// when shut (Lion's buckled and held). A casemate's hoist 20% [EST], in series with the magazine's door, 2% (Kent, §5:
    /// the flash into the passage, stopped at the shut door). About a charge a gun at each station [SRC: Brown, 8 in a twin
    /// turret's train in action].</item>
    /// <item><b>rate first:</b> doors propped or removed (the BCF, Seydlitz's connecting door), charges stacked at the
    /// stations, the magazine cases' lids off in the magazine (10 §6.2's BCF anchor; whether the lids came off in the
    /// magazine or only in the handing room is 10 §8's open question, Friedman against Brown) [EST]; the hoists hardly
    /// wait.</item>
    /// </list>
    /// DoorOpen by the station above the door [gunhouse, working chamber, casemate, handling room, passage], the door into a
    /// magazine always the magazine's own (a handling room's) and a casemate's hoist before it; StationCharges a gun;
    /// LidsOff the share of a magazine's stow lying open; HoistShare the hoists' sustained reload over the drill's
    /// (fire-control F6d's <c>DesignerPlaceholders.HoistShare</c>, 1.5, is drill's); StackShare the share of a mount's
    /// rounds stacked out of the magazine, in her working chamber, handling room and passage (research 10 §3.2, §7: 20-40%
    /// on rate first [EST]; the 1913 outfit's surplus, Bulwark's passages); LoadShare a PLACEHOLDER on the gun crew's battle
    /// factor (<see cref="GunneryCrew.Load"/>), never below the drill reload: rate first's 1/1.2 takes a trained crew to the
    /// drill, about 15% faster [GUESS, the user's choice 2026-11-05: to be backed by research or by play; magazines.md "The
    /// stack and Stupidity"]. Rows from the safest up: a side's <see cref="Stupidity"/> reads between them.</summary>
    public FlashDiscipline[] FlashDisciplines { get; init; } =
    [
        new() { Name = "safe", DoorOpen = [0, 0, 0, 0, 0], StationCharges = 0.5, LidsOff = 0, HoistShare = 1.7, StackShare = 0, LoadShare = 1 },
        new() { Name = "drill", DoorOpen = [1, 1, 0.2, 0.1, 0.1], StationCharges = 1, LidsOff = 0, HoistShare = 1.5, StackShare = 0, LoadShare = 1 },
        new() { Name = "rate first", DoorOpen = [1, 1, 0.5, 1, 1], StationCharges = 2, LidsOff = 1, HoistShare = 1.0, StackShare = 0.3, LoadShare = 0.8333333333333334 },
    ];
    public int MagazineLossMs { get; init; } = 60_000;

    /// <summary>Casualties (docs/battle/shells-armour-damage.md E6; damage/16): men, not area. Each group of men in reach
    /// (a cell's or a part's battle crew, at its points) takes the burst's pieces that still carry
    /// <see cref="ManStopJ"/> there (E1's sprays, through the plate between) on a man's <see cref="ManAreaM2"/>, times the
    /// people's flux scale <see cref="CasualtyS"/> (13's free field is 1, and stays 1 for parts: ricochets, debris and
    /// small pieces inside a steel ship [FIT, 16 §4.2]); a burst on a plate throws <see cref="ContactShare"/> of them its
    /// way. A share of the men by where they are (<see cref="CoverRoom"/> by room kind, <see cref="CoverPart"/> by
    /// component kind, <see cref="CoverMount"/> for a gunhouse, a casemate and an open mount) sees the burst; the rest
    /// take <see cref="ShieldedShare"/> of its flux [EST, 16 §4.1]. P(casualty) = 1 − e^(−λ), P(killed) = 1 − e^(−qλ),
    /// q <see cref="CasualtyQ"/> [FIT].</summary>
    public double CasualtyS { get; init; } = 8.7;
    public double CasualtyQ { get; init; } = 0.08;
    public double ManStopJ { get; init; } = 80;
    public double ManAreaM2 { get; init; } = 0.5;
    public double ContactShare { get; init; } = 0.5;
    public double ShieldedShare { get; init; } = 0.1;
    /// <summary>The share of the men who see the burst, by room kind (Stores ... Hangar): flats and stores 0.6, magazines
    /// and handling rooms 0.45, machinery and the steering gear 0.3 (16 §4.1 [EST]).</summary>
    public double[] CoverRoom { get; init; } = [0.6, 0.6, 0.6, 0.45, 0.3, 0.3, 0.3, 0.3, 0.6, 0.6, 0.6, 0.6, 0.6, 0.45, 0.6];
    /// <summary>... by component kind (Main ... Searchlight; a mount's own by <see cref="CoverMount"/>): a station (a bridge,
    /// a director, the conning tower) 0.7, a barbette's handling crew 0.45, the open (AA, tubes, masts, flight deck,
    /// searchlights) 0.8.</summary>
    public double[] CoverPart { get; init; } = [0.45, 0.45, 0.8, 0.8, 0.45, 0.7, 0.7, 0.8, 0.8, 0.6, 0.6, 0.8, 0.3, 0.3, 0.3, 0.3, 0.8, 0.8, 0.6, 0.6, 0.8];
    /// <summary>... a mount's: an enclosed gunhouse (breeches, cradles, rammers), a casemate, an open or shielded mount.</summary>
    public double[] CoverMount { get; init; } = [0.45, 0.6, 0.8];
    /// <summary>Blast on people (16 §4.5; 11): in a closed space by the pressure its boundaries felt (E5), killed 50% at
    /// <see cref="BlastKillMPa"/> (Bowen; lognormal σ <see cref="BlastKillSigma"/>), out of action 50% at
    /// <see cref="BlastHurtMPa"/> (σ <see cref="BlastHurtSigma"/>); in the open killed within <see cref="OpenKillK"/>·W^⅓,
    /// a share <see cref="OpenHurtShare"/> hurt out to <see cref="OpenHurtK"/>·W^⅓ (W the filler's TNT kg).</summary>
    public double BlastKillMPa { get; init; } = 0.42;
    public double BlastKillSigma { get; init; } = 0.174;
    public double BlastHurtMPa { get; init; } = 0.12;
    public double BlastHurtSigma { get; init; } = 0.5;
    public double OpenKillK { get; init; } = 1.3;
    public double OpenHurtK { get; init; } = 3.2;
    public double OpenHurtShare { get; init; } = 0.5;
    /// <summary>The shell's own way (16 §4.3): the men in its lane (a calibre across and <see cref="LaneManM"/> either side,
    /// at a man's height) are killed; each plate it gets through throws the debris 14 §3.1 measured (TNO: 0.9 of the hole,
    /// in the spall cloud's geometry and flakes, in place of 16's disc [EST]), striking as spall does. Spall and debris
    /// strike people by 14 §5.1's flux, no flux scale, q <see cref="DebrisQ"/> (the pieces are heavy: 16's q_sec
    /// [EST]).</summary>
    public double LaneManM { get; init; } = 0.25;
    public double DebrisQ { get; init; } = 0.35;
    /// <summary>Propellant flash (16 §4.6 [FIT]): the killed and wounded shares of the men it reaches, a turret's train
    /// (Derfflinger's C, Seydlitz's after turrets) and an open casemate battery (Malaya's).</summary>
    public double[] FlashTurret { get; init; } = [0.92, 0.06];
    public double[] FlashBattery { get; init; } = [0.54, 0.32];
    /// <summary>The wounded (16 §4.8 [EST]): this share out for the action, the rest back at their station after first aid,
    /// in [min, max] minutes.</summary>
    public double WoundedOutShare { get; init; } = 0.45;
    public double[] WoundedBackMin { get; init; } = [15, 45];

    /// <summary>Near misses (docs/battle/shells-armour-damage.md E7; damage/15): a shell that misses bursts in the water,
    /// and the ships whose waterplane lies within max(<see cref="NearMissSplinterK"/>·W^⅓, <see cref="NearMissShockK"/>·√W)
    /// m of it (W the filler's TNT kg) take a near miss: 15·W^⅓ is where its splinters stop hitting exposed men (15 §6.1),
    /// 7.5·√W where its shock falls under 0.03. A shell meeting the sea flatter than <see cref="WaterRicochetDeg"/> to the face
    /// it meets skips off it (E7's ricochet, Sim.Combat's <c>WaterSkip</c>; research damage-research/16-water-ricochet.md):
    /// the sea's faces 5 m and longer tilt the water it meets, by their slope times <see cref="WaterRicochetSeaK"/> (0 a flat
    /// sea); it keeps exp(−(θ/<see cref="WaterRicochetKeptDeg"/>)^<see cref="WaterRicochetKeptPower"/>) of its speed; it leaves
    /// the face at a lognormal angle (σ <see cref="WaterRicochetExitSigma"/>) about <see cref="WaterRicochetExitDeg"/> +
    /// <see cref="WaterRicochetExitShare"/> × the angle it met it at, capped at <see cref="WaterRicochetExitMaxDeg"/>; it turns
    /// <see cref="WaterRicochetRightDeg"/> to its rifling's side, ± <see cref="WaterRicochetAcrossDeg"/>, widened by the speed
    /// lost past <see cref="WaterRicochetWildKept"/> kept; it leaves yawed by the pitch that turned it and |N(0,
    /// <see cref="WaterRicochetYawDeg"/>)|, its drag × (1 + <see cref="WaterRicochetYawDragK"/>·ψ²) as the yaw dies away over
    /// <see cref="WaterRicochetYawCalibres"/>; at most <see cref="WaterRicochetSkips"/> times (0: it stops at the water, v0's).
    /// A nose fuze fires on the graze when the sea meets it at <see cref="WaterGrazeNoseMs"/> or more; a base fuze is started
    /// by the graze's deceleration (half its section wetted at <see cref="WaterGrazeCd"/>) against
    /// <see cref="WaterGrazeFuzeG"/> for a fuze started by 0.07 calibres of plate, and bursts its delay on. All [EST] from 16's
    /// recommendations R1-R5. Fragments in water slow 1/e every <see cref="WaterDragL1"/>·m^⅓ m (13 §2.3). Splinters through
    /// the side within <see cref="NearMissBandM"/> of the waterline hole it, each <see cref="SplinterHoleK"/> times the
    /// fragment's presented area (15 §6.3 [EST]).</summary>
    public double NearMissSplinterK { get; init; } = 15;
    public double NearMissShockK { get; init; } = 7.5;
    public double WaterRicochetDeg { get; init; } = 9;
    public int WaterRicochetSkips { get; init; } = 4;
    public double WaterRicochetSeaK { get; init; } = 1;
    public double WaterRicochetKeptDeg { get; init; } = 8.5;
    public double WaterRicochetKeptPower { get; init; } = 2.3;
    public double WaterRicochetExitDeg { get; init; } = 5;
    public double WaterRicochetExitShare { get; init; } = 0.5;
    public double WaterRicochetExitSigma { get; init; } = 0.6;
    public double WaterRicochetExitMaxDeg { get; init; } = 35;
    public double WaterRicochetRightDeg { get; init; } = 5;
    public double WaterRicochetAcrossDeg { get; init; } = 4;
    public double WaterRicochetWildKept { get; init; } = 0.6;
    public double WaterRicochetYawDeg { get; init; } = 3;
    public double WaterRicochetYawCalibres { get; init; } = 2000;
    public double WaterRicochetYawDragK { get; init; } = 15;
    public double WaterGrazeNoseMs { get; init; } = 17;
    public double WaterGrazeCd { get; init; } = 0.3;
    public double WaterGrazeFuzeG { get; init; } = 2400;
    public double WaterDragL1 { get; init; } = 0.3;
    public double NearMissBandM { get; init; } = 1;
    public double SplinterHoleK { get; init; } = 1.3;
    /// <summary>A near miss's shock (E7; damage/15 §3, §6.4): the near-miss shock factor NSF = √W/R·(1 + sin a)/2·
    /// √(1 − e^(−2Δt/θ)) (lb, ft; Cole's θ, the surface's reflection cutting the pulse off) at the nearest wetted point,
    /// at least <see cref="ShockWetM"/> down [EST]. Its bands (<see cref="NearShockBands"/>, fitted to the British bomb
    /// near misses of 1939-41 [FIT]): 0.03 fragile gear (breakers trip, each mount's and director's by its own NSF, and
    /// the directors' gyros, for <see cref="NearTripMin"/>), 0.08 machinery mounts and castings (a machinery space's gear
    /// damaged), 0.2 the hull's seams (shafts strained; the whole ship's breakers by her machinery spaces' NSF, White
    /// Plains' 0.3-0.6: E7's fix, 2026-10-20), 0.45 plating buckled (shafts and thrusts out of line, the machinery
    /// again), 1.0 plating split. Each happens with a chance rising across its band from 0 to 1 [EST]. The
    /// gear's edges are times the ship's shock grade's <see cref="NearShockGradeK"/> (G0 the record's cast-iron fittings,
    /// G1 shock-hardened: 15 §6.5's ×2 [EST]), the structure's not. The seams leak by r(D) (damage/17 §3.1: D = 5·NSF,
    /// times <see cref="ShockPlateMm"/> over the plate: the bands are a destroyer's bottom's [EST]), over the shell and
    /// the transverse bulkheads where D is past the weep; at D 5 the nearest plate is holed as a contact burst's. A burst
    /// within <see cref="SternShare"/> of the length from the stern shakes the rudders, shafts and propellers there by
    /// their own NSF, as the structure.</summary>
    public double ShockWetM { get; init; } = 0.5;
    public double[] NearShockBands { get; init; } = [0.03, 0.08, 0.2, 0.45, 1.0];
    /// <summary>The whole ship's power tripping by a near miss, across this band of the NSF where her plant stands [EST: 15
    /// §3.3's White Plains case, a 46 cm burst under the bilge, at the rates the hull's 0.2-0.45 gave it].</summary>
    public double[] NearPlantTrip { get; init; } = [0.16, 0.25];
    public double[] NearShockGradeK { get; init; } = [1, 2, 3, 4];
    public double[] NearTripMin { get; init; } = [1, 1, 5];
    public double ShockPlateMm { get; init; } = 9;
    public double SternShare { get; init; } = 0.15;

    /// <summary>Steering lost at the steering gear or the rudder jams the rudder where it is with this chance (a ship
    /// that circles); else it trails amidships, the helm gone.</summary>
    public double RudderJamChance { get; init; } = 0.5;

    // ------------------------------------------------------------------ fire, flooding, going down (fighting.md 4.3b)
    // damage-model-research.md §3.5, §3.6, §8.4, §8.5, §11: v0, deliberately simple (Flooding, Fires)

    /// <summary>A wet or burning ship's flooding and fire step, ms, on a grid of world time; once its water has settled
    /// (it changed by under <see cref="FloodIdleT"/> in a step) and nothing burns, every <see cref="FloodIdleMs"/>.</summary>
    public int FloodMs { get; init; } = 1000;

    public int FloodIdleMs { get; init; } = 30_000;
    public double FloodIdleT { get; init; } = 0.05;
    /// <summary>The share of her displacement her water may move in one step while it isn't settled: the step is the
    /// longest (up to <see cref="FloodIdleMs"/>) that keeps to it at the last step's rate (docs/battle/coarse.md J6); 0
    /// steps it every <see cref="FloodMs"/> as before.</summary>
    public double FloodSteadyShare { get; init; } = 1e-4;
    /// <summary>The same share in the coarse tier (docs/battle/coarse.md J6), and the shortest step her water takes there
    /// while it moves, ms: the same model at longer steps, for results roughly right, not the same. Water pouring through
    /// a wrecked ship's spaces moves far more than any share a second, whether or not her total changes. A step due at
    /// once (a hit, damage control) still is.</summary>
    public double FloodSteadyShareCoarse { get; init; } = 1e-3;
    public int FloodCoarseMs { get; init; } = 3000;
    /// <summary>How often a burning ship's fires step in the coarse tier, ms (every <see cref="FloodMs"/> in fine): the
    /// model's rates and chances go by the step's length, and a space takes minutes to flash over (docs/battle/coarse.md).</summary>
    public int FireCoarseMs { get; init; } = 5000;

    /// <summary>The discharge coefficient of every opening water comes through (Cd·A·√(2g·head)).</summary>
    public double FloodCd { get; init; } = 0.6;

    /// <summary>The openings between neighbouring cells, m²: within a room (open), through an intact bulkhead or deck
    /// (glands, pipes, doors: the leaks), through one a burst tore, and through a deck under the sea outside (the Lützow
    /// rule: the spaces over it are no longer tight). A cell open to the weather takes the sea through this share of its
    /// deck once the deck is under (hatches, vents, skylights).</summary>
    public double FloodOpenM2 { get; init; } = 1;
    public double FloodLeakBulkheadM2 { get; init; } = 0.0005;
    public double FloodLeakDeckM2 { get; init; } = 0.0005;
    public double FloodTornM2 { get; init; } = 0.05;
    public double FloodSunkDeckM2 { get; init; } = 0.3;
    public double FloodWeatherShare { get; init; } = 0.01;

    /// <summary>A room is out of action once its cells hold this share of their capacity (machinery stops, a magazine
    /// can't serve its guns).</summary>
    public double RoomFloodedShare { get; init; } = 0.5;

    /// <summary>A cell's free surface counts in full once its water is this share from dry and from full, less nearer
    /// either (the water can't run across as the ship heels).</summary>
    public double FreeSurfacePocket { get; init; } = 0.1;

    /// <summary>Shallow water pools at the low side (09 §2.5): its free surface no more than its volume × a third of the
    /// breadth over tan of the heel, the heel taken as at least this, degrees (upright, the pool's side isn't yet chosen)
    /// (docs/battle/damage-control.md DC9) [EST].</summary>
    public double FreeSurfacePoolMinDeg { get; init; } = 2;

    /// <summary>The heel comes on toward what the water gives with this time constant, s (a ship lolls over its rolls,
    /// not at once).</summary>
    public double HeelLagS { get; init; } = 30;

    /// <summary>A ship capsizes past this heel, degrees (damage-model-research.md §8.4: 20-30°).</summary>
    public double CapsizeHeelDeg { get; init; } = 25;

    /// <summary>How long a ship takes to go under once it founders or capsizes, ms (a magazine:
    /// <see cref="MagazineLossMs"/>).</summary>
    public int FounderMs { get; init; } = 600_000;
    public int CapsizeMs { get; init; } = 180_000;

    // ------------------------------------------------------------------ leaks with structure (docs/battle/damage-control.md DC1)
    // damage/17 §4-§7, 09 §2.2-§2.4

    /// <summary>A boundary's rating, the head across it it takes before it gives way, as a multiple of the head of water
    /// from its lowest point up to its top (a bulkhead's own, a deck's section's top), its top at least the waterline: built
    /// for the sea at its top with a margin (09 §2.4: ×1.3) [EST].</summary>
    public double FloodRatingK { get; init; } = 1.3;

    /// <summary>A sprung boundary's rating, × (1 − this × D), at least <see cref="FloodRatingSprungMin"/> (09 §2.4: 20-40%
    /// down) [EST].</summary>
    public double FloodRatingPerD { get; init; } = 0.1;
    public double FloodRatingSprungMin { get; init; } = 0.6;

    /// <summary>A sprung seam's area opens with the head: × (1 + β·Δh/rating) (17 §5.1) [EST].</summary>
    public double FloodSeamBeta { get; init; } = 1;

    /// <summary>The working of a sprung seam (17 §5.2) [EST]: a step × <see cref="FloodWorkStep"/> up to
    /// <see cref="FloodWorkMax"/>, at a hazard of <see cref="FloodWorkPerHour"/> × Δh/rating × (1 + v/<see
    /// cref="FloodWorkKn"/>)² × (1 + <see cref="FloodWorkSea"/>) an hour (the sea: ~1 moderate, 3 a gale; the weather has no
    /// sea state yet, so a moderate one).</summary>
    public double FloodWorkPerHour { get; init; } = 0.1;
    public double FloodWorkStep { get; init; } = 1.6;
    public double FloodWorkMax { get; init; } = 4;
    public double FloodWorkKn { get; init; } = 15;
    public double FloodWorkSea { get; init; } = 1;

    /// <summary>The ram head at a hole forward under way: k·v²/2g, k this at the stem falling to 0 at
    /// <see cref="FloodRamReach"/> of her length aft of it (09 §2.2: k ≈ 0.5, the most sensitive guess) [EST]; a full space
    /// holed there presses on its boundaries with <see cref="FloodRamLoad"/> of it.</summary>
    public double FloodRamK { get; init; } = 0.5;
    public double FloodRamReach { get; init; } = 0.25;
    public double FloodRamLoad { get; init; } = 0.5;

    /// <summary>The sea's motion over a hole (docs/battle/damage-control.md DC10; Sim.Combat's <c>RollSea.Relative</c>): the
    /// sea's height against her there is a Gaussian about the still level (her heave, pitch and roll, and the wave standing
    /// against her side), and the water through the hole the mean of its flow over it. A gain on its spread: 1 the sea as it
    /// is, 0 still water.</summary>
    public double FloodSeaK { get; init; } = 1;

    /// <summary>Her weather deck under the sea under way (<c>Ploughing</c>, the Åland card 2026-10-26): the share of a deep
    /// plate's normal force it makes this near the free surface (a lifting surface near it loses about half) [EST], and
    /// the drag coefficient of her upper works' faces under the sea (Hoerner: a block face on ~1) [EST].</summary>
    public double PloughLiftShare { get; init; } = 0.5;
    public double UpperWorksCd { get; init; } = 1;

    /// <summary>The closures in a boundary a load loosens (damage/17 §4's fittings; door dogs, hatch dogs, cable stuffing tubes, vent
    /// closures, reach rods, shaft glands, pipe flanges, by <c>Closure</c>): the D each starts at, its chance per unit of
    /// D over that (p = min(<see cref="ClosureCap"/>, per·(D − start + ½))) and its area, log-uniform between the two, cm²
    /// [EST, checked against Houston, Chester, Helena and North Carolina's vent].</summary>
    public double[] ClosureStartD { get; init; } = [0.5, 0.5, 0.3, 0.5, 0.5, 0.3, 0.5];
    public double[] ClosurePerD { get; init; } = [0.35, 0.30, 0.12, 0.25, 0.20, 0.50, 0.25];
    public double[] ClosureMinCm2 { get; init; } = [10, 10, 0.5, 5, 1, 10, 5];
    public double[] ClosureMaxCm2 { get; init; } = [60, 50, 3, 50, 5, 100, 130];
    public double ClosureCap { get; init; } = 0.9;

    /// <summary>The repair parties' water jobs (docs/battle/damage-control.md DC3; 09 §4, by <c>RepairJob</c>: none, door,
    /// re-dog, caulk, shore, plug, patch, plating, rig a pump, mat, steering by hand, a part, a room pumped out: the last two
    /// drawn per part, <see cref="RepairPartMin"/>; a sunk deck battened): each job's man-minutes for a drilled crew (a plug's and a patch's a
    /// hole) and its crew; a party puts at most <see cref="RepairCrewsAJob"/> crews on one [EST: 09 §4's times × men].</summary>
    public double[] RepairJobManMin { get; init; } = [0, 2, 6, 60, 80, 6, 80, 60, 40, 1800, 60, 0, 0, 4];
    public double[] RepairJobMen { get; init; } = [1, 2, 2, 3, 4, 2, 4, 3, 4, 20, 4, 4, 4, 2];

    /// <summary>A deck gone under the sea, its hatches battened down (DC9), leaks this share of the Lützow rule's opening
    /// (<see cref="FloodSunkDeckM2"/>) [EST].</summary>
    public double BattenShare { get; init; } = 0.1;

    /// <summary>The safe speed (DC6; 09 §2.2): a holed space's boundaries kept under this share of their rating with the ram
    /// head on them, at least <see cref="SafeMinKn"/> (steerage); no faster than <see cref="HullWorkKn"/> while there's work
    /// on her hull's holes, which above it works loose by <see cref="HullWorkLoosen"/> every 10 min (17 §5.2, 13); no
    /// faster than <see cref="MatKn"/> while a collision mat goes over (09 §4: the ship slowed to a crawl), which reaches
    /// holes within <see cref="MatReachM"/> of the sea and leaves <see cref="MatLeft"/> of them [EST].</summary>
    public double SafeLoadShare { get; init; } = 0.8;

    /// <summary>Steering and parts (DC7; 10 §3, 06 §5.1) [EST]: by hand or steam a rudder answers at
    /// <see cref="HandRudderShare"/> of its rate, by engines within <see cref="EnginesRudderShare"/> of hard over about its
    /// jam, taken up <see cref="EnginesSteerS"/> after the steering goes when two shafts turn. A disabled part can be
    /// fixed at sea with a chance by kind (<see cref="RepairPartShare"/>: mounts, torpedo tubes, tops with their
    /// directors and rangefinders, boiler and engine rooms) in a time drawn between two (<see cref="RepairPartMin"/>, pairs,
    /// minutes, × <see cref="RepairPartMen"/> men); a room flooded out of action comes back once pumped under
    /// <see cref="RestoreShare"/> of its capacity in <see cref="RestoreMin"/> (machinery, then the rest: pairs, minutes).</summary>
    public double HandRudderShare { get; init; } = 1.0 / 3;
    public double EnginesRudderShare { get; init; } = 0.3;
    public double EnginesSteerS { get; init; } = 60;
    public double[] RepairPartShare { get; init; } = [0.3, 0.4, 0.5, 0.3];
    public double[] RepairPartMin { get; init; } = [20, 60, 20, 40, 15, 30, 30, 60];
    public double RepairPartMen { get; init; } = 4;
    public double RestoreShare { get; init; } = 0.25;
    public double[] RestoreMin { get; init; } = [30, 60, 10, 20];
    public double SafeMinKn { get; init; } = 3;
    public double HullWorkKn { get; init; } = 15;

    /// <summary>A worked hole that has crept back past this share of open is worked again (docs/battle/loss-stock-take.md)
    /// [EST].</summary>
    public double RepairRedoLeft { get; init; } = 0.5;

    /// <summary>Out of the action (<see cref="FireTurnToS"/> since her last hit) with holes under the sea, the speed damage
    /// control would have her ease to, and forward no more than keeps the bow's ram under a hole clear of the sea
    /// (docs/battle/loss-stock-take.md): her captain's to take, going home with no enemy near [EST].</summary>
    public double EaseDownKn { get; init; } = 12;

    /// <summary>The girth (beam + 2 × draught, m) a collision mat's men and man-minutes are the catalogue's for: the lines go
    /// round her hull, and 09 §4's 20-40 men are a big ship's (docs/battle/loss-stock-take.md) [EST].</summary>
    public double MatGirthM { get; init; } = 46;
    public double HullWorkLoosen { get; init; } = 0.15;
    public double MatKn { get; init; } = 5;
    public double MatReachM { get; init; } = 2;
    public double MatLeft { get; init; } = 0.3;

    /// <summary>DC Central's counterflooding without the conning position (DC5): by hand at the valves at this share of
    /// their rate, after this many seconds to get men there [EST].</summary>
    public double CounterfloodHandShare { get; init; } = 1.0 / 3;
    public double CounterfloodHandS { get; init; } = 180;

    /// <summary>DC Central opens no new tank while her GM is under this, m: the list is a loll, and flooding the high side
    /// would throw her over to the other (10 §2.7, Ralph Talbot) [EST].</summary>
    public double CounterfloodMinGmM { get; init; } = 0.3;

    /// <summary>A portable pump is rigged (DC4; 09 §4: 5-15 min, 3-4 men, the job's man-minutes above) where this much water
    /// stands, m³.</summary>
    public double RepairPumpMinM3 { get; init; } = 5;
    public double RepairCrewsAJob { get; init; } = 2;

    /// <summary>What a plug leaves of its holes, a patch put on with no flow and against the water coming in (09 §4; NRL's
    /// ex-Shadwell: no method reliably sealed an actively flowing rupture) [EST].</summary>
    public double RepairPlugLeft { get; init; } = 0.1;
    public double RepairPatchLeft { get; init; } = 0.08;
    public double RepairPatchFlowLeft { get; init; } = 0.3;

    /// <summary>A party works in water up to this deep (09 §4: about waist deep), m; holes this near the sea outside are
    /// worked on before they leak (the list and the roll bring them under), m [EST].</summary>
    public double RepairReachM { get; init; } = 1.2;
    public double RepairNearM { get; init; } = 1;

    /// <summary>The work's pace (09 §4): × 1 / <see cref="RepairDarkK"/> in the dark (her lights out: `ShipCondition.Dark`),
    /// × 1 / (1 + <see cref="RepairListPerDeg"/> × the list in degrees).</summary>
    public double RepairDarkK { get; init; } = 1.6;
    public double RepairListPerDeg { get; init; } = 0.1;

    /// <summary>A boundary is shored once its load passes this share of its rating, its job weighed as this many t/h of
    /// water × what's behind × the load [EST].</summary>
    public double RepairShoreAt { get; init; } = 0.5;
    public double RepairShoreWeightM3h { get; init; } = 500;


    /// <summary>Damage control's work on a boundary (damage/17 §5.2, 09 §4): a caulked seam keeps this share of its leak,
    /// re-dogged closures this; a set of shores raises its rating this many times (at most two sets) and halves its
    /// working [SRC 13 / EST].</summary>
    public double CaulkSeamShare { get; init; } = 0.15;
    public double RedogShare { get; init; } = 0.2;
    public double ShoreRatingK { get; init; } = 1.6;

    /// <summary>Cable stuffing tubes, one per this many m² of a boundary of a machinery, magazine, handling, steering or
    /// transmitting space (17 §4: Houston's ~5), and of any other lived-in space's (fewer cables) [EST].</summary>
    public double ClosureTubeM2 { get; init; } = 5;
    public double ClosureTubeOtherM2 { get; init; } = 20;

    /// <summary>A space this share flooded doesn't burn. A magazine's charges are another matter: see
    /// <see cref="MagazineFullShare"/>.</summary>
    public double FireDrownShare { get; init; } = 0.5;

    /// <summary>What a fire does (docs/battle/fire.md B2). Heat: a space's rooms (a part itself) are harmed once more each
    /// time its fire's dose of heat passes the next of <see cref="FireHarmS"/>, seconds of developed fire over the whole
    /// space [EST: cables, phones and lighting fail within minutes over 232 °C (17 §5.2), gear and machinery is gone after a
    /// quarter of an hour at 500-800 °C overhead (Shadwell Phase VI)]; a developed fire doses by the share of the space
    /// involved, a growing, local or starved one by <see cref="FireLocalHarmShare"/> [EST]. Men: at flashover the room's
    /// share of the space's men are killed with the first of <see cref="FireFlashCaught"/> and casualties with the second
    /// [EST: a flashed-over room is untenable in seconds; a propellant seat's men are the flash's (16 §4.6)]; a party working
    /// a developed fire below decks loses its men at <see cref="RepairPartyHurtPerMin"/> a minute, without breathing sets and
    /// with them [EST: smoke and burns], <see cref="RepairPartyKilledShare"/> of them killed.</summary>
    public double[] FireHarmS { get; init; } = [180, 900];
    public double FireLocalHarmShare { get; init; } = 0.1;
    public double[] FireFlashCaught { get; init; } = [0.5, 0.8];
    public double[] RepairPartyHurtPerMin { get; init; } = [0.006, 0.002];
    public double RepairPartyKilledShare { get; init; } = 0.3;

    /// <summary>Smoke into the machinery (B2; 17 §5.4, fire_ref.py's smoke): a boiler or engine room burning, or under a
    /// space whose fire is developed or starved, is abandoned with a chance a minute of <see cref="FireSmokeFansPerMin"/>
    /// with her supply fans running and <see cref="FireSmokeSecuredPerMin"/> with them secured [EST, set to Savo], and stays
    /// out (E4's outage clock) while the smoke goes on and <see cref="FireSmokeClearS"/> after [EST].</summary>
    public double FireSmokeFansPerMin { get; init; } = 1.0 / 8;
    public double FireSmokeSecuredPerMin { get; init; } = 1.0 / 60;
    public double FireSmokeClearS { get; init; } = 600;

    /// <summary>A magazine's heat (B2; doc 10 §2.3 and §7.2 rule 12): each developed fire (or burning charges) on its
    /// boundary adds a minute's dose over the time it takes to cook off its propellant (~160-170 °C), s, by the way it
    /// comes: <see cref="FireMagazineS"/> = [a fire in it, a handling room's or burning charges beside it; an open path (an
    /// opening a burst left, its turret's trunk); a fire under it; one beside it through a bulkhead; one over it, its floor
    /// the fire's cool layer] [EST: minutes (Abner Read), 20 min, 20 min, "tens of minutes", 3 h (Astoria)], times the
    /// side's propellant. It goes up when the dose passes a limit drawn once, lognormal of σ
    /// <see cref="FireMagazineSigma"/> about 1; the dose cools away over <see cref="FireMagazineCoolS"/> without a fire. The
    /// doctrine floods one threatened for its time if the controls over it aren't in a burning or smoky space (Teresa,
    /// Astoria) and there's water (the sea's under the waterline, else the section's main), filling it in
    /// <see cref="FireMagazineFloodS"/> [SRC: the USN's 1917 rule, 20 min; Saint Louis 30, Leonardo da Vinci over 20; research 11 §2].</summary>
    public double[] FireMagazineS { get; init; } = [300, 1200, 1200, 2400, 10800];
    public double FireMagazineSigma { get; init; } = 0.5;
    public double FireMagazineCoolS { get; init; } = 3600;
    public double FireMagazineFloodS { get; init; } = 1200;

    /// <summary>A fire seen (B2; 17 §8.5): a developed or open-deck fire (or burning charges) shows, a starved one inside
    /// doesn't. At night its light is a lamp of <see cref="FireGlowCdPerMW"/> candela a MW of what shows [EST: a candle's
    /// ~1 cd from ~80 W], halfway up the ship (<see cref="FireGlowHeightShare"/> of her silhouette's top), made out at
    /// <see cref="FireGlowLux"/> on the eye (Allard's law, IALA's night threshold [SRC]) through the haze (3.912 / the
    /// visibility), the threshold ×100 at sunset as the light's reach has it.</summary>
    public double FireGlowCdPerMW { get; init; } = 1e4;
    public double FireGlowLux { get; init; } = 2e-7;

    /// <summary>The sky the night threshold <see cref="FireGlowLux"/> is for, cd/m² (a clear moonless night's): against a
    /// brighter sky a light must be brighter, as √(1 + L / this) (the eye's square root law; docs/battle/night.md Q1).</summary>
    public double FireGlowSkyCdM2 { get; init; } = 3e-4;
    public double FireGlowHeightShare { get; init; } = 0.5;

    /// <summary>One space's fire (docs/battle/fire.md B0; damage/17 §3-4, fire_ref.py). Growth: Q = seat + α·t², α the
    /// "medium" t² fire (1 MW at 300 s: Eurocode EN 1991-1-2 E.5 [SRC]) times the outfit's growth and the use's (by
    /// FireUse: none, quarters, cabins, offices, stores ×2 "fast", machinery, deck). The room it flashes over in, m² by
    /// use (0: the whole space) [EST: a cabin ~12, an office ~20, a messdeck up to ~90]; developed, the next room joins
    /// every <see cref="FireRoomToRoomS"/> (an open path, 1-3 min: 17 §5.1). Openings: leakage, a door's A√H (0.66 × 1.68
    /// m: 1.44 m^2.5) and the doors a part has (a cell's are its readiness's, B1). Air: 1.5 MW per m^2.5
    /// (Kawagoe [SRC]); fuel: 0.25 MW/m² (Eurocode [SRC]) ramped from 230 MJ/m² over 420 (DTIC bands [FIT]); flashover:
    /// Thomas × 0.65 (NBS berthing 0.67 MW [FIT]). A load under the minimum doesn't light; local fires die after
    /// <see cref="FireLocalS"/> or a share of their room's load; starved ones smoulder out after <see cref="FireStarvedS"/>;
    /// decay on the last share of the fuel, out under the smoulder's heat; an open deck sustains a fire over its load
    /// [EST], its burning area ~0.1 MW a m² [EST]; a space burnt to the share left doesn't light again; one that burned
    /// developed longer than <see cref="FireHotS"/> goes out hot.</summary>
    public double FireAlphaMWs2 { get; init; } = 0.01172e-3;
    public double[] FireUseGrowth { get; init; } = [1, 1, 1, 1, 2, 1, 1];
    public double[] FireRoomM2 { get; init; } = [0, 90, 12, 20, 60, 0, 0];
    public double FireRoomToRoomS { get; init; } = 120;
    public double FireLeakAoh { get; init; } = 0.05;
    public double FireDoorAoh { get; init; } = 1.44;
    public double FirePartDoors { get; init; } = 2;
    public double FireVentMW { get; init; } = 1.5;
    public double FireFuelMWm2 { get; init; } = 0.25;
    public double FireFuelFloorMJm2 { get; init; } = 230;
    public double FireFuelSpanMJm2 { get; init; } = 420;
    public double FireThomasShare { get; init; } = 0.65;
    public double FireMinLoadMJm2 { get; init; } = 60;
    public double FireLocalS { get; init; } = 1200;
    public double FireLocalShare { get; init; } = 0.3;
    public double FireStarvedS { get; init; } = 1800;
    public double FireSmoulderMW { get; init; } = 0.02;
    public double FireDecayShare { get; init; } = 0.2;
    public double FireOpenSustainMJm2 { get; init; } = 300;
    public double FireOpenMWm2 { get; init; } = 0.1;
    public double FireBurntShare { get; init; } = 0.05;
    public double FireHotS { get; init; } = 600;

    /// <summary>Spread (docs/battle/fire.md B1; damage/17 §5, fire_ref.py's spread), from a developed fire over
    /// <see cref="FireSpreadMinMW"/>: through an open path (the same room, an opening a burst left of at least
    /// <see cref="FireOpenPathM2"/>, open doors through a bulkhead over the waterline, a part's openings onto its deck) a
    /// chance a minute times Q over <see cref="FireOpenPathMW"/> (at most 1), doubled when the fuel could feed half as much
    /// again as the air lets burn (flames out of the openings: Shadwell [EST]); through steel after a delay from flashover
    /// (s), then a chance a minute: up 8 min then 1/15, sideways 12 then 1/40, down 40 then 1/180 [FIT to Shadwell Ph V/VI
    /// and USCG A-0], times the neighbour's load over 400 MJ/m² (0.3 to 1.5) and ×1.5 under heavy paint (60 MJ/m² or more);
    /// along the weather deck to the next section 1/6 a minute times its load over 300 (at most 1.5) [EST], ×0.3 wetted. A
    /// weather deck sustains a fire over <see cref="FireOpenSustainMJm2"/> of its load, ×0.6 wetted. Each lights its
    /// neighbour with a seat of <see cref="FireSpreadSeatMW"/>. A burst's torn bulkheads let a fire breathe as an opening of
    /// <see cref="FireTornM2"/>.</summary>
    public double FireSpreadMinMW { get; init; } = 0.3;
    public double FireSpreadSeatMW { get; init; } = 0.3;
    public double FireOpenPathM2 { get; init; } = 0.5;
    public double FireOpenPathPerMin { get; init; } = 0.5;
    public double FireOpenPathMW { get; init; } = 2;
    public double FireFlamesOutRatio { get; init; } = 1.5;
    public double FireFlamesOutK { get; init; } = 2;
    /// <summary>Through steel, by way (up, sideways, down): the delay from flashover, s, and the chance a minute after.</summary>
    public double[] FireSteelDelayS { get; init; } = [480, 720, 2400];
    public double[] FireSteelPerMin { get; init; } = [1.0 / 15, 1.0 / 40, 1.0 / 180];
    public double FireSteelLoadMJm2 { get; init; } = 400;
    public double FireSteelLoadMin { get; init; } = 0.3;
    public double FireSteelLoadMax { get; init; } = 1.5;
    public double FireHeavyPaintMJm2 { get; init; } = 60;
    public double FireHeavyPaintK { get; init; } = 1.5;
    public double FireDeckPerMin { get; init; } = 1.0 / 6;
    public double FireDeckLoadMJm2 { get; init; } = 300;
    public double FireDeckLoadMax { get; init; } = 1.5;
    public double FireWetSustain { get; init; } = 0.6;
    public double FireWetSpread { get; init; } = 0.3;
    public double FireTornM2 { get; init; } = 0.2;

    /// <summary>Reflash (17 §4: Lion's Q turret flashed 28 min after it was thought out; Samuel B. Roberts): a space that
    /// burned developed longer than <see cref="FireHotS"/> and went out holds its heat for <see cref="FireReflashS"/>, with
    /// a chance a minute of lighting again from a seat of <see cref="FireReflashSeatMW"/> [EST: 1/20 min, ×0.1 with a
    /// reflash watch, B4].</summary>
    public double FireReflashPerMin { get; init; } = 0.05;
    public double FireReflashS { get; init; } = 1800;
    public double FireReflashSeatMW { get; init; } = 0.2;

    /// <summary>A propellant seat (ready charges, charges in a gunhouse): its charges' heat, MJ/kg (cordite and nitrocellulose
    /// ~4-5 MJ/kg [SRC: heats of explosion]), released over <see cref="FirePropellantBurnS"/> [EST: charges burn in seconds,
    /// a battery's in a few minutes, Malaya's ~5 min with what they lit], carrying its own oxygen: no limit of air or the
    /// space's fuel.</summary>
    public double FirePropellantMJkg { get; init; } = 4.5;
    public double FirePropellantBurnS { get; init; } = 30;

    /// <summary>Water on a fire (docs/battle/fire.md B3; damage/17 §6.1, fire_ref.py's attack): a fire needs
    /// <see cref="FireWaterLm2"/> L/min of fog-equivalent flow per m² involved (Grimwood, the Iowa formula [SRC]), at least
    /// <see cref="FireWaterMinLpm"/>. Given that, it's knocked down with τ = <see cref="FireKnockS"/> × need / flow [FIT to
    /// Shadwell's fog attack, 2 min], under control once its heat is under 0.05 MW plus 0.002 MW a m² involved, then dies
    /// down with τ <see cref="FireControlS"/> while it's mopped up, out after <see cref="FireMopLm2"/> L a m² of the most it
    /// involved (Särdqvist [SRC]); water stopped before then rekindles it with this share. Short of the need it's held: a
    /// growing fire at (1 − held)² of its growth, a developed one at 1 − 0.7·held of its heat, a local or starved one at
    /// 1 − held. Water boils at <see cref="FireWaterMJkg"/> MJ/kg from the sea's temperature to steam (17 §6.5): at most
    /// the fire's heat over that, and at most the nozzle's share of what it throws; the rest stays aboard.</summary>
    public double FireWaterLm2 { get; init; } = 4;
    public double FireWaterMinLpm { get; init; } = 40;
    public double FireKnockS { get; init; } = 90;
    public double FireControlMW { get; init; } = 0.05;
    public double FireControlMWm2 { get; init; } = 0.002;
    public double FireControlS { get; init; } = 60;
    public double FireMopLm2 { get; init; } = 60;
    public double FireRekindleShare { get; init; } = 0.3;
    public double FireHeldDeveloped { get; init; } = 0.7;
    public double FireWaterMJkg { get; init; } = 2.6;

    /// <summary>Nozzles (17 §6.1): the share of a nozzle's flow that does the work of fog (a straight jet ~10% of its water
    /// cooling against fog's 30-60% [SRC Gałaj; fog UNCERTAIN]: a third; the USN's 1942 all-purpose nozzle half [EST]),
    /// and the most of its water a fire can boil (jet 0.15, all-purpose 0.4, fog 0.8 [EST]).</summary>
    public FireNozzle[] FireNozzles { get; init; } =
    [
        new() { Name = "jet", FogShare = 1.0 / 3, BoilShare = 0.15 },
        new() { Name = "all-purpose", FogShare = 0.5, BoilShare = 0.4 },
        new() { Name = "fog", FogShare = 1, BoilShare = 0.8 },
    ];

    /// <summary>The orders a ship goes into action with (docs/battle/fire.md B1): stripped of what burns or as fitted
    /// (the outfit's two loads), the open doors a cell has (the material condition: 0 closed up), and the weather decks
    /// wetted. A side takes one by name (the scenario's "readiness"; <see cref="ReadinessDefault"/> else): unprepared
    /// (the Chinese at the Yalu, the Spanish at Santiago), prepared (stripped, hoses out, decks wetted, doors open: the
    /// Japanese in 1894), closed up (the RN and the Germans by 1916, the USN in WWII: 17 §8.3); prepared, cluttered (the
    /// Russians at Tsushima after the voyage round Africa: stripped below, but coal, stores, hammocks and timber on the upper
    /// decks, 17 §2.1; fire.md B5), its deck load on the weather decks over the outfit's [EST: enough to sustain a wetted
    /// deck fire, 17 §5.3].</summary>
    public Readiness[] Readiness { get; init; } =
    [
        new() { Name = "unprepared", Stripped = false, CellDoors = 1, WetDecks = false, WtDoorsOpen = 0.5 },
        new() { Name = "prepared", Stripped = true, CellDoors = 1, WetDecks = true, WtDoorsOpen = 0.1 },
        new() { Name = "closed up", Stripped = true, CellDoors = 0, WetDecks = true, WtDoorsOpen = 0.02 },
        new() { Name = "prepared, cluttered", Stripped = true, CellDoors = 1, WetDecks = true, DeckLoadMJm2 = 300, WtDoorsOpen = 0.1 },
    ];
    public string ReadinessDefault { get; init; } = "prepared";

    /// <summary>Firefighting (docs/battle/fire.md B4; damage/17 §6, §8.3), rough on purpose (decision 3): a side's doctrine
    /// by name (the scenario's "damage_control", else <see cref="DamageControlDefault"/>; 17 §8.3's table, fire_ref.py's
    /// DOCTRINES), the parties re-planned every <see cref="FirePlanS"/>, each going <see cref="FireTravelS"/> a section to
    /// the worst fires (heat, ×<see cref="FireMagazineK"/> next to a magazine, at most <see cref="FirePartiesAFire"/> on one),
    /// its men's flow at <see cref="FireRotation"/> for the reliefs and ×<see cref="FireSmokeShare"/> from the doorway of a
    /// smoke-filled space below without breathing sets; the ship has between <see cref="FirePartiesMin"/> and
    /// <see cref="FirePartiesMax"/> of them. A section without its main fights with buckets and extinguishers at
    /// <see cref="FireDryShare"/> of the flow, one cut and rigged again at <see cref="FireJumperShare"/>; a hit in the
    /// section breaks the main with the doctrine's chance × (<see cref="FireMainRefT"/> t / displacement)^
    /// <see cref="FireMainExp"/> [FIT to 17 §6.4's ×1 destroyer, ×0.5 cruiser, ×0.35 battleship], stops a party working
    /// there for <see cref="FireHitStopS"/> with the doctrine's hose-cut chance (its men lost are E6's, where it stands:
    /// docs/battle/crew.md N1). <see cref="FireTurnToS"/> after the last hit the gun crews turn to as the doctrine's extra
    /// parties at <see cref="FireTurnToSkill"/> (doc 10 §5), from the mounts' men.</summary>
    public DamageControlDoctrine[] DamageControl { get; init; } =
    [
        new() { Name = "1890", HoldSpeedS = 3600, CounterfloodDeg = -1, CounterfloodTrimDeg = -1, Skill = 0.4, WatchS = -1, HoseLpm = 600, Nozzle = "jet", MusterS = 360, ManLpm = 100, PartyShare = 0.85, PartyMen = 16,
            MainBreak = 0.25, HoseCut = 0.30, Looped = false, RestoreS = -1, PumpFloor = 0, BreathingSets = false, TurnTo = 1, FloodMagazineS = 600 },
        new() { Name = "1905", HoldSpeedS = 1800, CounterfloodDeg = 4, CounterfloodTrimDeg = -1, Skill = 0.6, WatchS = 120, HoseLpm = 600, Nozzle = "jet", MusterS = 180, ManLpm = 100, PartyShare = 1.0, PartyMen = 16,
            MainBreak = 0.20, HoseCut = 0.35, Looped = false, RestoreS = 900, PumpFloor = 0, BreathingSets = false, TurnTo = 2, FloodMagazineS = 300 },
        new() { Name = "1916", HoldSpeedS = 900, CounterfloodDeg = 2, CounterfloodTrimDeg = 1, Skill = 0.85, WatchS = 180, HoseLpm = 420, Nozzle = "jet", MusterS = 240, ManLpm = 84, PartyShare = 1.0, PartyMen = 16,
            MainBreak = 0.10, HoseCut = 0.15, Looped = false, RestoreS = 900, PumpFloor = 0, BreathingSets = false, TurnTo = 2, FloodMagazineS = 180 },
        new() { Name = "1916 BCF", HoldSpeedS = 900, CounterfloodDeg = 2, CounterfloodTrimDeg = 1, Skill = 0.85, WatchS = 180, HoseLpm = 420, Nozzle = "jet", MusterS = 240, ManLpm = 84,
            PartyShare = 1.0, PartyMen = 16, MainBreak = 0.10, HoseCut = 0.15, Looped = false, RestoreS = 900, PumpFloor = 0, BreathingSets = false, TurnTo = 2,
            FloodMagazineS = 180, Flash = "rate first" },
        new() { Name = "1942", HoldSpeedS = 600, CounterfloodDeg = 1, CounterfloodTrimDeg = 1, Skill = 0.9, WatchS = 120, HoseLpm = 250, Nozzle = "all-purpose", MusterS = 180, ManLpm = 62.5, PartyShare = 1.0, PartyMen = 16,
            MainBreak = 0.25, HoseCut = 0.20, Looped = false, RestoreS = 480, PumpFloor = 0, BreathingSets = false, TurnTo = 2, FloodMagazineS = 180 },
        new() { Name = "1944", HoldSpeedS = 600, CounterfloodDeg = 1, CounterfloodTrimDeg = 1, Skill = 1.0, WatchS = 60, HoseLpm = 360, Nozzle = "fog", MusterS = 120, ManLpm = 90, PartyShare = 1.0, PartyMen = 16,
            MainBreak = 0.15, HoseCut = 0.20, Looped = true, RestoreS = 240, PumpFloor = 0.6, BreathingSets = true, TurnTo = 3,
            CoolBoundaries = true, ReflashWatch = true, FloodMagazineS = 120 },
    ];
    public string DamageControlDefault { get; init; } = "1916";
    public double FirePlanS { get; init; } = 30;
    public double FireTravelS { get; init; } = 30;
    public double FireMagazineK { get; init; } = 3;
    public int FirePartiesAFire { get; init; } = 2;
    public int FirePartiesMin { get; init; } = 2;
    public int FirePartiesMax { get; init; } = 8;
    public double FireRotation { get; init; } = 0.8;
    public double FireSmokeShare { get; init; } = 0.5;
    public double FireDryShare { get; init; } = 0.15;
    public double FireJumperShare { get; init; } = 0.5;
    public double FireMainRefT { get; init; } = 2000;
    public double FireMainExp { get; init; } = 0.4;
    public double FireHitStopS { get; init; } = 120;
    public double FireTurnToS { get; init; } = 900;
    public double FireTurnToSkill { get; init; } = 0.7;
    /// <summary>Boundary cooling cuts the spread through steel from a fire its parties have the water for to this share
    /// (17 §5.2: NRL Phase VI); a reflash watch the chance of lighting again to this share (17 §4).</summary>
    public double FireCoolShare { get; init; } = 0.3;
    public double FireReflashWatchShare { get; init; } = 0.1;

    /// <summary>What an observer makes out of a ship (a contact's <c>Seen</c>): low in the water (settled by this share of
    /// its freeboard), a list, a trim (degrees), stopped (knots).</summary>
    public double SeenLowShare { get; init; } = 0.3;
    public double SeenListDeg { get; init; } = 3;
    public double SeenTrimDeg { get; init; } = 1;
    public double SeenStoppedKn { get; init; } = 1;

    /// <summary>Silent as seen (docs/battle/crew.md N5b): a ship showing damage whose guns haven't been seen firing for this
    /// long, s [EST: past a heavy battery's slowest salvos and a ranging wait]. Seen done for (<c>Contact.DoneFor</c>):
    /// burning, silent a while longer, and as near stopped as her speed is under this, kn [EST]; at will a side ceasing on
    /// wrecks takes none this far done for.</summary>
    public double SeenSilentS { get; init; } = 180;
    public double DoneForKn { get; init; } = 4;
    public double DoneForCease { get; init; } = 0.5;

    // ------------------------------------------------------------------ giving a ship up (docs/battle/striking.md)

    /// <summary>Her men off her (SK1): the last are off this long after the order, s, plus this much a man aboard
    /// [EST, research/simulation/striking-colours.md §3.2: the order 2-10 min after "she won't float", several ladders at
    /// 15-25 men a minute; 400 men about 9 min, a thousand about 15].</summary>
    public double AbandonLeadS { get; init; } = 300;
    public double AbandonManS { get; init; } = 0.6;

    /// <summary>Scuttling (SK1): her charges go this long after the order, s, holing each of her machinery rooms at its
    /// floor by this much, m² [EST, §4.2: charges 10-30 min from the order to her end, Dresden ~30, Cöln ~15; sized so a
    /// light cruiser goes in about that].</summary>
    public double ScuttleSetS { get; init; } = 600;
    public double ScuttleChargeM2 { get; init; } = 0.3;

    /// <summary>The captain's call (SK2; research §1.1-1.2, R1): she's hopeless once she can't hurt (her chief guns'
    /// lasting share at or under <see cref="GiveUpGunsShare"/> with no torpedo ready, or her chief magazines empty), or
    /// she's sinking (her time left under <see cref="GiveUpSinkingS"/>), and she can't get away (stopped, her steering
    /// gone, or slower than an enemy in reach), with a foe her navy holds in sight within <see cref="GiveUpEnemyM"/> m
    /// [every strike and scuttling at sea had one: 6-12 km].</summary>
    public double GiveUpGunsShare { get; init; } = 0.1;
    public double GiveUpSinkingS { get; init; } = 3600;
    public double GiveUpEnemyM { get; init; } = 12_000;

    /// <summary>Her captain's delay from hopeless to his call, s: the median, the spread of its log over captains, by 2 to
    /// his temper (a bold one later, a timid one sooner), within its bounds [§1.2: 5-50 min, median ~20].</summary>
    public double GiveUpDelayS { get; init; } = 1200;
    public double GiveUpDelaySigma { get; init; } = 0.6;
    public double GiveUpDelayMinS { get; init; } = 300;
    public double GiveUpDelayMaxS { get; init; } = 3000;

    /// <summary>His readiness to strike: doctrine's StrikeColours less this by his temper (his aggression plus a spread of
    /// his own, <see cref="GiveUpTemperSpread"/> over captains: decision 1), plus this by the shaken and frozen share of her
    /// men at their stations (decision 2), plus this when she's sinking too (Sissoi: the enemy will take her men off)
    /// [EST].</summary>
    public double GiveUpTemperSpread { get; init; } = 0.35;
    public double GiveUpTemperShift { get; init; } = 0.5;
    public double GiveUpShakenShift { get; init; } = 1;
    public double GiveUpSinkingShift { get; init; } = 0.2;

    /// <summary>Her captain's own reading of her water and list, s: a look this often, their trend the lesser rise of the
    /// last two windows this long (a hit's one-off list is no trend); she's abandoned once the time left by it is under the
    /// time to get her men off and this [EST, §3.2: the order 2-10 min after "she won't float"].</summary>
    public double GiveUpLookS { get; init; } = 30;
    public double GiveUpTrendS { get; init; } = 300;
    public double AbandonMarginS { get; init; } = 600;

    /// <summary>A struck ship afloat at the end is taken (SK5, decision 3: the victor holds the sea about her) if a ship of
    /// a side at war, in the fight, is nearer her than any of her own within this, m [EST: in sight and in reach of a
    /// boarding party].</summary>
    public double TakenM { get; init; } = 10_000;

    /// <summary>Survivors, rough (SK6; research §3.4's regimes, set by how she went and whether a rescuer was near, not her
    /// size): of her men alive when she goes, those got off her (by the time from the order to abandon her to her end,
    /// against the time they need) are saved by these shares with a ship of either side in the fight within
    /// <see cref="SavedRescueM"/> of her, or alone; those still aboard by these (a magazine: next to none) [INFERRED from
    /// ~30 cases: off with friends alongside 80-100%, off and left 0-5%; a quick sinking with craft near 50-93%, alone
    /// 2-20%; blew up 0-2%]. A ship struck or abandoned and afloat at the end keeps her men.</summary>
    public double SavedOffNear { get; init; } = 0.9;
    public double SavedOffAlone { get; init; } = 0.05;
    public double SavedAboardNear { get; init; } = 0.6;
    public double SavedAboardAlone { get; init; } = 0.1;
    public double SavedMagazine { get; init; } = 0.01;
    public double SavedRescueM { get; init; } = 4000;

    // ------------------------------------------------------------------ torpedoes (docs/battle/fighting.md 4.6)

    /// <summary>Torpedoes running at once (the pool grows past it), and the ring of their ends the screens read.</summary>
    public int TorpedoCapacity { get; init; } = 256;
    public int TorpedoEndCapacity { get; init; } = 256;

    /// <summary>A torpedo's run is checked against the ships near it in pieces this long, ms (each a swept segment, so a
    /// hit doesn't depend on it); it can't hit in its first metres (arming).</summary>
    public int TorpedoCheckMs { get; init; } = 2000;
    public double TorpedoArmM { get; init; } = 200;

    /// <summary>Aiming a spread (a fixed launcher fires within its torpedo's gyro angle of its own bearing, the design's
    /// torpedo block's): each torpedo's own course error (1 sigma, degrees), the spacing between torpedoes as a share of
    /// the target's length at the meeting point, and the depth set as a share of the target's draught as it's taken
    /// (within the two depths, m).</summary>
    public double TorpedoCourseSigmaDeg { get; init; } = 1;
    public double TorpedoSpacingShare { get; init; } = 0.6;
    public double TorpedoDepthShare { get; init; } = 0.6;
    public double TorpedoDepthMinM { get; init; } = 1.5;
    public double TorpedoDepthMaxM { get; init; } = 4.5;

    /// <summary>The target's course and speed as the torpedo officer judges them for the launch (docs/battle/night.md Q12c):
    /// her course from her inclination, her speed from her bow wave, by eye, one judgement a spread; the side's track gives
    /// only where she is. The 1-sigma errors of a trained officer seeing her plainly (fire-control-research/computing.md
    /// §2.1: course ±10-20°, speed ±2-4 kn by eye [EST]), grown as her shape is made out worse: times
    /// √(1 + (<see cref="TorpedoJudgeMargin"/> / margin)²), the margin on her shape at the last sighting (floored at
    /// <see cref="TorpedoJudgeMarginMin"/>: a ship seen by her lights alone), and by the crew's experience as the gun
    /// crews' operators (<see cref="GunneryCrew.Operator"/>). No term for being under fire: the record shows none beyond
    /// casualties, smoke and the light (crews-under-fire.md, finding 8), which reach the eye already.</summary>
    public double TorpedoJudgeCourseSigmaDeg { get; init; } = 15;
    public double TorpedoJudgeSpeedSigmaMs { get; init; } = 1.5;
    public double TorpedoJudgeMargin { get; init; } = 4;
    public double TorpedoJudgeMarginMin { get; init; } = 0.3;

    /// <summary>The moment a torpedo leaves its tube against the sight's coming on, 1-sigma, s [EST: a reaction]: a ship
    /// turning swings her tubes through it, so each torpedo's course errs by her rate of turn times it.</summary>
    public double TorpedoFireTimingS { get; init; } = 0.5;

    /// <summary>The share of a contact charge's products at her plate that comes into her through what it opened, the rest the
    /// bubble's in the sea, or the air's on a deck (docs/battle/explosions.md EX5, EX6c): the hemisphere facing her [INFERRED: research
    /// 13 §4.3 gives a contact burst "the near field and the gas"; the user's choice, 2026-11-07].</summary>
    public double ContactGasShare { get; init; } = 0.5;

    /// <summary>High-explosive stores (docs/battle/explosions.md EX6c; research 15): a detonation sets one off within this × W^⅓ m of
    /// it, W kg of TNT (a cased donor's contact [SRC Mk 82s: 0.044 went, 0.066 didn't]); beyond, only fragments through its case do,
    /// by Held's v²d (the explosive's held_k). In a fire its case heats to its filler's cook-off temperature in CookOffMin minutes
    /// for a 5 mm case of TNT (561 K) in an engulfing fire, a compartment's and hot smoke, at CookOffFireK [ref H2's wall model,
    /// checked against Forrestal and Franklin], by its wall and its filler's own temperature as a lumped wall heats
    /// (t ∝ wall·ln((T_f − 300)/(T_f − T_c)), within 10% of H2's Torpex row); each store's draw ×e^(σ·N) [EST: 15's ×0.5-3]; it
    /// cools over CookOffCoolS without a fire. Gone off in a fire, an air flask's warhead detonates only this share of the time,
    /// else it burns (its flask bursts first: Kalk, Stormes; 15 §3.2 [EST ≤ 10%]); an oxygen flask's always does.</summary>
    public double ContactReachK { get; init; } = 0.06;
    public double[] CookOffMin { get; init; } = [1.3, 3.5, 16];
    public double[] CookOffFireK { get; init; } = [1100, 900, 700];
    public double CookOffSigma { get; init; } = 0.6;
    public double CookOffCoolS { get; init; } = 600;
    public double CookOffHighShare { get; init; } = 0.1;

    /// <summary>An underwater burst's bubble (HullGirder.Bubble; docs/battle/explosions.md EX5; research 13 §4.1) [SRC Cole, Reid, Swisdak;
    /// Cheonan's 0.985 s against 0.990 observed]: its largest radius, m, this × (W/Z)^⅓, and its first period, s, this × W^⅓/Z^⅚, W kg
    /// of TNT, Z its depth plus the atmosphere's head, m.</summary>
    public double BubbleRadiusK { get; init; } = 3.5;
    public double BubblePeriodK { get; init; } = 2.11;
    public double BubbleHeadM { get; init; } = 9.8;
    /// <summary>The share of its energy a bubble keeps into its second cycle [SRC: Cole's K₂ 1.73 against K₁ 2.12, cubed].</summary>
    public double BubbleSecondShare { get; init; } = 0.55;
    /// <summary>The hull's reflection of the bubble's pressure on her bottom: 1 none, 2 a rigid wide bottom [EST 1-2, research 13 §4.3].</summary>
    public double BubbleWallK { get; init; } = 1;
    /// <summary>Its distance from her nearest plate over its R_max: none of its whip under the first (it meets her hull and vents into
    /// what it opened: Shubrick 0.28, Uganda 0.16), all of it past the second, between by the share [EST: research 13 §4.3 has it from
    /// about 1 out; the Mk 48 frigate broke at 0.81 by her keel, Cheonan at about 0.75 by her nearest plate].</summary>
    public double[] BubbleGamma { get; init; } = [0.5, 1.0];

    /// <summary>How long a ship broken in two takes to go under, ms.</summary>
    public int BrokenMs { get; init; } = 300_000;

    /// <summary>The captains' torpedoes (CaptainLayer.Fire.cs): at will when the run for the fast setting is within this
    /// share of its range, so many a firing, then this long before the next; a torpedo craft's attack closes to this
    /// share of the fast setting's range, and turns away for this long after firing.</summary>
    public double TorpedoFireShare { get; init; } = 0.9;

    /// <summary>A torpedo goes on its fast setting only where its run to the target is within this share of that setting's
    /// range, else on the slow one (TorpedoAim.Setting, docs/battle/torpedo-use.md TU6): what's left is for her turning away
    /// and for the errors in her course and speed. 0.65 leaves a 41 kn torpedo enough for a target at 14 kn turning straight
    /// away; over the shipped scenarios torpedoes that ran out with their target still ahead fell from 4.2% at 1 to 2.5% at
    /// 0.8 and 1.6% at 0.65 (0.5: 2.6%), their hits the same within chance.</summary>
    public double TorpedoFastShare { get; init; } = 0.65;
    public int TorpedoSpread { get; init; } = 2;
    public int TorpedoRefireMs { get; init; } = 60_000;
    public double TorpedoAttackShare { get; init; } = 0.7;

    /// <summary>By day a torpedo attack's reach (docs/battle/balance.md BL5; the user: "ships seem to wait until very close
    /// until launching despite torpedo ranges being much farther"): this share of the slow setting's range, at its speed,
    /// where that's further than the fast setting reaches; in the dark (the AI's night by the light) the fast setting as
    /// before, run in close. The record's day attacks fired at a line from 5-8 km (the Great War torpedo's 9.2 km slow
    /// setting: 6.4 km, fired at 0.9 of it) [EST].</summary>
    public double TorpedoDayShare { get; init; } = 0.7;

    /// <summary>A torpedo at will goes at a target only where what it's likely to take from her is at least this share of
    /// what it would take kept for the heaviest enemy held, fired in an attack from its range (docs/battle/torpedo-use.md
    /// TU1, CaptainLayer.WorthKeeping): its opportunity cost. Under 1 since a torpedo kept may never be fired [EST; at 1 the
    /// heavy ships' own hits on heavy ships at will fell from 40 to 16 over the shipped scenarios, at 0.5 they held].</summary>
    public double TorpedoKeepShare { get; init; } = 0.5;

    /// <summary>A torpedo goes only on a forecast hit of this or better, at will, in a captain's attack and on a flotilla's
    /// signal alike (Matchup.TorpedoHit: docs/battle/torpedo-use.md TU1, TU6; how near an attack closes in: Matchup.TorpedoReachM).
    /// Measured at 0.02 and 0.04 over the shipped scenarios: torpedoes at will on a forecast under 0.03 hit under 1% (6 in
    /// 757), from 0.03 to 0.05 4% as forecast; 0.04 the knee, a third fewer torpedoes for more hits.</summary>
    public double TorpedoMinHit { get; init; } = 0.04;

    /// <summary>A cripple's escape (docs/battle/balance.md BL5; the user: "a bit more sneaky"): she runs from every enemy her
    /// navy holds within FightCompareM, each by its bearing weighted by the inverse square of its range, and bends toward
    /// home as the nearest falls back past this range, m, fully home at twice it [EST].</summary>
    public double CrippleHomeFreeM { get; init; } = 8000;
    public int TorpedoTurnAwayMs { get; init; } = 180_000;

    // ------------------------------------------------------------------ the matchup (docs/battle/command.md 5.1g)
    // Who can fight whom, judged analytically from the classes (Sim.Combat/Matchup.cs): fitted to the fine model's own
    // benches (shipgen duel, hits, torpedo), 2026-10-14.

    /// <summary>A gun's hit chance (fire-control-research.md §8.3's quick formula): the fire control's error by level
    /// (0 eyeball .. 8 digital; local control counts as 0), 1 sigma, in range as % of the range and across in mils, with
    /// the gun's own dispersion by its flight (docs/battle/error-sources.md ES7); the target's height over the water for
    /// the danger space, as a share of its freeboard; the muzzle's height, m. The range's error is the chain's own as
    /// measured (ES7, the AI expecting what the physics gives: QE on QE at 16 kyd against a zigzag, 24 duels each, the
    /// salvos' mean fall after 5 min: 647, 350, 271, 246, 197, 168, 162, 128 and 132 m); §12.2's research table, which the
    /// chain now beats by about twice, was [10.9, 4.9, 3.7, 2.9, 2.3, 2.0, 1.8, 1.3, 0.9]. The line's is still §12.2's.</summary>
    public double[] MatchupMpiPct { get; init; } = [4.4, 2.4, 1.9, 1.7, 1.35, 1.15, 1.1, 0.9, 0.9];
    public double[] MatchupDeflectionMil { get; init; } = [9.8, 5.4, 5.4, 4.9, 3.8, 2.8, 3.1, 3.1, 2.0];
    public double MatchupHeightShare { get; init; } = 1.3;
    public double MatchupMuzzleM { get; init; } = 10;

    /// <summary>What a hit does: the chance it puts the ship out of the fight (lost, or past doctrine's fall-out) is
    /// 1 - exp(-K x size x share / displacement in thousands of tonnes): MatchupShellK with a shell's size its mass over
    /// 100 kg to MatchupShellMassPower (the square root until EX7: since the one explosion a light shell does far less to
    /// a light ship, an Arethusa's 6" HE putting a V25 out 1-2% a hit where a 13.5" does 30%), the share 1 when it
    /// bursts inside, MatchupKeptShare when the armour keeps it out (or a nose fuze bursts it on the plate),
    /// MatchupPassShare when it passes through plating too thin to arm its fuze; MatchupTorpedoK by a torpedo's charge (t)
    /// over the displacement (kt) to MatchupTorpedoSizePower (Matchup.TorpedoOut).
    /// Penetration is a probability around the plate, spread by MatchupPenSpread of it (1 sigma). A side hit in the
    /// upperworks reaches the vitals by its splinters only, exp(-deck armour / the shell's splinter plate) of it (the
    /// armour its best 10% beat 5 m off: Fragments.SplinterMm, E1). Fitted to shipgen
    /// hits and shipgen torpedo with 30 minutes of flooding after. Refitted after the one explosion (docs/battle/explosions.md
    /// EX7, 2026-11-08) to shipgen matchup --kinds, 564 lines of out of the fight after K hits (K by the target's size, the
    /// capital pairs at 15): the mass's power 1 fits them best (rms 0.037 against the square root's 0.041; light guns on
    /// light ships 0.9% against a measured 1.2% where the square root said 2.9%), the shares as they were. The torpedo's refitted after the one explosion (docs/battle/explosions.md EX7, 2026-11-08):
    /// shipgen torpedo --settle 30, a 303 kg charge, out of the fight a hit (duds in): QE 42%, Iron Duke 34%, Derfflinger
    /// 31%, Lion 28%, Arethusa 43%, Chatham 51%, V25 78%, the fleet destroyer 87%; fitted 32, 33, 31, 28, 59, 63, 75, 69
    /// (the old 1/displacement: 32, 35, 31, 24, 83, 86, 89, 89).</summary>
    public double MatchupShellK { get; init; } = 0.343;
    public double MatchupShellMassPower { get; init; } = 0.62;
    public double MatchupKeptShare { get; init; } = 0.01;
    public double MatchupPassShare { get; init; } = 0.07;
    public double MatchupTorpedoK { get; init; } = 8.95;
    public double MatchupTorpedoSizePower { get; init; } = 0.42;
    public double MatchupPenSpread { get; init; } = 0.1;
    /// <summary>E3: a shell its plate holds within the spall band adds this share of a burst inside to what a kept one
    /// does: the cloud behind a turret face or a roof, rarely a flash [EST; the balance pass fits it].</summary>
    public double MatchupSpallShare { get; init; } = 0.05;
    /// <summary>PM (docs/battle/explosions.md EX7): a hit under the water, run on to her hull below the belt, does this share
    /// of a burst inside; and a base fuze's burst against her run past the face is spread by this share of the delay's
    /// travel besides the fuze's own scatter (her ends and upper works narrower than her beam) [EST; fitted to shipgen
    /// matchup --kinds].</summary>
    public double MatchupUnderwaterShare { get; init; } = 2;
    public double MatchupRunSpread { get; init; } = 0.75;
    /// <summary>A side hit's run inside her past the face, as a share of her beam (the bench's hits fall on her ends and upper
    /// works too: a German 12" AP's bursts beyond a V25 and an Arethusa give 0.6) [EST].</summary>
    public double MatchupRunShare { get; init; } = 0.6;
    /// <summary>PM: the under-water band's share of the reach's (her section narrows under the water, so a shell runs further
    /// to meet her: shipgen hits gives 0.56-0.77 of the full band on a V25, Iron Duke and Derfflinger); and the share of a burst
    /// inside that a nose fuze's burst on a plate does, by the near field's reach through it (NearField.PlateShare) [EST].</summary>
    public double MatchupUnderBandShare { get; init; } = 0.6;
    public double MatchupContactShare { get; init; } = 0.25;
    /// <summary>PM: how many hits' worth of harm put a class out (Matchup.OutShape: K times her thousands of tonnes to the
    /// power, at least the floor; 1 is every hit a chance on its own) [fitted to shipgen matchup --kinds at several hit counts].</summary>
    public double MatchupOutShapeK { get; init; } = 1.22;
    public double MatchupOutShapePower { get; init; } = 0;
    public double MatchupOutShapeMin { get; init; } = 0.5;
    /// <summary>A shell through armour does what its fuze and filler give it (<see cref="LowOrderShare"/>): a full burst
    /// all of it, a burst in the plate and a low-order burst these shares, a blind fuze or a dud as one kept out (a
    /// broken shell too, the plate's doing).</summary>
    public double MatchupInPlateShare { get; init; } = 0.5;
    public double MatchupLowOrderShare { get; init; } = 0.3;

    /// <summary>A torpedo's hit chance as the matchup expects it, by its run's time t on the setting it's fired on as its
    /// target turns away (Matchup.TorpedoHit: the range over its speed less hers): (MatchupTorpedoHitS / t)^MatchupTorpedoHitPower,
    /// at most MatchupTorpedoHitMax, by the square root of her length over MatchupTorpedoLengthM. Fitted to play
    /// (docs/battle/balance.md P11, tools/torpedo_fit.py: 3,221 torpedoes fired in 18 scenarios, day and night, 24-41 kn,
    /// the aim as the torpedo officer judged it and the targets turning away as they did; hits on her or another ship, a
    /// spread into a line finding the next astern): about a third inside 45 s's run, a quarter to a minute and a half, 11%
    /// to three, 7% to six, 4% to twelve, 1% beyond. Timing the run as she turns away reads play better than a shot on her
    /// beam: a slow torpedo after a fast ship seldom catches her (the 1890s torpedo's slow setting after a 15 kn
    /// battleship: 2 hits in 85; the Jutland's day torpedoes past a 2 minutes' run: none in 94). The old law (350 m over
    /// the range, times 0.6 for her evading) read the first at 13%. The AI's own expectation, not optimism (that's
    /// doctrine's Aggression).</summary>
    public double MatchupTorpedoHitS { get; init; } = 22;
    public double MatchupTorpedoHitPower { get; init; } = 1.1;
    public double MatchupTorpedoHitMax { get; init; } = 0.4;
    public double MatchupTorpedoLengthM { get; init; } = 150;

    /// <summary>The engagement judged: a gunfight lasts MatchupFightMin minutes; a torpedo attack the run in from the
    /// defender's reach to the firing range and out again, plus MatchupTorpedoFireMin. A side is faster than the other
    /// (and so picks the range) by more than MatchupSpeedMarginKn. A side's share lost is never taken under MatchupFloor,
    /// so a ratio of two small numbers stays finite. Minutes, knots, a share.</summary>
    public double MatchupFightMin { get; init; } = 30;
    /// <summary>A boat (docs/battle/admirals-orders.md O7c, allocation.md AL1): an attacker (her torpedoes her better weapon
    /// against the enemy's main body) under this many times the typical boat's displacement (the most numerous class among
    /// both sides' attackers); a unit half of whose ships are is a boat, and never scouts. At the Jutland the boats run to
    /// 2,490 t (B97) against an M-class, the cruisers from 3,050 t; relative, so it holds in any era.</summary>
    public double RoleScoutSizeRatio { get; init; } = 1.5;
    /// <summary>An admiral's allocation (docs/battle/allocation.md "The allocation"): a unit is strong, a match for the line,
    /// from AllocationLineShare of his strongest unit's strength; of the strong, those within AllocationSpareKn of the
    /// slowest's speed are the line, the faster what he can send ahead (and a scout must be that much faster than the line
    /// to get ahead of it); a task that wants scouts ahead of its main body has AllocationScouts of them (ahead and off
    /// either bow, Dispositions' bearings). He thinks it over every AllocationPeriodMs, as
    /// often as a man would give his squadrons other jobs, and at once when his units or their tasks
    /// change.
    /// [EST], an admiral's judgement: a share, knots, units, ms.</summary>
    public double AllocationLineShare { get; init; } = 0.5;
    public double AllocationSpareKn { get; init; } = 1.5;
    public int AllocationScouts { get; init; } = 3;
    public int AllocationPeriodMs { get; init; } = 300_000;
    /// <summary>A squadron's lookouts on its bows (docs/battle/allocation.md AL4): with nothing scouting ahead of its side's
    /// main body, its last ships keep 45° off its guide's bow this share of the visibility off her: in sight of her with
    /// room to spare, each seeing as far again ahead and abeam (by day in clear air, 40 km, 12 km out, 8.5 km ahead and
    /// abeam of her). [EST], an admiral's judgement: a share.</summary>
    public double LookoutVisibilityShare { get; init; } = 0.3;
    /// <summary>A worn squadron (docs/battle/allocation.md AL6): down to this share of the most ships it has had, its admiral
    /// merges it into a like squadron of his on the same job in sight of it (two of four, three of six; one of two).
    /// [EST], an admiral's judgement: a share.</summary>
    public double RegroupShare { get; init; } = 0.5;
    /// <summary>What a class is reported as by type (<c>ShipTypes</c>), against the world's warships, not an era's
    /// tonnage: from these shares of their tonnage-weighted mean full displacement (Σt² / Σt over every ship placed) a
    /// capital ship, a cruiser, a destroyer; under the last, a small craft. Set so the Jutland's lines fall where the old
    /// fixed ones did (14,000, 2,500 and 400 t against her 24,300 t mean), bar the capital line, which comes down to her
    /// pre-dreadnoughts and armoured cruisers (12,200 t); at Tsushima (11,500 t) it takes in the battleships and
    /// Kamimura's cruisers, at the Yalu (5,800 t) the Dingyuans and Yoshinos, at Coronel the armoured cruisers alone.
    /// Shares.</summary>
    public double TypeCapitalShare { get; init; } = 0.5;
    public double TypeCruiserShare { get; init; } = 0.1;
    public double TypeDestroyerShare { get; init; } = 0.016;
    public double MatchupTorpedoFireMin { get; init; } = 2;
    /// <summary>Attackers running in and out zigzag: the defence's fire on them then hits this share as often
    /// (docs/battle/command.md 5.1a: a light cruiser running zigzag from a battleship at 14 km took no hits in four
    /// seeds, four steady; the fine model's flotilla loses about half its boats over a whole run).</summary>
    public double MatchupRunInHitShare { get; init; } = 0.4;
    public double MatchupSpeedMarginKn { get; init; } = 2;
    public double MatchupFloor { get; init; } = 0.001;

    /// <summary>The range each side would fight at (its band, bugs.md 2026-10-31, the user: "a captain, if they choose to
    /// fight, naturally wants to maximize their chances of winning"): its confidence judged at MatchupBandSteps ranges
    /// from MatchupBandMinM out to the farthest either side's guns reach, and of those within MatchupBandFlatShare of its
    /// best, the nearest its doctrine's RangeShare of its main guns' reach (where the matchup is flat, doctrine's range).
    /// Ranges, m, a share.</summary>
    public int MatchupBandSteps { get; init; } = 8;
    public double MatchupBandMinM { get; init; } = 1_000;
    public double MatchupBandFlatShare { get; init; } = 0.2;
    /// <summary>A unit's bands against the enemy round it are thought out again this often, s (the user, 2026-10-31: "a real
    /// captain does not re-evaluate absolutely everything he's doing every few seconds"); its judgement at them each moment.</summary>
    public double MatchupBandThinkS { get; init; } = 15;

    /// <summary>The lines' gunfight is fought in this many slices, each side firing with the ships it has left on those
    /// the other has left (attrition: a ship shot to pieces in the first minutes doesn't fire for the rest).</summary>
    public int MatchupFightSlices { get; init; } = 6;

    /// <summary>An enemy's toughness left as it's seen: low in the water, listing, trimmed by the bow or the stern, burning
    /// (each a share, multiplied). Silent, its guns count for nothing; stopped, it can't get away.</summary>
    public double MatchupSeenLowShare { get; init; } = 0.5;
    public double MatchupSeenListingShare { get; init; } = 0.6;
    public double MatchupSeenTrimShare { get; init; } = 0.8;
    public double MatchupSeenBurningShare { get; init; } = 0.9;

    // ------------------------------------------------------------------ the smoke field (docs/battle/smoke.md Z1)

    /// <summary>The smoke field (docs/battle/smoke.md): on since the user took it in (2026-10-21, decision 12).</summary>
    public bool Smoke { get; init; } = true;

    /// <summary>The field's tick in the fine tier and in the coarse, ms: puffs laid, the air carried on, trails merged, on a
    /// lattice of world time (the same at any speed within a tier; the coarse is cheaper, docs/battle/smoke.md principles).</summary>
    public int SmokeTickMs { get; init; } = 1000;
    public int SmokeCoarseTickMs { get; init; } = 60_000;

    /// <summary>The coarse tier's young steps (docs/battle/coarse.md J5): every <see cref="SmokeYoungMs"/> between its
    /// ticks, each ship's smoke since her last laid and the index's young part filed again, so her newest smoke stands on
    /// the lines as in fine. And what the coarse tier lays and keeps, for the cost (coarse.md "Coarse made coarse"): a trail
    /// in pieces up to <see cref="SmokeSpacingCoarseM"/>, m, long (<see cref="SmokeSpacingM"/> in fine), waited for up to
    /// <see cref="SmokeLayMaxCoarseMs"/>, and merged within <see cref="SmokeMergeSigmaCoarse"/> σ
    /// (<see cref="SmokeMergeSigma"/>): as much light through on its lines as in fine, against the smoke as it is.</summary>
    public int SmokeYoungMs { get; init; } = 6_000;
    public double SmokeSpacingCoarseM { get; init; } = 160;
    public int SmokeLayMaxCoarseMs { get; init; } = 16_000;
    public double SmokeMergeSigmaCoarse { get; init; } = 3.0;

    /// <summary>A puff's spread at birth, m (the plume after the funnels' lee) [EST]; the most of a ship's run through the
    /// air one puff stands for, m: a tick's run is cut into puffs this long or shorter, and a longer one (the coarse tier's)
    /// widens them along it; the most puffs a ship lays a tick.</summary>
    public double SmokeSigma0M { get; init; } = 15;
    public double SmokeSpacingM { get; init; } = 40;
    public int SmokePuffsPerTick { get; init; } = 8;
    /// <summary>The longest a ship's funnels' smoke waits to be laid, ms: a piece is laid once she's run
    /// <see cref="SmokeSpacingM"/> through the air, or this long has passed (docs/battle/smoke.md Z5b).</summary>
    public int SmokeLayMaxMs { get; init; } = 4000;

    /// <summary>How often a ship's plume (output, rise, downwash) is worked out again, ms of world time: a boiler's output
    /// follows the power over tens of seconds.</summary>
    public int SmokePlumeMs { get; init; } = 10_000;

    /// <summary>A ship coming off rails lays her trail back this far, s, as if she'd smoked all along (sight only reads
    /// smoke off rails; her smoke from before is in the air all the same) [EST: a plume's useful life].</summary>
    public double SmokeBackfillS { get; init; } = 1800;

    /// <summary>Every puff's smoke fades as e^(−age / this), s (0: it lasts until it's spread too thin): shorter than the
    /// physics, for the cost (the user, 2026-10-21: drifting old smoke serves little tactical purpose; docs/battle/smoke.md
    /// "Shorter lived").</summary>
    public double SmokeLifeS { get; init; } = 600;

    /// <summary>Merging (research/vfx/unified-smoke-system.md "Lifecycle"; docs/battle/smoke.md Z5b): a trail's puffs
    /// merge once both are older than <see cref="SmokeSettleS"/>, s, and their centres are within
    /// <see cref="SmokeMergeSigma"/> of the larger σ along the line between them (Gaussians 2σ apart along a line ripple
    /// ~1.4%, 3σ apart ~22%); each trail is walked every <see cref="SmokeMergeEveryMs"/> of world time (a slice of the
    /// trails each tick). The merged ellipse's long σ at most <see cref="SmokeMergeStretch"/> times its short, and at most
    /// <see cref="SmokeMergeLongM"/>, m, unless it's at most twice its short (the large eddies bend a long one, Z5c).
    /// Across trails: every <see cref="SmokeCrossEveryMs"/>, the puffs over <see cref="SmokeCrossAgeS"/>, s.</summary>
    public double SmokeSettleS { get; init; } = 20;
    public double SmokeMergeSigma { get; init; } = 2.0;
    public int SmokeMergeEveryMs { get; init; } = 30_000;
    public double SmokeMergeStretch { get; init; } = 4;
    public double SmokeMergeLongM { get; init; } = 300;
    public int SmokeCrossEveryMs { get; init; } = 60_000;
    public double SmokeCrossAgeS { get; init; } = 120;

    /// <summary>The large eddies (docs/battle/smoke.md Z5c, <c>SmokeEddies</c>): wavelengths from
    /// <see cref="SmokeEddyShortM"/> to <see cref="SmokeEddyLongM"/>, m, each mode's strain (its displacement's slope)
    /// in neutral 8 m/s air <see cref="SmokeEddyStrain"/> (0: none), each turning over in its wavelength at
    /// <see cref="SmokeEddySpeedMs"/>, m/s [EST: ~300 m of meander at saturation, ~0.4 m/s of it; research requested].</summary>
    public double SmokeEddyShortM { get; init; } = 1500;
    public double SmokeEddyLongM { get; init; } = 12_000;
    public double SmokeEddyStrain { get; init; } = 0.1;
    public double SmokeEddySpeedMs { get; init; } = 2;

    /// <summary>The most puffs the field holds: over it, trails merge twice as far apart (the cost degrades in accuracy,
    /// never in time).</summary>
    public int SmokeCap { get; init; } = 262_144;

    /// <summary>The sight lines' index (docs/battle/smoke.md Z2): rebuilt every <see cref="SmokeIndexMs"/> of world time
    /// (each puff's state then), in chunks of <see cref="SmokeChunk"/> puffs along a trail.</summary>
    public int SmokeIndexMs { get; init; } = 15_000;

    /// <summary>The index's young part (docs/battle/smoke.md T2): every <see cref="SmokeFreshMs"/> of world time the puffs
    /// laid since the last rebuild, and those under <see cref="SmokeFreshS"/> old at it, are filed again as they are then
    /// (the full rebuild leaves them out), so new smoke reaches the lines sooner.</summary>
    public int SmokeFreshMs { get; init; } = 3_000;
    public double SmokeFreshS { get; init; } = 30;
    public int SmokeChunk { get; init; } = 4;

    /// <summary>The index's grid: cubes this big, m, in the air's frame (Earth-centred).</summary>
    public double SmokeGridM { get; init; } = 2_000;

    /// <summary>A pair's optical depths hold for <see cref="SmokeRefreshMs"/> of world time; a pair no one has asked for in
    /// <see cref="SmokePairKeepMs"/> is let go.</summary>
    public int SmokeRefreshMs { get; init; } = 15_000;

    /// <summary>A pair's lines (from each eye's place, to the middles of the target's thirds) are worked out one by one for
    /// a puff where they've spread apart at its place by more than this share of its width; else the one line between
    /// the ships' middles (docs/battle/smoke.md, the tuning pass).</summary>
    public double SmokeLineSplit { get; init; } = 0.25;
    public int SmokePairKeepMs { get; init; } = 60_000;

    /// <summary>A target's bands, as shares of her silhouette's top: the heights lines from each eye end at (hull, upper
    /// works, tops) [placeholder: Z3 sets them from the silhouette's area table].</summary>
    public double[] SmokeBands { get; init; } = [0.2, 0.5, 0.85];

    /// <summary>A ship making smoke (docs/battle/smoke.md Z4, <c>SmokeSystem.MakeSmoke</c>) burns her fuel rich: this much
    /// smoke a kg of it, m², in place of her plant's own when it's less (some 8% of the fuel as soot at 7.5 m²/g) [EST:
    /// research request 3, how fast destroyers laid funnel smoke].</summary>
    public double SmokeScreenM2PerKg { get; init; } = 600;

    /// <summary>The firing state (docs/battle/smoke.md T3, <c>SmokeSources.Forcing</c>): a fire pushed past what it burns
    /// cleanly makes black smoke, from <see cref="SmokeForcingFrom"/> of the rated power, as the square of the load over
    /// it, to <see cref="SmokeForcedFactor"/> times well fired's at the rated power [EST: the research's inferred 1,500
    /// m²/s for a coal battleship at full power asks some 4-7 times well fired's; no record yet, request 1. Set to 2 by
    /// the user's eye for gameplay (2026-10-22, "prune it back a bit": 4 blinded too much), docs/battle/smoke.md T4].</summary>
    public double SmokeForcingFrom { get; init; } = 0.5;
    public double SmokeForcedFactor { get; init; } = 2;

    /// <summary>The smoke's wind wanders and gusts about the weather's (docs/battle/smoke.md): its way by up to so many
    /// degrees over some so many seconds, its speed by a share as slowly and by another in gusts of some so many seconds
    /// (smooth signals of the time, drawn from the world's seed) [EST: mesoscale meander and gusts over the sea].</summary>
    public double SmokeWindWanderDeg { get; init; } = 12;
    public double SmokeWindWanderS { get; init; } = 1200;
    public double SmokeWindSpeedShare { get; init; } = 0.1;
    public double SmokeGustShare { get; init; } = 0.15;
    public double SmokeGustS { get; init; } = 90;

    /// <summary>How often the field is copied for the drawing, ms of real time (docs/battle/smoke.md Z5: the drawing's
    /// cadence, never world state; between copies it works each puff out at its own frame's time).</summary>
    public int SmokeCopyMs { get; init; } = 250;

    // ------------------------------------------------------------------ from data

    /// <summary>Reads settings from JSON. Strict: an unknown key is an error (a misspelt key would silently keep its
    /// default). Keys left out keep the defaults above.</summary>
    public static SimSettings Load(string path) => Parse(File.ReadAllText(path));

    public static SimSettings Parse(string json)
    {
        // the generated reader sets every init property, a missing key to zero, so the file goes over the defaults first
        var given = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions
                        { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject
                    ?? throw new JsonException("the settings aren't a JSON object");
        var merged = JsonNode.Parse(Default.ToJson())!.AsObject();
        foreach (var (key, value) in given)
            merged[key] = value?.DeepClone();
        return merged.Deserialize(SimSettingsJson.Default.SimSettings) ?? throw new JsonException("the settings are null");
    }

    /// <summary>These settings as JSON, every key: what the shipped file is made from.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, SimSettingsJson.Default.SimSettings);
}

/// <summary>A side's men's experience (docs/battle/crew.md decision 6), 0 to 3: their years at sea and their battles, a
/// scenario's to give (trained by default). It goes with them to another ship; a ship's work-up (0-1) is hers. The names
/// are presets on the whole numbers.</summary>
public static class Experience
{
    public const double Green = 0, Average = 1, Trained = 2, Elite = 3, Max = 3;

    public static readonly string[] Names = ["green", "average", "trained", "elite"];

    /// <summary>A name ("trained", any case) or a number from 0 to 3.</summary>
    public static bool TryParse(string? text, out double experience)
    {
        int k = Array.FindIndex(Names, n => string.Equals(n, text, StringComparison.OrdinalIgnoreCase));
        if (k >= 0)
        {
            experience = k;
            return true;
        }
        return double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out experience)
            && experience is >= 0 and <= Max;
    }

    /// <summary>Its name on a whole number, else the number ("1.5").</summary>
    public static string Name(double experience) =>
        experience == Math.Floor(experience) && experience is >= 0 and <= Max ? Names[(int)experience]
            : experience.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>A fire discipline (docs/battle/fire-control.md F6), the side's doctrine for finding the bracket and hitting:
/// <list type="bullet">
/// <item>ranging, how many salvos may be in the air, unspotted, at once (1: each waits for the last one's fall); with a
/// ladder step (m), each group of that many goes at once, the salvos stepped about the bracket's aim so their falls
/// bracket the target in one flight; without, they roll (the next goes when one is spotted);</item>
/// <item>a partial salvo's share of the guns that bear, at least a number of them (enough to spot a wild shot by:
/// navalgazing Spotting, 3 and better 4; all of them if fewer);</item>
/// <item>fire for effect in alternating halves (each half as it loads, so the spotter has falls twice as often) or full
/// salvos (back to ranging only when the spots' walk has lost the range: GunnerySystem.Walk);</item>
/// <item>independent fire: inside this range (m; 0 never) a quick-firing battery (<see cref="SimSettings.QuickFirerReloadS"/>)
/// fires each mount as it loads and lays, each fall spotted on its own (whose splash it is: F7), salvo fire beyond.</item>
/// </list></summary>
/// <summary>The fire-control chain's errors, a scale on each source (<see cref="SimSettings.GunneryErrors"/>): the
/// rangefinders' and the eye's readings (their wander, bias and bearing); the eye's first guess at her course and speed;
/// the residual ballistic bias in range and line; the laying (the layer's error, the roll's and helm's slips, the own-turn
/// kick, gone: FL1); own ship's course and speed as a machine fed them has them (their lags, FL1); each shell's dispersion about the salvo's centre; the spotter's judgement (over or
/// short, and the line).</summary>
public sealed record GunneryErrorScale
{
    public double Readings { get; init; } = 1;
    public double Prior { get; init; } = 1;
    public double Bias { get; init; } = 1;
    public double Laying { get; init; } = 1;
    public double Own { get; init; } = 1;
    public double Dispersion { get; init; } = 1;
    public double Spotting { get; init; } = 1;
    /// <summary>The splash columns hiding her (docs/battle/error-sources.md ES2), a scale on their size: 0 none.</summary>
    public double Masking { get; init; } = 1;
    /// <summary>The wind the machine doesn't know along the shells' path (ES3): 0 as in a calm, or a machine that knows it
    /// exactly.</summary>
    public double Wind { get; init; } = 1;
    /// <summary>The sea coming aboard (ES4: green water on her guns, spray and green water on her glass), a scale on how
    /// often: 0 a dry ship.</summary>
    public double Spray { get; init; } = 1;
    /// <summary>Her roll and pitch carrying an unstabilised instrument off her (ES5), a scale on how far: 0 a still ship.</summary>
    public double Seaway { get; init; } = 1;
    /// <summary>The smoke on the guns' lines (ES6: the field's depth as fire control's instruments and layers meet it, its
    /// flicker with it), a scale on its depth: 0 the guns see as if there were none.</summary>
    public double Smoke { get; init; } = 1;
    /// <summary>Each salvo's charges' common departure in muzzle velocity (ES7, <see cref="SimSettings.SalvoMvPct"/>), a
    /// scale on it.</summary>
    public double Charges { get; init; } = 1;

    /// <summary>"all=0,bias=1": each named source set, in order (all, readings, prior, bias, laying, own,
    /// dispersion, spotting, masking, wind, spray, seaway, smoke, charges).</summary>
    public static GunneryErrorScale Parse(string text)
    {
        var e = new GunneryErrorScale();
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var kv = part.Split('=');
            double v = kv.Length > 1 ? double.Parse(kv[1], System.Globalization.CultureInfo.InvariantCulture) : 1;
            e = kv[0].ToLowerInvariant() switch
            {
                "all" => new GunneryErrorScale { Readings = v, Prior = v, Bias = v, Laying = v, Own = v, Dispersion = v, Spotting = v, Masking = v, Wind = v, Spray = v, Seaway = v, Smoke = v, Charges = v },
                "readings" => e with { Readings = v },
                "prior" => e with { Prior = v },
                "bias" => e with { Bias = v },
                "laying" => e with { Laying = v },
                "own" => e with { Own = v },
                "dispersion" => e with { Dispersion = v },
                "spotting" => e with { Spotting = v },
                "masking" => e with { Masking = v },
                "wind" => e with { Wind = v },
                "spray" => e with { Spray = v },
                "seaway" => e with { Seaway = v },
                "smoke" => e with { Smoke = v },
                "charges" => e with { Charges = v },
                _ => throw new ArgumentException($"--errors: no source '{kv[0]}' (all, readings, prior, bias, laying, own, dispersion, spotting, masking, wind, spray, seaway, smoke, charges)"),
            };
        }
        return e;
    }

    public override string ToString() => FormattableString.Invariant(
        $"readings {Readings:G}, prior {Prior:G}, bias {Bias:G}, laying {Laying:G}, own {Own:G}, dispersion {Dispersion:G}, spotting {Spotting:G}, masking {Masking:G}, wind {Wind:G}, spray {Spray:G}, seaway {Seaway:G}, smoke {Smoke:G}, charges {Charges:G}");
}

/// <summary>A side's fire discipline (docs/battle/fire-control.md F6; <see cref="SimSettings.FireDisciplines"/>): ranging,
/// the salvos in the air before the next waits on their spots, a ladder's step, the guns a ranging salvo takes (a share, a
/// least); firing for effect, halves or full salvos, and its pace (docs/battle/shell-consumption.md SC4): slow fire, the next
/// salvo held for the spot of the last <see cref="EffectInFlight"/>, until <see cref="RapidStraddles"/> straddles called in a
/// row earn rapid fire, unspotted salvos as fast as the guns load and lay (0: never, every navy's since 2026-11-18: the
/// user, "full yolo tier shooting is when you don't really have any doubts", which is point blank; the record's fastest
/// long-range battle rates are our slow fire's), lost again after <see cref="SlowMisses"/> calls in a row that miss [SRC:
/// the Germans' "single salvos to find the target, each spotted before the next; rapid unspotted salvos once consistently
/// straddling", whose-salvo.md §3.2, Brooks; the manual's "slow fire is fire held back on purpose, to apply spots"; the
/// counts EST]; the quick-firers' independent fire within a range.</summary>
public sealed record FireDiscipline
{
    public string Name { get; init; } = "";
    public int InFlight { get; init; } = 1;
    public int EffectInFlight { get; init; } = 1;
    public int RapidStraddles { get; init; }
    public int SlowMisses { get; init; } = 2;
    public double LadderStepM { get; init; }
    public double GunsShare { get; init; } = 0.5;
    public int GunsMin { get; init; } = 4;
    public bool EffectHalves { get; init; }
    public double IndependentWithinM { get; init; }
}

/// <summary>A nozzle (docs/battle/fire.md B3; <see cref="SimSettings.FireNozzles"/>).</summary>
public readonly record struct FireNozzle
{
    public string Name { get; init; }
    public double FogShare { get; init; }
    public double BoilShare { get; init; }
}

/// <summary>A side's firefighting doctrine (docs/battle/fire.md B4; <see cref="SimSettings.DamageControl"/>): the fire watch's
/// delay to first water on a new fire (s; under 0: none) and its hose's flow (L/min); the nozzle (a name of FireNozzles); the
/// parties' muster (s), each man's flow (L/min thrown, men a hose and the hose's flow folded in), the share of her repair
/// men (the battle station's, in her quarters and stores) who muster into them (docs/battle/crew.md N1) and a party's men; the main's break chance a hit, looped or not, the time to isolate a break and rig past it (s;
/// under 0: never), the pumps' floor with the steam gone (a diesel pump's share); breathing sets; the extra parties that
/// turn to after the action; and the habits: cooling the boundaries, a reflash watch.</summary>
public readonly record struct DamageControlDoctrine
{
    public string Name { get; init; }
    public double WatchS { get; init; }
    public double HoseLpm { get; init; }
    public string Nozzle { get; init; }
    public double MusterS { get; init; }
    public double ManLpm { get; init; }
    public double PartyShare { get; init; }
    public int PartyMen { get; init; }
    public double MainBreak { get; init; }
    public double HoseCut { get; init; }
    public bool Looped { get; init; }
    public double RestoreS { get; init; }
    public double PumpFloor { get; init; }
    public bool BreathingSets { get; init; }
    public int TurnTo { get; init; }
    public bool CoolBoundaries { get; init; }
    public bool ReflashWatch { get; init; }
    /// <summary>How long a magazine is threatened before it's flooded, s (B2; -1: never).</summary>
    public double FloodMagazineS { get; init; }
    /// <summary>Her parties' pace at water jobs (docs/battle/damage-control.md DC3; 09 §5.3's dc_skill, 0.4-1), and whether
    /// the doctrine puts the water before fires next to magazines (10 §5.1: fire first).</summary>
    public double Skill { get; init; }
    public bool FloodFirst { get; init; }
    /// <summary>DC Central counterfloods past this list, degrees (-1: never; DC5), and past this trim (-1: never)
    /// [EST: NC took 5.5° off at once; the German navy trimmed, the RN rarely].</summary>
    public double CounterfloodDeg { get; init; }
    public double CounterfloodTrimDeg { get; init; }
    /// <summary>How long her captain holds his speed once damage control asks for less, s (DC6, decision 2; -1: he never
    /// slows for it) [EST: the German navy slowed at once (Seydlitz, Lützow), the RN held the line longer].</summary>
    public double HoldSpeedS { get; init; }
    /// <summary>Its flash discipline, a name of <see cref="SimSettings.FlashDisciplines"/> (docs/battle/magazines.md V5;
    /// none: drill).</summary>
    public string? Flash { get; init; }
}

/// <summary>A ship's orders before action for fire (docs/battle/fire.md B1; <see cref="SimSettings.Readiness"/>).</summary>
public readonly record struct Readiness
{
    public string Name { get; init; }
    public bool Stripped { get; init; }
    public double CellDoors { get; init; }
    public bool WetDecks { get; init; }
    /// <summary>The supply fans secured (B2): smoke kept out of the machinery.</summary>
    public bool FansSecured { get; init; }
    /// <summary>What's piled on her weather decks over the outfit's load, MJ/m² (B5's deck clutter).</summary>
    public double DeckLoadMJm2 { get; init; }
    /// <summary>The share of her watertight doors left open in action (docs/battle/damage-control.md DC1, decision 4: in
    /// use, or by poor discipline; fire's <see cref="CellDoors"/> are the upper hull's other doors).</summary>
    public double WtDoorsOpen { get; init; }
}

/// <summary>A gunnery level's multipliers on the rangetakers' and the layers' errors (a struct: read between the rows on
/// every salvo without garbage).</summary>
/// <summary>The men's nerve at an experience (<see cref="SimSettings.Nerves"/>; docs/battle/crew.md N3b).</summary>
public readonly record struct NerveRow
{
    public NerveRow() { }

    public string Name { get; init; } = "";
    public double Nerve { get; init; }
    public double GoingOpen { get; init; }
    public double GoingEnclosed { get; init; }
    public double BackS { get; init; }
    public double Fade { get; init; } = 1;
}

public readonly record struct GunneryCrew
{
    public GunneryCrew() { }

    public string Name { get; init; } = "";
    public double Operator { get; init; }
    public double Lay { get; init; }
    public double Pyramid { get; init; }
    public double Load { get; init; } = 1;
    /// <summary>The layer's timing lag at the roll against a trained man's (docs/battle/balance.md BL1b): USNI 1900's
    /// untrained pointer 0.3 s against the trained 0.1 s, so 3 for the green [EST].</summary>
    public double RollTiming { get; init; } = 1;
    /// <summary>The share of the fall-of-shot clock's timing the spotter uses (docs/battle/shell-consumption.md SC2): Tiger's
    /// new crew at the Dogger Bank didn't use her time-of-flight arrangements (whose-salvo.md §3.1) [EST].</summary>
    public double ClockUse { get; init; } = 1;
}

[JsonSourceGenerationOptions(WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true)]
[JsonSerializable(typeof(SimSettings))]
internal partial class SimSettingsJson : JsonSerializerContext;

/// <summary>A flash discipline (<see cref="SimSettings.FlashDisciplines"/>; docs/battle/magazines.md V5): the share of the
/// time each door of an ammunition train stands open, by the station above it; the charges lying at a station, a gun; the
/// share of a magazine's stow with its lids off; the hoists' sustained reload over the drill reload.</summary>
public readonly record struct FlashDiscipline
{
    public string Name { get; init; }
    public double[] DoorOpen { get; init; }
    public double StationCharges { get; init; }
    public double LidsOff { get; init; }
    public double HoistShare { get; init; }
    public double StackShare { get; init; }
    public double LoadShare { get; init; }
}

/// <summary>A setting of a side's <see cref="SimSettings.Stupidity"/>.</summary>
public readonly record struct StupidityStep(string Name, double Share);
