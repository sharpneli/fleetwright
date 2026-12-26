using Fleetwright.Sim.Ai.Knowledge;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;
using Fleetwright.Sim.Ships;

namespace Fleetwright.Sim.Ai.Captains;

/// <summary>Which of the captains' paths fired a spread (tools: docs/battle/torpedo-use.md TU0).</summary>
public enum TorpedoWhy : byte
{
    None,
    /// <summary>Torpedoes at will, at a target of his own choosing.</summary>
    AtWill,
    /// <summary>At will, at the ship he's ordered to engage.</summary>
    Engaged,
    /// <summary>His own attack in Fight, taken up by his unit's matchup.</summary>
    OwnAttack,
    /// <summary>His attack in Fight, on an Attack order.</summary>
    OrderedAttack,
    /// <summary>His flotilla's signal (an attack together under its admiral).</summary>
    Signal,
}

/// <summary>The captains' guns and fighting (docs/battle/fighting.md 4.2c). A captain keeps his ship's fire order (at
/// will by default, hold fire, or engage a contact) and is the only one who puts its batteries on a target
/// (<see cref="GunnerySystem.Engage"/>, <see cref="GunnerySystem.Cease"/>), as he's the only one who orders its helm.
/// <list type="bullet">
/// <item><b>Fire at will:</b> every <see cref="SimSettings.FireThinkS"/>, and at once when something's new (docs/battle/captains-layout.md
/// CL6; between, each battery holds to its target), for every ship off rails that's in an encounter or has a battery
/// engaged, each battery picks from its navy's contacts in sight within its reach (<see cref="SimSettings.FireReachShare"/>
/// of the range table's): one it can fire on now first (she bears, within its guns' reach), then one it can train on,
/// then the nearest, by the range she'll be at
/// <see cref="SimSettings.FireLeadS"/> on (one closing before one running), worth his share of what's done to her with
/// other ships' batteries of the kind already on her (<see cref="OwnShare"/>: the fire spread) and, for a secondary, by
/// <see cref="SimSettings.FireSizeShare"/> for each step of her type's size (a boat before a battleship at much her
/// range, never one alongside). It keeps its target until it's unseen for <see cref="SimSettings.FireLostMs"/> or past
/// <see cref="SimSettings.FireKeepShare"/> of its reach, or another it can fire on where it can't, or is nearer so than
/// to be worth the shift (an unknown's size taken as the held one's at most, or each ship coming out of the haze would take
/// the fire off the one held): a shift starts the track and the ranging again, so over <see cref="SimSettings.FireHorizonS"/>
/// the new one's fire counts from when she'd be ranged (docs/battle/balance.md BL1ae).
/// A battery, main or secondary, takes none it'd hit with fewer than doctrine's <see cref="DoctrineField.HitFloor"/> of its
/// shells nor whose round would put her out with less than its <see cref="DoctrineField.RoundFloor"/> (the matchup's
/// estimates), and drops one at that much less range: no splashing at the edge of its reach, no shells on what they can't
/// hurt (docs/battle/balance.md BL1r, BL1s).
/// A ship seen done for (burning, silent and stopped: <see cref="Contact.DoneFor"/>) counts as further off the more done for
/// she looks, so any other in reach is taken first; with doctrine's <see cref="DoctrineField.Wrecks"/> ceasing, one
/// <see cref="SimSettings.DoneForCease"/> done for is no target at all (docs/battle/crew.md N5b).
/// With nothing to shoot at it ceases fire, so the ship can go back on rails.</item>
/// <item><b>Friend or foe</b> (docs/battle/night.md Q6): at will takes only a contact he'd open on (<see cref="Opens"/>):
/// one his navy knows for a foe, or an unknown as doctrine's <see cref="DoctrineField.Unknowns"/> says (fire on her; or
/// challenge her, <see cref="Challenge"/>, or hold, firing anyway when he's bold and no friend is about her); never one
/// taken for a friend. Torpedoes at will alike. A challenge made at him he answers with the enemy's reply by his navy's
/// <see cref="DoctrineField.AnswerChallenge"/> (<see cref="AnswerChallenges"/>).</item>
/// <item><b>Engage:</b> the chief batteries (<see cref="BatteryRow.Chief"/>: the main, or with none the heaviest guns) on
/// the contact while the navy holds it (then at will again); the others pick their own. <b>Hold fire:</b> every battery
/// ceases.</item>
/// <item><b>Who gave it:</b> the player's order to the ship, or an admiral's to his tree (its group kept with it). An
/// admiral's order he hands down again (a redistribution) only reaches the ships still holding his; a fresh one, from a
/// group just given a fire order, reaches all of them.</item>
/// <item><b>Fight:</b> a behaviour, as follow and station are: close to the band (where his unit's matchup is best, doctrine's
/// share of its chief guns' reach where that hardly matters), hold it with
/// them bearing, turn away when outgunned (<see cref="Behaviours.Fight"/>). With torpedoes left, one ordered to attack, in her
/// flotilla's attack, or whose torpedoes her unit's matchup has as her better weapon there (<see cref="MatchupJudge.Attacks"/>;
/// no ship is torpedo craft by her design) makes the attack: close to <see cref="SimSettings.TorpedoAttackShare"/> of its torpedoes' setting whatever
/// guns it faces, fire, turn away for <see cref="SimSettings.TorpedoTurnAwayMs"/>, and again (docs/battle/fighting.md
/// 4.6).</item>
/// <item><b>Torpedoes at will</b> (4.6), beside the guns, unless holding fire: at the engaged ship, else the biggest
/// contact in sight, when its run for the fast setting is within <see cref="SimSettings.TorpedoFireShare"/> of its range
/// and the launchers bear; <see cref="SimSettings.TorpedoSpread"/> a firing, then <see cref="SimSettings.TorpedoRefireMs"/>
/// before the next.</item>
/// </list>
/// All of it runs in every clock tier at the captain's think: each second on the fine tick, each minute coarse
/// (docs/battle/coarse.md J2). A coarse captain also combs between thinks: woken when a running torpedo first comes into
/// his lookouts' sight, worked out ahead along both tracks, and when his comb is done (<see cref="NextTrackSeen"/>,
/// <see cref="WatchTracks"/>, J3).</summary>
public sealed partial class CaptainLayer
{
    readonly List<int> watched = new(64);
    readonly LineOfFire lines = new();
    readonly TorpedoWatch torpedoWatch = new();
    bool underFireKnown;   // who's under fire is told as of this think (somebody was firing at the one before)
    int fighting;          // ships with a battery engaged after the last pass
    bool fightingFine;     // any of them on the fine tick

    /// <summary>A ship's fire order, its target (Engage) and the group it came from (0: the ship's own).</summary>
    public (FireOrder Order, int Target, int From) FireOf(int entity)
    {
        int i = Find(entity);
        return i >= 0 ? (captains[i].Fire, captains[i].FireTarget, captains[i].FireFrom) : (FireOrder.AtWill, 0, 0);
    }

    /// <summary>Whether he has anything to watch for the guns: an encounter open, or a battery engaged.</summary>
    bool Fighting => encounters.Count > 0 || fighting > 0;

    /// <summary>A fire order for his ship (a command): the player's always; an admiral's when it's fresh (X 1) or he holds
    /// that admiral's order already.</summary>
    void FireOrdered(in AiContext ctx, in Command c, OrderFrom by)
    {
        int e = c.Entity;
        bool superior = by.Source == OrderSource.Superior;
        int from = superior ? (int)c.Y : 0;
        ref var cap = ref Get(e);
        if (superior && c.X == 0 && cap.FireFrom != from)
            return;   // the player's order, or another admiral's, stands
        cap.Fire = (AiCommand)c.Code switch
        {
            AiCommand.HoldFire => FireOrder.Hold,
            AiCommand.Engage => FireOrder.Engage,
            _ => FireOrder.AtWill,
        };
        (cap.FireTarget, cap.FireFrom) = (cap.Fire == FireOrder.Engage ? (int)c.A : 0, from);
        cap.WeighedMs = 0;   // a new order: every target weighed afresh
        if (cap.Fire == FireOrder.Hold && ctx.Ships.SlotOf(e) is int slot and >= 0 && ctx.Ships.Combat.Engaged(slot) > 0)
            ctx.Issue(GunnerySystem.Cease(e));
    }

    /// <summary>A fighting ship's think for her guns (and a ship alone's doctrine taken up), every tier at its think: the fine
    /// tick's second, the coarse step's minute (docs/battle/coarse.md J2).</summary>
    void FireOne(in AiContext ctx, ref Captain cap, ShipState own, int slot)
    {
        if (cap.TorpedoHeld && !groups.InLine(own.Entity))
            cap.TorpedoHeld = false;   // out of her flotilla's line: her torpedoes her own again
        FallOut(ctx, ref cap, own, slot);
        OutOfRounds(ctx, ref cap, own);
        Comb(ctx, ref cap, own);   // coarse, also when a track comes into sight between thinks (WatchTracks)
        TurnFromLight(ctx, ref cap, own, slot);   // a light on her in the dark (docs/battle/night.md Q7)
        Darken(ctx, ref cap, own, slot);          // darkened: her guns hold till she's fired upon (Q9)
        PutOutLights(ctx, own, slot);             // her lights shown, put out once she fights (Q13)
        Flee(ctx, ref cap, own, slot);            // a ship with no main battery from an enemy warship (docs/battle/aims.md A4)
        TakeUpStanding(ctx, ref cap, own, slot);
        if (cap.SignalTarget != 0)
            FireOnSignal(ctx, ref cap, own.Entity, slot);   // his flotilla's signal standing
        Aim(ctx, ref cap, own, slot);
        AnswerChallenges(ctx, own);
        NightLights(ctx, ref cap, own, slot);   // star shell or searchlights on what the guns can't see (docs/battle/night.md Q4, Q5)
        Crew(ctx, own, slot, fighting: true);   // where her men stand (docs/battle/crew.md N3a)
    }

    /// <summary>The coarse tier's next wake for the torpedo watch before <paramref name="untilMs"/> (the captains' next
    /// think), ms, or long.MaxValue: the first moment a running torpedo comes into sight of a coarse ship that's fighting
    /// (in an encounter, or a battery engaged), or a comb of one of them is done (docs/battle/coarse.md J3).</summary>
    internal long NextTrackSeen(in AiContext ctx, long untilMs)
    {
        CoarseFighters(ctx);
        long next = torpedoWatch.NextSeen(ctx, watched, untilMs);
        foreach (int slot in watched)
            if (Find(ctx.Ships[slot].Entity) is int i and >= 0)
            {
                ref readonly var c = ref captains[i];
                if (c.HeldUntilMs > ctx.NowMs)
                    next = Math.Min(next, c.HeldUntilMs);
                if (Zigzagging(c, ctx.NowMs) && Rest(c).ZigNextMs > ctx.NowMs)
                    next = Math.Min(next, Rest(c).ZigNextMs);
            }
        return next;
    }

    /// <summary>The coarse watch's wake: each coarse fighting ship's lookouts, by the think's own test (<see cref="Comb"/>),
    /// and her zigzag's next leg where one ends (J4), from the course her last think evaded from.</summary>
    internal void WatchTracks(in AiContext ctx)
    {
        CoarseFighters(ctx);
        foreach (int slot in watched)
        {
            var own = ctx.Ships[slot];
            ref var cap = ref Get(own.Entity);
            Comb(ctx, ref cap, own);
            if (Zigzagging(cap, ctx.NowMs + 1) && Rest(cap).ZigNextMs <= ctx.NowMs)
            {
                if (cap.HeldUntilMs <= ctx.NowMs)
                    Give(ctx, own, Leg(ctx, own, Rest(cap).ZigBaseDeg), own.SpeedOrderKn);
                Rest(cap).ZigNextMs = LegEndMs(ctx, own);   // combing, the leg passes unsteered: never the same moment twice
            }
        }
    }

    long thinkMs;   // the captains' last think

    /// <summary>Whether a coarse captain's zigzag runs on between thinks: set by his last think, with a leg ending.</summary>
    bool Zigzagging(in Captain c, long nowMs) => Rest(c).ZigNextMs != 0 && Rest(c).ZigThinkMs == thinkMs && Rest(c).ZigNextMs >= nowMs - 1;

    void CoarseFighters(in AiContext ctx)
    {
        var store = ctx.Ships;
        watched.Clear();
        for (int k = 0; k < store.CoarseCount; k++)
        {
            int slot = store.CoarseSlot(k);
            if (encounters.Of(slot, store[slot].Entity) != 0 || store.Combat.Engaged(slot) > 0)
                watched.Add(slot);
        }
    }


    /// <summary>Darkened (doctrine's <see cref="DoctrineField.Darkened"/>, docs/battle/night.md Q9) in the dark: his guns
    /// hold until she or a ship of her squadron is fired upon (an enemy battery on her), then fight by his orders for
    /// <see cref="SimSettings.DarkenedFreeS"/> after the last time; never while the player keeps her beams on. A ship pressing a
    /// torpedo attack in the dark, or with her torpedoes on their way there (<see cref="Captain.TorpedoDueMs"/>), runs dark
    /// so whatever her doctrine (Q16; the user: "no captain would start firing when the torpedoes are still in the water
    /// as that just alerts the enemy"): her guns, her lamps and her challenge kept dark till she's found. Not one whose
    /// guns have fired within <see cref="SimSettings.DarkenedFreeS"/>: she has nothing left to hide.</summary>
    void Darken(in AiContext ctx, ref Captain cap, ShipState own, int slot)
    {
        bool dark = InDark(ctx, own, out _);
        bool sneaking = dark && Sneaking(ctx, cap, own, slot);
        if (cap.TorpedoDueMs != 0 && cap.TorpedoDueMs <= ctx.NowMs)
            cap.TorpedoDueMs = 0;   // they've had their time
        candDark = sneaking || doctrine.Of(own.Entity, own.Side, DoctrineField.Darkened) != 0 && dark;
        if (!candDark)
        {
            cap.Holding = false;
            return;
        }
        if (FiredUpon(ctx.Ships, own, slot))
            cap.FiredOnMs = ctx.NowMs;
        cap.Holding = !cap.BeamsHeld && (cap.FiredOnMs == 0 || ctx.NowMs - cap.FiredOnMs > ctx.Settings.DarkenedFreeS * 1000);
    }

    /// <summary>Whether he's creeping up unseen (docs/battle/night.md Q16): pressing a torpedo attack, or his torpedoes on
    /// their way, and his guns not heard from lately (a ship already firing has nothing left to hide).</summary>
    bool Sneaking(in AiContext ctx, in Captain cap, ShipState own, int slot)
    {
        if (!Pressing(cap) && !(cap.TorpedoDueMs > ctx.NowMs))
            return false;
        long fired = ctx.Ships.Combat.LastFired(slot);
        return fired == 0 || ctx.NowMs - fired > ctx.Settings.DarkenedFreeS * 1000;
    }

