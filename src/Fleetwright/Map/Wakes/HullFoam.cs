using System.Numerics;
using Fleetwright.Sim.Core;

namespace Fleetwright.Map.Wakes;

/// <summary>The white water a hull throws up along herself (docs/visuals/wakes.md K6; research/vfx/wake-vfx-research.md §1, §2.3), as
/// ribbons of the stern lane's own foam on each side of her, added to <see cref="FoamTrails"/>:
/// <list type="bullet">
/// <item><b>the bow sheet</b>: thrown up along the entrance, as white as the bow wave is high (<see
/// cref="WakeBake.BowWaveHeight"/>: by speed, draught and entrance). It's laid on the water and stays where it fell: pushed
/// out by the hull as she widens, then left lying as she narrows, so it parts from her at the shoulder and streams aft beside
/// her and past her stern;</item>
/// <item><b>the peel</b>: the bow wave's crest breaking as it runs out from the shoulder, on a high wave only, always being
/// left behind;</item>
/// <item><b>the sides</b>: the water she drags along, churned, a band that widens aft and closes in with her run onto the
/// stern lane.</item>
/// </list>
/// Its pattern is fixed to the water in the lane's own measure (the distance along her trail, the metres off it), its age
/// the time since her stem passed, so one foam runs from the stem into the lane. Nothing is kept; nothing allocates.</summary>
public static class HullFoam
{
    /// <summary>The bow wave's height over which the sheet starts to whiten and how much more makes it all white, m
    /// (research §2.3); the same for the peel [EST].</summary>
    public static double WhiteFrom = 0.4, WhiteOver = 2.2, PeelFrom = 1.2, PeelOver = 2.4;

    /// <summary>How much of each, for side-by-side captures: the sheet, the peel, the sides.</summary>
    public static double Sheet = 1, Peel = 1, Sides = 1;

    /// <summary>Drawn whole to this many metres a pixel, gone by the second (a band a few metres wide is then under a pixel or
    /// two).</summary>
    const double FullMpp = 1.6, GoneMpp = 3.2;

    /// <summary>How far aft the sheet's foam is followed, s from her stem's passing, and the half width drawn, in the
    /// ribbon's widths.</summary>
    const double LastS = 45, Reach = 2.5;

    /// <summary>The size the pattern's cells are drawn by (the lane's <see cref="FoamVertex.Kind"/>), m: finer than the
    /// lane's.</summary>
    const double CellM = 1.2;

    const int Along = 40;

    /// <summary>One station: how far aft of the stem, m, its age, s; each ribbon's middle off her track, its width, m, and its
    /// foam.</summary>
    public struct Station
    {
        public double Back, Age, SheetY, SheetW, SheetI, PeelY, PeelW, PeelI, SideY, SideW, SideI;
    }

    /// <summary>The white water at <paramref name="back"/> m aft of the stem of a hull at <paramref name="speed"/> m/s, the
    /// sheet's middle carried from the station before (<paramref name="sheetY"/>, <paramref name="lastBack"/>).</summary>
    public static Station At(WakeHull h, double speed, double back, double lastBack, double sheetY)
    {
        double u = Math.Max(Math.Abs(speed), 0.1), length = h.LengthM, zb = WakeBake.BowWaveHeight(u, h.DraughtM, h.EntranceDeg);
        double age = back / u, step = Math.Max(back - lastBack, 0) / u, half = h.OverAt(h.X1 - back), aft = Math.Max(back - length, 0);
        double white = Smooth((zb - WhiteFrom) / WhiteOver), peel = Smooth((zb - PeelFrom) / PeelOver);
        var s = new Station { Back = back, Age = age };

        // the sheet: off the hull's side by its own thickness, outward still for a few seconds, never drawn back in
        s.SheetW = 0.4 + 0.30 * zb + 0.22 * Math.Sqrt(age) * Math.Min(zb, 3);
        double thrown = 0.05 * u * Math.Exp(-age / 5) * step;
        s.SheetY = Math.Max(half + 0.45 * s.SheetW * Math.Min(back / (0.02 * length), 1), sheetY + thrown);
        s.SheetI = Sheet * white * Ramp(back / (0.012 * length)) * (0.85 * Math.Exp(-age / 4) + 0.65 * Math.Exp(-age / 20)) * (1 - Ramp((age - 0.7 * LastS) / (0.3 * LastS)));

        // the peel: the crest runs out at about the Kelvin angle's tangent, breaking for some of the wave's own length
        double wave = 2 * Math.PI * u * u / 9.81, from = 0.05 * length;
        s.PeelY = h.OverAt(h.X1 - from) + Math.Max(back - from, 0) * 0.30 + 0.5 * s.SheetW;
        s.PeelW = 0.4 + 0.16 * zb + 0.012 * back;
        s.PeelI = Peel * 0.95 * peel * Ramp((back - from) / (0.04 * length)) * Math.Exp(-Math.Pow(Math.Max(back - from, 0) / (0.75 * wave + 0.05 * length), 2));

        // the sides: the boundary layer, thicker aft, following her run in; let go at the stern
        double along = Math.Min(back, length);
        s.SideW = 0.3 + 0.010 * along + 0.02 * aft;
        double stern = h.OverAt(h.X0 + 0.03 * length);
        s.SideY = (back < 0.97 * length ? half : stern * Math.Exp(-aft / (0.6 * h.BeamM))) + 0.35 * s.SideW;
        double run = Smooth((u - 3) / 11);
        s.SideI = Sides * run * Ramp((along / length - 0.12) / 0.5) * 0.62 * Math.Exp(-aft / (1.2 * h.BeamM));
        return s;
    }

