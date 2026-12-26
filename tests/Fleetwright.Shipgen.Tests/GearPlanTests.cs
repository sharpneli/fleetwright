using Fleetwright.Shipgen.Render;
using Xunit.Abstractions;

namespace Fleetwright.Shipgen.Tests;

/// <summary>The deck gear (docs/visuals/sprite-rework.md, R6) stands clear: on every design with every kit, the navies in turn, no piece is in another,
/// in a part of the ship, across a step or over the side, or in the way of a main gun.</summary>
public class GearPlanTests(ITestOutputHelper log)
{
    // held clear of the deck, or running along its very edge
    static readonly HashSet<string> Loose = ["davits", "derrick", "lifeboat", "net", "cable", "mantlet"];

    // a tanker's cross over and under one another
    static readonly HashSet<string> Piping = ["pipe", "catwalk"];

    static List<Pt> Corners(GearPlan.Item it, double by)
    {
        double a = it.Deg * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a), l = it.L / 2 - by, w = it.W / 2 - by;
        return [.. new[] { (-l, -w), (l, -w), (l, w), (-l, w) }.Select(p => new Pt(it.X + p.Item1 * c - p.Item2 * s, it.Y + p.Item1 * s + p.Item2 * c))];
    }

    /// <summary>Do two boxes meet? (Separating axes.)</summary>
    static bool Meet(List<Pt> a, List<Pt> b)
    {
        foreach (var o in new[] { a, b })
            for (int i = 0; i < 2; i++)
            {
                double nx = o[i + 1].Y - o[i].Y, ny = o[i].X - o[i + 1].X;
                if (a.Max(p => p.X * nx + p.Y * ny) <= b.Min(p => p.X * nx + p.Y * ny) || b.Max(p => p.X * nx + p.Y * ny) <= a.Min(p => p.X * nx + p.Y * ny))
                    return false;
            }
        return true;
    }

    static uint Crc(string s) => s.Aggregate(17u, (h, c) => h * 31 + c);

    static double Tall(GearPlan.Item it) => it.Kind switch
    {
        "house" or "cowl" or "intake" or "vent_box" or "lockers" or "locker" => it.N,
        "picket" or "launch" or "pinnace" or "motor_launch" or "motor_boat" => it.N + 1.3,
        _ => 0.5,
    };

    /// <summary>A number painted on the foredeck is clear of the deck gear and the capstans, and on the deck; a small ship's, with no
    /// room abaft her capstans, may lie over her ground tackle.</summary>
    [Fact]
    public void Hull_numbers_are_clear_of_the_gear_on_every_design()
    {
        var probs = new List<string>();
        int clear = 0, tackle = 0, none = 0;
        Parallel.ForEach(Directory.GetFiles(Paths.Shipgen("designs"), "*.json"), file =>
        {
            var design = Design.Load(file);
            var ship = ShipDesign.Build(design);
            var v = HullShape.Of(TopView.Of(ship), Render.Looks.HullEnds(design, ship.Hitboxes.Beam));
            var sh = Render.Looks.Shapes(design) with { HullNumber = true };
            if (HullArt.NumberSpot(v, v.Deck, sh) is not { } n)
            {
                Interlocked.Increment(ref none);
                return;
            }
            double along = 0.4 * n.Size, across = 0.31 * HullArt.HullNumber(v.Id, sh).Length * n.Size;
            var box = new List<Pt> { new(n.X - along, -across), new(n.X + along, -across), new(n.X + along, across), new(n.X - along, across) };
            bool over = v.Dressing.ChainX is double chain && n.X + along > chain - 0.9;
            Interlocked.Increment(ref over ? ref tackle : ref clear);
            foreach (var it in GearPlan.Of(v, v.Deck, sh).Where(g => !Loose.Contains(g.Kind) && Meet(Corners(g, 0.1), box)))
                lock (probs)
                    probs.Add($"{Path.GetFileNameWithoutExtension(file)}: {it.Kind} at {it.X:0.0}, {it.Y:0.0} on the number at {n.X:0.0}, {n.Size:0.0} m");
            if (!over && across > v.Deck.HalfWidth(n.X + along))
                lock (probs)
                    probs.Add($"{Path.GetFileNameWithoutExtension(file)}: the number over the side");
        });
        log.WriteLine($"{clear} clear, {tackle} over the ground tackle, {none} without room; {string.Join("; ", probs)}");
        Assert.Empty(probs);
    }

    [Fact]
    public void Gear_stands_clear_on_every_design_in_every_kit()
    {
        var files = Directory.GetFiles(Paths.Shipgen("designs"), "*.json").Concat(Directory.GetFiles(Path.Combine(Paths.Root, "Content", "Scenarios", "Designs"), "*.json")).ToList();
        var probs = new List<string>();
        var navies = GearPlan.Navies.ToList();
        int pieces = 0;
        long ticks = 0;
        Parallel.ForEach(files, file =>
        {
            var design = Design.Load(file);
            var ship = ShipDesign.Build(design);
            var v = HullShape.Of(TopView.Of(ship), Render.Looks.HullEnds(design, ship.Hitboxes.Beam));
            var sh = Render.Looks.Shapes(design);
            var mine = new List<string>();
            int turn = (int)(Crc(design.Id ?? file) % navies.Count);
            foreach (var kit in GearPlan.KitNames)
            {
                string navy = navies[turn++ % navies.Count];
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                var gear = GearPlan.Of(v, v.Deck, sh with { Gear = kit, Navy = navy });
                Interlocked.Add(ref ticks, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
                Assert.Equal(gear, GearPlan.Of(v, v.Deck, sh with { Gear = kit, Navy = navy }));
                Interlocked.Add(ref pieces, gear.Count);
                void Bad(GearPlan.Item it, string what) => mine.Add($"{Path.GetFileNameWithoutExtension(file)} {kit}/{navy}: {it.Kind} at {it.X:0.0}, {it.Y:0.0} {what}");
                var solid = gear.Where(g => !Loose.Contains(g.Kind) && !(g.H > 0 && g.Kind != "boat_crane")).Select(g => (It: g, At: Corners(g, 0.1))).ToList();
                foreach (var (it, at) in solid)
                {
                    foreach (var p in Corners(it, 0.25).Append(new Pt(it.X, it.Y)))
                        if (Math.Abs(v.FloorAt(p.X, p.Y) - it.Floor) > 0.05)
                        {
                            Bad(it, $"stands at {it.Floor:0.0} on a floor at {v.FloorAt(p.X, p.Y):0.0}");
                            break;
                        }
                    if (at.Any(p => Math.Abs(p.Y) > v.Deck.HalfWidth(p.X)))
                        Bad(it, "over the side");
                    foreach (var m in v.Mounts.Where(m => m.Kind == ComponentKind.Main && !m.Casemate))
                        if (v.DeckM + m.Top > it.Floor && at.Any(p => double.Hypot(p.X - m.X, p.Y - m.Y) < v.TurretTypes[m.Type].R))
                            Bad(it, $"in turret {m.Id}");
                        else if (it.Floor + Tall(it) > v.DeckM + m.Top - 1.3 && v.DeckM + m.Top > it.Floor + 0.5
                                 && double.Hypot(it.X - m.X, it.Y - m.Y) < Geometry.TurretReach(v.TurretTypes[m.Type])
                                 && m.Arcs.Any(a => Enumerable.Range(-1, 3).Any(k => Math.Atan2(it.Y - m.Y, it.X - m.X) * 180 / Math.PI + 360 * k is var b && b > a[0] && b < a[1])))
                            Bad(it, $"in the way of {m.Id}'s guns");
                }
                for (int i = 0; i < solid.Count; i++)
                    for (int j = i + 1; j < solid.Count; j++)
                        if (Math.Abs(solid[i].It.X - solid[j].It.X) < 16 && !(Piping.Contains(solid[i].It.Kind) && Piping.Contains(solid[j].It.Kind)) && Meet(solid[i].At, solid[j].At))
                            Bad(solid[i].It, $"in the {solid[j].It.Kind} at {solid[j].It.X:0.0}, {solid[j].It.Y:0.0}");
            }
            lock (probs)
                probs.AddRange(mine);
        });
        log.WriteLine($"{files.Count} designs, {pieces} pieces, {probs.Count} badly placed, {1000.0 * ticks / System.Diagnostics.Stopwatch.Frequency / files.Count / GearPlan.KitNames.Count():0.0} ms a ship");
        foreach (var g in probs.GroupBy(p => p.Split(' ')[2] + " " + string.Join(' ', p.Split(' ').Skip(6).Take(2))).OrderByDescending(g => g.Count()))
            log.WriteLine($"{g.Count(),5} {g.Key}, as {g.First()}");
        Assert.Empty(probs);
    }

    /// <summary>The floor under a point, found highest surface first by the edges beside it, is the tallest of all that hold it.</summary>
    [Theory]
    [InlineData("bismarck")]
    [InlineData("destroyer")]
    [InlineData("yamato")]
    public void The_floor_is_the_tallest_surface_there(string name)
    {
        var v = HullShape.Of(TopView.Of(ShipDesign.Build(Design.Load(Path.Combine(Paths.Shipgen("designs"), name + ".json")))), null);
        var outlines = v.RaisedDecks.Select(r => (r.Top, r.Outline)).Concat(v.Sponsons.Select(s => (s.Top, s.Outline))).Concat(v.Casings.Select(c => (c.Top, c.Outline)))
            .Concat(v.Blocks.Select(b => (b.Top, b.Outline))).ToList();
        var rounds = v.Barbettes.Select(b => (b.X, b.Y, b.R, b.Top)).ToList();
        if (v.ConningTower is { } ct)
            rounds.Add((ct.X, ct.Y, ct.R, ct.Top));
        var rng = new Random(3);
        for (int i = 0; i < 20_000; i++)
        {
            double x = (rng.NextDouble() - 0.5) * 1.05 * v.Hull.L, y = (rng.NextDouble() - 0.5) * 1.1 * v.Hull.B;
            if (i % 4 == 0 && outlines.Count > 0)   // on a corner's own row, where an edge ends and the next begins
                y = outlines[i % outlines.Count].Outline[i % outlines[i % outlines.Count].Outline.Count].Y;
            double top = Math.Abs(y) <= v.Deck.HalfWidth(x) ? v.DeckM : v.KnuckleM;
            foreach (var (t, o) in outlines)
                if (Geometry.PointInPolygon(x, y, o))
                    top = Math.Max(top, v.DeckM + t);
            foreach (var r in rounds)
                if (double.Hypot(x - r.X, y - r.Y) <= r.R)
                    top = Math.Max(top, v.DeckM + r.Top);
            Assert.Equal(top, v.FloorAt(x, y));
        }
    }
}