    /// <summary>Her lights shown (a ship lit at anchor, docs/battle/night.md Q13): put out, darkened, once she or her squadron
    /// is fired upon or her own guns open; until then the officer of the watch leaves them burning, as the Port Arthur
    /// roads did on the night of 8 February 1904.</summary>
    void PutOutLights(in AiContext ctx, ShipState own, int slot)
    {
        if (own.LightsShown && (FiredUpon(ctx.Ships, own, slot) || ctx.Ships.Combat.Engaged(slot) > 0))
            ctx.Issue(ShipSystem.ShowLights(own.Entity, false));
    }

    /// <summary>Whether an enemy battery is on her or a ship of her squadron, as of this think.</summary>
    bool FiredUpon(ShipStore store, ShipState own, int slot)
    {
        if (UnderFire(slot))
            return true;
        if (groups.Of(own.Entity) is { IsForce: false } g)
            foreach (int m in g.Members)
                if (store.SlotOf(m) is >= 0 and var ms && UnderFire(ms))
                    return true;
        return false;
    }

    /// <summary>A ship with no main battery and no torpedo tubes (a merchant: what she is, never her side or her scenario;
    /// docs/battle/aims.md A4) runs from an enemy warship: one held near (<see cref="SimSettings.FightCompareM"/>), a known foe whose type
    /// isn't a merchant (an unknown counts as one), and she flees by the cripple's way out (<see cref="Escape(in AiContext,
    /// ShipState, Vec3d)"/>: away from every enemy near, bent toward her home as they fall back) at her best speed,
    /// whatever her doctrine; her light guns fire at will as she goes. Not one in a line (her admiral takes the line
    /// away), nor while the player holds her or has her conn, nor gone home.</summary>
    void Flee(in AiContext ctx, ref Captain cap, ShipState own, int slot)
    {
        if (cap.FleeMs != 0 || cap.Whose == Whose.Player || cap.Order == CaptainOrder.Home || Conned(cap, own.Entity) || groups.InLine(own.Entity) ||
            !ShipTypes.IsMerchant(own.Handling.Class) || own.Handling.Class.Launchers.Length > 0 || NearestWarship(ctx, own, out _) == 0)
            return;
        (cap.FleeMs, Rest(cap).FleeBackDeg, Rest(cap).FleeBackKn) = (ctx.NowMs, own.CourseOrderDeg, own.SpeedOrderKn);
        Recount(ref cap);
        FleeThink(ctx, ref cap, own);
    }

    /// <summary>Fleeing, each think: away while an enemy warship's near, given again as the way out turns; once none has
    /// been for <see cref="SimSettings.TaskResumeS"/>, back on her route if it has waypoints left, else the course and
    /// speed she had (a task she had goes on: it waited, as for a fight).</summary>
    void FleeThink(in AiContext ctx, ref Captain cap, ShipState own)
    {
        if (NearestWarship(ctx, own, out var at) != 0)
        {
            cap.FleeMs = ctx.NowMs;
            Give(ctx, own, Escape(ctx, own, at), Behaviours.Flank(own.Handling));
            return;
        }
        if (ctx.NowMs - cap.FleeMs < (long)(ctx.Settings.TaskResumeS * 1000))
            return;   // steaming on away a while yet
        cap.FleeMs = 0;
        Recount(ref cap);
        if (own.RouteCount > own.RouteNext || own.RouteLoop && own.RouteCount > 0)
            ctx.Helm.ResumeRoute(own.Entity);
        else
            Give(ctx, own, Rest(cap).FleeBackDeg, Rest(cap).FleeBackKn);
    }

    /// <summary>The nearest enemy warship her navy holds near her (<see cref="SimSettings.FightCompareM"/>), a known foe
    /// not made out to carry no guns (0 for none), and where.</summary>
    int NearestWarship(in AiContext ctx, ShipState own, out Vec3d at)
    {
        at = default;
        var pic = ctx.World.Sightings.Of(own.Side);
        if (pic == null)
            return 0;
        int best = 0;
        double bestD = double.MaxValue;
        foreach (int i in seen.Near(ctx.World, own.Side, own.Position, ctx.Settings.FightCompareM))
        {
            if (pic[i].Level >= ContactLevel.Type && !pic[i].Armed || pic[i].Out)
                continue;
            var q = seen.Position(own.Side, i);
            if (!Opens(ctx, own, pic[i], q))
                continue;
            double d = (q - own.Position).LengthSquared;
            if (d < bestD)
                (best, bestD, at) = (pic[i].Entity, d, q);
        }
        return best;
    }

    /// <summary>A ship alone whose doctrine is to fight (docs/battle/command.md "Doctrine": Engage) takes up Fight when
    /// it first meets an enemy in sight in an encounter; it's armed again once it's out of encounters. Not while the
    /// player holds her (<see cref="Whose.Player"/>): the player's order is what she does.</summary>
    void TakeUpStanding(in AiContext ctx, ref Captain cap, ShipState own, int slot)
    {
        if (cap.Whose == Whose.Player || cap.Order == CaptainOrder.Home || cap.FleeMs != 0 || Tasks?.Avoids(Unit.Ship(own.Entity)) == true ||
            (Engage)doctrine.Of(own.Entity, own.Side, DoctrineField.Engage) != Engage.Fight)
            return;
        if (Book?.Reaching(own.Side, own.Entity) == true && HoldsReach(own.Entity, own.Side))
            return;   // one of her side's held reach's ships: she makes for its zone, firing as she goes; her escorts fight (balance.md BL5)
        if (encounters.Of(slot, own.Entity) == 0)
        {
            cap.Met = false;
            return;
        }
        if (cap.Met || groups.InLine(own.Entity) || seen.Near(ctx.World, own.Side, own.Position, ctx.Settings.FightCompareM).Length == 0)
            return;
        cap.Met = true;
        (cap.Order, cap.Target, cap.DistanceM, cap.AbeamM, cap.FightSide, cap.FightEnemy, cap.FightAway) = (CaptainOrder.Fight, 0, 0, 0, 0, 0, false);
        Recount(ref cap);
    }

    // by target slot, the batteries on her (chief, and the rest), as the world has them at the tick
    int[] onChief = [], onOther = [];

    /// <summary>Why a battery left its target or ceased (docs/battle/fire-control.md "Shell consumption"), for tools.</summary>
    public enum ShiftWhy : byte
    {
        /// <summary>His fire order: hold fire, an engage order given or ended.</summary>
        Order,
        /// <summary>She's gone from his navy's picture, seen going down, unseen past <see cref="SimSettings.FireLostMs"/>, or no
        /// longer one he'd open on.</summary>
        Lost,
        /// <summary>A friend in his line of fire.</summary>
        Foul,
        /// <summary>Seen done for, his side ceasing on wrecks.</summary>
        Wreck,
        /// <summary>Past his keeping reach, or under doctrine's floors there.</summary>
        Reach,
        /// <summary>Another he can fire on where he can't on her.</summary>
        Bears,
        /// <summary>Another better by her range to come, her size, the fire on her, worth the ranging.</summary>
        Better,
    }

    /// <summary>The chief batteries' shifts and ceases by <see cref="ShiftWhy"/>, and the other batteries', since the layer
    /// was made (tools: <c>scenario --play --ammo</c>).</summary>
    public readonly long[] ChiefShifts = new long[7], OtherShifts = new long[7];
    ShiftWhy pickWhy;

    /// <summary>His ship's batteries on what his fire order wants.</summary>
    void Aim(in AiContext ctx, ref Captain cap, ShipState own, int slot)
    {
        var cls = own.Handling.Class;
        var pic = ctx.World.Sightings.Of(own.Side);
        if (cap.Fire == FireOrder.Engage && (pic == null || pic.IndexOf(cap.FireTarget) < 0 || pic.Out(cap.FireTarget)))
            (cap.Fire, cap.FireTarget) = (FireOrder.AtWill, 0);   // gone from the picture, or seen going down: at will again
        var reach = Reaches(ctx, ctx.Ships.Combat.Loadout(slot));
        candCount = -1;   // found when a battery first needs them
        candFinish = FinishOf(doctrine, own);
        candWanted = Book?.Wants(own.Side) == true;
        if (ownTargets.Length < cls.Batteries.Length)
            ownTargets = new int[Math.Max(cls.Batteries.Length, ownTargets.Length * 2)];
        if (heldTargets.Length < ownTargets.Length)
            heldTargets = new int[ownTargets.Length];
        for (int b = 0; b < cls.Batteries.Length; b++)
            heldTargets[b] = ownTargets[b] = ctx.Ships.Combat.Target(slot, b);
        // every target weighed again now and then; between, each battery holds to its own unless something's new (CL6)
        int inView = 0;
        if (pic != null)
            foreach (int i in seen.Aimable(ctx.World, own.Side, own.Position, reach[^1]))
                inView += 1 + (int)pic[i].Level + (pic[i].Foe ? 1 : 0);
        bool weigh = inView > cap.WeighedSeen || ctx.NowMs - cap.WeighedMs >= ctx.Settings.FireThinkS * 1000;
        cap.WeighedSeen = inView;
        double fireM = NearestFireM(ctx.Ships, slot, out int under);
        bool opened = under != 0 && under != cap.WeighedUnder;
        // a battery that found nobody worth firing on looks again after a while, or when something's new; nobody in view, nobody to find
        bool look = inView > 0 && (weigh || opened || ctx.NowMs - cap.LookedMs >= ctx.Settings.FireLookS * 1000);
        for (int b = 0; b < cls.Batteries.Length; b++)
        {
            int current = ownTargets[b];
            // darkened and holding (docs/battle/night.md Q9): only the player's own Engage fires
            int want = cap.Fire switch
            {
                FireOrder.Hold => 0,
                FireOrder.Engage when cls.Batteries[b].Chief => cap.Holding && cap.FireFrom != 0 ? 0 : cap.FireTarget,
                _ => cap.Holding || current == 0 && !look ? 0 : Pick(ctx, pic, own, slot, cls, b, reach[b], reach[^1], current, weigh ? 0 : opened ? fireM : double.PositiveInfinity),
            };
            Shells(ctx, ref cap, own, slot, b, want, pic);
            if (want == current)
                continue;
            if (current != 0)
                Interlocked.Increment(ref (cls.Batteries[b].Chief ? ChiefShifts : OtherShifts)[(int)(cap.Fire == FireOrder.AtWill && !cap.Holding ? pickWhy : ShiftWhy.Order)]);
            ctx.Issue(want == 0 ? GunnerySystem.Cease(own.Entity, b) : GunnerySystem.Engage(own.Entity, b, want));
            ownTargets[b] = want;   // a line's next ships see it once it's given: they think on later ticks (W12)
        }
        if (weigh)
            cap.WeighedMs = ctx.NowMs;
        if (look)
            cap.LookedMs = ctx.NowMs;
        if (weigh || opened)
            cap.WeighedUnder = under;
        Torpedoes(ctx, ref cap, own, slot, pic);
        if (pic != null)
            Challenge(ctx, cap, own, pic, reach[^1]);
    }

    /// <summary>His challenge (docs/battle/night.md Q6): with doctrine's Unknowns at Challenge, at the nearest ship in his
    /// widest reach he won't fire on for not knowing her, once she's within doctrine's <see cref="DoctrineField.ChallengeM"/>
    /// (Q7: farther off he keeps dark), when he has none open and no ship of his navy's is asking her already. Never while
    /// holding his fire, nor darkened in the dark (Q9: no lamp).</summary>
    void Challenge(in AiContext ctx, in Captain cap, ShipState own, Picture pic, double widest)
    {
        if (cap.Fire == FireOrder.Hold || candDark || UnknownsOf(own) != Unknowns.Challenge || ctx.World.Challenges.ChallengeOf(own.Entity).Target != 0)
            return;
        // the nearest in sight he can't tell for a foe or a friend; a known foe costs a glance (CL6)
        int unknown = 0;
        double nearest = double.MaxValue;
        foreach (int i in seen.Aimable(ctx.World, own.Side, own.Position, widest))
        {
            if (pic[i].Foe || !pic[i].InSight)
                continue;
            var q = seen.Position(own.Side, i);
            double d = (q - own.Position).LengthSquared;
            if (d < nearest && !pic[i].TakenForFriend(ctx.NowMs, ctx.Settings) && !Opens(ctx, own, pic[i], q))
                (unknown, nearest) = (pic[i].Entity, d);
        }
        if (unknown != 0 && Math.Sqrt(nearest) <= doctrine.Of(own.Entity, own.Side, DoctrineField.ChallengeM) &&
            !ctx.World.Challenges.Asking(own.Side, unknown))
            ctx.Issue(ChallengeSystem.Challenge(own.Entity, unknown));
    }

    /// <summary>His answers to the challenges made at him (docs/battle/night.md Q6), each once his navy has seen its
    /// challenger since it began: he gives the enemy's reply with his navy's <see cref="DoctrineField.AnswerChallenge"/>
    /// share (drawn once a challenge, from the world's seed), so the challenger takes him for a friend.</summary>
    void AnswerChallenges(in AiContext ctx, ShipState own)
    {
        var challenges = ctx.World.Challenges;
        if (!challenges.At(own.Entity, 0, out _, out _, out _))
            return;
        double share = doctrine.Of(own.Entity, own.Side, DoctrineField.AnswerChallenge);
        var pic = ctx.World.Sightings.Of(own.Side);
        if (share <= 0 || pic == null)
            return;
        for (int k = 0; challenges.At(own.Entity, k, out int by, out long start, out bool answered); k++)
        {
            if (answered || pic.IndexOf(by) is not (>= 0 and var ci) || pic[ci].SeenMs < start)
                continue;
            var r = ctx.World.Stream("challenge answer").Derive((ulong)(uint)own.Entity << 32 ^ (ulong)start);
            if (r.NextDouble() < share)
                ctx.Issue(ChallengeSystem.Answer(own.Entity, by));
        }
    }

