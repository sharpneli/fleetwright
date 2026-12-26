using Fleetwright.Shipgen.Golden;
using Fleetwright.Shipgen.Render;
using Fleetwright.Shipgen.Render.Bake;
using Fleetwright.Shipgen.Render.Golden;

namespace Fleetwright.Shipgen.Tests;

/// <summary>The GPU bake (docs/visuals/sprite-rework.md R2): the finishes keep the colour they are laid over, wear at its
/// default hardly darkens it, heights and chamfers come out as drawn, and the tiles don't show. Needs a GPU (SDL_GPU,
/// Vulkan).</summary>
[Trait("Category", "Gpu")]
[Collection("Gpu")]   // one GPU device at a time
public class BakeTests
{
    const double Px = 10;
    static readonly System.Numerics.Vector4 GreatWar = new(1, 1, 0.75f, 0.9f);

    static double Linear(byte v)
    {
        double c = v / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    static double Coded(double c) => 255 * (c <= 0.0031308 ? c * 12.92 : 1.055 * Math.Pow(c, 1 / 2.4) - 0.055);

    /// <summary>A layer's channel over the canvas, all but its rim: the mean of f.</summary>
    static double Mean(Image8 im, int channel, Func<byte, double> f)
    {
        double s = 0;
        long n = 0;
        for (int y = 5; y < im.Height - 5; y++)
            for (int x = 5; x < im.Width - 5; x++, n++)
                s += f(im.Data[(y * im.Width + x) * im.Channels + channel]);
        return s / n;
    }

    [Fact]
    public void A_finish_keeps_the_colour_it_is_laid_over()
    {
        using var gpu = new GpuBaker();
        foreach (var colour in new[] { "#a68c63", "#e9dcb6", "#8e5a3c", "#5f666d", "#97a5b5" })
            foreach (var finish in new[] { Finish.Planks, Finish.Plates, Finish.Roof, Finish.Lino })
            {
                var sc = new Scene(0, 0, 126, 25, Px);
                sc.Root.Items.Add(new RectNode(0, 0, 126, 25).Fill(colour).Finish(finish).Plateau(5));
                var b = gpu.Bake(sc, Materials.None);
                var c = Rgb.Parse(colour);
                double limit = finish == Finish.Lino ? 4 : 2;   // its brass edging isn't the linoleum's colour
                foreach (var (k, want) in new[] { (0, c.R), (1, c.G), (2, c.B) })
                    Assert.InRange(Coded(Mean(b.Colour, k, Linear)) - want, -limit, limit);
            }
    }

    [Fact]
    public void The_default_wear_hardly_darkens_an_open_deck()
    {
        using var gpu = new GpuBaker();
        foreach (var finish in new[] { Finish.Planks, Finish.Plates, Finish.Roof, Finish.Paint })
        {
            var sc = new Scene(0, 0, 200, 60, Px) { Worn = GreatWar };
            sc.Root.Items.Add(new RectNode(0, 0, 200, 60).Fill("#8a8a8a").Finish(finish).Plateau(5));
            double dirt = Mean(gpu.Bake(sc, Materials.None).Material, 2, v => v / 255.0 * 0.9 - 0.25);   // shipwear.glsl's coding
            Assert.InRange(dirt, -0.05, 0.05);
        }
    }

    [Fact]
    public void Heights_stand_as_drawn_paint_leaves_them_and_what_hangs_stays_out_of_the_height_map()
    {
        var sc = new Scene(0, 0, 8, 8, Px);
        sc.Root.Items.Add(new RectNode(0, 0, 4, 4).Fill("#808080").Plateau(3));
        sc.Root.Items.Add(new RectNode(1, 1, 5, 2).Fill("#ff0000"));               // paint
        sc.Root.Items.Add(new RectNode(5, 5, 3, 3).Fill("#808080").Plateau(6));
        sc.Root.Items.Add(new RectNode(6, 6, 1, 1).Fill("#808080").Plateau(2));    // a well: the later goes lower
        sc.Root.Items.Add(new RectNode(0, 2, 4, 0.5).Fill("#808080").Profile(Relief.Plateau(20) with { Hangs = true }));
        sc.Root.Items.Add(new RectNode(0, 5, 4, 2).Fill("#808080").Profile(Relief.Cylinder(0, 6, 1, 6, 1, 4)));
        using var gpu = new GpuBaker();
        var h = gpu.Bake(sc, Materials.None).Height;
        double At(double x, double y, int k) => h.Data[((int)(y * Px) * h.Width + (int)(x * Px)) * h.Channels + k] * HeightMap.HeightStepM;
        double H(double x, double y) => At(x, y, 0);
        Assert.Equal(3, H(1.5, 1.5));   // under the paint
        Assert.Equal(0, H(5.5, 1.5));   // paint alone has none
        Assert.Equal(6, H(5.5, 5.5));
        Assert.Equal(2, H(6.5, 6.5));
        Assert.Equal(3, H(1.5, 2.25));  // under what hangs
        Assert.Equal(20, At(1.5, 2.25, 1));   // and its own top, apart
        Assert.Equal(20, At(3.5, 2.25, 1));   // over nothing too
        Assert.Equal(0, At(1.5, 1.5, 1));
        Assert.Equal(4, H(2, 6.02));    // on the barrel's axis
        Assert.Equal(3 + Math.Sqrt(1 - 0.6 * 0.6), H(2, 6.62), tolerance: 0.15);
    }

    [Fact]
    public void A_chamfer_tilts_the_light_round_its_edge_and_a_walls_foot_is_dark()
    {
        var sc = new Scene(0, 0, 12, 12, Px);
        sc.Root.Items.Add(new RectNode(0, 0, 12, 12).Fill("#808080").Plateau(5));
        sc.Root.Items.Add(new RectNode(4, 4, 4, 4).Fill("#808080").Plateau(8).Bevel(0.5, 0.5));
        using var gpu = new GpuBaker();
        var n = gpu.Bake(sc, Materials.None).Normal;
        (double X, double Y, double Z, double Ao) At(double x, double y)
        {
            int i = ((int)(y * Px) * n.Width + (int)(x * Px)) * 4;
            return (n.Data[i] / 127.5 - 1, n.Data[i + 1] / 127.5 - 1, n.Data[i + 2] / 127.5 - 1, n.Data[i + 3] / 255.0);
        }
        var aft = At(4.25, 6);   // on the 45 degree chamfer, facing aft
        Assert.Equal(-Math.Sqrt(0.5), aft.X, tolerance: 0.05);
        Assert.Equal(0, aft.Y, tolerance: 0.05);
        Assert.True(At(6, 6).Z > 0.98);
        Assert.True(At(6, 6).Ao > 0.97);
        Assert.True(At(3.7, 6).Ao < 0.75, $"foot {At(3.7, 6).Ao}");
        Assert.True(At(0.5, 0.5).Ao > At(3.7, 6).Ao + 0.15);
    }

    /// <summary>The same block baked in a canvas of one tile and in a wide one, where a tile's edge runs through it.</summary>
    [Fact]
    public void Tiles_do_not_show()
    {
        using var gpu = new GpuBaker();
        BakedLayers Bake(double from, double to)
        {
            var sc = new Scene(from, -2, to - from, 24, Px);   // an empty margin, as every sprite has
            sc.Root.Items.Add(new RectNode(0, 0, 200, 20).Fill("#a68c63").Finish(Finish.Planks).Plateau(5));
            for (int x = 2; x < 200; x += 5)
                sc.Root.Items.Add(new RectNode(x, 8, 3, 4).Fill("#808080").Plateau(9).Bevel(0.3, 0.3));
            return gpu.Bake(sc, Materials.None);
        }
        var wide = Bake(0, 200);
        var part = Bake(40, 100);   // over the wide one's first tile edges
        foreach (var (a, b) in new[] { (wide.Colour, part.Colour), (wide.Normal, part.Normal), (wide.Height, part.Height), (wide.Material, part.Material) })
        {
            int c = a.Channels, worst = 0;
            for (int y = 0; y < b.Height; y++)
                for (int x = 60; x < b.Width - 60; x++)   // clear of the part's own ends
                    for (int k = 0; k < c; k++)
                        worst = Math.Max(worst, Math.Abs(a.Data[(y * a.Width + x + 400) * c + k] - b.Data[(y * b.Width + x) * c + k]));
            Assert.True(worst <= 3, $"off by {worst}");
        }
    }

    [Fact]
    public void PngRoundTrips()
    {
        var im = new Image8(6, 4, 4);
        new Random(1).NextBytes(im.Data);
        var path = Path.Combine(Path.GetTempPath(), $"fw_png_{Environment.ProcessId}.png");
        Png.Save(path, im);
        var back = Png.Load(path);
        File.Delete(path);
        Assert.Equal(im.Data, back.Data);
    }

    /// <summary>A turret's own height map, which casts its shadow: the house as tall as its hitbox over its foot, sloping to its
    /// sides, and the barrels hanging clear of the deck at their own height.</summary>
    [Fact]
    public void A_turret_stands_as_tall_as_its_hitbox_and_its_barrels_hang_clear()
    {
        var sp = ShipSprites.Build(ShipDesign.Build(Design.Load(Paths.Shipgen("designs", "bismarck.json"))), Px);
        var (id, t) = sp.Meta.TurretTypes.First(kv => kv.Value.CalibreMm == 380);
        using var gpu = new GpuBaker();
        var h = gpu.Bake(sp.Turrets[id], sp.Materials).Height;
        double At(double x, double y, int k) => h.Data[((int)(t.PivotPx[1] + y * Px) * h.Width + (int)(t.PivotPx[0] + x * Px)) * 2 + k] * HeightMap.TurretStepM;
        Assert.Equal(t.TallM, At(0.6, 0.6, 0), tolerance: 0.07);
        int muzzle = Enumerable.Range(0, h.Width).Last(x => Enumerable.Range(0, h.Height).Any(y => h.Data[(y * h.Width + x) * 2 + 1] > 0));
        int row = Enumerable.Range(0, h.Height).First(y => h.Data[(y * h.Width + muzzle - 20) * 2 + 1] > 0) + 2;
        Assert.Equal(0, h.Data[(row * h.Width + muzzle - 20) * 2]);
        Assert.InRange(h.Data[(row * h.Width + muzzle - 20) * 2 + 1] * HeightMap.TurretStepM, 0.4 * t.TallM, 0.9 * t.TallM);
    }

    /// <summary>What hangs clear shuts no light from the deck under it (the shadows' march does that), nor walls it round.</summary>
    [Fact]
    public void What_hangs_leaves_the_deck_under_it_alone()
    {
        var sc = new Scene(0, 0, 12, 12, Px);
        sc.Root.Items.Add(new RectNode(0, 0, 12, 12).Fill("#808080").Plateau(5));
        sc.Root.Items.Add(new RectNode(5.8, 0, 0.4, 12).Fill("#808080").Plateau(25).Hang());
        using var gpu = new GpuBaker();
        var n = gpu.Bake(sc, Materials.None).Normal;
        foreach (double x in new[] { 5.55, 6.45, 3.0 })
        {
            int i = ((int)(6 * Px) * n.Width + (int)(x * Px)) * 4;
            Assert.True(n.Data[i + 2] > 250 && n.Data[i + 3] > 250, $"at {x}: up {n.Data[i + 2]}, open {n.Data[i + 3]}");
        }
    }

    /// <summary>A coarser level keeps the tallest solid, and what hangs only while it fills half a pixel.</summary>
    [Fact]
    public void Coarser_heights_drop_what_hangs_as_it_thins()
    {
        var im = new Image8(4, 2, 2);
        im.Data[0] = 40;                            // a solid in one of the first four
        (im.Data[1], im.Data[9]) = (200, 180);      // a yard down the first two rows' first column
        im.Data[5] = 200;                           // a speck in the second four
        var half = Mips.Heights(im);
        Assert.Equal(new byte[] { 40, 200, 0, 0 }, half.Data);
    }

    /// <summary>The height map's mips take the max, so a coarser level never lowers a column.</summary>
    [Fact]
    public void HeightMipsKeepTheMax()
    {
        var im = new Image8(4, 4, 1);
        im.Data[5] = 200;
        var half = Mips.Half(im, max: true);
        Assert.Equal(200, half.Data[0]);
        Assert.Equal(0, half.Data[3]);
    }

    /// <summary>Scenes handed over by several threads at once, more than its ring holds, come back each as it does alone.</summary>
    [Fact]
    public void Bakes_in_flight_together_are_the_bakes_alone()
    {
        Scene Of(int i)
        {
            var sc = new Scene(0, 0, 20 + 17 * i, 8 + i, Px);   // the longer ones several tiles
            sc.Root.Items.Add(new RectNode(0, 0, 15 + 17 * i, 6 + i).Fill(i % 2 == 0 ? "#8a7a5a" : "#5f666d").Finish(i % 2 == 0 ? Finish.Planks : Finish.Plates).Plateau(3 + i));
            sc.Root.Items.Add(new RectNode(3 + i, 2, 4, 3).Fill("#97a5b5").Plateau(6));
            return sc;
        }
        using var gpu = new GpuBaker();
        BakedLayers[] alone = [.. Enumerable.Range(0, 12).Select(i => gpu.Bake(Of(i), Materials.None))];
        var together = new BakedLayers[48];
        Parallel.For(0, together.Length, i => together[i] = gpu.Bake(Of(i % 12), Materials.None));
        for (int i = 0; i < together.Length; i++)
        {
            Assert.Equal(alone[i % 12].Colour.Data, together[i].Colour.Data);
            Assert.Equal(alone[i % 12].Normal.Data, together[i].Normal.Data);
            Assert.Equal(alone[i % 12].Material.Data, together[i].Material.Data);
            Assert.Equal(alone[i % 12].Height.Data, together[i].Height.Data);
        }
    }

    /// <summary>A baker closed with work queued ends every bake, done or cancelled, and takes no more.</summary>
    [Fact]
    public void A_closed_baker_leaves_no_bake_waiting()
    {
        var sc = new Scene(0, 0, 200, 30, Px);
        sc.Root.Items.Add(new RectNode(0, 0, 200, 30).Fill("#8a7a5a").Finish(Finish.Planks).Plateau(3));
        var gpu = new GpuBaker();
        var bakes = Enumerable.Range(0, 30).Select(_ => gpu.Start(sc, Materials.None)).ToArray();
        gpu.Dispose();
        Assert.All(bakes, b => Assert.True(b.IsCompletedSuccessfully || SpinWait.SpinUntil(() => b.IsCompleted, 1000) && !b.IsFaulted));
        Assert.True(gpu.Start(sc, Materials.None).IsCanceled);
    }
}
