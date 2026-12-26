using Fleetwright.Sim.Ai.Captains;
using Fleetwright.Sim.Ai.Knowledge;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;

namespace Fleetwright.Sim.Ai.Admirals;

/// <summary>The admirals (docs/battle/plan.md steps 2.4 and 2.6): one per group, at every level above the captains: a
/// squadron's rear admiral commands its ships' captains, a force's admiral its groups' admirals, as many levels up as
/// forces nest. An admiral holds his group's order (a course and speed, a route, or a behaviour on another unit) and
/// hands it down to his guide (a ship's captain, or a group's admiral) as his own order, at once; when the guide changes
/// (it left, sank or was detached) he hands it to the next. Every second he gives each other member of his line its
/// station (<see cref="GroupSystem.StationOf"/>, <see cref="GroupSystem.StationOfGroup"/>), only when it changed, and
/// hands his guide two limits as orders: the speed the slowest ship of his line makes, less a margin to close up with
/// (or his superior's, if less), and the clearance from the coast his formation's half-width needs (or his superior's,
/// if more). The speed asked of the group is kept and nothing is re-rung after the fact.
/// <para><b>Who has a group:</b> a group in a force's line takes its admiral's orders, as a ship in a squadron's line
/// does its captain's: the player's order to it nudges it out of the line, an order to the force gathers it back,
/// <see cref="AiCommand.Detach"/> pins it out until <see cref="AiCommand.Resume"/>, a route the player gave it hands it
/// back at its end, and its superior's orders for it are dropped meanwhile, with a notice ("resume?") raised once. A
/// group's admiral raises one for his held members too when his own orders change. The AI's own orders (a task's, the
/// side's commander's) take a group out of the line as <see cref="Detachment.Tasked"/>: not the player's, so no notice,
/// and the player's order takes it from its task.</para>
/// <para>Ships that left their group or its line get their captains back, groups that left their force their admirals,
/// and ships that are gone leave their group. He commands his own ships, so he reads them as they are; other ships he'd
/// see through the picture.</para></summary>
public sealed partial class AdmiralLayer(GroupSystem groups, CaptainLayer captains, SeenContacts seen, Doctrine doctrine) : IAiLayer
{
    /// <summary>One admiral: his group's order, kept to hand to a new guide, and who gave it. A handle, the layer and his
    /// group's id (docs/battle/storage.md). What's set is worked out first and written after, by a setter and not through a
    /// reference: working it out may make another admiral, and the rows may move for him.</summary>
    readonly struct Admiral(AdmiralLayer of, int id)
    {
        ref AdmiralRow Row => ref of.rows[id];

        public int GroupId => id;
        public Whose Whose { get => Row.Whose; set => Row.Whose = value; }   // whose order the group is on: its own, its superior's, the player's by hand
        public int HandedTo { get => Row.HandedTo; set => Row.HandedTo = value; }   // the guide unit his order went to, 0 for none yet
        public int LimitTo { get => Row.LimitTo; set => Row.LimitTo = value; }   // the guide units his limit and clearance went to
        public int ClearTo { get => Row.ClearTo; set => Row.ClearTo = value; }
        public double LimitKn { get => Row.LimitKn; set => Row.LimitKn = value; }   // what he gave them (0: none)
        public double ClearM { get => Row.ClearM; set => Row.ClearM = value; }
        public double LimitAbove { get => Row.LimitAbove; set => Row.LimitAbove = value; }   // his superior's (0: none)
        public double ClearAbove { get => Row.ClearAbove; set => Row.ClearAbove = value; }
        public CaptainOrder Order { get => Row.Order; set => Row.Order = value; }   // None: nothing ordered, the guide keeps what it has
        public double CourseDeg { get => Row.CourseDeg; set => Row.CourseDeg = value; }   // NaN course: the guide's own (after a route was cleared)
        public double RudderDeg { get => Row.RudderDeg; set => Row.RudderDeg = value; }
        public double AskedKn { get => Row.AskedKn; set => Row.AskedKn = value; }   // NaN: none
        public int Target { get => Row.Target; set => Row.Target = value; }   // a unit
        public double DistanceM { get => Row.DistanceM; set => Row.DistanceM = value; }
        public double AbeamM { get => Row.AbeamM; set => Row.AbeamM = value; }
        public Span<long> Route => of.longs.Run(Row.RouteAt, Row.RouteRoom);   // packed lat/lons, RouteCount of them (room made with him: a first route allocates nothing)
        public int RouteCount { get => Row.RouteCount; set => Row.RouteCount = value; }
        public bool Loop { get => Row.Loop; set => Row.Loop = value; }
        public bool Watch { get => Row.Watch; set => Row.Watch = value; }   // held by the player on a route: its end hands the group back
        public bool Asked { get => Row.Asked; set => Row.Asked = value; }   // held by the player while his superior's orders for it changed: a notice
        public bool Conn { get => Row.Conn; set => Row.Conn = value; }   // the player has the conn: nothing but the player's helm orders moves the line
        public FireOrder Fire { get => Row.Fire; set => Row.Fire = value; }   // his group's fire order (AdmiralLayer.Fire.cs), engaging FireTarget
        public int FireTarget { get => Row.FireTarget; set => Row.FireTarget = value; }
        public bool Met { get => Row.Met; set => Row.Met = value; }   // doctrine's Engage taken up in this encounter
        public bool Turning { get => Row.Turning; set => Row.Turning = value; }   // turning his line together (AdmiralLayer.Manoeuvres.cs)
        public bool TurnRearFirst { get => Row.TurnRearFirst; set => Row.TurnRearFirst = value; }
        public double TurnDeg { get => Row.TurnDeg; set => Row.TurnDeg = value; }
        public double TurnCourse { get => Row.TurnCourse; set => Row.TurnCourse = value; }
        public double TurnKn { get => Row.TurnKn; set => Row.TurnKn = value; }
        public long TurnStartMs { get => Row.TurnStartMs; set => Row.TurnStartMs = value; }
        public Span<int> TurnShips => of.ints.Run(Row.TurnShipsAt, Row.TurnShipsRoom);   // his line's ships in the order they turn, TurnCount of them (made with him)
        public int TurnCount { get => Row.TurnCount; set => Row.TurnCount = value; }
        public double DaySpacingM { get => Row.DaySpacingM; set => Row.DaySpacingM = value; }   // closed up for the night from this spacing (0: not; docs/battle/night.md Q7)
        public bool Away { get => Row.Away; set => Row.Away = value; }   // turned away from torpedoes, AwayDeg, on AwayCourse; his order waits
        public double AwayDeg { get => Row.AwayDeg; set => Row.AwayDeg = value; }
        public double AwayCourse { get => Row.AwayCourse; set => Row.AwayCourse = value; }
        public long ThreatMs { get => Row.ThreatMs; set => Row.ThreatMs = value; }   // when he last saw the attack
        public AttackPhase Attack { get => Row.Attack; set => Row.Attack = value; }   // his flotilla's attack (AdmiralLayer.Attack.cs) on AttackTarget
        public bool AttackOrdered { get => Row.AttackOrdered; set => Row.AttackOrdered = value; }   // told to Attack (else by doctrine)
        public bool AttackFar { get => Row.AttackFar; set => Row.AttackFar = value; }   // told to by long shots (docs/battle/torpedo-use.md TU7): one spread from afar, then away
        public bool AttackFarDone { get => Row.AttackFarDone; set => Row.AttackFarDone = value; }   // that order through: running from him, not beaten off
        public int AttackTarget { get => Row.AttackTarget; set => Row.AttackTarget = value; }   // the ship; the boats it came in with; the side of him it gains (±1)
        public int AttackShips { get => Row.AttackShips; set => Row.AttackShips = value; }
        public int AttackSide { get => Row.AttackSide; set => Row.AttackSide = value; }
        public int AttackTubes { get => Row.AttackTubes; set => Row.AttackTubes = value; }   // the beam the boats' tubes are trained on (±90), 0 none yet
        public long AttackMs { get => Row.AttackMs; set => Row.AttackMs = value; }   // when the phase began
        public long AttackStartMs { get => Row.AttackStartMs; set => Row.AttackStartMs = value; }   // when the attack first began gaining (0: no attack): its gain's budget runs from it
        public double GainSafeM { get => Row.GainSafeM; set => Row.GainSafeM = value; }   // gaining: the range out of which the enemy's heavy ships let his boats be (BL5h)
        public long GainSafeMs { get => Row.GainSafeMs; set => Row.GainSafeMs = value; }   // when that was judged (0: not yet)
        public int ScreenOn { get => Row.ScreenOn; set => Row.ScreenOn = value; }   // screening (AdmiralLayer.Screen.cs): the ship his station was given on (0: none yet)
        public double ScreenAstern { get => Row.ScreenAstern; set => Row.ScreenAstern = value; }
        public double ScreenAbeam { get => Row.ScreenAbeam; set => Row.ScreenAbeam = value; }
        public int ScreenFight { get => Row.ScreenFight; set => Row.ScreenFight = value; }   // the enemy torpedo craft he's counter-attacking (0: none)
        public long ScreenThreatMs { get => Row.ScreenThreatMs; set => Row.ScreenThreatMs = value; }   // when he last saw one closing
        public double ScreenBearingDeg { get => Row.ScreenBearingDeg; set => Row.ScreenBearingDeg = value; }   // his station's bearing off the screened guide's bow, on its arc (AdmiralLayer.Screen.cs)
        public bool ScreenDivided { get => Row.ScreenDivided; set => Row.ScreenDivided = value; }   // he's divided his squadron for this screen (once an order: the player may merge it)
        public long DisposedMs { get => Row.DisposedMs; set => Row.DisposedMs = value; }   // his force's disposition last judged (AdmiralLayer.Dispose.cs)
        public Span<int> GaveTo => of.ints.Run(Row.GaveToAt, Row.GaveToRoom);   // the members he gave tasks, GaveCount of them, and when (made with him)
        public Span<long> GaveMs => of.longs.Run(Row.GaveMsAt, Row.GaveMsRoom);
        public int GaveCount { get => Row.GaveCount; set => Row.GaveCount = value; }
        public Span<int> AttackDone => of.ints.Run(Row.AttackDoneAt, Row.AttackDoneRoom);   // a force attacking: its groups through with their attacks, AttackDoneCount of them (made with him)
        public int AttackDoneCount { get => Row.AttackDoneCount; set => Row.AttackDoneCount = value; }
        public bool AttackBeaten { get => Row.AttackBeaten; set => Row.AttackBeaten = value; }   // one of them was beaten off
        public long DeployMs { get => Row.DeployMs; set => Row.DeployMs = value; }   // deploying into a line of battle since (AdmiralLayer.Deploy.cs; 0: not)
        public bool Deployed { get => Row.Deployed; set => Row.Deployed = value; }   // deployed in this encounter
        public long FormingMs { get => Row.FormingMs; set => Row.FormingMs = value; }   // forming its line in a new shape since (AdmiralLayer.Deploy.cs; 0: not)
        public bool Force { get => Row.Force; set => Row.Force = value; }   // his group was a force when he last looked (Rekind: divided or merged since)
    }

