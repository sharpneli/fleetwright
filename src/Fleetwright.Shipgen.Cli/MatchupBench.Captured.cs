using System.Diagnostics;
using Fleetwright.Sim;
using Fleetwright.Sim.Ai;
using Fleetwright.Sim.Ai.Knowledge;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;
using Fleetwright.Sim.Missions;
using Fleetwright.Sim.Ships;

namespace Fleetwright.Shipgen.Cli;

/// <summary><c>shipgen matchup --capture FILE [SCENARIO]</c> and <c>shipgen matchup --captured FILE</c>: the matchup's cost
/// on the sides a real battle asks it about (damaged ships an entry each, so wide), and a hash of every bit it answers,
/// so a change of layout is proved to change nothing.</summary>
static partial class MatchupBench
{
    sealed record Case(double Share, double OpenM, MatchupLight Light, MatchupEntry[] A, MatchupEntry[] B);

    /// <summary>Plays the scenario with the AI on every side and keeps, every <paramref name="everyMin"/> game minutes, each
    /// top unit against the enemy its navy holds round it, and each side's fleet against all the enemy's; thinned evenly to
    /// <paramref name="keep"/> cases. A loadout given a ship isn't kept (her design's is used).</summary>
    public static int Capture(string file, string scenario, string settingsPath, string landPath, string designsPath, double hours, double everyMin,
        int keep, double maxWallS)
    {
        var settings = SimSettings.Load(settingsPath);
        var s = Scenario.Load(scenario, [Path.Combine(designsPath, "..", "..", "Content", "Scenarios")]);
        var shore = Shore.Build(Land.Load(landPath));
        using var registry = new ShipClassRegistry(0);
        var ids = ScenarioLoader.RequestClasses(s, registry, [designsPath]);
        registry.WaitAll();
        var names = new Dictionary<ShipClass, string>(ReferenceEqualityComparer.Instance);
        foreach (var (name, id) in ids)
            if (registry.Get(id) is { } c)
                names.TryAdd(c, name);
        using var workers = new Workers(Workers.HeadlessCount, 250, 0);
        var (w, ai, start) = ScenarioPlay.Begin(s, s.Seed, settings, registry, ids, shore, workers, 1);
        var lines = new List<string>();
        MatchupSide own = new(), enemy = new();
        var wall = Stopwatch.StartNew();
        for (int minute = 1; minute <= hours * 60 && wall.Elapsed.TotalSeconds < maxWallS; minute++)
        {
            double want = w.Encounters.Count > 0 ? 1 : 1000;
            if (w.Speed != want)
                w.Apply(Command.SetSpeed(want));
            w.AdvanceTo(w.Time + 60_000);
            if (minute % everyMin != 0)
                continue;
            var store = w.Ships.Store;
            ai.Judge.Matchups.Warm(w);
            for (int k = 0; k < w.Groups.Count; k++)
            {
                var g = w.Groups[k];
                if (g.Parent != 0 || store.SlotOf(w.Groups.GuideShip(g)) is not (int gs and >= 0))
                    continue;
                var guide = store[gs];
                own.Clear();
                enemy.Clear();
                ai.Judge.AddMembers(w, g, own);
                ai.Judge.AddNear(w, guide.Side, guide.Position, settings.FightCompareM, enemy);
                double near = double.MaxValue;
                for (int j = 0; j < store.Slots; j++)
                    if (store.IsAlive(j) && store[j].Side != guide.Side)
                        near = Math.Min(near, Earth.Distance(store[j].Position, guide.Position));
                var weather = w.Weather.At(guide.Position, w.Time);
                Keep(guide.Side, near, new MatchupLight(weather.VisibilityM, NightLight.At(guide.Position, w.Time, weather.Cloud, settings).SkyCdM2));
            }
            for (byte side = 0; side < s.Sides.Length; side++)   // and the fleets whole, as the force measures take them
            {
                own.Clear();
                enemy.Clear();
                for (int j = 0; j < store.Slots; j++)
                    if (store.IsAlive(j))
                        (store[j].Side == side ? own : enemy).AddOwn(w, ai.Judge.Matchups, j);
                Keep(side, 0, MatchupLight.Day);
            }

            void Keep(byte side, double openM, MatchupLight light)
            {
                if (own.Count == 0 || enemy.Count == 0)
                    return;
                double share = ai.Doctrine.OfGroup(null, side, DoctrineField.RangeShare);
                lines.Add(string.Create(Inv, $"{share:R} {openM:R} {light.VisibilityM:R} {light.SkyCdM2:R}|{Entries(own)}|{Entries(enemy)}"));
            }
        }
        string Entries(MatchupSide side) => string.Join(' ', side.Entries.ToArray().Select(e => string.Create(Inv,
            $"{names[e.Profile.Class]}:{e.Count:R}:{e.MainGuns:R}:{e.OtherGuns:R}:{e.MainRounds:R}:{e.OtherRounds:R}:{e.TorpedoesLeft:R}:{e.Speed:R}:{e.Toughness:R}")));
        var kept = Enumerable.Range(0, Math.Min(keep, lines.Count)).Select(i => lines[(int)((long)i * lines.Count / Math.Min(keep, lines.Count))]).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        File.WriteAllLines(file, [$"# {Path.GetFileName(scenario)}, seed {s.Seed}, to {w.Time}: {kept.Count} of {lines.Count} matchups; share openM visibilityM skyCdM2|A|B, an entry DESIGN:count:mainGuns:otherGuns:mainRounds:otherRounds:torpedoes:speed:toughness", .. kept]);
        Console.WriteLine($"{kept.Count} of {lines.Count} matchups to {w.Time} in {wall.Elapsed.TotalSeconds:0} s -> {file}");
        return 0;
    }

