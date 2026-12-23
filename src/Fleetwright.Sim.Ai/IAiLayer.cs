using Fleetwright.Sim.Ai.Knowledge;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;

namespace Fleetwright.Sim.Ai;

/// <summary>One layer of the chain of command (docs/battle/plan.md steps 2.3b and 2.6): captains (a ship each) and
/// admirals (a group each) now; admiralties (a navy each) later, each in a folder of its own. A layer thinks at its own
/// rate, on a grid of world time; layers above think first at a shared moment, so an admiral's new directive reaches
/// his captains the same second. A layer orders only the one below it, by the same unit orders the player gives
/// (<see cref="UnitOrders"/>, through <see cref="AiContext.Issue"/>); captains alone order the helm
/// (<see cref="HelmOrders"/>). Nothing it does allocates, and all its state goes in the hash.</summary>
public interface IAiLayer
{
    /// <summary>How often it thinks now, ms of world time: its own period while any ship it watches is on the fine
    /// tick, the coarse step while any is coarse (it decides once a step there), <see cref="SimSettings.AiRailsPeriodMs"/>
    /// while they're all on rails (nothing about them changes but by events, and thinking every second would cap the
    /// clock).</summary>
    int PeriodMs(in AiContext ctx);

    /// <summary>Anything for it to watch: while false its ticks stop, so a world of ships on plain orders stays free.</summary>
    bool Active { get; }

    /// <summary>Its own period, ms of world time: while <see cref="PeriodMs"/> is this, each unit thinks at a phase of its
    /// own within it (docs/battle/workers.md W12), a tick of the ship clock a think.</summary>
    int OwnPeriodMs(SimSettings s);

    /// <summary>How many ticks after the slot given till one whose slot is a unit's phase, while its thinks are spread over
    /// its period: 0 unless a layer has so few units that most ticks are nobody's (the commanders').</summary>
    int TicksToNext(int slot, int slots) => 0;

    void Think(in AiContext ctx);

    /// <summary>An order to one of this layer's units, from the player or the layer above, as a command.</summary>
    void Order(in AiContext ctx, in Command c);

    void Hash(ref StateHash h);

    /// <summary>Its part of the snapshot, per ship and per group, after the world's.</summary>
    void Fill(Snapshot s);
}

/// <summary>What a layer thinks with: the time, the settings, its own ships (it knows them fully), the picture of
/// everything else, and the ways to give orders. A think's context has an outbox (docs/battle/workers.md W9): its
/// orders go there and are applied after it; any other context's are applied at once. A think spread over its period's
/// ticks (W12) has the tick's slot: only the units whose phase it is think.</summary>
public readonly ref struct AiContext(World world, IPicture picture, byte system, Outbox? outbox = null, int slot = -1, int slots = 0)
{
    public World World { get; } = world;
    public long NowMs => World.Time.Ms;
    public SimSettings Settings => World.Settings;
    public ShipStore Ships => World.Ships.Store;
    public GroupSystem Groups => World.Groups;
    public IPicture Picture { get; } = picture;

    /// <summary>Orders to units, for the layer below (<see cref="Issue"/> them).</summary>
    public UnitOrders Orders => new(System);

    /// <summary>The AI system's id (its commands').</summary>
    public byte System { get; } = system;

    /// <summary>A captain's orders to his ship's helm and engines.</summary>
    public HelmOrders Helm => new(World, Outbox);

    /// <summary>Where a think's orders go (null: applied at once).</summary>
    public Outbox? Outbox { get; } = outbox;

    /// <summary>The tick's slot of its period's (-1: every unit thinks), and how many there are.</summary>
    public int Slot { get; } = slot;
    public int Slots { get; } = slots;

    /// <summary>Whether a unit (by its id: a ship's entity, a group's, a side) thinks now: at its phase, its id's slot of the
    /// period's ticks (docs/battle/workers.md W12). Ids come in order, so a squadron's ships think on ticks one after
    /// another and the slots stay even.</summary>
    public bool Due(int id) => Slot < 0 || Phase(id, Slots) == Slot;

    /// <summary>A unit's phase of its period's ticks.</summary>
    public static int Phase(int id, int slots) => (id % slots + slots) % slots;

    /// <summary>Gives an order the sim made itself, by the path the player's take, not logged: into the think's outbox,
    /// else applied at once.</summary>
    public void Issue(in Command c)
    {
        if (Outbox != null)
            Outbox.Add(World, c);
        else
            World.Issue(c);
    }

    /// <summary>Tells the player something they want to know happened (<see cref="World.Matters"/>): after the think, by
    /// its outbox, else at once.</summary>
    public void Matters()
    {
        if (Outbox != null)
            Outbox.Matters(World);
        else
            World.Matters();
    }
}

/// <summary>How a captain works his ship: the helm and engine commands of <see cref="ShipSystem"/>, applied by the same
/// path as anyone's but not logged (<see cref="World.Issue"/>), since a replay runs the AI again and it gives them
/// again. Only captains use it: everyone else orders a unit.</summary>
public readonly struct HelmOrders(World world, Outbox? outbox = null)
{
    public void Course(int entity, double headingDeg, double rudderDeg = 0) => Issue(ShipSystem.Course(entity, headingDeg, rudderDeg));
    public void Speed(int entity, double kn) => Issue(ShipSystem.Speed(entity, kn));
    public void ClearRoute(int entity) => Issue(ShipSystem.ClearRoute(entity));
    public void AddWaypoint(int entity, long packedLatLon) => Issue(new Command(ShipSystem.Id, (ushort)ShipCommand.AddWaypoint, entity, A: packedLatLon));
    public void LoopRoute(int entity, bool loop) => Issue(ShipSystem.LoopRoute(entity, loop));
    public void ResumeRoute(int entity) => Issue(ShipSystem.ResumeRoute(entity));

    void Issue(in Command c)
    {
        if (outbox != null)
            outbox.Add(world, c);
        else
            world.Issue(c);
    }
}
