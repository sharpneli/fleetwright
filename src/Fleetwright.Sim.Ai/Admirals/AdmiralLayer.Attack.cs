using Fleetwright.Sim.Ai.Captains;
using Fleetwright.Sim.Ai.Knowledge;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;

namespace Fleetwright.Sim.Ai.Admirals;

/// <summary>Where a flotilla's attack stands (docs/battle/command.md 5.1b).</summary>
public enum AttackPhase : byte
{
    None,

    /// <summary>Gaining a position ahead of the target's beam.</summary>
    Gain,

    /// <summary>Running in together, torpedoes held for the signal.</summary>
    Run,

    /// <summary>The signal made: every boat fires as her tubes bear, for <see cref="SimSettings.AttackFireS"/>.</summary>
    Fire,

    /// <summary>Fired, and turned away.</summary>
    Away,
}

/// <summary>The flotilla's attack (docs/battle/command.md 5.1b): a squadron with torpedoes that's told to Attack, or
/// fights with doctrine's TorpedoAttack "together", its guide's torpedoes its better weapon there and its matchup has
/// the attack worth making (5.1g; docs/battle/admirals-orders.md O7c), attacks as one
/// under its admiral, each boat's torpedoes held for his signal. It gains a point <see cref="SimSettings.AttackGainDeg"/> off the target's bow, on its side of him
/// (in the dark, on the side that has him against the brighter sky: <see cref="DarkSide"/>, docs/battle/night.md Q7), at
/// <see cref="SimSettings.AttackGainShare"/> of its torpedoes' fast range, at full speed; runs in from there (its guide
/// fighting the target, the boats on station about him); fires every boat's spread on one signal when the guide's run is
/// within <see cref="SimSettings.TorpedoFireShare"/> of the fast range; runs from the target for
/// <see cref="SimSettings.TorpedoTurnAwayMs"/>; and attacks again while any boat has torpedoes, then fights with its
/// guns. Past doctrine's AttackBreakOffShare of its boats gone from its line it's beaten off, and runs; so does one taken
/// up by doctrine whose matchup, judged again each think before the signal, falls under its bar by
/// <see cref="SimSettings.CommanderMarginShare"/> (docs/battle/balance.md BL5). A boat alone, or a
/// flotilla by doctrine's "alone", attacks as 4.6 has it, each captain on his own.</summary>
public sealed partial class AdmiralLayer
{
    /// <summary>Where a group's attack stands, on whom, and on which side of his bow (1 starboard, -1 port; 0 none).</summary>
    public (AttackPhase Phase, int Target, int Side) AttackOf(int groupId) =>
        Find(groupId) is int i and >= 0 ? (admirals[i].Attack, admirals[i].AttackTarget, admirals[i].AttackSide) : (AttackPhase.None, 0, 0);

    /// <summary>Whether a group is on an order of long shots, its spread still to go (docs/battle/torpedo-use.md TU7).</summary>
    public bool LongShotsOf(int groupId) => Find(groupId) is int i and >= 0 && admirals[i].AttackFar;

    /// <summary>Whether a group's attack was ordered (an Attack order: the player's, or a layer above's) rather than taken up
    /// by doctrine (tools: docs/battle/torpedo-use.md TU0).</summary>
    public bool AttackOrderedOf(int groupId) => Find(groupId) is int i and >= 0 && admirals[i].AttackOrdered;

