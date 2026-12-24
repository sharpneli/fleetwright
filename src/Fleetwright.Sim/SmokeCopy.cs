using System.Runtime.InteropServices;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;

namespace Fleetwright.Sim;

/// <summary>A puff as the drawing reads it (docs/battle/smoke.md Z5; smokefield.glsl, std430: six vec4s): its place on
/// the sea in the air's frame at the copy (but for its own drift) as an offset from the copy's anchor, m, and its
/// birth, s before the copy (negative); its
/// height at birth, the rise and its time, its extinction area at birth; its spreads at birth, m², and the turbulence
/// up that spreads it (σ_w, m/s, and its Lagrangian time, s); its decay time (0 none), its tint, whether it's drawn
/// (the drawing rule, decision 3: 0, or 1 and how long it had drifted by the copy, s), and its drift along the wind against the
/// air's frame, m/s; its stretch's axis
/// in the air's frame and the stretch, m² (Z5b); where it samples the large eddies (from the anchor, in the air's frame)
/// and its share of them (Z5c: its place above leaves their offset out, the drawing adds it at its own time).</summary>
[StructLayout(LayoutKind.Sequential)]
public struct SmokeRecord
{
    public float X, Y, Z, Born;
    public float Z0, Rise, RiseS, A0;
    public float S0h2, S0z2, SigmaW, LagrangianW;
    public float LifeS, Tint, Shown, ShearMs;
    public float AxisX, AxisY, AxisZ, Along2;
    public float KeyX, KeyY, KeyZ, Eddy;
    public const int SizeInBytes = 96;
}

/// <summary>The smoke field copied for the drawing (docs/battle/smoke.md Z5), handed from the sim's thread to the
/// render thread through a triple buffer every <see cref="SimSettings.SmokeCopyMs"/> of real time (the drawing's, never
/// world state). A puff's state is closed form in its age and the air's frame is a rotation carried on at a steady rate,
/// so the drawing works each one out at its own frame's time: a copy a quarter of a second old draws exactly, only a
/// puff laid since showing late.</summary>
public sealed class SmokeCopy
{
    /// <summary>Counts up with each copy made (the renderer uploads when it changes).</summary>
    public int Version;
    /// <summary>The puffs copied (<see cref="Records"/>' first so many).</summary>
    public int Count;
    /// <summary>The world time the records' births are counted from, ms.</summary>
    public long CopiedMs;
    /// <summary>The air's frame as of <see cref="FrameMs"/>, carried on by <see cref="DriftMs"/> toward
    /// <see cref="WindToDeg"/> at <see cref="FrameAt"/> (<see cref="AirFrame.Advance"/>).</summary>
    public AirFrame Frame;
    public long FrameMs;
    public Vec3d FrameAt;
    public double WindToDeg, DriftMs;
    /// <summary>Where the air goes from <see cref="FrameMs"/> on: the frame as the sim's coming ticks will have it, and the wind
    /// that carries it to each (the wind's gusts and wander are closed form in time, so they're known). Without them the
    /// drawing carried the air on by the wind as it was at the copy, and each new copy moved all the smoke by the gusts'
    /// difference: 9 m at 60x, 50 at 240x, left standing when the clock was slowed.</summary>
    public struct Step
    {
        public long Ms;
        public AirFrame Frame;
        public double WindToDeg, DriftMs;
        /// <summary>How long the wind has blown east and north by then since the copy's frame, s: what a puff's own drift along
        /// it adds up to, a metre a second.</summary>
        public double BlownE, BlownN;
    }
    public Step[] Ahead = new Step[MostSteps];
    public int AheadCount;
    public const int MostSteps = 512;
    /// <summary>The records' origin in the air's frame (Earth-centred, at the sea), m.</summary>
    public Vec3d Anchor;
    /// <summary>The turbulence across: σ_v, m/s, and its Lagrangian time, s.</summary>
    public double SigmaV, LagrangianH;
    /// <summary>The large eddies (Z5c; fixed once drawn), or none.</summary>
    public SmokeEddies? Eddies;
    /// <summary>The least and the greatest σ_h² of the puffs at the copy's time, m² (the drawing's levels in use; a puff
    /// only grows, the greatest by at most 2 σ_v² T_L a second after).</summary>
    public double MinH2, MaxH2;
    public SmokeRecord[] Records = new SmokeRecord[1024];

    /// <summary>The air's frame at a world time, ms: along the way ahead, exactly as the sim's ticks will have it (past its
    /// end by its last wind); back from the copy by the copy's.</summary>
    public AirFrame FrameAtMs(long ms) => FrameAtMs(ms, out _, out _);

    /// <summary>The same, and the wind's way then, degrees toward (turned evenly from tick to tick), and how long it has blown
    /// east and north since the copy, s.</summary>
    public AirFrame FrameAtMs(long ms, out double windToDeg, out (double E, double N) blown)
    {
        var (f, from, way, drift) = (Frame, FrameMs, WindToDeg, DriftMs);
        windToDeg = WindToDeg;
        var (e, n) = (0.0, 0.0);
        if (ms > FrameMs)
            for (int i = 0; i < AheadCount; i++)
            {
                ref readonly var a = ref Ahead[i];
                (way, drift) = (a.WindToDeg, a.DriftMs);   // a tick's wind carries the air to it from the one before
                if (a.Ms >= ms)
                {
                    windToDeg += Math.IEEERemainder(way - windToDeg, 360) * (ms - from) / (a.Ms - from);
                    break;
                }
                (f, from, windToDeg, e, n) = (a.Frame, a.Ms, way, a.BlownE, a.BlownN);
            }
        double rest = (ms - from) / 1000.0, r = way * Math.PI / 180;
        f.Advance(FrameAt, way, drift, rest);
        // counted from the copy, not from its frame's tick a little before
        double lag = (CopiedMs - FrameMs) / 1000.0, r0 = WindToDeg * Math.PI / 180;
        blown = (e + Maths.Sin(r) * rest - Maths.Sin(r0) * lag, n + Maths.Cos(r) * rest - Maths.Cos(r0) * lag);
        return f;
    }

    /// <summary>All of <paramref name="c"/> but its records: what a copy already on the GPU still needs to be drawn at a
    /// later time.</summary>
    public void TakeAllButRecords(SmokeCopy c)
    {
        (Version, Count, CopiedMs, Frame, FrameMs, FrameAt) = (c.Version, c.Count, c.CopiedMs, c.Frame, c.FrameMs, c.FrameAt);
        (WindToDeg, DriftMs, Anchor, SigmaV, LagrangianH, Eddies) = (c.WindToDeg, c.DriftMs, c.Anchor, c.SigmaV, c.LagrangianH, c.Eddies);
        (MinH2, MaxH2, AheadCount) = (c.MinH2, c.MaxH2, c.AheadCount);
        Array.Copy(c.Ahead, Ahead, AheadCount);
    }

    public void Ensure(int n)
    {
        if (Records.Length < n)
            Array.Resize(ref Records, Math.Max(n, Records.Length * 2));
    }
}
