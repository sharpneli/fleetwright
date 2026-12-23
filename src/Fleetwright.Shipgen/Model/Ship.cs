using System.Text.Json.Serialization;

namespace Fleetwright.Shipgen;

/// <summary>The designed ship (ShipDesign.Build): the design as given, the report, the hitboxes (the physical ship,
/// which every system reads: the sprites are drawn from it) and the dressing (what the sprites draw beyond it, with no
/// physical effect).</summary>
public sealed record Ship(Design Design, Report Report, Hitboxes Hitboxes, Dressing Dressing);

// ------------------------------------------------------------------ the report

public sealed class Report
{
    public string? Id { get; init; }
    public string? Name { get; init; }
    public bool Valid { get; init; }
    public required List<string> Errors { get; init; }
    public required List<string> Warnings { get; init; }
    /// <summary>The player's design, as given.</summary>
    public required Design Inputs { get; init; }
    public required Results Results { get; init; }
    /// <summary>The style's summary lines.</summary>
    public required List<string> Summary { get; init; }
    public required PlantReport Plant { get; init; }
    public required HullReport Hull { get; init; }
    /// <summary>How the fittings are mounted (fittings, with its defaults).</summary>
    public required FittingsReport Fittings { get; init; }
    public CrewReport? Crew { get; init; }
    public required List<DirectorReport> FireControl { get; init; }
    public BridgeReport? Bridge { get; init; }
    /// <summary>The batteries' resolved shells (Ammunition.Resolve), those that give them; null when none does.</summary>
    public List<BatteryShells>? Shells { get; init; }
    /// <summary>Every material the parts name, resolved (MaterialTemplates.Resolve), by name in ordinal order.</summary>
    public Dictionary<string, MaterialInput>? Materials { get; init; }
    public required OrderedDictionary<string, long> WeightGroupsT { get; init; }
    public required List<WeightReport> Weights { get; init; }
}

/// <summary>The headline numbers; the style adds its own (the optional ones at the end).</summary>
public sealed class Results
{
    public double LengthM { get; set; }
    public double BeamM { get; set; }
    public double BlockCoefficient { get; set; }
    public long StandardDisplacementT { get; set; }
    public long FullDisplacementT { get; set; }
    public double DraughtM { get; set; }
    public double DepthM { get; set; }
    public double FreeboardM { get; set; }
    public double PowerShp { get; set; }
    public long FuelT { get; set; }
    public long Crew { get; set; }
    public double GmFullM { get; set; }
    public double GmLightM { get; set; }
    public double RollPeriodS { get; set; }
    public long? WindageM2 { get; set; }
    public double? GaleHeelDeg { get; set; }
    public string? GaleHeelCondition { get; set; }
    public double? DeckEdgeDeg { get; set; }
    public long? DeckEdgeWindKn { get; set; }
    public double TrimM { get; set; }
    public double LcgM { get; set; }
    public double LcbM { get; set; }
    public double LayoutShiftM { get; set; }
    /// <summary>How many adjacent main compartments she floats with flooded, up to Floodable.MaxRun (protection-plan.md H7).</summary>
    public long CompartmentStandard { get; set; }

    // carriers
    public double? Aircraft { get; set; }
    public long? AircraftCapacity { get; set; }
    public long? HangarAreaM2 { get; set; }
    public string? FlightDeck { get; set; }
    public double[]? FlightDeckM { get; set; }
    public double? FlightDeckHeightM { get; set; }

    // planing craft
    public double? VolumetricFroude { get; set; }
    public double? PowerToWeightHpPerT { get; set; }
    public string? PowerModel { get; set; }

    // merchants
    public double? CargoT { get; set; }
    public long? DeadweightT { get; set; }
    public string? CargoKind { get; set; }
    public long? Holds { get; set; }
    public string? MachineryPosition { get; set; }
}

