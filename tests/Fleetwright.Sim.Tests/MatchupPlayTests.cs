using Fleetwright.Sim.Ai;
using Fleetwright.Sim.Ai.Admirals;
using Fleetwright.Sim.Ai.Captains;
using Fleetwright.Sim.Ai.Commanders;
using Fleetwright.Sim.Ai.Knowledge;
using Fleetwright.Sim.Ai.Tasks;
using Fleetwright.Sim.Core;
using Xunit.Abstractions;

namespace Fleetwright.Sim.Tests;

/// <summary>The matchup played out (docs/battle/command.md 5.1g, piece 3), on the 1914 classes: a light cruiser hunts a
/// destroyer and runs from a battleship; a pack of destroyers presses its attack home on a battleship; a commander sends
/// his light cruisers after the enemy's destroyers and his battle squadron after the enemy's.</summary>
public class MatchupPlayTests(ITestOutputHelper output)
{
    static readonly WorldTime Start = WorldTime.FromUtc(1916, 5, 31, 12);
    static readonly SimSettings Settings = SimSettings.Load(Path.Combine(Fleet.Repo, "Content", "Sim", "settings.json"));
    const double Lat = 56.0, Lon = 4.0;

    /// <summary>A pack of V25s worth an attack on a lone Iron Duke by day (docs/battle/balance.md P11: from about 31).</summary>
    const int Pack = 36;

    static (World W, AiSystem Ai, Dictionary<string, int> Ids) Make(SimSettings? settings = null)
    {
        var w = new World(Start, 5, settings ?? Settings);
        var ai = new AiSystem(w);
        w.Apply(Command.SetWeather(30_000));
        var ids = MatchupTests.Classes.Value.ToDictionary(kv => kv.Key, kv => w.Ships.AddClass(kv.Value));
        return (w, ai, ids);
    }

    static Vec3d Off(double bearing, double m)
    {
        var p = Earth.Position(Lat, Lon);
        var f = Earth.Forward(p, bearing);
        Earth.Advance(ref p, ref f, m);
        return p;
    }

    /// <summary>n ships of a class in a column from a point (a squadron if more than one); the unit.</summary>
    static Unit Column(World w, int cls, Vec3d at, double heading, int n, byte side, double kn = 15, Formation formation = Formation.Column)
    {
        int first = w.Ships.NewestEntity + 1;
        var f = Earth.Forward(at, heading + 180);
        var p = at;
        for (int i = 0; i < n; i++)
        {
            var (la, lo) = Earth.LatLon(p);
            w.Apply(ShipSystem.Spawn(cls, la, lo, heading, kn, side));
            Earth.Advance(ref p, ref f, 500);
        }
        if (n == 1)
            return Unit.Ship(first);
        w.Apply(GroupSystem.Create(first, formation, 500));
        int g = w.Groups[w.Groups.Count - 1].GroupId;
        for (int e = first + 1; e < first + n; e++)
            w.Apply(GroupSystem.Add(g, e));
        return Unit.Group(g);
    }

    static double Apart(World w, int a, int b) =>
        Earth.Distance(w.Ships.Store[w.Ships.Store.SlotOf(a)].Position, w.Ships.Store[w.Ships.Store.SlotOf(b)].Position);

    [Theory]
    [InlineData("v25", true)]
    [InlineData("iron_duke", false)]
    public void A_light_cruiser_hunts_a_destroyer_and_runs_from_a_battleship(string enemy, bool closes)
    {
        var (w, ai, ids) = Make();
        Column(w, ids["arethusa"], Earth.Position(Lat, Lon), 0, 1, side: 0, kn: 20);
        Column(w, ids[enemy], Off(90, 16_000), 0, 1, side: 1, kn: 15);
        w.Apply(ShipSystem.LookNow());
        w.AdvanceTo(Start + 30_000);
        w.Apply(ai.Orders.Fight(Unit.Ship(1)));
        double before = Apart(w, 1, 2);
        w.AdvanceTo(w.Time + 10 * 60_000);
        double after = w.Ships.Store.SlotOf(2) >= 0 ? Apart(w, 1, 2) : 0;
        output.WriteLine($"Arethusa against a {enemy}: {before / 1000:F1} km, ten minutes on {after / 1000:F1} km");
        if (closes)
            Assert.True(after < before - 3_000, "she closes him");
        else
            Assert.True(after > before, "she runs");
    }