    /// <summary>An admiral's row, by his group's id: what <see cref="Admiral"/> says of him, his lists runs in the layer's
    /// tables, taken as he's made.</summary>
    struct AdmiralRow
    {
        public Whose Whose;
        public int HandedTo;
        public int LimitTo, ClearTo;
        public double LimitKn, ClearM;
        public double LimitAbove, ClearAbove;
        public CaptainOrder Order;
        public double CourseDeg, RudderDeg;
        public double AskedKn;
        public int Target;
        public double DistanceM, AbeamM;
        public int RouteAt, RouteRoom;
        public int RouteCount;
        public bool Loop;
        public bool Watch;
        public bool Asked;
        public bool Conn;
        public FireOrder Fire;
        public int FireTarget;
        public bool Met;
        public bool Turning;
        public bool TurnRearFirst;
        public double TurnDeg, TurnCourse, TurnKn;
        public long TurnStartMs;
        public int TurnShipsAt, TurnShipsRoom;
        public int TurnCount;
        public double DaySpacingM;
        public bool Away;
        public double AwayDeg, AwayCourse;
        public long ThreatMs;
        public AttackPhase Attack;
        public bool AttackOrdered, AttackFar, AttackFarDone;
        public int AttackTarget, AttackShips, AttackSide;
        public int AttackTubes;
        public long AttackMs;
        public long AttackStartMs;
        public double GainSafeM;
        public long GainSafeMs;
        public int ScreenOn;
        public double ScreenAstern, ScreenAbeam;
        public int ScreenFight;
        public long ScreenThreatMs;
        public double ScreenBearingDeg;
        public bool ScreenDivided;
        public long DisposedMs;
        public int GaveToAt, GaveToRoom;
        public int GaveMsAt, GaveMsRoom;
        public int GaveCount;
        public int AttackDoneAt, AttackDoneRoom;
        public int AttackDoneCount;
        public bool AttackBeaten;
        public long DeployMs;
        public bool Deployed;
        public long FormingMs;
        public bool Force;
    }

