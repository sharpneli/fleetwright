using System.Text;

namespace Fleetwright.Shipgen.Render;

/// <summary>The hull image: everything that doesn't rotate (shipgen.build_hull and its helpers).</summary>
public static class HullArt
{
    public const double PadM = 3.0;  // empty margin around each hull sprite, metres
    const double HatchM = 1.2;       // a cargo hatch's coaming over its deck, metres (nominal: no hitbox gives it)

    /// <summary>The white laid over each band of a tumblehome side (TopView.TumblehomeShades), lower to higher: five
    /// bands from the knuckle to the deck come to about 14% lighter at the deck.</summary>
    internal const double TumblehomeLight = 0.03;

    /// <summary>Half the canvas (x, y) in metres. With a scale, snapped so the canvas is a multiple of align px (even at
    /// least) and the origin lands on an exact pixel.</summary>
    public static (double Hx, double Hy) ShipExtent(TopView v, Planform hull, double? scale = null, int align = 2)
    {
        double hw = Math.Max(hull.B / 2, hull.Points().Max(p => p.Y));
        if (v.FlightDeck is { } fd)
            hw = Math.Max(hw, fd.Outline.Max(p => Math.Abs(p.Y)));
        foreach (var (y, w) in v.Sponsons.Select(s => ((s.Y0 + s.Y1) / 2, s.Y1 - s.Y0))
                     .Concat(v.Blocks.Select(b => (b.Y, b.W))).Concat((v.Dressing.Fittings ?? []).Select(f => (f.Y, f.W))))
            hw = Math.Max(hw, Math.Abs(y) + w / 2);
        foreach (var m in v.Mounts)   // casemate guns stand on the hull side: keep their barrels on the canvas
        {
            var t = v.TurretTypes[m.Type];
            if (t.Shape == "casemate")
                hw = Math.Max(hw, Math.Abs(m.Y) + Geometry.TurretReach(t));
        }
        double hx = Math.Max(Math.Max(hull.X1, -hull.X0), v.Stem != null ? hull.L / 2 : 0) + PadM, hy = hw + PadM;
        if (scale is double s && s != 0)
        {
            double a = align / 2.0;
            hx = Math.Ceiling(hx * s / a) * a / s;
            hy = Math.Ceiling(hy * s / a) * a / s;
        }
        return (hx, hy);
    }

    /// <summary>Footprints (x0, x1, y0, y1) of what stands on deck: turrets, superstructure and funnels; with small,
    /// also AA, boats, masts and fittings. The look features that paint the open deck keep clear of them.</summary>
    static List<(double X0, double X1, double Y0, double Y1)> DeckObstacles(TopView v, bool small = false)
    {
        var result = new List<(double, double, double, double)>();
        foreach (var m in v.Mounts)
        {
            double r = v.TurretTypes[m.Type].R * 1.15;
            result.Add((m.X - r, m.X + r, m.Y - r, m.Y + r));
        }
        foreach (var b in v.Blocks)
            result.Add((b.X0, b.X1, b.Y - b.W / 2, b.Y + b.W / 2));
        foreach (var fn in v.Funnels)
            result.Add((fn.X - fn.L / 2, fn.X + fn.L / 2, fn.Y - fn.W / 2, fn.Y + fn.W / 2));
        if (small)
        {
            var d = v.Dressing;
            foreach (var a in v.AaMounts)
                result.Add((a.X - 2.0, a.X + 2.0, a.Y - 2.0, a.Y + 2.0));
            foreach (var (x, y, l, w) in (d.Boats ?? []).Select(b => (b.X, b.Y, b.L, b.W)).Concat((d.Fittings ?? []).Select(f => (f.X, f.Y, f.L, f.W))))
                result.Add((x - l / 2, x + l / 2, y - w / 2, y + w / 2));
            foreach (var m in v.Masts)
                result.Add((m.X - 1.0, m.X + 1.0, m.Y - 1.0, m.Y + 1.0));
        }
        return result;
    }

    /// <summary>The open foredeck and quarterdeck: (front of the foremost obstacle, back of the aftmost), counting
    /// only obstacles within halfY of the centreline when given.</summary>
    static (double Fwd, double Aft) OpenEnds(TopView v, double? halfY = null, bool small = false)
    {
        var obs = DeckObstacles(v, small).Where(o => halfY is not double h || (o.Y0 < h && o.Y1 > -h)).ToList();
        if (obs.Count == 0)
            return (0.0, 0.0);
        return (obs.Max(o => o.X1), obs.Min(o => o.X0));
    }

