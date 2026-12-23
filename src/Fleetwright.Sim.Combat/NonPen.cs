using Fleetwright.Sim.Core;
using Fleetwright.Sim.Ships;

namespace Fleetwright.Sim.Combat;

/// <summary>Where on a turret a hit that held struck (damage/13 §1.4): the barbette exposed above the deck, near the
/// ring; the barbette at or under the deck (or the glacis); the gunhouse's face, side (its rear too) or roof.</summary>
public enum TurretSpot : byte
{
    BarbetteExposed,
    BarbetteDeck,
    Face,
    Side,
    Roof,
}

/// <summary>What a hit that held did to a turret (damage/13 §1.2): jammed in train, stiff (trains slowly), one gun out,
/// its sights out, its crew stunned with nothing lasting, or nothing.</summary>
public enum TurretBlow : byte
{
    None,
    Jam,
    Stiff,
    GunOut,
    Sights,
    Stun,
}

/// <summary>What jammed a turret, which says how long (damage/13 §1.3): debris in the gap, roller path or rack (the crew
/// clears it), the deck or glacis heaved into it (cut free), the ring or training gear distorted (a dockyard's).</summary>
public enum JamCause : byte
{
    None,
    Debris,
    Deck,
    Ring,
}

/// <summary>How a belt that held leaks (damage/13 §2.3): rivets, bolts or a hairline seam; a plate dished; a plate
/// driven in or a joint opened; the plate fallen off.</summary>
public enum LeakRegime : byte
{
    None,
    Seep,
    Moderate,
    Major,
    Lost,
}

/// <summary>Where on a belt a hit that held struck, against the waterline now (damage/13 §2.3): within a metre of it,
/// higher (the upper belt), or at the plate's lower edge.</summary>
public enum BeltZone : byte
{
    Waterline,
    Upper,
    LowerEdge,
}

/// <summary>A turret's outcome: the blow and a jam's cause, how long it lasts (ms; <see cref="NonPen.Battle"/> for the
/// rest of the battle), and the crew's stun with it (ms, 0 for none).</summary>
public readonly record struct TurretHarm(TurretBlow Blow, JamCause Cause, long Ms, long StunMs);

/// <summary>What a plate that held shakes (docs/battle/shells-armour-damage.md E4; research docs/battle/damage/
/// 13_nonpenetrating_hits.md, <c>nonpen_ref.py</c>): a shell that didn't get through still gives the plate its whole
/// impulse I = m·v, and how near it came is the margin r, the plate over what the shell beats there. Pure; the draws
/// come from the stream it's given.</summary>
public static class NonPen
{
    /// <summary>An outcome lasting the rest of the battle: until the dockyard.</summary>
    public const long Battle = long.MaxValue;

    /// <summary>How much of the heavy hit's rate a shell gets, by its impulse (N·s): an 8" about 0.4, a 15" 1, a 16" Mk 8
    /// the most (<see cref="SimSettings.NonPenSizeMax"/>).</summary>
    public static double SizeK(double impulse, SimSettings s) => Math.Min(s.NonPenSizeMax, Math.Sqrt(Math.Max(impulse, 0) / s.NonPenImpulseRef));

    /// <summary>How much of the heavy hit's rate a belt that held a shell gets (damage/13 §2.3, §6): the shell drives the struck plate
    /// and its bay in against its backing by the energy it gives them, E = I²/2M, M the bay's mass (<see cref="BayKg"/>), so how far
    /// they go in falls with their mass. The record's rate was fitted on the shell's impulse alone, √(I/I_ref), on the record's belts;
    /// as the same function of the energy, (E/E_ref)^¼, it's that on a bay of the record's, less on a heavier belt and more on a
    /// lighter one; at most <see cref="SimSettings.NonPenSizeMax"/>.</summary>
    public static double BeltSizeK(double impulse, double plateMm, SimSettings s)
    {
        double i = Math.Max(impulse, 0) / s.NonPenImpulseRef, m = BayKg(plateMm, s) / BayKg(s.BeltBayRefMm, s);
        return Math.Min(s.NonPenSizeMax, Maths.Pow(i * i / m, 0.25));
    }

