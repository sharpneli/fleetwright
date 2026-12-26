using Fleetwright.Sim.Ai.Admirals;
using Fleetwright.Sim.Ai.Captains;
using Fleetwright.Sim.Ai.Knowledge;
using Fleetwright.Sim.Ai.Tasks;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;

namespace Fleetwright.Sim.Ai.Commanders;

/// <summary>Whether a side has a commander (docs/battle/command.md 5.1d, decisions 4 and 5).</summary>
public enum CommanderMode : byte
{
    /// <summary>No commander: a world told nothing (a dev's, a test's) plays as before him.</summary>
    None,

    /// <summary>On unless it's the player's side: the player's "AI commands" switched off (a scenario gives every side
    /// <see cref="On"/>, decision 14). Watching (no player), every side's on.</summary>
    Auto,

    On,
    Off,
}

/// <summary>How a side's commander sees the battle (docs/battle/command.md "The commander, v0, rule by rule").</summary>
public enum CommanderPhase : byte
{
    None,

    /// <summary>No enemy held: the plan, and idle units given something to do.</summary>
    NoContact,

    /// <summary>An enemy held (a fresh contact): each enemy group closed by the units that can take it on.</summary>
    Contact,

    /// <summary>His units in a fight: as in contact, and his flotillas sent in on an enemy line his heavy units engage.</summary>
    Battle,

    /// <summary>The enemy met and lost (no contact fresh): his main body searches where he was last held.</summary>
    Lost,

    /// <summary>Night, the enemy held, and doctrine avoids action: his heavy units withdrawn from contact, his scouts
    /// keeping in touch, his flotillas sent in by doctrine.</summary>
    Night,

    /// <summary>Declining battle (outmatched) or broken off (his losses): every unit for home, his flotillas sent in to
    /// cover it.</summary>
    Retiring,

    /// <summary>He's given up (the enemy lost, and not found again): every unit for home.</summary>
    Home,
}

/// <summary>Why the commander stands as he does.</summary>
public enum CommanderReason : byte
{
    None,

    /// <summary>His side's matchup against all he holds is under doctrine's bar (with his margin), and he can get away.</summary>
    Outmatched,

    /// <summary>His losses past doctrine's break off share of what he came with.</summary>
    BrokenOff,

    /// <summary>No contact fresh, after he'd met the enemy.</summary>
    LostContact,

    /// <summary>His search where the enemy was last held found nothing.</summary>
    GaveUp,

    /// <summary>Every aim of his side decided, met or lost (docs/battle/aims.md): home, those at their zones staying.</summary>
    AimsDecided,
}

/// <summary>Why the commander gave a unit the task he did (the timeline's, and the UI's reason tag).</summary>
public enum CommanderWhy : byte
{
    None,

    /// <summary>Its task ended and nothing came after it: its role's task with no enemy about.</summary>
    Idle,

    /// <summary>The enemy held: a unit sent to close an enemy group it can take on, with the others sent.</summary>
    Contact,

    /// <summary>A flotilla sent in on an enemy line his heavy units are engaging, its attack worth it.</summary>
    Battle,

    /// <summary>A flotilla's attack over: back into its force's line, or to its screen once its torpedoes are spent.</summary>
    Rejoin,

    /// <summary>The enemy lost: the main body searching where he was last held.</summary>
    Lost,

    /// <summary>The enemy lost and searched for where he was last held: the main body searching across his way home, where
    /// he'd be now making for it.</summary>
    WayHome,

    /// <summary>Home: declining battle with a stronger enemy.</summary>
    Outmatched,

    /// <summary>Home: broken off.</summary>
    BrokenOff,

    /// <summary>Home: given up.</summary>
    GaveUp,

    /// <summary>A flotilla sent in to cover the others breaking off.</summary>
    Cover,

    /// <summary>Night: a heavy unit withdrawn from contact; a flotilla sent in on a heavy enemy in reach.</summary>
    Night,

    /// <summary>A flotilla keeping touch with an enemy he declined by day, for its attack once the night falls
    /// (docs/battle/night.md Q7).</summary>
    AwaitNight,

    /// <summary>For the zone its ships are to reach (docs/battle/aims.md A2), or stopped in it.</summary>
    Reach,

    /// <summary>Home: every aim of his side decided.</summary>
    AimsDecided,

    /// <summary>The fast wing to his line (docs/battle/allocation.md AL5): the line outmatched by the enemy's main body
    /// without it; it goes for his van.</summary>
    Line,

    /// <summary>The fast wing on the enemy main body's van, flanking it rather than joining the line.</summary>
    Flank,

    /// <summary>The fast wing on another enemy group, where it does the most for the least.</summary>
    Wing,

    /// <summary>A flotilla sent to cover the others retiring by long shots at the heavy ships after them
    /// (docs/battle/torpedo-use.md TU7).</summary>
    LongShots,
}

/// <summary>The side's commander (docs/battle/command.md 5.1d), the layer above the tasks: one per side, the C-in-C on
/// the scene. He commands his side's top units (groups that are no force's, ships in no group) by tasks, the same unit
/// orders the player gives (<see cref="OrderSource.Commander"/>), and never anything below them: a force's admiral turns
/// its task into orders for his squadrons. He reads his units' states (their tasks' reports, through the task layer) and
/// his navy's picture, and decides by rules with a margin either way, never by searching ahead.
/// <para><b>Who he commands:</b> a world told nothing has no commanders (<see cref="CommanderMode.None"/>); a scenario
/// gives every side one that's on, the player's too (<see cref="CommanderMode.On"/>; docs/battle/command.md decision 14:
/// no one can steer every squadron of a fleet, so the player takes the ones they want), and a command switches a side's
/// on or off. The player's own order by hand to one of his units (a move, or a task; <see cref="UnitOrders.Hand"/>)
/// takes it from him at once, as an order to a held unit does from its admiral (2.6), never a scenario's opening orders;
/// <see cref="AiCommand.Automate"/> hands it back ("leave it to the admiral") or takes it, on a side whose commander is
/// off too.</para>
/// <para><b>Idle units:</b> a unit on the orders the scenario gave it is on its orders until the enemy's met (they were
/// for the approach); one whose task ended with nothing after it (its plan's run out, <see cref="TaskLayer.Idle"/>), or
/// on its first orders once the enemy's met, is given its role's task (<see cref="IdleTask"/>), so nothing is idle
/// without a reason.</para>
/// <para>Thinks every <see cref="SimSettings.CommanderPeriodMs"/> while any side has a commander. His records are kept
/// in unit order; nothing allocated once grown.</para></summary>
public sealed class CommanderLayer(GroupSystem groups, ShipStore store, SeenContacts seen, Doctrine doctrine) : IAiLayer
{
    /// <summary>Every side's home (set by the AI system): where a lost enemy is making for.</summary>
    internal Homes? Homes { get; set; }

    sealed class SideState
    {
        public CommanderMode Mode;
        public CommanderPhase Phase;
        public CommanderReason Reason;
        public int Target;     // the biggest ship of the gravest enemy group he holds (0: none)
        public double Confidence;   // his side's matchup against all he holds
        public double TargetC;      // his side's matchup against the target's group
        public long LastAt;    // where the target was last held, a packed lat/lon (0: never)
        public long LastMs;    // when it was last fixed there (its contact's last sighting)
        public double LastMps; // and the speed it was held at, m/s
        public double CameT;   // the tonnage he came with (at his first think)
        public int LastTarget;
        public int LastSide = -1;  // the target's side (his home is where he's making for, lost)
        public bool Met, Declined, BrokenOff, Searched, GaveUp;
        public readonly MatchupSide DeclinedFrom = new();   // the gravest enemy he's held since he declined
        public double DeclinedC;    // his side's matchup against it, when he held it
        public long DeclinedMs;     // when he last turned for home (his run's start: its rearguard's draw, balance.md BL5)
    }

    /// <summary>A unit he's given something, or whose switch is set.</summary>
    struct Rec
    {
        public int Unit;
        public sbyte Switch;        // 1 his (handed to him), 0 not (taken by the player), -1 as its side
        public TaskKind Given;      // what he last gave it
        public int Target;
        public CommanderWhy Why;
        public long Ms;
    }

    /// <summary>A top unit at this think.</summary>
    struct Top
    {
        public Unit Unit;
        public byte Side;
        public int Slot;            // its guide's
        public UnitRole Role;
        public double TonnageT;     // its ships'
        public bool Main;           // its side's main body by the allocation (docs/battle/allocation.md AL3)
        public int Group;           // the enemy group it's sent after at this think (-1: none)
        public int Reaching;        // its ships reaching for its side's pursued Reach (docs/battle/aims.md A2)
        public bool Contact;        // any of its ships has an enemy in sight within reach of a fight (InContact)
    }

    readonly SideState?[] sides = new SideState?[256];
    int sideEnd;   // past the last side with a state

    /// <summary>Past the last side that has, or had, a commander.</summary>
    internal int SideEnd => sideEnd;
    Rec[] recs = new Rec[16];
    int count;
    readonly List<Top> tops = new(64);
    readonly List<(int Ship, double AsternM, double AbeamM)> line = new(64);
    // the side being commanded at this think: its state, where its aim has it search for the enemy (docs/battle/aims.md
    // A3, A4: across his way to a zone, or a hunting ground) and the kinds it wants sunk first
    SideState? cur;
    (Zone Zone, bool Way)? hunt;
    bool wanted;

    internal TaskLayer? Tasks { get; set; }
    internal MatchupJudge Judge { get; set; } = null!;
    internal HeldGroups Held { get; set; } = null!;
    internal Roles Roles { get; set; } = null!;
    internal CaptainLayer? Captains { get; set; }
    internal FlotillaAttacks Attacks { get; set; } = null!;
    internal FastWing Wings { get; set; } = null!;

    /// <summary>Worn squadrons merged (set by the AI system).</summary>
    internal Regrouping Regrouper { get; set; } = null!;
    readonly List<int> squadrons = new(16);
    internal AimBook Book { get; set; } = new();

