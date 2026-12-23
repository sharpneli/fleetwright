namespace Fleetwright.Shipgen.Render;

/// <summary>Turret sprites (shipgen.build_turret): one per turret type, pivot at the image centre, barrels along +x.</summary>
public static class TurretArt
{
    /// <summary>Half the canvas in metres. With a scale, snapped so the canvas is a multiple of align px (even at
    /// least) and the pivot lands exactly at the image centre.</summary>
    public static double Extent(TurretType t, double? scale = null, int align = 2)
    {
        double half = Math.Max(t.R * 1.3, Geometry.TurretReach(t)) + 1.0;
        if (scale is double s && s != 0)
        {
            double a = align / 2.0;
            half = Math.Ceiling(half * s / a) * a / s;
        }
        return half;
    }

    /// <summary>A turret sprite. An armoured gun house takes the navy's shape (<see cref="TurretShape"/>), the rest the outlines of
    /// Geometry.TurretShapesOf, the hitboxes' own. roomM: how far from the pivot an armoured one may reach (TurretShape.RoomM).
    /// The parts stand in the relief over the turret's base: the roof a plateau at Geometry.TurretHeight, its plates slopes down
    /// to the outline, barrels and tubes cylinders on their axis, cupolas domes, hoods and boxes plateaus a little over the roof;
    /// paint on the roof (turret_bands) carries none. The light is the lighting's.</summary>
    public static Scene Build(TurretType t, Palette palette, double scale, int align = 2, string look = "plain",
        Shapes? shapes = null, double roomM = double.PositiveInfinity)
    {
        var P = new Painter(palette, scale, shapes) { Ink = false };
        double r = t.R;
        long n = t.Barrels;
        double bl = t.BarrelLen, bw = t.BarrelW, sp = t.Spacing, rad = bw / 2;
        double half = Extent(t, scale, align);
        var scene = new Scene(-half, -half, 2 * half, 2 * half, scale) { HeightStepM = HeightMap.TurretStepM };
        var s = scene.Root.Items;
        string col = P.C("turret"), gun = P.Gun(P.Shapes.BlackGuns == true);
        var G = Geometry.TurretShapesOf(t);
        double th = Geometry.TurretHeight(t);
        const string Canvas = "#33342f";
        string Shade(string c, double k) => Painter.Shade(c, k);
        double Gy(int i) => (i - (n - 1) / 2.0) * sp;

        // a round bar along x from x0 to x1, its radius running from ra to rb, its axis at z
        void Bar(double x0, double x1, double y, double ra, double rb, double z, string c, string? mat = null)
        {
            var node = new PathNode(Painter.Poly([new(x0, y - ra), new(x1, y - rb), new(x1, y + rb), new(x0, y + ra)])).Fill(c)
                .Profile(Relief.Cylinder(x0, y, x1, y, Math.Max(ra, rb), z + Math.Max(ra, rb))).Hang();   // clear of the deck: light under it
            s.Add(mat == null ? node : node.Mat(mat));
        }
        // a barrel from x0 to its muzzle, in its navy's steps; the bore's dark end
        void Barrel(double x0, double x1, double y, double z, TurretShape.Gun kind)
        {
            (double A, double B, double Ra, double Rb)[] steps = kind switch
            {
                TurretShape.Gun.Wire => [(0, .45, 1.32, 1.16), (.43, 1, 1.05, .78), (.955, 1, .96, .98)],
                TurretShape.Gun.Step => [(0, .30, 1.30, 1.28), (.29, .56, 1.12, 1.10), (.55, .80, .95, .93), (.79, 1, .80, .76)],
                TurretShape.Gun.Slim => [(0, .25, 1.35, 1.10), (.24, 1, 1.0, .66), (.965, 1, .80, .86)],
                TurretShape.Gun.Short => [(0, .5, 1.35, 1.25), (.49, 1, 1.12, .92), (.93, 1, 1.06, 1.06)],
                _ => [(0, .42, 1.22, 1.08), (.40, 1, .95, .72), (.96, 1, .86, .88)],
            };
            double l = x1 - x0;
            foreach (var (a, b, ra, rb) in steps)
                Bar(x0 + l * a, x0 + l * b, y, rad * ra, rad * rb, z, gun);
            s.Add(new RectNode(x1 - Math.Min(0.1, 0.3 * bw), y - rad * 0.55, Math.Min(0.1, 0.3 * bw), rad * 1.1).Fill("#0a0b0c").Mat("funnel_cap"));
        }
        // a box about (x, y), l by w, its top at z
        void Box(double x, double y, double l, double w, double z, string c, double bevel = 0.1) =>
            s.Add(new RectNode(x - l / 2, y - w / 2, l, w, Math.Min(0.06, w / 4)).Fill(c).Plateau(z).Bevel(Math.Min(bevel, 0.4 * Math.Min(l, w)), Math.Min(bevel, 0.4 * Math.Min(l, w))));
        void Glass(double x, double y, double l, double w, double z) =>
            s.Add(new RectNode(x - l / 2, y - w / 2, l, w).Fill("#0b1013").Mat("glass").Plateau(z));

        string shape = t.Shape;
        if (shape == "bb")
        {
            var house = new TurretShape(look, t, roomM);
            var of = house.Of;
            double k = Math.Min(1, r / 5.2), axis = 0.52 * th, muzzle = Geometry.BarrelTip(t), wide = house.HalfWide;
            for (int i = 0; i < n; i++)
                Barrel(house.FaceAt(Gy(i)) - 0.4 * r, muzzle, Gy(i), axis, of.Barrel);
            Finder(house);
            // the roof, then the plates that fall from it to the outline
            s.Add(new PathNode(Painter.Poly(house.Outline)).Fill(col).Plateau(th));
            foreach (var (part, plane) in house.Plates())
                s.Add(new PathNode(Painter.Poly(part)).Fill(col).Profile(plane));
            // where each gun comes out of its plate: a canvas bag, or the bare port's swell
            for (int i = 0; i < n; i++)
            {
                double y = Gy(i), face = house.FaceAt(y), fat = rad * (of.Bag?.Width ?? 1.75), x = face - 0.02;
                while (x > face - 0.4 * r && house.HeightAt(x, y) < axis + 0.7 * fat)
                    x -= 0.05;
                Bar(x, Math.Max(face, x) + (of.Bag == null ? 0.05 : 0.14) * r, y, fat, rad * (of.Bag == null ? 1.6 : 1.3), axis, of.Bag?.Colour ?? Shade(col, 0.9), of.Bag == null ? null : "awning");
            }
            Roof(house, k, wide);
            var bands = P.Shapes.TurretBands ?? [];
            for (int i = 0; i < bands.Count; i++)   // recognition bands across the roof
            {
                double bx = (-0.1 - 0.26 * i) * r;
                var g = new Group { Clip = [new PathNode(Painter.Poly(house.Outline))] };
                g.Items.Add(new RectNode(bx - 0.1 * r, -1.3 * r, 0.2 * r, 2.6 * r).Fill(palette.Or(bands[i], bands[i])).FillOp(0.92));
                s.Add(g);
            }
        }
        else if (shape == "dp")   // a dual-purpose gun house: thin sloped plating, sights and a hatch on its roof
        {
            for (int i = 0; i < n; i++)
            {
                Barrel(0.45 * r, Geometry.BarrelTip(t), Gy(i), 0.6 * th, TurretShape.Gun.Slim);
                Bar(0.6 * r, 0.95 * r, Gy(i), bw, 0.75 * bw, 0.6 * th, Canvas, "awning");
            }
            foreach (var part in G.Parts)
                s.Add(new PathNode(Painter.Poly(part)).Fill(col).Plateau(0.8 * th).Bevel(0.1, 0.1));
            s.Add(new PathNode(Painter.Poly(G.Body)).Fill(col).Plateau(th).Bevel(0.16 * r, 0.2 * r));
            Seam(-0.7 * r, 0, 0.45 * r, 0);
            Box(-0.4 * r, 0.3 * r, 0.26 * r, 0.24 * r, th + 0.25, Shade(col, 0.93));
            Box(0.05 * r, -0.35 * r, 0.24 * r, 0.22 * r, th + 0.3, Shade(col, 0.93));
            Glass(0.17 * r + 0.03, -0.35 * r, 0.08, 0.14 * r, th + 0.25);
        }
        else if (shape == "open")   // a gun on its platform behind a shield open at the back
        {
            s.Add(new CircleNode(0, 0, r).Fill(P.C("tub")).Plateau(0.15).Bevel(0.08, 0.08));
            s.Add(new CircleNode(0, 0, 0.42 * r).Fill(Shade(P.C("tub"), 0.85)).Plateau(0.3 * th).Bevel(0.1, 0.1));
            for (int i = 0; i < n; i++)
            {
                Box(-0.28 * r, Gy(i), 0.62 * r, Math.Max(0.26 * r, 1.9 * bw), 0.62 * th, gun);   // the breech and its cradle
                Barrel(-0.05 * r, Geometry.BarrelTip(t), Gy(i), 0.62 * th, TurretShape.Gun.Plain);
            }
            foreach (int side in new[] { -1, 1 })   // the layers' seats and sights either side
                Box(-0.18 * r, side * ((n - 1) / 2.0 * sp + 0.36 * r), 0.24 * r, 0.16 * r, 0.7 * th, Shade(col, 0.85));
            List<Pt> outer = [], inner = [];
            for (int i = 0; i <= 16; i++)
            {
                double a = -1.2 + 2.4 * i / 16;
                outer.Add(new((0.02 + 0.62 * Math.Cos(a)) * r, 0.80 * r * Math.Sin(a)));
                inner.Insert(0, new((0.02 + 0.62 * Math.Cos(a)) * r - 0.09 * r, 0.73 * r * Math.Sin(a)));
            }
            s.Add(new PathNode(Painter.Poly([.. outer, .. inner])).Fill(col).Plateau(th).Bevel(0.03 * r, 0.03 * r));
            // its sloped top, from the edge in toward the gun
            s.Add(new PathNode(Painter.Poly([new(0.12 * r, -0.58 * r), new(0.52 * r, -0.44 * r), new(0.52 * r, 0.44 * r), new(0.12 * r, 0.58 * r)])).Fill(col)
                .Profile(Relief.Slope(0.12 * r, 0, th, -0.35, 0)));
        }
        else if (shape == "casemate")   // the port shield on the hull side and the barrels run out through it
        {
            double rc = Geometry.CasemateShieldR(r, n, sp, bw);
            for (int i = 0; i < n; i++)
                Barrel(0, Geometry.BarrelTip(t), Gy(i), 0.5 * th, TurretShape.Gun.Plain);
            s.Add(new CircleNode(0, 0, rc).Fill(P.C("hull")).Profile(Relief.Dome(0, 0, rc, rc, th, 0.4 * th)));   // the curved shield
            s.Add(new RectNode(0.2 * rc, -(n - 1) / 2.0 * sp - bw * 0.8, 0.8 * rc, (n - 1) * sp + bw * 1.6).Fill(Shade(P.C("hull"), 0.45)));
            for (int i = 0; i < n; i++)   // the barrels' roots in the gun port
                Bar(0.2 * rc, rc, Gy(i), 1.22 * rad, 1.2 * rad, 0.55 * th, gun);
        }
        else if (shape == "torp")   // trainable tubes on their turntable: hoops, a training seat, the open muzzles
        {
            s.Add(new CircleNode(0, 0, r).Fill(P.C("tub")).Plateau(0.2 * th).Bevel(0.08, 0.08));
            foreach (var tube in G.Barrels.Select((_, i) => i))
                Tube(tube, 0.55 * th);
            var (bar, cab) = (G.Parts[0], G.Parts[1]);
            s.Add(new PathNode(Painter.Poly(bar)).Fill(Shade(col, 0.9)).Plateau(0.6 * th).Bevel(0.08, 0.08));
            s.Add(new PathNode(Painter.Poly(cab)).Fill(col).Plateau(th).Bevel(0.12, 0.12));
        }
        else if (shape == "tube")
        {
            s.Add(new PathNode(Painter.Poly(G.Body)).Fill(Shade(col, 0.8)).Plateau(bw / 2));
            for (int i = 0; i < G.Barrels.Count; i++)
                Tube(i, rad);
        }
        else
            throw new ArgumentException($"unknown turret shape {shape}");
        return scene;

        void Tube(int i, double z)
        {
            double y = Gy(i);
            s.Add(new PathNode(Painter.Poly(G.Barrels[i])).Fill(P.C("tube")).Profile(Relief.Cylinder(0, y, 1, y, rad, z + rad)));
            foreach (double u in new[] { -0.36, -0.12, 0.14, 0.36 })   // the hoops that hold it
                Bar(u * bl - 0.09, u * bl + 0.09, y, rad * 1.1, rad * 1.1, z, Shade(P.C("tube"), 0.85));
            s.Add(new RectNode(bl / 2 - 0.12, y - rad * 0.72, 0.12, rad * 1.44).Fill("#0a0b0c").Mat("funnel_cap"));
        }

        void Seam(double x0, double y0, double x1, double y1, double w = 0.05) =>
            s.Add(new LineNode(x0, y0, x1, y1).Stroke("#12161a", w).StrokeOp(0.45));

        // the long rangefinder across the back: a tube through the house, its hoods at the hitbox bar's ends; a short one keeps
        // inside the roof
        void Finder(TurretShape house)
        {
            double end = (t.RangefinderM ?? 0) / 2 + 0.25;
            if (t.RangefinderM is not > 0 || end < 0.55 * r)
                return;
            double x = -0.57 * r, w = 0.085 * r, z = 0.62 * th;
            s.Add(new RectNode(x - w, -end + 0.3, 2 * w, 2 * end - 0.6).Fill(col).Profile(Relief.Cylinder(x, 0, x, 1, w, z + w)).Hang());
            foreach (int q in new[] { -1, 1 })
            {
                Box(x, q * (end - 0.45), 0.18 * r, 0.9, Math.Min(z + 1.2 * w, 0.95 * th), col, 0.12);
                Glass(x + 0.09 * r + 0.02, q * (end - 0.45), 0.1, 0.5, z + 0.4 * w);
            }
        }

        void Roof(TurretShape house, double k, double wide)
        {
            double b = house.Back;
            // half the flat roof's width at x
            double Across(double x) => Geometry.PolygonYSpan(house.Flat, x)?.Hi ?? 0;
            void Hood(double x, double y, double l = 1.1, double w = 0.85, double h = 0.6)   // a sighting hood, glazed in front
            {
                Box(x, y, l * k, w * k, th + h * k, Shade(col, 0.96), 0.16 * k);
                Glass(x + l / 2 * k, y, 0.12, w * 0.62 * k, th + 0.7 * h * k);
            }
            void Dome(double x, double y, double rx, double ry, double top, double rise) =>
                s.Add(new EllipseNode(x, y, rx, ry).Fill(Shade(col, 0.95)).Profile(Relief.Dome(x, y, rx, ry, th + top, rise)));
            void Cupola(double x, double y, double q = 0.5) => Dome(x, y, q * k, q * k, 0.45 * k, 0.4 * k);
            void Plate(double x, double y, double l, double w, double h) => Box(x, y, l * k, w * k, th + h * k, Shade(col, 0.95), 0.1 * k);

            for (int i = 0; i < house.Of.Seams; i++)   // the roof's plates
            {
                double x = 0.45 * r - (i + 0.5) * (0.45 * r - b * 0.8) / house.Of.Seams, w = Across(x);
                Seam(x, -w, x, w);
            }
            if (house.Of.Seams > 0)
                Seam(house.Flat.Min(p => p.X), 0, 0.42 * r, 0);
            int[] sides = [-1, 1];
            switch (house.Of.Roof)
            {
                case TurretShape.Gear.Front3:
                    foreach (double y in new[] { -0.50 * r, 0, 0.50 * r })
                        Hood(0.38 * r, y);
                    Box(-0.72 * r, 0, 0.26 * r, 0.62 * r, th + 0.32 * k, Shade(col, 0.97), 0.12);
                    foreach (int q in sides)
                        Cupola(-0.22 * r, q * 0.3 * r, 0.36);
                    break;
                case TurretShape.Gear.Roof4:
                    foreach (double x in new[] { 0.45 * r, -0.15 * r })
                        foreach (int q in sides)
                            Plate(x, q * 0.46 * r, 0.9, 0.75, 0.4);
                    Plate(-0.45 * r, 0, 1.3, 1.0, 0.5);
                    foreach (int q in sides)
                        Seam(house.Back * 0.93, q * 0.82 * wide, 0.70 * r, q * 0.82 * wide);
                    break;
                case TurretShape.Gear.Domes:
                    foreach (int q in sides)
                        Cupola(0.20 * r, q * 0.36 * r, 0.62);
                    Cupola(-0.30 * r, 0, 0.45);
                    break;
                case TurretShape.Gear.Side:
                    foreach (int q in sides)
                    {
                        Hood(0.18 * r, q * 0.66 * r, 1.4, 0.7, 0.7);
                        Plate(-0.46 * r, q * 0.34 * r, 0.8, 0.6, 0.25);
                    }
                    Dome(-0.30 * r, 0, 0.5 * k, 0.5 * k, 0.3 * k, 0.25 * k);
                    break;
                case TurretShape.Gear.Bridge:   // the rangefinder's tube lying across the roof
                    {
                        double x = -0.52 * r, w = 0.085 * r, e = 0.74 * wide;
                        s.Add(new RectNode(x - w, -e, 2 * w, 2 * e).Fill(col).Profile(Relief.Cylinder(x, 0, x, 1, w, th + 1.4 * w)));
                        foreach (int q in sides)
                        {
                            Box(x, q * e, 0.24 * r, 0.16 * r, th + 0.17 * r, col);
                            Cupola(0.12 * r, q * 0.50 * r, 0.4);
                        }
                        Hood(0.10 * r, 0, 1.5, 1.1, 0.7);
                        break;
                    }
                case TurretShape.Gear.Wall:   // the wall between the two halves
                    if (n >= 2)
                        Box((house.Front + b) / 2 * 0.6, 0, (house.Front - b) * 0.80, 0.30 * k, th + 0.22 * k, Shade(col, 0.93), 0.06);
                    foreach (int q in sides)
                    {
                        Hood(0.28 * r, q * 0.48 * r, 1.5, 0.8, 0.55);
                        Plate(-0.42 * r, q * 0.32 * r, 0.9, 0.7, 0.3);
                    }
                    break;
                case TurretShape.Gear.Pair:
                    foreach (int q in sides)
                        Dome(0.20 * r, q * 0.42 * r, 0.95 * k, 0.5 * k, 0.5 * k, 0.45 * k);
                    Cupola(-0.40 * r, 0, 0.55);
                    break;
                case TurretShape.Gear.Low:
                    foreach (int q in sides)
                        Dome(0.14 * r, q * 0.50 * r, 0.9 * k, 0.45 * k, 0.42 * k, 0.38 * k);
                    Box(-0.88 * r, 0, 0.34 * r, 1.0 * r, th + 0.18 * k, Shade(col, 0.98));
                    Cupola(-0.35 * r, 0, 0.42);
                    break;
                case TurretShape.Gear.Centre:
                    foreach (int q in sides)
                    {
                        Hood(0.30 * r, q * 0.40 * r, 1.2, 0.9, 0.5);
                        Plate(-0.78 * r, q * 0.38 * r, 0.8, 0.6, 0.25);
                    }
                    s.Add(new CircleNode(-0.35 * r, 0, 0.24 * r).Fill(Shade(col, 0.97)).Plateau(th + 0.5 * k).Bevel(0.12 * k, 0.12 * k));
                    Cupola(-0.35 * r, 0, 0.5);
                    break;
                case TurretShape.Gear.Hump:
                    s.Add(new PathNode(Painter.Poly([new(0.30 * r, -0.18 * r), new(0.42 * r, 0), new(0.30 * r, 0.18 * r), new(-0.62 * r, 0.22 * r),
                        new(-0.92 * r, 0.12 * r), new(-0.92 * r, -0.12 * r), new(-0.62 * r, -0.22 * r)])).Fill(Shade(col, 0.98)).Plateau(th + 0.75 * k).Bevel(0.45 * k, 0.5 * k));
                    foreach (int q in sides)
                        Cupola(0.12 * r, q * 0.52 * r, 0.42);
                    break;
                case TurretShape.Gear.One:
                    Dome(-0.05 * r, 0, 0.95 * k, 0.95 * k, 0.7 * k, 0.6 * k);
                    foreach (int q in sides)
                        Plate(-0.50 * r, q * 0.36 * r, 0.8, 0.6, 0.25);
                    break;
                case TurretShape.Gear.Front2:
                    foreach (int q in sides)
                        Hood(0.30 * r, q * 0.42 * r);
                    Cupola(-0.18 * r, 0, 0.4);
                    Plate(-0.6 * r, 0, 0.9, 0.8, 0.35);
                    break;
                case TurretShape.Gear.Drum:   // a shallow dome of a roof, riveted, with two sighting hoods and a hatch
                    s.Add(new CircleNode(-0.03 * r, 0, 0.80 * r).Fill(col).Profile(Relief.Dome(-0.03 * r, 0, 0.80 * r, 0.80 * r, th + 0.10 * r, 0.10 * r)));
                    foreach (int q in sides)
                    {
                        Dome(0.34 * r, q * 0.44 * r, 0.62 * k, 0.55 * k, 0.95 * k, 0.6 * k);
                        Glass(0.34 * r + 0.55 * k, q * 0.44 * r, 0.1, 0.35 * k, th + 0.6 * k);
                    }
                    s.Add(new CircleNode(-0.38 * r, 0, 0.16 * r).Fill(col).Plateau(th + 0.10 * r + 0.12).Bevel(0.08, 0.08));
                    Rivets(0.86, 20, 0.95 * th);
                    break;
                case TurretShape.Gear.Pear:   // the ring's dark well, then the hood over the guns' breeches
                    {
                        double cx = -0.03 * r, w = Math.Min(0.62 * r, (n - 1) / 2.0 * sp + 0.32 * r);
                        s.Add(new CircleNode(cx, 0, 0.80 * r).Fill(Shade(col, 0.42)).Mat("funnel_cap").Plateau(0.30 * th));
                        string hood = palette.Or("turret_hood", Shade(col, 1.35));
                        List<Pt> pear = [new(0.66 * r, -w * 0.72), new(0.76 * r, 0), new(0.66 * r, w * 0.72), new(0.28 * r, w), new(-0.40 * r, w * 0.62),
                            new(-0.62 * r, 0), new(-0.40 * r, -w * 0.62), new(0.28 * r, -w)];
                        s.Add(new PathNode(Painter.Poly(pear)).Fill(hood).Plateau(1.12 * th).Bevel(0.34 * r, 0.19 * r));
                        for (int i = 0; i < n; i++)
                            Box(0.42 * r, Gy(i), 0.5 * r, Math.Max(0.42 * k, 1.5 * bw), 1.05 * th, Shade(hood, 0.9));
                        s.Add(new CircleNode(-0.18 * r, 0, 0.5 * k).Fill(Shade(hood, 0.85)).Profile(Relief.Dome(-0.18 * r, 0, 0.5 * k, 0.5 * k, 1.12 * th + 0.4 * k, 0.4 * k)));
                        break;
                    }
                case TurretShape.Gear.Cone:   // the mushroom's rings rising to a sighting hood
                    foreach (double q in new[] { 0.70, 0.44 })
                        s.Add(new CircleNode(-0.03 * r, 0, q * r).Fill(col).Plateau(th + (0.75 - q) * 0.42 * r).Bevel(0.24 * r, 0.10 * r));
                    s.Add(new CircleNode(-0.03 * r, 0, 0.20 * r).Fill(col).Plateau(th + 0.34 * r).Bevel(0.12 * k, 0.12 * k));
                    Box(0.12 * r, 0, 0.24 * r, 0.14 * r, th + 0.32 * r, col, 0.05);
                    Glass(0.24 * r, 0, 0.1, 0.10 * r, th + 0.30 * r);
                    Rivets(0.90, 24, 0.62 * th);
                    break;
            }
        }

        void Rivets(double at, int count, double z)
        {
            for (int i = 0; i < count; i++)
            {
                double a = 2 * Math.PI * i / count;
                s.Add(new CircleNode((-0.03 + at * Math.Cos(a)) * r, at * Math.Sin(a) * r, 0.09).Fill(Shade(col, 0.75)).Plateau(z));
            }
        }
    }
}