/// <summary>The plant's static numbers for the game and how it sits in the hull.</summary>
public sealed class PlantReport
{
    public required string Name { get; init; }
    public required string Fuel { get; init; }
    public long RatedKw { get; init; }
    public double RatedShp { get; init; }
    public long ContinuousKw { get; init; }
    public double OverloadMax { get; init; }
    public long Shafts { get; init; }
    public long Units { get; init; }
    public double UnitMw { get; init; }
    public double WeightT { get; init; }
    public double SfcGPerKwh { get; init; }
    public required PartLoad PartLoad { get; init; }
    public required string Draught { get; init; }
    public double? NaturalFraction { get; init; }
    public double Stress { get; init; }
    public required string Transmission { get; init; }
    [JsonConverter(typeof(ArrangementConverter))]
    public required Arrangement Arrangement { get; init; }
    public long Crew { get; init; }
    /// <summary>The boilers' and engines' kinds (the tech's; docs/battle/shell-contents.md C1b).</summary>
    public string Boilers { get; init; } = "small_tube";
    public string Engines { get; init; } = "vte";
    public double MachineryLengthM { get; set; }
    public long BoilerRooms { get; set; }
    public long EngineRooms { get; set; }
    public long? Rows { get; set; }
    public double ProtrusionM { get; set; }
    public SpaceM SpaceM { get; set; } = new(0, 0);
    public long WingBunkersT { get; set; }
    public double EndBunkersM { get; set; }
    public long Funnels { get; set; }
    public double FunnelGasAreaM2 { get; set; }
    [JsonPropertyName("funnel_gas_velocity_m_s")]
    public double FunnelGasVelocityMS { get; set; }
    public double SmokeReachM { get; set; }
    /// <summary>The smoke's facts (docs/battle/smoke.md Z0): the funnel gas's temperature, K, and its volume a kg of fuel,
    /// m³; the smoke's extinction area a kg of fuel, m²; and the fuel burnt, kg/s, at shares of the rated power (the
    /// overload's top last).</summary>
    public double GasTempK { get; init; }
    public double GasM3PerKg { get; init; }
    public double SmokeM2PerKg { get; init; }
    public double[] FuelShares { get; init; } = [];
    public double[] FuelKgS { get; init; } = [];
}

public sealed record SpaceM(double Width, double Height);

public sealed record PartLoad(string Curve, double[] Loads, double[] Multipliers, double OverloadPerTenth);

/// <summary>The hull structure and its girder amidships, for the damage model (only StructureT without the plate
/// model).</summary>
public sealed class HullReport
{
    public string? Construction { get; init; }
    /// <summary>How the shell plating and the internals are joined (hull.construction; welded when it doesn't say).</summary>
    public Joint Shell { get; init; }
    public Joint Internals { get; init; }
    public double StructureT { get; init; }
    public double? MinGaugeT { get; init; }
    public double? StrengthT { get; init; }
    public double? PlateMinMm { get; init; }
    public double? PlateStrengthMm { get; init; }
    public double? ShellPlatingT { get; init; }
    public Girder? Girder { get; init; }
}

/// <summary>The fittings as the damage model reads them: their shock grade (Fittings).</summary>
public sealed record FittingsReport(ShockGrade ShockGrade);

public sealed record Girder(double AllowableStressMpa, double RequiredM4, double PlatingM4, double ArmourDecksM4);

public sealed record DirectorReport(string Id, string? Battery, double X, double Y, double EyeHeightM, double HorizonKm, double RangefinderM,
    double ArmourMm, double RadarT, double WeightT);

/// <summary>The navigating bridge's view (warships).</summary>
public sealed record BridgeReport(long Level, long TowerLevels, double EyeHeightM, double HorizonKm, bool SeesOverTurrets,
    long LevelToSeeOverTurrets);

public sealed record WeightReport(string Name, string Group, double T, double X, double Z);

// ------------------------------------------------------------------ the hitboxes

