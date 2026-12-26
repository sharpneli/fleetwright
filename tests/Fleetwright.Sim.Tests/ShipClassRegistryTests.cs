using System.Collections.Concurrent;
using Fleetwright.Shipgen;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;
using Fleetwright.Sim.Ships;

namespace Fleetwright.Sim.Tests;

/// <summary>The class registry (docs/battle/plan.md step 2.3): one build per design, on several threads with the same
/// result as one, no request dropped, the hook seeing every built ship, references counted, failures kept as errors;
/// and the world spawning by the registry's ids, waiting for a build, with routes in the snapshot.</summary>
public class ShipClassRegistryTests
{
    static readonly string[] Ten = ["bismarck", "destroyer", "dreadnought", "fubuki", "kgv", "light_cruiser", "mikasa", "pt_boat", "yamato", "zara"];

    static Design Load(string name) => Design.Load(Path.Combine(Fleet.Shipgen, "designs", name + ".json"));

    static (ContentHash Design, ContentHash Layout)[] BuildAll(int threads, out int hookCalls)
    {
        int calls = 0;
        using var r = new ShipClassRegistry(threads);
        r.Built = (_, _, _) => Interlocked.Increment(ref calls);
        var ids = Ten.Select(n => r.Request(Load(n))).ToArray();
        r.WaitAll();
        hookCalls = calls;
        return [.. ids.Select(id => (r.HashOf(id), r.Get(id)!.LayoutHash))];
    }

    [Fact]
    public void Four_threads_build_what_one_does_and_drop_nothing()
    {
        var one = BuildAll(1, out int calls1);
        var four = BuildAll(4, out int calls4);
        Assert.Equal(one, four);
        Assert.Equal(Ten.Length, calls1);
        Assert.Equal(Ten.Length, calls4);
    }

    [Fact]
    public void A_design_asked_for_twice_is_built_once_with_one_id()
    {
        var built = new ConcurrentBag<int>();
        using var r = new ShipClassRegistry(2);
        r.Built = (id, ship, cls) => built.Add(id);
        int a = r.Request(Load("kgv"));
        int b = r.Request(Load("kgv"));
        int c = r.Request(Load("destroyer"));
        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
        Assert.NotEmpty(r.Get(a)!.Name);
        r.WaitAll();
        Assert.Equal(2, built.Count);
        Assert.Equal(r.Get(a)!.DesignHash, r.HashOf(a));
        Assert.Equal(r.Add(r.Get(a)!), a);   // a compiled class of the same design is the same entry
    }

