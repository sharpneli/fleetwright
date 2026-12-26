using System.Diagnostics;
using System.Runtime.InteropServices;
using Fleetwright.Shipgen.Render;
using Fleetwright.Sim;
using Fleetwright.Sim.Ai;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;
using Fleetwright.Sim.Missions;
using Fleetwright.Sim.Ships;

namespace Fleetwright.Shipgen.Cli;

/// <summary><c>shipgen load</c>: what a scenario's load costs, part by part (docs/map-ui/launch.md L0, docs/profiling.md), each
/// part's work one design after another so the figures are the work's own and not the threads': the designs built, compiled for
/// the sim, their sprites drawn (the bake is the GPU's, in the app), the guns' ballistic tables made, and the world placed with
/// them there. The best of the repeats, the first one (the JIT's) beside it, and a hash of the tables, which a change of speed
/// alone leaves as it was.</summary>
static class LoadBench
{
    public static int Run(string path, SimSettings settings, string designsPath, int repeat, int slowest)
    {
        var s = Scenario.Load(path, [Path.Combine(designsPath, "..", "..", "Content", "Scenarios")]);
        var designs = ScenarioLoader.DesignPaths(s, [designsPath]).Select(kv => (kv.Key, Design: Design.Load(kv.Value))).ToArray();
        Console.WriteLine($"{s.Name}: {s.ShipCount} ships, {designs.Length} designs; best of {repeat} (first)");
        double[] build = new double[designs.Length], draw = new double[designs.Length];
        Array.Fill(build, double.MaxValue);
        Array.Fill(draw, double.MaxValue);
        double compile = double.MaxValue, firstBuild = 0, firstDraw = 0, firstCompile = 0;
        var classes = new ShipClass[designs.Length];
        for (int r = 0; r < repeat; r++)
        {
            double tb = 0, tc = 0, td = 0;
            for (int i = 0; i < designs.Length; i++)
            {
                long t0 = Stopwatch.GetTimestamp();
                var ship = ShipDesign.Build(designs[i].Design);
                double b = Stopwatch.GetElapsedTime(t0).TotalSeconds;
                t0 = Stopwatch.GetTimestamp();
                classes[i] = ShipClassCompiler.Compile(ship);
                tc += Stopwatch.GetElapsedTime(t0).TotalSeconds;
                t0 = Stopwatch.GetTimestamp();
                ShipSprites.Build(ship, 10, 7);   // the map's (ShipArtLibrary)
                double d = Stopwatch.GetElapsedTime(t0).TotalSeconds;
                (tb, td) = (tb + b, td + d);
                (build[i], draw[i]) = (Math.Min(build[i], b), Math.Min(draw[i], d));
            }
            compile = Math.Min(compile, tc);
            if (r == 0)
                (firstBuild, firstCompile, firstDraw) = (tb, tc, td);
        }
        Print("designs built", build.Sum(), firstBuild, Slowest(designs.Select((d, i) => (d.Key, build[i])), slowest));
        Print("compiled", compile, firstCompile, "");
        Print("sprites drawn", draw.Sum(), firstDraw, Slowest(designs.Select((d, i) => (d.Key, draw[i])), slowest));

        // every gun's tables, on all the cores (one table is spread over them), then the world placed with them there
        using var registry = new ShipClassRegistry();
        foreach (var c in classes)
            registry.Add(c);
        var ids = designs.Select((d, i) => (d.Key, Id: registry.Add(classes[i]))).ToDictionary(x => x.Key, x => x.Id, StringComparer.Ordinal);
        for (int r = 0; r < 2; r++)
        {
            var w = new World(s.Start, s.Seed, settings, registry, null);
            var ai = new AiSystem(w);
            long t0 = Stopwatch.GetTimestamp();
            ScenarioLoader.Apply(s, w, ai, ids);
            double placed = Stopwatch.GetElapsedTime(t0).TotalSeconds;
            Console.WriteLine($"  {(r == 0 ? "placed, tables made" : "placed again"),-20} {placed * 1000,8:F0} ms of wall time" + (r == 0 ? $"   {w.Shells.Ballistics.Count} tables" : ""));
            if (r > 0)
                continue;
            ulong h = 14695981039346656037;
            for (int i = 0; i < w.Shells.Ballistics.Count; i++)
                h = w.Shells.Ballistics[i].Hash(h);
            Console.WriteLine($"  the tables' bits: {h:x16}");
        }
        return 0;
    }

    static void Print(string what, double best, double first, string more) =>
        Console.WriteLine($"  {what,-20} {best * 1000,8:F0} ms ({first * 1000:F0}){more}");

    static string Slowest(IEnumerable<(string Name, double S)> of, int n) =>
        n <= 0 ? "" : "   slowest: " + string.Join(", ", of.OrderByDescending(x => x.S).Take(n).Select(x => $"{x.Name} {x.S * 1000:F0}"));
}
