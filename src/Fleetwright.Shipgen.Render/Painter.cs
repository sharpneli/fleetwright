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
            g.Items.Add(new RectNode(0, yy - w / 2, ln, w).Fill(C("barrel")).Profile(Relief.Cylinder(0, yy, ln, yy, w / 2, z)));
        }
        o.Add(g);
    }

    /// <summary>A searchlight seen from above: its platform with a rail, the drum on it, the glass facing ahead.</summary>
    public void Searchlight(List<Node> o, TopView.Light l, double z)
    {
        double x = l.X, y = l.Y, r = l.R;
        double a = Math.Abs(y) < 0.5 ? 0 : y > 0 ? 35 : -35;   // turned out from the side
        o.Add(new CircleNode(x, y, r * 1.12).Fill(Level(1)).Plateau(z - r * 1.5).Bevel(0.08, 0.08));
        var g = new Group().Tr(new Translate(x, y), new Rotate(a));
        g.Items.Add(new RectNode(-0.55 * r, -0.62 * r, 1.1 * r, 1.24 * r, 0.25 * r).Fill(Shade(C("fitting"), 1.3))
            .Profile(Relief.Cylinder(0, 0, 1, 0, 0.64 * r, z)));
        g.Items.Add(new RectNode(0.5 * r, -0.56 * r, 0.2 * r, 1.12 * r).Fill("#cfd6d2").Mat("glass").Profile(Relief.Cylinder(0, 0, 1, 0, 0.58 * r, z - 0.1)));
        o.Add(g);
    }

    public void Boat(List<Node> o, Boat b, double z)
    {
        double x = b.X, y = b.Y, l = b.L, w = b.W;
        o.Add(new EllipseNode(x, y, l / 2, w / 2).Fill(C("boat")).Plateau(z).Bevel(0.2, 0.35));
        o.Add(new EllipseNode(x, y, l / 2 - 0.35, w / 2 - 0.25).Fill("#6d5436").Mat("wood").Plateau(z - 0.7));
        for (int i = 1; i < 5; i++)
            o.Add(new RectNode(x - l / 2 + l * i / 5 - 0.13, y - 0.36 * w, 0.26, 0.72 * w).Fill("#a9875a").Mat("wood").Plateau(z - 0.25));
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
        var inner = Poly(Clutter.InsetPolygon(b.Outline, b.Open ? 0.18 : 0.4));   // the platform inside its bulwark, or the roof's deck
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
                o.Add(new PathNode(Poly(parts.Tube)).Fill(col).Profile(Relief.Cylinder(tx, 0, tx, 1, th, z - 0.55)));
            }
            foreach (var e in parts.Ends)
                o.Add(new PathNode(Poly(e)).Fill(col).Plateau(z - 0.3).Bevel(0.14, 0.14));
            o.Add(new PathNode(hood).Fill(col).Plateau(z).Bevel(Math.Min(0.4, 0.14 * l), 0.4));
            Add(o, Dazzled(hood, Shapes.DazzleUpperworks ?? 1.0));
            double hw = parts.Hood.Select(p => p.Y).Max() - y;
            o.Add(new CircleNode(xc - 0.12 * l, y, 0.13 * l).Fill(Shade(col, 0.92)).Profile(Relief.Dome(xc - 0.12 * l, y, 0.13 * l, 0.13 * l, z + 0.3, 0.3)));
            if (dr.Radar)   // its aerial on the hood's roof: a flat dish seen edge-on
            {
                double ax = xc + 0.22 * l, aw = 1.5 * hw;
                o.Add(new LineNode(xc, y, ax, y).Stroke(C("mast"), Math.Max(Sw * 1.2, 0.18)).Plateau(z + 0.5));
                o.Add(new PathNode(RrectPath(ax - 0.18, y - aw / 2, ax + 0.18, y + aw / 2, 0.12, 0.12)).Fill(Shade(C("mast"), 1.3)).Plateau(z + 1.2).Bevel(0.1, 0.2));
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

    public void Funnel(List<Node> o, TopView.Funnel fn, double z)
    {
        double x = fn.X, y = fn.Y, l = fn.L, w = fn.W;
        var mode = Shapes.Funnel;
        double r = w / 2 * (Shapes.FunnelRound ?? (mode == "box" ? 0.44 : 1.0));
        var d = RrectPath(x - l / 2, y - w / 2, x + l / 2, y + w / 2, r, r);
        if (mode == "oval")       // a smooth superellipse, fuller than an ellipse
        {
            double n = Shapes.FunnelSquareness ?? 2.6;
            const int k = 48;
            PathData Sup(double a, double b_) => Poly(Enumerable.Range(0, k).Select(i =>
            {
                double t = 2 * Math.PI * i / k, c = Math.Cos(t), s = Math.Sin(t);
                return new Pt(x + a * Math.CopySign(Math.Pow(Math.Abs(c), 2 / n), c),
                    y + b_ * Math.CopySign(Math.Pow(Math.Abs(s), 2 / n), s));
            }));
            d = Sup(l / 2, w / 2);
        }
        PathData Inset(double by) => Poly(Clutter.InsetPolygon(mode == "oval" ? d.Segs.Where(s => s.Kind != SegKind.Z).Select(s => new Pt(s.A, s.B)).ToList()
            : Geometry.RrectPolygon(x - l / 2, y - w / 2, x + l / 2, y + w / 2, r, r), by));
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
                .Fill(Shade(C("funnel"), 0.8)), 0.9).Plateau(z + 0.7).Bevel(0.2, 0.15));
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

    /// <summary>A mast from above, several parts at their own heights: its legs, struts and booms under its lowest tier,
    /// the tiers of its top, its yard a metre under the masthead (a cylinder hanging clear), and the head, a dome.</summary>
    public void Mast(Parts parts, TopView.Mast m, double deckM)
    {
        double x = m.X, y = m.Y;
        double span = m.Yard, head = deckM + m.Top;
        string mast = C("mast");
        if (span != 0)
        {
            double w = Math.Max(Sw * 1.6, 0.35);
            parts.At(head - 1.0).Add(new LineNode(x, y - span / 2, x, y + span / 2).Stroke(mast, w).Cap("round")
                .Profile(Relief.Cylinder(x, y - span / 2, x, y + span / 2, w / 2, head - 1.0) with { Hangs = true }));
        }
        var o = parts.At((m.Tops.Count > 0 ? Math.Min(head, deckM + m.Tops[0].Top) : head) - 0.01);
        foreach (var bo in m.Booms ?? [])   // cargo derricks, heel at the mast
        {
            var (bx, by) = (bo[0], bo[1]);
            o.Add(new LineNode(x, y, bx, by).Stroke(mast, Math.Max(Sw * 1.4, 0.3)).Cap("round"));
            o.Add(new CircleNode(bx, by, 0.3).Fill(mast));
        }
        if (m.Kind == "tripod")   // the legs, spread aft
            foreach (int ang in new[] { 150, 210 })
            {
                double lx = x + 4.0 * MastLegs * Math.Cos(double.DegreesToRadians(ang));
                double ly = y + 3.0 * MastLegs * (ang == 150 ? 1 : -1);
                o.Add(new LineNode(x, y, lx, ly).Stroke(mast, Math.Max(Sw * 1.3, 0.3)).Cap("round"));
            }
        double cage = m.Kind == "cage" ? CageR : 0.0;
        if (cage != 0)   // a cage mast from above: twisted struts from a wide foot to a narrow head
        {
            for (int i = 0; i < 12; i++)
            {
                double a0 = double.DegreesToRadians(i * 30), a1 = double.DegreesToRadians(i * 30 + 75);
                o.Add(new LineNode(x + cage * Math.Cos(a0), y + cage * Math.Sin(a0), x + 0.4 * cage * Math.Cos(a1),
                    y + 0.4 * cage * Math.Sin(a1)).Stroke(mast, Math.Max(Sw * 0.8, 0.15)));
            }
            o.Add(new CircleNode(x, y, cage).Fill("none").Stroke(mast, Math.Max(Sw * 0.8, 0.15)));
            o.Add(Ln(new CircleNode(x, y, 0.45 * cage).Fill(Shade(mast, 0.85)), 0.6));
        }
        double lat = m.Kind == "lattice" ? LatticeR : 0.0;
        if (lat != 0)   // a lattice mast: a square braced truss narrowing to a radar platform
        {
            foreach (double k in new[] { 1.0, 0.55 })
            {
                double q = lat * k;
                o.Add(new RectNode(x - q, y - q, 2 * q, 2 * q).Fill("none").Stroke(mast, Math.Max(Sw * 0.9, 0.18)));
            }
            foreach (var (sx, sy) in new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) })
                o.Add(new LineNode(x + sx * lat, y + sy * lat, x - sx * 0.55 * lat, y + sy * 0.55 * lat)
                    .Stroke(mast, Math.Max(Sw * 0.7, 0.14)));
            o.Add(Ln(new RectNode(x - 0.4 * lat, y - 0.4 * lat, 0.8 * lat, 0.8 * lat).Fill(Shade(mast, 1.3)), 0.6));
            o.Add(new LineNode(x, y - 1.3 * lat, x, y + 1.3 * lat).Stroke(Shade(mast, 0.8), Math.Max(Sw * 1.6, 0.35)));
        }
        for (int i = 0; i < m.Tops.Count; i++)   // its top, tier on tier (a pagoda's)
        {
            double r = m.Tops[i].R, z = deckM + m.Tops[i].Top;
            o = parts.At(z);
            o.Add(new CircleNode(x, y, r).Fill(Level(1)).Plateau(z).Bevel(0.05, 0.05));   // a roofless top: its wall, its floor
            o.Add(new CircleNode(x, y, r - 0.16).Fill(RoofDeck(1)).Finish(Finish.Roof).Plateau(z - 0.9));
        }
        double pr = m.Kind == "tower" ? m.R : 0.7;   // the pole's head, or a tower mast's column
        parts.At(head).Add(Ln(new CircleNode(x, y, pr).Fill(mast), 0.6).Profile(Relief.Dome(x, y, pr, pr, head, 0.5)));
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
        o.Add(new LineNode(x, y, jx, jy).Stroke(col, Math.Max(0.45, r * 0.4)).Cap("round"));
        o.Add(new CircleNode(jx, jy, 0.35).Fill(col));
        o.Add(Ln(new CircleNode(x, y, r * 0.55).Fill(Shade(col, 1.6)), 0.6));
    }

    /// <summary>Cargo hatch: coaming, tarpaulin cover and the battens across it.</summary>
    public void Hatch(List<Node> o, Hatch h, double z)
    {
        double x = h.X, y = h.Y, l = h.L, w = h.W;
        o.Add(Ln(new RectNode(x - l / 2, y - w / 2, l, w, 0.25).Fill(C("hatch_coaming"))).Plateau(z));
        o.Add(new RectNode(x - l / 2 + 0.3, y - w / 2 + 0.3, l - 0.6, w - 0.6).Fill(C("hatch")).Plateau(z + 0.15).Bevel(0.35, 0.12));
        long n = Math.Max(1L, (long)(l / 1.6));
        for (int i = 1; i < n; i++)
        {
            double bx = x - l / 2 + l * i / n;
            o.Add(new LineNode(bx, y - w / 2 + 0.35, bx, y + w / 2 - 0.35).Stroke(Shade(C("hatch"), 0.7), Sw * 0.8));
        }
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
}