    /// <summary>The mass of a struck belt plate and its bay, kg: the plate's steel and the skin, backing and frames behind it
    /// (<see cref="SimSettings.BeltBayStructureKgM2"/>), over the bay's area: what makes a bay of the record's belt
    /// (<see cref="SimSettings.BeltBayRefMm"/>) weigh <see cref="SimSettings.BeltBayT"/>.</summary>
    public static double BayKg(double plateMm, SimSettings s)
    {
        const double SteelKgM3 = 7850;
        double areaM2 = s.BeltBayT * 1000 / (SteelKgM3 * s.BeltBayRefMm / 1000 + s.BeltBayStructureKgM2);
        return areaM2 * (SteelKgM3 * Math.Max(plateMm, 0) / 1000 + s.BeltBayStructureKgM2);
    }

    /// <summary>A near thing (r about 1) throws plate and spall, a shell far short only dents: 1 to r 1, 0.7 at 2, 0.4
    /// from 3.</summary>
    public static double MarginK(double r) => Math.Clamp(1.3 - 0.3 * r, 0.4, 1);

    /// <summary>The margin r from u = v/V_L at the plate: the plate a shell beats goes as v^1.4 (Thompson's, as the
    /// matchup's spall band has it), so r = u^−1.4; a shell with no u there (NaN) counts as a near thing.</summary>
    public static double Margin(double u) => double.IsNaN(u) ? 1 : Maths.Pow(Math.Max(u, 1e-3), -1.4);

    /// <summary>Where a turret or barbette plate was struck: a barbette above the main deck (z over 0, the ship's frame) is
    /// exposed near the ring, at or under it it's the deck's; a turret's rear counts as its side.</summary>
    public static TurretSpot Spot(PlateKind plate, double z) => plate switch
    {
        PlateKind.Barbette => z > 0 ? TurretSpot.BarbetteExposed : TurretSpot.BarbetteDeck,
        PlateKind.TurretFace => TurretSpot.Face,
        PlateKind.TurretRoof => TurretSpot.Roof,
        _ => TurretSpot.Side,
    };

    /// <summary>A turret or barbette that held a shell of an impulse at a margin (damage/13 §1.4, <c>turret_nonpen</c>): by
    /// where it struck, the table's chances times size and margin (the stun with nothing lasting by half of them), a shell
    /// that burst on it by <see cref="SimSettings.TurretBurstK"/>, a thin barbette's by
    /// <see cref="SimSettings.ThinBarbetteK"/>; one outcome drawn, then its length (a jam by its cause), and with a lasting
    /// one the crew stunned too (<see cref="Stun"/>).</summary>
    public static TurretHarm Turret(TurretSpot spot, double impulse, double r, bool burst, bool thin, SimSettings s, ref RandomStream rng)
    {
        double k = SizeK(impulse, s) * MarginK(r);
        double x = rng.NextDouble();
        int row = (int)spot * 5;
        var blow = TurretBlow.None;
        for (int o = 0; o < 5; o++)
        {
            double p = s.TurretNonPen[row + o] * (o == 4 ? 0.5 + 0.5 * k : k);
            if (burst)
                p *= s.TurretBurstK[o];
            if (thin && spot <= TurretSpot.BarbetteDeck)
                p *= s.ThinBarbetteK;
            if (x < p)
            {
                blow = (TurretBlow)(o + 1);
                break;
            }
            x -= p;
        }
        switch (blow)
        {
            case TurretBlow.Jam:
                double c = rng.NextDouble(), debris = s.JamCause[(int)spot * 3], deck = s.JamCause[(int)spot * 3 + 1];
                var cause = c < debris ? JamCause.Debris : c < debris + deck ? JamCause.Deck : JamCause.Ring;
                long jam = cause switch
                {
                    JamCause.Debris => LogMinutes(s.JamDebrisMin, ref rng),
                    JamCause.Deck => LogMinutes(s.JamDeckMin, ref rng),
                    _ => Battle,
                };
                return new TurretHarm(blow, cause, jam, Stun(impulse, s.TurretStunChance, s, ref rng));
            case TurretBlow.Stiff:
                return new TurretHarm(blow, JamCause.None, rng.NextDouble() < s.StiffBattleShare ? Battle : LogMinutes(s.StiffMin, ref rng),
                    Stun(impulse, s.TurretStunChance, s, ref rng));
            case TurretBlow.GunOut:
                return new TurretHarm(blow, JamCause.None, rng.NextDouble() < s.GunOutBattleShare ? Battle : LogMinutes(s.GunOutMin, ref rng),
                    Stun(impulse, s.TurretStunChance, s, ref rng));
            case TurretBlow.Sights:
                return new TurretHarm(blow, JamCause.None, Battle, Stun(impulse, s.TurretStunChance, s, ref rng));
            case TurretBlow.Stun:
                return new TurretHarm(blow, JamCause.None, 0, StunMs(s, ref rng));
            default:
                return default;
        }
    }

