using Fleetwright.Sim.Ai;
using Fleetwright.Sim.Ai.Captains;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;
using Fleetwright.Sim.Ships;
using Xunit.Abstractions;

namespace Fleetwright.Sim.Tests;

/// <summary>Falling out (docs/battle/command.md 5.1a): a ship past doctrine's fall-out leaves her line, which closes up
/// behind her, and goes home (away from the enemy in sight, then for her side's home), with her reason on the snapshot;
/// a ship whose doctrine never falls out stays.</summary>
public class FallOutTests(ITestOutputHelper output)
{
    static readonly WorldTime Start = WorldTime.FromUtc(1916, 5, 31, 14);
    static readonly SimSettings Settings = SimSettings.Load(Path.Combine(Fleet.Repo, "Content", "Sim", "settings.json"));

    /// <summary>Two light cruisers of side 0 in a column steaming north, an enemy one 12 km east of them steaming north.</summary>
    static (World W, AiSystem Ai, int Group) Make()
    {
        var w = new World(Start, 7, Settings);
        var ai = new AiSystem(w);
        w.Apply(Command.SetWeather(25_000));
        int c = w.Ships.AddClass(Fleet.Get("light_cruiser").Class!);
        w.Apply(ShipSystem.Spawn(c, 56.0, 4.0, 0, 15, 0));
        w.Apply(ShipSystem.Spawn(c, 55.995, 4.0, 0, 15, 0));
        w.Apply(ShipSystem.Spawn(c, 56.0, 4.195, 0, 15, 1));
        w.Apply(GroupSystem.Create(1));
        w.Apply(GroupSystem.Add(w.Groups.Of(1)!.Value.GroupId, 2));
        int g = w.Groups.Of(1)!.Value.GroupId;
        w.Apply(ai.Orders.Course(Unit.Group(g), 0));
        w.Apply(ai.Orders.Speed(Unit.Group(g), 15));
        return (w, ai, g);
    }

    static ShipState Ship(World w, int e) => w.Ships.Store[w.Ships.Store.SlotOf(e)];

    [Fact]
    public void A_ship_past_doctrines_fall_out_leaves_the_line_and_runs_from_the_enemy_then_home()
    {
        var (w, ai, g) = Make();
        w.Apply(ai.Orders.SideDoctrine(0, DoctrineField.FallOutGunsShare, 1.01));   // any damage at all
        w.Apply(ai.Orders.Home(0, 57.0, 3.0));
        // the enemy holds her fire: a hit on the other ship would put her out too (any damage), and the test is of falling
        // out, not of the enemy's shooting (which since the short-range bug hunt of 2026-10-18 hits at 12 km in minutes)
        w.Apply(ai.Orders.HoldFire(Unit.Ship(3)));
        w.AdvanceTo(w.Time + 60_000);
        w.Apply(DamageSystem.SideHole(1, HoleAt.Mid, 0, 3, 0.01));   // a scratch above the waterline: damaged, nothing lost
        w.AdvanceTo(w.Time + 5_000);
        Assert.Null(w.Groups.Of(1));
        Assert.Equal(new[] { 2 }, w.Groups.Get(g)!.Value.Line.ToArray());   // the line closed up: the other ship guides it
        Assert.Equal(CaptainOrder.Home, ai.Captains.Of(1).Order);
        Assert.Equal(CaptainReason.OutGuns, ai.Captains.ReasonOf(1));
        var snap = new Snapshot();
        w.Fill(snap, truth: true);
        Assert.Equal((byte)CaptainReason.OutGuns, snap.Ships.Reason[snap.Ships.IndexOf(1)]);

        // away from the enemy in sight: its bearing behind her
        w.AdvanceTo(w.Time + 3 * 60_000);
        double off = Earth.Bearing(Ship(w, 1).Position, Ship(w, 3).Position) - Ship(w, 1).HeadingDeg;
        off -= 360 * Math.Round(off / 360);
        output.WriteLine($"heading {Ship(w, 1).HeadingDeg:F0}°, the enemy {off:F0}° off her bow");
        Assert.True(Math.Abs(off) > 120, $"the enemy {off:F0}° off her bow");
        Assert.Equal(g, w.Groups.Of(2)!.Value.GroupId);   // the other ship, undamaged, keeps the squadron
        var groups = snap.Groups;
        int gi = Array.IndexOf(groups.Id, g, 0, groups.Count);
        Assert.Equal((1, 2), (groups.MemberCount[gi], groups.GuideShip[gi]));
    }