    /// <summary>The side of a target's bow a flotilla attacks from in the dark (docs/battle/night.md Q7: from the dark side),
    /// 1 starboard, -1 port, 0 if neither is better: the one whose gain point (<see cref="SimSettings.AttackGainDeg"/> off his
    /// bow) has him against the moon's path, else against a twilight sky <see cref="SimSettings.AttackSkyRatio"/> times as
    /// bright as the other's or more; the boats there have the darker sky behind them as he looks at them.</summary>
    public static int DarkSide(in NightSky sky, double targetHeadingDeg, SimSettings s)
    {
        double port = targetHeadingDeg - s.AttackGainDeg + 180, starboard = targetHeadingDeg + s.AttackGainDeg + 180;
        bool moonPort = MoonBehind(sky, port, s), moonStarboard = MoonBehind(sky, starboard, s);
        if (moonPort != moonStarboard)
            return moonStarboard ? 1 : -1;
        double p = sky.Toward(port), b = sky.Toward(starboard);
        return b >= s.AttackSkyRatio * p ? 1 : p >= s.AttackSkyRatio * b ? -1 : 0;
    }

    static bool MoonBehind(in NightSky sky, double bearingDeg, SimSettings s) =>
        sky.MoonSilhouette > 0 && Math.Abs(Wrap180(bearingDeg - sky.MoonBearingDeg)) <= s.SightSilhouetteArcDeg;

