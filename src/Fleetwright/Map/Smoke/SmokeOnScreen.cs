using System.Numerics;
using Fleetwright.Gpu;
using Fleetwright.Sim;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;
using SDL;

namespace Fleetwright.Map.Smoke;

/// <summary>A copy of the smoke field and what of it is on the GPU (docs/battle/smoke.md "Only what's on the screen"): the
/// world's smoke may be anywhere on the globe, and only what the view can show is sent and drawn. The copy's puffs lie trail by
/// trail in the order they were laid, so they're taken in short runs of neighbours, each with a bound worked out once when the copy
/// comes; a frame tests the runs, not the puffs. What's sent is a little wider than the screen, so a pan doesn't send
/// it anew each frame. A run is left out only when none of its puffs' quads can touch the screen (smokefield.vert's own
/// arithmetic, each part at its most), so the picture is the whole field's.</summary>
public sealed unsafe class SmokeOnScreen(SDL_GPUDevice* device) : IDisposable
{
    /// <summary>The most puffs in a run, and how far across it may lie, m.</summary>
    const int RunPuffs = 32;
    const float RunM = 1500;

    /// <summary>How much wider than the screen the smoke is sent, a share of it each way.</summary>
    const double Pad = 0.35;

    /// <summary>A run: its puffs; the middle of their places in the air's frame, m from the copy's anchor, and how far from it
    /// they lie; how far they had drifted along the wind by the copy, its middle and half its spread, m; and of its puffs the
    /// fastest drift, m/s, the largest share of the eddies, the tallest, m, the largest area, m², the least and
    /// the greatest σ_h² at birth, the greatest rise, m, stretch, m², and age at the copy, s.</summary>
    struct Run
    {
        public int From, Count;
        public Vec3d Middle;
        public double Radius, Drifted, DriftedHalf;
        public float Drift, Eddy, Top, Area, LeastS2, MostS2, Rise, Along2, Age;
        public bool Sent;
    }

    /// <summary>The copy, its records too (taken over from the sim's, which gets this one's last in exchange).</summary>
    public SmokeCopy Plan { get; } = new();

    Run[] runs = new Run[256];
    int runCount;
    SmokeRecord[] gathered = [];
    DynamicGpuBuffer? buffer;
    bool sent, dirty;

    /// <summary>The puffs on the GPU, and whether any of them may show in the frame last asked for.</summary>
    public int Sent { get; private set; }
    public bool Shows { get; private set; }

    public SDL_GPUBuffer* Buffer => buffer == null ? null : buffer.Buffer;

    /// <summary>Takes a new copy: its records change hands (nothing is copied), its runs are bounded.</summary>
    public void Take(SmokeCopy c)
    {
        Plan.TakeAllButRecords(c);
        (Plan.Records, c.Records) = (c.Records, Plan.Records);
        c.Count = 0;   // its records are gone from it
        (sent, dirty, Shows, Sent, runCount) = (false, false, false, 0, 0);
        var all = Plan.Records.AsSpan(0, Plan.Count);
        for (int i = 0; i < all.Length;)
        {
            // as many neighbours as lie close: a trail's end and the next one's start part here
            Vector3 lo = Place(all[i]), hi = lo;
            bool shown = all[i].Shown >= 0.5f;
            int n = 1;
            for (; n < RunPuffs && i + n < all.Length && all[i + n].Shown >= 0.5f == shown; n++)
            {
                var p = Place(all[i + n]);
                var (l, h) = (Vector3.Min(lo, p), Vector3.Max(hi, p));
                if ((h - l).LengthSquared() > RunM * RunM)
                    break;
                (lo, hi) = (l, h);
            }
            if (shown)   // an enemy's not seen: nothing to draw
            {
                if (runCount == runs.Length)
                    Array.Resize(ref runs, 2 * runs.Length);
                runs[runCount++] = Bound(all.Slice(i, n), i, (lo + hi) / 2);
            }
            i += n;
        }
    }

    static Vector3 Place(in SmokeRecord r) => new(r.X, r.Y, r.Z);

    static Run Bound(ReadOnlySpan<SmokeRecord> puffs, int from, Vector3 middle)
    {
        var run = new Run { From = from, Count = puffs.Length, Middle = new Vec3d(middle.X, middle.Y, middle.Z), LeastS2 = float.MaxValue };
        double least = double.MaxValue, most = double.MinValue;
        foreach (ref readonly var r in puffs)
        {
            run.Radius = Math.Max(run.Radius, Vector3.Distance(Place(r), middle));
            double drifted = r.ShearMs * (r.Shown - 1.0);
            (least, most) = (Math.Min(least, drifted), Math.Max(most, drifted));
            run.Drift = Math.Max(run.Drift, Math.Abs(r.ShearMs));
            run.Eddy = Math.Max(run.Eddy, r.Eddy);
            run.Rise = Math.Max(run.Rise, Math.Abs(r.Rise));
            run.Top = Math.Max(run.Top, r.Z0 + Math.Max(r.Rise, 0));
            run.Area = Math.Max(run.Area, r.A0);
            (run.LeastS2, run.MostS2) = (Math.Min(run.LeastS2, r.S0h2), Math.Max(run.MostS2, r.S0h2));
            run.Along2 = Math.Max(run.Along2, r.Along2);
            run.Age = Math.Max(run.Age, -r.Born);
        }
        (run.Drifted, run.DriftedHalf) = ((least + most) / 2, (most - least) / 2);
        return run;
    }

