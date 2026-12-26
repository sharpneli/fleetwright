using Fleetwright.Sim.Ai;
using Fleetwright.Sim.Ai.Commanders;
using Fleetwright.Sim.Ai.Tasks;
using Fleetwright.Sim.Core;
using Xunit.Abstractions;

namespace Fleetwright.Sim.Tests;

/// <summary>The side's commander (docs/battle/command.md 5.1d): who he commands (none in a world told nothing; a
/// scenario's on unless it's the player's side; the player's order takes a unit from him, "leave it to the admiral"
/// hands it back); a unit's plan, its tasks one after another; and what he gives a unit whose plan's run out, by its
/// role. Clear weather, guns held.</summary>
public class CommanderTests(ITestOutputHelper output)
{
    static readonly WorldTime Start = WorldTime.FromUtc(1916, 5, 31, 14);
    // clear air: these test their own rules; the smoke field's part in sight is SmokeSightTests', its allocation SmokeSystemTests'
    static readonly SimSettings Settings = SimSettings.Load(Path.Combine(Fleet.Repo, "Content", "Sim", "settings.json")) with { Smoke = false };
    const double Lat = 56.0, Lon = 4.0;

    static (World W, AiSystem Ai) Make()
    {
        var w = new World(Start, 3, Settings);
        var ai = new AiSystem(w);
        w.Apply(Command.SetWeather(30_000));
        return (w, ai);
    }

    static int Class(World w, string design) => w.Ships.AddClass(Fleet.Scenario(design));

    /// <summary>n ships in line ahead from a point, formed into a squadron if more than one; the unit.</summary>
    static Unit Column(World w, AiSystem ai, int cls, Vec3d at, double heading, int n, byte side = 0, double kn = 15)
    {
        int first = w.Ships.NewestEntity + 1;
        var f = Earth.Forward(at, heading + 180);
        var p = at;
        for (int i = 0; i < n; i++)
        {
            var (la, lo) = Earth.LatLon(p);
            w.Apply(ShipSystem.Spawn(cls, la, lo, heading, kn, side));
            Earth.Advance(ref p, ref f, 600);
        }
        if (n == 1)
        {
            w.Apply(ai.Orders.HoldFire(Unit.Ship(first)));
            return Unit.Ship(first);
        }
        w.Apply(GroupSystem.Create(first, Formation.Column, 600));
        int g = w.Groups[w.Groups.Count - 1].GroupId;
        for (int e = first + 1; e < first + n; e++)
            w.Apply(GroupSystem.Add(g, e));
        w.Apply(ai.Orders.HoldFire(Unit.Group(g)));
        w.Apply(ai.Orders.Speed(Unit.Group(g), kn));
        return Unit.Group(g);
    }

    static Vec3d Off(double bearing, double m, double lat = Lat, double lon = Lon)
    {
        var p = Earth.Position(lat, lon);
        var f = Earth.Forward(p, bearing);
        Earth.Advance(ref p, ref f, m);
        return p;
    }

    static (double, double) LatLon(Vec3d p) => Earth.LatLon(p);

    static void Run(World w, double s) => w.AdvanceTo(w.Time + (long)(s * 1000));

    [Fact]
    public void A_world_told_nothing_has_none_and_a_scenarios_command_every_side_but_the_players()
    {
        var (w, ai) = Make();
        var c = Class(w, "dreadnought");
        var mine = Column(w, ai, c, Earth.Position(Lat, Lon), 0, 2, side: 0);
        var theirs = Column(w, ai, c, Off(0, 100_000), 180, 2, side: 1);
        Assert.False(ai.Commanders.Active);
        Assert.False(ai.Commanders.Commands(theirs, 1, w.PlayerSide));

        // as a scenario has it: every side's commander, the player's side 0
        w.Apply(ai.Orders.Commander(0, CommanderMode.Auto));
        w.Apply(ai.Orders.Commander(1, CommanderMode.Auto));
        w.Apply(Command.SetPlayerSide(0));
        Assert.False(ai.Commanders.Commands(mine, 0, w.PlayerSide));
        Assert.True(ai.Commanders.Commands(theirs, 1, w.PlayerSide));
        w.Apply(Command.SetPlayerSide(-1));   // watching: both his
        Assert.True(ai.Commanders.Commands(mine, 0, w.PlayerSide));
        w.Apply(Command.SetPlayerSide(0));
        w.Apply(ai.Orders.Commander(0, CommanderMode.On));   // the player automates their side
        Assert.True(ai.Commanders.Commands(mine, 0, w.PlayerSide));

        // the player's order by hand to a unit takes it from him at once, even before he's thought (decision 14: he's on
        // for the player's side from the start); a scenario's opening orders never do; "leave it to the admiral" hands
        // it back
        w.Apply(ai.Orders.Course(mine, 90));
        Assert.True(ai.Commanders.Commands(mine, 0, w.PlayerSide));   // the scenario's orders
        w.Apply(ai.Orders.ByHand.Course(mine, 45));
        Assert.False(ai.Commanders.Commands(mine, 0, w.PlayerSide));
        Run(w, 61);
        Assert.False(ai.Commanders.Commands(mine, 0, w.PlayerSide));
        w.Apply(ai.Orders.FireAtWill(mine));
        w.Apply(ai.Orders.Automate(mine, true));
        Assert.True(ai.Commanders.Commands(mine, 0, w.PlayerSide));
        w.Apply(ai.Orders.FireAtWill(mine));   // the guns don't take it
        Assert.True(ai.Commanders.Commands(mine, 0, w.PlayerSide));

        // a unit handed to him on a side he's off for is his; one taken, not
        w.Apply(ai.Orders.Commander(0, CommanderMode.Auto));
        Assert.True(ai.Commanders.Commands(mine, 0, w.PlayerSide));
        w.Apply(ai.Orders.Automate(mine, null));
        Assert.False(ai.Commanders.Commands(mine, 0, w.PlayerSide));
    }

    [Fact]
    public void A_units_plan_runs_task_after_task_and_then_its_commander_gives_it_one()
    {
        var (w, ai) = Make();
        var c = Class(w, "dreadnought");
        var u = Column(w, ai, c, Earth.Position(Lat, Lon), 0, 3);
        w.Apply(ai.Orders.Commander(0, CommanderMode.On));
        var (la, lo) = LatLon(Off(0, 8_000));
        var (lb, lb2) = LatLon(Off(90, 8_000, la, lo));
        w.Apply(ai.Orders.GoTo(u, la, lo, 18));
        w.Apply(UnitOrders.Then(ai.Orders.GoTo(u, lb, lb2, 18)));
        Assert.Equal(1, ai.Tasks.QueuedOf(u));
        double first = double.NaN, second = double.NaN;
        for (double s = 0; s < 2 * 3600 && double.IsNaN(second); s += 10)
        {
            Run(w, 10);
            if (double.IsNaN(first) && ai.Tasks.QueuedOf(u) == 0)
                first = s;
            if (!double.IsNaN(first) && ai.Commanders.GivenOf(u).Given != TaskKind.None)
                second = s;
        }
        var given = ai.Commanders.GivenOf(u);
        output.WriteLine($"the first done at {first / 60:F0} min, the second at {second / 60:F0} min; then {given}, {ai.Tasks.Of(u)}");
        Assert.InRange(first, 10 * 60, 30 * 60);   // 8 km at 18 kn is 14 minutes
        Assert.InRange(second, first + 10 * 60, first + 40 * 60);
        Assert.Equal((TaskKind.Search, CommanderWhy.Idle), (given.Given, given.Why));   // the main body, searching on
        Assert.Equal(TaskKind.Search, ai.Tasks.Of(u).Kind);

        // a new task in place of the plan drops what was to come
        w.Apply(ai.Orders.GoTo(u, la, lo));
        w.Apply(UnitOrders.Then(ai.Orders.GoTo(u, lb, lb2)));
        w.Apply(ai.Orders.GoTo(u, lb, lb2));
        Assert.Equal(0, ai.Tasks.QueuedOf(u));
    }

