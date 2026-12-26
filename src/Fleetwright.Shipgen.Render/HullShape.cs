using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace Fleetwright.Shipgen.Render;

/// <summary>The deck's edge in a navy's shape (docs/visuals/sprite-rework.md, "Hulls"): the design's own planform, its
/// bow and stern moved, filled out or fined down by offsets from the end, and held inside a leeway. Drawing only: the
/// waterline, the hitboxes and the wakes keep the design's hull.</summary>
public static class HullShape
{
    /// <summary>One end. Offsets: distance from the drawn end over the beam, to how far the edge moves out (+) or in, metres;
    /// Tip: how far the end moves outward, metres; R: the nose's radius, metres. All for a 30 m beam, and scaled with it.
    /// Flat: cut square. Ram: the hull's own stem shows ahead of the shortened deck, down to the waterline.</summary>
    public sealed record End((double S, double M)[] Offsets, double Tip, double R, bool Flat = false, bool Ram = false);

    public static readonly OrderedDictionary<string, End> Bows = new(StringComparer.Ordinal)
    {
        ["straight"] = new([(0, 0), (.3, -.3), (.8, -.3), (1.4, 0)], 0, .35),                                   // an upright stem, fine straight sides
        ["plough"] = new([(0, 0), (.2, .4), (.6, .5), (1.2, .2), (1.8, 0)], -2.2, .9, Ram: true),               // the stem leaning forward to the waterline
        ["ram"] = new([(0, 0), (.15, .7), (.5, .9), (1.0, .5), (1.8, 0)], -4.0, 1.7, Ram: true),                // a short rounded deck, the beak ahead of it
        ["bluff"] = new([(0, 0), (.15, 1.0), (.5, 1.9), (1.0, 1.4), (1.7, .5), (2.4, 0)], 0, 2.2),              // upright and full
        ["clipper"] = new([(0, 0), (.12, .6), (.35, .5), (.8, -.4), (1.3, -.3), (2, 0)], 2.6, .7),              // raked, a hollow behind it
        ["atlantic"] = new([(0, 0), (.12, 1.0), (.35, 2.0), (.8, 1.8), (1.3, 1.0), (2.1, 0)], 3.6, 2.1),        // raked and flared, a wide round deck
        ["spoon"] = new([(0, 0), (.12, 1.2), (.35, 1.7), (.8, .9), (1.4, .2), (2, 0)], 1.0, 3.4),               // rounded right off
        ["needle"] = new([(0, 0), (.12, .2), (.4, -.9), (.9, -1.5), (1.4, -1.0), (1.9, .2), (2.5, .7), (3.2, 0)], 4.0, 1.0),   // a long narrow neck, then the shoulders
        ["wave"] = new([(0, 0), (.12, .8), (.35, .7), (.8, -.9), (1.3, -1.3), (1.8, -.4), (2.4, .5), (3, 0)], 3.0, 1.7),       // a flared head on a hollow neck
    };

    public static readonly OrderedDictionary<string, End> Sterns = new(StringComparer.Ordinal)
    {
        ["round"] = new([(0, 0)], 0, 0),                                                                        // the design's own
        ["oval"] = new([(0, -.6), (.1, -1.0), (.4, -1.1), (.9, -.5), (1.5, 0)], 1.2, 3.2),
        ["canoe"] = new([(0, -1.5), (.4, -1.5), (.9, -1.1), (1.6, 0)], 2.4, 1.3),                               // drawn out to a point
        ["counter"] = new([(0, .2), (.1, .4), (.4, -.5), (.9, -.7), (1.5, 0)], 1.6, 4.6),
        ["broad"] = new([(0, 1.2), (.1, 1.7), (.4, 1.4), (.9, .7), (1.6, 0)], .4, 8),
        ["transom"] = new([(0, 1.8), (.1, 1.9), (.4, 1.3), (.9, .6), (1.6, 0)], -3.4, 0, Flat: true),           // cut square
        ["narrow"] = new([(0, .2), (.1, .2), (.4, -.9), (.9, -1.2), (1.5, -.4), (2.2, 0)], -1.8, 0, Flat: true),   // a small square end on a waist
    };

