using System.Numerics;
using Fleetwright.Sim.Core;

namespace Fleetwright.Map.Wakes;

/// <summary>The white water a hull throws up (docs/visuals/wakes.md K6; research/vfx/wake-vfx-research.md §1, §2.3), as a ribbon of
/// the stern lane's own foam on each side of her, added to <see cref="FoamTrails"/>: the bow wave's crest, breaking.
/// <list type="bullet">
/// <item>Her stem cuts dark water: the wave has first to climb her side, and whitens only where it breaks, some way aft (<see
/// cref="CrestAft"/>), as white as it's high (<see cref="WakeBake.BowWaveHeight"/>: by speed, draught and entrance).</item>
/// <item>The crest leaves her slowly: it goes out the way her entrance shoved it, as she curves away from under it, and eases to a
/// small angle while it breaks, wider of her the faster she is for her length.</item>
/// <item>What it drops lies on the water where it fell. So across the ribbon the white is sharp at the crest and older, thinner
/// and gone toward her side, dark water against her (the user, with a photo, 2026-12-25: the first version's bands along her looked
/// stuck to the hull); and where the crest has died down its streak is left behind, past her stern.</item>
/// </list>
/// Its pattern is fixed to the water in the lane's own measure (the distance along her trail, the metres off it), its age
/// the time since the crest dropped it, so one foam runs from the bow into the lane. Nothing is kept; nothing
/// allocates.</summary>
public static class HullFoam
{
    /// <summary>The bow wave's height over which the crest starts to whiten and how much more makes it all white, m (research
    /// §2.3) [EST].</summary>
    public static double WhiteFrom = 0.5, WhiteOver = 2.2;

    /// <summary>How much of it, for side-by-side captures.</summary>
    public static double Gain = 1;

    /// <summary>How long the dropped foam stays white behind the crest, and the streak it leaves, s [EST].</summary>
    const double WhiteS = 2.2, StreakS = 11;

    /// <summary>Drawn whole to this many metres a pixel, gone by the second (a band a few metres wide is then under a pixel or
    /// two).</summary>
    const double FullMpp = 1.6, GoneMpp = 3.2;

    /// <summary>How far aft its foam is followed, s from her stem's passing; the ribbon drawn from this many of its widths
    /// outside the crest to so many inside it.</summary>
    const double LastS = 45, Outside = 1.4, Inside = 4;

    /// <summary>The size the pattern's cells are drawn by (the lane's <see cref="FoamVertex.Kind"/>), m: finer than the
    /// lane's.</summary>
    const double CellM = 1.2;

    const int Along = 44;

    /// <summary>One station: how far aft of the stem, m; the crest's place off her track, how wide the white lies inside it, m,
    /// and its foam; how fast the crest runs out over the water, m/s, and how long since it broke here, s.</summary>
    public struct Station
    {
        public double Back, Y, Width, Foam, Out, Since;
    }

    /// <summary>How far aft of the stem the bow wave stands highest, m: 1.1 U²/g / (1 + Fr_D), beside its height's own
    /// relation (Noblesse et al. on a ship's bow wave; the 1.1 from memory, not in our research notes [to check]).</summary>
    public static double CrestAft(double speed, double draught) => 1.1 * speed * speed / 9.81 / (1 + speed / Math.Sqrt(9.81 * draught));

    /// <summary>The crest <paramref name="back"/> m aft of the stem of a hull at <paramref name="speed"/> m/s, from the station
    /// before it.</summary>
    public static Station At(WakeHull h, double speed, double back, in Station before)
    {
        double u = Math.Max(Math.Abs(speed), 0.1), length = h.LengthM, zb = WakeBake.BowWaveHeight(u, h.DraughtM, h.EntranceDeg);
        double step = Math.Max(back - before.Back, 0), half = h.HalfAt(h.X1 - back), aft = CrestAft(u, h.DraughtM), wave = 2 * Math.PI * u * u / 9.81;
        double white = Gain * Ramp((zb - WhiteFrom) / WhiteOver), froude = u / Math.Sqrt(9.81 * length);

        // it breaks well aft of its highest, for most of the wave's own length
        double from = 1.8 * aft, run = Math.Max(back - from, 0) / (0.7 * wave + 0.08 * length);
        double breaking = white * Ramp(run <= 0 ? 0 : (back - from) / (1.8 * aft)) * Math.Exp(-run * run);
        double alive = white > 0 ? breaking / white : 0;

        // out over the water: off her entrance at the way her side pushed it there, which it keeps as she curves away from under
        // it, easing to its own small angle; done when it breaks no more
        double own = 0.12 + 0.05 * Ramp((froude - 0.28) / 0.45), reach = Math.Max(1.5 * from, 1);
        double shoved = (h.HalfAt(h.X1 - from - reach) - h.HalfAt(h.X1 - from)) / reach + 0.08;   // and a little over: a wave runs, or her widening side would keep up with it [EST]
        double angle = back < from ? 0 : (own + Math.Max(shoved - own, 0) * Math.Exp(-(back - from) / (0.5 * length))) * Math.Exp(-run * run);
        // (the flare over it throws the breaking water out clear of the deck's edge)
        double over = Math.Max(h.OverAt(h.X1 - back) - half, 0) * Ramp((back - from) / (2.5 * aft));
        double off = 0.3 + 0.2 * zb + over, y = Math.Max(before.Y + angle * step, half > 0 ? half + off : 0);
        double gap = Math.Max(y - half - over, 0);
        // a streak lives on in clear water; one her widening side still shoves along is soon gone, not carried stuck to her
        double lives = half > 0 ? 1.5 + (StreakS - 1.5) * Ramp((gap - 1) / 2) : StreakS;

        return new Station
        {
            Back = back, Y = y, Out = Math.Max((y - before.Y) / Math.Max(step, 1e-3) * u, 0.05 * u),
            // as wide as it runs out in its white's life; no wider than leaves the water by her side clear; the old streak spreads
            Width = Math.Min(0.11 * u * WhiteS, 0.6 + 0.15 * zb + 0.4 * gap) + 0.12 * Math.Sqrt(before.Since),
            Foam = Math.Max(1.15 * breaking, before.Foam * Math.Exp(-step / u / lives)) * (back <= 0 ? 0 : 1 - Ramp((back / u - 0.7 * LastS) / (0.3 * LastS))),
            Since = before.Since + step / u * (1 - alive),
        };
    }

