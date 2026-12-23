namespace Fleetwright.Shipgen.Render;

/// <summary>The ship from above, as the sprites draw it. Everything with a physical effect comes from the hitbox model
/// (Ship.Hitboxes), in the shapes the drawing takes; the rest is dressing (Ship.Dressing) that has none. A look may
/// draw a part over or under its footprint by the leeway of docs/visuals/sprite-rework.md, never move it. Heights are above the main deck, as in
/// the hitboxes; DeckM turns them into the sprites' heights above the waterline.</summary>
public sealed record TopView
{
    /// <summary>A gun or torpedo mount: its type, pivot, draw order Z (by base height), rest bearing, arcs, and the
    /// roof's height.</summary>
    public sealed record Mount(string Id, ComponentKind Kind, string Type, double X, double Y, long Z, double Rest, List<double[]> Arcs,
        double[]? Traverse, double Top, bool Casemate);

    public sealed record Barbette(double X, double Y, double R, double Top);

    /// <summary>A superstructure block (or a director): its box X0..X1, W wide about Y, its corner radii, or its own
    /// outline (Points); Outline is the hitbox polygon either way. Level counts from what it stands on.</summary>
    public sealed record Block(string Id, double X0, double X1, double Y, double W, double Rf, double Rb, List<Pt>? Points, List<Pt> Outline,
        long Level, double Top, Director? Director, string? Role = null)
    {
        /// <summary>An open platform (a bridge, a control position): its deck inside a splinter bulwark.</summary>
        public bool Open => Role is "bridge" or "aft_control" && Level > 1;
    }

    /// <summary>A director's rangefinder base (0: a gyro sight), radar, and the level it stands on.</summary>
    public sealed record Director(double RangefinderM, bool Radar, long On);

    public sealed record Funnel(string Id, double X, double Y, double L, double W, long Pipes, List<Pt> Outline, double Top);

    /// <summary>A mast's pole and its top's tiers (their hitboxes), its kind, and the dressing on it: its yard, the legs or
    /// struts its kind has, and cargo booms.</summary>
    public sealed record Mast(string Id, double X, double Y, double R, double Top, double Yard, string Kind, List<double[]>? Booms, List<MastTier> Tops)
    {
        public bool Tripod => Kind == "tripod";
    }

    /// <summary>A tier of a mast's top: its radius, and its floor and roof above the main deck.</summary>
    public sealed record MastTier(double R, double Base, double Top);

    /// <summary>A mast's top tiers, from the hitboxes' top components it carries (its id's "top" ones), lowest first.</summary>
    public static List<MastTier> TiersOf(IEnumerable<Component> comps, string mastId) =>
        comps.Where(c => c.Kind == ComponentKind.Top && c.Id.StartsWith(mastId + " top", StringComparison.Ordinal))
            .Select(c => new MastTier(c.R!.Value, c.Base, c.Top)).OrderBy(t => t.Base).ToList();

    public sealed record Aa(string Id, string Type, double X, double Y, double Dir, double R, double Top);
    /// <summary>A searchlight on its platform: Aloft on a funnel's or a mast's.</summary>
    public sealed record Light(string Id, double X, double Y, double R, double Top, bool Aloft);

    /// <summary>A raised stretch of hull, Levels decks up; Side is the hull's side at its height.</summary>
    public sealed record Raised(double X0, double X1, long Levels, Planform Side, List<Pt> Outline, double Top);

    /// <summary>The conning tower: an armoured drum.</summary>
    public sealed record Tower(double X, double Y, double R, double Top);

    /// <summary>A machinery casing standing proud of the main deck.</summary>
    public sealed record Casing(string Id, List<Pt> Outline, double Top);

    /// <summary>A platform outside the hull: the flight deck or a sponson (Elevator: a deck-edge elevator's).</summary>
    public sealed record Platform(string Id, List<Pt> Outline, double Top, bool Elevator)
    {
        public double X0 => Outline.Min(p => p.X);
        public double X1 => Outline.Max(p => p.X);
        public double Y0 => Outline.Min(p => p.Y);
        public double Y1 => Outline.Max(p => p.Y);
    }

