namespace Fleetwright.Shipgen.Render.Bake;

/// <summary>A ship's baked layers (<see cref="BakedLayers"/>) at level 0: the hull's, whose height map casts the shadows, and
/// each turret type's (the mips are made from these: the atlases when saved).</summary>
public sealed record Baked(BakedLayers Hull, Dictionary<string, BakedLayers> Turrets);

/// <summary>Bakes ShipSprites on the GPU and writes what render.render_ship wrote: sprite.json, hull.png,
/// height.png, turrets/&lt;type&gt;.png and each layer's _mips.png atlas.</summary>
public static class ShipBake
{
    public static Baked Bake(ShipSprites sp, GpuBaker g) => Start(sp, g).GetAwaiter().GetResult();

    /// <summary>The bake to come (<see cref="GpuBaker.Start"/>): the caller goes on once the scenes are lowered.</summary>
    public static async Task<Baked> Start(ShipSprites sp, GpuBaker g)
    {
        var hull = g.Start(sp.Hull, sp.Materials);
        var turrets = sp.Turrets.Select(t => (t.Key, Layers: g.Start(t.Value, sp.Materials))).ToArray();
        var of = new Dictionary<string, BakedLayers>(StringComparer.Ordinal);
        var layers = await hull.ConfigureAwait(false);
        foreach (var (type, t) in turrets)
            of[type] = await t.ConfigureAwait(false);
        return new Baked(layers, of);
    }

    public static void Save(ShipSprites sp, Baked b, string dir)
    {
        var meta = sp.Meta;
        var rects = meta.MipRects;
        Directory.CreateDirectory(Path.Combine(dir, "turrets"));
        Png.Save(Path.Combine(dir, "hull.png"), b.Hull.Colour);
        Png.Save(Path.Combine(dir, meta.Layers.HullMips), Mips.Atlas(b.Hull.Colour, rects, max: false));
        Png.Save(Path.Combine(dir, "height.png"), b.Hull.Height);
        Png.Save(Path.Combine(dir, meta.Shadow.HeightMapMips), Mips.Atlas(b.Hull.Height, rects, max: true));
        Png.Save(Path.Combine(dir, "normal.png"), b.Hull.Normal);
        Png.Save(Path.Combine(dir, "normal_mips.png"), NormalAtlas(b.Hull.Normal, b.Hull.Colour, rects));
        Png.Save(Path.Combine(dir, "material.png"), b.Hull.Material);
        foreach (var (tid, tm) in meta.TurretTypes)
        {
            var t = b.Turrets[tid];
            Png.Save(Path.Combine(dir, tm.File), t.Colour);
            Png.Save(Path.Combine(dir, tm.MipsFile), Mips.Atlas(t.Colour, tm.MipRects, max: false));
            Png.Save(Path.Combine(dir, $"turrets/{tid}_normal.png"), t.Normal);
            Png.Save(Path.Combine(dir, $"turrets/{tid}_material.png"), t.Material);
        }
        JsonFile.Save(Path.Combine(dir, "sprite.json"), meta, RenderJson.Default.SpriteMeta, 2);
    }

    /// <summary>A normal layer's mips (<see cref="ReliefMaps.Chain"/>, by its colour's coverage) packed at rects.</summary>
    static Image8 NormalAtlas(Image8 normal, Image8 colour, IReadOnlyList<long[]> rects)
    {
        var cov = new List<Image8> { colour };
        while (cov.Count < rects.Count)
            cov.Add(Mips.Half(cov[^1], max: false));
        var chain = ReliefMaps.Chain(normal, cov);
        var r1 = rects.Count > 1 ? rects[1] : null;
        var atlas = new Image8(r1 != null ? (int)(r1[0] + r1[2]) : normal.Width, normal.Height, 4);
        for (int k = 0; k < rects.Count; k++)
        {
            var (l, r) = (chain[k], rects[k]);
            for (int y = 0; y < l.Height; y++)
                Buffer.BlockCopy(l.Data, y * l.Width * 4, atlas.Data, (((int)r[1] + y) * atlas.Width + (int)r[0]) * 4, l.Width * 4);
        }
        return atlas;
    }
}
