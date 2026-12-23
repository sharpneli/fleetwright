using Fleetwright.Sim.Ai;
using Fleetwright.Sim.Ai.Captains;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;
using Xunit;
using Xunit.Abstractions;

namespace Fleetwright.Sim.Tests;

/// <summary>The captains at night by doctrine (docs/battle/night.md Q7): a ship lit turns away from the light with her own
/// lights out, or fights on; searchlights never, to fire, or to search; a ship not made out challenged only within the
/// doctrine's range.</summary>
public class NightDoctrineTests(ITestOutputHelper output)
{
    static readonly SimSettings S = SimSettings.Load(Path.Combine(Fleet.Repo, "Content", "Sim", "settings.json")) with { Smoke = false };
    const double Lat = 56, Lon = 4;

    /// <summary>A light cruiser (side 1, entity 1) steaming north at 10 kn and a destroyer (side 2, entity 2) stopped 0.75 km
    /// to the east of her, on the Dover Strait's moonless night (or this far apart under a full moon high over the North Sea);
    /// the AI on both, both sides' star shell off; their torpedoes at will, or only on order (a test of lights alone: a ship
    /// whose torpedoes are running keeps dark, Q16).</summary>
    static (World W, AiSystem Ai) Night(double apartLonDeg = 0.012, bool fullMoon = false, bool torpedoes = true)
    {
        var w = new World(fullMoon ? WorldTime.FromUtc(1916, 9, 12, 23, 30) : WorldTime.FromUtc(1917, 4, 21, 0), 7, S);
        var ai = new AiSystem(w);
        int cl = w.Ships.AddClass(Fleet.Get("light_cruiser").Class!);
        int dd = w.Ships.AddClass(Fleet.Get("destroyer").Class!);
        w.Apply(Command.SetWeather(20_000));
        w.Apply(ShipSystem.Spawn(cl, Lat, Lon, 0, 10, 1));
        w.Apply(ShipSystem.Spawn(dd, Lat, Lon + apartLonDeg, 180, 0, 2));
        foreach (int side in new[] { 1, 2 })
        {
            w.Apply(ai.Orders.SideDoctrine(side, DoctrineField.StarShell, (double)StarShellUse.Never));
            if (!torpedoes)
                w.Apply(ai.Orders.SideDoctrine(side, DoctrineField.Torpedoes, (double)TorpedoUse.OnOrder));
        }
        return (w, ai);
    }

    static ShipState Ship(World w, int e) => w.Ships.Store[w.Ships.Store.SlotOf(e)];

    /// <summary>Held in the destroyer's beam (the player's, so her captain keeps it on her), the cruiser turns stern to it
    /// with her own lights out by "turn away"; by "fight on" she holds her course.</summary>
    [Fact]
    public void A_ship_lit_turns_away_with_her_lights_out_or_fights_on()
    {
        (double Course, CaptainReason Why, SearchlightOrder Lights) Play(WhenLit rule)
        {
            var (w, ai) = Night(0.03, fullMoon: true, torpedoes: false);
            w.Apply(ai.Orders.SideDoctrine(1, DoctrineField.WhenLit, (double)rule));
            w.Apply(ai.Orders.SideDoctrine(2, DoctrineField.Unknowns, (double)Unknowns.Hold));
            w.AdvanceTo(w.Time + 30_000);
            w.Apply(ai.Orders.Beams(Unit.Ship(2), true));
            w.Apply(SearchlightSystem.Order(2, SearchlightOrder.Illuminate, 1));
            w.AdvanceTo(w.Time + 30_000);
            return (Ship(w, 1).CourseOrderDeg, ai.Captains.ReasonOf(1), w.Searchlights.OrderOf(1, w.Time.Ms).Order);
        }
        var away = Play(WhenLit.TurnAway);
        var on = Play(WhenLit.FightOn);
        output.WriteLine($"turn away: course {away.Course:F0}°, {away.Why}, her lights {away.Lights}; fight on: course {on.Course:F0}°, {on.Why}");
        Assert.Equal(CaptainReason.Lit, away.Why);
        Assert.InRange(away.Course, 240, 300);   // the light is east of her: west
        Assert.Equal(SearchlightOrder.Off, away.Lights);
        Assert.NotEqual(CaptainReason.Lit, on.Why);
        Assert.True(on.Course < 20 || on.Course > 340, "held on");
    }

