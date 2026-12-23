// cachetop list                                              the counters Windows can sample here (no administrator needed)
// cachetop record OUT.json [--from S] [--for S] -- EXE ARGS   runs EXE and samples the counters over it (administrator)
// cachetop report OUT.json [-n N] [--lines METHOD]           what was recorded, by method (no administrator)
// cachetop chase                                             reads memory of known sizes in a random order: what the counters mean
// Samples the processor's counters through ETW (it works with Hyper-V and WSL2 on, where uProf's don't): every so many
// cycles, instructions, L1 accesses and misses, a sample of where the code was. A method's samples times the interval are
// its share of the count; a miss's sample lands a few instructions after it, so a line is a neighbourhood.
using System.Diagnostics;
using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Session;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
switch (args.FirstOrDefault())
{
    case "list":
        foreach (var s in TraceEventProfileSources.GetInfo().Values)
            Console.WriteLine($"{s.ID,4}  {s.Name,-34} {s.Interval,10} ({s.MinInterval}-{s.MaxInterval})");
        return 0;
    case "record":
        return Recorder.Run(args);
    case "report":
        return Report.Run(args);
    case "chase":
        Chaser.Run();
        return 0;
    default:
        Console.Error.WriteLine("cachetop list | record OUT.json [--from S] [--for S] -- EXE ARGS | report OUT.json [-n N] [--lines METHOD] | chase");
        return 1;
}

/// <summary>What was recorded: the counters, the methods with where their code lay, and the samples by address.</summary>
sealed class Recording
{
    public string Command { get; set; } = "";
    public double Seconds { get; set; }
    public int Lost { get; set; }
    public List<Source> Sources { get; set; } = [];
    public List<Method> Methods { get; set; } = [];
    public List<Image> Images { get; set; } = [];
    public List<Hit> Hits { get; set; } = [];

    public sealed record Source(int Id, string Name, int Interval);
    public sealed record Method(ulong At, int Size, string Name, string Tier, string Module, int Token, int[] Native, int[] Il);
    public sealed record Image(ulong At, ulong Size, string Name);
    public sealed record Hit(ulong Ip, int Source, int Thread, int Count);
}

static class Recorder
{
    static readonly (string Name, int Interval)[] Wanted =
    [
        ("TotalCycles", 1_000_000), ("InstructionRetired", 1_000_000), ("DcacheAccesses", 500_000), ("DcacheMisses", 50_000),
        ("CacheMisses", 20_000),
    ];