    [Fact]
    public void A_side_holding_an_enemy_sends_its_heavy_units_to_close_him()
    {
        var (w, ai) = Make();
        int bb = Class(w, "dreadnought"), lc = Class(w, "light_cruiser");
        var main = Column(w, ai, bb, Earth.Position(Lat, Lon), 0, 3, side: 1);
        var enemy = Column(w, ai, bb, Off(90, 60_000), 0, 2, side: 0, kn: 12);
        var (sla, slo) = LatLon(Off(90, 48_000));
        w.Apply(ShipSystem.Spawn(lc, sla, slo, 0, 12, 1));   // a scout of his, keeping the enemy in sight
        var scout = Unit.Ship(w.Ships.NewestEntity);
        w.Apply(ai.Orders.HoldFire(scout));
        Run(w, 60);   // a look, so the scout holds him
        w.Apply(ai.Orders.Shadow(scout, enemy, 12_000));
        w.Apply(ai.Orders.Commander(1, CommanderMode.On));
        double closed = double.NaN;
        for (double s = 0; s < 2 * 3600 && double.IsNaN(closed); s += 60)
        {
            Run(w, 60);
            var g = w.Ships.Store[w.Ships.Store.SlotOf(main.ShipOf(w.Groups))];
            var e = w.Ships.Store[w.Ships.Store.SlotOf(enemy.ShipOf(w.Groups))];
            if (Earth.Distance(g.Position, e.Position) <= Settings.FightCompareM)
                closed = s;
        }
        var given = ai.Commanders.GivenOf(main);
        output.WriteLine($"closed to {Settings.FightCompareM / 1000:F0} km after {closed / 60:F0} min; given {given}; the scout {ai.Commanders.GivenOf(scout)}; " +
                         $"phase {ai.Commanders.PhaseOf(1)}");
        Assert.Equal((TaskKind.Intercept, CommanderWhy.Contact), (given.Given, given.Why));
        Assert.InRange(closed, 10 * 60, 70 * 60);   // 30 km to close at 15 kn, converging: about 50 minutes
        Assert.Equal(TaskKind.None, ai.Commanders.GivenOf(scout).Given);   // shadowing as told: his scout keeps at it
        Assert.Equal(CommanderPhase.Battle, ai.Commanders.PhaseOf(1).Phase);
    }

    /// <summary>A commander is woken for his think once a minute, not on every tick of it, whoever's turned on or off
    /// (docs/battle/coarse.md, "Coarse made coarse").</summary>
    [Fact]
    public void A_commander_is_woken_when_hes_due_and_not_between()
    {
        var (w, ai) = Make();
        int c = Class(w, "super_dreadnought");
        w.Apply(ShipSystem.Spawn(c, 56, 4, 90, 10, side: 0));
        w.Apply(ShipSystem.Spawn(c, 58, 4, 90, 10, side: 3));
        w.Apply(ai.Orders.Commander(3, CommanderMode.On));
        Run(w, 1);
        int slots = Settings.CommanderPeriodMs / Settings.ShipTickMs;
        long Phase(int side) => (long)side * Settings.ShipTickMs;
        Assert.Equal(Phase(3), ai.NextThinkMs(0) % Settings.CommanderPeriodMs);
        Run(w, 90);
        Assert.Equal(Phase(3), ai.NextThinkMs(0) % Settings.CommanderPeriodMs);
        Assert.InRange(ai.NextThinkMs(0), w.Time.Ms, w.Time.Ms + Settings.CommanderPeriodMs);
        // another side's turned on: the next think is whichever's phase comes first
        w.Apply(ai.Orders.Commander(0, CommanderMode.On));
        long next = Enumerable.Range(1, slots).Select(i => (w.Time.Ms / Settings.ShipTickMs + i) * Settings.ShipTickMs)
            .First(t => t % Settings.CommanderPeriodMs == Phase(0) || t % Settings.CommanderPeriodMs == Phase(3));
        Assert.Equal(next, ai.NextThinkMs(0));
    }

    [Fact]
    public void Flotillas_are_sent_in_on_an_enemy_line_their_heavy_units_engage()
    {
        // twenty-four destroyers beside four dreadnoughts against one: an attack worth making (docs/battle/command.md 5.1g; by
        // day eight aren't since P11, docs/battle/balance.md: the torpedoes as play gives them, the force's exchange 0.19 for
        // eight, 0.72 for twenty-four against doctrine's 0.5)
        var (w, ai) = Make();
        int bb = Class(w, "dreadnought"), dd = Class(w, "m_class");
        var line = Column(w, ai, bb, Earth.Position(Lat, Lon), 180, 4, side: 0);
        var flotilla = Column(w, ai, dd, Off(270, 3_000), 180, 24, side: 0);
        var enemy = Column(w, ai, bb, Off(90, 16_000), 180, 1, side: 1);
        w.Apply(ai.Orders.FireAtWill(flotilla));
        w.Apply(ai.Orders.Screen(flotilla, line, 3_000));
        w.Apply(ai.Orders.Commander(0, CommanderMode.On));
        long seen = w.CombatLog.Written;
        int torpedoes = 0;
        double sent = double.NaN, fired = double.NaN;
        // alone on its screen, the flotilla's admiral divides it (docs/battle/admirals-orders.md O1c): he sends in its divisions
        var attacking = flotilla;
        for (double s = 0; s < 45 * 60 && double.IsNaN(fired); s += 60)
        {
            Run(w, 60);
            var f = w.Groups.Get(flotilla.GroupId)!.Value;
            var units = f.IsForce ? f.Members.ToArray().Select(Unit.Group).Prepend(flotilla) : [flotilla];
            if (double.IsNaN(sent) && units.FirstOrDefault(u => ai.Commanders.GivenOf(u).Given == TaskKind.Attack) is { Id: not 0 } d)
                (sent, attacking) = (s, d);
            for (long i = w.CombatLog.Written - seen - 1; i >= 0; i--)
                if (w.CombatLog.Newest((int)i) is { Kind: CombatEvent.Torpedoes } e && w.Ships.Store.SlotOf(e.Shooter) is int slot and >= 0 &&
                    w.Ships.Store[slot].Side == 0)
                    torpedoes += e.Count;
            seen = w.CombatLog.Written;
            if (torpedoes > 0)
                fired = s;
        }
        output.WriteLine($"sent in at {sent / 60:F0} min, {torpedoes} torpedoes by {fired / 60:F0} min; given {ai.Commanders.GivenOf(attacking)}, " +
                         $"on {ai.Tasks.Of(attacking)}; the line given {ai.Commanders.GivenOf(line)}");
        Assert.InRange(sent, 0, 2 * 60);   // the lines are in sight of each other from the start
        Assert.Equal(CommanderWhy.Battle, ai.Commanders.GivenOf(attacking).Why);
        Assert.True(torpedoes > 0);
        Assert.Equal(TaskKind.None, ai.Commanders.GivenOf(line).Given);   // in contact: doctrine's, not his
    }

