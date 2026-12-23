namespace Fleetwright.Shipgen.Render;

/// <summary>How each piece of deck gear (<see cref="GearPlan"/>) is drawn: as solids with their own heights, like every
/// part of the ship, in its own frame (u along it, v to its right) turned into the ship's.</summary>
public sealed class GearArt(Painter P, Parts parts, GearPlan.Kit kit)
{
    readonly string paint = P.Level(1), light = P.Level(2), dark = Painter.Shade(P.Level(1), 0.62), iron = P.C("fitting");
    readonly string Timber = kit.Timber, TimberDark = Painter.Shade(kit.Timber, 0.62), Canvas = kit.Canvas;   // the navy's wood and cloth
    const string Black = "#0b0c0d", Glass = "#26343b", Rope = "#57503f";

    double x, y, cos, sin, z;       // the piece's frame
    List<Node> o = [];

    Pt At(double u, double v) => new(x + u * cos - v * sin, y + u * sin + v * cos);
    PathData Poly(IEnumerable<(double U, double V)> pts) => PathData.Poly(pts.Select(p => At(p.U, p.V)));
    static IEnumerable<(double, double)> Rect(double u, double v, double l, double w) =>
        [(u - l / 2, v - w / 2), (u + l / 2, v - w / 2), (u + l / 2, v + w / 2), (u - l / 2, v + w / 2)];

    void Box(double u, double v, double l, double w, double h, string col, double bevel = 0.08) =>
        o.Add(new PathNode(Poly(Rect(u, v, l, w))).Fill(col).Plateau(z + h).Bevel(Math.Min(bevel, Math.Min(l, w) * 0.4), bevel));

    void Flat(double u, double v, double l, double w, string col, double op = 1) => o.Add(new PathNode(Poly(Rect(u, v, l, w))).Fill(col).FillOp(op));

    void Drum(double u, double v, double r, double h, string col, double bevel = 0.08)
    {
        var c = At(u, v);
        o.Add(new CircleNode(c.X, c.Y, r).Fill(col).Plateau(z + h).Bevel(Math.Min(bevel, r * 0.5), bevel));
    }

    void Dome(double u, double v, double r, double h, double rise, string col)
    {
        var c = At(u, v);
        o.Add(new CircleNode(c.X, c.Y, r).Fill(col).Profile(Relief.Dome(c.X, c.Y, r, r, z + h, rise)));
    }

    /// <summary>A round bar lying at height h (its top).</summary>
    Node Bar(double u0, double v0, double u1, double v1, double r, double h, string col, bool hangs = false)
    {
        var (a, b) = (At(u0, v0), At(u1, v1));
        var n = new LineNode(a.X, a.Y, b.X, b.Y).Stroke(col, 2 * r).Cap("round").Profile(Relief.Cylinder(a.X, a.Y, b.X, b.Y, r, z + h));
        if (hangs)
            n.Hang();
        o.Add(n);
        return n;
    }

    /// <summary>A flat face falling across v: a skylight's or a roof's slope, h at v0 and h1 at v1.</summary>
    void Slope(IEnumerable<(double U, double V)> pts, double v0, double h0, double v1, double h1, string col, string? mat = null)
    {
        var a = At(0, v0);
        double k = (h1 - h0) / (v1 - v0);
        var n = new PathNode(Poly(pts)).Fill(col).Profile(Relief.Slope(a.X, a.Y, z + h0, -k * sin, k * cos));
        if (mat != null)
            n.Mat(mat);
        o.Add(n);
    }