    public static int Run(string[] args)
    {
        int dash = Array.IndexOf(args, "--");
        if (args.Length < 2 || dash < 0 || dash + 1 >= args.Length)
        {
            Console.Error.WriteLine("record OUT.json [--from S] [--for S] -- EXE ARGS");
            return 1;
        }
        if (TraceEventSession.IsElevated() != true)
        {
            Console.Error.WriteLine("the counters need an administrator's prompt");
            return 1;
        }
        double from = 0, length = 60;
        for (int i = 2; i < dash; i++)
            if (args[i] == "--from")
                from = double.Parse(args[++i]);
            else if (args[i] == "--for")
                length = double.Parse(args[++i]);
        var info = TraceEventProfileSources.GetInfo();
        var rec = new Recording { Command = string.Join(' ', args[(dash + 1)..]) };
        foreach (var (name, interval) in Wanted)
            if (info.TryGetValue(name, out var s))
                rec.Sources.Add(new(s.ID, name, interval));
        // the counters come only through Windows' one kernel trace: another's isn't taken over
        if (TraceEventSession.GetActiveSessionNames().Contains(KernelTraceEventParser.KernelSessionName))
        {
            Console.Error.WriteLine("another program is using Windows' kernel trace (NT Kernel Logger)");
            return 1;
        }
        TraceEventProfileSources.Set([.. rec.Sources.Select(s => s.Id)], [.. rec.Sources.Select(s => s.Interval)]);

        var hits = new Dictionary<(ulong, int, int), int>();
        var methods = new List<(double Ms, long Id, long Module, ulong At, int Size, string Name, string Tier, int Token)>();
        var maps = new List<(double Ms, long Id, int[] Native, int[] Il)>();
        var modules = new Dictionary<long, string>();
        var threads = new HashSet<int>();
        int pid = 0;
        long seen = 0;
        bool sampling = false;
        using var kernel = new TraceEventSession(KernelTraceEventParser.KernelSessionName, TraceEventSessionOptions.Create) { BufferSizeMB = 256, StopOnDispose = true };
        using var session = new TraceEventSession("cachetop", TraceEventSessionOptions.Create) { BufferSizeMB = 256, StopOnDispose = true };
        kernel.EnableKernelProvider(KernelTraceEventParser.Keywords.PMCProfile | KernelTraceEventParser.Keywords.ImageLoad |
                                     KernelTraceEventParser.Keywords.Process | KernelTraceEventParser.Keywords.Thread);
        session.EnableProvider(ClrTraceEventParser.ProviderGuid, TraceEventLevel.Verbose,
            (ulong)(ClrTraceEventParser.Keywords.Jit | ClrTraceEventParser.Keywords.NGen | ClrTraceEventParser.Keywords.Loader |
                    ClrTraceEventParser.Keywords.JittedMethodILToNativeMap));
        kernel.Source.Kernel.ThreadStart += e =>
        {
            if (e.ProcessID == pid)
                threads.Add(e.ThreadID);
        };
        kernel.Source.Kernel.PerfInfoPMCSample += e =>
        {
            seen++;
            if (Volatile.Read(ref sampling) && (e.ProcessID == pid || threads.Contains(e.ThreadID)))
            {
                var k = (e.InstructionPointer, e.ProfileSource, e.ThreadID);
                hits[k] = hits.GetValueOrDefault(k) + 1;
            }
        };
        kernel.Source.Kernel.ImageLoad += e =>
        {
            if (e.ProcessID == pid)
                rec.Images.Add(new(e.ImageBase, (ulong)e.ImageSize, Path.GetFileName(e.FileName)));
        };
        session.Source.Clr.MethodLoadVerbose += e =>
        {
            if (e.ProcessID == pid)
                methods.Add((e.TimeStampRelativeMSec, e.MethodID, e.ModuleID, e.MethodStartAddress, e.MethodSize,
                    e.MethodNamespace + "." + e.MethodName, e.OptimizationTier.ToString(), e.MethodToken));
        };
        session.Source.Clr.MethodILToNativeMap += e =>
        {
            if (e.ProcessID != pid)
                return;
            int n = e.CountOfMapEntries;
            int[] native = new int[n], il = new int[n];
            for (int i = 0; i < n; i++)
                (native[i], il[i]) = (e.NativeOffset(i), e.ILOffset(i));
            maps.Add((e.TimeStampRelativeMSec, e.MethodID, native, il));
        };
        session.Source.Clr.LoaderModuleLoad += e =>
        {
            if (e.ProcessID == pid)
                modules[e.ModuleID] = e.ModuleILPath;
        };
        Thread Read(TraceEventSession s)
        {
            var reader = new Thread(() =>
            {
                try
                {
                    s.Source.Process();
                }
                catch (Exception e)
                {
                    Console.WriteLine($"{s.SessionName}: {e}");
                }
            }) { IsBackground = true };
            reader.Start();
            return reader;
        }
        Thread counters = Read(kernel), names = Read(session);

        var start = new ProcessStartInfo(args[dash + 1]) { UseShellExecute = false, RedirectStandardOutput = true };
        foreach (string a in args[(dash + 2)..])
            start.ArgumentList.Add(a);
        using var child = Process.Start(start)!;
        pid = child.Id;
        var said = new StreamWriter(Path.ChangeExtension(args[1], ".out.txt"));
        child.OutputDataReceived += (_, e) => { lock (said) said.WriteLine(e.Data); };
        child.BeginOutputReadLine();
        if (from > 0)
            child.WaitForExit(TimeSpan.FromSeconds(from));
        Volatile.Write(ref sampling, true);
        var clock = Stopwatch.StartNew();
        child.WaitForExit(TimeSpan.FromSeconds(length));
        rec.Seconds = clock.Elapsed.TotalSeconds;
        Thread.Sleep(1500);   // the last buffers in
        Volatile.Write(ref sampling, false);
        if (!child.HasExited)
            child.Kill();
        rec.Lost = kernel.EventsLost + session.EventsLost;
        kernel.Stop();
        session.Stop();
        counters.Join(5000);
        names.Join(5000);
        lock (said)
            said.Flush();

        var told = maps.ToLookup(x => x.Id);
        foreach (var m in methods)
        {
            // the map told beside this version of the method (its tiers share an id)
            var map = told[m.Id].OrderBy(x => Math.Abs(x.Ms - m.Ms)).FirstOrDefault();
            rec.Methods.Add(new(m.At, m.Size, m.Name, m.Tier, modules.GetValueOrDefault(m.Module, ""), m.Token, map.Native ?? [], map.Il ?? []));
        }
        rec.Hits = [.. hits.Select(h => new Recording.Hit(h.Key.Item1, h.Key.Item2, h.Key.Item3, h.Value))];
        File.WriteAllText(args[1], JsonSerializer.Serialize(rec));
        Console.WriteLine($"{seen} samples of every program; hers {rec.Hits.Sum(h => h.Count)} over {rec.Seconds:F0} s, {rec.Methods.Count} methods, {rec.Lost} events lost: {args[1]}");
        return 0;
    }
}