    public required string Id;
    /// <summary>The hull at its widest, what is seen from above: the physical one, its ends in the look's shape once
    /// <see cref="HullShape.Of"/> has been over it (the deck, the sides' steps and the raised decks alike).</summary>
    public required Planform Hull;
    /// <summary>The main deck: the hull where the sides are straight, narrower where they lean in (tumblehome).</summary>
    public required Planform Deck;
    /// <summary>The hull's own stem ahead of a deck cut short (a ram): its planform, where the deck ends and how high it is there.</summary>
    public sealed record StemPart(Planform Own, double DeckX1, double TopM);
    public StemPart? Stem;
    /// <summary>The physical hull's half-breadth at the waterline.</summary>
    public required Func<double, double> WaterlineHalf;
    /// <summary>Where the sides lean in: the side's outline at steps up it (TumblehomeShades of the way from the knuckle to the
    /// deck), lowest first; empty on a wall-sided hull. The profile shades its side at the same heights.</summary>
    public required List<Planform> Shades;
    public static readonly double[] TumblehomeShades = [1 / 6.0, 2 / 6.0, 3 / 6.0, 4 / 6.0, 5 / 6.0];
    /// <summary>The widest point above the waterline (the deck on a wall-sided hull).</summary>
    public required double KnuckleM;
    /// <summary>The main deck above the waterline.</summary>
    public required double DeckM;
    public required OrderedDictionary<string, TurretType> TurretTypes;
    public required List<Mount> Mounts;
    public required List<Barbette> Barbettes;
    public required List<Block> Blocks;
    public required List<Funnel> Funnels;
    public required List<Mast> Masts;
    public required List<Aa> AaMounts;
    public required List<Light> Searchlights;
    public required List<Raised> RaisedDecks;
    public Tower? ConningTower;
    public required List<Casing> Casings;
    public Platform? FlightDeck;
    public required List<Platform> Sponsons;
    /// <summary>The engine rooms' stretches of the hull: what the gear over them serves.</summary>
    public required List<(double X0, double X1)> EngineRooms;
    /// <summary>What is drawn without a hitbox: deck finish, boats, fittings, hatches, cranes, bow details and the flight
    /// deck's markings.</summary>
    public required Dressing Dressing;

    static int DrawKind(ComponentKind k) => k switch { ComponentKind.Main => 2, ComponentKind.Secondary => 1, _ => 0 };

    static (double X0, double X1, double Y0, double Y1) Box(List<Pt> pts) =>
        (pts.Min(p => p.X), pts.Max(p => p.X), pts.Min(p => p.Y), pts.Max(p => p.Y));

