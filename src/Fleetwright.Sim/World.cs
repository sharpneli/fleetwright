using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;
using Fleetwright.Sim.Ships;

namespace Fleetwright.Sim;

/// <summary>The world: the one root of the sim (docs/world/architecture.md). It holds the clock, the asked speed, the
/// event queue and its systems, takes commands in and fills snapshots out. It doesn't know how it's used: an exe with
/// a map, a headless test or a server all drive it the same way, from one thread at a time (<see cref="SimHost"/> is
/// the threaded host).
/// <para><b>Where the clock may rest:</b> at R only when every event before R has run and none at or after R has. So
/// a command always lands on a clean boundary, and advancing to t1 and then t2 is exactly advancing to t2: where a
/// host happens to stop never changes the world. A replay is "advance to each command's stamp, apply it".</para>
/// <para><b>The speed is the world's:</b> asked speed and pause are state, changed by commands. A host only says how
/// much real time passed (<see cref="Elapse"/>); the world turns that into its target, capped so a slow sim drops the
/// achieved speed instead of building a backlog. A system can drop the speed at the exact moment of an event
/// (<see cref="Halt"/>).</para></summary>
public sealed class World
{
    readonly List<IWorldSystem> systems = [];
    readonly List<int> systemProbes = [];   // each system's events, timed (Probes)
    readonly int commandsProbe, fillProbe;
    readonly Scheduler scheduler;
    readonly List<StampedCommand> log;
    double targetMs;

    public SimSettings Settings { get; }
    public ulong Seed { get; }

    /// <summary>The land, as the sim asks it (docs/world/terrain-plan.md): the 1:10M <see cref="Land"/> and its index.
    /// Null in a world of water (headless tests that don't need it, or must cross where land would be).</summary>
    public Shore? Shore { get; }

    /// <summary>The clock: every event before it has run, none at or after it.</summary>
    public WorldTime Time { get; private set; }

    /// <summary>How far the world may advance now; never behind <see cref="Time"/>.</summary>
    public WorldTime Target => new((long)Math.Floor(targetMs));

    /// <summary>The asked speed, game seconds per real second.</summary>
    public double Speed { get; private set; } = 1;

    /// <summary>A tier held whatever the speed asked, set with the speed by one command, so a ship never crosses tiers
    /// and back; a speed asked without it lets go.
    /// <list type="bullet">
    /// <item><b>Fine</b> (docs/map-ui/input.md, § held): the clock runs as fast as it's asked (the top, as fast as the
    /// sim can) while the tiers and the rails go by the fine tier's top, so the world is the one 240× makes. A halt to a
    /// speed lets go.</item>
    /// <item><b>Coarse</b> (docs/battle/coarse.md, the step mode): the clock as slow as it's asked while the tiers and
    /// the rails go by the coarse tier's bottom (<see cref="SimSettings.CoarseMinSpeed"/>), so the world at 20× held is
    /// the one 241× makes, a minute watched in 3 s. A halt to a speed keeps it: an encounter's rule slows a coarse world,
    /// never takes it fine.</item>
    /// </list></summary>
    public ClockHold Held { get; private set; }

    /// <summary>The fine tier held (<see cref="Held"/>).</summary>
    public bool FineHeld => Held == ClockHold.Fine;

    /// <summary>The coarse tier held (<see cref="Held"/>): the step mode's.</summary>
    public bool CoarseHeld => Held == ClockHold.Coarse;

    /// <summary>A step (<see cref="Command.Step"/>, docs/battle/coarse.md): the coarse step boundary it runs to, pausing
    /// once that moment's events have run (the AI has thought, the look is in), -1 with none. A speed asked, or a halt
    /// that pauses (an encounter's rule), ends it early; a pause and a resume carry it on.</summary>
    public long StepEndMs { get; private set; } = -1;