    bool AttackStep(in AiContext ctx, GroupSystem.Group g, Admiral a, int lead)
    {
        var ships = ctx.Ships;
        var guide = ships[lead];
        bool together = a.AttackOrdered || (TorpedoAttack)doctrine.OfGroup(g, guide.Side, DoctrineField.TorpedoAttack) == TorpedoAttack.Together;
        if (g.IsForce)
            return false;   // a force told to attack hands it to its groups (AttackHanded)
        if (a.Order != CaptainOrder.Fight || !together || !AnyTorpedoes(ctx, g))
        {
            if (a.Attack != AttackPhase.None || a.AttackOrdered && a.Order == CaptainOrder.Fight)
                StopAttack(ctx, g, a);
            return false;
        }
        // taken up by doctrine (not ordered), an attack is begun only if its guide's torpedoes are her better weapon there
        // (O7c) and its matchup has it worth making (docs/battle/command.md 5.1g: it presses in when its numbers saturate
        // the defence); once begun it's seen through
        var call = Judge.Told(ctx, guide);   // his unit's, as its head last told it
        if (!a.AttackOrdered && a.Attack == AttackPhase.None &&
            !(call.Any && (call.Result.Terms.Style & MatchupStyle.AttackByA) != 0 && call.Result.Confidence >= Judge.Bars(guide.Entity, guide.Side).Accept &&
              Judge.Attacks(ctx, guide)))
            return false;
        var s = ctx.Settings;
        long now = ctx.NowMs;
        var to = GuideUnit(g);
        var o = ctx.Orders;
        const OrderSource Up = OrderSource.Superior;

        // taken up by doctrine, it's judged again as it goes (docs/battle/balance.md BL5, proposal 1): under the bar by the
        // commander's margin before the signal (what's come up since it began), it's given up as if beaten off; one ordered
        // is seen through, whoever ordered it judged
        bool outmatched = !a.AttackOrdered && a.Attack is AttackPhase.Gain or AttackPhase.Run && call.Any &&
                          call.Result.Confidence < Judge.Bars(guide.Entity, guide.Side).Accept / (1 + ctx.Settings.CommanderMarginShare);
        if (a.Attack != AttackPhase.None && (outmatched || g.Line.Count < a.AttackShips * (1 - doctrine.OfGroup(g, guide.Side, DoctrineField.AttackBreakOffShare)) - 1e-9))
        {
            // beaten off: away from the target, the attack given up
            int from = a.AttackTarget;
            StopAttack(ctx, g, a);
            (a.Order, a.Target, a.AttackOrdered) = (CaptainOrder.Run, Unit.Ship(from).Id, false);
            ctx.Issue(o.Run(to, Unit.Ship(from), Up));
            return false;
        }

        for (int i = 0; i < g.Line.Count; i++)
            HoldTorpedoes(ctx, g.Line[i], true);   // for the signal

        var pic = ctx.World.Sightings.Of(guide.Side);
        if (a.Attack is AttackPhase.None or AttackPhase.Gain && (!ctx.Picture.TryGet(guide.Side, a.AttackTarget, out _) || pic?.Out(a.AttackTarget) == true))
        {
            // the target: the one ordered while it's held and not seen going down, else the biggest in sight, the nearest first
            int ordered = new Unit(a.Target).Entity;
            a.AttackTarget = ordered != 0 && ctx.Picture.TryGet(guide.Side, ordered, out _) && pic?.Out(ordered) != true ? ordered : Biggest(ctx, guide);
            if (a.AttackTarget == 0)
            {
                a.Attack = AttackPhase.None;
                return false;   // nothing to attack yet: the guide's Fight closes the nearest
            }
            if (a.Attack == AttackPhase.Gain)
                a.AttackMs = now;
        }
        if (!ctx.Picture.TryGet(guide.Side, a.AttackTarget, out var t) || pic?.Out(a.AttackTarget) == true)
        {
            (a.Attack, a.AttackMs) = (AttackPhase.None, now);   // lost, or seen going down: chosen again
            return false;
        }
        // by day the long setting (BL5); long shots (TU7) all of it
        var (range, speed) = a.AttackFar ? CaptainLayer.LongSetting(guide.Handling.Class) : CaptainLayer.AttackSetting(ctx, guide.Handling.Class, t.Position);
        var target = Unit.Ship(a.AttackTarget);
        var guideOrder = captains.Of(guide.Entity).Order;

        if (a.Attack == AttackPhase.None)
        {
            var starboard = Vec3d.Cross(t.Forward, t.Position.Normalized());
            // the attack's first gain: a target lost and another chosen within the boats' turn-away keeps it, a long lull is
            // a new attack
            if (a.AttackStartMs == 0 || now - a.AttackMs > s.TorpedoTurnAwayMs)
                a.AttackStartMs = now;
            (a.Attack, a.AttackMs, a.AttackShips, a.AttackTubes) = (AttackPhase.Gain, now, g.Line.Count, 0);
            a.AttackSide = Vec3d.Dot(guide.Position - t.Position, starboard) >= 0 ? 1 : -1;
            // in the dark, from the side that has him against the brighter sky (docs/battle/night.md Q7)
            var weather = ctx.World.Weather.At(t.Position, ctx.World.Time);
            var sky = NightLight.At(t.Position, ctx.World.Time, weather.Cloud, s);
            if (SightModel.DarkOf(sky.SkyCdM2 * SightModel.LookoutGlass(SightModel.PupilMm(sky.SkyCdM2), s), s).Any &&
                DarkSide(sky, Earth.Heading(t.Position, t.Forward), s) is int dark and not 0)
                a.AttackSide = dark;
        }
        // where the boats are on the target: how far round his bow, and the run their torpedoes would need to meet him
        var rel = guide.Position - t.Position;
        double r = rel.Length;
        double offBow = r > 1 ? Maths.Acos(Math.Clamp(Vec3d.Dot(rel, t.Forward) / r, -1, 1)) * 180 / Math.PI : 0;
        var (q, v, _) = pic!.EstimateAt(pic.IndexOf(a.AttackTarget), now, s);
        double run = TorpedoAim.Intercept(guide.Position, q, v, speed, out _, out double meet) ? meet : double.PositiveInfinity;
        double gain = (a.AttackFar ? s.TorpedoFireShare : s.AttackGainShare) * range;
        // a target seen stopped (at anchor, or dead in the water) has no bow to gain and can't turn away: the boats run in
        // from where they are (Port Arthur's roads, 8 February 1904; docs/battle/night.md Q13). Seen so, as she was last
        // seen (no bow wave, no wake: SeenFlags.Stopped), never from the track's speed: its noise on a ship lying still
        // wanders either side of SeenStoppedKn and points her "bow" anywhere, so the run in read as a stern chase and was
        // given up, and out of sight it can sink to a knot on a ship making 21 (docs/battle/bugs.md, 2026-11-09)
        bool still = pic.IndexOf(a.AttackTarget) is int ti0 and >= 0 && (pic[ti0].Seen & SeenFlags.Stopped) != 0;
        switch (a.Attack)
        {
            case AttackPhase.Gain:
            {
                // gaining bearing out of the enemy's heavy ships' reach (docs/battle/balance.md BL5h; the user: the torpedo
                // attack "is the risky manouver", the run in, not the half hour before it): the point no nearer him than
                // their guns let the boats be, the course bent round any of them it would cross
                if (a.GainSafeMs == 0 || now - a.GainSafeMs >= (long)(s.SafeRangeEveryS * 1000))
                    (a.GainSafeM, a.GainSafeMs) = (SafeRange(ctx, guide, g.GroupId, UnderBigGuns(ctx, g), out _), Math.Max(now, 1));
                double safe = double.IsFinite(a.GainSafeM) ? a.GainSafeM : 0;
                var p = t.Position;
                var f = Earth.Forward(p, Earth.Heading(t.Position, t.Forward) + a.AttackSide * s.AttackGainDeg);
                Earth.Advance(ref p, ref f, Math.Max(gain, safe));
                // the gain's budget runs from the attack's first gain, not this one's (a target chosen again, or a run fallen
                // back to gaining when he turned away, used to start it over: an attack's gain went on for most of an hour)
                if (still || (offBow <= 90 || a.AttackFar) && run <= gain || Earth.Distance(guide.Position, p) < 1_500 || now - a.AttackStartMs > s.AttackGainMaxMs)
                {
                    // ahead of his beam with him in reach of a run in (or there, or no more time): in together
                    (a.Attack, a.AttackMs) = (AttackPhase.Run, now);
                    goto case AttackPhase.Run;
                }
                double course = safe > 0 ? RoundHeavies(ctx, guide, p, safe) : Earth.Bearing(guide.Position, p);
                if (guideOrder != CaptainOrder.Course || Math.Abs(Wrap180(course - guide.CourseOrderDeg)) > s.CaptainCourseDeadbandDeg)
                    ctx.Issue(o.Course(to, course, 0, Up));
                double flank = guide.Handling.Class.Motion.MaxSpeedKn;
                if (guide.SpeedOrderKn < flank - s.CaptainSpeedDeadbandKn && !(captains.SpeedOf(guide.Entity).AskedKn >= flank))
                    ctx.Issue(o.Speed(to, flank, Up));
                break;
            }
            case AttackPhase.Run:
            {
                // in reach, and on a forecast worth a torpedo, as his captains fire by; once one more boat lost would have him
                // beaten off, from wherever one can still get to her: a torpedo taken home or sunk is worth nothing (docs/
                // battle/torpedo-use.md TU6, TU7). Long shots go from as far as the slow setting runs: he was told to (TU7)
                bool lastChance = g.Line.Count < a.AttackShips &&
                                  g.Line.Count - 1 < a.AttackShips * (1 - doctrine.OfGroup(g, guide.Side, DoctrineField.AttackBreakOffShare)) - 1e-9;
                double forecast = pic.IndexOf(a.AttackTarget) is int ai2 and >= 0 ? CaptainLayer.TorpedoForecast(ctx, pic, ai2, guide) : 0;
                bool inReach = run <= s.TorpedoFireShare * range && (a.AttackFar || forecast > 0 && (forecast >= s.TorpedoMinHit || lastChance));
                if (!inReach && offBow > 110 && !still)
                {
                    // he's turned away: abaft his beam, a stern chase; ahead of him again first while the gain's budget lasts,
                    // else the attack's given up
                    if (now - a.AttackStartMs <= s.AttackGainMaxMs)
                        (a.Attack, a.AttackMs) = (AttackPhase.Gain, now);
                    else
                    {
                        (a.Attack, a.AttackMs) = (AttackPhase.Away, now);
                        ctx.Issue(o.Run(to, target, Up));
                    }
                    break;
                }
                // the signal will turn the flotilla together through 8 points away from his path: the tubes trained out
                // on the beam that turn puts toward him, as they run in (else they swing round after it, too late)
                var starboard = Vec3d.Cross(guide.Forward, guide.Position.Normalized());
                int turn = Vec3d.Dot(t.Forward, starboard) > 0 ? -90 : 90;
                if (a.AttackTubes != -turn)
                {
                    a.AttackTubes = -turn;
                    for (int i = 0; i < g.Line.Count; i++)
                        ctx.Issue(TorpedoSystem.Train(g.Line[i], a.AttackTubes));
                }
                if (inReach && a.AttackFar)
                {
                    // long shots (TU7): he isn't running in, so only as much of a turn as brings the aim on the beam, the
                    // nearer way, and each boat fires as hers bear, on either side
                    double aim = TorpedoAim.Intercept(guide.Position, q, v, speed, out double at, out _) ? at : Earth.Bearing(guide.Position, q);
                    double right = Wrap180(aim + 90 - guide.HeadingDeg), left = Wrap180(aim - 90 - guide.HeadingDeg);
                    double by = Math.Abs(right) <= Math.Abs(left) ? right : left;
                    (a.Attack, a.AttackMs) = (AttackPhase.Fire, now);
                    Signal(ctx, g, a.AttackTarget, now, 0, anyhow: true);
                    if (Math.Abs(by) <= s.ManoeuvreDoneDeg)
                        break;
                    StartTurn(ctx, g, a, by, rearFirst: false, keep: true);
                    return true;
                }
                if (inReach)
                {
                    // the signal: turn together, the beam tubes to bear and every track clear of the line (square to the
                    // line of sight now); each boat fires as hers bear
                    (a.Attack, a.AttackMs) = (AttackPhase.Fire, now);
                    StartTurn(ctx, g, a, turn, rearFirst: false, keep: true);
                    Signal(ctx, g, a.AttackTarget, now, a.AttackTubes, anyhow: lastChance);
                    return true;
                }
                if (still)
                    (a.AttackMs, a.AttackStartMs) = (now, now);   // one seen stopped can't keep out of reach: the budgets run from when he could
                if (now - (a.AttackFar ? a.AttackStartMs : a.AttackMs) > s.AttackGainMaxMs)
                {
                    (a.Attack, a.AttackMs) = (AttackPhase.Away, now);   // never in reach: given up, away
                    ctx.Issue(o.Run(to, target, Up));
                    break;
                }
                // in together, bow on, on the course that meets him
                double kn = guide.Handling.Class.Motion.MaxSpeedKn;
                double toward = TorpedoAim.Intercept(guide.Position, q, v, kn * Handling.MsPerKnot, out double c, out _) ? c : Earth.Bearing(guide.Position, q);
                if (guideOrder != CaptainOrder.Course || Math.Abs(Wrap180(toward - guide.CourseOrderDeg)) > s.CaptainCourseDeadbandDeg)
                    ctx.Issue(o.Course(to, toward, 0, Up));
                if (guide.SpeedOrderKn < kn - s.CaptainSpeedDeadbandKn && !(captains.SpeedOf(guide.Entity).AskedKn >= kn))
                    ctx.Issue(o.Speed(to, kn, Up));
                break;
            }
            case AttackPhase.Fire when a.AttackFar:
            {
                // until every boat's spread has gone, or she's had her time; none gone, from the start
                int left = 0, gone = 0;
                for (int i = 0; i < g.Line.Count; i++)
                    if (ctx.Ships.SlotOf(g.Line[i]) is int bs and >= 0)
                        if (CaptainLayer.FiredSince(ctx, bs, a.AttackMs))
                            gone++;
                        else if (CaptainLayer.TorpedoesLeft(ctx, ctx.Ships[bs], bs))
                            left++;
                if (left > 0 && now - a.AttackMs < s.TorpedoTurnAwayMs)
                    break;
                Signal(ctx, g, 0, now, 0);
                if (gone > 0)
                {
                    EndFar(ctx, g, a, to);   // one spread, and away
                    return false;
                }
                (a.Attack, a.AttackMs) = (AttackPhase.Run, now);
                break;
            }
            case AttackPhase.Fire:
                if (now - a.AttackMs >= (long)(s.AttackFireS * 1000))
                {
                    (a.Attack, a.AttackMs) = (AttackPhase.Away, now);
                    Signal(ctx, g, 0, now, 0);   // its time up: the signal down
                    ctx.Issue(o.Run(to, target, Up));
                }
                break;
            case AttackPhase.Away:
                if (guideOrder != CaptainOrder.Run)
                    ctx.Issue(o.Run(to, target, Up));
                if (a.AttackFar)
                {
                    EndFar(ctx, g, a, to);   // never got in reach: through with it
                    return false;
                }
                if (now - a.AttackMs >= s.TorpedoTurnAwayMs)
                    (a.Attack, a.AttackStartMs) = (AttackPhase.None, 0);   // and in again, from a new position, while there are torpedoes: a new attack
                break;
        }
        return false;
    }

