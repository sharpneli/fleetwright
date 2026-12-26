using System.Runtime.CompilerServices;

namespace Fleetwright.Shipgen.Render;

/// <summary>What <see cref="TopView.FloorAt"/> asks, made once a view: her decks, roofs and casings highest first, so the first one
/// under a point answers, each outline's edges filed by the rows (y) they cross, so a point is held against the few beside it
/// (a raised deck's outline has 500). The answer is <see cref="Geometry.PointInPolygon"/>'s of every one, to the bit.</summary>
sealed class FloorMap
{
    /// <summary>One surface: an outline, or a round one about (X, Y).</summary>
    readonly record struct Surface(double TopM, double X, double Y, double R, Outline? Of);

    public readonly TopView View;
    readonly Surface[] surfaces;
    readonly double deckM, knuckleM;

    public FloorMap(TopView v)
    {
        View = v;
        (deckM, knuckleM) = (v.DeckM, v.KnuckleM);
        var all = new List<Surface>();
        void Add(double top, List<Pt> outline) => all.Add(new Surface(v.DeckM + top, 0, 0, 0, new Outline(outline)));
        foreach (var r in v.RaisedDecks)
            Add(r.Top, r.Outline);
        if (v.FlightDeck is { } fd)
            Add(fd.Top, fd.Outline);
        foreach (var s in v.Sponsons)
            Add(s.Top, s.Outline);
        foreach (var c in v.Casings)
            Add(c.Top, c.Outline);
        foreach (var b in v.Blocks)
            Add(b.Top, b.Outline);
        foreach (var b in v.Barbettes)
            all.Add(new Surface(v.DeckM + b.Top, b.X, b.Y, b.R, null));
        if (v.ConningTower is { } ct)
            all.Add(new Surface(v.DeckM + ct.Top, ct.X, ct.Y, ct.R, null));
        surfaces = [.. all.OrderByDescending(s => s.TopM)];
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public double At(double x, double y)
    {
        double most = Math.Max(deckM, knuckleM), floor = double.NaN;
        foreach (ref readonly var s in surfaces.AsSpan())
        {
            if (s.TopM <= most && double.IsNaN(floor))
                floor = Math.Abs(y) <= View.Deck.HalfWidth(x) ? deckM : knuckleM;   // the hull itself, asked only now that it may be the highest
            if (s.TopM <= floor)
                return floor;
            if (s.Of is { } o ? o.Contains(x, y) : double.Hypot(x - s.X, y - s.Y) <= s.R)
                return s.TopM;
        }
        return double.IsNaN(floor) ? Math.Abs(y) <= View.Deck.HalfWidth(x) ? deckM : knuckleM : floor;
    }

    sealed class Outline
    {
        const int Rows = 32;
        readonly double y0, y1, x0, x1, perRow;
        readonly (double X1, double Y1, double X2, double Y2)[] edges;   // by row, an edge in every row it touches
        readonly int[] from = new int[Rows + 1];

        public Outline(List<Pt> pts)
        {
            (x0, x1, y0, y1) = (double.PositiveInfinity, double.NegativeInfinity, double.PositiveInfinity, double.NegativeInfinity);
            foreach (var (x, y) in pts)
                (x0, x1, y0, y1) = (Math.Min(x0, x), Math.Max(x1, x), Math.Min(y0, y), Math.Max(y1, y));
            perRow = y1 > y0 ? Rows / (y1 - y0) : 0;
            var rows = new List<(double, double, double, double)>[Rows];
            for (int i = 0; i < pts.Count; i++)
            {
                Pt a = pts[i], b = pts[(i + 1) % pts.Count];
                if (a.Y == b.Y)
                    continue;   // level: never crossed
                for (int r = Row(Math.Min(a.Y, b.Y)), last = Row(Math.Max(a.Y, b.Y)); r <= last; r++)
                    (rows[r] ??= []).Add((a.X, a.Y, b.X, b.Y));
            }
            var all = new List<(double, double, double, double)>();
            for (int r = 0; r < Rows; r++)
            {
                all.AddRange(rows[r] ?? []);
                from[r + 1] = all.Count;
            }
            edges = [.. all];
        }

        int Row(double y) => Math.Clamp((int)((y - y0) * perRow), 0, Rows - 1);

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public bool Contains(double x, double y)
        {
            if (!(y >= y0 && y <= y1 && x >= x0 - 1e-6 && x <= x1 + 1e-6))
                return false;
            int r = Row(y);
            bool inside = false;
            foreach (ref readonly var e in edges.AsSpan(from[r], from[r + 1] - from[r]))
                if (e.Y1 > y != e.Y2 > y && x < e.X1 + (y - e.Y1) * (e.X2 - e.X1) / (e.Y2 - e.Y1))
                    inside = !inside;
            return inside;
        }
    }
}