    [Fact]
    public void A_pack_of_destroyers_presses_its_attack_home_on_a_battleship()
    {
        // the attack alone: hits do no damage, so neither side's luck with the guns decides it (a battleship blown up by
        // the boats' 4" before they're in, or the guide crippled; docs/battle/bugs.md "The AI")
        var (w, ai, ids) = Make(Settings with { HitsDoDamage = false });
        w.Apply(ai.Orders.SideDoctrine(1, DoctrineField.TorpedoAttack, (double)TorpedoAttack.Together));
        var bb = Column(w, ids["iron_duke"], Earth.Position(Lat, Lon), 180, 1, side: 0, kn: 15);
        // thirty-six: by day since P11 (docs/battle/balance.md: the torpedoes as play gives them) a pack is worth her only from
        // about thirty-one (sixteen since the torpedo officer's judgement, docs/battle/night.md Q12f)
        var pack = Column(w, ids["v25"], Off(90, 15_000), 270, Pack, side: 1, kn: 25, Formation.LineAbreast);
        w.Apply(ShipSystem.LookNow());
        w.AdvanceTo(Start + 30_000);
        w.Apply(ai.Orders.Fight(pack));
        var seen = new List<AttackPhase>();
        double gaining = double.MaxValue;
        // an hour: gaining its bearing out of her secondaries' reach takes it the gain's full 15 minutes (balance.md BL5h)
        for (int t = 0; t < 60 * 60 && w.Torpedoes.Fired == 0; t += 10)
        {
            w.AdvanceTo(w.Time + 10_000);
            var phase = ai.Admirals.AttackOf(pack.GroupId).Phase;
            var guide = w.Ships.Store[w.Ships.Store.SlotOf(w.Groups.GuideShip(w.Groups.Get(pack.GroupId)!.Value))];
            if (phase == AttackPhase.Gain)
                gaining = Math.Min(gaining, Earth.Distance(guide.Position, w.Ships.Store[w.Ships.Store.SlotOf(1)].Position));
            if (seen.Count == 0 || seen[^1] != phase)
            {
                seen.Add(phase);
                var g = w.Ships.Store[w.Ships.Store.SlotOf(w.Groups.GuideShip(w.Groups.Get(pack.GroupId)!.Value))];
                output.WriteLine($"  {t + 10} s: {phase}, {Earth.Distance(g.Position, w.Ships.Store[w.Ships.Store.SlotOf(1)].Position):0} m off her");
            }
        }
        output.WriteLine($"phases {string.Join(" > ", seen)}; torpedoes {w.Torpedoes.Fired}; nearest her while gaining {gaining:0} m");
        Assert.Contains(AttackPhase.Run, seen);
        Assert.True(w.Torpedoes.Fired > 0, "the pack fired");
        Assert.True(gaining > 10_000, "it gains its bearing out of her secondaries' reach");
        _ = bb;
    }

