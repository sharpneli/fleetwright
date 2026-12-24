using System.Numerics;
using Fleetwright.Map.Flashes;
using Fleetwright.Map.Magazines;
using Fleetwright.Sim;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;
using Fleetwright.Sim.Ships;

namespace Fleetwright.Map.Fires;

/// <summary>The fires that show from outside, in the world view (docs/visuals/hits-and-fires.md I4; decision 3: for every
/// ship, only what shows), each frame from the snapshot's fires (<see cref="ShipsView.ShowAt"/>) on her pose now, so they
/// ride with her:
/// <list type="bullet">
/// <item><b>the flames</b>: one volume over the fire's opening or deck (<see cref="MagazineRenderer.AddFire"/>), standing Heskestad's height L = 0.235 Q^0.4 − 1.02 D (Q in kW over D m: 5 MW over 4 m, 3 m; 20 MW over 6 m, 7 m) up
/// the screen through the effects camera, puffing at a pool fire's 1.5/√D Hz, leaning downwind in the apparent wind (her
/// own way through the air in it), white-yellow at the root and orange-red at the tips;</item>
/// <item><b>charges burning</b>: a brighter, taller flare over the fire, by their own MW;</item>
/// <item><b>the light</b>: a warm point light at each, into the fires' own pool (decision 5), the eight lighting most of
/// what's seen kept.</item>
/// </list>
/// The fires burn on the sea's clock (decision 8): their flicker's clock is the sea's. Nothing allocates.</summary>
public static class FireEffects
{
    public static void Build(in MapView view, Snapshot s, long drawMs, double world, double clock, Func<int, ShipClass?> classOf,
        MagazineRenderer bodies, FlashLights lights, SmokeBook? smoke = null, SmokeTrails? trails = null)
    {
        if (!FireLook.On || world <= 0 || !bodies.Ready)
            return;
        var up0 = (-view.Forward).Normalized();
        lights.Centre(up0 * Earth.Radius);
        double span = view.MetresPerPixel * Math.Max(view.Width, view.Height);
        foreach (var v in (ReadOnlySpan<ShipsView>)[s.Ships, s.Sighted])
            for (int k = 0; k < v.Count; k++)
            {
                if (v.ShowCount[k] == 0 || classOf(v.Class[k]) is not { } c)
                    continue;
                var (p, f) = v.PoseAt(k, drawMs);
                if (!view.Project(p, out double px, out double py))
                    continue;
                double reach = (c.Length + 60) / view.MetresPerPixel;
                if (px < -reach || py < -reach || px > view.Width + reach || py > view.Height + reach)
                    continue;
                var up = p.Normalized();
                var stbd = Vec3d.Cross(f, up).Normalized();
                // the apparent wind: the true wind less her own way, east and north
                var wind = Earth.Forward(p, (s.Weather.WindFromDeg + 180) % 360) * s.Weather.WindMs - f * v.Speed[k];
                var windPlan = new Vector2((float)Vec3d.Dot(wind, view.Right), (float)Vec3d.Dot(wind, view.Up));
                for (int j = v.ShowStart[k]; j < v.ShowStart[k] + v.ShowCount[k]; j++)
                {
                    if (!Wreck.Shows(c, v, k, v.ShowAt[j], drawMs))
                        continue;   // gone under with her, or with the end that came off (docs/visuals/destruction.md)
                    Fire(view, v, j, p, f, stbd, c.Vertical.Waterline, windPlan, world, clock, bodies, lights, span, v.Entity[k], ChargesLeft(v, k, drawMs));
                    if (smoke != null && trails != null && (FireLook.Parts & 4) != 0)
                        Smoke(v, j, p, f, stbd, c.Vertical.Waterline, wind.Length, SmokeAir.Of(s.Weather), v.Speed[k], drawMs / 1000.0, smoke, trails, v.Entity[k],
                            ChargesLeft(v, k, drawMs));
                }
            }
        lights.Finish(view);
    }