    [Fact]
    public void Flotillas_are_kept_back_from_a_line_too_strong_for_them()
    {
        // four destroyers against four dreadnoughts by day: the defence's guns beat them off (docs/battle/command.md 5.1g)
        var (w, ai) = Make();
        int bb = Class(w, "dreadnought"), dd = Class(w, "m_class");
        Column(w, ai, bb, Earth.Position(Lat, Lon), 180, 4, side: 0);
        var flotilla = Column(w, ai, dd, Off(270, 3_000), 180, 4, side: 0);
        Column(w, ai, bb, Off(90, 16_000), 180, 4, side: 1);
        w.Apply(ai.Orders.FireAtWill(flotilla));
        w.Apply(ai.Orders.Commander(0, CommanderMode.On));
        Run(w, 10 * 60);
        output.WriteLine($"the flotilla given {ai.Commanders.GivenOf(flotilla)}");
        Assert.NotEqual(TaskKind.Attack, ai.Commanders.GivenOf(flotilla).Given);
    }

    [Fact]
    public void An_outmatched_side_declines_and_goes_home()
    {
        // two battlecruisers against eight dreadnoughts: outmatched, and faster, so they can get away
        var (w, ai) = Make();
        int bb = Class(w, "dreadnought"), bc = Class(w, "lion");
        var mine = Column(w, ai, bc, Earth.Position(Lat, Lon), 0, 2, side: 1);
        Column(w, ai, bb, Off(90, 22_000), 0, 8, side: 0, kn: 12);
        var (hla, hlo) = LatLon(Off(270, 150_000));
        w.Apply(ai.Orders.Home(1, hla, hlo));
        w.Apply(ai.Orders.Commander(1, CommanderMode.On));
        var home = Earth.Position(hla, hlo);
        double Away() => Earth.Distance(w.Ships.Store[w.Ships.Store.SlotOf(mine.ShipOf(w.Groups))].Position, home);
        double before = Away();
        Run(w, 3 * 60);
        var phase = ai.Commanders.PhaseOf(1);
        var given = ai.Commanders.GivenOf(mine);
        Run(w, 60 * 60);
        output.WriteLine($"phase {phase}, given {given}; {before / 1000:F0} km from home, an hour on {Away() / 1000:F0} km");
        Assert.Equal((CommanderPhase.Retiring, CommanderReason.Outmatched), phase);
        Assert.Equal((TaskKind.Withdraw, CommanderWhy.Outmatched), (given.Given, given.Why));
        Assert.True(Away() < before - 20_000);
    }

    /// <summary>The decline holds (the AI's baseline, 2026-10-20: Japan at Tsushima searched back into the fleet it had
    /// declined every half hour for 15 hours): the fleet he declined out of sight, and then a light cruiser of theirs alone
    /// in sight, he neither searches for it nor closes the cruiser; he goes on home.</summary>
    [Fact]
    public void A_decline_holds_out_of_sight_and_against_a_part_of_the_enemy_seen_later()
    {
        var (w, ai) = Make();
        int bb = Class(w, "dreadnought"), bc = Class(w, "lion"), lc = Class(w, "light_cruiser");
        var mine = Column(w, ai, bc, Earth.Position(Lat, Lon), 0, 2, side: 1);
        var fleet = Column(w, ai, bb, Off(90, 22_000), 0, 8, side: 0, kn: 12);
        var (hla, hlo) = LatLon(Off(270, 150_000));
        w.Apply(ai.Orders.Home(1, hla, hlo));
        w.Apply(ai.Orders.Commander(1, CommanderMode.On));
        Run(w, 3 * 60);
        var declined = ai.Commanders.PhaseOf(1);
        foreach (int e in w.Groups.Get(fleet.GroupId)!.Value.Line.ToArray())
            w.Apply(ShipSystem.Drop(e));   // out of sight
        Run(w, 10 * 60);
        var unseen = ai.Commanders.PhaseOf(1);
        var (la, lo) = LatLon(w.Ships.Store[w.Ships.Store.SlotOf(mine.ShipOf(w.Groups))].Position);
        var (cla, clo) = LatLon(Off(90, 12_000, la, lo));
        w.Apply(ShipSystem.Spawn(lc, cla, clo, 0, 15, 0));   // one of theirs, alone, that he could take on
        w.Apply(ai.Orders.HoldFire(Unit.Ship(w.Ships.NewestEntity)));
        w.Apply(ShipSystem.LookNow());
        var phases = new List<(CommanderPhase, CommanderReason)>();
        var givens = new List<TaskKind>();
        for (int m = 0; m < 30; m++)
        {
            Run(w, 60);
            phases.Add(ai.Commanders.PhaseOf(1));
            givens.Add(ai.Commanders.GivenOf(mine).Given);
        }
        output.WriteLine($"declined {declined}, out of sight {unseen}; with the cruiser: {string.Join(", ", phases.Distinct())}; given {string.Join(", ", givens.Distinct())}");
        Assert.Equal((CommanderPhase.Retiring, CommanderReason.Outmatched), declined);
        Assert.Equal((CommanderPhase.Retiring, CommanderReason.Outmatched), unseen);
        Assert.All(phases, p => Assert.Equal((CommanderPhase.Retiring, CommanderReason.Outmatched), p));
        Assert.All(givens, g => Assert.Equal(TaskKind.Withdraw, g));
    }

    /// <summary>His escape is judged on the units in touch (docs/battle/balance.md BL5, proposal 2): Heligoland's Germans were
    /// pinned to the fight by a slow cruiser 60 km off. Here a dreadnought of his, as slow as the enemy, is far out of
    /// touch: the battlecruisers in touch still decline.</summary>
    [Fact]
    public void A_slow_ship_out_of_touch_doesnt_keep_an_outmatched_side_in_the_fight()
    {
        var (w, ai) = Make();
        int bb = Class(w, "dreadnought"), bc = Class(w, "lion");
        var mine = Column(w, ai, bc, Earth.Position(Lat, Lon), 0, 2, side: 1);
        Column(w, ai, bb, Off(270, 80_000), 0, 1, side: 1);   // his slow one, out of touch
        Column(w, ai, bb, Off(90, 22_000), 0, 8, side: 0, kn: 12);
        var (hla, hlo) = LatLon(Off(270, 150_000));
        w.Apply(ai.Orders.Home(1, hla, hlo));
        w.Apply(ai.Orders.Commander(1, CommanderMode.On));
        Run(w, 3 * 60);
        var phase = ai.Commanders.PhaseOf(1);
        output.WriteLine($"phase {phase}, given {ai.Commanders.GivenOf(mine)}");
        Assert.Equal((CommanderPhase.Retiring, CommanderReason.Outmatched), phase);
    }

