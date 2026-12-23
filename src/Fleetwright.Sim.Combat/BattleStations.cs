using Fleetwright.Shipgen;
using Fleetwright.Sim.Core;
using Fleetwright.Sim.Ships;

namespace Fleetwright.Sim.Combat;

/// <summary>The kinds of battle station a ship's men stand at (Shipgen's <c>Crew.BattleStations</c>, docs/battle/crew.md
/// N0): the gun crews in the mounts, the handling parties under them in the barbettes, the AA and torpedo crews, the
/// engineers, the command party, the directors' and transmitting stations' crews, the steering party, the air group, the
/// searchlights' crews, and the rest as repair men in the quarters and stores. Not an ammunition train's <see cref="StationKind"/>.</summary>
public enum BattleStation : byte
{
    Guns,
    Handling,
    Aa,
    Torpedoes,
    Machinery,
    Command,
    Directors,
    Steering,
    Air,
    /// <summary>The searchlights' crews (docs/battle/night.md Q3).</summary>
    Searchlights,
    Repair,
}

/// <summary>Which battle station each of a ship's crew groups (<see cref="Casualties"/>' groups: the parts', then the
/// cells') is, and her men at each.</summary>
public static class BattleStations
{
    public static readonly string[] Names = ["guns", "handling", "aa", "torpedoes", "machinery", "command", "directors", "steering", "air", "searchlights",
        "repair"];

    public const int Count = 11;

    /// <summary>A relief from another trade at a station, against one of its own (docs/battle/crew.md N3a) [EST: CUF R9, a
    /// crew rebuilt from mixed reliefs loses 10-20% of its rate; the frozen men of N3b count none: <see cref="AtWork"/>].</summary>
    public const double ReliefWorth = 0.7;

    /// <summary>A group's station: a part's by its kind (a superstructure by its role: a director's crew, else the command
    /// party's, where a ship with no quarters below also keeps her repair men), a cell's by its room's kind.</summary>
    public static BattleStation Of(ShipClass c, int g)
    {
        if (g < c.Components.Length)
        {
            ref readonly var p = ref c.Components[g];
            return p.Kind switch
            {
                ComponentKind.Main or ComponentKind.Secondary => BattleStation.Guns,
                ComponentKind.Barbette => BattleStation.Handling,
                ComponentKind.Aa => BattleStation.Aa,
                ComponentKind.Torpedo or ComponentKind.TorpedoTube => BattleStation.Torpedoes,
                ComponentKind.Superstructure => p.Role is ComponentRole.Director or ComponentRole.Rangefinder ? BattleStation.Directors : BattleStation.Command,
                ComponentKind.ConningTower => BattleStation.Command,
                ComponentKind.HangarBay or ComponentKind.FlightDeck => BattleStation.Air,
                ComponentKind.Searchlight => BattleStation.Searchlights,
                _ => BattleStation.Repair,
            };
        }
        int room = c.Cells[g - c.Components.Length].Room;
        return room < 0 ? BattleStation.Repair : c.Rooms[room].Kind switch
        {
            RoomKind.BoilerRoom or RoomKind.EngineRoom => BattleStation.Machinery,
            RoomKind.TransmittingStation => BattleStation.Directors,
            RoomKind.Steering => BattleStation.Steering,
            RoomKind.TorpedoRoom => BattleStation.Torpedoes,
            RoomKind.Hangar => BattleStation.Air,
            _ => BattleStation.Repair,
        };
    }

    /// <summary>A group's space untenable (N2, CUF R7): a developed fire in it. Its men aren't at work there; they wait at
    /// the nearest cover (still where the hits find them, rough) and go back when it clears. Water past their height is
    /// flooding's: the room flooded out of action takes its function with it.</summary>
    public static bool Untenable(ShipClass c, ShipCondition k, int g)
    {
        int space = g < c.Components.Length ? k.PartSpace[g] : k.CellSpace[g - c.Components.Length];
        return space >= 0 && k.Fire[space].Phase is BurnPhase.Developed or BurnPhase.Decay;
    }

    /// <summary>A group's space on fire, at any stage short of out (docs/battle/crew.md N3b: its men's duress while it burns).</summary>
    public static bool Burning(ShipClass c, ShipCondition k, int g)
    {
        int space = g < c.Components.Length ? k.PartSpace[g] : k.CellSpace[g - c.Components.Length];
        return space >= 0 && k.Fire[space].Phase is not (BurnPhase.None or BurnPhase.Out);
    }

    /// <summary>The men at work at a station: those there less the shaken and the frozen (N3b), none while its space is
    /// untenable.</summary>
    public static int AtWork(ShipClass c, ShipCondition k, int g) =>
        Untenable(c, k, g) ? 0 : Math.Max(Casualties.Men(c, k, g) - Steadiness.Idle(k, g), 0);