    /// <summary>Whether he'd open on a contact where his navy has her (docs/battle/night.md Q6): one known for a foe; never
    /// one taken for a friend; an unknown when doctrine's Unknowns is Fire, or when he's bold (his aggression a over 0)
    /// and no friend of his but his own unit is within <see cref="SimSettings.UnknownFriendM"/> × (1 − a) of her. By the
    /// ship's own doctrine, asked here: a withdrawing unit's way out asks from outside a captain's think
    /// (<see cref="Escape(in AiContext, ShipState, Vec3d)"/>), where his scratch is the last ship's on the thread.</summary>
    bool Opens(in AiContext ctx, ShipState own, in Contact c, Vec3d at)
    {
        if (c.Foe)
            return true;
        if (c.TakenForFriend(ctx.NowMs, ctx.Settings))
            return false;
        if (UnknownsOf(own) == Unknowns.Fire)
            return true;
        double bold = doctrine.Of(own.Entity, own.Side, DoctrineField.Aggression);
        return bold > 0 && !lines.FriendNear(ctx, groups, own, at, Math.Min(ctx.Settings.UnknownFriendM * (1 - bold), ctx.Settings.LineOfFireCellM));
    }

    Unknowns UnknownsOf(ShipState own) => (Unknowns)doctrine.Of(own.Entity, own.Side, DoctrineField.Unknowns);


    /// <summary>His battery's shell for its target (docs/battle/shell-choice.md A3), by doctrine's Shells: each kind it
    /// has rounds of judged by what a round does to her as his navy has her made out (<see cref="Matchup.PerRound"/>
    /// over the classes she may be, <see cref="MatchupSide.AddContact"/>), at the range; the load ordered changes to the
    /// best only past <see cref="SimSettings.ShellSwitchGain"/> of the one loaded, as each change costs the round in the
    /// gun. Judged again when the target, what's made out of her or the range's step changes, or the kind ordered runs
    /// out.</summary>
    void Shells(in AiContext ctx, ref Captain cap, ShipState own, int slot, int b, int target, Picture? pic)
    {
        var combat = ctx.Ships.Combat;
        var cls = own.Handling.Class;
        var js = Rest(cap).Shells ??= new ShellJudged[cls.Batteries.Length];
        // what's left in the magazines and doctrine looked at every ShellCheckMs (a round's count changes only as she
        // fires); the target as it changes
        long now = ctx.World.Time.Ms;
        bool check = now >= js[b].CheckMs;
        if (check)
            js[b].CheckMs = now + ShellCheckMs;
        // the player's kind for the main guns holds while they have rounds of it (A5); spent, the choice is his again
        if (cap.ShellHeld > 0 && cls.Batteries[b].Chief)
        {
            if (!check)
                return;
            var held = (ShellKind)(cap.ShellHeld - 1);
            if (Has(combat, slot, cls, b, held))
            {
                if (combat.Ordered(slot, b) != held)
                    ctx.Issue(GunnerySystem.Load(own.Entity, b, held));
                return;
            }
            (cap.ShellSpent, cap.ShellHeld) = (cap.ShellHeld, 0);
            Array.Clear(js);
            js[b].CheckMs = now + ShellCheckMs;
        }
        if (target == 0 || pic == null || pic.IndexOf(target) is not (int ci and >= 0))
            return;
        ref readonly var c = ref pic[ci];
        int step = (int)(Earth.Distance(own.Position, c.Position) / ShellJudgeStepM);
        ref var j = ref js[b];
        bool same = j.Target == target && j.TakenFor == c.TakenFor && j.Step == step && j.Level == c.Level && j.SizeT == c.SizeT;
        if (same && !check)
            return;
        if ((ShellUse)doctrine.Of(own.Entity, own.Side, DoctrineField.Shells) != ShellUse.ByTarget)
        {
            // by the magazine order: nothing ordered (the player's kind, handed back, goes too)
            if (combat.Ordered(slot, b) != null && cap.ShellHeld == 0)
                ctx.Issue(GunnerySystem.Load(own.Entity, b, null));
            return;
        }
        var ordered = combat.Ordered(slot, b);
        bool spent = ordered is { } o && !Has(combat, slot, cls, b, o);
        if (same && !spent)
            return;
        (j.Target, j.TakenFor, j.Step, j.Level, j.SizeT) = (target, c.TakenFor, step, c.Level, c.SizeT);
        var lo = combat.Loadout(slot);
        MatchupGun? gun = null;
        foreach (var g in Judge.Matchups.Profile(ctx.World, lo).Guns)
            if (g.Battery == b)
                gun = g;
        if (gun == null || gun.Kinds.Length < 2)
            return;
        shellTarget.Clear();
        shellTarget.AddContact(ctx.World, Judge.Matchups, own.Side, c);
        if (shellTarget.Count == 0)
            return;
        double range = Earth.Distance(own.Position, c.Position);
        var loaded = ordered is { } k0 && !spent ? k0 : Lead(combat, slot, lo, b);
        double at = 0, best = 0;
        ShellKind? pick = null;
        foreach (var k in gun.Kinds)
        {
            if (!Has(combat, slot, cls, b, k.Shell.Kind))
                continue;
            double v = 0;
            foreach (ref readonly var e in shellTarget.Entries)
                v += e.Count * Matchup.PerRound(k, e, range, ctx.World.Settings);
            if (k.Shell.Kind == loaded)
                at = v;
            if (v > best)
                (best, pick) = (v, k.Shell.Kind);
        }
        // a kind ordered and spent is replaced by the best, even the one its guns fall back on
        if (pick is { } p && (spent || p != loaded && best > ctx.World.Settings.ShellSwitchGain * at))
            ctx.Issue(GunnerySystem.Load(own.Entity, b, p));
    }

    /// <summary>How often a captain looks at his batteries' rounds and doctrine for their shells, ms; and the range
    /// step he judges a target's shell again at, m (the kinds' worth moves slowly with range).</summary>
    const long ShellCheckMs = 10_000;
    const double ShellJudgeStepM = 1000;

    /// <summary>Whether any of a battery's mounts has rounds of a kind.</summary>
    static bool Has(CombatStore combat, int slot, ShipClass cls, int b, ShellKind kind)
    {
        foreach (int m in cls.Links(cls.Batteries[b].Mounts))
            if (combat.LoadOf(slot, m, kind) >= 0)
                return true;
        return false;
    }

    /// <summary>The kind a battery fires by the magazine order: its first load it has rounds of.</summary>
    static ShellKind? Lead(CombatStore combat, int slot, Loadout lo, int b)
    {
        foreach (var l in lo.Loads(b))
            if (Has(combat, slot, lo.Class, b, lo.ShellTypes[l.ShellType].Kind))
                return lo.ShellTypes[l.ShellType].Kind;
        return null;
    }

    // who fires on whom, off rails: the ships with a battery engaged, and by target's slot the shooters on her (a battery each)
    // and how many of them chief batteries; made again only when a target, a ship or a tier changes
    int[] firing = [], shooters = [], shooterStart = [];
    int firingCount;
    (int Targets, int Roster, int Tier) firedAs = (-1, -1, -1);

    /// <summary>Who fires on whom (docs/battle/captains-layout.md CL3), brought up to date.</summary>
    void IndexFire(ShipStore store)
    {
        var now = (store.Combat.TargetsVersion, store.RosterVersion, store.TierVersion);
        if (now == firedAs)
            return;
        if (now.RosterVersion != firedAs.Roster)
        {
            // room for every battery there is, made when a ship comes, not in a fight
            int batteries = 0, n = store.Slots;
            for (int slot = 0; slot < n; slot++)
                if (store.IsAlive(slot))
                    batteries += store[slot].Handling.Class.Batteries.Length;
            if (shooters.Length < batteries)
                shooters = new int[Math.Max(batteries, shooters.Length * 2)];
            if (firing.Length < n)
                (firing, onChief, onOther, shooterStart) = (new int[2 * n], new int[2 * n], new int[2 * n], new int[2 * n + 1]);
        }
        firedAs = now;
        Array.Clear(onChief);
        Array.Clear(onOther);
        Array.Clear(shooterStart);
        firingCount = 0;
        for (int k = 0; k < store.OffRailsCount; k++)
            if (store.OffRailsSlot(k) is var slot && store.Combat.Engaged(slot) > 0)
                firing[firingCount++] = slot;
        for (int pass = 0; pass < 2; pass++)
        {
            for (int k = 0; k < firingCount; k++)
            {
                int slot = firing[k];
                var batteries = store[slot].Handling.Class.Batteries;
                for (int b = 0; b < batteries.Length; b++)
                    if (store.Combat.Target(slot, b) is int t and > 0 && store.SlotOf(t) is int ts and >= 0)
                    {
                        if (pass == 1)
                            shooters[--shooterStart[ts + 1]] = slot;
                        else
                        {
                            (batteries[b].Chief ? onChief : onOther)[ts]++;
                            shooterStart[ts + 1]++;
                        }
                    }
            }
            if (pass == 0)
                for (int i = 1; i < shooterStart.Length; i++)
                    shooterStart[i] += shooterStart[i - 1];   // each slot's end, filled backwards to its start
        }
        // slot i's shooters now run from shooterStart[i + 1] up to where slot i + 1's start, or the end
    }

    /// <summary>The batteries on a ship, by their ships' slots.</summary>
    ReadOnlySpan<int> ShootersOn(int slot)
    {
        if (slot + 1 >= shooterStart.Length)
            return [];
        int n = onChief[slot] + onOther[slot];
        return shooters.AsSpan(shooterStart[slot + 1], n);
    }

    /// <summary>Whether an enemy battery is on a ship, as of this think.</summary>
    bool UnderFire(int slot) => underFireKnown && slot < onChief.Length && onChief[slot] + onOther[slot] > 0;

    /// <summary>How near the nearest battery on her is, m (0: none), as of this think.</summary>
    double NearestFireM(ShipStore store, int slot) => NearestFireM(store, slot, out _);

    /// <summary>The same, and whose (an entity, 0: none).</summary>
    double NearestFireM(ShipStore store, int slot, out int whose)
    {
        whose = 0;
        if (!UnderFire(slot))
            return 0;
        double least = double.MaxValue;
        int last = -1;
        var at = store[slot].Position;
        foreach (int s in ShootersOn(slot))
            if (s != last)
            {
                double m = Earth.Distance(store[last = s].Position, at);
                if (m < least)
                    (least, whose) = (m, store[s].Entity);
            }
        return least;
    }

    /// <summary>How many other ships' batteries of a battery's kind are on a target (her slot).</summary>
    int Crowd(ShipClass cls, int b, int target, int targetSlot)
    {
        bool chief = cls.Batteries[b].Chief;
        var on = chief ? onChief : onOther;
        if (targetSlot < 0 || targetSlot >= on.Length)
            return 0;
        int n = on[targetSlot];
        for (int k = 0; k < cls.Batteries.Length; k++)
            if (heldTargets[k] == target && cls.Batteries[k].Chief == chief)
                n--;   // his own aren't another ship's splashes
        return Math.Max(n, 0);
    }

    /// <summary>His torpedoes at will: at the engaged ship if it's within the fast setting's reach, else the biggest
    /// contact he can aim at within it (in sight, or her lights seen lately: <see cref="Picture.Aimable"/>), the nearest
    /// first, when his launchers bear on it.</summary>
    void Torpedoes(in AiContext ctx, ref Captain cap, ShipState own, int slot, Picture? pic)
    {
        var s = ctx.Settings;
        var cls = own.Handling.Class;
        long now = ctx.NowMs;
        if (pic == null || cls.Launchers.Length == 0 || cap.Fire == FireOrder.Hold || cap.TorpedoHeld || cap.TorpedoMs != 0 && now - cap.TorpedoMs < s.TorpedoRefireMs)
            return;
        bool onOrder = (TorpedoUse)doctrine.Of(own.Entity, own.Side, DoctrineField.Torpedoes) == TorpedoUse.OnOrder;
        if (onOrder && cap.Fire != FireOrder.Engage)
            return;   // only at a ship he's ordered to engage
        bool far = LongShots(cap);
        var (reach, speed) = far ? LongSetting(cls) : AttackSetting(ctx, cls, own.Position);
        reach *= s.TorpedoFireShare;
        int target = 0;
        // long shots (TU7): at the ship he was told, or the one he fights, whatever the forecast; no other meanwhile
        if (far)
        {
            int at = new Unit(cap.Target).ShipOf(groups) is int told and not 0 ? told : cap.FightEnemy;
            if (pic.IndexOf(at) is not (int fi and >= 0) || !pic.Aimable(fi, now, s) || !(Run(ctx, pic, own, fi, speed) <= reach))
                return;
            target = at;
        }
        // at will, a torpedo goes only where it's worth what it would take kept for the heaviest enemy held (TU1); in an
        // attack, or on doctrine's "on order" at the ship he's told to engage, where he's sent
        double keep = cap.Attacking || onOrder ? -1 : double.NaN;   // worked out when first asked
        // in sight, or seen by her lights lately: the record's boats fired on searchlights and flashes (docs/battle/night.md Q14)
        if (target == 0 && cap.Fire == FireOrder.Engage && pic.IndexOf(cap.FireTarget) is int ei and >= 0 && pic.Aimable(ei, now, s) && Run(ctx, pic, own, ei, speed) is var er &&
            er <= reach && WorthKeeping(ctx, own, pic, ei, ref keep))
            target = cap.FireTarget;
        if (target == 0 && !onOrder)
        {
            double bestBy = double.MaxValue;
            foreach (int i in seen.Aimable(ctx.World, own.Side, own.Position, reach))
            {
                if (!Opens(ctx, own, pic[i], seen.Position(own.Side, i)))
                    continue;   // not known for a foe (docs/battle/night.md Q6)
                double run = Run(ctx, pic, own, i, speed), by = run * TorpedoSized(s, Size(ctx, own, pic[i]));
                if (run <= reach && by < bestBy && WorthKeeping(ctx, own, pic, i, ref keep))
                    (target, bestBy) = (pic[i].Entity, by);
            }
        }
        if (target == 0)
            return;
        if (ctx.World.Torpedoes.Ready(ctx.World, own.Entity, target) == 0)
        {
            if (TorpedoesLeft(ctx, own, slot))
                Wait(ref cap);   // her tubes don't bear yet (or reload): tried again as they come round
            return;
        }
        int ti = pic.IndexOf(target);
        var (tq, tv, _) = pic.EstimateAt(ti, now, s);
        // on the setting the torpedo system will give it, not the reach's: its track and its time
        if (!TorpedoAim.Setting(Longest(cls), own.Position, tq, tv, s.TorpedoFastShare, out speed, out double range, out double toward, out double runM))
            return;
        var aim = own.Position;
        var fwd = Earth.Forward(aim, toward);
        Earth.Advance(ref aim, ref fwd, 1000);
        if (lines.TorpedoFoul(ctx, own, aim, range, speed))
        {
            Wait(ref cap);   // a friend on the track: not now
            return;
        }
        ctx.Issue(TorpedoSystem.Launch(own.Entity, target, s.TorpedoSpread));
        (cap.TorpedoMs, cap.TorpedoDueMs) = (now, Math.Max(cap.TorpedoDueMs, now + (long)(runM / speed * 1000)));
        Rest(cap).LaunchWhy = !cap.Attacking ? (target == cap.FireTarget && cap.Fire == FireOrder.Engage ? TorpedoWhy.Engaged : TorpedoWhy.AtWill)
            : cap.AttackOrdered ? TorpedoWhy.OrderedAttack : TorpedoWhy.OwnAttack;
        Rest(cap).LaunchChance = (float)TorpedoForecast(ctx, pic, ti, own);
    }