    /// <summary>A run (⇧Space, docs/map-ui/input.md T1): the speed the clock drops back to at the first thing that matters
    /// (<see cref="Matters"/>, an encounter rule's), 0 with none. Set with the speed by one command; a speed asked
    /// without it, or a halt to a speed, ends it.</summary>
    public double RunBack { get; private set; }

    /// <summary>The speed the tiers and the rails go by: the asked one; held fine, at most the fine tier's top (just
    /// under <see cref="SimSettings.CoarseMinSpeed"/>); held coarse, at least the coarse tier's bottom.</summary>
    public double TierSpeed => Held switch
    {
        ClockHold.Fine => Math.Min(Speed, Math.BitDecrement(Settings.CoarseMinSpeed)),
        ClockHold.Coarse => Math.Max(Speed, Settings.CoarseMinSpeed),
        _ => Speed,
    };

    /// <summary>Whether the coarse tier runs: <see cref="TierSpeed"/> at <see cref="SimSettings.CoarseMinSpeed"/> or more.</summary>
    public bool Coarse => TierSpeed >= Settings.CoarseMinSpeed;

    public bool Paused { get; private set; }

    /// <summary>Every command applied, with the time it took effect.</summary>
    public IReadOnlyList<StampedCommand> CommandLog => log;

    public int PendingEvents => scheduler.Count;

    /// <summary>Where the sim thread's time goes (docs/battle/plan.md step 2.7b): each system's events, the commands, the
    /// snapshot's fill, and the parts systems time inside themselves. Only measures; the world never reads it.</summary>
    public Probes Probes { get; } = new();

    /// <summary>The workers the systems' per-item passes go wide on (docs/battle/workers.md): the host's, set before the
    /// world's thread starts (never while it runs) and disposed by whoever made them; inline by default. Never the
    /// world's state: the same world on any count.</summary>
    public Workers Workers { get; set; } = Workers.Inline;

    /// <param name="classes">Where ship classes come from; a registry of its own if none (it's shared when the app's
    /// art draws from the same builds).</param>
    /// <param name="shore">The land (immutable, so the map shares it); none for a world of water.</param>
    public World(WorldTime start, ulong seed, SimSettings? settings = null, ShipClassRegistry? classes = null, Shore? shore = null)
    {
        Settings = settings ?? SimSettings.Default;
        Shore = shore;
        Seed = seed;
        Time = start;
        targetMs = start.Ms;
        scheduler = new Scheduler(Settings.EventCapacity);
        log = new List<StampedCommand>(Settings.CommandLogCapacity);
        commandsProbe = Probes.Register("Commands");
        fillProbe = Probes.Register("Snapshot fill");
        weather = new UniformWeather(new WeatherHere(Settings.DefaultVisibilityM, Settings.DefaultWindFromDeg, Settings.DefaultWindMs));
        Sea = new RollSea(new SeaSpectrum(SeaState.Of(weather.Here)));
        Reach = new SightReach(Settings);
        Encounters = new Encounters(Settings, Relations, Reach);
        Types = new ShipTypes(Settings);
        Sightings = new Sightings(Settings, Relations, Encounters, Reach, Types, seed, Probes);
        Ships = new ShipSystem(Settings, classes ?? new ShipClassRegistry(1), Probes, Relations, Encounters, Sightings, Types) { Reach = Reach };
        Sightings.Registry = Ships.Registry;
        Register(Ships);
        Groups = new GroupSystem { Store = Ships.Store };
        Register(Groups);
        ShipIndex = new ShipIndex(Ships, Settings);
        CombatLog = new CombatLog(Settings.CombatLogCapacity);
        Shells = new ShellSystem(Settings, Ships, ShipIndex, CombatLog);
        Register(Shells);
        Gunnery = new GunnerySystem(Settings, Ships, Shells, CombatLog, seed);
        Shells.Gunnery = Gunnery;
        Register(Gunnery);
        Damage = new DamageSystem(Settings, Ships, CombatLog, Sightings, seed);
        Shells.Damage = Damage;
        Register(Damage);
        Torpedoes = new TorpedoSystem(Settings, Ships, ShipIndex, CombatLog, seed) { Damage = Damage };
        Register(Torpedoes);
        Smoke = new SmokeSystem(Settings, Probes, seed);
        Register(Smoke);
        Searchlights = new SearchlightSystem(Settings, Ships, Sightings);
        Register(Searchlights);
        StarShells = new StarShellSystem(Settings, Ships, Shells, seed);
        Register(StarShells);
        Challenges = new ChallengeSystem(Settings, Ships);
        Register(Challenges);
        Ships.ClassAdded = cls =>
        {
            if (Reach.Add(cls))
                Ships.ReachGrew(this);
            Shells.Prepare(cls);
            Damage.Prepare(cls);
            Torpedoes.Prepare(cls);
        };
        Ships.LoadoutTaken = Shells.Prepare;
    }