    /// <summary>How far the edge may stand off the hull's own along the sides, metres.</summary>
    public static double OutM(double beam) => Math.Min(0.075 * beam, 2.0);
    public static double InM(double beam) => Math.Min(0.05 * beam, 1.5);
    /// <summary>How much further out over a flared bow, as a share of <see cref="OutM"/>.</summary>
    public const double FlareMore = 0.4;
    /// <summary>How far an end may move, metres.</summary>
    public static double TipM(double length) => Math.Min(0.018 * length, 4.0);
    /// <summary>At a casemate, a sponson or anything else standing on the side: the small parts' leeway.</summary>
    public const double PinM = 0.2;

    /// <summary>The hawse pipes: where along the deck and how far off the centreline, on the deck of whatever bow she has.</summary>
    public static (double X, double Y) Hawse(TopView v)
    {
        double x = v.Deck.X1 - (v.Dressing.HawseBack ?? 6.0), least = (v.Dressing.ChainX ?? x - 6) + 3;
        while (x > least && v.Deck.HalfWidth(x) < 2.0)
            x -= 0.25;
        return (x, Math.Max(v.Deck.HalfWidth(x) - 0.75, 0.5));
    }

    /// <summary>The bollards' places along the deck, each a pair by the edge: on the drawn deck, clear of the hawse pipes.</summary>
    public static IEnumerable<double> Bollards(TopView v)
    {
        double hawse = v.Dressing.ChainX is double c && c != 0 ? Hawse(v).X : double.NegativeInfinity;
        foreach (double b in v.Dressing.Bollards ?? [])
        {
            double x = Math.Clamp(b, v.Deck.X0 + 2, v.Deck.X1 - 2);
            yield return x > hawse - 2.6 && x < hawse + 1.6 ? hawse - 2.6 : x;
        }
    }

    /// <summary>What stands on the deck near its edge between X0 and X1, out to Y from the centreline: the edge stays outside
    /// it. Pinned, it stands on the side itself, and the edge stays by the hull's own.</summary>
    public readonly record struct Footing(double X0, double X1, double Y, bool Pinned);

    /// <summary>The view with its decks' edges in the look's shape (null: the design's own hull, for a carrier under her flight
    /// deck and a planing boat).</summary>
    public static TopView Of(TopView v, (string Bow, string Stern)? ends)
    {
        if (ends is not var (bowName, sternName) || v.FlightDeck != null)
            return v;
        var bow = Bows[bowName];
        var stern = Sterns[sternName];
        var foot = Footings(v);
        DeckForm Shaped(Planform p) => new(p, bow, stern, foot, v.WaterlineHalf);
        double foreTop = v.DeckM;
        var raised = v.RaisedDecks.Select(r =>
        {
            var side = Shaped(r.Side);
            double x0 = r.X0 < -side.L / 2 + 0.5 ? side.X0 : r.X0, x1 = r.X1 > side.L / 2 - 0.5 ? side.X1 : r.X1;
            if (x1 == side.X1)
                foreTop = Math.Max(foreTop, v.DeckM + r.Top);
            return r with { X0 = x0, X1 = x1, Side = side, Outline = side.Points(inset: Layout.RaisedInset, xMin: x0, xMax: x1) };
        }).ToList();
        var hull = Shaped(v.Hull);
        return v with
        {
            Hull = hull, Deck = ReferenceEquals(v.Deck, v.Hull) ? hull : Shaped(v.Deck), RaisedDecks = raised,
            Shades = [.. v.Shades.Select(Shaped)],
            Stem = bow.Ram ? new TopView.StemPart(v.Hull, hull.X1, foreTop) : null,
        };
    }