    /// <summary>A destroyer she's engaged and can't see in the dark: lit with her searchlights "to fire", never "never"; and
    /// "search" sweeps toward a ship not made out that she holds her fire on.</summary>
    [Fact]
    public void Searchlights_by_doctrine_never_to_fire_or_to_search()
    {
        SearchlightOrder Play(SearchlightUse use, Unknowns unknowns)
        {
            var (w, ai) = Night(0.03, fullMoon: true, torpedoes: false);
            w.Apply(ai.Orders.SideDoctrine(1, DoctrineField.Searchlights, (double)use));
            w.Apply(ai.Orders.SideDoctrine(1, DoctrineField.Unknowns, (double)unknowns));
            w.Apply(ai.Orders.SideDoctrine(2, DoctrineField.Unknowns, (double)Unknowns.Hold));
            w.Apply(ai.Orders.SideDoctrine(2, DoctrineField.Searchlights, (double)SearchlightUse.Never));
            var seen = SearchlightOrder.Off;
            for (int s = 0; s < 90; s++)
            {
                w.AdvanceTo(w.Time + 1_000);
                var o = w.Searchlights.OrderOf(1, w.Time.Ms).Order;
                if (o > seen)
                    seen = o;
            }
            return seen;
        }
        var toFire = Play(SearchlightUse.ToFire, Unknowns.Fire);
        var never = Play(SearchlightUse.Never, Unknowns.Fire);
        var search = Play(SearchlightUse.Search, Unknowns.Hold);
        var held = Play(SearchlightUse.ToFire, Unknowns.Hold);
        output.WriteLine($"to fire: {toFire}; never: {never}; search, holding her fire: {search}; to fire, holding: {held}");
        Assert.Equal(SearchlightOrder.Illuminate, toFire);
        Assert.Equal(SearchlightOrder.Off, never);
        Assert.Equal(SearchlightOrder.Search, search);
        Assert.True(held <= SearchlightOrder.Ready, "nothing to fire at: nothing lit");
    }

    /// <summary>A ship not made out 1.9 km off under a full moon is challenged within a 2.5 km challenge range, not within 1 km.</summary>
    [Fact]
    public void A_ship_not_made_out_is_challenged_only_within_the_doctrines_range()
    {
        bool Play(double rangeM)
        {
            var (w, ai) = Night(0.03, fullMoon: true);
            w.Apply(ai.Orders.SideDoctrine(1, DoctrineField.Unknowns, (double)Unknowns.Challenge));
            w.Apply(ai.Orders.SideDoctrine(1, DoctrineField.ChallengeM, rangeM));
            w.Apply(ai.Orders.SideDoctrine(2, DoctrineField.Unknowns, (double)Unknowns.Hold));
            for (int s = 0; s < 60; s++)
            {
                w.AdvanceTo(w.Time + 1_000);
                if (w.Challenges.ChallengeOf(1).Target == 2)
                    return true;
            }
            return false;
        }
        bool within = Play(2_500), beyond = Play(1_000);
        output.WriteLine($"challenged within 2.5 km: {within}; within 1 km: {beyond}");
        Assert.True(within);
        Assert.False(beyond);
    }

    /// <summary>A flotilla attacks a ship heading north from the side that has her against the moon's path (the moon in the
    /// west-south-west: from her starboard bow, looking back west-south-west at her), else against the brighter twilight
    /// (the sun's glow in the south-east: from her port bow); under an even sky, either.</summary>
    [Fact]
    public void A_flotilla_attacks_from_the_dark_side()
    {
        var moon = new NightSky(1e-4, 230, 0.8, 0.1);
        var twilight = new NightSky(1e-3, 0, 0, 1e-3, TwilightCdM2: 9e-4, SunBearingDeg: 130, Arch: 3.2, Glow: 10);
        var even = new NightSky(1e-4, 0, 0, 1e-4);
        int byMoon = Ai.Admirals.AdmiralLayer.DarkSide(moon, 0, S), byTwilight = Ai.Admirals.AdmiralLayer.DarkSide(twilight, 0, S),
            byEven = Ai.Admirals.AdmiralLayer.DarkSide(even, 0, S);
        output.WriteLine($"by the moon: {byMoon}; by the twilight: {byTwilight}; an even sky: {byEven}");
        Assert.Equal(1, byMoon);
        Assert.Equal(-1, byTwilight);
        Assert.Equal(0, byEven);
    }