    /// <summary>A course from a guide to a point round the enemy's heavy ships in sight (BL5h; those his boats would attack
    /// rather than fight, by the matchup: docs/battle/allocation.md AL7c): straight unless it would come
    /// within <paramref name="safeM"/> of one; then along the tangent of the first such circle, the side nearer the course
    /// to the point; from inside one, out of it and round toward the point.</summary>
    double RoundHeavies(in AiContext ctx, ShipState guide, Vec3d to, double safeM)
    {
        var pic = ctx.World.Sightings.Of(guide.Side);
        var at = guide.Position;
        double straight = Earth.Bearing(at, to), along = (to - at).Length;
        if (pic == null || along < 1)
            return straight;
        var dir = (to - at) * (1 / along);
        var boat = Judge.Matchups.Profile(ctx.World, guide.Handling.Class);
        double first = double.PositiveInfinity;
        Vec3d? circle = null;
        foreach (int i in seen.Near(ctx.World, guide.Side, at, ctx.Settings.FightCompareM))
        {
            if (pic[i].Out || Judge.AttackerShare(ctx.World, pic[i], boat, guide.Side, theyAttack: false) < 0.5)
                continue;   // not a ship his boats attack rather than fight (AL7c): not one to go round
            var q = seen.Position(guide.Side, i);
            var rel = q - at;
            double ahead = Vec3d.Dot(rel, dir), d = rel.Length;
            double off = (rel - dir * ahead).Length;
            bool crosses = d < safeM || ahead > 0 && ahead < along + safeM && off < safeM;
            if (crosses && ahead < first)
                (first, circle) = (ahead, q);
        }
        if (circle is not { } c)
            return straight;
        double toward = Earth.Bearing(at, c), dist = (c - at).Length;
        if (dist <= safeM)
        {
            // inside his reach: out of it, round toward the point
            double outward = Earth.Bearing(c, at);
            return Math.Abs(Wrap180(outward + 60 - straight)) < Math.Abs(Wrap180(outward - 60 - straight)) ? outward + 60 : outward - 60;
        }
        double half = Maths.Asin(safeM / dist) * 180 / Math.PI;
        double left = toward - half, right = toward + half;
        return Math.Abs(Wrap180(left - straight)) <= Math.Abs(Wrap180(right - straight)) ? (left + 360) % 360 : right % 360;
    }