    [Fact]
    public void An_outmatched_side_runs_even_when_it_cant_outrun_the_enemy()
    {
        // two dreadnoughts against eight of their sisters, as fast as he is: he runs all the same (balance.md BL5, the user
        // 2026-11-10: "outmatched runs"; command.md 5.1g's "no escape" superseded)
        var (w, ai) = Make();
        int bb = Class(w, "dreadnought");
        var mine = Column(w, ai, bb, Earth.Position(Lat, Lon), 0, 2, side: 1);
        Column(w, ai, bb, Off(90, 22_000), 0, 8, side: 0, kn: 12);
        var (hla, hlo) = LatLon(Off(270, 150_000));
        w.Apply(ai.Orders.Home(1, hla, hlo));
        w.Apply(ai.Orders.Commander(1, CommanderMode.On));
        Run(w, 3 * 60);
        var phase = ai.Commanders.PhaseOf(1);
        output.WriteLine($"phase {phase}, given {ai.Commanders.GivenOf(mine)}");
        Assert.Equal((CommanderPhase.Retiring, CommanderReason.Outmatched), phase);
        Assert.Equal(TaskKind.Withdraw, ai.Commanders.GivenOf(mine).Given);
    }

    /// <summary>A fast cruiser lost: at the default bar (<see cref="SimSettings.LostSearchMinChance"/>) she's gone too fast
    /// for a search to be worth it and he gives up at once (it took him six hours before balance.md BL5); at a low bar he
    /// searches first, and gives up within a few hours.</summary>
    [Theory]
    [InlineData(0.1, false)]
    [InlineData(0.02, true)]
    public void A_side_that_loses_the_enemy_searches_where_it_was_then_gives_up_and_goes_home(double minChance, bool searches)
    {
        var w = new World(Start, 3, Settings with { SearchLegM = 8_000, LostSearchMinChance = minChance });
        var ai = new AiSystem(w);
        w.Apply(Command.SetWeather(12_000));
        int bb = Class(w, "dreadnought"), lc = Class(w, "light_cruiser");
        var mine = Column(w, ai, bb, Earth.Position(Lat, Lon), 90, 3, side: 1);
        var (ela, elo) = LatLon(Off(90, 10_000));
        w.Apply(ShipSystem.Spawn(lc, ela, elo, 90, 28, 0));   // a fast one, running from him out of sight
        w.Apply(ai.Orders.HoldFire(Unit.Ship(w.Ships.NewestEntity)));
        var (hla, hlo) = LatLon(Off(270, 60_000));
        w.Apply(ai.Orders.Home(1, hla, hlo));
        w.Apply(ShipSystem.LookNow());   // he sees her at once
        w.Apply(ai.Orders.Commander(1, CommanderMode.On));
        var seenPhases = new List<CommanderPhase>();
        var givens = new List<TaskKind>();
        for (double s = 0; s < 8 * 3600 && ai.Commanders.PhaseOf(1).Phase != CommanderPhase.Home; s += 60)
        {
            Run(w, 60);
            if (seenPhases.Count == 0 || seenPhases[^1] != ai.Commanders.PhaseOf(1).Phase)
                seenPhases.Add(ai.Commanders.PhaseOf(1).Phase);
            if (ai.Commanders.GivenOf(mine).Given is var g && g != TaskKind.None && (givens.Count == 0 || givens[^1] != g))
                givens.Add(g);
        }
        var given = ai.Commanders.GivenOf(mine);
        output.WriteLine($"phases {string.Join(" > ", seenPhases)}; given {string.Join(" > ", givens)}; at {w.Time}: {ai.Commanders.PhaseOf(1)}, given {given}");
        Assert.Equal(searches ? [CommanderPhase.Battle, CommanderPhase.Contact, CommanderPhase.Lost, CommanderPhase.Home]
                : [CommanderPhase.Battle, CommanderPhase.Contact, CommanderPhase.Home],
            seenPhases.Where(p => p is not (CommanderPhase.None or CommanderPhase.NoContact)).Distinct());
        Assert.Equal(searches ? [TaskKind.Intercept, TaskKind.Search, TaskKind.Withdraw] : [TaskKind.Intercept, TaskKind.Withdraw], givens);
        Assert.Equal((TaskKind.Withdraw, CommanderWhy.GaveUp), (given.Given, given.Why));
        Assert.True(w.Time < Start + 4 * 3_600_000L, "given up within hours");
    }

    /// <summary>The enemy lost, his home known (allocation.md "A longer memory", the user 2026-11-21): his main body
    /// searches across his way home while it could be on it before him, and gives up only once it couldn't. A cruiser too
    /// fast to be caught on her way home ahead of her is given up as before; a dreadnought lost in the haze that turns
    /// north for home, out of his sight, is searched for across her way in by his faster battlecruisers.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_side_that_loses_the_enemy_searches_across_his_way_home_while_he_can_be_caught(bool catchable)
    {
        // (seed 10: whether they're after her across her way home in the end hangs on the seed, 2 of 12 of them: docs/battle/bugs.md)
        var w = new World(Start, 10, Settings with { SearchLegM = 8_000 });
        var ai = new AiSystem(w);
        w.Apply(Command.SetWeather(catchable ? 8_000 : 12_000));
        int bb = Class(w, "dreadnought"), lc = Class(w, "light_cruiser"), bc = Class(w, "lion");
        var mine = Column(w, ai, catchable ? bc : bb, Earth.Position(Lat, Lon), catchable ? 270 : 90, 3, side: 1, kn: catchable ? 0 : 15);
        var (ela, elo) = LatLon(catchable ? Off(90, 7_500) : Off(90, 10_000));
        w.Apply(ShipSystem.Spawn(catchable ? bb : lc, ela, elo, 90, catchable ? 21 : 28, 0));   // running east, out of his sight soon
        int her = w.Ships.NewestEntity;
        w.Apply(ai.Orders.HoldFire(Unit.Ship(her)));
        var (hla, hlo) = LatLon(Off(270, 60_000));
        w.Apply(ai.Orders.Home(1, hla, hlo));
        // hers: north, past a turn 25 km east she makes out of his sight; or dead ahead of her
        var turn = Off(90, 25_000);
        var (xla, xlo) = LatLon(catchable ? Off(0, 150_000, Earth.LatLon(turn).Lat, Earth.LatLon(turn).Lon) : Off(90, 300_000));
        if (catchable)
        {
            var (tla, tlo) = LatLon(turn);
            w.Apply(ShipSystem.AddWaypoint(her, tla, tlo));
            w.Apply(ShipSystem.AddWaypoint(her, xla, xlo));
        }
        w.Apply(ai.Orders.Home(0, xla, xlo));
        w.Apply(ShipSystem.LookNow());
        w.Apply(ai.Orders.Commander(1, CommanderMode.On));
        var whys = new List<CommanderWhy>();
        var phases = new List<CommanderPhase>();
        for (double s = 0; s < 6 * 3600 && ai.Commanders.PhaseOf(1).Phase != CommanderPhase.Home; s += 60)
        {
            Run(w, 60);
            if (ai.Commanders.GivenOf(mine).Why is var y && y != CommanderWhy.None && (whys.Count == 0 || whys[^1] != y))
                whys.Add(y);
            if (phases.Count == 0 || phases[^1] != ai.Commanders.PhaseOf(1).Phase)
                phases.Add(ai.Commanders.PhaseOf(1).Phase);
        }
        output.WriteLine($"whys {string.Join(" > ", whys)}; phases {string.Join(" > ", phases)}; at {w.Time}: {ai.Commanders.PhaseOf(1)}");
        if (catchable)
        {
            Assert.Contains(CommanderWhy.WayHome, whys);
            Assert.NotEqual(CommanderPhase.Home, ai.Commanders.PhaseOf(1).Phase);   // after her still, or on her again
        }
        else
        {
            Assert.DoesNotContain(CommanderWhy.WayHome, whys);
            Assert.Equal((TaskKind.Withdraw, CommanderWhy.GaveUp), (ai.Commanders.GivenOf(mine).Given, ai.Commanders.GivenOf(mine).Why));
        }
    }