    public bool Active
    {
        get
        {
            foreach (var s in sides)
                if (s is { Mode: not CommanderMode.None })
                    return true;
            return false;
        }
    }

    public int PeriodMs(in AiContext ctx) => ctx.Settings.CommanderPeriodMs;

    public int OwnPeriodMs(SimSettings s) => s.CommanderPeriodMs;

    /// <summary>To the next side's phase: a commander a side, thinking once a minute, isn't looked in on every tick of it
    /// (a million wakes in a Jutland, for 1,700 thinks).</summary>
    public int TicksToNext(int slot, int slots)
    {
        int next = slots;
        for (int side = 0; side < sideEnd; side++)
            if (sides[side] is { Mode: not CommanderMode.None })
                next = Math.Min(next, AiContext.Phase(side - slot, slots));
        return next == slots ? 0 : next;
    }

    /// <summary>A side's commander's mode, and whether he commands now.</summary>
    public CommanderMode ModeOf(int side) => sides[side & 255]?.Mode ?? CommanderMode.None;

    public bool IsOn(int side, int playerSide) => On(sides[side & 255], side, playerSide);

    static bool On(SideState? s, int side, int playerSide) => s?.Mode switch
    {
        CommanderMode.Auto => side != playerSide,
        CommanderMode.On => true,
        _ => false,
    };

    /// <summary>How a side's commander sees the battle, and why.</summary>
    public (CommanderPhase Phase, CommanderReason Reason) PhaseOf(int side) =>
        sides[side & 255] is { } s ? (s.Phase, s.Reason) : (CommanderPhase.None, CommanderReason.None);

    /// <summary>What he last gave a unit, why and when; None if nothing.</summary>
    /// <summary>How his balance stands, for readouts: his side's matchup against all he holds, whether he's declined (and
    /// the matchup he declined at), broken off by his losses, and the tonnage he came with.</summary>
    public (double Confidence, bool Declined, double DeclinedC, bool BrokenOff, double CameT) BalanceOf(int side) =>
        sides[side & 255] is { } s ? (s.Confidence, s.Declined, s.DeclinedC, s.BrokenOff, s.CameT) : default;

    public (TaskKind Given, int Target, CommanderWhy Why, long Ms) GivenOf(Unit u) =>
        Find(u.Id) is int i and >= 0 ? (recs[i].Given, recs[i].Target, recs[i].Why, recs[i].Ms) : (TaskKind.None, 0, CommanderWhy.None, 0);

    /// <summary>How many units he has records of, and the i-th (in unit order): for reports (the play bench's timeline).</summary>
    public int Count => count;

    public (Unit Unit, TaskKind Given, int Target, CommanderWhy Why, long Ms) At(int i) =>
        (new Unit(recs[i].Unit), recs[i].Given, recs[i].Target, recs[i].Why, recs[i].Ms);

    /// <summary>A side's top units as they stand (for reports: "nothing idle"): on a task, home, on the orders the scenario
    /// gave them (never tasked), idle (through with a task, nothing after it), fallen out (their captains').</summary>
    public (int Tasked, int Home, int OnOrders, int Idle, int FallenOut) Census(int side)
    {
        int tasked = 0, home = 0, orders = 0, idle = 0, fallen = 0;
        void Count(Unit u)
        {
            var (kind, state, _) = Tasks!.Of(u);
            if (Home(u))
                home++;
            else if (kind == TaskKind.None)
                orders++;
            else if (Tasks.Idle(u))
                idle++;
            else if (state is TaskState.OnTask or TaskState.Engaged or TaskState.InContact || Tasks.QueuedOf(u) > 0)
                tasked++;
            else
                idle++;
        }
        for (int k = 0; k < groups.Count; k++)
            if (groups[k].Parent == 0 && store.SlotOf(groups.GuideShip(groups[k])) is int slot and >= 0 && store[slot].Side == side)
                Count(Unit.Group(groups[k].GroupId));
        for (int slot = 0; slot < store.Slots; slot++)
        {
            if (!store.IsAlive(slot) || store[slot].Side != side || groups.Of(store[slot].Entity) != null || !Aims.Afloat(store, slot))
                continue;
            if (Captains!.OwnCall(store[slot].Entity))
                fallen++;
            else
                Count(Unit.Ship(store[slot].Entity));
        }
        return (tasked, home, orders, idle, fallen);
    }

    /// <summary>Whether a unit is its side's commander's now: its switch, else its side's.</summary>
    public bool Commands(Unit u, int side, int playerSide)
    {
        var s = sides[side & 255];
        if (s == null || s.Mode == CommanderMode.None)
            return false;
        return Find(u.Id) is int i and >= 0 && recs[i].Switch >= 0 ? recs[i].Switch == 1 : On(s, side, playerSide);
    }

    /// <summary>A side's commander's mode (its command).</summary>
    internal void SetMode(int side, CommanderMode mode)
    {
        var s = sides[side & 255] ??= new SideState();
        sideEnd = Math.Max(sideEnd, (side & 255) + 1);
        s.Mode = mode;
    }

    /// <summary>A unit handed to its commander (1), taken from him (0), or as its side (NaN) (its command).</summary>
    internal void Automate(Unit u, double on)
    {
        ref var r = ref Get(u.Id);
        r.Switch = double.IsNaN(on) ? (sbyte)-1 : on != 0 ? (sbyte)1 : (sbyte)0;
    }

    /// <summary>The player's own order to a unit by hand (a move, or a task): it's the player's, not its commander's.</summary>
    internal void PlayerOrdered(in AiContext ctx, Unit u)
    {
        int lead = u.ShipOf(groups);
        if (store.SlotOf(lead) is not (int slot and >= 0))
            return;
        byte side = store[slot].Side;
        if (Commands(u, side, ctx.World.PlayerSide))
            Get(u.Id).Switch = 0;
    }

    public void Order(in AiContext ctx, in Command c) => throw new InvalidOperationException("the commander takes no unit orders");

    public void Think(in AiContext ctx)
    {
        int player = ctx.World.PlayerSide;
        bool any = false;
        for (int side = 0; side < sides.Length && !any; side++)
            any = sides[side] is { Mode: not CommanderMode.None } && ctx.Due(side);
        if (!any)
            return;   // no side's tick (docs/battle/workers.md W12)
        Book.Update(ctx.World);
        Gather(ctx);
        for (int side = 0; side < sides.Length; side++)
        {
            var s = sides[side];
            if (s == null || s.Mode == CommanderMode.None || !ctx.Due(side))
                continue;
            Command(ctx, s, (byte)side, player);   // his own units only: those of a side he's off for that were handed to him
        }
    }

    /// <summary>Every top unit of every side, its role and its tonnage: groups that are no force's, ships in no group. What's
    /// inside a force is its admiral's (docs/battle/admirals-orders.md O7b): he sends in his own flotillas.</summary>
    void Gather(in AiContext ctx)
    {
        tops.Clear();
        for (int k = 0; k < groups.Count; k++)
        {
            var g = groups[k];
            if (store.SlotOf(groups.GuideShip(g)) is not (int slot and >= 0))
                continue;
            if (g.Parent != 0)
                continue;
            groups.LineOffsets(g, line);
            double tonnage = 0;
            int reaching = 0;
            byte gs = store[slot].Side;
            bool contact = false;
            foreach (var (ship, _, _) in line)
                if (store.SlotOf(ship) is int m and >= 0)
                {
                    tonnage += store[m].Handling.Class.Motion.FullDisplacementT;
                    if (Book.Reaching(gs, ship))
                        reaching++;
                    contact = contact || Sees(ctx, gs, m);
                }
            tops.Add(new Top { Unit = Unit.Group(g.GroupId), Side = gs, Slot = slot, TonnageT = tonnage, Main = Roles.IsMain(Unit.Group(g.GroupId)),
                Role = Roles.Of(Unit.Group(g.GroupId)), Group = -1, Reaching = reaching, Contact = contact });
        }
        for (int slot = 0; slot < store.Slots; slot++)
        {
            if (!store.IsAlive(slot) || groups.Of(store[slot].Entity) != null)
                continue;
            var cls = store[slot].Handling.Class;
            var role = Captains!.OwnCall(store[slot].Entity) ? UnitRole.None   // fallen out or a rearguard: the captain's
                : Roles.Of(Unit.Ship(store[slot].Entity));
            tops.Add(new Top { Unit = Unit.Ship(store[slot].Entity), Side = store[slot].Side, Slot = slot, TonnageT = cls.Motion.FullDisplacementT,
                Main = Roles.IsMain(Unit.Ship(store[slot].Entity)), Role = role, Group = -1,
                Reaching = Book.Reaching(store[slot].Side, store[slot].Entity) ? 1 : 0, Contact = Sees(ctx, store[slot].Side, slot) });
        }
    }