    /// <summary>The signal made, or taken down (target 0), to each boat of the line: each fires her spread at the target
    /// as her tubes bear, once (<see cref="CaptainLayer.Signal"/>), until it comes down.</summary>
    static void Signal(in AiContext ctx, GroupSystem.Group g, int target, long madeMs, double tubesDeg, bool anyhow = false)
    {
        for (int i = 0; i < g.Line.Count; i++)
            ctx.Issue(ctx.Orders.TorpedoSignal(g.Line[i], target, madeMs, tubesDeg, anyhow));
    }

    /// <summary>A boat's torpedoes held for the signal, or hers again (its signal down with them), unless they are so.</summary>
    void HoldTorpedoes(in AiContext ctx, int ship, bool held)
    {
        if (captains.TorpedoesHeld(ship) != held || !held && captains.SignalOf(ship) != 0)
            ctx.Issue(ctx.Orders.TorpedoHold(ship, held));
    }

    /// <summary>Long shots over (docs/battle/torpedo-use.md TU7): away from him, their torpedoes the boats' own again.</summary>
    void EndFar(in AiContext ctx, GroupSystem.Group g, Admiral a, Unit to)
    {
        int from = a.AttackTarget;
        StopAttack(ctx, g, a);
        (a.Order, a.Target, a.AttackFarDone) = (CaptainOrder.Run, Unit.Ship(from).Id, true);
        ctx.Issue(ctx.Orders.Run(to, Unit.Ship(from), OrderSource.Superior));
    }