/// <summary>hitboxes.json: components with exact shapes in ship-local metres and heights above the main deck, the hull's
/// armour, plating and hydrostatics, and its subdivision.</summary>
public sealed class Hitboxes
{
    public string Units => "metres";
    public string Frame => "ship-local: origin = ship centre = sprite centre, +x toward bow, +y toward starboard; " +
                           "angles clockwise from dead ahead";
    public string Heights => "base/top/z are metres above the main deck (negative = below it)";
    public string TurretLocal => "turret 'local' polygons are in turret space (pivot at 0,0, barrels along +x); " +
                                 "rotate by the current turret angle, then add (x, y)";
    public double Length { get; init; }
    public double Beam { get; init; }
    public required Vertical Vertical { get; init; }
    /// <summary>The main deck's outline. On a wall-sided hull it is the planform's; where the sides lean in above the
    /// widest point (tumblehome) it is narrower, and HullForm has the side at every height.</summary>
    public required List<Pt> Hull { get; init; }
    /// <summary>The planform's ends, every value filled in: new Hull(new HullSpec(Length, Beam, Bow, Stern)) is the hull
    /// at its maximum beam, for insets and half-breadths.</summary>
    public required HullEnd Bow { get; init; }
    public required HullEnd Stern { get; init; }
    public required Hydrostatics Hydrostatics { get; init; }
    public required HullFormReport HullForm { get; init; }
    public required ArmourReport Armour { get; init; }
    public required HullPlates Plating { get; init; }
    /// <summary>The gun and torpedo mounts' types by id (a mount's Type): the size, barrels and shape each mount's Local
    /// polygons are made from.</summary>
    public required OrderedDictionary<string, TurretType> TurretTypes { get; init; }
    public required List<Component> Components { get; init; }
    public required List<SubDeck> Decks { get; init; }
    public required List<Tier> Tiers { get; init; }
    public required List<Section> Sections { get; init; }
    /// <summary>Whether the main bulkheads have doors below the damage-control deck (subdivision.doors_below): the open-door
    /// path for flooding, for the damage model's damage control (protection-plan.md H7).</summary>
    public bool DoorsBelow { get; init; }
    public required List<Bulkhead> Bulkheads { get; init; }
    public required List<Cell> Cells { get; init; }
    public required List<Room> Rooms { get; init; }
}