    /// <summary>One side's think: his main body, the enemy as his navy holds him (in groups), how the balance stands, which
    /// of his units go after which group, how he sees the battle; then each of his units by its role.</summary>
    void Command(in AiContext ctx, SideState s, byte side, int player)
    {
        // the main body: the allocation's (docs/battle/allocation.md AL3: the strongest of his line), else the biggest
        // (flotillas and screens only if there's nothing else); while his side reaches for a zone, the unit with the most
        // ships reaching, a convoy's auxiliaries too (docs/battle/aims.md A2): what the rest support
        int pursued = Book.Pursued(side);
        Zone? zone = pursued >= 0 && Book[side, pursued].Kind == AimKind.Reach ? Book[side, pursued].Zone : null;
        (cur, hunt, wanted) = (s, Book.SearchZone(side), Book.Wants(side));
        int main = -1;
        for (int i = 0; i < tops.Count; i++)
        {
            var t = tops[i];
            if (t.Side != side || t.Role is UnitRole.None || t.Role == UnitRole.Auxiliary && t.Reaching == 0)
                continue;
            if (main < 0 || (zone != null && t.Reaching != tops[main].Reaching ? t.Reaching > tops[main].Reaching : Bigger(t, tops[main])))
                main = i;
        }
        bool reach = zone != null && main >= 0 && tops[main].Reaching > 0;
        if (main >= 0 && tops[main].Role is UnitRole.Heavy or UnitRole.Scout)
            tops[main] = tops[main] with { Role = UnitRole.MainBody };
        var held = Held.Of(ctx, side);
        var at = main >= 0 ? store[tops[main].Slot].Position : Vec3d.Zero;
        Balance(ctx, s, side, held, at);
        Enemy(ctx, s, side, held, at);
        if (!(s.Declined || s.BrokenOff || s.GaveUp))
            Assign(ctx, side, player, held);
        bool battle = false;
        for (int i = 0; i < tops.Count && !battle; i++)
            battle = tops[i].Side == side && tops[i].Role != UnitRole.None && InContact(ctx, tops[i]);
        (s.Phase, s.Reason) = Book.Count(side) > 0 && pursued < 0 ? (CommanderPhase.Home, CommanderReason.AimsDecided)
            : s.GaveUp ? (CommanderPhase.Home, CommanderReason.GaveUp)
            : s.BrokenOff ? (CommanderPhase.Retiring, CommanderReason.BrokenOff)
            : s.Declined ? (CommanderPhase.Retiring, CommanderReason.Outmatched)
            : s.Target != 0 && Night(ctx, side, main) ? (CommanderPhase.Night, CommanderReason.None)
            : battle ? (CommanderPhase.Battle, CommanderReason.None)
            : s.Target != 0 ? (CommanderPhase.Contact, CommanderReason.None)
            : s.Met ? (CommanderPhase.Lost, CommanderReason.LostContact)
            : (CommanderPhase.NoContact, CommanderReason.None);
        // the enemy lost: a search where he was last held, then across his way home while he can still be caught on it,
        // then home; but with a zone to search (docs/battle/aims.md A3, A4) he never gives up while the aim's open: across
        // the enemy's way at once, or his hunting ground once that search is through (his main body idle, its task)
        if (s.Phase == CommanderPhase.Lost && main >= 0 && !reach && hunt is not { Way: true } && Commands(tops[main].Unit, side, player) &&
            Search(ctx, s, tops[main]) && hunt == null && !WayHome(ctx, s, tops[main]))
            (s.GaveUp, s.Phase, s.Reason) = (true, CommanderPhase.Home, CommanderReason.GaveUp);
        Regroup(ctx, side, player);
        ChooseWings(ctx, s, side, player);

        for (int i = 0; i < tops.Count; i++)
        {
            var t = tops[i];
            if (t.Side != side || t.Role == UnitRole.None || !Commands(t.Unit, side, player))
                continue;
            if (t.Reaching > 0 && zone is { } z)
            {
                Reach(ctx, s, t, z);
                continue;   // for the zone, whatever else is going on
            }
            if (Tasks!.Of(t.Unit) is (TaskKind.Attack, TaskState.OnTask or TaskState.Engaged, _))
                continue;   // in on its attack: not recalled, night or retiring, until it's through (fired, or beaten off)
            if (t.Role == UnitRole.Flotilla && SendIn(ctx, s, side, held, t))
                continue;   // in to attack: by day on a line his heavy units engage, by night, or to cover a break off
            if (s.Phase is CommanderPhase.Retiring && reach)
            {
                CoverReaching(ctx, t, tops[main]);
                continue;   // declining or broken off, the others stay with those reaching, not leave them
            }
            if (s.Phase is CommanderPhase.Retiring or CommanderPhase.Home)
            {
                Retire(ctx, s, t);
                continue;
            }
            if (s.Phase == CommanderPhase.Night && ByNight(ctx, t))
                continue;
            if (wingOf[i].Choice != WingChoice.None)
            {
                Wing(ctx, t, wingOf[i]);
                continue;
            }
            if (t.Group >= 0)
            {
                // sent after an enemy group: close its biggest ship, unless it's in a fight already (doctrine's) or closing
                // one of the group's ships already (its biggest as it was: the picture's shifts don't turn it)
                int target = WantedIn(ctx, side, held[t.Group]) is int w and not 0 ? w : held[t.Group].Biggest;
                bool past = wantedGroup[t.Group] && (closingGroup[i] < 0 || !wantedGroup[closingGroup[i]]);   // past an escort for the convoy, in a fight or not (aims.md A3)
                if ((!InContact(ctx, t) || past) && closingGroup[i] != t.Group && FreeToClose(t.Unit, target))
                    Give(ctx, t, ctx.Orders.Intercept(t.Unit, target, 0, OrderSource.Commander), CommanderWhy.Contact);
                continue;
            }
            // a flotilla through with its torpedoes goes back to its screen at once, contact or not
            bool spent = t.Role == UnitRole.Flotilla && Tasks!.Of(t.Unit) is (TaskKind.Attack, TaskState.Done, TaskReason.Fired);
            bool firstOrders = Tasks!.Of(t.Unit).Kind == TaskKind.None;
            // a side with a zone to search for the enemy (docs/battle/aims.md A3, A4) takes up its roles at once, but for
            // those the scenario gave a route
            bool deploy = firstOrders && hunt != null && t.Role != UnitRole.Auxiliary && store[t.Slot].Helm != Helm.Route;
            if (!spent && (!(Tasks.Idle(t.Unit) || firstOrders && s.Met || deploy) || InContact(ctx, t) || Home(t.Unit)) ||
                t.Role == UnitRole.Auxiliary && Tasks.Of(t.Unit) is (TaskKind.Withdraw, TaskState.Cant, TaskReason.Nowhere))
                continue;   // on its task, or on the scenario's orders before the enemy's met, or fighting (doctrine's), or home,
                            // or an auxiliary with no home to go to (it holds what it has)
            Give(ctx, t, IdleTask(ctx, t, main >= 0 && main != i ? tops[main] : null), spent ? CommanderWhy.Rejoin : CommanderWhy.Idle);
        }
    }

    /// <summary>A unit with ships reaching for his side's pursued Reach (docs/battle/aims.md A2): for its zone by GoTo while
    /// he accepts battle (fighting on the way as doctrine has it, the task going on after), by Withdraw (breaking off, away
    /// from what's near, then on for the zone: its home now) while he declines or has broken off; in the zone, Withdraw
    /// stops it there. Before the enemy's met, a route the scenario gave it is its way there.</summary>
    void Reach(in AiContext ctx, SideState s, in Top t, Zone zone)
    {
        var (kind, state, _) = Tasks!.Of(t.Unit);
        var guide = store[t.Slot];
        // held to the end (doctrine's HoldReach, balance.md BL5), once the enemy's met it runs for its zone as a withdrawal
        // would for home (its zone is its home): away from what's near, bent for the zone as they fall back, all it makes
        bool run = s.Met && doctrine.OfGroup(null, t.Side, DoctrineField.HoldReach) >= 0.5;
        if (zone.Holds(guide.Position) || s.Declined || s.BrokenOff || run)
        {
            if (kind != TaskKind.Withdraw)
                Give(ctx, t, ctx.Orders.WithdrawHome(t.Unit, OrderSource.Commander),
                    zone.Holds(guide.Position) || run ? CommanderWhy.Reach : s.BrokenOff ? CommanderWhy.BrokenOff : CommanderWhy.Outmatched);
            return;
        }
        if (kind is TaskKind.GoTo or TaskKind.Attack && state is TaskState.OnTask or TaskState.Engaged or TaskState.InContact)
            return;   // on its way, or its attack first
        if (kind == TaskKind.None && guide.Helm == Helm.Route && !s.Met)
            return;   // the scenario's route
        Give(ctx, t, ctx.Orders.GoTo(t.Unit, zone.LatDeg, zone.LonDeg, 0, OrderSource.Commander), CommanderWhy.Reach);
    }

    /// <summary>A unit of his not reaching, while he declines or has broken off with units reaching: it covers the main
    /// body (those reaching), as it would a battle line it supports, rather than go home without them.</summary>
    void CoverReaching(in AiContext ctx, in Top t, in Top main)
    {
        if (t.Unit.Id == main.Unit.Id || Tasks!.Of(t.Unit) is (TaskKind.Cover, TaskState.OnTask or TaskState.Engaged or TaskState.InContact, _) &&
            Tasks.TargetOf(t.Unit) == main.Unit.Id)
            return;
        Give(ctx, t, ctx.Orders.Cover(t.Unit, main.Unit, 0, OrderSource.Commander), CommanderWhy.Reach);
    }

    /// <summary>A flotilla of his sent in to attack, by the rule every commander shares (<see cref="FlotillaAttacks"/>):
    /// free to go (going home from a battle he declined counts, for the night, and so does keeping touch for it), and worth
    /// it as he sees the battle. True if it was.</summary>
    bool SendIn(in AiContext ctx, SideState s, byte side, ReadOnlySpan<HeldGroup> held, in Top t)
    {
        var kind = Tasks!.Of(t.Unit).Kind;
        var given = GivenOf(t.Unit).Why;
        bool declining = kind == TaskKind.Withdraw && given == CommanderWhy.Outmatched || kind == TaskKind.Shadow && given == CommanderWhy.AwaitNight;
        var why = Attacks.Free(ctx, t.Unit, t.Slot, declining)
            ? Attacks.SendIn(ctx, side, s.Phase, s.Reason, t.Unit, store[t.Slot].Position, held) : CommanderWhy.None;
        if (why == CommanderWhy.None)
        {
            // retiring, a pursuit pressing his heavy units: long shots to turn it away (TU7)
            bool retiring = declining || kind == TaskKind.Withdraw && given == CommanderWhy.BrokenOff;
            if (!Attacks.Free(ctx, t.Unit, t.Slot, retiring) || Attacks.Pressing(ctx, side, s.Phase, t.Unit, t.Slot, held) is not (int at and not 0))
                return false;
            Give(ctx, t, ctx.Orders.LongShots(t.Unit, at, OrderSource.Commander), CommanderWhy.LongShots);
            Attacks.Sent(t.Unit, CommanderWhy.LongShots);
            return true;
        }
        Give(ctx, t, ctx.Orders.Attack(t.Unit, 0, OrderSource.Commander), why);
        Attacks.Sent(t.Unit, why);
        return true;
    }

