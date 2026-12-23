using Fleetwright.Sim.Ai;
using Fleetwright.Sim.Ai.Admirals;
using Fleetwright.Sim.Ai.Captains;
using Fleetwright.Sim.Ai.Commanders;
using Fleetwright.Sim.Ai.Tasks;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;
using Xunit.Abstractions;

namespace Fleetwright.Sim.Tests;

/// <summary>The admiral's orders (docs/battle/admirals-orders.md): screens sharing an arc (O1c: one on the bearing
/// screened on, two on either bow, more spread evenly; a force hands Screen to its squadrons; only the screen nearest an
/// attack counter-attacks), a lone flotilla divided by its own admiral and never the player's, Divide and Merge, where
/// the arc sits (O5), roles (O6), the chain of command (O7), battle decisions down it (O7b), torpedoes or guns by the
/// matchup (O7c) and Deploy as an order (O2). Clear weather, guns held all
/// round (only the steering is measured), and no line turns away.</summary>
public class AdmiralOrdersTests(ITestOutputHelper output)
{
    static readonly WorldTime Start = WorldTime.FromUtc(1916, 5, 31, 14);
    static readonly SimSettings Settings = SimSettings.Load(Path.Combine(Fleet.Repo, "Content", "Sim", "settings.json")) with { Smoke = false };

    static ShipState Ship(World w, int e) => w.Ships.Store[w.Ships.Store.SlotOf(e)];

    static Vec3d Off(Vec3d from, double bearing, double m)
    {
        var f = Earth.Forward(from, bearing);
        Earth.Advance(ref from, ref f, m);
        return from;
    }

    /// <summary>A column of n ships of a class from a point astern along a heading, 500 m apart, in a squadron; its id.</summary>
    static int Column(World w, AiSystem ai, int cls, Vec3d at, double heading, int n, double kn, byte side = 0)
    {
        int first = w.Ships.NewestEntity + 1;
        var p = at;
        for (int i = 0; i < n; i++)
        {
            var (la, lo) = Earth.LatLon(p);
            w.Apply(ShipSystem.Spawn(cls, la, lo, heading, kn, side));
            p = Off(p, heading + 180, 500);
        }
        w.Apply(GroupSystem.Create(first, Formation.Column, 500));
        int g = w.Groups[w.Groups.Count - 1].GroupId;
        for (int e = first + 1; e < first + n; e++)
            w.Apply(GroupSystem.Add(g, e));
        w.Apply(ai.Orders.HoldFire(Unit.Group(g)));
        return g;
    }

    /// <summary>Four dreadnoughts in line ahead heading south at 15 kn (group 1, ships 1-4); from ship 5 on, a mile astern
    /// of them, <paramref name="squadrons"/> columns of <paramref name="each"/> ships 1 km apart side by side, each told to
    /// screen the line, or (<paramref name="force"/>) a force of them told to; by the player's hand if
    /// <paramref name="hand"/>. The squadrons in the order they were made.</summary>
    static (World W, AiSystem Ai, int Line, int[] Squadrons) Make(int squadrons = 1, int each = 4, bool force = false, bool hand = false,
        string screenDesign = "m_class")
    {
        var w = new World(Start, 3, Settings);
        var ai = new AiSystem(w);
        w.Apply(Command.SetWeather(30_000));
        w.Apply(ai.Orders.SideDoctrine(0, DoctrineField.TurnAwayDeg, 0));
        int bb = w.Ships.AddClass(Fleet.Get("dreadnought").Class!), dd = w.Ships.AddClass(Fleet.Scenario(screenDesign));
        var at = Earth.Position(56.0, 4.0);
        int line = Column(w, ai, bb, at, 180, 4, 15);
        var sq = new int[squadrons];
        for (int k = 0; k < squadrons; k++)
            sq[k] = Column(w, ai, dd, Off(Off(at, 0, 3_400), 270, k * 1_000), 180, each, 15);
        w.Apply(ai.Orders.Speed(Unit.Group(line), 15));
        var o = hand ? ai.Orders.ByHand : ai.Orders;
        if (force)
        {
            w.Apply(GroupSystem.Form(sq[0], Formation.LineAbreast, 1_000));
            int f = w.Groups.Get(sq[0])!.Value.Parent;
            for (int k = 1; k < squadrons; k++)
                w.Apply(GroupSystem.EnterAlongside(sq[k], sq[0]));
            w.Apply(ai.Orders.HoldFire(Unit.Group(f)));
            w.Apply(o.Screen(Unit.Group(f), Unit.Group(line)));
        }
        else
            foreach (int g in sq)
                w.Apply(o.Screen(Unit.Group(g), Unit.Group(line)));
        return (w, ai, line, sq);
    }

    /// <summary>A ship's bearing off the line guide's bow (+ to starboard), degrees, and her distance from it, m.</summary>
    static (double Rel, double R) Where(World w, int guide, int e)
    {
        var g = Ship(w, guide);
        var s = Ship(w, e);
        double rel = Earth.Bearing(g.Position, s.Position) - g.HeadingDeg;
        rel -= 360 * Math.Round(rel / 360);
        return (rel, Earth.Distance(g.Position, s.Position));
    }

    /// <summary>Where each group's guide ship lies off the line's bow, printed.</summary>
    (double Rel, double R)[] Guides(World w, int line, IEnumerable<int> groups)
    {
        int guide = w.Groups.Get(line)!.Value.Guide;
        return groups.Select(g =>
        {
            var at = Where(w, guide, w.Groups.GuideShip(w.Groups.Get(g)!.Value));
            output.WriteLine($"group {g} ({w.Groups.Get(g)!.Value.Name}): {at.Rel:F0}° off the line's bow, {at.R:F0} m");
            return at;
        }).ToArray();
    }

