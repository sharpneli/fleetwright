using System.Numerics;
using Fleetwright.Map.Flashes;
using Fleetwright.Map.Smoke;
using Fleetwright.Sim.Core;

namespace Fleetwright.Tests;

/// <summary>The smoke's pattern carried by the smoke (docs/visuals/hits-and-fires.md V4): its layers, and how far a puff has
/// gone since one began.</summary>
public class SmokeLayersTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(240)]
    public void ALayerBeginsAgainOnlyUnseen(double speed)
    {
        var l = new SmokeLayers();
        double t = 1000, dt = speed / 60, life = Math.Max(SmokeLayers.LifeS, SmokeLayers.LeastSeenS * speed);
        l.Update(t, t, speed);
        int began = 0;
        for (int i = 0; i < 60 * 120; i++)
        {
            var was = Enumerable.Range(0, SmokeLayers.Count).Select(k => (Began: l.WorldBegan(k), Share: l.Share(k))).ToArray();
            t += dt;
            l.Update(t, t, speed);
            // as strong, and changing as fast, at any time: nothing beats
            Assert.Equal(1, was.Sum(w => w.Share * w.Share), 9);
            double change = Math.Sqrt(was.Select((w, k) => Math.Pow(l.Share(k) - w.Share, 2)).Sum());
            Assert.Equal(Math.PI * dt / life * Math.Sqrt(4.0 / 3), change, 3 * dt / life * 0.01);
            for (int k = 0; k < SmokeLayers.Count; k++)
            {
                if (l.WorldBegan(k) != was[k].Began)
                {
                    Assert.InRange(l.Share(k), 0, 0.01);
                    began++;
                }
                Assert.InRange(t - l.WorldBegan(k), 0, life + 2 * dt);
            }
        }
        Assert.InRange(began, 3 * 120 * speed / life - 4, 3 * 120 * speed / life + 4);
    }

    /// <summary>The drawn clock may go a little back when the speed drops: the pattern goes on, not begun again.</summary>
    [Fact]
    public void AStepBackDoesNotBeginThemAgain()
    {
        var l = new SmokeLayers();
        l.Update(1000, 1000, 60);
        for (int i = 1; i <= 100; i++)
            l.Update(1000 + i, 1000 + i, 60);
        var (shares, began) = (l.Shares, l.WorldBegan(1));
        l.Update(1090, 1100, 1);
        Assert.Equal(shares, l.Shares);
        Assert.Equal(began, l.WorldBegan(1));
    }

    [Fact]
    public void APuffsWaySinceIsItsStatesDifference()
    {
        var at = new Vec3d(Earth.Radius, 0, 0);
        var bore = new Vec3d(0, 1, 0);
        var book = new SmokeBook();
        var shots = new ShotBook();
        book.Add(new SmokeBook.Puff
        {
            Born = 100, Origin = at, Bore = bore, Jet0 = 3, Jet = 40, JetS = 5, Z0 = 10, JetZ = 12, Anchor = 10, Lambda = 20, Rise = 60, RiseS = 30,
            Ap = 1e5f, FogS = 1, Tint = Vector3.One, World = true,
        });
        book.Update(shots, 0, 104, 270, 8);
        book.State(0, out var c0, out double z0, out double s0, out _, out double age0);
        book.Update(shots, 0, 120, 270, 8);
        book.State(0, out var c1, out double z1, out double s1, out _, out double age1);
        book.Since(0, 16, out double along, out double risen, out double grown);
        var wind = Earth.Forward(at, book.WindToDeg) * (book.WindMs * (age1 - age0));
        Assert.Equal(0, (c1 - c0 - wind - bore * along).Length, 6);
        Assert.Equal(z1 - z0, risen, 4);
        Assert.Equal(s0 / s1, grown, 6);
        // a layer begun before the puff: its whole way
        book.Since(0, 1000, out along, out _, out _);
        Assert.Equal(40 * (1 - Math.Exp(-20.0 / 5)), along, 4);
    }
}