    /// <summary>What a class needs in any world, made before one asks (a scenario's load): any thread, once a class.</summary>
    public static void PrepareClass(ShipClass c)
    {
        ShellSystem.MakeTables(c);
        DamageSystem.MakeShared(c);
    }

    /// <summary>How far the ships at sea can see each other, and so the encounters' and the looks' reach
    /// (docs/battle/fire-control.md F4d).</summary>
    public SightReach Reach { get; }

    /// <summary>The smoke field (docs/battle/smoke.md Z1): always registered seventh (<see cref="SmokeSystem.Id"/>), off
    /// unless <see cref="SimSettings.Smoke"/>.</summary>
    public SmokeSystem Smoke { get; }

    /// <summary>The searchlights in the fight (docs/battle/night.md Q4): always registered eighth
    /// (<see cref="SearchlightSystem.Id"/>).</summary>
    public SearchlightSystem Searchlights { get; }

    /// <summary>Star shell in the fight (docs/battle/night.md Q5): always registered ninth (<see cref="StarShellSystem.Id"/>).</summary>
    public StarShellSystem StarShells { get; }

    /// <summary>The night's challenge (docs/battle/night.md Q6): always registered tenth (<see cref="ChallengeSystem.Id"/>).</summary>
    public ChallengeSystem Challenges { get; }

    /// <summary>Torpedoes running (docs/battle/fighting.md 4.6): always registered sixth (<see cref="TorpedoSystem.Id"/>).</summary>
    public TorpedoSystem Torpedoes { get; }

    /// <summary>Hits and what they do (docs/battle/fighting.md 4.3a): always registered fifth
    /// (<see cref="DamageSystem.Id"/>).</summary>
    public DamageSystem Damage { get; }

    /// <summary>The batteries' fire control and firing (docs/battle/fighting.md 4.2b): always registered fourth
    /// (<see cref="GunnerySystem.Id"/>).</summary>
    public GunnerySystem Gunnery { get; }

    /// <summary>The record of the fighting: who fired, what hit (docs/battle/fighting.md 4.2b).</summary>
    public CombatLog CombatLog { get; }

    /// <summary>The world's index of where its ships are (docs/battle/fighting.md, "One index of where things are").</summary>
    public ShipIndex ShipIndex { get; }

    /// <summary>Shells in flight and their splashes (docs/battle/fighting.md 4.2a): always registered third
    /// (<see cref="ShellSystem.Id"/>).</summary>
    public ShellSystem Shells { get; }

    /// <summary>How the sides stand: war or peace (docs/battle/plan.md step 3.1a).</summary>
    public Relations Relations { get; } = new();

    /// <summary>The weather (docs/battle/plan.md step 3.2b): one for the world for now, set by a command.</summary>
    public IWeather Weather => weather;
    UniformWeather weather;

    /// <summary>The weather's sea as the ships roll in it (docs/battle/balance.md BL1a; <see cref="Roll"/>): built when the
    /// weather is set, read on any thread.</summary>
    public RollSea Sea { get; private set; }

