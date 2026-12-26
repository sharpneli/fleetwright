using Fleetwright.Shipgen.Render.Bake;

namespace Fleetwright.Shipgen.Tests;

/// <summary>The normal + AO layers' mips (the layers themselves are the bake's: BakeTests).</summary>
public class ReliefTests
{
    [Fact]
    public void Normal_mips_weigh_by_coverage_and_empty_pixels_face_up()
    {
        var n = new Image8(4, 2, 4);
        var cov = new Image8(4, 2, 4);
        for (int i = 0; i < 8; i++)
        {
            bool covered = i % 4 == 0;   // the left column alone
            (n.Data[i * 4], n.Data[i * 4 + 1], n.Data[i * 4 + 2], n.Data[i * 4 + 3]) = covered ? ((byte)30, (byte)128, (byte)200, (byte)90) : ((byte)128, (byte)128, (byte)255, (byte)255);
            cov.Data[i * 4 + 3] = covered ? (byte)255 : (byte)0;
        }
        var half = ReliefMaps.Chain(n, [cov, Mips.Half(cov, max: false)])[1];
        Assert.Equal((30, 128, 200, 90), (half.Data[0], half.Data[1], half.Data[2], half.Data[3]));      // the tilt survives beside empty pixels
        Assert.Equal((128, 128, 255, 255), (half.Data[4], half.Data[5], half.Data[6], half.Data[7]));
    }

    /// <summary>The halvings' short ways (a solid or an empty four) answer as the sum over the four does.</summary>
    [Fact]
    public void Halved_images_are_the_four_pixels_mean_by_coverage()
    {
        var rng = new Random(5);
        Image8 im = new(64, 48, 4), normal = new(64, 48, 4);
        rng.NextBytes(im.Data);
        rng.NextBytes(normal.Data);
        for (int i = 0; i < im.Data.Length / 4; i++)   // solid, empty and edges, in patches
            im.Data[i * 4 + 3] = ((i / 64 / 6 + i % 64 / 6) % 3) switch { 0 => 255, 1 => 0, _ => (byte)rng.Next(256) };
        var half = Mips.Half(im, max: false);
        var tilted = ReliefMaps.Chain(normal, [im, half])[1];
        for (int y = 0; y < 24; y++)
            for (int x = 0; x < 32; x++)
            {
                int[] four = [.. new[] { 0, 1, 64, 65 }.Select(d => (2 * y * 64 + 2 * x + d) * 4)];
                double a = four.Sum(i => im.Data[i + 3] / 255.0), w = four.Sum(i => (double)im.Data[i + 3]);
                int o = (y * 32 + x) * 4;
                Assert.Equal((byte)Math.Round(a / 4 * 255), half.Data[o + 3]);
                for (int k = 0; k < 3; k++)
                    Assert.Equal(a > 0 ? (byte)Math.Round(four.Sum(i => im.Data[i + k] * (im.Data[i + 3] / 255.0)) / a) : 0, half.Data[o + k]);
                byte[] up = [128, 128, 255, 255];
                for (int k = 0; k < 4; k++)
                    Assert.Equal(w > 0 ? (byte)Math.Round(four.Sum(i => (double)im.Data[i + 3] * normal.Data[i + k]) / w) : up[k], tilted.Data[o + k]);
            }
    }

    /// <summary>The halvings and the premultiplying that go a pixel or more at once answer as a byte at a time does.</summary>
    [Fact]
    public void Bytes_together_are_the_bytes_alone()
    {
        var rng = new Random(9);
        Image8 im = new(62, 10, 4), cover = new(62, 10, 4), height = new(62, 10, 2);
        rng.NextBytes(im.Data);
        rng.NextBytes(cover.Data);
        rng.NextBytes(height.Data);
        for (int i = 0; i < 620; i++)
            cover.Data[4 * i + 3] = (i % 5) switch { 0 => 0, 1 => 255, _ => (byte)rng.Next(256) };
        im.Data.AsSpan(0, 160).Clear();
        Image8 mean = Mips.Mean(im), most = Mips.Half(height, max: true);
        for (int y = 0; y < 5; y++)
            for (int x = 0; x < 31; x++)
            {
                for (int k = 0; k < 4; k++)
                    Assert.Equal((new[] { 0, 1, 62, 63 }.Sum(d => im.Data[(2 * y * 62 + 2 * x + d) * 4 + k]) + 2) / 4, mean.Data[(y * 31 + x) * 4 + k]);
                for (int k = 0; k < 2; k++)
                    Assert.Equal(new[] { 0, 1, 62, 63 }.Max(d => height.Data[(2 * y * 62 + 2 * x + d) * 2 + k]), most.Data[(y * 31 + x) * 2 + k]);
            }
        byte[] by = new byte[im.Data.Length], own = [.. cover.Data];
        Mips.Premultiply(im.Data, cover.Data, by, keepAlpha: false);
        Mips.Premultiply(own, own, own, keepAlpha: true);
        for (int i = 0; i < by.Length; i++)
        {
            Assert.Equal((byte)((im.Data[i] * cover.Data[i | 3] + 127) / 255), by[i]);
            Assert.Equal((i & 3) == 3 ? cover.Data[i] : (byte)((cover.Data[i] * cover.Data[i | 3] + 127) / 255), own[i]);
        }
    }
}
