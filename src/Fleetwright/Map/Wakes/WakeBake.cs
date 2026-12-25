using System.Runtime.InteropServices;
using Fleetwright.Sim.Ships;

namespace Fleetwright.Map.Wakes;

/// <summary>What the wake bake needs of a hull: its level waterline as half-breadths every <see cref="Dx"/> metres from
/// the stern (<see cref="X0"/>, ship frame) to the stem, its draught and the entrance's half-angle. From the hitbox
/// model's hull (<see cref="Of"/>), so the wake comes off the hull the hit queries see.</summary>
public sealed class WakeHull
{
    public required double[] Half { get; init; }
    public required double X0 { get; init; }
    public required double Dx { get; init; }
    public required double DraughtM { get; init; }

    /// <summary>The half-breadth seen from above at the same places, m: the waterline or the deck's edge over it, whichever is
    /// further out (null: the waterline's). The flare throws the bow's water out from under it (<see cref="HullFoam"/>); the bake
    /// has the waterline alone.</summary>
    public double[]? Over { get; private init; }

    public double X1 => X0 + (Half.Length - 1) * Dx;
    public double LengthM => X1 - X0;
    public double MidX => 0.5 * (X0 + X1);
    public double BeamM { get; private init; }

    /// <summary>The waterline's half-angle at the entrance, degrees: its mean slope over the forward 8% of its length,
    /// held to 6-30° (a fine destroyer's ~8-12°, a battleship's 10-18°: research §2.3).</summary>
    public double EntranceDeg { get; private init; }

    const int Samples = 2000;

    public static WakeHull Of(ShipClass c)
    {
        var hull = c.Hull;
        double wl = c.Vertical.Waterline, a = hull.StationX(0), b = hull.StationX(hull.StripCount);
        double step = (b - a) / Samples;
        int lo = 0, hi = Samples;
        while (lo < hi && hull.HalfWidth(a + lo * step, wl) <= 1e-3)
            lo++;
        while (hi > lo && hull.HalfWidth(a + hi * step, wl) <= 1e-3)
            hi--;
        // a sample to either side, where the waterline closes: the half-breadth goes to nothing there
        lo = Math.Max(lo - 1, 0);
        hi = Math.Min(hi + 1, Samples);
        var half = new double[hi - lo + 1];
        for (int i = 0; i < half.Length; i++)
            half[i] = Math.Max(hull.HalfWidth(a + (lo + i) * step, wl), 0);
        var over = new double[half.Length];
        for (int i = 0; i < over.Length; i++)
        {
            double x = a + (lo + i) * step;
            over[i] = Math.Max(half[i], hull.HalfWidth(x, hull.DeckTop(x) - 0.05));
        }
        return Make(half, a + lo * step, step, c.Motion.DraughtM, over);
    }

    /// <summary>A hull from half-breadths (tests and the look tool's stand-ins).</summary>
    public static WakeHull Make(double[] half, double x0, double dx, double draughtM, double[]? over = null)
    {
        double beam = 2 * half.Max(), length = (half.Length - 1) * dx;
        // the entrance: from the stem back 8% of the length
        int back = Math.Max(1, (int)Math.Round(0.08 * length / dx));
        double run = back * dx, rise = half[^(back + 1)] - half[^1];
        double entrance = Math.Clamp(Math.Atan2(rise, run) * 180 / Math.PI, 6, 30);
        return new WakeHull { Half = half, X0 = x0, Dx = dx, DraughtM = draughtM, BeamM = beam, EntranceDeg = entrance, Over = over };
    }

    /// <summary>A transom's dead water: behind a transom the hull's run is carried on by a hollow that closes at about
    /// this half-angle (degrees), so the forcing doesn't end in a step (the linear model's stern overshoot, research §4).
    /// For the forcing alone: the water there is still water.</summary>
    const double DeadWaterDeg = 12;

    /// <summary>The transom's half-breadth (0: the waterline closes at the stern) and the dead water's length behind it.</summary>
    public double TransomHalf => Half.Length > 1 && Half[0] <= 1e-3 ? Half[1] : Half[0];
    public double DeadWaterM => TransomHalf / Math.Tan(DeadWaterDeg * Math.PI / 180);

