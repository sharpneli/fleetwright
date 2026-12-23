using Fleetwright.Shipgen.Render;
using Xunit.Abstractions;

namespace Fleetwright.Shipgen.Tests;

/// <summary>The deck's edge in a navy's shape keeps to its leeway off the hull (docs/visuals/sprite-rework.md, "Leeway" and
/// "Hulls"), on every design with every bow and stern.</summary>
public class HullShapeTests(ITestOutputHelper log)
{
    /// <summary>The distance from p to the outline.</summary>
    static double Off(Pt p, List<Pt> o)
    {
        double best = double.PositiveInfinity;
        for (int i = 0; i < o.Count; i++)
        {
            var (a, b) = (o[i], o[(i + 1) % o.Count]);
            double dx = b.X - a.X, dy = b.Y - a.Y, l2 = dx * dx + dy * dy;
            double t = l2 > 0 ? Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / l2, 0, 1) : 0;
            best = Math.Min(best, double.Hypot(p.X - a.X - t * dx, p.Y - a.Y - t * dy));
        }
        return best;
    }

    [Fact]
    public void Every_shape_keeps_to_its_leeway_on_every_design()
    {
        var files = Directory.GetFiles(Paths.Shipgen("designs"), "*.json").Concat(Directory.GetFiles(Path.Combine(Paths.Root, "Content", "Scenarios", "Designs"), "*.json")).ToList();
        var bows = HullShape.Bows.Keys.ToList();
        var sterns = HullShape.Sterns.Keys.ToList();
        var probs = new List<string>();
        var worst = new Dictionary<string, (double M, string Of)>();
        void Note(string what, double m, string of)
        {
            lock (worst)
                if (m > worst.GetValueOrDefault(what, (0, "")).M)
                    worst[what] = (m, of);
        }
        Parallel.ForEach(files, file =>
        {
            var design = Design.Load(file);
            var v = TopView.Of(ShipDesign.Build(design));
            if (v.FlightDeck != null)
                return;
            double L = v.Hull.L, B = v.Hull.B, tip = HullShape.TipM(L);
            var foot = HullShape.Footings(v);
            var look = Render.Looks.HullEnds(design, B);   // her own look's, then every shape there is
            var pairs = bows.Select((b, k) => (Bow: b, Stern: sterns[k % sterns.Count])).ToList();
            if (look is { } mine)
                pairs.Insert(0, mine);
            foreach (var ends in pairs)
            {
                string of = $"{Path.GetFileNameWithoutExtension(file)} {ends.Bow}/{ends.Stern}";
                void Check(string what, double m, double most)
                {
                    Note(what, m, of);
                    if (m > most + 0.03)
                        lock (probs)
                            probs.Add($"{of}: {what} {m:0.00}, at most {most:0.00}");
                }
                var s = HullShape.Of(v, ends);
                foreach (var (own, drawn) in new[] { (v.Hull, s.Hull), (v.Deck, s.Deck) })
                {
                    Check("an end moved", Math.Max(Math.Abs(drawn.X1 - L / 2), Math.Abs(drawn.X0 + L / 2)), tip);
                    var (po, pd) = (own.Points(), drawn.Points());
                    foreach (var p in pd.Where((p, i) => p.Y > 0 && i % 3 == 0))
                    {
                        double end = Math.Min(p.X - drawn.X0, drawn.X1 - p.X), off = Off(p, po);
                        bool outside = p.Y > own.HalfWidth(p.X);
                        if (end < 0.6 * B)
                            Check(outside ? "tip out" : "tip in", off, Math.Max(tip, HullShape.OutM(B) * (1 + HullShape.FlareMore)) + 0.1);
                        else
                            Check(outside ? "side out" : "side in", off, outside ? HullShape.OutM(B) * (end < B ? 1 + HullShape.FlareMore : 1) : HullShape.InM(B));
                    }
                    // no kink or step along the side: how much more than the hull's own its slope turns from one
                    // fifteenth of the beam to the next
                    double h = B / 15;
                    double Turn(Planform f, double x) => Math.Abs(f.HalfWidth(x - h) - 2 * f.HalfWidth(x) + f.HalfWidth(x + h)) / h;
                    for (double x = drawn.X0 + 0.2 * B; x < drawn.X1 - 0.2 * B; x += 0.5)
                        Check("a kink", Turn(drawn, x) - Turn(own, x), ends == look ? 0.35 : 0.6);
                    for (int i = 0; i <= 400; i++)
                    {
                        double x = -L / 2 + L * i / 400.0, w = drawn.HalfWidth(x), o = own.HalfWidth(x), end = Math.Min(x - drawn.X0, drawn.X1 - x);
                        if (end > 0.25 * B)
                            Check("the waterline past the deck", Math.Min(v.WaterlineHalf(x), o) - w, 0);
                        foreach (var f in foot)
                            if (x >= f.X0 && x <= f.X1 && end > 0.35 * B)
                                Check(f.Pinned ? "off what stands on the side" : "newly over the side", f.Pinned ? Math.Abs(w - o) : Math.Min(f.Y, o) - w, f.Pinned ? HullShape.PinM : 0);
                    }
                }
                var (hx, hy) = HullArt.ShipExtent(s, s.Hull, 10, 16);
                Check("past the canvas", Math.Max(Math.Max(s.Hull.X1, -s.Hull.X0) - hx, s.Hull.Points().Max(p => p.Y) - hy), -HullArt.PadM);
            }
        });
        foreach (var (what, (m, of)) in worst)
            log.WriteLine($"{what}: {m:0.00} m, {of}");
        Assert.True(probs.Count == 0, $"{probs.Count}:\n" + string.Join("\n", probs.Take(12)));
    }

    /// <summary>Every navy and era names ends there are.</summary>
    [Fact]
    public void Every_look_has_its_ends()
    {
        foreach (string navy in Render.Looks.Navies)
            foreach (string era in Render.Looks.Eras)
                foreach (double beam in new[] { 9.0, 30.0 })
                {
                    var ends = Render.Looks.HullEnds(new Design { Look = new LookInput { Navy = navy, Era = era } }, beam);
                    Assert.True(ends is var (b, s) && HullShape.Bows.ContainsKey(b) && HullShape.Sterns.ContainsKey(s), $"{navy}/{era}: {ends}");
                }
        Assert.Null(Render.Looks.HullEnds(new Design { Style = "carrier" }, 30));
    }
}