    /// <summary>The player overrules her captain (docs/map-ui/battle-hud.md decision 2): ordered on after she fell out
    /// and put back in her line, she stays in it through more damage.</summary>
    [Fact]
    public void Ordered_on_after_falling_out_she_stays_in_her_line()
    {
        var (w, ai, g) = Make();
        w.Apply(ai.Orders.SideDoctrine(0, DoctrineField.FallOutGunsShare, 1.01));   // any damage at all
        w.Apply(ai.Orders.HoldFire(Unit.Ship(3)));
        w.AdvanceTo(w.Time + 60_000);
        w.Apply(DamageSystem.SideHole(1, HoleAt.Mid, 0, 3, 0.01));
        w.AdvanceTo(w.Time + 5_000);
        Assert.Equal(CaptainReason.OutGuns, ai.Captains.ReasonOf(1));
        // the strip's "order her back into line": an order of the player's, then back in her squadron
        w.Apply(ai.Orders.ByHand.Fight(Unit.Ship(1)));
        w.Apply(GroupSystem.Add(g, 1));
        w.AdvanceTo(w.Time + 30_000);
        var cls = Ship(w, 1).Handling.Class;
        w.Apply(DamageSystem.Wreck(1, cls.Mounts[0].Component, PartState.Destroyed));   // hit again: a mount wrecked
        w.AdvanceTo(w.Time + 30_000);
        Assert.Equal(CaptainReason.None, ai.Captains.ReasonOf(1));
        Assert.NotEqual(CaptainOrder.Home, ai.Captains.Of(1).Order);
        Assert.Equal(g, w.Groups.Of(1)?.GroupId);
    }

    /// <summary>Fallen out, with the enemy gone she steers for her side's home and stops within
    /// <see cref="SimSettings.HomeRadiusM"/> of it, her reason then "home".</summary>
    [Fact]
    public void With_nobody_near_she_steers_for_home_and_stops_there()
    {
        var (w, ai, _) = Make();
        w.Apply(ai.Orders.SideDoctrine(0, DoctrineField.FallOutGunsShare, 1.01));
        var home = Earth.Position(56.25, 4.0);   // 28 km north
        w.Apply(ai.Orders.Home(0, 56.25, 4.0));
        w.AdvanceTo(w.Time + 60_000);
        w.Apply(DamageSystem.SideHole(1, HoleAt.Mid, 0, 3, 0.01));
        w.AdvanceTo(w.Time + 5_000);
        Assert.Equal(CaptainOrder.Home, ai.Captains.Of(1).Order);
        w.Apply(ShipSystem.Drop(3));   // nobody to run from
        w.AdvanceTo(w.Time + 90 * 60_000);
        double left = Earth.Distance(Ship(w, 1).Position, home);
        output.WriteLine($"{left:F0} m from home, {Ship(w, 1).Speed / Handling.MsPerKnot:F1} kn");
        Assert.True(left <= Settings.HomeRadiusM, $"{left:F0} m from home");
        Assert.Equal(0, Ship(w, 1).SpeedOrderKn);   // stopping (a big ship coasts on a while)
        Assert.Equal(CaptainReason.Home, ai.Captains.ReasonOf(1));
    }

    [Fact]
    public void Neutral_doctrine_never_falls_out()
    {
        var (w, ai, _) = Make();
        w.AdvanceTo(w.Time + 60_000);
        w.Apply(DamageSystem.SideHole(1, HoleAt.Mid, 0, 3, 0.01));
        w.AdvanceTo(w.Time + 60_000);
        Assert.NotNull(w.Groups.Of(1));
        Assert.Equal(CaptainReason.None, ai.Captains.ReasonOf(1));
    }

    /// <summary>A blackout doesn't take her out of the line (the user, 2026-10-20 and 2026-11-04), however long: her turrets
    /// are worked by hand, slowly, so her fitness reads her main guns whole. It doesn't slow her either (the mounts are what
    /// it reaches).</summary>
    [Fact]
    public void A_blackout_leaves_her_fit_her_turrets_worked_by_hand()
    {
        var c = Fleet.Get("seydlitz").Class!;
        var rule = new FallOutRule(0.5, 0.5, 15, 0.5);
        foreach (double min in (double[])[3, 60])
        {
            var k = ShipCondition.Alone();
            k.Reset(c);
            k.Damaged = true;
            long now = 600_000;
            Effects.PowerOut(c, k, new P3(0, 0, 0), -1, -1, double.PositiveInfinity, (long)(min * 60_000), now, Settings);
            Functions.Evaluate(k, Settings, now, now + (long)(Settings.FallOutWaitMin * 60_000));
            var fit = Fitness.Of(c, k, 1000);
            output.WriteLine($"power out {min} min: mounts working {k.MountWorks.ToArray().Count(m => m)} of {k.MountWorks.Length}, " +
                             $"main guns {fit.MainGunsShare:P0} to the captain, fall-out {rule.Of(fit)}");
            for (int m = 0; m < c.Mounts.Length; m++)
                Assert.Equal(c.OnElectric(m), k.ByHand(m, now));
            Assert.DoesNotContain(false, k.MountWorks.ToArray());
            Assert.Equal(1, fit.MainGunsShare);
            Assert.Equal(FallOutCause.None, rule.Of(fit));
        }
    }