    /// <summary>The half-breadth the bake's forcing sees: the waterline, carried on behind a transom by its dead water
    /// (a cosine closing over <see cref="DeadWaterM"/>).</summary>
    public double ForcingAt(double x)
    {
        double stern = X0 + Dx;   // the transom: the first sample past the closing one
        if (x >= stern || TransomHalf <= 1e-3)
            return HalfAt(x);
        double s = (stern - x) / DeadWaterM;
        return s >= 1 ? 0 : TransomHalf * (0.5 + 0.5 * Math.Cos(Math.PI * s));
    }

    /// <summary>The half-breadth at x (ship frame), linear between samples, 0 outside the waterline.</summary>
    public double HalfAt(double x) => At(Half, x);

    /// <summary>The half-breadth seen from above at x (<see cref="Over"/>).</summary>
    public double OverAt(double x) => At(Over ?? Half, x);

    double At(double[] half, double x)
    {
        double f = (x - X0) / Dx;
        if (f <= 0 || f >= half.Length - 1)
            return 0;
        int i = (int)f;
        return half[i] + (half[i + 1] - half[i]) * (f - i);
    }
}

/// <summary>A ship's steady wave field at one speed, near the hull: the crop the stamps draw (docs/visuals/wakes.md K1,
/// K2). The field is even across the track, so only its starboard half is kept: <see cref="Width"/> x
/// <see cref="Height"/> texels over x from <see cref="X0"/> (aft) to <see cref="X1"/> (fore) and y from 0 (row 0's
/// edge, the track) to <see cref="HalfY"/>, ship frame metres, texel centres at the cells' middles. Per texel the height
/// (m) and |∇η|², whose mips average into the slope variance a pixel can't resolve (LEAN; the mean slope comes from the
/// height's own differences at the mip read).</summary>
public sealed class WakeField
{
    public const int Width = 384, Height = 128;

    /// <summary>The mip chain the GPU takes: down to 3 x 1.</summary>
    public const int Levels = 8;

    public readonly float[] Eta = new float[Width * Height];
    public readonly float[] Grad2 = new float[Width * Height];
    public double X0, X1, HalfY;
    /// <summary>The stem of the hull it was baked for, ship frame x: the stamps line the ship's own stem up with it.</summary>
    public double StemX;
    public double SpeedMs, Zb, FroudeL, EntranceDeg;
    /// <summary>The bake's own grid: cells, spacing, and how long it took.</summary>
    public int GridX, GridY;
    public double GridDx, BakeMs;

    public double TexelX => (X1 - X0) / Width;
    public double TexelY => HalfY / Height;

    /// <summary>The whole mip chain as RG16F (η, |∇η|²), level by level, into <paramref name="into"/>
    /// (<see cref="PackedBytes"/> long): each level the box average of the one above (both channels are linear, so
    /// those are the right averages). <paramref name="scratch"/> (2·Width·Height floats) holds a level while the next
    /// is made.</summary>
    public void Pack(byte[] into, float[] scratch)
    {
        var dst = MemoryMarshal.Cast<byte, Half>(into.AsSpan());
        int w = Width, h = Height, off = 0;
        for (int i = 0; i < w * h; i++)
        {
            scratch[2 * i] = Eta[i];
            scratch[2 * i + 1] = Grad2[i];
        }
        for (int level = 0; level < Levels; level++)
        {
            for (int i = 0; i < 2 * w * h; i++)
                dst[off + i] = (Half)scratch[i];
            off += 2 * w * h;
            if (level == Levels - 1)
                break;
            var (w2, h2) = LevelSize(level + 1);
            // in place: the next level's texel (r, q) is written after every texel it reads from is read, since
            // 2·(r·w2 + q) <= 2·(2r·w + 2q) and both walk forward
            for (int r = 0; r < h2; r++)
                for (int q = 0; q < w2; q++)
                    for (int ch = 0; ch < 2; ch++)
                    {
                        int r0 = Math.Min(2 * r, h - 1), r1 = Math.Min(2 * r + 1, h - 1), q0 = Math.Min(2 * q, w - 1), q1 = Math.Min(2 * q + 1, w - 1);
                        scratch[2 * (r * w2 + q) + ch] = 0.25f * (scratch[2 * (r0 * w + q0) + ch] + scratch[2 * (r0 * w + q1) + ch]
                            + scratch[2 * (r1 * w + q0) + ch] + scratch[2 * (r1 * w + q1) + ch]);
                    }
            (w, h) = (w2, h2);
        }
    }