    AdmiralRow[] rows = new AdmiralRow[64];
    readonly RunTable<long> longs = new(512);
    readonly RunTable<int> ints = new(512);

    Admiral[] admirals = new Admiral[8];   // those there are, by their groups' ids
    int count;
    readonly List<int> scratch = [];
    readonly List<(int Ship, double AsternM, double AbeamM)> line = [];

    public bool Active => groups.Count > 0 || count > 0 || AnySuperiors();

    /// <summary>The units' tasks: a withdrawing group doesn't take up doctrine's fight (set by the AI system).</summary>
    internal Tasks.TaskLayer? Tasks { get; set; }

    /// <summary>Who can fight whom (docs/battle/command.md 5.1g): whether a flotilla presses its attack home.</summary>
    internal Knowledge.MatchupJudge Judge { get; set; } = null!;

    /// <summary>How many notices admirals have raised (a group's notice going up).</summary>
    public int Notices { get; private set; }

    public int OwnPeriodMs(SimSettings s) => s.AdmiralPeriodMs;

    public int PeriodMs(in AiContext ctx)
    {
        int period = ctx.Settings.AiRailsPeriodMs;
        for (int k = 0; k < groups.Count; k++)
        {
            if (groups[k].IsForce)
                continue;
            var members = groups[k].Line;
            for (int i = 0; i < members.Count; i++)
                if (ctx.Ships.SlotOf(members[i]) is int slot and >= 0)
                {
                    var tier = ctx.Ships.TierOf(slot);
                    if (tier == ClockTier.Fine)
                        return ctx.Settings.AdmiralPeriodMs;
                    if (tier == ClockTier.Coarse)
                        period = Math.Min(period, ctx.Settings.CoarseStepMs);
                }
        }
        return period;
    }

    /// <summary>A group's admiral's order, its target unit and whose it is; None if he has none.</summary>
    public (CaptainOrder Order, int Target, Whose Whose) Of(int groupId) =>
        Find(groupId) is int i and >= 0 ? (admirals[i].Order, admirals[i].Target, admirals[i].Whose) : (CaptainOrder.None, 0, Whose.Own);

    /// <summary>The speed asked of a group (NaN if none) and the limit its guide was given (0: none).</summary>
    public (double AskedKn, double LimitKn) SpeedOf(int groupId) =>
        Find(groupId) is int i and >= 0 ? (admirals[i].AskedKn, admirals[i].LimitKn) : (double.NaN, 0);

    /// <summary>The clearance from the coast a group's admiral gave its guide (0: none).</summary>
    public double ClearanceOf(int groupId) => Find(groupId) is int i and >= 0 ? admirals[i].ClearM : 0;

    /// <summary>Whether a group's admiral has a notice up: held by the player, his superior's orders for it changed.</summary>
    public bool IsAsked(int groupId) => Find(groupId) is int i and >= 0 && admirals[i].Asked;

    /// <summary>Whether a ship steams in a line the player has the conn of (docs/battle/command.md "The conn"): her
    /// squadron's, she in its line, or a force's above it, each group in its force's line.</summary>
    public bool LineConned(int ship)
    {
        if (!groups.InLine(ship) || groups.Of(ship) is not { } g)
            return false;
        while (true)
        {
            if (Find(g.GroupId) is int i and >= 0 && admirals[i].Conn)
                return true;
            if (g.Parent == 0 || groups.Get(g.Parent) is not { } up || up.DetachmentOf(g.GroupId) != Detachment.InLine)
                return false;
            g = up;
        }
    }