    /// <summary>What the ship is doing (the user, 2026-11-19; allocation.md AL8): on a torpedo attack with torpedoes left, her
    /// torpedoes are her weapon, so her guns out don't take her out of it (the Bosporus's boats had fallen out for their one
    /// 47 mm gun, tubes whole); her tubes wrecked too, she's judged by her guns again and falls out.</summary>
    [Fact]
    public void On_a_torpedo_attack_she_falls_out_by_her_tubes_not_her_guns()
    {
        var w = new World(Start, 7, Settings);
        var ai = new AiSystem(w);
        w.Apply(Command.SetWeather(25_000));
        int d = w.Ships.AddClass(Fleet.Get("destroyer").Class!), b = w.Ships.AddClass(Fleet.Get("dreadnought").Class!);
        w.Apply(ShipSystem.Spawn(d, 56.0, 4.0, 90, 25, 0));
        w.Apply(ShipSystem.Spawn(b, 56.0, 4.15, 0, 12, 1));
        w.Apply(ai.Orders.SideDoctrine(0, DoctrineField.FallOutGunsShare, 0.6));
        w.Apply(ai.Orders.Home(0, 57.0, 3.0));
        w.Apply(ai.Orders.HoldFire(Unit.Ship(2)));
        w.Apply(ai.Orders.Attack(Unit.Ship(1), 2));
        w.AdvanceTo(w.Time + 20_000);
        Assert.True(ai.Captains.FightOf(1).Attacking, "she's on her attack");

        var cls = Ship(w, 1).Handling.Class;
        foreach (ref readonly var bat in cls.Batteries)
            if (bat.Chief)
                foreach (int m in cls.Links(bat.Mounts))
                    w.Apply(DamageSystem.Wreck(1, cls.Mounts[m].Component, PartState.Destroyed));
        w.AdvanceTo(w.Time + 5_000);
        var fit = Fitness.Of(cls, w.Ships.Store.Combat.Condition(w.Ships.Store.SlotOf(1)), 1000);
        output.WriteLine($"guns wrecked: main guns {fit.MainGunsShare:P0}, {ai.Captains.Of(1).Order}, {ai.Captains.ReasonOf(1)}");
        Assert.Equal(0, fit.MainGunsShare);
        Assert.NotEqual(CaptainOrder.Home, ai.Captains.Of(1).Order);
        Assert.Equal(CaptainReason.None, ai.Captains.ReasonOf(1));

        foreach (ref readonly var l in cls.Launchers)
            w.Apply(DamageSystem.Wreck(1, l.Component, PartState.Destroyed));
        w.AdvanceTo(w.Time + 5_000);
        output.WriteLine($"tubes wrecked too: {ai.Captains.Of(1).Order}, {ai.Captains.ReasonOf(1)}");
        Assert.Equal(CaptainOrder.Home, ai.Captains.Of(1).Order);
        Assert.Equal(CaptainReason.OutGuns, ai.Captains.ReasonOf(1));
    }

    [Fact]
    public void A_ship_going_home_under_fire_covers_her_retreat_with_smoke_and_stops_out_of_touch()
    {
        // docs/battle/balance.md BL2b: fallen out and running from an enemy that fires on her, she makes funnel smoke; with
        // no enemy near any more she stops it
        var (w, ai, g) = Make();
        w.Apply(ai.Orders.SideDoctrine(0, DoctrineField.FallOutGunsShare, 1.01));   // any damage at all
        w.Apply(ai.Orders.Home(0, 57.0, 3.0));
        w.AdvanceTo(w.Time + 60_000);
        w.Apply(DamageSystem.SideHole(1, HoleAt.Mid, 0, 3, 0.01));
        w.AdvanceTo(w.Time + 5_000);
        Assert.Equal(CaptainOrder.Home, ai.Captains.Of(1).Order);
        w.Apply(ai.Orders.Engage(Unit.Ship(3), 1));   // the enemy on her (at will she might take the other)
        bool smoked = false;
        for (int i = 0; i < 180 && !smoked; i++)
        {
            w.AdvanceTo(w.Time + 1_000);
            smoked = w.Smoke.Screening(1);
        }
        Assert.True(smoked, "under fire on her way home, she makes smoke");
        // her line's other ship makes none unless she's going home under fire herself (any damage puts her out too: the enemy's
        // other guns may hit her, as they have since the day's ballistics, docs/battle/error-sources.md ES3)
        Assert.True(!w.Smoke.Screening(2) || ai.Captains.Of(2).Order == CaptainOrder.Home, "her line's other ship doesn't, staying in the line");
        w.Apply(DamageSystem.Sink(3, LossKind.Foundered));
        w.AdvanceTo(w.Time + 60_000);
        Assert.False(w.Smoke.Screening(1), "out of touch, she stops");
    }