    /// <summary>The attack over (done, given up, or no longer the order): the boats' torpedoes their own again, and the
    /// guide handed his order afresh (Fight: the guns now).</summary>
    void StopAttack(in AiContext ctx, GroupSystem.Group g, Admiral a)
    {
        (a.Attack, a.AttackTarget, a.AttackOrdered, a.AttackTubes, a.AttackStartMs, a.AttackFar) = (AttackPhase.None, 0, false, 0, 0, false);
        for (int i = 0; i < g.Line.Count; i++)
            HoldTorpedoes(ctx, g.Line[i], false);
        if (GuideUnit(g) is { Id: not 0 } to)
        {
            a.HandedTo = 0;
            HandOver(ctx, a, to);
        }
    }

    /// <summary>Whether any boat of a group's line (down the tree) still has a torpedo in a launcher that works.</summary>
    internal static bool AnyTorpedoes(in AiContext ctx, GroupSystem.Group g)
    {
        for (int i = 0; i < g.Line.Count; i++)
            if (g.IsForce ? ctx.World.Groups.Get(g.Line[i]) is { } sub && AnyTorpedoes(ctx, sub)
                : ctx.Ships.SlotOf(g.Line[i]) is int slot and >= 0 && CaptainLayer.TorpedoesLeft(ctx, ctx.Ships[slot], slot))
                return true;
        return false;
    }