    /// <summary>His worn squadrons merged into like ones in sight (docs/battle/allocation.md AL6, <see cref="Regrouping"/>):
    /// his top squadrons he commands, but those reaching for a zone and those in on an attack.</summary>
    void Regroup(in AiContext ctx, byte side, int player)
    {
        squadrons.Clear();
        for (int i = 0; i < tops.Count; i++)
        {
            var t = tops[i];
            if (t.Side != side || !t.Unit.IsGroup || t.Role == UnitRole.None || t.Reaching > 0 || groups.Get(t.Unit.GroupId) is not { IsForce: false } ||
                !Commands(t.Unit, side, player) || Tasks!.Of(t.Unit) is (TaskKind.Attack, TaskState.OnTask or TaskState.Engaged, _))
                continue;
            squadrons.Add(t.Unit.GroupId);
        }
        Regrouper.Pass(ctx, side, squadrons);
    }

    /// <summary>His fast wings' choices (docs/battle/allocation.md AL5, <see cref="FastWing"/>), while he holds the enemy
    /// and accepts battle: each of his fast wings he commands, the strongest first, against the line it fights beside (his
    /// units of the line and the screen, and the wings sent to it before it).</summary>
    void ChooseWings(in AiContext ctx, SideState s, byte side, int player)
    {
        wingOf.Clear();
        for (int i = 0; i < tops.Count; i++)
            wingOf.Add((WingChoice.None, -1, 0));
        if (s.Phase is not (CommanderPhase.Contact or CommanderPhase.Battle))
            return;
        wingOrder.Clear();
        rest.Clear();
        for (int i = 0; i < tops.Count; i++)
        {
            var t = tops[i];
            if (t.Side != side || t.Role is UnitRole.None or UnitRole.Auxiliary or UnitRole.Flotilla)
                continue;
            if (Roles.IsFastWing(t.Unit))
            {
                if (t.Reaching == 0 && Commands(t.Unit, side, player) && Tasks!.Of(t.Unit) is not (TaskKind.Attack, TaskState.OnTask or TaskState.Engaged, _))
                    wingOrder.Add(i);
            }
            else if (t.Role is UnitRole.MainBody or UnitRole.Heavy or UnitRole.Screen)
                AddTop(ctx, t, rest);
        }
        for (int a = 1; a < wingOrder.Count; a++)   // the strongest first, ties in their order (a handful: insertion)
        {
            int x = wingOrder[a], b = a;
            for (; b > 0 && Roles.Strength(tops[wingOrder[b - 1]].Unit) < Roles.Strength(tops[x].Unit); b--)
                wingOrder[b] = wingOrder[b - 1];
            wingOrder[b] = x;
        }
        foreach (int i in wingOrder)
        {
            one.Clear();
            AddTop(ctx, tops[i], one);
            int current = Wings.GroupOf(ctx, side, WingTarget(tops[i].Unit));
            var w = Wings.Choose(ctx, side, one, rest, current);
            wingOf[i] = w;
            if (w.Choice == WingChoice.Line)
                AddTop(ctx, tops[i], rest);
        }
    }

    /// <summary>A fast wing on its choice: closing the ship chosen (an intercept, its scouting over), and once it's in
    /// sight within <see cref="SimSettings.FightCompareM"/>, fighting her (the course its fight keeps is on her; its guns
    /// still go where they do the most).</summary>
    void Wing(in AiContext ctx, in Top t, (WingChoice Choice, int Group, int Target) w)
    {
        var why = w.Choice switch { WingChoice.Line => CommanderWhy.Line, WingChoice.Flank => CommanderWhy.Flank, _ => CommanderWhy.Wing };
        if (!(Tasks!.Of(t.Unit).Kind == TaskKind.Intercept && Tasks.TargetOf(t.Unit) == w.Target))
            Give(ctx, t, ctx.Orders.Intercept(t.Unit, w.Target, 0, OrderSource.Commander), why);
        else if (GivenOf(t.Unit).Why != why && Find(t.Unit.Id) is int r and >= 0)
            recs[r].Why = why;
        var pic = ctx.World.Sightings.Of(t.Side)!;
        if (pic.IndexOf(w.Target) is int ti and >= 0 && pic[ti].InSight &&
            (pic.EstimateAt(ti, ctx.NowMs, ctx.Settings).Position - store[t.Slot].Position).Length <= ctx.Settings.FightCompareM &&
            FightingOn(t.Unit) != w.Target)
            ctx.Issue(ctx.Orders.Fight(t.Unit, Unit.Ship(w.Target), 0, OrderSource.Commander));
    }

    /// <summary>The ship a unit's fight is on (0: none, or fighting whoever's there).</summary>
    int FightingOn(Unit u)
    {
        var (order, target, _) = u.IsGroup ? Tasks!.Admirals!.Of(u.GroupId) : Captains!.Of(u.Entity);
        return order == CaptainOrder.Fight && target != 0 ? new Unit(target).ShipOf(groups) : 0;
    }

    /// <summary>The ship a fast wing is on now: the one it's closing, else the one its fight's on.</summary>
    int WingTarget(Unit u) =>
        Tasks!.Of(u) is (TaskKind.Intercept, TaskState.OnTask or TaskState.Engaged or TaskState.InContact, _) ? Tasks.TargetOf(u) : FightingOn(u);

    readonly List<(WingChoice Choice, int Group, int Target)> wingOf = new(32);
    readonly List<int> wingOrder = new(8);
    readonly MatchupSide rest = new();

    static bool Bigger(in Top a, in Top b) =>
        Attending(a.Role) != Attending(b.Role) ? Attending(b.Role)
        : a.Main != b.Main ? a.Main
        : a.TonnageT > b.TonnageT;

    /// <summary>Whether a role keeps a unit with the others (a flotilla, a screen): never the main body while there's
    /// another.</summary>
    static bool Attending(UnitRole r) => r is UnitRole.Flotilla or UnitRole.Screen;

    /// <summary>How the balance stands (docs/battle/command.md 5.1g): his losses against doctrine's break off (for good once
    /// past it); and his side's matchup against all he holds: under doctrine's bar by
    /// <see cref="SimSettings.CommanderMarginShare"/> he declines (by day judged on the ships he's made out to their type, a
    /// minute's wait at most: a ship not made out yet is any of the enemy's at sea, battlecruisers among them, and a decline
    /// on one lasts out of sight, so Heligoland's Germans ran from the first blip in the mist, balance.md P11; by night a
    /// shape may be all he gets, and he judges shapes), whether or not his ships can outrun the enemy (balance.md
    /// BL5, the user 2026-11-10: "outmatched runs"; a stern chase brings fewer guns to bear on both and closes only at the
    /// speed gap, and a ship overhauled is her captain's: Blücher at the Dogger Bank); over it by as much against what he
    /// holds and against what he declined (the gravest he's held since: a fleet seen in part later is still the fleet he
    /// declined), he accepts again. His temper is the side's Aggression, which moves the bar (<see cref="DoctrineField.OutgunnedRatio"/>).
    /// Holding nobody, he keeps what he decided: a decline lasts out of sight (he goes on home, and doesn't search back into
    /// the enemy he declined).</summary>
    void Balance(in AiContext ctx, SideState s, byte side, ReadOnlySpan<HeldGroup> held, Vec3d at)
    {
        double afloat = 0;
        for (int slot = 0; slot < store.Slots; slot++)
            if (store.IsAlive(slot) && store[slot].Side == side && Aims.Afloat(store, slot))
                afloat += store[slot].Handling.Class.Hydrostatics.DisplacementT;
        if (s.CameT == 0)
            s.CameT = afloat;
        // a Reach held to the end (doctrine's HoldReach): no breaking off nor declining while it's open
        bool bound = Book.ReachOpen(side) && doctrine.OfGroup(null, side, DoctrineField.HoldReach) >= 0.5;
        s.BrokenOff |= !bound && afloat < s.CameT * (1 - doctrine.OfGroup(null, side, DoctrineField.BreakOffShare));
        mine.Clear();
        foreach (var t in tops)
            if (t.Side == side && t.Role is not (UnitRole.None or UnitRole.Auxiliary))
                AddTop(ctx, t, mine);
        enemy.Clear();
        bool day = at.LengthSquared < 1 || !AiNight.At(ctx, at, ctx.World.Time);   // no main body: his place unknown, day
        foreach (ref readonly var g in held)
            AddGroup(ctx, side, g, enemy, madeOut: day);
        if (enemy.Count == 0 || mine.Count == 0)
        {
            s.Confidence = 0;
            return;   // a decline holds out of sight: he judges it again only on an enemy he holds, never searches back into it
        }
        var r = Judge.Judge(ctx, 0, side, at, mine, enemy);
        s.Confidence = r.Confidence;
        if (bound)
        {
            s.Declined = false;   // his reach is an absolute order: he goes on whatever the odds
            return;
        }
        double bar = Judge.Bars(0, side).Accept, margin = ctx.Settings.CommanderMarginShare, low = bar / (1 + margin), high = bar * (1 + margin);
        if (!s.Declined)
        {
            if (r.Confidence >= low)
                return;
            s.DeclinedMs = ctx.NowMs;
            Decline(s, r.Confidence);
        }
        else if (r.Confidence < s.DeclinedC)
            Decline(s, r.Confidence);   // graver than what he declined: it's what he remembers now
        else if (r.Confidence > high && Judge.Judge(ctx, 0, side, at, mine, s.DeclinedFrom).Confidence > high)
        {
            s.Declined = false;   // the balance has turned against what he held and what he declined alike: he accepts
            return;
        }
        Rearguards(ctx, side, held, r.SpeedB, r.BandB, s.DeclinedMs);
    }

