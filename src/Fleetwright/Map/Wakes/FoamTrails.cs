using System.Numerics;
using System.Runtime.InteropServices;
using Fleetwright.Sim.Core;

namespace Fleetwright.Map.Wakes;

/// <summary>A corner of the foam lane's ribbon (wakeribbon.vert): metres from the eye; the lane's foam there (before
/// the Gaussian across it); the distance along the trail and the offset across it, m; the lane's width, m; its kind
/// (a ship's foam lane: minus its width at the stern, m, which sizes what's fixed to the water; 1 a torpedo's bubble track: docs/visuals/torpedoes.md R2).</summary>
[StructLayout(LayoutKind.Sequential)]
public struct FoamVertex
{
    public Vector3 Rel;
    public float Intensity;
    public Vector2 Lane;
    public float Width;
    /// <summary>How old the water is there, s: the foam churns while it's young.</summary>
    public float Age;
    public float Kind;
    /// <summary>0 for a lane, whose middle is her track; else a bow wave's crest's offset across, m (<see cref="HullFoam"/>).</summary>
    public float Centre;
    public const uint SizeInBytes = 40;
}

/// <summary>The trails as foam lanes in the world view (docs/visuals/wakes.md K4; research §7.2's lane on the path):
/// a ribbon along each <see cref="WakeTrail"/> from the stern back, its width w = √(w0² + 2k²·B·distance back),
/// w0 = 0.2·B·√wash, its foam 1.0·wash·min(U/10, 1)·e^(−age/τ)·(w0/w)^¼ (U the speed when the point was laid), a
/// faint slick after it to the trail's end, ramped in over the first <see cref="RampBeams"/> behind the stern
/// and over the first <see cref="StartBeams"/> beams of the trail (where a ship came into the world, no square cut).
/// Thinner and less white than the research's (w0 0.3 B, k 0.10, 1.6: the user, 2026-10-15, too thick by the ship), so the
/// breakup shows in its core too, not a solid stripe.
/// The shader takes it across the lane as a Gaussian and breaks it up. Built on the CPU into a grown array, one draw for
/// them all; nothing allocates once it has grown.</summary>
public sealed class FoamTrails
{
    /// <summary>The white water's life, s, and the slick's share and how long the trail keeps it (to its end).</summary>
    public const double WhiteS = 180, SlickShare = 0.12, SlickS = WakeTrail.KeepMs / 1000.0;
    const double K = 0.06, W0Share = 0.2, Peak = 1.0, StartBeams = 8;
    /// <summary>How far behind the stern the lane comes to its full foam, beams.</summary>
    public const double RampBeams = 0.35;

    /// <summary>The lane's half-width drawn, in lane widths (the Gaussian, its edges folded by the eddies, is nothing past
    /// it).</summary>
    const double Reach = 2.5;

    /// <summary>Points closer than this many pixels to the last one kept are skipped.</summary>
    const double MinPx = 3;

    FoamVertex[] verts = new FoamVertex[4096];
    int count;

    public ReadOnlySpan<FoamVertex> Vertices => verts.AsSpan(0, count);

    /// <summary>The wash of a ship's propulsors by its shafts (research §2.5: waterjets 2× twin screws): a look, not a
    /// sim fact.</summary>
    public static double WashOf(int shafts) => shafts <= 1 ? 0.8 : shafts == 2 ? 1 : 1.2;

    public void Begin() => (count, clips) = (0, false);

    // the view's sides, for what's off the screen: across, up and into it, its half fields' tans a hair wide
    bool clips;
    Vector3 right, up, into;
    float tanX, tanY;

    /// <summary>A frame's lanes for a view: of all that's laid (lanes, bow waves, torpedoes' tracks) only the pieces that may
    /// touch the screen are kept, so what's elsewhere in the world costs the GPU nothing.</summary>
    public void Begin(in MapView view)
    {
        (count, clips) = (0, true);
        static Vector3 F(Vec3d a) => new((float)a.X, (float)a.Y, (float)a.Z);
        (right, up, into) = (F(view.Right), F(view.Up), F(view.Forward));
        (tanX, tanY) = ((float)view.TanHalfX * 1.001f, (float)view.TanHalfY * 1.001f);
    }

    /// <summary>Whether a quad lies wholly past one side of the screen.</summary>
    bool Off(in FoamVertex a0, in FoamVertex a1, in FoamVertex b0, in FoamVertex b1)
    {
        if (!clips)
            return false;
        Vector4 x = new(Vector3.Dot(a0.Rel, right), Vector3.Dot(a1.Rel, right), Vector3.Dot(b0.Rel, right), Vector3.Dot(b1.Rel, right));
        Vector4 y = new(Vector3.Dot(a0.Rel, up), Vector3.Dot(a1.Rel, up), Vector3.Dot(b0.Rel, up), Vector3.Dot(b1.Rel, up));
        Vector4 z = new(Vector3.Dot(a0.Rel, into), Vector3.Dot(a1.Rel, into), Vector3.Dot(b0.Rel, into), Vector3.Dot(b1.Rel, into));
        return Vector4.GreaterThanAll(x, z * tanX) || Vector4.LessThanAll(x, z * -tanX) || Vector4.GreaterThanAll(y, z * tanY) || Vector4.LessThanAll(y, z * -tanY);
    }

    // the kept points this trail, oldest first, and their lateral unit vectors
    TrailPoint[] kept = new TrailPoint[64];
    Vec3d[] side = new Vec3d[64];

