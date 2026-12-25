using Fleetwright.Map.Fires;
using Fleetwright.Shipgen;
using Fleetwright.Sim;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Ships;
using Xunit.Abstractions;

namespace Fleetwright.Tests;

/// <summary>Where a fire's flames are drawn (docs/visuals/hits-and-fires.md V10): over the deck the sim says burns, more of
/// it in flames the more heat there is over it.</summary>
public class FireBedTests(ITestOutputHelper output)
{
    static ShipsView One(ShipClass c, int space, double areaM2, double mw)
    {
        var v = new ShipsView();
        v.EnsureShows(1);
        ref readonly var row = ref c.FireSpaces[space];
        var b = row.Kind == FireSpaceKind.Part ? c.Components[row.Index].Bounds : c.Cells[row.Kind == FireSpaceKind.Deck ? row.Cell : row.Index].Box;
        (v.ShowSpace[0], v.ShowAreaM2[0], v.ShowMW[0], v.ShowWidthM[0], v.ShowPhase[0]) = (space, (float)areaM2, (float)mw, 0.5f, BurnPhase.Developed);
        v.ShowAt[0] = new((b.X0 + b.X1) / 2, (b.Y0 + b.Y1) / 2, b.Top);
        return v;
    }

    [Theory]
    [InlineData("dreadnought")]
    [InlineData("destroyer")]
    [InlineData("lion")]
    public void A_fire_lies_over_what_burns_and_on_the_ship(string design)
    {
        var c = ShipClassCompiler.Compile(ShipDesign.Build(Design.Load(Paths.Shipgen("designs", design + ".json"))));
        for (int i = 0; i < c.FireSpaces.Length; i++)
        {
            double full = c.FireSpaces[i].AreaM2, last = 0;
            foreach (double share in (double[])[0.1, 0.5, 1])
            {
                var bed = FireEffects.Bed(c, One(c, i, share * full, 0.1 * share * full), 0);
                double area = 4 * bed.HalfLength * bed.HalfWidth;
                Assert.True(area <= Math.Max(share * full, 1) * 1.001, $"space {i}: {area:F0} m² drawn, {share * full:F0} burning");
                Assert.True(area >= last - 1e-6);   // never less for more of it burning
                last = area;
                Assert.True(Math.Abs(bed.X) + bed.HalfLength <= c.Length / 2 + 3, $"space {i}: {bed}");
                Assert.True(Math.Abs(bed.Y) + bed.HalfWidth <= c.Beam / 2 + 0.5);
            }
            double thin = FireEffects.Bed(c, One(c, i, full, 0.005 * full), 0).Cover, fierce = FireEffects.Bed(c, One(c, i, full, 0.2 * full), 0).Cover;
            Assert.True(fierce > thin, $"space {i}");
            Assert.InRange(fierce, 0, 1);
        }
        output.WriteLine($"{c.FireSpaces.Length} spaces");
    }
}
