using System.Runtime.Intrinsics;
using Fleetwright.Sim.Core;

namespace Fleetwright.Sim.Combat;

/// <summary>One side of a matchup laid out flat (docs/battle/matchup-layout.md): an array a field, by entry, by battery and
/// by class, filled once a judgement (<see cref="Pack"/>), and what its guns do to each of the other side's entries as a
/// grid a range (<see cref="At"/>, <see cref="Row"/>), shared by every fight judged at that range. Damaged ships are an
/// entry each, so a side has far more entries than classes: what hangs on the class alone (a gun's hit chance and
/// exponent, a torpedo's) is worked out once a class. A thread's own, kept and refilled: it allocates only as it grows.</summary>
sealed class MatchupFlat
{
    const int Max = Matchup.MaxClasses;

    // by entry; nothing (0) from the last to a whole number of vectors (Room), so the loops over them need no tail
    public int Count;
    public int Room => Count + 3 & ~3;
    public readonly double[] Ships = new double[Max], Tough = new double[Max], InvTough = new double[Max], Kn = new double[Max], Tonnes = new double[Max],
        Seen = new double[Max], TorpedoesLeft = new double[Max];
    public readonly double[]?[] OutTable = new double[]?[Max];   // MatchupProfile.OutTable
    public readonly int[] ClassOf = new int[Max];
    public readonly int[] FirstBattery = new int[Max + 1];       // its batteries: from here to the next entry's

    // by battery, entry by entry
    public double[] Rate = new double[256];     // shells a ship a minute
    public double[] Rounds = new double[256];   // rounds a ship (infinite: no limit given)
    public int[] GunOf = new int[256];          // its row of the grids

    // by class, in the order met; and by gun, class by class (a class's batteries, whatever her ships' condition)
    public int Classes;
    public readonly MatchupProfile?[] Class = new MatchupProfile?[Max];
    readonly int[] firstGun = new int[Max];
    int guns;
    /// <summary>How many guns in all, a class's batteries counted once: the grids' rows.</summary>
    public int Guns => guns;
    MatchupGun?[] gun = new MatchupGun?[64];

    // of the whole side
    public double SlowestKn, UnderWayKn, ReachM, MainReachM, FarthestSeenM, AllTonnes;
    public bool Dark;          // made out only so far
    public int Biggest;        // the entry its enemy's torpedoes go for (-1: none)

    // a class's number to its place among the classes: open addressing, more than twice the most classes
    const int Hash = 256;
    readonly int[] hashKey = new int[Hash], hashClass = new int[Hash];

    /// <summary>A side's entries laid out, seen in a light (none: daylight).</summary>
    public void Pack(ReadOnlySpan<MatchupEntry> side, MatchupLight? light, SimSettings s)
    {
        int had = Classes, hadGuns = guns;
        (Count, Classes, guns) = (side.Length, 0, 0);
        (SlowestKn, UnderWayKn, ReachM, MainReachM, FarthestSeenM, AllTonnes, Dark, Biggest) = (double.MaxValue, double.MaxValue, 0, 0, 0, 0, false, -1);
        Array.Clear(hashKey);
        bool dark = light is { } l && l.Dark(s);
        int batteries = 0;
        double biggest = 0;
        for (int i = 0; i < side.Length; i++)
        {
            ref readonly var e = ref side[i];
            var p = e.Profile;
            double kn = e.SpeedKn;
            (Ships[i], Tough[i], Kn[i], Tonnes[i]) = (e.Count, Math.Max(e.Toughness, 1e-3), kn, p.DisplacementT * e.Count);
            InvTough[i] = 1 / Tough[i];
            Seen[i] = dark ? light!.Value.SeenM(e, s) : double.PositiveInfinity;
            Dark |= double.IsFinite(Seen[i]);
            TorpedoesLeft[i] = e.TorpedoesLeft;
            OutTable[i] = p.OutTable;
            AllTonnes += Tonnes[i];
            int c = ClassOf[i] = Place(p);
            FirstBattery[i] = batteries;
            var its = p.Guns;
            if (batteries + its.Length > Rate.Length)
            {
                int n = Math.Max(2 * Rate.Length, batteries + its.Length);
                Array.Resize(ref Rate, n);
                Array.Resize(ref Rounds, n);
                Array.Resize(ref GunOf, n);
            }
            for (int q = 0; q < its.Length; q++, batteries++)
            {
                var g = its[q];
                Rate[batteries] = g.Guns * e.GunShare(g) * g.ShellsPerGunMin;
                Rounds[batteries] = g.Rounds == int.MaxValue ? double.PositiveInfinity : g.Rounds * e.RoundsShare(g);
                GunOf[batteries] = firstGun[c] + q;
            }
            if (!(e.Count > 0))
                continue;
            SlowestKn = Math.Min(SlowestKn, kn);
            if (kn > 0)
                UnderWayKn = Math.Min(UnderWayKn, kn);
            foreach (var g in its)
                ReachM = Math.Max(ReachM, g.ReachM);
            if (e.MainGuns > 0)
                MainReachM = Math.Max(MainReachM, p.MainReachM);
            FarthestSeenM = Math.Max(FarthestSeenM, Seen[i]);
            if (Biggest < 0 || p.DisplacementT > biggest)
                (Biggest, biggest) = (i, p.DisplacementT);
        }
        FirstBattery[side.Length] = batteries;
        for (int i = side.Length; i < Room; i++)
            (Ships[i], InvTough[i], Seen[i], ClassOf[i]) = (0, 0, 0, 0);
        if (SlowestKn == double.MaxValue)
            SlowestKn = 0;
        if (UnderWayKn == double.MaxValue)
            UnderWayKn = 0;
        // no class of an older judgement's held on to
        if (had > Classes)
            Array.Clear(Class, Classes, had - Classes);
        if (hadGuns > guns)
            Array.Clear(gun, guns, hadGuns - guns);
    }

