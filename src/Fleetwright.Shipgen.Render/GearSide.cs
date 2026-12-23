namespace Fleetwright.Shipgen.Render;

/// <summary>The deck gear from the side, for the ship card's profile: the pieces <see cref="GearPlan"/> placed, inked like the
/// rest of it, so the profile and the view from above show one ship. Flat things on deck are left out.</summary>
static class GearSide
{
    static readonly HashSet<string> Flat = ["grating", "cable", "scuttle", "manhole", "ladder", "anchor", "spar"];

    /// <summary>What shows from the side, each with how near the eye it is.</summary>
    public static IEnumerable<(double Depth, GearPlan.Item It)> Shown(IEnumerable<GearPlan.Item> gear) =>
        gear.Where(g => !Flat.Contains(g.Kind) && (g.Y > 0 || g.Kind is not ("net" or "mantlet"))).Select(g => (g.Y + g.W / 2, g));

    /// <summary>Draws a piece standing z metres above the main deck.</summary>
    public static void Draw(List<Node> o, Painter P, SideView v, GearPlan.Item it, double z, GearPlan.Kit kit)
    {
        string paint = P.Level(1), dark = Painter.Shade(P.Level(1), 0.65), iron = P.C("fitting"), mast = P.C("mast");
        double a = it.Deg * Math.PI / 180, c = Math.Cos(a), x = it.X, h = it.N;
        double half = (Math.Abs(it.L * c) + Math.Abs(it.W * Math.Sin(a))) / 2;   // its half length along the ship
        double f = c < -0.1 ? -1 : 1;
        PathData Rect(double x0, double x1, double z0, double z1) => Painter.Poly([new(x0, -z0), new(x1, -z0), new(x1, -z1), new(x0, -z1)]);
        void Box(double x0, double x1, double z0, double z1, string col, double k = 0.7) => o.Add(P.Ln(new PathNode(Rect(Math.Min(x0, x1), Math.Max(x0, x1), z + z0, z + z1)).Fill(col), k));
        void Disc(double dx, double zc, double r, string col) => o.Add(P.Ln(new CircleNode(x + dx, -(z + zc), r).Fill(col), 0.6));
        void Line(double x0, double z0, double x1, double z1, double w, string col) => o.Add(new LineNode(x0, -(z + z0), x1, -(z + z1)).Stroke(col, Math.Max(w, P.Sw)).Cap("round"));
        switch (it.Kind)
        {
            case "cowl":
            {
                double r = it.W / 2, d = it.M < 0 ? -1 : 1;
                if (kit.Cowl == "pilz")
                {
                    Box(x - 0.6 * r, x + 0.6 * r, 0, 0.75 * h, paint);
                    o.Add(P.Ln(new PathNode(new PathData().M(x - 1.1 * r, -(z + 0.72 * h)).L(x + 1.1 * r, -(z + 0.72 * h)).C(x + r, -(z + h), x - r, -(z + h), x - 1.1 * r, -(z + 0.72 * h)).Z()).Fill(paint), 0.7));
                    break;
                }
                Box(x - 0.45 * r, x + 0.45 * r, 0, h - r, paint);
                if (kit.Cowl == "scoop")
                    o.Add(P.Ln(new PathNode(Painter.Poly([new(x - d * 0.5 * r, -(z + h - 1.5 * r)), new(x + d * r, -(z + h - 1.5 * r)), new(x + d * r, -(z + h)), new(x - d * 0.1 * r, -(z + h))])).Fill(paint), 0.7));
                else
                    o.Add(P.Ln(new CircleNode(x, -(z + h - 0.85 * r), 0.85 * r).Fill(paint), 0.7));
                o.Add(P.Ln(new EllipseNode(x + d * 0.75 * r, -(z + h - 0.85 * r), 0.28 * r, 0.85 * r).Fill(kit.Mouth), 0.6));
                break;
            }
            case "mushroom":
                Box(x - 0.3 * it.W, x + 0.3 * it.W, 0, 0.7 * h, paint, 0.5);
                o.Add(P.Ln(new EllipseNode(x, -(z + 0.8 * h), 0.5 * it.W, 0.22 * h).Fill(paint), 0.6));
                break;
            case "intake":
                Box(x - half, x + half, 0, h, paint);
                for (double u = 0.35; u < h - 0.2; u += 0.35)
                    Line(x - half + 0.2, u, x + half - 0.2, u, 0.05, dark);
                break;
            case "house":
                Box(x - half, x + half, 0, h, paint, 0.9);
                if ((int)it.M % 3 == 0)
                    Box(x - 0.36 * it.L, x - 0.28 * it.L, h, h + 1.6, dark);
                break;
            case "skylight":
                Box(x - half, x + half, 0, 0.5, paint);
                Box(x - half + 0.15, x + half - 0.15, 0.5, Math.Max(h, 0.7), kit.Timber);
                break;
            case "companion" or "scuttle_hood":
                Box(x - half, x + half, 0, 0.5, it.Kind == "companion" ? kit.Timber : paint);
                Box(x + f * half, x + f * 0.1 * half, 0, 1.1, it.Kind == "companion" ? kit.Timber : paint);
                break;
            case "hatch_plate": Box(x - half, x + half, 0, 0.5, paint); break;
            case "capstan" or "tank_lid": Box(x - 0.4 * it.W, x + 0.4 * it.W, 0, 0.95, iron); break;
            case "reel": Disc(0, 0.75, 0.55, Painter.Shade(iron, 0.85)); break;
            case "winch" or "windlass":
                Box(x - half, x + half, 0, 0.3, dark);
                Disc(0.12 * it.L * f, 0.7, 0.5, iron);
                Box(x - f * half, x - f * 0.1 * half, 0.3, 0.75, paint, 0.5);
                break;
            case "locker" or "lockers" or "vent_box": Box(x - half, x + half, 0, h, paint, 0.6); break;
            case "hose": Disc(0, 0.55, 0.3, dark); break;
            case "bitts":
                foreach (int s in new[] { -1, 1 })
                    Box(x + s * 0.28 * it.L - 0.22, x + s * 0.28 * it.L + 0.22, 0, 0.7, iron, 0.5);
                break;
            case "carley":
                o.Add(P.Ln(new PathNode(Painter.RrectPath(x - half, -(z + 0.45 * Math.Max(1, h) + 0.1), x + half, -z, 0.2, 0.2)).Fill(kit.RaftColour), 0.6));
                break;
            case "canister":
                for (int i = 0; i < (int)h; i++)
                    o.Add(P.Ln(new PathNode(Painter.RrectPath(x + (i - (h - 1) / 2) * 1.65 - 0.7, -(z + 1.05), x + (i - (h - 1) / 2) * 1.65 + 0.7, -(z + 0.35), 0.3, 0.3)).Fill("#d9dbd6"), 0.6));
                break;
            case "skid_raft":
                Line(x - 0.7 * half, 0, x - 0.7 * half, 1.9, 0.14, dark);
                Line(x + 0.7 * half, 0, x + 0.7 * half, 1.9, 0.14, dark);
                Box(x - half, x + half, 0.7, 2.0, kit.RaftColour);
                break;
            case "cargo": Box(x - half, x + half, 0, h, it.M == 2 ? kit.Canvas : "#8f7850"); break;
            case "net":   // rolled on its shelf along the deck's edge
                o.Add(new RectNode(x - it.L / 2, -(z + 0.45), it.L, 0.45).Fill("#57503f"));
                break;
            case "mantlet":
                if (half > 0.3)
                    o.Add(P.Ln(new PathNode(Painter.RrectPath(x - half, -(z + 0.6), x + half, -(z + 0.02), 0.25, 0.25)).Fill(kit.Canvas), 0.5));
                break;
            case "catwalk":
                for (double u = x - it.L / 2 + 2; u < x + it.L / 2 - 1; u += 5)
                    Line(u, 0, u, h, 0.14, dark);
                Box(x - it.L / 2, x + it.L / 2, h - 0.18, h, iron, 0.6);
                Line(x - it.L / 2, h + 1.0, x + it.L / 2, h + 1.0, 0.05, dark);
                break;
            case "pipe":
                if (it.M == 0 && it.Y > 0)
                    Line(x - it.L / 2, 0.45, x + it.L / 2, 0.45, 2 * h, dark);
                break;
            case "hose_post":
                Line(x, 0, x, 4.0, 0.3, mast);
                Line(x, 2.2, x + it.M * Math.Cos(h * Math.PI / 180) * 0.8, 3.7, 0.18, mast);
                break;
            case "derrick":
            {
                double x0 = x + 0.8 * c, x1 = x + it.L * c;
                Line(x0, h - 0.4, x1, h, 0.42, mast);
                Line(x + 0.2 * c, h + 5.5, x1 - 0.4 * f, h + 0.1, 0.06, mast);   // its topping lift
                break;
            }
            case "boat_crane":
            {
                double tip = x + it.M * Math.Cos(it.N * Math.PI / 180), top = it.H;
                Box(x - 0.8, x + 0.8, 0, 1.0, paint);
                Box(x - 0.32, x + 0.32, 1.0, top + 0.5, paint);
                Line(x, top + 0.2, tip, top - 0.1, 0.3, paint);
                Line(x, top + 1.6, tip, top, 0.07, dark);
                Line(x, top + 0.4, x, top + 1.6, 0.2, paint);
                break;
            }
            case "davits": Davits(o, P, v, it, z, mast); break;
            default: Boat(o, P, v, it, z, kit); break;
        }
    }

