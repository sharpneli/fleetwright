using Fleetwright.Shipgen;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;
using Fleetwright.Sim.Ships;
using Xunit.Abstractions;

namespace Fleetwright.Sim.Tests;

/// <summary>What a hit does (docs/battle/fighting.md 4.3a): the anchors of research/simulation/damage-research/
/// 08-gunfire-effects.md §7.4 put into the era, with wide bands, on the bench's given hits (<see cref="GivenHits"/>,
/// through the world's damage system), and the hooks: a wrecked mount stops firing, a wrecked director drops its battery
/// to local control, lost boilers slow the ship at any clock speed (the power rung is held within what is left, so rails
/// and coarse ships steam no faster), a jammed rudder circles; replays and no allocation.</summary>
public class DamageTests(ITestOutputHelper output)
{
    static readonly WorldTime Start = WorldTime.FromUtc(1916, 5, 31, 14);
    static readonly SimSettings Settings = SimSettings.Load(Path.Combine(Fleet.Repo, "Content", "Sim", "settings.json"));

    static ShipClass Class(string name) => Fleet.Get(name).Class!;

    /// <summary>A battery's shell: the one it fires, or the one of a kind it carries.</summary>
    static (ShellTypeRow Shell, double MaxElev) Shell(ShipClass c, int battery, ShellKind? kind = null)
    {
        var b = c.Batteries[battery];
        int type = c.Loadout.Fires(battery);
        if (kind is { } k)
            foreach (var l in c.Loadout.Loads(battery))
                if (c.Loadout.ShellTypes[l.ShellType].Kind == k)
                    type = l.ShellType;
        return (c.Loadout.ShellTypes[type], c.Mounts[c.Links(b.Mounts)[0]].MaxElevationDeg);
    }

    GivenHits.Report Hits(string target, string shooter, int battery, double rangeM, int n, int perShip, ShellKind? kind = null,
        Action<int, HitPath, TerminalResult, EffectsResult>? each = null, double settleS = 0)
    {
        var (shell, elev) = Shell(Class(shooter), battery, kind);
        var r = GivenHits.Run(Class(target), shell, elev, rangeM, 90, n, perShip, 1, Settings, each, settleS);
        output.WriteLine($"{shooter} {battery} on {target} at {rangeM / 1000:0.#} km: " + string.Join(", ",
            Enum.GetValues<Outcome>().Where(o => r.Outcomes[(int)o] > 0).Select(o => $"{o} {100 * r.Share(o):0.#}%")));
        output.WriteLine($"  after {perShip}: speed {100 * r.SpeedShare / r.Ships:0}%, main {r.MainWorking / r.Ships:0.0} of {r.MainMounts / r.Ships:0}, " +
                         $"directors {r.DirectorsWorking / r.Ships:0.0} of {r.Directors / r.Ships:0}, crippled {100.0 * r.Crippled / r.Ships:0}%, lost {100.0 * r.Lost / r.Ships:0}%, " +
                         $"water {r.WaterT / r.Ships:0} t");
        return r;
    }

    /// <summary>E2 of docs/battle/shells-armour-damage.md: a shell that holes a plate in pieces bursts weakly behind it;
    /// into an enclosed turret or its barbette its pieces are a flash source for the magazine (Seydlitz at Dogger Bank),
    /// as a burst there is.</summary>
    [Fact]
    public void A_shell_holed_through_in_pieces_bursts_weakly_and_can_flash_a_turret()
    {
        int broken = 0, brokenHarm = 0, turret = 0, flashed = 0;
        Hits("seydlitz", "lion", 0, 10_000, 3000, 1, each: (_, path, t, e) =>
        {
            if (!t.Broken)
                return;
            broken++;
            brokenHarm += e.Damaged + e.Disabled + e.Destroyed;
            if (path.Crossings[t.Plate].Plate is PlateKind.TurretFace or PlateKind.TurretSide or PlateKind.TurretRear or PlateKind.TurretRoof or PlateKind.Barbette)
            {
                turret++;
                flashed += e.Stations > 0 ? 1 : 0;   // charges lit in its train (docs/battle/magazines.md V2); the magazine is the doors' to reach
            }
        });
        output.WriteLine($"  broken {broken}: {brokenHarm} parts harmed; into a turret or barbette {turret}, flashed {flashed}");
        Assert.True(broken > 30, "Lion's 13.5\" holes Seydlitz's armour in pieces now and then");
        Assert.True(brokenHarm > broken / 4, "the pieces do something behind the plate");
        Assert.True(turret > 10);
        Assert.InRange((double)flashed / turret, 0.5, 0.95);   // a twin's station on drill lights 1 - 0.5² = 0.75 (Magazines.LightChance, V8)
    }

    [Fact]
    public void Heavy_AP_mostly_passes_through_a_destroyer_and_HE_bursts()
    {
        var ap = Hits("destroyer", "dreadnought", 0, 10_000, 1000, 1);
        Assert.InRange(ap.Share(Outcome.PassedThrough), 0.7, 1);
        var he = Hits("destroyer", "dreadnought", 0, 10_000, 500, 1, ShellKind.He);
        // bursts, full or low-order: the rest are its fuze's blinds and its filler's duds (P3; user, 2026-10-17)
        Assert.InRange(he.Share(Outcome.BurstInside) + he.Share(Outcome.LowOrder), 0.9, 1);
    }