    /// <summary>An order to a group, as a command (<see cref="UnitOrders"/>).</summary>
    public void Order(in AiContext ctx, in Command c)
    {
        var u = new Unit(c.Entity);
        if (groups.Get(u.GroupId) is not { } g)
            return;
        var code = (AiCommand)c.Code;
        var from = OrderFrom.Of(c);
        var parent = g.Parent != 0 ? groups.Get(g.Parent) : null;
        var detached = parent?.DetachmentOf(g.GroupId) ?? Detachment.InLine;
        var a = Get(g.GroupId);
        Rekind(ctx, g, a);

        switch (code)
        {
            case AiCommand.FireAtWill or AiCommand.HoldFire or AiCommand.Engage:
                FireOrdered(ctx, g, a, c);   // the guns: the line keeps its stations
                return;
            case AiCommand.Form:
                ctx.Issue(GroupSystem.SetFormation(g.GroupId, (Formation)c.A, c.X, c.Y));   // the line keeps its orders
                return;
            case AiCommand.Shape:
                ctx.Issue(GroupSystem.Shape(g.GroupId, (LineShape)c.A, c.X));   // the line keeps its orders, its groups making for their places
                a.FormingMs = g.IsForce ? ctx.NowMs : 0;
                return;
            case AiCommand.Conn when c.X == 0:
                a.Conn = false;   // the conn given back: its order stands, its admiral's judgement too
                return;
        }

        switch (code)
        {
            case AiCommand.Resume:
                if (parent != null && detached != Detachment.InLine)
                    ctx.Issue(GroupSystem.DetachGroup(g.GroupId, Detachment.InLine));   // its force's admiral gives it its station
                (a.Asked, a.Conn) = (false, false);
                if (a.Whose == Whose.Player)
                    a.Whose = Whose.Own;   // let go: its superior's station comes next think
                return;
            case AiCommand.Detach:
                if (parent == null || Chain.Pin(from, detached) is not { } pin)
                    return;
                ctx.Issue(GroupSystem.DetachGroup(g.GroupId, pin));
                Release(ctx, g, a);   // it holds what it was doing, the player's (or its task's) now
                if (from.Hand)
                    a.Whose = Whose.Player;
                return;
            case AiCommand.SpeedLimit:
                a.LimitAbove = c.X;
                Limit(ctx, g, a);
                return;
            case AiCommand.Clearance:
                a.ClearAbove = c.X;
                Clear(ctx, g, a);
                return;
        }

        if (parent != null)
        {
            // its superior's order waits while it's out of the line (the player has it: a notice; its task: none, it
            // waits for its end); the player's takes it out of the line or from its task, a task's out of the line
            if (Chain.Place(from, detached, out bool ask) is not { } place)
            {
                if (ask)
                    Ask(a);
                return;
            }
            if (place != detached)
            {
                if (detached == Detachment.InLine)
                    (a.LimitAbove, a.ClearAbove) = (0, 0);   // its superior's limits go with its superior
                ctx.Issue(GroupSystem.DetachGroup(g.GroupId, detached = place));
            }
        }
        var whose = from.Whose;
        if (whose == Whose.Superior)
            a.Asked = false;   // in its superior's hands again
        else
            Gather(ctx, g);
        a.Whose = whose;
        a.Conn = whose == Whose.Player && (code == AiCommand.Conn || a.Conn && Chain.IsHelmOrder(code));   // as a captain's
        (a.Turning, a.Away, a.DeployMs, a.FormingMs) = (false, false, 0, 0);   // a new order ends a turn under way, a turn-away, a deployment, forming

        if (code == AiCommand.TurnTogether)
        {
            StartTurn(ctx, g, a, c.X, c.Y != 0, keep: false);
            AskHeld(g);
            return;
        }

        int lead = ctx.Ships.SlotOf(groups.GuideShip(g));
        if (code == AiCommand.Deploy)
        {
            if (lead >= 0)
                DeployOrdered(ctx, g, a, c.X, lead);
            AskHeld(g);
            return;
        }
        switch (code)
        {
            case AiCommand.Course:
                (a.Order, a.CourseDeg, a.RudderDeg, a.RouteCount, a.Loop) = (CaptainOrder.Course, c.X, c.Y, 0, false);
                break;
            case AiCommand.Speed:
                if (a.Order is not (CaptainOrder.Course or CaptainOrder.Route))
                    (a.Order, a.CourseDeg, a.RudderDeg) = (CaptainOrder.Course, double.NaN, 0);
                a.AskedKn = c.X;
                break;
            case AiCommand.Hold or AiCommand.Conn:   // the conn taken: on the course and speed ordered now
                (a.Order, a.CourseDeg, a.RudderDeg, a.RouteCount, a.Loop) = (CaptainOrder.Course, double.NaN, 0, 0, false);
                a.AskedKn = lead >= 0 ? ctx.Ships[lead].SpeedOrderKn : double.NaN;
                break;
            case AiCommand.ClearRoute:
                (a.Order, a.CourseDeg, a.RudderDeg, a.RouteCount, a.Loop) = (CaptainOrder.Course, double.NaN, 0, 0, false);
                break;
            case AiCommand.AddWaypoint:
                if (a.Order != CaptainOrder.Route)
                    (a.RouteCount, a.Loop) = (0, false);
                a.Order = CaptainOrder.Route;
                if (a.RouteCount == a.Route.Length)
                {
                    ref var r = ref rows[a.GroupId];
                    longs.Grow(ref r.RouteAt, ref r.RouteRoom, Math.Max(8, 2 * r.RouteRoom));
                }
                a.Route[a.RouteCount++] = c.A;
                break;
            case AiCommand.LoopRoute:
                a.Loop = c.X != 0;
                break;
            case AiCommand.Screen:
                (a.Order, a.Target, a.DistanceM, a.AbeamM) = (CaptainOrder.Screen, (int)c.A, c.X > 0 ? c.X : ctx.Settings.ScreenM, 0);
                (a.ScreenOn, a.ScreenFight, a.ScreenDivided, a.AttackOrdered) = (0, 0, false, false);
                (a.AttackFar, a.AttackFarDone) = (false, false);
                break;
            case AiCommand.Attack:
                (a.Order, a.Target, a.DistanceM, a.AbeamM) = (CaptainOrder.Fight, Unit.Ship((int)c.A).Id, 0, 0);
                (a.AttackOrdered, a.Attack, a.AttackTarget, a.AttackDoneCount, a.AttackBeaten) = (true, AttackPhase.None, 0, 0, false);   // from a fresh start
                (a.AttackFar, a.AttackFarDone) = (c.X != 0, false);
                break;
            case AiCommand.Follow or AiCommand.Station or AiCommand.Run or AiCommand.Shadow or AiCommand.Fight:
                (a.AttackOrdered, a.AttackFar, a.AttackFarDone) = (false, false, false);
                a.Order = code switch
                {
                    AiCommand.Follow => CaptainOrder.Follow,
                    AiCommand.Station => CaptainOrder.Station,
                    AiCommand.Shadow => CaptainOrder.Shadow,
                    AiCommand.Fight => CaptainOrder.Fight,
                    _ => CaptainOrder.Run,
                };
                (a.Target, a.DistanceM, a.AbeamM) = ((int)c.A, c.X, c.Y);
                break;
            default:
                throw new ArgumentException($"unknown AI command {c.Code}");
        }
        a.Watch = a.Order == CaptainOrder.Route && whose != Whose.Superior && detached == Detachment.Nudged;
        AskHeld(g);   // his orders changed: his members the player holds are asked back

        var to = GuideUnit(g);
        if (to.Id == 0 || lead < 0)
            return;   // every member detached (or the guide just sank): the order waits for a guide
        Limit(ctx, g, a);
        Clear(ctx, g, a);
        if (a.HandedTo != to.Id)
            HandOver(ctx, a, to);   // everything he holds, this order with it
        else
            ctx.Issue(c with { Entity = to.Id, B = (int)OrderSource.Superior });
    }

