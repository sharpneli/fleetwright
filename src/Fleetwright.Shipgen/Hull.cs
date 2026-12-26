using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace Fleetwright.Shipgen;

/// <summary>An outline of the hull seen from above, symmetric about the centreline: its half-width along the length.</summary>
public abstract class Planform(double length, double beam)
{
    /// <summary>The ship's length, and its maximum beam (whatever this outline's own widest point).</summary>
    public readonly double L = length, B = beam;

    /// <summary>Its ends: the ship's, unless a drawing moves them.</summary>
    public virtual double X0 => -L / 2;
    public virtual double X1 => L / 2;

    public abstract double HalfWidth(double x);

    /// <summary>The half-width of the outline drawn inset metres inside this one.</summary>
    public virtual double HalfWidthInside(double x, double inset) => HalfWidth(x) - inset;

    /// <summary>Closed outline as a point list (port side stern-&gt;bow, then starboard bow-&gt;stern).</summary>
    public List<Pt> Points(double inset = 0.0, double? maxHw = null, double? xMin = null, double? xMax = null, int n = 260)
    {
        double lo = xMin ?? X0;
        double hi = xMax ?? X1;
        var pts = new List<(double X, double W)>();
        for (int i = 0; i <= n; i++)
        {
            double x = lo + (hi - lo) * (1 - Maths.Cos(Math.PI * i / n)) / 2;
            double w = HalfWidthInside(x, inset);
            if (maxHw is double m)
                w = Math.Min(w, m);
            if (w > 0.01)
                pts.Add((x, w));
        }
        var result = new List<Pt>(2 * pts.Count);
        foreach (var (x, w) in pts)
            result.Add(new Pt(x, -w));
        for (int i = pts.Count - 1; i >= 0; i--)
            result.Add(new Pt(pts[i].X, pts[i].W));
        return result;
    }
}

/// <summary>geometry.Hull: the hull's planform at its maximum beam: half-width along the length with bow and stern
/// tapers. On a wall-sided hull it is also the main deck's outline.</summary>
public sealed class Hull : Planform
{
    /// <summary>The ends with every value filled in.</summary>
    public readonly HullEnd Bow, Stern;
    readonly double bowTaper, bowPower, sternTaper, sternPower, transom;
    readonly string bowShape, sternShape;
    readonly double? flare;

    public Hull(HullSpec spec) : base(spec.Length, spec.Beam)
    {
        Bow = spec.Bow with { Taper = spec.Bow.Taper ?? 0.33, Power = spec.Bow.Power ?? 1.6, Shape = spec.Bow.Shape ?? "pointed" };
        Stern = spec.Stern with
        {
            Taper = spec.Stern.Taper ?? 0.18, Power = spec.Stern.Power ?? 2.0, Shape = spec.Stern.Shape ?? "round",
            Transom = spec.Stern.Transom ?? 0.45,
        };
        bowTaper = Bow.Taper!.Value;
        bowPower = Bow.Power!.Value;
        bowShape = Bow.Shape!;
        flare = Bow.Flare is double f && f != 0 ? f : null;
        sternTaper = Stern.Taper!.Value;
        sternPower = Stern.Power!.Value;
        sternShape = Stern.Shape!;
        transom = Stern.Transom!.Value;
    }

    static double End(double t, double power, string shape)
    {
        double b = Math.Max(0.0, 1.0 - Maths.Pow(t, power));
        return shape == "round" ? Math.Sqrt(b) : b;
    }

    /// <summary>The mean of _end over a taper (0..1): the share of the taper's L x B box its end fills.</summary>
    public static double EndFill(double power, string shape)
    {
        if (shape == "round")
            return SpecialFunctions.Gamma(1 + 1 / power) * SpecialFunctions.Gamma(1.5) / SpecialFunctions.Gamma(1 / power + 1.5);
        return power / (power + 1);
    }

    public override double HalfWidth(double x)
    {
        double u = (x + L / 2) / L;
        double w;
        if (u >= 1 - bowTaper)
        {
            double t = Math.Min(1.0, (u - (1 - bowTaper)) / bowTaper);
            w = End(t, bowPower, bowShape);
            if (flare is double f)
                w = Math.Min(1.0, w + f * Maths.Sin(Math.PI * t) * (1 - t));
        }
        else if (u <= sternTaper)
        {
            double t = Math.Min(1.0, Math.Max(0.0, 1 - u / sternTaper));
            w = transom + (1 - transom) * End(t, sternPower, sternShape);
        }
        else
            w = 1.0;
        return B / 2 * w;
    }
}