static class Report
{
    public static int Run(string[] args)
    {
        var rec = JsonSerializer.Deserialize<Recording>(File.ReadAllText(args[1]))!;
        int n = 40;
        string? lines = null;
        for (int i = 2; i < args.Length; i++)
            if (args[i] == "-n")
                n = int.Parse(args[++i]);
            else if (args[i] == "--lines")
                lines = args[++i];
        var methods = rec.Methods.OrderBy(m => m.At).ToArray();   // (a later version at the same place: the last told)
        ulong[] starts = [.. methods.Select(m => m.At)];
        Recording.Method? Find(ulong ip)
        {
            int k = Array.BinarySearch(starts, ip);
            k = k < 0 ? ~k - 1 : k;
            while (k >= 0 && k + 1 < starts.Length && starts[k + 1] == starts[k])
                k++;
            return k >= 0 && ip < methods[k].At + (ulong)methods[k].Size ? methods[k] : null;
        }
        string Where(ulong ip) => Find(ip)?.Name ??
            "[" + (rec.Images.LastOrDefault(m => ip >= m.At && ip < m.At + m.Size)?.Name ?? (ip >> 63 != 0 ? "kernel" : "?")) + "]";

        int S(string name) => rec.Sources.FindIndex(s => s.Name == name);
        var column = rec.Sources.Select((s, i) => (s.Id, i)).ToDictionary(x => x.Id, x => x.i);
        Dictionary<string, double[]> By(Func<Recording.Hit, string?> key)
        {
            var d = new Dictionary<string, double[]>();
            foreach (var h in rec.Hits)
                if (column.TryGetValue(h.Source, out int c) && key(h) is { } k)
                    (d.TryGetValue(k, out var v) ? v : d[k] = new double[rec.Sources.Count])[c] += (double)h.Count * rec.Sources[c].Interval;
            return d;
        }
        int cy = S("TotalCycles"), ins = S("InstructionRetired"), acc = S("DcacheAccesses"), l1 = S("DcacheMisses"), deep = S("CacheMisses");
        void Print(string title, Dictionary<string, double[]> rows, int by, int top)
        {
            double[] all = new double[rec.Sources.Count];
            foreach (var v in rows.Values)
                for (int i = 0; i < all.Length; i++)
                    all[i] += v[i];
            Console.WriteLine($"\n{title}\n  cycles   L1 miss  deep     instr/    per 1,000 instructions:\n  share    share    share    cycle     reads   L1 miss    deep");
            double Per(double[] v, int i) => i < 0 || v[ins] <= 0 ? 0 : 1000 * v[i] / v[ins];
            double Of(double[] v, int i) => i < 0 || all[i] <= 0 ? 0 : 100 * v[i] / all[i];
            foreach (var (k, v) in rows.OrderByDescending(r => r.Value[by]).Take(top).Prepend(new("all", all)))
                Console.WriteLine($"  {Of(v, cy),5:F1}%   {Of(v, l1),5:F1}%   {Of(v, deep),5:F1}%   {(v[cy] > 0 ? v[ins] / v[cy] : 0),5:F2}   {Per(v, acc),6:F0}   {Per(v, l1),6:F1}   {Per(v, deep),7:F2}   {k}");
        }
        Console.WriteLine($"{rec.Command}\n{rec.Seconds:F0} s, {rec.Hits.Sum(h => h.Count)} samples, {rec.Lost} events lost; counters: " + string.Join(", ", rec.Sources.Select(s => $"{s.Name} every {s.Interval}")));
        if (lines != null)
        {
            var src = new Lines();
            Print($"lines of {lines}", By(h => Find(h.Ip) is { } m && m.Name.Contains(lines) ? src.Of(m, h.Ip) : null), l1, n);
            return 0;
        }
        Print("by thread", By(h => "thread " + h.Thread), cy, 8);
        Print("by method, the most cycles first", By(h => Where(h.Ip)), cy, n);
        if (l1 >= 0)
            Print("by method, the most L1 misses first", By(h => Where(h.Ip)), l1, n);
        if (deep >= 0)
            Print("by method, the most deep misses first", By(h => Where(h.Ip)), deep, n);
        return 0;
    }
}

