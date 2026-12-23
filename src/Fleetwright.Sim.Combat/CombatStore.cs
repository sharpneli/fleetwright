using Fleetwright.Sim.Core;
using Fleetwright.Sim.Ships;

namespace Fleetwright.Sim.Combat;

/// <summary>A mount's state (docs/battle/fighting.md 4.2b): its train and elevation as analytic anchors (at the
/// anchor's time it was at From, moving toward To at the mount's rate, so its bearing at any instant is closed form and
/// nothing steps it), when its guns are next loaded, and the rounds it has left (all kinds; by kind in
/// <see cref="CombatStore.LoadRounds"/>). Bearings are degrees clockwise from
/// ahead, unwrapped inside the mount's traverse (an interval that never wraps: shipgen's <c>traverse_deg</c>). Stiff
/// (docs/battle/shells-armour-damage.md E4): the share of its training rate a hit that held took (0 none). Its ready-use
/// rounds (fire-control.md F6d), as they stood at <see cref="ReadyMs"/>: the hoists fill them back at their rate. What
/// its guns hold (docs/battle/shell-choice.md A1): <see cref="InGuns"/>. When its guns last fired (0: never): her
/// enemy's lookouts read which of her turrets are still fighting from it (docs/battle/balance.md BL5e).</summary>
public struct MountState
{
    public long TrainMs, ElevMs, LoadedMs, ReadyMs, FiredMs;
    public double TrainFrom, TrainTo, ElevFrom, ElevTo;
    public int Rounds;
    /// <summary>The load its guns were loaded with, its index in the battery's loads + 1; 0 when none was chosen (no
    /// load ordered when they loaded), so it fires the magazine order's next (<see cref="CombatStore.FiresNext"/>).</summary>
    public int InGuns;
    public double Stiff, Ready;
    /// <summary>Whether it's an illuminating mount (docs/battle/night.md Q5): out of its battery's salvos, firing star shell.</summary>
    public bool Illuminating;
}

/// <summary>A torpedo launcher's state (docs/battle/fighting.md 4.6): the torpedoes in its tubes, the spares it carries
/// beside them, when its tubes are loaded again from them (they load all at once), and when it last fired (0: never).</summary>
public struct LauncherState
{
    public int Loaded, Spare;
    public long LoadedMs, FiredMs;
}

/// <summary>What a battery's spots learnt of its own ballistics on its last target fired on for effect (docs/battle/
/// balance.md BL1ad): the correction its next engagement opens with, in range a share of the range and in line an angle
/// (rad), and the doubt of the residual bias left, the same; none until an engagement has ended firing for effect.</summary>
public readonly record struct CarriedCorrection(bool Known, double RangeShare, double LineRad, double RangeDoubtShare, double LineDoubtRad);

/// <summary>A battery's own record of ranging (docs/battle/balance.md BL1ae), for its captain's cost of a shift: when
/// its engagement began (ms; -1 none), and over the engagements it has brought to fire for effect (how many), the mean
/// time its track took to settle enough to open fire, s, and the mean time it ranged after, in its ranging cycles (a
/// salvo's flight, the spot's delay and the wait's margin, or its reload if longer: a ladder's salvos go in one).</summary>
public readonly record struct RangingRecord(long StartMs, int Ranged, double OpenS, double Cycles);

/// <summary>A battery of a ship's as its ship keeps it: what it's engaged on (an entity, 0 none), the load ordered (its
/// kind + 1, 0 the magazine order), and the gunnery's word on it for the captains: whether its fire control made its target
/// out at its last second (docs/battle/night.md Q4, a searchlight on a target the guns can't see) and whether it fires for
/// effect at the second (docs/battle/balance.md BL1q, holding course for the guns), neither world state (the gunnery's own
/// copy is); its record of ranging (BL1ae) and what its spots learnt of its own ballistics, carried to its next target
/// (BL1ad).</summary>
struct BatteryState
{
    public int Target;
    public byte Ordered;
    public bool Sees, Effect;
    public RangingRecord Ranging;
    public CarriedCorrection Carried;
}

