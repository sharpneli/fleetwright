using System.Diagnostics;
using System.Reflection;
using Fleetwright.Sim;
using Fleetwright.Sim.Core;
using Fleetwright.Sim.Missions;
using Fleetwright.Sim.Ships;

namespace Fleetwright.Shipgen.Cli;

/// <summary><c>shipgen replay FILE [--to HH:MM[:SS]]</c>: a replay (src/Fleetwright.Sim.Missions/Replay.cs) played headless
/// on the land, as the game played it: what it holds, then its world made again and its commands played to the end of the
/// record (or a time of day); at a clean end, the world's hash beside the recorded one. The way to tell a tester's bug
/// reproduces before opening it in the game (<c>-replay=FILE@HH:MM</c>). <c>--cost [--from HH:MM]</c>: where the time went from
/// there on, the same battle as the game's own <c>-frametimes=@HH:MM</c> measured (docs/profiling.md "The game against the sim
/// alone").</summary>
static class ReplayRun
{
    public static int Run(string path, string landPath, string? to, bool land, int workerCount = -1, bool cost = false, string? from = null)
    {
        var r = Replay.Read(path);
        string build = typeof(ReplayRun).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
        Console.WriteLine($"{Path.GetFileName(path)}: {r.ScenarioName}, recorded {r.Recorded} by {r.Build}" + (r.Build != build ? $" (this is {build})" : ""));
        Console.WriteLine($"  {r.Files.Count} scenario file(s){(r.Setup != null ? " and a setup" : "")}, {r.Designs.Count} designs, seed {r.Seed}, " +
                          $"{r.Commands.Count} commands ({r.Placed} the placing's), {r.Start.ToUtc():yyyy-MM-dd HH:mm:ss} to {r.Reached.ToUtc():HH:mm:ss}");
        if (r.Cut > 0)
            Console.WriteLine($"  cut short at line {r.Cut} (a crash?)");
        if (r.Error is { } error)
            Console.WriteLine($"  the sim stopped on: {error.Split('\n')[0]}");
        if (!At(r, "--to", to, r.Reached, out var until) || !At(r, "--from", from, r.Start, out var costFrom))
            return 2;

        var clock = Stopwatch.StartNew();
        var shore = land ? Shore.Build(Land.Load(landPath)) : null;
        using var registry = new ShipClassRegistry(0);
        string scratch = Path.Combine(Path.GetTempPath(), "fleetwright-replay", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Rebuilt rb;
        try
        {
            rb = r.Rebuild(registry, shore, scratch);
        }
        catch (ReplayException x)
        {
            Console.Error.WriteLine($"  can't be made again: {x.Message}");
            return 1;
        }
        Console.WriteLine($"  made again in {clock.Elapsed.TotalSeconds:F1} s: {rb.Start.Ships} ships in {rb.Start.Groups} groups");
        using var workers = new Workers(workerCount >= 0 ? workerCount : Workers.HeadlessCount);
        rb.World.Workers = workers;
        clock.Restart();
        int next = r.Placed;
        var probes = rb.World.Probes;
        var (ticks0, calls0) = (new long[Probes.Capacity], new long[Probes.Capacity]);
        double before = 0;
        try
        {
            if (cost && costFrom > r.Start)
            {
                next = r.Play(rb.World, next, costFrom);
                before = clock.Elapsed.TotalSeconds;
            }
            Array.Copy(probes.Ticks, ticks0, Probes.Capacity);
            Array.Copy(probes.Calls, calls0, Probes.Capacity);
            probes.ResetMax();
            next = r.Play(rb.World, next, until);
        }
        catch (ReplayException x)
        {
            Console.Error.WriteLine($"  can't be played: {x.Message}");
            return 1;
        }
        var w = rb.World;
        Console.WriteLine($"  played {next - r.Placed} commands to {w.Time.ToUtc():HH:mm:ss} in {clock.Elapsed.TotalSeconds:F1} s; {w.CombatLog.Count} in the combat log; {workers.Count} sim workers");
        if (cost)
        {
            double wall = clock.Elapsed.TotalSeconds - before, game = (w.Time.Ms - Math.Max(costFrom.Ms, r.Start.Ms)) / 1000.0;
            Console.WriteLine($"where the time went from {costFrom.ToUtc():HH:mm:ss}, {game:F0} game s in {wall:F1} s ({game / wall:F0}x; share of the run, each, longest):");
            for (int i = 0; i < probes.Count; i++)
                if (probes.Calls[i] - calls0[i] is > 0 and var calls && Probes.Ms(probes.Ticks[i] - ticks0[i]) is var ms)
                    Console.WriteLine($"  {probes.Names[i],-26} {ms / 1000 / wall,7:P2}  {ms * 1000 / calls,9:F1} us  ({Probes.Ms(probes.Max[i]):F2} ms)");
        }
        ScenarioRun.Sides(w, rb.Ai, rb.Scenario);
        if (r.End is { } end && end.Time == w.Time)
        {
            ulong hash = w.ComputeHash();
            bool same = hash == end.Hash;
            Console.WriteLine($"  the end's hash: {(same ? "the same as recorded" : $"DIFFERENT ({hash:x16}, recorded {end.Hash:x16})")}");
            return same ? 0 : 1;
        }
        Console.WriteLine(r.End is null ? "  no recorded end to check against" : "  stopped before the recorded end: nothing to check");
        return 0;
    }
    // a time of day on the record's day, or the day after when that's before its start
    static bool At(Replay r, string flag, string? given, WorldTime none, out WorldTime at)
    {
        at = none;
        if (given == null)
            return true;
        if (!TimeSpan.TryParse(given, System.Globalization.CultureInfo.InvariantCulture, out var t))
        {
            Console.Error.WriteLine($"{flag} {given}: want HH:MM[:SS]");
            return false;
        }
        var day = r.Start.ToUtc().Date + t;
        at = WorldTime.FromUtc(day < r.Start.ToUtc() ? day.AddDays(1) : day);
        return true;
    }
}