    /// <summary>The packed chain's size in bytes.</summary>
    public static int PackedBytes => LevelOffset(Levels);

    /// <summary>Where a level starts in the packed chain, bytes.</summary>
    public static int LevelOffset(int level)
    {
        int off = 0;
        for (int l = 0; l < level; l++)
        {
            var (w, h) = LevelSize(l);
            off += 4 * w * h;
        }
        return off;
    }

    public static (int W, int H) LevelSize(int level) => (Math.Max(Width >> level, 1), Math.Max(Height >> level, 1));
}

/// <summary>The steady Kelvin wave field of a hull at one speed (docs/visuals/wakes.md K1; research/vfx/wake_bake_ref_v2.py
/// <c>bake2</c>, its height half): a thin-ship source q = U·∂m/∂x on the waterplane m, the steady linear free surface by
/// one forward and one inverse FFT in the ship's frame, with Rayleigh damping (waves only astern) and the draught's
/// attenuation; the stem's crest scaled to Noblesse's bow-wave height; the hull zeroed, the field faded astern and at the
/// crop's edges. The foam half of the research's bake is left out. Pure CPU, deterministic; the scratch is reused.</summary>
public static class WakeBake
{
    const double G = 9.81;

    /// <summary>The bake's grid: at most this many cells a side, and the hull resolved to L/80 where that fits.</summary>
    public const int MaxCells = 1024;
    const double CellsPerLength = 80;

    /// <summary>The waves resolved too: at least this many cells to the transverse wavelength 2πU²/g. Sized by the hull
    /// alone, a slow big ship's short waves fell under the grid and its smoothing (bismarck at 10 kn: 17 m waves on
    /// 2.6 m cells, its field all but flat: the user's "a spawned ship gets no wave field", 2026-10-15).</summary>
    const double CellsPerWave = 12;

    /// <summary>Rayleigh damping, as a fraction of g/U: enforces waves astern, and fades the far wedge before it wraps
    /// round the grid's back edge to show beside the bow. Slow, the grid is sized by the length and the wrap is far off,
    /// so it is light and the Kelvin arms keep their reach; fast, the grid is sized by the waves and the wrap comes
    /// close, so it is heavier (the research's 0.08 showed streaks at 39 kn; 0.3 throughout erased the arms at 16).</summary>
    const double DampingSlow = 0.12, DampingFast = 0.3, DampingFromFr = 0.3, DampingToFr = 0.55;

    /// <summary>Slow, a damping set per wave (as g/U) kills the field within a fraction of the hull: a slow ship is many
    /// wavelengths long (bismarck at 10 kn: 14), so its bow's waves were gone before amidships. Under
    /// <see cref="SlowToFr"/> the damping is held to a decay over about this many lengths instead (ε = U/(n·L)), wholly
    /// under <see cref="SlowFromFr"/>; from there up the per-wave damping stands as it was (the wrap needs it).</summary>
    const double DecayLengths = 2, SlowFromFr = 0.15, SlowToFr = 0.3;

    /// <summary>The linear model overshoots at a transom and at high Froude (a trough of 10 m beside a destroyer at
    /// 39 kn, research §4): η is limited softly, A·tanh(η/A), at this many bow-wave heights.</summary>
    const double LimitZb = 1.25;

    /// <summary>The crop: this many lengths astern of the stern, and the share of the span ahead of the stem.</summary>
    public const double CropAsternL = 1.5, CropAheadSpan = 0.3;