    /// <summary>How high what stands under a boat's inboard side is at x: her roof, or past its end the deck below.</summary>
    static double Foot(SideView v, GearPlan.Item it, double x, double z) => v.SupportAt(x, it.Y - it.Side * 0.6 * it.W, z + 0.1);

    /// <summary>The davits of a boat hung or griped at them: a post abaft and before her, its head curving in over her, the falls down.</summary>
    static void Davits(List<Node> o, Painter P, SideView v, GearPlan.Item it, double z, string mast)
    {
        double l = it.L / 2, top = z + 1.6, head = z + it.N, w = Math.Max(0.16, P.Sw * 1.3);
        foreach (int s in new[] { -1, 1 })
        {
            double x = it.X + s * (0.72 * l + 0.45), xi = it.X + s * 0.72 * l;
            o.Add(new PathNode(new PathData().M(x, -Foot(v, it, x, z)).L(x, -(head - 0.5)).C(x, -head, xi, -head, xi, -(head - 0.1))).Fill("none").Stroke(mast, w).Cap("round"));
            o.Add(new LineNode(xi, -(head - 0.1), xi, -top).Stroke(mast, w * 0.4));
        }
    }

    /// <summary>A boat on her chocks: her sheer rising to a raked stem, a transom or a second stem aft, and what stands in her.</summary>
    static void Boat(List<Node> o, Painter P, SideView v, GearPlan.Item it, double z, GearPlan.Kit kit)
    {
        double f = Math.Cos(it.Deg * Math.PI / 180) < 0 ? -1 : 1, l = it.L / 2, d = GearPlan.Depth(it.Kind), keel = z + it.N, top = keel + d;
        Pt At(double u, double up) => new(it.X + f * u, -(keel + up));
        PathData Path(params (double U, double Z)[] pts) => Painter.Poly(pts.Select(p => At(p.U, p.Z)));
        string hull = it.Kind is "barge" or "picket" ? Painter.Shade(kit.Timber, 0.9) : P.C("boat"), cabin = P.Level(2);
        if (it.H <= 0)
            foreach (double u in new[] { -0.27, 0.27 }.Where(u => z - Foot(v, it, it.X + u * it.L, z) < 0.3))   // (over the edge of her roof she hangs in the falls)
                o.Add(P.Ln(new PathNode(Painter.Poly([new(it.X + u * it.L - 0.3, -z), new(it.X + u * it.L + 0.3, -z), new(it.X + u * it.L + 0.2, -(keel + 0.25)), new(it.X + u * it.L - 0.2, -(keel + 0.25))])).Fill(P.C("fitting")), 0.5));
        void Cabin(double u0, double u1, double up, string col) => o.Add(P.Ln(new PathNode(Path((u0 * l, d - 0.1), (u1 * l, d - 0.1), (u1 * l, d + up), (u0 * l, d + up))).Fill(col), 0.6));
        bool decked = it.Kind is "picket" or "motor_launch" or "motor_boat" or "barge";
        if (decked)   // behind the hull's sheer, so their feet don't show
        {
            if (it.Kind == "picket")
            {
                Cabin(-0.8, -0.38, 0.75, kit.Canvas);
                Cabin(-0.06, 0.46, 0.65, cabin);
                Cabin(0.2, 0.32, 1.9, P.C("funnel"));
            }
            else if (it.Kind == "motor_launch")
            {
                Cabin(-0.82, -0.38, 0.8, cabin);
                Cabin(0.28, 0.68, 0.8, cabin);
            }
            else if (it.Kind == "barge")
                Cabin(-0.54, 0.3, 0.75, cabin);
            else
                Cabin(-0.18, 0.3, 0.75, cabin);
        }
        else if (it.M > 0)   // under canvas, over her ridge spar
            o.Add(P.Ln(new PathNode(Path((-l, d), (-0.8 * l, d + 0.4), (0.75 * l, d + 0.45), (l, d + 0.2), (0, d - 0.2))).Fill(kit.Canvas), 0.6));
        bool sharp = it.Kind is "whaler" or "whaleboat" or "lifeboat";
        double rise = 0.22 * d;
        Pt s0 = At(-l, d + (sharp ? rise : 0)), k0 = At(sharp ? -0.72 * l : -0.94 * l, 0.12 * d), m = At(0, 0), k1 = At(0.72 * l, 0.1 * d), s1 = At(l, d + rise), mid = At(0.05 * l, d - 0.04);
        var path = new PathData().M(s0.X, s0.Y).C(At(-l, 0.5 * d).X, At(-l, 0.5 * d).Y, k0.X, k0.Y, k0.X, k0.Y).C(At(-0.4 * l, 0).X, m.Y, m.X, m.Y, m.X, m.Y)
            .C(At(0.4 * l, 0).X, m.Y, k1.X, k1.Y, k1.X, k1.Y).C(At(0.95 * l, 0.35 * d).X, At(0.95 * l, 0.35 * d).Y, s1.X, s1.Y, s1.X, s1.Y).C(At(0.5 * l, d).X, mid.Y, mid.X, mid.Y, mid.X, mid.Y)
            .C(At(-0.5 * l, d).X, mid.Y, s0.X, s0.Y, s0.X, s0.Y).Z();
        o.Add(P.Ln(new PathNode(path).Fill(hull), 0.8));
        var (g0, g1) = (At(-0.92 * l, d - 0.2), At(0.88 * l, d - 0.12));
        o.Add(new LineNode(g0.X, g0.Y, g1.X, g1.Y).Stroke(Painter.Shade(hull, 0.75), P.Sw * 0.9));   // her rubbing strake
    }
}