    public void Draw(GearPlan.Item it)
    {
        double a = it.Deg * Math.PI / 180;
        (x, y, z, cos, sin) = (it.X, it.Y, it.Floor, Math.Cos(a), Math.Sin(a));
        double h = it.N;
        double lay = it.Kind switch
        {
            "derrick" => h + 0.3, "boat_crane" => it.H + 0.3, "davits" => 3.2, "net" or "cable" or "scuttle" or "manhole" or "grating" => 0.3, "cowl" or "house" or "intake" => Math.Max(h, 2), "catwalk" => h + 1.1, "pipe" => 0.4 + 0.1 * it.M, "hose_post" => 4.6, "cargo" or "skid_raft" => 2.2, "mantlet" => 0.6, _ => 1.3 + (it.H > 0 ? 0.6 : 0),
        };
        o = parts.At(z + lay);
        double L = it.L, W = it.W;
        switch (it.Kind)
        {
            case "cowl": Cowl(W / 2, h, it.M); break;
            case "mushroom":
                Drum(0, 0, W * 0.34, h * 0.6, dark);
                Dome(0, 0, W / 2, h, 0.3 * W, light);
                break;
            case "grating":
                Box(0, 0, L, W, 0.28, dark);
                Flat(0, 0, L - 0.24, W - 0.24, Black);
                for (double u = -L / 2 + 0.35; u < L / 2 - 0.2; u += 0.3)
                    o.Add(new LineNode(At(u, -W / 2 + 0.12).X, At(u, -W / 2 + 0.12).Y, At(u, W / 2 - 0.12).X, At(u, W / 2 - 0.12).Y).Stroke(iron, 0.09).Plateau(z + 0.26));
                break;
            case "intake":
                Intake(L, W, h);
                break;
            case "skylight": Skylight(L, W, h); break;
            case "hatch_plate":
                Box(0, 0, L, W, 0.42, paint, 0.1);
                Box(0, 0, L - 0.3, W - 0.3, 0.5, light, 0.05);
                foreach (int s in new[] { -1, 1 })
                    foreach (double u in new[] { -0.3, 0.3 })
                        Box(u * L, s * (W / 2 - 0.1), 0.22, 0.3, 0.58, dark, 0.03);
                if (L > 2.2)
                {
                    Drum(0.2 * L, 0, 0.36, 0.62, paint);
                    Drum(0.2 * L, 0, 0.12, 0.7, dark);
                }
                break;
            case "house": House(L, W, h, (int)it.M); break;
            case "companion" or "scuttle_hood":   // a hood over a ladder, its slide half open: a dark way down
                var (body, lid) = it.Kind == "companion" ? (Timber, TimberDark) : (light, paint);
                Box(0, 0, L, W, 0.5, body, 0.06);
                Flat(-0.2 * L, 0, 0.5 * L, W - 0.36, Black);
                for (int i = 0; i < 3; i++)
                    Flat(-0.36 * L + 0.14 * L * i, 0, 0.1, W - 0.36, dark);
                Box(0.26 * L, 0, 0.5 * L, W, 1.0, lid, 0.15);
                Box(0.26 * L, 0, 0.42 * L, W - 0.24, 1.12, body, 0.12);
                break;
            case "capstan":
                Drum(0, 0, W * 0.62, 0.12, dark);
                Drum(0, 0, W * 0.44, 0.6, iron, 0.2);
                Drum(0, 0, W * 0.3, 0.85, Painter.Shade(iron, 0.8));
                Drum(0, 0, W * 0.42, 1.05, iron, 0.12);
                Drum(0, 0, W * 0.13, 1.1, P.Or("brass", "#a88c4e"));
                for (int i = 0; i < 8; i++)
                {
                    double t = i * Math.PI / 4;
                    Flat(0.33 * W * Math.Cos(t), 0.33 * W * Math.Sin(t), 0.12, 0.12, Black);
                }
                break;
            case "reel":
                foreach (int s in new[] { -1, 1 })
                    Box(0, s * W * 0.42, L * 0.8, 0.12, 1.15, iron, 0.04);
                Bar(0, -W * 0.38, 0, W * 0.38, L * 0.32, 1.1, Rope);
                for (double v = -W * 0.32; v < W * 0.34; v += 0.2)
                    o.Add(new LineNode(At(-L * 0.3, v).X, At(-L * 0.3, v).Y, At(L * 0.3, v).X, At(L * 0.3, v).Y).Stroke(Painter.Shade(Rope, 0.68), 0.07));
                break;
            case "winch":
                Box(0, 0, L, W * 0.9, 0.18, dark);
                Bar(0.12 * L, -W * 0.48, 0.12 * L, W * 0.48, 0.13, 0.85, iron);
                Bar(0.12 * L, -W * 0.26, 0.12 * L, W * 0.26, 0.36, 1.05, Rope);
                foreach (int s in new[] { -1, 1 })
                {
                    Bar(0.12 * L, s * W * 0.4, 0.12 * L, s * W * 0.5, 0.26, 0.95, iron);
                    Bar(-0.44 * L, s * W * 0.28, -0.12 * L, s * W * 0.28, 0.2, 0.65, paint);
                }
                break;
            case "anchor":
                Bar(-L / 2 + 0.3, 0, L / 2 - 0.5, 0, 0.17, 0.42, iron);
                o.Add(new PathNode(Poly([(L / 2 - 0.9, -W / 2), (L / 2 - 0.2, -W * 0.22), (L / 2, 0), (L / 2 - 0.2, W * 0.22), (L / 2 - 0.9, W / 2), (L / 2 - 0.75, W * 0.2), (L / 2 - 0.75, -W * 0.2)]))
                    .Fill(Painter.Shade(iron, 0.85)).Plateau(z + 0.5).Bevel(0.12, 0.15));
                Drum(-L / 2 + 0.25, 0, 0.24, 0.4, iron);
                foreach (double u in new[] { -0.25, 0.15 })
                    Box(u * L, 0, 0.2, 0.9, 0.3, TimberDark, 0.03);
                break;
            case "locker":
                Box(0, 0, L, W, h, light, 0.07);
                if (L > 1.3)
                    Flat(0, 0, 0.05, W, dark);
                break;
            case "lockers":
                for (int i = 0; i < 3; i++)
                    Box((i - 1) * L / 3, 0, L / 3 - 0.08, W, h * (i == 1 ? 1 : 0.8), i == 1 ? paint : light, 0.07);
                break;
            case "vent_box":
                Box(0, 0, L, W, h, light, 0.18);
                Flat(0.3 * L, 0, 0.12, W * 0.7, Black);
                break;
            case "hose":
                Box(0, 0, 0.16, W, 0.9, dark);
                Bar(-0.3 * L, 0, 0.3 * L, 0, 0.24, 0.85, "#6e5a48");
                break;
            case "bitts":
                Box(0, 0, L, W * 0.85, 0.12, dark, 0.03);
                foreach (int s in new[] { -1, 1 })
                {
                    Drum(s * 0.28 * L, 0, 0.25, 0.7, iron, 0.06);
                    Drum(s * 0.28 * L, 0, 0.14, 0.68, dark);
                }
                break;
            case "scuttle":
                Drum(0, 0, 0.36, 0.05, dark, 0.02);
                Drum(0, 0, 0.27, 0.06, iron, 0.02);
                break;
            case "manhole":
                o.Add(new PathNode(Poly(Rect(0, 0, L, W))).Fill(dark).FillOp(0.75));
                Flat(0, 0, L - 0.14, W - 0.14, iron, 0.8);
                break;
            case "net":   // the net rolled on its shelf, lashed
                Bar(-L / 2, 0, L / 2, 0, h, 0.55, Rope);
                for (double u = -L / 2 + 0.4; u < L / 2; u += 1.0)
                    o.Add(new LineNode(At(u, -h).X, At(u, -h).Y, At(u + 0.12, h).X, At(u + 0.12, h).Y).Stroke(Painter.Shade(Rope, 0.6), 0.09));
                break;
            case "cable":
                Bar(-L / 2, 0, L / 2, 0, 0.09, 0.22, dark);
                break;
            case "spar":
                Bar(-L / 2, 0, L / 2, 0, 0.17, 0.5, Timber);
                foreach (double u in new[] { -0.35, 0, 0.35 })
                    Box(u * L, 0, 0.18, 0.5, 0.3, dark, 0.03);
                break;
            case "ladder":
                Box(0, 0, L, W, 0.35, dark, 0.03);
                for (double u = -L / 2 + 0.25; u < L / 2 - 0.1; u += 0.36)
                    Box(u, 0, 0.2, W - 0.2, 0.42, Timber, 0.02);
                break;
            case "carley": Raft(L, W, (int)h); break;
            case "mantlet":
                Bar(-L / 2, 0, L / 2, 0, 0.24, 0.55, Canvas);
                for (double u = -L / 2 + 0.3; u < L / 2; u += 0.7)
                    o.Add(new LineNode(At(u, -0.24).X, At(u, -0.24).Y, At(u, 0.24).X, At(u, 0.24).Y).Stroke(Painter.Shade(Canvas, 0.6), 0.08));
                break;
            case "canister":
                Box(0, 0, L, W * 0.5, 0.35, dark);
                for (int i = 0; i < (int)h; i++)
                    Bar((i - (h - 1) / 2) * 1.65 - 0.4, 0, (i - (h - 1) / 2) * 1.65 + 0.4, 0, 0.36, 1.05, "#d9dbd6");
                break;
            case "windlass":   // across the deck: a gypsy for each cable, the engine between, warping ends outboard
                Box(0, 0, L, W * 0.92, 0.2, dark);
                Bar(0, -W * 0.5, 0, W * 0.5, 0.16, 1.0, iron);
                foreach (int s in new[] { -1, 1 })
                {
                    Bar(0, s * W * 0.2, 0, s * W * 0.29, 0.52, 1.2, iron);
                    Bar(0, s * W * 0.34, 0, s * W * 0.4, 0.4, 1.1, dark);
                    Bar(0, s * W * 0.45, 0, s * W * 0.5, 0.3, 1.0, iron);
                }
                Box(-0.18 * L, 0, 0.6 * L, W * 0.26, 0.95, paint, 0.1);
                break;
            case "tank_lid":   // a round trunk with its lid dogged down, a vent beside it
                Drum(0, 0, 0.7, 0.75, paint, 0.1);
                Drum(0.05, 0, 0.58, 0.9, light, 0.08);
                Bar(-0.3, 0, 0.4, 0, 0.05, 1.05, dark);
                foreach (double t in new[] { 0.6, 1.8, 3.0, 4.2, 5.4 })
                    Flat(0.63 * Math.Cos(t), 0.63 * Math.Sin(t), 0.16, 0.16, dark);
                Drum(-0.95, 0.5 * it.M, 0.13, 1.6, dark);
                Dome(-0.95, 0.5 * it.M, 0.24, 1.8, 0.2, light);
                break;
            case "pipe":
                Bar(-L / 2, 0, L / 2, 0, h, 0.32 + 0.12 * it.M + h, it.M > 0 ? iron : dark);
                for (double u = -L / 2 + 1.2; u < L / 2 - 0.5; u += it.M > 0 ? 1.9 : 6)
                    Bar(u - 0.07, 0, u + 0.07, 0, h * 1.5, 0.36 + 0.12 * it.M + 1.4 * h, iron);
                break;
            case "catwalk":   // gratings on trestles over the pipes, a rail each side
                for (double u = -L / 2 + 2; u < L / 2 - 1; u += 5)
                    Box(u, 0, 0.25, W + 0.5, h - 0.15, dark, 0.03);
                o.Add(new PathNode(Poly(Rect(0, 0, L, W))).Fill(iron).Plateau(z + h).Bevel(0.05, 0.05).Hang());
                for (double u = -L / 2 + 0.4; u < L / 2; u += 0.55)
                    Flat(u, 0, 0.2, W - 0.4, dark, 0.8);
                P.Rail(o, Poly(Rect(0, 0, L, W)), 2.4);
                break;
            case "hose_post":
            {
                Drum(0, 0, 0.42, 0.4, dark);
                Drum(0, 0, 0.2, 4.0, paint);
                double t = h * Math.PI / 180;
                Bar(0, 0, it.M * Math.Cos(t) * 0.8, it.M * Math.Sin(t) * 0.6, 0.11, 3.6, paint, hangs: true);
                break;
            }
            case "cargo": Cargo(L, W, h, (int)it.M); break;
            case "skid_raft":   // a big square raft on its sloping skids by the shrouds, let go with a blow
                foreach (double u in new[] { -0.32, 0.32 })
                    Slope([(u * L - 0.1, -W / 2), (u * L + 0.1, -W / 2), (u * L + 0.1, W / 2), (u * L - 0.1, W / 2)], -W / 2, it.Side > 0 ? 1.9 : 0.6, W / 2, it.Side > 0 ? 0.6 : 1.9, dark);
                double za = it.Side > 0 ? 2.15 : 0.95, zb = it.Side > 0 ? 0.95 : 2.15;
                Slope(Rect(0, 0, L, W * 0.94), -W / 2, za, W / 2, zb, kit.RaftColour);
                foreach (double u in new[] { -0.36, -0.12, 0.12, 0.36 })
                    Flat(u * L, 0, 0.16, W * 0.94, Painter.Shade(kit.RaftColour, 0.62));
                foreach (int s in new[] { -1, 1 })
                    Flat(0, s * 0.33 * W, L * 0.96, 0.4, "#8f4a2e");   // the floats' red lead
                break;
            case "davits": Davits(L, W, it.Side); break;
            case "derrick": Derrick(L, h); break;
            case "boat_crane": Crane(it.N, it.M, it.H); break;
            default: Boat(it); break;
        }
    }