    /// <summary>How long burning charges go on once she's lost, s [EST: a gun's ready-use stack, a cordite charge burning in
    /// seconds]. The sim stops stepping a ship when she's lost (her fires stay as they were: nothing in the battle reads them),
    /// so a charges' flare would stand as it was until she's gone; here what burns fast burns out (docs/visuals/destruction.md).
    /// The space's own fire burns on, as a wreck's did, until its opening goes under.</summary>
    public const double ChargesOutS = 15;

    /// <summary>The share of her charges' flare still burning: all of it afloat; dying away from her loss.</summary>
    static double ChargesLeft(ShipsView v, int k, long drawMs) =>
        v.Loss[k] == LossKind.None ? 1 : Math.Exp(-Math.Max(drawMs - v.LossMs[k], 0) / 1000.0 / ChargesOutS);

    static void Fire(in MapView view, ShipsView v, int j, Vec3d p, Vec3d f, Vec3d stbd, double wl, Vector2 wind, double world, double clock,
        MagazineRenderer bodies, FlashLights lights, double span, int entity, double chargesLeft)
    {
        var at = v.ShowAt[j];
        double z = at.Z - wl, d = Math.Max(v.ShowWidthM[j], 0.5), q = Math.Max(v.ShowMW[j], 0), qc = Math.Max(v.ShowChargesMW[j], 0) * chargesLeft;
        var sea = p + f * at.X + stbd * at.Y;
        double l = MagazineBlast.Heskestad(q * 1000, d) * FireLook.Height;
        // a fire too small to stand a flame over its opening still shows its glow there
        l = Math.Max(l, 0.4 * d);
        uint seed = (uint)entity * 2654435761u ^ (uint)v.ShowSpace[j] * 40503u;
        double hz = 1.5 / Math.Sqrt(d), k = Effects.K;
        double ws = wind.Length(), lean = FireLook.Lean * ws / (ws + 4);
        var leanWay = ws > 1e-3 ? wind / (float)ws : Vector2.Zero;
        var (east, north) = (view.Right, view.Up);
        double minR = 0.8 * view.MetresPerPixel;
        double black = v.ShowPhase[j] is BurnPhase.Developed or BurnPhase.Decay ? 1 : 0.35;
        // the whole fire puffs a little; its tongues are the shader's
        double puff = 1 - FireLook.Puff * (0.5 + 0.5 * Math.Sin(2 * Math.PI * hz * clock + 2 * Math.PI * U(seed, 2)));
        if ((FireLook.Parts & 1) != 0)
        {
            double len = l * puff;
            var tip = leanWay * (float)(lean * len) + new Vector2(0, (float)(k * len * Math.Sqrt(Math.Max(1 - lean * lean, 0))));
            bodies.AddFire(view, sea + up(sea) * z, tip, Math.Max(0.5 * d, minR), 0.95, 0.4, len, black, FireLook.Soot, world, clock, (seed & 0xffff) / 65536f);
        }
        double lc = 0;
        if (qc > 0 && (FireLook.Parts & 1) != 0)
        {
            // the charges' flare: their own fire over the space's, hotter
            lc = MagazineBlast.Heskestad((q + qc) * 1000, d) * FireLook.Height * FireLook.Flare;
            double flick = 0.85 + 0.15 * Math.Sin(2 * Math.PI * 3 * hz * clock);
            var tip = leanWay * (float)(0.5 * lean * lc) + new Vector2(0, (float)(k * lc * flick));
            bodies.AddFire(view, sea + up(sea) * z, tip, Math.Max(0.35 * d, minR), 1, 0.7, lc * flick, 0.2, 0.3, world, 1.6 * clock, (seed >> 7 & 0xffff) / 65536f);
        }
        if ((FireLook.Parts & 2) != 0)
        {
            double h = Math.Max(l, lc);
            double kel = qc > 0 ? FireLook.Kelvin + 400 : FireLook.Kelvin;
            lights.AddFire(sea + up(sea) * (z + 0.5 * h), bodies.Light(kel, d * h, FireLook.LightShare), FlashPhotometry.Chroma(qc > 0 ? FireLook.Hue + 200 : FireLook.Hue), Math.Max(d, h) / 2,
                span);
        }

        static Vec3d up(Vec3d x) => x.Normalized();
    }