    /// <summary>His side running for home, at each think: his top units in touch with the enemy (a group he holds within
    /// <see cref="SimSettings.FightCompareM"/>) run as one force, its escorts (his flotillas and light cruisers in touch)
    /// covering its heavy ships, and once the pursuit closes on them one may stay as its rearguard
    /// (<see cref="CaptainLayer.JudgeRearguard(in AiContext, List{int}, double, double, long)"/>, balance.md BL5).</summary>
    void Rearguards(in AiContext ctx, byte side, ReadOnlySpan<HeldGroup> held, double chaseKn, double bandM, long runMs)
    {
        double reach = ctx.Settings.FightCompareM;
        rearForce.Clear();
        foreach (var t in tops)
        {
            if (t.Side != side || t.Role == UnitRole.None)
                continue;   // his auxiliaries too: a convoy's tramps are what its escort covers
            var at = store[t.Slot].Position;
            foreach (ref readonly var h in held)
                if ((h.Centre - at).Length <= reach)
                {
                    if (!t.Unit.IsGroup)
                        rearForce.Add(t.Unit.Entity);
                    else if (groups.Get(t.Unit.GroupId) is { } g)
                        Captains!.LineShips(g, rearForce);
                    break;
                }
        }
        Captains!.JudgeRearguard(ctx, rearForce, chaseKn, bandM, runMs);
    }

    readonly List<int> rearForce = new(64);

    /// <summary>He declines (or goes on declining) the enemy now in <see cref="enemy"/>, and remembers it: a decline is
    /// judged again against it, not against the part of it he holds later.</summary>
    void Decline(SideState s, double confidence)
    {
        s.Declined = true;
        s.DeclinedFrom.CopyFrom(enemy);
        s.DeclinedC = confidence;
    }

    /// <summary>Which of his units go after which enemy group (docs/battle/command.md 5.1g): the groups gravest first (the
    /// least his side as a whole is confident against); to each, those already closing it and then the nearest free units
    /// that aren't hopeless against it alone (at doctrine's bar), until together they're confident enough to seek a
    /// fight (doctrine's seek ratio). Those closing it go on while they aren't hopeless against it, short of that ratio,
    /// and a unit closing one group is free for another only if that one is graver by
    /// <see cref="SimSettings.CommanderRetargetShare"/>: he doesn't turn his units at each shift of the picture. A group no
    /// set of his can take on is left alone, and those closing it are freed. Flotillas aren't sent this way: they're sent
    /// in to attack.</summary>
    void Assign(in AiContext ctx, byte side, int player, ReadOnlySpan<HeldGroup> held)
    {
        if (held.Length == 0)
            return;
        var pic = ctx.World.Sightings.Of(side)!;
        var (accept, seek) = Judge.Bars(0, side);
        // the groups, gravest first
        order.Clear();
        graveness.Clear();
        wantedGroup.Clear();
        JudgeGroups(ctx, side, held, default, byCentre: true);
        for (int k = 0; k < held.Length; k++)
        {
            double c = groupCount[k] == 0 || mine.Count == 0 ? double.MaxValue : groupConf[k];
            bool w = WantedIn(ctx, side, held[k]) != 0;
            order.Add((k, c, w));
            graveness.Add(c);
            wantedGroup.Add(w);
        }
        // those holding what his aim wants sunk first (docs/battle/aims.md A3: the convoy before its escort's other groups)
        order.Sort((x, y) => x.W != y.W ? y.W.CompareTo(x.W) : x.C != y.C ? x.C.CompareTo(y.C) : x.K.CompareTo(y.K));
        // the group each of his units is closing now, if any: he takes it off that only for a group graver by
        // CommanderRetargetShare, as he keeps his own target (Enemy), or it would turn after each group in turn as
        // they shift
        closingGroup.Clear();
        for (int i = 0; i < tops.Count; i++)
        {
            int on = -1;
            if (tops[i].Side == side && Tasks!.Of(tops[i].Unit) is (TaskKind.Intercept, TaskState.OnTask or TaskState.Engaged or TaskState.InContact, _))
                for (int k = 0; k < held.Length && on < 0; k++)
                    if (Member(pic, side, held[k], Tasks.TargetOf(tops[i].Unit)))
                        on = k;
            closingGroup.Add(on);
        }
        foreach (var (k, kc, kw) in order)
        {
            var g = held[k];
            enemy.Clear();
            AddGroup(ctx, side, g, enemy);
            if (enemy.Count == 0)
                continue;
            set.Clear();
            sent.Clear();
            // those closing one of its ships already, then the free ones nearest it
            near.Clear();
            for (int i = 0; i < tops.Count; i++)
            {
                var t = tops[i];
                if (t.Side != side || t.Group >= 0 || t.Role is UnitRole.None or UnitRole.Auxiliary or UnitRole.Flotilla or UnitRole.Screen ||
                    t.Reaching > 0 || !Commands(t.Unit, side, player) || Roles.IsFastWing(t.Unit))
                    continue;   // a fast wing chooses where it fights on its own (FastWing)
                int on = closingGroup[i];
                if (on == k)
                {
                    sent.Add(i);
                    if (!(kw && Outrun(ctx, side, g.Centre, t)))
                        AddTop(ctx, t, set);   // one the wanted ships outrun closes them in name only
                }
                else if (kw && (on < 0 || !wantedGroup[on]) && FreeToClose(t.Unit, 0))
                    // for one his aim wants, off a group it doesn't, or off a fight doctrine took up and closes nothing, in contact
                    // or not (aims.md A3: past the escort for the convoy; Port Arthur's cruisers lobbed shells at the Russian
                    // boats running home and never chased them, in contact from the first minute, balance.md P11)
                    near.Add((i, (store[t.Slot].Position - g.Centre).LengthSquared));
                else if ((on < 0 || kc < graveness[on] / ctx.Settings.CommanderRetargetShare) && FreeToClose(t.Unit, 0) && !InContact(ctx, t))
                    near.Add((i, (store[t.Slot].Position - g.Centre).LengthSquared));
            }
            near.Sort((x, y) => x.D != y.D ? x.D.CompareTo(y.D) : x.I.CompareTo(y.I));
            int closers = sent.Count;
            double closing = set.Count > 0 ? Judge.Judge(ctx, 0, side, g.Centre, set, enemy).Confidence : 0;
            bool enough = set.Count > 0 && closing >= seek;
            foreach (var (i, _) in near)
            {
                if (enough)
                    break;
                one.Clear();
                AddTop(ctx, tops[i], one);
                if (one.Count == 0 || Judge.Judge(ctx, 0, side, g.Centre, one, enemy) is var alone && alone.Confidence < accept)
                    continue;   // hopeless against it alone
                if (kw && alone.BCanRefuse(ctx.Settings))
                    continue;   // the ships his aim wants run for their zone: one they outrun never closes them
                sent.Add(i);
                AddTop(ctx, tops[i], set);
                enough = Judge.Judge(ctx, 0, side, g.Centre, set, enemy).Confidence >= seek;
            }
            if (!enough && closers > 0 && closing >= accept)
                sent.RemoveRange(closers, sent.Count - closers);   // those closing it go on while they're not hopeless against it
            else if (!enough)
            {
                // no set of his takes it on: those closing it are freed (their role's task); those only tried for it keep
                // what they're on (closing another group, as likely as not)
                for (int j = 0; j < closers; j++)
                    if (Tasks!.Of(tops[sent[j]].Unit).Kind == TaskKind.Intercept)
                        Give(ctx, tops[sent[j]], IdleTask(ctx, tops[sent[j]], MainOf(side, sent[j])), CommanderWhy.Idle);
                continue;
            }
            foreach (int i in sent)
                tops[i] = tops[i] with { Group = k };
        }
    }

    readonly List<(int K, double C, bool W)> order = new(16);
    readonly List<double> graveness = new(16);
    readonly List<bool> wantedGroup = new(16);   // by held group: whether it holds what his aim wants sunk first
    readonly List<int> closingGroup = new(32);
    readonly List<(int I, double D)> near = new(32);
    readonly List<int> sent = new(16);
    readonly MatchupSide mine = new(), enemy = new(), set = new(), one = new();

    /// <summary>His main body for a unit's idle task: the side's (none if it's the unit itself).</summary>
    Top? MainOf(byte side, int self)
    {
        for (int i = 0; i < tops.Count; i++)
            if (i != self && tops[i].Side == side && tops[i].Role == UnitRole.MainBody)
                return tops[i];
        return null;
    }

    /// <summary>Whether a contact is one of an enemy group's.</summary>
    bool Member(Picture pic, byte side, in HeldGroup g, int entity)
    {
        foreach (int i in Held.Members(side, g))
            if (pic[i].Entity == entity)
                return true;
        return false;
    }

    /// <summary>Whether an enemy group (in <see cref="enemy"/>) outruns a unit of his by the matchup's margin: the ships his
    /// aim wants run for their zone, and a unit they outrun never closes them (Port Arthur's 18 kn cruisers sent after 26 kn
    /// boats, the flotilla that could catch them left on its patrol: balance.md P11).</summary>
    bool Outrun(in AiContext ctx, byte side, Vec3d at, in Top t)
    {
        one.Clear();
        AddTop(ctx, t, one);
        return one.Count > 0 && Judge.Judge(ctx, 0, side, at, one, enemy).BCanRefuse(ctx.Settings);
    }

    /// <summary>The biggest of an enemy group's contacts that his aim wants sunk first (<see cref="AimBook.Wanted"/>: by
    /// what his navy takes her for), 0 for none.</summary>
    int WantedIn(in AiContext ctx, byte side, in HeldGroup g)
    {
        if (!wanted)
            return 0;
        var pic = ctx.World.Sightings.Of(side)!;
        int best = 0;
        double bestT = -1;
        foreach (int i in Held.Members(side, g))
            if (Book!.Wanted(ctx.World, Judge.Matchups, side, pic[i]) >= 0.5 && Judge.Matchups.TonnageOf(ctx.World, side, pic[i]) is var t && t > bestT)
                (best, bestT) = (pic[i].Entity, t);
        return best;
    }

    /// <summary>A top unit's ships into a side of a matchup, exactly: every ship down its tree, in its line or not. A
    /// force's admiral takes squadrons off the line as its screen, and they fight with it (balance.md BL6: the Yalu's
    /// Beiyang Fleet judged by its two ironclads alone, its five cruisers screening, declined at 0.08 against 1.1).</summary>
    void AddTop(in AiContext ctx, in Top t, MatchupSide into)
    {
        if (t.Unit.IsGroup && groups.Get(t.Unit.GroupId) is { } g)
            Judge.AddMembers(ctx.World, g, into);
        else
            into.AddOwn(ctx.World, Judge.Matchups, t.Slot);
    }