    // the coarse fire watch's ships (docs/battle/night.md Q11): those whose think found a target for their torpedoes but
    // couldn't fire yet, by entity, each once (Captain.TorpedoWait); found afresh at each think
    readonly List<int> torpedoWaiting = new(64);   // at its size, as the others: its first Add mid-fight was garbage (balance.md BL1b)

    void Wait(ref Captain cap)
    {
        if (cap.TorpedoWait)
            return;
        cap.TorpedoWait = true;
        if (!thinking)
            torpedoWaiting.Add(cap.Entity);   // in a think, collected after it in item order
    }

    /// <summary>Whether a captain's think left a ship waiting to fire her torpedoes.</summary>
    internal bool TorpedoesWaiting => torpedoWaiting.Count > 0;

    /// <summary>The coarse fire watch's look (docs/battle/night.md Q11): each ship whose captain's last think found a target
    /// for her torpedoes but couldn't fire (her tubes not bearing, a friend on the track) tries again by the think's own
    /// test (<see cref="Torpedoes"/>), as a fine captain does each second; those still waiting stay on the watch. And
    /// each holding his flotilla's signal fires on it as his tubes bear (<see cref="FireOnSignal"/>).</summary>
    internal void WatchTorpedoes(in AiContext ctx)
    {
        for (int i = 0; i < count; i++)
            if (captains[i].SignalTarget != 0 && ctx.Ships.SlotOf(captains[i].Entity) is int ss and >= 0 &&
                ctx.Ships.Combat.Condition(ss).Status == ShipStatus.Afloat)
                FireOnSignal(ctx, ref captains[i], captains[i].Entity, ss);
        int n = torpedoWaiting.Count;
        for (int k = 0; k < n; k++)
        {
            int e = torpedoWaiting[k];
            if (Find(e) is not (int i and >= 0))
                continue;
            captains[i].TorpedoWait = false;
            if (ctx.Ships.SlotOf(e) is not (int slot and >= 0) || ctx.Ships.Combat.Condition(slot).Status != ShipStatus.Afloat)
                continue;
            var own = ctx.Ships[slot];
            Torpedoes(ctx, ref captains[i], own, slot, ctx.World.Sightings.Of(own.Side));
        }
        torpedoWaiting.RemoveRange(0, n);
    }

    /// <summary>His flotilla's admiral holds his torpedoes for its signal, or lets them go (docs/battle/command.md 5.1b),
    /// its signal down with them.</summary>
    internal void HoldTorpedoes(int entity, bool held)
    {
        if (Find(entity) is int i and >= 0 ? captains[i].TorpedoHeld != held || !held && captains[i].SignalTarget != 0 : held)
        {
            ref var cap = ref Get(entity);
            cap.TorpedoHeld = held;
            if (!held)
                (cap.SignalTarget, Rest(cap).SignalMs, Rest(cap).SignalTubes) = (0, 0, 0);
        }
    }

    /// <summary>His flotilla's signal (docs/battle/command.md 5.1b): fire at a target as his tubes bear, until it's taken
    /// down (target 0); his think fires on it (<see cref="FireOnSignal"/>).</summary>
    internal void Signal(int entity, int target, long madeMs, double tubesDeg, bool anyhow)
    {
        if (target == 0 && (Find(entity) is not (int i and >= 0) || captains[i].SignalTarget == 0))
            return;
        ref var cap = ref Get(entity);
        (cap.SignalTarget, Rest(cap).SignalMs, Rest(cap).SignalTubes) = target == 0 ? (0, 0L, 0.0) : (target, madeMs, tubesDeg);
        Rest(cap).SignalAnyhow = target != 0 && anyhow;
    }

    /// <summary>Whether any captain holds a flotilla's signal standing.</summary>
    internal bool Signalled
    {
        get
        {
            for (int i = 0; i < count; i++)
                if (captains[i].SignalTarget != 0)
                    return true;
            return false;
        }
    }

    /// <summary>Whether her torpedoes wait for her flotilla's signal.</summary>
    internal bool TorpedoesHeld(int entity) => Find(entity) is int i and >= 0 && captains[i].TorpedoHeld;

    /// <summary>The target of the flotilla's signal she holds (0: none).</summary>
    internal int SignalOf(int entity) => Find(entity) is int i and >= 0 ? captains[i].SignalTarget : 0;

    /// <summary>His flotilla's signal to fire (docs/battle/command.md 5.1b): a spread at the target from his launchers that
    /// are ready, aimed where his navy's picture says it'll be, unless a friend is on the track; once for the signal he
    /// holds: once torpedoes have gone since it was made, or while a launch waits for its tubes to train (one
    /// that no longer bears by then holds its fire, and he tries again). With his tubes trained out on a beam
    /// (the signal's, from ahead; 0 none) he waits for the turn to bring the aim on that side of him,
    /// rather than swing them round. A boat far down a long line may be miles further off than the guide who made it: he fires
    /// only on a shot worth a torpedo from where he is (<see cref="TorpedoForecast"/>), unless it's to fire anyhow (docs/battle/
    /// torpedo-use.md TU7: rear boats of two dozen had fired at 7-9 km). Whether he fired.</summary>
    bool FireOnSignal(in AiContext ctx, ref Captain cap, int entity, int slot)
    {
        var s = ctx.Settings;
        var (target, signalMs, tubesDeg) = (cap.SignalTarget, Rest(cap).SignalMs, Rest(cap).SignalTubes);
        var pic = ctx.World.Sightings.Of(ctx.Ships[slot].Side);
        if (pic == null || pic.IndexOf(target) is not (int ti and >= 0) || pic[ti].Out || FiredSince(ctx, slot, signalMs) || ctx.World.Torpedoes.Launching(entity) ||
            ctx.World.Torpedoes.Ready(ctx.World, entity, target) == 0)
            return false;
        var own = ctx.Ships[slot];
        if (!Rest(cap).SignalAnyhow && TorpedoForecast(ctx, pic, ti, own) < s.TorpedoMinHit)
            return false;
        var (tq, tv, _) = pic.EstimateAt(ti, ctx.NowMs, s);
        // the setting the torpedo system will give it: its track and its time
        if (!TorpedoAim.Setting(Longest(own.Handling.Class), own.Position, tq, tv, s.TorpedoFastShare, out double speed, out double range, out double toward, out double runM))
            return false;
        if (tubesDeg != 0 && Math.Abs(Wrap180(Wrap180(toward - own.HeadingDeg) - tubesDeg)) > 90)
            return false;   // the turn not yet round far enough
        var aim = own.Position;
        var fwd = Earth.Forward(aim, toward);
        Earth.Advance(ref aim, ref fwd, 1000);
        if (lines.TorpedoFoul(ctx, own, aim, range, speed))
            return false;
        ctx.Issue(TorpedoSystem.Launch(entity, target, s.TorpedoSpread));
        (cap.TorpedoMs, cap.TorpedoDueMs) = (ctx.NowMs, Math.Max(cap.TorpedoDueMs, ctx.NowMs + (long)(runM / speed * 1000)));
        (Rest(cap).LaunchWhy, Rest(cap).LaunchChance) = (TorpedoWhy.Signal, (float)TorpedoForecast(ctx, pic, ti, own));
        return true;
    }

    static double Wrap180(double d) => d - 360 * Math.Round(d / 360);

    /// <summary>Whether a ship's launchers have fired since a moment.</summary>
    internal static bool FiredSince(in AiContext ctx, int slot, long ms)
    {
        var cls = ctx.Ships[slot].Handling.Class;
        for (int l = 0; l < cls.Launchers.Length; l++)
            if (ctx.Ships.Combat.Launcher(slot, l, cls.Launchers[l], ctx.NowMs).FiredMs >= ms)
                return true;
        return false;
    }

    /// <summary>The forecast hit of one torpedo of a ship's fired now at a contact (<see cref="Matchup.TorpedoHit"/>, fitted on
    /// play), on her range and speed as her navy holds them, their errors with them (<see cref="RangeAsHeld"/>,
    /// <see cref="SpeedAsHeld"/>): what every captain and a flotilla's admiral fire by, at
    /// <see cref="SimSettings.TorpedoMinHit"/> or better (docs/battle/torpedo-use.md TU6).</summary>
    internal static double TorpedoForecast(in AiContext ctx, Picture pic, int i, ShipState own)
    {
        var s = ctx.Settings;
        if (own.Handling.Class.Launchers.Length == 0 || ctx.Ships.SlotOf(pic[i].Entity) is not (int slot and >= 0))
            return 0;
        return Matchup.TorpedoHit(Longest(own.Handling.Class), RangeAsHeld(pic, i, own.Position, ctx.NowMs, s), SpeedAsHeld(pic, i, ctx.NowMs, s),
            ctx.Ships[slot].Handling.Class.Motion.LengthM, s, s.TorpedoFireShare, !AiNight.At(ctx, own.Position, ctx.World.Time));
    }

    /// <summary>The run a torpedo at a speed needs to meet a contact going on as its navy holds it, m (infinite when it
    /// can't).</summary>
    double Run(in AiContext ctx, Picture pic, ShipState own, int i, double speedMs)
    {
        var (q, v, _) = pic.EstimateAt(i, ctx.NowMs, ctx.Settings);
        return TorpedoAim.Intercept(own.Position, q, v, speedMs, out _, out double run) ? run : double.PositiveInfinity;
    }

    /// <summary>The torpedoes' reach for an attack at a place now (docs/battle/balance.md BL5): in the dark the fast
    /// setting's; by day <see cref="SimSettings.TorpedoDayShare"/> of the slow setting's at its speed, where that's further
    /// (a day attack fires at a line from its torpedoes' reach, not from point blank).</summary>
    internal static (double RangeM, double SpeedMs) AttackSetting(in AiContext ctx, ShipClass cls, Vec3d at)
    {
        var fast = FastSetting(cls);
        if (AiNight.At(ctx, at, ctx.World.Time))
            return fast;
        double range = 0, speed = 0;
        foreach (ref readonly var l in cls.Launchers)
        {
            ref readonly var t = ref cls.Torpedoes[l.Torpedo];
            if (ctx.Settings.TorpedoDayShare * t.SlowRangeM > range)
                (range, speed) = (ctx.Settings.TorpedoDayShare * t.SlowRangeM, t.SlowKn * Handling.MsPerKnot);
        }
        return range > fast.RangeM ? (range, speed) : fast;
    }

    /// <summary>A class's torpedoes' slow setting, all of it (docs/battle/torpedo-use.md TU7's long shots): the longest range
    /// of its launchers' (m), and its speed (m/s).</summary>
    internal static (double RangeM, double SpeedMs) LongSetting(ShipClass cls)
    {
        double range = 0, speed = 0;
        foreach (ref readonly var l in cls.Launchers)
        {
            ref readonly var t = ref cls.Torpedoes[l.Torpedo];
            if (t.SlowRangeM > range)
                (range, speed) = (t.SlowRangeM, t.SlowKn * Handling.MsPerKnot);
        }
        return (range, speed);
    }

    /// <summary>Whether a captain is on an order of long shots, its spread still to go.</summary>
    static bool LongShots(in Captain cap) => cap.AttackFar && cap.Order == CaptainOrder.Fight;

    /// <summary><inheritdoc cref="LongShots(in Captain)"/></summary>
    internal bool LongShots(int entity) => Find(entity) is int i and >= 0 && LongShots(captains[i]);

    /// <summary>A class's torpedoes' fast setting: the longest range of its launchers' (m), and its speed (m/s).</summary>
    internal static (double RangeM, double SpeedMs) FastSetting(ShipClass cls)
    {
        double range = 0, speed = 0;
        foreach (ref readonly var l in cls.Launchers)
        {
            ref readonly var t = ref cls.Torpedoes[l.Torpedo];
            if (t.FastRangeM > range)
                (range, speed) = (t.FastRangeM, t.FastKn * Handling.MsPerKnot);
        }
        return (range, speed);
    }

    /// <summary>Whom torpedoes are for: the biggest first (docs/battle/allocation.md AL7c). A contact's run counts longer by
    /// <see cref="SimSettings.TorpedoSizeShare"/> for each step of her size's rank (<see cref="SizeRank"/>) under a capital
    /// ship's; an unarmed ship by her size too (<see cref="Size"/>).</summary>
    internal static double TorpedoSized(SimSettings s, double size) => 1 + s.TorpedoSizeShare * (SizeRank.Capital - Math.Min(size, SizeRank.Capital));

    /// <summary>Whether a torpedo at will at a contact is worth firing (docs/battle/torpedo-use.md TU1): what it's likely to
    /// take from her now (<see cref="TorpedoWorth"/> at her range) at least <see cref="SimSettings.TorpedoKeepShare"/> of
    /// what it would take kept for the heaviest enemy her side holds, fired in an attack from its range
    /// (<see cref="KeepWorth"/>). Its opportunity cost, not a type or a size cut: a heavy ship's tubes at a heavy ship near
    /// enough go; at a destroyer a boat fires only close in, where a torpedo can't miss her much, while a battle line is
    /// about; with none held, light ships are what there is. And never on a forecast hit under
    /// <see cref="SimSettings.TorpedoMinHit"/>, whatever she is: a long shot at the edge of the reach, a torpedo thrown
    /// away; in an attack too (TU6).
    /// <paramref name="keep"/> is the kept worth, worked out on the first ask (NaN) and kept for the think (negative: only
    /// the floor, an attack or a ship ordered on).</summary>
    bool WorthKeeping(in AiContext ctx, ShipState own, Picture pic, int i, ref double keep)
    {
        var s = ctx.Settings;
        if (keep < 0)
            return TorpedoForecast(ctx, pic, i, own) >= s.TorpedoMinHit;
        ref readonly var t = ref Longest(own.Handling.Class);
        bool dark = AiNight.At(ctx, own.Position, ctx.World.Time);
        if (double.IsNaN(keep))
            keep = KeepWorth(ctx, own, pic, t, dark);
        double range = RangeAsHeld(pic, i, own.Position, ctx.NowMs, s);
        double worth = TorpedoWorth(ctx, pic, i, t, range, s.TorpedoFireShare, !dark, SizeRank.TonnageOf(ctx.World, Judge.Matchups, own.Side, pic[i]), out double hit);
        return hit >= s.TorpedoMinHit && worth >= s.TorpedoKeepShare * keep;
    }