/// <summary>Each ship's combat rows beside its <see cref="ShipStore"/> (docs/battle/fighting.md "Where it lives"): tables of
/// mounts, batteries, launchers and rounds over every ship (docs/battle/storage.md), a ship's rows together, taken at her
/// spawn by her class, and where they start in her own row. Reached through <see cref="ShipState"/>'s accessors and the
/// gunnery system; and its condition (the damage system's, 4.3a).</summary>
public sealed class CombatStore
{
    readonly RunTable<MountState> mounts = new(256);
    readonly RunTable<BatteryState> batteries = new(64);
    readonly RunTable<LauncherState> launchers = new(64);
    readonly RunTable<int> rounds = new(512);      // by a mount's load, the loadout's order
    readonly RunTable<double> seaPoints = new(1024);   // four runs a ship (SeaView)

    /// <summary>A ship's own row: where hers start in each table and how many (the class's; the rounds her loadout's), and
    /// what's hers whole.</summary>
    struct Row
    {
        public int Mounts, MountN, Batteries, BatteryN, Launchers, LauncherN, Rounds, RoundN, SeaPoints, SeaPointN;
        public bool Moved;
        public Loadout? Loadout;
        public long FiredMs;     // when any of her guns last fired (docs/battle/crew.md N5b: what an observer may see)
        public double FlashCd;   // her latest salvo's flash, the mounts fired at that ms together (docs/battle/night.md Q2), cd
        public long FlashMs;     // and when
        public SeaMotion Sea;
    }

    Row[] rows = [];
    int[] engaged = [];   // how many of her batteries are: a column of its own, swept over the ships
    readonly ConditionStore conditions = new();
    // a class's mount types' flash, cd a gun (MuzzleFlash.EffectiveCd over its guns): filled at a class's first salvo
    readonly Dictionary<ShipClass, double[]> flashOf = new(ReferenceEqualityComparer.Instance);

    /// <summary>Whether any mount has ever moved or fired (so a world that never fought hashes as before).</summary>
    public bool Touched { get; private set; }

    internal void Spawn(int slot, ShipClass cls, long ms)
    {
        if (slot >= rows.Length)
        {
            int n = Math.Max(slot + 1, Math.Max(16, rows.Length * 2));
            Array.Resize(ref rows, n);
            conditions.Grow(n);
            Array.Resize(ref engaged, n);
        }
        // the last ship's rows in this slot go back, hers are taken: the same ones, for one of the same class
        ref var r = ref rows[slot];
        mounts.Give(r.Mounts, r.MountN);
        batteries.Give(r.Batteries, r.BatteryN);
        launchers.Give(r.Launchers, r.LauncherN);
        rounds.Give(r.Rounds, r.RoundN);
        seaPoints.Give(r.SeaPoints, 4 * r.SeaPointN);
        r = new Row { MountN = cls.Mounts.Length, BatteryN = cls.Batteries.Length, LauncherN = cls.Launchers.Length, SeaPointN = SeaAboard.Points(cls) };
        r.Mounts = mounts.Take(r.MountN);
        r.Batteries = batteries.Take(r.BatteryN);
        r.Launchers = launchers.Take(r.LauncherN);
        r.SeaPoints = seaPoints.Take(4 * r.SeaPointN);
        FlashTable(cls);   // her class's flashes worked out at her coming, never at a salvo (nothing in a step allocates)
        var m = Mounts(slot);
        for (int i = 0; i < m.Length; i++)
        {
            ref readonly var row = ref cls.Mounts[i];
            double rest = Into(row, row.RestDeg, row.RestDeg);
            m[i] = new MountState
            {
                TrainMs = ms, TrainFrom = rest, TrainTo = rest, ElevMs = ms, LoadedMs = ms, ReadyMs = ms, Ready = row.ReadyRounds,
                Rounds = row.Rounds > 0 ? row.Rounds : int.MaxValue,
            };
        }
        Fill(slot, cls.Loadout);
        var l = Launchers(slot);
        for (int i = 0; i < l.Length; i++)
        {
            ref readonly var row = ref cls.Launchers[i];
            int loaded = Math.Min(row.Tubes, row.Torpedoes);
            l[i] = new LauncherState { Loaded = loaded, Spare = row.Torpedoes - loaded, LoadedMs = ms };
        }
        foreach (ref var b in Batteries(slot))
            b.Ranging = new RangingRecord(-1, 0, 0, 0);
        conditions[slot].Reset(cls);
        r.Sea = new SeaMotion { Class = cls, Key = -1, Gm = 1 };
        var sea = Sea(slot);
        SeaAboard.Place(cls, sea.X, sea.Y);
        engaged[slot] = 0;
    }

    Span<BatteryState> Batteries(int slot) => batteries.Run(rows[slot].Batteries, rows[slot].BatteryN);