    /// <summary>An enemy group's contacts into a side of a matchup, as they're taken.</summary>
    // each held group's matchup against all of his (mine): its ships as taken, and his confidence (0 with nobody either side)
    HeldGroup[] heldBuf = new HeldGroup[16];
    int[] groupCount = new int[16];
    double[] groupConf = new double[16];
    MatchupSide[] laneEnemy = [new()];

    /// <summary>Each held group against all of his (<see cref="mine"/>), at its own centre or at a point: on the workers
    /// when there are a few (docs/battle/workers.md W14), each with its lane's own side, his read; the same either way.</summary>
    void JudgeGroups(in AiContext ctx, byte side, ReadOnlySpan<HeldGroup> held, Vec3d at, bool byCentre)
    {
        int n = held.Length;
        if (heldBuf.Length < n)
            (heldBuf, groupCount, groupConf) = (new HeldGroup[2 * n], new int[2 * n], new double[2 * n]);
        held.CopyTo(heldBuf);
        var workers = ctx.World.Workers;
        if (n < 3 || mine.Count == 0 || !workers.CanDispatch)
        {
            for (int k = 0; k < n; k++)
                JudgeGroup(ctx, side, k, at, byCentre, laneEnemy[0]);
            return;
        }
        if (laneEnemy.Length < workers.Participants)
        {
            int had = laneEnemy.Length;
            Array.Resize(ref laneEnemy, workers.Participants);
            for (int i = had; i < laneEnemy.Length; i++)
                laneEnemy[i] = new MatchupSide();
        }
        Judge.Matchups.Prepare(ctx.World);
        try
        {
            workers.For(new GroupsJob(this, ctx.World, ctx.Picture, ctx.System, side, at, byCentre), n, 1);
        }
        finally
        {
            Judge.Matchups.Thaw();
        }
    }

    void JudgeGroup(in AiContext ctx, byte side, int k, Vec3d at, bool byCentre, MatchupSide e)
    {
        e.Clear();
        AddGroup(ctx, side, heldBuf[k], e);
        groupCount[k] = e.Count;
        groupConf[k] = e.Count > 0 && mine.Count > 0 ? Judge.Judge(ctx, 0, side, byCentre ? heldBuf[k].Centre : at, mine, e).Confidence : 0;
    }

    readonly struct GroupsJob(CommanderLayer layer, World world, IPicture picture, byte system, byte side, Vec3d at, bool byCentre) : IJob
    {
        public void Run(int from, int to, int worker)
        {
            var ctx = new AiContext(world, picture, system);
            for (int k = from; k < to; k++)
                layer.JudgeGroup(ctx, side, k, at, byCentre, layer.laneEnemy[Workers.Lane]);
        }
    }

    /// <summary>An enemy group's contacts into a side of a matchup, as they're taken; with <paramref name="madeOut"/>, only
    /// those made out to their type.</summary>
    void AddGroup(in AiContext ctx, byte side, in HeldGroup g, MatchupSide into, bool madeOut = false)
    {
        var pic = ctx.World.Sightings.Of(side)!;
        foreach (int i in Held.Members(side, g))
            if (!madeOut || pic[i].Level >= ContactLevel.Type)
                into.AddContact(ctx.World, Judge.Matchups, side, pic[i]);
    }

    /// <summary>The enemy lost: his main body searches about where he was last held (the picture's estimate now, while
    /// it holds him), once, on legs <see cref="SimSettings.LostSearchLegM"/> long; true once that search is over and found
    /// nothing, or it's no longer worth making (<see cref="SearchWorth"/>): he gives up.</summary>
    bool Search(in AiContext ctx, SideState s, in Top main)
    {
        if (s.LastMs > 0 && SearchWorth(ctx, s, main) < ctx.Settings.LostSearchMinChance)
            return true;
        if (!s.Searched)
        {
            var pic = ctx.World.Sightings.Of(main.Side);
            long at = s.LastAt;
            if (pic?.IndexOf(s.LastTarget) is int i and >= 0)
            {
                var (lat, lon) = Earth.LatLon(pic.EstimateAt(i, ctx.NowMs, ctx.Settings).Position);
                at = Earth.PackLatLon(lat, lon);
            }
            if (at == 0)
                return true;
            var (la, lo) = Earth.UnpackLatLon(at);
            Give(ctx, main, ctx.Orders.Search(main.Unit, la, lo, ctx.Settings.LostSearchLegM, OrderSource.Commander), CommanderWhy.Lost);
            s.Searched = true;
            return false;
        }
        var (kind, state, _) = Tasks!.Of(main.Unit);
        return kind != TaskKind.Search || state is TaskState.Done or TaskState.Cant;
    }

    /// <summary>The enemy lost and the search where he was last held through: his main body searches across the enemy's way
    /// home (his side's home, <see cref="Homes"/>: a navy knows the other's bases), where he'd be now steaming for it from
    /// where he was last held at the speed he was held at (<see cref="Across"/>, as a Stop side searches across the way
    /// to a zone), given again each time it's through. On what he knows (balance.md BL5): false, he gives up, once the
    /// enemy would be home by now, or no point of his way home is one the main body could reach before him (he's got
    /// away); with no home known for him, at once, as before. A commander out to destroy the enemy's fleet doesn't let it
    /// go while it can still be brought to battle on its way in.</summary>
    bool WayHome(in AiContext ctx, SideState s, in Top main)
    {
        if (s.LastAt == 0 || s.LastSide < 0 || Homes?.OfSide(s.LastSide) is not { } home)
            return false;
        var (la, lo) = Earth.UnpackLatLon(s.LastAt);
        var p = Earth.Position(la, lo);
        double way = Earth.Distance(p, home) - ctx.Settings.HomeRadiusM;
        double gone = s.LastMps * Math.Max(ctx.NowMs - s.LastMs, 0) / 1000.0;
        if (gone >= way)
            return false;   // he'd be home
        if (!Catchable(ctx, main, p, home, gone, way, s.LastMps))
            return false;   // nowhere on his way he's not past before the main body could be there
        var (given, _, why, ms) = GivenOf(main.Unit);
        var (kind, state, _) = Tasks!.Of(main.Unit);
        if (why == CommanderWhy.WayHome && given == TaskKind.Search &&
            (Tasks.StartOf(main.Unit) < ms || kind == TaskKind.Search && state is TaskState.OnTask or TaskState.Engaged or TaskState.InContact))
            return true;   // on it, or the order not landed yet
        var (hl, ho) = Earth.LatLon(home);
        Give(ctx, main, Across(ctx, main, new Zone(hl, ho, ctx.Settings.HomeRadiusM), true), CommanderWhy.WayHome);
        return true;
    }

    /// <summary>Whether the main body could be at some point of the enemy's way home (from <paramref name="from"/>, already
    /// <paramref name="gone"/> along it of <paramref name="way"/>) before he passes it, at its slowest ship's best speed
    /// against the speed he was held at: the points ahead of him a tenth of the way left apart, his home's edge last.</summary>
    bool Catchable(in AiContext ctx, in Top main, Vec3d from, Vec3d home, double gone, double way, double mps)
    {
        double kn = store[main.Slot].Handling.Class.Motion.MaxSpeedKn;
        if (main.Unit.IsGroup && groups.Get(main.Unit.GroupId) is { } g)
        {
            groups.LineOffsets(g, line);
            foreach (var (ship, _, _) in line)
                if (store.SlotOf(ship) is int m and >= 0)
                    kn = Math.Min(kn, store[m].Handling.Class.Motion.MaxSpeedKn);
        }
        double v = kn * Handling.MsPerKnot;
        if (v <= 0)
            return false;
        if (mps <= 0)
            return true;   // held stopped: still where he was
        var at = store[main.Slot].Position;
        var f0 = Earth.Forward(from, Earth.Bearing(from, home));
        for (int k = 0; k <= 10; k++)
        {
            double along = gone + (way - gone) * k / 10;
            var x = from;
            var f = f0;
            Earth.Advance(ref x, ref f, along);
            if (Earth.Distance(at, x) / v <= (along - gone) / mps)
                return true;
        }
        return false;
    }

    /// <summary>His search's chance of a find in the next <see cref="SimSettings.LostSearchAheadMs"/>, on what he knows
    /// (docs/battle/balance.md BL5, the user's 2026-10-31): the enemy last held at his datum, at the speed he was held at,
    /// since the last fix; his main body's line as its admiral would search with it (<see cref="AdmiralLayer.SearchLine"/>:
    /// spread <see cref="SimSettings.SearchSpacingShare"/> of the visibility apart, or closed up), at its slowest ship's
    /// best speed (<see cref="SearchChance"/>).</summary>
    double SearchWorth(in AiContext ctx, SideState s, in Top main)
    {
        var st = ctx.Settings;
        double vis = ctx.World.Weather.At(store[main.Slot].Position, ctx.World.Time).VisibilityM;
        int ships = Tasks!.Admirals!.SearchLine(ctx, main.Unit);   // spread or closed up, as its admiral would search
        double kn = store[main.Slot].Handling.Class.Motion.MaxSpeedKn;
        if (main.Unit.IsGroup && groups.Get(main.Unit.GroupId) is { } g)
        {
            groups.LineOffsets(g, line);
            foreach (var (ship, _, _) in line)
                if (store.SlotOf(ship) is int m and >= 0)
                    kn = Math.Min(kn, store[m].Handling.Class.Motion.MaxSpeedKn);
        }
        double width = (ships - 1) * st.SearchSpacingShare * vis + 2 * vis;
        return SearchChance(s.LastMps, (ctx.NowMs - s.LastMs) / 1000.0, st.LostSearchAheadMs / 1000.0, width, kn * Handling.MsPerKnot, vis);
    }

