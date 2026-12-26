using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Intrinsics;
using Fleetwright.Sim.Core;
using Xunit.Abstractions;

namespace Fleetwright.Sim.Tests;

/// <summary>The maths with the same bits on every PC (docs/battle/maths.md).</summary>
public class MathsTests(ITestOutputHelper output)
{
    static readonly (string Name, Func<double, double> Ours, Func<double, double> Librarys, double Lo, double Hi, bool ByLog)[] Functions =
    [
        ("sin", Maths.Sin, Math.Sin, -4000, 4000, false), ("cos", Maths.Cos, Math.Cos, -4000, 4000, false), ("tan", Maths.Tan, Math.Tan, -10, 10, false),
        ("asin", Maths.Asin, Math.Asin, -1, 1, false), ("acos", Maths.Acos, Math.Acos, -1, 1, false), ("atan", Maths.Atan, Math.Atan, -50, 50, false),
        ("atan2", x => Maths.Atan2(x, 0.37 * (x * x - 3)), x => Math.Atan2(x, 0.37 * (x * x - 3)), -9, 9, false),
        ("exp", Maths.Exp, Math.Exp, -700, 700, false), ("log", Maths.Log, Math.Log, 1e-300, 1e300, true), ("log near 1", Maths.Log, Math.Log, 0.9, 1.1, false),
        ("log10", Maths.Log10, Math.Log10, 1e-300, 1e300, true), ("log2", Maths.Log2, Math.Log2, 1e-300, 1e300, true), ("cbrt", Maths.Cbrt, Math.Cbrt, 1e-300, 1e300, true),
        ("pow", x => Maths.Pow(x, 0.7), x => Math.Pow(x, 0.7), 1e-300, 1e300, true), ("pow of", x => Maths.Pow(1.7, x), x => Math.Pow(1.7, x), -900, 900, false),
        ("sinh", Maths.Sinh, Math.Sinh, -50, 50, false), ("cosh", Maths.Cosh, Math.Cosh, -50, 50, false), ("tanh", Maths.Tanh, Math.Tanh, -25, 25, false), ("asinh", Maths.Asinh, Math.Asinh, -50, 50, false),
    ];

    static IEnumerable<double> Arguments(double lo, double hi, bool byLog, int n)
    {
        ulong state = 7;   // (no library's random: these arguments are part of the pinned bits)
        double from = byLog ? Maths.Log(lo) : lo, to = byLog ? Maths.Log(hi) : hi;
        for (int i = 0; i < n; i++)
        {
            state = state * 6364136223846793005 + 1442695040888963407;
            double x = from + (state >> 11) * (1.0 / (1L << 53)) * (to - from);
            yield return byLog ? Maths.Exp(x) : x;
        }
    }

    [Fact]
    public void As_the_librarys_to_the_last_places()
    {
        foreach (var (name, ours, librarys, lo, hi, byLog) in Functions)
        {
            double most = 0;
            foreach (double x in Arguments(lo, hi, byLog, 50_000))
            {
                double a = ours(x), b = librarys(x);
                most = Math.Max(most, Math.Abs(a - b) / (Math.BitIncrement(Math.Abs(b)) - Math.Abs(b)));
            }
            output.WriteLine($"{name}: within {most:F0} units in the last place");
            Assert.True(most <= 4, $"{name}: {most:F0} units in the last place");
        }
    }

    [Fact]
    public void Four_at_a_time_are_the_bits_of_one()
    {
        double[] odd = [0, -0.0, 1, -1, 2, -2, 0.5, 1e-310, 1e300, 1e-300, 709, -709, 720, -746, 1 - 1e-16, 1 + 3e-16, double.NaN, double.PositiveInfinity, double.NegativeInfinity];
        double[] xs = [.. Arguments(-720, 720, false, 4000), .. Arguments(1e-300, 1e300, true, 4000), .. Arguments(0.5, 1.5, false, 4000), .. odd, 3];
        double[] ys = [.. Arguments(-40, 40, false, 3000), .. Arguments(1e-3, 3, false, 3000), .. odd, 0.7];
        static void Same(string what, double x, double y, double wide, double one) =>
            Assert.True(BitConverter.DoubleToInt64Bits(wide) == BitConverter.DoubleToInt64Bits(one) || double.IsNaN(wide) && double.IsNaN(one), $"{what}({x:R}, {y:R}): {wide:R}, alone {one:R}");
        for (int i = 0; i + 4 <= xs.Length; i += 4)
        {
            var x = Vector256.Create(xs, i);
            var e = Maths.Exp(x);
            for (int l = 0; l < 4; l++)
                Same("exp", xs[i + l], 0, e.GetElement(l), Maths.Exp(xs[i + l]));
            for (int k = 0; k < 6; k++)
            {
                int j = (i * 7 + k * 1009) % (ys.Length - 3);
                var p = Maths.Pow(x, Vector256.Create(ys, j));
                for (int l = 0; l < 4; l++)
                    Same("pow", xs[i + l], ys[j + l], p.GetElement(l), Maths.Pow(xs[i + l], ys[j + l]));
            }
        }
        // a logarithm kept, and raised to one power after another
        double[] shares = [.. Arguments(1e-9, 0.999999, false, 4000)];
        for (int i = 0; i + 4 <= shares.Length; i += 4)
        {
            var (hi, lo) = Maths.LogPair(Vector256.Create(shares, i));
            foreach (double y in (double[])[0.05, 0.3331, 0.9, 3.7, 60, 2000])
            {
                var p = Maths.PowOfLog(hi, lo, Vector256.Create(y));
                for (int l = 0; l < 4; l++)
                    Same("pow of a log", shares[i + l], y, p.GetElement(l), Maths.Pow(shares[i + l], y));
            }
        }
    }