    /// <summary>A cowl ventilator: its trunk, and the bell turned to face the wind, the mouth dark and red inside.</summary>
    void Cowl(double r, double h, double face)
    {
        double f = face < 0 ? -1 : 1;
        if (kit.Cowl == "pilz")   // a broad mushroom, its rim standing clear of the trunk
        {
            Drum(0, 0, r * 0.7, h * 0.55, dark);
            Drum(0, 0, r, h * 0.8, paint, 0.12);
            Dome(0, 0, r * 0.78, h * 0.8 + 0.25, 0.28, light);
            Drum(0, 0, r * 0.2, h * 0.8 + 0.4, dark);
            return;
        }
        if (kit.Cowl == "scoop")   // a square trunk, its hood sloping up to a square mouth
        {
            Box(-f * 0.25 * r, 0, 1.1 * r, 1.3 * r, h * 0.8, paint, 0.1);
            Box(f * 0.2 * r, 0, 1.3 * r, 1.75 * r, h, light, 0.2);
            Box(f * 0.68 * r, 0, 0.34 * r, 1.45 * r, h - 0.3, kit.Mouth, 0.02);
            Box(f * 0.6 * r, 0, 0.18 * r, 1.2 * r, h - 0.7, Black, 0.02);
            return;
        }
        Drum(0, 0, r * 0.62, h * 0.5, dark);
        var c = At(0, 0);
        o.Add(new CircleNode(c.X, c.Y, r * 0.86).Fill(light).Profile(Relief.Dome(c.X, c.Y, r * 0.86, r * 0.86, z + h, r)));
        o.Add(new PathNode(PathData.Poly(Oval(f * 0.42 * r, 0, r * 0.5, r))).Fill(light).Plateau(z + h - 0.1).Bevel(0.12, 0.15));
        o.Add(new PathNode(PathData.Poly(Oval(f * 0.5 * r, 0, r * 0.36, r * 0.82))).Fill(kit.Mouth).Plateau(z + h - 0.35));
        o.Add(new PathNode(PathData.Poly(Oval(f * 0.4 * r, 0, r * 0.24, r * 0.6))).Fill(Black).Plateau(z + h - 0.7));
    }

