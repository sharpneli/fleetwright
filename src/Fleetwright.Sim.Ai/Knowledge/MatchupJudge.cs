using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;

namespace Fleetwright.Sim.Ai.Knowledge;

/// <summary>The AI's judgements of who can fight whom (docs/battle/command.md 5.1g, piece 3): the one place every layer
/// asks. A unit (the outermost group a ship moves with, or a ship alone) against the enemy its navy holds in sight round
/// it, made by the unit's head and told to the rest of the chain (<see cref="Call"/>); or any two sides a layer builds (the commander's units against an enemy group). By its
/// doctrine's range share both ways (the enemy's own isn't known), in the light at the unit (by night the defence's guns
/// open, and the lines fight, within sight). Not world state, but for the band each unit holds (kept while it's among
/// its best: Matchup.Judge's keepA), which the next moment's judgement leans to; nothing allocated once grown.</summary>
public sealed class MatchupJudge(GroupSystem groups, SeenContacts seen, Doctrine doctrine)
{
    public Matchups Matchups { get; } = new();

    readonly Dictionary<int, Judged> units = [], told = [];   // the heads' own, and as they last told them

    /// <summary>A judger's scratch: one per worker lane (docs/battle/workers.md W13).</summary>
    sealed class Lane
    {
        public readonly MatchupSide Own = new(), Theirs = new(), NearTheirs = new(), One = new();
        public readonly List<(int Ship, double AsternM, double AbeamM)> Line = new(32);
        public readonly List<(double D, int K, int Slot)> FallCands = new(32);
        public readonly List<int> Written = new(64);   // units whose call was made since the last Publish
    }

    Lane[] lanes = [new()];
    bool frozen;   // made ready for a dispatch: no unit's room made until Thaw

    Lane L => lanes[Workers.Lane];
    MatchupSide own => L.Own;
    MatchupSide theirs => L.Theirs;
    MatchupSide nearTheirs => L.NearTheirs;
    List<(int Ship, double AsternM, double AbeamM)> line => L.Line;
    List<(double D, int K, int Slot)> fallCands => L.FallCands;

    /// <summary>Before a dispatch of thinks on the workers (docs/battle/workers.md W13): a room for every unit, the
    /// matchups warmed and counted, a judger's scratch for each of <paramref name="lanes"/>; until <see cref="Thaw"/>
    /// judging only reads what's shared.</summary>
    public void Prepare(in AiContext ctx, int lanes)
    {
        if (ctx.Ships.Count != unitsShips || groups.Count != unitsGroups)
            MakeUnits(ctx);
        Lanes(lanes);
        Matchups.Prepare(ctx.World);
        frozen = true;
    }

    /// <summary>After the dispatch.</summary>
    public void Thaw()
    {
        frozen = false;
        Matchups.Thaw();
    }
    readonly Dictionary<(MatchupProfile, MatchupProfile, double), bool> pairs = [];
    readonly MatchupEntry[] oneA = new MatchupEntry[1], oneB = new MatchupEntry[1];

    int unitsShips = -1, unitsGroups = -1;

    /// <summary>A judgement's room for every ship (as a unit of her own) and every group at sea, made when the ships or the
    /// groups change (a spawn, a loss, a detachment: when allocating is allowed), never at a unit's first judgement in a
    /// step (docs/battle/night.md Q2 found one: a ship judging alone for the first time minutes after she left her line);
    /// and the attackers' memo's for every two classes or loadouts, by either side's doctrine (Q3 found that one: a
    /// flotilla making out an attacker's class for the first time a quarter of an hour into the fight).</summary>
    void MakeUnits(in AiContext ctx)
    {
        var store = ctx.Ships;
        for (int slot = 0; slot < store.Slots; slot++)
            if (store.IsAlive(slot))
                Room(Unit.Ship(store[slot].Entity).Id);
        for (int k = 0; k < groups.Count; k++)
            Room(Unit.Group(groups[k].GroupId).Id);
        foreach (var l in lanes)
            l.Written.Capacity = Math.Max(l.Written.Capacity, units.Count);
        var reg = ctx.World.Ships.Registry;
        int classes = reg.Count + reg.LoadoutCount;
        pairs.EnsureCapacity(2 * classes * classes);
        (unitsShips, unitsGroups) = (store.Count, groups.Count);
    }

