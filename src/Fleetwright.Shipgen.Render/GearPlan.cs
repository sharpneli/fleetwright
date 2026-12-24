using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace Fleetwright.Shipgen.Render;

/// <summary>The deck gear of a warship, drawing only (docs/visuals/sprite-rework.md R6): boats and what handles them, the
/// machinery's vents and skylights, ground tackle, lockers, rafts. Nothing is scattered: every piece is placed for a
/// reason, by the thing it serves (its boiler room, its gun, its mast, the deck's edge), biggest first, on ground that is
/// free of the ship's own parts and under her guns' sweep.</summary>
public sealed class GearPlan
{
    /// <summary>A piece: L along its own axis, turned Deg clockwise from ahead, on a surface Floor metres above the
    /// waterline. Side is which way outboard is (-1 port, 1 starboard, 0 on the centreline); N and M are the kind's own;
    /// H is a crane jib's height over its floor, and
    /// 1 for a boat stowed in another.</summary>
    public sealed record Item(string Kind, double X, double Y, double L, double W, double Deg, double Floor, int Side = 0, double N = 0, double M = 0, double H = 0);

    /// <summary>What a kit's ships carry, and how their navy makes it (gear_kits and navy_gear in looks.jsonc, where each value
    /// is explained).</summary>
    public sealed record Kit(string Vents, bool Coal, bool Nets, string[] Boats, int SeaBoats, string SeaBoat, string Raft, double Rafts, bool Cable,
        int Lockers, double Busy, double RoofPlanks)
    {
        public string? Hoist { get; init; }
        public string Stow { get; init; } = "abreast";
        public double Covered { get; init; }
        public string Timber { get; init; } = "";
        public string Canvas { get; init; } = "";
        public string Mouth { get; init; } = "";
        public string Cowl { get; init; } = "";
        public string Intake { get; init; } = "";
        public string House { get; init; } = "";
        public string RaftColour { get; init; } = "";
        public bool Mantlets { get; init; }
        public bool Merchant { get; init; }
        public double DeckCargo { get; init; }
        public bool SkidRafts { get; init; }
    }

    static Kit Read(JsonObject t)
    {
        double Num(string key, double other = 0) => (double?)t[key] ?? other;
        bool Is(string key) => (bool?)t[key] ?? false;
        string Text(string key, string other) => (string?)t[key] ?? other;
        return new Kit(Text("vents", "cowl"), Is("coal"), Is("nets"), [.. (t["boats"]?.AsArray() ?? []).Select(b => (string)b!)],
            (int)Num("sea_boats"), Text("sea_boat", "whaler"), Text("raft", "carley"), Num("rafts"), Is("cable"), (int)Num("lockers"), Num("busy"),
            Num("roof_planks"))
        {
            Hoist = (string?)t["hoist"], Stow = Text("stow", "abreast"), Covered = Num("covered", 0.3), Timber = Text("timber", "#86755a"),
            Canvas = Text("canvas", "#8d897b"), Mouth = Text("mouth", "#5a2c24"), Cowl = Text("cowl", "bell"), Intake = Text("intake", "louvre"),
            House = Text("house", "box"), RaftColour = Text("raft_colour", "#a0997f"), Mantlets = Is("mantlets"),
            Merchant = Is("merchant"), DeckCargo = Num("deck_cargo"), SkidRafts = Is("skid_rafts"),
        };
    }

    /// <summary>Every kit by name and navy ("" for a navy with nothing of its own, and for the styles' kits, which are no navy's).</summary>
    static readonly Dictionary<(string Kit, string Navy), Kit> Kits = All();

    static Dictionary<(string, string), Kit> All()
    {
        var all = new Dictionary<(string, string), Kit>();
        foreach (var (name, k) in Looks.GearKits)
        {
            all[(name, "")] = Read(k!.AsObject());
            foreach (var (navy, own) in Looks.NavyGear)
                if (!name.StartsWith("merchant", StringComparison.Ordinal))
                {
                    var t = k.DeepClone().AsObject();
                    foreach (var part in new[] { own!["*"], own[name] })
                        foreach (var (key, value) in part?.AsObject() ?? [])
                            if (name != "cold_war" || key != "raft" && key != "raft_colour")   // by then every navy's come in canisters
                                t[key] = value?.DeepClone();
                    all[(name, navy)] = Read(t);
                }
        }
        return all;
    }

    public static IEnumerable<string> KitNames => Kits.Keys.Select(k => k.Kit).Distinct();
    public static IEnumerable<string> Navies => Kits.Keys.Select(k => k.Navy).Distinct();
    public static Kit? KitOf(string? name, string? navy) => name is null or "none" ? null
        : Kits.TryGetValue((name, navy ?? ""), out var k) ? k : Kits[(name, "")];

    /// <summary>Length and beam, metres.</summary>
    public static readonly Dictionary<string, (double L, double W)> Boats = new(StringComparer.Ordinal)
    {
        ["picket"] = (15.2, 2.9), ["launch"] = (12.8, 3.4), ["pinnace"] = (11.0, 3.0), ["cutter"] = (9.7, 2.6), ["gig"] = (9.1, 1.7),
        ["whaler"] = (8.2, 1.9), ["dinghy"] = (4.9, 1.6), ["motor_launch"] = (13.7, 3.4), ["motor_boat"] = (10.7, 2.9), ["whaleboat"] = (7.9, 2.3), ["barge"] = (12.2, 2.8),
    };

    /// <summary>A boat's depth from keel to gunwale, metres.</summary>
    public static double Depth(string boat) => boat switch
    {
        "picket" => 1.35, "launch" or "motor_launch" => 1.3, "motor_boat" or "pinnace" or "barge" => 1.15, "gig" or "whaler" or "dinghy" => 0.75, _ => 0.95,
    };

    const double C = 0.4;       // the ground's cells, metres
    const double Walk = 0.55;   // left clear round a piece

    readonly TopView v;
    readonly Planform hull;
    readonly Kit kit;
    readonly ShipRng rng;
    readonly int nx, ny;
    readonly double x0, y0;
    readonly short[] surf;      // the surface seen from above: 0 none, 1 the main deck, then raised decks, casings, roofs
    readonly float[] floor;     // its height, metres above the waterline
    readonly float[] head;      // how tall gear may stand there (a gun sweeps over)
    readonly bool[] shut;       // a part of the ship stands there, or gear does
    readonly float[] wall;      // metres to the nearest thing standing higher
    readonly List<short> roofs = [];
    readonly Dictionary<short, TopView.Block> roofOf = [];
    readonly List<Item> items = [];
    readonly double capital;    // 0 a boat, 1 a capital ship: how much gear of the big kind

    /// <summary>The gear on a ship in her look, seen from above; repeatable.</summary>
    public static List<Item> Of(TopView v, Planform deck, Shapes sh)
    {
        if (KitOf(sh.Gear, sh.Navy) is not { } kit)
            return [];
        var p = new GearPlan(v, deck, kit, sh.Gear!);
        if (HullArt.NumberSpot(v, deck, sh) is { } n)   // her number is painted there
        {
            double across = 0.31 * HullArt.HullNumber(v.Id, sh).Length * n.Size + 0.2;
            p.Box(n.X - 0.42 * n.Size, n.X + 0.42 * n.Size, -across, across, p.Shut);
        }
        p.Place();
        return p.items;
    }

