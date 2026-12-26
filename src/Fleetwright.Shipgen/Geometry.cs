namespace Fleetwright.Shipgen;

/// <summary>A point in ship-local metres; written as [x, y].</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(PtConverter))]
public readonly record struct Pt(double X, double Y)
{
    public static implicit operator Pt((double X, double Y) t) => new(t.X, t.Y);
}

/// <summary>AA mounts: tub radius, barrels, barrel length, barrel width and barrel spacing in metres, and the gun.</summary>
public sealed record AAMount(double R, long Barrels, double BarrelLen, double BarrelW, double Spacing, double CalibreMm,
    double CalibreLength);

/// <summary>Turret-local polygons: the body, extra parts and each barrel.</summary>
public sealed class TurretShapes
{
    public List<Pt> Body = [];
    public List<List<Pt>> Parts = [];
    public List<List<Pt>> Barrels = [];
}

/// <summary>geometry: the SAME functions produce the sprite outlines and the hitboxes. Coordinates are metres; turret
/// shapes are turret-local (pivot at 0, 0, barrels along +x).</summary>
public static class Geometry
{
    // ------------------------------------------------------------------ primitives

    /// <summary>Clamp corner radii exactly the way the SVG renderer does.</summary>
    public static (double Rf, double Rb) RrectClamped(double x0, double y0, double x1, double y1, double rf = 0.0,
        double rb = 0.0)
    {
        double h = (y1 - y0) / 2;
        double halfLen = (x1 - x0) / 2;
        return (Math.Min(rf, Math.Min(h, halfLen)), Math.Min(rb, Math.Min(h, halfLen)));
    }

    /// <summary>Rounded rectangle (front corners radius rf at +x, back corners rb at -x) as a polygon.</summary>
    public static List<Pt> RrectPolygon(double x0, double y0, double x1, double y1, double rf = 0.0, double rb = 0.0,
        int seg = 8)
    {
        (rf, rb) = RrectClamped(x0, y0, x1, y1, rf, rb);
        var pts = new List<Pt>();

        void Arc(double cx, double cy, double r, int a0, int a1)
        {
            if (r <= 1e-9)
            {
                pts.Add(new Pt(cx, cy));
                return;
            }
            for (int i = 0; i <= seg; i++)
            {
                double a = double.DegreesToRadians(a0 + (double)((a1 - a0) * i) / seg);
                pts.Add(new Pt(cx + r * Maths.Cos(a), cy + r * Maths.Sin(a)));
            }
        }

        Arc(x1 - rf, y0 + rf, rf, -90, 0);
        Arc(x1 - rf, y1 - rf, rf, 0, 90);
        Arc(x0 + rb, y1 - rb, rb, 90, 180);
        Arc(x0 + rb, y0 + rb, rb, 180, 270);
        return pts;
    }

    /// <summary>A superstructure block's outline: its own polygon when it has one, else its rounded rectangle.</summary>
    public static List<Pt> BlockOutline(Block b) =>
        b.Points is { Count: > 0 } pts ? [.. pts] : RrectPolygon(b.X0, b.Y - b.W / 2, b.X1, b.Y + b.W / 2, b.Rf, b.Rb);

    /// <summary>Area and centroid x of a simple polygon.</summary>
    public static (double Area, double Cx) PolygonCentroid(IReadOnlyList<Pt> pts)
    {
        double a = 0.0, cx = 0.0;
        int n = pts.Count;
        for (int i = 0; i < n; i++)
        {
            var (x0, y0) = pts[i];
            var (x1, y1) = pts[(i + 1) % n];
            double c = x0 * y1 - x1 * y0;
            a += c;
            cx += (x0 + x1) * c;
        }
        return (Math.Abs(a) / 2, a != 0 ? cx / (3 * a) : pts.Select(p => p.X).Sum() / n);
    }

    /// <summary>Sutherland-Hodgman: the part of polygon pts inside the convex polygon clip (either winding).</summary>
    public static List<Pt> ClipConvex(IReadOnlyList<Pt> pts, IReadOnlyList<Pt> clip)
    {
        int m = clip.Count;
        double area2 = 0.0;
        for (int i = 0; i < m; i++)
            area2 += clip[i].X * clip[(i + 1) % m].Y - clip[(i + 1) % m].X * clip[i].Y;
        double sgn = area2 > 0 ? 1.0 : -1.0;
        // clipped against each edge in turn, back and forth between two scratch lists
        using var _r = Scratch<Pt>.Rent(out var result);
        using var _s = Scratch<Pt>.Rent(out var src);
        for (int i = 0; i < pts.Count; i++)
            result.Add(pts[i]);
        for (int ci = 0; ci < m; ci++)
        {
            if (result.Count == 0)
                break;
            var (ax, ay) = clip[ci];
            var (bx, by) = clip[(ci + 1) % m];
            double Side(Pt p) => sgn * ((bx - ax) * (p.Y - ay) - (by - ay) * (p.X - ax));
            (src, result) = (result, src);
            result.Clear();
            int n = src.Count;
            for (int i = 0; i < n; i++)
            {
                var p = src[i];
                var q = src[(i + 1) % n];
                double sp = Side(p), sq = Side(q);
                if (sp >= 0)
                    result.Add(p);
                if ((sp >= 0) != (sq >= 0))
                {
                    double t = sp / (sp - sq);
                    result.Add(new Pt(p.X + t * (q.X - p.X), p.Y + t * (q.Y - p.Y)));
                }
            }
        }
        return SimplifyPolygon(result);
    }