    IEnumerable<Pt> Oval(double u, double v, double a, double b) =>
        Enumerable.Range(0, 20).Select(i => At(u + a * Math.Cos(i * Math.PI / 10), v + b * Math.Sin(i * Math.PI / 10)));

    void Skylight(double L, double W, double h, bool steel = false)
    {
        string frame = steel ? light : Timber;
        Box(0, 0, L, W, 0.45, paint, 0.06);
        double w = W / 2 - 0.12, l = L - 0.24;
        foreach (int s in new[] { -1, 1 })
        {
            Slope([(-l / 2, 0), (l / 2, 0), (l / 2, s * w), (-l / 2, s * w)], 0, h, s * w, 0.5, frame);
            int n = Math.Max(2, (int)Math.Round(l / 0.75));
            double p = l / n;
            for (int i = 0; i < n; i++)
                Slope([(-l / 2 + i * p + 0.09, s * 0.14), (-l / 2 + (i + 1) * p - 0.09, s * 0.14), (-l / 2 + (i + 1) * p - 0.09, s * (w - 0.12)), (-l / 2 + i * p + 0.09, s * (w - 0.12))],
                    0, h, s * w, 0.5, Glass, "glass");
        }
        Bar(-l / 2, 0, l / 2, 0, 0.07, h + 0.05, frame);
    }