    /// <summary>The chance a search finds an enemy in the next <paramref name="aheadS"/> (Koopman's random search,
    /// 1 - exp(-swept / area)): a line <paramref name="widthM"/> wide sweeping at <paramref name="searchMps"/>, against the
    /// circle he could be in by then, out from the datum at <paramref name="quarryMps"/> since his last fix
    /// <paramref name="sinceS"/> ago, from the visibility about it (where he could be when last seen).</summary>
    public static double SearchChance(double quarryMps, double sinceS, double aheadS, double widthM, double searchMps, double visibilityM)
    {
        double r = visibilityM + quarryMps * (Math.Max(sinceS, 0) + aheadS);
        return 1 - Maths.Exp(-widthM * searchMps * aheadS / (Math.PI * r * r));
    }

    /// <summary>Retiring or gone home: every unit of his for home, unless it's going or there (a flotilla sent in to cover
    /// the others breaking off, <see cref="SendIn"/>, after its attack). A unit that would attack his target (its guide an
    /// attacker against the target's class, whatever its role) of a side declining battle whose doctrine attacks by night
    /// shadows the target instead while the night falls within <see cref="SimSettings.CommanderNightWaitS"/>
    /// (docs/battle/night.md Q7: keeping touch for its attack in the dark, as at Tsushima); in the dark a flotilla is sent
    /// in once it's worth it, and any unit in touch fights as its captains judge it.</summary>
    void Retire(in AiContext ctx, SideState s, in Top t)
    {
        var why = s.Reason == CommanderReason.AimsDecided ? CommanderWhy.AimsDecided
            : s.Phase == CommanderPhase.Home ? CommanderWhy.GaveUp : s.BrokenOff ? CommanderWhy.BrokenOff : CommanderWhy.Outmatched;
        var (kind, state, _) = Tasks!.Of(t.Unit);
        if (kind == TaskKind.Attack && state is TaskState.OnTask or TaskState.Engaged)
            return;   // its attack first
        if (why == CommanderWhy.Outmatched && s.Target != 0 && NightComing(ctx, t.Side, store[t.Slot].Position) && WouldAttack(ctx, t, s.Target))
        {
            if (kind == TaskKind.Shadow && state is TaskState.OnTask or TaskState.Engaged or TaskState.InContact && Tasks.TargetOf(t.Unit) == s.Target)
                return;
            Give(ctx, t, ctx.Orders.Shadow(t.Unit, Unit.Ship(s.Target), 0, OrderSource.Commander), CommanderWhy.AwaitNight);
            return;
        }
        if (Tasks.Of(t.Unit) is (TaskKind.Withdraw, TaskState.Cant, TaskReason.Nowhere))
            return;   // no home to go to: it holds what it has
        if (kind == TaskKind.Withdraw && (state is TaskState.OnTask or TaskState.Engaged or TaskState.InContact || Home(t.Unit)))
        {
            if (GivenOf(t.Unit).Why != why && Find(t.Unit.Id) is int r and >= 0 && recs[r].Given == TaskKind.Withdraw)
                recs[r].Why = why;   // still going home, for a new reason
            return;
        }
        Give(ctx, t, ctx.Orders.WithdrawHome(t.Unit, OrderSource.Commander), why);
    }

    /// <summary>The enemy as his navy holds him: his target (for his phases and his search when he's lost) is the biggest
    /// ship of the group he's least confident against, kept while he holds it and no group is graver; 0 with none held.</summary>
    void Enemy(in AiContext ctx, SideState s, byte side, ReadOnlySpan<HeldGroup> held, Vec3d at)
    {
        int best = 0;
        double bestC = double.MaxValue;
        bool kept = false;
        JudgeGroups(ctx, side, held, at, byCentre: false);
        for (int k = 0; k < held.Length; k++)
        {
            ref readonly var g = ref held[k];
            if (groupCount[k] == 0)
                continue;
            double c = mine.Count == 0 ? 0 : groupConf[k];
            if (c < bestC)
                (best, bestC) = (g.Biggest, c);
            kept |= s.Target != 0 && Member(ctx.World.Sightings.Of(side)!, side, g, s.Target);
        }
        if (!kept || best != 0 && best != s.Target && bestC < s.TargetC / ctx.Settings.CommanderRetargetShare)
            (s.Target, s.TargetC) = (best, bestC);
        var pic = ctx.World.Sightings.Of(side);
        if (s.Target != 0 && pic!.IndexOf(s.Target) is int ti and >= 0)
        {
            var (lat, lon) = Earth.LatLon(pic[ti].Position);
            // the speed he holds the target's group at, not hers alone (a torpedo boat's dash isn't where the enemy went)
            double mps = pic[ti].Velocity.Length;
            foreach (ref readonly var g in held)
                if (Member(pic, side, g, s.Target))
                    mps = g.Velocity.Length;
            (s.LastAt, s.LastMs, s.LastMps, s.LastTarget, s.Met, s.Searched) =
                (Earth.PackLatLon(lat, lon), pic[ti].SeenMs, mps, s.Target, true, false);
            if (store.SlotOf(s.Target) is int sl and >= 0)
                s.LastSide = store[sl].Side;   // whose she is: his navy knows the enemy's colours
        }
    }

    /// <summary>Whether a unit's guide is an attacker (<see cref="Matchup.Attackers"/>, by daylight) against a contact as his
    /// navy holds her (over the classes she may be).</summary>
    bool WouldAttack(in AiContext ctx, in Top t, int target)
    {
        var pic = ctx.World.Sightings.Of(t.Side);
        if (pic?.IndexOf(target) is not (>= 0 and var ci))
            return false;
        (attacker, attacked) = (attacker ?? new MatchupSide(), attacked ?? new MatchupSide());
        attacker.Clear();
        attacked.Clear();
        attacker.AddOwn(ctx.World, Judge.Matchups, t.Slot);
        attacked.AddContact(ctx.World, Judge.Matchups, t.Side, pic[ci]);
        return attacker.Count > 0 && attacked.Count > 0 && (Matchup.Attackers(attacker.Entries, attacked.Entries, ctx.Settings) & 1) != 0;
    }

    MatchupSide? attacker, attacked;

    /// <summary>Whether his doctrine sends torpedo craft in by night and the night (<see cref="AiNight"/>, under the
    /// weather as it is) falls at a place within <see cref="SimSettings.CommanderNightWaitS"/>, or has.</summary>
    bool NightComing(in AiContext ctx, byte side, Vec3d at) =>
        doctrine.OfGroup(null, side, DoctrineField.NightAttack) != 0 &&
        AiNight.At(ctx, at, new WorldTime(ctx.NowMs + (long)(ctx.Settings.CommanderNightWaitS * 1000)));

    /// <summary>Whether it's night to him at his main body (<see cref="AiNight"/>) and his doctrine avoids action by
    /// night.</summary>
    bool Night(in AiContext ctx, byte side, int main) =>
        main >= 0 && (NightAction)doctrine.OfGroup(null, side, DoctrineField.NightAction) == NightAction.Avoid &&
        AiNight.At(ctx, store[tops[main].Slot].Position, ctx.World.Time);

    /// <summary>By night: his heavy units withdrawn from contact (home, until the day; free to close again then); his
    /// flotillas are sent in by doctrine (<see cref="SendIn"/>). True if it dealt with the unit; the rest (his scouts,
    /// keeping in touch on their tasks) go by the day's rules, as idle units.</summary>
    bool ByNight(in AiContext ctx, in Top t)
    {
        if (t.Role is not (UnitRole.MainBody or UnitRole.Heavy))
            return false;
        var (kind, state, why) = Tasks!.Of(t.Unit);
        if (kind != TaskKind.Withdraw || state is not (TaskState.OnTask or TaskState.Engaged or TaskState.InContact) && !Home(t.Unit) && why != TaskReason.Nowhere)
            Give(ctx, t, ctx.Orders.WithdrawHome(t.Unit, OrderSource.Commander), CommanderWhy.Night);
        return true;
    }

    /// <summary>Whether a unit has gone home: its withdrawal done there.</summary>
    bool Home(Unit u) => Tasks!.Of(u) is (TaskKind.Withdraw, TaskState.Done, TaskReason.Home);

    /// <summary>Whether a unit has an enemy in sight within reach of a fight (<see cref="SimSettings.FightCompareM"/>) of
    /// any of its ships: fighting, or about to, as doctrine has it. Any, not its guide alone: a force spread wide (a
    /// scouting line, its squadrons miles apart) is in contact at whichever end meets the enemy, and its guide can be
    /// the other end (a line of battle it deployed into puts its head first).</summary>
    static bool InContact(in AiContext ctx, in Top t) => t.Contact;

    /// <summary>Whether a ship has an enemy in sight within <see cref="SimSettings.FightCompareM"/>.</summary>
    bool Sees(in AiContext ctx, byte side, int slot) =>
        seen.Near(ctx.World, side, store[slot].Position, ctx.Settings.FightCompareM).Length > 0;

    /// <summary>Whether a heavy unit may be sent to close the enemy: on the orders it was given, through with its task, or
    /// on one of going somewhere (a go to, patrol, search or join: the plan's, before the enemy was found), closing another
    /// target, or going home from a battle he declined or from the night, and now accepts. Its tasks with a unit
    /// (scouting, covering, screening) keep it with that unit.</summary>
    bool FreeToClose(Unit u, int target)
    {
        var (kind, state, _) = Tasks!.Of(u);
        if (kind == TaskKind.None || Tasks.Idle(u))
            return true;
        if (state is not (TaskState.OnTask or TaskState.Engaged or TaskState.InContact))
            return false;   // through with it, its plan to come
        return kind is TaskKind.GoTo or TaskKind.Patrol or TaskKind.Search or TaskKind.Join || kind == TaskKind.Intercept && Tasks.TargetOf(u) != target ||
               kind == TaskKind.Withdraw && GivenOf(u).Why is CommanderWhy.Outmatched or CommanderWhy.Night;   // declined, or the night: now he accepts
    }