    /// <summary>The side the player commands, -1 for none (docs/battle/plan.md step 3.1c).</summary>
    public int PlayerSide { get; private set; } = -1;

    /// <summary>What the clock does when an encounter opens, by the player's rules (step 3.1c).</summary>
    public Interest Interest { get; } = new();

    /// <summary>Every navy's picture, and the looks that feed them (docs/battle/plan.md step 3.2d).</summary>
    public Sightings Sightings { get; }

    /// <summary>What a class is reported as by type, against the ships in this world (capital ship, cruiser, ...).</summary>
    public ShipTypes Types { get; }

    /// <summary>The lights at sea that light what's near them (docs/battle/night.md Q2), gathered at each look.</summary>
    public Lights Lights { get; } = new();

    /// <summary>The encounters: ships of sides at war near each other (docs/battle/plan.md step 3.1b).</summary>
    public Encounters Encounters { get; }

    /// <summary>The world's groups: always registered second (<see cref="GroupSystem.Id"/>).</summary>
    public GroupSystem Groups { get; }

    /// <summary>The world's ships: always registered first (<see cref="ShipSystem.Id"/>).</summary>
    public ShipSystem Ships { get; }

    /// <summary>Adds a system; its id (from 1, in the order registered) goes on its events and commands. A replay
    /// registers the same systems in the same order.</summary>
    public byte Register(IWorldSystem system)
    {
        if (systems.Count == byte.MaxValue)
            throw new InvalidOperationException("too many systems");
        systems.Add(system);
        systemProbes.Add(Probes.Register(system.GetType().Name));
        return (byte)systems.Count;
    }

    /// <summary>The seeded stream named for a system.</summary>
    public RandomStream Stream(string name) => RandomStream.Named(Seed, name);

    /// <summary>Schedules an event, now or later; never in the past.</summary>
    public void Schedule(WorldTime time, EventTier tier, int entity, byte system, ushort code, int generation = 0, long a = 0)
    {
        if (time < Time)
            throw new ArgumentException($"event at {time} is before the clock, {Time}");
        if (system == 0 || system > systems.Count)
            throw new ArgumentException($"no system {system}");
        scheduler.Push(time, tier, entity, system, code, generation, a);
    }

    /// <summary>Tells every system that ships came off rails (<see cref="IWorldSystem.OffRails"/>).</summary>
    internal void OffRails()
    {
        foreach (var s in systems)
            s.OffRails(this);
    }

    /// <summary>Applies a command at the current time and logs it: an input from outside (a player, a host).</summary>
    public void Apply(in Command c)
    {
        long t = Probes.Now;
        log.Add(new StampedCommand(Time, c));
        Run(in c);
        Probes.Add(commandsProbe, t);
    }

    /// <summary>Applies a command the sim gave itself (an AI's order to its ship), by the same path as
    /// <see cref="Apply"/> but not logged: a replay runs the same AI and gives it again.</summary>
    public void Issue(in Command c)
    {
        if (c.System == 0)
            throw new ArgumentException("the world's own commands come from outside");
        if (Thinking)
            throw new InvalidOperationException($"a command to system {c.System} issued while the AI thinks: a think's orders go to its outbox");
        Run(in c);
    }

    /// <summary>Set while the AI thinks (docs/battle/workers.md W9): a think takes the world in and gives orders out,
    /// through its outbox, applied after it; a command issued straight to the world meanwhile is an error.</summary>
    public bool Thinking { get; set; }