    void House(double L, double W, double h, int kind)
    {
        double c = 0.28 * W;
        PathData Plan(double by) => kit.House switch
        {
            "round" => PathData.Poly(Geometry.RrectPolygon(-L / 2 + by, -W / 2 + by, L / 2 - by, W / 2 - by, 0.42 * W, 0.42 * W).Select(p => At(p.X, p.Y))),
            "octagon" => Poly([(-L / 2 + c, -W / 2 + by), (L / 2 - c, -W / 2 + by), (L / 2 - by, -W / 2 + c), (L / 2 - by, W / 2 - c), (L / 2 - c, W / 2 - by), (-L / 2 + c, W / 2 - by),
                (-L / 2 + by, W / 2 - c), (-L / 2 + by, -W / 2 + c)]),
            _ => Poly(Rect(0, 0, L - 2 * by, W - 2 * by)),
        };
        if (kit.House == "vault")   // a cambered roof, ribbed
        {
            Box(0, 0, L, W, h - 0.35, paint, 0.1);
            foreach (int s in new[] { -1, 1 })
            {
                Slope([(-L / 2 + 0.1, 0), (L / 2 - 0.1, 0), (L / 2 - 0.1, s * 0.25 * W), (-L / 2 + 0.1, s * 0.25 * W)], 0, h, s * 0.25 * W, h - 0.08, P.RoofDeck(1));
                Slope([(-L / 2 + 0.1, s * 0.25 * W), (L / 2 - 0.1, s * 0.25 * W), (L / 2 - 0.1, s * (W / 2 - 0.1)), (-L / 2 + 0.1, s * (W / 2 - 0.1))], s * 0.25 * W, h - 0.08, s * W / 2, h - 0.34, P.RoofDeck(1));
            }
            for (double u = -L / 2 + 0.9; u < L / 2 - 0.4; u += 1.0)
                Flat(u, 0, 0.07, W - 0.2, dark, 0.6);
        }
        else
        {
            o.Add(new PathNode(Plan(0)).Fill(P.RoofDeck(1)).Plateau(z + h).Bevel(0.1, 0.1).Finish(Finish.Roof));
            P.Rail(o, Plan(0.1), 1.8);
        }
        double top = z;
        z += h;
        bool steel = kind >= 3;
        kind %= 3;
        if (kind == 0)   // the galley: its funnel and a skylight
        {
            Drum(-0.32 * L, 0.2 * W, 0.34, 2.2, dark);
            Drum(-0.32 * L, 0.2 * W, 0.22, 2.0, Black);
            Skylight(0.42 * L, 0.5 * W, 0.7, steel);
        }
        else if (kind == 1)   // fan room
        {
            Box(-0.18 * L, 0, 0.42 * L, 0.6 * W, 0.7, paint);
            for (double u = -0.34 * L; u < 0.0; u += 0.36)
                Flat(u, 0, 0.16, 0.5 * W, Black);
            Drum(0.3 * L, 0.18 * W, 0.42, 0.9, light, 0.2);
            Drum(0.3 * L, -0.22 * W, 0.3, 0.7, light, 0.15);
        }
        else   // stores: a hatch, lockers along an edge
        {
            Box(0.22 * L, 0, 1.3, 1.1, 0.35, light);
            Box(-0.2 * L, -0.28 * W, 0.4 * L, 0.5, 0.7, paint);
            Drum(-0.3 * L, 0.24 * W, 0.28, 0.6, light, 0.15);
        }
        z = top;
    }

    /// <summary>Cargo on deck, lashed down: baulks of timber, crates, or a load under its tarpaulin.</summary>
    void Cargo(double L, double W, double h, int kind)
    {
        if (kind == 0)
        {
            int n = Math.Max(3, (int)(W / 0.42));
            for (int i = 0; i < n; i++)
            {
                double v = (i - (n - 1) / 2.0) * W / n, k = 0.88 + 0.07 * ((i * 7) % 5), off = 0.25 * ((i * 3) % 4 - 1.5);
                Box(off, v, L - 0.8, W / n - 0.05, h - 0.12 * ((i * 5) % 3), Painter.Shade("#9a7d50", k), 0.05);
            }
        }
        else if (kind == 1)
        {
            int n = Math.Max(2, (int)(L / 2.1));
            for (int i = 0; i < n; i++)
            {
                double u = (i - (n - 1) / 2.0) * L / n, k = 0.84 + 0.09 * ((i * 3) % 4), l = L / n * (0.72 + 0.06 * ((i * 5) % 4)), t = h * (0.7 + 0.1 * ((i * 7) % 4)), w = W * (0.75 + 0.08 * ((i * 2) % 4));
                Box(u, 0, l, w, t, Painter.Shade("#8e7a56", k), 0.05);
                foreach (int s in new[] { -1, 1 })
                    Flat(u, s * w * 0.3, l, 0.1, Painter.Shade("#8e7a56", 0.62));
            }
        }
        else
        {
            o.Add(new PathNode(PathData.Poly(Geometry.RrectPolygon(-L / 2, -W / 2, L / 2, W / 2, 0.3, 0.3).Select(p => At(p.X, p.Y)))).Fill(Canvas).Mat("awning").Plateau(z + h).Bevel(0.45, 0.6));
            Flat(0, 0, L - 1.2, 0.08, Painter.Shade(Canvas, 0.8));
        }
        for (double u = -L / 2 + 0.7; u < L / 2 - 0.3; u += 1.5)   // the lashings over it
            o.Add(new LineNode(At(u, -W / 2 - 0.25).X, At(u, -W / 2 - 0.25).Y, At(u, W / 2 + 0.25).X, At(u, W / 2 + 0.25).Y).Stroke(Rope, 0.07));
    }

    /// <summary>An air intake: louvres, a wire mesh over its mouth, or a row of domed heads on a trunk.</summary>
    void Intake(double L, double W, double h)
    {
        if (kit.Intake == "pods")
        {
            Box(0, 0, L, 0.62 * W, h * 0.6, paint, 0.12);
            int n = Math.Max(2, (int)(L / (0.95 * W)));
            for (int i = 0; i < n; i++)
            {
                double u = (i - (n - 1) / 2.0) * L / n, r = Math.Min(0.46 * W, 0.44 * L / n);
                Drum(u, 0, r, h * 0.85, paint, 0.08);
                Dome(u, 0, r * 0.85, h, 0.3, light);
            }
            return;
        }
        Box(0, 0, L, W, h, paint, 0.14);
        if (kit.Intake == "mesh")
        {
            Box(0, 0, L - 0.4, W - 0.4, h - 0.3, Black, 0.02);
            for (double u = -L / 2 + 0.2; u < L / 2 - 0.1; u += 0.5)
                Box(u, 0, 0.09, W - 0.4, h - 0.05, iron, 0.02);
            for (double v = -W / 2 + 0.55; v < W / 2 - 0.3; v += 0.5)
                Box(0, v, L - 0.4, 0.09, h - 0.05, iron, 0.02);
            return;
        }
        Box(0, 0, L - 0.5, W - 0.5, h - 0.2, dark, 0.03);
        for (double u = -L / 2 + 0.45; u < L / 2 - 0.35; u += 0.42)
            Box(u, 0, 0.2, W - 0.5, h - 0.02, paint, 0.05);
    }

