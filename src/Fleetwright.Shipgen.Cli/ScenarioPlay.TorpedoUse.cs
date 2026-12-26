using Fleetwright.Sim;
using Fleetwright.Sim.Ai;
using Fleetwright.Sim.Ai.Captains;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;

namespace Fleetwright.Shipgen.Cli;

static partial class ScenarioPlay
{
    /// <summary><c>--torpedo-use</c> (docs/battle/torpedo-use.md TU0): every spread fired, by why it was fired (the captain's
    /// path, and for an attack who ordered it), what she fired at against what she is, whether the matchup has her
    /// torpedoes as the better weapon against the target, and whether such a target was near when she fired at another;
    /// the hits each spread made. TU_CSV=FILE appends a line a spread, for the panel's totals.</summary>
    public static bool TorpedoUse;

    sealed class TorpedoUseTally
    {
        sealed class Spread
        {
            public string Scenario = "", Why = "", Task = "";
            public ulong Seed;
            public ShipType Shooter, Target;
            public double TargetT, RangeM, Chance, Better, Forecast;
            public bool Night, BetterNear;
            public int Count, Hits, Others, Aimed;
            // TU6: the setting it ran on (fast or slow), its range, how much of it the run needs with the target going on as
            // she is (over 1: out of its reach), and as she'd turn away; what came of its torpedoes: ran out with the target
            // still ahead of them (and by how far, the last's), ran past her, failed
            public bool Fast;
            public double SetKn, SetRangeM, RunShare = double.NaN, AwayShare = double.NaN, TargetKn, SlowShare = double.NaN, ShortM = double.NaN;
            public int Short, Past, Failed;
            // and what her navy's picture held of the target: the range, her speed, how fast she comes (with the truth's), the
            // range's sigma, how long held, m, kn, s; the matchup's forecast on that speed and range
            public double EstRangeM = double.NaN, EstKn = double.NaN, EstClosingKn = double.NaN, ClosingKn = double.NaN, RangeSigmaM = double.NaN, SpeedSigmaKn = double.NaN,
                HeldS = double.NaN, UnseenS = double.NaN, EstForecast = double.NaN;
        }

        readonly Dictionary<(ulong, long), Spread> running = [];   // by a torpedo's serial

        readonly List<Spread> spreads = [];
        readonly Dictionary<(ulong, int, int), Spread> last = [];
        CombatLog? log;
        long read, missed;
        ulong seed;
        public string Scenario = "";

        public void Hook(World w, AiSystem ai, ulong seed)
        {
            this.seed = seed;
            (log, read) = (w.CombatLog, w.CombatLog.Written);
            var prev = w.Torpedoes.Launched;
            w.Torpedoes.Launched = world =>
            {
                prev?.Invoke(world);
                ref readonly var e = ref world.CombatLog.Newest(0);
                if (e.Kind == CombatEvent.Torpedoes)
                    Fired(world, ai, e);
            };
            var over = w.Torpedoes.Over;
            w.Torpedoes.Over = (world, i) =>
            {
                over?.Invoke(world, i);
                Over(world, world.Torpedoes[i]);
            };
        }

