using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fleetwright.Shipgen.Render;

/// <summary>looks: how a navy paints and builds its ships in a given era, with no effect on the design. The tables
/// (default_palette, style_palettes, navies) are Data/looks.jsonc, which also documents every key; this is the logic
/// that resolves a design's look into a palette and drawing shapes. A look is merged as JSON along its "from" chain,
/// then read as a Palette and Shapes.</summary>
public static class Looks
{
    /// <summary>looks.jsonc, parsed once. Shared and read-only: everything below copies before changing.</summary>
    static readonly JsonObject Data = LoadData();

    static JsonObject LoadData()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("looks.jsonc")
                      ?? throw new InvalidOperationException("looks.jsonc is not embedded");
        using var r = new StreamReader(s);
        return JsonFile.Parse(r.ReadToEnd())!.AsObject();
    }

    static JsonObject Obj(JsonNode? n) => n as JsonObject ?? [];

    static Dictionary<string, Paint> Paints(JsonNode? n) =>
        n is JsonObject o ? JsonSerializer.Deserialize(o, RenderJson.Default.DictionaryStringPaint)! : [];

    public static readonly Palette DefaultPalette = new(Paints(Data["default_palette"]));
    static readonly JsonObject DefaultMaterials = Obj(Data["default_materials"]);
    static readonly JsonObject EraMaterials = Obj(Data["era_materials"]);
    static readonly JsonObject EraWear = Obj(Data["era_wear"]);
    static readonly JsonObject StyleGear = Obj(Data["style_gear"]);
    /// <summary>The deck gear's kits as written, by name (<see cref="GearPlan"/>).</summary>
    internal static readonly JsonObject GearKits = Obj(Data["gear_kits"]);
    /// <summary>What each navy does its own way, by navy and era, over those.</summary>
    internal static readonly JsonObject NavyGear = Obj(Data["navy_gear"]);
    static readonly JsonObject Ends = Obj(Data["hull_ends"]), StyleEnds = Obj(Data["style_hull_ends"]), Turrets = Obj(Data["turret_shapes"]);
    static readonly JsonObject StylePalettes = Obj(Data["style_palettes"]);
    static readonly JsonObject NavyTable = Obj(Data["navies"]);

    /// <summary>The navies that have looks, as looks.jsonc lists them.</summary>
    public static IEnumerable<string> Navies => NavyTable.Select(kv => kv.Key);

    /// <summary>looks.validate: the design's look (navy, era) against looks.jsonc's navies and the eras below. The
    /// one list: validation, the designer's pickers and the drawing all read the table.</summary>
    public static List<string> Validate(Design design)
    {
        var lk = design.Look ?? new LookInput();
        var extra = lk.Extra.KeysOrEmpty().Order(StringComparer.Ordinal).ToList();
        var errs = extra.Count > 0 ? new List<string> { $"look has unknown keys: {string.Join(", ", extra)}" } : [];
        string navy = lk.Navy ?? "generic", era = lk.Era ?? "wwii";
        if (!Navies.Contains(navy))
            errs.Add($"look.navy = {Shipgen.Style.Quote(navy)}: use {string.Join(", ", Navies)}");
        if (!Eras.Contains(era))
            errs.Add($"look.era = {Shipgen.Style.Quote(era)}: use {string.Join(", ", Eras)}");
        return errs;
    }

    /// <summary>The eras a navy has a look for.</summary>
    public static IEnumerable<string> ErasOf(string navy) => LooksOf(navy).Select(kv => kv.Key);

    /// <summary>Colour groups an adjust operation can name (any palette key works too).</summary>
    static readonly Dictionary<string, string[]> Groups = new(StringComparer.Ordinal)
    {
        ["hull"] = ["hull"],
        ["decks"] = ["deck", "wood", "deck_line", "steel_line", "flight_deck"],
        ["upperworks"] = ["levels", "boat", "fitting", "crane"],
        ["armament"] = ["turret", "barbette", "barrel", "tube", "tub"],
        ["funnels"] = ["funnel", "funnel_cap", "funnel_band"],
        ["rigging"] = ["mast", "chain"],
        ["markings"] = ["marking", "stripe", "track", "recog_a", "recog_b", "number"],
        ["cargo"] = ["hatch", "hatch_coaming"],
        ["camouflage"] = ["camo"],
        ["canvas"] = ["awning"],
    };

    /// <summary>The styles that wear navy paint; an adjust with "styles": Naval leaves merchants their own colours.</summary>
    static readonly string[] Naval = ["warship", "carrier", "planing"];

    /// <summary>The eras a look can be drawn in, oldest first.</summary>
    public static readonly string[] Eras = ["victorian", "great_war", "treaty", "wwii", "cold_war"];

    // How muted each era's national looks are drawn (user, 2026-10-05: "a slowly diminishing wildness factor", from
    // the Great War, still the wildest, to the Cold War, which is muted by hand and gets none). 0 = as written; m takes
    // m of the saturation from the paint (MutePaint: decks, turret roofs, funnels) and m/2 from the hull and
    // upperworks (MuteBody, teak included), keeping each navy's own hue and lightness. Markings (MuteMarks: stripes,
    // camouflage, numbers, turret bands) also lose contrast, pulled m toward the look's own upperworks grey
    // (desaturating alone barely quietens a red and white pattern), and painted decks (dazzle_decks) fade by m. The
    // values were set by measuring the sprites' 90th-percentile chroma over every navy (heavy cruiser, Dreadnought,
    // destroyer): unmuted Great War 40, treaty 42, WWII 50 against the Cold War's 32; these give about 36, 35, 33.5,
    // an even step down. Naval styles only, except camouflage, which is navy paint on a merchant too. Every navy,
    // generic included; the Victorian liveries stay as written. (Pulling toward the generic look instead was tried:
    // blue decks mixed with generic teak turned a muddy brown and the navies lost their identity.)
    static readonly Dictionary<string, double> EraMute = new(StringComparer.Ordinal)
    {
        ["victorian"] = 0.0, ["great_war"] = 0.12, ["treaty"] = 0.27, ["wwii"] = 0.43, ["cold_war"] = 0.0,
    };
    static readonly string[] MutePaint = ["deck", "deck_line", "steel_line", "flight_deck", "turret", "barbette",
        "funnel", "funnel_band", "funnel_cap", "awning", "stripe"];
    static readonly string[] MuteBody = ["hull", "levels", "boat", "fitting", "tub", "wood"];   // teak is a material more than paint
    static readonly string[] MuteMarks = ["camo", "recog_a", "recog_b", "number"];


    // ------------------------------------------------------------------ colours

    static double[] Rgb3(string c) => [Convert.ToInt32(c[1..3], 16), Convert.ToInt32(c[3..5], 16), Convert.ToInt32(c[5..7], 16)];

    static string Hex(double[] c) =>
        "#" + string.Concat(c.Select(v => Math.Max(0L, Math.Min(255L, (long)Math.Round(v))).ToString("x2")));

    static double[] Mix(double[] a, double[] b, double t) => [.. a.Zip(b, (x, y) => x + (y - x) * t)];

    /// <summary>One adjust operation from looks.jsonc: lighten (toward white, or black when negative), saturate (away
    /// from or toward grey), tint (toward a colour by an amount), in that order, on the palette keys (null: all) of
    /// the styles it names (null: every style).</summary>
    public sealed record Adjust(double Lighten = 0, double Saturate = 0, (string Colour, double K)? Tint = null)
    {
        public HashSet<string>? Keys { get; init; }
        public List<string>? Styles { get; init; }

        public static Adjust From(JsonObject o)
        {
            List<string> Strings(JsonNode? n) => n is JsonArray a ? [.. a.Select(x => (string)x!)] : [(string)n!];
            HashSet<string>? keys = null;
            if (o["keys"] is { } k && !(k is JsonArray { Count: 0 } || (k is JsonValue v && (string?)v is null or "")))
            {
                var names = Strings(k);
                if (!names.Contains("all"))
                    keys = [.. names.SelectMany(n => Groups.TryGetValue(n, out var g) ? g : [n])];
            }
            var tint = o["tint"] is JsonArray { Count: 2 } t ? ((string)t[0]!, (double)t[1]!) : ((string, double)?)null;
            return new Adjust((double?)o["lighten"] ?? 0, (double?)o["saturate"] ?? 0, tint)
            {
                Keys = keys, Styles = o["styles"] is JsonArray s ? Strings(s) : null,
            };
        }
    }

    /// <summary>One adjust operation on one #rrggbb colour.</summary>
    public static string AdjustColour(string c, Adjust op)
    {
        var rgb = Rgb3(c);
        double k = op.Lighten;
        if (k != 0)
            rgb = Mix(rgb, k > 0 ? [255, 255, 255] : [0, 0, 0], Math.Abs(k));
        k = op.Saturate;
        if (k != 0)
        {
            double g = 0.299 * rgb[0] + 0.587 * rgb[1] + 0.114 * rgb[2];
            double[] grey = [g, g, g];
            rgb = k < 0 ? Mix(rgb, grey, -k) : [.. rgb.Zip(grey, (v, gg) => v + (v - gg) * k)];
        }
        if (op.Tint is { } tint)
            rgb = Mix(rgb, Rgb3(tint.Colour), tint.K);
        return Hex(rgb);
    }

    /// <summary>pal with each adjust operation applied in turn. List values (levels) are adjusted item by item.</summary>
    static Dictionary<string, Paint> AdjustPalette(Dictionary<string, Paint> pal, IEnumerable<Adjust> ops)
    {
        pal = new(pal, StringComparer.Ordinal);
        foreach (var op in ops)
            foreach (var k in pal.Keys.ToList())
                if (op.Keys is null || op.Keys.Contains(k))
                    pal[k] = pal[k].Select(c => AdjustColour(c, op));
        return pal;
    }

    // ------------------------------------------------------------------ looks

    /// <summary>The design's look with the defaults filled in (generic, wwii).</summary>
    public static LookInput LookOf(Design design) =>
        new() { Navy = design.Look?.Navy ?? "generic", Era = design.Look?.Era ?? "wwii", Number = design.Look?.Number, Wear = design.Look?.Wear };

    static JsonObject LooksOf(string navy) => Obj(Obj(NavyTable[navy])["eras"]);

    /// <summary>The (navy, era) actually drawn: the design's navy, or "generic" if that navy has no entry for the era.</summary>
    public static (string Navy, string Era) Resolve(Design design)
    {
        var lk = LookOf(design);
        string navy = lk.Navy!, era = lk.Era!;
        return (LooksOf(navy).ContainsKey(era) ? navy : "generic", era);
    }

    /// <summary>The look as text for the preview sheet, e.g. "kure / wwii" ("" for the default look).</summary>
    public static string LookLabel(Design design)
    {
        var lk = LookOf(design);
        if (lk.Navy == "generic" && lk.Era == "wwii")
            return "";
        var (navy, _) = Resolve(design);
        return $"{lk.Navy} / {lk.Era}" + (navy != lk.Navy ? " (drawn as generic)" : "");
    }

    /// <summary>The objects merged key by key, later ones winning (a copy: the inputs are left alone).</summary>
    static JsonObject Merge(params JsonNode?[] objs)
    {
        var result = new JsonObject();
        foreach (var o in objs.OfType<JsonObject>())
            foreach (var (k, v) in o)
                result[k] = v?.DeepClone();
        return result;
    }

    /// <summary>{style: {...}} merged style by style.</summary>
    static JsonObject ByStyleMerge(JsonNode? a, JsonNode? b)
    {
        var (oa, ob) = (Obj(a), Obj(b));
        var result = new JsonObject();
        foreach (var s in oa.Select(kv => kv.Key).Concat(ob.Select(kv => kv.Key)).Distinct())
            result[s] = Merge(oa[s], ob[s]);
        return result;
    }

    static JsonArray Cat(JsonNode? a, JsonNode? b) =>
        [.. (a as JsonArray ?? []).Select(x => x?.DeepClone()), .. (b as JsonArray ?? []).Select(x => x?.DeepClone())];

    /// <summary>One look with its "from" chain resolved: every key filled in, adjust lists concatenated.</summary>
    static JsonObject Look(string navy, string era, List<(string, string)>? seen = null)
    {
        seen ??= [];
        if (seen.Contains((navy, era)))
            throw new InvalidOperationException($"look {navy}/{era}: 'from' loops back on itself");
        var lk = Obj(LooksOf(navy)[era]);
        if (lk["from"] is not { } from)
            return Merge(new JsonObject { ["palette"] = new JsonObject(), ["by_style"] = new JsonObject(), ["turrets"] = "standard",
                ["shapes"] = new JsonObject(), ["materials"] = new JsonObject() }, lk);
        string src = (string)from!;
        var (pn, pe) = src.Contains('/') ? (src.Split('/')[0], src.Split('/')[1]) : (navy, src);
        var base_ = Look(pn, pe, [.. seen, (navy, era)]);
        var own = Merge(lk);
        own.Remove("from");
        var result = Merge(base_, own);
        foreach (var k in new[] { "palette", "shapes", "materials" })
            result[k] = Merge(base_[k], lk[k]);
        foreach (var k in new[] { "by_style", "shapes_by_style" })
            result[k] = ByStyleMerge(base_[k], lk[k]);
        result["adjust"] = Cat(base_["adjust"], lk["adjust"]);
        var (ab, al) = (Obj(base_["adjust_by_style"]), Obj(lk["adjust_by_style"]));
        var abs = new JsonObject();
        foreach (var s in ab.Select(kv => kv.Key).Concat(al.Select(kv => kv.Key)).Distinct())
            abs[s] = Cat(ab[s], al[s]);
        result["adjust_by_style"] = abs;
        return result;
    }

    static JsonObject Get(Design design)
    {
        var (navy, era) = Resolve(design);
        return Look(navy, era);
    }

    /// <summary>The shape her navy and era give her armoured turrets (TurretShape.All).</summary>
    public static string TurretShape(Design design)
    {
        var (navy, era) = Resolve(design);
        var of = Obj(Turrets[navy]);
        return (string)(of[era] ?? of["*"])!;
    }

    /// <summary>How the look's profile draws armoured turrets ("standard" or SideArt.LookTurretBody's); the plan's are
    /// <see cref="TurretShape"/>'s.</summary>
    public static string TurretLook(Design design) => (string)Get(design)["turrets"]!;

    /// <summary>Under this beam, metres, a ship is a torpedo craft to <see cref="HullEnds"/>.</summary>
    const double SmallBeamM = 16;

    /// <summary>The bow and stern her navy and era give her deck (HullShape.Bows, Sterns), or null for a style that keeps the
    /// hull's own. Torpedo craft had no rams, ploughs or long necks, and the late ones were cut square.</summary>
    public static (string Bow, string Stern)? HullEnds(Design design, double beam)
    {
        var (navy, era) = Resolve(design);
        var of = StyleEnds.ContainsKey(design.StyleName) ? Obj(StyleEnds[design.StyleName]) : Obj(Ends[navy]);
        if ((of[era] ?? of["*"]) is not JsonArray { Count: 2 } a)
            return null;
        string bow = (string)a[0]!, stern = (string)a[1]!;
        if (beam < SmallBeamM && design.StyleName == "warship")
        {
            bow = bow switch { "ram" or "plough" => "straight", "bluff" or "needle" => "clipper", _ => bow };
            stern = era is "wwii" or "cold_war" ? "transom" : stern;
        }
        return (bow, stern);
    }

    /// <summary>EraMute for the design's look, or 0 where muting doesn't apply (merchants, but for their marks).</summary>
    static double MuteAmount(Design design, bool marks = false)
    {
        var (_, era) = Resolve(design);
        if (!Naval.Contains(design.StyleName) && !marks)
            return 0.0;
        return EraMute.GetValueOrDefault(era, 0.0);
    }

    /// <summary>c with m of its saturation taken away, and with a ref (a mark's background) pulled m toward it.</summary>
    static string MuteColour(string c, double m, string? ref_ = null)
    {
        c = AdjustColour(c, new Adjust(Saturate: -m));
        return ref_ != null ? AdjustColour(c, new Adjust(Tint: (ref_, m))) : c;
    }

    static string MarksRef(Design design) => DefaultPalette.Over(Overrides(design with { Palette = null }, mute: false)).Colours("levels")[1];

    /// <summary>Whose deck gear a design carries: its style's kit in the era, else the era's own.</summary>
    static string GearKit(Design design)
    {
        string era = LookOf(design).Era!;
        return StyleGear[design.StyleName] is JsonObject t ? (string)(t[era] ?? t["*"])! : era;
    }

    /// <summary>The look's drawing shapes for the design (Data/looks.jsonc, "shapes").</summary>
    public static Shapes Shapes(Design design)
    {
        var lk = Get(design);
        var merged = Merge(new JsonObject { ["gear"] = GearKit(design) }, lk["shapes"], Obj(lk["shapes_by_style"])[design.StyleName]);
        var result = JsonSerializer.Deserialize(merged, RenderJson.Default.Shapes)! with { Navy = Resolve(design).Item1 };
        if (!string.IsNullOrEmpty(design.Look?.Number))
            result = result with { Number = design.Look.Number };
        double m = MuteAmount(design, marks: true);
        if (m == 0)
            return result;
        if (result.DazzleDecks is double dd && dd != 0)
            result = result with { DazzleDecks = dd * (1 - m) };
        if (result.TurretBands is { Count: > 0 } bands)   // literal colours here; palette keys are muted in Palette()
        {
            string ref_ = MarksRef(design);
            result = result with { TurretBands = [.. bands.Select(c => c.StartsWith('#') ? MuteColour(c, m, ref_) : c)] };
        }
        return result;
    }

    /// <summary>The design's materials (docs/visuals/ship-lighting.md, L4): default_materials, then the era's, then
    /// the look's own.</summary>
    public static Materials Materials(Design design)
    {
        var (_, era) = Resolve(design);
        var merged = Merge(DefaultMaterials, EraMaterials[era], Get(design)["materials"]);
        var t = new Dictionary<string, (double, double)>(StringComparer.Ordinal);
        foreach (var (k, v) in merged)
            if (v is JsonArray { Count: 2 } a)
                t[k] = ((double)a[0]!, (double)a[1]!);
        return new Materials(t);
    }

    /// <summary>How the look's era shows its wear (docs/visuals/sprite-rework.md, "Wear"): grime, soot, rust and the wood's
    /// weathering, each beside the coal-burning Great War's.</summary>
    public static System.Numerics.Vector4 Worn(Design design)
    {
        var (_, era) = Resolve(design);
        var a = EraWear[era]!.AsArray();
        return new((float)a[0]!, (float)a[1]!, (float)a[2]!, (float)a[3]!);
    }

    /// <summary>The design's palette: DefaultPalette under the look's own colours, muted by EraMute.</summary>
    public static Palette Palette(Design design) => DefaultPalette.Over(Overrides(design));

    /// <summary>The look's colours over DefaultPalette (and the design's own on top), muted by EraMute.</summary>
    static Dictionary<string, Paint> Overrides(Design design, bool mute = true)
    {
        var lk = Get(design);
        string st = design.StyleName;
        var pal = Paints(Merge(lk["palette"], StylePalettes[st], Obj(lk["by_style"])[st]));
        var ops = Cat(lk["adjust"], Obj(lk["adjust_by_style"])[st]).Select(op => Adjust.From(op!.AsObject()))
            .Where(op => op.Styles is null || op.Styles.Contains(st)).ToList();
        Dictionary<string, Paint> WithDefaults() =>
            new(DefaultPalette.Over(pal).Paints, StringComparer.Ordinal);
        if (ops.Count > 0)
            pal = AdjustPalette(WithDefaults(), ops);
        double m = mute ? MuteAmount(design) : 0.0, mm = mute ? MuteAmount(design, marks: true) : 0.0;
        if (mm != 0)
        {
            pal = WithDefaults();
            string ref_ = pal["levels"].Colours[1];
            foreach (var (keys, mk, r) in new (string[], double, string?)[] { (MutePaint, m, null), (MuteBody, m / 2, null), (MuteMarks, mm, ref_) })
                foreach (var k in keys)
                    if (pal.TryGetValue(k, out var v) && mk != 0)
                        pal[k] = v.Select(c => MuteColour(c, mk, r));
        }
        foreach (var (k, paint) in design.Palette ?? [])
            pal[k] = paint;
        return pal;
    }
}
