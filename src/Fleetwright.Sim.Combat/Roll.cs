using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using Fleetwright.Sim.Core;

namespace Fleetwright.Sim.Combat;

/// <summary>A ship's roll in a sea, as gunnery reads it (docs/battle/balance.md BL1a): the significant amplitude (radians,
/// single), the spread of her roll rate (1 sigma, rad/s) and her mean period (s), the zero crossings'.</summary>
public readonly record struct RollState(double AmplitudeRad, double RateSigmaRadS, double PeriodS)
{
    /// <summary>The roll rate as she passes upright on one roll, rad/s: Rayleigh about <see cref="RateSigmaRadS"/> (a
    /// narrow-band roll's rate at its zero crossings), drawn from the caller's stream.</summary>
    public double RateAtLevel(ref RandomStream r) => RateSigmaRadS * Math.Sqrt(-2 * Maths.Log(1 - r.NextDouble()));
}

/// <summary>What the sea's motion against her needs of a hull (docs/battle/error-sources.md ES4): her waterline length
/// and beam (m), her roll's natural period (s) and damping ratio, the share of the wave slope that heels her, her pitch's
/// (and her heave's, about the same in a ship) natural period and damping ratio; and the patch of her a point's wetting
/// takes the sea over, m (her flare, a gunhouse's front: a wave much shorter than it, met at speed, only ripples on it).</summary>
public readonly record struct Seakeeping(double LengthM, double BeamM, double RollPeriodS, double RollDamping, double Excitation,
    double PitchPeriodS, double PitchDamping, double PatchM);

/// <summary>The sea a world's ships roll in (docs/battle/balance.md BL1a;
/// research/simulation/ship-motion/ship-motion-gunnery-research.md §3.2, its own method rather than its table): the
/// weather's directional spectrum (<see cref="SeaSpectrum"/>, the one the map draws) as wave-slope variance by frequency
/// and direction, built once per weather. A ship's roll is the linear one-degree-of-freedom response to it: each component
/// met at its encounter frequency (her heading and speed to it), its slope taken by her beam-on share (sin of the angle
/// between it and her heading), the share of it her hull feels (averaged over her beam and her length, as the pitch is:
/// docs/battle/balance.md BL1k) and an excitation coefficient (<see cref="SimSettings.RollExcitation"/>), magnified by her
/// resonance (natural period, damping). Short-crestedness comes with the spread; a swell near her period rolls her hard,
/// a short wind sea only a short-period ship, and a big ship overtaking a short sea little. A pure function of the sea and her state, so nothing is stepped and it's the
/// same at any compression; a few µs a call, no garbage.
/// <para>The sums go four directions at a time (<see cref="Wide"/>: the same bits on every PC), each with its opposite: a wave
/// from the other way has the same wavenumbers against her but for their signs, so what of it her hull feels is the same,
/// and only half the sines are worked out.</para></summary>
public sealed class RollSea
{
    /// <summary>The grid: wave frequencies log-spaced over periods of about 1.8 to 42 s (the swell's narrow peak and the
    /// short wind sea a destroyer feels), and directions every 5° (the swell's spread is about ±15°).</summary>
    public const int Frequencies = 32, Directions = 72;
    const double WLow = 0.15, WHigh = 3.5;

    readonly double[] w = new double[Frequencies], cos = new double[Directions], sin = new double[Directions];
    /// <summary>Wave-slope variance a cell, (ω²/g)²·S(ω, θ)·dω·dθ, by frequency then direction.</summary>
    readonly double[] slope = new double[Frequencies * Directions];

    /// <summary>The relative motion's grid (<see cref="Relative"/>): the directions three to a cell (15°), the wave
    /// elevation's variance in each, S(ω, θ)·dω·dθ summed over its three.</summary>
    public const int WetDirections = Directions / 3;
    readonly double[] elev = new double[Frequencies * WetDirections], wcos = new double[WetDirections], wsin = new double[WetDirections];