    public void Think(in AiContext ctx)
    {
        var ships = ctx.Ships;

        // ships no longer at sea leave their groups
        scratch.Clear();
        for (int k = 0; k < groups.Count; k++)
        {
            if (groups[k].IsForce)
                continue;
            var members = groups[k].Members;
            for (int i = 0; i < members.Count; i++)
                if (ships.SlotOf(members[i]) < 0)
                    scratch.Add(members[i]);
        }
        foreach (int m in scratch)
            ctx.Issue(GroupSystem.Remove(m));

        // groups that are gone take their admirals' orders with them
        for (int i = count - 1; i >= 0; i--)
            if (groups.Get(admirals[i].GroupId) == null)
                Remove(i);
        if (ctx.Slot <= 0)
            Arcs(ctx);   // the screens' arcs, each judged once a period (the first tick's)

        for (int k = 0; k < groups.Count; k++)   // indexed: a foreach over the interfaces would allocate
        {
            var g = groups[k];
            if (!ctx.Due(g.GroupId))
                continue;   // not his tick (docs/battle/workers.md W12)
            var a = Get(g.GroupId);
            Rekind(ctx, g, a);
            int lead = ships.SlotOf(groups.GuideShip(g));
            if (a.Watch && lead >= 0)
            {
                // a route the player gave a group out of its force's line: at its end, back to its force
                var s = ships[lead];
                if (s.RouteLoop)
                    a.Watch = false;
                else if (s.Helm != Helm.Route)
                {
                    (a.Watch, a.Order, a.CourseDeg) = (false, CaptainOrder.Course, double.NaN);
                    if (g.Parent != 0 && groups.Get(g.Parent)?.DetachmentOf(g.GroupId) == Detachment.Nudged)
                        ctx.Issue(GroupSystem.DetachGroup(g.GroupId, Detachment.InLine));
                }
            }
            var to = GuideUnit(g);
            if (to.Id == 0 || lead < 0)
                continue;
            if (groups.UnitOf(ships[lead].Entity) == g)
            {
                // his unit's call, told to the chain after this think (docs/battle/workers.md W11): while its guide fights,
                // he fights, or it scouts (its task reads it); a unit on other orders has nobody to tell
                bool fights = captains.Of(ships[lead].Entity).Order == CaptainOrder.Fight;
                if (fights || a.Order == CaptainOrder.Fight || Tasks?.Of(Unit.Group(g.GroupId)).Kind == Ai.Tasks.TaskKind.Scout)
                {
                    var call = Judge.Call(ctx, ships[lead], fights);
                    if (call.Away && !captains.HoldsReach(ships[lead].Entity, ships[lead].Side))
                        captains.JudgeRearguard(ctx, g, call.Result.SpeedB, call.Result.BandB, call.TurnedMs);   // running: does anyone stay behind (balance.md BL5)
                }
                else
                    Judge.Quiet(ships[lead]);
            }
            if (a.Turning)
                TurnStep(ctx, g, a);
            if (Manoeuvring(g))
            {
                // turning together: every ship has her course; no stations, no new guide's orders until it's done (a
                // flotilla firing as it turns: its boats on the signal they hold)
                if (a.Fire == FireOrder.Engage)
                    HandFire(ctx, g, a, fresh: false);
                Limit(ctx, g, a);
                Clear(ctx, g, a);
                continue;
            }
            if (a.HandedTo != to.Id)
                HandOver(ctx, a, to);
            CloseUp(ctx, g, a, lead);
            WingsStep(ctx, g, a, lead);
            FormingStep(ctx, g, a, lead);
            bool deploying = DeployStep(ctx, g, a, lead);
            if (deploying && a.DeployMs == ctx.NowMs)
                continue;   // just begun: the line is given its stations, and its guide its course, next think
            if (!deploying)
            {
                TakeUpStanding(ctx, g, a, lead);
                DisposeStep(ctx, g, a, lead);
            }
            if (TurnAway(ctx, g, a, lead))
                continue;   // turning together: no stations until it's round
            ScreenStep(ctx, g, a);
            if (AttackStep(ctx, g, a, lead))
                continue;   // the flotilla turning together to fire
            if (a.Fire == FireOrder.Engage)
                HandFire(ctx, g, a, fresh: false);
            Limit(ctx, g, a);
            Clear(ctx, g, a);
            var members = g.Line;
            if (!g.IsForce && a.Attack == AttackPhase.None)
                Stragglers(ctx, g, a);   // a ship that can't keep the line out of its chain, or back at its rear
            for (int i = 1; i < members.Count; i++)
            {
                if (ScreenHanded(ctx, g, a, i) || AttackHanded(ctx, g, a, i))
                    continue;   // a force screening, or attacking: each of its groups on its own station of the arc, or its own attack
                if (!g.IsForce && i >= g.Keeping)
                    OrderStraggler(ctx, g, members[i]);
                else if (!g.IsForce)
                {
                    var (target, astern, abeam) = GroupSystem.StationOf(g, i);
                    if (!captains.Holds(members[i], CaptainOrder.Station, target, astern, abeam))
                        ctx.Issue(ctx.Orders.Station(Unit.Ship(members[i]), Unit.Ship(target), astern, abeam, OrderSource.Superior));
                }
                else
                {
                    var (target, astern, abeam) = Forming(g) ? FinalStation(g, i) : groups.StationOfGroup(g, i);
                    if (target != 0 && !Holds(members[i], target, astern, abeam))
                        ctx.Issue(ctx.Orders.Station(Unit.Group(members[i]), Unit.Ship(target), astern, abeam, OrderSource.Superior));
                }
            }
        }

        // captains and admirals still holding a superior's order for a unit no longer in a line: theirs again
        for (int i = captains.Count - 1; i >= 0; i--)
        {
            int e = captains.SuperiorsAt(i);
            if (e != 0 && !groups.InLine(e))
                ctx.Issue(ctx.Orders.Release(Unit.Ship(e)));
        }
        for (int i = 0; i < count; i++)
            if (admirals[i].Whose == Whose.Superior && groups.Get(admirals[i].GroupId) is { } g && !groups.InForceLine(g))
                ctx.Issue(ctx.Orders.Release(Unit.Group(g.GroupId)));
    }

    /// <summary>Night's close order (docs/battle/night.md Q7): by night at his guide (<see cref="AiNight"/>), a squadron's spacing closed to doctrine's <see cref="DoctrineField.NightSpacingShare"/> of the day's
    /// (the group's own, so its rails and its stations agree), and opened to the day's again once the sun's back over it,
    /// unless its spacing was changed meanwhile (the player's, then).</summary>
    void CloseUp(in AiContext ctx, GroupSystem.Group g, Admiral a, int lead)
    {
        if (g.IsForce)
            return;
        var guide = ctx.Ships[lead];
        bool night = AiNight.At(ctx, guide.Position, ctx.World.Time);
        double share = doctrine.OfGroup(g, guide.Side, DoctrineField.NightSpacingShare);
        if (night && a.DaySpacingM == 0 && share is > 0 and < 1)
        {
            a.DaySpacingM = g.SpacingM;
            ctx.Issue(GroupSystem.SetFormation(g.GroupId, g.Formation, g.SpacingM * share, g.BearingDeg));
        }
        else if (!night && a.DaySpacingM > 0)
        {
            if (Math.Abs(g.SpacingM - a.DaySpacingM * share) < 1)
                ctx.Issue(GroupSystem.SetFormation(g.GroupId, g.Formation, a.DaySpacingM, g.BearingDeg));
            a.DaySpacingM = 0;
        }
    }

