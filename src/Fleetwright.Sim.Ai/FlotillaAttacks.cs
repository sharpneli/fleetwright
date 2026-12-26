using Fleetwright.Sim.Ai.Admirals;
using Fleetwright.Sim.Ai.Captains;
using Fleetwright.Sim.Ai.Commanders;
using Fleetwright.Sim.Ai.Knowledge;
using Fleetwright.Sim.Ai.Tasks;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;

namespace Fleetwright.Sim.Ai;

/// <summary>When a commander sends a flotilla in to attack (docs/battle/command.md 5.1d and 5.1g; the chain of command,
/// docs/battle/admirals-orders.md O7b): the one rule the side's commander (for his top units) and every force's admiral
/// (for the flotillas of his force) share. A flotilla is sent in by day on an enemy line his own heavy units are engaging,
/// its attack worth making for the force (the heavy units engaging that enemy beside it: its matchup has them attacking,
/// at doctrine's bar; docs/battle/explosions.md EX7, PM); by night (doctrine's NightAttack) on any
/// heavy enemy in reach worth it; declining a stronger enemy, by night only; broken off, once, to cover the others
/// breaking off; retiring by day with the enemy's heavy ships pressing his own, once, for long shots at them
/// (<see cref="Pressing"/>); given up and going home, never. One whose attack was beaten off isn't sent in again. AI state:
/// hashed; nothing allocated once grown.</summary>
public sealed class FlotillaAttacks(MatchupJudge judge, HeldGroups held, Doctrine doctrine, Roles roles)
{
    readonly List<int> beatenOff = new(8), covered = new(8);   // units, sorted
    readonly MatchupSide one = new(), enemy = new();
    // by side; the first few made at once (a side's first ask may come mid-fight, where nothing should allocate)
    readonly List<Vec3d>[] heavy = Lists<Vec3d>();
    readonly List<Unit>[] heavyUnits = Lists<Unit>();
    readonly long[] heavyMs = new long[256];

    static List<T>[] Lists<T>()
    {
        var by = new List<T>[256];
        for (int i = 0; i < 4; i++)
            by[i] = new List<T>(16);
        return by;
    }

    internal TaskLayer Tasks { get; set; } = null!;

    /// <summary>The enemy groups a side holds now.</summary>
    public ReadOnlySpan<HeldGroup> Held(in AiContext ctx, byte side) => held.Of(ctx, side);

    /// <summary>Whether a flotilla may be sent in: a squadron, a force, or a boat alone, with torpedoes left; not on an
    /// attack already, nor beaten off in one before; screening, on its orders, through with its task, or
    /// (<paramref name="alsoFree"/>) what its commander counts free besides. Whether a force goes in whole is
    /// <see cref="Worth"/>'s, against the enemy.</summary>
    public bool Free(in AiContext ctx, Unit u, int slot, bool alsoFree = false)
    {
        var (kind, state, why) = Tasks.Of(u);
        if (why == TaskReason.BeatenOff)
            Add(beatenOff, u.Id);
        if (kind == TaskKind.Attack && state is TaskState.OnTask or TaskState.Engaged || beatenOff.BinarySearch(u.Id) >= 0)
            return false;
        if (!(kind is TaskKind.None or TaskKind.Screen || Tasks.Idle(u) || alsoFree))
            return false;
        return u.IsGroup && ctx.World.Groups.Get(u.GroupId) is { } g ? AdmiralLayer.AnyTorpedoes(ctx, g) : CaptainLayer.TorpedoesLeft(ctx, ctx.Ships[slot], slot);
    }

    /// <summary>What a flotilla free to go in (<see cref="Free"/>) is sent in for now, as its side's commander sees the
    /// battle (<see cref="CommanderPhase.None"/>: no commander, its own commander's judgement alone), or
    /// <see cref="CommanderWhy.None"/>. By day one of its side's heavy units (<see cref="Heavy"/>) must be engaging the
    /// enemy line, whichever commander sends it in.</summary>
    public CommanderWhy SendIn(in AiContext ctx, byte side, CommanderPhase phase, CommanderReason reason, Unit u, Vec3d at,
        ReadOnlySpan<HeldGroup> enemyGroups)
    {
        var engaging = Heavy(ctx, side);
        switch (phase)
        {
            case CommanderPhase.Home:
                return CommanderWhy.None;
            case CommanderPhase.Retiring when reason == CommanderReason.BrokenOff:
                return covered.BinarySearch(u.Id) < 0 && Worth(ctx, side, u, at, enemyGroups, engaging) ? CommanderWhy.Cover : CommanderWhy.None;
            case CommanderPhase.Retiring:
                return Night(ctx, side, at) && Worth(ctx, side, u, at, enemyGroups, null) ? CommanderWhy.Night : CommanderWhy.None;
            case CommanderPhase.Night:
                return Night(ctx, side, at) && Worth(ctx, side, u, at, enemyGroups, null) ? CommanderWhy.Night : CommanderWhy.None;
            case CommanderPhase.Battle:
                return Worth(ctx, side, u, at, enemyGroups, engaging) ? CommanderWhy.Battle : CommanderWhy.None;
            case CommanderPhase.None:
                // no commander: his own commander's judgement, by night as by day
                return Night(ctx, side, at) && Worth(ctx, side, u, at, enemyGroups, null) ? CommanderWhy.Night
                    : Worth(ctx, side, u, at, enemyGroups, engaging) ? CommanderWhy.Battle : CommanderWhy.None;
            default:
                return CommanderWhy.None;   // no battle yet: the flotillas keep with the heavy units
        }
    }