/// <summary>geometry.HullForm: the hull's cross-sections, its half-breadth at x and height z (metres above the keel).
/// See the Python docstring for the model; this is a line-for-line port.</summary>
public sealed class HullForm
{
    const int N = 240;
    const double CMin = 0.35, CMax = 0.995, Kappa = 1.2;
    const double Forefoot = 0.10, ForefootFn = 0.2, ForefootK = 0.25, ForefootMax = 0.16;
    const double Rocker = 0.45, PlaningCm = 0.6, CutClear = 0.1, CutRun = 7.0, TransomDeep = 0.2;
    const double ForeV = -0.6, ForeU = 0.8, ForeFn = 0.225, ForeFnW = 0.04;
    const double AftK = 0.8, CharRun = 0.3;
    const double PmbK = 1.8, PmbCp = 0.54, PmbMax = 0.5;
    const double Lambda = 0.5, LambdaK = 0.2, LamMin = 0.35, LamMax = 0.75;
    const int Rounds = 2;
    const double TransomC = 0.75;
    const int Smooth = 6;
    const double CEnd = 0.75, CEndPow = 2.0, KeelK = 0.06, KeelShare = 0.5;
    static readonly double[] Heights = [0.0, 0.01, 0.03, 0.08, 0.15, 0.25, 0.4, 0.55, 0.7, 0.85, 1.0];

    public readonly Hull Hull;
    /// <summary>The side above the widest point (hull.section), shared with the layout.</summary>
    public readonly Topside Topside;
    public readonly double Cb, T, D, Fn, CwpTarget;
    readonly bool planing;
    readonly long screws;
    readonly double kFore, kAft, forefoot;
    readonly double? post;
    readonly (double Xc, double Xs, double Rise, double End)? cut;
    readonly double[] xs, ws, ds;
    public double Cm;
    public readonly double Lcb;
    readonly (double Aft, double Fore) endsE;
    double lam;
    public double Pmb, Split, ReachedLcb, Nexp, Volume, Cwp;
    (double Xa, double Xf) mid;
    double[] us = [], cs = [];
    double[] cHi = [];
    (double, double, double, double)? staticKey;
    StaticVal? staticVal;
    // every hull's: they're asked for to three places, so the ships of a fleet share nearly all of them
    static readonly System.Collections.Concurrent.ConcurrentDictionary<(double, double), (double P, double Q)> sectionCache = new();

    /// <summary>What of the stations holds for a key. The end stations are the first Aft (their exponent the aft one) and the
    /// rest, from Fore to the bow; an array has a place for each station and up to three more, so four go at a time.</summary>
    sealed class StaticVal
    {
        public required double[] Us, Cs, Area;
        public required int Aft, Fore;
        /// <summary>1 - r² and its logarithm in two pieces, the end's fullness, the depth's share, the planform's, the waterline's power.</summary>
        public readonly double[] In = new double[Room], LogHi = new double[Room], LogLo = new double[Room], E = new double[Room], Dk = new double[Room],
            W = new double[Room], Pw = new double[Room];
        /// <summary>The wet end stations from the bow aft, and from the stern forward.</summary>
        public required int[][] ForeAft;
        public const int Room = N + 4;
    }

    /// <summary>x in lo..hi where the increasing f(x) meets target (an end when it doesn't): Illinois regula falsi.</summary>
    static double Solve(Func<double, double> f, double lo, double hi, double target)
    {
        double fLo = f(lo) - target, fHi = f(hi) - target;
        if (fLo >= 0)
            return lo;
        if (fHi <= 0)
            return hi;
        double tol = (hi - lo) * Maths.Pow(2.0, -24);
        int side = 0;
        for (int it = 0; it < 200; it++)
        {
            if (hi - lo <= tol)
                break;
            double x = (lo * fHi - hi * fLo) / (fHi - fLo);
            if (!(lo < x && x < hi))
                x = (lo + hi) / 2;
            double fx = f(x) - target;
            if (fx == 0)
                return x;
            if (fx < 0)
            {
                lo = x;
                fLo = fx;
                if (side < 0)
                    fHi /= 2;
                side = -1;
            }
            else
            {
                hi = x;
                fHi = fx;
                if (side > 0)
                    fLo /= 2;
                side = 1;
            }
        }
        return (lo + hi) / 2;
    }