    [Fact]
    public void Odd_arguments_answer_as_the_librarys()
    {
        double[] odd = [0, -0.0, 1, -1, 2, -2, 3, -3, 0.5, -0.5, 1e-310, 1e300, -1e300, 720, -746, double.NaN, double.PositiveInfinity, double.NegativeInfinity];
        static void Same(string what, double ours, double librarys) =>
            Assert.True(ours.Equals(librarys) || Math.Abs(ours - librarys) <= 1e-13 * Math.Abs(librarys), $"{what}: {ours:R}, the library {librarys:R}");
        foreach (double x in odd)
        {
            foreach (var (name, ours, librarys, _, _, _) in Functions)
                if (Math.Abs(x) < 1e9 || !double.IsFinite(x) || name is not ("sin" or "cos" or "tan"))   // (a turn that far out is anyone's guess)
                    Same($"{name}({x})", ours(x), librarys(x));
            foreach (double y in odd)
            {
                Same($"pow({x}, {y})", Maths.Pow(x, y), Math.Pow(x, y));
                Same($"atan2({x}, {y})", Maths.Atan2(x, y), Math.Atan2(x, y));
            }
        }
        for (int i = 1; i < 300; i++)
            Assert.Equal((i, i, i, (double)i * i * i), (Maths.Log10(double.Parse("1e" + i)), Maths.Log2(Math.ScaleB(1, i)), Maths.Cbrt((double)i * i * i), Maths.Pow(i, 3)));
    }

    /// <summary>A sine alone is the one the four-wide sums get.</summary>
    [Fact]
    public void A_sine_is_the_same_alone_or_four_at_a_time()
    {
        foreach (double x in Arguments(-4000, 4000, false, 50_000))
        {
            var (s, c) = Wide.SinCos(Vector256.Create(x));
            Assert.Equal((s[2], c[2]), (Maths.Sin(x), Maths.Cos(x)));
            Assert.Equal((s[2], c[2]), Maths.SinCos(x));
        }
    }

    /// <summary>Every bit of a million answers, pinned: a PC, a runtime or a Windows that answers otherwise fails here.</summary>
    [Fact]
    public void The_same_bits_everywhere()
    {
        var h = new StateHash();
        foreach (var (_, ours, _, lo, hi, byLog) in Functions)
            foreach (double x in Arguments(lo, hi, byLog, 60_000))
                h.Add(ours(x));
        output.WriteLine($"{h.Value:x16}");
        Assert.Equal(0x05427073587def10UL, h.Value);
    }

    /// <summary>The sim and the ship generator ask no maths of Windows' library: their code names none of the functions whose
    /// bits it decides (<see cref="Math"/>, MathF, double's and float's own).</summary>
    [Fact]
    public void Nothing_in_the_sim_asks_the_library()
    {
        string[] theirs = ["Sin", "Cos", "SinCos", "Tan", "Asin", "Acos", "Atan", "Atan2", "Sinh", "Cosh", "Tanh", "Asinh", "Acosh", "Atanh", "Exp", "Exp2", "Exp10", "ExpM1",
            "Log", "Log2", "Log10", "LogP1", "Pow", "Cbrt", "RootN", "SinPi", "CosPi", "TanPi", "SinCosPi", "AsinPi", "AcosPi", "AtanPi", "Atan2Pi"];
        var found = new List<string>();
        foreach (var file in Directory.GetFiles(AppContext.BaseDirectory, "Fleetwright.*.dll"))
        {
            string name = Path.GetFileNameWithoutExtension(file);
            if (!(name == "Fleetwright.Sim" || name.StartsWith("Fleetwright.Sim.") || name is "Fleetwright.Shipgen" or "Fleetwright.Numerics") || name.EndsWith("Tests"))
                continue;
            using var pe = new PEReader(File.OpenRead(file));
            var r = pe.GetMetadataReader();
            foreach (var handle in r.MemberReferences)
            {
                var m = r.GetMemberReference(handle);
                if (m.Parent.Kind != HandleKind.TypeReference)
                    continue;
                var type = r.GetTypeReference((TypeReferenceHandle)m.Parent);
                if (r.GetString(type.Name) is "Math" or "MathF" or "Double" or "Single" && theirs.Contains(r.GetString(m.Name)))
                    found.Add($"{name}: {r.GetString(type.Name)}.{r.GetString(m.Name)}");
            }
        }
        Assert.True(found.Count == 0, "use Maths (docs/battle/maths.md): " + string.Join(", ", found));
    }
}