    [Fact]
    public void A_lone_flotilla_is_divided_by_its_admiral_to_cover_both_bows()
    {
        var (w, _, line, sq) = Make();
        w.AdvanceTo(w.Time + 40 * 60_000);
        var f = w.Groups.Get(sq[0])!.Value;
        Assert.True(f.IsForce);   // the same unit, its id kept, a force of two divisions now
        Assert.Equal(new[] { 5, 6 }, w.Groups.Get(f.Members[0])!.Value.Members.ToArray());
        Assert.Equal(new[] { 7, 8 }, w.Groups.Get(f.Members[1])!.Value.Members.ToArray());
        Assert.Equal(w.Groups.Get(f.Members[0])!.Value.Name + "I", w.Groups.Get(f.Members[1])!.Value.Name);
        var at = Guides(w, line, f.Members.ToArray());
        Assert.True(Math.Sign(at[0].Rel) != Math.Sign(at[1].Rel), "both on one bow");
        foreach (var (rel, r) in at)
        {
            Assert.InRange(Math.Abs(rel), 30, 65);
            Assert.InRange(r, 4_000, 6_000);
        }
    }

    [Fact]
    public void The_players_screen_by_hand_is_not_divided()
    {
        // a squadron the player tells to screen keeps one station, on the bearing, its column astern of its guide
        var (w, _, line, sq) = Make(hand: true);
        w.AdvanceTo(w.Time + 40 * 60_000);
        Assert.False(w.Groups.Get(sq[0])!.Value.IsForce);
        int guide = w.Groups.Get(line)!.Value.Guide;
        for (int e = 5; e <= 8; e++)
        {
            var (rel, r) = Where(w, guide, e);
            output.WriteLine($"#{e}: {rel:F0}° off the line's bow, {r:F0} m");
            Assert.InRange(Math.Abs(rel), 0, 15);
        }
    }

    [Fact]
    public void Two_squadrons_screening_one_line_take_either_bow()
    {
        var (w, _, line, sq) = Make(squadrons: 2, each: 2);
        w.AdvanceTo(w.Time + 40 * 60_000);
        var at = Guides(w, line, sq);
        Assert.True(Math.Sign(at[0].Rel) != Math.Sign(at[1].Rel), "both on one bow");
        foreach (var (rel, r) in at)
        {
            Assert.InRange(Math.Abs(rel), 30, 65);
            Assert.InRange(r, 4_000, 6_000);
        }
    }

    [Fact]
    public void Three_squadrons_spread_over_the_arc()
    {
        var (w, _, line, sq) = Make(squadrons: 3, each: 2);
        w.AdvanceTo(w.Time + 45 * 60_000);
        var rel = Guides(w, line, sq).Select(a => a.Rel).Order().ToArray();
        Assert.InRange(rel[0], -60, -30);
        Assert.InRange(rel[1], -12, 12);
        Assert.InRange(rel[2], 30, 60);
    }

    [Fact]
    public void A_force_told_to_screen_hands_it_to_its_squadrons()
    {
        var (w, ai, line, sq) = Make(squadrons: 2, each: 2, force: true);
        w.AdvanceTo(w.Time + 40 * 60_000);
        foreach (int g in sq)
            Assert.Equal((CaptainOrder.Screen, Unit.Group(line).Id), (ai.Admirals.Of(g).Order, ai.Admirals.Of(g).Target));
        var at = Guides(w, line, sq);
        Assert.True(Math.Sign(at[0].Rel) != Math.Sign(at[1].Rel), "both on one bow");
        foreach (var (rel, r) in at)
            Assert.InRange(Math.Abs(rel), 30, 65);
    }

    [Fact]
    public void Divide_and_merge_keep_the_unit()
    {
        var (w, ai, _, sq) = Make(hand: true);
        int groups = w.Groups.Count;
        w.Apply(GroupSystem.Divide(sq[0], 1));   // the player splits off all but the guide
        var f = w.Groups.Get(sq[0])!.Value;
        Assert.True(f.IsForce);
        Assert.Equal(new[] { 5 }, w.Groups.Get(f.Members[0])!.Value.Members.ToArray());
        Assert.Equal(new[] { 6, 7, 8 }, w.Groups.Get(f.Members[1])!.Value.Members.ToArray());
        w.AdvanceTo(w.Time + 60_000);
        w.Apply(GroupSystem.Merge(sq[0]));
        Assert.False(f.IsForce);
        Assert.Equal(new[] { 5, 6, 7, 8 }, f.Members.ToArray());
        Assert.Equal(groups, w.Groups.Count);   // the divisions gone
        Assert.Equal(CaptainOrder.Screen, ai.Admirals.Of(sq[0]).Order);   // its order kept
        w.AdvanceTo(w.Time + 60_000);
        Assert.False(f.IsForce);
    }

    [Fact]
    public void Only_the_screen_nearest_the_attack_counter_attacks()
    {
        var (w, ai, line, sq) = Make(squadrons: 2, each: 2);
        w.AdvanceTo(w.Time + 30 * 60_000);   // on their stations on either bow
        var g = Ship(w, w.Groups.Get(line)!.Value.Guide);
        // four enemy destroyers 13 km east-south-east of the line's guide, steaming west at 28 kn, through it
        int dd = w.Ships.AddClass(Fleet.Scenario("m_class"));
        var p = Off(g.Position, 110, 13_000);
        for (int i = 0; i < 4; i++)
        {
            var (la, lo) = Earth.LatLon(Off(p, 180, i * 400));
            w.Apply(ShipSystem.Spawn(dd, la, lo, 270, 28, 1));
            int e = w.Ships.NewestEntity;
            w.Apply(ai.Orders.HoldFire(Unit.Ship(e)));
            w.Apply(ai.Orders.Course(Unit.Ship(e), 270));
        }
        var first = w.Groups.Get(sq[0])!.Value.Members.ToArray();
        var ships = first.Concat(w.Groups.Get(sq[1])!.Value.Members.ToArray()).ToArray();
        var fought = new HashSet<int>();
        bool both = false;
        for (int s = 10; s <= 25 * 60; s += 10)
        {
            w.AdvanceTo(w.Time + 10_000);
            var now = ships.Where(e => ai.Captains.Of(e) is (CaptainOrder.Fight, var target, _) && target > 8).ToArray();
            fought.UnionWith(now);
            both |= now.Any(first.Contains) && now.Any(e => !first.Contains(e));
        }
        output.WriteLine($"squadron {sq[0]}: {string.Join(", ", first)}; counter-attacked: {string.Join(", ", fought)}");
        Assert.NotEmpty(fought);
        Assert.False(both, "both screens counter-attacked at once");
        Assert.True(fought.All(first.Contains) || fought.All(e => !first.Contains(e)), "the counter-attack changed hands");
    }