    /// <summary>What one torpedo fired at a contact from a range is likely to take from her, tonnes: the matchup's forecast of
    /// its hit (<see cref="Matchup.TorpedoHit"/>, fitted on play: docs/battle/balance.md P11) on her speed as her navy holds
    /// it (<see cref="SpeedAsHeld"/>) and her length, less its duds, times the tonnes a hit puts out of the
    /// fight as her navy takes her size
    /// (<see cref="Matchup.OutShare(double, double)"/> of its <see cref="Matchup.TorpedoExponent"/>): the one model the
    /// matchup's judgement reads.</summary>
    double TorpedoWorth(in AiContext ctx, Picture pic, int i, in TorpedoRow t, double rangeM, double reachShare, bool slow, double tonnes, out double hit)
    {
        var s = ctx.Settings;
        hit = 0;
        if (ctx.Ships.SlotOf(pic[i].Entity) is not (int slot and >= 0))
            return 0;
        double v = SpeedAsHeld(pic, i, ctx.NowMs, s);
        hit = Matchup.TorpedoHit(t, rangeM, v, ctx.Ships[slot].Handling.Class.Motion.LengthM, s, reachShare, slow);
        return hit * (1 - t.DudShare) * tonnes * Matchup.OutShare(Matchup.TorpedoExponent(t.ChargeKg, tonnes, s), Matchup.OutShape(tonnes, s));
    }

    /// <summary>A contact's speed as a torpedo officer has to reckon with it, m/s: the track's and its error together (their
    /// root mean square; docs/battle/torpedo-use.md TU6). Smoke on the horizon or a light in the dark has no course or speed
    /// yet, and her track's zero isn't a ship lying still.</summary>
    internal static double SpeedAsHeld(Picture pic, int i, long now, SimSettings s)
    {
        var (_, v, cov) = pic.EstimateAt(i, now, s);
        return Math.Sqrt(Vec3d.Dot(v, v) + cov.VeVe + cov.VnVn);
    }

    /// <summary>A contact's range from a place as he has to reckon with it, m: the track's and its error along the line
    /// together, as <see cref="SpeedAsHeld"/>.</summary>
    internal static double RangeAsHeld(Picture pic, int i, Vec3d from, long now, SimSettings s)
    {
        var (q, _, cov) = pic.EstimateAt(i, now, s);
        var d = q - from;
        double r = d.Length;
        if (r < 1)
            return r;
        double e = Vec3d.Dot(d, Earth.East(q)) / r, n = Vec3d.Dot(d, Earth.North(q)) / r;
        return Math.Sqrt(r * r + Math.Max(e * e * cov.Ee + 2 * e * n * cov.En + n * n * cov.Nn, 0));
    }

    /// <summary>What her torpedo is worth kept (<see cref="WorthKeeping"/>): fired at the heaviest enemy her side holds
    /// (<see cref="HeaviestOf"/>) from where an attack fires (<see cref="MatchupProfile.AttackRangeM"/>'s range on her
    /// torpedo); 0 with none held.</summary>
    double KeepWorth(in AiContext ctx, ShipState own, Picture pic, in TorpedoRow t, bool dark)
    {
        var s = ctx.Settings;
        HeaviestOf(ctx, own.Side, pic);
        var (i, tonnes) = sideHeavy[own.Side];
        if (i < 0)
            return 0;
        double range = s.TorpedoAttackShare * (dark ? t.FastRangeM : Math.Max(t.FastRangeM, s.TorpedoDayShare * t.SlowRangeM));
        // as near as it's worth firing at her, as the attack closes in to (FightThink)
        if (ctx.Ships.SlotOf(pic[i].Entity) is int hs and >= 0)
            range = Math.Min(range, Matchup.TorpedoReachM(t, SpeedAsHeld(pic, i, ctx.NowMs, s), ctx.Ships[hs].Handling.Class.Motion.LengthM, s, s.TorpedoFireShare, !dark));
        if (range <= 0)
            return 0;   // never worth one: nothing to keep it for
        return TorpedoWorth(ctx, pic, i, t, range, 1, !dark, tonnes, out _);
    }

    // each side's heaviest enemy held (her slot in the side's picture, -1 none; her tonnage as the side takes her), worked
    // out once a side a moment by the first of its ships to ask (as EnemiesOf)
    readonly long[] sideHeavyMs = new long[256];
    readonly (int Pic, double Tonnes)[] sideHeavy = new (int, double)[256];

    void HeaviestOf(in AiContext ctx, byte side, Picture pic)
    {
        if (Volatile.Read(ref sideHeavyMs[side]) == ctx.NowMs + 1)
            return;
        lock (sideHeavy)
        {
            if (sideHeavyMs[side] == ctx.NowMs + 1)
                return;
            (int best, double bestT, double unmade) = (-1, 0.0, double.NaN);
            for (int i = 0; i < pic.Count; i++)
            {
                ref readonly var c = ref pic[i];
                if (c.Out || !ctx.World.Relations.Hostile(side, c.Side))
                    continue;
                // before she's made out to her type, the mean of what's unaccounted for, the same for every such one
                double t = c.Level >= ContactLevel.Type ? SizeRank.TonnageOf(ctx.World, Judge.Matchups, side, c)
                    : double.IsNaN(unmade) ? unmade = SizeRank.TonnageOf(ctx.World, Judge.Matchups, side, c) : unmade;
                if (t > bestT)
                    (best, bestT) = (i, t);
            }
            sideHeavy[side] = (best, bestT);
            Volatile.Write(ref sideHeavyMs[side], ctx.NowMs + 1);
        }
    }

    /// <summary>A class's longest-ranged torpedo (the one the matchup's profile takes for her).</summary>
    static ref readonly TorpedoRow Longest(ShipClass cls)
    {
        int best = cls.Launchers[0].Torpedo;
        foreach (ref readonly var l in cls.Launchers)
            if (cls.Torpedoes[l.Torpedo].FastRangeM > cls.Torpedoes[best].FastRangeM)
                best = l.Torpedo;
        return ref cls.Torpedoes[best];
    }

    /// <summary>Whether a ship has torpedoes left in launchers that work. Whether she attacks with them is the matchup's
    /// (<see cref="Knowledge.MatchupJudge.Attacks"/>): no ship is torpedo craft by her design.</summary>
    internal static bool TorpedoesLeft(in AiContext ctx, ShipState own, int slot)
    {
        var cls = own.Handling.Class;
        var k = ctx.Ships.Combat.Condition(slot);
        for (int l = 0; l < cls.Launchers.Length; l++)
        {
            var st = ctx.Ships.Combat.Launcher(slot, l, cls.Launchers[l], ctx.NowMs);
            if (k.LauncherWorks(l) && st.Loaded + st.Spare > 0)
                return true;
        }
        return false;
    }

    /// <summary>Each battery's reach for fire at will (<see cref="SimSettings.FireReachShare"/> of the range table's), and
    /// the widest last, into a buffer the layer keeps (the range table's reach is the gunnery's, kept by table): a cache by
    /// loadout grew in the middle of a fight the first time a ship of a new loadout aimed (found by docs/battle/balance.md
    /// BL1b's flotilla test). Read before the next call.</summary>
    ReadOnlySpan<double> Reaches(in AiContext ctx, Loadout lo)
    {
        int n = lo.Class.Batteries.Length + 1;
        if (reaches.Length < n)
            reaches = new double[Math.Max(n, reaches.Length * 2)];
        var r = reaches.AsSpan(0, n);
        r[^1] = 0;
        for (int b = 0; b < n - 1; b++)
        {
            r[b] = ctx.World.Gunnery.ReachM(lo, b) * ctx.Settings.FireReachShare;
            r[^1] = Math.Max(r[^1], r[b]);
        }
        return r;
    }

    /// <summary>A battery's target at will: the current one while it's held and in reach, unless another is better by
    /// what the battery can do about her (fire on her now, bearing and within its guns' reach, before one it can only
    /// track: the user, 2026-10-27, a casemate side kept on a ship it couldn't reach) or by much in range to come, her
    /// size and the fire on her; else the best in sight; 0 for none. Any battery takes none under doctrine's
    /// <see cref="DoctrineField.HitFloor"/> and <see cref="DoctrineField.RoundFloor"/> (<see cref="WorthOn"/>).</summary>
    /// <param name="ctx">His think.</param>
    /// <param name="newFireM">Every target is weighed when the one held is further off than this, m (0: always; the range of
    /// one that has just opened on him; infinite: she's held while she can be).</param>
    int Pick(in AiContext ctx, Picture? pic, ShipState own, int slot, ShipClass cls, int b, double reach, double widest, int current,
        double newFireM)
    {
        if (pic == null)
            return 0;
        var s = ctx.Settings;
        long now = ctx.NowMs;
        bool secondary = !cls.Batteries[b].Chief;
        var p = own.Position;
        double guns = reach / s.FireReachShare;   // the guns' own reach: past it she's tracked, not fired on
        // a ship seen done for: any other target first; with a side ceasing on wrecks, none at all (crew.md N5b)
        double cease = (WreckFire)(int)doctrine.Of(own.Entity, own.Side, DoctrineField.Wrecks) == WreckFire.Cease ? s.DoneForCease : double.PositiveInfinity;
        if (current != 0 && newFireM > 0 && Holds(ctx, pic, own, cls, b, current, guns, cease, newFireM))
            return current;
        if (candCount < 0)
            Candidates(ctx, pic, own, widest);
        var cands = M.Cands.AsSpan(0, candCount);
        if (current == 0 && cands.Length == 0)
            return 0;   // nobody to fire at, nobody to leave
        // fighting to win, the chief guns are for his heavy ships (docs/battle/balance.md BL5g): a boat not closing to attack
        // is left to the secondaries
        bool heavy = !secondary && (Targets)(int)doctrine.Of(own.Entity, own.Side, DoctrineField.Targets) == Targets.Fight;
        // what a round is worth is the gun's and the target's, not the battery's rank (BL1s): main and secondary alike
        double floor = doctrine.Of(own.Entity, own.Side, DoctrineField.RoundFloor), hitFloor = doctrine.Of(own.Entity, own.Side, DoctrineField.HitFloor);
        var gun = floor > 0 || hitFloor > 0 ? GunOf(ctx, slot, b) : null;
        int ci = current != 0 ? pic.IndexOf(current) : -1;
        bool keep = ci >= 0 && !pic[ci].Out && now - pic[ci].SeenMs <= s.FireLostMs && Opens(ctx, own, pic[ci], pic[ci].Position);
        pickWhy = ShiftWhy.Lost;
        if (keep && lines.GunsFoul(ctx, own, pic.EstimateAt(ci, now, s).Position))
            (keep, pickWhy) = (false, ShiftWhy.Foul);   // a friend in the way: not while he's there
        double curBy = 0, curRange = 0;
        double curRank = 0;
        int curCan = 0;
        double curDone = keep ? pic[ci].DoneFor(now, s) : 0;
        if (keep && curDone >= cease)
            (keep, pickWhy) = (false, ShiftWhy.Wreck);
        if (keep)
        {
            var (q, v, _) = pic.EstimateAt(ci, now, s);
            curRange = (q - p).Length;
            // held a little further than taken (by range, and by the hit floor at that much less range): no flicking at the edge
            keep = curRange <= reach * s.FireKeepShare / s.FireReachShare &&
                   (gun == null || WorthOn(ctx, gun, own.Side, pic[ci], curRange * s.FireReachShare / s.FireKeepShare, hitFloor, floor));
            pickWhy = keep ? pickWhy : ShiftWhy.Reach;
            curCan = Can(Bears(cls, b, Earth.Bearing(p, q) - own.HeadingDeg), curRange <= guns);
            double size = Rank(ctx, own, pic[ci]);
            curRank = secondary ? size : 0;
            double curLead = Lead(own, q, v, s);
            curBy = curLead * Sized(s, curRank) * (heavy ? Heavy(s, size, Closing(s, p, q, v)) : 1) /
                    (Worth(curDone) * Matters(ctx, pic[ci], p, q, v, candFinish) * Want(ctx, own, slot, pic[ci], curLead) *
                     OwnShare(Crowd(cls, b, current, ctx.Ships.SlotOf(current))));
        }

        int best = 0, bestCan = -1, bestK = -1;
        double bestRank = 0;
        double bestBy = double.MaxValue, bestRange = 0;
        for (int k = 0; k < cands.Length; k++)
        {
            ref var c = ref cands[k];
            if (c.Range > reach || c.Done >= cease)
                continue;
            int can = Can(Bears(cls, b, c.Bearing), c.Range <= guns);
            if (can < bestCan)
                continue;
            double rank = secondary ? c.Rank : 0;
            double by = c.Lead * Sized(s, rank) * (heavy ? Heavy(s, c.Rank, c.Closing) : 1) /
                        (Worth(c.Done) * c.Matters * c.Want * OwnShare(Crowd(cls, b, c.Entity, c.Slot)));
            // a foul line and the hit floor only rule one out: asked only of one that would be the best yet (they're the cost)
            if ((can > bestCan || by < bestBy) && (gun == null || WorthOn(ctx, gun, own.Side, pic[c.Pic], c.Range, hitFloor, floor)) && !Foul(ctx, own, ref c))
                (best, bestCan, bestRank, bestBy, bestRange, bestK) = (c.Entity, can, rank, by, c.Range, k);
        }
        if (!keep)
            return best;
        if (best == 0 || best == current)
            return current;
        pickWhy = ShiftWhy.Bears;
        if (bestCan != curCan)
            return bestCan > curCan ? best : current;
        pickWhy = ShiftWhy.Better;
        // an unknown's smaller size is a guess: against the one held she counts as its size
        if (bestRank < curRank && bestK >= 0 && pic[cands[bestK].Pic].Level < ContactLevel.Type)
            bestBy *= Sized(s, curRank) / Sized(s, bestRank);
        // a shift costs the ranging (BL1ae): over his horizon her fire counts from when she'd be ranged, the one held's from
        // when it's ranged (now, firing for effect)
        double h = s.FireHorizonS, fresh = RangingS(ctx, slot, b, bestRange);
        double left = ctx.Ships.Combat.FiresForEffect(slot, b) ? 0
            : Math.Max(RangingS(ctx, slot, b, curRange) - (now - ctx.Ships.Combat.Ranging(slot, b).StartMs) / 1000.0, 0);
        return bestBy * (h - Math.Min(left, h)) < curBy * (h - fresh) ? best : current;
    }