    Judged Room(int key)
    {
        if (!units.TryGetValue(key, out var c))
        {
            if (frozen)
                throw new InvalidOperationException("a unit's judgement room made during a dispatch: Prepare makes them first");
            (units[key], told[key]) = (c = new Judged(), new Judged());
        }
        return c;
    }

    /// <summary>A unit's judgement this moment, the classes of its own that attack in it, and its head's call on it.</summary>
    sealed class Judged
    {
        public long Ms = long.MinValue, BandMs = long.MinValue, CallMs = long.MinValue;   // judged; its bands thought out; called
        public MatchupResult Result;
        public bool Any;
        public readonly MatchupProfile?[] Attackers = new MatchupProfile?[Matchup.MaxClasses];
        public int AttackerCount;
        public bool Away;          // turned away under doctrine's bar (back over it by FightRallyShare)
        public int FallBack;       // the guide ship of the own force it falls back on (0: none)
        public int Refuge, OnWay;  // that force's group, held (0: none), and the enemy seen on the way there when it was chosen
        public long RefugeMs;      // when it was chosen
        public long TurnedMs = long.MinValue;   // when it last turned away (its rearguard chosen then, balance.md BL5)

        public void CopyTo(Judged to)
        {
            (to.Ms, to.BandMs, to.CallMs, to.Result, to.Any, to.AttackerCount, to.Away, to.FallBack, to.TurnedMs) =
                (Ms, BandMs, CallMs, Result, Any, AttackerCount, Away, FallBack, TurnedMs);
            Array.Copy(Attackers, to.Attackers, AttackerCount);
        }
    }

    /// <summary>A unit's call (docs/battle/workers.md W11): its head's judgement of it against the enemy in sight round it
    /// (none: <see cref="Any"/> false), whether he turns it away under doctrine's bar, and the own force he falls back on
    /// (its guide ship, 0 none).</summary>
    public readonly record struct UnitCall(bool Any, MatchupResult Result, bool Away, int FallBack, long TurnedMs = 0);

    /// <summary>The unit's head makes its call (docs/battle/workers.md W11): the admiral of the outermost group a ship moves
    /// with, from its guide, or a ship's captain alone, once a think. Its judgement against the enemy in sight within
    /// <see cref="SimSettings.FightCompareM"/> of the guide (docs/battle/command.md 5.1g); away under doctrine's bar
    /// (1 / OutgunnedRatio), back once well over it (<see cref="SimSettings.FightRallyShare"/>); and away, the nearest own
    /// force a match for the enemy (<see cref="FallBackShip"/>). Away whether or not it can outrun the enemy (balance.md
    /// BL5, the user 2026-11-10: "outmatched runs"; a ship overhauled is her captain's). The rest of the chain hear it as he last told it (<see cref="Told"/>). Only a unit
    /// whose guide fights (<paramref name="fights"/>) is turned away; the rest have the judgement alone (an attack's, a
    /// scout's), the fall-back search being the cost.</summary>
    public UnitCall Call(in AiContext ctx, ShipState guide, bool fights = true)
    {
        var c = JudgedNear(ctx, guide);
        if (c.CallMs != ctx.NowMs)
        {
            double accept = Bars(guide.Entity, guide.Side).Accept, conf = c.Any ? c.Result.Confidence : double.PositiveInfinity;
            bool away = fights && (c.Away ? conf < accept / ctx.Settings.FightRallyShare : conf < accept);
            if (away && !c.Away)
                (c.TurnedMs, c.Refuge) = (ctx.NowMs, 0);   // turned away this think: its run's start (its rearguard's draw, the admiral's)
            int fallBack = away ? FallBackShip(ctx, guide, accept, c, turned: !c.Away) : 0;
            (c.Away, c.FallBack, c.CallMs) = (away, fallBack, ctx.NowMs);
            L.Written.Add(UnitKey(guide.Entity));
        }
        return new UnitCall(c.Any, c.Result, c.Away, c.FallBack, c.Away ? c.TurnedMs : 0);
    }

    /// <summary>The head has no call to make for his unit now (nobody fights or scouts in it): what he last told is taken
    /// back, so a later fight starts from none rather than an old one.</summary>
    public void Quiet(ShipState guide)
    {
        int key = UnitKey(guide.Entity);
        if (units.TryGetValue(key, out var c) && c.CallMs != long.MinValue)
        {
            (c.Any, c.Away, c.FallBack, c.CallMs, c.AttackerCount) = (false, false, 0, long.MinValue, 0);
            L.Written.Add(key);
        }
    }