    void Raft(double L, double W, int stack)
    {
        string col = kit.RaftColour;
        switch (kit.Raft)
        {
            case "basket":   // a float net heaped in its basket
                Box(0, 0, L, W, 0.9, paint, 0.05);
                Box(0, 0, L - 0.24, W - 0.24, 0.75, dark, 0.02);
                for (int i = 0; i < (int)(L * W * 1.6); i++)
                {
                    double t = i * 2.399, q = Math.Sqrt((i + 0.5) / (int)(L * W * 1.6));
                    Dome(q * Math.Cos(t) * (L / 2 - 0.4), q * Math.Sin(t) * (W / 2 - 0.35), 0.24, 1.0, 0.2, i % 3 == 0 ? Painter.Shade(col, 0.8) : col);
                }
                break;
            case "bundle":   // spars and bamboo lashed together
                for (int layer = 0; layer < 2; layer++)
                    for (double v = -W / 2 + 0.2 + 0.12 * layer; v < W / 2 - 0.1; v += 0.26)
                        Bar(-L / 2 + 0.15 + 0.2 * layer, v, L / 2 - 0.15 - 0.1 * layer, v, 0.12, 0.4 + 0.2 * layer, layer == 0 ? Painter.Shade(col, 0.75) : col);
                foreach (double u in new[] { -0.3, 0, 0.3 })
                    Flat(u * L, 0, 0.13, W - 0.3, Rope);
                break;
            case "float":   // copper tanks in a square frame round a slatted floor
                for (int i = 0; i < stack; i++)
                {
                    double top = 0.45 + 0.4 * i, t = 0.2 * W, sh = 0.1 * i;
                    foreach (int s in new[] { -1, 1 })
                    {
                        Box(sh, s * (W - t) / 2 + sh, L, t, top, col, 0.1);
                        Box(s * (L - t) / 2 + sh, sh, t, W - 2 * t, top, col, 0.1);
                    }
                    for (double u = -L / 2 + t + 0.15; u < L / 2 - t; u += 0.3)
                        Box(u + sh, sh, 0.17, W - 2 * t, top - 0.25, Timber, 0.02);
                    foreach (double u in new[] { -0.25, 0.25 })
                        foreach (int s in new[] { -1, 1 })
                            Flat(u * L + sh, s * (W - t) / 2 + sh, 0.08, t, dark);
                }
                break;
            default: Carley(L, W, stack); break;
        }
    }

    void Carley(double L, double W, int stack)
    {
        double r = W * 0.17, z0 = z;
        for (int i = 0; i < stack; i++)
        {
            double sh = i * 0.14, top = 0.55 + 0.45 * i;
            PathData Ring(double by) => PathData.Poly(Geometry.RrectPolygon(-L / 2 + by, -W / 2 + by, L / 2 - by, W / 2 - by, W / 2 - by, W / 2 - by).Select(p => At(p.X + sh, p.Y + sh)));
            o.Add(new PathNode(Ring(0)).Fill(kit.RaftColour).Mat("float").Plateau(z + top).Bevel(r, r * 0.9));
            o.Add(new PathNode(Ring(2 * r)).Fill(TimberDark).Plateau(z + top - 0.35));
            for (double u = -L / 2 + 2.6 * r; u < L / 2 - 2.2 * r; u += 0.34)
                o.Add(new LineNode(At(u + sh, -W / 2 + 2 * r + sh).X, At(u + sh, -W / 2 + 2 * r + sh).Y, At(u + sh, W / 2 - 2 * r + sh).X, At(u + sh, W / 2 - 2 * r + sh).Y).Stroke(Timber, 0.14));
            foreach (double u in new[] { -0.28, 0.0, 0.28 })   // the lashings round its ring
                foreach (int s in new[] { -1, 1 })
                    Flat(u * L + sh, s * (W / 2 - r) + sh, 0.09, 2 * r, dark);
        }
        z = z0;
    }

    /// <summary>A pair of radial davits: posts inboard, arms bent over the boat, the falls' blocks at their heads.</summary>
    void Davits(double L, double W, int side)
    {
        foreach (int e in new[] { -1, 1 })
        {
            double u = e * 0.36 * L, v = -side * (W / 2 + 0.3);
            Drum(u + e * 0.5, v, 0.17, 0.5, dark);
            Bar(u + e * 0.5, v, u + e * 0.3, v + side * 0.5 * W, 0.085, 3.0, paint, hangs: true);
            Bar(u + e * 0.3, v + side * 0.5 * W, u, side * 0.1 * W, 0.075, 3.0, paint, hangs: true);
            var c = At(u, side * 0.1 * W);
            o.Add(new CircleNode(c.X, c.Y, 0.15).Fill(dark).Plateau(z + 2.7).Hang());
        }
    }