    /// <summary>What the deck's edge has to leave standing: every mount, house and gun of the hitboxes, and the boats and
    /// fittings laid out with them.</summary>
    public static List<Footing> Footings(TopView v)
    {
        var f = new List<Footing>();
        void Round(double x, double y, double r, double clear, bool pinned = false)
        {
            const int n = 8;
            for (int i = 0; i < n; i++)   // slices of the circle, so a turret lets the edge curve in ahead of it
            {
                double a = -r + 2 * r * i / n, b = -r + 2 * r * (i + 1) / n, near = Math.Min(Math.Abs(a), Math.Abs(b));
                f.Add(new(x + a, x + b, Math.Abs(y) + Math.Sqrt(r * r - near * near) + clear, pinned));
            }
        }
        foreach (var m in v.Mounts)
        {
            double r = v.TurretTypes[m.Type].R;
            if (m.Casemate)
                f.Add(new(m.X - r, m.X + r, m.Top <= 0.01 ? v.Hull.HalfWidth(m.X) : Math.Abs(m.Y) + Geometry.CasemateInset(v.TurretTypes[m.Type]), true));   // the side it fires out of
            else
                Round(m.X, m.Y, r, 0.25);
        }
        foreach (var b in v.Barbettes)
            Round(b.X, b.Y, b.R, 0.25);
        foreach (var a in v.AaMounts)
            Round(a.X, a.Y, a.R, 0.1);
        foreach (var b in v.Blocks.Select(b => b.Outline).Concat(v.Casings.Select(c => c.Outline)))
            for (int i = 0; i < b.Count; i++)
            {
                var (p, q) = (b[i], b[(i + 1) % b.Count]);
                const int n = 6;
                for (int k = 0; k < n; k++)
                {
                    double xa = p.X + (q.X - p.X) * k / n, xb = p.X + (q.X - p.X) * (k + 1) / n;
                    double ya = p.Y + (q.Y - p.Y) * k / n, yb = p.Y + (q.Y - p.Y) * (k + 1) / n;
                    f.Add(new(Math.Min(xa, xb), Math.Max(xa, xb), Math.Max(Math.Abs(ya), Math.Abs(yb)) + 0.2, false));
                }
            }
        foreach (var s in v.Sponsons)
            f.Add(new(s.X0, s.X1, Math.Max(Math.Abs(s.Y0), Math.Abs(s.Y1)), true));
        foreach (var (x, y, l, w) in (v.Dressing.Boats ?? []).Select(b => (b.X, b.Y, b.L, b.W)).Concat((v.Dressing.Fittings ?? []).Select(b => (b.X, b.Y, b.L, b.W)))
                     .Concat((v.Dressing.Hatches ?? []).Select(h => (h.X, h.Y, h.L, h.W))))
            f.Add(new(x - l / 2, x + l / 2, Math.Abs(y) + w / 2 + 0.1, false));
        return f;
    }

    /// <summary>A planform with its ends in the given shapes.</summary>
    sealed class DeckForm : Planform
    {
        const int N = 720;                 // stations, closer at the ends
        const double Tips = 0.35;          // of the beam: how far in from a tip its own leeway reaches
        const double Fair = 0.005;         // how the edge comes back from a footing: metres in a metre along squared
        readonly double x0, x1;
        readonly double[] xs = new double[N + 1], ws = new double[N + 1];

        public override double X0 => x0;
        public override double X1 => x1;

