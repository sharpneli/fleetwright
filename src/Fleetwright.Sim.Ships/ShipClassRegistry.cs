using Fleetwright.Shipgen;

namespace Fleetwright.Sim.Ships;

/// <summary>The classes in play, one per design hash (docs/battle/plan.md step 2.3): each design is built and compiled
/// once, on a few threads of its own, and no request is ever dropped (unlike the designer's worker, where the newest
/// wins). A design gets a small dense id when first asked for, the same id every later time; ids are what commands and
/// snapshots carry. <see cref="Get"/> is the one seam ("the class for this id"), so a disk cache can slot in behind it.
/// <para><see cref="Built"/> hands each freshly built <see cref="Ship"/> to whoever draws (the exe's art), on a
/// building thread, before the ship is let go: a design is built once for the class and the art both. Two queues
/// (docs/map-ui/launch.md L0): every class's build and compile goes before any drawing, since a world needs only the
/// classes, so a class is ready (<see cref="Get"/>) before its art; its ship is held until it's drawn
/// (<see cref="IsDrawn"/>), the preferred classes' first (<see cref="Prefer"/>); a drawing that waits on something else lets its
/// thread go meanwhile (<see cref="Hold"/>). A registry holds no Ship
/// afterwards. A class may be asked for without its art (the launch screen's design picker: its candidates' figures,
/// docs/map-ui/launch.md L3); asked for again with it, it's built again for the drawing.</para>
/// <para>The threads: a few beside a running world, more while none runs (<see cref="Idle"/>); started for work and
/// gone when there's none, so a registry nobody disposes (a world's own) holds no threads and is collected with its
/// world. Below normal, but at Normal while a thread waits on them (<see cref="Get"/>, <see cref="WaitAll"/>).</para>
/// <para>References are counted (<see cref="Acquire"/>, <see cref="Release"/>): what reaches zero may be freed
/// (<see cref="Unused"/>). Thread-safe throughout; when a build finishes can never change what a world does, since
/// a world that needs a class waits for it.</para></summary>
public sealed class ShipClassRegistry : IDisposable
{
    sealed class Entry
    {
        public required ContentHash Hash;
        public Design? Design;   // until built; kept while its art isn't wanted, to build it again if it comes to be
        public bool Art;   // its drawing is wanted (under the gate)
        public ShipClass? Class;
        public string? Error;
        public int Refs;
        public readonly ManualResetEventSlim Done = new(false);
        public readonly ManualResetEventSlim Drawn = new(false);
        public ClassTimings Timings;
        public Ship? Ship;   // built, waiting for the built hook (under the gate)
        public bool First;   // its drawing goes before the others' (under the gate)
        public object? Held;   // its drawing isn't over when the hook returns: the rest of it is to come (Hold; under the gate)
        public bool Holds;   // it was held in the hook that ran last, whether or not the rest has come (under the gate)
    }

    /// <summary>What a class's build took, seconds on its building thread (docs/battle/plan.md step 2.7b, the load's
    /// timeline): shipgen's build, the compile, and the built hook (the art's drawing and bake, in the app).</summary>
    public readonly record struct ClassTimings(double Build, double Compile, double Hook)
    {
        public double Total => Build + Compile + Hook;
    }

    readonly object gate = new();
    // read without the lock: append-only, grown under it by a copy (adds are rare), since the sim thread reads a class
    // many times a moment and a lock once contended by the builders stays on its slow path
    volatile Entry[] entries = [];
    readonly Dictionary<ContentHash, int> byHash = [];
    // the work, under the gate: every build before any drawing, the preferred drawings first (one preferred while
    // already queued later is queued again first, and skipped at its later place)
    readonly Queue<int> builds = [], drawFirst = [], drawLater = [];
    readonly Queue<(int Id, Action Work)> finishes = [];   // held drawings' last parts, before any new drawing
    readonly int narrow, wide;
    volatile int active;   // the most threads that take work now
    readonly List<Thread> running = [];   // the builders alive (under the gate): started for work, gone when there's none
    int named;   // builders started, for their names
    volatile bool closing;
    int waiters;   // threads blocked on a build or a drawing (under the gate): the builders run at Normal meanwhile
    ThreadPriority priority = ThreadPriority.BelowNormal;   // the builders' (under the gate)

    /// <summary>Called on a building thread with each design's id, its built ship and its class (null if the compile
    /// failed), before the ship is let go, after every build queued before it. Set it before the first request.</summary>
    public Action<int, Ship, ShipClass?>? Built { get; set; }

