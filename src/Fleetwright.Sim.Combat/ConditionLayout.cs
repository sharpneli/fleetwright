using System.Runtime.CompilerServices;
using Fleetwright.Sim.Ships;

namespace Fleetwright.Sim.Combat;

/// <summary>The runs of a ship's condition in the order they lie in her block (<see cref="ConditionLayout"/>): those read
/// together beside each other.</summary>
enum Col
{
    // what she can still do: the gunnery, the sightings and the AI read these, hit or not
    MountWorks, MountLasts, MountSound, ClosedUp, MountCrew, MountSupply, Mount, EyeWorks, EyeCrew, EyeDown, DirectorWorks, DirectorDown,
    DirectorPower, SearchlightWorks, SearchlightDown, TubeWorks, Warheads,
    // her parts
    State, Flags, DownWhy, Fix, Drowned, DownUntil, FixManMin,
    // her water, by cell, then by edge
    WaterM3, BreachM2, BreachY, BreachZ, SeaSd, CellInflow, Drained, CellFire, CellOpened, PumpsIn, Counterflooded, Level, JoinOpenM2, JoinSeamM2,
    JoinClosureM2, JoinFlow, JoinWetMs, JoinMarks, JoinD, JoinWork, JoinWorkAcc, JoinWorkAt,
    // her holes by class
    HoleOpenM2, HoleDoneM2, HoleLeft, HoleZ, HoleOpenN,
    // her fires and what they threaten
    Fire, FireFlow, MainCutMs, Smoked, Stoke, StokeUntilMs, MagazineHeat, MagazineLimit, MagazineThreatS, MagazineOrderMs, MagazineWet,
    MagazineFlood, MagazineSpent, MagazineValve, StoreHeat, StoreLimit, StoreLit,
    // her men
    Gone, Away, In, Covered, Shaken, Frozen, OfficerAt, Over, IsActive, Active, CalmMs, DuressMs, BurnMs, NerveKept, Duress, InsideStamp, NearStamp,
    RiskStamp, RiskK, RiskC, Touched, Parties, PartyLent, PartyLentTo, MoveMs, MoveTo, MoveMen, ReturnMs, ReturnGroup, ReturnMen,
    // her structure, and records
    GirderZ, EdgeLost, FaceLost, FaceTornM2, FaceTornMs, TornList, ThrownMs, ThrownV, ThrownList, LeakRow, LeakAt, Notes,
    Count,
}

/// <summary>How a class's ships' conditions lie in memory (docs/battle/storage.md ST2a): where each run of rows starts in a
/// ship's block and how many it has, each group of runs on a cache line of its own; and the facts about her parts and
/// stations the condition reads that are her class's, the same for every ship of it. Worked out once a class.</summary>
sealed class ConditionLayout
{
    static readonly ConditionalWeakTable<ShipClass, ConditionLayout> Classes = [];

    /// <summary>Of a condition no class has been set for.</summary>
    public static readonly ConditionLayout None = new();

    public static ConditionLayout Of(ShipClass c) => Classes.GetValue(c, static c => new ConditionLayout(c));

    public readonly (int At, int N)[] At = new (int, int)[(int)Col.Count];
    public int Bytes { get; private set; }

    // the class's facts: each part's and each cell's fire space (-1: none); by group of men its station (-1: none), and by
    // station its group, whether it's open, how its men are covered from a burst near it; the open ones by x; the
    // group each mount's men shelter in (-1: none)
    public readonly int[] PartSpace = [], CellSpace = [], StationOf = [], StationGroup = [], OpenByX = [], MountShelter = [];
    public readonly bool[] StationOpen = [];
    public readonly byte[] StationCover = [];

    ConditionLayout()
    {
    }