    GearPlan(TopView v, Planform deck, Kit kit, string era)
    {
        (this.v, hull, this.kit) = (v, deck, kit);
        rng = new ShipRng($"{v.Id}/gear/{era}");
        capital = Math.Clamp((hull.L - 60) / 110, 0, 1);
        (x0, y0) = (hull.X0, -hull.B / 2 - 0.4);
        (nx, ny) = ((int)((hull.X1 - hull.X0) / C) + 1, (int)(-2 * y0 / C) + 1);
        surf = new short[nx * ny];
        (floor, head, wall) = (new float[nx * ny], new float[nx * ny], new float[nx * ny]);
        shut = new bool[nx * ny];
        Array.Fill(head, 99f);
        Ground();
    }

    // ------------------------------------------------------------------ the ground

    double Xc(int i) => x0 + (i + 0.5) * C;
    double Yc(int j) => y0 + (j + 0.5) * C;
    int I(double x) => (int)Math.Floor((x - x0) / C);
    int J(double y) => (int)Math.Floor((y - y0) / C);

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]   // run a few times a ship, over many cells: no time to warm up
    void Fill(IReadOnlyList<Pt> pts, Action<int> on)
    {
        double lo = pts.Min(p => p.Y), hi = pts.Max(p => p.Y);
        var cross = new List<double>();
        for (int j = Math.Max(0, J(lo)); j <= Math.Min(ny - 1, J(hi)); j++)
        {
            double y = Yc(j);
            cross.Clear();
            for (int k = 0; k < pts.Count; k++)
            {
                var (ax, ay) = pts[k];
                var (bx, by) = pts[(k + 1) % pts.Count];
                if ((ay > y) != (by > y))
                    cross.Add(ax + (y - ay) * (bx - ax) / (by - ay));
            }
            cross.Sort();
            for (int k = 0; k + 1 < cross.Count; k += 2)
                for (int i = Math.Max(0, I(cross[k] + C / 2)); i < nx && Xc(i) <= cross[k + 1]; i++)
                    on(j * nx + i);
        }
    }

    void Disc(double x, double y, double r, Action<int> on)
    {
        for (int j = Math.Max(0, J(y - r)); j <= Math.Min(ny - 1, J(y + r)); j++)
            for (int i = Math.Max(0, I(x - r)); i <= Math.Min(nx - 1, I(x + r)); i++)
                if (double.Hypot(Xc(i) - x, Yc(j) - y) <= r)
                    on(j * nx + i);
    }

    void Box(double ax, double bx, double ay, double by, Action<int> on)
    {
        for (int j = Math.Max(0, J(ay)); j <= Math.Min(ny - 1, J(by)); j++)
            for (int i = Math.Max(0, I(ax)); i <= Math.Min(nx - 1, I(bx)); i++)
                on(j * nx + i);
    }

    void Ground()
    {
        short id = 0;
        void Lay(IReadOnlyList<Pt> pts, double top, bool closed = false)
        {
            short s = ++id;
            float z = (float)(v.DeckM + top);
            Fill(pts, c =>
            {
                if (surf[c] == 0 && s > 1 || z < floor[c])   // off the deck, or under something taller
                    return;
                (surf[c], floor[c]) = (s, z);
                if (closed)
                    shut[c] = true;
            });
        }
        Lay(hull.Points(inset: Nets ? 0.8 : 0.55), 0);
        foreach (var r in v.RaisedDecks)
            Lay(r.Outline, r.Top);
        foreach (var c in v.Casings)
            Lay(c.Outline, c.Top);
        foreach (var b in v.Blocks.OrderBy(b => b.Top))
        {
            Lay(b.Outline, b.Top, b.Director != null || b.Open);
            if (b.Director == null && !b.Open)
            {
                roofs.Add(id);
                roofOf[id] = b;
            }
        }
        if (v.FlightDeck is { } fd)
            Lay(fd.Outline, fd.Top, true);
        foreach (var f in v.Funnels)
            Fill(Geometry.RrectPolygon(f.X - f.L / 2 - 0.6, f.Y - f.W / 2 - 0.6, f.X + f.L / 2 + 0.6, f.Y + f.W / 2 + 0.6, 0.5, 0.5), Shut);
        foreach (var m in v.Masts)
        {
            Disc(m.X, m.Y, m.R + 0.5, Shut);
            if (m.Tripod)
                Box(m.X - 5.5, m.X + 0.5, m.Y - 3.6, m.Y + 3.6, Shut);
        }
        foreach (var m in v.Mounts)
        {
            var t = v.TurretTypes[m.Type];
            double axis = v.DeckM + m.Top - 1.3, reach = Geometry.TurretReach(t);
            Disc(m.X, m.Y, m.Kind == ComponentKind.Torpedo ? reach + 0.3 : t.R + 0.7, c => { if (floor[c] < axis + 1) shut[c] = true; });
            Disc(m.X, m.Y, reach + 0.6, c =>
            {
                double room = axis - 0.5 - floor[c];
                if (room < head[c] && room > -1 && Bears(m, Xc(c % nx), Yc(c / nx)))
                    head[c] = (float)room;
            });
        }
        foreach (var b in v.Barbettes)
            Disc(b.X, b.Y, b.R + 0.5, Shut);
        foreach (var a in v.AaMounts)
            Disc(a.X, a.Y, a.R + 0.7, Shut);
        foreach (var l in v.Searchlights)
            Disc(l.X, l.Y, l.R + 0.5, Shut);
        if (v.ConningTower is { } ct)
            Disc(ct.X, ct.Y, ct.R + 0.4, Shut);
        var d = v.Dressing;
        foreach (var c in d.Cranes ?? [])
            Disc(c.X, c.Y, 2, Shut);
        foreach (var f in kit.Merchant ? [] : d.Fittings ?? [])   // (a tanker's are gear: Merchant)
            Box(f.X - f.L / 2 - 0.4, f.X + f.L / 2 + 0.4, f.Y - f.W / 2 - 0.4, f.Y + f.W / 2 + 0.4, Shut);
        foreach (var h in d.Hatches ?? [])
            Box(h.X - h.L / 2 - 0.4, h.X + h.L / 2 + 0.4, h.Y - h.W / 2 - 0.4, h.Y + h.W / 2 + 0.4, Shut);
        foreach (double bx in HullShape.Bollards(v))
            foreach (int s in new[] { -1, 1 })
                Box(bx - 0.6, bx + 1.5, s * (hull.HalfWidth(bx) - 1.1) - 0.6, s * (hull.HalfWidth(bx) - 1.1) + 0.6, Shut);
        if (d.ChainX is double cx && cx != 0)
            foreach (int s in new[] { -1, 1 })
            {
                var (hx, hy) = HullShape.Hawse(v);
                for (double u = 0; u <= 1; u += 0.02)
                    Disc(cx + u * (hx - cx), s * (1.6 + u * (hy - 1.6)), u == 0 ? 1.3 : 0.8, Shut);
            }
        if (d.BreakwaterX is double bw && bw != 0)
            for (double y = -hull.HalfWidth(bw) + 1.2; y < hull.HalfWidth(bw) - 1.2; y += 0.4)
                Disc(bw - 0.55 * Math.Abs(y) - 0.4, y, 0.9, Shut);
        Walls();
    }

    void Shut(int c) => shut[c] = true;

    /// <summary>Torpedo nets are a capital ship's.</summary>
    bool Nets => kit.Nets && hull.L > 110 && hull.B > 18;

    static bool Bears(TopView.Mount m, double x, double y)
    {
        if (m.Arcs.Count == 0)
            return true;
        double b = Math.Atan2(y - m.Y, x - m.X) * 180 / Math.PI;
        foreach (var a in m.Arcs)
            for (double t = b - 360; t <= b + 720; t += 360)
                if (t >= a[0] - 5 && t <= a[1] + 5)
                    return true;
        return false;
    }

    /// <summary>How far each cell is from what stands higher than it: two passes of a chamfer.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    void Walls()
    {
        Array.Fill(wall, 999f);
        void Look(int c, int n, float d)
        {
            float w = floor[n] > floor[c] + 0.8f ? 0 : wall[n];
            wall[c] = Math.Min(wall[c], w + d);
        }
        for (int j = 1; j < ny - 1; j++)
            for (int i = 1; i < nx - 1; i++)
            {
                int c = j * nx + i;
                Look(c, c - 1, 0.4f); Look(c, c - nx, 0.4f); Look(c, c - nx - 1, 0.57f); Look(c, c - nx + 1, 0.57f);
            }
        for (int j = ny - 2; j > 0; j--)
            for (int i = nx - 2; i > 0; i--)
            {
                int c = j * nx + i;
                Look(c, c + 1, 0.4f); Look(c, c + nx, 0.4f); Look(c, c + nx + 1, 0.57f); Look(c, c + nx - 1, 0.57f);
            }
    }

    int Cell(double x, double y) => Math.Clamp(J(y), 0, ny - 1) * nx + Math.Clamp(I(x), 0, nx - 1);
    double WallAt(double x, double y) => wall[Cell(x, y)];

    /// <summary>Whether a box l by w at (x, y) is free, on one surface, for gear h tall.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    bool Free(double x, double y, double l, double w, double h, Func<short, bool>? on = null)
    {
        int i0 = I(x - l / 2 + 0.05), i1 = I(x + l / 2 - 0.05), j0 = J(y - w / 2 + 0.05), j1 = J(y + w / 2 - 0.05);
        if (i0 < 0 || j0 < 0 || i1 >= nx || j1 >= ny)
            return false;
        short s = surf[j0 * nx + i0];
        if (s == 0 || on != null && !on(s))
            return false;
        // a few cells well apart first: nearly every spot fails there, without a look at all of it
        int di = Math.Max(1, (i1 - i0) / 4), dj = Math.Max(1, (j1 - j0) / 3);
        for (int j = j0; j <= j1; j += dj)
            for (int c = j * nx + i0; c <= j * nx + i1; c += di)
                if (surf[c] != s || shut[c] || head[c] < h)
                    return false;
        for (int j = j0; j <= j1; j++)
            for (int c = j * nx + i0; c <= j * nx + i1; c++)
                if (surf[c] != s || shut[c] || head[c] < h)
                    return false;
        double z = floor[j0 * nx + i0], u = Math.Max(l / 2 - 0.2, 0), t = Math.Max(w / 2 - 0.2, 0);   // the cells round an edge: her own outlines settle it
        foreach (var (a, b) in new[] { (0.0, 0.0), (-u, -t), (u, -t), (u, t), (-u, t) })
            if (Math.Abs(v.FloorAt(x + a, y + b) - z) > 0.05)
                return false;
        return true;
    }

    void Take(double x, double y, double l, double w, double gap = Walk) => Box(x - l / 2 - gap, x + l / 2 + gap, y - w / 2 - gap, y + w / 2 + gap, Shut);

    Item Put(string kind, double x, double y, double l, double w, double deg = 0, double n = 0, double m = 0, double gap = Walk, double h = 0)
    {
        bool turned = Math.Abs(Math.Sin(deg * Math.PI / 180)) > 0.7;
        Take(x, y, turned ? w : l, turned ? l : w, gap);
        var it = new Item(kind, x, y, l, w, deg, floor[Cell(x, y)], Math.Abs(y) < 0.3 ? 0 : Math.Sign(y), n, m, h);
        items.Add(it);
        return it;
    }

    /// <summary>The free spot of least cost for a box, within [ax, bx]; both sides at once when mirrored (y the starboard
    /// one's). The cost must grow by at least slope a metre along the ship from want: the search goes outward from there and
    /// stops once nothing farther can be better. A cost of Inf is no place at all;
    /// barred, asked last, rules out a spot that is otherwise the best.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    Pt? Best(double l, double w, double h, double ax, double bx, double want, double slope, Func<double, double, double> cost, bool mirrored = false, Func<short, bool>? on = null, Func<double, double, bool>? barred = null)
    {
        double top = -y0 - w / 2, least = 1e6;
        (ax, bx) = (Math.Max(ax, hull.X0 + l / 2), Math.Min(bx, hull.X1 - l / 2));
        Pt? best = null;
        for (int i = 0; ; i++)
        {
            double off = (i + 1) / 2 * 0.6, x = want + (i % 2 == 0 ? off : -off);
            if (off * slope >= least || off > Math.Max(want - ax, bx - want))
                return best;
            if (x < ax || x > bx)
                continue;
            for (double y = mirrored ? w / 2 + Walk : -Math.Floor(top / 0.4) * 0.4; y <= top; y += 0.4)
                if (cost(x, y) is var k && k < least && Free(x, y, l, w, h, on) && (!mirrored || Free(x, -y, l, w, h, on)) && (barred == null || !barred(x, y)))
                    (least, best) = (k, new Pt(x, Math.Abs(y) < 0.1 ? 0 : y));
        }
    }

    /// <summary>How far out gear stands at x.</summary>
    double Edge(double x)
    {
        if (x != edgeX)
            (edgeX, edge) = (x, hull.HalfWidth(x) - 0.6);
        return edge;
    }
    double edgeX = double.NaN, edge;

    // ------------------------------------------------------------------ the outfit

    const double Inf = 1e9;

    /// <summary>The ways below: varnished hoods, or steel ones once ships were stripped of what burns.</summary>
    string Way => kit.Vents == "trunk" ? "scuttle_hood" : "companion";

    void Place()
    {
        if (kit.Boats.Length == 0 || v.FlightDeck != null)   // the design's own boats, at their davits
            foreach (var b in v.Dressing.Boats ?? [])
            {
                Take(b.X, b.Y, b.L, b.W);
                double z = v.DeckM + (b.Top ?? Layout.LevelH + 1.5) - 1.35;   // Top is the boat's own
                items.Add(new Item("lifeboat", b.X, b.Y, b.L, b.W, 0, z, Math.Sign(b.Y), 0.6, 1));
                items.Add(new Item("davits", b.X, b.Y, b.L, b.W, 0, z, Math.Sign(b.Y), 2.9));
            }
        if (v.FlightDeck != null || hull.L < 35)
            return;
        var main = v.Mounts.Where(m => m.Kind == ComponentKind.Main && !m.Casemate).ToList();
        double fore = main.Count > 0 ? main.Max(m => m.X) : 0.25 * hull.L, aft = main.Count > 0 ? main.Min(m => m.X) : -0.3 * hull.L;
        if (fore < 0.05 * hull.L) fore = 0.25 * hull.L;
        if (aft > -0.05 * hull.L) aft = -0.28 * hull.L;
        bool Low(short s) => !roofOf.TryGetValue(s, out var b) || b.Level <= 1;

        if (kit.Merchant)
        {
            Merchant(Low);
            return;
        }
        AlongEdge(aft, fore);
        FunnelCasings(Low);
        BoatDeck(aft, fore, Low);
        Machinery(Low);
        SeaBoats(aft, fore, Low);
        Houses(aft, fore, Low);
        Ends(aft, fore);
        AtGuns();
        Rafts(Low);
        DeckEdge(aft, fore);
        Walls_(aft, fore);
        Stations(aft, fore);
        if (kit.Mantlets)
            Mantlets();
    }

    /// <summary>A merchant's working gear: winches and hold ventilators at her derricks, cargo on deck, or a tanker's pipes,
    /// lids and catwalk; a windlass forward, a skylight over her engines, warping gear aft.</summary>
    void Merchant(Func<short, bool> low)
    {
        void Near(string kind, double l, double w, double h, double x, double y, double spread, double deg = 0, double n = 0, double m = 0, double gap = 0.3)
        {
            bool turned = deg is 90 or -90;
            if (Best(turned ? w : l, turned ? l : w, h, x - spread, x + spread, x, 1, (a, b) => Math.Abs(a - x) + 1.2 * Math.Abs(b - y)) is { } p)
                Put(kind, p.X, p.Y, l, w, deg, n, m, gap);
        }
        double s = Math.Clamp(hull.B / 17, 0.6, 1.1), chain = v.Dressing.ChainX ?? 0.42 * hull.L, stern = hull.X0;
        Near("windlass", 1.9 * s, 4.2 * s, 1.2, chain - 1.9 * s, 0, 4);
        Near("reel", 1.5 * s, 1.4 * s, 1.1, chain - 4.5, 0.2 * hull.B, 5, 90);
        Near("mushroom", 0.7, 0.7, 0.7, chain - 4, -0.15 * hull.B, 5, n: 0.9);

        var tanks = (v.Dressing.Fittings ?? []).Where(f => f.L < 3 * f.W).ToList();
        var walks = (v.Dressing.Fittings ?? []).Where(f => f.L >= 3 * f.W).ToList();
        foreach (var f in walks)   // the catwalk over the pipes, end to end between the islands
        {
            double z = floor[Cell(f.X, 0)];
            items.Add(new Item("catwalk", f.X, 0, f.L, 1.3, 0, z, 0, 2.3));
            foreach (int k in new[] { -2, -1, 1, 2 })
                items.Add(new Item("pipe", f.X, k * 0.75 + Math.Sign(k) * 0.5, f.L - 1.5, 0.3, 0, z, Math.Sign(k), Math.Abs(k) == 1 ? 0.17 : 0.12));
            Take(f.X, 0, f.L, 4.4, 0);
        }
        if (walks.OrderByDescending(f => f.L).FirstOrDefault() is { } main)   // the manifold across the pipes, a hose derrick each side
        {
            double z = floor[Cell(main.X, 0)];
            for (int k = -1; k <= 1; k++)
                items.Add(new Item("pipe", main.X + 0.7 * k, 0, 0.66 * hull.B, 0.3, 90, z, 0, 0.16, 1));
            Take(main.X, 0, 2.4, 0.7 * hull.B, 0.3);
            foreach (int side in new[] { -1, 1 })
                Near("hose_post", 1.0, 1.0, 5, main.X + 3, side * 0.3 * hull.B, 5, n: side * 70, m: 5.5);
        }
        foreach (var f in tanks)
            if (Free(f.X, f.Y, f.L, f.W, 1))
                Put("tank_lid", f.X, f.Y, 1.5, 1.5, n: 0.9, m: f.Y > 0 ? 1 : -1);

        var hatches = v.Dressing.Hatches ?? [];
        foreach (var m in v.Masts.Where(m => m.Booms is { Count: > 0 }))
        {
            foreach (var x in m.Booms!.Select(b => b[0]).Distinct())   // a pair of winches to each hatch the mast serves
            {
                int e = Math.Sign(x - m.X);
                foreach (int side in new[] { -1, 1 })
                    Near("winch", 2.0 * s, 1.7 * s, 1.1, m.X + e * 1.7 * s, side * 1.7 * s, 2.5, e > 0 ? 180 : 0);
            }
            double d = 1.15 * s;
            foreach (int side in new[] { -1, 1 })   // the holds' ventilators
                Near(kit.Vents == "cowl" ? "cowl" : "mushroom", d, d, 2.8, m.X, side * 0.27 * hull.B, 5, n: kit.Vents == "cowl" ? 2.7 : 1.9, m: side);
            if (kit.SkidRafts)
                foreach (int side in new[] { -1, 1 })
                    Near("skid_raft", 3.0 * s, 2.1 * s, 2.2, m.X, side * (Edge(m.X) - 1.4 * s), 6);
        }
        foreach (var h in hatches)   // cargo lashed down between a hatch and the bulwark, on the one side or the other
        {
            if (rng.Random() >= kit.DeckCargo)
                continue;
            double l = h.L * rng.Uniform(0.55, 0.95), side = rng.Random() < 0.5 ? -1 : 1, w = Math.Min(rng.Uniform(1.6, 2.6), Edge(h.X) - h.W / 2 - 1.6);
            if (w < 1.1)
                continue;
            double y = side * (h.W / 2 + 0.7 + w / 2);
            if (Free(h.X, y, l, w, 2))
                Put("cargo", h.X, y, l, w, n: rng.Uniform(1.0, 1.8), m: rng.RandRange(3));
        }

        FunnelCasings(low);
        if (v.Funnels.Count > 0)   // the skylight over her engines, abaft the funnel
        {
            var f = v.Funnels.MinBy(f => f.X)!;
            if (Best(Math.Clamp(0.03 * hull.L, 2, 4.5), 2.2 * s, 1, f.X - 14, f.X + 8, f.X - f.L / 2 - 3, 1, (x, y) => Math.Abs(x - f.X + f.L / 2 + 3) + 1.5 * Math.Abs(y)) is { } p)
                Put("skylight", p.X, p.Y, Math.Clamp(0.03 * hull.L, 2, 4.5), 2.2 * s, n: 1.0);
        }
        // the poop: warping winch, way below, reel
        Near("winch", 2.3 * s, 2.2 * s, 1.1, stern + 0.075 * hull.L, 0, 5, 180);
        Near(Way, 2.0 * s, 1.3 * s, 1.1, stern + 0.05 * hull.L, 0.14 * hull.B, 5, n: 1.7);
        Near("reel", 1.5 * s, 1.4 * s, 1.1, stern + 0.035 * hull.L, -0.1 * hull.B, 5, 90);
        if (hull.L > 90)
            Ladder(0.02 * hull.L);
        DeckEdge(-0.3 * hull.L, 0.3 * hull.L);
        Walls_(-0.3 * hull.L, 0.3 * hull.L);
        Stations(-0.35 * hull.L, 0.3 * hull.L);
    }

    /// <summary>Round each funnel, over its boilers: cowls at its corners, or intakes along its sides.</summary>
    void FunnelCasings(Func<short, bool> low)
    {
        foreach (var f in v.Funnels.OrderByDescending(f => f.X))
        {
            double s = Math.Clamp(f.W / 5, 0.45, 1.15);
            if (kit.Vents == "cowl")
            {
                foreach (int e in new[] { 1, -1 })
                {
                    double d = 1.9 * s;
                    double wantX = f.X + e * (f.L / 2 + 0.2), wantY = f.W / 2 + 1.0 + d / 2;
                    if (Best(d, d, 3.5 * s, f.X - f.L / 2 - 4, f.X + f.L / 2 + 4, wantX, 1, (x, y) => double.Hypot(x - wantX, y - wantY) is var r && r < 5 ? r : Inf, true) is { } p)
                    {
                        Put("cowl", p.X, p.Y, d, d, n: 3.4 * s, m: 1);
                        Put("cowl", p.X, -p.Y, d, d, n: 3.4 * s, m: 1);
                    }
                }
                double g = Math.Min(3.4, 0.6 * f.L);   // the fan flats' gratings between them
                if (Best(g, 1.5, 0.3, f.X - f.L / 2, f.X + f.L / 2, f.X, 1, (x, y) => Math.Abs(x - f.X) + Math.Abs(y - f.W / 2 - 1.6) is var r && r < 4 ? r : Inf, true) is { } q)
                    foreach (int side in new[] { -1, 1 })
                        Put("grating", q.X, side * q.Y, g, 1.5);
            }
            else
            {
                double l = Math.Clamp(0.8 * f.L, 2.4, 7), w = Math.Clamp(0.32 * f.W, 1.1, 2.2);
                if (Best(l, w, 2.3, f.X - f.L / 2 - 2, f.X + f.L / 2 + 2, f.X, 1, (x, y) => Math.Abs(x - f.X) + 2 * Math.Abs(y - f.W / 2 - 0.9 - w / 2) is var r && r < 7 ? r : Inf, true) is { } p)
                    foreach (int side in new[] { -1, 1 })
                        Put("intake", p.X, side * p.Y, l, w, n: 2.2);
                foreach (int e in new[] { 1, -1 })
                    if (Best(1.6 * s, 1.6 * s, 1.6, f.X - f.L / 2 - 4, f.X + f.L / 2 + 4, f.X + e * (f.L / 2 + 1), 1, (x, y) => double.Hypot(x - f.X - e * (f.L / 2 + 1), y - 0.3 * f.W) is var r && r < 4 ? r : Inf, true) is { } q)
                        foreach (int side in new[] { -1, 1 })
                            Put("mushroom", q.X, side * q.Y, 1.6 * s, 1.6 * s, n: 1.5);
            }
        }
    }

    /// <summary>The boats: stowed side by side on their chocks within reach of what hoists them, the biggest first.</summary>
    void BoatDeck(double aft, double fore, Func<short, bool> low)
    {
        int count = (int)Math.Round(kit.Boats.Length * Math.Clamp((hull.L - 85) / 85, 0, 1));
        if (hull.L < 110)
            count = Math.Min(count, 1);
        if (count == 0)
            return;
        var boats = kit.Boats.Take(count).Where(b => hull.B > 14 || Boats[b].L < 11).ToList();
        // the hoist: a mast's derrick, or a pair of cranes abreast the after funnel; later masts carry no derricks
        bool cranes = kit.Hoist == "cranes" || kit.Vents == "trunk" || v.Masts.Count == 0;
        // amidships, between the bridge's front and the after upperworks' end, clear of the end turrets
        double lo = Math.Max(aft + 6, v.Blocks.Select(b => b.X0).DefaultIfEmpty(aft).Min() - 4), hi = Math.Min(fore - 6, v.Blocks.Select(b => b.X1).DefaultIfEmpty(fore).Max());
        if (kit.Vents != "cowl")   // no room on the low roofs among the guns: on any broad one
            low = s => !roofOf.TryGetValue(s, out var b) || b.Level <= 1 || b.W >= 8 && b.X1 - b.X0 > 18;
        double hub = cranes || v.Masts.Count == 0 ? v.Funnels.Select(f => f.X).DefaultIfEmpty(0).Min()
            : v.Masts.Where(m => m.X > lo - 10 && m.X < hi).Select(m => m.X).DefaultIfEmpty(v.Masts[^1].X).Min();
        double centre = hub, reach = 13 + 0.03 * hull.L;
        bool first = true;
        while (boats.Count > 0)
        {
            int take = Math.Min(boats.Count, kit.Stow == "line" ? 2 : first ? 4 : 3);
            Pt? at = null;
            double l = 0, w = 0;
            for (; take > 0 && at == null; take--)
            {
                var row = boats.Take(take).ToList();
                l = row.Max(b => Boats[b].L) + 0.4;
                w = row.Sum(b => Boats[b].W + 0.75) - 0.35;
                double c0 = centre;
                at = Best(l, w, 3.0, lo, hi, c0, 1, (x, y) => Math.Abs(x - c0) is var d && d < 4 * reach ? d + 0.35 * Math.Abs(y) + (d > reach + l / 2 ? 30 : 0) : Inf, false, low, (x, y) => Swept(x, y, l, w));
                if (at != null)
                    break;
            }
            if (at is not { } p)
            {
                boats.RemoveAt(0);   // no room for one this big: the next smaller
                continue;
            }
            if (first)
                centre = p.X;
            double y = p.Y - w / 2;
            var order = boats.GetRange(0, take);
            for (int i = take - 1; i > 0; i--)   // shuffled by hand: chance drawn inside a LINQ query comes out differently in an AOT build
            {
                int k = rng.RandRange(i + 1);
                (order[i], order[k]) = (order[k], order[i]);
            }
            foreach (var b in order)
            {
                var (bl, bw) = Boats[b];
                double dx = rng.Uniform(-0.5, 0.5) * (l - bl) * 0.8;
                items.Add(new Item(b, p.X + dx, y + bw / 2 + 0.2, bl, bw, rng.Random() < 0.12 ? 180 : 0, floor[Cell(p.X, p.Y)], 0, 0.55, rng.Random() < kit.Covered ? 1 : 0));
                y += bw + 0.75;
                boats.Remove(b);
                if (kit.Stow != "nested" || items[^1].M > 0 || b is not ("launch" or "pinnace" or "cutter"))
                    continue;
                // the biggest that goes inside, on her thwarts
                int inner = boats.FindIndex(o => !order.Contains(o) && Boats[o].L < bl - 1 && Boats[o].W < bw - 0.6);
                if (inner >= 0)
                {
                    var (il, iw) = Boats[boats[inner]];
                    items.Add(items[^1] with { Kind = boats[inner], L = il, W = iw, N = 1.15, M = 0, H = 1 });
                    boats.RemoveAt(inner);
                }
            }
            Take(p.X, p.Y, l, w);
            first = false;
        }
        var stowed = items.Where(i => Boats.ContainsKey(i.Kind)).ToList();
        if (stowed.Count == 0)
            return;
        double mid = stowed.Average(i => i.X), over = stowed.Max(i => i.Floor) + 4.4;   // what hoists them lies clear over them
        // a derrick only from a mast with nothing tall between it and the boats
        var hoist = cranes ? null : v.Masts.Where(m => Math.Abs(m.X - mid) < 26 && !v.Funnels.Any(f => f.X > Math.Min(m.X, mid) - 3 && f.X < Math.Max(m.X, mid) + 3))
            .OrderBy(m => Math.Abs(m.X - mid)).FirstOrDefault();
        if (hoist == null)
        {
            // a pair by the ship's sides, each jib laid over the middle of the nearest of its own side's boats
            Pt Aim(double x, double y) => stowed.Where(i => i.Y * y > 0 && double.Hypot(i.X - x, i.Y - y) > 4).OrderBy(i => double.Hypot(i.X - x, i.Y - y))
                .Select(i => new Pt(i.X, i.Y)).FirstOrDefault(new Pt(x + (mid > x ? 9 : -9), y));
            if (Best(1.7, 1.7, 4, lo, hi, mid, 0.5, (x, y) => y < 0.17 * hull.B ? Inf : 0.5 * Math.Abs(x - mid) + Math.Abs(y - 0.33 * hull.B), true, low,
                    (x, y) => Over(x, y, Aim(x, y)) || Over(x, -y, Aim(x, -y))) is { } p)
                foreach (int side in new[] { -1, 1 })
                {
                    double y = side * p.Y;
                    var to = Aim(p.X, y);
                    Put("boat_crane", p.X, y, 1.7, 1.7, n: Math.Atan2(to.Y - y, to.X - p.X) * 180 / Math.PI, m: Math.Clamp(double.Hypot(to.X - p.X, to.Y - y), 7, 12),
                        h: over - floor[Cell(p.X, y)]);
                }
        }
        else
        {
            var m = hoist;
            var big = stowed.OrderBy(i => double.Hypot(i.X - m.X, i.Y)).First();
            double a = Math.Atan2(big.Y - m.Y, mid - m.X), len = Math.Clamp(Math.Abs(mid - m.X) + 7, 9, 17);
            if (Math.Abs(Math.Sin(a)) > 0.5)
                a = Math.Sign(mid - m.X) >= 0 ? 0.12 : Math.PI - 0.12;
            items.Add(new Item("derrick", m.X, m.Y, len, 0.5, a * 180 / Math.PI, big.Floor, 0, over - big.Floor));
        }
    }

    /// <summary>Whether a main turret trains over a box.</summary>
    bool Swept(double x, double y, double l, double w) => v.Mounts.Any(m => m.Kind == ComponentKind.Main && !m.Casemate
        && double.Hypot(Math.Max(0, Math.Abs(x - m.X) - l / 2), Math.Max(0, Math.Abs(y - m.Y) - w / 2)) < 1.25 * v.TurretTypes[m.Type].R + 1);

    /// <summary>Whether a crane's jib from (x, y) toward a point would lie over a mount, a funnel or a mast.</summary>
    bool Over(double x, double y, Pt to)
    {
        double d = Math.Max(double.Hypot(to.X - x, to.Y - y), 0.1), reach = Math.Clamp(d, 7, 12);
        for (double u = 1.5; u <= reach + 0.5; u += 0.7)
        {
            double px = x + (to.X - x) * u / d, py = y + (to.Y - y) * u / d;
            foreach (var m in v.Mounts)
                if (!m.Casemate && double.Hypot(px - m.X, py - m.Y) < v.TurretTypes[m.Type].R + 0.4)
                    return true;
            foreach (var f in v.Funnels)
                if (Math.Abs(px - f.X) < f.L / 2 + 0.5 && Math.Abs(py - f.Y) < f.W / 2 + 0.5)
                    return true;
            foreach (var m in v.Masts)
                if (double.Hypot(px - m.X, py - m.Y) < 1.6)
                    return true;
        }
        return false;
    }

    /// <summary>Over the engine rooms a long skylight with its ventilators; over boiler rooms with no funnel near, gratings.</summary>
    void Machinery(Func<short, bool> low)
    {
        var rooms = v.EngineRooms;
        if (rooms.Count == 0)
            return;
        double a = rooms.Min(r => r.X0), b = rooms.Max(r => r.X1), mid = (a + b) / 2;
        double l = Math.Clamp(0.028 * hull.L, 1.8, 6.5), w = Math.Clamp(0.12 * hull.B, 1.1, 3.2);
        int n = kit.Vents == "trunk" ? 1 : capital > 0.6 ? 2 : 1;
        for (int k = 0; k < n; k++)
        {
            double at = n == 1 ? mid : a + (b - a) * (k + 0.5) / n;
            if (Best(l, w, 1.0, a - 6, b + 6, at, 1, (x, y) => Math.Abs(x - at) + 0.8 * Math.Abs(y), false, low) is not { } p)
                continue;
            Put(kit.Vents == "trunk" ? "hatch_plate" : "skylight", p.X, p.Y, l, w, n: 1.0);
            if (kit.Vents == "cowl")
            {
                double d = Math.Clamp(0.05 * hull.B, 0.7, 1.4);
                foreach (int e in new[] { -1, 1 })
                    if (Best(d, d, 2.6, p.X - l, p.X + l, p.X + e * (l / 2 + 0.6), 1, (x, y) => double.Hypot(x - p.X - e * (l / 2 + 0.6), y - w / 2 - 1.3) is var r && r < 4 ? r : Inf, true) is { } q)
                        foreach (int side in new[] { -1, 1 })
                            Put("cowl", q.X, side * q.Y, d, d, n: 2.5, m: e);
            }
            else if (Best(2.6, 1.4, 2.0, p.X - l, p.X + l, p.X, 1, (x, y) => double.Hypot(x - p.X, y - w / 2 - 2) is var r && r < 7 ? r : Inf, true) is { } q)
                foreach (int side in new[] { -1, 1 })
                    Put("intake", q.X, side * q.Y, 2.6, 1.4, n: 1.7);
        }
    }

    /// <summary>The sea boats at their davits by the ship's side, ready to lower: one each side abaft the bridge, and aft.</summary>
    void SeaBoats(double aft, double fore, Func<short, bool> low)
    {
        string b = hull.L < 75 ? "dinghy" : hull.L < 100 ? "whaler" : kit.SeaBoat;
        var (l, w) = Boats[b];
        int n = hull.L < 130 ? 1 : kit.SeaBoats;
        double bridge = v.Blocks.Where(k => k.Role == "bridge").Select(k => k.X0).DefaultIfEmpty(0.2 * hull.L).Min();
        for (int k = 0; k < n; k++)
        {
            double want = k == 0 ? bridge - 0.06 * hull.L : aft + 0.45 * (bridge - aft);
            if (Best(l + 1.6, w + 0.5, 1.6, aft - 4, fore, want, 1, (x, y) => Edge(x) - y - w / 2 is var e && e > (Nets ? 0.25 : 0) && e < 1.8 ? Math.Abs(x - want) + 3 * e : Inf, true) is { } p)
                foreach (int side in new[] { -1, 1 })
                {
                    Take(p.X, side * p.Y, l + 1.6, w + 0.5, 0.3);
                    items.Add(new Item(b, p.X, side * p.Y, l, w, 0, floor[Cell(p.X, p.Y)], side, 0.8, k == 1 ? 1 : 0));
                    items.Add(new Item("davits", p.X, side * p.Y, l, w, 0, floor[Cell(p.X, p.Y)], side, 2.9));
                }
        }
    }

    /// <summary>Light deckhouses where the ground amidships is widest: galley, workshops, fan rooms. What gives an open deck
    /// its middle sizes.</summary>
    void Houses(double aft, double fore, Func<short, bool> low)
    {
        int n = (int)Math.Round(4 * capital * kit.Busy);
        for (int k = 0; k < n; k++)
        {
            double l = rng.Uniform(3.6, 7.5), w = rng.Uniform(2.4, 3.8), want = aft + (fore - aft) * rng.Uniform(0.15, 0.85);
            double side = rng.Random() < 0.5 ? -1 : 1, lane = rng.Uniform(0, 0.22) * hull.B;
            if (Best(l + 0.8, w + 0.8, 2.4, aft + 8, fore - 8, want, 0.25, (x, y) => 0.25 * Math.Abs(x - want) + Math.Abs(y - side * lane) + (WallAt(x, y) is var q && q < 3.4 ? 4 : 0), false, low) is { } p)
                Put("house", p.X, p.Y, l, w, n: rng.Uniform(1.9, 2.3), m: rng.RandRange(3) + (kit.Vents == "trunk" ? 3 : 0));
        }
    }

    /// <summary>The ends: capstans, the way below, the cabins' skylights aft, the spare anchor and hawser reels forward.</summary>
    void Ends(double aft, double fore)
    {
        double s = 0.55 + 0.45 * capital;
        double chain = v.Dressing.ChainX ?? 0.4 * hull.L;
        double bow = Math.Max(chain - 2, fore + 6), stern = hull.X0;
        void One(string kind, double l, double w, double h, double x, double y, double spread, double deg = 0, double n = 0, double m = 0)
        {
            bool turned = deg is 90 or -90;
            if (Best(turned ? w : l, turned ? l : w, h, x - spread, x + spread, x, 1, (a, b) => Math.Abs(a - x) + 1.5 * Math.Abs(b - y)) is { } p)
                Put(kind, p.X, p.Y, l, w, deg, n, m);
        }
        void Two(string kind, double l, double w, double h, double x, double y, double spread, double n = 0, double m = 0)
        {
            if (Best(l, w, h, x - spread, x + spread, x, 1, (a, b) => Math.Abs(a - x) + 1.5 * Math.Abs(b - y), true) is { } p)
                foreach (int side in new[] { -1, 1 })
                    Put(kind, p.X, side * p.Y, l, w, 0, n, m);
        }
        One("capstan", 1.5 * s, 1.5 * s, 1.1, chain - 2.6, 0, 4);
        if (hull.L > 90)
        {
            One(Way, 2.4 * s, 1.5 * s, 1.0, chain - 7, 0.05 * hull.B, 8, n: 1.9 * s);
            One("reel", 1.9 * s, 1.7 * s, 1.2, chain - 9, -0.17 * hull.B, 7, rng.Random() < 0.5 ? 0 : 90);
            One("anchor", 3.4 * s, 2.0 * s, 0.5, chain - 5, 0.22 * hull.B, 9, 0);
            Two("mushroom", 0.8 * s, 0.8 * s, 0.7, chain + 0.06 * hull.L, 0.9, 5, n: 0.8);
            Two("mushroom", 0.9 * s, 0.9 * s, 0.8, chain - 12, 0.12 * hull.B, 6, n: 0.9);
        }
        // the quarterdeck
        double q0 = stern + 0.035 * hull.L, q1 = aft - 3, q = q1 - q0;
        if (q < 6)
            return;
        One("capstan", 1.4 * s, 1.4 * s, 1.0, q0 + 0.22 * q, 0, 5);
        One(Way, 2.6 * s, 1.6 * s, 1.0, q0 + 0.62 * q, 0.09 * hull.B, 6, 180, n: 1.9 * s);
        One("reel", 1.7 * s, 1.6 * s, 1.2, q0 + 0.12 * q, 0.12 * hull.B, 5, 90);
        if (kit.Vents != "trunk" && hull.L > 90)
        {
            One("skylight", 3.0 * s, 1.9 * s, 0.9, q0 + 0.45 * q, 0, 6, n: 0.8);
            One("skylight", 1.8 * s, 1.5 * s, 0.8, q0 + 0.72 * q, -0.12 * hull.B, 6, n: 0.7);
        }
        else if (hull.L > 90)
        {
            One("hatch_plate", 2.6 * s, 2.2 * s, 0.5, q0 + 0.42 * q, 0, 6);
            One("hatch_plate", 1.6 * s, 1.4 * s, 0.4, q0 + 0.75 * q, -0.15 * hull.B, 6);
        }
        Two("mushroom", 0.9 * s, 0.9 * s, 0.8, q0 + 0.33 * q, 0.13 * hull.B, 6, n: 0.9);
        Two("mushroom", 0.65 * s, 0.65 * s, 0.6, q0 + 0.8 * q, 0.2 * hull.B, 6, n: 0.7);
        if (hull.L > 120)   // the accommodation ladders, stowed along the edge
            Ladder(q0 + 0.55 * q);
    }

    void Ladder(double x)
    {
        if (Best(7.5, 0.9, 0.6, x - 14, x + 14, x, 1, (a, b) => Edge(a) - b - 0.45 is var e && e > (Nets ? 0.25 : 0) && e < 1.5 ? Math.Abs(a - x) + 5 * e : Inf, true) is { } p)
            foreach (int side in new[] { -1, 1 })
            {
                double yy = side * p.Y, slope = Math.Atan((hull.HalfWidth(p.X + 3) - hull.HalfWidth(p.X - 3)) / 6) * 180 / Math.PI;
                Take(p.X, yy, 7.5, 0.9, 0.2);
                items.Add(new Item("ladder", p.X, yy, 7.2, 0.8, side * slope, floor[Cell(p.X, yy)], side));
            }
    }

    /// <summary>Ready-use lockers in an arc behind each light gun, and by the open secondary mounts.</summary>
    void AtGuns()
    {
        foreach (var a in v.AaMounts)
        {
            double l = a.R > 1.8 ? 1.5 : 0.95, w = 0.6, back = a.Dir + 180;
            int n = 0;
            foreach (double t in new[] { 0, 38, -38, 76, -76 })
            {
                if (n >= (a.R > 1.8 ? kit.Lockers : Math.Min(1, kit.Lockers)))
                    break;
                double b = (back + t) * Math.PI / 180, r = a.R + 1.25, x = a.X + r * Math.Cos(b), y = a.Y + r * Math.Sin(b);
                // against the gun's own clear ring: only what stood there before it counts
                double ends = l / 2 - 0.3, ax = -Math.Sin(b) * ends, ay = Math.Cos(b) * ends;
                if (!Free(x, y, 0.7, 0.7, 0.9) || !Free(x + ax, y + ay, 0.6, 0.6, 0.9) || !Free(x - ax, y - ay, 0.6, 0.6, 0.9))
                    continue;
                Put("locker", x, y, l, w, back + t + 90, n: 0.85, gap: 0.05);
                n++;
            }
        }
    }

    /// <summary>Carley floats against the upperworks' walls in stacks, or raft canisters on their racks.</summary>
    void Rafts(Func<short, bool> low)
    {
        int n = (int)Math.Round(kit.Rafts * hull.L / 200);
        bool can = kit.Raft == "canister";
        for (int k = 0; k < n; k += 2)
        {
            bool big = !can && k % 4 == 0 && hull.L > 100;
            var (l, w) = can ? (rng.Random() < 0.5 ? 3.3 : 5.0, 1.5) : big ? (3.7, 1.9) : (2.7, 1.4);
            double want = hull.L * rng.Uniform(-0.3, 0.3);
            if (Best(l, w, 1.0, -0.4 * hull.L, 0.38 * hull.L, want, 0.2, (x, y) => 0.2 * Math.Abs(x - want) + 3 * Math.Min(Math.Abs(WallAt(x, y + w / 2) - 0.4), Math.Min(Math.Abs(WallAt(x, y - w / 2) - 0.4), 1.2 + Math.Abs(Edge(x) - y - w / 2 - 1.3))), true) is { } p)
                foreach (int side in new[] { -1, 1 })
                    Put(can ? "canister" : "carley", p.X, side * p.Y, l, w, 0, can ? Math.Round(l / 1.7) : rng.Random() < 0.4 ? 2 : 1, k, 0.35);
        }
    }

    /// <summary>What runs along the deck's edge, under and between all else: the nets rolled on their shelf, the degaussing
    /// cable; broken where a part of the ship stands there.</summary>
    void AlongEdge(double aft, double fore)
    {
        bool Bare(double x, double y) => Cell(x, y) is var c && surf[c] != 0 && !shut[c] && !roofOf.ContainsKey(surf[c]);
        if (Nets)
            foreach (int side in new[] { -1, 1 })
                for (double x = aft - 2; x < fore + 2; x += 4)
                {
                    double y = side * (hull.HalfWidth(x) - 0.45);
                    if (Bare(x, side * (Edge(x) - 0.5)))
                        items.Add(new Item("net", x, y, 4, 0.6, side * Math.Atan((hull.HalfWidth(x + 2) - hull.HalfWidth(x - 2)) / 4) * 180 / Math.PI, floor[Cell(x, side * (Edge(x) - 0.5))], side, rng.Uniform(0.24, 0.34)));
                }
        if (kit.Cable && hull.L > 80)
            foreach (int side in new[] { -1, 1 })
                for (double x = hull.X0 + 5; x < hull.X1 - 8; x += 4)
                {
                    double y = side * (hull.HalfWidth(x) - 0.42), y1 = side * (hull.HalfWidth(x + 4) - 0.42);
                    if (Bare(x, side * (Edge(x) - 0.4)) && Bare(x + 4, side * (Edge(x + 4) - 0.4)))
                        items.Add(new Item("cable", x + 2, (y + y1) / 2, double.Hypot(4, y1 - y), 0.2, Math.Atan2(y1 - y, 4) * 180 / Math.PI, floor[Cell(x + 2, side * (Edge(x + 2) - 0.4))], side));
                }
    }

    /// <summary>Along the deck's edge: boat booms, midship bitts, coaling scuttles.</summary>
    void DeckEdge(double aft, double fore)
    {
        // the boat booms, spars along the edge abreast the bridge
        if (hull.L > 110)
            foreach (int side in new[] { -1, 1 })
                for (double x = fore - 4; x > fore - 34; x -= 1)
                {
                    double x1 = x - 11.5, ya = side * (Edge(x) - 0.6), yb = side * (Edge(x1) - 0.6);
                    short ground = surf[Cell(x, ya)];
                    double On(double i) => ya + (yb - ya) * i / 23;
                    if (Enumerable.Range(0, 70).All(i => Free(x - i / 6.0, On(i / 3.0), 0.45, 0.7, 0.5, s => s == ground)))
                    {
                        for (int i = 0; i < 24; i++)
                            Take(x - 0.5 * i, On(i), 0.5, 0.4, 0.15);
                        items.Add(new Item("spar", (x + x1) / 2, (ya + yb) / 2, double.Hypot(x - x1, ya - yb), 0.3, Math.Atan2(ya - yb, x - x1) * 180 / Math.PI, floor[Cell(x, ya)], side));
                        break;
                    }
                }
        // bitts and a fairlead at the quarter points
        if (hull.L > 70)
            foreach (double u in new[] { 0.24, 0.04, -0.2 })
                if (Best(1.8, 0.7, 0.7, u * hull.L - 8, u * hull.L + 8, u * hull.L, 1, (x, y) => Edge(x) - y - 0.9 is var e && Math.Abs(e) < 0.5 ? Math.Abs(x - u * hull.L) : Inf, true) is { } p)
                    foreach (int side in new[] { -1, 1 })
                        Put("bitts", p.X, side * p.Y, 1.8, 0.7, gap: 0.3);
        if (kit.Coal && hull.L > 60)
        {
            double a = v.Funnels.Select(f => f.X - f.L).DefaultIfEmpty(-0.1 * hull.L).Min() - 6, b = v.Funnels.Select(f => f.X + f.L).DefaultIfEmpty(0.1 * hull.L).Max() + 6;
            for (double x = a; x <= b; x += 4.8)
                foreach (int side in new[] { -1, 1 })
                    if (Free(x, side * (Edge(x) - 1.7), 0.8, 0.8, 0.1, s => !roofOf.ContainsKey(s)))
                        Put("scuttle", x, side * (Edge(x) - 1.7), 0.7, 0.7, gap: 0.1);
        }
    }

    /// <summary>Along the walls of the upperworks: lockers, hose reels, doors' steps, vents.</summary>
    void Walls_(double aft, double fore)
    {
        int n = (int)(hull.L / 14 * kit.Busy);
        for (int k = 0; k < n; k++)
        {
            string kind = rng.Choice(["locker", "locker", "hose", "vent_box", "lockers"]);
            var (l, w, h) = kind switch { "locker" => (rng.Uniform(1.0, 2.2), 0.65, 1.0), "hose" => (0.8, 0.5, 0.9), "vent_box" => (1.1, 0.9, 1.5), _ => (3.4, 0.7, 1.3) };
            double want = hull.L * rng.Uniform(-0.3, 0.3), side = rng.Random() < 0.5 ? -1 : 1;
            if (Best(l, w, h, -0.42 * hull.L, 0.42 * hull.L, want, 0.12, (x, y) => y * side < 0 ? Inf : 0.12 * Math.Abs(x - want) + 4 * Math.Abs(Math.Min(WallAt(x, y - w / 2), WallAt(x, y + w / 2)) - 0.35)) is { } p
                && Math.Min(WallAt(p.X, p.Y - w / 2), WallAt(p.X, p.Y + w / 2)) < 1.2)
                Put(kind, p.X, p.Y, l, w, 0, h, gap: 0.3);
        }
    }

    /// <summary>Hammocks rolled and lashed round the open bridges against splinters.</summary>
    void Mantlets()
    {
        foreach (var b in v.Blocks.Where(b => b.Open))
        {
            double z = v.DeckM + b.Top;
            for (int i = 0; i < b.Outline.Count; i++)
            {
                var (p, q) = (b.Outline[i], b.Outline[(i + 1) % b.Outline.Count]);
                double dx = q.X - p.X, dy = q.Y - p.Y, l = double.Hypot(dx, dy);
                if (l < 1.5 || Math.Abs(v.FloorAt((p.X + q.X) / 2, (p.Y + q.Y) / 2) - z) > 3)   // a corner's chamfer
                    continue;
                items.Add(new Item("mantlet", (p.X + q.X) / 2, (p.Y + q.Y) / 2, l - 0.5, 0.5, Math.Atan2(dy, dx) * 180 / Math.PI, z));
            }
        }
    }

    /// <summary>What is left open gets the ship's daily life in small groups: a way below with its vent and locker, winches,
    /// reels; and flush plates in the deck.</summary>
    void Stations(double aft, double fore)
    {
        int n = (int)(hull.L * hull.B / 330 * kit.Busy);
        for (int k = 0; k < n; k++)
        {
            double want = rng.Uniform(aft - 4, fore + 4), lane = rng.Uniform(-0.4, 0.4) * hull.B;
            Func<double, double, double> near = (x, y) => 0.5 * Math.Abs(x - want) + Math.Abs(y - lane);
            switch (rng.RandRange(5))
            {
                case 0:
                    if (Best(4.2, 1.7, 1.2, aft - 12, fore + 12, want, 0.5, near) is { } p)
                    {
                        Put(Way, p.X - 0.8, p.Y, 2.2, 1.4, rng.Random() < 0.5 ? 0 : 180, 1.7, gap: 0.2);
                        Put("mushroom", p.X + 1.2, p.Y - 0.35, 0.7, 0.7, n: 0.8, gap: 0.2);
                        Put("mushroom", p.X + 1.9, p.Y + 0.45, 0.5, 0.5, n: 0.6, gap: 0.5);
                    }
                    break;
                case 1:
                    if (Best(2.6, 2.0, 1.2, aft - 6, fore + 6, want, 0.5, near) is { } w)
                        Put("winch", w.X, w.Y, 2.4, 1.9, rng.Random() < 0.5 ? 0 : 180);
                    break;
                case 2:
                    if (Best(2.1, 1.8, 0.6, aft - 12, fore + 12, want, 0.5, near) is { } h)
                        Put("hatch_plate", h.X, h.Y, 1.9, 1.6);
                    break;
                case 3:
                    if (Best(1.9, 1.6, 1.2, aft - 12, fore + 12, want, 0.5, near) is { } r)
                        Put("reel", r.X, r.Y, 1.8, 1.5, rng.Random() < 0.5 ? 0 : 90);
                    break;
                default:
                    if (kit.Vents == "cowl" ? Best(1, 1, 2.0, aft - 6, fore + 6, want, 0.5, near) is { } c : false)
                        Put("cowl", c.X, c.Y, 0.9, 0.9, n: 1.9, m: rng.Random() < 0.5 ? 1 : -1);
                    break;
            }
        }
        for (int k = 0; k < hull.L * hull.B / 60; k++)   // flush manholes and deck plates
        {
            double x = rng.Uniform(hull.X0 + 4, hull.X1 - 8), y = Math.Round(rng.Uniform(-0.85, 0.85) * Edge(x) / 0.8) * 0.8;
            if (Free(x, y, 0.8, 0.8, 0.05))
                Put("manhole", x, y, rng.Random() < 0.5 ? 0.62 : 0.8, 0.5, gap: 0);
        }
    }
}