    /// <summary>The significant wave height, m (wind sea and swell).</summary>
    public double HsM { get; }

    /// <summary>A number of its own among the seas built (a cache's key: a battery's roll is worked out again for a new
    /// sea); it never enters a result.</summary>
    public int Id { get; } = Interlocked.Increment(ref built) & 0x7F_FFFF;
    static int built;

    public RollSea(SeaSpectrum spectrum)
    {
        HsM = spectrum.HsTarget;
        double dt = 2 * Math.PI / Directions, ratio = Maths.Pow(WHigh / WLow, 1.0 / Frequencies);
        for (int j = 0; j < Directions; j++)
            (cos[j], sin[j]) = (Maths.Cos(j * dt), Maths.Sin(j * dt));
        for (int i = 0; i < Frequencies; i++)
        {
            double lo = WLow * Maths.Pow(ratio, i), hi = lo * ratio, wi = Math.Sqrt(lo * hi), k = wi * wi / SeaSpectrum.G;
            w[i] = wi;
            for (int j = 0; j < Directions; j++)
                slope[i * Directions + j] = k * k * spectrum.S(wi, j * dt) * (hi - lo) * dt;
            for (int j = 0; j < WetDirections; j++)
                elev[i * WetDirections + j] = (slope[i * Directions + 3 * j] + slope[i * Directions + 3 * j + 1] + slope[i * Directions + 3 * j + 2]) / (k * k);
        }
        for (int j = 0; j < WetDirections; j++)
            (wcos[j], wsin[j]) = (cos[3 * j + 1], sin[3 * j + 1]);
        for (int i = 0; i < Frequencies; i++)
            for (int j = 0; j < Directions; j++)
            {
                double v = slope[i * Directions + j];
                (slopeXx, slopeYy, slopeXy) = (slopeXx + v * cos[j] * cos[j], slopeYy + v * sin[j] * sin[j], slopeXy + v * cos[j] * sin[j]);
            }
    }

    /// <summary>The slope variance's moments over the grid (x east, y north): Σ S·cos², Σ S·sin², Σ S·cos·sin.</summary>
    readonly double slopeXx, slopeYy, slopeXy;

    /// <summary>The rms slope of the sea along a way over it (degrees true) and across it, as tangents: the waves of the
    /// grid, 5 m and longer (the faces a shell planes on: docs/battle/shells-armour-damage.md E7's ricochet, 16 §1.4), each
    /// by its cos² and sin² to that way. A swell running along the line of fire tilts the faces a shell meets; one across it
    /// tilts them sideways.</summary>
    public (double Along, double Across) SlopeRms(double towardDeg)
    {
        double a = double.DegreesToRadians(90 - towardDeg), c = Maths.Cos(a), sn = Maths.Sin(a);
        double along = slopeXx * c * c + slopeYy * sn * sn + 2 * slopeXy * c * sn;
        double across = slopeXx * sn * sn + slopeYy * c * c - 2 * slopeXy * c * sn;
        return (Math.Sqrt(Math.Max(along, 0)), Math.Sqrt(Math.Max(across, 0)));
    }