    /// <summary>A unit's task with no enemy about, by its role: the main body searches ahead on its course; another heavy
    /// unit joins it (covers it, if it's a ship alone or a convoy: warships don't join a line of merchants); scouts scout ahead of it, spread off its bow
    /// (but for one keeping touch with the enemy held nearer it than its main body, <see cref="KeepTouch"/>); flotillas and screens
    /// screen the nearest heavy unit; auxiliaries go home. A unit with no main body to support is one.</summary>
    Command IdleTask(in AiContext ctx, in Top t, Top? main)
    {
        var o = ctx.Orders;
        const OrderSource By = OrderSource.Commander;
        if (main is not { } m || t.Role == UnitRole.MainBody)
        {
            if (t.Role == UnitRole.Auxiliary)
                return o.WithdrawHome(t.Unit, By);
            if (hunt is var (z, way))
                return Across(ctx, t, z, way);
            var guide = store[t.Slot];
            var p = guide.Position;
            var f = guide.Forward;
            Earth.Advance(ref p, ref f, ctx.Settings.SearchLegM);
            var (lat, lon) = Earth.LatLon(p);
            return o.Search(t.Unit, lat, lon, 0, By);
        }
        return t.Role switch
        {
            UnitRole.Heavy => m.Unit.IsGroup && m.Role != UnitRole.Auxiliary ? o.Join(t.Unit, m.Unit, By) : o.Cover(t.Unit, m.Unit, 0, By),
            UnitRole.Scout => KeepTouch(ctx, t, m) is int e and not 0 ? o.Shadow(t.Unit, Unit.Ship(e), 0, By)
                : Dispositions.Attend(o, t.Role, t.Unit, m.Unit, Scouts(m.Unit), By),
            UnitRole.Flotilla or UnitRole.Screen => Dispositions.Attend(o, t.Role, t.Unit, NearestHeavy(t, m).Unit, 0, By),
            _ => o.WithdrawHome(t.Unit, By),
        };
    }

    /// <summary>The enemy a scout keeps touch with once he's been found (0: none): the biggest of the group his side holds
    /// nearest any of its ships, if that's nearer them than its main body is. A scout's work, once the enemy's found, is to
    /// keep him found: the one that found him, his contact out of sight a moment (turned away, gone into the haze),
    /// follows him rather than steaming off for its station on a main body far off, which loses him for the side. One
    /// nearer its main body than any enemy takes its station there (the enemy comes to it).</summary>
    int KeepTouch(in AiContext ctx, in Top t, in Top main)
    {
        var held = Held.Of(ctx, t.Side);
        if (held.Length == 0)
            return 0;
        line.Clear();
        if (t.Unit.IsGroup && groups.Get(t.Unit.GroupId) is { } g)
            groups.LineOffsets(g, line);
        else
            line.Add((store[t.Slot].Entity, 0, 0));
        double home = double.MaxValue, best = double.MaxValue;
        int pick = 0;
        var at = store[main.Slot].Position;
        foreach (var (ship, _, _) in line)
        {
            if (store.SlotOf(ship) is not (int m and >= 0))
                continue;
            var p = store[m].Position;
            home = Math.Min(home, (p - at).LengthSquared);
            for (int k = 0; k < held.Length; k++)
                if ((p - held[k].Centre).LengthSquared is var d && d < best)
                    (best, pick) = (d, held[k].Biggest);
        }
        return best < home ? pick : 0;
    }

    /// <summary>His main body's search of the zone his aim has him search (<see cref="AimBook.SearchZone"/>), given again
    /// each time it's through: across the enemy's way to a zone he's to keep him from (docs/battle/aims.md A3), where the
    /// enemy would be now steaming for it from where he was last held, at the speed he was held at (never past the zone),
    /// the zone itself if he's never been held, so it follows the enemy's way in; a hunting ground (A4) about its
    /// centre.</summary>
    Command Across(in AiContext ctx, in Top t, Zone zone, bool way)
    {
        var at = zone.Centre;
        if (way && cur is { LastAt: not 0 } s)
        {
            var (la, lo) = Earth.UnpackLatLon(s.LastAt);
            var p = Earth.Position(la, lo);
            double gone = s.LastMps * Math.Max(ctx.NowMs - s.LastMs, 0) / 1000.0;
            if (gone < Earth.Distance(p, at))
            {
                var f = Earth.Forward(p, Earth.Bearing(p, at));
                Earth.Advance(ref p, ref f, gone);
                at = p;
            }
        }
        var (lat, lon) = Earth.LatLon(at);
        // sectors through it (docs/battle/aims.md A6: a ladder on from it combed the zone's far side, the enemy coming
        // from the near): a zone the day's sight takes in whole kept in sight from every point of them (out to the
        // sight less its radius), one too wide for that swept out to its edge; at most an open-sea search's legs
        var st = ctx.Settings;
        double sight = ctx.World.Weather.At(at, ctx.World.Time).VisibilityM;
        double leg = Math.Clamp(Math.Max(sight - zone.RadiusM, zone.RadiusM), st.ArrivedM, st.SearchLegM);
        return ctx.Orders.Search(t.Unit, lat, lon, leg, OrderSource.Commander, Admirals.SearchPattern.Sector);
    }

    /// <summary>The heavy unit of a side nearest a unit (the main body if none is nearer).</summary>
    Top NearestHeavy(in Top from, in Top main)
    {
        var at = store[from.Slot].Position;
        var best = main;
        double bestD = (store[main.Slot].Position - at).LengthSquared;
        foreach (var t in tops)
            if (t.Side == from.Side && t.Role == UnitRole.Heavy && (store[t.Slot].Position - at).LengthSquared is var d && d < bestD)
                (best, bestD) = (t, d);
        return best;
    }

    /// <summary>How many scouts he's sent to scout for a unit already (the next takes the next bearing,
    /// <see cref="Dispositions.ScoutBearing"/>).</summary>
    int Scouts(Unit of)
    {
        int n = 0;
        for (int i = 0; i < count; i++)
            if (recs[i].Given == TaskKind.Scout && recs[i].Target == of.Id && Tasks!.Of(new Unit(recs[i].Unit)).Kind == TaskKind.Scout)
                n++;
        return n;
    }

    /// <summary>A task given to a unit, and remembered with why.</summary>
    void Give(in AiContext ctx, in Top t, in Command task, CommanderWhy why)
    {
        ctx.Issue(task);
        ref var r = ref Get(t.Unit.Id);
        (r.Given, r.Target, r.Why, r.Ms) = (TaskLayer.KindOf((AiCommand)task.Code), (int)task.A, why, ctx.NowMs);
        if ((AiCommand)task.Code is AiCommand.GoTo or AiCommand.Patrol or AiCommand.Search or AiCommand.Withdraw)
            r.Target = 0;   // a point, not a unit
    }

    public void Hash(ref StateHash h)
    {
        for (int side = 0; side < sides.Length; side++)
            if (sides[side] is { } s)
            {
                h.Add(side);
                h.Add((int)s.Mode);
                h.Add((int)s.Phase);
                h.Add((int)s.Reason);
                h.Add(s.Target);
                h.Add(s.Confidence);
                h.Add(s.TargetC);
                h.Add(s.LastAt);
                h.Add(s.LastMs);
                h.Add(s.LastMps);
                h.Add(s.LastTarget);
                if (s.LastSide >= 0)
                    h.Add(s.LastSide);   // only then: worlds where nobody's held hash as before
                h.Add(s.CameT);
                h.Add(s.Met);
                h.Add(s.Declined);
                h.Add(s.DeclinedC);
                if (s.DeclinedMs != 0)
                    h.Add(s.DeclinedMs);   // only then: worlds where nobody declines hash as before
                h.Add(s.DeclinedFrom.Count);
                h.Add(s.BrokenOff);
                h.Add(s.Searched);
                h.Add(s.GaveUp);
            }
        Attacks.Hash(ref h);
        for (int i = 0; i < count; i++)
        {
            ref readonly var r = ref recs[i];
            h.Add(r.Unit);
            h.Add(r.Switch);
            h.Add((int)r.Given);
            h.Add(r.Target);
            h.Add((int)r.Why);
            h.Add(r.Ms);
        }
    }

    public void Fill(Snapshot s)
    {
        int player = s.PlayerSide;
        for (int side = 0; side < sides.Length; side++)
        {
            var st = sides[side];
            s.CommanderMode[side] = (byte)(st?.Mode ?? CommanderMode.None);
            s.CommanderOn[side] = On(st, side, player);
            s.CommanderPhase[side] = (byte)(st?.Phase ?? CommanderPhase.None);
            s.CommanderReason[side] = (byte)(st?.Reason ?? CommanderReason.None);
        }
        var gv = s.Groups;
        for (int k = 0; k < gv.Count; k++)
            gv.Commanded[k] = gv.Parent[k] != 0 ? (byte)0 : Mark(Unit.Group(gv.Id[k]), gv.Side[k], player);
        var v = s.Ships;
        for (int k = 0; k < v.Count; k++)
            v.Commanded[k] = groups.Of(v.Entity[k]) != null ? (byte)0 : Mark(Unit.Ship(v.Entity[k]), v.Side[k], player);
    }

    /// <summary>A top unit's mark: his (1), held from him (2), or neither (0).</summary>
    byte Mark(Unit u, int side, int player)
    {
        if (side < 0 || sides[side] is not { Mode: not CommanderMode.None })
            return 0;
        if (Commands(u, side, player))
            return 1;
        return Find(u.Id) is int i and >= 0 && recs[i].Switch == 0 ? (byte)2 : (byte)0;
    }

    ref Rec Get(int unit)
    {
        int i = Find(unit);
        if (i >= 0)
            return ref recs[i];
        if (count == recs.Length)
            Array.Resize(ref recs, recs.Length * 2);
        i = count;
        while (i > 0 && recs[i - 1].Unit > unit)
        {
            recs[i] = recs[i - 1];
            i--;
        }
        recs[i] = new Rec { Unit = unit, Switch = -1 };
        count++;
        return ref recs[i];
    }

    int Find(int unit)
    {
        int lo = 0, hi = count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            int id = recs[mid].Unit;
            if (id == unit)
                return mid;
            if (id < unit)
                lo = mid + 1;
            else
                hi = mid - 1;
        }
        return -1;
    }
}