    /// <summary>Whether a belt of plateMm that held a shell of an impulse at a margin leaks, and how (damage/13 §2.3,
    /// <c>belt_leak</c>): the zone's chance over the joints' mean share, times size·margin(r) (size by the energy it gives the plate
    /// and its bay: <see cref="BeltSizeK"/>), on a joint by
    /// <see cref="SimSettings.BeltJointK"/>, a plate a leak loosened before by <see cref="SimSettings.BeltRepeatK"/>, a
    /// welded skin by <see cref="SimSettings.WeldedSkinK"/>, at most <see cref="SimSettings.BeltLeakMax"/>; then the regime,
    /// a near thing, a joint or a loosened plate shifting it to the bad end, and its opening, m² (log-uniform).</summary>
    public static (LeakRegime Regime, double M2) BeltLeak(BeltZone zone, double impulse, double plateMm, double r, bool joint, bool repeat,
        bool welded, SimSettings s, ref RandomStream rng)
    {
        double k = BeltSizeK(impulse, plateMm, s) * MarginK(r);
        double p = s.BeltLeakChance[(int)zone] / (1 + s.BeltJointShare * (s.BeltJointK - 1)) * k;
        if (joint)
            p *= s.BeltJointK;
        if (repeat)
            p *= s.BeltRepeatK;
        if (welded)
            p *= s.WeldedSkinK;
        if (rng.NextDouble() >= Math.Min(p, s.BeltLeakMax))
            return (LeakRegime.None, 0);
        double bad = (0.5 + k) * (joint ? s.LeakJointK : 1) * (repeat ? s.LeakRepeatK : 1), sum = 0;
        for (int g = 0; g < 4; g++)
            sum += s.LeakRegimeShare[g] * (g >= 2 ? bad : 1);
        double u = rng.NextDouble() * sum;
        int regime = 0;
        for (; regime < 3; regime++)
            if ((u -= s.LeakRegimeShare[regime] * (regime >= 2 ? bad : 1)) < 0)
                break;
        double lo = s.LeakRegimeM2[2 * regime], hi = s.LeakRegimeM2[2 * regime + 1];
        return ((LeakRegime)(regime + 1), Maths.Exp(Maths.Log(lo) + (Maths.Log(hi) - Maths.Log(lo)) * rng.NextDouble()));
    }

    /// <summary>A power rate by a ship's battle load (docs/battle/electrics.md EL6): the rate at each of
    /// <see cref="SimSettings.ShockLoadKw"/>, straight between them on the log of the load, held past the ends. What she carries
    /// sets it, never her year; total kW is a stand-in for how much she has to trip (electrics.md "kW is an approximation").</summary>
    public static double ByLoad(double[] rates, double kw, SimSettings s)
    {
        var at = s.ShockLoadKw;
        if (kw <= at[0])
            return rates[0];
        for (int i = 1; i < at.Length; i++)
            if (kw <= at[i])
                return rates[i - 1] + (rates[i] - rates[i - 1]) * Maths.Log(kw / at[i - 1]) / Maths.Log(at[i] / at[i - 1]);
        return rates[^1];
    }