    Span<LauncherState> Launchers(int slot) => launchers.Run(rows[slot].Launchers, rows[slot].LauncherN);

    ref BatteryState Battery(int slot, int battery) => ref Batteries(slot)[battery];

    /// <summary>Whether a slot has a battery of this number (a class without it, or a slot no ship has had, hasn't).</summary>
    bool Has(int slot, int battery) => slot < rows.Length && battery < rows[slot].BatteryN;

    /// <summary>When any of a ship's guns last fired (world ms, 0: never): the sightings read it for a salvo of hers seen
    /// (docs/battle/crew.md N5b).</summary>
    public long LastFired(int slot) => slot < rows.Length ? rows[slot].FiredMs : 0;

    /// <summary>Her latest salvo's flash (docs/battle/night.md Q2): every mount that fired at that moment, as a steady
    /// light to the eye (cd, <see cref="MuzzleFlash.EffectiveCd"/> by the guns fired), and when (world ms; 0, 0: none).</summary>
    public (double Cd, long Ms) LastFlash(int slot) => slot < rows.Length ? (rows[slot].FlashCd, rows[slot].FlashMs) : (0, 0);

    /// <summary>A mount type's flash a gun, cd (a mount without a charge has none).</summary>
    double FlashPerGun(ShipClass cls, int mount) => FlashTable(cls)[cls.Mounts[mount].Type];

    /// <summary>A class's mount types' flash a gun, cd, cached by class: worked out when a ship of it is set up.</summary>
    double[] FlashTable(ShipClass cls)
    {
        if (!flashOf.TryGetValue(cls, out var cd))
        {
            cd = new double[cls.TurretTypes.Length];
            for (int t = 0; t < cd.Length; t++)
            {
                int m = 0;
                while (m < cls.Mounts.Length && cls.Mounts[m].Type != t)
                    m++;
                if (m == cls.Mounts.Length)
                    continue;
                var f = MuzzleFlash.Of(cls, m);
                double each = f.EffectiveCd / Math.Max(f.Guns, 1);
                cd[t] = double.IsFinite(each) && each > 0 ? each : 0;
            }
            flashOf[cls] = cd;
        }
        return cd;
    }

    internal void Drop(int slot) => engaged[slot] = 0;

    /// <summary>A ship's loadout (docs/battle/shells-armour-damage.md S5): her class's own unless she was given another.
    /// What her guns fire, her rounds by load and the matchup's judgement of her read it.</summary>
    public Loadout Loadout(int slot) => rows[slot].Loadout!;

    /// <summary>A ship takes another loadout of her class, her magazines filled with it: only while she has fired nothing
    /// of the one she has (in port; until the campaign's ports, at spawn). False, and nothing changed, otherwise.</summary>
    public bool Load(int slot, Loadout l)
    {
        var now = rows[slot].Loadout!;
        if (!ReferenceEquals(l.Class, now.Class) || !now.LoadRounds.SequenceEqual(Rounds(slot)))
            return false;
        Fill(slot, l);
        return true;
    }

    void Fill(int slot, Loadout l)
    {
        ref var r = ref rows[slot];
        r.Loadout = l;
        if (r.RoundN != l.LoadRounds.Length)
        {
            rounds.Give(r.Rounds, r.RoundN);
            (r.Rounds, r.RoundN) = (rounds.Take(l.LoadRounds.Length), l.LoadRounds.Length);
        }
        l.LoadRounds.CopyTo(Rounds(slot));
    }

    Span<int> Rounds(int slot) => rounds.Run(rows[slot].Rounds, rows[slot].RoundN);

    /// <summary>The ship (entity) a ship's battery is engaged on, 0 for none.</summary>
    public int Target(int slot, int battery) => Has(slot, battery) ? Battery(slot, battery).Target : 0;

    /// <summary>A ship's condition (docs/battle/fighting.md 4.3a): its parts, cells and what it can still do.</summary>
    public ShipCondition Condition(int slot) => conditions[slot];

    /// <summary>The sea's motion against a ship's points (docs/battle/error-sources.md ES4), as the gunnery last worked it
    /// out.</summary>
    public SeaView Sea(int slot)
    {
        ref var r = ref rows[slot];
        return new SeaView(ref r.Sea, seaPoints.Run(r.SeaPoints, 4 * r.SeaPointN));
    }