    void Run(in Command c)
    {
        Ships.Store.NowMs = Time.Ms;
        if (c.System != 0)
        {
            SystemOf(c.System).Apply(this, in c);
            foreach (var s in systems)
                s.Applied(this, in c);
            return;
        }
        switch ((WorldCommand)c.Code)
        {
            case WorldCommand.SetSpeed:
                if (c.A is < 0 or > (long)ClockHold.Coarse)
                    throw new ArgumentException($"no clock hold {c.A}");
                Speed = Math.Clamp(c.X, Settings.MinSpeed, Settings.MaxSpeed);
                Held = (ClockHold)c.A;
                RunBack = c.Y > 0 ? Math.Clamp(c.Y, Settings.MinSpeed, Settings.MaxSpeed) : 0;
                StepEndMs = -1;
                targetMs = Math.Min(targetMs, Time.Ms + MaxLagMs);
                Ships.SpeedChanged(this);   // the speed picks the tier
                break;
            case WorldCommand.Step:
                Speed = Math.Clamp(c.X, Settings.MinSpeed, Settings.MaxSpeed);
                (Held, RunBack, Paused) = (ClockHold.Coarse, 0, false);
                StepEndMs = (Time.Ms / Settings.CoarseStepMs + 1) * Settings.CoarseStepMs;
                targetMs = Time.Ms;
                Ships.SpeedChanged(this);
                break;
            case WorldCommand.Pause:
                Paused = true;
                targetMs = Time.Ms;
                break;
            case WorldCommand.Resume:
                Paused = false;
                targetMs = Time.Ms;
                break;
            case WorldCommand.SetRelation:
                if (c.Entity is < 0 or > byte.MaxValue || c.B is < 0 or > byte.MaxValue || c.A is < 0 or > (long)Relation.Peace)
                    throw new ArgumentException($"no relation {c.A} between sides {c.Entity} and {c.B}");
                if (Relations.Set((byte)c.Entity, (byte)c.B, (Relation)c.A))
                    Ships.RelationsChanged(this);
                break;
            case WorldCommand.SetWeather:
                if (!(c.X > 0) || !(c.Y >= 0) || c.A < 0 || c.A / 1_000_000 > 1000 || c.Entity is < 0 or > 1000)
                    throw new ArgumentException($"no weather of {c.X} m visibility, {c.Y} m/s wind, {c.A / 1_000_000 / 10.0}% cloud and {c.Entity / 10.0}% glow");
                weather = new UniformWeather(weather.Here with
                {
                    VisibilityM = c.X, WindFromDeg = c.A % 1_000_000 / 1000.0, WindMs = c.Y, AirOverSeaK = c.B / 1000.0, Cloud = c.A / 1_000_000 / 1000.0,
                    Phosphorescence = c.Entity / 1000.0,
                });
                Sea = new RollSea(new SeaSpectrum(SeaState.Of(weather.Here)));
                break;
            case WorldCommand.SetSea:
                if (!(c.X >= 0 && c.X <= 30) || !(c.Y >= 2 && c.Y <= 30) || c.Entity is < -1 or >= 360_000)
                    throw new ArgumentException($"no swell of {c.X} m at {c.Y} s from {c.Entity / 1000.0}°");
                weather = new UniformWeather(weather.Here with { SwellHsM = c.X, SwellTpS = c.Y, SwellFromDeg = c.Entity < 0 ? double.NaN : c.Entity / 1000.0 });
                Sea = new RollSea(new SeaSpectrum(SeaState.Of(weather.Here)));
                break;
            case WorldCommand.SetPlayerSide:
                if (c.Entity is < -1 or > byte.MaxValue)
                    throw new ArgumentException($"no side {c.Entity}");
                PlayerSide = c.Entity;
                break;
            case WorldCommand.SetInterest:
                if (c.Entity is < 0 or > (int)InterestKind.Others || c.A is < 0 or > (long)InterestAction.Slow || !(c.X > 0))
                    throw new ArgumentException($"no interest rule {c.Entity}: {c.A} at {c.X}");
                Interest.Set((InterestKind)c.Entity, new InterestRule((InterestAction)c.A, c.X));
                break;
            default:
                throw new ArgumentException($"unknown world command {c.Code}");
        }
    }