    /// <summary>cwp: the waterplane coefficient to aim for; fn: the Froude number at the design speed; gear:
    /// propulsion.gear (null: a flat keel aft); lcb: the centre of buoyancy's x; topside: the side above the widest
    /// point (wall-sided by default).</summary>
    public HullForm(Hull hull, double cb, double cwp, double T, double D, double fn = 0.0, Gear? gear = null, double lcb = 0.0,
        Topside? topside = null)
    {
        Hull = hull;
        Topside = topside ?? WallSided.Instance;
        Cb = cb;
        this.T = T;
        this.D = D;
        Fn = fn;
        CwpTarget = cwp;
        double L = hull.L, B = hull.B;
        planing = gear?.Planing ?? false;
        screws = gear?.Screws ?? 0;
        kFore = ForeV + (ForeU - ForeV) * Maths.Exp(-Maths.Pow((fn - ForeFn) / ForeFnW, 2));
        kAft = screws == 1 ? AftK : screws != 0 ? -AftK : 0.0;
        forefoot = L * (planing ? Rocker : Math.Min(ForefootMax, Forefoot + ForefootK * Math.Max(0.0, fn - ForefootFn)));
        var props = gear?.Propellers ?? [];
        if (!planing && screws == 1 && gear!.Rudders.Count > 0)
            post = gear.Rudders.Min(r => r.X0);
        else if (!planing && props.Count > 0)
        {
            double rise = Math.Min(0.95 * T, props.Max(p => p.Z + p.Diameter * (0.5 + CutClear)));
            // the keel comes up to the screws' clearance at the aftmost of them, the pair nearest the centreline; a pair
            // further forward stands further out, beside the deadwood and under the bilge
            double xC = props.Min(p => p.X + 0.5 * p.Diameter);
            double end = Math.Max(rise, T * (1.0 - TransomDeep * Math.Min(1.0, hull.HalfWidth(-L / 2) / (B / 2))));
            cut = (xC, xC + CutRun * rise, rise, end);
        }
        xs = new double[N];
        ws = new double[N];
        ds = new double[N];
        for (int k = 0; k < N; k++)
            xs[k] = -L / 2 + L * (k + 0.5) / N;
        for (int k = 0; k < N; k++)
            ws[k] = Math.Min(1.0, hull.HalfWidth(xs[k]) / (B / 2));
        for (int k = 0; k < N; k++)
            ds[k] = Math.Max(0.0, T - Keel(xs[k])) / T;
        Cm = planing ? PlaningCm : Geometry.MidshipCoefficient(cb);
        Lcb = Math.Max(-0.2 * L, Math.Min(0.2 * L, lcb));
        double loEnd = Math.Min(0.99, ws[0] * ds[0] * TransomC / Cm);
        endsE = (loEnd, 0.0);
        lam = Lambda;
        for (int r = 0; r < Rounds; r++)
        {
            Fit();
            lam = Solve(l => -WaterplaneCoef(l), LamMin, LamMax, -cwp);
        }
        Fit();
        if (Math.Abs(Volume - cb) > 1e-4)
        {
            Cm = Solve(cm => { Fit(cm); return Volume; }, CMin, CMax, cb);
            Fit(Cm);
        }
        Cwp = WaterplaneCoef(lam);
    }

    double WaterplaneCoef(double l)
    {
        var u = Stations(Nexp, Split, l).Us;
        int k = 0;
        for (int i = 0; i < N; i++)
            if (ds[i] > 0)
                bufSel[k++] = u[i];
        return Sum(bufSel.AsSpan(0, k)) / N;
    }