    /// <summary>The fade astern, 1/(1 + behind/(FadeL·L)): the Kelvin arms read near the ship and soften further back.</summary>
    const double FadeL = 1.5;

    /// <summary>The crop's edges fade over this share of it, so a stamp's border never shows.</summary>
    const double EdgeShare = 0.1;

    /// <summary>Scratch for one baker at a time: the grids and the FFTs by size.</summary>
    public sealed class Scratch
    {
        internal float[] Re = [], Im = [], ColRe = [], ColIm = [], RowRe = [], RowIm = [];
        readonly Dictionary<int, Fft> ffts = [];

        internal Fft FftOf(int n)
        {
            if (!ffts.TryGetValue(n, out var f))
                ffts[n] = f = new Fft(n);
            return f;
        }

        internal void Ensure(int cells, int side)
        {
            if (Re.Length < cells)
                (Re, Im) = (new float[cells], new float[cells]);
            if (ColRe.Length < side)
                (ColRe, ColIm, RowRe, RowIm) = (new float[side], new float[side], new float[side], new float[side]);
        }
    }

    /// <summary>Noblesse's bow-wave height, m: Zb·g/U² = 2.2·tan β / (cos β·(1 + Fr_D)), Fr_D = U/√(gT) (research §2.3).</summary>
    public static double BowWaveHeight(double speedMs, double draughtM, double entranceDeg)
    {
        double beta = entranceDeg * Math.PI / 180, frD = speedMs / Math.Sqrt(G * draughtM);
        return 2.2 * speedMs * speedMs / G * Math.Tan(beta) / (Math.Cos(beta) * (1 + frD));
    }

    /// <param name="asternL">How far astern of the stern the crop reaches, lengths: the stamps' <see cref="CropAsternL"/>
    /// (their fade is done by then); longer for the tests that measure the far field's angles.</param>
    public static WakeField Bake(WakeHull hull, double speedMs, Scratch s, WakeField? into = null, double asternL = CropAsternL)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        double L = hull.LengthM, B = hull.BeamM, T = hull.DraughtM, U = Math.Max(speedMs, 0.5), xm = hull.MidX;
        double lambda = 2 * Math.PI * U * U / G, span = Math.Max(L, lambda);

        // the domain (research §2.4), x and y from the waterline's middle; cells fine enough for the hull and the waves.
        // Where that would pass MaxCells (slow: short waves) the domain astern shrinks first, to no less than the crop
        // and a length beyond it: slow, the damping (as g/U) is strong and the far wedge is gone before the wrap.
        double ahead = 0.5 * L + 0.6 * span, behind = 0.5 * L + 4 * span;
        double want = Math.Min(L / CellsPerLength, lambda / CellsPerWave);
        if ((ahead + behind) / want > MaxCells)
            behind = Math.Max(0.5 * L + (asternL + 1) * L, MaxCells * want - ahead);
        double cropHalf = 0.36 * (L + asternL * L + CropAheadSpan * span) + B;
        double halfW = Math.Max(0.45 * behind + B, 1.3 * cropHalf);
        int nx = Pow2(Math.Min((ahead + behind) / want, MaxCells));
        double dx = (ahead + behind) / nx;
        int ny = Pow2(Math.Min(2 * halfW / dx, MaxCells));
        s.Ensure(nx * ny, Math.Max(nx, ny));
        var (re, im) = (s.Re, s.Im);
        Array.Clear(re, 0, nx * ny);
        Array.Clear(im, 0, nx * ny);
        double X(int i) => -behind + i * dx;
        double Y(int j) => (j - ny / 2) * dx;