    /// <summary>One trail's ribbon, <paramref name="head"/> its stern now; <paramref name="gain"/> scales its foam.</summary>
    public void Add(in MapView view, WakeTrail trail, in TrailPoint head, long nowMs, double gain)
    {
        if (trail.Count == 0)
            return;
        double mpp = view.MetresPerPixel, B = trail.Beam, wash = trail.Wash;
        double w0 = W0Share * B * Math.Sqrt(wash);

        // the points, thinned to a few pixels apart, none within a beam of the head; then a point just behind the
        // head, where the ramp-in ends, and the head. The ramp's point is always there: when a fresh point had just
        // been laid at the stern, leaving it out stretched the last segment to the point before (~10 s back) and the
        // foam by the ship faded out for a moment every 10 s of game time (the user's flicker, 2026-10-15).
        int n = 0;
        double ramp = RampBeams * B, rampS = head.S - ramp;
        Keep(ref n, trail[0]);
        for (int i = 1; i < trail.Count; i++)
            if (trail[i].S < rampS && Earth.Distance(trail[i].P, kept[n - 1].P) >= MinPx * mpp)
                Keep(ref n, trail[i]);
        if (kept[n - 1].S >= rampS && n > 1)
            n--;   // the oldest is past the ramp's point only on a trail younger than that
        double toHead = head.S - kept[n - 1].S;
        if (toHead > ramp)
        {
            double t = (toHead - ramp) / toHead;
            ref readonly var last = ref kept[n - 1];
            Keep(ref n, new TrailPoint
            {
                P = last.P + (head.P - last.P) * t, Ms = last.Ms + (long)((head.Ms - last.Ms) * t),
                Speed = (float)(last.Speed + (head.Speed - last.Speed) * t), S = rampS,
            });
        }
        Keep(ref n, head);
        if (n < 2)
            return;

        // across: the tangent plane's normal to the trail at each point
        for (int j = 0; j < n; j++)
        {
            var a = kept[Math.Max(j - 1, 0)].P;
            var b = kept[Math.Min(j + 1, n - 1)].P;
            var up = kept[j].P.Normalized();
            var t = b - a;
            t -= up * Vec3d.Dot(t, up);
            double tl = t.Length;
            side[j] = tl > 1e-9 ? Vec3d.Cross(up, t * (1 / tl)) : Vec3d.Zero;
        }

        double first = trail[0].S, at = trail.Seed * 1117.0;   // each ship's foam its own: a line's lanes side by side were twins
        for (int j = 0; j + 1 < n; j++)
        {
            double i0 = Foam(kept[j], head, nowMs, B, wash, w0, first, out double wa) * gain;
            double i1 = Foam(kept[j + 1], head, nowMs, B, wash, w0, first, out double wb) * gain;
            if (i0 < 1e-3 && i1 < 1e-3)
                continue;
            var a0 = Corner(view, kept[j], side[j], -Reach * wa, i0, wa, nowMs, w0, at);
            var a1 = Corner(view, kept[j], side[j], Reach * wa, i0, wa, nowMs, w0, at);
            var b0 = Corner(view, kept[j + 1], side[j + 1], -Reach * wb, i1, wb, nowMs, w0, at);
            var b1 = Corner(view, kept[j + 1], side[j + 1], Reach * wb, i1, wb, nowMs, w0, at);
            AddQuad(a0, a1, b0, b1);
        }
    }

    /// <summary>One quad of a ribbon (a lane's, or one laid elsewhere: a bow wave's, a torpedo's track), kept if it may be on the screen, its corners along it first (a0, a1) then
    /// further on (b0, b1), each pair port then starboard.</summary>
    public void AddQuad(in FoamVertex a0, in FoamVertex a1, in FoamVertex b0, in FoamVertex b1)
    {
        if (Off(a0, a1, b0, b1))
            return;
        if (count + 6 > verts.Length)
            Array.Resize(ref verts, verts.Length * 2);
        verts[count++] = a0;
        verts[count++] = a1;
        verts[count++] = b1;
        verts[count++] = a0;
        verts[count++] = b1;
        verts[count++] = b0;
    }

    void Keep(ref int n, in TrailPoint p)
    {
        if (n == kept.Length)
        {
            Array.Resize(ref kept, kept.Length * 2);
            Array.Resize(ref side, side.Length * 2);
        }
        kept[n++] = p;
    }

    /// <summary>The lane's foam at a point (before the Gaussian across it), and its width there.</summary>
    static double Foam(in TrailPoint p, in TrailPoint head, long nowMs, double beam, double wash, double w0, double first, out double width)
    {
        double back = Math.Max(head.S - p.S, 0), age = Math.Max(nowMs - p.Ms, 0) / 1000.0;
        width = Math.Sqrt(w0 * w0 + 2 * K * K * beam * back);
        double under = Math.Min(Math.Abs(p.Speed) / 10, 1) * wash;
        double white = Peak * Math.Exp(-age / WhiteS) * Math.Pow(w0 / width, 0.25);
        double slick = SlickShare * Math.Max(1 - age / SlickS, 0);
        double ramp = Math.Clamp(back / (RampBeams * beam), 0, 1), start = Math.Clamp((p.S - first) / (StartBeams * beam), 0, 1);
        return under * (white + slick) * ramp * ramp * (3 - 2 * ramp) * start * start * (3 - 2 * start);
    }

    static FoamVertex Corner(in MapView view, in TrailPoint p, Vec3d side, double across, double intensity, double width, long nowMs, double w0, double from)
    {
        var r = p.P + side * across - view.Eye;
        return new FoamVertex
        {
            Rel = new Vector3((float)r.X, (float)r.Y, (float)r.Z), Intensity = (float)intensity,
            Lane = new Vector2((float)(from + p.S), (float)across), Width = (float)width, Age = Math.Max(nowMs - p.Ms, 0) / 1000f, Kind = -(float)w0,
        };
    }
}