    /// <summary>The hull number a look with hull_number paints: the look's own, or one made from the design's id (the
    /// plan's foredeck and the profile's bow carry the same).</summary>
    public static string HullNumber(string id, Shapes sh) =>
        !string.IsNullOrEmpty(sh.Number) ? sh.Number : (100 + Crc32(Encoding.UTF8.GetBytes(id)) % 900).ToString();

    /// <summary>Where a look's hull number is painted on the foredeck (its middle, and the letters' size), or null: between the
    /// breakwater and the capstans, where only guns pass over it (the deck gear keeps off it: <see cref="GearPlan"/>); on a ship
    /// with no room there, over her ground tackle.</summary>
    public static (double X, double Size)? NumberSpot(TopView v, Planform hull, Shapes sh)
    {
        if (sh.HullNumber != true || v.FlightDeck != null || GearPlan.KitOf(sh.Gear, sh.Navy) is { Merchant: true })   // (a merchant's is on her bow)
            return null;
        double L = hull.L, wide = 0.62 * HullNumber(v.Id, sh).Length;
        var (fwd, _) = OpenEnds(v);
        if (v.Dressing.ChainX is double chain && chain > fwd)
        {
            double x1 = chain - 1.6, x0 = (v.Dressing.BreakwaterX is double bw && bw > fwd && bw < x1 - 3 ? bw : fwd) + 0.6;
            double clear = Math.Min(Math.Min(2 * (hull.HalfWidth(x1) - 1.6) / wide, (x1 - x0) / 0.8), 0.05 * L);
            if (clear > 2)
                return ((x0 + x1) / 2, clear);
        }
        double size = 0.75 * 2 * hull.HalfWidth(0.35 * L) / wide, end = 0.38 * L;
        (fwd, _) = OpenEnds(v, halfY: wide * size / 2, small: true);
        size = Math.Min(size, Math.Min((end - fwd) * 0.8, 0.05 * L));
        return size > 1.2 ? (end - size * 0.6, size) : null;
    }