    /// <summary>A ship's mounts (the class's order).</summary>
    public Span<MountState> Mounts(int slot) => mounts.Run(rows[slot].Mounts, rows[slot].MountN);

    public ref MountState Mount(int slot, int mount) => ref Mounts(slot)[mount];

    /// <summary>A ship's torpedo launcher (the class's Launchers) as it is at a time: its tubes loaded again from its
    /// spares once their time has come (read only: the store keeps it as it was last fired).</summary>
    public LauncherState Launcher(int slot, int launcher, in LauncherRow row, long ms)
    {
        var l = Launchers(slot)[launcher];
        if (l.Spare > 0 && l.Loaded < row.Tubes && ms >= l.LoadedMs)
        {
            int n = Math.Min(row.Tubes - l.Loaded, l.Spare);
            (l.Loaded, l.Spare) = (l.Loaded + n, l.Spare - n);
        }
        return l;
    }

    /// <summary>A launcher fired n torpedoes now: its tubes load again from its spares after its reload.</summary>
    public void Launched(int slot, int launcher, in LauncherRow row, int n, long ms)
    {
        ref var l = ref Launchers(slot)[launcher];
        l = Launcher(slot, launcher, row, ms);
        (l.Loaded, l.FiredMs) = (Math.Max(l.Loaded - n, 0), ms);
        if (l.Spare > 0)
            l.LoadedMs = ms + (long)Math.Round(row.ReloadS * 1000);
        var w = conditions[slot].Warheads;
        w[launcher] = Math.Min(w[launcher], l.Loaded + l.Spare);   // the warheads aboard go with them (docs/battle/explosions.md EX6c)
        Touched = true;
        rows[slot].Moved = true;
    }

    /// <summary>A launcher's warheads went off or burned aboard (docs/battle/explosions.md EX6c): nothing left to fire.</summary>
    public void Spent(int slot, int launcher)
    {
        ref var l = ref Launchers(slot)[launcher];
        (l.Loaded, l.Spare) = (0, 0);
        conditions[slot].Warheads[launcher] = 0;
        Touched = true;
    }

    /// <summary>How many of a ship's batteries are engaged (the rails' rule reads it: an engaged ship stays off rails).</summary>
    public int Engaged(int slot) => slot < engaged.Length ? engaged[slot] : 0;

    /// <summary>Moves on with every battery's change of target (a ship made or dropped: <see cref="ShipStore.RosterVersion"/>).</summary>
    public int TargetsVersion { get; private set; }

    /// <summary>A ship's battery engaged on a ship (an entity), or freed (0).</summary>
    public void Engage(int slot, int battery, int target)
    {
        ref var b = ref Battery(slot, battery);
        if (b.Target != target)
            TargetsVersion++;
        engaged[slot] = Math.Max(engaged[slot] + (target != 0 ? 1 : 0) - (b.Target != 0 ? 1 : 0), 0);
        (b.Target, b.Sees, b.Effect) = (target, false, false);
    }

    /// <summary>Whether an engaged battery's fire control made its target out at its last second (docs/battle/night.md Q4).</summary>
    public bool Sees(int slot, int battery) => Has(slot, battery) && Battery(slot, battery).Sees;

    /// <summary>The gunnery's word on whether a battery's fire control makes its target out (each its own element: its
    /// batteries' seconds may run on different workers).</summary>
    public void SetSees(int slot, int battery, bool value) => Battery(slot, battery).Sees = value;

    /// <summary>Whether a battery fires for effect at the second, paced or not (docs/battle/balance.md BL1q: its captain
    /// holds his course for it; a battery holding fire doesn't).</summary>
    public bool FiresForEffect(int slot, int battery) => Has(slot, battery) && Battery(slot, battery).Effect;

    /// <summary>The gunnery's word on whether a battery fires for effect (each its own element, as <see cref="SetSees"/>).</summary>
    public void SetFiresForEffect(int slot, int battery, bool value) => Battery(slot, battery).Effect = value;

    /// <summary>What a battery carries to its next target of its own ballistics (docs/battle/balance.md BL1ad).</summary>
    public CarriedCorrection Carried(int slot, int battery) => Has(slot, battery) ? Battery(slot, battery).Carried : default;

    /// <summary>The gunnery's word on what a battery's spots learnt of its ballistics, as an engagement of it ends.</summary>
    public void Carry(int slot, int battery, CarriedCorrection value) => Battery(slot, battery).Carried = value;

