using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace Fleetwright.Numerics;

// Four at a time, each lane the very bits the one-at-a-time function gives (MathsTests): the same sums in the same order. A lane
// that needs the odd cases sends all four the slow way.
public static partial class Maths
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static Vector256<double> Fma(Vector256<double> a, Vector256<double> b, Vector256<double> c) => Vector256.FusedMultiplyAdd(a, b, c);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static Vector256<double> Fma(Vector256<double> a, double b, Vector256<double> c) => Vector256.FusedMultiplyAdd(a, Vector256.Create(b), c);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static Vector256<double> Fma(Vector256<double> a, double b, double c) => Vector256.FusedMultiplyAdd(a, Vector256.Create(b), Vector256.Create(c));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static Vector256<double> Fma(Vector256<double> a, Vector256<double> b, double c) => Vector256.FusedMultiplyAdd(a, b, Vector256.Create(c));

    /// <summary><see cref="Exp(double)"/> of each.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<double> Exp(Vector256<double> x) =>
        Vector256.LessThanAll(Vector256.Abs(x), Vector256.Create(708.0)) ? ExpNear(x, Vector256<double>.Zero)
            : Vector256.Create(Exp(x.GetElement(0)), Exp(x.GetElement(1)), Exp(x.GetElement(2)), Exp(x.GetElement(3)));

    /// <summary>e^(x + more), every |x| under 708: <see cref="ExpParts"/> put together.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static Vector256<double> ExpNear(Vector256<double> x, Vector256<double> more)
    {
        var shift = Vector256.Create(Shift);
        Vector256<double> t = Fma(x, Per32Ln2, shift), n = t - shift;
        var k = t.AsInt64() - shift.AsInt64();
        var j = k & Vector256.Create(31L);
        Vector256<double> r = Fma(n, -Ln2Of32Lo, Fma(n, -Ln2Of32Hi, x)) + more, r2 = r * r;
        var p = Fma(r2, Fma(r2, Fma(r, 1.0 / 5040, 1.0 / 720), Fma(r, 1.0 / 120, 1.0 / 24)), Fma(r, 1.0 / 6, 0.5));
        int a = (int)j.GetElement(0) * 2, b = (int)j.GetElement(1) * 2, c = (int)j.GetElement(2) * 2, d = (int)j.GetElement(3) * 2;
        var of = ExpOf;
        var s = Vector256.Create(of[a], of[b], of[c], of[d]);
        var rest = s * (Fma(r2, p, r) + Vector256.Create(of[a + 1], of[b + 1], of[c + 1], of[d + 1]));
        var two = (((k - j) << 47) + Vector256.Create(1023L << 52)).AsDouble();   // 2^(k / 32), whole
        return (s + rest) * two;
    }

    /// <summary><see cref="LogParts"/> of each, positive, finite and normal.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static (Vector256<double> Hi, Vector256<double> Lo) LogParts(Vector256<double> x)
    {
        var bits = x.AsInt64();
        var from = bits - Vector256.Create(0x3FE6000000000000);
        // the exponent as a number: its whole part over 2⁵² by way of the bits (none under -1100)
        var up = Vector256.ShiftRightLogical(from + Vector256.Create(2048L << 52), 52) & Vector256.Create(0xFFFL);
        var k = (up | Vector256.Create(0x4330000000000000)).AsDouble() - Vector256.Create(4503599627370496.0 + 2048);
        var z = (bits - (from & Vector256.Create(unchecked((long)0xFFF0000000000000)))).AsDouble();
        var near = z * Vector256.Create(128.0) + Vector256.Create(0.5);
        int a = 3 * ((int)near.GetElement(0) - 88), b = 3 * ((int)near.GetElement(1) - 88), c = 3 * ((int)near.GetElement(2) - 88), d = 3 * ((int)near.GetElement(3) - 88);
        var of = LogOf;
        Vector256<double> r = Fma(z, Vector256.Create(of[a], of[b], of[c], of[d]), -1.0), r2 = r * r;
        var whole = Fma(k, Ln2Hi, Vector256.Create(of[a + 1], of[b + 1], of[c + 1], of[d + 1]));
        Vector256<double> sum = whole + r, rest = whole - sum + r;
        var minusHalf = Vector256.Create(-0.5);
        Vector256<double> half = minusHalf * r2, halfRest = Fma(minusHalf * r, r, -half);
        Vector256<double> hi = sum + half, rest2 = sum - hi + half;
        var p = Fma(r2, Fma(r2, Fma(r, -1.0 / 8, 1.0 / 7), Fma(r, -1.0 / 6, 1.0 / 5)), Fma(r, -1.0 / 4, 1.0 / 3));
        var lo = Fma(k, Ln2Lo, Vector256.Create(of[a + 2], of[b + 2], of[c + 2], of[d + 2])) + rest + halfRest + rest2 + r * r2 * p;
        var y = hi + lo;
        return (y, hi - y + lo);
    }

    /// <summary><see cref="Pow(double, double)"/> of each.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static Vector256<double> Pow(Vector256<double> x, Vector256<double> y)
    {
        var one = Vector256<double>.One;
        var odd = Vector256.LessThan(x, Vector256.Create(2.2250738585072014e-308)) | Vector256.GreaterThan(x, Vector256.Create(double.MaxValue)) | Vector256.Equals(x, one)
            | Vector256.Equals(y, one) | Vector256.Equals(y, Vector256.Create(2.0)) | Vector256.Equals(y, Vector256<double>.Zero) | ~Vector256.LessThan(Vector256.Abs(y), Vector256.Create(1e18))
            | ~Vector256.Equals(x, x);
        if (Vector256.EqualsAll(odd.AsInt64(), Vector256<long>.Zero))
        {
            var (h, l) = LogParts(x);
            var e = y * h;
            if (Vector256.LessThanAll(Vector256.Abs(e), Vector256.Create(708.0)))
                return ExpNear(e, Fma(y, h, -e) + y * l);
        }
        return Vector256.Create(Pow(x.GetElement(0), y.GetElement(0)), Pow(x.GetElement(1), y.GetElement(1)), Pow(x.GetElement(2), y.GetElement(2)), Pow(x.GetElement(3), y.GetElement(3)));
    }

    /// <summary>The natural logarithm of each (positive, finite and normal) in two pieces, for <see cref="PowOfLog"/>: a number
    /// raised to one power after another.</summary>
    public static (Vector256<double> Hi, Vector256<double> Lo) LogPair(Vector256<double> x) => LogParts(x);

    /// <summary><see cref="Pow(Vector256{double}, Vector256{double})"/> of the numbers whose logarithms these are; not for the powers 0, 1
    /// and 2, which it answers without one, nor of 1.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector256<double> PowOfLog(Vector256<double> hi, Vector256<double> lo, Vector256<double> y)
    {
        var e = y * hi;
        var more = Fma(y, hi, -e) + y * lo;
        return Vector256.LessThanAll(Vector256.Abs(e), Vector256.Create(708.0)) ? ExpNear(e, more)
            : Vector256.Create(PowOfLog(e.GetElement(0), more.GetElement(0)), PowOfLog(e.GetElement(1), more.GetElement(1)), PowOfLog(e.GetElement(2), more.GetElement(2)), PowOfLog(e.GetElement(3), more.GetElement(3)));
    }

    static double PowOfLog(double e, double more) => Exp(e, Math.Abs(e) < 746 ? more : 0);
}
