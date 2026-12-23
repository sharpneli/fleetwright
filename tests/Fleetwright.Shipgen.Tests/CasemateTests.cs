namespace Fleetwright.Shipgen.Tests;

/// <summary>A casemate gun stands inside the ship: its shield flush with the side, or inside its housing, only the barrel out.</summary>
public class CasemateTests
{
    [Fact]
    public void Every_casemate_gun_stands_inside_with_its_barrel_out()
    {
        var files = Directory.GetFiles(Paths.Shipgen("designs"), "*.json").Concat(Directory.GetFiles(Path.Combine(Paths.Root, "Content", "Scenarios", "Designs"), "*.json"));
        var probs = new List<string>();
        int guns = 0;
        Parallel.ForEach(files, file =>
        {
            var hb = ShipDesign.Build(Design.Load(file)).Hitboxes;
            var housings = hb.Components.Where(c => c.Kind == ComponentKind.Superstructure && c.Role == "casemate").ToList();
            var barbettes = hb.Components.Where(c => c.Kind == ComponentKind.Barbette).ToList();
            foreach (var c in hb.Components.Where(c => c.Casemate == true))
            {
                Interlocked.Increment(ref guns);
                void Bad(string what)
                {
                    lock (probs)
                        probs.Add($"{Path.GetFileNameWithoutExtension(file)} {c.Id}: {what}");
                }
                var t = hb.TurretTypes[c.Type!];
                double r = Geometry.CasemateShieldR(t), x = c.X!.Value, y = Math.Abs(c.Y!.Value), side;
                if (housings.FirstOrDefault(h => h.Base <= c.Base + 0.01 && Geometry.PointInPolygon(x, c.Y!.Value, h.Points!)) is { } box && c.Top > 0.01)
                {
                    side = box.Points!.Max(p => Math.Abs(p.Y));
                    if (box.Points!.Min(p => Math.Abs(p.Y)) > y - r + 0.02 || box.Points!.Min(p => p.X) > x - r + 0.02 || box.Points!.Max(p => p.X) < x + r - 0.02)
                        Bad("not all inside its housing");
                }
                else
                    side = hb.HullForm.HalfWidth(x, (c.Base + c.Top) / 2);   // at its ports' height
                if (Math.Abs(y + r - side) > 0.05)
                    Bad($"its shield {y + r - side:0.00} m out of the side");
                double tip = y + c.Local!.Barrels.Max(b => b.Max(p => p.X)) - side;
                if (Math.Abs(tip - 0.5 * t.BarrelLen) > 0.06)
                    Bad($"its muzzle {tip:0.00} m out, half its barrel is {0.5 * t.BarrelLen:0.00}");
                foreach (var b in barbettes)
                    if (b.Top > c.Base && b.Base < c.Top && double.Hypot(x - b.X!.Value, c.Y!.Value - b.Y!.Value) < b.R!.Value + r)
                        Bad($"in {b.Id}");
            }
        });
        Assert.True(guns > 500, $"{guns} casemate guns");
        Assert.True(probs.Count == 0, $"{probs.Count} of {guns} guns:\n" + string.Join("\n", probs.Take(20)));
    }
}