    static double Smooth(double x) => Ramp(x);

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
        double length = hull.LengthM, last = Math.Max(LastS * u, length + 2 * hull.BeamM);
        var port = Vec3d.Cross(p.Normalized(), f);
        double seedS = trail.Seed * 1117.0, y = 0, was = 0;
        Station a = default;
        Vec3d pa = default, na = default;
        int from = trail.Count - 1;
        for (int i = 0; i <= Along; i++)
        {
            // stations close together at the stem, the last third past the stern
            double t = (double)i / Along, back = t < 0.68 ? length * Math.Pow(t / 0.68, 1.6) : length + (last - length) * Math.Pow((t - 0.68) / 0.32, 1.3);
            var b = At(hull, u, back, was, y);
            (y, was) = (b.SheetY, back);
            var (pb, nb) = back <= length ? (p + f * (hull.X1 - back), port) : Behind(trail, head, back - length, port, ref from);
            if (i > 0)
                for (int side = -1; side <= 1; side += 2)
                {
                    Strip(view, foam, head, length, seedS, pa, na, pb, nb, a, b, side, a.SheetY, b.SheetY, a.SheetW, b.SheetW, a.SheetI * gain, b.SheetI * gain);
                    Strip(view, foam, head, length, seedS, pa, na, pb, nb, a, b, side, a.PeelY, b.PeelY, a.PeelW, b.PeelW, a.PeelI * gain, b.PeelI * gain);
                    Strip(view, foam, head, length, seedS, pa, na, pb, nb, a, b, side, a.SideY, b.SideY, a.SideW, b.SideW, a.SideI * gain, b.SideI * gain);
                }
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

    static void Strip(in MapView view, FoamTrails foam, in TrailPoint head, double length, double seedS, Vec3d pa, Vec3d na, Vec3d pb, Vec3d nb, in Station a, in Station b,
        int side, double ya, double yb, double wa, double wb, double ia, double ib)
    {
        if (ia < 0.01 && ib < 0.01)
            return;
        FoamVertex C(in MapView v, Vec3d p, Vec3d n, in Station s, double sStern, double y, double w, double i, double off)
        {
            double at = side * y + off * w;
            var r = p + n * at - v.Eye;
            return new FoamVertex
            {
                Rel = new Vector3((float)r.X, (float)r.Y, (float)r.Z), Intensity = (float)i, Lane = new Vector2((float)(seedS + sStern + length - s.Back), (float)at),
                Width = (float)w, Age = (float)s.Age, Kind = -(float)CellM, Centre = (float)(side * y),
            };
        }
        double hs = head.S;
        foam.AddQuad(C(view, pa, na, a, hs, ya, wa, ia, -Reach), C(view, pa, na, a, hs, ya, wa, ia, Reach), C(view, pb, nb, b, hs, yb, wb, ib, -Reach), C(view, pb, nb, b, hs, yb, wb, ib, Reach));
    }
}
