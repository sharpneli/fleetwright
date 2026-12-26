using Fleetwright.Sim.Ai;
using Fleetwright.Sim.Ai.Captains;
using Fleetwright.Sim.Ai.Commanders;
using Fleetwright.Sim.Ai.Tasks;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;
using Xunit;
using Xunit.Abstractions;

namespace Fleetwright.Sim.Tests;

/// <summary>Long shots (docs/battle/torpedo-use.md TU7): torpedoes from as far as they run, on an order only, the player's or
/// a retiring commander's; one spread a boat, then away.</summary>
public class LongShotTests(ITestOutputHelper output)
{
    static readonly SimSettings Settings = SimSettings.Load(Path.Combine(Fleet.Repo, "Content", "Sim", "settings.json")) with { Smoke = false };
    static readonly WorldTime Start = WorldTime.FromUtc(1916, 5, 31, 14, 0);
    const double Lat = 56.5, Lon = 4;

    static Vec3d Off(double bearing, double m)
    {
        var p = Earth.Position(Lat, Lon);
        var f = Earth.Forward(p, bearing);
        Earth.Advance(ref p, ref f, m);
        return p;
    }

    static Unit Column(World w, AiSystem ai, string design, Vec3d at, double heading, int n, byte side, double kn)
    {
        int cls = w.Ships.AddClass(Fleet.Scenario(design)), first = w.Ships.NewestEntity + 1;
        var f = Earth.Forward(at, heading + 180);
        for (int i = 0; i < n; i++)
        {
            var (la, lo) = Earth.LatLon(at);
            w.Apply(ShipSystem.Spawn(cls, la, lo, heading, kn, side));
            Earth.Advance(ref at, ref f, 600);
        }
        if (n == 1)
            return Unit.Ship(first);
        w.Apply(GroupSystem.Create(first));
        int g = w.Groups.Of(first)!.Value.GroupId;
        for (int i = 1; i < n; i++)
            w.Apply(GroupSystem.Add(g, first + i));
        return Unit.Group(g);
    }

    /// <summary>The spreads fired by a side since a mark: who, how many torpedoes, how far off the target.</summary>
    static void Read(World w, byte side, ref long seen, List<(int Boat, int N, double M)> into)
    {
        var store = w.Ships.Store;
        for (long i = w.CombatLog.Written - seen - 1; i >= 0; i--)
            if (w.CombatLog.Newest((int)i) is { Kind: CombatEvent.Torpedoes } e && store.SlotOf(e.Shooter) is int a and >= 0 && store[a].Side == side)
                into.Add((e.Shooter, e.Count, store.SlotOf(e.Target) is int b and >= 0 ? Earth.Distance(store[a].Position, store[b].Position) : double.NaN));
        seen = w.CombatLog.Written;
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(4, true)]
    [InlineData(1, false)]
    public void Told_to_each_boat_fires_one_spread_from_afar_and_turns_away(int boats, bool divided)
    {
        // boats ahead of a line of dreadnoughts coming on, too far for the captains' own rule; her guns do nothing: the
        // order's steps are the test, not who lives
        var w = new World(Start, 3, Settings with { HitsDoDamage = false });
        var ai = new AiSystem(w);
        w.Apply(Command.SetWeather(30_000));
        var flotilla = Column(w, ai, "m_class", Off(0, 11_000), 90, boats, 0, 20);
        var line = Column(w, ai, "dreadnought", Off(0, 0), 0, 3, 1, 18);
        w.Apply(ai.Orders.SideDoctrine(1, DoctrineField.TurnAwayDeg, 0));   // she holds on
        if (divided)
            w.Apply(GroupSystem.Divide(flotilla.GroupId, 2));
        int target = w.Groups.GuideShip(w.Groups.Get(line.GroupId)!.Value);
        w.Apply(ShipSystem.LookNow());
        w.Apply(ai.Orders.ByHand.LongShots(flotilla, target));
        long seen = w.CombatLog.Written;
        var fired = new List<(int Boat, int N, double M)>();
        int over = -1;
        for (int s = 10; s <= 25 * 60; s += 10)
        {
            w.AdvanceTo(Start + s * 1000L);
            Read(w, 0, ref seen, fired);
            if (over < 0 && ai.Tasks.Of(flotilla).Status is TaskState.Done or TaskState.Cant)
                over = s;
        }
        var t = Fleet.Scenario("m_class").Torpedoes[0];
        double worth = Matchup.TorpedoReachM(t, 18 * Handling.MsPerKnot, Fleet.Scenario("dreadnought").Length, Settings, Settings.TorpedoFireShare, slow: true);
        output.WriteLine($"fired {string.Join(", ", fired.Select(f => $"{f.Boat}: {f.N} at {f.M:0} m"))}; worth firing at will from {worth:0} m; over at {over} s: {ai.Tasks.Of(flotilla)}");
        Assert.NotEmpty(fired);
        Assert.True(2 * fired.Select(f => f.Boat).Distinct().Count() >= boats, "half the boats or more got theirs away");
        Assert.All(fired, f => Assert.True(f.M > 1.3 * worth, $"{f.M:0} m"));
        Assert.All(fired.GroupBy(f => f.Boat), g => Assert.True(g.Sum(f => f.N) <= Settings.TorpedoSpread, $"{g.Key} fired {g.Sum(f => f.N)}"));
        Assert.True(over > 0, "the order's done");
        Assert.Equal((TaskState.Done, TaskReason.Fired), (ai.Tasks.Of(flotilla).Status, ai.Tasks.Of(flotilla).Reason));
    }

