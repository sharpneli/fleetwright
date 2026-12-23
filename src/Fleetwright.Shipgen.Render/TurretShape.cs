namespace Fleetwright.Shipgen.Render;

/// <summary>An armoured (bb) turret's gun house in a navy's shape (docs/visuals/sprite-rework.md, "Turrets"): an outline in units
/// of the turret's radius and the plates that slope down to it. Drawing only: the hitbox keeps Geometry.TurretShapesOf's one
/// body, and an outline stays inside a leeway of it and clear of what is fixed round the mount.</summary>
public sealed class TurretShape
{
    /// <summary>How a side's plates lie: how far they fall from the roof (a share of the turret's height) over what width (in radii).</summary>
    public readonly record struct Plate(double Drop, double Width);

    /// <summary>What stands on the roof.</summary>
    public enum Gear { Front3, Roof4, Domes, Side, Bridge, Wall, Pair, Low, Centre, Hump, One, Front2, Drum, Pear, Cone }

    /// <summary>A barrel's outline: one long taper with a swelled muzzle, hooped in clear steps, slim with a thin chase, short and
    /// thick, or plain.</summary>
    public enum Gun { Plain, Wire, Step, Slim, Short }

    /// <summary>A shape. Half: from the front round one side to the back, radii; the plates by the way they face; Seams: how
    /// many across the roof; Bag: the canvas over the gun ports and how thick it is in barrel radii, or null for bare ports.</summary>
    public sealed record Design(Pt[] Half, Plate Front, Plate Cheek, Plate Side, Plate Rear, Gear Roof, int Seams, (string Colour, double Width)? Bag, Gun Barrel);

    static Pt[] Arc(double cx, double rx, double ry, double from, double to, int n, double square = 2) =>
        [.. Enumerable.Range(0, n).Select(i =>
        {
            double a = double.DegreesToRadians(from + (to - from) * i / (n - 1)), c = Math.Cos(a), s = Math.Sin(a);
            return new Pt(cx + rx * Math.CopySign(Math.Pow(Math.Abs(c), 2 / square), c), ry * Math.Pow(Math.Abs(s), 2 / square));
        })];

    static readonly Plate Even = new(0.42, 0.30), Ring = new(0.10, 0.03), Cap = new(0.55, 0.55), Lip = new(0.20, 0.10), Sloped = new(0.34, 0.24);
    const string Brown = "#5a5342", Khaki = "#4d463a", Black = "#26292b", Pale = "#a49b80", Dark = "#3d3f3c";