    /// <summary>A ship's unit's call as its head last told it (<see cref="Call"/>, published at the end of his layer's
    /// think): what the rest of the chain act on.</summary>
    public UnitCall Told(in AiContext ctx, ShipState own)
    {
        var c = told.TryGetValue(UnitKey(own.Entity), out var t) ? t : null;
        return c == null || c.CallMs == long.MinValue ? default : new UnitCall(c.Any, c.Result, c.Away, c.FallBack);
    }

    /// <summary>The calls made since the last time told to the chain (after each layer's think).</summary>
    public void Publish()
    {
        foreach (var l in lanes)
        {
            foreach (int key in l.Written)
                units[key].CopyTo(told[key]);
            l.Written.Clear();
        }
    }

    int UnitKey(int entity) => groups.UnitOf(entity) is { } unit ? Unit.Group(unit.GroupId).Id : Unit.Ship(entity).Id;

    /// <summary>Falling back on the main body (docs/battle/command.md 5.1c): the guide ship of the own force the unit makes
    /// for, 0 if none. Chosen as he turns away (<see cref="ChooseRefuge"/>) and held: he thinks again after
    /// <see cref="SimSettings.FallBackThinkMs"/>, or at once when something's new, more of the enemy seen on the way there than
    /// when he chose it or the force gone (sunk, or joined to another).</summary>
    int FallBackShip(in AiContext ctx, ShipState guide, double accept, Judged c, bool turned)
    {
        if (!turned && ctx.NowMs - c.RefugeMs < ctx.Settings.FallBackThinkMs)
        {
            if (c.Refuge == 0)
                return 0;   // none would do: straight away till he thinks again
            if (RefugeSlot(ctx, c.Refuge) is int held and >= 0 && OnWay(ctx, guide, ctx.Ships[held].Position) <= c.OnWay)
                return ctx.Ships[held].Entity;
        }
        int slot = ChooseRefuge(ctx, guide, accept, c.Refuge, out c.Refuge);
        c.RefugeMs = ctx.NowMs;
        c.OnWay = slot < 0 ? 0 : OnWay(ctx, guide, ctx.Ships[slot].Position);
        return slot < 0 ? 0 : ctx.Ships[slot].Entity;
    }

    /// <summary>The slot of a top unit's guide ship; -1 if it's no top unit any more, or gone.</summary>
    int RefugeSlot(in AiContext ctx, int group) =>
        groups.Get(group) is { } g && g.Parent == 0 ? ctx.Ships.SlotOf(groups.GuideShip(g)) : -1;

    /// <summary>The nearest own force (another top unit of the guide's side) within <see cref="SimSettings.FallBackM"/> that's
    /// a match for the enemy in sight round the guide (its matchup against them at the bar or better), and that his own unit
    /// can make its way to: any enemy seen on the way judged against it at the same bar. The one held
    /// (<paramref name="held"/>) counts as <see cref="SimSettings.FallBackKeepShare"/> times nearer: changing his mind costs
    /// ground. Its guide's slot, -1 if none.</summary>
    int ChooseRefuge(in AiContext ctx, ShipState guide, double accept, int held, out int refuge)
    {
        var s = ctx.Settings;
        var mine = groups.UnitOf(guide.Entity);
        fallCands.Clear();
        for (int k = 0; k < groups.Count; k++)
        {
            var g = groups[k];
            if (g.Parent != 0 || g.GroupId == mine?.GroupId || ctx.Ships.SlotOf(groups.GuideShip(g)) is not (int gs and >= 0))
                continue;
            var head = ctx.Ships[gs];
            double d = Earth.Distance(guide.Position, head.Position);
            if (head.Side == guide.Side && d < s.FallBackM)
                fallCands.Add((g.GroupId == held ? d / s.FallBackKeepShare : d, k, gs));
        }
        fallCands.Sort();   // nearest first (ties by index): the first that will do is the one
        refuge = 0;
        if (fallCands.Count == 0)
            return -1;
        var near = EnemyNear(ctx, guide);   // the enemy round him, once
        foreach (var (_, k, slot) in fallCands)
        {
            if (GroupAgainst(ctx, groups[k], guide, near) < accept || Barred(ctx, guide, ctx.Ships[slot].Position, accept))
                continue;
            refuge = groups[k].GroupId;
            return slot;
        }
        return -1;
    }