    /// <summary>Whether a battery holds to its target between his weighings (docs/battle/captains-layout.md CL6): what he sees at
    /// a glance is as it was. She's in his navy's picture, one he'd open on, not done for past his firing; the battery can
    /// fire on her now (one that can't has nothing to lose by looking round), no friend in the way; and nobody nearer than
    /// her has just opened on him.</summary>
    bool Holds(in AiContext ctx, Picture pic, ShipState own, ShipClass cls, int b, int current, double guns, double cease,
        double newFireM)
    {
        var s = ctx.Settings;
        long now = ctx.NowMs;
        if (pic.IndexOf(current) is not (>= 0 and var ci) || pic[ci].Out || now - pic[ci].SeenMs > s.FireLostMs || pic[ci].DoneFor(now, s) >= cease ||
            !Opens(ctx, own, pic[ci], pic[ci].Position))
            return false;
        var q = pic.EstimateAt(ci, now, s).Position;
        var p = own.Position;
        double range = (q - p).Length;
        return range <= newFireM && range <= guns && Bears(cls, b, Earth.Bearing(p, q) - own.HeadingDeg) && !lines.GunsFoul(ctx, own, q);
    }

    /// <summary>The time his battery would take to range a target at a range, s (docs/battle/balance.md BL1ae): its track's
    /// settling and its cycles ranging, as its own record has them (the priors before it has one), at her range's cycle.</summary>
    static double RangingS(in AiContext ctx, int slot, int b, double rangeM)
    {
        var s = ctx.Settings;
        var rec = ctx.Ships.Combat.Ranging(slot, b);
        var (open, cycles) = rec.Ranged > 0 ? (rec.OpenS, rec.Cycles) : (s.RangingOpenPriorS, s.RangingCyclesPrior);
        return open + cycles * ctx.World.Gunnery.RangingCycleS(ctx.Ships.Combat.Loadout(slot), b, rangeM);
    }

    /// <summary>How much his side's aim wants a contact as a target (docs/battle/aims.md A3; the user: reasonable about
    /// it): one of the kinds it wants sunk first (<see cref="Commanders.AimBook.Wanted"/>, by what his navy takes her for)
    /// counts as <see cref="SimSettings.WantedShare"/> times nearer; any other as much nearer by how much she endangers
    /// him (<see cref="Threat"/>), so an escort that can put him out is fought on even terms with the transports (the
    /// nearer first), and one that can't is passed over for them. 1 with nothing wanted.</summary>
    double Want(in AiContext ctx, ShipState own, int slot, in Contact c, double rangeM)
    {
        if (!candWanted)
            return 1;
        double w = ctx.Settings.WantedShare, share = Book!.Wanted(ctx.World, Judge.Matchups, own.Side, c);
        return share >= 1 ? w : share * w + (1 - share) * (1 + (w - 1) * Threat(ctx, own, slot, c, rangeM));
    }

    /// <summary>The contact within <see cref="SimSettings.FightCompareM"/> his side's aim makes the best enemy to fight: the
    /// least range over <see cref="Want"/> (0: none).</summary>
    int WantedEnemy(in AiContext ctx, ShipState own, int slot)
    {
        var pic = ctx.World.Sightings.Of(own.Side);
        if (pic == null)
            return 0;
        int best = 0;
        double bestR = double.MaxValue;
        foreach (int i in seen.Near(ctx.World, own.Side, own.Position, ctx.Settings.FightCompareM))
        {
            if (pic.Out(pic[i].Entity))
                continue;
            double r = Math.Max((seen.Position(own.Side, i) - own.Position).Length, 100), eff = r / Want(ctx, own, slot, pic[i], r);
            if (eff < bestR || eff == bestR && pic[i].Entity < best)
                (best, bestR) = (pic[i].Entity, eff);
        }
        return best;
    }

    /// <summary>How much a contact endangers his ship at a range, 0 to 1: what she's expected to put out of him
    /// (<see cref="Matchup.Threat"/>: her guns on him over an action of <see cref="SimSettings.WantedThreatMin"/>, and a
    /// salvo of her torpedoes in their reach, over the classes his navy may take her for) against
    /// <see cref="SimSettings.WantedThreatOuts"/>, smoothly.</summary>
    double Threat(in AiContext ctx, ShipState own, int slot, in Contact c, double rangeM)
    {
        if (threatOwn != own.Entity || threatMs != ctx.NowMs)
        {
            threatTo.Clear();
            threatTo.AddOwn(ctx.World, Judge.Matchups, slot);
            (threatOwn, threatMs) = (own.Entity, ctx.NowMs);
        }
        threatFrom.Clear();
        threatFrom.AddContact(ctx.World, Judge.Matchups, own.Side, c);
        var s = ctx.Settings;
        return 1 - Maths.Exp(-Matchup.Threat(threatFrom.Entries, threatTo.Entries, rangeM, s.WantedThreatMin, 1, s) / s.WantedThreatOuts);
    }


    /// <summary>His fight course on a contact his side's aim wants (docs/battle/aims.md A3: round the escort if he can),
    /// bent away from every other enemy held near that endangers him: each pushes by her <see cref="Threat"/> over her
    /// range squared (at <see cref="SimSettings.WantedAvoidM"/> a full threat pushes as hard as the course pulls), at most
    /// <see cref="SimSettings.WantedBendDeg"/> off it. Closer in, the threat makes her a target as good as the transports
    /// (<see cref="Want"/>), and he fights her.</summary>
    double Around(in AiContext ctx, ShipState own, int slot, double course, int enemy)
    {
        var s = ctx.Settings;
        var pic = ctx.World.Sightings.Of(own.Side);
        if (pic == null)
            return course;
        var p = own.Position;
        var push = new Vec3d();
        foreach (int i in seen.Near(ctx.World, own.Side, p, s.FightCompareM))
        {
            double wanted = pic[i].Entity == enemy ? 1 : Book!.Wanted(ctx.World, Judge.Matchups, own.Side, pic[i]);
            if (wanted >= 1)
                continue;
            var q = seen.Position(own.Side, i);
            if (!Opens(ctx, own, pic[i], q))
                continue;
            var d = p - q;
            double r = Math.Max(d.Length, 100), th = (1 - wanted) * Threat(ctx, own, slot, pic[i], r);
            push += d * (th * s.WantedAvoidM * s.WantedAvoidM / (r * r * r));
        }
        var up = p.Normalized();
        push -= up * Vec3d.Dot(push, up);
        if (push.LengthSquared == 0)
            return course;
        var dir = Earth.Forward(p, course) + push;
        double off = Earth.Bearing(p, p + dir * 1000) - course;
        off -= 360 * Math.Round(off / 360);
        double bent = course + Math.Clamp(off, -s.WantedBendDeg, s.WantedBendDeg);
        return (bent % 360 + 360) % 360;
    }

    /// <summary>A contact's worth as a target by how done for she's seen (crew.md N5b): her range counts as much as twenty
    /// times as far, so any other in reach comes first; smoothly, no switch.</summary>
    static double Worth(double doneFor) => 1 - 0.95 * doneFor;

    /// <summary>His share of what's done to a target with <paramref name="others"/> other ships' batteries of his kind already
    /// on her (docs/battle/shell-consumption.md SC1): she can be put out of the fight once, so with the fire on her about even
    /// his fire's worth there is his share of it, 1/(1 + others); one nobody fires on is all his. Fire spreads over the
    /// enemy's line, and a cripple the line's already on draws no more (the Blücher, the Wiesbaden).</summary>
    static double OwnShare(int others) => 1.0 / (1 + others);

    /// <summary>What a battery can do about a contact: fire on her now (2: she bears, within its guns' reach), train on her
    /// (1: she bears, beyond it), or only track her (0).</summary>
    static int Can(bool bears, bool inReach) => bears ? inReach ? 2 : 1 : 0;

    /// <summary>A battery as the matchup sees it: the matchup counts the guns bearing on one beam, so a side battery on the
    /// other is its twin there (the same kind and calibre); null if neither.</summary>
    MatchupGun? GunOf(in AiContext ctx, int slot, int b)
    {
        var lo = ctx.Ships.Combat.Loadout(slot);
        ref readonly var row = ref lo.Class.Batteries[b];
        MatchupGun? twin = null;
        foreach (var g in Judge.Matchups.Profile(ctx.World, lo).Guns)
            if (g.Battery == b)
                return g;
            else if (g.Kind == row.Kind && g.CalibreMm == row.CalibreMm)
                twin ??= g;
        return twin;
    }

    /// <summary>Whether a battery's rounds are worth a contact at a range, as the matchup reckons it: its hit chance with the
    /// kind its captain would load there at <paramref name="hitFloor"/> or more, and that times the chance a hit puts her out
    /// of the fight (<see cref="Matchup.PerRound"/>'s form) at <paramref name="roundFloor"/> or more, over the classes his
    /// navy may take her for; never past its reach (docs/battle/balance.md BL1r: a round must land often enough and do
    /// something when it lands).</summary>
    bool WorthOn(in AiContext ctx, MatchupGun gun, byte side, in Contact c, double rangeM, double hitFloor, double roundFloor)
    {
        if (rangeM > gun.KindsReachM)
            return false;
        shellTarget.Clear();
        shellTarget.AddContact(ctx.World, Judge.Matchups, side, c);
        double hits = 0, round = 0, n = 0;
        foreach (ref readonly var e in shellTarget.Entries)
        {
            var (hit, exponent) = gun.Chosen(e.Profile, rangeM, ctx.Settings);
            (hits, round, n) = (hits + e.Count * hit, round + e.Count * hit * Matchup.Harm(exponent, e.Toughness), n + e.Count);
        }
        return n > 0 && hits / n >= hitFloor && round / n >= roundFloor;
    }

    /// <summary>A secondary battery's range to a contact counts longer by <see cref="SimSettings.FireSizeShare"/> for each
    /// step of her size's rank (<see cref="Rank"/>), so a boat comes before a battleship at much the same range, never one
    /// alongside.</summary>
    static double Sized(SimSettings s, double rank) => 1 + s.FireSizeShare * rank;

    /// <summary>A chief battery fighting to win (docs/battle/balance.md BL5g; the user: "b", a battle line's main guns for
    /// his heavy ships, his boats to the secondaries unless they close to attack): a contact's range counts longer by
    /// <see cref="SimSettings.FireHeavyShare"/> for each step of her size's rank under a capital ship's, the steps fading as
    /// she comes on (<paramref name="closing"/>: in full holding off, none closing at <see cref="SimSettings.CrippleOpenMs"/>
    /// of her own speed). An unarmed ship counts as a small craft.</summary>
    static double Heavy(SimSettings s, double rank, double closing) =>
        1 + s.FireHeavyShare * (SizeRank.Capital - (rank > SizeRank.Capital ? 0 : rank)) * (1 - closing);

    /// <summary>How fast a contact comes on by her own course, 0-1: her speed toward the observer over
    /// <see cref="SimSettings.CrippleOpenMs"/>.</summary>
    static double Closing(SimSettings s, Vec3d p, Vec3d q, Vec3d v)
    {
        var u = p - q;
        double d = u.Length;
        return d > 0 ? Math.Clamp(Vec3d.Dot(v, u) / d / s.CrippleOpenMs, 0, 1) : 0;
    }

    /// <summary>The range a contact (where and how his navy has her going) will be at <see cref="SimSettings.FireLeadS"/>
    /// on at the rate it's opening or closing now, m: never under a tenth of the range now.</summary>
    static double Lead(ShipState own, Vec3d q, Vec3d v, SimSettings s)
    {
        var d = q - own.Position;
        double range = d.Length;
        if (range < 1)
            return range;
        double rate = Vec3d.Dot(v - own.Forward * own.Speed, d) / range;
        return Math.Max(range + rate * s.FireLeadS, 0.1 * range);
    }

    /// <summary>The contacts his navy holds in sight within his widest reach: range now and to come, bearing from ahead,
    /// type's rank. With no foe in sight among them, those seen by their lights lately (docs/battle/night.md Q14b,
    /// <see cref="Picture.Aimable"/>): a flash is a bearing to lay on, with no fall of shot to spot against her, so what
    /// he can see comes first (by day an escort gone into smoke, her flashes still seen, isn't kept over the tramps in
    /// sight: AimsTests).</summary>
    void Candidates(in AiContext ctx, Picture pic, ShipState own, double widest)
    {
        var p = own.Position;
        double heading = own.HeadingDeg;
        var near = seen.Aimable(ctx.World, own.Side, p, widest);
        var mind = M;
        if (mind.Cands.Length < near.Length)
            mind.Cands = new Candidate[Math.Max(near.Length, mind.Cands.Length * 2)];
        var cands = mind.Cands;
        int found = 0, slot = own.Slot;
        for (int pass = 0; pass < 2 && (pass == 0 || found == 0); pass++)
        foreach (int i in near)
        {
            if (pic[i].InSight != (pass == 0))
                continue;   // in sight first; by her lights only with no foe in sight
            var q = seen.Position(own.Side, i);
            int e = pic[i].Entity;
            if (!Opens(ctx, own, pic[i], q))
                continue;   // not known for a foe: held (docs/battle/night.md Q6)
            var v = seen.Velocity(own.Side, i);
            double lead = Lead(own, q, v, ctx.Settings);
            cands[found++] = new Candidate
            {
                Entity = e, Slot = ctx.Ships.SlotOf(e), Pic = i, Pos = q, Foul = -1,
                Range = (q - p).Length, Lead = lead, Bearing = Earth.Bearing(p, q) - heading, Rank = Rank(ctx, own, pic[i]),
                Done = pic[i].DoneFor(ctx.NowMs, ctx.Settings), Matters = Matters(ctx, pic[i], p, q, v, mind.CandFinish),
                Want = Want(ctx, own, slot, pic[i], lead), Closing = Closing(ctx.Settings, p, q, v),
            };
        }
        candCount = found;
    }

    /// <summary>How much a ship done fighting still counts as a target, by his doctrine (<see cref="Matters"/>'s
    /// <paramref name="finish"/>): its <see cref="DoctrineField.Finish"/> to win the fight, 1 (every enemy alike) to sink
    /// tonnage (<see cref="DoctrineField.Targets"/>).</summary>
    internal static double FinishOf(Doctrine doctrine, ShipState own) =>
        (Targets)(int)doctrine.Of(own.Entity, own.Side, DoctrineField.Targets) == Targets.Tonnage ? 1 : doctrine.Of(own.Entity, own.Side, DoctrineField.Finish);

