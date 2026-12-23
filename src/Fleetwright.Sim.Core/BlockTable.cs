namespace Fleetwright.Sim.Core;

/// <summary>Blocks of bytes handed out of a few big pages (docs/battle/storage.md): a ship's condition is one. A block never
/// moves, starts on a cache line of its page's and is given out cleared; one given back is taken again by the next that asks
/// for as many bytes. The pages double from the first's size to <see cref="Most"/>, so a small world stays small.</summary>
public sealed class BlockTable
{
    const int First = 256 << 10, Most = 4 << 20;

    byte[] page = [];
    int used;
    readonly Dictionary<int, Stack<(byte[] Page, int At)>> free = [];   // by size, the blocks given back

    public (byte[] Page, int At) Take(int bytes)
    {
        bytes = Whole(bytes);
        if (free.TryGetValue(bytes, out var back) && back.TryPop(out var again))
        {
            Array.Clear(again.Page, again.At, bytes);
            return again;
        }
        if (used + bytes > page.Length)
        {
            page = new byte[Math.Max(bytes, Math.Clamp(2 * page.Length, First, Most))];   // what the last had left is let go
            used = 0;
        }
        int at = used;
        used += bytes;
        return (page, at);
    }

    public void Give(byte[] page, int at, int bytes)
    {
        bytes = Whole(bytes);
        if (bytes == 0)
            return;
        if (!free.TryGetValue(bytes, out var back))
            free[bytes] = back = new();
        back.Push((page, at));
    }

    static int Whole(int bytes) => bytes + 63 & ~63;
}
