using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace Fleetwright.Sim.Core;

/// <summary>Four doubles at a time, the same bits on every PC (docs/battle/matchup-layout.md "Rules"): a width fixed in the
/// code, whatever the CPU has, and only operations that round alike everywhere. The runtime's own vector functions
/// (Vector256.Sin and the like) use the estimating multiply-add, which doesn't; these use the exact one.</summary>
public static class Wide
{
    /// <summary>a·b + c, rounded once.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<double> MulAdd(Vector256<double> a, Vector256<double> b, Vector256<double> c) => Vector256.FusedMultiplyAdd(a, b, c);

    /// <summary>The four added, in this order everywhere.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Sum(Vector256<double> v)
    {
        var two = v.GetLower() + v.GetUpper();
        return two.GetElement(0) + two.GetElement(1);
    }

    // x·2/π to the nearest whole number by adding 1.5·2⁵², its low bits then the number's; π/2 in two pieces, a hundred bits of
    // it, each multiple taken off with one rounding
    const double Nearest = 6755399441055744.0, TwoOverPi = 0.63661977236758134308;
    const double PiHalf1 = 1.57079632679489655800e+00, PiHalf2 = 6.12323399573676603587e-17;

    /// <summary>The sine and cosine, within a couple of units in the last place for arguments up to some thousands (the
    /// quarter turns taken off, then fdlibm's polynomials on what's left, ±π/4).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static (Vector256<double> Sin, Vector256<double> Cos) SinCos(Vector256<double> x)
    {
        var near = Vector256.Create(Nearest);
        var t = MulAdd(x, Vector256.Create(TwoOverPi), near);
        var turns = t - near;
        var quarter = t.AsInt64();
        var r = MulAdd(turns, Vector256.Create(-PiHalf1), x);
        r = MulAdd(turns, Vector256.Create(-PiHalf2), r);
        var z = r * r;
        var ps = MulAdd(Vector256.Create(1.58969099521155010221e-10), z, Vector256.Create(-2.50507602534068634195e-08));
        ps = MulAdd(ps, z, Vector256.Create(2.75573137070700676789e-06));
        ps = MulAdd(ps, z, Vector256.Create(-1.98412698298579493134e-04));
        ps = MulAdd(ps, z, Vector256.Create(8.33333333332248946124e-03));
        ps = MulAdd(ps, z, Vector256.Create(-1.66666666666666324348e-01));
        var s = MulAdd(z * r, ps, r);
        var pc = MulAdd(Vector256.Create(-1.13596475577881948265e-11), z, Vector256.Create(2.08757232129817482790e-09));
        pc = MulAdd(pc, z, Vector256.Create(-2.75573143513906633035e-07));
        pc = MulAdd(pc, z, Vector256.Create(2.48015872894767294178e-05));
        pc = MulAdd(pc, z, Vector256.Create(-1.38888888888741095749e-03));
        pc = MulAdd(pc, z, Vector256.Create(4.16666666666666019037e-02));
        var c = MulAdd(z * z, pc, MulAdd(z, Vector256.Create(-0.5), Vector256<double>.One));
        // an odd quarter swaps them; the sine is under in the third and fourth, the cosine in the second and third
        var one = Vector256<long>.One;
        var odd = Vector256.Equals(quarter & one, one).AsDouble();
        var sin = Vector256.ConditionalSelect(odd, c, s);
        var cos = Vector256.ConditionalSelect(odd, s, c);
        var two = Vector256.Create(2L);
        return (sin ^ ((quarter & two) << 62).AsDouble(), cos ^ ((quarter + one & two) << 62).AsDouble());
    }

    /// <summary>sin a / a for a ≥ 0 (its series near 0), its sine given.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<double> Sinc(Vector256<double> a, Vector256<double> sin)
    {
        var small = Vector256.LessThan(a, Vector256.Create(1e-3));
        return Vector256.ConditionalSelect(small, MulAdd(a * a, Vector256.Create(-1 / 6.0), Vector256<double>.One), sin / Vector256.ConditionalSelect(small, Vector256<double>.One, a));
    }
}
