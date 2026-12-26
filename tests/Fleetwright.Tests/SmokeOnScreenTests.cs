using Fleetwright.Map;
using Fleetwright.Map.Smoke;
using Fleetwright.Sim;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;
using Fleetwright.Sim.Ships;
using Xunit.Abstractions;

namespace Fleetwright.Tests;

/// <summary>Only the smoke the view can show goes to the GPU (docs/battle/smoke.md "Only what's on the screen"), and none that it
/// can show is left out: each puff's quad worked out as smokefield.vert does, from a fight's smoke, against what was sent.</summary>
public class SmokeOnScreenTests(ITestOutputHelper output)
{
    static World Fight()
    {
        var settings = SimSettings.Load(Path.Combine(Paths.Root, "Content", "Sim", "settings.json")) with { Smoke = true, RailsEnabled = false };
        var w = new World(WorldTime.FromUtc(new DateTime(1916, 5, 31, 14, 0, 0, DateTimeKind.Utc)), 3, settings, new ShipClassRegistry(0));
        int c = w.Ships.AddClass(ShipClassCompiler.Compile(Shipgen.ShipDesign.Build(Shipgen.Design.Load(Paths.Shipgen("designs", "dreadnought.json")))));
        w.Apply(Command.SetWeather(25_000, 250, 7, 1.5));
        for (int i = 0; i < 3; i++)
            w.Apply(ShipSystem.Spawn(c, 56.5 - 0.005 * i, 4.0, 90, 16, 0));
        for (int i = 0; i < 2; i++)
            w.Apply(ShipSystem.Spawn(c, 56.6, 4.0 - 0.01 * i, 90, 16, 1));
        for (int i = 0; i < 14; i++)   // and others smoking over the horizon, on courses of their own
            w.Apply(ShipSystem.Spawn(c, 56.2 + 0.12 * (i % 5), 4.4 + 0.15 * (i / 5), 25 * i, 18, 0));
        w.Apply(GunnerySystem.Engage(4, 0, 1));
        for (int e = 6; e < 20; e += 2)
            w.Apply(SmokeSystem.MakeSmoke(e, true));
        w.Apply(SmokeSystem.MakeSmoke(5, true));
        w.AdvanceTo(w.Time + 12 * 60_000);
        return w;
    }

    /// <summary>Whether a puff's quad touches the screen at <paramref name="since"/> s after its copy, by smokefield.vert.</summary>
    static bool OnScreen(SmokeCopy c, in SmokeRecord r, in MapView v, double since, double lift)
    {
        if (r.Shown < 0.5f)
            return false;
        var frame = c.FrameAtMs(c.CopiedMs + (long)(since * 1000), out _, out var blown);
        double age = Math.Max(since - r.Born, 0), texel = 2 * v.MetresPerPixel;
        double risen = r.Rise * SmokeModel.RiseShare(age / Math.Max(r.RiseS, 0.1)), b = risen * SmokeModel.BuoyantSpread;
        double h2 = r.S0h2 + SmokeModel.Taylor(age, c.SigmaV, c.LagrangianH) + b * b, z = r.Z0 + risen;
        double area = r.LifeS > 0 ? r.A0 * Math.Exp(-age / r.LifeS) : r.A0;
        var axis = frame.ToWorld(new Vec3d(r.AxisX, r.AxisY, r.AxisZ));
        var (ax, ay) = (Vec3d.Dot(axis, v.Right), Vec3d.Dot(axis, v.Up));
        double al = ax * ax + ay * ay, s = Math.Max(Math.Sqrt(h2), texel), sl = Math.Max(Math.Sqrt(h2 + r.Along2 * al), texel);
        double peak = area / (2 * Math.PI * s * sl);
        if (!(peak > SmokeFieldLook.EdgeTau))
            return false;
        double edge = Math.Sqrt(2 * Math.Log(peak / SmokeFieldLook.EdgeTau)), rl = Math.Max(sl * edge, sl), rs = Math.Max(s * edge, s);
        var (dx, dy) = al > 1e-6 ? (ax / Math.Sqrt(al), ay / Math.Sqrt(al)) : (1.0, 0.0);
        var there = frame.ToWorld(c.Anchor);
        var at = new Vec3d(r.X, r.Y, r.Z);
        if (c.Eddies != null)
            at += c.Eddies.At(c.Anchor + new Vec3d(r.KeyX, r.KeyY, r.KeyZ), c.CopiedMs / 1000.0 + since) * r.Eddy;
        var rel = there - v.Eye + frame.ToWorld(at)
            + (Earth.Forward(there, c.WindToDeg) * (r.Shown - 1.0) + Earth.Forward(there, 90) * blown.E + Earth.Forward(there, 0) * blown.N) * r.ShearMs;
        double x = Vec3d.Dot(rel, v.Right), y = Vec3d.Dot(rel, v.Up) + lift * z, d = Vec3d.Dot(rel, v.Forward);
        double ex = Math.Abs(dx) * rl + Math.Abs(dy) * rs, ey = Math.Abs(dy) * rl + Math.Abs(dx) * rs;   // the turned quad's box
        return d > 0 && Math.Abs(x) - ex < d * v.TanHalfX && Math.Abs(y) - ey < d * v.TanHalfY;
    }