    /// <summary>The strain of being found and fired on (docs/battle/night.md Q8; crew.md N3b): a salvo down about a green crew
    /// that straddles her, or falls while she's held in a beam, adds 0.02 at every station; trained men feel nothing, nor do
    /// green men in the dark when it misses wide.</summary>
    [Fact]
    public void A_green_crew_feels_being_lit_and_straddled()
    {
        double Strain(double experience, bool lit, bool straddle)
        {
            // no captains: nobody fires or lights by doctrine, the only light on the cruiser is the one ordered
            var w = new World(WorldTime.FromUtc(1917, 4, 21, 0), 7, S);
            int cl = w.Ships.AddClass(Fleet.Get("light_cruiser").Class!), dd = w.Ships.AddClass(Fleet.Get("destroyer").Class!);
            w.Apply(Command.SetWeather(20_000));
            w.Apply(ShipSystem.Spawn(cl, Lat, Lon, 0, 0, 1));
            w.Apply(ShipSystem.Spawn(dd, Lat, Lon + 0.012, 180, 0, 2));
            w.Apply(GunnerySystem.SetExperience(1, experience));
            w.AdvanceTo(w.Time + 30_000);
            if (lit)
                w.Apply(SearchlightSystem.Order(2, SearchlightOrder.Illuminate, 1));
            w.AdvanceTo(w.Time + 20_000);
            int slot = w.Ships.Store.SlotOf(1);
            var k = w.Ships.Store.Combat.Condition(slot);
            var c = k.Class;
            double Sum() => k.StationGroup.ToArray().Sum(g => Steadiness.Duress(c, k, g, w.Time.Ms, S));
            double before = Sum();
            w.Damage.Salvo(w, slot, straddle);
            return (Sum() - before) / k.StationGroup.Length;
        }
        double greenLit = Strain(Experience.Green, lit: true, straddle: false), greenStraddled = Strain(Experience.Green, lit: false, straddle: true);
        double greenDark = Strain(Experience.Green, lit: false, straddle: false), trainedLit = Strain(Experience.Trained, lit: true, straddle: true);
        output.WriteLine($"a station's duress from one salvo: green lit {greenLit:0.000}, green straddled {greenStraddled:0.000}, green in the dark " +
                         $"{greenDark:0.000}, trained lit and straddled {trainedLit:0.000}");
        Assert.Equal(S.DuressStraddle * S.DuressStraddleGreen, greenLit, 3);
        Assert.Equal(S.DuressStraddle * S.DuressStraddleGreen, greenStraddled, 3);
        Assert.Equal(0, greenDark, 6);
        Assert.Equal(0, trainedLit, 6);
    }

    /// <summary>A ship whose torpedoes are on their way keeps dark (docs/battle/night.md Q16; the user: "no captain would
    /// start firing when the torpedoes are still in the water"): the destroyer, the cruiser in sight and taken for a foe,
    /// looses her torpedoes and holds her guns till they're due; with her torpedoes only on order, her guns open on her.
    /// The cruiser holds her fire (an unknown to her, her searchlights never), so nobody fires on the destroyer.</summary>
    [Fact]
    public void A_ship_with_torpedoes_running_holds_her_guns_till_they_are_due()
    {
        (long Launched, long Gunned) Play(bool torpedoes)
        {
            var (w, ai) = Night(0.03, fullMoon: true, torpedoes: torpedoes);
            w.Apply(ai.Orders.SideDoctrine(1, DoctrineField.Unknowns, (double)Unknowns.Hold));
            w.Apply(ai.Orders.SideDoctrine(1, DoctrineField.Searchlights, (double)SearchlightUse.Never));
            w.Apply(ai.Orders.SideDoctrine(2, DoctrineField.Unknowns, (double)Unknowns.Fire));
            long launched = 0;
            for (int s = 0; s < 120; s++)
            {
                w.AdvanceTo(w.Time + 1_000);
                if (launched == 0 && w.Torpedoes.Fired > 0)
                    launched = w.Time.Ms;
            }
            int slot = w.Ships.Store.SlotOf(2);
            return (launched, w.Ships.Store.Combat.LastFired(slot));
        }
        var dark = Play(true);
        var open = Play(false);
        output.WriteLine($"torpedoes at will: launched at {dark.Launched}, guns last fired at {dark.Gunned}; on order: guns last fired at {open.Gunned}");
        Assert.True(dark.Launched > 0, "her torpedoes went");
        Assert.True(dark.Gunned == 0 || dark.Gunned < dark.Launched, "her guns held after her torpedoes went");
        Assert.True(open.Gunned > 0, "with no torpedoes running her guns open");
    }
}