    [Fact]
    public void Plates_hold_hole_or_let_through_by_three_limits()
    {
        // P4: under a face-hardened belt's holing limit a shell is stopped (spall from its band), from it up to the Navy
        // limit it holes the plate in pieces, past that it's through; a shattered one through holes it in pieces too
        int holed = 0, spalled = 0;
        var r = Hits("dreadnought", "seydlitz", 0, 12_000, 1000, 10, each: (_, path, t, _) =>
        {
            if (t.Outcome == Outcome.Holed)
            {
                holed++;
                Assert.False(t.Bursts);
                Assert.True(t.Plate >= 0 && t.StopT > path.Crossings[t.Plate].T, "its pieces go through the hole");
            }
            if (!double.IsNaN(t.Spall))
            {
                spalled++;
                Assert.InRange(t.Spall, 0, 1);
                Assert.True(t.Plate >= 0 && t.StopT <= path.Crossings[t.Plate].T, $"{t.Outcome}: stopped at the plate");
            }
        });
        output.WriteLine($"holed {holed}, in the spall band {spalled}");
        Assert.True(holed > 0 && spalled > 0);
        Assert.Equal(holed, r.Outcomes[(int)Outcome.Holed]);
    }

    [Fact]
    public void A_turned_or_glanced_shell_bends_its_path_and_the_path_follows_it()
    {
        // P5: a plate a shell gets through turns it, one it glances off sends it skidding, and the path bends with it:
        // every crossing in order along the bent path and on it (At(T) is its point), the glance's plate kept, and every
        // cell it leaves one it entered (a bend once lost the cell behind the belt, and the hole with it)
        int bent = 0, glanced = 0;
        Hits("super_dreadnought", "lion", 0, 12_000, 600, 10, each: (_, path, t, _) =>
        {
            if (path.Legs > 1)
                bent++;
            if (t.Glance >= 0)
            {
                glanced++;
                Assert.True(t.Glance < path.Count && path.Crossings[t.Glance].Plate != PlateKind.None, "the plate it glanced off");
                Assert.True(path.Legs > 1, "a glance bends the path");
            }
            double last = double.NegativeInfinity;
            int cell = -1;
            foreach (var x in path.Crossings)
            {
                Assert.True(x.T >= last - 1e-9, "in order along the path");
                last = x.T;
                if (x.Kind == CrossingKind.CellIn)
                    cell = x.Index;
                else if (x.Kind == CrossingKind.CellOut)
                {
                    Assert.True(x.Index == cell, $"out of cell {x.Index} at {x.T:0.00} m, in {cell}");
                    cell = -1;
                }
                var p = path.At(x.T);
                double d = Math.Sqrt((p.X - x.Point.X) * (p.X - x.Point.X) + (p.Y - x.Point.Y) * (p.Y - x.Point.Y) + (p.Z - x.Point.Z) * (p.Z - x.Point.Z));
                Assert.True(d < 1e-6, $"crossing at {x.T:0.000} m is {d:E1} m off the path");
            }
        });
        output.WriteLine($"bent {bent}, glanced {glanced} of 600");
        Assert.True(bent > 0 && glanced > 0);
    }

    [Fact]
    public void Ten_4in_HE_hits_usually_cripple_a_destroyer_and_seldom_sink_it()
    {
        // with half an hour of flooding and fire after: crippled more often than sunk (fighting.md 4.3b). Lost up to 8%:
        // the band was widened to 20% for magazines straight behind one plate (docs/battle/shells-armour-damage.md S1)
        // and narrowed again once they went under the waterline behind a wing of stores (user, 2026-10-16,
        // docs/shipgen/protection-plan.md H2: 2 and 3% lost, the rest of the band the 60-ship sample's noise), and widened
        // to 15% when a burst in a handling room, among the charges passing up, became a flash source (user, 2026-10-17,
        // docs/battle/shells-armour-damage.md E5: 11.7 and 6.7% lost), and to 20% when casualties came to count men, fewer
        // of them left to fight the fires (user, 2026-10-17, E6: 12% and 6.8% over 600 ships, this sample's 17%). 200 ships
        // since the transmitting stations (fire-control.md F4c): their weight moved the layout, and 60 ships drew 22% lost
        // where 600 gave 13.2% and 4.8% (this sample: 14.5% and 5%)
        foreach (string dd in new[] { "destroyer", "tb_destroyer" })
        {
            var r = Hits(dd, "lion", 1, 6_000, 2000, 10, settleS: 1800);
            Assert.InRange((double)r.Crippled / r.Ships, 0.5, 1);
            Assert.InRange((double)r.Lost / r.Ships, 0, 0.2);
            Assert.True(r.Crippled > 3 * r.Lost, "crippled far more often than sunk");
        }
    }

