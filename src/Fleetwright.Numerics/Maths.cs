using System.Runtime.CompilerServices;

namespace Fleetwright.Numerics;

/// <summary>Sines, exponentials, logarithms and their kin with the same bits on every PC (docs/battle/maths.md): a replay and
/// a ship built from a design come out alike wherever they're made. <see cref="Math"/>'s own ask Windows' library, which
/// picks its code by the processor and may change with Windows. These use only what IEEE 754 rounds one way (sums,
/// products, quotients, roots and the fused multiply-add, exact in hardware or in software) in an order the compiler
/// keeps. Within about one unit in the last place, a tangent and the hyperbolics two. Odd arguments answer as
/// <see cref="Math"/>'s do. A test keeps the library's out of the sim and the ship generator.</summary>
public static partial class Maths
{
    const double Shift = 6755399441055744.0;   // 1.5·2⁵²: added, a number's low bits are the nearest whole number's
    const double TwoOverPi = 0.63661977236758134308;
    const double FarTurn = 1e9;   // past it a turn's whole number runs out of the low bits

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static double Fma(double a, double b, double c) => Math.FusedMultiplyAdd(a, b, c);

    /// <summary>2ⁿ for a normal exponent.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static double Two(int n) => BitConverter.Int64BitsToDouble((long)(n + 1023) << 52);

    // ---- sines ----

    /// <summary>What's left of an angle in ±π/4 after its nearest quarter turns, and how many those were.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static (double R, long Quarter) Turn(double x)
    {
        if (!(Math.Abs(x) < FarTurn))
            x = Math.IEEERemainder(x, 2 * PiHi);   // exact, though by a double's 2π (infinite: NaN)
        double t = Fma(x, TwoOverPi, Shift), n = t - Shift;
        return (Fma(n, -HalfPiLo, Fma(n, -HalfPiHi, x)), BitConverter.DoubleToInt64Bits(t));
    }

