using Fleetwright.Map;
using Fleetwright.Map.Wakes;
using Fleetwright.Shipgen;
using Fleetwright.Sim.Core;
using Fleetwright.Sim.Ships;
using Xunit.Abstractions;

namespace Fleetwright.Tests;

/// <summary>The white water along a hull (docs/visuals/wakes.md K6).</summary>
public class HullFoamTests(ITestOutputHelper output)
{
    static WakeHull Hull(string design) => WakeHull.Of(ShipClassCompiler.Compile(ShipDesign.Build(Design.Load(Paths.Shipgen("designs", design + ".json")))));

    [Theory]
    [InlineData("lion", 27)]
    [InlineData("destroyer", 32)]
    [InlineData("tramp_1914", 10)]
    public void TheBowsFoamStaysWhereItFellAndGrowsWithSpeed(string design, double full)
    {
        var h = Hull(design);
        double Most(double kn)
        {
            double y = 0, was = 0, most = 0;
            for (double back = 0; back < 2 * h.LengthM; was = back, back += 0.01 * h.LengthM)
            {
                var s = HullFoam.At(h, kn * 0.5144, back, was, y);
                Assert.True(s.SheetY >= y - 1e-9);   // never drawn back in as she narrows
                if (back < h.LengthM)
                    Assert.True(s.SheetY >= h.HalfAt(h.X1 - back) - 1e-9);   // nor inside her
                Assert.InRange(s.SheetI, 0, 1.6);
                (y, most) = (s.SheetY, Math.Max(most, s.SheetI));
            }
            return most;
        }
        double slow = Most(0.2 * full), half = Most(0.6 * full), fast = Most(full);
        output.WriteLine($"{design}: the sheet at a fifth, 0.6 and all of {full} kn: {slow:F2}, {half:F2}, {fast:F2}");
        Assert.True(slow < 0.05);
        Assert.True(fast > half && half > slow || fast > 1);
    }

    [Fact]
    public void AFrameAllocatesNothingAndAShipLyingStillHasNone()
    {
        var h = Hull("lion");
        var view = new MapView(MapCamera.At(56.5, 4.0, 0.2), 1920, 1080);
        var p = Earth.Position(56.5, 4.0);
        var f = Earth.Forward(p, 90);
        var trail = new WakeTrail { SternX = h.X0, Beam = h.BeamM, Hull = h, Known = true };
        for (int i = 0; i <= 60; i += 10)
            trail.Sample(p + f * (13.0 * (i - 60)), f, 13, i * 1000);
        var foam = new FoamTrails();
        HullFoam.Add(view, foam, trail, h, trail.Head(p, f, 0, 60_000), p, f, 1);
        Assert.Equal(0, foam.Vertices.Length);
        var head = trail.Head(p, f, 13, 60_000);
        HullFoam.Add(view, foam, trail, h, head, p, f, 1);
        Assert.True(foam.Vertices.Length > 100);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
        {
            foam.Begin();
            HullFoam.Add(view, foam, trail, h, head, p, f, 1);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