    /// <summary>How much an enemy still matters as a target (docs/battle/balance.md BL2a: "fire at what's firing at you"):
    /// 1 unless she's both done fighting and making away (her own course opening the range), down to doctrine's
    /// <see cref="DoctrineField.Finish"/> when she's both; done fighting is her guns quiet a while, or her chief battery's
    /// turrets seen silent though she fires the rest (BL5e: a cripple going home firing her last turret back is done, the
    /// share of them silent); from what his navy sees of her.</summary>
    internal static double Matters(in AiContext ctx, in Contact c, Vec3d p, Vec3d q, Vec3d v, double finish)
    {
        if (finish >= 1)
            return 1;
        var s = ctx.Settings;
        double quiet = Math.Max(Math.Clamp((ctx.NowMs - c.QuietMs) / (1000 * s.CrippleQuietS), 0, 1), c.MountsQuiet);
        var u = q - p;
        double d = u.Length, away = d > 0 ? Math.Clamp(Vec3d.Dot(v, u) / d / s.CrippleOpenMs, 0, 1) : 0;
        return 1 - (1 - finish) * quiet * away;
    }

    /// <summary>Whether a candidate's line of fire is foul (a friend near the fall), asked once a think.</summary>
    bool Foul(in AiContext ctx, ShipState own, ref Candidate c)
    {
        if (c.Foul < 0)
            c.Foul = (sbyte)(lines.GunsFoul(ctx, own, c.Pos) ? 1 : 0);
        return c.Foul == 1;
    }

    /// <summary>Whether any mount of a battery has a relative bearing in its arcs.</summary>
    static bool Bears(ShipClass cls, int b, double relativeDeg)
    {
        foreach (int m in cls.Links(cls.Batteries[b].Mounts))
            if (CombatStore.InArcs(cls, cls.Mounts[m], relativeDeg))
                return true;
        return false;
    }

    /// <summary>A contact's size as his navy takes her, as a rank (docs/battle/allocation.md AL7c, <see cref="SizeRank"/>):
    /// 0 a small craft to 4 a capital ship, smoothly by her tonnage as the matchup takes her; an unarmed ship 5. A secondary
    /// battery takes the smallest first (an unarmed ship last), a chief battery fighting to win the largest.</summary>
    double Rank(in AiContext ctx, ShipState own, in Contact c) => SizeRank.Of(ctx.World, Judge.Matchups, own.Side, c);

    /// <summary>A contact's size alone as a rank, armed or not (<see cref="SizeRank.Of(double, double, SimSettings)"/>).</summary>
    double Size(in AiContext ctx, ShipState own, in Contact c) =>
        SizeRank.Of(SizeRank.TonnageOf(ctx.World, Judge.Matchups, own.Side, c), ctx.World.Types.ReferenceT, ctx.Settings);

    /// <summary>His Fight, each second (docs/battle/command.md 5.1g): the enemy (the one ordered, else the main battery's
    /// target, else the nearest in sight), and his unit's call (<see cref="MatchupJudge.Call"/>, docs/battle/workers.md W11):
    /// his own alone, else as his unit's admiral last told it. Under doctrine's bar (1 / OutgunnedRatio) it turns away, and
    /// comes back once it's well over it, toward a stronger force of its own if there is one, whatever its speed (balance.md
    /// BL5: "outmatched runs"). A rearguard never turns away: she fights until the ship she covers is clear, making smoke
    /// under fire (<see cref="RearguardDone"/>). A torpedo craft attacks when
    /// the judgement has its side attacking, or when it's ordered to (whoever ordered it judged): in to its torpedoes'
    /// range, fire, away, and in again. One that can hardly be
    /// hurt (<see cref="SimSettings.FightFinishConfidence"/>) closes in to finish the enemy. Nothing while there's nobody
    /// (he keeps what's ordered).</summary>
    void FightThink(in AiContext ctx, ref Captain cap, ShipState own, int slot)
    {
        var s = ctx.Settings;
        var cls = own.Handling.Class;
        int main = ChiefBattery(cls);
        double reach = main >= 0 ? ctx.World.Gunnery.ReachM(ctx.Ships.Combat.Loadout(slot), main) : s.ShadowMinM;
        (cap.Attacking, cap.Finishing) = (false, false);
        bool rearguard = cap.Reason == CaptainReason.Rearguard;
        if (rearguard && RearguardDone(ctx, ref cap, own))
            return;
        double band = cap.DistanceM > 0 ? cap.DistanceM : doctrine.Of(own.Entity, own.Side, DoctrineField.RangeShare) * reach;

        int enemy = new Unit(cap.Target).ShipOf(groups);
        if (enemy == 0 || !ctx.Picture.TryGet(own.Side, enemy, out var t) || ctx.World.Sightings.Of(own.Side)?.Out(enemy) == true)
        {
            enemy = main >= 0 ? ctx.Ships.Combat.Target(slot, main) : 0;
            if (enemy == 0 || !ctx.Picture.TryGet(own.Side, enemy, out t))
                enemy = Nearest(ctx, own, s.FightCompareM, out t);
        }
        // his side's aim wanting something sunk first (a convoy's transports): the enemy he fights is the one his guns would
        // choose, the wanted counting nearer and an escort by how much she endangers him (aims.md A3; balance.md BL5: with
        // escorts covering now, a hunter fought a harmless light cruiser for three hours, his convoy's intercept waiting)
        candWanted = Book?.Wants(own.Side) == true;
        if (cap.Target == 0 && !rearguard && candWanted && WantedEnemy(ctx, own, slot) is int we and not 0 && we != enemy &&
            ctx.Picture.TryGet(own.Side, we, out var wt))
            (enemy, t) = (we, wt);
        if (enemy == 0)
            return;
        if (enemy != cap.FightEnemy)
            (cap.FightEnemy, cap.FightSide) = (enemy, 0);

        bool alone = groups.UnitOf(own.Entity) == null;   // his own unit's head: he makes its call
        var call = alone ? Judge.Call(ctx, own) : Judge.Told(ctx, own);
        var m = call.Result;
        if (cap.DistanceM <= 0 && call.Any && m.BandA > 0)
            band = m.BandA;   // where his unit does best against them (Matchup.Judge), doctrine's where it hardly matters
        Rest(cap).FightBandM = band;
        double c = call.Any ? m.Confidence : double.PositiveInfinity;
        bool away = call.Away && !rearguard && !HoldsReach(own.Entity, own.Side);   // her side's reach held: she covers, she doesn't run
        double fallBack = !away ? double.NaN : call.FallBack != 0 && ctx.Ships.SlotOf(call.FallBack) is int fs and >= 0 ? Earth.Bearing(own.Position, ctx.Ships[fs].Position) : double.NaN;
        if (rearguard)
            CoverRetreat(ctx, ref cap, own, slot, near: true);   // her smoke between them, once she's under fire

        // ordered to attack, or in his flotilla's attack (his torpedoes held for its signal): whoever ordered it judged;
        // else his own unit's attack, if his torpedoes are his better weapon here (O7c)
        if (TorpedoesLeft(ctx, own, slot) && (cap.AttackOrdered || cap.TorpedoHeld ||
                                             !away && (m.Terms.Style & MatchupStyle.AttackByA) != 0 && Judge.Attacks(ctx, own, mine: alone)))
        {
            // the attack: in to the torpedoes' range, fire, away, and in again
            cap.Attacking = true;
            bool far = LongShots(cap);
            if (far && cap.TorpedoMs != 0 && FiredSince(ctx, slot, cap.TorpedoMs))
            {
                // long shots (TU7): his spread's gone, the order's done: away from her
                (cap.AttackFar, cap.AttackOrdered, cap.Attacking, cap.Order, cap.Target) = (false, false, false, CaptainOrder.Run, Unit.Ship(enemy).Id);
                Recount(ref cap);
                var (awayDeg, awayKn) = Behaviours.Run(own, t);
                Give(ctx, own, awayDeg, cap.LimitKn > 0 ? Math.Min(awayKn, cap.LimitKn) : awayKn);
                return;
            }
            bool off = !far && cap.TorpedoMs != 0 && ctx.NowMs - cap.TorpedoMs < s.TorpedoTurnAwayMs;
            double attack = s.TorpedoAttackShare * (far ? LongSetting(cls) : AttackSetting(ctx, cls, own.Position)).RangeM;
            // no further than a torpedo is worth firing from at her (TU6), unless told to
            if (!far && ctx.World.Sightings.Of(own.Side) is { } ap && ap.IndexOf(enemy) is int ai and >= 0 && ctx.Ships.SlotOf(enemy) is int es and >= 0)
            {
                double worth = Matchup.TorpedoReachM(Longest(cls), SpeedAsHeld(ap, ai, ctx.NowMs, s), ctx.Ships[es].Handling.Class.Motion.LengthM, s,
                    s.TorpedoFireShare, !AiNight.At(ctx, own.Position, ctx.World.Time));
                if (worth > 0)
                    attack = Math.Min(attack, s.TorpedoFireShare * worth);
            }
            var (course0, kn0) = off ? Behaviours.Run(own, t) : Behaviours.Fight(own, t, attack, s.FightBandShare, s.FightCloseDeg, s.FightMinCloseKn, ref cap.FightSide);
            // under fire on the run-in, and away after: evading, but steady for the last of it (the research: hold for the launch)
            if (off || Earth.Distance(own.Position, t.Position) > s.EvadeSteadyShare * attack)
                course0 = Evade(ctx, own, slot, course0, attackRun: true);
            cap.FightAway = false;
            Give(ctx, own, course0, cap.LimitKn > 0 ? Math.Min(kn0, cap.LimitKn) : kn0);
            return;
        }

        cap.FightAway = away;
        if (!away && c >= s.FightFinishConfidence && m.Terms.LostA < s.FightFinishLostShare)
            (band, cap.Finishing) = (band * s.FightFinishShare, true);   // he can hardly be hurt (a cripple, not a torpedo boat): in to finish her
        var (course, kn) = away ? Behaviours.Run(own, t) : Behaviours.Fight(own, t, band, s.FightBandShare, s.FightCloseDeg, s.FightMinCloseKn, ref cap.FightSide);
        candWanted = Book?.Wants(own.Side) == true;
        if (!away && candWanted && ctx.World.Sightings.Of(own.Side) is { } fp && fp.IndexOf(enemy) is int fi and >= 0 &&
            Book!.Wanted(ctx.World, Judge.Matchups, own.Side, fp[fi]) >= 0.5)
            course = Around(ctx, own, slot, course, enemy);   // on what his aim wants: round what endangers him, if he can
        if (away)
            course = Evade(ctx, own, slot, FallBackCourse(course, fallBack, s), attackRun: false);
        if (cap.LimitKn > 0)
            kn = Math.Min(kn, cap.LimitKn);
        Give(ctx, own, course, kn);
    }

    /// <summary>The course away: toward the force he falls back on if that's within <see cref="SimSettings.FallBackDeg"/>
    /// of straight away, else straight away.</summary>
    static double FallBackCourse(double away, double toward, SimSettings s)
    {
        if (double.IsNaN(toward))
            return away;
        double off = toward - away;
        return Math.Abs(off - 360 * Math.Round(off / 360)) <= s.FallBackDeg ? toward : away;
    }

    /// <summary>Whether his ship is past doctrine's fall-out (docs/battle/command.md 5.1a), judged when its condition
    /// changes: too slow, too few main guns, listing too far, too much water, or (when doctrine falls out at all) unable to
    /// steer. On a torpedo attack with torpedoes left her torpedoes are her weapon, not her guns (the user, 2026-11-19:
    /// what the ship is doing), judged again once that changes. Then she leaves her group (the line closes up behind her:
    /// going-down ships leave the same way) and goes home, his own order, firing at will as she goes. Not once the player
    /// has ordered her on after it (<see cref="Captain.Overruled"/>), nor while the player holds her
    /// (<see cref="Whose.Player"/>) or has the conn of her line (judged again once she's let go).</summary>
    void FallOut(in AiContext ctx, ref Captain cap, ShipState own, int slot)
    {
        var k = ctx.Ships.Combat.Condition(slot);
        if (cap.Overruled || cap.Whose == Whose.Player || cap.Order == CaptainOrder.Home || cap.Reason == CaptainReason.Rearguard || !k.Damaged
            || k.Status != ShipStatus.Afloat
            || Book?.Reaching(own.Side, own.Entity) == true && HoldsReach(own.Entity, own.Side)   // a held reach's ship presses on for its zone at what she can make (balance.md BL5)
            || Admirals?.LineConned(own.Entity) == true)   // her line's conn: she stays in it
            return;
        bool torpedoes = OnAttack(cap, own) && TorpedoesLeft(ctx, own, slot);
        if (k.Version == cap.FitVersion && torpedoes == cap.FitTorpedoes)
            return;
        (cap.FitVersion, cap.FitTorpedoes) = (k.Version, torpedoes);
        var cls = own.Handling.Class;
        var fit = Fitness.Of(cls, k, ctx.World.Damage.Flood(cls).ReserveT);
        double D(DoctrineField f) => doctrine.Of(own.Entity, own.Side, f);
        var rule = new FallOutRule(D(DoctrineField.FallOutSpeedShare), D(DoctrineField.FallOutGunsShare), D(DoctrineField.FallOutListDeg),
            D(DoctrineField.FallOutWaterShare));
        var why = rule.Of(fit, torpedoes) switch
        {
            FallOutCause.Steering => CaptainReason.OutSteering,
            FallOutCause.Speed => CaptainReason.OutSpeed,
            FallOutCause.Guns => CaptainReason.OutGuns,
            FallOutCause.List => CaptainReason.OutList,
            FallOutCause.Water => CaptainReason.OutWater,
            _ => CaptainReason.None,
        };
        if (why != CaptainReason.None)
            GoHome(ctx, ref cap, own, why);
    }

    /// <summary>Whether his ship is on a torpedo attack: his own (pressing it), or her flotilla's (her torpedoes held for its
    /// signal, or its attack under way).</summary>
    bool OnAttack(in Captain cap, ShipState own) =>
        cap.Attacking || cap.TorpedoHeld ||
        groups.Of(own.Entity) is { } g && Admirals?.AttackOf(g.GroupId).Phase is not (null or Fleetwright.Sim.Ai.Admirals.AttackPhase.None);

    /// <summary>Out of the fight by his own judgement: out of his line (it closes up behind her), his superior's limits
    /// gone, and home.</summary>
    void GoHome(in AiContext ctx, ref Captain cap, ShipState own, CaptainReason why)
    {
        if (groups.Of(own.Entity) != null)
            ctx.Issue(GroupSystem.Remove(own.Entity));
        SetLimit(ctx, ref cap, own, 0);
        SetClearance(ctx, ref cap, own.Entity, 0);
        (cap.Order, cap.Target, cap.Whose, cap.Watch, cap.Asked, cap.Reason) = (CaptainOrder.Home, 0, Whose.Own, false, false, why);
        Recount(ref cap);
    }