    [Fact]
    public void An_attacks_gain_has_one_budget_however_often_its_target_turns_away()
    {
        // docs/battle/bugs.md (balance.md BL5h: the Jutland's gains a median 45 min): the pack on a lone battleship that
        // turns straight away from it whenever it runs in, and back south while it gains, so its runs fall back to gaining;
        // the gain's 15 minutes run from the attack's first gain, not from each fallback, and once they're gone a target
        // turned away ends the attack
        var (w, ai, ids) = Make(Settings with { HitsDoDamage = false });
        w.Apply(ai.Orders.SideDoctrine(1, DoctrineField.TorpedoAttack, (double)TorpedoAttack.Together));
        var bb = Column(w, ids["iron_duke"], Earth.Position(Lat, Lon), 180, 1, side: 0, kn: 21);
        var pack = Column(w, ids["v25"], Off(90, 15_000), 270, Pack, side: 1, kn: 25, Formation.LineAbreast);
        w.Apply(ShipSystem.LookNow());
        w.AdvanceTo(Start + 30_000);
        w.Apply(ai.Orders.Fight(pack));
        w.Apply(ai.Orders.Speed(Unit.Ship(1), 21));
        double gaining = 0;
        int fallbacks = 0;
        long first = -1;
        var seen = new List<AttackPhase>();
        for (int t = 0; t < 60 * 60; t += 10)
        {
            var was = ai.Admirals.AttackOf(pack.GroupId).Phase;
            var her = w.Ships.Store[w.Ships.Store.SlotOf(1)];
            var them = w.Ships.Store[w.Ships.Store.SlotOf(w.Groups.GuideShip(w.Groups.Get(pack.GroupId)!.Value))];
            w.Apply(ai.Orders.Course(Unit.Ship(1), was == AttackPhase.Run ? Earth.Bearing(them.Position, her.Position) : 180));
            w.AdvanceTo(w.Time + 10_000);
            var phase = ai.Admirals.AttackOf(pack.GroupId).Phase;
            if (was == AttackPhase.Run && phase == AttackPhase.Gain)
                fallbacks++;
            if (phase != AttackPhase.None && first < 0)
                first = t;
            if (phase == AttackPhase.Gain)
                gaining += 10;
            if (seen.Count == 0 || seen[^1] != phase)
                seen.Add(phase);
            if (first >= 0 && phase is AttackPhase.Away or AttackPhase.Fire)
                break;
        }
        output.WriteLine($"phases {string.Join(" > ", seen)}; gaining {gaining:0} s in all, {fallbacks} runs fallen back; torpedoes {w.Torpedoes.Fired}");
        Assert.True(first >= 0, "it attacked");
        Assert.True(gaining <= Settings.AttackGainMaxMs / 1000.0 + 10, $"{gaining:0} s gaining");
        _ = bb;
    }

    /// <summary>An attack taken up by doctrine is judged again as it goes (docs/battle/balance.md BL5, proposal 1: the
    /// Heligoland boats pressed on as the British came up out of the mist): the pack begins on a lone battleship, her
    /// squadron comes up while it gains its position, and it gives the attack up and runs before its signal.</summary>
    [Fact]
    public void A_pack_gives_its_attack_up_when_the_enemy_it_meets_grows_too_strong()
    {
        var (w, ai, ids) = Make(Settings with { HitsDoDamage = false });
        w.Apply(ai.Orders.SideDoctrine(1, DoctrineField.TorpedoAttack, (double)TorpedoAttack.Together));
        Column(w, ids["iron_duke"], Earth.Position(Lat, Lon), 180, 1, side: 0, kn: 15);
        var pack = Column(w, ids["v25"], Off(90, 15_000), 270, Pack, side: 1, kn: 25, Formation.LineAbreast);
        w.Apply(ShipSystem.LookNow());
        w.AdvanceTo(Start + 30_000);
        w.Apply(ai.Orders.Fight(pack));
        for (int t = 0; t < 10 * 60 && ai.Admirals.AttackOf(pack.GroupId).Phase == AttackPhase.None; t += 5)
            w.AdvanceTo(w.Time + 5_000);
        var began = ai.Admirals.AttackOf(pack.GroupId).Phase;
        // her squadron comes up, in sight of the pack at once
        var squadron = Column(w, ids["iron_duke"], Off(0, 4_000), 180, 6, side: 0, kn: 15);
        w.Apply(ai.Orders.HoldFire(squadron));
        w.Apply(ShipSystem.LookNow());
        var seen = new List<AttackPhase>();
        for (int t = 0; t < 2 * 60; t += 5)
        {
            w.AdvanceTo(w.Time + 5_000);
            var phase = ai.Admirals.AttackOf(pack.GroupId).Phase;
            if (seen.Count == 0 || seen[^1] != phase)
                seen.Add(phase);
        }
        output.WriteLine($"began {began}; then {string.Join(" > ", seen)}; the pack {ai.Admirals.Of(pack.GroupId)}; torpedoes {w.Torpedoes.Fired}");
        Assert.True(began is AttackPhase.Gain or AttackPhase.Run, "the attack began");
        Assert.Equal(AttackPhase.None, ai.Admirals.AttackOf(pack.GroupId).Phase);
        Assert.Equal(CaptainOrder.Run, ai.Admirals.Of(pack.GroupId).Order);
        Assert.Equal(0, w.Torpedoes.Fired);
    }