    /// <summary>The shapes by name (looks.jsonc's turret_shapes).</summary>
    public static readonly OrderedDictionary<string, Design> All = new(StringComparer.Ordinal)
    {
        ["plain"] = new([new(.85, .50), new(.40, .85), new(-.55, .85), .. Arc(-.55, .42, .85, 90, 180, 10)[1..]],
            new(.36, .22), new(.20, .10), new(.12, .06), new(.12, .06), Gear.Front2, 2, (Dark, 1.9), Gun.Plain),
        ["horseshoe"] = new([new(.92, .44), new(.56, .82), .. Arc(-.30, .76, .88, 90, 180, 13)],                        // a round back, three sighting hoods along the front
            new(.45, .30), new(.35, .18), new(.14, .06), new(.12, .06), Gear.Front3, 2, (Khaki, 2.0), Gun.Wire),
        ["box"] = new([new(.86, .70), new(.78, .86), new(-.98, .86), new(-1.08, .74)],                                  // a plain rectangle, a wide flat face
            new(.10, .06), new(.10, .06), new(.08, .05), new(.08, .05), Gear.Roof4, 3, ("#33342f", 2.1), Gun.Plain),
        ["hexagon"] = new([new(.96, .40), new(.18, .90), new(-.42, .86), new(-1.08, .42)],                              // six sloped sides round a small flat roof, bare ports
            new(.50, .34), new(.45, .30), new(.40, .26), new(.36, .24), Gear.Domes, 0, null, Gun.Step),
        ["facet"] = new([new(.97, .54), new(.58, .90), new(-.74, .90), new(-1.14, .58)],                                // the same grown long
            new(.50, .38), new(.42, .24), new(.34, .20), new(.28, .20), Gear.Domes, 1, (Black, 1.9), Gun.Step),
        ["slab"] = new([new(.88, .62), new(.74, .82), new(-.72, .84), .. Arc(-.72, .36, .84, 90, 180, 9, 3.2)[1..]],    // straight sides, black gun covers
            new(.30, .16), new(.12, .05), new(.08, .05), new(.08, .05), Gear.Side, 2, ("#2a2b2b", 2.2), Gun.Slim),
        ["longslab"] = new([new(.95, .62), new(.46, .88), new(-.86, .92), new(-1.05, .86), new(-1.17, .62)],
            new(.42, .30), new(.14, .08), new(.08, .05), new(.10, .06), Gear.Side, 3, ("#1d1f20", 2.4), Gun.Slim),
        ["egg"] = new(Arc(-.10, 1.0, .90, 24, 180, 19),                                                                    // an oval sloped all round, pale gun covers
            new(.35, .22), Sloped, Sloped, Sloped, Gear.Domes, 0, ("#8d8468", 1.9), Gun.Plain),
        ["octagon"] = new([new(.95, .42), new(.40, .90), new(-.62, .90), new(-.98, .66), new(-1.16, .28)],              // a rangefinder's tube across the roof
            new(.46, .34), new(.30, .18), new(.14, .07), new(.30, .18), Gear.Bridge, 2, (Pale, 1.9), Gun.Plain),
        ["twin"] = new([new(.86, .66), new(.62, .94), new(-.28, .94), new(-1.08, .40)],                                 // widest forward, a wall down the middle
            new(.34, .22), new(.20, .10), new(.12, .06), new(.16, .10), Gear.Wall, 1, (Dark, 1.9), Gun.Plain),
        ["oval"] = new(Arc(-.06, 1.02, .90, 8, 180, 23, 2.3), Even, Even, Even, Even, Gear.Pair, 0, null, Gun.Wire),    // smooth, no covers
        ["wedge"] = new([new(1.04, .12), new(.40, .90), new(-.58, .88), new(-1.00, .74), new(-1.18, .60)],               // a pointed prow, a square back
            new(.45, .40), new(.42, .34), new(.10, .06), new(.10, .06), Gear.Low, 1, null, Gun.Plain),
        ["pill"] = new([.. Arc(.30, .62, .80, 12, 90, 9), .. Arc(-.46, .66, .80, 90, 180, 11)],                         // two round ends, one big cupola
            new(.16, .07), new(.16, .07), new(.10, .05), new(.12, .06), Gear.Centre, 3, (Brown, 1.8), Gun.Wire),
        ["spade"] = new([.. Arc(.02, .88, .92, 20, 100, 11), new(-.55, .80), new(-.92, .52), new(-1.12, .34)],          // a round front, a narrow tail, a hump along the roof
            new(.40, .28), new(.38, .26), new(.30, .20), new(.16, .10), Gear.Hump, 0, ("#4b4538", 1.8), Gun.Wire),
        ["shield"] = new([new(.90, .50), new(.52, .84), new(-.40, .88), new(-.98, .60)],                                // short, one large dome
            new(.40, .26), new(.24, .12), new(.20, .10), new(.20, .10), Gear.One, 1, (Brown, 1.8), Gun.Plain),
        ["drum"] = new(Arc(-.03, .93, .93, 0, 180, 25), Lip, Lip, Lip, Lip, Gear.Drum, 0, null, Gun.Short),             // the Victorians': a domed drum,
        ["barbette"] = new(Arc(-.03, .95, .95, 0, 180, 25), Ring, Ring, Ring, Ring, Gear.Pear, 0, null, Gun.Short),     // a hood in an open ring,
        ["mushroom"] = new(Arc(-.03, .97, .97, 0, 180, 25), Cap, Cap, Cap, Cap, Gear.Cone, 0, null, Gun.Short),         // a cone under a sighting hood
    };

