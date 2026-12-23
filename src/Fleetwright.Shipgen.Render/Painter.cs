namespace Fleetwright.Shipgen.Render;

/// <summary>shipgen.py's drawing primitives: each adds display-list nodes in ship-local metres. The render path always
/// drew with shadows off (the game casts them from the height map), so the baked drop shadows aren't ported.</summary>
public sealed class Painter
{
    public readonly Palette P;         // the palette (DefaultPalette under the look's)
    public readonly Shapes Shapes;     // the look's drawing variations (Looks.Shapes)
    public List<(List<Pt> Pts, string Col)> Dazzle = [];   // dazzle camouflage panels, set by HullArt
    public readonly double Sw;         // outline width: at least ~0.6 px whatever the scale

    /// <summary>Whether shapes are outlined in ink: the side view's are, the plan's have their edges from the light
    /// (docs/visuals/sprite-rework.md, "The look: rules").</summary>
    public bool Ink { get; init; } = true;

    public Painter(Palette palette, double scale, Shapes? shapes)
    {
        P = palette;
        Shapes = shapes ?? new Shapes();
        Sw = Math.Max(0.12, 0.6 / scale);
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>Palette colour by key, keyed with it (<see cref="Rgb.Keyed"/>): its material follows it.</summary>
    public string C(string key) => Rgb.Keyed(P[key], key);

    /// <summary>The palette's colour for key, keyed, or fallback (as it is) when it has none.</summary>
    public string Or(string key, string fallback) => P.TryGet(key, out var c) ? Rgb.Keyed(c, key) : fallback;

    /// <summary>The outline: palette "line", sw * k wide, round joins (Painter.stroke); none without <see cref="Ink"/>.</summary>
    public T Ln<T>(T n, double k = 1.0) where T : Node
    {
        if (Ink)
            n.Stroke(C("line"), Sw * k).Join("round");
        return n;
    }

    /// <summary>k &lt; 1 darkens, k &gt; 1 lightens toward white.</summary>
    public static string Shade(string hex, double k)
    {
        Span<long> c = [Convert.ToInt32(hex[1..3], 16), Convert.ToInt32(hex[3..5], 16), Convert.ToInt32(hex[5..7], 16)];
        for (int i = 0; i < 3; i++)
            c[i] = k <= 1 ? (long)Math.Round(c[i] * k) : (long)Math.Round(c[i] + (255 - c[i]) * (k - 1));
        string o = "#" + string.Concat(c.ToArray().Select(v => Math.Max(0L, Math.Min(255L, v)).ToString("x2")));
        return Rgb.KeyOf(hex) is { } key ? Rgb.Keyed(o, key) : o;   // a shade of a keyed colour keeps its material
    }

    /// <summary>A superstructure level's paint (1 the lowest) on the plan: a ship is one grey, and height is the shadows' to
    /// tell, so the palette's ramp closes to a third of its spread.</summary>
    public string Level(long lvl)
    {
        var cols = P.Colours("levels");
        string a = cols[0], b = At(cols, Math.Clamp(lvl, 1, cols.Count) - 1);
        return Rgb.Keyed(Looks.AdjustColour(a, new Looks.Adjust(Tint: (b, 0.35))), "levels");
    }

    /// <summary>The guns' paint on the plan: the ship's own grey, a shade down toward the look's barrels (a Victorian's are
    /// black).</summary>
    public string Gun(bool black) => black ? C("barrel")
        : Rgb.Keyed(Looks.AdjustColour(Rgb.Plain(C("turret")), new Looks.Adjust(Tint: (Rgb.Plain(C("barrel")), 0.35))), "barrel");

    /// <summary>A roof's or an open platform's deck: a shade under its walls.</summary>
    public string RoofDeck(long lvl) => Shade(Level(lvl), 0.93);

    /// <summary>A list item by Python index (negative counts from the end).</summary>
    public static T At<T>(IReadOnlyList<T> l, long i) => l[(int)(i < 0 ? i + l.Count : i)];

    /// <summary>Rectangle with separate corner radii for the front (+x) and back (-x) ends (shipgen.rrect_path).</summary>
    public static PathData RrectPath(double x0, double y0, double x1, double y1, double rf = 0.0, double rb = 0.0)
    {
        double h = (y1 - y0) / 2;
        rf = Math.Min(rf, Math.Min(h, (x1 - x0) / 2));
        rb = Math.Min(rb, Math.Min(h, (x1 - x0) / 2));
        var d = new PathData().M(x0 + rb, y0).L(x1 - rf, y0);
        if (rf > 0)
            d.A(rf, rf, 0, false, true, x1, y0 + rf);
        d.L(x1, y1 - rf);
        if (rf > 0)
            d.A(rf, rf, 0, false, true, x1 - rf, y1);
        d.L(x0 + rb, y1);
        if (rb > 0)
            d.A(rb, rb, 0, false, true, x0, y1 - rb);
        d.L(x0, y0 + rb);
        if (rb > 0)
            d.A(rb, rb, 0, false, true, x0 + rb, y0);
        return d.Z();
    }

    public static PathData Poly(IEnumerable<Pt> pts) => PathData.Poly(pts);

    /// <summary>The hull (or an inset deck) outline.</summary>
    public static PathData HullPath(Planform hull, double inset = 0.0, double? maxHw = null, double? xMin = null,
        double? xMax = null, int n = 260) => Poly(hull.Points(inset, maxHw, xMin, xMax, n));

    /// <summary>The dazzle panels clipped to the outline d, or null with no dazzle; finish: the surface's they are
    /// painted on.</summary>
    public Node? Dazzled(PathData d, double opacity = 1.0, Finish finish = Finish.Paint)
    {
        if (Dazzle.Count == 0 || opacity <= 0)
            return null;
        var g = new Group { Clip = [new PathNode(d)] }.Finish(finish);
        if (opacity < 1)
            g.Opacity(opacity);
        foreach (var (pts, col) in Dazzle)
            g.Items.Add(new PathNode(Poly(pts)).Fill(col));
        return g;
    }

    static void Add(List<Node> o, Node? n)
    {
        if (n != null)
            o.Add(n);
    }

    // ------------------------------------------------------------------ parts

    // Each draws into its part's nodes (Parts.At), its solids at their heights: z the part's top, metres above the
    // waterline (Style.Relief). What carries no relief is paint on them.

    /// <summary>AA guns (baked into the hull layers; too small to rotate usefully).</summary>
    public void Aa(List<Node> o, TopView.Aa a, double z)
    {
        var cfg = Geometry.AaCfg[a.Type];
        double x = a.X, y = a.Y, d = a.Dir;
        double r = cfg.R, ln = cfg.BarrelLen, bw = cfg.BarrelW, sp = cfg.Spacing;
        long n = cfg.Barrels;
        var g = new Group().Tr(new Translate(x, y), new Rotate(d));
        double tub = Math.Max(r * 1.05, 0.8), rim = z - 0.35;   // a splinter tub, the gun standing over its rim
        g.Items.Add(new CircleNode(0, 0, tub).Fill(Level(1)).Plateau(rim).Bevel(0.06, 0.05));
        g.Items.Add(new CircleNode(0, 0, tub - 0.14).Fill(Shade(Level(1), 0.6)).Plateau(rim - 0.9));
        g.Items.Add(new RectNode(-0.5 * r, -0.42 * r, 0.75 * r, 0.84 * r, 0.1).Fill(C("turret")).Plateau(z - 0.1).Bevel(0.12, 0.12));
        for (int i = 0; i < n; i++)
        {
            double yy = (i - (n - 1) / 2.0) * sp, w = Math.Max(bw, 0.12);
            g.Items.Add(new RectNode(0, yy - w / 2, ln, w).Fill(C("barrel")).Profile(Relief.Cylinder(0, yy, ln, yy, w / 2, z)).Hang());
        }
        o.Add(g);
    }

    /// <summary>A searchlight seen from above: its platform with a rail, the drum on it, the glass facing ahead.</summary>
    public void Searchlight(List<Node> o, TopView.Light l, double z)
    {
        double x = l.X, y = l.Y, r = l.R;
        double a = Math.Abs(y) < 0.5 ? 0 : y > 0 ? 35 : -35;   // turned out from the side
        o.Add(new CircleNode(x, y, r * 1.12).Fill(Level(1)).Plateau(z - r * 1.5).Bevel(0.08, 0.08).Hang(l.Aloft));
        var g = new Group().Tr(new Translate(x, y), new Rotate(a));
        g.Items.Add(new RectNode(-0.55 * r, -0.62 * r, 1.1 * r, 1.24 * r, 0.25 * r).Fill(Shade(C("fitting"), 1.3))
            .Profile(Relief.Cylinder(0, 0, 1, 0, 0.64 * r, z)).Hang(l.Aloft));
        g.Items.Add(new RectNode(0.5 * r, -0.56 * r, 0.2 * r, 1.12 * r).Fill("#cfd6d2").Mat("glass").Profile(Relief.Cylinder(0, 0, 1, 0, 0.58 * r, z - 0.1)).Hang(l.Aloft));
        o.Add(g);
    }

    public void Fitting(List<Node> o, Fitting ft) => Fitting(o, ft.X, ft.Y, ft.L, ft.W, ft.Color, ft.R);

    /// <summary>A coloured box: colour a palette key or a colour, its corners rounded r (by default a fifth of its
    /// shorter side); z its top, null for one that is only paint.</summary>
    public void Fitting(List<Node> o, double x, double y, double l, double w, string colour, double? r = null, double? z = null)
    {
        double rr = r ?? Math.Min(l, w) * 0.2;
        var n = Ln(new PathNode(RrectPath(x - l / 2, y - w / 2, x + l / 2, y + w / 2, rr, rr)).Fill(P.Or(colour, colour)), 0.8);
        o.Add(z is { } top ? n.Plateau(top).Bevel(0.12, 0.12) : n);
    }

    /// <summary>A guardrail round an outline: its wire, faint, and the stanchions. Too thin to throw a shadow worth its pixels.</summary>
    public void Rail(List<Node> o, PathData d, double step)
    {
        o.Add(new PathNode(d).Fill("none").Stroke(C("mast"), 0.05).StrokeOp(0.5));
        o.Add(new PathNode(d).Fill("none").Stroke(Shade(C("mast"), 1.4), 0.12).Dash(0.12, step));
    }

    /// <summary>The splinter bulwark round an open platform, metres high.</summary>
    const double Bulwark = 0.95;

    /// <summary>Superstructure block: a deckhouse with its roof, or an open platform inside its bulwark.</summary>
    public void Block(List<Node> o, TopView.Block b, double z)
    {
        if (b.Director != null)
        {
            Director(o, b, z);
            return;
        }
        long lvl = b.Level;
        double x0 = b.X0, x1 = b.X1, y = b.Y, w = b.W;
        double rf = b.Rf, rb = b.Rb;
        var mode = Shapes.Blocks;
        PathData d;
        if (b.Points is { Count: > 0 })       // the layout's own outline, sharp-cornered
            d = Poly(b.Points);
        else if (mode == "chamfer")     // cut corners instead of round ones
        {
            double h = w / 2;
            double cf = Math.Min(rf, Math.Min(h, (x1 - x0) / 2)), cb = Math.Min(rb, Math.Min(h, (x1 - x0) / 2));
            d = Poly([new(x0 + cb, y - h), new(x1 - cf, y - h), new(x1, y - h + cf), new(x1, y + h - cf), new(x1 - cf, y + h),
                      new(x0 + cb, y + h), new(x0, y + h - cb), new(x0, y - h + cb)]);
        }
        else if (mode == "tower" && lvl >= (Shapes.TowerLevel ?? 3))   // a round-fronted tower bridge
            d = RrectPath(x0, y - w / 2, x1, y + w / 2, Math.Min(w / 2, (x1 - x0) * 0.6), rb * 0.4);
        else
        {
            double kf, kb;
            if (Shapes.BlockRound is { Length: > 0 } br)
                (kf, kb) = (br[0], br[1]);
            else
                (kf, kb) = mode switch
                {
                    "boxy" => (0.35, 0.35), "soft" => (1.6, 1.4), "bowfront" => (1.5, 0.4), "tower" => (1.2, 0.5),
                    _ => (1.0, 1.0),
                };
            d = RrectPath(x0, y - w / 2, x1, y + w / 2, rf * kf, rb * kb);
        }
        string col = Level(lvl);
        double rim = b.Open ? z + Bulwark : z;
        o.Add(new PathNode(d).Fill(col).Plateau(rim).Bevel(b.Open ? 0.05 : 0.14, b.Open ? 0.04 : 0.14));
        Add(o, Dazzled(d, Shapes.DazzleUpperworks ?? 1.0));
        var inner = Poly(InsetPolygon(b.Outline, b.Open ? 0.18 : 0.4));   // the platform inside its bulwark, or the roof's deck
        o.Add(b.Open ? new PathNode(inner).Fill(RoofDeck(lvl)).Finish(Finish.Roof).Plateau(z) : new PathNode(inner).Fill(RoofDeck(lvl)).Finish(Finish.Roof));
        if (!b.Open)
            Add(o, Dazzled(inner, Shapes.DazzleUpperworks ?? 1.0, Finish.Roof));
    }

    /// <summary>A fire-control director on its roof, facing ahead, drawn from Geometry.DirectorParts (the same shape
    /// as its hitbox): the hood, the rangefinder's tube and end hoods sticking out each side, and a radar aerial on
    /// the hood's roof when it has one. Without a rangefinder (a gyro sight): a round tub with the sight in it.</summary>
    public void Director(List<Node> o, TopView.Block b, double z)
    {
        var dr = b.Director!;
        double x0 = b.X0, x1 = b.X1, y = b.Y, w = b.W;
        double l = x1 - x0, xc = (x0 + x1) / 2;
        double rf = dr.RangefinderM;
        var parts = Geometry.DirectorParts(xc, y, l, w, rf);
        string col = C("turret");
        var hood = Poly(parts.Hood);
        if (rf != 0)
        {
            // the hood's faces slope off a flat roof; the rangefinder's tube runs through it, lower, to its end hoods
            if (parts.Tube != null)
            {
                double th = (parts.Tube.Max(p => p.X) - parts.Tube.Min(p => p.X)) / 2, tx = (parts.Tube.Max(p => p.X) + parts.Tube.Min(p => p.X)) / 2;
                o.Add(new PathNode(Poly(parts.Tube)).Fill(col).Profile(Relief.Cylinder(tx, 0, tx, 1, th, z - 0.55)).Hang());
            }
            foreach (var e in parts.Ends)
                o.Add(new PathNode(Poly(e)).Fill(col).Plateau(z - 0.3).Bevel(0.14, 0.14).Hang());
            o.Add(new PathNode(hood).Fill(col).Plateau(z).Bevel(Math.Min(0.4, 0.14 * l), 0.4));
            Add(o, Dazzled(hood, Shapes.DazzleUpperworks ?? 1.0));
            double hw = parts.Hood.Select(p => p.Y).Max() - y;
            o.Add(new CircleNode(xc - 0.12 * l, y, 0.13 * l).Fill(Shade(col, 0.92)).Profile(Relief.Dome(xc - 0.12 * l, y, 0.13 * l, 0.13 * l, z + 0.3, 0.3)));
            if (dr.Radar)   // its aerial on the hood's roof: a flat dish seen edge-on
            {
                double ax = xc + 0.22 * l, aw = 1.5 * hw;
                o.Add(new LineNode(xc, y, ax, y).Stroke(C("mast"), Math.Max(Sw * 1.2, 0.18)).Plateau(z + 0.5));
                o.Add(new PathNode(RrectPath(ax - 0.18, y - aw / 2, ax + 0.18, y + aw / 2, 0.12, 0.12)).Fill(Shade(C("mast"), 1.3)).Plateau(z + 1.2).Bevel(0.1, 0.2).Hang());
            }
        }
        else   // a gyro sight in its tub
        {
            double r = Math.Min(l, w) / 2;
            o.Add(new PathNode(hood).Fill(col).Plateau(z - 0.4).Bevel(0.06, 0.05));
            o.Add(new CircleNode(xc, y, r - 0.15).Fill(Shade(Level(1), 0.65)).Plateau(z - 1.3));
            o.Add(new PathNode(RrectPath(xc - 0.35 * r, y - 0.35 * r, xc + 0.3 * r, y + 0.35 * r, 0.08, 0.08)).Fill(col).Plateau(z).Bevel(0.1, 0.1));
        }
    }

    /// <summary>A funnel from above, its top at z: the casing's skirt round its foot (floor: the roof it stands on), steam pipes up
    /// its sides, and the top in the look's shape and cap.</summary>
    public void Funnel(Parts parts, TopView.Funnel fn, double z, double floor)
    {
        var o = parts.At(z);
        double x = fn.X, y = fn.Y, l = fn.L, w = fn.W;
        var mode = Shapes.Funnel;
        double r = w / 2 * (Shapes.FunnelRound ?? (mode == "box" ? 0.44 : 1.0));
        var d = RrectPath(x - l / 2, y - w / 2, x + l / 2, y + w / 2, r, r);
        PathData Sup(double a, double b_)
        {
            const int k = 48;
            double n = Shapes.FunnelSquareness ?? 2.6;
            return Poly(Enumerable.Range(0, k).Select(i =>
            {
                double t = 2 * Math.PI * i / k, c = Math.Cos(t), s = Math.Sin(t);
                return new Pt(x + a * Math.CopySign(Math.Pow(Math.Abs(c), 2 / n), c), y + b_ * Math.CopySign(Math.Pow(Math.Abs(s), 2 / n), s));
            }));
        }
        if (mode == "oval")       // a smooth superellipse, fuller than an ellipse
        {
            d = Sup(l / 2, w / 2);
        }
        PathData Inset(double by) => Poly(InsetPolygon(mode == "oval" ? d.Segs.Where(s => s.Kind != SegKind.Z).Select(s => new Pt(s.A, s.B)).ToList()
            : Geometry.RrectPolygon(x - l / 2, y - w / 2, x + l / 2, y + w / 2, r, r), by));
        PathData Out(double by) => mode == "oval" ? Sup(l / 2 + by, w / 2 + by) : RrectPath(x - l / 2 - by, y - w / 2 - by, x + l / 2 + by, y + w / 2 + by, r + by, r + by);
        if (z - floor > 3)
            parts.At(floor + 1.1).Add(new PathNode(Out(0.45)).Fill(Level(1)).Plateau(floor + 1.1).Bevel(0.35, 0.6));
        if (w > 2)
            foreach (int s in new[] { -1, 1 })
                foreach (double u in new[] { -0.18, 0.02, 0.22 })
                {
                    double px = x - (Shapes.FunnelRake ?? 0) + u * l, py = y + s * (w / 2 + 0.16);
                    parts.At(z - 1.2).Add(new CircleNode(px, py, 0.17).Fill(C("funnel")).Profile(Relief.Dome(px, py, 0.17, 0.17, z - 1.2, 0.15)));
                }
        double rake = Shapes.FunnelRake ?? 0.0;   // a raked funnel: the top seen displaced aft of its foot
        var top = o;
        if (rake != 0)   // the foot, then the casing's forward face sloping back to the top
        {
            o.Add(Ln(new PathNode(d).Fill(Shade(C("funnel"), 0.9))).Plateau(z - 2));
            o.Add(new RectNode(x - rake, y - w / 2, rake, w).Fill(Shade(C("funnel"), 0.9)));
            o.Add(Ln(new LineNode(x - rake, y - w / 2, x, y - w / 2)));
            o.Add(Ln(new LineNode(x - rake, y + w / 2, x, y + w / 2)));
            var g = new Group().Tr(new Translate(-rake, 0));
            o.Add(g);
            top = g.Items;
        }
        top.Add(new PathNode(d).Fill(C("funnel")).Plateau(z).Bevel(0.22, 0.25));
        Add(top, Dazzled(d, Shapes.DazzleUpperworks ?? 1.0));
        var lip = Inset(0.28);
        top.Add(new PathNode(lip).Fill(C("funnel_cap")).Plateau(z - 0.5));   // inside the lip, the sooty cap plate
        if (P.Has("funnel_band"))   // a painted top band (a look's funnel marking), seen from above as a rim
        {
            var band = RrectPath(x - l / 2 + 0.2, y - w / 2 + 0.2, x + l / 2 - 0.2, y + w / 2 - 0.2, r - 0.2, r - 0.2);
            top.Add(new PathNode(band).Fill("none").Stroke(C("funnel_band"), Shapes.FunnelBandW ?? 0.25));
        }
        long pipes = Math.Max(1, fn.Pipes);   // the uptakes, open and dark a long way down, under their grating
        double pitch = (l - 1.0) / pipes, hole = z - 5;
        string bar = Shade(C("funnel_cap"), 1.15);
        for (int i = 0; i < pipes; i++)
        {
            double cx = x - l / 2 + 0.5 + pitch * (i + 0.5), rx = pitch / 2 - 0.12, ry = w / 2 - 0.55;
            if (rx <= 0.1 || ry <= 0.1)
                continue;
            top.Add(new EllipseNode(cx, y, rx, ry).Fill("#070707").Mat("funnel_cap").Plateau(hole));
            foreach (double u in new[] { -0.5, 0, 0.5 })
            {
                double h = ry * Math.Sqrt(1 - u * u), bx = cx + u * rx;
                top.Add(new LineNode(bx, y - h, bx, y + h).Stroke(bar, 0.13).Profile(Relief.Cylinder(bx, y - h, bx, y + h, 0.065, z - 0.3)));
            }
            top.Add(new LineNode(cx - rx, y, cx + rx, y).Stroke(bar, 0.13).Profile(Relief.Cylinder(cx - rx, y, cx + rx, y, 0.065, z - 0.3)));
        }
        if (mode == "capped")     // a cowl cap: a lighter ring standing proud round the top
        {
            var cap = RrectPath(x - l / 2 + 0.35, y - w / 2 + 0.35, x + l / 2 - 0.35, y + w / 2 - 0.35, r - 0.35, r - 0.35);
            top.Add(new PathNode(cap).Fill("none").Stroke(Shade(C("funnel"), 1.1), 0.4).Plateau(z + 0.35));
        }
        var capMode = Shapes.FunnelCap;
        if (capMode == "pan")         // an Italian "frying pan": a flat plate over the top, overhanging aft, open forward
        {
            double pl = l * 0.8, pw = w * 1.08, px = x - l * 0.22;
            top.Add(Ln(new PathNode(RrectPath(px - pl / 2, y - pw / 2, px + pl / 2, y + pw / 2, pw * 0.3, pw / 2))
                .Fill(Shade(C("funnel"), 0.8)), 0.9).Plateau(z + 0.7).Bevel(0.2, 0.15).Hang());
            for (int i = 1; i < 4; i++)   // the plate's stiffeners
            {
                double gx = px - pl / 2 + pl * i / 4;
                top.Add(new LineNode(gx, y - pw / 2 + 0.3, gx, y + pw / 2 - 0.3).Stroke(Shade(C("funnel"), 0.6), Sw * 0.8));
            }
        }
        else if (capMode == "hat")       // a French "chapeau": a broad black cap with smoke vanes all round
        {
            double hl = l + 1.2, hw_ = w + 1.2;
            var hd = RrectPath(x - hl / 2, y - hw_ / 2, x + hl / 2, y + hw_ / 2, Math.Min(hw_ / 2, r + 0.6), Math.Min(hw_ / 2, r + 0.6));
            top.Add(new PathNode(hd).Fill(C("funnel_cap")).Plateau(z + 0.8).Bevel(0.5, 0.35));
            top.Add(new PathNode(Inset(0.9)).Fill(Shade(C("funnel_cap"), 0.6)).Plateau(z - 0.4));
            long nv = Math.Max(2L, (long)(l / 1.5));
            for (int i = 0; i < nv; i++)   // vanes across the cap
            {
                double vx = x - l / 2 + 0.3 + (l - 0.6) * (i + 0.5) / nv;
                top.Add(new LineNode(vx, y - w / 2 - 0.4, vx, y + w / 2 + 0.4).Stroke(Shade(C("funnel_cap"), 1.3), 0.14).Plateau(z + 0.75));
            }
        }
    }

    /// <summary>A bar that hangs clear from (x0, y0) at height z0 to (x1, y1) at z1, w wide: a leg, a strut, a boom.</summary>
    static Node Bar(double x0, double y0, double z0, double x1, double y1, double z1, double w, string col)
    {
        double dx = x1 - x0, dy = y1 - y0, l2 = Math.Max(dx * dx + dy * dy, 1e-9), k = (z1 - z0) / l2;
        return new LineNode(x0, y0, x1, y1).Stroke(col, w).Cap("round").Profile(Relief.Slope(x0, y0, z0, k * dx, k * dy)).Hang();
    }

    /// <summary>A mast from above, its parts at their own heights and all but the pole hanging clear: its yard a metre under the
    /// masthead, tapered to its arms; a tripod's legs, a cage's or a lattice's struts from the deck (floor: how high it is at a
    /// point); its booms; the tiers of its top. The pole stands on the deck, its topmast thinner.</summary>
    public void Mast(Parts parts, TopView.Mast m, double deckM, Func<double, double, double> floor)
    {
        double x = m.X, y = m.Y, head = deckM + m.Top, foot = floor(x, y), up = head - foot;
        string mast = Shade(C("mast"), 1.35);
        if (m.Yard != 0)
            foreach (int s in new[] { -1, 1 })
                parts.At(head - 1.0).Add(new PathNode(Poly([new(x - 0.2, y), new(x + 0.2, y), new(x + 0.1, y + s * m.Yard / 2), new(x - 0.1, y + s * m.Yard / 2)])).Fill(mast)
                    .Profile(Relief.Cylinder(x, y, x, y + s, 0.2, head - 1.0)).Hang());
        double under = m.Tops.Count > 0 ? deckM + m.Tops[0].Base : foot + 0.8 * up;   // where what holds it up ends
        var o = parts.At(under - 0.01);
        foreach (var b in m.Booms ?? [])   // cargo derricks, heel at the mast, lowered level for sea
        {
            double z = Math.Max(floor(b[0], b[1]), foot) + 3.5;
            o.Add(Bar(x, y, z, b[0], b[1], z, 0.3, Shade(mast, 1.15)));
        }
        if (m.Kind == "tripod")   // the legs, spread aft
            foreach (int s in new[] { -1, 1 })
            {
                double lx = x - 4.0 * MastLegs * Math.Cos(Math.PI / 6), ly = y + s * 3.0 * MastLegs;
                o.Add(Bar(x, y, under, lx, ly, floor(lx, ly), 0.62, mast));
            }
        if (m.Kind == "cage")   // twisted struts from a wide foot to a narrow head, a platform on them
        {
            for (int i = 0; i < 24; i++)
            {
                double a0 = 2 * Math.PI * (i / 2) / 12, a1 = a0 + (i % 2 == 0 ? 1 : -1) * 1.25;
                double fx = x + CageR * Math.Cos(a0), fy = y + CageR * Math.Sin(a0);
                o.Add(Bar(fx, fy, floor(fx, fy), x + 0.4 * CageR * Math.Cos(a1), y + 0.4 * CageR * Math.Sin(a1), under, 0.13, mast));
            }
            Platform(0.5 * CageR, under + 0.9);
        }
        if (m.Kind == "lattice")   // four legs leaning in, braced, to a platform
        {
            double t = 0.45 * LatticeR;
            Pt[] at = [new(-1, -1), new(1, -1), new(1, 1), new(-1, 1)];
            for (int i = 0; i < 4; i++)
            {
                var (p, q) = (at[i], at[(i + 1) % 4]);
                double fz = floor(x + p.X * LatticeR, y + p.Y * LatticeR);
                o.Add(Bar(x + p.X * LatticeR, y + p.Y * LatticeR, fz, x + p.X * t, y + p.Y * t, under, 0.26, mast));
                for (int k = 0; k < 3; k++)   // the braces between two legs, zigzag up them
                {
                    double u0 = k / 3.0, u1 = (k + 1) / 3.0, r0 = LatticeR + (t - LatticeR) * u0, r1 = LatticeR + (t - LatticeR) * u1;
                    o.Add(Bar(x + p.X * r0, y + p.Y * r0, fz + (under - fz) * u0, x + q.X * r1, y + q.Y * r1, fz + (under - fz) * u1, 0.13, mast));
                }
            }
            Platform(1.25 * t, under + 0.3);
        }
        bool tower = m.Kind == "tower";   // a tower mast's tiers stand on one another from the deck
        foreach (var tier in m.Tops)   // its top, tier on tier: a roofless one's wall and floor
        {
            double z = deckM + tier.Top;
            o = parts.At(z);
            o.Add(new CircleNode(x, y, tier.R).Fill(Level(1)).Plateau(z).Bevel(0.05, 0.05).Hang(!tower));
            o.Add(new CircleNode(x, y, tier.R - 0.16).Fill(RoofDeck(1)).Finish(Finish.Roof).Plateau(z - 0.9).Hang(!tower));
        }
        if (tower)
            parts.At(head).Add(new CircleNode(x, y, m.R).Fill(mast).Profile(Relief.Dome(x, y, m.R, m.R, head, 0.5)));
        else
        {
            double r = m.R - 0.2;   // the leeway of small parts
            parts.At(Math.Min(under, foot + 0.6 * up)).Add(new CircleNode(x, y, r).Fill(mast).Plateau(Math.Min(under, foot + 0.6 * up)).Bevel(0.12, 0.12));
            parts.At(head).Add(new CircleNode(x, y, 0.6 * r).Fill(mast).Profile(Relief.Dome(x, y, 0.6 * r, 0.6 * r, head, 0.3)));
        }

        void Platform(double r, double z)
        {
            var on = parts.At(z);
            on.Add(new CircleNode(x, y, r).Fill(Level(1)).Plateau(z).Bevel(0.05, 0.05).Hang());
            on.Add(new CircleNode(x, y, r - 0.16).Fill(RoofDeck(1)).Finish(Finish.Roof).Plateau(z - 0.9).Hang());
        }
    }

    /// <summary>The dressing of a mast's kind (no hitbox of their own: the mast's pole is the part): a tripod's legs'
    /// spread, a cage mast's foot radius, a lattice mast's half-width, m.</summary>
    public const double MastLegs = 1.3, CageR = 3.4, LatticeR = 2.2;

    /// <summary>Revolving crane: pedestal and cab, jib pointing along dir (degrees, 0 = ahead).</summary>
    public void Crane(List<Node> o, Crane c, double z)
    {
        double x = c.X, y = c.Y, r = c.R;
        double a = double.DegreesToRadians(c.Dir);
        double jx = x + c.Jib * Math.Cos(a), jy = y + c.Jib * Math.Sin(a);
        string col = C("crane");
        o.Add(Ln(new CircleNode(x, y, r).Fill(Shade(col, 1.3))).Plateau(z).Bevel(0.15, 0.15));
        double w = Math.Max(0.45, r * 0.4);
        o.Add(Bar(x, y, z, jx, jy, z, w, col));   // the jib, its lacing and its head
        for (double u = 0.9; u < c.Jib - 0.5; u += 0.9)
            o.Add(new LineNode(x + (u - 0.3) * Math.Cos(a) - 0.4 * w * Math.Sin(a), y + (u - 0.3) * Math.Sin(a) + 0.4 * w * Math.Cos(a),
                x + (u + 0.3) * Math.Cos(a) + 0.4 * w * Math.Sin(a), y + (u + 0.3) * Math.Sin(a) - 0.4 * w * Math.Cos(a)).Stroke(Shade(col, 1.7), 0.1));
        o.Add(new CircleNode(jx, jy, 0.35).Fill(col).Plateau(z + 0.1).Hang());
        o.Add(new CircleNode(x, y, r * 0.55).Fill(Shade(col, 1.6)).Plateau(z + 0.4).Bevel(0.12, 0.12));
    }

    /// <summary>Cargo hatch: coaming, tarpaulin cover and the battens across it.</summary>
    public void Hatch(List<Node> o, Hatch h, double z)
    {
        double x = h.X, y = h.Y, l = h.L, w = h.W;
        o.Add(Ln(new RectNode(x - l / 2, y - w / 2, l, w, 0.25).Fill(C("hatch_coaming"))).Plateau(z));
        o.Add(new RectNode(x - l / 2 + 0.3, y - w / 2 + 0.3, l - 0.6, w - 0.6).Fill(C("hatch")).Plateau(z + 0.15).Bevel(0.35, 0.12));
        for (double u = -l / 2 + 1.5; u < l / 2 - 0.6; u += 1.5)   // the boards under the tarpaulin, the bars across it
            o.Add(new LineNode(x + u, y - w / 2 + 0.35, x + u, y + w / 2 - 0.35).Stroke(Shade(C("hatch"), 0.8), 0.06));
        foreach (double u in new[] { -0.3, 0, 0.3 })
            o.Add(new RectNode(x + u * l - 0.07, y - w / 2 + 0.1, 0.14, w - 0.2).Fill(Shade(C("hatch_coaming"), 0.8)).Plateau(z + 0.22));
        for (double u = -l / 2 + 0.5; u < l / 2 - 0.2; u += 0.8)   // battens and wedges round the coaming
            foreach (int s in new[] { -1, 1 })
                o.Add(new RectNode(x + u, y + s * (w / 2 - 0.14) - 0.08, 0.2, 0.16).Fill(Shade(C("hatch_coaming"), 0.6)));
    }

    /// <summary>The conning tower from above: an armoured drum with a lighter roof and the dark band of its vision slits
    /// round the forward half.</summary>
    public void ConningTower(List<Node> o, double x, double y, double r, double z)
    {
        string col = C("turret");
        o.Add(new CircleNode(x, y, r).Fill(col).Plateau(z).Bevel(0.35, 0.3));
        o.Add(new CircleNode(x, y, r * 0.7).Fill(col).Plateau(z + 0.15).Bevel(0.1, 0.1));
        double rs = r * 0.88, a = double.DegreesToRadians(65);
        o.Add(new PathNode(new PathData().M(x + rs * Math.Cos(a), y - rs * Math.Sin(a)).A(rs, rs, 0, false, true, x + rs * Math.Cos(a), y + rs * Math.Sin(a)))
            .Fill("none").Stroke(Shade(col, 0.45), Math.Max(Sw, 0.1 * r)));
    }

    public void Barbette(List<Node> o, double x, double y, double r, double z)
    {
        o.Add(Ln(new CircleNode(x, y, r).Fill(C("barbette"))).Plateau(z).Bevel(0.18, 0.18));
        o.Add(new CircleNode(x, y, r * 0.8).Fill(Shade(C("barbette"), 0.6)).Plateau(z - 0.5));
    }

    /// <summary>A block's roof: planked like a deck (Victorian boat decks and the like) inside a steel waterway, and a
    /// guardrail round its edge. Drawn over the block, under whatever stands on it.</summary>
    public void RoofFinish(List<Node> o, TopView.Block b, double areaMin, bool rails, string wood, Finish planks)
    {
        var pts = b.Outline;
        if (pts.Count < 3)
            return;
        if (areaMin != 0 && Geometry.PolygonArea(pts) >= areaMin)
        {
            var inner = InsetPolygon(pts, 0.7);
            o.Add(new PathNode(Poly(inner)).Fill(wood).Finish(planks));
        }
        if (rails && Geometry.PolygonArea(pts) >= 12.0)
        {
            Rail(o, Poly(InsetPolygon(pts, 0.2)), 1.5);
        }
    }

    /// <summary>The polygon moved inward by d (each edge offset, neighbours intersected); fine for the gentle outlines
    /// of superstructure blocks.</summary>
    public static List<Pt> InsetPolygon(IReadOnlyList<Pt> pts, double d)
    {
        int n = pts.Count;
        double area2 = Enumerable.Range(0, n).Select(i => pts[i].X * pts[(i + 1) % n].Y - pts[(i + 1) % n].X * pts[i].Y).Sum();
        int sgn = area2 > 0 ? 1 : -1;
        var lines = new List<(Pt P, Pt R)>(n);
        for (int i = 0; i < n; i++)
        {
            var (x0, y0) = pts[i];
            var (x1, y1) = pts[(i + 1) % n];
            double dx = x1 - x0, dy = y1 - y0;
            double ln = double.Hypot(dx, dy);
            if (ln == 0)
                ln = 1e-9;
            double nx = -dy / ln * sgn, ny = dx / ln * sgn;     // inward normal
            lines.Add((new(x0 + nx * d, y0 + ny * d), new(dx, dy)));
        }
        var result = new List<Pt>(n);
        for (int i = 0; i < n; i++)
        {
            var (p, r) = lines[(i - 1 + n) % n];
            var (q, s) = lines[i];
            double den = r.X * s.Y - r.Y * s.X;
            if (Math.Abs(den) < 1e-9)
            {
                result.Add(q);
                continue;
            }
            double t = ((q.X - p.X) * s.Y - (q.Y - p.Y) * s.X) / den;
            result.Add(new(p.X + t * r.X, p.Y + t * r.Y));
        }
        return result;
    }
}
