using System.Numerics;

namespace Fleetwright.Map.Smoke;

/// <summary>The three layers of the smoke's pattern (docs/visuals/hits-and-fires.md V4, V5). The eddies drawn on the smoke are
/// fixed in it: each parcel's way since a layer began is worked out (closed form), and the pattern read from where it was then.
/// Left alone a layer would be drawn out to threads, so each fades in, is carried a while and fades out, and begins again
/// unseen, in a new place. Three, a third of a life apart, each's share sin² of its life: the shares' sum, the sum of their
/// squares (the pattern's strength) and that of their changes' squares (how fast it changes) are all the same at any time,
/// so nothing beats. Two could not be (V4 held still and changed by turns, all over the screen at once: it pulsed). Kept:
/// only when each began.</summary>
public sealed class SmokeLayers
{
    public const int Count = 3;

    /// <summary>A layer's life on the world's clock, s, and at least this long on the screen, s, when the clock runs fast
    /// [EST: long enough to be seen carried, short enough that nothing's drawn out].</summary>
    public static double LifeS = 36, LeastSeenS = 0.6;

    double u = double.NaN, lastWorld;
    readonly double[] world = new double[Count], sea = new double[Count];
    readonly int[] turn = new int[Count];

    /// <summary>How far through its life a layer is, 0-1.</summary>
    double Phase(int layer) => (u + (double)layer / Count) % 1;

    /// <summary>A layer's share; the shares' squares add to 1.</summary>
    public double Share(int layer)
    {
        double s = Math.Sin(Math.PI * Phase(layer));
        return s * s / Math.Sqrt(9.0 / 8);
    }

    public Vector4 Shares => new((float)Share(0), (float)Share(1), (float)Share(2), 0);

    /// <summary>When a layer began, on the world's clock and on the sea's, s.</summary>
    public double WorldBegan(int layer) => world[layer];
    public double SeaBegan(int layer) => sea[layer];

    /// <summary>A layer's own place on the pattern's plane, m: a new one each time it begins.</summary>
    public Vector2 Place(int layer) => new(turn[layer] * 787 % 8192 + layer * 3071, turn[layer] * 1361 % 8192);

    /// <summary>A frame at these clocks, s, <paramref name="speed"/> the world's.</summary>
    public void Update(double worldS, double seaS, double speed)
    {
        double dt = worldS - lastWorld;
        lastWorld = worldS;
        if (double.IsNaN(u) || dt < -600 || dt > 86400)
        {
            u = 0;   // begun as if it had always run
            for (int k = 0; k < Count; k++)
                (world[k], sea[k]) = (worldS - Phase(k) * LifeS, seaS - Phase(k) * LifeS);
            return;
        }
        if (dt <= 0)
            return;   // a pause, or the drawn clock a little back to the world: not begun again
        double was = u;
        u += Math.Min(dt / Math.Max(LifeS, LeastSeenS * speed), 0.25);
        for (int k = 0; k < Count; k++)
        {
            double off = (double)k / Count;
            if (Math.Floor(u + off) > Math.Floor(was + off))
                (world[k], sea[k], turn[k]) = (worldS, seaS, turn[k] + 1);
        }
        u -= Math.Floor(u);
    }
}