    [Fact]
    public void A_battleship_under_medium_HE_loses_upper_works_and_fire_control_and_keeps_speed_and_turrets()
    {
        var c = Class("super_dreadnought");
        var r = Hits("super_dreadnought", "tiger_1914", 1, 8_000, 1500, 30, settleS: 1800);
        // and stays afloat (fighting.md 4.3b), but for the rare magazine a fire cooks off, rare by design (user,
        // 2026-10-15): about 1.5 % of them over 200 ships, 2.1 % over 333 with her director in the foretop
        // (fire-control.md F4b), so a few in 50 is chance
        Assert.InRange((double)r.Lost / r.Ships, 0, 0.06);
        // her speed: the funnels' draught and, since lyddite's fire counts (fire.md B5: ~7 fires in 30 hits, 08 §5's "about
        // 8 small fires"), some smoke in her machinery; 84% at B5
        Assert.InRange(r.SpeedShare / r.Ships, 0.8, 1);
        Assert.InRange(r.MainWorking / r.MainMounts, 0.85, 1);
        Assert.InRange(r.DirectorsWorking / r.Directors, 0, 0.9);   // fire control lost in some
        int upper = 0, below = 0;
        for (int i = 0; i < c.Components.Length; i++)
            if (c.Components[i].Kind is ComponentKind.Superstructure or ComponentKind.Funnel or ComponentKind.Mast)
                upper += r.PartsOut[i];
        for (int i = c.Components.Length; i < c.NodeCount; i++)
            below += r.PartsOut[i];
        output.WriteLine($"  upper works out {upper}, spaces below out {below}");
        // 3.3 before EX4, 3.0 after: the near field goes on through what it opens; 1.85 with one outside (2026-11-13): a burst on her belt
        // throws its side spray through the thin plating beside it into the spaces behind, as a near miss's always did; 1.53 on
        // 2026-12-24, and 1.38 once the gas lifted a part only through what it tore under it (the user took the limit from 1.5 to 1.3)
        Assert.True(upper > 1.3 * below, "the upper works take it");
    }

    [Fact]
    public void Heavy_AP_at_long_range_seldom_gets_through_the_belt_and_jams_turrets()
    {
        int belt = 0, through = 0;
        var c = Class("super_dreadnought");
        var r = Hits("super_dreadnought", "super_dreadnought", 0, 16_000, 3000, 1, each: (_, path, t, _) =>
        {
            var xs = path.Crossings;
            for (int i = 0; i < xs.Length; i++)
            {
                if (xs[i].Kind is CrossingKind.PartIn)
                    return;   // a part first: not a belt hit
                if (xs[i].Plate == PlateKind.SideArmour)
                {
                    if (c.SidePlates[xs[i].Index].Kind != StrakeKind.Belt)
                        return;   // the main belt's, not an upper or end strake's
                    belt++;
                    through += t.StopT > xs[i].T + 0.5 ? 1 : 0;
                    return;
                }
            }
        });
        output.WriteLine($"  belt hits {belt}, got through {through} ({100.0 * through / Math.Max(belt, 1):0}%); jams {100.0 * r.Jams / r.Hits:0.0}% a hit");
        Assert.True(belt > 100);
        Assert.InRange((double)through / belt, 0, 0.3);
        Assert.InRange((double)r.Jams / r.Hits, 0.005, 0.2);
    }

    // ------------------------------------------------------------------ under water (shells-armour-damage.md P6)

    [Fact]
    public void A_shell_under_water_bleeds_speed_by_its_run_and_a_diving_one_keeps_it_longer()
    {
        var (shell, _) = Shell(Class("super_dreadnought"), 0);
        double l = WaterRun.DecayM(shell, Settings), ld = WaterRun.DecayM(shell with { Cap = Cap.BreakAway }, Settings);
        Assert.Equal(shell.CalibreMm / 1000 * Settings.UnderwaterDecayCalibres, l, 9);
        Assert.Equal(2 * l, ld, 9);
        Assert.Equal(500, WaterRun.Speed(500, 0, l));
        Assert.Equal(500 / Math.E, WaterRun.Speed(500, l, l), 9);
        Assert.True(WaterRun.Speed(500, 10, ld) > WaterRun.Speed(500, 10, l));
        // the run in a time and the time for a run are one law
        double t = WaterRun.TimeS(500, 12, l);
        Assert.Equal(12, WaterRun.RunInM(500, t, l), 9);
        Assert.True(t > 12.0 / 500);
        // the reach, with no fuze started on the water: decay lengths for a base fuze, none for a nose fuze
        var off = Settings with { FuzeStartsOnWater = false };
        Assert.Equal(Settings.UnderwaterReachDecays * l, WaterRun.ReachM(shell, 500, off), 9);
        Assert.Equal(0, WaterRun.ReachM(shell with { Fuze = Fuze.Nose }, 500, off));
        Assert.True(double.IsPositiveInfinity(WaterRun.FuzeRunM(shell, 500, off)));
        // a fuze started on the water (on since P3) cuts the reach to where it fires
        Assert.Equal(WaterRun.RunInM(500, shell.FuzeDelayS, l), WaterRun.ReachM(shell, 500, Settings), 9);
    }