    /// <summary>A search's worth on what he knows (docs/battle/balance.md BL5, the user's 2026-10-31): the chance of a find
    /// in the next hour falls the longer the enemy's been lost and the faster he was going, and rises with the searchers'
    /// line. Heligoland's mist (5 km): five battlecruisers at 25 kn after cruisers held at 20 kn give up within the hour.</summary>
    [Fact]
    public void A_search_is_worth_less_the_longer_and_faster_the_enemy_has_been_gone()
    {
        const double Kn = 1852 / 3600.0, Hour = 3600;
        double Chance(double quarryKn, double sinceS, int ships, double vis = 5_000) =>
            CommanderLayer.SearchChance(quarryKn * Kn, sinceS, Hour, (ships - 1) * Settings.SearchSpacingShare * vis + 2 * vis, 25 * Kn, vis);
        double fresh = Chance(20, 0, 5), half = Chance(20, Hour / 2, 5), hour = Chance(20, Hour, 5);
        output.WriteLine($"20 kn lost: at once {fresh:P0}, half an hour on {half:P0}, an hour on {hour:P0}; 8 kn at once {Chance(8, 0, 5):P0}, " +
                         $"an hour on {Chance(8, Hour, 5):P0}; one ship at once {Chance(20, 0, 1):P0}");
        Assert.True(fresh > half && half > hour);
        Assert.True(Chance(8, Hour, 5) > hour);
        Assert.True(Chance(20, 0, 1) < fresh);
        Assert.True(fresh >= Settings.LostSearchMinChance, "worth a search at first");
        Assert.True(hour < Settings.LostSearchMinChance, "not an hour on");
    }

    /// <summary>The player is above the chain (the user, 2026-11-09): a unit taken from the commander is out of his hands
    /// at once, the task the AI gave it ended and a search's spread line given back as the squadron had it; he gives it
    /// nothing after.</summary>
    [Fact]
    public void A_unit_the_player_takes_drops_the_ais_task_and_gets_its_line_back()
    {
        var (w, ai) = Make();
        var u = Column(w, ai, Class(w, "dreadnought"), Earth.Position(Lat, Lon), 0, 3, kn: 12);
        w.Apply(Command.SetPlayerSide(0));
        w.Apply(ai.Orders.Commander(0, CommanderMode.On));
        var (sla, slo) = LatLon(Off(0, 80_000));
        w.Apply(ai.Orders.Search(u, sla, slo));   // as the commander or a scenario would give it: the AI's, not by hand
        Run(w, 3 * 60);
        var g = w.Groups.Get(u.GroupId)!.Value;
        var spread = (g.Formation, g.SpacingM, ai.Tasks.Of(u).Kind);
        w.Apply(ai.Orders.Automate(u, false));
        Run(w, 10 * 60);
        output.WriteLine($"searching: {spread}; taken: {g.Formation} {g.SpacingM:F0} m, task {ai.Tasks.Of(u).Kind}, commands {ai.Commanders.Commands(u, 0, w.PlayerSide)}");
        Assert.Equal((Formation.LineAbreast, TaskKind.Search), (spread.Formation, spread.Kind));
        Assert.True(spread.SpacingM > 5_000);
        Assert.Equal(TaskKind.None, ai.Tasks.Of(u).Kind);
        Assert.Equal(Formation.Column, g.Formation);
        Assert.Equal(600, g.SpacingM, 1);
        Assert.False(ai.Commanders.Commands(u, 0, w.PlayerSide));
    }

    /// <summary>A search line spreads no wider than the sea about it (AdmiralLayer.SeaRoom): three cruisers off Pungdo sent
    /// to search the mouth of Asan Bay, 15 km visibility, would spread 27 km abreast over the Taean peninsula; they keep to
    /// the sea room, closed up, and none ends up sliding along the coast short of a station ashore.</summary>
    [Fact]
    public void A_search_line_spreads_no_wider_than_the_sea_room()
    {
        var w = new World(WorldTime.FromUtc(1894, 7, 24, 23, 15), 3, Settings, shore: TestLand.Shore);
        var ai = new AiSystem(w);
        w.Apply(Command.SetWeather(15_000));
        var u = Column(w, ai, Class(w, "yoshino"), Earth.Position(37.13, 126.33), 285, 3, kn: 12);
        w.Apply(ai.Orders.Search(u, 37.064, 126.679));
        double widest = 0;
        for (int s = 0; s < 60; s++)
        {
            Run(w, 60);
            var line = w.Groups.Get(u.GroupId)!.Value.Line;
            var guide = w.Ships.Store[w.Ships.Store.SlotOf(line[0])].Position;
            foreach (int e in line)
                widest = Math.Max(widest, Earth.Distance(guide, w.Ships.Store[w.Ships.Store.SlotOf(e)].Position));
        }
        output.WriteLine($"widest from the guide over an hour: {widest / 1000:F1} km");
        Assert.True(widest < 6_000, $"{widest:F0} m");
    }

    [Fact]
    public void Losses_past_doctrines_share_break_a_side_off()
    {
        var (w, ai) = Make();
        int bb = Class(w, "dreadnought");
        var mine = Column(w, ai, bb, Earth.Position(Lat, Lon), 0, 4, side: 1);
        Column(w, ai, bb, Off(90, 22_000), 0, 4, side: 0, kn: 12);
        var (hla, hlo) = LatLon(Off(270, 150_000));
        w.Apply(ai.Orders.Home(1, hla, hlo));
        w.Apply(ai.Orders.SideDoctrine(1, DoctrineField.BreakOffShare, 0.34));
        w.Apply(ai.Orders.Commander(1, CommanderMode.On));
        Run(w, 2 * 60);
        var before = ai.Commanders.PhaseOf(1);
        var line = w.Groups.Get(mine.GroupId)!.Value.Line;
        int a = line[2], b = line[3];
        w.Apply(ShipSystem.Drop(a));   // two of his four gone
        w.Apply(ShipSystem.Drop(b));
        Run(w, 2 * 60);
        output.WriteLine($"before {before}, after {ai.Commanders.PhaseOf(1)}, given {ai.Commanders.GivenOf(mine)}");
        Assert.Equal(CommanderPhase.Battle, before.Phase);
        Assert.Equal((CommanderPhase.Retiring, CommanderReason.BrokenOff), ai.Commanders.PhaseOf(1));
        Assert.Equal((TaskKind.Withdraw, CommanderWhy.BrokenOff), (ai.Commanders.GivenOf(mine).Given, ai.Commanders.GivenOf(mine).Why));
    }

