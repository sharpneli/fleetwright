using System.Runtime.Intrinsics;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;

namespace Fleetwright.Sim.Tests;

/// <summary>The sums done four at a time (<see cref="Wide"/>).</summary>
public class WideTests
{
    /// <summary>The sine and cosine beside the library's, over the arguments the sea's sums ask and far past them, and right at
    /// the quarter turns, where one of them is all cancellation.</summary>
    [Fact]
    public void Sine_and_cosine_as_the_librarys()
    {
        var r = new Random(3);
        double most = 0;
        void Try(double x)
        {
            var (s, c) = Wide.SinCos(Vector256.Create(x, -x, x + 1, 0.25 * x));
            foreach (var (at, k) in new[] { (x, 0), (-x, 1), (x + 1, 2), (0.25 * x, 3) })
                most = Math.Max(most, Math.Max(Math.Abs(s[k] - Math.Sin(at)), Math.Abs(c[k] - Math.Cos(at))));
        }
        for (int i = 0; i < 200_000; i++)
            Try((r.NextDouble() - 0.5) * (i % 2 == 0 ? 10 : 4000));
        for (int n = 0; n < 1000; n++)
            foreach (double off in new[] { 0, 1e-12, -1e-9, 1e-5 })
                Try(n * Math.PI / 2 + off);
        Assert.True(most < 4e-16, $"off by {most:e1}");
        Assert.Equal((0.0, 1.0), (Wide.SinCos(default).Sin[0], Wide.SinCos(default).Cos[0]));
    }

    /// <summary>A ship's points asked in any number at once answer as each asked alone (the batches, the vectors' lanes).</summary>
    [Fact]
    public void A_ships_points_together_answer_as_each_alone()
    {
        var sea = new RollSea(new SeaSpectrum(SeaState.Of(new WeatherHere(25_000, 40, 12, SwellHsM: 1.5, SwellTpS: 11, SwellFromDeg: 300))));
        var hull = new Seakeeping(180, 27, 14, 0.06, 0.85, 7, 0.3, 4);
        const int n = 150;   // past two batches
        double[] x = [.. Enumerable.Range(0, n).Select(i => -90 + 1.2 * i)], y = [.. Enumerable.Range(0, n).Select(i => 13.0 * Math.Sin(i))], m0 = new double[n], m2 = new double[n];
        sea.Relative(33, 9, hull, x, y, m0, m2);
        for (int i = 0; i < n; i++)
        {
            double[] one0 = new double[1], one2 = new double[1];
            sea.Relative(33, 9, hull, x.AsSpan(i, 1), y.AsSpan(i, 1), one0, one2);
            Assert.Equal((one0[0], one2[0]), (m0[i], m2[i]));
        }
        Assert.All(m0, v => Assert.InRange(v, 1e-4, 10));
    }
}