    /// <summary>An enemy column of a design, n ships, 14 km on the port beam of the line's guide (east: the line steams
    /// south), steaming south with it, guns held.</summary>
    static void EnemyAbeam(World w, AiSystem ai, int line, string design, int n)
    {
        int cls = w.Ships.AddClass(Fleet.Get(design).Class!);
        var g = Ship(w, w.Groups.Get(line)!.Value.Guide);
        var p = Off(g.Position, 90, 14_000);
        for (int i = 0; i < n; i++)
        {
            var (la, lo) = Earth.LatLon(Off(p, 0, i * 600));
            w.Apply(ShipSystem.Spawn(cls, la, lo, 180, 15, 1));
            int e = w.Ships.NewestEntity;
            w.Apply(ai.Orders.HoldFire(Unit.Ship(e)));
            w.Apply(ai.Orders.Course(Unit.Ship(e), 180));
            w.Apply(ai.Orders.Speed(Unit.Ship(e), 15));
        }
    }

    /// <summary>Two screening squadrons' guides' bearings off the line's bow and distances from its guide, an hour after
    /// an enemy comes abeam.</summary>
    (double Rel, double R)[] ScreenAgainst(string screenDesign, string enemyDesign, int enemies)
    {
        var (w, ai, line, sq) = Make(squadrons: 2, each: 2, screenDesign: screenDesign);
        w.AdvanceTo(w.Time + 30 * 60_000);   // on the bows
        EnemyAbeam(w, ai, line, enemyDesign, enemies);
        w.AdvanceTo(w.Time + 60 * 60_000);   // dreadnoughts swing round the arc slowly
        return Guides(w, line, sq);
    }

    [Fact]
    public void Destroyers_screen_a_battle_line_on_the_enemys_side()
    {
        // two pairs of destroyers against four dreadnoughts 14 km abeam to port, out of their secondaries' reach and not
        // fired on (docs/battle/balance.md BL5f, the user: "at minimum on the enemy's side of the formation", in place of
        // O5's disengaged side): to port at their distance, one ahead and one astern
        var at = ScreenAgainst("m_class", "dreadnought", 4);
        Assert.All(at, a => Assert.InRange(a.Rel, -170, -10));
        Assert.True(at.Count(a => a.Rel > -90) == 1 && at.Count(a => a.Rel < -90) == 1, "one at the van and one at the rear");
    }

    [Fact]
    public void A_screen_that_is_a_match_for_the_enemy_keeps_toward_him()
    {
        // two pairs of dreadnoughts screening against two light cruisers abeam to port: toward them, out at their distance
        var at = ScreenAgainst("dreadnought", "light_cruiser", 2);
        Assert.All(at, a => Assert.InRange(a.Rel, -170, -20));
    }

    [Fact]
    public void A_force_with_every_member_detached_keeps_its_side_in_the_snapshot()
    {
        // the rail lists the player's top units by side: a force whose squadrons are all out of its line (held by the
        // player, on tasks) has no guide ship, and was dropped from the rail with every ship under it
        var (w, _, force, battle, cruisers, destroyers, _) = Disposed(dispose: false);
        foreach (int g in (int[])[battle, cruisers, destroyers])
            w.Apply(GroupSystem.DetachGroup(g, Detachment.Pinned));
        var s = new Snapshot();
        w.Fill(s, truth: true);
        int k = s.Groups.IndexOfGroup(force);
        Assert.Equal(0, s.Groups.GuideShip[k]);
        Assert.Equal(0, s.Groups.Side[k]);
        Assert.Equal(w.Groups.Get(battle)!.Value.Guide, s.Groups.LeadShip(k));
    }

    [Fact]
    public void Roles_are_worked_out_from_the_ships_and_set_by_the_player()
    {
        var (w, ai, line, sq) = Make(hand: true);
        Assert.Equal(UnitRole.Heavy, ai.Roles.Of(Unit.Group(line)));
        Assert.Equal(UnitRole.Flotilla, ai.Roles.Of(Unit.Group(sq[0])));
        w.Apply(ai.Orders.Role(Unit.Group(line), UnitRole.Screen));   // four dreadnoughts told they're a screen
        Assert.Equal((UnitRole.Screen, true), (ai.Roles.Of(Unit.Group(line)), ai.Roles.IsSet(Unit.Group(line))));
        var s = new Snapshot();
        w.Fill(s, truth: true);
        int k = s.Groups.IndexOfGroup(line);
        Assert.Equal(((byte)UnitRole.Screen, true), (s.Groups.Role[k], s.Groups.RoleSet[k]));
        w.Apply(ai.Orders.Role(Unit.Group(line), UnitRole.None));   // worked out again
        Assert.Equal((UnitRole.Heavy, false), (ai.Roles.Of(Unit.Group(line)), ai.Roles.IsSet(Unit.Group(line))));
        Assert.Throws<ArgumentException>(() => w.Apply(ai.Orders.Role(Unit.Group(line), UnitRole.MainBody)));
    }