    public static int Captured(string file, string settingsPath, Func<string, Design> load, double seconds, string? answers)
    {
        var s = SimSettings.Load(settingsPath);
        var tables = new Dictionary<BallisticKey, BallisticTable>();
        BallisticTable Table(BallisticKey k) => tables.TryGetValue(k, out var t) ? t : tables[k] = new BallisticTable(k);
        var text = File.ReadLines(file).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('|')).ToList();
        var designs = text.SelectMany(l => (l[1] + " " + l[2]).Split(' ')).Select(e => e[..e.IndexOf(':')]).Distinct().Order(StringComparer.Ordinal).ToList();
        var classes = designs.AsParallel().AsOrdered().Select(n => ShipClassCompiler.Compile(ShipDesign.Build(load(n)))).ToList();
        var profiles = designs.Select((n, i) => (n, p: new MatchupProfile(classes[i], Table, s))).ToDictionary(x => x.n, x => x.p);
        MatchupEntry[] Side(string list) => [.. list.Split(' ').Select(item =>
        {
            var f = item.Split(':');
            double V(int i) => double.Parse(f[i], Inv);
            return new MatchupEntry(profiles[f[0]], V(1), V(2), V(3), V(4), V(5), V(6), V(7), V(8));
        })];
        var cases = text.Select(l =>
        {
            var h = l[0].Split(' ').Select(x => double.Parse(x, Inv)).ToArray();
            return new Case(h[0], h[1], new MatchupLight(h[2], h[3]), Side(l[1]), Side(l[2]));
        }).ToArray();

        var results = new MatchupResult[cases.Length];
        void Judge(int i) => results[i] = Matchup.Judge(cases[i].A, cases[i].B, cases[i].Share, cases[i].Share, s, cases[i].Light, cases[i].OpenM);
        void Held(int i) => Matchup.Judge(cases[i].A, cases[i].B, cases[i].Share, cases[i].Share, s, cases[i].Light, cases[i].OpenM, 0, results[i].BandA, results[i].BandB);
        void Gunfights(int i)
        {
            Span<MatchupTerms> fights = stackalloc MatchupTerms[4];   // as the force measures ask it
            Matchup.Engage(cases[i].A, cases[i].B, [4000, 8000, 12_000, 16_000], MatchupStyle.Gunfight, s, fights);
        }
        // every bit of the answers
        var hash = new StateHash();
        var all = new List<double>();
        void Answer(double v)
        {
            hash.Add(v);
            all.Add(v);
        }
        for (int i = 0; i < cases.Length; i++)
        {
            Judge(i);
            var c = cases[i];
            Add(results[i]);
            Add(Matchup.Judge(c.A, c.B, c.Share, c.Share, s, c.Light, c.OpenM, 0, results[i].BandA, results[i].BandB));
            for (int k = 1; k <= 4; k++)
                for (int style = 0; style < 4; style++)
                    Terms(Matchup.Engage(c.A, c.B, 4000 * k, (MatchupStyle)style, s, style > 1 ? c.Light : null));
            Answer(Matchup.Threat(c.A, c.B, 8000, s.WantedThreatMin, 1, s));
            Answer(Matchup.LetBeM(c.A, c.B[0], 0.01, 0.0001, true, 20_000, s));
        }
        void Add(MatchupResult r)
        {
            foreach (double v in new[] { r.Confidence, r.SpeedA, r.SpeedB, r.BandA, r.BandB })
                Answer(v);
            Terms(r.Terms);
        }
        void Terms(MatchupTerms t)
        {
            foreach (double v in new[] { t.RangeM, t.AttackA, t.AttackB, t.Minutes, t.GunsOnB, t.TorpedoesOnB, t.GunsOnA, t.TorpedoesOnA, t.RunInLost, t.LostA,
                t.LostB, t.AttackTakenT, t.AttackLostT })
                Answer(v);
            Answer((int)t.Style);
            Answer(t.AttackersA);
            Answer(t.AttackersB);
        }
        if (answers != null)
            File.WriteAllLines(answers, all.Select(v => v.ToString("R", Inv)));   // to set beside another build's, number by number
        int[] Sorted(Func<Case, int> of) => [.. cases.Select(of).Order()];
        var (na, nb) = (Sorted(c => c.A.Length), Sorted(c => c.B.Length));
        Console.WriteLine(string.Format(Inv, "{0} matchups, {1} classes; entries a side: A median {2}, most {3}; B median {4}, most {5}", cases.Length, profiles.Count,
            na[na.Length / 2], na[^1], nb[nb.Length / 2], nb[^1]));
        Console.WriteLine($"every answer's bits: {hash.Value:x16}");
        Time("a judgement, bands thought out", Judge);
        Time("a judgement at bands held", Held);
        Time("a gunfight at four ranges", Gunfights);
        return 0;

        // whole passes over the cases, the best and the median pass (the machine's own noise out of the best)
        void Time(string what, Action<int> run)
        {
            var passes = new List<double>();
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < seconds || passes.Count < 5)
            {
                long t0 = Stopwatch.GetTimestamp();
                for (int i = 0; i < cases.Length; i++)
                    run(i);
                passes.Add(Stopwatch.GetElapsedTime(t0).TotalMicroseconds / cases.Length);
            }
            passes.Sort();
            Console.WriteLine(string.Format(Inv, "  {0,-32} {1,8:0.00} µs best, {2,8:0.00} median ({3} passes)", what, passes[0], passes[passes.Count / 2], passes.Count));
        }
    }
}