    /// <summary>A battery's record of ranging (docs/battle/balance.md BL1ae).</summary>
    public RangingRecord Ranging(int slot, int battery) => Has(slot, battery) ? Battery(slot, battery).Ranging : new(-1, 0, 0, 0);

    /// <summary>The gunnery's word that a battery's engagement began.</summary>
    public void Began(int slot, int battery, long ms)
    {
        ref var r = ref Battery(slot, battery).Ranging;
        r = r with { StartMs = ms };
    }

    /// <summary>The gunnery's word that a battery came to fire for effect: its track settled in this long, s, and it ranged
    /// so many cycles after, each into its means.</summary>
    public void Ranged(int slot, int battery, double openS, double cycles)
    {
        ref var r = ref Battery(slot, battery).Ranging;
        int n = r.Ranged + 1;
        r = r with { Ranged = n, OpenS = r.OpenS + (openS - r.OpenS) / n, Cycles = r.Cycles + (cycles - r.Cycles) / n };
    }

    /// <summary>Whether a mount fires star shell for its ship's illuminating task (docs/battle/night.md Q5), out of its
    /// battery's salvos.</summary>
    public bool Illuminating(int slot, int mount) => slot < rows.Length && mount < rows[slot].MountN && Mounts(slot)[mount].Illuminating;

    /// <summary>A mount given the illuminating task, or back to its battery (the star shell system's).</summary>
    public void SetIlluminating(int slot, int mount, bool value)
    {
        Mounts(slot)[mount].Illuminating = value;
        Touched = true;
    }

    /// <summary>Whether a ship's mounts have left their rest (the snapshot sends their bearings only then).</summary>
    public bool Moved(int slot) => slot < rows.Length && rows[slot].Moved;

    // ------------------------------------------------------------------ the analytic mount

    /// <summary>A mount's bearing at a time, degrees from ahead (unwrapped in its traverse).</summary>
    public static double BearingAt(in MountState s, in MountRow m, long ms) => Toward(s.TrainFrom, s.TrainTo, TrainRate(s, m), s.TrainMs, ms);

    /// <summary>A mount's training rate now, degrees a second: its own, less what stiffness took (E4).</summary>
    public static double TrainRate(in MountState s, in MountRow m) => m.TrainDegS * (1 - s.Stiff);

    public static double ElevationAt(in MountState s, in MountRow m, long ms) => Toward(s.ElevFrom, s.ElevTo, m.ElevateDegS, s.ElevMs, ms);

    static double Toward(double from, double to, double rate, long since, long ms)
    {
        double d = to - from, run = rate * Math.Max(ms - since, 0) / 1000;
        if (d == 0)
            return to;   // nowhere to go (a mount with no rate, a torpedo mount's, too)
        return Math.Abs(d) <= run ? to : from + Math.Sign(d) * run;
    }

    /// <summary>When a mount gets to its ordered train and elevation, ms.</summary>
    public static long LaidBy(in MountState s, in MountRow m) =>
        Math.Max(s.TrainMs + (long)Math.Ceiling(Math.Abs(s.TrainTo - s.TrainFrom) / TrainRate(s, m) * 1000),
            s.ElevMs + (long)Math.Ceiling(Math.Abs(s.ElevTo - s.ElevFrom) / m.ElevateDegS * 1000));

    /// <summary>Orders a ship's mount to a bearing (degrees from ahead) and an elevation now: re-anchored where it is,
    /// moving on toward the bearing as its traverse lets it (the nearer end if the bearing is outside it) and the
    /// elevation within its own; whether the bearing is inside the traverse.</summary>
    public bool Order(int slot, int mount, in MountRow m, long ms, double bearingDeg, double elevationDeg)
    {
        ref var s = ref Mounts(slot)[mount];
        double b = BearingAt(s, m, ms), e = ElevationAt(s, m, ms);
        double to = Into(m, bearingDeg, b);
        (s.TrainMs, s.TrainFrom, s.TrainTo) = (ms, b, to);
        (s.ElevMs, s.ElevFrom, s.ElevTo) = (ms, e, Math.Clamp(elevationDeg, -5, m.MaxElevationDeg));
        rows[slot].Moved = Touched = true;
        return Within(m, to, bearingDeg);
    }