    /// <summary>How many of the enemy a ship's side holds in sight on her way to a place: within
    /// <see cref="SimSettings.FightCompareM"/> of her, nearer than it and within <see cref="SimSettings.FallBackWayDeg"/> of
    /// the course there. Added to <paramref name="into"/> if given.</summary>
    int OnWay(in AiContext ctx, ShipState from, Vec3d to, MatchupSide? into = null)
    {
        if (ctx.World.Sightings.Of(from.Side) is not { } pic)
            return 0;
        int n = 0;
        double way = Earth.Bearing(from.Position, to), far = (to - from.Position).LengthSquared;
        foreach (int i in seen.Near(ctx.World, from.Side, from.Position, ctx.Settings.FightCompareM))
        {
            var p = seen.Position(from.Side, i);
            double off = Earth.Bearing(from.Position, p) - way;
            if ((p - from.Position).LengthSquared >= far || Math.Abs(off - 360 * Math.Round(off / 360)) > ctx.Settings.FallBackWayDeg)
                continue;
            n++;
            into?.AddContact(ctx.World, Matchups, from.Side, pic[i]);
        }
        return n;
    }

    /// <summary>Whether the enemy seen on a unit's way to a place would turn it away too.</summary>
    bool Barred(in AiContext ctx, ShipState guide, Vec3d to, double accept)
    {
        theirs.Clear();
        if (OnWay(ctx, guide, to, theirs) == 0)
            return false;
        own.Clear();
        AddUnit(ctx.World, guide.Entity, own);
        return own.Count > 0 && Judge(ctx, guide.Entity, guide.Side, guide.Position, own, theirs).Confidence < accept;
    }

    void Lanes(int n)
    {
        if (lanes.Length >= n)
            return;
        int had = lanes.Length;
        Array.Resize(ref lanes, n);
        for (int i = had; i < n; i++)
        {
            lanes[i] = new Lane();
            lanes[i].Written.Capacity = Math.Max(64, units.Count);
        }
    }


    /// <summary>Whether a ship's class is among her unit's attackers against the enemy in sight round her, by its call as
    /// told (<paramref name="mine"/>: as she, its head, just made it) (<see cref="Matchup.Attackers"/>,
    /// docs/battle/admirals-orders.md O7c): where her torpedoes do more than her guns. Not whether she has any left, nor
    /// whether the attack is worth making (the judgement's style).</summary>
    public bool Attacks(in AiContext ctx, ShipState own, bool mine = false)
    {
        var c = (mine ? units : told).TryGetValue(UnitKey(own.Entity), out var j) ? j : null;
        if (c == null || !c.Any || c.AttackerCount == 0 || ctx.Ships.SlotOf(own.Entity) is not (int slot and >= 0))
            return false;
        var p = Matchups.Profile(ctx.World, ctx.Ships.Combat.Loadout(slot));
        for (int i = 0; i < c.AttackerCount; i++)
            if (ReferenceEquals(c.Attackers[i], p))
                return true;
        return false;
    }

    Judged JudgedNear(in AiContext ctx, ShipState own)
    {
        int key = UnitKey(own.Entity);
        if (ctx.Ships.Count != unitsShips || groups.Count != unitsGroups)
            MakeUnits(ctx);
        var c = Room(key);   // (made by MakeUnits; a ship that came another way)
        if (c.Ms == ctx.NowMs)
            return c;
        Matchups.Warm(ctx.World);
        this.own.Clear();
        AddUnit(ctx.World, own.Entity, this.own);
        theirs.Clear();
        AddNear(ctx.World, own.Side, own.Position, ctx.Settings.FightCompareM, theirs);
        c.Ms = ctx.NowMs;
        // the band his unit holds (judged last moment), kept while still among its best; the bands are thought out again
        // only every MatchupBandThinkS (a captain doesn't re-weigh the range he fights at every second), the judgement at
        // them each moment
        double held = c.Any ? c.Result.BandA : 0;
        bool think = !c.Any || ctx.NowMs - c.BandMs >= (long)(ctx.Settings.MatchupBandThinkS * 1000);
        var (bandA, bandB) = think ? (0.0, 0.0) : (c.Result.BandA, c.Result.BandB);
        c.Any = theirs.Count > 0 && this.own.Count > 0;
        c.Result = c.Any ? Judge(ctx, own.Entity, own.Side, own.Position, this.own, theirs, NearestM(ctx.World, own), held, bandA, bandB) : default;
        if (think)
            c.BandMs = ctx.NowMs;
        c.AttackerCount = 0;
        var entries = this.own.Entries;
        for (int i = 0; i < entries.Length && c.Any; i++)
            if ((c.Result.Terms.AttackersA >> i & 1) != 0)
                c.Attackers[c.AttackerCount++] = entries[i].Profile;
        return c;
    }

