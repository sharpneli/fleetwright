using System.Runtime.CompilerServices;

namespace Fleetwright.Shipgen.Render.Bake;

/// <summary>The normal + AO layers' mips (the layers are made in the bake: shipresolve.frag).</summary>
public static class ReliefMaps
{
    /// <summary>The normal + AO mip chain to go with a colour chain (the same levels): each level the previous one
    /// halved, its pixels averaged by their coverage (the colour level's alpha), not renormalised; straight up and
    /// open where nothing covers.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static Image8[] Chain(Image8 level0, IReadOnlyList<Image8> colour)
    {
        var chain = new Image8[colour.Count];
        chain[0] = level0;
        for (int k = 1; k < colour.Count; k++)
        {
            var src = chain[k - 1];
            var cov = colour[k - 1];
            var o = new Image8(src.Width / 2, src.Height / 2, 4);
            for (int y = 0; y < o.Height; y++)
                for (int x = 0; x < o.Width; x++)
                {
                    int at = (y * o.Width + x) * 4, i0 = (2 * y * src.Width + 2 * x) * 4, i1 = i0 + src.Width * 4;
                    int c0 = cov.Data[i0 + 3], c1 = cov.Data[i0 + 7], c2 = cov.Data[i1 + 3], c3 = cov.Data[i1 + 7];
                    if ((c0 & c1 & c2 & c3) == 255)
                    {
                        for (int j = 0; j < 4; j++)   // covered whole: the plain mean
                            o.Data[at + j] = Mips.Quarter(src.Data[i0 + j] + src.Data[i0 + 4 + j] + src.Data[i1 + j] + src.Data[i1 + 4 + j]);
                        continue;
                    }
                    if ((c0 | c1 | c2 | c3) == 0)
                    {
                        (o.Data[at], o.Data[at + 1], o.Data[at + 2], o.Data[at + 3]) = ((byte)128, (byte)128, (byte)255, (byte)255);
                        continue;
                    }
                    double wsum = 0, nx = 0, ny = 0, nz = 0, ao = 0;
                    for (int j = 0; j < 4; j++)
                    {
                        int i = ((2 * y + (j >> 1)) * src.Width + 2 * x + (j & 1)) * 4;
                        double wgt = cov.Data[i + 3];
                        wsum += wgt;
                        nx += wgt * src.Data[i];
                        ny += wgt * src.Data[i + 1];
                        nz += wgt * src.Data[i + 2];
                        ao += wgt * src.Data[i + 3];
                    }
                    o.Data[at] = (byte)Math.Round(nx / wsum);
                    o.Data[at + 1] = (byte)Math.Round(ny / wsum);
                    o.Data[at + 2] = (byte)Math.Round(nz / wsum);
                    o.Data[at + 3] = (byte)Math.Round(ao / wsum);
                }
            chain[k] = o;
        }
        return chain;
    }
}