    [Theory]
    [InlineData(NightAction.Avoid)]
    [InlineData(NightAction.Accept)]
    public void By_night_heavy_ships_avoid_action_and_the_flotillas_go_in(NightAction night)
    {
        // a dark night (the Dover Strait's, moonless, the sun 22° down): Jutland's June midnight is a twilight in which a
        // destroyer is made out at 10 km, too light for the flotilla's attack to be worth it (docs/battle/night.md Q7)
        var w = new World(WorldTime.FromUtc(1917, 4, 21, 0), 3, Settings);
        var ai = new AiSystem(w);
        w.Apply(Command.SetWeather(30_000));
        int bb = Class(w, "dreadnought"), dd = Class(w, "m_class");
        var mine = Column(w, ai, bb, Earth.Position(Lat, Lon), 180, 3, side: 1);
        var flotilla = Column(w, ai, dd, Off(90, 2_000), 180, 4, side: 1);
        Column(w, ai, bb, Off(90, 3_000), 180, 1, side: 0);   // a battleship the flotilla's attack is worth making on, 1 km off it (an M class makes her out at 1.4 km on a moonless night)
        w.Apply(ai.Orders.FireAtWill(flotilla));
        var (hla, hlo) = LatLon(Off(270, 150_000));
        w.Apply(ai.Orders.Home(1, hla, hlo));
        w.Apply(ai.Orders.SideDoctrine(1, DoctrineField.NightAction, (double)night));
        w.Apply(ai.Orders.SideDoctrine(1, DoctrineField.NightAttack, 1));
        w.Apply(ShipSystem.LookNow());
        w.Apply(ai.Orders.Commander(1, CommanderMode.On));
        Run(w, 3 * 60);
        var phase = ai.Commanders.PhaseOf(1);
        output.WriteLine($"{night}: phase {phase}; the squadron given {ai.Commanders.GivenOf(mine)}, the flotilla {ai.Commanders.GivenOf(flotilla)}; " +
                         $"the sun {Light.SunElevationDeg(Earth.Position(Lat, Lon), w.Time):F1}°");
        if (night == NightAction.Avoid)
        {
            Assert.Equal(CommanderPhase.Night, phase.Phase);
            Assert.Equal((TaskKind.Withdraw, CommanderWhy.Night), (ai.Commanders.GivenOf(mine).Given, ai.Commanders.GivenOf(mine).Why));
            Assert.Equal((TaskKind.Attack, CommanderWhy.Night), (ai.Commanders.GivenOf(flotilla).Given, ai.Commanders.GivenOf(flotilla).Why));
        }
        else
        {
            Assert.Equal(CommanderPhase.Battle, phase.Phase);
            Assert.Equal(TaskKind.None, ai.Commanders.GivenOf(mine).Given);   // in contact: doctrine fights
        }
    }

    /// <summary>Declining by day doesn't keep his flotillas in by night (the user, 2026-10-20, after the decline was made
    /// to hold): two battlecruisers and a flotilla decline seventeen dreadnoughts at dusk; the battlecruisers go home, the
    /// flotilla keeps touch with the enemy for the night (docs/battle/night.md Q7: it shadows him instead of going home
    /// while the night falls within the hour and a half); once it's dark it's sent in (on the one apart from the others:
    /// against the sixteen the matchup has no attack worth making, by night as by day), and the battlecruisers go on
    /// home. On a dark spring night (the Dover Strait's, moonless): Jutland's June night is a twilight too light for the
    /// attack.</summary>
    [Fact]
    public void Declining_he_still_sends_his_flotillas_in_by_night()
    {
        var w = new World(WorldTime.FromUtc(1917, 4, 20, 19, 32), 3, Settings);   // a few minutes before it's dark (the sun at -6°)
        var ai = new AiSystem(w);
        w.Apply(Command.SetWeather(30_000));
        int bb = Class(w, "dreadnought"), bc = Class(w, "lion"), dd = Class(w, "m_class");
        var mine = Column(w, ai, bc, Earth.Position(Lat, Lon), 0, 2, side: 1);
        var flotilla = Column(w, ai, dd, Off(270, 2_000), 0, 4, side: 1);
        Column(w, ai, bb, Off(90, 12_000), 0, 16, side: 0, kn: 12);
        Column(w, ai, bb, Off(60, 7_000), 0, 1, side: 0, kn: 12);   // one apart: worth the flotilla's attack (the sixteen aren't)
        var (hla, hlo) = LatLon(Off(270, 150_000));
        w.Apply(ai.Orders.Home(1, hla, hlo));
        w.Apply(ai.Orders.SideDoctrine(1, DoctrineField.NightAttack, 1));
        w.Apply(ShipSystem.LookNow());
        w.Apply(ai.Orders.Commander(1, CommanderMode.On));
        Run(w, 2 * 60);
        var dusk = (ai.Commanders.PhaseOf(1), ai.Commanders.GivenOf(flotilla).Given, ai.Commanders.GivenOf(flotilla).Why);
        (TaskKind, CommanderWhy) sent = default;
        double sun = 0;
        for (int m = 0; m < 90 && sent.Item1 != TaskKind.Attack; m++)
        {
            Run(w, 60);
            var g = ai.Commanders.GivenOf(flotilla);
            sent = (g.Given, g.Why);
            sun = Light.SunElevationDeg(Earth.Position(Lat, Lon), w.Time);
        }
        output.WriteLine($"at dusk {dusk}; then the flotilla given {sent} at {w.Time} (the sun {sun:F1}°), the battlecruisers {ai.Commanders.GivenOf(mine)}");
        Assert.Equal((CommanderPhase.Retiring, CommanderReason.Outmatched), dusk.Item1);
        Assert.Equal((TaskKind.Shadow, CommanderWhy.AwaitNight), (dusk.Given, dusk.Why));
        Assert.Equal((TaskKind.Attack, CommanderWhy.Night), sent);
        Assert.True(sun < -5);   // night by the light: a clear sky's falls with the sun about 6° down
        Assert.Equal((CommanderPhase.Retiring, CommanderReason.Outmatched), ai.Commanders.PhaseOf(1));
        Assert.Equal(TaskKind.Withdraw, ai.Commanders.GivenOf(mine).Given);
    }

    [Fact]
    public void Battleships_set_as_a_screen_screen_the_main_body()
    {
        // the player's say over what a squadron is for (docs/battle/admirals-orders.md O6): four dreadnoughts set as a
        // screen screen the main body, and aren't the main body though they're as heavy
        var (w, ai) = Make();
        int bb = Class(w, "dreadnought");
        var main = Column(w, ai, bb, Earth.Position(Lat, Lon), 0, 4);
        var screen = Column(w, ai, bb, Off(270, 6_000), 0, 4);
        w.Apply(ai.Orders.Role(screen, UnitRole.Screen));
        w.Apply(ai.Orders.Commander(0, CommanderMode.On));
        foreach (var u in new[] { main, screen })
        {
            var guide = w.Ships.Store[w.Ships.Store.SlotOf(u.ShipOf(w.Groups))];
            var (la, lo) = LatLon(Off(0, 3_000, Earth.LatLon(guide.Position).Lat, Earth.LatLon(guide.Position).Lon));
            w.Apply(ai.Orders.GoTo(u, la, lo));   // a short plan, soon through
        }
        Run(w, 30 * 60);
        output.WriteLine($"main: given {ai.Commanders.GivenOf(main)}; screen: given {ai.Commanders.GivenOf(screen)}, on {ai.Tasks.Of(screen)}");
        Assert.Equal(TaskKind.Search, ai.Commanders.GivenOf(main).Given);
        Assert.Equal((TaskKind.Screen, main.Id), (ai.Commanders.GivenOf(screen).Given, ai.Commanders.GivenOf(screen).Target));
    }