    /// <summary>How far an outline may stand off the hitbox's body, metres.</summary>
    public static double LeewayM(double r) => Math.Min(0.25 * r, 1.5);

    /// <summary>How far from their pivots a type's gun houses may reach, metres, before a tightest mount's meets something fixed that
    /// stands as high, or halfway to the next mount's: at least the radius, what the layout leaves them.</summary>
    public static double RoomM(TopView v, string type)
    {
        var t = v.TurretTypes[type];
        double room = double.PositiveInfinity;
        foreach (var m in v.Mounts.Where(m => m.Type == type && !m.Casemate))
        {
            double foot = m.Top - Geometry.TurretHeight(t) + 0.3;
            foreach (var (top, o) in v.Blocks.Select(b => (b.Top, b.Outline)).Concat(v.Funnels.Select(f => (f.Top, f.Outline))))
                if (top > foot)
                    room = Math.Min(room, Geometry.PointInPolygon(m.X, m.Y, o) ? 0 : Distance(new(m.X, m.Y), o) - 0.02 * t.R);
            foreach (var n in v.Mounts)
                if (!ReferenceEquals(n, m) && !n.Casemate && n.Top > foot && m.Top > n.Top - Geometry.TurretHeight(v.TurretTypes[n.Type]))
                {
                    double d = double.Hypot(n.X - m.X, n.Y - m.Y), rn = v.TurretTypes[n.Type].R;
                    room = Math.Min(room, d * t.R / (t.R + rn));
                }
        }
        return Math.Max(room, t.R);
    }

    /// <summary>How far p is from the outline, metres.</summary>
    public static double Distance(Pt p, IReadOnlyList<Pt> o) => Nearest(p, o).D;

