namespace Fleetwright.Shipgen.Render;

/// <summary>The height map: the static part of the ship as metres above the waterline, grey x HeightStepM (0 = sea),
/// taken from the hull drawing's own relief (<see cref="Relief"/>, <see cref="Bake.GpuBaker.RenderHeight"/>), so what
/// is seen and what casts the shadow are one thing. Red: a solid column from the sea up to its height; green: the top of
/// what hangs clear over it, 0 for nothing.</summary>
public static class HeightMap
{
    public const double HeightStepM = 0.25;      // one grey level = 0.25 m; 255 = 63.75 m above the waterline
    public const double TurretStepM = 0.0625;    // a turret's own, over its foot: finer, and none stands 16 m tall
}

/// <summary>A designed ship's sprites as display lists, and sprite.json (render.render_ship's layout half): the hull
/// and each turret type drawn in the ship's look, the height map, canvas sizes, mount pixels, mips and shadow
/// data. The rasteriser (Step 5) turns the scenes into the PNGs that sprite.json names.</summary>
public sealed class ShipSprites
{
    public required SpriteMeta Meta;                // sprite.json
    public required Scene Hull;                     // its relief is the height map too (HeightMap)
    public required Dictionary<string, Scene> Turrets;
    public required List<Clutter.Item> Clutter;
    public required Materials Materials;            // the look's (Looks.Materials), for the material layer

    public const string Orientation = "bow points +x (right); angles clockwise, 0 = ahead";

    /// <summary>[x, y, w, h] of each mip level in the packed image: level 0 on the left, level 1 to its right at the
    /// top, then each next level alternately below and to the right of the previous one. The whole chain fits in
    /// 1.5w x h. Canvases are multiples of 2^(levels+1) px, so every rect is whole pixels with an even size.</summary>
    public static List<long[]> MipRects(long w, long h, int levels)
    {
        var rects = new List<long[]> { new[] { 0L, 0L, w, h } };
        long x = w, y = 0;
        for (int k = 1; k <= levels; k++)
        {
            long lw = w >> k, lh = h >> k;
            rects.Add([x, y, lw, lh]);
            if (k % 2 == 1)
                y += lh;
            else
                x += lw;
        }
        return rects;
    }

    static string MipsFile(string rel) => rel[..^".png".Length] + "_mips.png";

    /// <summary>Draw a designed ship at S px/m with the given mip levels. look (navy, era; either may be left out)
    /// overrides the design's own look key by key, so the game can repaint a design into a later era without touching
    /// it.</summary>
    public static ShipSprites Build(Ship ship, double S, int mips = 0, LookInput? look = null)
    {
        var design = ship.Design;
        if (look != null)
        {
            var own = Looks.LookOf(design);
            design = design with { Look = own with { Navy = look.Navy ?? own.Navy, Era = look.Era ?? own.Era } };
        }
        var v = HullShape.Of(TopView.Of(ship), Looks.HullEnds(design, ship.Hitboxes.Beam));
        int align = 1 << (mips + 1);
        var pal = Looks.Palette(design);
        var shapes = Looks.Shapes(design);
        string turretShape = Looks.TurretShape(design);
        float seed = HullArt.Crc32(System.Text.Encoding.UTF8.GetBytes(design.Id ?? "")) % 1000 / 1000f;
        var worn = Looks.Worn(design);

        var turrets = new Dictionary<string, Scene>(StringComparer.Ordinal);
        var tmeta = new OrderedDictionary<string, TurretSprite>(StringComparer.Ordinal);
        foreach (var (tid, t) in v.TurretTypes)
        {
            var sc = TurretArt.Build(t, pal, S, align, turretShape, shapes, TurretShape.RoomM(v, tid));
            (sc.Seed, sc.Worn) = (seed, worn);
            turrets[tid] = sc;
            long w = sc.WidthPx, h = sc.HeightPx;
            string file = $"turrets/{tid}.png";
            tmeta[tid] = new TurretSprite(file, [w, h], [w / 2.0, h / 2.0], t.Desc, t.CalibreMm, MipsFile(file), MipRects(w, h, mips))
                { CalibreLength = t.CalibreLength, TallM = Math.Round(Geometry.TurretHeight(t), 3) };
        }

        var hr = HullArt.Build(v, pal, shapes, S, align);
        (hr.Scene.Seed, hr.Scene.Worn) = (seed, worn);
        double deckM = v.DeckM;
        double maxH = Parts.Tallest(hr.Scene.Root.Items);
        long W = hr.Scene.WidthPx, H = hr.Scene.HeightPx;
        double ox = W / 2.0, oy = H / 2.0;
        var mounts = v.Mounts.Select(m => new SpriteMount(m.Id, m.Kind, m.Type, [m.X, m.Y], [ox + m.X * S, oy + m.Y * S], m.Rest, m.Arcs,
            m.Traverse, m.Z, Math.Round(deckM + m.Top, 2)) { Mount = m.Casemate ? "casemate" : null }).ToList();
        var meta = new SpriteMeta
        {
            Id = design.Id, Name = design.Name ?? design.Id, ScalePxPerM = S, Wear = Math.Clamp(design.Look?.Wear ?? SpriteMeta.DefaultWear, 0, 1), SizePx = [W, H], OriginPx = [ox, oy],
            Layers = new SpriteLayers("hull.png", MipsFile("hull.png")), TurretTypes = tmeta,
            Mips = new SpriteMips(mips, [.. Enumerable.Range(0, mips + 1).Select(k => S / (1L << k))],
                "each layer has <name>_mips.png with level k at mip_rects[k] = [x, y, w, h]; " +
                "within level k, size, origin_px, pivot_px and mount px are the level-0 values / 2^k"),
            Shadow = new SpriteShadow("height.png", HeightMap.HeightStepM, Math.Round(deckM, 2), Math.Round(maxH, 2),
                "height map value x height_step_m = metres above the waterline (0 = sea): grey the tallest solid, alpha what hangs clear over it (0 = nothing); " +
                "mount top_m is the turret roof above the waterline; see shadow.py", MipsFile("height.png")),
            Mounts = mounts, MipRects = MipRects(W, H, mips),
        };
        return new ShipSprites
        {
            Meta = meta, Hull = hr.Scene, Turrets = turrets, Clutter = hr.Clutter, Materials = Looks.Materials(design),
        };
    }
}