        // the waterplane, anti-aliased: per column, four sub-columns, each covering its rows exactly
        int jLo = ny, jHi = -1;
        for (int i = 0; i < nx; i++)
            for (int sub = 0; sub < 4; sub++)
            {
                double h = hull.ForcingAt(xm + X(i) + ((sub + 0.5) / 4 - 0.5) * dx);
                if (h <= 0)
                    continue;
                int r = (int)Math.Ceiling(h / dx) + 1;
                for (int j = Math.Max(ny / 2 - r, 0); j <= Math.Min(ny / 2 + r, ny - 1); j++)
                {
                    double y = Y(j), cover = Math.Min(y + 0.5 * dx, h) - Math.Max(y - 0.5 * dx, -h);
                    if (cover > 0)
                    {
                        re[j * nx + i] += (float)(0.25 * Math.Min(cover / dx, 1));
                        (jLo, jHi) = (Math.Min(jLo, j), Math.Max(jHi, j));
                    }
                }
            }

        // Two symmetries halve the work. The waterplane is real, so its spectrum is Hermitian: the columns kx > 0 are
        // the conjugates of kx < 0, and two real rows go through one complex FFT. And it is even across the track
        // (row j is row ny - j), as is the response, so η is too: only the starboard half is brought back.
        var fx = s.FftOf(nx);
        var fy = s.FftOf(ny);
        int half = nx / 2;

        // forward along x: the rows that hold the hull (the rest are zero), two real rows at a time
        for (int j = jLo; j <= jHi; j += 2)
        {
            int j2 = j + 1;
            Span<float> ra = re.AsSpan(j * nx, nx), ia = im.AsSpan(j * nx, nx);
            if (j2 <= jHi)
                re.AsSpan(j2 * nx, nx).CopyTo(ia);
            fx.Transform(ra, ia, false);
            if (j2 > jHi)
                continue;
            // Z = A + iB: A[k] = (Z[k] + conj Z[-k]) / 2, B[k] = (Z[k] - conj Z[-k]) / 2i
            Span<float> rb = re.AsSpan(j2 * nx, nx), ib = im.AsSpan(j2 * nx, nx);
            Span<float> tr = s.RowRe.AsSpan(0, nx), ti = s.RowIm.AsSpan(0, nx);
            for (int k = 0; k < nx; k++)
            {
                int nk = (nx - k) & (nx - 1);
                float zr = ra[k], zi = ia[k], wr = ra[nk], wi = ia[nk];
                (tr[k], ti[k]) = (0.5f * (zr + wr), 0.5f * (zi - wi));
                (rb[k], ib[k]) = (0.5f * (zi + wi), 0.5f * (wr - zr));
            }
            tr.CopyTo(ra);
            ti.CopyTo(ia);
        }
        // along y: the columns kx = 0 ... nx/2 (the rest are their conjugates)
        Columns(fy, re, im, nx, ny, half + 1, s, false);

        // the response, in place: η̂ = g·U·kx²·m̂·smooth·att / D, D = g|k| - U²kx² - i·ε·U·kx. The light smoothing
        // (σ ≈ 0.04 B, research §6, and at least 1.5 cells: the waves near the grid's Nyquist alias into streaks) and
        // q = U ∂m/∂x are taken here, free. The factor depends on |ky| alone: one for row j and row ny - j.
        double fr = Math.Clamp((U / Math.Sqrt(G * L) - DampingFromFr) / (DampingToFr - DampingFromFr), 0, 1);
        double ramp = fr * fr * (3 - 2 * fr), byWave = (DampingSlow + (DampingFast - DampingSlow) * ramp) * G / U;
        double slow = 1 - Math.Clamp((U / Math.Sqrt(G * L) - SlowFromFr) / (SlowToFr - SlowFromFr), 0, 1);
        slow = slow * slow * (3 - 2 * slow);
        double eps = byWave + (Math.Min(byWave, U / (DecayLengths * L)) - byWave) * slow;
        double sigma = Math.Max(1.5 * dx, 0.04 * B);
        double dkx = 2 * Math.PI / (nx * dx), dky = 2 * Math.PI / (ny * dx);
        var smoothX = s.RowRe.AsSpan(0, half + 1);
        for (int i = 0; i <= half; i++)
            smoothX[i] = (float)Math.Exp(-0.5 * sigma * sigma * (i * dkx) * (i * dkx));
        for (int j = 0; j <= ny / 2; j++)
        {
            double ky = j * dky, smoothY = Math.Exp(-0.5 * sigma * sigma * ky * ky);
            int jm = (ny - j) & (ny - 1);
            for (int i = 0; i <= half; i++)
            {
                double kx = i * dkx, k = Math.Sqrt(kx * kx + ky * ky);
                double fr2 = 0, fi2 = 0;
                if (k > 1e-9)
                {
                    // num / (dr + i·di)
                    double att = (1 - Math.Exp(-k * T)) / k;
                    double num = G * U * kx * kx * att * smoothX[i] * smoothY;
                    double dr = G * k - U * U * kx * kx, di = -eps * U * kx, den = dr * dr + di * di;
                    (fr2, fi2) = (num * dr / den, -num * di / den);
                }
                Mul(re, im, j * nx + i, fr2, fi2);
                if (jm != j)
                    Mul(re, im, jm * nx + i, fr2, fi2);
            }
        }