public sealed class Vertical
{
    public double Keel { get; init; }
    public double Waterline { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public double? ArmourDeck { get; init; }
    public double Draught { get; init; }
    public double Depth { get; init; }
    public double Freeboard { get; init; }
    public List<RaisedReport>? Raised { get; init; }
    /// <summary>The widest point's height (above the main deck, so negative) where the sides lean in above it
    /// (tumblehome); absent on a wall-sided hull.</summary>
    public double? Knuckle { get; init; }
}

public sealed record RaisedReport(string Id, double X0, double X1, double Top);

/// <summary>The full-load hydrostatics a game needs to settle, trim and heel a flooded ship by added weight.</summary>
public sealed class Hydrostatics
{
    public long DisplacementT { get; init; }
    public long VolumeM3 { get; init; }
    public double WaterplaneM2 { get; init; }
    public double Lcf { get; init; }
    public double Lcg { get; init; }
    public double Lcb { get; init; }
    public double Kg { get; init; }
    public double Kb { get; init; }
    public double GmT { get; init; }
    public double GmL { get; init; }
    [JsonPropertyName("i_t_m4")]
    public long ITM4 { get; init; }
    [JsonPropertyName("i_l_m4")]
    public long ILM4 { get; init; }
    public double TpcT { get; init; }
    public double MctTm { get; init; }
}

public sealed record HullFormReport(double MidshipCoefficient, double WaterplaneCoefficient, List<StationReport> Stations)
{
    /// <summary>geometry.table_half_width: the hull's half-breadth at x and height z (above the main deck), bilinear
    /// between stations and heights. Off the ends and under a station's keel nothing; above its top height, the top's.
    /// The one reader of the exported form: views and the game share it.</summary>
    public double HalfWidth(double x, double z)
    {
        var st = Stations;
        if (st.Count < 2 || x <= st[0].X || x >= st[^1].X)
            return 0.0;
        int i = 0;
        while (i < st.Count - 2 && st[i + 1].X < x)
            i++;
        static double At(StationReport s, double z)
        {
            var (zs, ys) = (s.Z, s.Y);
            if (z >= zs[^1])
                return ys[^1];
            if (z < zs[0])
                return 0.0;
            int j = 0;
            while (zs[j + 1] < z)
                j++;
            double f = zs[j + 1] > zs[j] ? (z - zs[j]) / (zs[j + 1] - zs[j]) : 0.0;
            return ys[j] + (ys[j + 1] - ys[j]) * f;
        }
        var (a, b) = (st[i], st[i + 1]);
        double fx = b.X > a.X ? (x - a.X) / (b.X - a.X) : 0.0;
        double wa = At(a, z);
        return wa + (At(b, z) - wa) * fx;
    }
}

public static class HullFormExtensions
{
    /// <summary>The hull's widest half-breadth at x over all heights: the outline seen from above (with tumblehome
    /// wider than the deck). Exact for the table: HalfWidth is piecewise linear in z between the two stations'
    /// heights, so its largest value is at one of them.</summary>
    public static double MaxHalfWidth(this HullFormReport f, double x)
    {
        var st = f.Stations;
        if (st.Count < 2 || x <= st[0].X || x >= st[^1].X)
            return 0.0;
        int i = 0;
        while (i < st.Count - 2 && st[i + 1].X < x)
            i++;
        double best = 0.0;
        foreach (var s in new[] { st[i], st[i + 1] })
            foreach (var z in s.Z)
                best = Math.Max(best, f.HalfWidth(x, z));
        return best;
    }