    public static TopView Of(Ship ship)
    {
        var hb = ship.Hitboxes;
        var spec = ship.Dressing;
        var comps = hb.Components;

        var guns = comps.Where(c => c.Local != null).ToList();
        (double, int) Key(Component c) => (Math.Round(c.Base, 3), DrawKind(c.Kind));
        var keys = guns.Select(Key).Distinct().Order().ToList();
        var mounts = guns.Select(c => new Mount(c.Id, c.Kind, c.Type!, c.X!.Value, c.Y!.Value, keys.IndexOf(Key(c)), c.RestDeg ?? 0.0,
            c.ArcsDeg ?? [], c.TraverseDeg, c.Top, c.Casemate == true)).ToList();

        var blocks = new List<Block>();
        foreach (var c in comps.Where(c => c.Kind == ComponentKind.Superstructure))
        {
            long level = c.Level ?? 1;
            var dir = c.Role is "director" or "rangefinder" ? new Director(c.RangefinderM ?? 0.0, c.Radar ?? false, (long)Math.Round(c.Base / Layout.LevelH)) : null;
            if (c.Rrect is { } rr)
                blocks.Add(new Block(c.Id, rr.X0, rr.X1, (rr.Y0 + rr.Y1) / 2, rr.Y1 - rr.Y0, rr.Rf, rr.Rb, null, c.Points!, level, c.Top, dir, c.Role));
            else
            {
                var (x0, x1, y0, y1) = Box(c.Points!);
                blocks.Add(new Block(c.Id, x0, x1, (y0 + y1) / 2, y1 - y0, 0.0, 0.0, c.Points, c.Points!, level, c.Top, dir, c.Role));
            }
        }

        var funnels = comps.Where(c => c.Kind == ComponentKind.Funnel).Select(c =>
        {
            var (x0, x1, y0, y1) = Box(c.Points!);
            return new Funnel(c.Id, (x0 + x1) / 2, (y0 + y1) / 2, x1 - x0, y1 - y0, c.Pipes ?? 1, c.Points!, c.Top);
        }).ToList();

        var dressed = spec.Masts.ToDictionary(m => m.Id, StringComparer.Ordinal);
        var masts = comps.Where(c => c.Kind == ComponentKind.Mast).Select(c =>
        {
            var d = dressed[c.Id];
            return new Mast(c.Id, c.X!.Value, c.Y!.Value, c.R!.Value, c.Top, d.Yard, c.Type ?? "pole", d.Booms, TiersOf(comps, c.Id));
        }).ToList();

        var aa = comps.Where(c => c.Kind == ComponentKind.Aa).Select(c => new Aa(c.Id, c.Type!, c.X!.Value, c.Y!.Value, c.RestDeg ?? 0.0, c.R!.Value, c.Top)).ToList();

        var tall = comps.Where(c => c.Kind is ComponentKind.Funnel or ComponentKind.Mast).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        var lights = comps.Where(c => c.Kind == ComponentKind.Searchlight).Select(c => new Light(c.Id, c.X!.Value, c.Y!.Value, c.R!.Value, c.Top,
            c.On is { } on && tall.Contains(on))).ToList();

        var hull = new Hull(new HullSpec(hb.Length, hb.Beam, hb.Bow, hb.Stern));
        var vert = hb.Vertical;
        double deckM = Math.Max(vert.Freeboard, 0.1);
        // where the sides lean in, the decks are the form's at their heights; else the hull's own outline
        Planform SideAt(double h) => vert.Knuckle is null ? hull : new FormPlanform(hb.HullForm, hb.Length, hb.Beam, h);
        var raised = (vert.Raised ?? []).Select(r => new Raised(r.X0, r.X1, (long)Math.Round(r.Top / Geometry.DeckPitch), SideAt(r.Top),
            SideAt(r.Top).Points(inset: Layout.RaisedInset, xMin: r.X0, xMax: r.X1), r.Top)).ToList();
        var shades = new List<Planform>();
        double knuckleM = deckM;
        if (vert.Knuckle is double k)
        {
            knuckleM = Math.Max(0.0, k - vert.Waterline);
            foreach (var f in TumblehomeShades)
                shades.Add(SideAt(k * (1 - f)));
        }

        var platforms = comps.Where(c => c.Kind is ComponentKind.FlightDeck or ComponentKind.Sponson)
            .Select(c => (c.Kind, P: new Platform(c.Id, c.Points!, c.Top, c.Role == "elevator"))).ToList();

        return new TopView
        {
            Id = ship.Design.Id ?? "", Hull = hull, Deck = SideAt(0.0), Shades = shades, WaterlineHalf = x => hb.HullForm.HalfWidth(x, vert.Waterline), KnuckleM = knuckleM, DeckM = deckM, TurretTypes = hb.TurretTypes, Mounts = mounts,
            Barbettes = comps.Where(c => c.Kind == ComponentKind.Barbette).Select(c => new Barbette(c.X!.Value, c.Y!.Value, c.R!.Value, c.Top)).ToList(),
            Blocks = blocks, Funnels = funnels, Masts = masts, AaMounts = aa, Searchlights = lights, RaisedDecks = raised,
            ConningTower = comps.Where(c => c.Kind == ComponentKind.ConningTower).Select(c => new Tower(c.X!.Value, c.Y!.Value, c.R!.Value, c.Top))
                .FirstOrDefault(),
            Casings = comps.Where(c => c.Kind == ComponentKind.Casing && c.Top > 0).Select(c => new Casing(c.Id, c.Points!, c.Top)).ToList(),
            EngineRooms = hb.Rooms.Where(r => r.Kind == RoomKind.EngineRoom).Select(r => (r.X0, r.X1)).ToList(),
            FlightDeck = platforms.Where(p => p.Kind == ComponentKind.FlightDeck).Select(p => p.P).FirstOrDefault(),
            Sponsons = platforms.Where(p => p.Kind == ComponentKind.Sponson).Select(p => p.P).ToList(), Dressing = spec,
        };
    }

    /// <summary>The surface at (x, y), metres above the waterline: the tallest of the decks, roofs, casings and barbettes
    /// there, what the gear on deck stands on. Out over the side, the hull's widest point.</summary>
    public double FloorAt(double x, double y)
    {
        double top = Math.Abs(y) <= Deck.HalfWidth(x) ? DeckM : KnuckleM;
        void On(double t, List<Pt> outline)
        {
            if (DeckM + t > top && Geometry.PointInPolygon(x, y, outline))
                top = DeckM + t;
        }
        foreach (var r in RaisedDecks)
            On(r.Top, r.Outline);
        if (FlightDeck is { } fd)
            On(fd.Top, fd.Outline);
        foreach (var s in Sponsons)
            On(s.Top, s.Outline);
        foreach (var c in Casings)
            On(c.Top, c.Outline);
        foreach (var b in Blocks)
            On(b.Top, b.Outline);
        foreach (var b in Barbettes)
            if (double.Hypot(x - b.X, y - b.Y) <= b.R)
                top = Math.Max(top, DeckM + b.Top);
        if (ConningTower is { } ct && double.Hypot(x - ct.X, y - ct.Y) <= ct.R)
            top = Math.Max(top, DeckM + ct.Top);
        return top;
    }
}