    /// <summary>A squadron's lookouts (docs/battle/allocation.md AL4): leading its side's main body with nothing of its
    /// side scouting ahead (<see cref="Roles.Lookouts"/>), in line ahead with ships to spare, its side's commander's,
    /// before contact (no enemy held, or lost, or going home) and by day, its admiral puts its last ships out on its bows
    /// (<see cref="GroupSystem.Group.Wings"/>) a <see cref="SimSettings.LookoutVisibilityShare"/> of the visibility off
    /// its guide; else they come in. Given again when the visibility moves their distance by more than a quarter.</summary>
    void WingsStep(in AiContext ctx, GroupSystem.Group g, Admiral a, int lead)
    {
        if (g.IsForce)
            return;
        var guide = ctx.Ships[lead];
        double want = 0;
        if (g.Formation == Formation.Column && g.Line.Count >= 3 && a.Whose != Whose.Player && !a.Conn && Roles.Lookouts(g.GroupId) &&
            Commanders is { } cm && cm.Commands(Unit.Group(groups.TopOf(g).GroupId), guide.Side, ctx.World.PlayerSide) &&
            cm.PhaseOf(guide.Side).Phase is Sim.Ai.Commanders.CommanderPhase.NoContact or Sim.Ai.Commanders.CommanderPhase.Lost or Sim.Ai.Commanders.CommanderPhase.Home &&
            !AiNight.At(ctx, guide.Position, ctx.World.Time))
            want = ctx.Settings.LookoutVisibilityShare * ctx.World.Weather.At(guide.Position, ctx.World.Time).VisibilityM;
        if (want == 0 ? g.WingM == 0 : g.WingM > 0 && Math.Abs(want - g.WingM) <= 0.25 * g.WingM)
            return;
        ctx.Issue(GroupSystem.SetWings(g.GroupId, want));
    }

    /// <summary>Whether a group's admiral already holds his superior's order to keep this station on a ship.</summary>
    bool Holds(int groupId, int ship, double astern, double abeam) =>
        Find(groupId) is int i and >= 0 && admirals[i] is { Whose: Whose.Superior, Order: CaptainOrder.Station } a &&
        a.Target == Unit.Ship(ship).Id && a.DistanceM == astern && a.AbeamM == abeam;

    /// <summary>His group changed kind under him (docs/battle/admirals-orders.md O1c: a squadron divided into a force of two
    /// divisions, or a force merged back into a squadron; it keeps its id, so he stays, his order with him): what only the
    /// other kind's admiral keeps goes. A squadron's own attack and screen station, a force's deployment, forming,
    /// dispositions and its groups' attacks; every boat of his tree has her torpedoes back from the signal she waited for.
    /// His order, and his divide once an order (<see cref="Admiral.ScreenDivided"/>), stay: an ordered attack is taken up
    /// afresh as the new kind takes it (a force hands it to its divisions).</summary>
    void Rekind(in AiContext ctx, GroupSystem.Group g, Admiral a)
    {
        if (a.Force == g.IsForce)
            return;
        a.Force = g.IsForce;
        Ships(g, tree);
        foreach (int ship in tree)
            HoldTorpedoes(ctx, ship, false);
        (a.Attack, a.AttackTarget, a.AttackShips, a.AttackSide, a.AttackTubes, a.AttackMs, a.GainSafeMs, a.AttackStartMs) =
            (AttackPhase.None, 0, 0, 0, 0, 0, 0, 0);
        (a.AttackDoneCount, a.AttackBeaten) = (0, false);
        (a.ScreenOn, a.ScreenAstern, a.ScreenAbeam, a.ScreenFight, a.ScreenThreatMs) = (0, 0, 0, 0, 0);
        (a.DeployMs, a.Deployed, a.FormingMs, a.DisposedMs, a.GaveCount) = (0, false, 0, 0, 0);
    }

    /// <summary>The unit a group's orders go to: its guide ship's captain, or its guide group's admiral.</summary>
    static Unit GuideUnit(GroupSystem.Group g) => g.Guide == 0 ? default : g.IsForce ? Unit.Group(g.Guide) : Unit.Ship(g.Guide);

    /// <summary>The player's order to a group is to all of it: the members only nudged out of its line come back in.</summary>
    void Gather(in AiContext ctx, GroupSystem.Group g)
    {
        scratch.Clear();
        for (int i = 0; i < g.Members.Count; i++)
            if (g.DetachmentAt(i) == Detachment.Nudged)
                scratch.Add(g.Members[i]);
        foreach (int m in scratch)
            ctx.Issue(g.IsForce ? GroupSystem.DetachGroup(m, Detachment.InLine) : GroupSystem.Detach(m, Detachment.InLine));
    }

    /// <summary>A group's orders changed: each member the player holds is asked back (not one on its task).</summary>
    void AskHeld(GroupSystem.Group g)
    {
        for (int i = 0; i < g.Members.Count; i++)
            if (g.DetachmentAt(i) is Detachment.Nudged or Detachment.Pinned)
            {
                if (g.IsForce)
                    Ask(Get(g.Members[i]));
                else
                    captains.Ask(g.Members[i]);
            }
    }

    /// <summary>A notice raised on a group the player holds (<see cref="AiCommand.Ask"/>).</summary>
    internal void Ask(int groupId)
    {
        if (groups.Get(groupId) != null)
            Ask(Get(groupId));
    }

    /// <summary>A group out of its force's line is its admiral's own again (<see cref="AiCommand.Release"/>).</summary>
    internal void Release(in AiContext ctx, int groupId)
    {
        if (groups.Get(groupId) is { } g && Find(groupId) is int i and >= 0)
            Release(ctx, g, admirals[i]);
    }

    void Ask(Admiral a)
    {
        if (a.Asked)
            return;
        a.Asked = true;
        Notices++;
    }