    /// <summary>A group of a force told to attack (the i-th of its line, past its guide, which has it handed over): the
    /// attack handed down (docs/battle/admirals-orders.md O7b), so each squadron attacks as one under its own admiral, once
    /// the enemy's in sight, if its guide's torpedoes are her better weapon against him (O7c); one whose aren't, or with
    /// none, is through. One through with its attack (its torpedoes spent, or beaten off) is through for this order: back
    /// on its station in the force, as a squadron sent in alone is called back to its screen. False if the force isn't
    /// attacking, or the group's through or waiting for the enemy in sight: it keeps its station.</summary>
    bool AttackHanded(in AiContext ctx, GroupSystem.Group g, Admiral a, int i)
    {
        if (!g.IsForce || a.Order != CaptainOrder.Fight || !a.AttackOrdered)
            return false;
        int member = g.Line[i];
        for (int k = 0; k < a.AttackDoneCount; k++)
            if (a.AttackDone[k] == member)
                return false;
        int mi = Find(member);
        bool ran = mi >= 0 && admirals[mi] is { Whose: Whose.Superior, Order: CaptainOrder.Run };
        bool fired = ran && a.AttackFar && admirals[mi].AttackFarDone, beaten = ran && !fired;   // long shots over: through, not beaten off
        bool at = Find(member) is int ai and >= 0 && admirals[ai] is { Whose: Whose.Superior, Order: CaptainOrder.Fight, AttackOrdered: true };
        bool no = false;
        if (!ran && !at && !a.AttackFar && groups.Get(member) is { } msub && ctx.Ships.SlotOf(groups.GuideShip(msub)) is int gs and >= 0)
        {
            var mg = ctx.Ships[gs];
            if (!Judge.Told(ctx, mg).Any)
                return false;   // the enemy not in sight yet: judged when he is
            no = !Judge.Attacks(ctx, mg);
        }
        if (beaten || fired || no || groups.Get(member) is not { } sub || !AnyTorpedoes(ctx, sub))
        {
            if (a.AttackDoneCount == a.AttackDone.Length)
            {
                ref var r = ref rows[a.GroupId];
                ints.Grow(ref r.AttackDoneAt, ref r.AttackDoneRoom, 2 * r.AttackDoneRoom);
            }
            a.AttackDone[a.AttackDoneCount++] = member;
            a.AttackBeaten |= beaten;
            return false;
        }
        if (at)
            return true;   // at it
        var (of, at0) = (Unit.Group(member), new Unit(a.Target).Entity);
        ctx.Issue(a.AttackFar ? ctx.Orders.LongShots(of, at0, OrderSource.Superior) : ctx.Orders.Attack(of, at0, OrderSource.Superior));
        return true;
    }