        void Fired(World w, AiSystem ai, in CombatEntry e)
        {
            var store = w.Ships.Store;
            if (store.SlotOf(e.Shooter) is not (int ss and >= 0) || store.SlotOf(e.Target) is not (int ts and >= 0))
                return;
            var sh = store[ss];
            var tg = store[ts];
            var (why, chance) = ai.Captains.LaunchOf(e.Shooter);
            string by = why.ToString();
            if (why == TorpedoWhy.Signal && w.Groups.Of(e.Shooter) is { } g)
                by = ai.Admirals.AttackOrderedOf(g.GroupId) ? $"Signal: {(ai.Admirals.LongShotsOf(g.GroupId) ? "long shots" : "ordered")} ({ai.Admirals.Of(g.GroupId).Whose})" : "Signal: by doctrine";
            else if (why == TorpedoWhy.OrderedAttack)
                by = $"OrderedAttack ({ai.Captains.Of(e.Shooter).Whose})";
            string task = "alone";
            if (w.Groups.Of(e.Shooter) is { } sq)
            {
                var k = ai.Tasks.Of(Unit.Group(sq.GroupId)).Kind;
                var tk = w.Groups.UnitOf(e.Shooter) is { } top && top.GroupId != sq.GroupId ? ai.Tasks.Of(Unit.Group(top.GroupId)).Kind : k;
                task = k == tk ? k.ToString() : $"{k} in {tk}";
            }
            var pic = w.Sightings.Of(sh.Side);
            var profile = ai.Judge.Matchups.Profile(w, store.Combat.Loadout(ss));
            double better = pic != null && pic.IndexOf(e.Target) is int ci and >= 0 ? ai.Judge.AttackerShare(w, pic[ci], profile, sh.Side, theyAttack: false) : double.NaN;
            bool near = false;
            if (pic != null && !(better >= 0.5))
                for (int i = 0; i < pic.Count && !near; i++)
                    near = pic[i].Foe && !pic[i].Out && pic[i].Entity != e.Target && (pic[i].Position - sh.Position).Length <= w.Settings.FightCompareM &&
                           ai.Judge.AttackerShare(w, pic[i], profile, sh.Side, theyAttack: false) >= 0.5;
            bool night = Light.SunElevationDeg(sh.Position, w.Time) < -6;
            double range = (tg.Position - sh.Position).Length;
            // the matchup's forecast a torpedo (docs/battle/balance.md P11), on the setting she'd fire at will on
            double forecast = profile.TubesBearing > 0 || sh.Handling.Class.Launchers.Length > 0
                ? Matchup.TorpedoHit(profile.Torpedo, range, tg.Speed, tg.Handling.Class.Motion.LengthM, w.Settings, w.Settings.TorpedoFireShare, slow: !night) : double.NaN;
            var sp = new Spread
            {
                Scenario = Scenario, Seed = seed, Why = by, Task = task, Shooter = w.Types.Of(sh.Handling.Class), Target = w.Types.Of(tg.Handling.Class),
                TargetT = tg.Handling.Class.Motion.FullDisplacementT, RangeM = range, Chance = chance, Better = better, Forecast = forecast,
                Night = night, BetterNear = near, Count = e.Count, Aimed = e.Target,
            };
            spreads.Add(sp);
            last[(seed, e.Shooter, e.Battery)] = sp;
            var los = (sh.Position - tg.Position).Normalized();
            sp.ClosingKn = Vec3d.Dot(tg.Forward * tg.Speed, los) / Handling.MsPerKnot;
            if (pic != null && pic.IndexOf(e.Target) is int ki and >= 0)
            {
                var (q, u, cov) = pic.EstimateAt(ki, w.Time.Ms, w.Settings);
                var to = sh.Position - q;
                var n = to.Normalized();
                double ue = Vec3d.Dot(n, Earth.East(q)), un = Vec3d.Dot(n, Earth.North(q));
                (sp.EstRangeM, sp.EstKn, sp.EstClosingKn) = (to.Length, u.Length / Handling.MsPerKnot, Vec3d.Dot(u, n) / Handling.MsPerKnot);
                sp.RangeSigmaM = Math.Sqrt(Math.Max(ue * ue * cov.Ee + 2 * ue * un * cov.En + un * un * cov.Nn, 0));
                sp.SpeedSigmaKn = Math.Sqrt((cov.VeVe + cov.VnVn) / 2) / Handling.MsPerKnot;
                (sp.HeldS, sp.UnseenS) = ((w.Time.Ms - pic[ki].FirstMs) / 1000.0, (w.Time.Ms - pic[ki].SeenMs) / 1000.0);
                sp.EstForecast = Matchup.TorpedoHit(profile.Torpedo, sp.EstRangeM, u.Length, tg.Handling.Class.Motion.LengthM, w.Settings, w.Settings.TorpedoFireShare, slow: !night);
            }
            // the setting they went on (TU6)
            var sys = w.Torpedoes;
            for (int i = 0; i < sys.Slots; i++)
            {
                ref readonly var t = ref sys[i];
                if (!t.Alive || t.LaunchMs != w.Time.Ms || t.Shooter != e.Shooter || t.Launcher != e.Battery)
                    continue;
                running[(seed, t.Serial)] = sp;
                ref readonly var row = ref sh.Handling.Class.Torpedoes[t.Row];
                double fast = row.FastKn * Handling.MsPerKnot, slow = row.SlowKn * Handling.MsPerKnot;
                sp.Fast = Math.Abs(t.SpeedMs - fast) < 1e-6;
                (sp.SetKn, sp.SetRangeM, sp.TargetKn) = (t.SpeedMs / Handling.MsPerKnot, sp.Fast ? row.FastRangeM : row.SlowRangeM, tg.Speed / Handling.MsPerKnot);
                var v = tg.Forward * tg.Speed;
                if (TorpedoAim.Intercept(sh.Position, tg.Position, v, t.SpeedMs, out _, out double run))
                    sp.RunShare = run / sp.SetRangeM;
                if (TorpedoAim.Intercept(sh.Position, tg.Position, v, slow, out _, out double sr))
                    sp.SlowShare = sr / row.SlowRangeM;
                if (t.SpeedMs > tg.Speed)
                    sp.AwayShare = range * t.SpeedMs / (t.SpeedMs - tg.Speed) / sp.SetRangeM;
            }
        }