    /// <summary>Called within the <see cref="Built"/> hook: the class's drawing goes on after the hook returns (its pixels are with the
    /// GPU, and the thread has better to do than wait). What it gives is called once, from any thread, with the rest of the
    /// drawing, which a building thread does ahead of any new one; the class is drawn (<see cref="IsDrawn"/>) after that. A
    /// closing registry lets the rest go undone.</summary>
    public Action<Action> Hold(int id)
    {
        var e = EntryOf(id);
        var token = new object();
        lock (gate)
            (e.Held, e.Holds) = (token, true);
        return rest =>
        {
            lock (gate)
            {
                if (e.Held != token)
                    return;   // the hook failed after it held
                e.Held = null;
                if (closing)
                    e.Drawn.Set();
                else
                {
                    finishes.Enqueue((id, rest));
                    Spawn();
                }
            }
        };
    }

    /// <param name="threads">Building threads beside a running world; 0 picks half the cores, at most 4.</param>
    /// <param name="idleThreads">Building threads while no world runs (<see cref="Idle"/>); 0 picks all the cores but
    /// two, at most 8 (past 8 the art came no sooner at Jutland, and crowded the world's placing: docs/map-ui/launch.md
    /// L0). Never fewer than <paramref name="threads"/>.</param>
    public ShipClassRegistry(int threads = 0, int idleThreads = 0)
    {
        narrow = active = threads > 0 ? threads : Math.Clamp(Environment.ProcessorCount / 2, 1, 4);
        wide = Math.Max(narrow, idleThreads > 0 ? idleThreads : Math.Min(Environment.ProcessorCount - 2, 8));
    }

    /// <summary>No world is running (the launch screen, a paused or empty world): the registry works on all its
    /// threads, else on the few it may take beside a world. A thread let go finishes the job it has.</summary>
    public bool Idle
    {
        get => active > narrow;
        set
        {
            lock (gate)
            {
                int n = value ? wide : narrow;
                if (n == active)
                    return;
                active = n;
                Spawn();
            }
        }
    }

    /// <summary>The building threads taking work now.</summary>
    public int Threads => active;

    /// <summary>The builders' priority now (tests): below normal, Normal while a thread waits on them.</summary>
    internal ThreadPriority Priority => priority;

    /// <summary>The builders alive now (tests): none once the work is done.</summary>
    internal int Running
    {
        get
        {
            lock (gate)
                return running.Count;
        }
    }

    /// <summary>Asks for a design's class: its id, now; the build runs in the background unless the design was asked
    /// for before. Without <paramref name="art"/> its art isn't drawn (it counts as drawn: there's nothing to wait
    /// for) until it's asked for with it.</summary>
    public int Request(Design design, bool art = true)
    {
        var hash = ContentHash.OfDesign(design);
        lock (gate)
        {
            if (byHash.TryGetValue(hash, out int id))
            {
                var e = entries[id];
                if (art && !e.Art)
                {
                    e.Art = true;
                    if (e.Done.IsSet && e.Class != null && e.Design != null && Built != null)
                    {
                        // built without its art: built again for the drawing (the class stands)
                        e.Drawn.Reset();
                        builds.Enqueue(id);
                        Spawn();
                    }
                }
                return id;
            }
            id = entries.Length;
            entries = [.. entries, new Entry { Hash = hash, Design = design, Art = art }];
            byHash[hash] = id;
            builds.Enqueue(id);
            Spawn();
            return id;
        }
    }

    /// <summary>Adds a class already compiled (tests, tools): its id, ready at once.</summary>
    public int Add(ShipClass c)
    {
        lock (gate)
        {
            if (byHash.TryGetValue(c.DesignHash, out int id))
                return id;
            id = entries.Length;
            var e = new Entry { Hash = c.DesignHash, Class = c };
            e.Done.Set();
            e.Drawn.Set();
            entries = [.. entries, e];
            byHash[c.DesignHash] = id;
            return id;
        }
    }

    volatile Loadout[] loadouts = [];   // as entries

    /// <summary>Adds a loadout (a ship's shells other than her design's, docs/battle/shells-armour-damage.md S5): its id,
    /// the one a <c>ShipSystem.Load</c> command carries; the same loadout of the same class gets the same id.</summary>
    public int AddLoadout(Loadout l)
    {
        lock (gate)
        {
            for (int i = 0; i < loadouts.Length; i++)
                if (ReferenceEquals(loadouts[i].Class, l.Class) && loadouts[i].Hash == l.Hash)
                    return i;
            loadouts = [.. loadouts, l];
            return loadouts.Length - 1;
        }
    }

    public int LoadoutCount => loadouts.Length;

    /// <summary>A loadout by its id, or null for none.</summary>
    public Loadout? LoadoutOf(int id)
    {
        var all = loadouts;
        return id >= 0 && id < all.Length ? all[id] : null;
    }

    public int Count => entries.Length;

    public ContentHash HashOf(int id) => EntryOf(id).Hash;