    [Fact]
    public void On_an_attacks_signal_a_boat_far_down_the_line_keeps_her_torpedoes()
    {
        // sixteen boats in one column, nine km of it, told to attack: the guide signals from where a torpedo is worth firing,
        // and only those near enough themselves fire on it (in the Jutland the rear boats had fired at 7-9 km)
        var w = new World(Start, 3, Settings with { HitsDoDamage = false });
        var ai = new AiSystem(w);
        w.Apply(Command.SetWeather(30_000));
        var flotilla = Column(w, ai, "m_class", Off(0, 9_000), 180, 16, 0, 20);
        var target = Column(w, ai, "dreadnought", Off(0, 0), 90, 1, 1, 12);
        w.Apply(ShipSystem.LookNow());
        w.Apply(ai.Orders.ByHand.Attack(flotilla, target.Entity));
        long seen = w.CombatLog.Written;
        var fired = new List<(int Boat, int N, double M)>();
        for (int s = 10; s <= 40 * 60; s += 10)
        {
            w.AdvanceTo(Start + s * 1000L);
            Read(w, 0, ref seen, fired);
        }
        var t = Fleet.Scenario("m_class").Torpedoes[0];
        double worth = Matchup.TorpedoReachM(t, 12 * Handling.MsPerKnot, Fleet.Scenario("dreadnought").Length, Settings, Settings.TorpedoFireShare, slow: true);
        output.WriteLine($"fired {string.Join(", ", fired.Select(f => $"{f.Boat}: {f.N} at {f.M:0} m"))}; worth firing from {worth:0} m");
        Assert.NotEmpty(fired);
        Assert.All(fired, f => Assert.True(f.M < 1.3 * worth, $"{f.M:0} m"));
    }

    /// <summary>A battle squadron with its flotilla running from three times its strength at a range astern: what the
    /// flotilla was given, how often, and how far from the enemy it fired.</summary>
    (int Sent, bool Retired) Retreat(double asternM, double minutes)
    {
        var w = new World(Start, 3, Settings);
        var ai = new AiSystem(w);
        w.Apply(Command.SetWeather(30_000));
        var line = Column(w, ai, "dreadnought", Off(0, 0), 0, 2, 0, 18);
        var flotilla = Column(w, ai, "m_class", Off(90, 2_500), 0, 6, 0, 18);
        Column(w, ai, "super_dreadnought", Off(180, asternM), 0, 6, 1, 21);
        w.Apply(ai.Orders.Screen(flotilla, line, 3_000));
        var (hla, hlo) = Earth.LatLon(Off(0, 200_000));
        w.Apply(ai.Orders.Home(0, hla, hlo));
        w.Apply(ShipSystem.LookNow());
        w.Apply(ai.Orders.Commander(0, CommanderMode.On));
        w.Apply(ai.Orders.Commander(1, CommanderMode.On));
        long seen = w.CombatLog.Written;
        var fired = new List<(int Boat, int N, double M)>();
        int sent = 0;
        bool on = false;
        var whys = new List<(CommanderPhase, CommanderWhy)>();
        for (double s = 0; s < minutes * 60; s += 10)
        {
            w.AdvanceTo(w.Time + 10_000);
            Read(w, 0, ref seen, fired);
            var why = ai.Commanders.GivenOf(flotilla).Why;
            if (whys.Count == 0 || whys[^1] != (ai.Commanders.PhaseOf(0).Phase, why))
                whys.Add((ai.Commanders.PhaseOf(0).Phase, why));
            sent += why == CommanderWhy.LongShots && !on ? 1 : 0;
            on = why == CommanderWhy.LongShots;
        }
        output.WriteLine($"enemy {asternM / 1000:0} km astern: sent {sent}; {string.Join(" > ", whys)}; fired {string.Join(", ", fired.Select(f => $"{f.Boat}: {f.N} at {f.M:0} m"))}");
        return (sent, whys.Any(x => x.Item1 == CommanderPhase.Retiring));
    }

    [Fact]
    public void A_retiring_commander_covers_his_heavy_ships_with_them_once_and_only_when_pressed()
    {
        var pressed = Retreat(9_000, 45);
        Assert.Equal((1, true), pressed);
        Assert.Equal((0, true), Retreat(16_000, 5));   // after them, but not near yet: kept
    }
}