    static double Ramp(double x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * (3 - 2 * x);
    }

    /// <summary>A ship's: <paramref name="head"/> her trail's head (at her stern now), her pose <paramref name="p"/>,
    /// <paramref name="f"/>.</summary>
    public static void Add(in MapView view, FoamTrails foam, WakeTrail trail, WakeHull hull, in TrailPoint head, Vec3d p, Vec3d f, double gain)
    {
        double mpp = view.MetresPerPixel, u = head.Speed;
        gain *= 1 - Ramp((mpp - FullMpp) / (GoneMpp - FullMpp));
        if (gain <= 0.01 || u < 1)
            return;
        double length = hull.LengthM, last = Math.Max(LastS * u, length + 2 * hull.BeamM), seedS = trail.Seed * 1117.0 + head.S + length;
        var port = Vec3d.Cross(p.Normalized(), f);
        Station a = default;
        Vec3d pa = default, na = default;
        int from = trail.Count - 1;
        for (int i = 0; i <= Along; i++)
        {
            // stations close together forward, the last third past the stern
            double t = (double)i / Along, back = t < 0.68 ? length * Math.Pow(t / 0.68, 1.4) : length + (last - length) * Math.Pow((t - 0.68) / 0.32, 1.3);
            var b = At(hull, u, back, a);
            var (pb, nb) = back <= length ? (p + f * (hull.X1 - back), port) : Behind(trail, head, back - length, port, ref from);
            if (i > 0 && (a.Foam > 0.01 || b.Foam > 0.01))
                for (int side = -1; side <= 1; side += 2)
                    foam.AddQuad(Corner(view, pa, na, a, side, -Inside, seedS, gain), Corner(view, pa, na, a, side, Outside, seedS, gain),
                        Corner(view, pb, nb, b, side, -Inside, seedS, gain), Corner(view, pb, nb, b, side, Outside, seedS, gain));
            (a, pa, na) = (b, pb, nb);
        }
    }

    /// <summary>Her track <paramref name="back"/> m behind her stern: the point and the way to port there (straight on past the
    /// trail's start). <paramref name="from"/>: the trail's point to look on from, kept between calls (they go aft).</summary>
    static (Vec3d P, Vec3d Port) Behind(WakeTrail trail, in TrailPoint head, double back, Vec3d port, ref int from)
    {
        double s = head.S - back;
        while (from > 0 && trail[from].S > s)
            from--;
        ref readonly var older = ref trail[from];
        var newer = from + 1 < trail.Count ? trail[from + 1] : head;
        double gap = newer.S - older.S;
        if (gap < 1)
            return (head.P - Vec3d.Cross(port, head.P.Normalized()) * back, port);
        var way = (newer.P - older.P) * (1 / gap);
        return (older.P + way * (s - older.S), Vec3d.Cross(older.P.Normalized(), way.Normalized()));
    }

    static FoamVertex Corner(in MapView view, Vec3d p, Vec3d port, in Station s, int side, double off, double alongStem, double gain)
    {
        double at = side * (s.Y + off * s.Width);
        var r = p + port * at - view.Eye;
        return new FoamVertex
        {
            Rel = new Vector3((float)r.X, (float)r.Y, (float)r.Z), Intensity = (float)(s.Foam * gain), Lane = new Vector2((float)(alongStem - s.Back), (float)at),
            // older inward: the crest crossed the water there that much sooner
            Width = (float)s.Width, Age = (float)(s.Since - off * s.Width / Math.Max(s.Out, 0.3)), Kind = -(float)CellM, Centre = (float)(side * s.Y),
        };
    }
}