    /// <summary>A class's place among the side's, its guns given theirs the first time it's met.</summary>
    int Place(MatchupProfile p)
    {
        int h = p.Number & Hash - 1;
        while (hashKey[h] != 0)   // the numbers go from 1
        {
            if (hashKey[h] == p.Number)
                return hashClass[h];
            h = h + 1 & Hash - 1;
        }
        int c = Classes++;
        (hashKey[h], hashClass[h], Class[c], firstGun[c]) = (p.Number, c, p, guns);
        if (guns + p.Guns.Length > gun.Length)
            Array.Resize(ref gun, Math.Max(2 * gun.Length, guns + p.Guns.Length));
        foreach (var g in p.Guns)
            gun[guns++] = g;
        return c;
    }

    // ---- what its guns do to the other side

    /// <summary>What each of the side's guns does to each of the other's entries at a range: a shell's hit chance by the
    /// harm of a hit; 0 out of reach or sight. A row a gun, worked out when first asked.</summary>
    public sealed class Grid
    {
        internal double RangeM;
        internal long Used;
        internal bool[] Made = new bool[64];
        internal double[] Cells = new double[64 * 16];
    }

    /// <summary>The ranges kept: a fight judged takes up to three at once, and the next is most often at one of the same (the
    /// same range closed to by either side, each style of attack over the same gunfight).</summary>
    const int Kept = 8;
    readonly Grid[] grids = [.. Enumerable.Range(0, Kept).Select(_ => new Grid())];
    long used;
    MatchupFlat other = null!;
    SimSettings settings = null!;
    readonly double[] hit = new double[Max], exponent = new double[Max];   // by class; a hit's harm after the row is begun
    /// <summary>What one of a class's torpedoes that hits does to the other's biggest, its duds counted; NaN: not worked out yet.</summary>
    readonly double[] torpedoHarm = new double[Max];

    /// <summary>The side set against another, both laid out: nothing worked out yet.</summary>
    public void Against(MatchupFlat to, SimSettings s)
    {
        (other, settings) = (to, s);
        foreach (var g in grids)
            g.RangeM = double.NaN;
        torpedoHarm.AsSpan(0, Classes).Fill(double.NaN);
    }

    /// <summary>The grid at a range: valid until <see cref="Kept"/> - 1 other ranges have been asked for.</summary>
    public Grid At(double rangeM)
    {
        Grid oldest = grids[0];
        foreach (var g in grids)
        {
            if (g.RangeM == rangeM)
            {
                g.Used = ++used;
                return g;
            }
            if (g.Used < oldest.Used)
                oldest = g;
        }
        (oldest.RangeM, oldest.Used) = (rangeM, ++used);
        if (oldest.Made.Length < guns)
            oldest.Made = new bool[Math.Max(guns, 2 * oldest.Made.Length)];
        oldest.Made.AsSpan(0, guns).Clear();
        if (oldest.Cells.Length < guns * other.Room)
            oldest.Cells = new double[Math.Max(guns * other.Room, 2 * oldest.Cells.Length)];
        return oldest;
    }