    /// <summary>A shell striking yawed (one that skipped off the sea: E7's ricochet) gets through the belt less often the more
    /// it's yawed, and tumbling none of it.</summary>
    [Fact]
    public void A_yawed_shell_gets_through_less()
    {
        var cls = Class("dreadnought");
        var (shell, _) = Shell(Class("super_dreadnought"), 0);
        int Through(double yaw)
        {
            var w = World("dreadnought", out int c);
            w.Apply(ShipSystem.Spawn(c, 56, 4, 0, 0));
            var rng = RandomStream.Named(3, "test yaw");
            int n = 0;
            for (int i = 0; i < 120; i++)
            {
                w.Damage.Strike(w, new Hit
                {
                    Ship = 1, Ms = w.Time.Ms, Point = new P3(rng.NextDouble(-40, 40), cls.Beam / 2 + 1, cls.Vertical.Waterline + 1),
                    Direction = new P3(0, -0.99, -0.14), SpeedMs = 420, Shell = shell, ShellType = 0, YawDeg = yaw,
                });
                n += w.Damage.LastTerminal.Outcome is Outcome.Defeated or Outcome.Ricochet or Outcome.BurstOutside ? 0 : 1;
            }
            return n;
        }
        int a = Through(0), b = Through(8), c = Through(20), d = Through(30);
        output.WriteLine($"a 15\" at 420 m/s on the dreadnought's belt, through of 120: true {a}, yawed 8° {b}, 20° {c}, tumbling 30° {d}");
        Assert.True(a > 0 && a >= b && b >= c, "the more yawed, the less gets through");
        Assert.True(c < a);
        Assert.Equal(0, d);
    }

    /// <summary>A hit on the dreadnought's side 2 m under its waterline, having run runM under the water first.</summary>
    static TerminalResult UnderwaterHit(World w, ShellTypeRow shell, double runM)
    {
        var cls = Class("dreadnought");
        w.Damage.Strike(w, new Hit
        {
            Ship = 1, Ms = w.Time.Ms, Point = new P3(0, cls.Beam / 2 + 1, cls.Vertical.Waterline - 2), Direction = new P3(0, -0.94, -0.34),
            SpeedMs = 500, WaterRunM = runM, Shell = shell, ShellType = 0,
        });
        return w.Damage.LastTerminal;
    }

    [Fact]
    public void An_underwater_hit_strikes_at_what_its_run_left_it()
    {
        var w = World("dreadnought", out int c);
        var (shell, _) = Shell(Class("super_dreadnought"), 0);
        w.Apply(ShipSystem.Spawn(c, 56, 4, 0, 10));
        double l = WaterRun.DecayM(shell, Settings), last = double.PositiveInfinity;
        foreach (double run in new[] { 0.0, 2, 5, 10, 20 })
        {
            var t = UnderwaterHit(w, shell, run);
            output.WriteLine($"run {run} m: {t.StrikeMs:0} m/s, {t.Outcome}");
            Assert.Equal(run > 0, t.Underwater);
            Assert.Equal(500 * Math.Exp(-run / l), t.StrikeMs, 6);
            Assert.True(t.StrikeMs < last || run == 0);
            last = t.StrikeMs;
        }
    }

    [Fact]
    public void A_fuze_started_on_the_water_arms_the_shell_at_the_hull()
    {
        var w = World("dreadnought", out int c, Settings with { FuzeStartsOnWater = true });
        var (shell, _) = Shell(Class("super_dreadnought"), 0);
        w.Apply(ShipSystem.Spawn(c, 56, 4, 0, 10));
        for (int i = 0; i < 40; i++)
        {
            // a metre of water: it still gets through the lower belt (P1a's Thompson stops it there after 3 m, at 365 m/s)
            var t = UnderwaterHit(w, shell, 1);
            Assert.True(t.Outcome is not (Outcome.PassedThrough or Outcome.Defeated or Outcome.Ricochet), $"{t.Outcome}: armed at the hull");
        }
    }

    // ------------------------------------------------------------------ the hooks

    static World World(string design, out int cls, SimSettings? s = null)
    {
        var w = new World(Start, 3, s ?? Settings);
        cls = w.Ships.AddClass(Class(design));
        return w;
    }

    static ShipState Ship(World w, int e) => w.Ships.Store[w.Ships.Store.SlotOf(e)];

    [Fact]
    public void A_wrecked_mount_stops_firing_and_a_wrecked_director_drops_its_battery_to_local_control()
    {
        var w = World("dreadnought", out int c);
        var cls = Class("dreadnought");
        var p = Earth.Position(56, 4);
        var f = Earth.Forward(p, 90);
        Earth.Advance(ref p, ref f, 9000);
        var (tl, to) = Earth.LatLon(p);
        w.Apply(ShipSystem.Spawn(c, 56, 4, 0, 15, side: 0));
        w.Apply(ShipSystem.Spawn(c, tl, to, 0, 15, side: 1));
        var mounts = cls.Links(cls.Batteries[0].Mounts);
        int a = mounts[0];
        w.Apply(DamageSystem.Wreck(1, cls.Mounts[a].Component, PartState.Destroyed));
        // every control position of the battery: its director and after control's rangefinder (fire-control.md F4b: with
        // either left, it fights from it)
        foreach (int u in cls.Links(cls.Batteries[0].Units))
            w.Apply(DamageSystem.Wreck(1, cls.FcUnits[u].Director >= 0 ? cls.Directors[cls.FcUnits[u].Director].Component
                : cls.Instruments[cls.Links(cls.FcUnits[u].Instruments)[0]].Component, PartState.Destroyed));
        w.Apply(GunnerySystem.Engage(1, 0, 2));
        w.AdvanceTo(w.Time + 6 * 60_000);
        var slot = w.Ships.Store.SlotOf(1);
        int fired = 0;
        foreach (int m in mounts)
            if (m != a)
                fired += w.Ships.Store.Combat.Mount(slot, m).Rounds < cls.Mounts[m].Rounds ? 1 : 0;
        Assert.Equal(cls.Mounts[a].Rounds, w.Ships.Store.Combat.Mount(slot, a).Rounds);
        Assert.True(fired > 0, "the others fire");
        var snap = new Snapshot();
        w.Fill(snap, truth: true);
        Assert.True(snap.Batteries.Local[0], "no director: local control");
        Assert.Equal(cls.Mounts.Length - 1, snap.Conditions.MountsWorking[snap.Conditions.IndexOf(1)]);
    }