    /// <summary>Drop repeated and collinear vertices.</summary>
    public static List<Pt> SimplifyPolygon(IReadOnlyList<Pt> pts, double tol = 1e-3)
    {
        var result = new List<Pt>(pts.Count);
        for (int i = 0; i < pts.Count; i++)
        {
            var p = pts[i];
            if (result.Count == 0 || Math.Abs(p.X - result[^1].X) > tol || Math.Abs(p.Y - result[^1].Y) > tol)
                result.Add(p);
        }
        if (result.Count > 1 && Math.Abs(result[0].X - result[^1].X) <= tol && Math.Abs(result[0].Y - result[^1].Y) <= tol)
            result.RemoveAt(result.Count - 1);
        // drops the first collinear vertex, again and again. The vertices before the one dropped kept their neighbours
        // and stay, so the next search starts just before it (from 0 if the last went, as vertex 0's neighbour changed)
        int start = 0;
        while (result.Count > 3)
        {
            int n = result.Count, hit = -1;
            for (int i = start; i < n && hit < 0; i++)
            {
                var a = result[(i - 1 + n) % n];
                var b = result[i];
                var c = result[(i + 1) % n];
                if (Math.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X)) <=
                    tol * Math.Max(1.0, double.Hypot(c.X - a.X, c.Y - a.Y)))
                    hit = i;
            }
            if (hit < 0)
                break;
            result.RemoveAt(hit);
            start = hit == n - 1 ? 0 : Math.Max(hit - 1, 0);
        }
        return result;
    }

    /// <summary>A fire-control director facing ahead: its outline (the hitbox) and the parts it is drawn from.</summary>
    public static (List<Pt> Outline, List<Pt> Hood, List<Pt>? Tube, List<List<Pt>> Ends) DirectorParts(double x, double y,
        double l, double w, double rangefinderM)
    {
        if (rangefinderM == 0)
        {
            var tub = CirclePolygon(x, y, Math.Min(l, w) / 2, 16);
            return (tub, tub, null, []);
        }
        double x0 = x - l / 2, x1 = x + l / 2;
        double hh = Math.Min(w, l * 1.15) / 2;
        double cf = 0.35 * hh, cb = 0.1 * hh;
        double rx = x - 0.12 * l, tw = Math.Max(0.4, 0.14 * l);
        double el = Math.Min(0.9, 0.3 * l), ew = 1.7 * tw;
        double ye = w / 2 - ew;
        if (ye <= hh)
        {
            hh = w / 2;
            List<Pt> h0 =
            [
                new(x1, y - hh + cf), new(x1, y + hh - cf), new(x1 - cf, y + hh), new(x0 + cb, y + hh),
                new(x0, y + hh - cb), new(x0, y - hh + cb), new(x0 + cb, y - hh), new(x1 - cf, y - hh),
            ];
            return (h0, h0, null, []);
        }
        Pt[] half =
        [
            new(x1, hh - cf), new(x1 - cf, hh), new(rx + tw / 2, hh), new(rx + tw / 2, ye), new(rx + el / 2, ye),
            new(rx + el / 2, w / 2), new(rx - el / 2, w / 2), new(rx - el / 2, ye), new(rx - tw / 2, ye),
            new(rx - tw / 2, hh), new(x0 + cb, hh), new(x0, hh - cb),
        ];
        var outline = half.Select(p => new Pt(p.X, y + p.Y)).Concat(half.Reverse().Select(p => new Pt(p.X, y - p.Y))).ToList();
        List<Pt> hood =
        [
            new(x1, y - hh + cf), new(x1, y + hh - cf), new(x1 - cf, y + hh), new(x0 + cb, y + hh), new(x0, y + hh - cb),
            new(x0, y - hh + cb), new(x0 + cb, y - hh), new(x1 - cf, y - hh),
        ];
        List<Pt> tube = [new(rx - tw / 2, y - ye), new(rx + tw / 2, y - ye), new(rx + tw / 2, y + ye), new(rx - tw / 2, y + ye)];
        var ends = new List<List<Pt>>();
        foreach (int s in new[] { 1, -1 })
            ends.Add([new(rx - el / 2, y + s * ye), new(rx + el / 2, y + s * ye), new(rx + el / 2, y + s * w / 2),
                      new(rx - el / 2, y + s * w / 2)]);
        return (outline, hood, tube, ends);
    }

    public static List<Pt> CirclePolygon(double cx, double cy, double r, int seg = 32)
    {
        var pts = new List<Pt>(seg);
        CirclePolygon(cx, cy, r, seg, pts);
        return pts;
    }

    /// <summary>CirclePolygon, appended to `into`.</summary>
    public static void CirclePolygon(double cx, double cy, double r, int seg, List<Pt> into)
    {
        for (int i = 0; i < seg; i++)
            into.Add(new Pt(cx + r * Maths.Cos(2 * Math.PI * i / seg), cy + r * Maths.Sin(2 * Math.PI * i / seg)));
    }

    public static List<Pt> RotateTranslate(IEnumerable<Pt> pts, double deg, double tx, double ty)
    {
        double c = Maths.Cos(double.DegreesToRadians(deg)), s = Maths.Sin(double.DegreesToRadians(deg));
        return pts.Select(p => new Pt(tx + p.X * c - p.Y * s, ty + p.X * s + p.Y * c)).ToList();
    }

    public static bool PointInPolygon(double x, double y, IReadOnlyList<Pt> pts)
    {
        if (pts is List<Pt> list)
            return PointInPolygon(x, y, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list));
        return PointInPolygon(x, y, pts as Pt[] ?? [.. pts]);
    }

    public static bool PointInPolygon(double x, double y, ReadOnlySpan<Pt> pts)
    {
        bool inside = false;
        if (pts.IsEmpty)
            return false;
        // an edge at a time, the last point to the first first of all (the order doesn't matter: each crossing turns the answer over)
        double x1 = pts[^1].X, y1 = pts[^1].Y;
        foreach (ref readonly var p in pts)
        {
            double x2 = p.X, y2 = p.Y;
            if (y1 > y != y2 > y && x < x1 + (y - y1) * (x2 - x1) / (y2 - y1))
                inside = !inside;
            (x1, y1) = (x2, y2);
        }
        return inside;
    }

    public static readonly IReadOnlyDictionary<string, AAMount> AaCfg = new Dictionary<string, AAMount>(StringComparer.Ordinal)
    {
        ["quad40"] = new(2.0, 4, 2.8, 0.17, 0.42, 40.0, 56.0),
        ["twin40"] = new(1.5, 2, 2.6, 0.17, 0.5, 40.0, 56.0),
        ["single20"] = new(0.75, 1, 1.7, 0.12, 0.0, 20.0, 70.0),
    };

    /// <summary>The midship section's fullness for a block coefficient (Kerlen's fit), kept to a sane range.</summary>
    public static double MidshipCoefficient(double cb) => Math.Min(0.995, Math.Max(0.6, 1.006 - 0.0056 * Maths.Pow(cb, -3.56)));

    /// <summary>The share of its box that a quadrant (y / b) ** p + s ** q = 1 fills.</summary>
    public static double SuperellipseFill(double p, double q) =>
        SpecialFunctions.Gamma(1 + 1 / p) * SpecialFunctions.Gamma(1 + 1 / q) / SpecialFunctions.Gamma(1 + 1 / p + 1 / q);

    // ------------------------------------------------------------------ turret types

    /// <summary>Size a turret from its guns: (type id, type).</summary>
    public static (string Id, TurretType T) MakeTurretType(double calMm, double calLen, int n, string kind = "auto")
    {
        double cal = calMm / 1000.0;
        double spacing = n > 1 ? Math.Max(cal * 6.5, 0.9 + cal * 3.0) : 0.0;
        double width = (n - 1) * spacing + cal * 15.0 + 1.5;
        double r = width / 1.7;
        if (kind == "auto")
            kind = Housings.Shape(Housings.Suggest(calMm));
        string tid = $"t{n}x{Math.Round(calMm)}L{Math.Round(calLen)}" + (kind is "bb" or "dp" ? "" : "_" + kind);
        return (tid, new TurretType
        {
            Desc = $"{n} x {calMm}mm/{calLen}", Shape = kind, R = Math.Round(r, 3), Barrels = n, BarrelLen = Math.Round(cal * calLen, 3),
            BarrelW = Math.Round(Math.Max(cal * 2.3, 0.18), 3), Spacing = Math.Round(spacing, 3), CalibreMm = calMm, CalibreLength = calLen,
            Centered = kind == "torp" ? true : null, Barbette = kind is "torp" or "open" or "casemate" ? false : null,
        });
    }

    /// <summary>MakeTurretType for a battery, carrying its rounds_per_gun when it gives one, its mean shell mass, and its
    /// turrets' rangefinder where its gunhouses can hold one (bb, dp; the type's id says so).</summary>
    public static (string Id, TurretType T) BatteryType(BatteryInput b, string kind = "auto")
    {
        var (tid, t) = MakeTurretType(b.CalibreMm!.Value, b.CalibreLength!.Value, b.Barrels!.Value, kind == "auto" ? Housings.Shape(Housings.Of(b)) : kind);
        double? rf = b.RangefinderM is > 0 && t.Shape is "bb" or "dp" ? b.RangefinderM : null;
        return (rf is { } base_ ? FormattableString.Invariant($"{tid}_rf{base_:0.#}") : tid,
            t with { RoundsPerGun = b.RoundsPerGun, ShellKg = b.ShellKg, RangefinderM = rf });
    }

    public static (string Id, TurretType T) MakeTorpedoType(int n, bool fixed_ = false)
    {
        if (fixed_)
            return ($"tube{n}x533", new TurretType
            {
                Desc = $"{n} x 533mm fixed torpedo tube{(n > 1 ? "s" : "")}", Shape = "tube", R = 0.55, Barrels = n, BarrelLen = 7.2,
                BarrelW = 0.55, Spacing = 0.75, Centered = true, Barbette = false, FixedTube = true, CalibreMm = 533.0,
            });
        return ($"torp{n}x533", new TurretType
        {
            Desc = $"{n} x 533mm torpedo tubes", Shape = "torp", R = 1.9, Barrels = n, BarrelLen = 7.6, BarrelW = 0.55, Spacing = 0.66,
            Centered = true, Barbette = false, CalibreMm = 533.0,
        });
    }

    static readonly Dictionary<string, double> BarrelRoot = new() { ["bb"] = 0.5, ["dp"] = 0.3, ["open"] = -0.3, ["casemate"] = 0.0 };
    public const double CasemateShield = 0.55;

    /// <summary>A casemate's shield radius: 0.55 r, but never narrower than its barrels and 0.3 m either side.</summary>
    public static double CasemateShieldR(double r, long n, double spacing, double barrelW) =>
        Math.Max(CasemateShield * r, (n - 1) / 2.0 * spacing + barrelW / 2 + 0.3);

    public static double CasemateShieldR(TurretType t) => CasemateShieldR(t.R, t.Barrels, t.Spacing, t.BarrelW);
    static readonly Dictionary<string, double> BarrelShownK = new() { ["bb"] = 0.8, ["dp"] = 0.8, ["casemate"] = 0.5 };

    /// <summary>How far inside the ship's side (or its housing's wall) a casemate gun's pivot is: its shield's radius, so the
    /// shield's face is flush with the side and only the barrel stands out of it.</summary>
    public static double CasemateInset(TurretType t) => CasemateShieldR(t);

    /// <summary>The barrel's length ahead of its root. A casemate gun shows half of it outside the side, trained abeam.</summary>
    public static double BarrelShown(TurretType t) => BarrelShown(t.Shape, t.R, t.Barrels, t.BarrelLen, t.BarrelW, t.Spacing);

    static double BarrelShown(string shape, double r, long n, double bl, double bw, double sp) =>
        bl * (BarrelShownK.TryGetValue(shape, out var k) ? k : 1.0) + (shape == "casemate" && bl > 0 ? CasemateShieldR(r, n, sp, bw) : 0);

    /// <summary>How far ahead of the mount's pivot its muzzles are, as drawn (the barrels' polygons' far end): where a
    /// gun's flash starts (docs/visuals/muzzle-flashes.md). 0 for torpedo mounts.</summary>
    public static double BarrelTip(TurretType t) =>
        BarrelRoot.TryGetValue(t.Shape, out var root) ? root * t.R + BarrelShown(t) : 0;

    // turret_shapes is a pure function of these values; each thread memoises its own (no shared mutable state)
    [ThreadStatic] static Dictionary<(string, double, long, double, double, double, double), (TurretShapes Shapes, double Reach, double Inscribed)>? shapeCache;

    static (TurretShapes Shapes, double Reach, double Inscribed) ShapesAndReach(TurretType t, double? barrelLen = null)
    {
        var key = (t.Shape, t.R, t.Barrels, barrelLen ?? t.BarrelLen, t.BarrelW, t.Spacing, t.RangefinderM ?? 0.0);
        shapeCache ??= [];
        if (!shapeCache.TryGetValue(key, out var v))
        {
            var sh = MakeShapes(key.Item1, key.Item2, key.Item3, key.Item4, key.Item5, key.Item6, key.Item7);
            double reach = double.NaN;
            bool first = true;
            foreach (var p in sh.Body.Concat(sh.Parts.Concat(sh.Barrels).SelectMany(q => q)))
            {
                double d = double.Hypot(p.X, p.Y);
                if (first || d > reach)
                    reach = d;
                first = false;
            }
            if (first)
                throw new InvalidOperationException("a turret with no outline");
            // the body's inscribed radius about the pivot: the circle it covers at any training angle
            double ins = double.PositiveInfinity;
            for (int i = 0; i < sh.Body.Count; i++)
                ins = Math.Min(ins, SegmentDistance(sh.Body[i], sh.Body[(i + 1) % sh.Body.Count]));
            shapeCache[key] = v = (sh, reach, ins);
        }
        return v;
    }

    /// <summary>Polygons (turret-local) for the turret body, extra parts and each barrel. Shared: don't modify.</summary>
    public static TurretShapes TurretShapesOf(TurretType t) => ShapesAndReach(t).Shapes;

    /// <summary>How far inside the gunhouse a barbette stands, so its open top is covered at any training angle.</summary>
    const double BarbetteFit = 0.97;

    /// <summary>A barbette's radius: 0.95 r, but never beyond the gunhouse over it (a bb body's flat faces are at
    /// 0.85 r, a dp's sides at 0.72 r), so a shell can't fall past the gunhouse into the barbette's open top.</summary>
    public static double BarbetteR(TurretType t) => Math.Min(0.95 * t.R, BarbetteFit * ShapesAndReach(t).Inscribed);

    /// <summary>The distance from the origin to the segment ab.</summary>
    static double SegmentDistance(Pt a, Pt b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, l2 = dx * dx + dy * dy;
        double f = l2 > 0 ? Math.Clamp(-(a.X * dx + a.Y * dy) / l2, 0.0, 1.0) : 0.0;
        return double.Hypot(a.X + f * dx, a.Y + f * dy);
    }

    /// <summary>A gunhouse rangefinder's hood across the rear (bb at -0.66..-0.48 r, dp likewise): its tube's base and an
    /// end hood each side, so the bar spans the base + 0.5 m (fire-control.md F4b).</summary>
    static List<Pt> RangefinderBar(double r, double baseM)
    {
        double hy = baseM / 2 + 0.25;
        return [new(-0.66 * r, -hy), new(-0.48 * r, -hy), new(-0.48 * r, hy), new(-0.66 * r, hy)];
    }

    static TurretShapes MakeShapes(string shape, double r, long n, double bl, double bw, double sp, double rf = 0)
    {
        var result = new TurretShapes();
        double shown = BarrelShown(shape, r, n, bl, bw, sp);

        List<List<Pt>> BarrelPolys(double x0)
        {
            var res = new List<List<Pt>>();
            for (long i = 0; i < n; i++)
            {
                double y = (i - (n - 1) / 2.0) * sp;
                double xe = x0 + shown;   // BarrelTip
                res.Add([new(x0, y - bw * 0.62), new(xe, y - bw / 2), new(xe, y + bw / 2), new(x0, y + bw * 0.62)]);
            }
            return res;
        }

        switch (shape)
        {
            case "bb":
                {
                    double R = 1.1 * r;
                    double half = 0.85 * r;
                    double cx = -0.55 * r + Math.Sqrt(R * R - half * half);
                    double a0 = double.RadiansToDegrees(Maths.Atan2(half, -0.55 * r - cx));
                    var pts = new List<Pt> { new(0.85 * r, -0.5 * r), new(0.85 * r, 0.5 * r), new(0.4 * r, 0.85 * r) };
                    int seg = 16;
                    for (int i = 0; i <= seg; i++)
                    {
                        double a = double.DegreesToRadians(a0 + (360 - 2 * a0) * i / seg);
                        pts.Add(new Pt(cx + R * Maths.Cos(a), R * Maths.Sin(a)));
                    }
                    pts.Add(new Pt(0.4 * r, -0.85 * r));
                    result.Body = pts;
                    result.Parts = rf > 0 ? [RangefinderBar(r, rf)] : [];
                    result.Barrels = BarrelPolys(BarrelRoot["bb"] * r);
                    break;
                }
            case "dp":
                result.Body = RrectPolygon(-0.95 * r, -0.72 * r, 0.75 * r, 0.72 * r, 0.42 * r, 0.6 * r);
                result.Parts = rf > 0 ? [RangefinderBar(r, rf)] : [];
                result.Barrels = BarrelPolys(BarrelRoot["dp"] * r);
                break;
            case "open":
                result.Body = CirclePolygon(0, 0, r);
                result.Barrels = BarrelPolys(BarrelRoot["open"] * r);
                break;
            case "casemate":
                result.Body = CirclePolygon(0, 0, CasemateShieldR(r, n, sp, bw));
                result.Barrels = BarrelPolys(BarrelRoot["casemate"] * r);
                break;
            case "torp":
                {
                    result.Body = CirclePolygon(0, 0, r);
                    for (long i = 0; i < n; i++)
                    {
                        double y = (i - (n - 1) / 2.0) * sp;
                        result.Barrels.Add(RrectPolygon(-bl / 2, y - bw / 2, bl / 2, y + bw / 2, bw / 2, bw / 2, seg: 4));
                    }
                    double ty = (n - 1) / 2.0 * sp + bw / 2;
                    result.Parts =
                    [
                        [new(-bl / 2 - 0.2, -ty - 0.2), new(-bl / 2 + 0.7, -ty - 0.2), new(-bl / 2 + 0.7, ty + 0.2), new(-bl / 2 - 0.2, ty + 0.2)],
                        RrectPolygon(-r * 0.4, -ty - 0.9, r * 0.4, -ty + 0.1, 0.25, 0.25, seg: 3),
                    ];
                    break;
                }
            case "tube":
                {
                    double w = (n - 1) * sp + bw;
                    result.Body = RrectPolygon(-bl / 2 + 0.6, -w / 2 - 0.15, bl / 2 - 1.2, w / 2 + 0.15, 0.1, 0.1, seg: 2);
                    for (long i = 0; i < n; i++)
                    {
                        double y = (i - (n - 1) / 2.0) * sp;
                        result.Barrels.Add(RrectPolygon(-bl / 2, y - bw / 2, bl / 2, y + bw / 2, bw / 2, 0.05, seg: 4));
                    }
                    break;
                }
            default:
                throw new ArgumentException($"unknown turret shape {shape}");
        }
        return result;
    }

    /// <summary>Max distance of any part of the turret from its pivot (barrel_len: a stand-in, as {**t, "barrel_len": 0}).</summary>
    public static double TurretReach(TurretType t, double? barrelLen = null) => ShapesAndReach(t, barrelLen).Reach;

    static readonly Dictionary<string, double> HeightK = new()
        { ["bb"] = 0.42, ["dp"] = 0.55, ["open"] = 0.9, ["torp"] = 0.5, ["tube"] = 1.6, ["casemate"] = 0.42 };

    /// <summary>Roof height of a turret above its base, metres.</summary>
    public static double TurretHeight(TurretType t) => HeightK[t.Shape] * t.R;

    /// <summary>The waterplane coefficient a hull of block coefficient cb aims for.</summary>
    public static double Cwp(double cb) => 0.18 + 0.86 * cb;

    /// <summary>m between decks: the deck stack, raised stretches of hull and superstructure levels share it.</summary>
    public const double DeckPitch = 2.6;

    const double DoubleBottomFrac = 0.07;
    const double DoubleBottomMin = 1.0;

    /// <summary>The inner bottom's height above the keel in a hull depth deep.</summary>
    public static double DoubleBottom(double depth) => Math.Max(DoubleBottomMin, DoubleBottomFrac * depth);

    /// <summary>0, 1/2, 1/4, 3/4, 1/8, ...: positions that spread evenly however many get used.</summary>
    public static List<double> Vdc(int n)
    {
        var result = new List<double>();
        for (int i = 0; i < n; i++)
        {
            int k = i;
            long d = 2;
            double v = 0.0;
            while (k != 0)
            {
                v += (double)(k & 1) / d;
                k >>= 1;
                d *= 2;
            }
            result.Add(v);
        }
        return result;
    }

    /// <summary>How much higher each superfiring tier stands than the one it fires over, for a turret th tall.</summary>
    public static double SuperfireStep(double th) => 2.0 + 0.2 * th;

    public static double PolygonArea(IReadOnlyList<Pt> pts)
    {
        int n = pts.Count;
        return Math.Abs(Enumerable.Range(0, n).Select(i => pts[i].X * pts[(i + 1) % n].Y - pts[(i + 1) % n].X * pts[i].Y).Sum()) / 2;
    }

    /// <summary>(min y, max y) where the vertical line at x crosses the polygon, or null if it misses.</summary>
    public static (double Lo, double Hi)? PolygonYSpan(IReadOnlyList<Pt> pts, double x)
    {
        var ys = new List<double>();
        int n = pts.Count;
        for (int i = 0; i < n; i++)
        {
            var (x0, y0) = pts[i];
            var (x1, y1) = pts[(i + 1) % n];
            if ((x0 <= x && x <= x1 || x1 <= x && x <= x0) && x0 != x1)
                ys.Add(y0 + (x - x0) * (y1 - y0) / (x1 - x0));
        }
        return ys.Count > 0 ? (ys.Min(), ys.Max()) : null;
    }

    /// <summary>Pie slice of radius R from bearing a0 to a1 (degrees clockwise from +x; a1 &gt; a0, ship-local).</summary>
    public static List<Pt> SectorPolygon(double cx, double cy, double R, double a0, double a1, double step = 10.0)
    {
        long n = Math.Max(2L, (long)(Math.Ceiling((a1 - a0) / step)) + 1);
        var pts = a1 - a0 < 360 ? new List<Pt> { new(cx, cy) } : new List<Pt>();
        for (long i = 0; i < n; i++)
        {
            double a = double.DegreesToRadians(a0 + (a1 - a0) * i / (n - 1));
            pts.Add(new Pt(cx + R * Maths.Cos(a), cy + R * Maths.Sin(a)));
        }
        return pts;
    }

    static double Orient(Pt a, Pt b, Pt c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);

    internal static bool SegmentsCross(Pt p, Pt q, Pt r, Pt s)
    {
        double d1 = Orient(r, s, p), d2 = Orient(r, s, q), d3 = Orient(p, q, r), d4 = Orient(p, q, s);
        return (d1 > 0) != (d2 > 0) && (d3 > 0) != (d4 > 0);
    }

    /// <summary>(min x, min y, max x, max y) of the points, as Python's min/max (the first of equals).</summary>
    public static (double X0, double Y0, double X1, double Y1) Bounds(IReadOnlyList<Pt> pts)
    {
        if (pts.Count == 0)
            throw new ArgumentException("no points");
        double x0 = pts[0].X, y0 = pts[0].Y, x1 = x0, y1 = y0;
        for (int i = 1; i < pts.Count; i++)
        {
            var p = pts[i];
            if (p.X < x0)
                x0 = p.X;
            if (p.X > x1)
                x1 = p.X;
            if (p.Y < y0)
                y0 = p.Y;
            if (p.Y > y1)
                y1 = p.Y;
        }
        return (x0, y0, x1, y1);
    }

    static bool Reaches(Pt s, Pt e, double x0, double y0, double x1, double y1) =>
        (s.X <= x1 || e.X <= x1) && (s.X >= x0 || e.X >= x0) && (s.Y <= y1 || e.Y <= y1) && (s.Y >= y0 || e.Y >= y0);

    /// <summary>True if two simple polygons overlap (edges cross, or one lies inside the other).</summary>
    public static bool PolygonsIntersect(IReadOnlyList<Pt> a, IReadOnlyList<Pt> b)
    {
        var ba = Bounds(a);
        var bb = Bounds(b);
        double x0 = Math.Max(ba.X0, bb.X0);
        double x1 = Math.Min(ba.X1, bb.X1);
        double y0 = Math.Max(ba.Y0, bb.Y0);
        double y1 = Math.Min(ba.Y1, bb.Y1);
        if (x1 < x0 || y1 < y0)
            return false;
        // edges can only cross inside both boxes: the edges reaching into the overlap, in order
        Span<int> eb = b.Count <= 256 ? stackalloc int[b.Count] : new int[b.Count];
        int nb = 0;
        var sb = b[^1];
        for (int i = 0; i < b.Count; i++)
        {
            var e = b[i];
            if (Reaches(sb, e, x0, y0, x1, y1))
                eb[nb++] = i;
            sb = e;
        }
        if (nb > 0)
        {
            var sa = a[^1];
            for (int i = 0; i < a.Count; i++)
            {
                var p = sa;
                var q = a[i];
                sa = q;
                if (!Reaches(p, q, x0, y0, x1, y1))
                    continue;
                for (int k = 0; k < nb; k++)
                {
                    int j = eb[k];
                    var r = b[(j - 1 + b.Count) % b.Count];
                    var s = b[j];
                    if (SegmentsCross(p, q, r, s))
                        return true;
                }
            }
        }
        return PointInPolygon(a[0].X, a[0].Y, b) || PointInPolygon(b[0].X, b[0].Y, a);
    }

    // ------------------------------------------------------------------ firing arcs

    /// <summary>An angle in degrees brought into 0 &lt;= a &lt; 360.</summary>
    public static double Normalize360(double a)
    {
        double r = a % 360.0;
        return r < 0 ? r + 360.0 : r;
    }

    public static double Wrap180(double a) => Normalize360(a + 180.0) - 180.0;

    public static bool AngleAllowed(IEnumerable<(double Lo, double Hi)> arcs, double a)
    {
        a = Normalize360(a);
        return arcs.Any(r => r.Lo <= a && a <= r.Hi || r.Lo <= a + 360.0 && a + 360.0 <= r.Hi);
    }

    /// <summary>The same test without allocating, for per-frame callers.</summary>
    public static bool AngleAllowed(ReadOnlySpan<(double Lo, double Hi)> arcs, double a)
    {
        a = Normalize360(a);
        foreach (var r in arcs)
            if (r.Lo <= a && a <= r.Hi || r.Lo <= a + 360.0 && a + 360.0 <= r.Hi)
                return true;
        return false;
    }
}