    /// <summary>Built (or failed) yet?</summary>
    public bool IsReady(int id) => EntryOf(id).Done.IsSet;

    /// <summary>Its built hook has run (its art drawn), or there was nothing to draw: no hook, or no ship built.</summary>
    public bool IsDrawn(int id) => EntryOf(id).Drawn.IsSet;

    /// <summary>The class's drawing goes before those not preferred (the player's side's art first).</summary>
    public void Prefer(int id)
    {
        lock (gate)
        {
            var e = EntryOf(id);
            if (e.First)
                return;
            e.First = true;
            if (e.Ship != null)
                drawFirst.Enqueue(id);
        }
    }

    /// <summary>The class, waiting for its build if it hasn't finished; null if the design didn't build (see
    /// <see cref="ErrorOf"/>).</summary>
    public ShipClass? Get(int id)
    {
        var e = EntryOf(id);
        Wait(e.Done);
        return e.Class;
    }

    /// <summary>Blocks on a build or a drawing with the builders at Normal: below normal, beside other work filling
    /// every core, they ran only on the scheduler's starvation boosts, and a waiter at Normal waited minutes on them (a
    /// priority inversion: the Sim suite's "hangs" at 0% CPU, docs/battle/bugs.md).</summary>
    void Wait(ManualResetEventSlim done)
    {
        if (done.IsSet)
            return;
        lock (gate)
            if (waiters++ == 0)
                SetPriority(ThreadPriority.Normal);
        try
        {
            done.Wait();
        }
        finally
        {
            lock (gate)
                if (--waiters == 0)
                    SetPriority(ThreadPriority.BelowNormal);
        }
    }

    /// <summary>The builders' priority, those alive and those to come (under the gate).</summary>
    void SetPriority(ThreadPriority p)
    {
        priority = p;
        foreach (var t in running)
            t.Priority = p;
    }

    /// <summary>Starts builders for the work queued, up to the active count (under the gate). One too many finds no
    /// work and leaves; closing, the threads alive drain the queues (whoever queues a job is one of them).</summary>
    void Spawn()
    {
        if (closing)
            return;
        for (int n = Math.Min(active - running.Count, builds.Count + finishes.Count + drawFirst.Count + drawLater.Count); n > 0; n--)
        {
            var t = new Thread(Work) { Name = $"Class builder {named++}", IsBackground = true, Priority = priority };
            running.Add(t);
            t.Start();
        }
    }

    /// <summary>The class if it's ready, else null, without waiting.</summary>
    public ShipClass? TryGet(int id)
    {
        var e = EntryOf(id);
        return e.Done.IsSet ? e.Class : null;
    }

    public string? ErrorOf(int id) => EntryOf(id).Error;

    /// <summary>What a class's build took (zeros until it's built, or for one added already compiled; the hook's once
    /// it's drawn).</summary>
    public ClassTimings TimingsOf(int id) => EntryOf(id).Timings;

    /// <summary>A class's name if it's built, else null.</summary>
    public string? NameOf(int id) => TryGet(id)?.Name;

    /// <summary>Blocks until every request so far is built or failed, and drawn.</summary>
    public void WaitAll()
    {
        int n = Count;
        for (int i = 0; i < n; i++)
            Wait(EntryOf(i).Drawn);
    }

    public void Acquire(int id)
    {
        lock (gate)
            EntryOf(id).Refs++;
    }

    public void Release(int id)
    {
        lock (gate)
        {
            var e = EntryOf(id);
            if (e.Refs == 0)
                throw new InvalidOperationException($"class {id} released more than acquired");
            e.Refs--;
        }
    }

    public int RefsOf(int id)
    {
        lock (gate)
            return EntryOf(id).Refs;
    }

    /// <summary>The ids nothing holds: what may be freed.</summary>
    public List<int> Unused()
    {
        lock (gate)
            return [.. Enumerable.Range(0, entries.Length).Where(i => entries[i].Refs == 0 && entries[i].Drawn.IsSet)];
    }

    Entry EntryOf(int id)
    {
        var all = entries;
        return id >= 0 && id < all.Length ? all[id] : throw new ArgumentOutOfRangeException(nameof(id), $"no class {id}");
    }

    /// <summary>A builder's next job, under the gate: a build if one waits, else the rest of a drawing held, else a drawing (its ship handed over); false
    /// when there's none, or when more threads run than may take work (one let go after its job), unless closing.</summary>
    bool Next(out int id, out Ship? draw, out Action? rest)
    {
        (draw, rest) = (null, null);
        id = -1;
        if (running.Count > active && !closing)
            return false;
        if (builds.TryDequeue(out id))
            return true;
        if (finishes.TryDequeue(out var f))
        {
            (id, rest) = f;
            return true;
        }
        while (drawFirst.TryDequeue(out id) || drawLater.TryDequeue(out id))
            if (EntryOf(id).Ship is { } ship)   // else drawn from its other place in the queues
            {
                (draw, EntryOf(id).Ship) = (ship, null);
                return true;
            }
        return false;
    }