    /// <summary>Whether a ship carries a director's gyro for a shock to upset: director fire control on any battery.</summary>
    public static bool DirectorFire(ShipClass c)
    {
        foreach (ref readonly var b in c.Batteries)
            if (!b.Local && b.Fit.Mount.DirectorFiring)
                return true;
        return false;
    }

    /// <summary>The share of its power training rate a gunhouse keeps worked by hand: the men at the cranks' power through
    /// gearing that loses half of it, against the friction of its weight on its rollers, ω = η·P / (μ·m·g·r): a heavy turret
    /// hardly moves (electric-plant.md §5 and EL4: 0.04-0.08°/s over 500 t, designers duplicating the power drive rather than
    /// trust hand gear) and a light one much less slowed. Past a list the men lift the weight round as well as turn it, and
    /// the rate halves (Nelson's power drive at a 5° roll; Prince of Wales's 5.25" mounts "could not be trained").</summary>
    public static double HandShare(ShipClass c, in MountRow m, SimSettings s, double heelDeg = 0)
    {
        double torque = s.RollerFriction * m.RevolvingT * 1000 * 9.81 * c.TurretTypes[m.Type].R;
        double power = s.HandGearShare * s.HandTrainW * (Math.Abs(heelDeg) > s.HandListDeg ? s.HandListShare : 1);
        return torque > 0 && m.TrainDegS > 0 ? Math.Min(double.RadiansToDegrees(power / torque) / m.TrainDegS, 1) : 1;
    }

    /// <summary>An outage's length, ms, from (share, low, high minutes) triples: a triple by its share, log-uniform in it,
    /// a high of 0 the rest of the battle.</summary>
    public static long Minutes(double[] t, ref RandomStream rng)
    {
        double x = rng.NextDouble();
        int i = 0;
        for (; i + 3 < t.Length; i += 3)
            if ((x -= t[i]) < 0)
                break;
        return t[i + 2] <= 0 ? Battle : (long)(60_000 * Maths.Exp(Maths.Log(t[i + 1]) + (Maths.Log(t[i + 2]) - Maths.Log(t[i + 1])) * rng.NextDouble()));
    }

    /// <summary>The struck structure's crew stunned (damage/13 §3.4, a turret's or a conning tower's): with a chance
    /// scaled by the shock's (I / <see cref="SimSettings.NonPenImpulseRef"/>)^0.7, at most
    /// <see cref="SimSettings.ShockSizeMax"/>; how long, ms (0: not stunned).</summary>
    public static long Stun(double impulse, double chance, SimSettings s, ref RandomStream rng) =>
        rng.NextDouble() < chance * ShockK(impulse, s) ? StunMs(s, ref rng) : 0;

    /// <summary>The shock's scale by impulse (damage/13 §3.4): (I / I_ref)^0.7, at most <see cref="SimSettings.ShockSizeMax"/>.</summary>
    public static double ShockK(double impulse, SimSettings s) => Math.Min(s.ShockSizeMax, Maths.Pow(Math.Max(impulse, 0) / s.NonPenImpulseRef, 0.7));

    /// <summary>A stun's length, ms: <see cref="SimSettings.StunS"/> seconds, or with <see cref="SimSettings.KeyManShare"/>
    /// a key man out <see cref="SimSettings.KeyManMin"/> minutes.</summary>
    static long StunMs(SimSettings s, ref RandomStream rng) => rng.NextDouble() < s.KeyManShare
        ? LogMinutes(s.KeyManMin, ref rng)
        : (long)(1000 * (s.StunS[0] + (s.StunS[1] - s.StunS[0]) * rng.NextDouble()));

    /// <summary>Minutes drawn uniform in log space between two, as ms.</summary>
    static long LogMinutes(double[] range, ref RandomStream rng) =>
        (long)(60_000 * Maths.Exp(Maths.Log(range[0]) + (Maths.Log(range[1]) - Maths.Log(range[0])) * rng.NextDouble()));
}