/// <summary>A polygon tested many times (a layout footprint): polygons_intersect and point_in_polygon with the same
/// arithmetic on the same edges, looking only at the edges in the x cells or y slab they need. pts must not change.</summary>
public sealed class PreparedPolygon
{
    const int Cells = 64;
    readonly IReadOnlyList<Pt> pts;
    readonly double bx0, by0, bx1, by1;
    readonly int k;
    readonly double dx, dy;
    readonly List<(int First, Pt S, Pt E)>[] xcells;
    readonly List<(Pt S, Pt E)>[] yslabs;

    public PreparedPolygon(IReadOnlyList<Pt> pts)
    {
        this.pts = pts;
        (bx0, by0, bx1, by1) = Geometry.Bounds(pts);
        int n = pts.Count;
        k = Math.Max(1, Math.Min(Cells, n / 4));
        dx = (bx1 - bx0) / k;
        if (dx == 0)
            dx = 1.0;
        dy = (by1 - by0) / k;
        if (dy == 0)
            dy = 1.0;
        xcells = new List<(int, Pt, Pt)>[k];
        yslabs = new List<(Pt, Pt)>[k];
        for (int i = 0; i < k; i++)
        {
            xcells[i] = [];
            yslabs[i] = [];
        }
        for (int i = 0; i < n; i++)
        {
            var s = pts[i];
            var e = pts[(i + 1) % n];
            int c0 = Xc(Math.Min(s.X, e.X)), c1 = Xc(Math.Max(s.X, e.X));
            for (int c = c0; c <= c1; c++)
                xcells[c].Add((c0, s, e));
            for (int c = Yc(Math.Min(s.Y, e.Y)); c <= Yc(Math.Max(s.Y, e.Y)); c++)
                yslabs[c].Add((s, e));
        }
    }