    /// <summary>Whether his ship's magazines are empty (docs/battle/command.md 5.1g): every chief mount out of the rounds
    /// it carries (a mount with none given never runs out) and no torpedo left. Then she leaves her group and goes home,
    /// as one fallen out does, her secondaries firing at will as she goes. Not while the player holds her.</summary>
    void OutOfRounds(in AiContext ctx, ref Captain cap, ShipState own)
    {
        if (cap.Whose == Whose.Player || cap.Order == CaptainOrder.Home || Admirals?.LineConned(own.Entity) == true)
            return;
        var cls = own.Handling.Class;
        var combat = ctx.Ships.Combat;
        int slot = ctx.Ships.SlotOf(own.Entity);
        bool any = false;
        for (int m = 0; m < cls.Mounts.Length; m++)
        {
            ref readonly var mr = ref cls.Mounts[m];
            if (mr.Battery < 0 || !cls.Batteries[mr.Battery].Chief)
                continue;
            if (mr.Rounds <= 0 || combat.Mount(slot, m).Rounds > 0)
                return;   // rounds left, or no limit given
            any = true;
        }
        if (!any)
            return;
        for (int l = 0; l < cls.Launchers.Length; l++)
        {
            var st = combat.Launcher(slot, l, cls.Launchers[l], ctx.NowMs);
            if (st.Loaded + st.Spare > 0)
                return;
        }
        GoHome(ctx, ref cap, own, CaptainReason.OutAmmunition);
    }

    /// <summary>Out of the fight, each second: away from the nearest enemy his navy holds in sight within
    /// <see cref="SimSettings.FightCompareM"/>, else for her home (great circle; <see cref="Homes"/>: her side's, or an
    /// aim's zone), at all she can make; stopped within <see cref="SimSettings.HomeRadiusM"/> of it (a zone's own). With no home and nobody near he keeps his course.
    /// His judgement of her speed (docs/battle/loss-stock-take.md): with an enemy near she runs, whatever damage control asks;
    /// with nobody near he keeps to what it asks and eases her for her water (<see cref="ShipCondition.EaseKn"/>).</summary>
    void HomeThink(in AiContext ctx, ref Captain cap, ShipState own, int slot)
    {
        var s = ctx.Settings;
        double flank = own.Handling.Class.Motion.MaxSpeedKn;
        if (Nearest(ctx, own, s.FightCompareM, out var t) != 0)
        {
            HoldSpeed(ctx, ref cap, own.Entity, true);
            var (course, kn) = (Escape(ctx, own, t), Behaviours.Run(own, t).SpeedKn);
            Give(ctx, own, Evade(ctx, own, slot, course, attackRun: false), kn);
            CoverRetreat(ctx, ref cap, own, slot, near: true);
            return;
        }
        CoverRetreat(ctx, ref cap, own, slot, near: false);   // out of touch: no more smoke
        HoldSpeed(ctx, ref cap, own.Entity, false);
        var k = ctx.Ships.Combat.Condition(slot);
        flank = Math.Min(flank, Math.Min(k.EaseKn, k.SafeSpeedKn));
        if (homes.Of(own.Side, own.Entity, s.HomeRadiusM) is not var (home, there))
        {
            if (own.SpeedOrderKn > flank)
                ctx.Helm.Speed(own.Entity, flank);   // her course as it is: he only eases her
            return;
        }
        if (Earth.Distance(own.Position, home) <= there)
        {
            if (own.SpeedOrderKn != 0)
                Give(ctx, own, own.CourseOrderDeg, 0);
            cap.Reason = CaptainReason.Home;
            return;
        }
        Give(ctx, own, Earth.Bearing(own.Position, home), flank);
    }

    /// <summary>His order to hold her speed whatever damage control asks, given or taken back once.</summary>
    void HoldSpeed(in AiContext ctx, ref Captain cap, int entity, bool on)
    {
        if (cap.SpeedHeld == on)
            return;
        cap.SpeedHeld = on;
        ctx.Issue(DamageSystem.HoldSpeed(entity, on));
    }

    /// <summary>A cripple's way out (docs/battle/balance.md BL5: "a bit more sneaky"): away from every enemy her navy holds
    /// about her, each by its bearing weighted by the inverse square of its range (the nearest most, but not one alone:
    /// running from him straight at another is what she mustn't do), bent toward home as the nearest falls back past
    /// <see cref="SimSettings.CrippleHomeFreeM"/>, fully home at twice it; her own speed and her smoke do the rest.</summary>
    double Escape(in AiContext ctx, ShipState own, in Sighting nearest) => Escape(ctx, own, nearest.Position);

    /// <summary>The way out from the nearest enemy at <paramref name="nearestAt"/> (<see cref="Escape(in AiContext, ShipState, in Sighting)"/>):
    /// a withdrawing unit's too (docs/battle/aims.md A2), whose guide it's asked of.</summary>
    internal double Escape(in AiContext ctx, ShipState own, Vec3d nearestAt)
    {
        var s = ctx.Settings;
        var p = own.Position;
        var away = new Vec3d();
        var pic = ctx.World.Sightings.Of(own.Side);
        if (pic != null)
            foreach (int i in seen.Near(ctx.World, own.Side, p, s.FightCompareM))
            {
                var q = seen.Position(own.Side, i);
                if (!Opens(ctx, own, pic[i], q))
                    continue;
                var d = p - q;
                double r2 = Math.Max(d.LengthSquared, 1e4);
                away += d * (1 / (r2 * Math.Sqrt(r2)));   // its unit bearing over its range squared
            }
        if (away.LengthSquared == 0)
            away = p - nearestAt;
        var up = p.Normalized();
        away -= up * Vec3d.Dot(away, up);
        away = away.Normalized();
        if (homes.Of(own.Side, own.Entity, s.HomeRadiusM)?.At is { } home)
        {
            double free = Math.Clamp((Earth.Distance(p, nearestAt) - s.CrippleHomeFreeM) / s.CrippleHomeFreeM, 0, 1);
            var toward = Earth.Forward(p, Earth.Bearing(p, home));
            // toward home only as far as it doesn't take her back at them
            if (Vec3d.Dot(toward, away) > 0 || free >= 1)
                away = (away * (1 - free) + toward * free).Normalized();
        }
        return Earth.Bearing(p, p + away * 1000);
    }

    /// <summary>A ship going home covers her retreat (docs/battle/balance.md BL2b; the user: any ship may): under fire, with an
    /// enemy near, she makes funnel smoke (the smoke field: as much as her plant gives), and keeps it while one is near;
    /// out of touch, home or given another order she stops what she started. Smoke made by another's order isn't his to
    /// stop, nor does he start it then.</summary>
    void CoverRetreat(in AiContext ctx, ref Captain cap, ShipState own, int slot, bool near)
    {
        bool want = near && (cap.SmokeMade || FiredUpon(ctx.Ships, own, slot));
        if (want == cap.SmokeMade || want && ctx.World.Smoke.Screening(own.Entity))
            return;
        cap.SmokeMade = want;
        ctx.Issue(SmokeSystem.MakeSmoke(own.Entity, want));
    }

    /// <summary>A torpedo seen coming at her (doctrine's TorpedoEvasion: comb): she turns parallel to its track, at the
    /// speed rung, until <see cref="SimSettings.TorpedoCombAfterS"/> after it's past (her behaviour waits); then a plain
    /// course order is given back, and a behaviour steers on. Under the conn (hers, or her line's: docs/battle/command.md
    /// "The conn") she doesn't: her lookouts report the track's side (<see cref="Captain.Tracks"/>, the map's ticker),
    /// whatever doctrine says, and the helm is the player's.</summary>
    void Comb(in AiContext ctx, ref Captain cap, ShipState own)
    {
        long now = ctx.NowMs;
        bool conned = Conned(cap, own.Entity);
        if (conned && cap.HeldUntilMs != 0)
            (cap.HeldUntilMs, cap.Reason) = (0, cap.Reason == cap.HeldFor ? CaptainReason.None : cap.Reason);   // her line's conn taken: her station again
        if (cap.HeldUntilMs != 0 && now >= cap.HeldUntilMs)
        {
            cap.HeldUntilMs = 0;
            if (cap.Reason == cap.HeldFor)
                cap.Reason = CaptainReason.None;
            if (cap.Order is CaptainOrder.Course or CaptainOrder.None)
                ctx.Helm.Course(own.Entity, Rest(cap).HeldBackDeg);
            else if (cap.Order == CaptainOrder.Route)
                ctx.Helm.ResumeRoute(own.Entity);   // the comb's course took the helm off it for the moment
        }
        bool combs = (TorpedoEvasion)doctrine.Of(own.Entity, own.Side, DoctrineField.TorpedoEvasion) == TorpedoEvasion.Comb;
        if (!conned && !combs || !torpedoWatch.Threat(ctx, own, out double comb, out double past, out double fromDeg))
        {
            cap.Tracks = 0;
            return;
        }
        if (conned)
        {
            double off = fromDeg - own.HeadingDeg;
            cap.Tracks = off - 360 * Math.Round(off / 360) >= 0 ? (sbyte)1 : (sbyte)-1;
            return;
        }
        cap.Tracks = 0;
        if (cap.HeldUntilMs == 0)
            Rest(cap).HeldBackDeg = own.CourseOrderDeg;
        if (cap.Reason == CaptainReason.Lit)
            cap.Reason = CaptainReason.None;   // a torpedo before a light
        (cap.HeldDeg, cap.HeldUntilMs, cap.HeldFor) = (comb, now + (long)((past + ctx.Settings.TorpedoCombAfterS) * 1000), CaptainReason.Combing);
        if (cap.Reason == CaptainReason.None)
            cap.Reason = CaptainReason.Combing;
        Give(ctx, own, comb, own.SpeedOrderKn);
    }

    /// <summary>The course a ship under fire steers for one she wants (docs/battle/command.md 5.1a; the evasion research's
    /// styles): doctrine's zigzag, legs of <see cref="DoctrineField.EvadeLegS"/> either side by
    /// <see cref="DoctrineField.EvadeDeg"/>, each ship on her own phase. A running ship evades fire from beyond
    /// <see cref="DoctrineField.EvadeBeyondM"/> only; a torpedo craft on her attack whatever the range.</summary>
    double Evade(in AiContext ctx, ShipState own, int slot, double course, bool attackRun)
    {
        double near = NearestFireM(ctx.Ships, slot);
        if (near == 0 || (Evasion)doctrine.Of(own.Entity, own.Side, DoctrineField.Evasion) != Evasion.Zigzag)
            return course;
        if (!attackRun && near < doctrine.Of(own.Entity, own.Side, DoctrineField.EvadeBeyondM))
            return course;
        if (own.Tier == ClockTier.Coarse)
        {
            // his think comes once a minute: his legs at their own ends, steered from this base until it comes (WatchTracks)
            ref var cap = ref Get(own.Entity);
            (Rest(cap).ZigBaseDeg, Rest(cap).ZigNextMs, Rest(cap).ZigThinkMs) = (course, LegEndMs(ctx, own), ctx.NowMs);
        }
        return Leg(ctx, own, course);
    }

    /// <summary>The zigzag's course on the leg the moment falls in: doctrine's legs either side of the course, each ship on
    /// her own phase.</summary>
    double Leg(in AiContext ctx, ShipState own, double course)
    {
        long leg = LegMs(own);
        long phase = own.Entity * 7_919L % leg;   // not every ship on the same leg
        double swing = doctrine.Of(own.Entity, own.Side, DoctrineField.EvadeDeg);
        return ((ctx.NowMs + phase) / leg % 2 == 0 ? course + swing : course - swing + 360) % 360;
    }

    long LegMs(ShipState own) => Math.Max(1, (long)(doctrine.Of(own.Entity, own.Side, DoctrineField.EvadeLegS) * 1000));

    /// <summary>When the zigzag's leg she's on ends, ms.</summary>
    long LegEndMs(in AiContext ctx, ShipState own)
    {
        long leg = LegMs(own), phase = own.Entity * 7_919L % leg;
        return ((ctx.NowMs + phase) / leg + 1) * leg - phase;
    }

    /// <summary>The nearest contact his navy holds in sight within a radius, as a sighting; 0 if none.</summary>
    int Nearest(in AiContext ctx, ShipState own, double radiusM, out Sighting t)
    {
        var p = own.Position;
        int best = -1;
        double bestD = double.MaxValue;
        foreach (int i in seen.Near(ctx.World, own.Side, p, radiusM))
        {
            double d = (seen.Position(own.Side, i) - p).LengthSquared;
            if (d < bestD)
                (best, bestD) = (i, d);
        }
        if (best < 0)
        {
            t = default;
            return 0;
        }
        var q = seen.Position(own.Side, best);
        var v = seen.Velocity(own.Side, best);
        double speed = v.Length;
        int entity = ctx.World.Sightings.Of(own.Side)![best].Entity;
        t = new Sighting(entity, q, speed > 1e-6 ? v * (1 / speed) : Earth.Forward(q, 0), speed, ctx.NowMs);
        return entity;
    }

    /// <summary>The captain's call between his station and his guns (docs/battle/balance.md BL1q; the user, 2026-11-01:
    /// "it should be a captain's decision if they want to fire for effect or turn"): while his chief battery fires for
    /// effect, a correction to his station of under <see cref="SimSettings.SteadyForGunsDeg"/> isn't steered; he holds his
    /// course for the guns and keeps station on his revolutions, as the record's ships did. A bigger one (the line turning,
    /// his offset grown past it) he steers as ordered.</summary>
    static double SteadyForTheGuns(in AiContext ctx, in ShipState own, int slot, double course)
    {
        int chief = ChiefBattery(own.Handling.Class);
        if (chief < 0 || !ctx.Ships.Combat.FiresForEffect(slot, chief))
            return course;
        double off = ((course - own.HeadingDeg) % 360 + 360) % 360;
        return Math.Min(off, 360 - off) < ctx.Settings.SteadyForGunsDeg ? own.HeadingDeg : course;
    }

    /// <summary>A class's heaviest chief battery (<see cref="BatteryRow.Chief"/>: its main, else its heaviest guns), -1 for none.</summary>
    static int ChiefBattery(ShipClass cls)
    {
        int best = -1;
        for (int b = 0; b < cls.Batteries.Length; b++)
            if (cls.Batteries[b].Chief && (best < 0 || cls.Batteries[b].CalibreMm > cls.Batteries[best].CalibreMm))
                best = b;
        return best;
    }
}