    /// <summary>The main derrick lowered over the boats, its heel at the mast's foot and its head in a crutch.</summary>
    void Derrick(double L, double h)
    {
        var col = P.C("mast");
        var (a, b) = (At(0.8, 0), At(L, 0));
        double nx = -sin, ny = cos;
        o.Add(new PathNode(PathData.Poly([new(a.X - nx * 0.18, a.Y - ny * 0.18), new((a.X + b.X) / 2 - nx * 0.27, (a.Y + b.Y) / 2 - ny * 0.27), new(b.X - nx * 0.12, b.Y - ny * 0.12),
            new(b.X + nx * 0.12, b.Y + ny * 0.12), new((a.X + b.X) / 2 + nx * 0.27, (a.Y + b.Y) / 2 + ny * 0.27), new(a.X + nx * 0.18, a.Y + ny * 0.18)]))
            .Fill(col).Profile(Relief.Cylinder(a.X, a.Y, b.X, b.Y, 0.27, z + h)).Hang());
        Drum(0.8, 0, 0.4, 2.2, dark);
        o.Add(new CircleNode(b.X, b.Y, 0.26).Fill(dark).Plateau(z + h).Hang());
        foreach (int s in new[] { -1, 1 })   // its topping lift, wires to the mast
            o.Add(new LineNode(At(0.4, s * 0.3).X, At(0.4, s * 0.3).Y, At(L - 0.3, s * 0.05).X, At(L - 0.3, s * 0.05).Y).Stroke(Black, 0.05).StrokeOp(0.7));
        Box(L - 0.6, 0, 0.3, 1.0, 1.2, dark);
    }

    /// <summary>A boat crane: its turntable and a lattice jib over the boats.</summary>
    void Crane(double deg, double L, double h)
    {
        Drum(0, 0, 0.85, 1.0, paint, 0.15);
        Drum(0, 0, 0.6, 2.4, light, 0.1);
        double a = deg * Math.PI / 180;
        (cos, sin) = (Math.Cos(a), Math.Sin(a));
        string col = paint;
        foreach (int s in new[] { -1, 1 })
            Bar(-0.9, s * 0.45, L, s * 0.14, 0.09, h, col, hangs: true);
        int n = (int)(L / 0.95);
        for (int i = 0; i < n; i++)
        {
            double u0 = -0.6 + (L + 0.4) * i / n, u1 = -0.6 + (L + 0.4) * (i + 1) / n, s = i % 2 == 0 ? 1 : -1;
            double w0 = 0.45 - 0.31 * i / n, w1 = 0.45 - 0.31 * (i + 1.0) / n;
            var (p, q) = (At(u0, s * w0), At(u1, -s * w1));
            o.Add(new LineNode(p.X, p.Y, q.X, q.Y).Stroke(col, 0.11));   // painted: too thin to throw a shadow of its own
        }
        Box(-1.0, 0, 0.7, 1.1, 2.3, dark);
        var c = At(L, 0);
        o.Add(new CircleNode(c.X, c.Y, 0.2).Fill(dark).Plateau(z + h).Hang());
    }

    // ------------------------------------------------------------------ boats

    /// <summary>A boat's half breadth at t along her (-1 the stern, 1 the stem), as a share of her beam's half: a sharp
    /// bow, and a transom's width aft, or a second bow.</summary>
    static double Form(double t, double transom) => t > 0
        ? Math.Pow(Math.Max(0, 1 - Math.Pow(t, 2.3)), 0.85)
        : transom <= 0 ? Math.Pow(Math.Max(0, 1 - Math.Pow(-t, 2.3)), 0.85) : 1 - (1 - transom) * Math.Pow(-t, 2.6);

    PathData Hull(double L, double W, double transom, double by = 0, double t0 = -1, double t1 = 1)
    {
        const int n = 26;
        double l = L / 2 - by, w = W / 2 - by;
        var top = Enumerable.Range(0, n + 1).Select(i => t0 + (t1 - t0) * i / n).Select(t => (U: t * l, V: w * Form(t, transom))).ToList();
        return Poly([.. top.Select(p => (p.U, -p.V)), .. Enumerable.Reverse(top)]);
    }

    void Boat(GearPlan.Item it)
    {
        double L = it.L, W = it.W, c = it.N;   // c: how high the chocks hold her keel
        bool covered = it.M > 0;
        double transom = it.Kind switch { "whaler" or "lifeboat" => 0, "gig" => 0.35, "dinghy" => 0.7, "launch" => 0.72, "motor_boat" => 0.78, "barge" => 0.72, "motor_launch" => 0.7, "whaleboat" => 0, _ => 0.6 };
        double side = c + GearPlan.Depth(it.Kind);
        string hull = P.C("boat"), inside = Timber;
        foreach (double u in it.H > 0 ? [] : new[] { -0.27, 0.27 })   // chocks
            Box(u * L, 0, 0.28, W + 0.3, c + 0.25, TimberDark, 0.03);
        o.Add(new PathNode(Hull(L, W, transom)).Fill(hull).Plateau(z + side).Bevel(0.16, 0.35));
        if (covered && it.Kind is not ("picket" or "motor_launch" or "motor_boat" or "barge"))   // canvas laced over a ridge spar
        {
            var a = At(0, 0);
            foreach (int s in new[] { -1, 1 })
            {
                const int n = 20;
                double l = L / 2 - 0.12, w = W / 2 - 0.06;
                var edge = Enumerable.Range(0, n + 1).Select(i => -1 + 2.0 * i / n).Select(t => (t * l, s * w * Form(t, transom)));
                Slope([(-l, 0), .. edge, (l, 0)], 0, side + 0.5, s * w, side + 0.02, Canvas, "awning");
            }
            for (double u = -0.4 * L; u < 0.45 * L; u += 0.9)
                o.Add(new LineNode(At(u, -W * 0.46 * Form(2 * u / L, transom)).X, At(u, -W * 0.46 * Form(2 * u / L, transom)).Y, At(u, W * 0.46 * Form(2 * u / L, transom)).X, At(u, W * 0.46 * Form(2 * u / L, transom)).Y)
                    .Stroke(Painter.Shade(Canvas, 0.78), 0.06));
            return;
        }
        if (it.Kind is "picket" or "motor_launch" or "motor_boat" or "barge")
        {
            Decked(it.Kind, L, W, transom, side);
            return;
        }
        // open: the gunwale, the stern sheets, thwarts over the bottom boards, oars and mast stowed on them
        o.Add(new PathNode(Hull(L, W, transom, 0.1)).Fill(Timber).Plateau(z + side));
        o.Add(new PathNode(Hull(L, W, transom, 0.2)).Fill(TimberDark).Plateau(z + side - 0.55));
        Flat(0, 0, L * 0.8, 0.36, Painter.Shade(Timber, 0.85));
        double pitch = it.Kind == "launch" ? 1.15 : 0.95;
        for (double u = -0.3 * L; u < 0.36 * L; u += pitch)
        {
            double w = (W - 0.4) * Form(2 * (u + 0.1) / L, transom);
            Box(u, 0, 0.24, w, side - 0.2, inside, 0.02);
        }
        var stern = Hull(L, W, transom, 0.24, -1, -0.68);
        o.Add(new PathNode(stern).Fill(Painter.Shade(Timber, 1.08)).Plateau(z + side - 0.22));
        o.Add(new PathNode(Hull(L, W, transom, 0.24, 0.78, 1)).Fill(Timber).Plateau(z + side - 0.18));
        if (it.Kind != "dinghy")
            foreach (double v in new[] { -0.2, -0.08, 0.1, 0.2 })
                Bar(-0.27 * L, v * W, 0.3 * L, v * W * 0.8, 0.045, side - 0.08, Painter.Shade(Timber, 1.18));
    }