        public DeckForm(Planform b, End bow, End stern, List<Footing> foot, Func<double, double> waterline) : base(b.L, b.B)
        {
            double k = B / 30, tip = TipM(L);
            double fb = Math.Clamp(bow.Tip * Math.Sqrt(k), -tip, tip), ft = Math.Clamp(stern.Tip * Math.Sqrt(k), -tip, tip);
            // an end cut back stops short of what stands on it
            x1 = Math.Max(L / 2 + Math.Min(fb, 0), Math.Min(L / 2, foot.Select(f => f.X1 + 1.0).DefaultIfEmpty(0).Max())) + Math.Max(fb, 0);
            x0 = Math.Min(-L / 2 - Math.Min(ft, 0), Math.Max(-L / 2, foot.Select(f => f.X0 - 1.0).DefaultIfEmpty(0).Min())) - Math.Max(ft, 0);
            fb = x1 - L / 2;
            ft = -L / 2 - x0;
            double Base(double x) => x < -L / 2 || x > L / 2 ? 0 : b.HalfWidth(x);

            // how far in from the hull's own edge a station may come for what stands there or near it, and off it either way for
            // what stands on the side
            var own = new double[N + 1];
            var give = new double[N + 1];
            var pin = new double[N + 1];
            Rows free = new([.. foot.Where(f => !f.Pinned)], Base), pinned = new([.. foot.Where(f => f.Pinned)], Base);
            for (int i = 0; i <= N; i++)
            {
                xs[i] = x0 + (x1 - x0) * (1 - Math.Cos(Math.PI * i / N)) / 2;
                own[i] = Base(xs[i]);
                give[i] = free.Least(xs[i], own[i]);
                pin[i] = pinned.Least(xs[i], null);
            }
            double outM = OutM(B), inM = InM(B);
            for (int i = 0; i <= N; i++)
            {
                double x = xs[i];
                bool fore = x >= 0;
                var (w, slid) = AtEnd(fore ? bow : stern, fore ? x1 - x : x - x0, x, fore ? fb : -ft, k, Base);
                double base_ = own[i], away = Math.Min(x - x0, x1 - x);
                bool inside = x > -L / 2 && x < L / 2;
                w = SoftMin(w, Math.Max(base_, slid) + outM * (1 + FlareMore * Math.Clamp(1 - (x1 - x) / (0.6 * B), 0, 1)), 2.4 * k);
                if (inside)
                    w = -SoftMin(-w, inM + Loose(away) - base_, 0.8 * k);
                ws[i] = Math.Max(w, 0);
            }
            Smooth();
            for (int i = 0; i <= N; i++)
            {
                double x = xs[i], away = Math.Min(x - x0, x1 - x);
                if (!(x > -L / 2 && x < L / 2))
                    continue;
                double u = Math.Clamp(away / (0.25 * B), 0, 1);   // the deck covers the waterline, but for the very tips
                ws[i] = -SoftMin(-ws[i], -Math.Min(waterline(x), own[i]) * Math.Sqrt(u * (2 - u)), Math.Min(1.6 * k, away));
                if (away > 0)
                    ws[i] = Math.Max(ws[i], own[i] - give[i]);
                double p = pin[i] + Loose(away);
                double soft = Math.Min(2 * p, 1.6 * k);
                ws[i] = -SoftMin(-SoftMin(ws[i], own[i] + p, soft), p - own[i], soft);
            }
        }

        /// <summary>Footings four at a time: their ends, how far out they stand, and the room off the hull's edge at each end.</summary>
        sealed class Rows
        {
            readonly double[] x0, x1, y, aft, fore;

            public Rows(Footing[] foot, Func<double, double> edge)
            {
                int n = (foot.Length + 3) / 4 * 4;
                (x0, x1, y, aft, fore) = (new double[n], new double[n], new double[n], new double[n], new double[n]);
                for (int j = 0; j < n; j++)
                {
                    var f = foot[Math.Min(j, foot.Length - 1)];   // short of four: the last again
                    (x0[j], x1[j], y[j], aft[j], fore[j]) = (f.X0, f.X1, f.Y, Math.Max(edge(f.X0) - f.Y, 0), Math.Max(edge(f.X1) - f.Y, 0));
                }
            }

            /// <summary>The least any of them leaves the edge at x to come in by: its room there (PinM for the pinned, own null),
            /// and Fair of the distance to it squared.</summary>
            [MethodImpl(MethodImplOptions.AggressiveOptimization)]
            public double Least(double x, double? own)
            {
                Vector256<double> at = Vector256.Create(x), zero = Vector256<double>.Zero, fair = Vector256.Create(Fair), o = Vector256.Create(own ?? 0), pin = Vector256.Create(PinM);
                var least = Vector256.Create(double.PositiveInfinity);
                for (int j = 0; j < x0.Length; j += 4)
                {
                    Vector256<double> a = Vector256.LoadUnsafe(ref x0[j]), b = Vector256.LoadUnsafe(ref x1[j]);
                    var d = Vector256.Max(zero, Vector256.Max(a - at, at - b));
                    var room = own == null ? pin
                        : Vector256.ConditionalSelect(Vector256.LessThan(at, a), Vector256.LoadUnsafe(ref aft[j]),
                            Vector256.ConditionalSelect(Vector256.GreaterThan(at, b), Vector256.LoadUnsafe(ref fore[j]), Vector256.Max(o - Vector256.LoadUnsafe(ref y[j]), zero)));
                    least = Vector256.Min(least, room + fair * d * d);
                }
                return Math.Min(Math.Min(least.GetElement(0), least.GetElement(1)), Math.Min(least.GetElement(2), least.GetElement(3)));
            }
        }