    /// <summary>The outline seen from above as a closed polygon (port side aft to fore, then starboard), n + 1
    /// stations closer at the ends.</summary>
    public static List<Pt> Silhouette(this HullFormReport f, double length, int n = 260)
    {
        var pts = new List<(double X, double W)>();
        for (int k = 0; k <= n; k++)
        {
            double x = -length / 2 + length * (1 - Maths.Cos(Math.PI * k / n)) / 2, w = f.MaxHalfWidth(x);
            if (w > 0.01)
                pts.Add((x, w));
        }
        return [.. pts.Select(p => new Pt(p.X, -p.W)), .. Enumerable.Reverse(pts).Select(p => new Pt(p.X, p.W))];
    }
}

/// <summary>The hull's side at height h over the main deck seen from above, read from the exported form.</summary>
public sealed class FormPlanform(HullFormReport form, double length, double beam, double h) : Planform(length, beam)
{
    public override double HalfWidth(double x) => form.HalfWidth(x, h);
}

/// <summary>A hull station: its half-breadths Y at heights Z.</summary>
public sealed record StationReport(double X, double[] Z, double[] Y);

public sealed class ArmourReport
{
    public BeltReport? Belt { get; set; }
    public List<StrakeReport>? Strakes { get; set; }
    public List<ArmourBulkheadReport>? Bulkheads { get; set; }
    public List<ArmourDeckReport>? Decks { get; set; }
    /// <summary>The inclined plates each side: the decks' slopes (protection-plan.md H6).</summary>
    public List<InclinedReport>? Inclined { get; set; }
    /// <summary>The uptakes' gratings in the armour decks as a share of the deck's plate (armour.gratings; null: the
    /// default, Armour.GratingShareDefault).</summary>
    public double? Gratings { get; set; }
}

/// <summary>A side plate's backing (docs/battle/shells-armour-damage.md P7): Mm of Material behind it.</summary>
public sealed record BackingReport(double Mm, string? Material);

/// <summary>An inclined longitudinal plate each side (protection-plan.md H6): over X0..X1 from Z0 up to Z1, U0 in from
/// the side at Z0 and U1 at Z1 (linear between), the side's half-breadth taken at SideZ; Kind slope (a deck's), belt or
/// zone (an internal belt's).</summary>
public sealed record InclinedReport(string Id, string Kind, double ThicknessMm, double X0, double X1, double Z0, double Z1, double U0, double U1,
    double SideZ)
{
    public string? Material { get; init; }
    public double? BottomMm { get; init; }
    public double? TaperFrom { get; init; }
}

public sealed record BeltReport(double ThicknessMm, double X0, double X1, double Bottom, double Top)
{
    public string? Material { get; init; }
    public double? BottomMm { get; init; }
    public double? TaperFrom { get; init; }
    /// <summary>Its lean off the upright, its top outboard (protection-plan.md H6); "internal" when it stands inside the
    /// shell, where it and its zones are inclined plates (Inclined) rather than side armour.</summary>
    public double? InclineDeg { get; init; }
    public string? Position { get; init; }
    public BackingReport? Backing { get; init; }
}

public sealed record StrakeReport(string Id, string Kind, Extent Extent, double ThicknessMm, double X0, double X1, double Bottom, double Top)
{
    public double? TipMm { get; init; }
    public string? Material { get; init; }
    /// <summary>A zone of the belt (kind "zone": over the magazines, in place of the belt there) tapers as the belt does,
    /// and leans as it does.</summary>
    public double? BottomMm { get; init; }
    public double? TaperFrom { get; init; }
    public double? InclineDeg { get; init; }
    public BackingReport? Backing { get; init; }
}

/// <summary>An armoured transverse bulkhead: ThicknessMm from Top down, LowerMm under LowerTop when it's thinner there.</summary>
public sealed record ArmourBulkheadReport(string Id, double X, double ThicknessMm, double Bottom, double Top, string? Material)
{
    public double? LowerMm { get; init; }
    public double? LowerTop { get; init; }
    /// <summary>Narrower than the hull: this wide about the centreline (the steering gear's box, a magazine box).</summary>
    public double? W { get; init; }
}

public sealed record ArmourDeckReport(string Deck, double ThicknessMm, Extent Extent, double X0, double X1, double Z, bool Main, bool Roof,
    string? Material)
{
    /// <summary>Narrower than the hull: this wide about the centreline (the steering gear's box, a magazine box).</summary>
    public double? W { get; init; }
    /// <summary>A deck with slopes (protection-plan.md H6): the flat stops SlopeReach in from the side, the side's
    /// half-breadth taken at SlopeFoot, where the slope (in Inclined) meets it.</summary>
    public double? SlopeReach { get; init; }
    public double? SlopeFoot { get; init; }
}

/// <summary>One hitbox component. Kind says which it is and so which of the optional fields it has: a gun or torpedo
/// mount, barbette, superstructure block, conning tower, funnel, uptake, casing, deck, sponson, AA mount, mast, hangar
/// bay, shaft, shaft alley, propeller, rudder or submerged torpedo tube.</summary>
public sealed class Component
{
    public required string Id { get; init; }
    public required ComponentKind Kind { get; init; }
    public string? Type { get; init; }
    public string? Role { get; init; }
    /// <summary>A superstructure block's level on what it stands on (1: the lowest).</summary>
    public long? Level { get; init; }
    public double? CalibreMm { get; init; }
    public double? CalibreLength { get; init; }
    public string? Shape { get; init; }
    public List<Pt>? Points { get; init; }
    public Rrect? Rrect { get; set; }
    public double? X { get; init; }
    public double? Y { get; init; }
    public double? Z { get; init; }
    public double? R { get; init; }
    public double[]? P0 { get; init; }
    public double[]? P1 { get; init; }
    public double Base { get; init; }
    public double Top { get; init; }
    public double? ArmourMm { get; set; }
    public TurretArmour? Armour { get; set; }
    public string? Material { get; set; }
    public double? PlateMm { get; set; }
    public double? WoodMm { get; set; }
    public double? BroadphaseR { get; init; }
    public bool? Rotating { get; init; }
    public double? RestDeg { get; init; }
    public List<double[]>? ArcsDeg { get; init; }
    public double[]? TraverseDeg { get; init; }
    public TurretLocal? Local { get; init; }
    public long? Rounds { get; set; }
    public long? ReadyRounds { get; set; }
    public double? ReadyT { get; set; }
    public long? Torpedoes { get; set; }
    public long? WarheadKg { get; set; }
    public string? Magazine { get; set; }
    /// <summary>A barbette's gun mount (its id).</summary>
    public string? Mount { get; set; }
    /// <summary>A gun in a casemate, in the hull's side or a deckhouse's.</summary>
    public bool? Casemate { get; set; }
    public string? Barbette { get; set; }
    public string? Battery { get; set; }
    public double? RangefinderM { get; set; }
    public bool? Radar { get; set; }
    public long? Crew { get; set; }
    public List<string>? Smoke { get; set; }
    public List<string>? BoilerRooms { get; init; }
    /// <summary>A funnel's uptake openings.</summary>
    public long? Pipes { get; init; }
    public string? Funnel { get; init; }
    public string? Position { get; init; }
    public double? LeavesHullX { get; init; }
    public string? Propeller { get; init; }
    public string? EngineRoom { get; init; }
    public string? Alley { get; init; }
    public string? Shaft { get; init; }
    public double? DiameterM { get; init; }
    /// <summary>A searchlight's mirror, m.</summary>
    public double? MirrorM { get; init; }
    /// <summary>What carries a searchlight: a block's, funnel's or mast's id (none: the deck).</summary>
    public string? On { get; init; }
    public double? AreaM2 { get; init; }
    public string? Steering { get; init; }
    /// <summary>A submerged torpedo tube's room.</summary>
    public string? Room { get; init; }
    public long? BattleCrew { get; set; }
}

public sealed record Rrect(double X0, double X1, double Y0, double Y1, double Rf, double Rb);

public sealed record TurretArmour(double Face, long Side, long Rear, long Roof);

/// <summary>A turret's polygons in turret space: pivot at 0,0, barrels along +x.</summary>
public sealed record TurretLocal(List<Pt> Body, List<List<Pt>> Parts, List<List<Pt>> Barrels);

// ------------------------------------------------------------------ the subdivision

/// <summary>The hull below the main deck as a grid of watertight cells, and the rooms that own them.</summary>
public sealed record SubdivisionData(List<SubDeck> Decks, List<Tier> Tiers, List<Section> Sections, List<Bulkhead> Bulkheads,
    List<Cell> Cells, List<Room> Rooms);

/// <summary>A deck of the subdivision, Z above the main deck; armoured ones have their plate (or Plates).</summary>
public sealed class SubDeck
{
    public required string Id { get; init; }
    public required string Kind { get; init; }
    public long? Deck { get; init; }
    public double Z { get; set; }
    public List<double[]>? Spans { get; init; }
    public double? ArmourMm { get; set; }
    public double? X0 { get; set; }
    public double? X1 { get; set; }
    public string? Material { get; set; }
    public List<DeckPlate>? Plates { get; set; }
    public double? PlateMm { get; set; }
    public double? PlateEndMm { get; set; }
    public double? WoodMm { get; set; }