    static (double D, Pt At) Nearest(Pt p, IReadOnlyList<Pt> o)
    {
        (double D, Pt At) best = (double.PositiveInfinity, p);
        for (int i = 0; i < o.Count; i++)
        {
            var (a, b) = (o[i], o[(i + 1) % o.Count]);
            double dx = b.X - a.X, dy = b.Y - a.Y, l2 = dx * dx + dy * dy, t = l2 > 0 ? Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / l2, 0, 1) : 0;
            var q = new Pt(a.X + t * dx, a.Y + t * dy);
            double d = double.Hypot(p.X - q.X, p.Y - q.Y);
            if (d < best.D)
                best = (d, q);
        }
        return best;
    }

    // ------------------------------------------------------------------ one turret's

    public readonly Design Of;
    /// <summary>The outline, metres from the pivot, the barrels along +x: from the front corner on the +y side round the back.</summary>
    public readonly List<Pt> Outline;
    /// <summary>The flat of the roof: the outline less its plates.</summary>
    public readonly List<Pt> Flat;
    /// <summary>Each side's plate, from Outline[i] to the next: outward normal, fall and width in metres.</summary>
    readonly List<(Pt Normal, double Fall, double Width)> plates = [];
    readonly double roofM;

    public double Front => Outline.Max(p => p.X);
    public double Back => Outline.Min(p => p.X);
    public double HalfWide => Outline.Max(p => p.Y);

    public TurretShape(string name, TurretType t, double roomM = double.PositiveInfinity)
    {
        Of = All.TryGetValue(name, out var d) ? d : throw new ArgumentException($"unknown turret shape '{name}'");
        double r = t.R, leeway = LeewayM(r) - 0.004 * r;
        roofM = Geometry.TurretHeight(t);
        var hitbox = Geometry.TurretShapesOf(t).Body;
        Pt Fit(Pt p)
        {
            var q = new Pt(p.X * r, p.Y * r);
            if (!Geometry.PointInPolygon(q.X, q.Y, hitbox))   // no further out than the leeway
            {
                var (off, at) = Nearest(q, hitbox);
                if (off > leeway)
                    q = new(at.X + (q.X - at.X) * leeway / off, at.Y + (q.Y - at.Y) * leeway / off);
            }
            double far = double.Hypot(q.X, q.Y);
            return far > roomM ? new(q.X * roomM / far, q.Y * roomM / far) : q;
        }
        var half = Of.Half.Select(Fit).ToList();
        Outline = [.. half, .. Enumerable.Reverse(half).Where(p => p.Y > 1e-6).Select(p => p with { Y = -p.Y })];
        int n = Outline.Count;
        for (int i = 0; i < n; i++)
        {
            var (a, b) = (Outline[i], Outline[(i + 1) % n]);
            double dx = b.X - a.X, dy = b.Y - a.Y, l = double.Hypot(dx, dy);
            var m = l < 1e-9 ? new Pt(-1, 0) : new Pt(dy / l, -dx / l);
            if (m.X * ((a.X + b.X) / 2 + 0.05 * r) + m.Y * (a.Y + b.Y) / 2 < 0)
                m = new(-m.X, -m.Y);
            var plate = m.X > 0.86 ? Of.Front : m.X > 0.30 ? Of.Cheek : m.X > -0.34 ? Of.Side : Of.Rear;
            plates.Add((m, plate.Drop * roofM, plate.Width * r));
        }
        Flat = Outline;
        for (int i = 0; i < n; i++)
        {
            var (a, b, c) = Plane(i);
            Flat = Cut(Flat, a, b, c - roofM);
        }
    }

    /// <summary>Plate i's plane, a x + b y + c, metres over the foot.</summary>
    (double A, double B, double C) Plane(int i)
    {
        var (m, fall, width) = plates[i];
        double k = fall / width;
        return (-m.X * k, -m.Y * k, roofM - fall + k * (Outline[i].X * m.X + Outline[i].Y * m.Y));
    }

    /// <summary>The part of a convex polygon where a x + b y + c is over 0.</summary>
    static List<Pt> Cut(List<Pt> p, double a, double b, double c)
    {
        var o = new List<Pt>(p.Count + 1);
        for (int i = 0; i < p.Count; i++)
        {
            var (u, v) = (p[i], p[(i + 1) % p.Count]);
            double fu = a * u.X + b * u.Y + c, fv = a * v.X + b * v.Y + c;
            if (fu >= 0)
                o.Add(u);
            if (fu >= 0 != fv >= 0)
            {
                double t = fu / (fu - fv);
                o.Add(new(u.X + (v.X - u.X) * t, u.Y + (v.Y - u.Y) * t));
            }
        }
        return o;
    }

    /// <summary>The gun house's height at a point inside it, metres over its foot: the roof's, or a plate's that slopes there.</summary>
    public double HeightAt(double x, double y)
    {
        double h = roofM;
        for (int i = 0; i < plates.Count; i++)
        {
            var (m, fall, width) = plates[i];
            double inside = (Outline[i].X - x) * m.X + (Outline[i].Y - y) * m.Y;
            h = Math.Min(h, roofM - fall * (1 - Math.Clamp(inside / width, 0, 1)));
        }
        return h;
    }

    /// <summary>How far forward the gun house reaches at y.</summary>
    public double FaceAt(double y) => Geometry.PolygonYSpan([.. Outline.Select(p => new Pt(p.Y, p.X))], y) is { } s ? s.Hi : Front;

    /// <summary>The plates: each the part of the outline its plane is the lowest over, so neighbours meet along a true hip, and the
    /// plane.</summary>
    public IEnumerable<(List<Pt> Outline, Relief Plane)> Plates()
    {
        int n = Outline.Count;
        for (int i = 0; i < n; i++)
        {
            var (a, b, c) = Plane(i);
            var part = Cut(Outline, -a, -b, roofM - c);
            for (int j = 0; j < n && part.Count > 2; j++)
                if (j != i && (plates[j] != plates[i]))
                {
                    var (a2, b2, c2) = Plane(j);
                    part = Cut(part, a2 - a, b2 - b, c2 - c);
                }
            if (part.Count > 2)
                yield return (part, Relief.Slope(0, 0, c, a, b));
        }
    }
}