    // fdlibm's polynomials on ±π/4, as Sim.Core's Wide.SinCos sums them: a sine is the same alone or four at a time
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static double SinPart(double r, double z)
    {
        double p = Fma(1.58969099521155010221e-10, z, -2.50507602534068634195e-08);
        p = Fma(p, z, 2.75573137070700676789e-06);
        p = Fma(p, z, -1.98412698298579493134e-04);
        p = Fma(p, z, 8.33333333332248946124e-03);
        p = Fma(p, z, -1.66666666666666324348e-01);
        return Fma(z * r, p, r);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static double CosPart(double z)
    {
        double p = Fma(-1.13596475577881948265e-11, z, 2.08757232129817482790e-09);
        p = Fma(p, z, -2.75573143513906633035e-07);
        p = Fma(p, z, 2.48015872894767294178e-05);
        p = Fma(p, z, -1.38888888888741095749e-03);
        p = Fma(p, z, 4.16666666666666019037e-02);
        return Fma(z * z, p, Fma(z, -0.5, 1));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static double Sign(double v, long quarter) => BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(v) ^ (quarter & 2) << 62);

    public static double Sin(double x)
    {
        var (r, q) = Turn(x);
        double z = r * r, s = SinPart(r, z), c = CosPart(z);
        return Sign((q & 1) != 0 ? c : s, q);
    }

    public static double Cos(double x)
    {
        var (r, q) = Turn(x);
        double z = r * r, s = SinPart(r, z), c = CosPart(z);
        return Sign((q & 1) != 0 ? s : c, q + 1);
    }

    public static (double Sin, double Cos) SinCos(double x)
    {
        var (r, q) = Turn(x);
        double z = r * r, s = SinPart(r, z), c = CosPart(z);
        return (q & 1) != 0 ? (Sign(c, q), Sign(s, q + 1)) : (Sign(s, q), Sign(c, q + 1));
    }

    public static double Tan(double x)
    {
        var (s, c) = SinCos(x);
        return s / c;
    }

    // ---- arcs ----

    /// <summary>The arctangent of y / x in its quadrant: the smaller over the larger, the sixteenth it's nearest to looked up
    /// and the rest a short series.</summary>
    public static double Atan2(double y, double x)
    {
        double ay = Math.Abs(y), ax = Math.Abs(x);
        if (!(ay <= double.MaxValue && ax <= double.MaxValue) || ay + ax == 0)
            return Atan2Odd(y, x, ay, ax);
        bool steep = ay > ax;
        double num = steep ? ax : ay, den = steep ? ay : ax;
        int i = (int)(num / den * 16 + 0.5);
        double at = i * 0.0625, u = Fma(-at, den, num) / Fma(at, num, den), z = u * u;
        // atan u, |u| ≤ 1/32
        double p = Fma(Fma(Fma(-1.0 / 11, z, 1.0 / 9), z, -1.0 / 7), z * z, Fma(1.0 / 5, z, -1.0 / 3));
        double hi = AtanOf[2 * i], lo = Fma(z * u, p, AtanOf[2 * i + 1]);
        // the arc from the axis it's nearest to: 0, π/2 or π, on or back
        bool left = x < 0 || x == 0 && double.IsNegative(x);
        double axis = steep ? HalfPiHi : left ? PiHi : 0, more = steep ? HalfPiLo : left ? PiLo : 0;
        if (steep != left)
            (hi, lo, u) = (-hi, -lo, -u);
        double sum = axis + hi, rest = axis - sum + hi;
        return Math.CopySign(sum + (u + (lo + (rest + more))), y);
    }

    static double Atan2Odd(double y, double x, double ay, double ax)
    {
        if (double.IsNaN(x) || double.IsNaN(y))
            return double.NaN;
        bool left = double.IsNegative(x);
        double a = ay == 0 ? left ? PiHi : 0
            : double.IsInfinity(ay) ? double.IsInfinity(ax) ? left ? 3 * (PiHi / 4) : PiHi / 4 : HalfPiHi
            : left ? PiHi : 0;
        return Math.CopySign(a, y);
    }

    public static double Atan(double x) => Atan2(x, 1);

    public static double Asin(double x) => Atan2(x, Math.Sqrt((1 - x) * (1 + x)));

    public static double Acos(double x) => Atan2(Math.Sqrt((1 - x) * (1 + x)), x);

    // ---- exponentials ----

    /// <summary>e^(x + more) as a double s near it times 2^e, and what s leaves out: a 32nd of a doubling looked up, the rest a
    /// short series.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static (double S, double Over, int E) ExpParts(double x, double more)
    {
        double t = Fma(x, Per32Ln2, Shift), n = t - Shift;
        int k = (int)BitConverter.DoubleToInt64Bits(t), j = k & 31;
        double r = Fma(n, -Ln2Of32Lo, Fma(n, -Ln2Of32Hi, x)) + more, r2 = r * r;
        double p = Fma(r2, Fma(r2, Fma(r, 1.0 / 5040, 1.0 / 720), Fma(r, 1.0 / 120, 1.0 / 24)), Fma(r, 1.0 / 6, 0.5));
        double s = ExpOf[2 * j];
        return (s, s * (Fma(r2, p, r) + ExpOf[2 * j + 1]), k >> 5);
    }

    static double Exp(double x, double more)
    {
        if (!(Math.Abs(x) < 708))
        {
            if (double.IsNaN(x))
                return x;
            if (x > 709.79)
                return double.PositiveInfinity;
            if (x < -745.2)
                return 0;
            var (fs, frest, fe) = ExpParts(x, more);
            return (fs + frest) * Two(fe / 2) * Two(fe - fe / 2);   // past the normal exponents: in two steps
        }
        var (s, rest, e) = ExpParts(x, more);
        return (s + rest) * Two(e);
    }

    public static double Exp(double x) => Exp(x, 0);

    /// <summary>eˣ - 1, exact near 0 too.</summary>
    public static double ExpM1(double x)
    {
        if (!(Math.Abs(x) < 36))
            return x < 0 ? -1 : Exp(x, 0) - 1;
        if (Math.Abs(x) < 1e-17)
            return x;
        var (s, rest, e) = ExpParts(x, 0);
        double two = Two(e);
        return s * two - 1 + rest * two;
    }

    public static double Sinh(double x)
    {
        double a = Math.Abs(x), t = ExpM1(a);
        return Math.CopySign(a > 36 ? 0.5 * t : 0.5 * (t + t / (t + 1)), x);
    }

    public static double Cosh(double x)
    {
        double e = Exp(Math.Abs(x), 0);
        return 0.5 * e + 0.5 / e;
    }

    public static double Tanh(double x)
    {
        double a = Math.Abs(x);
        if (a > 20)
            return Math.CopySign(1, x);
        double t = ExpM1(2 * a);
        return Math.CopySign(t / (t + 2), x);
    }

    // ---- logarithms ----

    /// <summary>The natural logarithm of a positive, finite x, a double and what it leaves out: x is 2ᵏ times a number in
    /// 0.6875-1.375, that one near a 128th whose logarithm is looked up, the rest a series.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static (double Hi, double Lo) LogParts(double x)
    {
        long bits = BitConverter.DoubleToInt64Bits(x), from = bits - 0x3FE6000000000000;
        int k = (int)(from >> 52);
        double z = BitConverter.Int64BitsToDouble(bits - (from & unchecked((long)0xFFF0000000000000)));
        int i = 3 * ((int)(z * 128 + 0.5) - 88);
        double r = Fma(z, LogOf[i], -1), r2 = r * r;
        double whole = Fma(k, Ln2Hi, LogOf[i + 1]);   // exact: both to 42 places
        double sum = whole + r, rest = whole - sum + r;
        // -r²/2 with what its double leaves out, then the rest of the series
        double half = -0.5 * r2, halfRest = Fma(-0.5 * r, r, -half);
        double hi = sum + half, rest2 = sum - hi + half;
        double p = Fma(r2, Fma(r2, Fma(r, -1.0 / 8, 1.0 / 7), Fma(r, -1.0 / 6, 1.0 / 5)), Fma(r, -1.0 / 4, 1.0 / 3));
        double lo = Fma(k, Ln2Lo, LogOf[i + 2]) + rest + halfRest + rest2 + r * r2 * p;
        double y = hi + lo;
        return (y, hi - y + lo);
    }

    /// <summary>What a logarithm answers for a number that isn't positive, finite and normal; false for one scaled up by 2⁵⁴
    /// to be.</summary>
    static bool LogOdd(ref double x, out double answer)
    {
        answer = x == 0 ? double.NegativeInfinity : x > 0 ? x : double.NaN;
        if (!(x > 0) || double.IsInfinity(x))
            return true;
        x *= 18014398509481984.0;
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static bool Plain(double x) => x >= 2.2250738585072014e-308 && x <= double.MaxValue;

    public static double Log(double x)
    {
        if (Plain(x))
        {
            // as LogParts, one double enough
            long bits = BitConverter.DoubleToInt64Bits(x), from = bits - 0x3FE6000000000000;
            int k = (int)(from >> 52);
            double z = BitConverter.Int64BitsToDouble(bits - (from & unchecked((long)0xFFF0000000000000)));
            int i = 3 * ((int)(z * 128 + 0.5) - 88);
            double r = Fma(z, LogOf[i], -1), r2 = r * r;
            double whole = Fma(k, Ln2Hi, LogOf[i + 1]), sum = whole + r;
            double p = Fma(r2, Fma(r2, Fma(r, -1.0 / 8, 1.0 / 7), Fma(r, -1.0 / 6, 1.0 / 5)), Fma(r, -1.0 / 4, 1.0 / 3));
            return sum + Fma(r2, Fma(r, p, -0.5), whole - sum + r + Fma(k, Ln2Lo, LogOf[i + 2]));
        }
        return LogOdd(ref x, out double odd) ? odd : LogParts(x).Hi - 54 * (Ln2Hi + Ln2Lo);
    }

    /// <summary>log(1 + x), exact near 0 too: what 1 + x rounds off is put back.</summary>
    public static double LogP1(double x)
    {
        double u = 1 + x;
        return u == 1 || !(u <= double.MaxValue) ? x : Log(u) + (x - (u - 1)) / u;
    }

    public static double Asinh(double x)
    {
        double a = Math.Abs(x);
        return !(a < 1e150) ? Math.CopySign(Log(a) + Ln2Hi, x) : Math.CopySign(LogP1(a + a * a / (1 + Math.Sqrt(1 + a * a))), x);
    }

    /// <summary>A logarithm to another base, its powers exact: by one over the base's own logarithm, in two pieces.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static double LogBy(double x, double hi, double lo)
    {
        double down = 0;
        if (!Plain(x))
        {
            if (LogOdd(ref x, out double odd))
                return odd;
            down = 54 * (Ln2Hi + Ln2Lo) * hi;
        }
        var (h, l) = LogParts(x);
        double y = h * hi;
        return y + (Fma(h, hi, -y) + Fma(h, lo, l * hi)) - down;
    }

    public static double Log10(double x) => LogBy(x, LogTenHi, LogTenLo);

    public static double Log2(double x) => LogBy(x, LogTwoHi, LogTwoLo);

    // ---- powers ----

    /// <summary>x to the y: e^(y·log x), the logarithm carried in two doubles.</summary>
    public static double Pow(double x, double y)
    {
        if (y == 2)
            return x * x;
        if (y == 1)
            return x;
        if (y == 0 || x == 1)
            return 1;
        if (!Plain(x) || !(Math.Abs(y) < 1e18))
            return PowOdd(x, y);
        var (h, l) = LogParts(x);
        double e = y * h;
        return Exp(e, Math.Abs(e) < 746 ? Fma(y, h, -e) + y * l : 0);
    }

    static double PowOdd(double x, double y)
    {
        if (double.IsNaN(x) || double.IsNaN(y))
            return double.NaN;
        double a = Math.Abs(x);
        bool whole = y == Math.Floor(y), odd = whole && Math.Abs(y) < 9007199254740992.0 && ((long)y & 1) != 0;
        double p;
        if (double.IsInfinity(y))
            p = a == 1 ? 1 : a > 1 == y > 0 ? double.PositiveInfinity : 0;
        else if (a == 0 || double.IsInfinity(a))
            p = a == 0 == y > 0 ? 0 : double.PositiveInfinity;
        else if (x < 0 && !whole)
            return double.NaN;
        else if (a < 2.2250738585072014e-308)
            p = Exp(y * (LogParts(a * 18014398509481984.0).Hi - 54 * (Ln2Hi + Ln2Lo)), 0);
        else if (Math.Abs(y) < 1e18)
            p = Pow(a, y);
        else
            p = a == 1 ? 1 : a > 1 == y > 0 ? double.PositiveInfinity : 0;
        return odd && double.IsNegative(x) ? -p : p;
    }

    /// <summary>The cube root (FreeBSD's: a guess from the exponent, a polynomial to 23 bits, one step of Newton's).</summary>
    public static double Cbrt(double x)
    {
        double a = Math.Abs(x);
        if (!Plain(a))
            return a == 0 || !(a <= double.MaxValue) ? x : Cbrt(x * 18014398509481984.0) / 262144;
        double t = BitConverter.Int64BitsToDouble((long)((uint)(BitConverter.DoubleToInt64Bits(a) >> 32) / 3 + 715094163) << 32);
        double r = t * t * (t / a);
        t *= Fma(r * r * r, Fma(r, 0.145996192886612446982, -0.758397934778766047437), Fma(r, Fma(r, 1.621429720105354466140, -1.88497979543377169875), 1.87595182427177009643));
        t = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(t) + 0x80000000 & unchecked((long)0xFFFFFFFFC0000000));   // to 23 bits: its square is exact
        r = a / (t * t);
        return Math.CopySign(Fma(t, (r - t) / (t + t + r), t), x);
    }
}