    [Fact]
    public unsafe void What_may_show_is_sent_and_little_else()
    {
        var w = Fight();
        var snap = new Snapshot();
        w.Fill(snap, truth: true);
        Assert.True(snap.SmokeCopies!.Acquire());
        using var on = new SmokeOnScreen(null);
        on.Take(snap.SmokeCopies.Front);
        var c = on.Plan;
        Assert.True(c.Count > 300, $"{c.Count} puffs");
        Assert.Equal(0, snap.SmokeCopies.Front.Count);   // its records changed hands

        var rng = new Random(5);
        int seen = 0, shown = 0, empty = 0;
        long sentClose = 0, close = 0;
        for (int k = 0; k < 600; k++)
        {
            double since = rng.NextDouble() < 0.5 ? rng.NextDouble() * 0.5 : rng.NextDouble() * 60, lift = k % 3 == 0 ? 0 : 1;
            double mpp = 0.1 * Math.Pow(10, 2.8 * rng.NextDouble());   // 0.1 to 60 m a pixel
            // about a puff, by up to a screen or two off it, so many lie just on and just off the edges
            var r = c.Records[rng.Next(c.Count)];
            var frame = c.FrameAtMs(c.CopiedMs + (long)(since * 1000));
            var p = frame.ToWorld(c.Anchor + new Vec3d(r.X, r.Y, r.Z));
            var up = p.Normalized();
            p += (Earth.East(up) * (rng.NextDouble() * 5120 - 2560) + Earth.North(up) * (rng.NextDouble() * 2880 - 1440)) * (1.5 * mpp);
            var v = new MapView(new MapCamera { Target = p.Normalized() * Earth.Radius, MetresPerPixel = mpp }, 2560, 1440);
            c.FrameAtMs(c.CopiedMs + (long)(since * 1000), out _, out var blown);
            on.Cull(v, frame, Math.Sqrt(blown.E * blown.E + blown.N * blown.N), since, lift, 2 * mpp);
            int here = 0;
            for (int i = 0; i < c.Count; i++)
                if (OnScreen(c, c.Records[i], v, since, lift))
                {
                    here++;
                    Assert.True(on.Shows && on.IsSent(i), $"view {k} at {mpp:F2} m/px, {since:F1} s on: puff {i} is on the screen and not sent");
                }
            (seen, shown, empty) = (seen + here, shown + (on.Shows ? 1 : 0), empty + (here == 0 && !on.Shows ? 1 : 0));
            if (mpp < 1 && on.Shows)
                (sentClose, close) = (sentClose + on.Sent, close + 1);
        }
        output.WriteLine($"{c.Count} puffs; {seen} seen over 600 views, {shown} showing some, {empty} rightly none; close in {sentClose / Math.Max(close, 1)} sent on average");
        Assert.True(seen > 1000 && empty > 20);
        Assert.True(sentClose / Math.Max(close, 1) < c.Count / 5, "close in most of the field is left out");

        // far from it all: nothing
        var far = new MapView(new MapCamera { Target = Earth.Position(53, 3), MetresPerPixel = 0.8 }, 3840, 2160);
        on.Cull(far, c.FrameAtMs(c.CopiedMs), 0, 0, 1, 1.6);
        Assert.False(on.Shows);
    }
}
