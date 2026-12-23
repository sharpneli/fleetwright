using System.Text.Json.Serialization;

namespace Fleetwright.Shipgen.Render;

/// <summary>A look's colours by palette key (Data/looks.jsonc documents them): a single colour, or a list for the
/// keys that are one ("levels", lightest last; "camo").</summary>
public sealed class Palette
{
    readonly Dictionary<string, Paint> paints;

    public Palette(IEnumerable<KeyValuePair<string, Paint>> paints) => this.paints = new(paints, StringComparer.Ordinal);

    public string this[string key] => paints[key].Colour;

    /// <summary>A list entry's colours.</summary>
    public IReadOnlyList<string> Colours(string key) => paints[key].Colours;

    public bool TryGet(string key, out string colour)
    {
        bool ok = paints.TryGetValue(key, out var p) && p.Count > 0;
        colour = ok ? p!.Colour : "";
        return ok;
    }

    /// <summary>The key's colour, or fallback when the palette has none.</summary>
    public string Or(string key, string fallback) => TryGet(key, out var c) ? c : fallback;

    public bool Has(string key) => paints.TryGetValue(key, out var p) && p.Count > 0;

    public IReadOnlyDictionary<string, Paint> Paints => paints;

    /// <summary>This palette with over's entries on top.</summary>
    public Palette Over(IEnumerable<KeyValuePair<string, Paint>>? over) =>
        over is null ? this : new(paints.Concat(over).GroupBy(kv => kv.Key).Select(g => g.Last()));
}

/// <summary>A look's drawing variations (Data/looks.jsonc, "shapes"): how it builds its blocks, funnels, masts and
/// turrets and what it paints on deck. Null: the drawing's default.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record Shapes
{
    /// <summary>The deck gear's kit (gear_kits), by default the style's or the era's; "none" for a bare deck.</summary>
    public string? Gear { get; init; }
    /// <summary>The look's navy: whose boats and gear.</summary>
    [JsonIgnore] public string? Navy { get; init; }

    /// <summary>What a wooden deck and a steel one are laid with: "planks", "plates" or "lino" (linoleum in strips under
    /// brass edging). Unset: planks on wood, plates on steel.</summary>
    public string? WoodFinish { get; init; }
    public string? SteelFinish { get; init; }
    public double? RoofPlanks { get; init; }
    public bool? RoofRails { get; init; }


    // superstructure: "chamfer", "tower", "boxy", "soft", "bowfront"; block_round overrides the corner rounding
    public string? Blocks { get; init; }
    public double? TowerLevel { get; init; }
    public double[]? BlockRound { get; init; }

    // funnels: "box", "oval", "capped"; funnel_cap "pan" or "hat"
    public string? Funnel { get; init; }
    public string? FunnelCap { get; init; }
    public double? FunnelRound { get; init; }
    public double? FunnelSquareness { get; init; }
    public double? FunnelRake { get; init; }
    public double? FunnelBandW { get; init; }
    public double? FunnelBandH { get; init; }

    // paint
    public bool? Dazzle { get; init; }
    public double? DazzleDecks { get; init; }
    public double? DazzleUpperworks { get; init; }
    public DeckStripes? DeckStripes { get; init; }
    public bool? Awnings { get; init; }
    public bool? HullNumber { get; init; }
    /// <summary>The hull number (the design's own).</summary>
    public string? Number { get; init; }
    /// <summary>Guns painted black (the Victorian's), not in the ship's grey.</summary>
    public bool? BlackGuns { get; init; }
    /// <summary>Recognition bands across armoured turret roofs: palette keys or #rrggbb.</summary>
    public List<string>? TurretBands { get; init; }
}

/// <summary>Recognition stripes on the forecastle (and, Ends "both", the quarterdeck): N bands, chevrons (Slope) or
/// diagonals, in the given colours (palette keys or #rrggbb).</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DeckStripes(long? N, string? Pattern, double? Slope, List<string>? Colours, string? Ends);

/// <summary>sprite.json: how the game puts a ship's sprites together.</summary>
public sealed class SpriteMeta
{
    public string? Id { get; init; }
    public string? Name { get; init; }
    public double ScalePxPerM { get; init; }

    /// <summary>How worn she looks, 0 fresh from the yard to 1 the end of a long war (docs/visuals/sprite-rework.md, "Wear"):
    /// the design's, for a ship with none of her own. The bake is the same whatever it is.</summary>
    public double Wear { get; init; } = DefaultWear;
    public const double DefaultWear = 0.45;
    public required long[] SizePx { get; init; }
    public required double[] OriginPx { get; init; }
    public string Orientation { get; init; } = ShipSprites.Orientation;
    public string[] LayerOrder { get; init; } = ["hull", "turrets (ascending z)"];
    public required SpriteLayers Layers { get; init; }
    public required OrderedDictionary<string, TurretSprite> TurretTypes { get; init; }
    public required SpriteMips Mips { get; init; }
    public required SpriteShadow Shadow { get; init; }
    public required List<SpriteMount> Mounts { get; init; }
    public required List<long[]> MipRects { get; init; }
}

public sealed record SpriteLayers(string Hull, string HullMips);

public sealed record TurretSprite(string File, long[] SizePx, double[] PivotPx, string Desc, double CalibreMm, string MipsFile,
    List<long[]> MipRects)
{
    public double? CalibreLength { get; init; }
    /// <summary>Its roof over its foot, metres, the hitbox's (Geometry.TurretHeight): how tall it stands, for its shadow.</summary>
    public double TallM { get; init; }
}

public sealed record SpriteMips(long Levels, double[] ScalePxPerM, string Rule);

public sealed record SpriteShadow(string HeightMap, double HeightStepM, double DeckM, double MaxHeightM, string Note, string HeightMapMips);

/// <summary>A mount on the sprite: where its turret's pivot goes (metres and pixels), its draw order Z, its bearings and
/// its roof's height above the waterline.</summary>
public sealed record SpriteMount(string Id, ComponentKind Kind, string Type, double[] PosM, double[] Px, double RestDeg, List<double[]> ArcsDeg,
    double[]? TraverseDeg, long Z, double TopM)
{
    public string? Mount { get; init; }
}

/// <summary>The renderer's JSON: snake_case keys, nulls left out. Source-generated (AOT).</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
    AllowTrailingCommas = true, Converters = [typeof(PaintConverter)])]
[JsonSerializable(typeof(Shapes))]
[JsonSerializable(typeof(Dictionary<string, Paint>))]
[JsonSerializable(typeof(SpriteMeta))]
public sealed partial class RenderJson : JsonSerializerContext;

/// <summary>A look's materials (Data/looks.jsonc "materials"): a palette key, or a key the drawing sets
/// (<see cref="Style.Mat"/>), to (roughness, metallic). Anything unkeyed or unlisted is "paint".</summary>
public sealed class Materials(Dictionary<string, (double Roughness, double Metallic)> table)
{
    public const string Paint = "paint";

    /// <summary>For a drawing that isn't lit (the profile): everything paint.</summary>
    public static readonly Materials None = new([]);

    public IReadOnlyDictionary<string, (double Roughness, double Metallic)> Table => table;

    public (double Roughness, double Metallic) this[string? key] =>
        key != null && table.TryGetValue(key, out var m) ? m : table.GetValueOrDefault(Paint, (0.6, 0.0));
}