    ConditionLayout(ShipClass c)
    {
        (PartSpace, CellSpace) = (new int[c.Components.Length], new int[c.Cells.Length]);
        Array.Fill(PartSpace, -1);
        Array.Fill(CellSpace, -1);
        for (int i = 0; i < c.FireSpaces.Length; i++)
        {
            ref readonly var row = ref c.FireSpaces[i];
            if (row.Kind == FireSpaceKind.Part)
                PartSpace[row.Index] = i;
            else if (row.Kind == FireSpaceKind.Cell)
                CellSpace[row.Index] = i;
        }
        MountShelter = new int[c.Mounts.Length];
        for (int m = 0; m < c.Mounts.Length; m++)
            MountShelter[m] = Reliefs.ShelterOf(c, m);
        (StationOf, StationGroup, StationOpen, StationCover, OpenByX) = Steadiness.Stations(c);

        int groups = c.Components.Length + c.Cells.Length, stations = StationGroup.Length;
        // what she can still do: the gunnery, the sightings and the AI read these, hit or not
        NextLine();
        Run<bool>(Col.MountWorks, c.Mounts.Length);
        Run<bool>(Col.MountLasts, c.Mounts.Length);
        Run<bool>(Col.MountSound, c.Mounts.Length);
        Run<bool>(Col.ClosedUp, c.Mounts.Length);
        Run<double>(Col.MountCrew, c.Mounts.Length);
        Run<double>(Col.MountSupply, c.Mounts.Length);
        Run<MountHarm>(Col.Mount, c.Mounts.Length);
        Run<bool>(Col.EyeWorks, c.Eyes.Length);
        Run<double>(Col.EyeCrew, c.Eyes.Length);
        Run<long>(Col.EyeDown, c.Eyes.Length);
        Run<bool>(Col.DirectorWorks, c.Directors.Length);
        Run<long>(Col.DirectorDown, c.Directors.Length);
        Run<long>(Col.DirectorPower, c.Directors.Length);
        Run<bool>(Col.SearchlightWorks, c.Searchlights.Length);
        Run<long>(Col.SearchlightDown, c.Searchlights.Length);
        Run<bool>(Col.TubeWorks, c.Tubes.Length);
        Run<int>(Col.Warheads, c.Launchers.Length);

        // her parts
        NextLine();
        Run<PartState>(Col.State, c.NodeCount);
        Run<PartFlags>(Col.Flags, c.NodeCount);
        Run<DownCause>(Col.DownWhy, c.NodeCount);
        Run<byte>(Col.Fix, c.NodeCount);
        Run<bool>(Col.Drowned, c.NodeCount);
        Run<long>(Col.DownUntil, c.NodeCount);
        Run<double>(Col.FixManMin, c.NodeCount);

        // her water, by cell, then by edge
        NextLine();
        Run<double>(Col.WaterM3, c.Cells.Length);
        Run<double>(Col.BreachM2, c.Cells.Length);
        Run<double>(Col.BreachY, c.Cells.Length);
        Run<double>(Col.BreachZ, c.Cells.Length);
        Run<double>(Col.SeaSd, c.Cells.Length);
        Run<double>(Col.CellInflow, c.Cells.Length);
        Run<bool>(Col.Drained, c.Cells.Length);
        Run<bool>(Col.CellFire, c.Cells.Length);
        Run<bool>(Col.CellOpened, c.Cells.Length);
        Run<byte>(Col.PumpsIn, c.Cells.Length);
        Run<bool>(Col.Counterflooded, c.Cells.Length);
        Run<double>(Col.Level, c.Rooms.Length);
        Run<double>(Col.JoinOpenM2, c.NeighbourCount);
        Run<double>(Col.JoinSeamM2, c.NeighbourCount);
        Run<double>(Col.JoinClosureM2, c.NeighbourCount);
        Run<double>(Col.JoinFlow, c.NeighbourCount);
        Run<long>(Col.JoinWetMs, c.NeighbourCount);
        Run<JoinMark>(Col.JoinMarks, c.NeighbourCount);
        Run<double>(Col.JoinD, c.NeighbourCount);
        Run<double>(Col.JoinWork, c.NeighbourCount);
        Run<double>(Col.JoinWorkAcc, c.NeighbourCount);
        Run<double>(Col.JoinWorkAt, c.NeighbourCount);

        // her holes by class
        NextLine();
        Run<double>(Col.HoleOpenM2, c.Cells.Length * ShipCondition.HoleClasses);
        Run<double>(Col.HoleDoneM2, c.Cells.Length * ShipCondition.HoleClasses);
        Run<double>(Col.HoleLeft, c.Cells.Length * ShipCondition.HoleClasses);
        Run<double>(Col.HoleZ, c.Cells.Length * ShipCondition.HoleClasses);
        Run<int>(Col.HoleOpenN, c.Cells.Length * ShipCondition.HoleClasses);

        // her fires and what they threaten
        NextLine();
        Run<BurnState>(Col.Fire, c.FireSpaces.Length);
        Run<FireWater>(Col.FireFlow, c.FireSpaces.Length);
        Run<long>(Col.MainCutMs, c.Sections.Length);
        Run<bool>(Col.Smoked, c.Rooms.Length);
        Run<double>(Col.Stoke, c.Rooms.Length);
        Run<long>(Col.StokeUntilMs, c.Rooms.Length);
        Run<double>(Col.MagazineHeat, c.Rooms.Length);
        Run<double>(Col.MagazineLimit, c.Rooms.Length);
        Run<double>(Col.MagazineThreatS, c.Rooms.Length);
        Run<long>(Col.MagazineOrderMs, c.Rooms.Length);
        Run<double>(Col.MagazineWet, c.Rooms.Length);
        Run<bool>(Col.MagazineFlood, c.Rooms.Length);
        Run<bool>(Col.MagazineSpent, c.Rooms.Length);
        Run<ValveStage>(Col.MagazineValve, c.Rooms.Length);
        Run<double>(Col.StoreHeat, c.Launchers.Length);
        Run<double>(Col.StoreLimit, c.Launchers.Length);
        Run<bool>(Col.StoreLit, c.Launchers.Length);

        // her men
        NextLine();
        Run<int>(Col.Gone, groups);
        Run<int>(Col.Away, groups);
        Run<int>(Col.In, groups);
        Run<int>(Col.Covered, c.Mounts.Length);
        Run<int>(Col.Shaken, stations);
        Run<int>(Col.Frozen, stations);
        Run<long>(Col.OfficerAt, stations);
        Run<bool>(Col.Over, stations);
        Run<bool>(Col.IsActive, stations);
        Run<int>(Col.Active, stations);
        Run<long>(Col.CalmMs, stations);
        Run<long>(Col.DuressMs, stations);
        Run<long>(Col.BurnMs, stations);
        Run<double>(Col.NerveKept, stations);
        Run<double>(Col.Duress, stations * Steadiness.Channels);
        Run<int>(Col.InsideStamp, stations);
        Run<int>(Col.NearStamp, stations);
        Run<int>(Col.RiskStamp, groups);
        Run<double>(Col.RiskK, groups);
        Run<double>(Col.RiskC, groups);
        Run<int>(Col.Touched, groups);
        Run<RepairParty>(Col.Parties, ShipCondition.MaxParties);
        Run<int>(Col.PartyLent, ShipCondition.MaxParties);
        Run<int>(Col.PartyLentTo, ShipCondition.MaxParties);
        Run<long>(Col.MoveMs, ShipCondition.MoveSlots);
        Run<int>(Col.MoveTo, ShipCondition.MoveSlots);
        Run<int>(Col.MoveMen, ShipCondition.MoveSlots);
        Run<long>(Col.ReturnMs, ShipCondition.ReturnSlots);
        Run<int>(Col.ReturnGroup, ShipCondition.ReturnSlots);
        Run<int>(Col.ReturnMen, ShipCondition.ReturnSlots);

        // her structure, and records
        NextLine();
        Run<double>(Col.GirderZ, c.Sections.Length);
        Run<double>(Col.EdgeLost, c.NeighbourCount);
        Run<double>(Col.FaceLost, 4 * c.Cells.Length);
        Run<double>(Col.FaceTornM2, 4 * c.Cells.Length);
        Run<long>(Col.FaceTornMs, 4 * c.Cells.Length);
        Run<int>(Col.TornList, 4 * c.Cells.Length);
        Run<long>(Col.ThrownMs, c.Components.Length);
        Run<float>(Col.ThrownV, c.Components.Length);
        Run<int>(Col.ThrownList, c.Components.Length);
        Run<int>(Col.LeakRow, ShipCondition.LeakMarks);
        Run<P3>(Col.LeakAt, ShipCondition.LeakMarks);
        Run<DcNote>(Col.Notes, ShipCondition.NoteSlots);
        NextLine();
    }

    /// <summary>A group of runs begins: on a cache line of its own.</summary>
    void NextLine() => Bytes = Bytes + 63 & ~63;

    void Run<T>(Col c, int n) where T : unmanaged
    {
        Bytes = Bytes + 7 & ~7;
        At[(int)c] = (Bytes, n);
        Bytes += n * Unsafe.SizeOf<T>();
    }
}