        void Over(World w, in TorpedoSystem.Torpedo t)
        {
            if (!running.Remove((seed, t.Serial), out var sp) || t.Hit >= 0)
                return;
            if (t.Failed)
            {
                sp.Failed++;
                return;
            }
            var store = w.Ships.Store;
            if (store.SlotOf(sp.Aimed) is not (int ts and >= 0))
                return;   // gone before it got there
            var (p, f, _) = TorpedoSystem.Where(t, w.Time.Ms);
            double ahead = Vec3d.Dot(store[ts].Position - p, f);
            if (ahead > store[ts].Handling.Class.Length / 2)
                (sp.Short, sp.ShortM) = (sp.Short + 1, ahead);
            else
                sp.Past++;
        }

        /// <summary>The torpedo hits since the last look, each put to its launcher's last spread (a game minute's lines).</summary>
        public void Sample()
        {
            if (log == null)
                return;
            missed += Math.Max(log.Written - read - log.Count, 0);
            long fresh = Math.Min(log.Written - read, log.Count);
            for (long i = fresh - 1; i >= 0; i--)
            {
                ref readonly var e = ref log.Newest((int)i);
                if (e.Kind == CombatEvent.Hit && e.Source == HitSource.Torpedo && last.TryGetValue((seed, e.Shooter, e.Battery), out var sp))
                {
                    if (e.Target == sp.Aimed)
                        sp.Hits++;
                    else
                        sp.Others++;
                }
            }
            read = log.Written;
        }

        public void Print()
        {
            Console.WriteLine();
            Console.WriteLine($"torpedo use (docs/battle/torpedo-use.md TU0), every seed: {spreads.Count} spreads, {spreads.Sum(x => x.Count)} torpedoes" +
                              (missed > 0 ? $" ({missed} log lines missed: hits among them uncounted)" : ""));
            Console.WriteLine("  better: the matchup has her torpedoes the better weapon against the target (share of spreads); near: fired at a target they " +
                              "weren't, with one they were in sight within the fight's reach");
            Table("by why it was fired and what at", x => $"{x.Why,-34} at {x.Target,-9}");
            Table("by the shooter's task and what at", x => $"{x.Task,-34} at {x.Target,-9}");
            Table("by day or night, the shooter and what at", x => $"{(x.Night ? "night" : "day"),-5} {x.Shooter,-9} {"",-19} at {x.Target,-9}");
            Reach("by the setting and the share of its range the run needs, she going on as she is (TU6)", x => x.RunShare);
            Reach("by the setting and the share it needs if she turns away as they're fired", x => x.AwayShare);
            Csv();
        }