    /// <summary>The sea's motion against points on a ship (docs/battle/error-sources.md ES4; the seakeeping law the
    /// research cites, Ochi, Nicholson and Price: research/simulation/ship-motion/ship-motion-gunnery-research.md §1.2): at
    /// each point (x to the bow, y to starboard, m from amidships) the variance of the sea's height against her there, m²,
    /// and of its rate, m²/s², at a heading (degrees true) and a speed (m/s through the water). Each wave met at its
    /// encounter frequency, linear: the sea's height at the point less her heave (the wave's mean over her waterplane,
    /// sin q / q · sin p / p, through her heave resonance), her pitch at x (the best fit of her waterplane to the wave's
    /// slope along her, as <see cref="Pitch"/>) and her roll at y (as <see cref="At"/>: the share of the slope that heels
    /// her, through her roll resonance), each with its phase: a long wave lifts her with it, a short one runs up her side.
    /// On the side a wave meets, what of it she doesn't ride stands against her side (reflected, as off a wall: her beam-on
    /// share of it), on her lee as much less (sheltered) [EST: the wall's limit, a short wave beam-on doubling, a long one
    /// passing]. The rate of the sea passing a height z over her point is then Rice's, √(m₂/m₀)/2π · exp(−z²/2m₀), and its
    /// rate as it passes Rayleigh about √m₂ (<see cref="SeaReach"/>). A few µs a point, no garbage.</summary>
    public void Relative(double headingDeg, double speedMs, in Seakeeping hull, ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        Span<double> m0, Span<double> m2)
    {
        m0[..x.Length].Clear();
        m2[..x.Length].Clear();
        if (HsM <= 0 || !(hull.LengthM > 0))
            return;
        for (int from = 0; from < x.Length; from += PointBatch)
        {
            int n = Math.Min(PointBatch, x.Length - from);
            Against(headingDeg, speedMs, hull, x.Slice(from, n), y.Slice(from, n), m0.Slice(from, n), m2.Slice(from, n));
        }
    }

    /// <summary>The most points worked out at once (their sums lie on the stack).</summary>
    const int PointBatch = 64;

    void Against(double headingDeg, double speedMs, in Seakeeping hull, ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> m0, Span<double> m2)
    {
        const int half = WetDirections / 2;
        double psi = double.DegreesToRadians(90 - headingDeg), halfBeam = 0.5 * Math.Max(hull.BeamM, 0.1);
        double wnP = hull.PitchPeriodS > 0 ? 2 * Math.PI / hull.PitchPeriodS : double.PositiveInfinity;
        double wnR = hull.RollPeriodS > 0 && !double.IsInfinity(hull.RollPeriodS) ? 2 * Math.PI / hull.RollPeriodS : 0;
        // the waves' travel against her heading: cos β along her (1 a following sea), sin β across (> 0 toward port)
        Span<Vector256<double>> along = stackalloc Vector256<double>[half / 4], across = stackalloc Vector256<double>[half / 4];
        Toward(wcos, wsin, Maths.Cos(psi), Maths.Sin(psi), along, across);
        Span<Vector256<double>> sum0 = stackalloc Vector256<double>[x.Length], sum2 = stackalloc Vector256<double>[x.Length];
        sum0.Clear();
        sum2.Clear();
        var one = Vector256<double>.One;
        for (int i = 0; i < Frequencies; i++)
        {
            double wi = w[i], k = wi * wi / SeaSpectrum.G, doppler = k * speedMs;
            ReadOnlySpan<double> row = elev.AsSpan(i * WetDirections, WetDirections);
            for (int j = 0; j < half / 4; j++)
            {
                Vector256<double> e = Vector256.Create(row.Slice(4 * j, 4)), eBack = Vector256.Create(row.Slice(half + 4 * j, 4));
                if ((e + eBack) == Vector256<double>.Zero)
                    continue;
                Vector256<double> cb = along[j], sb = across[j], kx = k * cb, ky = k * sb;
                Vector256<double> q = Vector256.Abs(kx) * (0.5 * hull.LengthM), pb = Vector256.Abs(ky) * halfBeam;
                var (sinQ, cosQ) = Wide.SinCos(q);
                Vector256<double> spb = Wide.Sinc(pb, Wide.SinCos(pb).Sin), felt = Wide.Sinc(q, sinQ) * spb;
                // her responses to the wave's height amidships (1 + 0i): heave (m), pitch (rad, bow up; the slope along her,
                // −i·kx, fitted), roll (rad, starboard down; the slope across her, i·ky, the share that heels her), each through
                // its resonance at the encounter frequency; and to the wave from the other way
                Vector256<double> pitched = -kx * Fit(q, sinQ, cosQ) * spb, heeled = wnR > 0 ? ky * hull.Excitation * felt : Vector256<double>.Zero;
                Vector256<double> met = Vector256.Create(wi) - doppler * cb, metBack = Vector256.Create(wi) + doppler * cb;
                var to = new Response(met, wnP, wnR, hull, felt, pitched, heeled);
                var back = new Response(metBack, wnP, wnR, hull, felt, -pitched, -heeled);
                // on the side a wave meets, what of it she doesn't ride stands against her side
                var stands = sb * (one - felt);
                // the wave's height at a point is its mean over the point's patch of her (a ripple of a wave on her flare
                // throws nothing up, however fast she meets it)
                var patch = one;
                if (hull.PatchM > 0)
                {
                    Vector256<double> ax = Vector256.Abs(kx) * (0.5 * hull.PatchM), ay = Vector256.Abs(ky) * (0.5 * hull.PatchM);
                    patch = Wide.Sinc(ax, Wide.SinCos(ax).Sin) * Wide.Sinc(ay, Wide.SinCos(ay).Sin);
                }
                for (int n = 0; n < x.Length; n++)
                {
                    Vector256<double> px = Vector256.Create(x[n]), py = Vector256.Create(y[n]);
                    var (sin, cos) = Wide.SinCos(ky * py - kx * px);
                    // starboard is the side a wave meets when it travels toward port (sb > 0)
                    var side = stands * Math.Clamp(y[n] / halfBeam, -1, 1);
                    Vector256<double> v = e * to.Passing(cos, sin, (one + side) * patch, px, py), vBack = eBack * back.Passing(cos, -sin, (one - side) * patch, px, py);
                    sum0[n] += v + vBack;
                    sum2[n] += v * to.Met2 + vBack * back.Met2;
                }
            }
        }
        for (int n = 0; n < x.Length; n++)
            (m0[n], m2[n]) = (Wide.Sum(sum0[n]), Wide.Sum(sum2[n]));
    }

