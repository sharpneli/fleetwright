using Fleetwright.Map;
using Fleetwright.Map.Wakes;
using Fleetwright.Sim.Core;

namespace Fleetwright.Tests;

/// <summary>The ships' trails (docs/visuals/wakes.md K4): a point every 10 s and on every 3° of turn, ten minutes
/// kept, the order kept through growing; the foam lane none for a ship at rest and white behind one under way.</summary>
public class WakeTrailTests
{
    static readonly Vec3d Start = Earth.Up(56.5, 4.0) * Earth.Radius;

    // a ship steaming from Start, heading east, turning at rate (rad/s), each second for seconds
    static (WakeTrail Trail, Vec3d P, Vec3d F) Steam(double speed, double turnRadPerS, int seconds, WakeTrail? t = null)
    {
        t ??= new WakeTrail { SternX = -50, Beam = 10, Known = true };
        var p = Start;
        var f = Earth.East(Start.Normalized());
        for (int s = 0; s <= seconds; s++)
        {
            t.Sample(p, f, speed, s * 1000L);
            var up = p.Normalized();
            var side = Vec3d.Cross(f, up);
            f = (f * Math.Cos(turnRadPerS) + side * Math.Sin(turnRadPerS)).Normalized();
            p += f * speed;
            p = p.Normalized() * Earth.Radius;
        }
        return (t, p, f);
    }

    [Fact]
    public void StraightIsAPointEveryTenSecondsATurnEveryThreeDegrees()
    {
        var (straight, _, _) = Steam(8, 0, 120);
        Assert.Equal(13, straight.Count);   // 0, 10, ... 120 s
        var (turning, _, _) = Steam(8, 2 * Math.PI / 180, 120);   // 2°/s: a point every 2 s, the turn's
        Assert.InRange(turning.Count, 55, 65);
    }

    [Fact]
    public void TenMinutesAreKeptInOrder()
    {
        var (t, _, _) = Steam(8, 1 * Math.PI / 180, 1500);   // 25 minutes, turning: past the first growths and wraps
        Assert.True(t[0].Ms >= 1500_000 - WakeTrail.KeepMs, "nothing older than ten minutes");
        for (int i = 1; i < t.Count; i++)
        {
            Assert.True(t[i].Ms > t[i - 1].Ms, $"point {i} in order");
            Assert.True(t[i].S > t[i - 1].S, $"point {i} further on");
        }
        Assert.InRange(t.Count, 2, WakeTrail.MaxPoints);
    }

    [Fact]
    public void NoFoamAtRestWhiteUnderWay()
    {
        var view = new MapView(MapCamera.At(56.5, 4.01, 1), 1920, 1080);
        var foam = new FoamTrails();

        var (still, p0, f0) = Steam(0, 0, 60);
        foam.Begin();
        foam.Add(view, still, still.Head(p0, f0, 0, 60_000), 60_000, 1);
        Assert.Equal(0, foam.Vertices.Length);

        var (going, p1, f1) = Steam(10, 0, 60);
        foam.Begin();
        foam.Add(view, going, going.Head(p1, f1, 10, 60_000), 60_000, 1);
        Assert.True(foam.Vertices.Length >= 6 && foam.Vertices.Length % 6 == 0);
        float most = 0;
        foreach (var v in foam.Vertices)
            most = Math.Max(most, v.Intensity);
        Assert.InRange(most, 0.7, 1.3);   // white near the ship (1.0 at its peak)
    }