    /// <summary>A battle squadron alone has nothing to scout for it (docs/battle/allocation.md AL4): its last two ships go
    /// out on its bows as lookouts, 45° off its guide's bow at a share of the visibility, and come back into its line once
    /// the enemy's held. Given a pair of light cruisers, they scout and the squadron keeps its line.</summary>
    [Fact]
    public void A_battle_squadron_alone_puts_lookouts_on_its_bows_and_takes_them_in_at_contact()
    {
        var (w, ai) = Make();
        int bb = Class(w, "dreadnought");
        var main = Column(w, ai, bb, Earth.Position(Lat, Lon), 0, 4);
        w.Apply(ai.Orders.Commander(0, CommanderMode.On));
        Run(w, 80 * 60);   // out on what speed they have over the squadron's: 6 kn, from 1.8 km astern to 9 km off the bow
        var g = w.Groups.Get(main.GroupId)!.Value;
        var store = w.Ships.Store;
        var guide = store[store.SlotOf(g.Guide)];
        double want = Settings.LookoutVisibilityShare * 30_000;
        Assert.Equal(want, g.WingM, 1);
        Assert.Equal(2, g.Wings);
        for (int k = 0; k < 2; k++)
        {
            var p = store[store.SlotOf(g.Line[3 - k])].Position;
            double km = Earth.Distance(guide.Position, p), off = ((Earth.Bearing(guide.Position, p) - guide.HeadingDeg) % 360 + 540) % 360 - 180;
            output.WriteLine($"lookout {k}: {km:0} m, {off:0}° off the bow");
            Assert.InRange(km, 0.8 * want, 1.2 * want);
            Assert.InRange(off, k == 0 ? 35 : -55, k == 0 ? 55 : -35);
        }
        Assert.True(store[store.SlotOf(g.Line[1])].Position is var second && Earth.Distance(guide.Position, second) < 1_000);   // the column keeps two

        // the enemy held: in they come
        int enemy = Class(w, "dreadnought");
        var (la, lo) = LatLon(Off(guide.HeadingDeg, 20_000, Earth.LatLon(guide.Position).Lat, Earth.LatLon(guide.Position).Lon));
        w.Apply(ShipSystem.Spawn(enemy, la, lo, guide.HeadingDeg + 180, 10, 1));
        Run(w, 3 * 60);
        output.WriteLine($"the commander {ai.Commanders.PhaseOf(0)}; wings {g.WingM:0} m");
        Assert.Equal(0, g.Wings);

        // light cruisers to scout (beside a flotilla): the squadron keeps its line
        var (w2, ai2) = Make();
        var main2 = Column(w2, ai2, Class(w2, "dreadnought"), Earth.Position(Lat, Lon), 0, 4);
        var cruisers = Column(w2, ai2, Class(w2, "light_cruiser"), Off(0, 10_000), 0, 2);
        Column(w2, ai2, Class(w2, "m_class"), Off(90, 4_000), 0, 4);   // the boats: by their size, the cruisers aren't
        w2.Apply(ai2.Orders.Commander(0, CommanderMode.On));
        Run(w2, 10 * 60);
        Assert.Equal(UnitRole.Scout, ai2.Roles.Of(cruisers));
        Assert.Equal(0, w2.Groups.Get(main2.GroupId)!.Value.Wings);
    }

    /// <summary>The fast wing's choice (docs/battle/allocation.md AL5): a battleship squadron with battlecruisers beside it
    /// meets the enemy's battlecruisers ahead of his battle line. The battlecruisers are the fast wing (strong, with speed to
    /// spare), left out of the commander's sending by gravity; the line holds its own against what's held, so the wing goes
    /// where it does the most for the least: his battlecruisers, like against like.</summary>
    [Fact]
    public void A_fast_wing_goes_for_the_enemys_battlecruisers()
    {
        var (w, ai) = Make();
        int bb = Class(w, "dreadnought"), bc = Class(w, "lion"), his = Class(w, "seydlitz");
        Column(w, ai, bb, Earth.Position(Lat, Lon), 0, 4);
        var wing = Column(w, ai, bc, Off(90, 8_000), 0, 4);
        int first = w.Ships.NewestEntity + 1;
        Column(w, ai, his, Off(0, 26_000), 180, 4, side: 1);
        Column(w, ai, bb, Off(0, 70_000), 180, 4, side: 1);   // his line, out of sight astern of them
        w.Apply(ai.Orders.Commander(0, CommanderMode.On));
        Run(w, 8 * 60);
        var given = ai.Commanders.GivenOf(wing);
        output.WriteLine($"the commander {ai.Commanders.PhaseOf(0)}; the wing {ai.Roles.Of(wing)}, fast {ai.Roles.IsFastWing(wing)}: given {given}, on {ai.Tasks.Of(wing)}, " +
                         $"fighting {ai.Admirals.Of(wing.GroupId)}");
        Assert.True(ai.Roles.IsFastWing(wing));
        Assert.Contains(given.Why, new[] { CommanderWhy.Flank, CommanderWhy.Wing });
        Assert.InRange(given.Target, first, first + 3);
    }

    [Fact]
    public void A_worn_flotilla_regroups_into_a_like_one_in_sight()
    {
        var (w, ai) = Make();
        int dd = Class(w, "m_class"), lc = Class(w, "light_cruiser");
        int first = w.Ships.NewestEntity + 1;
        var worn = Column(w, ai, dd, Earth.Position(Lat, Lon), 0, 4);
        var whole = Column(w, ai, dd, Off(90, 3_000), 0, 4);
        var cruisers = Column(w, ai, lc, Off(270, 3_000), 0, 2);
        w.Apply(ai.Orders.Commander(0, CommanderMode.On));
        Run(w, 2 * 60);
        Assert.Equal(0, ai.Regroup.Count);   // nothing lost, nothing regrouped
        w.Apply(DamageSystem.Sink(first + 2, Fleetwright.Sim.Combat.LossKind.Foundered));
        w.Apply(DamageSystem.Sink(first + 3, Fleetwright.Sim.Combat.LossKind.Foundered));
        Run(w, 4 * 60);
        output.WriteLine($"merges {ai.Regroup.Count}: " + string.Join(", ", Enumerable.Range(0, ai.Regroup.Count).Select(i => ai.Regroup[i])));
        Assert.Null(w.Groups.Get(worn.GroupId));
        Assert.Equal(6, w.Groups.Get(whole.GroupId)!.Value.Members.Count);
        Assert.Equal(new[] { first, first + 1 }, w.Groups.Get(whole.GroupId)!.Value.Members.ToArray().Skip(4));
        Assert.Equal(2, w.Groups.Get(cruisers.GroupId)!.Value.Members.Count);   // not alike: not into the cruisers
        Assert.Equal(1, ai.Regroup.Count);
    }