    /// <summary>A search's line is its admiral's call (docs/battle/balance.md BL5, the user's 2026-10-31): a force spreads
    /// every ship abreast while nothing's known out there, or while each squadron could get away from what is (light
    /// cruisers from a battle squadron); slow battleships that a faster enemy force could catch and beat one squadron at
    /// a time search closed up.</summary>
    [Theory]
    [InlineData("arethusa", null, true)]
    [InlineData("arethusa", "iron_duke", true)]
    [InlineData("iron_duke", "derfflinger", false)]
    public void A_force_spreads_to_search_when_its_admiral_judges_the_risk_worth_it(string own, string? known, bool spreads)
    {
        var (w, ai, ids) = Make();
        var a = Column(w, ids[own], Earth.Position(Lat, Lon), 0, 2, side: 0);
        var b = Column(w, ids[own], Off(90, 3_000), 0, 2, side: 0);
        w.Apply(GroupSystem.Form(a.GroupId, Formation.LineAbreast, 3_000));
        int force = w.Groups.Get(a.GroupId)!.Value.Parent;
        w.Apply(GroupSystem.Enter(force, b.GroupId));
        if (known != null)
        {
            // five: since EX7 the matchup reads the 13.5" over the 12" by its mass, more than the damage model gives
            // (docs/battle/explosions.md EX7), so two Iron Dukes against four judge 0.53, just over the bar; four again
            // once the matchup reads the fuze's depth (PM)
            var enemy = Column(w, ids[known], Off(0, 18_000), 180, 5, side: 1);
            w.Apply(ai.Orders.HoldFire(enemy));
        }
        w.Apply(ShipSystem.LookNow());
        w.AdvanceTo(Start + 30_000);
        int line = ai.Admirals.SearchLine(new AiContext(w, new NavyPicture(w), ai.Id), Unit.Group(force));
        output.WriteLine($"{own} x4 in two squadrons, {known ?? "nothing"} known: searches {line} abreast");
        Assert.Equal(spreads ? 4 : 1, line);
    }

    [Fact]
    public void Light_cruisers_go_for_the_destroyers_and_the_battle_squadron_for_the_battle_squadron()
    {
        // both enemy groups in sight but out of contact (beyond the fight radius, here 15 km: closer, a fight is
        // doctrine's, not his); the battle squadron the graver, nearest the line
        var (w, ai, ids) = Make(Settings with { FightCompareM = 15_000 });
        var line = Column(w, ids["iron_duke"], Earth.Position(Lat, Lon), 0, 4, side: 0);
        var cruisers = Column(w, ids["arethusa"], Off(270, 6_000), 0, 4, side: 0);
        var boats = Column(w, ids["v25"], Off(90, 18_000), 0, 4, side: 1, kn: 12, Formation.LineAbreast);
        var battle = Column(w, ids["derfflinger"], Off(0, 20_000), 180, 3, side: 1, kn: 12);
        w.Apply(ai.Orders.HoldFire(line));
        w.Apply(ai.Orders.HoldFire(cruisers));
        w.Apply(ShipSystem.LookNow());
        w.Apply(ai.Orders.Commander(0, CommanderMode.On));
        w.AdvanceTo(Start + 3 * 60_000);
        var pic = w.Sightings.Of(0);
        output.WriteLine($"phase {ai.Commanders.PhaseOf(0)}; contacts {pic?.Count}: {string.Join(", ", Enumerable.Range(0, pic?.Count ?? 0).Select(i => $"{pic![i].Entity} {pic[i].Level}{(pic[i].InSight ? "" : "?")}"))}");
        var toLine = ai.Commanders.GivenOf(line);
        var toCruisers = ai.Commanders.GivenOf(cruisers);
        int Group(int target) => w.Groups.Of(target)?.GroupId ?? 0;
        output.WriteLine($"the line given {toLine} (target's group {Group(toLine.Target)}); the cruisers {toCruisers} (target's group {Group(toCruisers.Target)}); " +
                         $"enemy groups: battle {battle.GroupId}, boats {boats.GroupId}");
        Assert.Equal((TaskKind.Intercept, CommanderWhy.Contact), (toLine.Given, toLine.Why));
        Assert.Equal(battle.GroupId, Group(toLine.Target));
        Assert.Equal((TaskKind.Intercept, CommanderWhy.Contact), (toCruisers.Given, toCruisers.Why));
        Assert.Equal(boats.GroupId, Group(toCruisers.Target));
    }
}