    /// <summary>The foam's pattern stays on its water: the size it's drawn by (the lane's at the stern) and the place it's read
    /// from don't change as the lane widens and the ship goes on; another ship has her own.</summary>
    [Fact]
    public void TheFoamsPatternStaysOnItsWater()
    {
        var view = new MapView(MapCamera.At(56.5, 4.01, 1), 1920, 1080);
        (float Size, float Place) At(int seconds, int seed)
        {
            var (t, p, f) = Steam(10, 0, seconds);
            t.Seed = seed;
            var foam = new FoamTrails();
            foam.Add(view, t, t.Head(p, f, 10, seconds * 1000L), seconds * 1000L, 1);
            var size = foam.Vertices[0].Kind;
            float place = float.NaN;
            foreach (var v in foam.Vertices)
            {
                Assert.Equal(size, v.Kind);   // the same all along her lane
                if (float.IsNaN(place) || Math.Abs(v.Lane.X - seed * 1117 - 200) < Math.Abs(place - seed * 1117 - 200))
                    place = v.Lane.X;   // the point laid 200 m from the trail's start
            }
            Assert.True(size < 0);
            return (size, place);
        }
        Assert.Equal(At(60, 3), At(300, 3));
        Assert.NotEqual(At(60, 3).Place, At(60, 4).Place);
    }

    [Fact]
    public void TheFoamByTheShipHoldsWhenAPointIsLaidAtTheStern()
    {
        // 60 s at 10 m/s: the trail's newest point (60 s) is where the stern is now, as it is every 10 s of game time
        var view = new MapView(MapCamera.At(56.5, 4.01, 1), 1920, 1080);
        var (t, _, _) = Steam(10, 0, 60);
        var head = t.Newest;   // the stern now, a point just laid there
        var foam = new FoamTrails();
        foam.Add(view, t, head, 60_000, 1);
        // the ramp-in ends a beam behind the stern, at full foam: no segment stretched back to the point before
        float atRamp = 0;
        foreach (var v in foam.Vertices)
            if (Math.Abs(v.Lane.X - (head.S - FoamTrails.RampBeams * t.Beam)) < 0.5)
                atRamp = Math.Max(atRamp, v.Intensity);
        Assert.InRange(atRamp, 0.7, 1.3);
    }

    [Fact]
    public void OnlyTheFoamThatMayBeOnTheScreenIsKept()
    {
        // a trail across the screen and far past both its sides
        var trail = new WakeTrail { Beam = 27, Known = true };
        var (p, f) = (Earth.Position(56.5, 3.9), Earth.Forward(Earth.Position(56.5, 3.9), 90));
        for (long t = 0; t <= 600_000; t += 10_000)
        {
            trail.Sample(p, f, 12, t);
            Earth.Advance(ref p, ref f, 120);
        }
        var head = trail.Head(p, f, 12, 610_000);
        var view = new MapView(MapCamera.At(56.5, 3.96, 0.5), 1920, 1080);
        FoamTrails all = new(), kept = new();
        all.Begin();
        kept.Begin(view);
        all.Add(view, trail, head, 610_000, 1);
        kept.Add(view, trail, head, 610_000, 1);
        Assert.InRange(kept.Vertices.Length, 6, all.Vertices.Length / 2);

        // every quad with a corner on the screen, or that crosses it, is there: what's left out lies wholly past one side
        var have = new HashSet<(System.Numerics.Vector3, System.Numerics.Vector3)>();
        for (int i = 0; i < kept.Vertices.Length; i += 6)
            have.Add((kept.Vertices[i].Rel, kept.Vertices[i + 2].Rel));
        for (int i = 0; i < all.Vertices.Length; i += 6)
        {
            if (have.Contains((all.Vertices[i].Rel, all.Vertices[i + 2].Rel)))
                continue;
            double left = double.MaxValue, right = double.MinValue, top = double.MaxValue, bottom = double.MinValue;
            for (int j = 0; j < 6; j++)
            {
                var r = all.Vertices[i + j].Rel;
                view.Project(view.Eye + new Vec3d(r.X, r.Y, r.Z), out double x, out double y);
                (left, right, top, bottom) = (Math.Min(left, x), Math.Max(right, x), Math.Min(top, y), Math.Max(bottom, y));
            }
            Assert.True(right < 0 || left > 1920 || bottom < 0 || top > 1080, $"a piece at {left:F0}-{right:F0}, {top:F0}-{bottom:F0} left out");
        }
    }
}