    /// <summary>A group no longer its superior's (it left its force, or was detached): it holds the course and speed
    /// ordered now, and its superior's limits go. Not an order: the admiral finds he has nobody above him.</summary>
    void Release(in AiContext ctx, GroupSystem.Group g, Admiral a)
    {
        int lead = ctx.Ships.SlotOf(groups.GuideShip(g));
        var to = GuideUnit(g);
        if (a.Order is not (CaptainOrder.Course or CaptainOrder.Route) && lead >= 0 && to.Id != 0)
        {
            (a.Order, a.CourseDeg, a.RudderDeg, a.RouteCount, a.Loop) = (CaptainOrder.Course, double.NaN, 0, 0, false);
            a.AskedKn = ctx.Ships[lead].SpeedOrderKn;
            ctx.Issue(ctx.Orders.Hold(to, OrderSource.Superior));
        }
        (a.LimitAbove, a.ClearAbove, a.Whose, a.Asked) = (0, 0, Whose.Own, false);
        if (to.Id != 0)
        {
            Limit(ctx, g, a);
            Clear(ctx, g, a);
        }
    }

    /// <summary>A new guide takes everything the group was ordered, and the old one's limits go.</summary>
    void HandOver(in AiContext ctx, Admiral a, Unit to)
    {
        int old = a.HandedTo;
        a.HandedTo = to.Id;
        if (old != 0 && old == a.LimitTo)
        {
            ctx.Issue(ctx.Orders.SpeedLimit(new Unit(old), 0));
            (a.LimitTo, a.LimitKn) = (0, 0);
        }
        if (old != 0 && old == a.ClearTo)
        {
            ctx.Issue(ctx.Orders.Clearance(new Unit(old), 0));
            (a.ClearTo, a.ClearM) = (0, 0);
        }
        var o = ctx.Orders;
        const OrderSource Up = OrderSource.Superior;
        if (a.Away)
        {
            ctx.Issue(o.Course(to, a.AwayCourse, 0, Up));   // turned away from torpedoes: his order waits
            return;
        }
        switch (a.Order)
        {
            case CaptainOrder.None:
                ctx.Issue(o.Hold(to, Up));   // nothing ordered: the guide keeps what it has, out of any station
                break;
            case CaptainOrder.Course:
                ctx.Issue(double.IsNaN(a.CourseDeg) ? o.Hold(to, Up) : o.Course(to, a.CourseDeg, a.RudderDeg, Up));
                break;
            case CaptainOrder.Route:
                ctx.Issue(o.ClearRoute(to, Up));
                for (int i = 0; i < a.RouteCount; i++)
                    ctx.Issue(o.AddWaypoint(to, a.Route[i], Up));
                if (a.Loop)
                    ctx.Issue(o.LoopRoute(to, true, Up));
                break;
            case CaptainOrder.Follow:
                ctx.Issue(o.Follow(to, new Unit(a.Target), a.DistanceM, Up));
                break;
            case CaptainOrder.Station:
                ctx.Issue(o.Station(to, new Unit(a.Target), a.DistanceM, a.AbeamM, Up));
                break;
            case CaptainOrder.Run:
                ctx.Issue(o.Run(to, new Unit(a.Target), Up));
                break;
            case CaptainOrder.Shadow:
                ctx.Issue(o.Shadow(to, new Unit(a.Target), a.DistanceM, Up));
                break;
            case CaptainOrder.Fight:
                ctx.Issue(a.AttackOrdered && groups.Get(a.GroupId) is { IsForce: true }
                    ? a.AttackFar ? o.LongShots(to, new Unit(a.Target).Entity, Up) : o.Attack(to, new Unit(a.Target).Entity, Up)   // a force attacking: its guide group attacks too
                    : o.Fight(to, new Unit(a.Target), a.DistanceM, Up));
                break;
            case CaptainOrder.Screen:
                if (groups.Get(a.GroupId) is { IsForce: true })
                    ctx.Issue(o.Screen(to, new Unit(a.Target), a.DistanceM, Up));   // its guide group screens too
                else if (a.ScreenFight != 0)
                    ctx.Issue(o.Fight(to, Unit.Ship(a.ScreenFight), 0, Up));
                else if (a.ScreenOn != 0)
                    ctx.Issue(o.Station(to, Unit.Ship(a.ScreenOn), a.ScreenAstern, a.ScreenAbeam, Up));
                else
                    ctx.Issue(o.Hold(to, Up));   // given its station by the next think
                break;
        }
        if (!double.IsNaN(a.AskedKn) && a.Order is CaptainOrder.None or CaptainOrder.Course or CaptainOrder.Route)
            ctx.Issue(o.Speed(to, a.AskedKn, Up));   // a behaviour sets its own speed: a speed after it would make it a course
    }

    /// <summary>The guide's speed limit: what the slowest ship of the line makes, down the tree, less a margin to close
    /// up with (none for a ship alone), or the superior's if less. Given only when it changes.</summary>
    void Limit(in AiContext ctx, GroupSystem.Group g, Admiral a)
    {
        groups.LineOffsets(g, line);
        double cap = 0;
        if (line.Count > 1)
        {
            double slowest = double.MaxValue;
            for (int i = 0; i < line.Count; i++)
                if (ctx.Ships.SlotOf(line[i].Ship) is int m and >= 0)
                    slowest = Math.Min(slowest, ctx.Ships[m].Handling.Class.Motion.MaxSpeedKn);
            cap = Math.Max(slowest - ctx.Settings.GroupSpeedMarginKn, 0.1);
        }
        if (a.LimitAbove > 0)
            cap = cap > 0 ? Math.Min(cap, a.LimitAbove) : a.LimitAbove;
        int to = GuideUnit(g).Id;
        if (a.LimitTo == to && a.LimitKn == cap)
            return;
        if (a.LimitTo != 0 && a.LimitTo != to)
            ctx.Issue(ctx.Orders.SpeedLimit(new Unit(a.LimitTo), 0));
        (a.LimitTo, a.LimitKn) = (to, cap);
        ctx.Issue(ctx.Orders.SpeedLimit(new Unit(to), cap));
    }

    /// <summary>The guide's clearance from the coast: the farthest station abeam of it, down the tree, or the
    /// superior's if more. Given only when it changes.</summary>
    void Clear(in AiContext ctx, GroupSystem.Group g, Admiral a)
    {
        groups.LineOffsets(g, line);
        double width = 0;
        for (int i = 1; i < line.Count; i++)
            if (!groups.IsWing(line[i].Ship))   // a lookout keeps herself off the coast
                width = Math.Max(width, Math.Abs(line[i].AbeamM));
        width = Math.Max(width, a.ClearAbove);
        int to = GuideUnit(g).Id;
        if (a.ClearTo == to && a.ClearM == width)
            return;
        if (a.ClearTo != 0 && a.ClearTo != to)
            ctx.Issue(ctx.Orders.Clearance(new Unit(a.ClearTo), 0));
        (a.ClearTo, a.ClearM) = (to, width);
        ctx.Issue(ctx.Orders.Clearance(new Unit(to), width));
    }