    void Fit(double? cmArg = null)
    {
        double cm = cmArg ?? Cm;
        double L = Hull.L;
        Pmb = Math.Max(0.0, Math.Min(PmbMax, PmbK * (Cb / cm - PmbCp))) * L;
        double xa = Lcb - Pmb / 2, xf = Lcb + Pmb / 2;
        (xa, xf) = (Math.Max(xa, -0.45 * L), Math.Min(xf, 0.45 * L));
        mid = (xa, xf);

        (double[] Us, double[] Cs, double[] Area) St(double n, double d) => Stations(n, d, lam, cm, xa, xf);

        double Vol(double n, double d) => Sum(St(n, d).Area.AsSpan()) / N;

        (double C, double N) Centre(double d)
        {
            double n = Solve(nn => Vol(nn, d), 0.3, 20.0, Cb);
            var a = St(n, d).Area;
            double tot = Sum(a.AsSpan());
            for (int i = 0; i < N; i++)
                bufSel[i] = xs[i] * a[i];
            return (tot > 0 ? Sum(bufSel.AsSpan()) / tot : 0.0, n);
        }

        Split = Solve(d => Centre(d).C, -2.0, 2.0, Lcb);
        (ReachedLcb, Nexp) = Centre(Split);
        var fin = St(Nexp, Split);
        us = (double[])fin.Us.Clone();
        cs = (double[])fin.Cs.Clone();
        Volume = Sum(fin.Area.AsSpan()) / N;
    }

    // Stations' scratch: valid until the next call (the callers sum them or copy them out). The midbody and dry
    // stations come from the _static arrays and never change for a static key; each call rewrites the same end
    // stations, so the buffers are refilled from _static only when its key changes.
    readonly double[] bufUs = new double[N], bufCs = new double[N], bufArea = new double[N];
    readonly double[] bufS = new double[StaticVal.Room], bufU = new double[StaticVal.Room], bufRaw = new double[N], bufSel = new double[N];
    StaticVal? bufFrom;