    [Fact]
    public void Units_through_with_their_tasks_are_given_their_roles()
    {
        var (w, ai) = Make();
        int bb = Class(w, "dreadnought"), lc = Class(w, "light_cruiser"), dd = Class(w, "m_class");
        var main = Column(w, ai, bb, Earth.Position(Lat, Lon), 0, 4);
        var heavy = Column(w, ai, bb, Off(270, 6_000), 0, 1);
        var scout = Column(w, ai, lc, Off(0, 10_000), 0, 2);
        var flotilla = Column(w, ai, dd, Off(90, 4_000), 0, 4);
        w.Apply(ai.Orders.Commander(0, CommanderMode.On));
        foreach (var u in new[] { main, heavy, scout, flotilla })
        {
            var guide = w.Ships.Store[w.Ships.Store.SlotOf(u.ShipOf(w.Groups))];
            var (la, lo) = LatLon(Off(0, 3_000, Earth.LatLon(guide.Position).Lat, Earth.LatLon(guide.Position).Lon));
            w.Apply(ai.Orders.GoTo(u, la, lo));   // a short plan, soon through
        }
        Run(w, 30 * 60);
        foreach (var (u, name) in new[] { (main, "main"), (heavy, "heavy"), (scout, "scout"), (flotilla, "flotilla") })
            output.WriteLine($"{name}: given {ai.Commanders.GivenOf(u)}, on {ai.Tasks.Of(u)}");
        Assert.Equal(TaskKind.Search, ai.Commanders.GivenOf(main).Given);
        Assert.Equal((TaskKind.Join, main.Id), (ai.Commanders.GivenOf(heavy).Given, ai.Commanders.GivenOf(heavy).Target));
        Assert.Equal(main.GroupId, w.Groups.Of(heavy.Entity)?.GroupId);   // concentrated: in the main body's line
        Assert.Equal((TaskKind.Scout, main.Id), (ai.Commanders.GivenOf(scout).Given, ai.Commanders.GivenOf(scout).Target));
        Assert.Equal((TaskKind.Screen, main.Id), (ai.Commanders.GivenOf(flotilla).Given, ai.Commanders.GivenOf(flotilla).Target));
        foreach (var u in new[] { main, scout, flotilla })
            Assert.Equal(TaskState.OnTask, ai.Tasks.Of(u).Status);
    }
    /// <summary>A run (⇧Space, docs/map-ui/input.md T1) ends at the end of a plan the player gave by hand: not at a step
    /// with more to come, and then the clock is back at the run's speed, the fine tier no longer held.</summary>
    [Fact]
    public void A_run_ends_when_a_plan_given_by_hand_ends()
    {
        var (w, ai) = Make();
        w.Apply(Command.SetPlayerSide(0));
        var u = Column(w, ai, Class(w, "dreadnought"), Earth.Position(Lat, Lon), 0, 1);
        var (la, lo) = LatLon(Off(0, 8_000));
        var (lb, lb2) = LatLon(Off(0, 16_000));
        w.Apply(ai.Orders.ByHand.GoTo(u, la, lo, 18));
        w.Apply(UnitOrders.Then(ai.Orders.ByHand.GoTo(u, lb, lb2, 18)));
        w.Apply(Command.SetSpeed(w.Settings.MaxSpeed, ClockHold.Fine, runBack: 10));
        double first = double.NaN, end = double.NaN;
        for (double s = 0; s < 2 * 3600 && double.IsNaN(end); s += 10)
        {
            Run(w, 10);
            if (double.IsNaN(first) && ai.Tasks.QueuedOf(u) == 0)
            {
                first = s;
                Assert.True(w.RunBack > 0, "the plan's first step ended the run");
            }
            if (w.RunBack == 0)
                end = s;
        }
        output.WriteLine($"the first step done at {first / 60:F0} min, the run ended at {end / 60:F0} min");
        Assert.InRange(end, first + 10 * 60, first + 30 * 60);   // the second 8 km at 18 kn
        Assert.Equal((10.0, false, false), (w.Speed, w.FineHeld, w.Paused));
    }

    /// <summary>A run meeting an encounter of the player's drops by its rule, to the run's speed or the rule's if slower,
    /// the run over: slowed to 100x, the run's 60x; paused, at the rule's 1x.</summary>
    [Fact]
    public void A_run_drops_by_the_encounter_rule()
    {
        var (w, ai) = Make();
        w.Apply(Command.SetPlayerSide(0));
        int bb = Class(w, "dreadnought");
        Column(w, ai, bb, Earth.Position(Lat, Lon), 90, 1);
        Column(w, ai, bb, Off(90, 40_000), 270, 1, side: 1);
        w.Apply(Command.SetInterest(InterestKind.Own, InterestAction.Slow, 100));
        w.Apply(Command.SetSpeed(w.Settings.MaxSpeed, ClockHold.Fine, runBack: 60));
        for (int i = 0; i < 360 && w.RunBack > 0; i++)
            Run(w, 10);
        Assert.Equal((0.0, 60.0, false), (w.RunBack, w.Speed, w.Paused));
    }

    [Fact]
    public void A_run_paused_by_the_encounter_rule_is_at_its_speed()
    {
        var (w, ai) = Make();
        w.Apply(Command.SetPlayerSide(0));
        int bb = Class(w, "dreadnought");
        Column(w, ai, bb, Earth.Position(Lat, Lon), 90, 1);
        Column(w, ai, bb, Off(90, 40_000), 270, 1, side: 1);
        w.Apply(Command.SetSpeed(w.Settings.MaxSpeed, ClockHold.Fine, runBack: 60));
        for (int i = 0; i < 360 && w.RunBack > 0; i++)
            Run(w, 10);
        Assert.Equal((0.0, 1.0, true), (w.RunBack, w.Speed, w.Paused));
    }

    /// <summary>bugs.md's Victory and the Dreadnought (2026-10-19): at 4.8 km, both commanders on, on either side. The
    /// Dreadnought's commander doesn't withdraw her (the matchup has her the stronger at every range: Victory's 152s put
    /// her out a tenth of a percent a hit, her 12" Victory a tenth), and Victory's band is where her light, quick guns do
    /// best, close in, not doctrine's share of their reach (~10 km), though outgunned she turns away.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_dreadnought_isnt_withdrawn_from_victory_whose_band_is_close_in(int victorySide)
    {
        var (w, ai) = Make();
        int v = w.Ships.AddClass(Fleet.Get("victory_1944").Class!), d = w.Ships.AddClass(Fleet.Get("dreadnought").Class!);
        var (la, lo) = LatLon(Earth.Position(Lat, Lon));
        var (lb, lob) = LatLon(Off(90, 4_800));
        w.Apply(ShipSystem.Spawn(v, la, lo, 0, 10, (byte)victorySide));
        w.Apply(ShipSystem.Spawn(d, lb, lob, 0, 10, (byte)(1 - victorySide)));
        w.Apply(ai.Orders.Commander(0, CommanderMode.On));
        w.Apply(ai.Orders.Commander(1, CommanderMode.On));
        w.Apply(ai.Orders.ByHand.Fight(Unit.Ship(1)));   // Victory told to fight: her band (her commander would take her home)
        double band = 0;
        for (int m = 0; m < 10; m++)
        {
            Run(w, 60);
            if (band == 0)
                band = ai.Captains.BandOf(1);   // her first judgement, at 4.8 km (outgunned, she turns away after)
            Assert.NotEqual(CommanderPhase.Retiring, ai.Commanders.PhaseOf(1 - victorySide).Phase);
        }
        output.WriteLine($"Victory on side {victorySide}: her band {band:F0} m; the Dreadnought's side {ai.Commanders.PhaseOf(1 - victorySide)}");
        Assert.InRange(band, 1, 4_000);
    }
}
