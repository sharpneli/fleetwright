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
}