    /// <summary>Whether a group's attack is over, and whether it was beaten off: a squadron's when it runs from the target
    /// (beaten off) or has no torpedoes left; a force's when its guide group's is and every other group of it is through
    /// with its own (<see cref="AttackHanded"/>).</summary>
    internal (bool Over, bool BeatenOff) AttackOver(in AiContext ctx, GroupSystem.Group g)
    {
        if (!g.IsForce)
            return Find(g.GroupId) is int oi and >= 0 && admirals[oi].AttackFarDone ? (true, false) : Of(g.GroupId).Order == CaptainOrder.Run ? (true, true) : (!AnyTorpedoes(ctx, g), false);
        if (g.Line.Count == 0 || groups.Get(g.Line[0]) is not { } guide)
            return (true, false);
        var (over, beaten) = AttackOver(ctx, guide);
        if (!over)
            return (false, false);
        Admiral? his = Find(g.GroupId) is int fi and >= 0 ? admirals[fi] : null;
        for (int i = 1; i < g.Line.Count; i++)
        {
            bool done = groups.Get(g.Line[i]) is not { } sub || !AnyTorpedoes(ctx, sub);
            for (int k = 0; his is { } a && k < a.AttackDoneCount && !done; k++)
                done = a.AttackDone[k] == g.Line[i];
            if (!done)
                return (false, false);
        }
        return (true, beaten || his?.AttackBeaten == true);
    }

    /// <summary>The contact torpedoes are for: the biggest in sight within <see cref="SimSettings.FightCompareM"/>, by her
    /// size as the matchup takes her (docs/battle/allocation.md AL7c: her range counting longer by
    /// <see cref="CaptainLayer.TorpedoSized"/> for each step under a capital ship); 0 if none.</summary>
    int Biggest(in AiContext ctx, ShipState guide)
    {
        var pic = ctx.World.Sightings.Of(guide.Side);
        if (pic == null)
            return 0;
        int best = 0;
        double bestBy = double.MaxValue;
        foreach (int i in seen.Near(ctx.World, guide.Side, guide.Position, ctx.Settings.FightCompareM))
        {
            double size = SizeRank.Of(SizeRank.TonnageOf(ctx.World, Judge.Matchups, guide.Side, pic[i]), ctx.World.Types.ReferenceT, ctx.Settings);
            double by = (seen.Position(guide.Side, i) - guide.Position).Length * CaptainLayer.TorpedoSized(ctx.Settings, size);
            if (by < bestBy)
                (best, bestBy) = (pic[i].Entity, by);
        }
        return best;
    }
}