    /// <summary>Four waves' heave, pitch and roll of her for a wave of 1 m amidships, and their encounter frequencies
    /// squared.</summary>
    readonly struct Response
    {
        readonly Vector256<double> heaveRe, heaveIm, pitchRe, pitchIm, rollRe, rollIm;
        public readonly Vector256<double> Met2;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Response(Vector256<double> met, double wnPitch, double wnRoll, in Seakeeping hull, Vector256<double> felt, Vector256<double> pitched, Vector256<double> heeled)
        {
            var (re, im) = Resonance(met / wnPitch, hull.PitchDamping);
            (heaveRe, heaveIm, pitchRe, pitchIm) = (felt * re, felt * im, -pitched * im, pitched * re);
            if (wnRoll > 0)
            {
                var (rr, ri) = Resonance(met / wnRoll, hull.RollDamping);
                (rollRe, rollIm) = (-heeled * ri, heeled * rr);
            }
            Met2 = met * met;
        }

        /// <summary>The square of the sea's height against her at a point: the wave's there (its cosine and sine, by how much of
        /// it stands), less her own rise.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<double> Passing(Vector256<double> cos, Vector256<double> sin, Vector256<double> side, Vector256<double> x, Vector256<double> y)
        {
            var re = cos * side - Wide.MulAdd(y, rollRe, Wide.MulAdd(x, pitchRe, heaveRe));
            var im = sin * side - Wide.MulAdd(y, rollIm, Wide.MulAdd(x, pitchIm, heaveIm));
            return Wide.MulAdd(re, re, im * im);
        }

        /// <summary>A linear oscillator's response at a frequency ratio and damping ratio, 1/(1 − l² + 2iζl); its conjugate
        /// for a wave met from behind faster than it runs (the encounter frequency, and so the ratio, negative).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static (Vector256<double> Re, Vector256<double> Im) Resonance(Vector256<double> l, double damping)
        {
            Vector256<double> a = Vector256<double>.One - l * l, b = l * (2 * damping), d = Wide.MulAdd(a, a, b * b);
            return (a / d, -b / d);
        }
    }