        // inverse: the same columns, then the starboard rows the crop needs, two at a time (each one's transform is
        // real, so Z = Pa + i·Pb comes back as ηa + i·ηb)
        var f = into ?? new WakeField();
        f.X0 = xm - 0.5 * L - asternL * L;
        f.X1 = xm + 0.5 * L + CropAheadSpan * span;
        f.HalfY = 0.36 * (f.X1 - f.X0) + B;
        Columns(fy, re, im, nx, ny, half + 1, s, true);
        int rLo = ny / 2;
        int rHi = Math.Clamp((int)Math.Ceiling(f.HalfY / dx) + ny / 2 + 2, rLo + 1, ny - 1);
        for (int j = rLo; j <= rHi; j += 2)
        {
            int j2 = Math.Min(j + 1, rHi);
            Span<float> ra = re.AsSpan(j * nx, nx), ia = im.AsSpan(j * nx, nx);
            Span<float> rb = re.AsSpan(j2 * nx, nx), ib = im.AsSpan(j2 * nx, nx);
            Span<float> tr = s.RowRe.AsSpan(0, nx), ti = s.RowIm.AsSpan(0, nx);
            for (int i = 0; i < nx; i++)
            {
                // the conjugate half of each row: P[nx - i] = conj P[i]
                int src = i <= half ? i : nx - i;
                float sg = i <= half ? 1 : -1;
                float ar = ra[src], ai = sg * ia[src], br = j2 != j ? rb[src] : 0, bi = j2 != j ? sg * ib[src] : 0;
                (tr[i], ti[i]) = (ar - bi, ai + br);
            }
            fx.Transform(tr, ti, true);
            tr.CopyTo(ra);
            if (j2 != j)
                ti.CopyTo(rb);
        }

        // η on the bake's grid, bilinear (re holds it, unscaled), into the crop's starboard half
        double Eta(double x, double y)
        {
            double gx = (x - xm + behind) / dx, gy = y / dx + ny / 2;
            int i = (int)Math.Floor(gx), j = (int)Math.Floor(gy);
            if (i < 0 || j < rLo || i >= nx - 1 || j >= rHi)
                return 0;
            double u = gx - i, v = gy - j;
            int c = j * nx + i;
            return (re[c] * (1 - u) + re[c + 1] * u) * (1 - v) + (re[c + nx] * (1 - u) + re[c + nx + 1] * u) * v;
        }
        const int W = WakeField.Width, H = WakeField.Height;
        double tx = f.TexelX, ty = f.TexelY;
        for (int r = 0; r < H; r++)
        {
            double y = (r + 0.5) * ty;
            for (int q = 0; q < W; q++)
                f.Eta[r * W + q] = (float)Eta(f.X0 + (q + 0.5) * tx, y);
        }