    int Xc(double x) => (int)Math.Max(0, Math.Min(k - 1, (long)Math.Floor((x - bx0) / dx)));
    int Yc(double y) => (int)Math.Max(0, Math.Min(k - 1, (long)Math.Floor((y - by0) / dy)));

    /// <summary>point_in_polygon(x, y, pts).</summary>
    public bool Contains(double x, double y)
    {
        bool inside = false;
        foreach (var ((x1, y1), (x2, y2)) in yslabs[Yc(y)])
            if ((y1 > y) != (y2 > y))
                if (x < x1 + (y - y1) * (x2 - x1) / (y2 - y1))
                    inside = !inside;
        return inside;
    }

    /// <summary>polygons_intersect(pts, b).</summary>
    public bool Intersects(IReadOnlyList<Pt> b)
    {
        var bb = Geometry.Bounds(b);
        double x0 = Math.Max(bx0, bb.X0), x1 = Math.Min(bx1, bb.X1);
        double y0 = Math.Max(by0, bb.Y0), y1 = Math.Min(by1, bb.Y1);
        if (x1 < x0 || y1 < y0)
            return false;

        bool Reaches(Pt s, Pt e) =>
            (s.X <= x1 || e.X <= x1) && (s.X >= x0 || e.X >= x0) && (s.Y <= y1 || e.Y <= y1) && (s.Y >= y0 || e.Y >= y0);

        var eb = new List<(Pt, Pt)>();
        var sp = b[^1];
        foreach (var e in b)
        {
            if (Reaches(sp, e))
                eb.Add((sp, e));
            sp = e;
        }
        if (eb.Count > 0)
        {
            int cLo = Xc(x0);
            for (int c = cLo; c <= Xc(x1); c++)
                foreach (var (first, p, q) in xcells[c])
                    if (c == Math.Max(cLo, first) && Reaches(p, q))
                        foreach (var (r, s) in eb)
                            if (Geometry.SegmentsCross(p, q, r, s))
                                return true;
        }
        return Geometry.PointInPolygon(pts[0].X, pts[0].Y, b) || Contains(b[0].X, b[0].Y);
    }
}