    /// <summary>A force heading south at 15 kn: a battle squadron of four dreadnoughts (its guide), two light cruisers and
    /// four destroyers (or <paramref name="boats"/>), in line abreast; with doctrine's Dispose (or not). In a fleet
    /// (<paramref name="fleet"/>), the force is the fleet's guide and the light cruisers are the fleet's own squadron, not
    /// the force's.</summary>
    static (World W, AiSystem Ai, int Force, int Battle, int Cruisers, int Destroyers, int Fleet) Disposed(bool dispose = true, bool fleet = false,
        int boats = 4)
    {
        var w = new World(Start, 3, Settings);
        var ai = new AiSystem(w);
        w.Apply(Command.SetWeather(30_000));
        w.Apply(ai.Orders.SideDoctrine(0, DoctrineField.TurnAwayDeg, 0));
        w.Apply(ai.Orders.SideDoctrine(0, DoctrineField.Dispose, dispose ? 1 : 0));
        int bb = w.Ships.AddClass(Fleet.Get("dreadnought").Class!), cl = w.Ships.AddClass(Fleet.Get("light_cruiser").Class!),
            dd = w.Ships.AddClass(Fleet.Scenario("m_class"));
        var at = Earth.Position(56.0, 4.0);
        int battle = Column(w, ai, bb, at, 180, 4, 15);
        int cruisers = Column(w, ai, cl, Off(at, 270, 2_000), 180, 2, 15);
        int destroyers = Column(w, ai, dd, Off(at, 270, 4_000), 180, boats, 15);
        w.Apply(GroupSystem.Form(battle, Formation.LineAbreast, 2_000));
        int force = w.Groups.Get(battle)!.Value.Parent;
        w.Apply(GroupSystem.EnterAlongside(destroyers, battle));
        int outer = 0;
        if (fleet)
        {
            w.Apply(GroupSystem.Form(force, Formation.LineAbreast, 4_000));
            outer = w.Groups.Get(force)!.Value.Parent;
            w.Apply(GroupSystem.EnterAlongside(cruisers, force));
        }
        else
            w.Apply(GroupSystem.EnterAlongside(cruisers, battle));
        int top = fleet ? outer : force;
        w.Apply(ai.Orders.HoldFire(Unit.Group(top)));
        w.Apply(ai.Orders.Speed(Unit.Group(top), 15));
        return (w, ai, force, battle, cruisers, destroyers, outer);
    }

    [Fact]
    public void A_force_disposes_its_scouts_ahead_and_its_flotilla_as_a_screen()
    {
        var (w, ai, force, battle, cruisers, destroyers, _) = Disposed();
        for (int min = 5; min <= 45; min += 5)
        {
            w.AdvanceTo(w.Time + 5 * 60_000);
            var c = Ship(w, w.Groups.GuideShip(w.Groups.Get(cruisers)!.Value));
            var (rel0, r0) = Where(w, w.Groups.GuideShip(w.Groups.Get(force)!.Value), c.Entity);
            output.WriteLine($"{min} min: cruisers {rel0:F0}°, {r0:F0} m, {c.Speed / 0.5144:F1} kn ordered {c.SpeedOrderKn:F1}; captain {ai.Captains.Of(c.Entity)}");
        }
        var f = w.Groups.Get(force)!.Value;
        int guide = w.Groups.GuideShip(f);
        var (scoutRel, scoutR) = Where(w, guide, w.Groups.GuideShip(w.Groups.Get(cruisers)!.Value));
        output.WriteLine($"the force's line: {string.Join(", ", f.Line)}; cruisers {ai.Tasks.Of(Unit.Group(cruisers))} at {scoutRel:F0}°, {scoutR:F0} m; " +
                         $"destroyers {ai.Tasks.Of(Unit.Group(destroyers))}, a force {w.Groups.Get(destroyers)!.Value.IsForce}");
        Assert.Equal(new[] { battle }, f.Line.ToArray());   // the main body alone in the line
        Assert.Equal((TaskKind.Scout, TaskState.OnTask), (ai.Tasks.Of(Unit.Group(cruisers)).Kind, ai.Tasks.Of(Unit.Group(cruisers)).Status));
        Assert.Equal(Unit.Group(force).Id, ai.Tasks.TargetOf(Unit.Group(cruisers)));
        Assert.InRange(Math.Abs(scoutRel), 0, 20);   // ahead of the force
        Assert.InRange(scoutR, 15_000, 25_000);
        Assert.Equal((TaskKind.Screen, Unit.Group(force).Id), (ai.Tasks.Of(Unit.Group(destroyers)).Kind, ai.Tasks.TargetOf(Unit.Group(destroyers))));
        Assert.True(w.Groups.Get(destroyers)!.Value.IsForce);   // divided to screen
        foreach (int sq in w.Groups.Get(destroyers)!.Value.Members)
        {
            var (rel, r) = Where(w, guide, w.Groups.GuideShip(w.Groups.Get(sq)!.Value));
            output.WriteLine($"division {sq}: {rel:F0}°, {r:F0} m");
            Assert.InRange(Math.Abs(rel), 20, 75);
            Assert.InRange(r, 3_500, 6_500);
        }
    }

    [Fact]
    public void Without_doctrine_a_force_keeps_its_squadrons_in_its_line()
    {
        var (w, ai, force, _, cruisers, destroyers, _) = Disposed(dispose: false);
        w.AdvanceTo(w.Time + 20 * 60_000);
        Assert.Equal(3, w.Groups.Get(force)!.Value.Line.Count);
        Assert.Equal(TaskKind.None, ai.Tasks.Of(Unit.Group(cruisers)).Kind);
        Assert.Equal(TaskKind.None, ai.Tasks.Of(Unit.Group(destroyers)).Kind);
    }

