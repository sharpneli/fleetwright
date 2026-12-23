using Fleetwright.Shipgen.Render;
using Xunit.Abstractions;

namespace Fleetwright.Shipgen.Tests;

/// <summary>The turrets in a navy's shape keep to their leeway off the hitbox and to the room their mounts have
/// (docs/visuals/sprite-rework.md, "Leeway" and "Turrets"), on every design with every shape.</summary>
public class TurretShapeTests(ITestOutputHelper log)
{
    static bool Inside(Pt p, List<Pt> o) => Geometry.PointInPolygon(p.X, p.Y, o);

    static double Area(List<Pt> p) => Math.Abs(Enumerable.Range(0, p.Count).Sum(i => p[i].X * p[(i + 1) % p.Count].Y - p[(i + 1) % p.Count].X * p[i].Y)) / 2;

    /// <summary>The furthest a's edge stands outside b, metres.</summary>
    static double Past(List<Pt> a, List<Pt> b)
    {
        double most = 0;
        for (int i = 0; i < a.Count; i++)
            for (int k = 0; k < 8; k++)
            {
                var (p, q) = (a[i], a[(i + 1) % a.Count]);
                var at = new Pt(p.X + (q.X - p.X) * k / 8, p.Y + (q.Y - p.Y) * k / 8);
                if (!Inside(at, b))
                    most = Math.Max(most, TurretShape.Distance(at, b));
            }
        return most;
    }

    [Fact]
    public void Every_shape_keeps_to_its_leeway_and_its_room_on_every_design()
    {
        var files = Directory.GetFiles(Paths.Shipgen("designs"), "*.json")
            .Concat(Directory.GetFiles(Path.Combine(Paths.Root, "Content", "Scenarios", "Designs"), "*.json")).ToList();
        var probs = new List<string>();
        var worst = new Dictionary<string, (double M, string Of)>();
        int types = 0, capped = 0;
        Parallel.ForEach(files, file =>
        {
            var v = TopView.Of(ShipDesign.Build(Design.Load(file)));
            foreach (var (id, t) in v.TurretTypes.Where(kv => kv.Value.Shape == "bb"))
            {
                double room = TurretShape.RoomM(v, id), leeway = TurretShape.LeewayM(t.R);
                Interlocked.Increment(ref types);
                if (room < 1.25 * t.R)
                    Interlocked.Increment(ref capped);
                var hitbox = Geometry.TurretShapesOf(t).Body;
                foreach (string name in TurretShape.All.Keys)
                {
                    var s = new TurretShape(name, t, room);
                    void Check(string what, double m, double most)
                    {
                        lock (probs)
                        {
                            string of = $"{Path.GetFileNameWithoutExtension(file)} {id} {name}";
                            if (m > worst.GetValueOrDefault(what, (0, "")).M)
                                worst[what] = (m, of);
                            if (m > most + 0.005)
                                probs.Add($"{of}: {what} {m:0.00}, at most {most:0.00}");
                        }
                    }
                    Check("out", Past(s.Outline, hitbox), leeway);
                    Check("in", Past(hitbox, s.Outline), leeway);
                    Check("past its room", s.Outline.Max(p => double.Hypot(p.X, p.Y)) - room, 0);
                    // the canvas holds it at rest and the guns past it
                    Check("past the canvas", s.Outline.Max(p => Math.Max(Math.Abs(p.X), Math.Abs(p.Y))) - TurretArt.Extent(t, 10, 2), -0.5);
                    Check("roof neither flat nor plate, share", Math.Abs(Area(s.Outline) - Area(s.Flat) - s.Plates().Sum(p => Area(p.Outline))) / Area(s.Outline), 0.02);
                    if (!(s.Front < Geometry.BarrelTip(t)))
                        Check("the face past the muzzles", s.Front - Geometry.BarrelTip(t), 0);
                }
            }
        });
        foreach (var (what, (m, of)) in worst)
            log.WriteLine($"{what}: {m:0.00} m, {of}");
        log.WriteLine($"{types} turret types, {capped} with less than 1.25 radii of room");
        Assert.True(probs.Count == 0, $"{probs.Count}:\n" + string.Join("\n", probs.Take(12)));
    }

    /// <summary>The plates are cut by their planes, which wants an outline that turns one way.</summary>
    [Fact]
    public void Every_shape_is_convex_and_its_plates_cover_what_the_roof_does_not()
    {
        var t = Design.Load(Paths.Shipgen("designs", "bismarck.json")) is { } d ? TopView.Of(ShipDesign.Build(d)).TurretTypes.Values.First(t => t.Shape == "bb") : null!;
        foreach (string name in TurretShape.All.Keys)
        {
            var s = new TurretShape(name, t);
            int n = s.Outline.Count;
            for (int i = 0; i < n; i++)
            {
                var (a, b, c) = (s.Outline[i], s.Outline[(i + 1) % n], s.Outline[(i + 2) % n]);
                double turn = (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X);
                Assert.True(turn >= -1e-3, $"{name}: dented at ({b.X / t.R:0.00}, {b.Y / t.R:0.00})");
            }
            double plates = s.Plates().Sum(p => Area(p.Outline));
            Assert.Equal(Area(s.Outline), plates + Area(s.Flat), tolerance: 0.01 * Area(s.Outline));
            Assert.Equal(Geometry.TurretHeight(t), s.HeightAt(0, 0), 6);
        }
    }

    [Fact]
    public void Every_look_has_its_shape()
    {
        foreach (string navy in Render.Looks.Navies)
            foreach (string era in Render.Looks.Eras)
                Assert.Contains(Render.Looks.TurretShape(new Design { Look = new LookInput { Navy = navy, Era = era } }), TurretShape.All.Keys);
    }
}