    /// <summary>Where a side's heavy units are (their guides), once a tick: its squadrons of the battle line at any level
    /// of the chain (worked out or set, <see cref="UnitRole.Heavy"/>), and its capital ships alone. Not a commander's own
    /// main body nor a force's: a flotilla led by a light cruiser waits for the battle line to engage, as one sent in by
    /// the side's commander does.</summary>
    public List<Vec3d> Heavy(in AiContext ctx, byte side)
    {
        var list = heavy[side] ??= new List<Vec3d>(16);
        var units = heavyUnits[side] ??= new List<Unit>(16);
        if (heavyMs[side] != 0 && ctx.NowMs - heavyMs[side] < ctx.Settings.AdmiralPeriodMs)
            return list;   // once a think's period (docs/battle/workers.md W14)
        heavyMs[side] = ctx.NowMs;
        list.Clear();
        units.Clear();
        var groups = ctx.World.Groups;
        var ships = ctx.Ships;
        for (int k = 0; k < groups.Count; k++)
        {
            var g = groups[k];
            if (!g.IsForce && ships.SlotOf(groups.GuideShip(g)) is int slot and >= 0 && ships[slot].Side == side &&
                roles.Of(Unit.Group(g.GroupId)) == UnitRole.Heavy)
            {
                list.Add(ships[slot].Position);
                units.Add(Unit.Group(g.GroupId));
            }
        }
        for (int slot = 0; slot < ships.Slots; slot++)
            if (ships.IsAlive(slot) && ships[slot].Side == side && groups.Of(ships[slot].Entity) == null &&
                roles.Of(Unit.Ship(ships[slot].Entity)) == UnitRole.Heavy)
            {
                list.Add(ships[slot].Position);
                units.Add(Unit.Ship(ships[slot].Entity));
            }
        return list;
    }

    /// <summary>The ship a flotilla is to turn away by long shots (docs/battle/torpedo-use.md TU7; the user, 2026-12-26: "to
    /// support retreat etc. But they should not be shot willy nilly"), or 0: only while its side retires by day, once a
    /// flotilla, and at a heavy ship (one its boats would attack rather than fight, made out to her type) that's after one
    /// of its side's heavy units: coming on at her, within the range the enemy would fight them at by the matchup and the
    /// torpedoes' own of her (sent on a pursuit still 14 km off they did nothing for the retreat; at 6 km they more than
    /// halved its battleships' losses). The nearest to the ships she's after.</summary>
    public int Pressing(in AiContext ctx, byte side, CommanderPhase phase, Unit u, int slot, ReadOnlySpan<HeldGroup> enemyGroups)
    {
        var own = ctx.Ships[slot];
        if (phase != CommanderPhase.Retiring || covered.BinarySearch(u.Id) >= 0 || AiNight.At(ctx, own.Position, ctx.World.Time) ||
            ctx.World.Sightings.Of(side) is not { } pic)
            return 0;
        var s = ctx.Settings;
        var mine = Heavy(ctx, side);
        var boat = judge.Matchups.Profile(ctx.World, own.Handling.Class);
        int target = 0;
        double nearest = double.PositiveInfinity;
        foreach (ref readonly var g in enemyGroups)
        {
            if (mine.Count == 0 || (g.Centre - own.Position).Length > s.CommanderAttackM)
                continue;
            one.Clear();
            for (int k = 0; k < mine.Count; k++)
                if (heavyUnits[side][k] is { IsGroup: true } hu && ctx.World.Groups.Get(hu.GroupId) is { } line)
                    judge.AddGroup(ctx.World, line, one);
                else if (ctx.Ships.SlotOf(heavyUnits[side][k].Entity) is int hs and >= 0)
                    one.AddOwn(ctx.World, judge.Matchups, hs);
            enemy.Clear();
            foreach (int i in held.Members(side, g))
                if (pic[i].Level >= ContactLevel.Type)
                    enemy.AddContact(ctx.World, judge.Matchups, side, pic[i]);
            if (one.Count == 0 || enemy.Count == 0)
                continue;
            double band = Math.Min(judge.Judge(ctx, 0, side, own.Position, one, enemy).BandB, CaptainLayer.LongSetting(own.Handling.Class).RangeM);
            foreach (int i in held.Members(side, g))
            {
                if (pic[i].Level < ContactLevel.Type || pic[i].Out || judge.AttackerShare(ctx.World, pic[i], boat, side, theyAttack: false) < 0.5)
                    continue;
                var (q, v, _) = pic.EstimateAt(i, ctx.NowMs, s);
                foreach (var p in mine)
                {
                    var d = p - q;
                    if (d.Length <= band && d.Length < nearest && Vec3d.Dot(v, d) > 0)
                        (target, nearest) = (pic[i].Entity, d.Length);
                }
            }
        }
        return target;
    }