    [Fact]
    public void Every_class_is_compiled_before_any_art_and_the_preferred_art_goes_first()
    {
        // docs/map-ui/launch.md L0: the world needs only the classes, so their builds go first; the player's art first
        // the one thread held in a first drawing while the three are asked for: else it may build the first and start
        // drawing it before the others are queued, and then wait on the gate while the test waits on their builds
        var drawn = new List<int>();
        bool allReadyAtFirstDraw = false;
        int calls = 0;
        using var holding = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        using var gate = new ManualResetEventSlim(false);
        using var r = new ShipClassRegistry(1);
        int[] ids = [];
        r.Built = (id, _, _) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                holding.Set();
                release.Wait();
                return;
            }
            gate.Wait();
            lock (drawn)
            {
                if (drawn.Count == 0)
                    allReadyAtFirstDraw = ids.All(r.IsReady);
                drawn.Add(id);
            }
        };
        r.Get(r.Request(Load("mikasa")));   // through the registry, so its builder isn't starved meanwhile
        holding.Wait();
        ids = [.. new[] { "destroyer", "light_cruiser", "pt_boat" }.Select(n => r.Request(Load(n)))];
        r.Prefer(ids[2]);
        release.Set();
        foreach (int id in ids)
            Assert.NotNull(r.Get(id));   // ready while the art waits
        Assert.DoesNotContain(ids, r.IsDrawn);
        gate.Set();
        r.WaitAll();
        Assert.True(allReadyAtFirstDraw);
        Assert.Equal([ids[2], ids[0], ids[1]], drawn);
        Assert.All(ids, id => Assert.True(r.IsDrawn(id)));
    }

    [Fact]
    public void The_builders_run_at_normal_only_while_a_thread_waits_on_them()
    {
        // below normal beside a world, but a waiter at Normal mustn't wait on threads that other work starves (the Sim
        // suite's hangs at 0% CPU, 2026-10-28: a cold build ran only on the scheduler's starvation boosts)
        var seen = ThreadPriority.Lowest;
        using var r = new ShipClassRegistry(1);
        r.Built = (_, _, _) =>
        {
            // the waiter may come in only after the build: give it time
            SpinWait.SpinUntil(() => Thread.CurrentThread.Priority == ThreadPriority.Normal, 10_000);
            seen = Thread.CurrentThread.Priority;
        };
        Assert.Equal(ThreadPriority.BelowNormal, r.Priority);
        r.Request(Load("pt_boat"));
        r.WaitAll();
        Assert.Equal(ThreadPriority.Normal, seen);
        Assert.Equal(ThreadPriority.BelowNormal, r.Priority);
    }

    [Fact]
    public void A_registry_holds_no_threads_once_its_work_is_done()
    {
        // a world's own registry is never disposed: its builders idling for the process's life were a leak (143 threads
        // after a Sim run, 2026-10-28); now they leave with the work, and come again with more
        var r = new ShipClassRegistry(2);
        Assert.Equal(0, r.Running);
        int a = r.Request(Load("pt_boat"));
        Assert.NotNull(r.Get(a));
        Assert.True(SpinWait.SpinUntil(() => r.Running == 0, 10_000));
        int b = r.Request(Load("destroyer"));
        Assert.NotNull(r.Get(b));
        Assert.True(SpinWait.SpinUntil(() => r.Running == 0, 10_000));
    }

    [Fact]
    public void A_class_asked_for_without_its_art_is_drawn_once_asked_with_it()
    {
        // docs/map-ui/launch.md L3: the picker's candidates build for their figures only; one picked gets its art
        var drawn = new ConcurrentBag<int>();
        using var r = new ShipClassRegistry(2);
        r.Built = (id, ship, cls) => drawn.Add(id);
        int a = r.Request(Load("destroyer"), art: false);
        int b = r.Request(Load("pt_boat"), art: false);
        var layout = r.Get(a)!.LayoutHash;
        r.WaitAll();
        Assert.True(r.IsDrawn(a));   // nothing to wait for
        Assert.Empty(drawn);
        Assert.Equal(a, r.Request(Load("destroyer")));
        r.WaitAll();
        Assert.Equal([a], drawn);
        Assert.Same(r.Get(a), r.TryGet(a));
        Assert.Equal(layout, r.Get(a)!.LayoutHash);   // the class stands; only the ship was built again
        Assert.Equal(b, r.Request(Load("pt_boat"), art: false));
        r.WaitAll();
        Assert.Single(drawn);
    }

    [Fact]
    public void A_held_drawing_frees_its_thread_and_is_drawn_once_its_rest_is_done()
    {
        // the art's pixels are with the GPU meanwhile: the one builder draws the others, then the rests as they come
        var rests = new ConcurrentDictionary<int, Action<Action>>();
        var done = new ConcurrentBag<int>();
        using var r = new ShipClassRegistry(1);
        r.Built = (id, _, _) => rests[id] = r.Hold(id);
        int[] ids = [.. new[] { "destroyer", "light_cruiser", "pt_boat" }.Select(n => r.Request(Load(n)))];
        Assert.True(SpinWait.SpinUntil(() => rests.Count == 3 && r.Running == 0, 20_000));   // all three through one thread, and it's gone
        Assert.DoesNotContain(ids, r.IsDrawn);
        rests[ids[1]](() => done.Add(ids[1]));
        Assert.True(SpinWait.SpinUntil(() => r.IsDrawn(ids[1]), 10_000));
        Assert.Equal([ids[1]], done);
        Assert.False(r.IsDrawn(ids[0]));
        rests[ids[0]](() => throw new InvalidOperationException("a rest that fails"));   // the art's failure: nothing waits for it
        rests[ids[2]](() => done.Add(ids[2]));
        r.WaitAll();
        Assert.Equal(2, done.Count);
        Assert.All(ids, id => Assert.True(r.TimingsOf(id).Hook > 0));
    }

    [Fact]
    public void A_drawing_whose_rest_comes_at_once_or_fails_after_its_hold_still_ends()
    {
        int rests = 0;
        using var r = new ShipClassRegistry(4);
        r.Built = (id, _, _) =>
        {
            var rest = r.Hold(id);
            if (id % 3 == 0)
                throw new InvalidOperationException("a hook that fails after it held");
            rest(() =>
            {
                Thread.Sleep(5);
                Assert.False(r.IsDrawn(id));   // never drawn before its rest is done
                Interlocked.Increment(ref rests);
            });
            if (id % 3 == 1)
                Thread.Sleep(20);   // the rest is taken while the hook still runs
        };
        int[] ids = [.. Ten.Select(n => r.Request(Load(n)))];
        r.WaitAll();
        Assert.Equal(ids.Count(id => id % 3 != 0), rests);
    }

    [Fact]
    public void A_registry_closed_with_drawings_held_lets_their_rests_go()
    {
        var rests = new ConcurrentBag<Action<Action>>();
        var r = new ShipClassRegistry(2);
        r.Built = (id, _, _) => rests.Add(r.Hold(id));
        int[] ids = [.. new[] { "destroyer", "pt_boat" }.Select(n => r.Request(Load(n)))];
        Assert.True(SpinWait.SpinUntil(() => rests.Count == 2, 20_000));
        r.Dispose();
        bool ran = false;
        foreach (var rest in rests)
            rest(() => ran = true);
        Assert.False(ran);
        Assert.All(ids, id => Assert.True(r.IsDrawn(id)));   // nobody is left waiting
    }

    [Fact]
    public void An_idle_registry_takes_more_threads()
    {
        using var r = new ShipClassRegistry(2, 5);
        Assert.Equal(2, r.Threads);
        r.Idle = true;
        Assert.Equal(5, r.Threads);
        int[] ids = [.. Ten.Take(6).Select(n => r.Request(Load(n)))];
        r.Idle = false;   // mid-build: the threads let go finish their jobs, nothing is dropped
        Assert.Equal(2, r.Threads);
        r.WaitAll();
        Assert.All(ids, id => Assert.NotNull(r.Get(id)));
    }

    [Fact]
    public void References_are_counted_and_a_failed_design_is_an_error()
    {
        using var r = new ShipClassRegistry(1);
        int id = r.Request(Load("destroyer"));
        Assert.NotNull(r.Get(id));   // built: only a finished class can be unused
        r.Acquire(id);
        r.Acquire(id);
        Assert.DoesNotContain(id, r.Unused());
        r.Release(id);
        r.Release(id);
        Assert.Contains(id, r.Unused());
        Assert.Throws<InvalidOperationException>(() => r.Release(id));

        var bad = Load("destroyer");
        bad = Design.Parse(System.Text.RegularExpressions.Regex.Replace(bad.ToJson(), @"""speed_kn"":\s*36", @"""speed_kn"": -5"));
        int b = r.Request(bad);
        Assert.Null(r.Get(b));
        Assert.NotNull(r.ErrorOf(b));
    }

    [Fact]
    public void The_world_spawns_by_registry_id_and_waits_for_the_build()
    {
        using var r = new ShipClassRegistry(2);
        var w = new World(WorldTime.FromUtc(1916, 5, 31, 14), 1, SimSettings.Default, r);
        int id = r.Request(Load("light_cruiser"));
        w.Apply(ShipSystem.Spawn(id, 56.5, 4.0, 90, 20));   // waits for the build, if it's still running
        Assert.Equal(1, w.Ships.Store.Count);
        Assert.Equal(id, w.Ships.Store[0].ClassIndex);
        Assert.Equal(1, r.RefsOf(id));   // the world holds the class it made a ship of

        // routes reach the snapshot, the next waypoint first
        w.Apply(ShipSystem.AddWaypoint(1, 56.6, 4.3));
        w.Apply(ShipSystem.AddWaypoint(1, 56.8, 4.3));
        w.AdvanceTo(w.Time + 1000);
        var s = new Snapshot();
        w.Fill(s);
        Assert.Equal(1, s.Ships.Count);
        Assert.Equal(id, s.Ships.Class[0]);
        Assert.Equal(Helm.Route, s.Ships.Helm[0]);
        Assert.Equal(2, s.Ships.RouteCount[0]);
        Assert.Equal(56.6, Earth.LatLon(s.Ships.Waypoints[s.Ships.RouteStart[0]]).Lat, 5);
        Assert.Equal(0, s.Ships.IndexOf(1));
        Assert.Equal(-1, s.Ships.IndexOf(2));
    }
}