    void Decked(string kind, double L, double W, double transom, double side)
    {
        string cabin = light;
        o.Add(new PathNode(Hull(L, W, transom, 0.12)).Fill(kind is "picket" or "barge" ? Painter.Shade(Timber, 0.95) : P.C("boat")).Plateau(z + side));
        if (kind == "picket")   // a steam picket boat: gun forward, the wheel, boiler and funnel, the cabin's canopy aft
        {
            Drum(0.33 * L, 0, 0.32, side + 0.12, dark);
            Bar(0.33 * L, 0, 0.43 * L, 0, 0.05, side + 0.75, iron);
            Box(0.1 * L, 0, 0.26 * L, W * 0.6, side + 0.65, cabin, 0.14);
            Drum(0.13 * L, 0, 0.36, side + 1.9, P.C("funnel"), 0.05);
            Drum(0.13 * L, 0, 0.26, side + 1.6, Black);
            Drum(0.02 * L, 0.2 * W, 0.16, side + 1.0, P.Or("brass", "#a88c4e"));
            o.Add(new PathNode(Poly(Rect(-0.12 * L, 0, 0.13 * L, W * 0.62))).Fill(TimberDark).Plateau(z + side - 0.5));
            Box(-0.3 * L, 0, 0.2 * L, W * 0.64, side + 0.75, Canvas, 0.25);
            o.Add(new PathNode(Hull(L, W, transom, 0.4, -0.98, -0.82)).Fill(TimberDark).Plateau(z + side - 0.35));
        }
        else if (kind == "motor_launch")   // an open well amidships, a cabin at each end
        {
            o.Add(new PathNode(Poly(Rect(-0.03 * L, 0, 0.3 * L, W * 0.74))).Fill(TimberDark).Plateau(z + side - 0.6));
            for (double u = -0.14 * L; u < 0.12 * L; u += 0.8)
                Box(u, 0, 0.26, W * 0.74, side - 0.2, Timber, 0.02);
            Box(0.24 * L, 0, 0.2 * L, W * 0.62, side + 0.8, cabin, 0.2);
            Flat(0.35 * L, 0, 0.1, W * 0.5, Glass);
            Box(-0.3 * L, 0, 0.22 * L, W * 0.68, side + 0.8, cabin, 0.2);
        }
        else if (kind == "barge")   // the admiral's: varnished decks, a long cabin with windows, brass
        {
            Box(-0.06 * L, 0, 0.42 * L, W * 0.62, side + 0.75, cabin, 0.22);
            foreach (int s in new[] { -1, 1 })
                for (double u = -0.24 * L; u < 0.14 * L; u += 0.9)
                    Flat(u, s * 0.27 * W, 0.6, 0.1, Glass);
            Drum(0.18 * L, 0, 0.13, side + 0.6, P.Or("brass", "#a88c4e"));
            o.Add(new PathNode(Hull(L, W, transom, 0.45, -0.9, -0.62)).Fill(TimberDark).Plateau(z + side - 0.45));
            Flat(0.33 * L, 0, 0.26 * L, 0.06, TimberDark, 0.7);
            Drum(0.42 * L, 0, 0.14, side + 0.12, P.Or("brass", "#a88c4e"));
        }
        else   // a fast motor boat: long foredeck, a windscreen, the cuddy, the cockpit
        {
            Box(0.03 * L, 0, 0.24 * L, W * 0.66, side + 0.75, cabin, 0.2);
            o.Add(new PathNode(Poly([(0.15 * L, -0.3 * W), (0.19 * L, -0.16 * W), (0.19 * L, 0.16 * W), (0.15 * L, 0.3 * W)])).Fill(Glass).Mat("glass").Plateau(z + side + 0.5));
            o.Add(new PathNode(Poly(Rect(-0.26 * L, 0, 0.28 * L, W * 0.68))).Fill(TimberDark).Plateau(z + side - 0.5));
            foreach (int s in new[] { -1, 1 })
                Box(-0.26 * L, s * 0.26 * W, 0.26 * L, 0.36, side - 0.1, Timber, 0.02);
            Drum(0.36 * L, 0, 0.2, side + 0.1, iron);
        }
    }
}