    [Fact]
    public void The_players_hand_on_a_member_holds_against_its_admirals_disposition()
    {
        var (w, ai, _, _, cruisers, _, _) = Disposed();
        w.AdvanceTo(w.Time + 5 * 60_000);
        w.Apply(ai.Orders.ByHand.Course(Unit.Group(cruisers), 90));   // the player sends the cruisers east
        w.AdvanceTo(w.Time + 30 * 60_000);
        var g = Ship(w, w.Groups.GuideShip(w.Groups.Get(cruisers)!.Value));
        output.WriteLine($"the cruisers on {ai.Tasks.Of(Unit.Group(cruisers))}, steering {g.HeadingDeg:F0}°");
        Assert.NotEqual(TaskKind.Scout, ai.Tasks.Of(Unit.Group(cruisers)).Kind);
        Assert.InRange(g.HeadingDeg, 80, 100);
    }

    [Fact]
    public void A_fleet_of_forces_is_disposed_level_by_level()
    {
        // the fleet's admiral sends his cruisers to scout; the battle force's own admiral screens it with his destroyers
        var (w, ai, force, _, cruisers, destroyers, fleet) = Disposed(fleet: true);
        w.AdvanceTo(w.Time + 30 * 60_000);
        output.WriteLine($"cruisers {ai.Tasks.Of(Unit.Group(cruisers))} of {ai.Tasks.TargetOf(Unit.Group(cruisers))}; " +
                         $"destroyers {ai.Tasks.Of(Unit.Group(destroyers))} of {ai.Tasks.TargetOf(Unit.Group(destroyers))}");
        Assert.Equal((TaskKind.Scout, Unit.Group(fleet).Id), (ai.Tasks.Of(Unit.Group(cruisers)).Kind, ai.Tasks.TargetOf(Unit.Group(cruisers))));
        Assert.Equal((TaskKind.Screen, Unit.Group(force).Id), (ai.Tasks.Of(Unit.Group(destroyers)).Kind, ai.Tasks.TargetOf(Unit.Group(destroyers))));
        Assert.Equal(new[] { force }, w.Groups.Get(fleet)!.Value.Line.ToArray());
    }

    /// <summary>Torpedoes a side has fired since the log stood at <paramref name="seen"/>; the log's mark now.</summary>
    static (int Fired, long Seen) Torpedoes(World w, byte side, long seen)
    {
        int n = 0;
        for (long i = w.CombatLog.Written - seen - 1; i >= 0; i--)
            if (w.CombatLog.Newest((int)i) is { Kind: CombatEvent.Torpedoes } e && w.Ships.Store.SlotOf(e.Shooter) is int slot and >= 0 &&
                w.Ships.Store[slot].Side == side)
                n += e.Count;
        return (n, w.CombatLog.Written);
    }

    [Fact]
    public void A_force_sends_in_its_own_flotilla_on_a_line_its_battle_squadron_engages()
    {
        // the force of O7 (dreadnoughts, light cruisers, destroyers screening), one enemy dreadnought 14 km on its beam:
        // the force's admiral sends his destroyers in; the side's commander, on, leaves what's inside the force alone.
        // Twenty-four boats: by day eight are no match for her since P11 (docs/battle/balance.md: the torpedoes as play gives
        // them), four since the torpedo officer's judgement (docs/battle/night.md Q12f)
        var (w, ai, force, _, _, destroyers, _) = Disposed(boats: 24);
        int bb = w.Ships.AddClass(Fleet.Get("dreadnought").Class!);
        var guide = Ship(w, w.Groups.GuideShip(w.Groups.Get(force)!.Value));
        Column(w, ai, bb, Off(guide.Position, 90, 14_000), 180, 1, 15, side: 1);
        w.Apply(ai.Orders.FireAtWill(Unit.Group(destroyers)));
        w.Apply(ai.Orders.Commander(0, CommanderMode.On));
        long seen = w.CombatLog.Written;
        int fired = 0;
        double sent = double.NaN;
        for (int min = 1; min <= 40 && fired == 0; min++)
        {
            w.AdvanceTo(w.Time + 60_000);
            if (double.IsNaN(sent) && ai.Tasks.Of(Unit.Group(destroyers)).Kind == TaskKind.Attack)
                sent = min;
            (int n, seen) = Torpedoes(w, 0, seen);
            fired += n;
        }
        var d = w.Groups.Get(destroyers)!.Value;
        output.WriteLine($"sent in at {sent} min, {fired} torpedoes; the destroyers on {ai.Tasks.Of(Unit.Group(destroyers))}, a force {d.IsForce}; " +
                         $"the commander gave them {ai.Commanders.GivenOf(Unit.Group(destroyers))}, the force {ai.Commanders.GivenOf(Unit.Group(force))}; " +
                         $"phase {ai.Commanders.PhaseOf(0)}");
        Assert.InRange(sent, 1, 5);
        Assert.True(fired > 0);
        Assert.Equal(TaskKind.None, ai.Commanders.GivenOf(Unit.Group(destroyers)).Given);   // its admiral's, not the commander's
        if (d.IsForce)
            foreach (int m in d.Members)
                Assert.Equal(TaskKind.None, ai.Commanders.GivenOf(Unit.Group(m)).Given);
    }

    [Fact]
    public void A_light_cruiser_leading_destroyers_goes_in_with_them()
    {
        // whether the cruisers get their own torpedoes off is even odds a battle (8 of 16 seeds, 2026-12-23): they run in and
        // the boats fire in every one, the cruisers in one of a few
        bool fired = false;
        for (ulong seed = 6; seed < 14 && !fired; seed++)
            fired = CruisersFireLeading(seed);
        Assert.True(fired);
    }