    [Fact]
    public void Going_home_with_nobody_near_she_eases_for_her_water_and_with_an_enemy_near_she_runs()
    {
        // docs/battle/loss-stock-take.md: the captain's judgement, not damage control's alone
        double Kn(bool enemyNear)
        {
            var w = new World(Start, 7, Settings);
            var ai = new AiSystem(w);
            w.Apply(Command.SetWeather(25_000));
            int c = w.Ships.AddClass(Fleet.Get("light_cruiser").Class!);
            w.Apply(ShipSystem.Spawn(c, 56.0, 4.0, 180, 25, 0));
            w.Apply(ShipSystem.Spawn(c, 56.0, 4.2, 180, 25, 1));
            w.Apply(ai.Orders.SideDoctrine(0, DoctrineField.FallOutGunsShare, 1.01));
            w.Apply(ai.Orders.Home(0, 50.0, 4.0));
            w.Apply(ai.Orders.HoldFire(Unit.Ship(2)));
            w.Apply(ai.Orders.Course(Unit.Ship(1), 180));
            w.AdvanceTo(w.Time + 30_000);
            w.Apply(DamageSystem.SideHole(1, HoleAt.Mid, 0, -0.5, 0.02));
            w.AdvanceTo(w.Time + 5_000);
            Assert.Equal(CaptainOrder.Home, ai.Captains.Of(1).Order);
            var k = w.Ships.Store.Combat.Condition(w.Ships.Store.SlotOf(1));
            k.LastHitMs = w.Time.Ms;   // the hole counted as a hit: out of the action a while from now
            if (!enemyNear)
                w.Apply(DamageSystem.Sink(2, LossKind.Foundered));   // her enemy gone: nobody near
            w.AdvanceTo(w.Time + 30 * 60_000);
            double kn = Ship(w, 1).Speed / Handling.MsPerKnot;
            output.WriteLine($"{(enemyNear ? "an enemy near" : "nobody near")}: {kn:0.0} kn, damage control would ease her to {k.EaseKn:0.0} kn, holding speed {k.HoldsSpeed}");
            return kn;
        }
        double alone = Kn(false), chased = Kn(true);
        Assert.InRange(alone, 0, 13);
        Assert.True(chased > 20, $"{chased:0.0} kn with an enemy near");
    }

    [Fact]
    public void A_cripple_runs_from_all_the_enemy_about_her_not_at_the_next_one()
    {
        // docs/battle/balance.md BL5 ("a bit more sneaky"): an enemy 6 km east and another 9 km to the west-south-west, where
        // running straight from the nearer would take her; she makes off between them instead
        var w = new World(Start, 7, Settings);
        var ai = new AiSystem(w);
        w.Apply(Command.SetWeather(25_000));
        int c = w.Ships.AddClass(Fleet.Get("light_cruiser").Class!);
        var at = Earth.Position(56.0, 4.0);
        Vec3d Off(double brg, double m) { var p = at; var f = Earth.Forward(p, brg); Earth.Advance(ref p, ref f, m); return p; }
        void Spawn(Vec3d p, double course, byte side) { var (la, lo) = Earth.LatLon(p); w.Apply(ShipSystem.Spawn(c, la, lo, course, 15, side)); }
        Spawn(at, 0, 0);
        Spawn(Off(90, 6_000), 0, 1);
        Spawn(Off(255, 9_000), 0, 1);
        w.Apply(ai.Orders.SideDoctrine(0, DoctrineField.FallOutGunsShare, 1.01));
        w.Apply(ai.Orders.Home(0, 50.0, 4.0));   // home far to the south
        w.Apply(ai.Orders.HoldFire(Unit.Ship(2)));
        w.Apply(ai.Orders.HoldFire(Unit.Ship(3)));
        w.AdvanceTo(w.Time + 30_000);
        w.Apply(DamageSystem.SideHole(1, HoleAt.Mid, 0, 3, 0.01));
        w.AdvanceTo(w.Time + 4 * 60_000);
        Assert.Equal(CaptainOrder.Home, ai.Captains.Of(1).Order);
        var me = Ship(w, 1);
        double toWest = Math.Abs(Earth.Bearing(me.Position, Ship(w, 3).Position) - me.HeadingDeg) % 360;
        toWest = Math.Min(toWest, 360 - toWest);
        output.WriteLine($"heading {me.HeadingDeg:0}°, the far enemy {toWest:0}° off her bow, {Earth.Distance(me.Position, Ship(w, 3).Position):0} m");
        Assert.True(toWest > 60, $"she steers within {toWest:0}° of the second enemy");
    }
}