    /// <summary>A mount laid on a bearing (degrees from ahead) and an elevation at once, inside its traverse (the dev's
    /// salvo: the guns fired where they're told, not where they pointed), its train and elevation held there.</summary>
    public void LayNow(int slot, int mount, in MountRow m, long ms, double bearingDeg, double elevationDeg)
    {
        ref var s = ref Mounts(slot)[mount];
        double to = Into(m, bearingDeg, BearingAt(s, m, ms)), e = Math.Clamp(elevationDeg, -5, m.MaxElevationDeg);
        (s.TrainMs, s.TrainFrom, s.TrainTo) = (ms, to, to);
        (s.ElevMs, s.ElevFrom, s.ElevTo) = (ms, e, e);
        rows[slot].Moved = Touched = true;
    }

    /// <summary>Orders a torpedo mount to a bearing now (it trains, it doesn't elevate): when it gets there, ms (the
    /// nearer end of its traverse if the bearing is outside it), and whether it's inside it.</summary>
    public bool Train(int slot, int mount, in MountRow m, long ms, double bearingDeg, out long laidMs)
    {
        ref var s = ref Mounts(slot)[mount];
        double b = BearingAt(s, m, ms);
        double to = Into(m, bearingDeg, b);
        (s.TrainMs, s.TrainFrom, s.TrainTo) = (ms, b, to);
        laidMs = ms + (m.TrainDegS > 0 ? (long)Math.Ceiling(Math.Abs(to - b) / TrainRate(s, m) * 1000) : 0);
        rows[slot].Moved = Touched = true;
        return Within(m, to, bearingDeg);
    }

    /// <summary>A mount's stiffness set now (E4: the share of its training rate lost), re-anchored where it is so its
    /// bearing so far keeps the rate it had.</summary>
    public void SetStiff(int slot, int mount, in MountRow m, long ms, double stiff)
    {
        ref var s = ref Mounts(slot)[mount];
        if (s.Stiff == stiff)
            return;
        double b = BearingAt(s, m, ms);
        (s.TrainMs, s.TrainFrom, s.Stiff) = (ms, b, stiff);
    }

    /// <summary>A mount stopped where it is now (out of action, jammed: it trains no more), its train and elevation held
    /// there.</summary>
    public void Stop(int slot, int mount, in MountRow m, long ms)
    {
        ref var s = ref Mounts(slot)[mount];
        double b = BearingAt(s, m, ms), e = ElevationAt(s, m, ms);
        if (b == s.TrainTo && e == s.ElevTo || !double.IsFinite(b) || !double.IsFinite(e))
            return;
        (s.TrainMs, s.TrainFrom, s.TrainTo) = (ms, b, b);
        (s.ElevMs, s.ElevFrom, s.ElevTo) = (ms, e, e);
    }

    /// <summary>A mount fired its guns of a load (its index in the battery's loads, <see cref="NextLoad"/>): it loads
    /// again, and its rounds go down. The next rounds come from its ready-use rounds while it has them, at the reload (the
    /// drill's times the crew's battle factor, <paramref name="loadFactor"/>); after, as the hoists bring them, one a gun
    /// every <see cref="MountRow.SupplyS"/> (fire-control.md F6d), the ready-use rounds filling back at that rate. A
    /// discipline's stack, <paramref name="stackShare"/> of her rounds, is that many more of them.</summary>
    public void Fired(int slot, ShipClass cls, int mount, int load, int guns, long ms, double loadFactor = 1, double supplyFactor = 1, double stackShare = 0)
    {
        ref var s = ref Mounts(slot)[mount];
        ref readonly var row = ref cls.Mounts[mount];
        ref var r = ref rows[slot];
        r.FiredMs = Math.Max(r.FiredMs, ms);
        s.FiredMs = Math.Max(s.FiredMs, ms);
        double flash = FlashPerGun(cls, mount) * guns;
        if (ms > r.FlashMs)
            (r.FlashCd, r.FlashMs) = (flash, ms);
        else if (ms == r.FlashMs)
            r.FlashCd += flash;
        double reload = row.ReloadS * loadFactor;
        if (row.ReadyRounds > 0 && row.SupplyS > 0)
        {
            // rounds a second; the side's flash discipline hurries or slows the hoists (docs/battle/magazines.md V5)
            double hoist = cls.TurretTypes[row.Type].Barrels / (row.SupplyS * supplyFactor);
            double ready = Math.Min(row.ReadyRounds + stackShare * Math.Max(row.Rounds, 0), s.Ready + hoist * Math.Max(ms - s.ReadyMs, 0) / 1000.0), wait = 0;
            if (ready >= guns)
                ready -= guns;
            else
                (wait, ready) = ((guns - ready) / hoist, 0);
            (s.Ready, s.ReadyMs) = (ready, ms + (long)(wait * 1000));
            reload = Math.Max(reload, wait);
        }
        s.LoadedMs = ms + (long)Math.Round(reload * 1000);
        Spend(slot, mount, load, guns);
        // and loads again: with the load ordered while it has rounds of it, else by the magazine order when it fires
        s.InGuns = Battery(slot, row.Battery).Ordered is > 0 and var k ? LoadOf(slot, mount, (ShellKind)(k - 1)) + 1 : 0;
    }