    /// <summary>The stations' waterlines, fullness and areas (shared scratch arrays, see above).</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    (double[] Us, double[] Cs, double[] Area) Stations(double n, double d, double lam0, double? cmArg = null,
        double? xaArg = null, double? xfArg = null)
    {
        double cm = cmArg ?? Cm;
        double xa, xf;
        if (xaArg is null)
            (xa, xf) = mid;
        else
            (xa, xf) = (xaArg.Value, xfArg!.Value);
        var st = Static(lam0, cm, xa, xf);
        if (!ReferenceEquals(bufFrom, st))
        {
            Array.Copy(st.Us, bufUs, N);
            Array.Copy(st.Cs, bufCs, N);
            Array.Copy(st.Area, bufArea, N);
            bufFrom = st;
        }
        double inv0 = 1 / (n * Maths.Exp(d)), inv1 = 1 / (n * Maths.Exp(-d));
        var rawS = bufS;
        var uOf = bufU;
        Ends(st, 0, st.Aft, inv1, rawS, uOf);
        Ends(st, st.Fore, N, inv0, rawS, uOf);
        int h = Smooth;
        var raw = bufRaw;
        foreach (var endList in st.ForeAft)
        {
            double uMax = 0.0;
            for (int j = 0; j < endList.Length; j++)
            {
                int i = endList[j];
                uMax = Math.Min(ws[i], Math.Max(uMax, uOf[i]));
                raw[j] = uMax;
            }
            int count = endList.Length;
            for (int j = 0; j < count;)
            {
                if (j >= h && j + 4 + h <= count)
                {
                    // four whole windows, each summed in its own order
                    var sum = Vector256<double>.Zero;
                    for (int m = -h; m <= h; m++)
                        sum += Vector256.LoadUnsafe(ref raw[j + m]);
                    sum /= Vector256.Create((double)(2 * h + 1));
                    for (int l = 0; l < 4; l++, j++)
                        uOf[endList[j]] = Math.Min(ws[endList[j]], sum.GetElement(l));
                    continue;
                }
                int a = Math.Max(0, j - h), b = Math.Min(count, j + h + 1);
                uOf[endList[j]] = Math.Min(ws[endList[j]], Sum(raw.AsSpan(a, b - a)) / (b - a));
                j++;
            }
        }
        var usOut = bufUs;
        var csOut = bufCs;
        var areaOut = bufArea;
        for (int i = 0; i < N; i++)
        {
            if (i == st.Aft)
                i = st.Fore;
            if (i >= N)
                break;
            double dk = ds[i];
            if (dk <= 0 || ws[i] <= 0)
                continue;
            double s = rawS[i], u = uOf[i];
            double chi = cHi[i];
            double c = u > 0 ? cm * s / (u * dk) : CMin;
            if (c > chi)
                (c, u) = (chi, Math.Min(u, cm * s / (dk * chi)));
            else if (c < CMin)
                (c, u) = (CMin, Math.Min(u, cm * s / (dk * CMin)));
            usOut[i] = u;
            csOut[i] = c;
            areaOut[i] = u * dk * c;
        }
        return (usOut, csOut, areaOut);
    }

    /// <summary>The end stations from i to before to: each section's share of the midship's, e + (1 - e)(1 - r²)^inv, and the
    /// waterline that share gives by its power, within the planform. Four at a time, what runs over is never read.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static void Ends(StaticVal st, int i, int to, double inv, double[] rawS, double[] uOf)
    {
        bool plain = inv != 1 && inv != 2;   // the powers Maths.Pow answers without a logarithm
        Vector256<double> y = Vector256.Create(inv), one = Vector256<double>.One, zero = Vector256<double>.Zero;
        for (; i < to; i += 4)
        {
            var p = plain ? Maths.PowOfLog(Vector256.LoadUnsafe(ref st.LogHi[i]), Vector256.LoadUnsafe(ref st.LogLo[i]), y) : Maths.Pow(Vector256.LoadUnsafe(ref st.In[i]), y);
            Vector256<double> e = Vector256.LoadUnsafe(ref st.E[i]), dk = Vector256.LoadUnsafe(ref st.Dk[i]);
            var s = e + (one - e) * p;
            s.StoreUnsafe(ref rawS[i]);
            var rho = s / dk;
            var none = ~(Vector256.GreaterThan(dk, zero) & Vector256.GreaterThan(rho, zero));
            var u = Vector256.Min(Vector256.LoadUnsafe(ref st.W[i]), Maths.Pow(Vector256.ConditionalSelect(none, Vector256.Create(0.5), rho), Vector256.LoadUnsafe(ref st.Pw[i])));
            Vector256.ConditionalSelect(none, zero, u).StoreUnsafe(ref uOf[i]);
        }
    }

    StaticVal Static(double lam0, double cm, double xa, double xf)
    {
        var key = (lam0, cm, xa, xf);
        if (staticKey is { } k && k.Equals(key))
            return staticVal!;
        double L = Hull.L;
        int aftN = 0, foreAt = N;
        while (aftN < N && !(xs[aftN] > xf) && xs[aftN] < xa)
            aftN++;
        while (foreAt > 0 && xs[foreAt - 1] > xf)
            foreAt--;
        var usA = new double[N];
        var csA = new double[N];
        var areaA = new double[N];
        var chis = new double[N];
        // the wet ones, from the bow aft and from the stern forward
        var fore = Enumerable.Range(foreAt, N - foreAt).Reverse().Where(i => ds[i] > 0).ToArray();
        var aft = Enumerable.Range(0, aftN).Where(i => ds[i] > 0).ToArray();
        var st = new StaticVal { Us = usA, Cs = csA, Area = areaA, Aft = aftN, Fore = foreAt, ForeAft = [fore, aft] };
        Array.Fill(st.In, 0.5);   // past the last station: anything that asks for nothing odd
        Array.Fill(st.Pw, 0.5);
        Array.Fill(st.Dk, 1.0);
        for (int i = 0; i < N; i++)
        {
            double x = xs[i], w = ws[i], dk = ds[i];
            double r, e, kk;
            int end;
            if (x > xf)
                (r, end, e, kk) = ((x - xf) / (L / 2 - xf), 0, endsE.Fore, kFore);
            else if (x < xa)
                (r, end, e, kk) = ((xa - x) / (xa + L / 2), 1, endsE.Aft, kAft);
            else
                (r, end, e, kk) = (0.0, -1, 1.0, 0.0);
            r = Math.Min(1.0, r);
            double chi = Math.Min(CMax, cm - Math.Max(0.0, cm - CEnd) * Maths.Pow(r, CEndPow));
            chis[i] = chi;
            double pw = Math.Max(0.05, lam0 + LambdaK * kk);
            double u = double.NaN, c = double.NaN, a = double.NaN;
            if (dk <= 0 || w <= 0)
                (u, c, a) = (w, cm, 0.0);
            else if (end == -1)
            {
                double s = e + (1 - e) * Maths.Pow(1 - r * r, 1.0);
                double rho = s / dk;
                u = rho > 0 ? Math.Min(w, Maths.Pow(rho, pw)) : 0.0;
                c = u > 0 ? cm * s / (u * dk) : CMin;
                if (c > chi)
                    (c, u) = (chi, Math.Min(u, cm * s / (dk * chi)));
                else if (c < CMin)
                    (c, u) = (CMin, Math.Min(u, cm * s / (dk * CMin)));
                a = u * dk * c;
            }
            if (end != -1)
                (st.In[i], st.E[i], st.Dk[i], st.W[i], st.Pw[i]) = (1 - r * r, e, dk, w, pw);
            usA[i] = u;
            csA[i] = c;
            areaA[i] = a;
        }
        for (int i = 0; i < StaticVal.Room; i += 4)
        {
            var (hi, lo) = Maths.LogPair(Vector256.LoadUnsafe(ref st.In[i]));
            hi.StoreUnsafe(ref st.LogHi[i]);
            lo.StoreUnsafe(ref st.LogLo[i]);
        }
        cHi = chis;
        staticKey = key;
        return staticVal = st;
    }

    /// <summary>A station table's value at x, linear between the stations' centres.</summary>
    double At(double[] vals, double x)
    {
        double f = (x + Hull.L / 2) / Hull.L * N - 0.5;
        int i = (int)Math.Max(0, Math.Min(N - 2, (long)Math.Floor(f)));
        double t = Math.Max(0.0, Math.Min(1.0, f - i));
        return vals[i] + (vals[i + 1] - vals[i]) * t;
    }

    /// <summary>The keel's height over the baseline at x.</summary>
    public double Keel(double x)
    {
        double L = Hull.L;
        double z = 0.0;
        double run = L / 2 - x;
        if (run < forefoot)
        {
            double r = 1.0 - run / forefoot;
            z = planing ? T * r * r : T * (1.0 - Math.Sqrt(Math.Max(0.0, 1.0 - r * r)));
        }
        if (post is double p && x < p)
            z = T;
        else if (cut is var (xC, xS, rise, end))
        {
            if (xC <= x && x < xS)
                z = Math.Max(z, rise * Maths.Pow((xS - x) / (xS - xC), 2));
            else if (x < xC)
            {
                double run2 = xC + L / 2;
                double k = end > rise + 1e-6 ? Math.Max(1.0, 2.0 * rise / (xS - xC) * run2 / (end - rise)) : 1.0;
                z = Math.Max(z, rise + (end - rise) * (1.0 - Maths.Pow(1.0 - Math.Min(1.0, (xC - x) / run2), k)));
            }
        }
        return Math.Min(T, z);
    }

    /// <summary>The waterplane's half-breadth at x.</summary>
    public double Waterline(double x) => Math.Min(Hull.HalfWidth(x), Hull.B / 2 * At(us, x));

    /// <summary>The section's fullness below the waterline at x.</summary>
    public double Fullness(double x) => Math.Max(CMin, Math.Min(CMax, At(cs, x)));

    /// <summary>The section's character, -1 (V) .. 1 (U), at x for its fullness c.</summary>
    public double Character(double x, double c)
    {
        double k = x > 0 ? kFore : kAft;
        return k * Math.Min(1.0, Math.Abs(x) / (CharRun * Hull.L)) * Math.Max(0.0, Math.Min(1.0, (c - 0.5) / 0.15));
    }

    static double Sum(ReadOnlySpan<double> xs)
    {
        double s = 0.0;
        foreach (var x in xs)
            s += x;
        return s;
    }

    static double SuperellipseFillStatic(double p, double q) => Geometry.SuperellipseFill(p, q);

    /// <summary>(p, q) of the superellipse section of fullness c and character k (memoised; a pure function).</summary>
    (double P, double Q) SectionExponents(double c, double k)
    {
        if (sectionCache.TryGetValue((c, k), out var v))
            return v;
        double e = Maths.Exp(k * Kappa);
        double lo = 0.1, hi = 500.0;
        for (int i = 0; i < 60; i++)
        {
            double nn = Math.Sqrt(lo * hi);
            (lo, hi) = SuperellipseFillStatic(nn / e, Math.Max(1.0, nn * e)) > c ? (lo, nn) : (nn, hi);
        }
        double n = Math.Sqrt(lo * hi);
        v = (n / e, Math.Max(1.0, n * e));
        sectionCache[(c, k)] = v;
        return v;
    }

    /// <summary>The topside's knuckle above the keel, where the side starts leaning in (the widest point midships), not
    /// under the waterline unless the deck is (an overloaded ship).</summary>
    public double KnuckleZ => Math.Max(Math.Min(T, D), D + Topside.KnuckleH);

    /// <summary>The half-breadth at x and z metres above the keel, up through the main deck and the raised stretches'
    /// sides: the section below the waterline, then the side: a ramp from the waterline out to the planform at the main
    /// deck, leaned in by the topside above its knuckle. Midships the waterline is the planform, so the side is upright
    /// to the knuckle; toward the ends it flares from the fine waterline as on a wall-sided hull, and the topside leans
    /// that in (ramping out to the planform at the knuckle instead put a shelf there, nearly flat, wherever the waterline
    /// is finer than the planform).</summary>
    public double HalfWidth(double x, double z)
    {
        double deck = Hull.HalfWidth(x);
        if (z >= D)
            return Topside.Plain ? deck : deck * Topside.Ratio(x, z - D);
        double wl = Waterline(x);
        if (z >= T)
        {
            double side = wl + (deck - wl) * (z - T) / (D - T);
            return Topside.Plain ? side : side * Topside.Ratio(x, z - D);
        }
        double zk = Keel(x);
        if (z <= zk)
            return 0.0;
        double d = T - zk;
        double c = Fullness(x);
        if (planing && c >= 0.5)
        {
            double chine = 2.0 * d * (1.0 - c);
            return Math.Min(deck, chine > 1e-9 ? wl * Math.Min(1.0, (z - zk) / chine) : wl);
        }
        double kw = planing ? 0.0 : Math.Min(KeelK * Hull.B, KeelShare * wl * c);
        if (wl - kw < 1e-6)
            return Math.Min(deck, wl);
        double cCurve = Math.Max(0.2, Math.Min(CMax, (wl * c - kw) / (wl - kw)));
        var (p, q) = SectionExponents(Math.Round(cCurve, 3), Math.Round(planing ? 0.0 : Character(x, c), 3));
        return Math.Min(deck, kw + (wl - kw) * Maths.Pow(Math.Max(0.0, 1.0 - Maths.Pow((T - z) / d, q)), 1.0 / p));
    }

    /// <summary>The design waterplane: (area m², lcf, i_l, i_t m⁴), by the midpoint rule.</summary>
    public (double Area, double Lcf, double IL, double IT) Waterplane(int n = 400)
    {
        double L = Hull.L;
        double dx = L / n;
        var xsW = new double[n];
        var hw = new double[n];
        for (int i = 0; i < n; i++)
        {
            xsW[i] = -L / 2 + (i + 0.5) * dx;
            hw[i] = Waterline(xsW[i]);
        }
        double area = hw.Select(y => 2 * y).Sum() * dx;
        double lcf = Enumerable.Range(0, n).Select(i => 2 * hw[i] * xsW[i]).Sum() * dx / area;
        double iL = Enumerable.Range(0, n).Select(i => 2 * hw[i] * Maths.Pow(xsW[i] - lcf, 2)).Sum() * dx;
        double iT = hw.Select(y => 2.0 / 3 * Maths.Pow(y, 3)).Sum() * dx;
        return (area, lcf, iL, iT);
    }

    const int TopsideRows = 8;

    /// <summary>Sampled sections for the hitboxes: [(x, z[], y[])], z on the keel scale. tops: the raised stretches'
    /// heights over the main deck; a topside that isn't plain gets rows from its knuckle up the curve to the main deck,
    /// and at each top (the side runs straight above the deck, so its ends are enough).</summary>
    public List<(double X, List<double> Z, List<double> Y)> Table(int stations = 48, IEnumerable<double>? tops = null)
    {
        var upper = new List<double>();
        if (!Topside.Plain)
        {
            double zK = KnuckleZ;
            for (int r = 0; r < TopsideRows; r++)
                upper.Add(zK + (D - zK) * r / TopsideRows);
            foreach (var t in tops ?? [])
                if (t > 0)
                    upper.Add(D + t);
        }
        double L = Hull.L;
        double top = Math.Min(T, D);
        var result = new List<(double, List<double>, List<double>)>();
        for (int k = 0; k <= stations; k++)
        {
            double x = -L / 2 + L * (1 - Maths.Cos(Math.PI * k / stations)) / 2;
            double zk = Math.Min(Keel(x), top);
            var set = new HashSet<double>();
            foreach (var f in Heights)
                set.Add(zk + (top - zk) * f);
            set.Add(D);
            foreach (var z in upper)
                set.Add(z);
            var zs = set.ToList();
            zs.Sort();
            result.Add((x, zs, zs.Select(z => HalfWidth(x, z)).ToList()));
        }
        return result;
    }
}
