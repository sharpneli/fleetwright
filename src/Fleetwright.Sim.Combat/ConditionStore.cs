using Fleetwright.Sim.Core;
using Fleetwright.Sim.Ships;

namespace Fleetwright.Sim.Combat;

/// <summary>A ship's condition's plain fields (docs/battle/storage.md ST2b), what each is said where it's asked for
/// (<see cref="ShipCondition"/>), and where her block is and how it's laid out.</summary>
struct ConditionRow
{
    public ShipClass Class = null!;
    public ConditionLayout Layout = ConditionLayout.None;
    public (int At, int N)[] Runs = ConditionLayout.None.At;   // the layout's, a step nearer
    public byte[] Page = [];
    public int At;
    public HullFaces Faces = null!;
    public GasNetwork? Gas;
    public double LevelsFuel, FireShowMW, PowerCapLasts, SafeSpeedKn, EaseKn, CounterfloodT, BreakX, WhipSq, CutBowX, CutSternX, CrewLost, Killed,
        Wounded, Experience, WaterT, GmM, PowerCap, SupplyKw, PumpShare, JamRudderRad, HeldCap, FireWaterM3;
    public long SeaKey, LastHitMs, NextPlanMs, LastingMs, BlackoutUntil, GyroUntil, SteerSinceMs, SafeSinceMs, CounterHandMs, TearMs, BreakMs,
        GasNextMs, GasGen, WhipMs, CutBowMs, CutSternMs, NextClearMs, ClearAtMs, NerveDueMs, RiskMs, ColoursMs, AbandonMs, OffMs, ScuttleMs, LossMs,
        GoneMs, ConnShiftMs, StepMs, NextStepMs, FloodStepMs, FloodDueMs, FloodEveryMs;
    public Attitude Attitude;
    public Readiness Readiness;
    public DamageControlDoctrine DamageControl;
    public FlashDiscipline Flash;
    public SteerCause SteerCause;
    public byte CounterOut;
    public ShipStatus Status;
    public GivenUp GivenUp;
    public LossKind Loss;
    public Shedding Shed;
    public Steering Steering;
    public int OwnDamageControl, PartyCount, PumpsRigged, NoteCount, CounterTank, TornN, ThrownN, ClearGen, Leaks, ActiveN, StirredId, SpareOfficers,
        Moves, Returns, RiskId, TouchedN, ConnAt, Hits, LastShooter, LastBattery, Version, StepGen;
    public bool PartiesMade, TurnedTo, HoldsSpeed, DoorsDrawn, GirderStale, PlantOut, NoSteam, Dark, Conned, Damaged;

    /// <summary>A slot no ship has had.</summary>
    public ConditionRow()
    {
        SeaKey = -1;
        LevelsFuel = double.NaN;
        OwnDamageControl = -1;
        PowerCapLasts = 1;
        SafeSpeedKn = double.PositiveInfinity;
        EaseKn = double.PositiveInfinity;
        CounterTank = -1;
        BreakX = double.NaN;
        GasNextMs = -1;
        CutBowX = double.PositiveInfinity;
        CutSternX = double.NegativeInfinity;
        NextClearMs = -1;
        ClearAtMs = -1;
        Experience = Core.Experience.Trained;
        PowerCap = 1;
        SupplyKw = double.NaN;
        PumpShare = 1;
        Conned = true;
        NextStepMs = -1;
        HeldCap = 1;
        FloodEveryMs = 1000;
    }
}

/// <summary>Every ship's condition (docs/battle/storage.md): a row a slot, and a block each in the pages.</summary>
sealed class ConditionStore
{
    internal ConditionRow[] Rows = [];
    internal readonly BlockTable Blocks = new();

    public ConditionStore(int slots = 0) => Grow(slots);

    public ShipCondition this[int slot] => new(this, slot);

    public void Grow(int slots)
    {
        int had = Rows.Length;
        if (slots <= had)
            return;
        Array.Resize(ref Rows, slots);
        for (int i = had; i < slots; i++)
            Rows[i] = new ConditionRow();
    }
}