    void Work()
    {
        while (true)
        {
            int id;
            Ship? draw;
            Action? rest;
            lock (gate)
                if (!Next(out id, out draw, out rest))
                {
                    running.Remove(Thread.CurrentThread);   // under the gate: a job queued after this starts another
                    return;
                }
            if (rest != null)
                Finish(id, EntryOf(id), rest);
            else if (draw != null)
                Draw(id, EntryOf(id), draw);
            else
                Build(id, EntryOf(id));
        }
    }

    void Build(int id, Entry e)
    {
        if (e.Done.IsSet)
        {
            Redraw(id, e);
            return;
        }
        if (closing)
        {
            e.Error = "the registry closed before it was built";   // what's queued at Dispose isn't built
            e.Design = null;
            e.Done.Set();
            e.Drawn.Set();
            return;
        }
        Ship? ship = null;
        try
        {
            var design = e.Design!;
            if (ShipDesign.Validate(design, limits: false) is { Count: > 0 } errs)
                e.Error = "invalid design: " + string.Join("; ", errs);
            else
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                ship = ShipDesign.Build(design);
                long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
                try
                {
                    e.Class = ShipClassCompiler.Compile(ship);
                }
                catch (ShipCompileException x)
                {
                    e.Error = x.Message;
                }
                long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
                double f = System.Diagnostics.Stopwatch.Frequency;
                e.Timings = new ClassTimings((t1 - t0) / f, (t2 - t1) / f, 0);
            }
        }
        catch (Exception x)
        {
            e.Error ??= $"{x.GetType().Name}: {x.Message}";
        }
        lock (gate)   // with the art asked for: a request after this sees the class done and builds again for it
        {
            bool draws = ship != null && Built != null && e.Art;
            if (draws)
            {
                e.Ship = ship;
                (e.First ? drawFirst : drawLater).Enqueue(id);
                Spawn();
            }
            if (draws || e.Class == null || e.Art)
                e.Design = null;
            e.Done.Set();   // the class, before its art
            if (!draws)
                e.Drawn.Set();
        }
    }

    /// <summary>A class built without its art, built again now that its art is asked for: the ship to the drawing.</summary>
    void Redraw(int id, Entry e)
    {
        Ship? ship = null;
        try
        {
            if (!closing)
                ship = ShipDesign.Build(e.Design!);
        }
        catch (Exception x)
        {
            Console.Error.WriteLine($"class registry: {id} didn't build again for its art: {x.Message}");
        }
        lock (gate)
        {
            e.Design = null;
            if (ship != null)
            {
                e.Ship = ship;
                (e.First ? drawFirst : drawLater).Enqueue(id);
                Spawn();
            }
            else
                e.Drawn.Set();
        }
    }

    void Draw(int id, Entry e, Ship ship)
    {
        lock (gate)
            e.Holds = false;
        bool done = closing || Timed(id, e, () => Built?.Invoke(id, ship, e.Class));   // closing: let go undrawn
        lock (gate)
        {
            if (e.Holds && (done || e.Held == null))
                return;   // the rest of it to come, or come already: drawn after that
            e.Held = null;   // failed: nothing more to come of it
        }
        e.Drawn.Set();
    }

    void Finish(int id, Entry e, Action rest)
    {
        if (!closing)
            Timed(id, e, rest);
        e.Drawn.Set();
    }

    /// <summary>A drawing or its rest, its time added to the class's; false if it failed (the art's failure, not the class's).</summary>
    bool Timed(int id, Entry e, Action work)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        bool done = true;
        try
        {
            work();
        }
        catch (Exception x)
        {
            Console.Error.WriteLine($"class registry: the built hook failed on {id}: {x}");
            done = false;
        }
        lock (gate)
            e.Timings = e.Timings with { Hook = e.Timings.Hook + (System.Diagnostics.Stopwatch.GetTimestamp() - t0) / (double)System.Diagnostics.Stopwatch.Frequency };
        return done;
    }

    /// <summary>Waits for the jobs in flight; the builds still queued are let go unbuilt (failed, so no waiter hangs),
    /// the drawings undrawn.</summary>
    public void Dispose()
    {
        Thread[] left;
        lock (gate)
        {
            SetPriority(ThreadPriority.Normal);   // waited on to the end: their last jobs and their exits
            closing = true;
            left = [.. running];
        }
        foreach (var t in left)
            t.Join();
    }
}