    /// <summary>The waves' ways against her heading, half of them (the rest their opposites): cos β along her, sin β
    /// across.</summary>
    static void Toward(double[] cos, double[] sin, double cp, double sp, Span<Vector256<double>> along, Span<Vector256<double>> across)
    {
        for (int j = 0; j < along.Length; j++)
        {
            Vector256<double> c = Vector256.Create(cos.AsSpan(4 * j, 4)), s = Vector256.Create(sin.AsSpan(4 * j, 4));
            (along[j], across[j]) = (c * cp + s * sp, s * cp - c * sp);
        }
    }

    /// <summary>The best-fit tilt of her waterplane to a wave over her length, 3 (sin q − q cos q)/q³, its series where that's
    /// the small difference of two near equals.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static Vector256<double> Fit(Vector256<double> q, Vector256<double> sin, Vector256<double> cos)
    {
        var z = q * q;
        var small = Vector256.LessThan(q, Vector256.Create(0.05));
        var series = Wide.MulAdd(Wide.MulAdd(Wide.MulAdd(Vector256.Create(-1 / 15120.0), z, Vector256.Create(1 / 280.0)), z, Vector256.Create(-0.1)), z, Vector256<double>.One);
        return Vector256.ConditionalSelect(small, series, 3 * (sin - q * cos) / Vector256.ConditionalSelect(small, Vector256<double>.One, z * q));
    }

    /// <summary>How often the sea passes a height over a point (m; at or under the sea: always), a second, from its motion
    /// against it there (<see cref="Relative"/>'s variances): Rice's rate of up-crossings, √(m₂/m₀)/2π · exp(−z²/2m₀).</summary>
    public static double SeaReach(double m0, double m2, double z)
    {
        if (!(m0 > 0))
            return z <= 0 ? double.PositiveInfinity : 0;
        return z <= 0 ? double.PositiveInfinity : Math.Sqrt(m2 / m0) / (2 * Math.PI) * Maths.Exp(-z * z / (2 * m0));
    }

    /// <summary>A ship's pitch at a heading (degrees true) and speed (m/s through the water), with her waterline length,
    /// m, her natural pitch period, s, and its damping ratio (docs/battle/balance.md BL1h; research §1.3): the wave slope
    /// along her (each component's cos of its angle to her heading), the share of it a hull of her length follows (the
    /// best-fit tilt of her waterplane to the wave over her length, 3 (sin q - q cos q) / q³ with q her half length in
    /// the wave's along-ship wavenumber: a long wave carries her bow up and down with it, one shorter than her rocks her
    /// little), averaged across her beam too (sin p / p, p her half beam in the wave's across-ship wavenumber: a short wave
    /// meeting her obliquely is many crests across her waterplane), met at the encounter frequency and magnified by her
    /// (heavily damped) pitch resonance. A short, fast ship meeting a head sea pitches hard and quickly; a long one in a
    /// short sea hardly at all.</summary>
    public RollState Pitch(double headingDeg, double speedMs, double lengthM, double beamM, double naturalPeriodS, double damping)
    {
        if (!(naturalPeriodS > 0) || !(lengthM > 0))
            return default;
        return Answer(headingDeg, speedMs, lengthM, beamM, naturalPeriodS, damping, 1, pitch: true);
    }