    /// <summary>Whether a class, whole, is an attacker against another, whole, by a side's doctrine in daylight
    /// (<see cref="Matchup.Attackers"/>): for what's judged without the enemy in front of it, a unit's role and a contact
    /// taken for a torpedo threat. Made once a pair.</summary>
    public bool AttackerAgainst(in AiContext ctx, MatchupProfile a, MatchupProfile b, byte side) =>
        AttackerAgainst(ctx.World, a, b, side);

    /// <inheritdoc cref="AttackerAgainst(in AiContext, MatchupProfile, MatchupProfile, byte)"/>
    public bool AttackerAgainst(World world, MatchupProfile a, MatchupProfile b, byte side)
    {
        double share = doctrine.OfGroup(null, side, DoctrineField.RangeShare);
        lock (pairs)   // asked on the workers too (a captain's posture): made once, read after
        {
            if (pairs.TryGetValue((a, b, share), out bool yes))
                return yes;
            (oneA[0], oneB[0]) = (new MatchupEntry(a, 1), new MatchupEntry(b, 1));
            pairs[(a, b, share)] = yes = (Matchup.Attackers(oneA, oneB, world.Settings) & 1) != 0;
            return yes;
        }
    }

    /// <summary>How much of what a contact may be, as a navy (<paramref name="viewer"/>) holds her (the class she's taken
    /// for, else the classes her estimate weighs: <see cref="MatchupSide.AddContact"/>), is an attacker against a class
    /// (<paramref name="theyAttack"/>) or a class is one against (docs/battle/allocation.md AL7c), 0-1: a torpedo threat
    /// to a line or a ship, and the heavy ships a boat keeps clear of, by the matchup rather than her type.</summary>
    public double AttackerShare(World world, in Contact c, MatchupProfile own, byte viewer, bool theyAttack)
    {
        var one = L.One;
        one.Clear();
        one.AddContact(world, Matchups, viewer, c);
        double yes = 0, all = 0;
        foreach (ref readonly var e in one.Entries)
        {
            all += e.Count;
            if (theyAttack ? AttackerAgainst(world, e.Profile, own, viewer) : AttackerAgainst(world, own, e.Profile, viewer))
                yes += e.Count;
        }
        return all > 0 ? yes / all : 0;
    }

    /// <summary>The enemy a ship's side holds in sight within <see cref="SimSettings.FightCompareM"/> of her, as
    /// <see cref="GroupAgainst"/> takes them: built once for the many groups a captain's fall-back weighs. Valid until the
    /// next call.</summary>
    public MatchupSide EnemyNear(in AiContext ctx, ShipState of)
    {
        nearTheirs.Clear();
        AddNear(ctx.World, of.Side, of.Position, ctx.Settings.FightCompareM, nearTheirs);
        return nearTheirs;
    }


    /// <summary>A group's matchup against the enemy round a ship (<see cref="EnemyNear"/>: one falling back on it, is it a
    /// match for them?); infinite with none.</summary>
    public double GroupAgainst(in AiContext ctx, GroupSystem.Group g, ShipState of, MatchupSide theirs)
    {
        if (theirs.Count == 0)
            return double.PositiveInfinity;
        this.own.Clear();
        AddGroup(ctx.World, g, this.own);
        return this.own.Count == 0 ? 0 : Judge(ctx, of.Entity, of.Side, of.Position, this.own, theirs).Confidence;
    }

    /// <summary>The ships of a ship's unit (her outermost group's line, or herself), exactly.</summary>
    public void AddUnit(World world, int entity, MatchupSide into)
    {
        var store = world.Ships.Store;
        if (groups.UnitOf(entity) is not { } g)
        {
            if (store.SlotOf(entity) is int slot and >= 0)
                into.AddOwn(world, Matchups, slot);
            return;
        }
        AddGroup(world, g, into);
    }