    /// <summary>A gun's row of a grid, by the other side's entries (to its <see cref="Room"/>, nothing past the last).</summary>
    public ReadOnlySpan<double> Row(Grid at, int row)
    {
        int n = other.Room;
        var cells = at.Cells.AsSpan(row * n, n);
        if (at.Made[row])
            return cells;
        at.Made[row] = true;
        var g = gun[row]!;
        double r = at.RangeM;
        if (r > g.KindsReachM)
        {
            cells.Clear();
            return cells;
        }
        g.Chosen(other.Class.AsSpan(0, other.Classes), r, settings, hit, exponent);
        for (int c = 0; c < other.Classes; c++)
            hit[c] *= exponent[c];
        ReadOnlySpan<int> cls = other.ClassOf.AsSpan(0, n);
        ReadOnlySpan<double> seen = other.Seen.AsSpan(0, n), tough = other.InvTough.AsSpan(0, n);
        var range = Vector256.Create(r);
        for (int j = 0; j < cells.Length; j += 4)
        {
            var does = Vector256.Create(hit[cls[j]], hit[cls[j + 1]], hit[cls[j + 2]], hit[cls[j + 3]]) * Vector256.Create(tough.Slice(j, 4));
            (does & Vector256.LessThanOrEqual(range, Vector256.Create(seen.Slice(j, 4)))).CopyTo(cells.Slice(j, 4));
        }
        return cells;
    }

    /// <summary>What one of a class's torpedoes that hits does to the other's biggest ship, its duds counted.</summary>
    public double TorpedoHarm(int c)
    {
        if (double.IsNaN(torpedoHarm[c]))
        {
            var p = Class[c]!;
            torpedoHarm[c] = (1 - p.TorpedoDud) * (Matchup.TorpedoExponent(p.Torpedo.ChargeKg, other.Class[other.ClassOf[other.Biggest]]!.DisplacementT, settings)
                                                   / other.Tough[other.Biggest]);
        }
        return torpedoHarm[c];
    }

    // ---- its ships out of the fight

    /// <summary>The ships of an entry still in the fight with these outs (its harm summed over its ships).</summary>
    public double Left(int i, double outs) => Ships[i] > 0 ? Ships[i] * (1 - Matchup.OutShare(outs / Ships[i], OutTable[i]!)) : 0;

    /// <summary>The share of its tonnage out of the fight with these outs.</summary>
    public double Lost(ReadOnlySpan<double> outs)
    {
        double lost = 0;
        for (int i = 0; i < Count; i++)
            lost += Ships[i] > 0 ? Tonnes[i] * Matchup.OutShare(outs[i] / Ships[i], OutTable[i]!) : 0;
        return AllTonnes > 0 ? lost / AllTonnes : 0;
    }

    /// <summary>The tonnes of its ships marked out with these outs (no marks: all).</summary>
    public double LostTonnes(ReadOnlySpan<double> outs, ReadOnlySpan<bool> mark)
    {
        double t = 0;
        for (int i = 0; i < Count; i++)
            if (Ships[i] > 0 && (mark.Length == 0 || mark[i]))
                t += Tonnes[i] * Matchup.OutShare(outs[i] / Ships[i], OutTable[i]!);
        return t;
    }

    [ThreadStatic] static MatchupFlat? sideA, sideB;

    /// <summary>A thread's two sides, laid out and set against each other. A judgement never asks for another within it.</summary>
    public static (MatchupFlat A, MatchupFlat B) Of(ReadOnlySpan<MatchupEntry> a, ReadOnlySpan<MatchupEntry> b, MatchupLight? light, SimSettings s)
    {
        if (a.Length > Max || b.Length > Max)
            throw new ArgumentException($"a matchup takes at most {Max} classes a side");
        var (fa, fb) = (sideA ??= new(), sideB ??= new());
        fa.Pack(a, light, s);
        fb.Pack(b, light, s);
        fa.Against(fb, s);
        fb.Against(fa, s);
        return (fa, fb);
    }
}