    bool CruisersFireLeading(ulong seed)
    {
        // a top force of two light cruisers leading twenty-four destroyers (the Jutland's "Scouting torpedo boats", Regensburg
        // leading her flotillas), beside a battle squadron engaging an enemy dreadnought: the side's commander sends the
        // force in whole, and the cruisers go in with their boats, both firing (twenty-four boats: by day eight are no match
        // for her since P11, docs/battle/balance.md: the torpedoes as play gives them)
        var w = new World(Start, seed, Settings);
        var ai = new AiSystem(w);
        w.Apply(Command.SetWeather(30_000));
        w.Apply(ai.Orders.SideDoctrine(0, DoctrineField.TurnAwayDeg, 0));
        w.Apply(ai.Orders.SideDoctrine(0, DoctrineField.Dispose, 1));
        int bb = w.Ships.AddClass(Fleet.Get("dreadnought").Class!), cl = w.Ships.AddClass(Fleet.Get("light_cruiser").Class!),
            dd = w.Ships.AddClass(Fleet.Scenario("m_class"));
        var at = Earth.Position(56.0, 4.0);
        Column(w, ai, bb, at, 180, 4, 15);
        int cruisers = Column(w, ai, cl, Off(at, 270, 3_000), 180, 2, 15);
        int destroyers = Column(w, ai, dd, Off(at, 270, 5_000), 180, 24, 15);
        w.Apply(GroupSystem.Form(cruisers, Formation.LineAbreast, 2_000));
        int force = w.Groups.Get(cruisers)!.Value.Parent;
        w.Apply(GroupSystem.EnterAlongside(destroyers, cruisers));
        Column(w, ai, bb, Off(at, 90, 14_000), 180, 1, 15, side: 1);
        w.Apply(ai.Orders.FireAtWill(Unit.Group(destroyers)));
        w.Apply(ai.Orders.FireAtWill(Unit.Group(cruisers)));
        w.Apply(ai.Orders.Commander(0, CommanderMode.On));
        double sent = double.NaN;
        var firedBy = new HashSet<int>();
        bool cruisersRan = false;
        long seen = w.CombatLog.Written;
        // the group a ship's squadron stands for here: the cruisers, or the destroyers (divided or not by their admiral)
        int Of(int ship)
        {
            for (var up = w.Groups.Of(ship); up is { } g; up = g.Parent != 0 ? w.Groups.Get(g.Parent) : null)
                if (g.GroupId == cruisers || g.GroupId == destroyers)
                    return g.GroupId;
            return 0;
        }
        // an hour: the boats gain their bearing out of her secondaries' reach first (balance.md BL5h)
        for (int min = 1; min <= 60; min++)
        {
            w.AdvanceTo(w.Time + 60_000);
            if (double.IsNaN(sent) && ai.Commanders.GivenOf(Unit.Group(force)).Given == TaskKind.Attack)
                sent = min;
            cruisersRan |= ai.Admirals.AttackOf(cruisers).Phase == AttackPhase.Run;
            for (long i = w.CombatLog.Written - seen - 1; i >= 0; i--)
                if (w.CombatLog.Newest((int)i) is { Kind: CombatEvent.Torpedoes } e)
                    firedBy.Add(Of(e.Shooter));
            seen = w.CombatLog.Written;
        }
        output.WriteLine($"the force ({ai.Roles.Of(Unit.Group(force))}) sent in at {sent} min, now given {ai.Commanders.GivenOf(Unit.Group(force))}; " +
                         $"the cruisers ({ai.Roles.Of(Unit.Group(cruisers))}) ran in {cruisersRan}; fired: {string.Join(", ", firedBy)} (cruisers {cruisers}, destroyers {destroyers})");
        Assert.InRange(sent, 1, 5);
        Assert.True(cruisersRan);
        Assert.Contains(destroyers, firedBy);
        return firedBy.Contains(cruisers);
    }

