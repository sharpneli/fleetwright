using Fleetwright.Sim.Core;

namespace Fleetwright.Sim.Tests;

/// <summary>The tables things' rows lie in (docs/battle/storage.md).</summary>
public class RunTableTests
{
    /// <summary>Runs taken, grown and given back at random beside a list each: every one keeps its own rows, a new one comes
    /// cleared, and none overlap.</summary>
    [Fact]
    public void Runs_keep_their_rows_and_come_back_cleared()
    {
        var t = new RunTable<int>(4);
        var held = new List<(int First, int N, int[] What)>();
        var r = new Random(5);
        for (int step = 0; step < 20_000; step++)
        {
            int what = r.Next(5);
            if (what < 2 || held.Count == 0)
            {
                int n = r.Next(0, 9), first = t.Take(n);
                Assert.All(t.Run(first, n).ToArray(), v => Assert.Equal(0, v));
                var mine = Enumerable.Range(0, n).Select(_ => r.Next(1, int.MaxValue)).ToArray();
                mine.CopyTo(t.Run(first, n));
                held.Add((first, n, mine));
                continue;
            }
            int k = r.Next(held.Count);
            var h = held[k];
            Assert.Equal(h.What, t.Run(h.First, h.N).ToArray());
            held.RemoveAt(k);
            if (what == 2)
            {
                int to = h.N + r.Next(1, 5);
                var (at, room) = (h.First, h.N);
                t.Grow(ref at, ref room, to);
                Assert.Equal([.. h.What, .. new int[to - h.N]], t.Run(at, room).ToArray());
                held.Add((at, room, t.Run(at, room).ToArray()));
            }
            else
                t.Give(h.First, h.N);
        }
        foreach (var (first, n, mine) in held)
            Assert.Equal(mine, t.Run(first, n).ToArray());
    }

    /// <summary>Things come and go in play (a group dissolved, an admiral made for the next): no garbage.</summary>
    [Fact]
    public void Runs_given_back_and_taken_again_allocate_nothing()
    {
        var t = new RunTable<long>(64);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int k = 0; k < 100; k++)
        {
            int a = t.Take(4), b = t.Take(8), c = t.Take(16);
            t.Give(b, 8);
            t.Give(a, 4);
            t.Give(c, 16);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    /// <summary>A ship's block comes cleared, on a cache line of its page, and is the same one again once given back.</summary>
    [Fact]
    public void Blocks_come_cleared_and_come_back()
    {
        var t = new BlockTable();
        var (page, at) = t.Take(1000);
        Assert.Equal(0, at % 64);
        page.AsSpan(at, 1000).Fill(7);
        var (page2, at2) = t.Take(1000);
        Assert.False(ReferenceEquals(page, page2) && Math.Abs(at - at2) < 1000);
        t.Give(page, at, 1000);
        var (page3, at3) = t.Take(1000);
        Assert.Same(page, page3);
        Assert.Equal(at, at3);
        Assert.DoesNotContain((byte)7, page3.AsSpan(at3, 1000).ToArray());
        Assert.Equal(8 << 20, t.Take(8 << 20).Page.Length);   // one bigger than a page gets one of its own
    }
}
