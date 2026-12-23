namespace Fleetwright.Shipgen.Render;

/// <summary>The ship's parts as they are drawn (docs/visuals/sprite-rework.md, R1): each a group of nodes, laid lowest
/// first, so the taller covers the lower in the colour, the relief and the height map alike. A part's own nodes carry
/// its heights (<see cref="Style.Relief"/>): there is no second copy of it anywhere. Heights are metres above the
/// waterline.</summary>
public sealed class Parts
{
    readonly List<(double Z, Group G)> parts = [];

    /// <summary>A new part laid at height z, over what is lower and over what came before it at the same height: its
    /// nodes go in the list. z is the part's top, or the surface it lies on for what has no height of its own.</summary>
    public List<Node> At(double z)
    {
        var g = new Group();
        parts.Add((z, g));
        return g.Items;
    }

    public IEnumerable<Node> LowestFirst() => parts.Where(p => p.G.Items.Count > 0).OrderBy(p => p.Z).Select(p => p.G);   // stable

    /// <summary>The tallest solid's top among some nodes, metres; what hangs clear isn't in the height map, and isn't here.</summary>
    public static double Tallest(IEnumerable<Node> nodes) => nodes.Select(n =>
        Math.Max(n.S.Relief is { Hangs: false } r ? r.TopM : 0, n is Group g ? Tallest(g.Items) : 0)).DefaultIfEmpty(0).Max();
}