    /// <summary>Which runs a view may show at the frame's time: the air's <paramref name="frame"/> then, <paramref name="blownS"/>
    /// how long and <paramref name="since"/> s after the copy; <paramref name="lift"/> the screen metres north a metre up,
    /// <paramref name="texel"/> the field's finest, m. Marks what's to be sent when it shows something not on the GPU,
    /// or when far more is there than need be.</summary>
    public void Cull(in MapView v, in AirFrame frame, double blownS, double since, double lift, double texel)
    {
        var anchor = frame.ToWorld(Plan.Anchor);
        var wind = Earth.Forward(anchor, Plan.WindToDeg);
        var from = anchor - v.Eye;
        double eddies = 0;
        for (int i = 0; Plan.Eddies != null && i < SmokeEddies.Modes; i++)
            eddies += Math.Abs(Plan.Eddies.Amp[i]);
        since = Math.Max(since, 0);
        bool all = !SmokeFieldLook.Cull, missing = !sent;
        int near = 0;
        Shows = false;
        for (int i = 0; i < runCount; i++)
        {
            ref var r = ref runs[i];
            double shows = all ? 0 : Beyond(r, v, from + frame.ToWorld(r.Middle) + wind * r.Drifted, eddies, blownS, since, lift, texel);
            near += shows <= Pad ? r.Count : 0;
            if (shows > 0)
                continue;
            Shows = true;
            missing |= !r.Sent;
        }
        if (!Shows || !missing && Sent <= 2 * near + 512)
            return;
        // sent anew, with a margin round the screen
        (sent, dirty, Sent) = (true, true, 0);
        for (int i = 0; i < runCount; i++)
        {
            ref var r = ref runs[i];
            r.Sent = all || Beyond(r, v, from + frame.ToWorld(r.Middle) + wind * r.Drifted, eddies, blownS, since, lift, texel) <= Pad;
            Sent += r.Sent ? r.Count : 0;
        }
    }

    /// <summary>How far beyond the screen's edge the nearest any of a run's quads can come is, as a share of the half screen:
    /// 0 when one may touch it, infinite when none can be seen at all. <paramref name="at"/>: its middle from the eye.</summary>
    double Beyond(in Run r, in MapView v, Vec3d at, double eddies, double blownS, double since, double lift, double texel)
    {
        // the farthest a puff's quad reaches from its middle: smokefield.vert's, by the widest and the thickest puff the run may hold
        double rise = r.Rise * SmokeModel.BuoyantSpread;
        double most2 = r.MostS2 + SmokeModel.Taylor(r.Age + since, Plan.SigmaV, Plan.LagrangianH) + rise * rise;
        double wide = Math.Max(Math.Sqrt(most2 + r.Along2), texel), thin2 = Math.Max(r.LeastS2, texel * texel);
        double peak = r.Area / (2 * Math.PI * thin2);
        if (!(peak > SmokeFieldLook.EdgeTau))
            return double.PositiveInfinity;
        double reach = Math.Sqrt(2) * wide * Math.Max(Math.Sqrt(2 * Math.Log(peak / SmokeFieldLook.EdgeTau)), 1);
        double off = r.Radius + r.DriftedHalf + r.Eddy * eddies + r.Drift * blownS + 1;   // and a metre for the shader's floats
        double x = Vec3d.Dot(at, v.Right), y = Vec3d.Dot(at, v.Up), d = Math.Max(Vec3d.Dot(at, v.Forward) + off, 1);
        double side = off + reach, up = side + lift * Math.Max(r.Top, 0);   // lifted, it stands up the screen
        return Math.Max(Math.Max((Math.Abs(x) - side) / (d * v.TanHalfX), Math.Max((y - side) / (d * v.TanHalfY), (-y - up) / (d * v.TanHalfY))) - 1, 0);
    }

    /// <summary>Whether the copy's i-th puff is among those sent (for the tests).</summary>
    public bool IsSent(int puff)
    {
        for (int i = 0; i < runCount; i++)
            if (puff >= runs[i].From && puff < runs[i].From + runs[i].Count)
                return runs[i].Sent;
        return false;
    }

    /// <summary>What's marked, to the GPU (a copy pass, before any render pass).</summary>
    public void Send(SDL_GPUCommandBuffer* cmd)
    {
        if (!dirty)
            return;
        dirty = false;
        if (gathered.Length < Sent)
            gathered = new SmokeRecord[Math.Max(Sent, 2 * gathered.Length)];
        int n = 0;
        for (int i = 0; i < runCount; i++)
            if (runs[i].Sent)
            {
                Plan.Records.AsSpan(runs[i].From, runs[i].Count).CopyTo(gathered.AsSpan(n));
                n += runs[i].Count;
            }
        uint bytes = (uint)(n * SmokeRecord.SizeInBytes);
        if (buffer == null || buffer.Capacity < bytes)
        {
            buffer?.Dispose();
            buffer = new DynamicGpuBuffer(device, SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_GRAPHICS_STORAGE_READ, Math.Max(bytes * 3 / 2, 1u << 18));
        }
        buffer.Upload<SmokeRecord>(cmd, gathered.AsSpan(0, n));
    }

    public void Dispose() => buffer?.Dispose();
}