    public sealed record DeckPlate(double ArmourMm, double X0, double X1)
    {
        public string? Material { get; init; }
    }
}

/// <summary>The space between two decks.</summary>
public sealed class Tier
{
    public required string Id { get; init; }
    public double Base { get; set; }
    public double Top { get; set; }
    public bool BelowWaterline { get; init; }
    /// <summary>How much of it is under the waterline, 0..1.</summary>
    public double Submerged { get; set; }
    public required string Floor { get; init; }
    public required string Ceiling { get; init; }
    public List<double[]>? Spans { get; init; }
}

public sealed record Section(string Id, double X0, double X1);

/// <summary>A transverse bulkhead (X) or a longitudinal one (Section, Side, Y, X0..X1).</summary>
public sealed class Bulkhead
{
    public required string Id { get; init; }
    public required string Kind { get; init; }
    public double? X { get; init; }
    public string? Section { get; init; }
    public string? Side { get; init; }
    public double? Y { get; init; }
    public double? X0 { get; init; }
    public double? X1 { get; init; }
    public double Base { get; set; }
    public double Top { get; init; }
    public double? ArmourMm { get; set; }
    public double? ArmourBottom { get; set; }
    public double? ArmourTop { get; set; }
    public double? ArmourLowerMm { get; set; }
    public double? ArmourLowerTop { get; set; }
    public string? ArmourMaterial { get; set; }
    public double? PlateMm { get; set; }
    /// <summary>A main bulkhead's lowest strake, thicker, up to PlateLowTop (protection-plan.md H3).</summary>
    public double? PlateLowMm { get; set; }
    public double? PlateLowTop { get; set; }
}

/// <summary>A watertight cell: one section x tier x band.</summary>
public sealed class Cell
{
    public required string Id { get; init; }
    public required string Section { get; init; }
    public required string Tier { get; init; }
    public required string Band { get; init; }
    public double X0 { get; set; }
    public double X1 { get; set; }
    public double Y0 { get; set; }
    public double Y1 { get; set; }
    public double Base { get; set; }
    public double Top { get; set; }
    public bool BelowWaterline { get; init; }
    public double VolumeM3 { get; set; }
    public bool? Citadel { get; set; }
    public List<double>? ArmourAboveMm { get; set; }
    public List<string?>? ArmourAboveMaterial { get; set; }
    public long? BeltMm { get; set; }
    public string? BeltMaterial { get; set; }
    public double? TdsM { get; set; }
    public long? Crew { get; set; }
    public long? BattleCrew { get; set; }
    public string Room { get; set; } = "";
    public List<string>? Also { get; set; }
    public double Permeability { get; set; }
    /// <summary>The share of its free space full of liquid, and the liquid's t/m³ (docs/battle/explosions.md EX5c): oil fuel or water
    /// where her plant stows it (the double bottom, the TDS, oil bunkers and tanks). Null: none.</summary>
    public double? Liquid { get; set; }
    public double? LiquidT { get; set; }
    /// <summary>[cell id, what joins them: "open" (same room), a deck or a bulkhead].</summary>
    public List<string[]> Neighbours { get; set; } = [];
    /// <summary>The shafts and alleys that pass through.</summary>
    public List<string>? Through { get; set; }

    [JsonIgnore] internal int Si, Ti, T0;
    [JsonIgnore] internal double VUnder, VOver;
    [JsonIgnore] internal bool Merged;
}

/// <summary>A room: the cells it owns (and, Shared, one it shares with another room).</summary>
public sealed record Room
{
    public required string Id { get; init; }
    public required RoomKind Kind { get; init; }
    public List<string> Cells { get; set; } = [];
    public string? Fuel { get; init; }
    public double? Tonnes { get; set; }
    public string? Mount { get; init; }
    public List<string>? Mounts { get; init; }
    /// <summary>A torpedo room's submerged tubes.</summary>
    public List<string>? Tubes { get; init; }
    public bool? Shared { get; set; }
    public long? Crew { get; set; }
    public long? BattleCrew { get; set; }
    public List<string>? Shafts { get; set; }
    public List<string>? Rudders { get; set; }
    public double VolumeM3 { get; set; }
    public double X0 { get; set; }
    public double X1 { get; set; }
    public double Base { get; set; }
    public double Top { get; set; }
}