    [Fact]
    public void The_detail_asked_for_shows_each_mount_its_rounds_and_the_crew_and_allocates_nothing_once_grown()
    {
        var w = World("dreadnought", out int c);
        var cls = Class("dreadnought");
        var p = Earth.Position(56, 4);
        var f = Earth.Forward(p, 90);
        Earth.Advance(ref p, ref f, 9000);
        var (tl, to) = Earth.LatLon(p);
        w.Apply(ShipSystem.Spawn(c, 56, 4, 0, 15, side: 0));
        w.Apply(ShipSystem.Spawn(c, tl, to, 0, 15, side: 1));
        var mounts = cls.Links(cls.Batteries[0].Mounts);
        int a = mounts[0];
        w.Apply(DamageSystem.Wreck(1, cls.Mounts[a].Component, PartState.Destroyed));
        w.Apply(GunnerySystem.Engage(1, 0, 2));
        w.AdvanceTo(w.Time + 3 * 60_000);
        var snap = new Snapshot();
        (snap.DetailWanted[0], snap.DetailWanted[1], snap.DetailWantedCount) = (1, 99, 2);
        w.Fill(snap, truth: true);
        var d = snap.Details;
        Assert.Equal(1, d.Count);
        Assert.Equal(-1, d.IndexOf(99));
        int r = d.IndexOf(1);
        Assert.Equal(cls.Mounts.Length, d.MountCount[r]);
        Assert.Equal(MountStatus.Out, d.Mount[d.MountStart[r] + a]);
        int b = mounts[1], rounds = d.MountAp[d.MountStart[r] + b] + d.MountCommon[d.MountStart[r] + b] + d.MountHe[d.MountStart[r] + b];
        Assert.True(d.Mount[d.MountStart[r] + b] is MountStatus.Ready or MountStatus.Loading, $"{d.Mount[d.MountStart[r] + b]}");
        Assert.InRange(rounds, 1, cls.Mounts[b].Rounds - 1);   // fired some
        Assert.True(d.Complement[r] > 100, $"complement {d.Complement[r]}");
        int i = 0;
        while (snap.Batteries.Shooter[i] != 1 || snap.Batteries.Battery[i] != 0)
            i++;
        Assert.InRange(snap.Batteries.RangeM[i], 7000, 11_000);

        long before = GC.GetAllocatedBytesForCurrentThread();
        w.Fill(snap, truth: true);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void The_player_sees_only_the_outside_of_an_enemy_and_no_fight_between_others()
    {
        var w = World("dreadnought", out int c);
        var cls = Class("dreadnought");
        var p = Earth.Position(56, 4);
        var f = Earth.Forward(p, 90);
        Earth.Advance(ref p, ref f, 9000);
        var (tl, to) = Earth.LatLon(p);
        w.Apply(ShipSystem.Spawn(c, 56, 4, 0, 15, side: 0));
        w.Apply(ShipSystem.Spawn(c, tl, to, 0, 15, side: 1));
        w.Apply(ShipSystem.Spawn(c, tl + 0.08, to, 0, 15, side: 2));
        w.Apply(Command.SetPlayerSide(0));
        int funnel = -1, shaft = -1;
        for (int i = 0; i < cls.Components.Length; i++)
            if (cls.Components[i].Kind == ComponentKind.Funnel && funnel < 0)
                funnel = i;
            else if (cls.Components[i].Kind == ComponentKind.Shaft && shaft < 0)
                shaft = i;
        w.Apply(DamageSystem.Wreck(2, funnel, PartState.Destroyed));
        w.Apply(DamageSystem.Wreck(2, shaft, PartState.Destroyed));
        w.Apply(GunnerySystem.Engage(2, 0, 3));   // two sides the player isn't, at each other
        w.AdvanceTo(w.Time + 3 * 60_000);

        var snap = new Snapshot();
        w.Fill(snap);
        int k = snap.Sighted.IndexOf(2);
        Assert.True(k >= 0, "the enemy is in sight");
        bool sawFunnel = false;
        for (int i = 0; i < snap.Sighted.PartCount[k]; i++)
        {
            int part = snap.Sighted.Parts[snap.Sighted.PartStart[k] + i];
            Assert.NotEqual(shaft, part);   // inside her: not seen
            sawFunnel |= part == funnel && snap.Sighted.PartStates[snap.Sighted.PartStart[k] + i] == PartState.Destroyed;
        }
        Assert.True(sawFunnel, "her wrecked funnel shows");
        for (int i = 0; i < snap.CombatLog.Count; i++)
            Assert.False(snap.CombatLog.Entries[i].Shooter == 2, "a fight between others isn't the player's to read");

        w.Fill(snap, truth: true);
        bool any = false;
        for (int i = 0; i < snap.CombatLog.Count; i++)
            any |= snap.CombatLog.Entries[i].Shooter == 2 && snap.CombatLog.Seq[i] < snap.CombatLog.Written;
        Assert.True(any, "with the truth, it's all there");
    }

    [Fact]
    public void Boilers_lost_slow_the_ship_at_any_clock_speed()
    {
        var cls = Class("dreadnought");
        double top = cls.Motion.MaxSpeedKn;
        foreach (double speed in new[] { 1.0, 1000 })
        {
            var w = World("dreadnought", out int c);
            w.Apply(ShipSystem.Spawn(c, 56, 4, 0, top));
            w.Apply(Command.SetSpeed(speed));
            w.AdvanceTo(w.Time + 60_000);
            for (int r = 0; r < cls.Rooms.Length; r++)
                if (cls.Rooms[r].Kind == RoomKind.BoilerRoom)
                    w.Apply(DamageSystem.Wreck(1, cls.RoomNode(r), PartState.Damaged));   // each at half: half the steam
            w.AdvanceTo(w.Time + 30 * 60_000);
            double kn = Ship(w, 1).Speed / Handling.MsPerKnot;
            output.WriteLine($"at {speed}x: {Ship(w, 1).Tier}, power {Ship(w, 1).PowerCap:0.00}, {kn:0.0} kn of {top:0.0}");
            Assert.Equal(0.5, Ship(w, 1).PowerCap, 3);
            Assert.InRange(kn, 0.7 * top, 0.9 * top);   // half the plant's power: 80-85% of the speed (P ∝ v³, or a little less steep)
        }
    }

    [Fact]
    public void A_rudder_jammed_over_keeps_the_ship_circling()
    {
        var w = World("dreadnought", out int c, Settings with { RudderJamChance = 1 });
        var cls = Class("dreadnought");
        w.Apply(ShipSystem.Spawn(c, 56, 4, 0, 15));
        w.Apply(ShipSystem.Rudder(1, -20));
        w.AdvanceTo(w.Time + 20_000);
        int steering = Enumerable.Range(0, cls.Rooms.Length).First(r => cls.Rooms[r].Kind == RoomKind.Steering);
        w.Apply(DamageSystem.Wreck(1, cls.RoomNode(steering), PartState.Destroyed));
        Assert.Equal(Steering.Jammed, Ship(w, 1).Steering);
        w.Apply(ShipSystem.Course(1, 0));   // the helm can't move it
        double h0 = Ship(w, 1).HeadingDeg;
        w.AdvanceTo(w.Time + 60_000);
        double turned = h0 - Ship(w, 1).HeadingDeg;
        turned -= 360 * Math.Floor(turned / 360);
        output.WriteLine($"rudder {Ship(w, 1).Rudder * 180 / Math.PI:0.0}°, turned {turned:0}° to port in a minute");
        Assert.True(Ship(w, 1).Rudder < -0.2, "still over to port");
        Assert.InRange(turned, 20, 359);
    }

    // ------------------------------------------------------------------ magazines set off, for the screens

    static Snapshot Snap(World w)
    {
        var snap = new Snapshot();
        w.Fill(snap, truth: true);
        return snap;
    }

    [Fact]
    public void A_magazine_set_off_by_a_hit_records_its_room_once()
    {
        // every charge lighting the next at once (magazines.md V3)
        var cls = Class("dreadnought");
        // a WWII shell (proofed to 30° on a calibre of plate): a WWI British one shatters on her belt at this fall (P2)
        var (shell, _) = Shell(Class("kgv"), 0);
        // she may go down by what an end magazine opened instead: a fresh ship until one breaks her
        World w = null!;
        int n = 0;
        for (ulong seed = 2; seed < 22 && (w == null || Snap(w).Blasts.Count == 0); seed++)
        {
            w = World("dreadnought", out int c, Settings with
            {
                StationLightChance = [1, 1, 1, 1, 1], DamageControlDefault = "1916 BCF", MagazinePackageR = [0, 1000, 1000, 1000],
                GirderWhipK = 100,   // and her hull made to break by it: what's tested is the record (explosions.md: whether she breaks is the girder's)
            });
            w.Apply(ShipSystem.Spawn(c, 56, 4, 0, 10));
            w.AdvanceTo(w.Time + 1000);
            var rng = RandomStream.Named(seed, "test magazine hits");
            for (n = 0; n < 2000 && Ship(w, 1).Alive && w.Ships.Store.Combat.Condition(w.Ships.Store.SlotOf(1)).Status == ShipStatus.Afloat; n++)
                w.Damage.Strike(w, new Hit
                {
                    Ship = 1, Ms = w.Time.Ms, Point = new P3(rng.NextDouble(-60, 60), cls.Beam / 2 + 1, rng.NextDouble(-2, 10)),
                    Direction = new P3(0, -0.8, -0.6), SpeedMs = 500, Shell = shell, ShellType = 0,
                });
        }
        var b = Snap(w).Blasts;
        output.WriteLine($"blew after {n} hits: room {b.Room[0]}, {b.Cause[0]}");
        Assert.Equal(1, b.Count);
        Assert.Equal(RoomKind.Magazine, cls.Rooms[b.Room[0]].Kind);
        Assert.Equal(BlastCause.Shell, b.Cause[0]);
        Assert.Equal(1, b.Ship[0]);
        Assert.True((b.At[0] - Ship(w, 1).Position).Length < 1);
    }

    // ------------------------------------------------------------------ hits and fires, for the world view (hits-and-fires.md I0)

    [Fact]
    public void Each_shell_hit_records_its_outcome_burst_and_exit_for_the_screens()
    {
        var w = World("destroyer", out int c);
        var cls = Class("destroyer");
        w.Apply(ShipSystem.Spawn(c, 56, 4, 0, 10));
        w.AdvanceTo(w.Time + 1000);
        var rng = RandomStream.Named(3, "test hits seen");
        int n = 0;
        foreach (var kind in (ShellKind[])[ShellKind.Ap, ShellKind.He])
        {
            var (shell, _) = Shell(Class("dreadnought"), 0, kind);
            for (int i = 0; i < 20; i++, n++)
                w.Damage.Strike(w, new Hit
                {
                    Ship = 1, Ms = w.Time.Ms, Point = new P3(rng.NextDouble(-30, 30), cls.Beam / 2 + 0.5, rng.NextDouble(1, 4)),
                    Direction = new P3(0, -0.96, -0.28), SpeedMs = 480, Shell = shell, ShellType = 0, Shooter = 2,
                });
        }
        // a near miss is its splash: no hit record
        var (he, _) = Shell(Class("dreadnought"), 0, ShellKind.He);
        w.Damage.Strike(w, new Hit
        {
            Ship = 1, Ms = w.Time.Ms, Point = new P3(0, cls.Beam / 2 + 8, -2), Direction = new P3(0, -0.96, -0.28), SpeedMs = 100,
            Source = HitSource.NearMiss, Shell = he, Force = 1, Shooter = 2,
        });
        var h = Snap(w).Hits;
        Assert.Equal(n, h.Count);
        int exits = 0, bursts = 0;
        for (int i = 0; i < h.Count; i++)
        {
            Assert.Equal(1, h.Ship[i]);
            Assert.Equal(2, h.Shooter[i]);
            Assert.Equal(c, h.Class[i]);
            if ((h.Shows[i] & HitShows.Exit) != 0)
            {
                exits++;
                Assert.True(h.ExitAt[i].Y < 0, "a shell through her from starboard leaves to port");
                Assert.True(h.ExitDirection[i].Y < 0 && h.ExitMs[i] > 0);
            }
            if (h.Burst[i] != BurstKind.None)
            {
                bursts++;
                Assert.True(h.BurstS[i] >= 0 && h.FillerKg[i] > 0);
                Assert.InRange(h.BurstAt[i].Y, -cls.Beam / 2 - 5, cls.Beam / 2 + 5);
            }
        }
        output.WriteLine($"{h.Count} hits: {exits} flew on, {bursts} burst");
        Assert.True(exits >= 10, "heavy AP mostly passes through a destroyer");
        Assert.True(bursts >= 10, "HE bursts");
    }

    [Fact]
    public void Only_fires_that_show_are_listed_for_the_world_and_for_an_enemy_seen()
    {
        // nobody fighting it, so it develops
        var nobody = Settings.DamageControl.Single(d => d.Name == "1890") with { Name = "nobody", WatchS = -1, PartyShare = 0, TurnTo = 0, FloodMagazineS = -1 };
        var w = World("dreadnought", out int c, Settings with { DamageControl = [.. Settings.DamageControl, nobody], DamageControlDefault = "nobody" });
        var cls = Class("dreadnought");
        w.Apply(ShipSystem.Spawn(c, 56, 4, 0, 10));
        int cell = Enumerable.Range(0, cls.Cells.Length).First(i => cls.FireSpaces[i].Use is FireUse.Quarters or FireUse.Cabins && !cls.Cells[i].BelowWaterline);
        w.Apply(DamageSystem.BurnCell(1, cell));
        var k = w.Ships.Store.Combat.Condition(w.Ships.Store.SlotOf(1));
        Assert.Equal(BurnPhase.Grow, k.Fire[cell].Phase);

        // growing inside her: her own side knows of it, nobody sees it
        var own = Snap(w).Ships;
        Assert.Equal(1, own.FireCount[0]);
        Assert.Equal(0, own.ShowCount[0]);
        var seen = new ShipsView();
        var contacts = new ContactsView();
        contacts.EnsureCapacity(1);
        (contacts.Count, contacts.Entity[0], contacts.InSight[0], contacts.Side[0]) = (1, 1, true, 0);
        w.Ships.FillSighted(seen, new ShipsView(), contacts, new bool[256], w.Time.Ms);
        Assert.Equal(1, seen.Count);
        Assert.Equal(0, seen.FireCount[0]);

        // developed: it shows, to her and to whoever has her in sight
        for (int s = 0; s < 1800 && !Fires.Shows(cls.FireSpaces[cell], k.Fire[cell]); s += 10)
            w.AdvanceTo(w.Time + 10_000);
        Assert.True(Fires.Shows(cls.FireSpaces[cell], k.Fire[cell]), $"{k.Fire[cell].Phase}");
        own = Snap(w).Ships;
        int j = own.ShowStart[0];
        Assert.True(own.ShowCount[0] >= 1);
        Assert.Equal(cell, own.ShowSpace[j]);
        Assert.True(own.ShowMW[j] > 0 && own.ShowWidthM[j] > 0);
        var box = cls.Cells[cell].Box;
        Assert.InRange(own.ShowAt[j].X, box.X0, box.X1);
        Assert.True(own.ShowAt[j].Z >= box.Top - 1e-9, "inside, its flames come up through the deck over it");
        w.Ships.FillSighted(seen, new ShipsView(), contacts, new bool[256], w.Time.Ms);
        Assert.True(seen.FireCount[0] >= 1);
        Assert.True(seen.ShowCount[0] >= 1);
    }

    [Fact]
    public void A_magazine_set_off_by_a_fire_records_its_room()
    {
        // a magazine quick to cook off, and nobody fighting the fire or flooding it (fire.md B2)
        var nobody = Settings.DamageControl.Single(d => d.Name == "1890") with { Name = "nobody", WatchS = -1, PartyShare = 0, TurnTo = 0, FloodMagazineS = -1 };
        var w = World("dreadnought", out int c, Settings with
        {
            FireMagazineS = [60, 60, 60, 60, 60], DamageControl = [.. Settings.DamageControl, nobody], DamageControlDefault = "nobody",
            MagazinePackageR = [0, 1000, 1000, 1000],   // every charge lighting the next at once
            GirderWhipK = 100,   // and her hull made to break by it: what's tested is the record (explosions.md: whether she breaks is the girder's)
        });
        var cls = Class("dreadnought");
        w.Apply(ShipSystem.Spawn(c, 56, 4, 0, 10));
        // a space that burns next to a magazine
        bool Magazine(int cell) => cls.Rooms[cls.Cells[cell].Room].Kind == RoomKind.Magazine;
        int next = Enumerable.Range(0, cls.Cells.Length).First(i => cls.FireSpaces[i].Use != FireUse.None &&
            cls.Neighbours(cls.Cells[i].Neighbours).ToArray().Any(n => Magazine(n.Cell)));
        w.Apply(DamageSystem.BurnCell(1, next));
        var k = w.Ships.Store.Combat.Condition(w.Ships.Store.SlotOf(1));
        for (int min = 0; min < 30 && k.Status == ShipStatus.Afloat; min++)
            w.AdvanceTo(w.Time + 60_000);
        var b = Snap(w).Blasts;
        output.WriteLine($"{k.Loss}, {b.Count} blasts");
        Assert.Equal(LossKind.Magazine, k.Loss);
        Assert.Equal(1, b.Count);
        Assert.Equal(RoomKind.Magazine, cls.Rooms[b.Room[0]].Kind);
        Assert.Equal(BlastCause.Fire, b.Cause[0]);
    }

    [Fact]
    public void The_dev_sets_off_a_mounts_magazine_and_the_record_outlives_the_ship_for_its_while()
    {
        var w = World("dreadnought", out int c, Settings with { BlastLifeMs = 120_000 });
        var cls = Class("dreadnought");
        w.Apply(ShipSystem.Spawn(c, 56, 4, 0, 10));
        int mount = Enumerable.Range(0, cls.Mounts.Length).First(m => cls.Mounts[m].Magazine >= 0);
        w.Apply(DamageSystem.Sink(1, LossKind.Magazine, mount));
        w.Apply(DamageSystem.Sink(1, LossKind.Magazine, mount));   // going down already: nothing more
        var b = Snap(w).Blasts;
        Assert.Equal(1, b.Count);
        Assert.Equal(cls.Mounts[mount].Magazine, b.Room[0]);
        Assert.Equal(BlastCause.Dev, b.Cause[0]);
        w.AdvanceTo(w.Time + 90_000);
        Assert.Equal(-1, w.Ships.Store.SlotOf(1));   // gone under
        Assert.Equal(1, Snap(w).Blasts.Count);
        w.AdvanceTo(w.Time + 60_000);
        Assert.Equal(0, Snap(w).Blasts.Count);
    }

    [Fact]
    public void Hits_replay_and_allocate_nothing()
    {
        var w = World("dreadnought", out int c);
        var cls = Class("dreadnought");
        var (shell, _) = Shell(Class("super_dreadnought"), 0);
        w.Apply(ShipSystem.Spawn(c, 56, 4, 0, 10));
        w.AdvanceTo(w.Time + 1000);
        var rng = RandomStream.Named(1, "test hits");
        Hit Next() => new()
        {
            Ship = 1, Ms = w.Time.Ms, Point = new P3(rng.NextDouble(-60, 60), cls.Beam / 2 + 1, rng.NextDouble(-6, 4)), Direction = new P3(0, -0.96, -0.28),
            SpeedMs = 450, Shell = shell, ShellType = 0,
        };
        for (int i = 0; i < 20; i++)
            w.Damage.Strike(w, Next());
        // a hit that loses her may allocate (a drop may; a magazine can take her in these 100, magazines.md "Too safe")
        long allocated = 0;
        for (int i = 0; i < 100; i++)
        {
            var hit = Next();
            long before = GC.GetAllocatedBytesForCurrentThread();
            bool afloat = w.Ships.Store.Combat.Condition(0).Status == ShipStatus.Afloat;
            w.Damage.Strike(w, hit);
            if (afloat && w.Ships.Store.Combat.Condition(0).Status == ShipStatus.Afloat)
                allocated += GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Assert.Equal(0, allocated);

        // the same hits on a second world: the same condition
        var w2 = World("dreadnought", out int c2);
        w2.Apply(ShipSystem.Spawn(c2, 56, 4, 0, 10));
        w2.AdvanceTo(w2.Time + 1000);
        rng = RandomStream.Named(1, "test hits");
        for (int i = 0; i < 120; i++)
            w2.Damage.Strike(w2, Next() with { Ms = w2.Time.Ms });
        Assert.Equal(w.ComputeHash(), w2.ComputeHash());
    }
}
