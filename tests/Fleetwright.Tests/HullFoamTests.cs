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
    [InlineData("lion", 18)]
    [InlineData("super_dreadnought", 21)]
    [InlineData("destroyer", 32)]
    [InlineData("tramp_1914", 10)]
    public void TheCrestBreaksAftOfTheStemAndLeavesHer(string design, double kn)
    {
        var h = Hull(design);
        double u = kn * 0.5144;
        output.WriteLine($"{design} {kn} kn: {h.LengthM:F0} x {h.BeamM:F1} m, entrance {h.EntranceDeg:F1}, Zb {WakeBake.BowWaveHeight(u, h.DraughtM, h.EntranceDeg):F2}, highest {HullFoam.CrestAft(u, h.DraughtM):F1} m aft");
        HullFoam.Station s = default;
        double before = 0;
        for (int i = 0; i <= 150; i++)
        {
            double back = 0.01 * i * h.LengthM;
            s = HullFoam.At(h, u, back, s);
            Assert.True(s.Y >= before - 1e-9);   // what it drops stays where it fell: never drawn back in as she narrows
            Assert.True(back >= h.LengthM || s.Y >= h.HalfAt(h.X1 - back) - 1e-9);   // nor inside her
            if (back < HullFoam.CrestAft(u, h.DraughtM))
                Assert.True(s.Foam < 0.01);   // her stem cuts dark water
            before = s.Y;
            if (i == 60)
                Assert.True(s.Foam < 0.1 || s.Y - s.Width > h.OverAt(h.X1 - back), $"foam stuck to her side amidships: {s.Foam:F2}, {s.Y:F1} m off, {s.Width:F1} m wide");
            if (i % 10 == 0)
                output.WriteLine($"  {i,3}%: her side {h.HalfAt(h.X1 - back),5:F1}, deck {h.OverAt(h.X1 - back),5:F1}, crest {s.Y,5:F1}, wide {s.Width:F1}, foam {s.Foam:F2}");
        }
        double Most(double part)
        {
            double m = 0;
            HullFoam.Station w = default;
            for (int i = 0; i <= 100; i++)
                m = Math.Max(m, (w = HullFoam.At(h, part * u, 0.01 * i * h.LengthM, w)).Foam);
            return m;
        }
        Assert.True(Most(1) > Most(0.6) && Most(0.3) < 0.02);   // whiter with speed, none dawdling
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