    /// <summary>A fire's smoke (I5), a trail of puffs on the gun smoke's book (<see cref="SmokeTrails"/>), from inside
    /// its flames:
    /// <list type="bullet">
    /// <item>its smoke, rise and flames from the field's source (<see cref="SmokeSources.Fire"/>, docs/battle/smoke.md Z4:
    /// one implementation), times <see cref="FireLook.SmokeGain"/>: a growing fire's soot in a dark grey, a developed
    /// one's near black, burning charges a yellow-brown [EST, gaps 1 and 3];</item>
    /// <item>steam while water is on it: the water it boils (the hoses' flow times its boil share) as water fog, white,
    /// evaporating over <see cref="FireLook.SteamS"/> [EST]: the drawing's alone (gone in seconds, the field leaves it
    /// out).</item>
    /// </list></summary>
    static void Smoke(ShipsView v, int j, Vec3d p, Vec3d f, Vec3d stbd, double wl, double windMs, in SmokeAir air, double speedMs, double now,
        SmokeBook book, SmokeTrails trails, int entity, double chargesLeft)
    {
        var at = v.ShowAt[j];
        double q = Math.Max(v.ShowMW[j], 0), qc = Math.Max(v.ShowChargesMW[j], 0) * chargesLeft, d = Math.Max(v.ShowWidthM[j], 0.5);
        var phase = v.ShowPhase[j];
        var plume = SmokeSources.Fire(q, qc, phase, d, windMs, air);
        double aRate = plume.RateM2s * FireLook.SmokeGain;
        double steam = v.ShowWaterLpm[j] / 60 * v.ShowBoil[j] * FireLook.SteamM2Kg;
        if (aRate + steam <= 0)
            return;
        double dev = phase is BurnPhase.Developed or BurnPhase.Decay ? 1 : phase == BurnPhase.Control ? 0.3 : 0;
        var tint = Vector3.Lerp(GrowSmoke, DevelopedSmoke, (float)dev);
        if (qc > 0)
            tint = Vector3.Lerp(tint, ChargeSmoke, (float)(qc / (q + qc)));
        double z = at.Z - wl + 0.5 * plume.FlameM * FireLook.Height;   // out of the flames, not from over them
        var sea = p + f * at.X + stbd * at.Y;
        long key = (long)entity << 20 | (uint)v.ShowSpace[j];
        int owner = (int)((uint)(entity * 64 + v.ShowSpace[j] % 64) & 0xffffff) | 1 << 29;
        trails.Emit(book, key, owner, now, SmokeTrails.Spacing(speedMs, FireLook.EveryS), sea + sea.Normalized() * z, f * speedMs, z, aRate, steam, FireLook.SteamS, tint, Math.Max(d, 2),
            plume.RiseM, plume.RiseS, (float)U((uint)key, 99), FireLook.Spare);
    }

    /// <summary>A fire's smoke's tints, linear [EST, gap 1]: growing a dark grey (it flames, so it soots: the light grey of a smoulder sat pale on dark flames), developed near black as the field's,
    /// burning charges a yellow-brown.</summary>
    static readonly Vector3 GrowSmoke = new(0.14f, 0.13f, 0.12f), DevelopedSmoke = new(0.075f, 0.068f, 0.062f), ChargeSmoke = new(0.45f, 0.37f, 0.22f);

    /// <summary>A number in [0, 1) from a fire's seed, one per <paramref name="k"/>.</summary>
    static double U(uint seed, uint k)
    {
        uint x = seed ^ k * 0x9e3779b9u;
        x ^= x >> 16;
        x *= 0x7feb352d;
        x ^= x >> 15;
        x *= 0x846ca68b;
        x ^= x >> 16;
        return x / 4294967296.0;
    }
}