    /// <summary>A flotilla sent in (its why from <see cref="SendIn"/>, or for long shots): one sent to cover the others' going
    /// isn't sent again.</summary>
    public void Sent(Unit u, CommanderWhy why)
    {
        if (why is CommanderWhy.Cover or CommanderWhy.LongShots)
            Add(covered, u.Id);
    }

    /// <summary>Whether it's night for torpedo craft where a flotilla is (<see cref="AiNight"/>) and doctrine sends them in
    /// by night.</summary>
    public bool Night(in AiContext ctx, byte side, Vec3d at) =>
        doctrine.OfGroup(null, side, DoctrineField.NightAttack) != 0 &&
        AiNight.At(ctx, at, ctx.World.Time);

    /// <summary>Whether a flotilla's attack is worth making (docs/battle/command.md 5.1g): an enemy group within
    /// <see cref="SimSettings.CommanderAttackM"/> of it that its matchup has it attacking, at doctrine's bar or better; and,
    /// unless <paramref name="engaging"/> is null (by night), a heavy unit of its side's engaging that group (within
    /// <see cref="SimSettings.FightCompareM"/> of it). By day it's judged for the force: the heavy units engaging the
    /// group fight beside it, the enemy's guns shared between them and the boats, so the attack is made where it does
    /// better for the whole than the gunfight alone, and its losses count against the force (docs/battle/explosions.md EX7:
    /// once the matchup expected the boats' real losses, about half on a day attack, the boats judged alone never went).</summary>
    public bool Worth(in AiContext ctx, byte side, Unit u, Vec3d at, ReadOnlySpan<HeldGroup> enemyGroups, List<Vec3d>? engaging)
    {
        double reach = ctx.Settings.CommanderAttackM, fight = ctx.Settings.FightCompareM, accept = judge.Bars(0, side).Accept;
        var pic = ctx.World.Sightings.Of(side)!;
        foreach (ref readonly var g in enemyGroups)
        {
            if ((g.Centre - at).Length > reach)
                continue;
            if (engaging != null)
            {
                bool near = false;
                foreach (var p in engaging)
                    near |= (p - g.Centre).Length <= fight;
                if (!near)
                    continue;
            }
            one.Clear();
            if (u.IsGroup && ctx.World.Groups.Get(u.GroupId) is { } own)
                judge.AddMembers(ctx.World, own, one);
            else if (ctx.Ships.SlotOf(u.Entity) is int slot and >= 0)
                one.AddOwn(ctx.World, judge.Matchups, slot);
            if (engaging != null && heavyUnits[side] is { } units)
                for (int k = 0; k < units.Count && k < engaging.Count; k++)
                {
                    if ((engaging[k] - g.Centre).Length > fight)
                        continue;
                    if (units[k].IsGroup && ctx.World.Groups.Get(units[k].GroupId) is { } line)
                        judge.AddGroup(ctx.World, line, one);
                    else if (!units[k].IsGroup && ctx.Ships.SlotOf(units[k].Entity) is int hs and >= 0)
                        one.AddOwn(ctx.World, judge.Matchups, hs);
                }
            // by day, the enemy he's made out to their type (a minute's wait at most): a ship not made out yet is any of the
            // enemy's at sea, troopships among them, and the Bosporus's boats went in at a first blip as if at a transport
            // (balance.md P11); by night a shape may be all he ever gets, and boats attack shapes
            enemy.Clear();
            foreach (int i in held.Members(side, g))
                if (engaging == null || pic[i].Level >= ContactLevel.Type)
                    enemy.AddContact(ctx.World, judge.Matchups, side, pic[i]);
            if (one.Count == 0 || enemy.Count == 0)
                continue;
            var r = judge.Judge(ctx, 0, side, at, one, enemy);
            if (engaging == null)
            {
                // by night, the boats alone: their attack, at doctrine's bar
                if ((r.Terms.Style & MatchupStyle.AttackByA) != 0 && r.Confidence >= accept)
                    return true;
                continue;
            }
            // by day, for the force: the attack beside the lines' fight at its range, the tonnes its torpedoes take at
            // doctrine's bar of what its boats lose (a battle line too strong for them beats them off for little)
            var t = Matchup.Engage(one.Entries, enemy.Entries, r.Terms.RangeM, MatchupStyle.AttackByA, ctx.Settings);
            if (t.AttackA > 0 && t.AttackExchange() >= accept)
                return true;
        }
        return false;
    }

    static void Add(List<int> set, int unit)
    {
        int i = set.BinarySearch(unit);
        if (i < 0)
            set.Insert(~i, unit);
    }

    public void Hash(ref StateHash h)
    {
        h.Add(beatenOff.Count);
        foreach (int u in beatenOff)
            h.Add(u);
        h.Add(covered.Count);
        foreach (int u in covered)
            h.Add(u);
    }
}
