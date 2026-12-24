using System.Numerics;

namespace Fleetwright.Map.Smoke;

/// <summary>The two layers of the smoke's pattern (docs/visuals/hits-and-fires.md V4). The eddies drawn on the smoke are fixed
/// in it: each parcel's way since a layer began is worked out (closed form), and the pattern read from where it was then. Left
/// alone a layer would be drawn out to threads, so there are two: each fades in, is carried a while and fades out, and
/// begins again unseen, in a new place, while the other is at its fullest. Kept: only when each began.</summary>
public sealed class SmokeLayers
{
    /// <summary>A layer's time on the world's clock, s, and at least this long on the screen, s, when the clock runs fast
    /// [EST: long enough to be seen carried, short enough that nothing's drawn out].</summary>
    public static double LifeS = 24, LeastSeenS = 1;

    double u = double.NaN, lastWorld;
    readonly double[] world = new double[2], sea = new double[2];
    readonly int[] turn = new int[2];

    /// <summary>The first layer's share, 0-1; the second has the rest.</summary>
    public double Share => Math.Pow(Math.Sin(Math.PI * u), 2);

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
        if (double.IsNaN(u) || dt < 0 || dt > 3600)
        {
            // begun as if it had always run: the second at its fullest, half a life old
            u = 0;
            (world[0], sea[0]) = (worldS, seaS);
            (world[1], sea[1]) = (worldS - LifeS / 2, seaS - LifeS / 2);
            return;
        }
        double was = u;
        u += Math.Min(dt / Math.Max(LifeS, LeastSeenS * speed), 0.25);
        if (was < 0.5 && u >= 0.5)
            Begin(1, worldS, seaS);
        if (u >= 1)
        {
            u -= 1;
            Begin(0, worldS, seaS);
        }
    }

    void Begin(int layer, double worldS, double seaS) => (world[layer], sea[layer], turn[layer]) = (worldS, seaS, turn[layer] + 1);
}
