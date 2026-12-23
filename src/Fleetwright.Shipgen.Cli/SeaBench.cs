using System.Diagnostics;
using System.Globalization;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;
using Fleetwright.Sim.Ships;

namespace Fleetwright.Shipgen.Cli;

/// <summary><c>shipgen roll --cost [DESIGN...]</c>: what the sea's sums and the shells' falls cost, the bulk of the gunnery's
/// time (docs/profiling.md, 2026-12-23): <see cref="RollSea"/>'s roll, pitch and motion against a ship's points over three
/// seas, every heading and a few speeds, and a range table's falls; with a hash of every bit they answer (the same on any
/// CPU: docs/battle/matchup-layout.md "Rules"), and <c>--answers FILE</c> the numbers, to set beside another build's.</summary>
static class SeaBench
{
    public static int Run(IReadOnlyList<string> names, Func<string, ShipClass> cls, SimSettings s, double seconds, string? answers)
    {
        var classes = names.Select(cls).ToArray();
        var seas = new[]
        {
            new WeatherHere(25_000, 40, 8, SwellHsM: 1, SwellTpS: 12, SwellFromDeg: 310),
            new WeatherHere(25_000, 200, 16, SwellHsM: 0),
            new WeatherHere(25_000, 95, 4, SwellHsM: 2.5, SwellTpS: 9, SwellFromDeg: 95),
        }.Select(w => new RollSea(new SeaSpectrum(SeaState.Of(w)))).ToArray();
        var asks = (from sea in seas from c in classes from h in Enumerable.Range(0, 18) from v in new[] { 0.0, 5.25, 12.75 } select (Sea: sea, C: c, H: 20.0 * h + 1, V: v)).ToArray();
        var points = classes.ToDictionary(c => c, c =>
        {
            int n = SeaAboard.Points(c);
            var (x, y) = (new double[n], new double[n]);
            SeaAboard.Place(c, x, y);
            return (X: x, Y: y);
        });
        var all = new List<double>();
        double[] m0 = new double[256], m2 = new double[256];
        RollState Roll(int i) => asks[i].Sea.At(asks[i].H, asks[i].V, asks[i].C.Motion.LengthM, asks[i].C.Motion.BeamM, asks[i].C.Motion.RollPeriodS, asks[i].C.Motion.RollDamping, s.RollExcitation);
        RollState Pitch(int i) => asks[i].Sea.Pitch(asks[i].H, asks[i].V, asks[i].C.Motion.LengthM, asks[i].C.Motion.BeamM, s.PitchPeriodK * Math.Sqrt(asks[i].C.Motion.DraughtM), s.PitchDamping);
        void Against(int i) => asks[i].Sea.Relative(asks[i].H, asks[i].V, SeaAboard.Hull(s, asks[i].C, 1), points[asks[i].C].X, points[asks[i].C].Y, m0, m2);
        void Hole(int i) => asks[i].Sea.Relative(asks[i].H, asks[i].V, SeaAboard.Hull(s, asks[i].C, 1) with { PatchM = 0 }, points[asks[i].C].X.AsSpan(1, 1), points[asks[i].C].Y.AsSpan(1, 1), m0, m2);
        var table = new BallisticTable(BallisticKey.Of(classes[0].Loadout.ShellTypes[classes[0].Loadout.Fires(0)], 20));
        (double Range, double Tof, double FallDeg, double StrikeMs) Fall(int i) => table.Fall(0.5 + 19.0 * i / asks.Length, 4 + i % 17, 0.97 + 0.0001 * (i % 500));
        for (int i = 0; i < asks.Length; i++)
        {
            foreach (var r in new[] { Roll(i), Pitch(i) })
                all.AddRange([r.AmplitudeRad, r.RateSigmaRadS, r.PeriodS]);
            Against(i);
            int n = points[asks[i].C].X.Length;
            all.AddRange([.. m0[..n], .. m2[..n]]);
            Hole(i);
            all.AddRange([m0[0], m2[0]]);
            var f = Fall(i);
            all.AddRange([f.Range, f.Tof, f.FallDeg, f.StrikeMs]);
        }
        var hash = new StateHash();
        foreach (double v in all)
            hash.Add(v);
        if (answers != null)
            File.WriteAllLines(answers, all.Select(v => v.ToString("R", CultureInfo.InvariantCulture)));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{asks.Length} asks, {string.Join(", ", classes.Select(c => $"{c.Name} {points[c].X.Length} points"))}\nevery answer's bits: {hash.Value:x16}"));
        double sink = 0;
        Time("roll", i => sink += Roll(i).PeriodS);
        Time("pitch", i => sink += Pitch(i).PeriodS);
        Time("against all her points", Against);
        Time("against one hole", Hole);
        Time("a shell's fall", i => sink += Fall(i).Tof);
        return double.IsNaN(sink) ? 1 : 0;

        void Time(string what, Action<int> run)
        {
            var passes = new List<double>();
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < seconds || passes.Count < 3)
            {
                long t0 = Stopwatch.GetTimestamp();
                for (int i = 0; i < asks.Length; i++)
                    run(i);
                passes.Add(Stopwatch.GetElapsedTime(t0).TotalMicroseconds / asks.Length);
            }
            passes.Sort();
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {what,-24} {passes[0],9:0.000} µs best, {passes[passes.Count / 2],9:0.000} median ({passes.Count} passes)"));
        }
    }
}