    /// <summary>The kind a battery's guns load with (docs/battle/shell-choice.md A2), null for the magazine order.</summary>
    public ShellKind? Ordered(int slot, int battery) => Has(slot, battery) && Battery(slot, battery).Ordered is > 0 and var k ? (ShellKind)(k - 1) : null;

    /// <summary>A battery loads with a kind (null: by the magazine order) from now on. What its guns hold is fired first
    /// (decision 1: a change costs the round in the gun): a mount loaded by the magazine order keeps the round it would
    /// fire next.</summary>
    public void Order(int slot, int battery, ShellKind? kind)
    {
        byte k = kind is { } x ? (byte)(x + 1) : (byte)0;
        if (battery < 0 || !Has(slot, battery) || Battery(slot, battery).Ordered == k)
            return;
        var cls = rows[slot].Loadout!.Class;
        var m = Mounts(slot);
        foreach (int i in cls.Links(cls.Batteries[battery].Mounts))
            if (m[i].InGuns == 0)
                m[i].InGuns = NextLoad(slot, i) + 1;
        Battery(slot, battery).Ordered = k;
        Touched = true;
    }

    /// <summary>The load a mount fires now: what its guns hold while it has rounds of it (a round spent outside its
    /// loading, the dev's salvo, may leave none), else the magazine order's next (<see cref="NextLoad"/>); -1 with none
    /// left.</summary>
    public int FiresNext(int slot, int mount)
    {
        int k = Mounts(slot)[mount].InGuns - 1;
        return k >= 0 && LoadRounds(slot, mount, k) > 0 ? k : NextLoad(slot, mount);
    }

    /// <summary>Rounds of a mount's load go (the dev's salvo spends them without a reload).</summary>
    public void Spend(int slot, int mount, int load, int guns)
    {
        ref var s = ref Mounts(slot)[mount];
        ref int left = ref Rounds(slot)[rows[slot].Loadout!.MountLoadStart(mount) + load];
        int spent = left == int.MaxValue ? guns : Math.Min(left, guns);
        if (left != int.MaxValue)
            left -= spent;
        s.Rounds = s.Rounds == int.MaxValue ? s.Rounds : Math.Max(s.Rounds - spent, 0);
        Touched = true;
    }

    /// <summary>A mount's rounds left of its battery's load k (of the ship's loadout).</summary>
    public int LoadRounds(int slot, int mount, int k) => Rounds(slot)[rows[slot].Loadout!.MountLoadStart(mount) + k];

    /// <summary>The load a mount fires next: the first of its battery's loads (in the magazine order) it has rounds of, or
    /// -1 when it has none left. Never star shell (docs/battle/night.md Q5: an illuminating mount fires it by its own
    /// order, <see cref="LoadOf"/>).</summary>
    public int NextLoad(int slot, int mount)
    {
        var lo = rows[slot].Loadout!;
        ref readonly var m = ref lo.Class.Mounts[mount];
        int s0 = lo.MountLoadStart(mount), n = lo.MountLoadStart(mount + 1) - s0;
        var loads = m.Battery >= 0 ? lo.Loads(m.Battery) : default;
        var r = Rounds(slot);
        for (int k = 0; k < n; k++)
            if (r[s0 + k] > 0 && (k >= loads.Length || lo.ShellTypes[loads[k].ShellType].Kind != ShellKind.Star))
                return k;
        return -1;
    }