        /// <summary>The edge at d from a drawn end that stands `moved` along x from the hull's own: the hull's edge slid to it (the slide
        /// fading out over 1.6 beams), its offset, and the nose rounded off.</summary>
        (double W, double Slid) AtEnd(End e, double d, double x, double moved, double k, Func<double, double> hull)
        {
            double off = Offset(e.Offsets, d / B) * k, t = Math.Clamp(d / (1.6 * B), 0, 1);
            double slid = e.Flat ? hull(x) : hull(Math.Clamp(x - moved * (1 - t * t * (3 - 2 * t)), -L / 2, L / 2));
            double w = Math.Max(slid + off, 0);
            if (e.Flat)
            {
                double r = 1.3 * k;   // the quarter's corner
                return (d < r ? Math.Min(w, w - (r - Math.Sqrt(r * r - (r - d) * (r - d)))) : w, slid);
            }
            double R = e.R * k;
            if (R > 0)   // the side closed in an ellipse, filled out by a circle's start that dies away into it
            {
                double u = Math.Clamp(d / R, 0, 1);
                w = Math.Sqrt(w * w * u * (2 - u) + 2 * R * d * Math.Exp(-d / (2.2 * R)));
            }
            return (w, slid);
        }

        /// <summary>How much further an edge may stray this far from a tip, metres: a tip moves by up to TipM, and the sides' limits close
        /// in from it over a third of the beam.</summary>
        double Loose(double away)
        {
            double t = 1 - Math.Clamp(away / (Tips * B), 0, 1);
            return 2 * TipM(L) * t * t;
        }

        /// <summary>The smaller of two, blended over k metres where they cross (never above either).</summary>
        static double SoftMin(double a, double b, double k)
        {
            double h = k > 0 ? Math.Max(k - Math.Abs(a - b), 0) / k : 0;
            return Math.Min(a, b) - h * h * k / 4;
        }

        static double Offset((double S, double M)[] o, double s)
        {
            if (s <= o[0].S)
                return o[0].M;
            for (int i = 1; i < o.Length; i++)
                if (s < o[i].S)
                    return o[i - 1].M + (o[i].M - o[i - 1].M) * (s - o[i - 1].S) / (o[i].S - o[i - 1].S);
            return o[^1].M;
        }

        /// <summary>The offsets' corners faired, the very ends left as they are.</summary>
        void Smooth()
        {
            double[] kernel = [1, 2, 3, 4, 3, 2, 1];
            for (int round = 0; round < 3; round++)
            {
                var was = (double[])ws.Clone();
                for (int i = 0; i <= N; i++)
                {
                    double t = Math.Clamp((Math.Min(i, N - i) - 24) / 24.0, 0, 1), sum = 0;
                    if (t == 0)
                        continue;
                    for (int j = -3; j <= 3; j++)
                        sum += kernel[j + 3] * was[i + j];
                    ws[i] = was[i] * (1 - t) + sum / 16 * t;
                }
            }
        }

        public override double HalfWidth(double x)
        {
            if (x < x0 || x > x1)
                return 0;
            int i = Math.Clamp((int)(Math.Acos(Math.Clamp(1 - 2 * (x - x0) / (x1 - x0), -1, 1)) / Math.PI * N), 0, N - 1);
            double t = Math.Clamp((x - xs[i]) / (xs[i + 1] - xs[i]), 0, 1);
            return ws[i] + (ws[i + 1] - ws[i]) * t;
        }

        /// <summary>A true parallel: the outline every point of which is inset metres inside, at a square end too.</summary>
        public override double HalfWidthInside(double x, double inset)
        {
            if (inset <= 0)
                return HalfWidth(x) - inset;
            if (x - inset < x0 || x + inset > x1)
                return 0;
            double w = double.PositiveInfinity;
            const int n = 6;
            for (int i = -n; i <= n; i++)
            {
                double u = Math.Sin(Math.PI / 2 * i / n);
                w = Math.Min(w, HalfWidth(x + inset * u) - inset * Math.Sqrt(1 - u * u));
            }
            return w;
        }
    }
}