    /// <summary>The host's real time passing: moves the target on at the asked speed, at most
    /// <see cref="SimSettings.MaxLagRealSeconds"/> of it ahead of the clock.</summary>
    public void Elapse(double realSeconds)
    {
        if (Paused || !(realSeconds > 0))
            return;
        targetMs = Math.Min(targetMs + realSeconds * 1000 * Speed, Time.Ms + MaxLagMs);
        if (StepEndMs >= 0)
            targetMs = Math.Min(targetMs, StepEndMs + 1);
    }

    /// <summary>Sets the target directly, ignoring the speed: for replays and tests. A host uses
    /// <see cref="Elapse"/>.</summary>
    public void SetTarget(WorldTime target)
    {
        if (target < Time)
            throw new ArgumentException($"target {target} is before the clock, {Time}");
        targetMs = StepEndMs >= 0 ? Math.Min(target.Ms, StepEndMs + 1) : target.Ms;   // a step pauses at its end, as a halt
    }

    /// <summary>From an event's handler: drop the speed here. The other events at this moment still run, and the
    /// clock rests 1 ms after it, paused or at a new speed. A new speed lets the fine tier's hold go, never the coarse
    /// tier's (<see cref="Held"/>); a pause ends a step (<see cref="StepEndMs"/>).</summary>
    public void Halt(bool pause, double? speed = null)
    {
        if (speed is double s)
        {
            Speed = Math.Clamp(s, Settings.MinSpeed, Settings.MaxSpeed);
            RunBack = 0;
            if (FineHeld)
                Held = ClockHold.None;
            Ships.SpeedChanged(this);
        }
        if (pause)
            StepEndMs = -1;
        Paused |= pause;
        targetMs = Math.Min(targetMs, Time.Ms + 1);
    }

    /// <summary>From an event's handler: something the player wants to know happened (a task they gave by hand ended):
    /// a run drops back to its speed here, as <see cref="Halt"/>; without a run, nothing.</summary>
    public void Matters()
    {
        if (Thinking)
            throw new InvalidOperationException("the player told something while the AI thinks: a think's reports go to its outbox");
        if (RunBack > 0)
            Halt(pause: false, RunBack);
    }

    /// <summary>Runs events toward the target, at most about <paramref name="maxEvents"/> of them, and stopping once the
    /// wall clock passes <paramref name="deadline"/> (a <see cref="System.Diagnostics.Stopwatch"/> timestamp: the host's
    /// next snapshot is due, so a slow stretch can't hold the screen's snapshots back). Either way the events of the last
    /// moment run are finished, so the clock rests on a boundary and where it stops changes nothing the world does. True
    /// when the clock reached the target.</summary>
    public bool Advance(int maxEvents = int.MaxValue, long deadline = long.MaxValue)
    {
        int n = 0;
        long last = long.MinValue;
        while (scheduler.Count > 0)
        {
            long next = scheduler.Peek().Time.Ms;
            if (next >= Target.Ms)
                break;
            // a deadline cuts only after a moment has run (n > 0): each call makes progress, however late it starts
            if (next > last && (n >= maxEvents || n > 0 && deadline != long.MaxValue && System.Diagnostics.Stopwatch.GetTimestamp() >= deadline))
            {
                Time = new WorldTime(next);
                return false;
            }
            var e = scheduler.Pop();
            Time = e.Time;
            Ships.Store.NowMs = Time.Ms;
            last = e.Time.Ms;
            long t = Probes.Now;
            SystemOf(e.System).Handle(this, in e);
            Probes.Add(systemProbes[e.System - 1], t);
            n++;
        }
        Time = Target;
        Ships.Store.NowMs = Time.Ms;
        if (StepEndMs >= 0 && Time.Ms > StepEndMs)
        {
            // the step's boundary run with its moment's events: paused 1 ms after it, as a halt there would
            StepEndMs = -1;
            Paused = true;
            targetMs = Time.Ms;
        }
        return true;
    }