    /// <summary>The load of a kind a mount has rounds of (the first such in the order), or -1.</summary>
    public int LoadOf(int slot, int mount, ShellKind kind)
    {
        var lo = rows[slot].Loadout!;
        ref readonly var m = ref lo.Class.Mounts[mount];
        if (m.Battery < 0)
            return -1;
        var loads = lo.Loads(m.Battery);
        int s0 = lo.MountLoadStart(mount);
        var r = Rounds(slot);
        for (int k = 0; k < loads.Length; k++)
            if (lo.ShellTypes[loads[k].ShellType].Kind == kind && r[s0 + k] > 0)
                return k;
        return -1;
    }

    /// <summary>A bearing in a mount's traverse: the turn of it inside the interval (nearest the current bearing for a
    /// mount that turns all the way round), or the interval's nearer end.</summary>
    static double Into(in MountRow m, double bearingDeg, double current)
    {
        if (double.IsNaN(m.TraverseFromDeg))
            return current + Wrap(bearingDeg - current);
        double lo = m.TraverseFromDeg, hi = m.TraverseToDeg;
        double b = lo + Mod(bearingDeg - lo);
        if (b <= hi)
            return b;
        // outside: the nearer end, by the angle round to each
        return Mod(bearingDeg - hi) <= Mod(lo - bearingDeg) ? hi : lo;
    }

    static bool Within(in MountRow m, double into, double bearingDeg) => Math.Abs(Wrap(into - bearingDeg)) < 1e-9;

    /// <summary>Whether a relative bearing is in one of a mount's arcs of fire (pairs of degrees clockwise from
    /// ahead).</summary>
    public static bool InArcs(ShipClass cls, in MountRow m, double bearingDeg) => InArcs(cls, m.Arcs, bearingDeg);

    /// <summary>Whether a relative bearing is in arcs (pairs of degrees clockwise from ahead, the class's Numbers; none:
    /// all round).</summary>
    public static bool InArcs(ShipClass cls, Slice arcs, double bearingDeg)
    {
        var a = cls.Numbers(arcs);
        if (a.Length == 0)
            return true;
        for (int i = 0; i + 1 < a.Length; i += 2)
        {
            double span = a[i + 1] - a[i];
            if (span >= 360 || Mod(bearingDeg - a[i]) <= span)
                return true;
        }
        return false;
    }

    static double Mod(double d) => (d % 360 + 360) % 360;

    static double Wrap(double d) => d - 360 * Math.Round(d / 360);

    public void Hash(ref StateHash h, ShipStore store)
    {
        // the loadouts given (only those, so a world of the designs' own hashes as before loadouts)
        for (int slot = 0; slot < store.Slots; slot++)
            if (store.IsAlive(slot) && !rows[slot].Loadout!.IsDefault)
            {
                h.Add(slot);
                h.Add(rows[slot].Loadout!.Hash.A);
                h.Add(rows[slot].Loadout!.Hash.B);
            }
        if (!Touched)
            return;
        for (int slot = 0; slot < store.Slots; slot++)
        {
            bool orders = false;
            foreach (ref readonly var b in Batteries(slot))
                orders |= b.Ordered != 0;
            if (!store.IsAlive(slot) || !Moved(slot) && engaged[slot] == 0 && !orders)
                continue;
            h.Add(slot);
            h.Add(engaged[slot]);
            if (orders)
                foreach (ref readonly var b in Batteries(slot))
                    h.Add(b.Ordered);
            foreach (ref readonly var s in Mounts(slot))
            {
                h.Add(s.TrainMs);
                h.Add(s.TrainFrom);
                h.Add(s.TrainTo);
                h.Add(s.ElevTo);
                h.Add(s.LoadedMs);
                h.Add(s.Rounds);
                h.Add(s.Ready);
                if (s.Stiff != 0)
                    h.Add(s.Stiff);
                if (s.InGuns != 0)
                    h.Add(s.InGuns);
                if (s.FiredMs != 0)
                    h.Add(s.FiredMs);
            }
            foreach (int r in Rounds(slot))
                h.Add(r);
            foreach (ref readonly var l in Launchers(slot))
            {
                h.Add(l.Loaded);
                h.Add(l.Spare);
                h.Add(l.LoadedMs);
                h.Add(l.FiredMs);
            }
            foreach (ref readonly var b in Batteries(slot))
                if (b.Ranging.Ranged > 0)
                {
                    h.Add(b.Ranging.Ranged);
                    h.Add(b.Ranging.Cycles);
                }
            foreach (ref readonly var b in Batteries(slot))
                if (b.Carried.Known)
                {
                    h.Add(b.Carried.RangeShare);
                    h.Add(b.Carried.LineRad);
                }
        }
    }
}
