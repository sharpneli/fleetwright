namespace Fleetwright.Sim.Core;

/// <summary>A table of rows handed out in runs (docs/battle/storage.md): a ship's mounts, a group's members, each thing's
/// rows together, and the thing knows where they start and how many. One array, so a table's rows are indices, not objects.
/// It grows only as a run is taken (at a spawn): no span or reference into it is kept across one. A run given back is taken
/// again by the next that asks for as many rows.</summary>
public sealed class RunTable<T>(int capacity = 64)
{
    T[] rows = new T[Math.Max(capacity, 1)];
    int used;
    readonly Dictionary<int, Stack<int>> free = [];   // by length, the runs given back

    /// <summary>A run of n rows, each the type's default: where it starts.</summary>
    public int Take(int n)
    {
        if (n == 0)
            return 0;
        if (free.TryGetValue(n, out var back) && back.TryPop(out int again))
        {
            Array.Clear(rows, again, n);
            return again;
        }
        if (used + n > rows.Length)
            Array.Resize(ref rows, Math.Max(used + n, rows.Length * 2));
        int first = used;
        used += n;
        return first;
    }

    /// <summary>A run given back.</summary>
    public void Give(int first, int n)
    {
        if (n == 0)
            return;
        Array.Clear(rows, first, n);   // holds on to nothing
        if (!free.TryGetValue(n, out var back))
            free[n] = back = new Stack<int>();
        back.Push(first);
    }

    public Span<T> Run(int first, int n) => rows.AsSpan(first, n);

    public ref T this[int row] => ref rows[row];
}