    /// <summary>A group's ships (its line, down the tree), exactly.</summary>
    public void AddGroup(World world, GroupSystem.Group g, MatchupSide into)
    {
        var store = world.Ships.Store;
        groups.LineOffsets(g, line);
        foreach (var (ship, _, _) in line)
            if (store.SlotOf(ship) is int m and >= 0)
                into.AddOwn(world, Matchups, m);
    }

    /// <summary>Every ship of a group, down the tree, in its line or not (a force's destroyers alongside the cruisers
    /// leading them): what goes in when the group is sent in whole.</summary>
    public void AddMembers(World world, GroupSystem.Group g, MatchupSide into)
    {
        var store = world.Ships.Store;
        var members = g.Members;
        for (int i = 0; i < members.Count; i++)
            if (!g.IsForce)
            {
                if (store.SlotOf(members[i]) is int m and >= 0)
                    into.AddOwn(world, Matchups, m);
            }
            else if (groups.Get(members[i]) is { } sub)
                AddMembers(world, sub, into);
    }

    /// <summary>The contacts a side holds in sight within a radius of a point, as they're taken.</summary>
    public void AddNear(World world, byte side, Vec3d at, double radiusM, MatchupSide into)
    {
        var pic = world.Sightings.Of(side);
        if (pic == null)
            return;
        foreach (int i in seen.Near(world, side, at, radiusM))
            into.AddContact(world, Matchups, side, pic[i]);
    }

    /// <summary>A side's judgement of another: by the doctrine of the unit judging (a ship's, else its side's: entity 0),
    /// in the light where it is; the fight opening at a range given (where they are), else where the first guns reach.</summary>
    public MatchupResult Judge(in AiContext ctx, int entity, byte side, Vec3d at, MatchupSide a, MatchupSide b, double openM = 0, double keepA = 0,
        double bandA = 0, double bandB = 0)
    {
        Matchups.Warm(ctx.World);
        double share = entity != 0 ? doctrine.Of(entity, side, DoctrineField.RangeShare) : doctrine.OfGroup(null, side, DoctrineField.RangeShare);
        var weather = ctx.World.Weather.At(at, ctx.World.Time);
        var light = new MatchupLight(weather.VisibilityM, NightLight.At(at, ctx.World.Time, weather.Cloud, ctx.Settings).SkyCdM2);
        return Matchup.Judge(a.Entries, b.Entries, share, share, ctx.Settings, light, openM, keepA, bandA, bandB);
    }

    /// <summary>The range to the nearest enemy a ship's side holds in sight within <see cref="SimSettings.FightCompareM"/>
    /// of her, m (0: none).</summary>
    double NearestM(World world, ShipState of)
    {
        double least = double.MaxValue;
        foreach (int i in seen.Near(world, of.Side, of.Position, world.Settings.FightCompareM))
            least = Math.Min(least, (seen.Position(of.Side, i) - of.Position).Length);
        return least == double.MaxValue ? 0 : least;
    }

    /// <summary>Whether one side can get away from another: its slowest ship faster by
    /// <see cref="SimSettings.MatchupSpeedMarginKn"/> than the other's slowest that can chase (as the matchup takes a side's
    /// speed, <see cref="Matchup.Slowest"/>, less any seen stopped). True with nobody to chase, or nobody to get away.</summary>
    public static bool Outruns(MatchupSide mine, MatchupSide enemy, SimSettings s)
    {
        double chase = double.MaxValue;
        foreach (ref readonly var e in enemy.Entries)
            if (e.Count > 0 && e.SpeedKn > 0)
                chase = Math.Min(chase, e.SpeedKn);
        return mine.Count == 0 || chase == double.MaxValue || Matchup.Slowest(mine.Entries) > chase + s.MatchupSpeedMarginKn;
    }

    /// <summary>The bar a unit fights down to (1 / doctrine's outgunned ratio), and the one it seeks a fight at (its seek
    /// ratio): a ship's doctrine, else its side's (entity 0).</summary>
    public (double Accept, double Seek) Bars(int entity, byte side)
    {
        double ratio = entity != 0 ? doctrine.Of(entity, side, DoctrineField.OutgunnedRatio) : doctrine.OfGroup(null, side, DoctrineField.OutgunnedRatio);
        double seek = entity != 0 ? doctrine.Of(entity, side, DoctrineField.SeekRatio) : doctrine.OfGroup(null, side, DoctrineField.SeekRatio);
        return (1 / Math.Max(ratio, 1e-6), seek);
    }
}