/// <summary>An address's source line, from the method's map and its module's pdb.</summary>
sealed class Lines
{
    readonly Dictionary<string, MetadataReader?> pdbs = [];

    public string Of(Recording.Method m, ulong ip)
    {
        int at = (int)(ip - m.At), il = -1, best = -1;
        for (int i = 0; i < m.Native.Length; i++)
            if (m.Native[i] <= at && m.Native[i] >= best && m.Il[i] >= 0)
                (best, il) = (m.Native[i], m.Il[i]);
        if (!pdbs.TryGetValue(m.Module, out var r))
        {
            string path = Path.ChangeExtension(m.Module, ".pdb");
            pdbs[m.Module] = r = File.Exists(path) ? MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(path)).GetMetadataReader() : null;
        }
        if (r == null || il < 0)
            return m.Name + " ?";
        var info = r.GetMethodDebugInformation(MetadataTokens.MethodDebugInformationHandle(m.Token & 0xFFFFFF));
        string line = "?";
        foreach (var p in info.GetSequencePoints())
            if (p.Offset <= il && !p.IsHidden)
                line = $"{Path.GetFileName(r.GetString(r.GetDocument(p.Document).Name))}:{p.StartLine}";
        return line;
    }
}

/// <summary>Memory of known sizes read a cache line at a time in a random order, each read waiting for the last: what a
/// counter counts shows in which size it starts at. Each size is a method of its own in the report.</summary>
static class Chaser
{
    public static void Run()
    {
        Chase("L1, 24 KiB", 24, Walk_L1_24K);
        Chase("L2, 512 KiB", 512, Walk_L2_512K);
        Chase("L3, 16 MiB", 16 << 10, Walk_L3_16M);
        Chase("memory, 1 GiB", 1 << 20, Walk_memory_1G);
    }

    static void Chase(string name, int kib, Func<int[], int, int> walk)
    {
        int n = kib * 1024 / 64;
        var next = new int[n * 16];
        var order = Enumerable.Range(0, n).ToArray();
        new Random(1).Shuffle(order);
        for (int i = 0; i < n; i++)
            next[order[i] * 16] = order[(i + 1) % n] * 16;
        long reads = 0;
        int at = 0;
        var t = Stopwatch.StartNew();
        while (t.Elapsed.TotalSeconds < 4)
        {
            at = walk(next, at);
            reads += 1_000_000;
        }
        Console.WriteLine($"{name}: {reads / 1e6:F0} M reads, {t.Elapsed.TotalSeconds * 1e9 / reads:F1} ns each ({at})");
    }

    // one method a size, so the report tells them apart
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    static int Walk_L1_24K(int[] next, int at)
    {
        for (int i = 0; i < 1_000_000; i++)
            at = next[at];
        return at;
    }

    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    static int Walk_L2_512K(int[] next, int at)
    {
        for (int i = 0; i < 1_000_000; i++)
            at = next[at];
        return at;
    }

    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    static int Walk_L3_16M(int[] next, int at)
    {
        for (int i = 0; i < 1_000_000; i++)
            at = next[at];
        return at;
    }

    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    static int Walk_memory_1G(int[] next, int at)
    {
        for (int i = 0; i < 1_000_000; i++)
            at = next[at];
        return at;
    }
}