    /// <summary>zlib.crc32.</summary>
    internal static uint Crc32(byte[] data)
    {
        uint c = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            c ^= b;
            for (int k = 0; k < 8; k++)
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        }
        return ~c;
    }

    /// <summary>A look's paint and canvas on the open deck: recognition stripes on the forecastle (and quarterdeck);
    /// then, separately (drawn over the anchor chains), a hull number on
    /// the foredeck.</summary>
    static (List<Node> Paint, List<Node> Number) DeckPaint(TopView v, Planform hull, Painter P, PathData deckD)
    {
        var sh = P.Shapes;
        double L = hull.L;
        var result = new List<Node>();
        bool flight = v.FlightDeck != null;
        if (sh.DeckStripes is { } st && !flight)   // alternating bands, chevrons pointing ahead by default
        {
            var (fwd, aft) = OpenEnds(v);
            long n = st.N ?? 5;
            double k = (st.Pattern ?? "chevron") == "chevron" ? st.Slope ?? 0.8 : 0.0;
            var cols = (st.Colours ?? ["recog_a", "recog_b"]).Select(c => P.P.Or(c, c)).ToList();
            double Y = hull.B / 2;
            var spans = new List<(double X0, double X1, int Dir)> { (fwd + 1.0, hull.X1, 1) };
            if (st.Ends == "both")
                spans.Add((hull.X0, aft - 1.0, -1));
            foreach (var (x0, x1, dirn) in spans)
            {
                if (x1 - x0 < 4.0)
                    continue;
                double band = (x1 - x0) / (2 * n);
                var inner = new Group { Clip = [new RectNode(x0, -Y, x1 - x0, 2 * Y)] };
                long count = (long)((x1 - x0 + k * Y) / band) + 4;
                for (long j = 0; j < count; j++)
                {
                    double u0 = (dirn > 0 ? x0 : x1) + dirn * band * (j - 1);
                    double u1 = u0 + dirn * band;
                    List<Pt> pts = k != 0
                        ? [new(u0, 0), new(u0 - dirn * k * Y, -Y), new(u1 - dirn * k * Y, -Y), new(u1, 0), new(u1 - dirn * k * Y, Y), new(u0 - dirn * k * Y, Y)]
                        : [new(u0 - 0.6 * Y, -Y), new(u1 - 0.6 * Y, -Y), new(u1 + 0.6 * Y, Y), new(u0 + 0.6 * Y, Y)];
                    inner.Items.Add(new PathNode(Painter.Poly(pts)).Fill(cols[(int)(j % cols.Count)]));
                }
                var outer = new Group { Clip = [new PathNode(deckD)] };
                outer.Items.Add(inner);
                result.Add(outer);
            }
        }
        var num = new List<Node>();
        if (NumberSpot(v, hull, sh) is { } at)   // painted big across the foredeck
        {
            string col = P.P.Or("number", P.C("marking"));
            num.Add(new TextNode(at.X, 0, at.Size, HullNumber(v.Id, sh)).Fill(col).FillOp(0.92).Tr(new Rotate(90, at.X, 0, About: true)));
        }
        return (result, num);
    }

    /// <summary>The quarterdeck an awning covers, and its bays between stanchions; none if it's too short.</summary>
    static (double X0, double X1, int Bays) AwningDeck(TopView v, Planform hull)
    {
        var (_, aft) = OpenEnds(v);
        double x0 = hull.X0 + 0.03 * hull.L, x1 = aft - 1.2;
        return x1 - x0 > 6 ? (x0, x1, Math.Max(2, (int)Math.Round((x1 - x0) / 4.5))) : (0, 0, 0);
    }

    /// <summary>Awnings struck, as in action: each bay's canvas rolled and lashed along the rail, where the deck's edge is free.</summary>
    static void AwningsStruck(TopView v, Planform hull, Painter P, Parts parts, List<GearPlan.Item> gear)
    {
        var (x0, x1, bays) = AwningDeck(v, hull);
        if (bays == 0)
            return;
        double z = v.FloorAt((x0 + x1) / 2, 0), bay = (x1 - x0) / bays;
        string col = P.P.Or("awning", "#ece7d6");
        var bollards = HullShape.Bollards(v).ToList();
        for (int i = 0; i < bays; i++)
            foreach (int s in new[] { -1, 1 })
            {
                double Y(double x) => s * (hull.HalfWidth(x) - 1.15);
                double from = x0 + i * bay + 0.35, to = from + bay - 0.7;
                // cut short of what stands at the rail there
                var taken = bollards.Select(x => (A: x - 0.7, B: x + 1.6)).Concat(gear
                    .Where(g => Math.Abs(g.Y - Y(Math.Clamp(g.X, from, to))) < g.W / 2 + 0.5).Select(g => (A: g.X - g.L / 2 - 0.3, B: g.X + g.L / 2 + 0.3)))
                    .Where(q => q.B > from && q.A < to).OrderBy(q => q.A).Append((A: to, B: to));
                foreach (var (stop, next) in taken)
                {
                    if (stop - from >= 1.6)
                        Roll(from, stop);
                    from = Math.Max(from, next);
                }
                void Roll(double a, double b)
                {
                    var o = parts.At(z + 0.55);
                    o.Add(new LineNode(a, Y(a), b, Y(b)).Stroke(Painter.Shade(col, 0.88), 0.5).Profile(Relief.Cylinder(a, Y(a), b, Y(b), 0.25, z + 0.55)));
                    int lashings = Math.Max(2, (int)Math.Round((b - a) / 0.8));
                    for (int k = 1; k < lashings; k++)
                    {
                        double x = a + (b - a) * k / lashings, y = Y(a) + (Y(b) - Y(a)) * k / lashings;
                        o.Add(new LineNode(x, y - 0.26, x, y + 0.26).Stroke(P.C("chain"), 0.07));
                    }
                }
            }
    }

    /// <summary>What build_hull returns: the drawing and the deck gear on it.</summary>
    public sealed record Result(Scene Scene, List<GearPlan.Item> Gear);

    static Finish FinishOf(string? name, Finish otherwise) => name switch
    {
        null => otherwise, "planks" => Finish.Planks, "plates" => Finish.Plates, "lino" => Finish.Lino,
        _ => throw new ArgumentException($"unknown deck finish '{name}'"),
    };

    public static Result Build(TopView v, Palette pal, Shapes sh, double scale, int align = 2)
    {
        var spec = v.Dressing;
        var P = new Painter(pal, scale, sh) { Ink = false };
        // the hull seen from above at its widest, and the deck inside it (narrower where the sides lean in), their ends in
        // the look's shape (HullShape); what is drawn on deck keeps to the deck
        var outer = v.Hull;
        var hull = v.Deck;
        var (hx, hy) = ShipExtent(v, outer, scale, align);
        var scene = new Scene(-hx, -hy, 2 * hx, 2 * hy, scale);
        var hullD = Painter.HullPath(outer);
        if (sh.Dazzle == true && pal.Has("camo"))
            P.Dazzle = DazzleScheme.Of(v.Id, hull.L, hull.B, pal.Colours("camo")).Plan();

        double DeckDazzle = 0.5 * (sh.DazzleDecks ?? 0.0);   // decks at half the look's: the sides tell the navy (decision 4)

        // part by part, the lowest first (Parts), so a roof never draws over what stands on it
        var parts = new Parts();
        double deckM = v.DeckM;
        void Add(List<Node> o, Node? n)
        {
            if (n != null)
                o.Add(n);
        }

        // --- hull and deck -------------------------------------------------------
        if (v.Stem is { } stem)   // a ram's: the hull's own end ahead of the deck, a ridge falling to the waterline
        {
            double x0 = stem.DeckX1 - 2, x1 = hull.L / 2, fall = (0.6 - stem.TopM) / Math.Max(x1 - stem.DeckX1, 0.5);
            var side = Enumerable.Range(0, 25).Select(i => x0 + (x1 - x0) * i / 24.0)
                .Select(x => new Pt(x, Math.Min(0.85 * stem.Own.HalfWidth(x), 0.12 + 0.32 * (x1 - x)))).ToList();
            var o = parts.At(0);
            foreach (int s in new[] { -1, 1 })
                o.Add(new PathNode(Painter.Poly([new(x0, 0), .. side.Select(p => new Pt(p.X, s * p.Y)), new(x1, 0)])).Fill(P.C("hull"))
                    .Profile(Relief.Slope(stem.DeckX1, 0, stem.TopM, fall, -1.5 * s)));
            Add(o, P.Dazzled(Painter.Poly([.. side.Select(p => new Pt(p.X, -p.Y)), .. Enumerable.Reverse(side)])));
        }
        var low = parts.At(v.KnuckleM);
        low.Add(P.Ln(new PathNode(hullD).Fill(P.C("hull"))).Plateau(v.KnuckleM).Bevel(0.14, 0.14));
        Add(low, P.Dazzled(hullD));
        // where the sides lean in (tumblehome), they turn toward the light the nearer the deck they are: each band of
        // the side a shade lighter than the one below it (the profile shades its side the same way, SideArt.Hull)
        double SideM(double f) => v.KnuckleM + (deckM - v.KnuckleM) * f;
        foreach (var (side, f) in v.Shades.Zip(TopView.TumblehomeShades))
            low.Add(new PathNode(Painter.HullPath(side)).Fill("#ffffff").FillOp(TumblehomeLight).Plateau(SideM(f)));
        low = parts.At(deckM);
        if (v.Shades.Count > 0)   // the side's last step, up to the deck's edge
            low.Add(new PathNode(Painter.HullPath(hull)).Fill("#ffffff").FillOp(TumblehomeLight).Plateau(deckM));
        double inset = spec.DeckInset ?? 0.55;
        bool wood = spec.Deck == "wood";
        string deckCol = wood ? P.C("wood") : P.C("deck");
        var finish = FinishOf(wood ? sh.WoodFinish : sh.SteelFinish, wood ? Finish.Planks : Finish.Plates);
        // a deck: a steel waterway round it at the hull's edge, a margin plank, then what it is laid with
        var deckD = Painter.HullPath(hull, inset: inset);
        var kit = GearPlan.KitOf(sh.Gear, sh.Navy);
        bool guard = v.FlightDeck == null && kit != null && (sh.RoofRails ?? true);
        void Deck(List<Node> o, PathData edge, PathData d, PathData margin, double z)
        {
            string way = Looks.AdjustColour(Rgb.Plain(P.C("hull")), new Looks.Adjust(Tint: (Rgb.Plain(P.Level(1)), 0.35)));
            o.Add(new PathNode(edge).Fill(Rgb.Keyed(way, "hull")));
            Add(o, P.Dazzled(edge));
            o.Add(new PathNode(d).Fill(wood ? Painter.Shade(deckCol, 0.86) : deckCol).Plateau(z + 0.03));
            Add(o, P.Dazzled(d, DeckDazzle));
            o.Add(new PathNode(margin).Fill(deckCol).Finish(finish));
            Add(o, P.Dazzled(margin, DeckDazzle, finish));
            if (guard)
                P.Rail(o, edge, 2.2);
        }
        const double margin = 0.35;
        Deck(low, Painter.HullPath(hull, inset: 0.14), deckD, Painter.HullPath(hull, inset: inset + margin), deckM);

        // raised decks (forecastle, bridge deck, poop): the hull outline between x0 and x1, a step up, each laid as its
        // own deck
        foreach (var rd in v.RaisedDecks)
        {
            double z = deckM + rd.Top;
            low = parts.At(z);
            low.Add(new PathNode(Painter.Poly(rd.Outline)).Fill(P.C("hull")).Plateau(z).Bevel(0.12, 0.12));
            PathData In(double by, double fore) => Painter.HullPath(rd.Side, inset: Layout.RaisedInset + by, xMin: rd.X0 + by,
                xMax: rd.X1 - (rd.X1 < rd.Side.X1 ? fore : 0.0));
            Deck(low, In(0.1, 0.1), In(0.4, 0.4), In(0.4 + margin, 0.4 + margin), z);
        }
        foreach (var ht in spec.Hatches ?? [])
        {
            double z = v.FloorAt(ht.X, ht.Y) + HatchM;
            P.Hatch(parts.At(z), ht, z);
        }
        low = parts.At(deckM + v.RaisedDecks.Select(r => r.Top).DefaultIfEmpty(0).Max());   // what lies along the decks, raised or not
        var (paint, number) = DeckPaint(v, hull, P, deckD);
        low.AddRange(paint);

        // bow details: anchor chains on their plates, breakwater, bollards
        void Rusty(double x, double y, double l, double at) =>
            low.Add(new RectNode(x - l, y - 0.09, l, 0.18, 0.09).Rust(at).Fill("#000"));
        if (spec.ChainX is double bx && bx != 0)
        {
            var (xHaw, hwHaw) = HullShape.Hawse(v);
            foreach (int side in new[] { -1, 1 })
            {
                double y0 = side * 1.6, y1 = side * hwHaw, z = v.FloorAt(bx, y0);
                low.Add(new LineNode(bx, y0, xHaw, y1).Stroke(Painter.Shade(P.C("hull"), 0.85), 0.95));
                low.Add(new LineNode(bx, y0, xHaw, y1).Stroke(P.C("chain"), 0.3).Dash(0.34, 0.12).Profile(Relief.Cylinder(bx, y0, xHaw, y1, 0.16, z + 0.25)));
                low.Add(new CircleNode(bx, y0, 0.9).Fill(P.C("fitting")).Plateau(z + 0.9).Bevel(0.25, 0.3));
                low.Add(new CircleNode(bx, y0, 0.45).Fill(P.Or("brass", Painter.Shade(P.C("fitting"), 1.15))).Plateau(z + 1.2).Bevel(0.15, 0.15));
                low.Add(new EllipseNode(xHaw, y1, 0.75, 0.5).Fill(Painter.Shade(P.C("hull"), 0.7)).Plateau(z + 0.2).Bevel(0.15, 0.15));
                low.Add(new EllipseNode(xHaw, y1, 0.42, 0.26).Fill("#060606").Mat("funnel_cap").Plateau(z - 1));
                for (int i = 0; i < 4; i++)
                    Rusty(xHaw + 0.6 - 0.5 * i, y1 + side * (0.15 * i - 0.3), 1.6, 0.25 + 0.17 * i);
            }
        }
        if (spec.BreakwaterX is double bw && bw != 0)
        {
            double hwb = hull.HalfWidth(bw) - 1.2, z = v.FloorAt(bw - 1, 0);
            foreach (double t in new[] { 0.15, 0.32, 0.49, 0.66, 0.83 })   // its brackets, abaft it
                foreach (int side in new[] { -1, 1 })
                    low.Add(new RectNode(bw - hwb * 0.55 * t - 0.9, side * hwb * t - 0.06, 0.9, 0.12).Fill(P.RoofDeck(1)).Plateau(z + 0.6));
            low.Add(new PathNode(new PathData().M(bw - hwb * 0.55, -hwb).L(bw, 0).L(bw - hwb * 0.55, hwb)).Fill("none")
                .Stroke(P.Level(1), 0.2).Plateau(z + 1.1));
        }
        foreach (double bxx in HullShape.Bollards(v))
        {
            foreach (int side in new[] { -1, 1 })
            {
                double by = side * (hull.HalfWidth(bxx) - 1.1), z = v.FloorAt(bxx, by);
                low.Add(new RectNode(bxx - 0.4, by - 0.32, 1.7, 0.64, 0.1).Fill(Painter.Shade(P.C("fitting"), 0.8)).Plateau(z + 0.12));
                foreach (double dx in new[] { 0, 0.9 })
                    low.Add(new CircleNode(bxx + dx, by, 0.27).Fill(P.C("fitting")).Plateau(z + 0.65).Bevel(0.08, 0.08));
            }
        }
        // rust streaks in along the deck's edge, each breaking out at its own wear
        var rust = new ShipRng(v.Id + "/rust");
        for (int i = 0; i < (int)(hull.L / 2.2); i++)
        {
            double x = rust.Uniform(-0.47, 0.47) * hull.L, at = rust.Uniform(0.2, 1.05), y = hull.HalfWidth(x) - rust.Uniform(0.15, 0.9), l = rust.Uniform(0.3, 1.8);
            Rusty(x, rust.Random() < 0.5 ? y : -y, l, at);
        }

        low.AddRange(number);   // over the chains, so it stays readable

        // --- aircraft carrier flight deck, sponsons ------------------------------
        foreach (var sp in v.Sponsons.Where(s => !s.Elevator))   // a carrier's guns' or a wing turret's, standing out from the side
            P.Fitting(parts.At(deckM + sp.Top), (sp.X0 + sp.X1) / 2, (sp.Y0 + sp.Y1) / 2, sp.X1 - sp.X0, sp.Y1 - sp.Y0,
                P.C(v.FlightDeck != null ? "deck" : "hull"), 0.8, deckM + sp.Top);
        if (v.FlightDeck is { } fdp && spec.FlightDeck is { } fd)
        {
            foreach (var el in v.Sponsons.Where(s => s.Elevator))
                P.Fitting(parts.At(deckM + el.Top), (el.X0 + el.X1) / 2, (el.Y0 + el.Y1) / 2, el.X1 - el.X0, el.Y1 - el.Y0, P.C("flight_deck"), 0.4, deckM + el.Top);
            var fdD = Painter.Poly(fdp.Outline);
            low = parts.At(deckM + fdp.Top);
            low.Add(P.Ln(new PathNode(fdD).Fill(P.C("flight_deck")), 1.3).Plateau(deckM + fdp.Top).Bevel(0.2, 0.2).Finish(Finish.Plates));
            var pk = fd.Planks;
            var fl = new Group { Clip = [new PathNode(fdD)] }.Stroke(Painter.Shade(P.C("flight_deck"), 0.75), P.Sw * 0.7).StrokeOp(0.6);
            double yy = pk.Y0;
            while (yy < pk.Y1)
            {
                fl.Items.Add(new LineNode(pk.X0, yy, pk.X1, yy));
                yy += pk.Step;
            }
            low.Add(fl);
            string mk = P.C("marking");
            var g = new Group { Clip = [new PathNode(fdD)] };
            foreach (var el in fd.Elevators)   // elevators
                g.Items.Add(new RectNode(el.X - el.L / 2, el.Y - el.W / 2, el.L, el.W).Fill(Painter.Shade(P.C("flight_deck"), 0.88))
                    .Stroke(Painter.Shade(P.C("flight_deck"), 0.55), P.Sw * 1.2));
            foreach (var w in fd.Wires)   // arresting wires
                g.Items.Add(new LineNode(w[0], w[1], w[2], w[3]).Stroke(Painter.Shade(mk, 0.75), Math.Max(0.25, P.Sw)).StrokeOp(0.8));
            // painted lines: centreline dashes, deck-edge stripes, ramp stripes, catapult tracks
            foreach (var ln in fd.Marks)
            {
                var l = new LineNode(ln.X1, ln.Y1, ln.X2, ln.Y2).Stroke(P.C(ln.Color), ln.Width);
                if (!string.IsNullOrEmpty(ln.Dash))
                    l.Dash([.. ln.Dash.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries)
                        .Select(t => double.Parse(t, System.Globalization.CultureInfo.InvariantCulture))]);
                if (ln.Opacity is double op)
                    l.StrokeOp(op);
                g.Items.Add(l);
            }
            if (fd.Number is { } num)
                g.Items.Add(new TextNode(num.X, num.Y, num.Size, num.Text).Fill(mk).Tr(new Rotate(90, num.X, num.Y, About: true)));
            low.Add(g);
        }

        // --- superstructure, fittings, AA, boats --------------------------------
        // roof finishes drawn with each block, the deck gear (GearPlan) after all blocks
        var gear = GearPlan.Of(v, hull, sh);
        double roofPlanks = kit != null ? sh.RoofPlanks ?? kit.RoofPlanks : 0;
        foreach (var c in v.Casings)
            parts.At(deckM + c.Top).Add(P.Ln(new PathNode(Painter.Poly(c.Outline)).Fill(P.RoofDeck(1)), 0.8).Plateau(deckM + c.Top).Bevel(0.12, 0.12).Finish(Finish.Roof));
        if (v.ConningTower is { } ct)   // mostly under the bridge's front; what stands clear of it shows
            P.ConningTower(parts.At(deckM + ct.Top), ct.X, ct.Y, ct.R, deckM + ct.Top);
        foreach (var sb in v.Blocks)
        {
            var o = parts.At(deckM + sb.Top);
            P.Block(o, sb, deckM + sb.Top);
            if (kit != null && sb.Director == null)
                P.RoofFinish(o, sb, sb.Open ? 0 : roofPlanks, (sh.RoofRails ?? true) && !sb.Open, P.C("wood"), FinishOf(sh.WoodFinish, Finish.Planks));
        }
        if (kit != null)
        {
            var art = new GearArt(P, parts, kit);
            foreach (var it in gear)
                art.Draw(it);
        }
        if (sh.Awnings == true && v.FlightDeck == null)
            AwningsStruck(v, hull, P, parts, gear);
        foreach (var ft in kit is { Merchant: true } ? [] : spec.Fittings ?? [])   // (a merchant's are gear: GearPlan)
            P.Fitting(parts.At(v.FloorAt(ft.X, ft.Y)), ft);
        foreach (var a in v.AaMounts)
            P.Aa(parts.At(deckM + a.Top), a, deckM + a.Top);
        foreach (var l in v.Searchlights)
            P.Searchlight(parts.At(deckM + l.Top), l, deckM + l.Top);
        foreach (var b in v.Barbettes)
        {
            double z = v.FloorAt(b.X, b.Y);   // its own top, or the deck round a sunk one
            P.Barbette(parts.At(z), b.X, b.Y, b.R, z);
        }

        // --- tall stuff ----------------------------------------------------------
        foreach (var fn in v.Funnels)
            P.Funnel(parts, fn, deckM + fn.Top, v.FloorAt(fn.X + fn.L / 2 + 0.6, fn.Y));
        foreach (var fn in v.Funnels)   // soot aft of each, over whatever stands there
            parts.At(deckM + fn.Top - 0.5).Add(new RectNode(fn.X - fn.L / 2 - 40, fn.Y - 9, 42, 18).Fill("#000").Soot(fn.X - 0.3 * fn.L, fn.Y, 14, 0.9 * fn.W));
        foreach (var m in v.Masts)
            P.Mast(parts, m, deckM, v.FloorAt);
        foreach (var c in spec.Cranes ?? [])
            P.Crane(parts.At(deckM + c.Top), c, deckM + c.Top);

        scene.Root.Items.AddRange(parts.LowestFirst());
        return new Result(scene, gear);
    }
}
