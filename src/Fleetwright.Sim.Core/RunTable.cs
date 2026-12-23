namespace Fleetwright.Sim.Core;

/// <summary>A table of rows handed out in runs (docs/battle/storage.md): a ship's mounts, a group's members, each thing's
/// rows together, and the thing knows where they start and how many. One array, so a table's rows are indices, not objects.
/// It grows only as a run is taken: no span or reference into it is kept across one. A run given back is taken again by the
/// next that asks for as many rows; giving back allocates nothing until more are out of use at once than ever before.</summary>
public sealed class RunTable<T>(int capacity = 64)
{
    T[] rows = new T[Math.Max(capacity, 1)];
    int used;

    // the runs given back, a chain for each length there is: its length and first link; a link the run and the next (-1: none)
    (int N, int Head)[] lengths = new (int, int)[16];
    (int First, int Next)[] links = new (int, int)[64];
    int lengthN, linkN, spare = -1;   // spare: the chain of links not in use

    /// <summary>A run of n rows, each the type's default: where it starts.</summary>
    public int Take(int n)
    {
        if (n == 0)
            return 0;
        for (int i = 0; i < lengthN; i++)
            if (lengths[i].N == n && lengths[i].Head is int at and >= 0)
            {
                (int again, lengths[i].Head) = links[at];
                (links[at].Next, spare) = (spare, at);
                return again;   // cleared as it was given back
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
        int of = 0;
        while (of < lengthN && lengths[of].N != n)
            of++;
        if (of == lengthN)
        {
            if (lengthN == lengths.Length)
                Array.Resize(ref lengths, 2 * lengthN);
            lengths[lengthN++] = (n, -1);
        }
        int at = spare;
        if (at >= 0)
            spare = links[at].Next;
        else
        {
            if (linkN == links.Length)
                Array.Resize(ref links, 2 * linkN);
            at = linkN++;
        }
        links[at] = (first, lengths[of].Head);
        lengths[of].Head = at;
    }

    /// <summary>A run made longer, what it holds kept: another taken, this one given back.</summary>
    public void Grow(ref int first, ref int n, int to)
    {
        int at = Take(to);
        Run(first, n).CopyTo(Run(at, n));
        Give(first, n);
        (first, n) = (at, to);
    }

    public Span<T> Run(int first, int n) => rows.AsSpan(first, n);

    public ref T this[int row] => ref rows[row];
}