    /// <summary>A group's men at work over the need it was sized for (docs/battle/crew.md N2: its battle crew, Shipgen's
    /// GunCrew, CommandK, the directors' and the plant's crews), 0-1: the crew thinning, the next man stepping up and the
    /// least skilled duty dropped (1 for a group sized for nobody).</summary>
    public static double Share(ShipClass c, ShipCondition k, int g)
    {
        int need = g < c.Components.Length ? c.Components[g].BattleCrew : c.Cells[g - c.Components.Length].BattleCrew;
        if (need <= 0)
            return 1;
        // reliefs from another trade count less (N3a, CUF R9)
        double men = AtWork(c, k, g);
        if (men > 0 && k.In[g] > 0)
            men -= (1 - ReliefWorth) * Reliefs.At(c, k, g);
        return Math.Clamp(men / need, 0, 1);
    }

    /// <summary>A mount's gun crew and its supply at work (N2), each 0-1, 0 below the few the guns can't be fought without:
    /// the gunhouse's (or the open mount's) men, by <see cref="SimSettings.GunMinMenPerMm"/> of calibre a barrel, 1 to
    /// <see cref="SimSettings.GunMinMenMax"/> (the layer, the loader, the rammer); the handling men in its barbette, one a
    /// barrel; a mount with no barbette passes its own rounds.</summary>
    public static (double Crew, double Supply) Mount(ShipClass c, ShipCondition k, int mount, SimSettings s)
    {
        ref readonly var row = ref c.Mounts[mount];
        int barrels = Math.Max(c.TurretTypes[row.Type].Barrels, 1);
        int perBarrel = Math.Clamp((int)Math.Round(row.CalibreMm * s.GunMinMenPerMm), 1, s.GunMinMenMax);
        double crew = Thinned(c, k, Casualties.Part(row.Component), perBarrel * barrels);
        double supply = row.Barbette >= 0 ? Thinned(c, k, Casualties.Part(row.Barbette), barrels) : 1;
        return (crew, supply);
    }

    /// <summary>A boiler room's steam by its stokers (N2): the floor and the rest by its men there over its crew (1 for a
    /// room sized for nobody).</summary>
    public static double Stokehold(ShipClass c, ShipCondition k, int room, double floor)
    {
        int crew = 0, men = 0;
        foreach (int cell in c.Links(c.Rooms[room].Cells))
        {
            crew += c.Cells[cell].BattleCrew;
            men += AtWork(c, k, Casualties.Cell(c, cell));
        }
        return crew > 0 ? floor + (1 - floor) * Math.Min((double)men / crew, 1) : 1;
    }

    /// <summary>Her command stations manned (N2): forward, the command party's men on her bridge and its blocks (true if none
    /// were placed there); aft, an aft control standing with men in it.</summary>
    public static (bool Fore, bool Aft) Conn(ShipClass c, ShipCondition k)
    {
        int crew = 0, men = 0;
        bool aft = false;
        for (int i = 0; i < c.Components.Length; i++)
        {
            ref readonly var p = ref c.Components[i];
            if (p.Kind != ComponentKind.Superstructure || p.BattleCrew <= 0 || p.Role is ComponentRole.Director or ComponentRole.Rangefinder)
                continue;
            int here = AtWork(c, k, Casualties.Part(i));
            if (p.Role == ComponentRole.AftControl)
                aft |= here > 0 && k.HealthBy(i, long.MinValue) > 0;
            else
                (crew, men) = (crew + p.BattleCrew, men + here);
        }
        return (crew == 0 || men > 0, aft);
    }

    /// <summary>A group's share, 0 below the fewest it works with (as many as it was sized for, if fewer).</summary>
    static double Thinned(ShipClass c, ShipCondition k, int g, int fewest)
    {
        int need = g < c.Components.Length ? c.Components[g].BattleCrew : c.Cells[g - c.Components.Length].BattleCrew;
        return need <= 0 ? 1 : AtWork(c, k, g) < Math.Min(fewest, need) ? 0 : Share(c, k, g);
    }

    /// <summary>A ship's men by station, added in: her battle crew at each (<paramref name="men"/>) and those out of action
    /// there now (killed, or wounded and not back: <paramref name="gone"/>; none without a condition).</summary>
    public static void Tally(ShipClass c, ShipCondition? k, Span<double> men, Span<double> gone)
    {
        int groups = c.Components.Length + c.Cells.Length;
        for (int g = 0; g < groups; g++)
        {
            int crew = g < c.Components.Length ? c.Components[g].BattleCrew : c.Cells[g - c.Components.Length].BattleCrew;
            if (crew <= 0)
                continue;
            int s = (int)Of(c, g);
            men[s] += crew;
            gone[s] += k is { } her && g < her.Gone.Length ? Math.Min(her.Gone[g], crew) : 0;
        }
    }
}
