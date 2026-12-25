using Fleetwright.Shipgen.Render.Bake;
using Xunit;

namespace Fleetwright.Tests;

/// <summary>The height map's ceilings (<see cref="Mips.Ceilings"/>): a shadow's ray skips a cell by them, so none may stand
/// under anything in its cell, at any level of the map the march reads there.</summary>
public class CeilingTests
{
    [Theory]
    [InlineData(256, 128)]
    [InlineData(200, 72)]   // not whole cells of the coarsest: padded
    public void Nothing_stands_or_hangs_over_its_cells_ceiling(int w, int h)
    {
        var rng = new Random(7);
        var map = new Image8(w, h, 2);
        for (int k = 0; k < 60; k++)   // solids and, here and there, something hanging: single pixels among them
        {
            int x0 = rng.Next(w), y0 = rng.Next(h), dx = rng.Next(1, 20), dy = rng.Next(1, 9), c = rng.Next(2);
            byte z = (byte)rng.Next(1, 256);
            for (int y = y0; y < Math.Min(y0 + dy, h); y++)
                for (int x = x0; x < Math.Min(x0 + dx, w); x++)
                    map.Data[(y * w + x) * 2 + c] = z;
        }
        var ceilings = Mips.Ceilings(map);
        var level = map;
        for (int mip = 0; level.Width % 2 == 0 && level.Height % 2 == 0 && mip < 4; mip++, level = Mips.Heights(level))
            for (int j = Math.Max(mip - 1, 0); j < ceilings.Length; j++)   // the ceilings the march reads at this mip, and up
            {
                int cell = (Mips.CeilingCell << j) >> mip;
                for (int y = 0; y < level.Height; y++)
                    for (int x = 0; x < level.Width; x++)
                    {
                        int i = (y * level.Width + x) * 2;
                        int top = ceilings[j].Data[y / cell * ceilings[j].Width + x / cell];
                        Assert.True(Math.Max(level.Data[i], level.Data[i + 1]) <= top, $"mip {mip}, ceiling {j}, at {x}, {y}");
                    }
            }
        // and no higher than it need be
        Assert.Equal(map.Data.Max(), ceilings[^1].Data.Max());
        Assert.Contains((byte)0, ceilings[0].Data);
    }
}