    /// <summary>A ship's roll at a heading (degrees true) and speed (m/s through the water), with her waterline length and
    /// beam (m), her natural period (s; none, or 0 or less: she doesn't roll) and damping ratio; <paramref name="excitation"/>
    /// the share of the wave slope that heels her (<see cref="SimSettings.RollExcitation"/>). Each wave's slope is the
    /// share of it her hull feels (docs/battle/balance.md BL1k): averaged across her beam (sin p / p, p her half beam in
    /// the wave's across-ship wavenumber: a wave much shorter than her beam lifts both sides at once) and along her length
    /// (sin q / q, q her half length in its along-ship wavenumber: one met obliquely, short against her, meets her in
    /// many phases). Without them the short wind sea a fast ship overtakes, met near her roll period, rolled a 70,000 t
    /// battleship 7° in a 15 kn breeze (the record: "waves under 400 ft hardly affect a ship of 60 ft beam or more",
    /// research §3.2).</summary>
    public RollState At(double headingDeg, double speedMs, double lengthM, double beamM, double naturalPeriodS, double damping, double excitation)
    {
        if (!(naturalPeriodS > 0) || double.IsInfinity(naturalPeriodS))
            return default;
        return Answer(headingDeg, speedMs, Math.Max(lengthM, 0), beamM, naturalPeriodS, damping, excitation, pitch: false);
    }

    /// <summary>Her pitch or her roll: each wave's slope along or across her, the share of it she feels, through her
    /// resonance.</summary>
    RollState Answer(double headingDeg, double speedMs, double lengthM, double beamM, double naturalPeriodS, double damping, double excitation, bool pitch)
    {
        const int half = Directions / 2;
        // her heading in the spectrum's frame: x east, y north, counter-clockwise from east
        double psi = double.DegreesToRadians(90 - headingDeg), perWn = naturalPeriodS / (2 * Math.PI), z2 = 4 * damping * damping, e2 = excitation * excitation;
        double halfLength = 0.5 * lengthM, halfBeam = 0.5 * Math.Max(beamM, 0);
        Span<Vector256<double>> along = stackalloc Vector256<double>[half / 4], across = stackalloc Vector256<double>[half / 4];
        Toward(cos, sin, Maths.Cos(psi), Maths.Sin(psi), along, across);
        Vector256<double> m0 = default, m2 = default;
        for (int i = 0; i < Frequencies; i++)
        {
            double wi = w[i], k = wi * wi / SeaSpectrum.G, doppler = k * speedMs;
            ReadOnlySpan<double> row = slope.AsSpan(i * Directions, Directions);
            for (int j = 0; j < half / 4; j++)
            {
                Vector256<double> s = Vector256.Create(row.Slice(4 * j, 4)), sBack = Vector256.Create(row.Slice(half + 4 * j, 4));
                if ((s + sBack) == Vector256<double>.Zero)
                    continue;
                // cos β along her (1 a following sea), sin β her beam-on share
                Vector256<double> cb = along[j], sb = across[j], q = Vector256.Abs(cb) * (k * halfLength), pb = Vector256.Abs(sb) * (k * halfBeam);
                var (sinQ, cosQ) = Wide.SinCos(q);
                var felt = (pitch ? cb * Fit(q, sinQ, cosQ) : sb * Wide.Sinc(q, sinQ)) * Wide.Sinc(pb, Wide.SinCos(pb).Sin);
                var share = felt * felt * e2;
                // met at the encounter frequency, this one's and its opposite's
                Vector256<double> met = Vector256.Create(wi) - doppler * cb, back = Vector256.Create(wi) + doppler * cb;
                Vector256<double> v = s * share * Magnified(met * perWn, z2), vBack = sBack * share * Magnified(back * perWn, z2);
                m0 += v + vBack;
                m2 += v * met * met + vBack * back * back;
            }
        }
        double height = Wide.Sum(m0), rate = Wide.Sum(m2);
        return height > 0 ? new RollState(2 * Math.Sqrt(height), Math.Sqrt(rate), 2 * Math.PI * Math.Sqrt(height / Math.Max(rate, 1e-30))) : default;

        // her resonance's gain squared at a frequency ratio
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector256<double> Magnified(Vector256<double> l, double z2)
        {
            Vector256<double> l2 = l * l, d = Vector256<double>.One - l2;
            return Vector256<double>.One / Wide.MulAdd(d, d, l2 * z2);
        }
    }
}
