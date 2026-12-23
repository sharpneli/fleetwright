namespace Fleetwright.Shipgen.Render.Bake;

/// <summary>The normal + AO layers' mips (the layers are made in the bake: shipresolve.frag).</summary>
public static class ReliefMaps
{
    /// <summary>The normal + AO mip chain to go with a colour chain (the same levels): each level the previous one
    /// halved, its pixels averaged by their coverage (the colour level's alpha), not renormalised; straight up and
    /// open where nothing covers.</summary>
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
                    int oi = (y * o.Width + x) * 4;
                    if (wsum == 0)
                        (o.Data[oi], o.Data[oi + 1], o.Data[oi + 2], o.Data[oi + 3]) = ((byte)128, (byte)128, (byte)255, (byte)255);
                    else
                    {
                        o.Data[oi] = (byte)Math.Round(nx / wsum);
                        o.Data[oi + 1] = (byte)Math.Round(ny / wsum);
                        o.Data[oi + 2] = (byte)Math.Round(nz / wsum);
                        o.Data[oi + 3] = (byte)Math.Round(ao / wsum);
                    }
                }
            chain[k] = o;
        }
        return chain;
    }
}