        /// <summary>What came of the torpedoes by how near the end of their range they were asked to run: hits, and those that
        /// ran out with their target still ahead.</summary>
        void Reach(string title, Func<Spread, double> share)
        {
            double[] edges = [0.25, 0.5, 0.7, 0.8, 0.9, 1.0];
            Console.WriteLine($"  {title}:");
            Console.WriteLine($"    {"",-24} {"torps",6} {"hits",5} {"hit %",6} {"+oth",5} {"short",6} {"by m",6} {"past",6} {"fcst",6} {"km",5}");
            foreach (bool night in new[] { false, true })
                foreach (bool fast in new[] { true, false })
                    for (int b = 0; b <= edges.Length; b++)
                    {
                        var xs = spreads.Where(x => x.Night == night && x.Fast == fast && edges.Count(e => !(share(x) < e)) == b).ToList();
                        if (xs.Count == 0)
                            continue;
                        int n = xs.Sum(x => x.Count), h = xs.Sum(x => x.Hits);
                        string band = b == 0 ? $"under {edges[0]:0.00}" : b == edges.Length ? $"{edges[^1]:0.00} and over" : $"{edges[b - 1]:0.00}-{edges[b]:0.00}";
                        Console.WriteLine($"    {(night ? "night" : "day"),-5} {(fast ? "fast" : "slow")} {band,-13} {n,6} {h,5} {100.0 * h / Math.Max(n, 1),5:0.0}% {xs.Sum(x => x.Others),5} " +
                                          $"{100.0 * xs.Sum(x => x.Short) / n,5:0}% {Med(xs.Select(x => x.ShortM)),6:0} {100.0 * xs.Sum(x => x.Past) / n,5:0}% " +
                                          $"{100 * xs.Sum(x => x.Forecast * x.Count) / n,5:0.0}% {Med(xs.Select(x => x.RangeM)) / 1000,5:0.0}");
                    }
        }

        void Table(string title, Func<Spread, string> key)
        {
            Console.WriteLine($"  {title}:");
            Console.WriteLine($"    {"",-47} {"spreads",7} {"torps",6} {"hits",5} {"hit %",6} {"+oth",5} {"chance",6} {"km",5} {"better",6} {"near",5}");
            foreach (var g in spreads.GroupBy(key).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                int n = g.Sum(x => x.Count), h = g.Sum(x => x.Hits);
                Console.WriteLine($"    {g.Key,-47} {g.Count(),7} {n,6} {h,5} {100.0 * h / Math.Max(n, 1),5:0.0}% {g.Sum(x => x.Others),5} " +
                                  $"{Med(g.Select(x => x.Chance)),6:0.00} {Med(g.Select(x => x.RangeM)) / 1000,5:0.0} " +
                                  $"{100.0 * g.Count(x => x.Better >= 0.5) / g.Count(),5:0}% {100.0 * g.Count(x => x.BetterNear) / g.Count(),4:0}%");
            }
        }

        static double Med(IEnumerable<double> xs)
        {
            var l = xs.Where(double.IsFinite).OrderBy(x => x).ToList();
            return l.Count == 0 ? double.NaN : l[l.Count / 2];
        }

        void Csv()
        {
            if (Environment.GetEnvironmentVariable("TU_CSV") is not { Length: > 0 } path)
                return;
            bool fresh = !File.Exists(path);
            using var f = new StreamWriter(path, append: true);
            if (fresh)
                f.WriteLine("scenario,seed,why,task,night,shooter,target,target_t,range_m,chance,better,better_near,count,hits,others,forecast,fast,set_kn,set_range_m,run_share,away_share,slow_share,target_kn,short,short_m,past,failed,est_range,est_kn,est_closing,closing,range_sigma,held_s,unseen_s,est_forecast,speed_sigma");
            foreach (var x in spreads)
                f.WriteLine(string.Join(",", x.Scenario, x.Seed, x.Why, x.Task, x.Night ? 1 : 0, x.Shooter, x.Target, Math.Round(x.TargetT), Math.Round(x.RangeM),
                    Math.Round(x.Chance, 3), Math.Round(x.Better, 2), x.BetterNear ? 1 : 0, x.Count, x.Hits, x.Others, Math.Round(x.Forecast, 4),
                    x.Fast ? 1 : 0, Math.Round(x.SetKn, 1), Math.Round(x.SetRangeM), Math.Round(x.RunShare, 3), Math.Round(x.AwayShare, 3), Math.Round(x.SlowShare, 3),
                    Math.Round(x.TargetKn, 1), x.Short, Math.Round(x.ShortM), x.Past, x.Failed,
                    Math.Round(x.EstRangeM), Math.Round(x.EstKn, 1), Math.Round(x.EstClosingKn, 1), Math.Round(x.ClosingKn, 1), Math.Round(x.RangeSigmaM), Math.Round(x.HeldS), Math.Round(x.UnseenS),
                    Math.Round(x.EstForecast, 4), Math.Round(x.SpeedSigmaKn, 1)).Replace("NaN", ""));
        }
    }
}