    /// <summary>Sets the target and runs to it, on through any halt (<see cref="Halt"/>: the pause or the slower speed
    /// stays, for a host that paces by them; headless runs and tests go where they're sent).</summary>
    public void AdvanceTo(WorldTime target)
    {
        SetTarget(target);
        while (Advance() && Time < target)
            SetTarget(target);
    }

    /// <summary>Fills the world's part of a snapshot; allocates nothing. The player's view (the enemy only as their
    /// navy's contacts), or with <paramref name="truth"/> every ship (a dev's view: the host's choice, never world state,
    /// so nothing in the sim can depend on it).</summary>
    public void Fill(Snapshot s, bool truth = false)
    {
        long t = Probes.Now;
        Ships.Store.NowMs = Time.Ms;
        s.Time = Time;
        s.Target = Target;
        s.Sun = Sun.Direction(Time);
        s.Speed = Speed;
        s.Held = Held;
        s.StepEndMs = StepEndMs;
        s.RunBack = RunBack;
        s.Paused = Paused;
        s.PlayerSide = PlayerSide;
        s.Truth = truth;
        for (int side = 0; side < 256; side++)
            s.ShownSides[side] = truth || PlayerSide < 0 || !Relations.Hostile((byte)PlayerSide, (byte)side);
        Ships.Fill(s.Ships, s.ShownSides);
        Sightings.Fill(s.Contacts, PlayerSide, Time.Ms, Ships.Registry);
        Ships.FillSighted(s.Sighted, s.Fading, s.Contacts, s.ShownSides, Time.Ms);
        s.Weather = weather.Here;
        s.InterestOwn = Interest[InterestKind.Own];
        s.InterestOthers = Interest[InterestKind.Others];
        Encounters.Fill(s.Encounters);
        foreach (var sys in systems)
            if (sys != Ships)
                sys.Fill(s);
        Probes.Add(fillProbe, t);
    }

    /// <summary>A hash of all the world's state (not the target, which is the host's pacing, nor the log).</summary>
    /// <summary>The state hash's parts, each system's and the world's own sections (a determinism hunt's: which part first
    /// differs between two runs; docs/battle/workers.md W13).</summary>
    public IEnumerable<(string Part, ulong Hash)> HashParts()
    {
        var h = new StateHash();
        Encounters.Hash(ref h);
        yield return ("encounters", h.Value);
        h = new StateHash();
        Sightings.Hash(ref h);
        yield return ("sightings", h.Value);
        h = new StateHash();
        scheduler.Hash(ref h);
        yield return ("scheduler", h.Value);
        foreach (var s in systems)
        {
            h = new StateHash();
            s.Hash(ref h);
            yield return (s.GetType().Name, h.Value);
        }
    }

    public ulong ComputeHash()
    {
        var h = new StateHash();
        h.Add(Seed);
        h.Add(Time.Ms);
        h.Add(Speed);
        h.Add((int)Held);   // as the bool it was, with none or fine
        h.Add(RunBack);
        if (StepEndMs >= 0)
            h.Add(StepEndMs);
        h.Add(Paused);
        Relations.Hash(ref h);
        h.Add(PlayerSide);
        h.Add(weather.Here.VisibilityM);
        h.Add(weather.Here.WindFromDeg);
        h.Add(weather.Here.WindMs);
        h.Add(weather.Here.AirOverSeaK);
        if (weather.Here.Cloud != 0)
            h.Add(weather.Here.Cloud);   // (only when set: the hashes of clear worlds as they were)
        Interest.Hash(ref h);
        Encounters.Hash(ref h);
        Sightings.Hash(ref h);
        scheduler.Hash(ref h);
        foreach (var s in systems)
            s.Hash(ref h);
        return h.Value;
    }

    double MaxLagMs => Settings.MaxLagRealSeconds * 1000 * Speed;

    IWorldSystem SystemOf(byte id) =>
        id >= 1 && id <= systems.Count ? systems[id - 1] : throw new InvalidOperationException($"no system {id}");
}