    /// <summary>The dev destroyer with one shielded 8" gun in place of her guns (O7c's silly destroyer).</summary>
    static readonly Lazy<Ships.ShipClass> EightInchDestroyer = new(() =>
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(Fleet.Shipgen, "designs", "destroyer.json")))!;
        node["name"] = "Destroyer, one 8-inch gun";
        var main = node["main"]![0]!;
        (main["calibre_mm"], main["calibre_length"], main["barrels"], main["rounds_per_gun"], main["fore"], main["aft"], main["housing"]) =
            (203, 50, 1, 150, 1, 0, "shield");
        return Ships.ShipClassCompiler.Compile(Shipgen.ShipDesign.Build(Shipgen.Design.Parse(node.ToJsonString())));
    });

    [Fact]
    public void A_destroyer_with_an_8_inch_gun_counts_on_her_torpedoes_against_a_battleship_and_her_gun_against_destroyers()
    {
        // no ship is torpedo craft by her design (O7c): against destroyers her 8" is her better weapon, and her squadron
        // fights them with it, never making an attack. Four of her against one dev dreadnought outrange her guns (36 kn, the
        // 8" reaching past the 12"): they fight at range, out of her reach, or send attackers in with torpedoes, the
        // matchup's choice by what each weapon does, not a label's (one attacker while it expected the research's MPI;
        // since it expects the gunnery's own, docs/battle/error-sources.md ES7, the 8" standing off is worth more)
        var tables = new Dictionary<BallisticKey, BallisticTable>();
        BallisticTable Table(BallisticKey k) => tables.TryGetValue(k, out var t) ? t : tables[k] = new BallisticTable(k);
        var dd8 = new MatchupProfile(EightInchDestroyer.Value, Table, Settings);
        foreach (bool battleship in new[] { true, false })
        {
            var them = new MatchupProfile(Fleet.Scenario(battleship ? "dreadnought" : "m_class"), Table, Settings);
            var j = Matchup.Judge([new MatchupEntry(dd8, 4)], [new MatchupEntry(them, battleship ? 1 : 4)], 0.6, 0.6, Settings);
            output.WriteLine($"against {(battleship ? "a dreadnought" : "destroyers")}: confidence {j.Confidence:0.###}, {j.Terms.Style}, attackers {j.Terms.AttackersA}");
            if (battleship)
                Assert.True(j.Terms.AttackersA > 0 || j.Terms.Style == MatchupStyle.Gunfight && j.Terms.RangeM > them.MainReachM,
                    "torpedoes closed in, or her 8-inch out of the 12-inch's reach");
            else
                Assert.Equal(0UL, j.Terms.AttackersA);
        }
        {
            // in the world: her squadron told to fight four destroyers, doctrine's attack together, never attacks
            var w = new World(Start, 3, Settings);
            var ai = new AiSystem(w);
            w.Apply(Command.SetWeather(30_000));
            w.Apply(ai.Orders.SideDoctrine(0, DoctrineField.TurnAwayDeg, 0));
            w.Apply(ai.Orders.SideDoctrine(0, DoctrineField.TorpedoAttack, (double)TorpedoAttack.Together));
            int ours8 = w.Ships.AddClass(EightInchDestroyer.Value), dd = w.Ships.AddClass(Fleet.Scenario("m_class"));
            var at = Earth.Position(56.0, 4.0);
            int ours = Column(w, ai, ours8, at, 180, 4, 20);
            int theirs = Column(w, ai, dd, Off(at, 90, 12_000), 180, 4, 15, side: 1);
            w.Apply(ai.Orders.FireAtWill(Unit.Group(ours)));
            w.Apply(ai.Orders.Fight(Unit.Group(ours), Unit.Group(theirs)));
            bool ran = false;
            long seen = w.CombatLog.Written;
            int shells = 0;
            for (int min = 1; min <= 15; min++)
            {
                w.AdvanceTo(w.Time + 60_000);
                ran |= ai.Admirals.AttackOf(ours).Phase != AttackPhase.None;
                for (long i = w.CombatLog.Written - seen - 1; i >= 0; i--)
                    if (w.CombatLog.Newest((int)i) is { Kind: CombatEvent.Fired } e && w.Groups.Of(e.Shooter)?.GroupId == ours)
                        shells++;
                seen = w.CombatLog.Written;
            }
            output.WriteLine($"against destroyers in the world: attacked {ran}, {shells} salvoes fired; on {ai.Tasks.Of(Unit.Group(ours))}");
            Assert.False(ran);
            Assert.True(shells > 0);
        }
    }

    [Fact]
    public void A_battle_squadron_with_submerged_tubes_never_flies_the_run_unless_told_to()
    {
        // dreadnoughts with torpedoes fighting one: their guns are their weapon, so doctrine's attack together never sends
        // them in (O7c); told to attack by hand, they go (the player may overrule)
        foreach (bool told in new[] { false, true })
        {
            var w = new World(Start, 3, Settings);
            var ai = new AiSystem(w);
            w.Apply(Command.SetWeather(30_000));
            w.Apply(ai.Orders.SideDoctrine(0, DoctrineField.TurnAwayDeg, 0));
            w.Apply(ai.Orders.SideDoctrine(0, DoctrineField.TorpedoAttack, (double)TorpedoAttack.Together));
            var cls = Fleet.Get("dreadnought").Class!;
            Assert.True(cls.Launchers.Length > 0);
            int bb = w.Ships.AddClass(cls);
            var at = Earth.Position(56.0, 4.0);
            int ours = Column(w, ai, bb, at, 180, 4, 15);
            int theirs = Column(w, ai, bb, Off(at, 90, 14_000), 180, 1, 15, side: 1);
            w.Apply(told ? ai.Orders.ByHand.Attack(Unit.Group(ours), w.Groups.GuideShip(w.Groups.Get(theirs)!.Value))
                : ai.Orders.Fight(Unit.Group(ours), Unit.Group(theirs)));
            bool ran = false;
            for (int min = 1; min <= 10; min++)
            {
                w.AdvanceTo(w.Time + 60_000);
                ran |= ai.Admirals.AttackOf(ours).Phase != AttackPhase.None;
            }
            output.WriteLine($"{(told ? "told to attack" : "fighting")}: attacked {ran}; on {ai.Tasks.Of(Unit.Group(ours))}");
            Assert.Equal(told, ran);
        }
    }

    [Fact]
    public void A_force_told_to_attack_hands_it_to_its_divisions()
    {
        // a flotilla divided into two divisions, told by hand to attack a dreadnought: each division runs in under its own
        // admiral, and both fire
        var w = new World(Start, 3, Settings);
        var ai = new AiSystem(w);
        w.Apply(Command.SetWeather(30_000));
        int bb = w.Ships.AddClass(Fleet.Get("dreadnought").Class!), dd = w.Ships.AddClass(Fleet.Scenario("m_class"));
        var at = Earth.Position(56.0, 4.0);
        int flotilla = Column(w, ai, dd, at, 180, 4, 20);
        int enemy = Column(w, ai, bb, Off(at, 90, 14_000), 180, 1, 15, side: 1);
        w.Apply(GroupSystem.Divide(flotilla, 2));
        var f = w.Groups.Get(flotilla)!.Value;
        Assert.True(f.IsForce);
        int target = w.Groups.GuideShip(w.Groups.Get(enemy)!.Value);
        w.Apply(ai.Orders.FireAtWill(Unit.Group(flotilla)));
        w.Apply(ai.Orders.ByHand.Attack(Unit.Group(flotilla), target));
        long seen = w.CombatLog.Written;
        var firedBy = new HashSet<int>();
        var phases = new HashSet<(int, AttackPhase)>();
        for (int min = 1; min <= 90; min++)
        {
            w.AdvanceTo(w.Time + 60_000);
            foreach (int m in f.Members)
                phases.Add((m, ai.Admirals.AttackOf(m).Phase));
            for (long i = w.CombatLog.Written - seen - 1; i >= 0; i--)
                if (w.CombatLog.Newest((int)i) is { Kind: CombatEvent.Torpedoes } e && w.Groups.Of(e.Shooter) is { } sq)
                    firedBy.Add(sq.GroupId);
            seen = w.CombatLog.Written;
        }
        int second = f.Line.Count > 1 ? f.Line[1] : 0;
        output.WriteLine($"divisions' phases {string.Join(", ", phases.Where(p => p.Item2 != AttackPhase.None))}; fired by {string.Join(", ", firedBy)}; " +
                         $"the force on {ai.Tasks.Of(Unit.Group(flotilla))}; its second division {ai.Admirals.Of(second)}, in line {f.Line.Count}");
        foreach (int m in f.Members)
        {
            Assert.Contains((m, AttackPhase.Run), phases);   // each division ran in itself
            Assert.Contains(m, firedBy);
        }
        // the force's attack not beaten off: over, or still going in again while boats keep torpedoes and the target is in
        // sight (over by 90 min until docs/battle/balance.md BL1's gunnery let more of them live)
        Assert.NotEqual(TaskState.Cant, ai.Tasks.Of(Unit.Group(flotilla)).Status);
    }

    [Fact]
    public void A_flotilla_divided_in_its_attack_leaves_nothing_of_it_behind()
    {
        // a flotilla running in on a dreadnought, its boats' torpedoes held for its signal, divided and told to hold: the
        // force's admiral keeps no squadron's attack, and every boat has her torpedoes back (none waits for a signal that
        // won't come); merged back, likewise
        var w = new World(Start, 3, Settings);
        var ai = new AiSystem(w);
        w.Apply(Command.SetWeather(30_000));
        int bb = w.Ships.AddClass(Fleet.Get("dreadnought").Class!), dd = w.Ships.AddClass(Fleet.Scenario("m_class"));
        var at = Earth.Position(56.0, 4.0);
        int flotilla = Column(w, ai, dd, at, 180, 4, 20);
        int enemy = Column(w, ai, bb, Off(at, 90, 14_000), 180, 1, 15, side: 1);
        var boats = w.Groups.Get(flotilla)!.Value.Members.ToArray();
        w.Apply(ai.Orders.FireAtWill(Unit.Group(flotilla)));
        w.Apply(ai.Orders.ByHand.Attack(Unit.Group(flotilla), w.Groups.GuideShip(w.Groups.Get(enemy)!.Value)));
        for (int s = 0; s < 20 * 60 && !(ai.Admirals.AttackOf(flotilla).Phase != AttackPhase.None && boats.Any(ai.Captains.TorpedoesHeld)); s++)
            w.AdvanceTo(w.Time + 1000);
        Assert.NotEqual(AttackPhase.None, ai.Admirals.AttackOf(flotilla).Phase);
        Assert.Contains(boats, ai.Captains.TorpedoesHeld);

        w.Apply(GroupSystem.Divide(flotilla, 2));
        w.Apply(ai.Orders.ByHand.Hold(Unit.Group(flotilla)));
        w.AdvanceTo(w.Time + 2 * 60_000);
        Assert.True(w.Groups.Get(flotilla)!.Value.IsForce);
        Assert.Equal(AttackPhase.None, ai.Admirals.AttackOf(flotilla).Phase);
        Assert.DoesNotContain(boats, ai.Captains.TorpedoesHeld);

        w.Apply(ai.Orders.ByHand.Attack(Unit.Group(flotilla), w.Groups.GuideShip(w.Groups.Get(enemy)!.Value)));
        for (int s = 0; s < 10 * 60 && !boats.Any(ai.Captains.TorpedoesHeld); s++)
            w.AdvanceTo(w.Time + 1000);
        Assert.Contains(boats, ai.Captains.TorpedoesHeld);   // the divisions running in, each for its own signal
        w.Apply(GroupSystem.Merge(flotilla));
        w.Apply(ai.Orders.ByHand.Hold(Unit.Group(flotilla)));
        w.AdvanceTo(w.Time + 2 * 60_000);
        Assert.False(w.Groups.Get(flotilla)!.Value.IsForce);
        Assert.Equal(AttackPhase.None, ai.Admirals.AttackOf(flotilla).Phase);
        Assert.DoesNotContain(boats, ai.Captains.TorpedoesHeld);
    }

    [Fact]
    public void A_force_deploys_on_the_course_ordered()
    {
        var (w, ai, force, _) = DeploymentTests.Make(deploy: false);   // doctrine doesn't deploy it: the order does
        w.Apply(ai.Orders.ByHand.Deploy(Unit.Group(force), 90));
        var f = w.Groups.Get(force)!.Value;
        double deployed = -1;
        bool began = false;
        for (int s = 1; s <= 45 * 60 && deployed < 0; s++)
        {
            w.AdvanceTo(w.Time + 1_000);
            began |= ai.Admirals.Deploying(force);
            if (began && !ai.Admirals.Deploying(force))
                deployed = s;
        }
        var guide = Ship(w, w.Groups.GuideShip(f));
        output.WriteLine($"in one line after {deployed / 60:F1} min, steering {guide.HeadingDeg:F0}°");
        Assert.True(began, "never deployed");
        Assert.InRange(deployed / 60, 3, 32);   // a force's orders reach its divisions and their ships a think apart (docs/battle/workers.md W10)
        Assert.Equal(Formation.Column, f.Formation);
        Assert.InRange(guide.HeadingDeg, 80, 100);
    }

    [Fact]
    public void Deployed_by_order_without_a_course_it_crosses_the_enemy_s()
    {
        var (w, ai, force, enemy) = DeploymentTests.Make(deploy: false);
        w.AdvanceTo(w.Time + 60_000);   // the enemy in sight
        w.Apply(ai.Orders.ByHand.Deploy(Unit.Group(force)));
        w.AdvanceTo(w.Time + 30 * 60_000);
        var f = w.Groups.Get(force)!.Value;
        var guide = Ship(w, w.Groups.GuideShip(f));
        var van = Ship(w, w.Groups.Get(enemy)!.Value.Guide);
        double off = guide.HeadingDeg - van.HeadingDeg;
        double across = Math.Abs(Math.Abs(off - 360 * Math.Round(off / 360)) - 90);
        output.WriteLine($"the line steers {guide.HeadingDeg:F0}°, the enemy {van.HeadingDeg:F0}°");
        Assert.Equal(Formation.Column, f.Formation);
        Assert.True(across < 30, $"{across:F0}° from square across his course");
    }
}