    bool AnySuperiors()
    {
        for (int i = 0; i < captains.Count; i++)
            if (captains.SuperiorsAt(i) != 0)
                return true;
        return false;
    }

    public void Hash(ref StateHash h)
    {
        h.Add(count);
        h.Add(Notices);
        HashArcs(ref h);
        for (int i = 0; i < count; i++)
        {
            var a = admirals[i];
            h.Add(a.GroupId);
            h.Add((int)a.Whose);
            h.Add(a.HandedTo);
            h.Add(a.LimitTo);
            h.Add(a.LimitKn);
            h.Add(a.LimitAbove);
            h.Add(a.ClearTo);
            h.Add(a.ClearM);
            h.Add(a.ClearAbove);
            h.Add((int)a.Order);
            h.Add(a.CourseDeg);
            h.Add(a.RudderDeg);
            h.Add(a.AskedKn);
            h.Add(a.Target);
            h.Add(a.DistanceM);
            h.Add(a.AbeamM);
            h.Add(a.RouteCount);
            for (int k = 0; k < a.RouteCount; k++)
                h.Add(a.Route[k]);
            h.Add(a.Loop);
            h.Add(a.Watch);
            h.Add(a.Asked);
            if (a.DaySpacingM != 0)
                h.Add(a.DaySpacingM);   // (only when closed up: the hashes of worlds by day as they were)
            h.Add((int)a.Fire);
            h.Add(a.FireTarget);
            h.Add(a.Met);
            h.Add(a.Conn);
            if (a.Turning)
            {
                h.Add(a.TurnRearFirst);
                h.Add(a.TurnDeg);
                h.Add(a.TurnCourse);
                h.Add(a.TurnKn);
                h.Add(a.TurnStartMs);
                for (int k = 0; k < a.TurnCount; k++)
                    h.Add(a.TurnShips[k]);
            }
            if (a.Away)
            {
                h.Add(a.AwayDeg);
                h.Add(a.AwayCourse);
                h.Add(a.ThreatMs);
            }
            if (a.GaveCount > 0)
            {
                h.Add(a.DisposedMs);
                for (int k = 0; k < a.GaveCount; k++)
                {
                    h.Add(a.GaveTo[k]);
                    h.Add(a.GaveMs[k]);
                }
            }
            if (a.AttackDoneCount > 0)
            {
                h.Add(a.AttackBeaten);
                for (int k = 0; k < a.AttackDoneCount; k++)
                    h.Add(a.AttackDone[k]);
            }
            if (a.DeployMs != 0 || a.Deployed)
            {
                h.Add(a.DeployMs);
                h.Add(a.Deployed);
            }
            if (a.FormingMs != 0)
                h.Add(a.FormingMs);
            if (groups.Get(a.GroupId) is { } kind && kind.IsForce != a.Force)
                h.Add(true);   // only then (divided or merged, not yet looked at): other worlds hash as before
            if (a.Order == CaptainOrder.Screen)
            {
                h.Add(a.ScreenOn);
                h.Add(a.ScreenAstern);
                h.Add(a.ScreenAbeam);
                h.Add(a.ScreenFight);
                h.Add(a.ScreenThreatMs);
                h.Add(a.ScreenBearingDeg);
                h.Add(a.ScreenDivided);
            }
            if (a.Attack != AttackPhase.None || a.AttackOrdered)
            {
                h.Add((int)a.Attack);
                h.Add(a.AttackOrdered);
                if (a.AttackFar)
                    h.Add(0xFA2u);   // only then
                h.Add(a.AttackTarget);
                h.Add(a.AttackShips);
                h.Add(a.AttackSide);
                h.Add(a.AttackTubes);
                h.Add(a.AttackMs);
                h.Add(a.AttackStartMs);
                if (a.GainSafeMs != 0)
                    h.Add(a.GainSafeM);
            }
        }
    }

    public void Fill(Snapshot s)
    {
        var v = s.Groups;
        for (int k = 0; k < v.Count; k++)
        {
            v.Asked[k] = IsAsked(v.Id[k]);
            v.Conn[k] = Find(v.Id[k]) is int i and >= 0 && admirals[i].Conn;
        }
    }

    /// <summary>A group's admiral, made (nothing ordered yet) if it has none, once per group.</summary>
    Admiral Get(int groupId)
    {
        int i = Find(groupId);
        if (i >= 0)
            return admirals[i];
        if (count == admirals.Length)
            Array.Resize(ref admirals, admirals.Length * 2);
        i = count;
        while (i > 0 && admirals[i - 1].GroupId > groupId)
        {
            admirals[i] = admirals[i - 1];
            i--;
        }
        if (groupId >= rows.Length)
            Array.Resize(ref rows, Math.Max(groupId + 1, rows.Length * 2));
        rows[groupId] = new AdmiralRow
        {
            CourseDeg = double.NaN, AskedKn = double.NaN, Force = groups.Get(groupId)?.IsForce == true,
            RouteAt = longs.Take(8), RouteRoom = 8,
            TurnShipsAt = ints.Take(16), TurnShipsRoom = 16,
            GaveToAt = ints.Take(4), GaveToRoom = 4,
            GaveMsAt = longs.Take(4), GaveMsRoom = 4,
            AttackDoneAt = ints.Take(4), AttackDoneRoom = 4,
        };
        admirals[i] = new Admiral(this, groupId);
        count++;
        return admirals[i];
    }

    int Find(int groupId)
    {
        int lo = 0, hi = count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            int id = admirals[mid].GroupId;
            if (id == groupId)
                return mid;
            if (id < groupId)
                lo = mid + 1;
            else
                hi = mid - 1;
        }
        return -1;
    }

    void Remove(int i)
    {
        ref var r = ref rows[admirals[i].GroupId];
        longs.Give(r.RouteAt, r.RouteRoom);
        ints.Give(r.TurnShipsAt, r.TurnShipsRoom);
        ints.Give(r.GaveToAt, r.GaveToRoom);
        longs.Give(r.GaveMsAt, r.GaveMsRoom);
        ints.Give(r.AttackDoneAt, r.AttackDoneRoom);
        r = default;
        Array.Copy(admirals, i + 1, admirals, i, count - i - 1);
        count--;
    }
}