        // the stem's crest, positive and scaled to Zb: the highest water just off the hull round the stem
        double stem = xm + 0.5 * L, crest = 0, trough = 0;
        for (int r = 0; r < H; r++)
        {
            double y = (r + 0.5) * ty;
            if (y > B)
                break;
            for (int q = 0; q < W; q++)
            {
                double x = f.X0 + (q + 0.5) * tx;
                if (Math.Abs(x - stem) > 0.05 * L || y < hull.HalfAt(x))
                    continue;
                double e = f.Eta[r * W + q];
                (crest, trough) = (Math.Max(crest, e), Math.Min(trough, e));
            }
        }
        double sign = crest >= -trough ? 1 : -1, peak = Math.Max(crest, -trough);
        f.Zb = BowWaveHeight(U, T, hull.EntranceDeg);
        double scale = peak > 1e-12 ? sign * f.Zb / peak : 0;

        // shaping: nothing inside the hull (soft over a texel), faded astern and at the crop's edges (across, the outer
        // one: the inner is the track)
        for (int r = 0; r < H; r++)
        {
            double y = (r + 0.5) * ty, ey = Edge(H - r - 0.5, 2 * H);
            for (int q = 0; q < W; q++)
            {
                double x = f.X0 + (q + 0.5) * tx;
                double outside = Math.Clamp((y - hull.HalfAt(x)) / ty + 0.5, 0, 1);
                double back = Math.Max(xm - 0.5 * L - x, 0), fade = 1 / (1 + back / (FadeL * L));
                int c = r * W + q;
                double e = f.Eta[c] * scale, a = LimitZb * f.Zb;
                f.Eta[c] = (float)(a * Math.Tanh(e / a) * outside * fade * ey * Edge(Math.Min(q + 0.5, W - q - 0.5), W));
            }
        }

        // |∇η|², central differences: across the track the row under row 0 is row 0 mirrored; one-sided at the other
        // edges, where the fade has the field at nothing
        for (int r = 0; r < H; r++)
            for (int q = 0; q < W; q++)
            {
                int q0 = Math.Max(q - 1, 0), q1 = Math.Min(q + 1, W - 1);
                int r0 = Math.Max(r - 1, 0), r1 = Math.Min(r + 1, H - 1);
                double sx = (f.Eta[r * W + q1] - f.Eta[r * W + q0]) / ((q1 - q0) * tx);
                double sy = (f.Eta[r1 * W + q] - f.Eta[r0 * W + q]) / ((r == 0 ? 2 : r1 - r0) * ty);
                f.Grad2[r * W + q] = (float)(sx * sx + sy * sy);
            }

        f.StemX = stem;
        f.SpeedMs = U;
        f.FroudeL = U / Math.Sqrt(G * L);
        f.EntranceDeg = hull.EntranceDeg;
        (f.GridX, f.GridY, f.GridDx) = (nx, ny, dx);
        f.BakeMs = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        return f;
    }

    /// <summary>The fade at <paramref name="d"/> texels in from an edge of a side <paramref name="n"/> texels long.</summary>
    static double Edge(double d, int n)
    {
        double t = d / (EdgeShare * n);
        if (t >= 1)
            return 1;
        return t * t * (3 - 2 * t);
    }

    static int Pow2(double cells)
    {
        int n = 64;
        while (n < cells && n < MaxCells)
            n <<= 1;
        return n;
    }

    static void Mul(float[] re, float[] im, int c, double fr, double fi)
    {
        double a = re[c], b = im[c];
        re[c] = (float)(a * fr - b * fi);
        im[c] = (float)(a * fi + b * fr);
    }

    /// <summary>The first <paramref name="count"/> columns transformed along y.</summary>
    static void Columns(Fft f, float[] re, float[] im, int nx, int ny, int count, Scratch s, bool inverse)
    {
        Span<float> cr = s.ColRe.AsSpan(0, ny), ci = s.ColIm.AsSpan(0, ny);
        for (int i = 0; i < count; i++)
        {
            for (int j = 0; j < ny; j++)
                (cr[j], ci[j]) = (re[j * nx + i], im[j * nx + i]);
            f.Transform(cr, ci, inverse);
            for (int j = 0; j < ny; j++)
                (re[j * nx + i], im[j * nx + i]) = (cr[j], ci[j]);
        }
    }
}
