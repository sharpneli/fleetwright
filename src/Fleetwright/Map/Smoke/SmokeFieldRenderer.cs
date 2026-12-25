using System.Numerics;
using System.Runtime.InteropServices;
using Fleetwright.Gpu;
using Fleetwright.Sim;
using Fleetwright.Sim.Combat;
using Fleetwright.Sim.Core;
using Fleetwright.Sim.Ships;
using SDL;
using static SDL.SDL3;

namespace Fleetwright.Map.Smoke;

/// <summary>The smoke field drawn (docs/battle/smoke.md Z5, the plain look): the sim's own puffs, what blocks sight, as
/// they are at the frame's time.
/// <list type="bullet">
/// <item><b>The copy</b> comes from the sim's thread every <c>SmokeCopyMs</c> of real time (<see cref="SmokeCopy"/>,
/// its own triple buffer) and goes up to a storage buffer when it changes; between copies nothing is uploaded: each
/// puff's state is closed form in its age (smokefield.glsl, the sim's formulas) and the air's frame is carried on to the
/// frame's time on the CPU.</item>
/// <item><b>The accumulation</b> (an approved pipeline exception, 2026-10-21): a half-resolution RGBA16F target with
/// mips, cleared and drawn level by level before the main pass; each puff adds its column optical depth (and its tint
/// times it) into the level where its σ is 1.5-3 texels, so a puff writes a few dozen texels at any zoom and nothing
/// needs sorting (summing τ is Beer-Lambert's).</item>
/// <item><b>The collapse</b>, at half resolution: each level in use, from the top down, its own texels plus the B-spline
/// bicubic of the collapsed level above, into two chains taken in turn (a pass never reads the texture it draws).</item>
/// <item><b>The resolve</b>: the lowest collapsed level (B-spline bicubic), α = 1 − e^(−τ), stirred and lit as the gun smoke
/// is, at half resolution too (V11: it's the dear part, and soft), then laid over the ships and the effects in the main pass
/// by one tap (<c>smokelay.frag</c>).</item>
/// </list>
/// In the world view a puff's height lifts it up the screen (the effects camera); on the table it lies flat. Nothing
/// allocates once grown.</summary>
public sealed unsafe class SmokeFieldRenderer : IDisposable
{
    const int MaxLevels = 10;
    const SDL_GPUTextureFormat FieldFormat = SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R16G16B16A16_FLOAT;

    readonly SDL_GPUDevice* device;
    readonly SDL_GPUShader* vs, fs, vsBlit, fsResolve, fsCollapse, fsLay, vsClear, fsClear;
    readonly SDL_GPUSampler* sampler;
    SDL_GPUGraphicsPipeline* accumPipe, collapsePipe, litPipe, resolvePipe, clearPipe;
    SDL_GPUTextureFormat resolveFormat;
    SDL_GPUSampleCount resolveSamples;
    bool resolveDepth;
    DynamicGpuBuffer? buf, hullBuf;
    SDL_GPUTexture* clearing, lit;
    bool litNow, layPipe;   // the field lit this frame at half resolution; the pipeline in the main pass lays it (or resolves there)
    Hull[] hulls = new Hull[64];
    int hullCount;
    // the field's four targets, drawn together: the tinted optical depth; how far the smoke has gone since each of the
    // pattern's first two layers began; its size then and how long it's mixed (V4); the third's way; all times the optical depth
    const int Targets = 4;
    readonly SDL_GPUTexture*[] field = new SDL_GPUTexture*[Targets], collapsed = new SDL_GPUTexture*[2 * Targets];
    uint fieldW, fieldH;
    int levels;

    // the newest copy; it and the one before as they're drawn (all but their records, which are on the GPU); the world they're
    // of; when the newest came
    SmokeCopy? copy, was;
    SmokeCopy nowPlan = new(), wasPlan = new();
    object? from;
    long arrived;
    DynamicGpuBuffer? wasBuf;
    View wasView;

    /// <summary>A new copy fades in over this, s of real time: a little under the time between copies.</summary>
    const double FadeS = 0.22;
    int uploadedVersion = -1, count;
    // the levels the puffs fall in this frame (only they're cleared, drawn into and summed)
    int lowLevel, highLevel;
    double minSigma, maxSigma;
    bool drawing;
    View view;
    Params prms;
    ShipLights lights = ShipLights.Flat;

    [StructLayout(LayoutKind.Sequential)]
    struct View
    {
        public Vector4 Right, Up, Fwd, Depth, East, North, M0, M1, M2, Anchor, Wind;
        public EddyModes Eddies;
        public Vector4 GrainE, GrainN, GrainO, EddyW0, EddyW1, Flow, FlowO, FlowP, Blown;
    }

    /// <summary>The grain's lattice period, m (smokefield.frag's GRAIN_PERIOD).</summary>
    const double GrainPeriodM = 65536;

    /// <summary>The large eddies' modes as smokefield.glsl's fieldEddy reads them (Z5c): k and A, then d and the phase.</summary>
    [System.Runtime.CompilerServices.InlineArray(2 * SmokeEddies.Modes)]
    public struct EddyModes
    {
        Vector4 first;
    }

    /// <summary>The large eddies at a world time, s, for a copy anchored at <paramref name="anchor"/> (air's frame): each
    /// mode's k and amplitude, its way and its phase there (k · anchor − ω t + φ, in double, wrapped).</summary>
    public static EddyModes Eddies(SmokeEddies? e, Vec3d anchor, double t)
    {
        var m = new EddyModes();
        if (e == null)
            return m;
        for (int i = 0; i < SmokeEddies.Modes; i++)
        {
            double phase = Math.IEEERemainder(Vec3d.Dot(e.K[i], anchor) - e.Omega[i] * t + e.Phase[i], 2 * Math.PI);
            m[i] = new Vector4(F(e.K[i]), (float)e.Amp[i]);
            m[SmokeEddies.Modes + i] = new Vector4(F(e.Dir[i]), (float)phase);
        }
        return m;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Params
    {
        public Vector4 SunL, MoonL, Info, PixView, PixAt, Air, AirJ, Shares, FlowO, FlowP, World;
    }

    /// <summary>A ship drawn as herself, as smokeclear.vert reads her: her middle from the eye and half her length, m; the way
    /// to her bow and half her beam.</summary>
    [StructLayout(LayoutKind.Sequential)]
    struct Hull
    {
        public Vector4 At, Axis;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ClearView
    {
        public Vector4 Right, Up, Fwd;
    }

    /// <summary>The height the field's shadow is thrown from, m: about a funnel's plume's or a fire's as it settles [EST: one
    /// height for the whole column]; and the largest eddies' (256 m) turning over, radians a second of the sea's clock
    /// (the small ones a whole number of times faster: flow.glsl) [EST].</summary>
    const double ShadowHeightM = 45;
    public static double EddyTurn = 0.03;

    /// <summary>The height the point lights light the field's smoke at, m (smokeresolve.frag: one height for the
    /// column under a pixel) [EST: about a searchlight's, low in a funnel's or a screen's smoke].</summary>
    public static double LitHeightM = 20;

    public SmokeFieldRenderer(SDL_GPUDevice* device)
    {
        this.device = device;
        vs = GpuShader.Load(device, "Content/Shaders/Compiled/smokefield.vert.spv", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX, 0, 1, 0, 1);
        fs = GpuShader.Load(device, "Content/Shaders/Compiled/smokefield.frag.spv", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT, 0, 0, 0, 1);
        vsBlit = GpuShader.Load(device, "Content/Shaders/Compiled/blit.vert.spv", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX, 0, 0, 0, 0);
        fsResolve = GpuShader.Load(device, "Content/Shaders/Compiled/smokeresolve.frag.spv", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT, 2 + Targets, 0, 0, 2);
        fsCollapse = GpuShader.Load(device, "Content/Shaders/Compiled/smokecollapse.frag.spv", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT, 2 * Targets, 0, 0, 1);
        fsLay = GpuShader.Load(device, "Content/Shaders/Compiled/smokelay.frag.spv", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT, 1, 0, 0, 0);
        vsClear = GpuShader.Load(device, "Content/Shaders/Compiled/smokeclear.vert.spv", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX, 0, 1, 0, 1);
        fsClear = GpuShader.Load(device, "Content/Shaders/Compiled/smokeclear.frag.spv", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT, 0, 0, 0, 0);
        if (vs == null || fs == null || vsBlit == null || fsResolve == null || fsCollapse == null || fsLay == null || vsClear == null || fsClear == null)
            throw new InvalidOperationException("smoke field shaders failed to load");
        var si = new SDL_GPUSamplerCreateInfo
        {
            min_filter = SDL_GPUFilter.SDL_GPU_FILTER_LINEAR, mag_filter = SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
            mipmap_mode = SDL_GPUSamplerMipmapMode.SDL_GPU_SAMPLERMIPMAPMODE_NEAREST,
            address_mode_u = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
            address_mode_v = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
            address_mode_w = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
            min_lod = 0, max_lod = MaxLevels,   // its default range is level 0 alone
        };
        sampler = SDL_CreateGPUSampler(device, &si);
        var b = new GpuPipelineBuilder().SetColorFormat(FieldFormat).SetColorTargets(Targets).SetMultisampling(SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1)
            .SetCullMode(SDL_GPUCullMode.SDL_GPU_CULLMODE_NONE).EnableBlendingSum().ClearVertexLayout().NoDepthTarget().DisableDepthTest()
            .SetShaders(vs, fs);
        accumPipe = b.Build(device);
        collapsePipe = new GpuPipelineBuilder().SetColorFormat(FieldFormat).SetColorTargets(Targets).SetMultisampling(SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1)
            .SetCullMode(SDL_GPUCullMode.SDL_GPU_CULLMODE_NONE).DisableBlending().ClearVertexLayout().NoDepthTarget().DisableDepthTest()
            .SetShaders(vsBlit, fsCollapse).Build(device);
        litPipe = new GpuPipelineBuilder().SetColorFormat(FieldFormat).SetMultisampling(SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1)
            .SetCullMode(SDL_GPUCullMode.SDL_GPU_CULLMODE_NONE).DisableBlending().ClearVertexLayout().NoDepthTarget().DisableDepthTest()
            .SetShaders(vsBlit, fsResolve).Build(device);
        clearPipe = new GpuPipelineBuilder().SetColorFormat(SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8_UNORM)
            .SetMultisampling(SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1).SetCullMode(SDL_GPUCullMode.SDL_GPU_CULLMODE_NONE).EnableBlendingSum()
            .ClearVertexLayout().NoDepthTarget().DisableDepthTest().SetShaders(vsClear, fsClear).Build(device);
        if (accumPipe == null || collapsePipe == null || litPipe == null || clearPipe == null)
            throw new InvalidOperationException($"smoke field pipeline: {SDL_GetError()}");
    }

    /// <summary>The puffs drawn this frame (0 when none).</summary>
    public int Count => drawing ? count : 0;

    /// <summary>Whether there is any to draw this frame, a copy fading out included.</summary>
    public bool Drawing => drawing;

    /// <summary>The frame's view of the field: the newest copy taken, the air's frame carried on to the frame's time
    /// (<paramref name="drawMs"/>, world ms), the camera, the lift by the world view's share
    /// (<paramref name="world"/>), the light, and the ships it's thinned over;
    /// <paramref name="layers"/> the billows' layers.</summary>
    public void Build(in MapView v, Snapshot s, long drawMs, double world, ShipLights frameLights, Func<int, ShipClass?> classOf,
        SmokeLayers layers)
    {
        drawing = false;
        lights = frameLights;
        if (s.SmokeCopies is not { } copies || !SmokeFieldLook.On)
            return;
        if (copies != from)
            (from, copy, was) = (copies, null, null);   // another world's
        if (copies.Acquire() || copy == null)
        {
            // the copy drawn till now goes on being drawn, at its own exact places, and fades over into the new one: what's
            // been laid, merged and let go since then comes and goes softly
            if (copy != null && uploadedVersion == nowPlan.Version)
            {
                (nowPlan, wasPlan) = (wasPlan, nowPlan);
                (buf, wasBuf) = (wasBuf, buf);
                was = wasPlan;
            }
            else
                was = null;
            copy = copies.Front;
            nowPlan.TakeAllButRecords(copy);
            arrived = System.Diagnostics.Stopwatch.GetTimestamp();
        }
        double share = was == null ? 1 : Math.Min(System.Diagnostics.Stopwatch.GetElapsedTime(arrived).TotalSeconds / FadeS, 1);
        if (share >= 1)
            was = null;
        count = copy.Count;
        if (count == 0 && was == null)
            return;
        drawing = true;
        (minSigma, maxSigma) = (double.MaxValue, 0);
        double lift = SmokeFieldLook.Lift ? Effects.K * Math.Clamp(world, 0, 1) : 0;
        if (was != null)
            wasView = ViewOf(was, v, drawMs, lift, 1 - share, layers);
        view = ViewOf(nowPlan, v, drawMs, lift, share, layers);
        var frame = nowPlan.FrameAtMs(drawMs);
        var anchor = frame.ToWorld(copy.Anchor) - v.Eye;
        var (ge, gn) = GrainPlane(nowPlan);
        var (east, north, up) = (v.Right, v.Up, (-v.Forward).Normalized());
        Vector3 Local(Vec3d d) => new((float)Vec3d.Dot(d, east), (float)Vec3d.Dot(d, north), (float)Vec3d.Dot(d, up));
        prms = new Params
        {
            SunL = new Vector4(Local(lights.SunDir), (float)(SmokeFieldLook.Curl * world)), MoonL = new Vector4(Local(lights.MoonDir), 0),
            PixView = new Vector4((float)(2 * v.TanHalfX / v.Width), (float)(2 * v.TanHalfY / v.Height), (float)v.TanHalfX, (float)v.TanHalfY),
            PixAt = new Vector4((float)v.Altitude, (float)Effects.K, (float)LitHeightM, (float)v.MetresPerPixel),
            Shares = layers.Shares, FlowO = view.FlowO, FlowP = view.FlowP,
            World = new Vector4((float)(SmokeFieldLook.Relief * world), (float)(SmokeFieldLook.Shadow * world), (float)(SmokeFieldLook.Clear * world), (float)ShadowHeightM),
        };
        // the billows' plane: the grain's, fixed in the air's frame; the view's middle on it wrapped in double
        var (we, wn) = (frame.ToWorld(ge), frame.ToWorld(gn));
        var mid = v.Forward * v.Altitude - anchor;
        prms.Air = new Vector4((float)Wrap(Vec3d.Dot(copy.Anchor, ge) + Vec3d.Dot(mid, we)), (float)Wrap(Vec3d.Dot(copy.Anchor, gn) + Vec3d.Dot(mid, wn)),
            0, (float)(SmokeFieldLook.Billow * world));
        prms.AirJ = new Vector4((float)Vec3d.Dot(east, we), (float)Vec3d.Dot(east, wn), (float)Vec3d.Dot(north, we), (float)Vec3d.Dot(north, wn));
        Hulls(v, s, drawMs, world, classOf);
    }

    /// <summary>A copy's view of the field at the frame's time: the air's frame carried on to it, its puffs' share of the
    /// smoke as copies fade over.</summary>
    View ViewOf(SmokeCopy copy, in MapView v, long drawMs, double lift, double share, SmokeLayers layers)
    {
        // the puffs' sigmas now: the least as copied (a puff only grows; a new one starts at least as wide), the greatest
        // carried on by the turbulence's growth since the copy, with room for the rise's spread
        double since = Math.Max((drawMs - copy.CopiedMs) / 1000.0, 0);
        if (copy.Count > 0)
            (minSigma, maxSigma) = (Math.Min(minSigma, Math.Sqrt(copy.MinH2)),
                Math.Max(maxSigma, 1.1 * Math.Sqrt(copy.MaxH2 + 2 * copy.SigmaV * copy.SigmaV * copy.LagrangianH * since) + 1));
        var frame = copy.FrameAtMs(drawMs, out _, out var blown);
        var (r0, r1, r2) = frame.Rows;
        var anchor = frame.ToWorld(copy.Anchor) - v.Eye;
        var (near, far) = GlobeRenderer.DepthRange(v);
        var view = new View
        {
            Right = new Vector4(F(v.Right), (float)v.TanHalfX),
            Up = new Vector4(F(v.Up), (float)v.TanHalfY),
            Fwd = new Vector4(F(v.Forward), (float)lift),
            Depth = new Vector4((float)near, (float)far, 0, 0),
            East = new Vector4(F(v.Right), (float)(2 * v.MetresPerPixel)),
            North = new Vector4(F(v.Up), (float)((drawMs - copy.CopiedMs) / 1000.0)),
            M0 = new Vector4(F(r0), (float)copy.SigmaV),
            M1 = new Vector4(F(r1), (float)copy.LagrangianH),
            M2 = new Vector4(F(r2), (float)SmokeFieldLook.EdgeTau),
            Anchor = new Vector4(F(anchor), (float)share),
            Wind = new Vector4(F(Earth.Forward(frame.ToWorld(copy.Anchor), copy.WindToDeg)), 0),
            Eddies = Eddies(copy.Eddies, copy.Anchor, drawMs / 1000.0),
        };
        // the grain's plane (Z5d): fixed in the air's frame, the large eddies' (the sea's plane where the field began),
        // the anchor's place on it wrapped in double so the grain stays put from copy to copy
        var (ge, gn) = GrainPlane(copy);
        view.GrainE = new Vector4(F(ge), (float)SmokeFieldLook.Grain);
        view.GrainN = new Vector4(F(gn), 0);
        view.GrainO = new Vector4((float)Wrap(Vec3d.Dot(copy.Anchor, ge)), (float)Wrap(Vec3d.Dot(copy.Anchor, gn)), 0, 0);
        if (copy.Eddies is { } large)
            for (int i = 0; i < 4; i++)
                (view.EddyW0[i], view.EddyW1[i]) = ((float)large.Omega[i], (float)large.Omega[i + 4]);
        double nowS = drawMs / 1000.0;
        for (int k = 0; k < SmokeLayers.Count; k++)
            view.Flow[k] = (float)Math.Max(nowS - layers.WorldBegan(k), 0);
        var there = frame.ToWorld(copy.Anchor);
        view.Blown = new Vector4(F(Earth.Forward(there, 90) * blown.E + Earth.Forward(there, 0) * blown.N), 0);
        view.FlowP = new Vector4(layers.Place(2), 0, 0);
        view.FlowO = new Vector4(layers.Place(0), layers.Place(1).X, layers.Place(1).Y);
        return view;
    }

    /// <summary>The grain's and the billows' plane, fixed in the air's frame: its two axes.</summary>
    static (Vec3d E, Vec3d N) GrainPlane(SmokeCopy copy)
    {
        var gu = copy.Eddies?.Up ?? copy.Frame.ToAir(copy.FrameAt).Normalized();
        var ge = Vec3d.Cross(Math.Abs(gu.Z) < 0.9 ? new Vec3d(0, 0, 1) : new Vec3d(1, 0, 0), gu).Normalized();
        var gn = Vec3d.Cross(gu, ge);
        return (ge, gn);
    }

    /// <summary>The ships drawn as themselves in the view, for their clearings.</summary>
    void Hulls(in MapView v, Snapshot s, long drawMs, double world, Func<int, ShipClass?> classOf)
    {
        hullCount = 0;
        if (world <= 0 || SmokeFieldLook.Clear <= 0)
            return;
        foreach (var ships in (ReadOnlySpan<ShipsView>)[s.Ships, s.Sighted])
            for (int k = 0; k < ships.Count; k++)
            {
                if (classOf(ships.Class[k]) is not { } c)
                    continue;
                var (p, f) = ships.PoseAt(k, drawMs);
                double margin = c.Length / v.MetresPerPixel;
                if (!v.Project(p, out double px, out double py) || px < -margin || py < -margin || px > v.Width + margin || py > v.Height + margin)
                    continue;
                if (hullCount == hulls.Length)
                    Array.Resize(ref hulls, 2 * hulls.Length);
                hulls[hullCount++] = new Hull { At = new Vector4(F(p - v.Eye), (float)(c.Length / 2)), Axis = new Vector4(F(f), (float)(c.Beam / 2)) };
            }
    }

    /// <summary>The copy into the storage buffer when it's changed (a copy pass, before any render pass).</summary>
    public void Copy(SDL_GPUCommandBuffer* cmd)
    {
        if (drawing && hullCount > 0)
        {
            uint need = (uint)(hulls.Length * sizeof(Hull));
            if (hullBuf == null || hullBuf.Capacity < need)
            {
                hullBuf?.Dispose();
                hullBuf = new DynamicGpuBuffer(device, SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_GRAPHICS_STORAGE_READ, need);
            }
            hullBuf.Upload(cmd, hulls.AsSpan(0, hullCount));
        }
        if (!drawing || copy == null || copy.Version == uploadedVersion || count == 0)
        {
            if (drawing && copy != null)
                uploadedVersion = copy.Version;
            return;
        }
        uint bytes = (uint)(count * SmokeRecord.SizeInBytes);
        if (buf == null || buf.Capacity < bytes)
        {
            buf?.Dispose();
            buf = new DynamicGpuBuffer(device, SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_GRAPHICS_STORAGE_READ,
                Math.Max(bytes * 3 / 2, 1u << 20));
        }
        buf.Upload(cmd, copy.Records.AsSpan(0, count));
        uploadedVersion = copy.Version;
    }

    /// <summary>The accumulation, level by level, the collapse, and the field lit, before the main pass.</summary>
    public void Prepass(SDL_GPUCommandBuffer* cmd, RenderTarget target, FlowTile flow)
    {
        litNow = false;
        if (!drawing || (buf == null && wasBuf == null) || (SmokeFieldLook.Parts & 1) == 0)
            return;
        EnsureField(Math.Max(target.Width / 2, 1), Math.Max(target.Height / 2, 1));
        Clearings(cmd);
        double texel = view.East.W;
        (lowLevel, highLevel) = (LevelOf(minSigma, texel), LevelOf(maxSigma, texel));
        var ct = stackalloc SDL_GPUColorTargetInfo[Targets];
        for (int l = lowLevel; l <= highLevel; l++)
        {
            for (int k = 0; k < Targets; k++)
                ct[k] = new SDL_GPUColorTargetInfo
                {
                    texture = field[k], mip_level = (uint)l, clear_color = new SDL_FColor(), load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
                    store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE, cycle = l == lowLevel,
                };
            var pass = SDL_BeginGPURenderPass(cmd, ct, Targets, null);
            var vp = new SDL_GPUViewport { x = 0, y = 0, w = Math.Max(fieldW >> l, 1), h = Math.Max(fieldH >> l, 1), min_depth = 0, max_depth = 1 };
            SDL_SetGPUViewport(pass, &vp);
            SDL_BindGPUGraphicsPipeline(pass, accumPipe);
            var shares = prms.Shares;
            SDL_PushGPUFragmentUniformData(cmd, 0, (nint)(&shares), (uint)sizeof(Vector4));
            for (int c = 0; c < 2; c++)
            {
                var (b, n) = c == 0 ? (buf, count) : (wasBuf, was?.Count ?? 0);
                if (b == null || n == 0)
                    continue;
                var sb = b.Buffer;
                SDL_BindGPUVertexStorageBuffers(pass, 0, &sb, 1);
                var u = c == 0 ? view : wasView;
                u.Depth.Z = l;
                u.Depth.W = highLevel;   // a puff wider than foreseen is drawn here, finer than its own (never lost)
                SDL_PushGPUVertexUniformData(cmd, 0, (nint)(&u), (uint)sizeof(View));
                SDL_DrawGPUPrimitives(pass, 6, (uint)n, 0, 0);
            }
            SDL_EndGPURenderPass(pass);
        }
        // the collapse, top down: level l into chain l & 1, reading level l + 1 from the other
        var bind = stackalloc SDL_GPUTextureSamplerBinding[2 * Targets];
        for (int l = highLevel; l >= lowLevel; l--)
        {
            for (int k = 0; k < Targets; k++)
                ct[k] = new SDL_GPUColorTargetInfo
                {
                    texture = collapsed[2 * k + (l & 1)], mip_level = (uint)l, load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE,
                    store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE, cycle = l >= highLevel - 1,
                };
            var pass = SDL_BeginGPURenderPass(cmd, ct, Targets, null);
            var vp = new SDL_GPUViewport { x = 0, y = 0, w = Math.Max(fieldW >> l, 1), h = Math.Max(fieldH >> l, 1), min_depth = 0, max_depth = 1 };
            SDL_SetGPUViewport(pass, &vp);
            SDL_BindGPUGraphicsPipeline(pass, collapsePipe);
            for (int k = 0; k < Targets; k++)
            {
                bind[2 * k] = new SDL_GPUTextureSamplerBinding { texture = field[k], sampler = sampler };
                bind[2 * k + 1] = new SDL_GPUTextureSamplerBinding { texture = collapsed[2 * k + ((l + 1) & 1)], sampler = sampler };
            }
            SDL_BindGPUFragmentSamplers(pass, 0, bind, 2 * Targets);
            var info = new Vector4(l, l == highLevel ? 1 : 0, fieldW, fieldH);
            SDL_PushGPUFragmentUniformData(cmd, 0, (nint)(&info), (uint)sizeof(Vector4));
            SDL_DrawGPUPrimitives(pass, 3, 1, 0, 0);
            SDL_EndGPURenderPass(pass);
        }
        if (!SmokeFieldLook.Half || (SmokeFieldLook.Parts & 2) == 0)
            return;
        var lt = new SDL_GPUColorTargetInfo
        {
            texture = lit, clear_color = new SDL_FColor(), load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR, store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE, cycle = true,
        };
        var lp = SDL_BeginGPURenderPass(cmd, &lt, 1, null);
        SDL_BindGPUGraphicsPipeline(lp, litPipe);
        Resolve(cmd, lp, flow, (double)target.Width / fieldW, (double)target.Height / fieldH);
        SDL_EndGPURenderPass(lp);
        litNow = true;
    }

    /// <summary>The ships' clearings into their mask (empty without any), before the main pass.</summary>
    void Clearings(SDL_GPUCommandBuffer* cmd)
    {
        var ct = new SDL_GPUColorTargetInfo
        {
            texture = clearing, clear_color = new SDL_FColor(), load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
            store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE, cycle = true,
        };
        var pass = SDL_BeginGPURenderPass(cmd, &ct, 1, null);
        if (hullCount > 0 && hullBuf != null)
        {
            SDL_BindGPUGraphicsPipeline(pass, clearPipe);
            var hb = hullBuf.Buffer;
            SDL_BindGPUVertexStorageBuffers(pass, 0, &hb, 1);
            var u = new ClearView { Right = view.Right, Up = view.Up, Fwd = view.Fwd };
            u.Fwd.W = (float)SmokeFieldLook.ClearEdgeM;
            SDL_PushGPUVertexUniformData(cmd, 0, (nint)(&u), (uint)sizeof(ClearView));
            SDL_DrawGPUPrimitives(pass, 6, (uint)hullCount, 0, 0);
        }
        SDL_EndGPURenderPass(pass);
    }

    /// <summary>The field over the scene, in the main pass.</summary>
    public void Draw(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, RenderTarget target, FlowTile flow)
    {
        if (!drawing || field[0] == null || (SmokeFieldLook.Parts & 2) == 0)
            return;
        EnsureResolve(target);
        SDL_BindGPUGraphicsPipeline(pass, resolvePipe);
        if (litNow)
        {
            var lb = new SDL_GPUTextureSamplerBinding { texture = lit, sampler = sampler };
            SDL_BindGPUFragmentSamplers(pass, 0, &lb, 1);
            SDL_DrawGPUPrimitives(pass, 3, 1, 0, 0);
        }
        else
            Resolve(cmd, pass, flow, 1, 1);
    }

    /// <summary>The field stirred and lit over the whole of a target whose pixels are this many of the main one's across and down.</summary>
    void Resolve(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, FlowTile flow, double pxX, double pxY)
    {
        var tb = stackalloc SDL_GPUTextureSamplerBinding[2 + Targets];
        tb[0] = new SDL_GPUTextureSamplerBinding { texture = collapsed[lowLevel & 1], sampler = sampler };
        tb[1] = new SDL_GPUTextureSamplerBinding { texture = clearing, sampler = sampler };
        for (int k = 1; k < Targets; k++)
            tb[1 + k] = new SDL_GPUTextureSamplerBinding { texture = collapsed[2 * k + (lowLevel & 1)], sampler = sampler };
        tb[1 + Targets] = flow.Binding;
        SDL_BindGPUFragmentSamplers(pass, 0, tb, 2 + Targets);
        var lu = lights.Uniforms;
        var pr = prms;
        pr.Info = new Vector4(lowLevel + 1, (float)SmokeFieldLook.Gain, fieldW, fieldH);   // the collapsed lowest level alone
        pr.MoonL.W = lowLevel;
        (pr.PixView.X, pr.PixView.Y) = ((float)(pr.PixView.X * pxX), (float)(pr.PixView.Y * pxY));
        pr.PixAt.W = (float)(pr.PixAt.W * pxY);
        SDL_PushGPUFragmentUniformData(cmd, 0, (nint)(&lu), (uint)sizeof(LightUniforms));
        SDL_PushGPUFragmentUniformData(cmd, 1, (nint)(&pr), (uint)sizeof(Params));
        SDL_DrawGPUPrimitives(pass, 3, 1, 0, 0);
    }

    /// <summary>The level a puff of this sigma is drawn into (the vertex shader's rule), among the target's.</summary>
    int LevelOf(double sigma, double texel) =>
        Math.Clamp((int)Math.Floor(Math.Log2(Math.Max(sigma, texel) / (1.5 * texel))), 0, levels - 1);

    void EnsureField(uint w, uint h)
    {
        if (field[0] != null && w == fieldW && h == fieldH)
            return;
        ReleaseField();
        (fieldW, fieldH) = (w, h);
        levels = Math.Min(Math.Min(MaxLevels, SmokeFieldLook.Levels), (int)Math.Floor(Math.Log2(Math.Max(w, h))) + 1);
        var info = new SDL_GPUTextureCreateInfo
        {
            type = SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D, format = FieldFormat,
            usage = SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_COLOR_TARGET | SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER,
            width = w, height = h, layer_count_or_depth = 1, num_levels = (uint)levels, sample_count = SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1,
        };
        bool made = true;
        for (int k = 0; k < Targets; k++)
            made &= (field[k] = SDL_CreateGPUTexture(device, &info)) != null;
        for (int k = 0; k < 2 * Targets; k++)
            made &= (collapsed[k] = SDL_CreateGPUTexture(device, &info)) != null;
        var mask = info;
        (mask.format, mask.num_levels) = (SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8_UNORM, 1);
        clearing = SDL_CreateGPUTexture(device, &mask);
        var one = info;
        one.num_levels = 1;
        lit = SDL_CreateGPUTexture(device, &one);
        if (!made || clearing == null || lit == null)
            throw new InvalidOperationException($"smoke field target: {SDL_GetError()}");
    }

    void ReleaseField()
    {
        foreach (var set in (SDL_GPUTexture*[][])[field, collapsed])
            for (int k = 0; k < set.Length; k++)
            {
                if (set[k] != null)
                    SDL_ReleaseGPUTexture(device, set[k]);
                set[k] = null;
            }
        if (clearing != null)
            SDL_ReleaseGPUTexture(device, clearing);
        if (lit != null)
            SDL_ReleaseGPUTexture(device, lit);
        clearing = lit = null;
    }

    void EnsureResolve(RenderTarget target)
    {
        if (resolvePipe != null && resolveFormat == target.ColorFormat && resolveSamples == target.SampleCount && resolveDepth == target.HasDepth && layPipe == litNow)
            return;
        if (resolvePipe != null)
            SDL_ReleaseGPUGraphicsPipeline(device, resolvePipe);
        (resolveFormat, resolveSamples, resolveDepth, layPipe) = (target.ColorFormat, target.SampleCount, target.HasDepth, litNow);
        var b = new GpuPipelineBuilder().SetColorFormat(target.ColorFormat).SetMultisampling(target.SampleCount)
            .SetCullMode(SDL_GPUCullMode.SDL_GPU_CULLMODE_NONE).EnableBlendingPremultiplied().ClearVertexLayout().SetShaders(vsBlit, litNow ? fsLay : fsResolve);
        b = target.HasDepth ? b.SetDepthFormat(RenderTarget.DepthFormat).DisableDepthTest() : b.NoDepthTarget().DisableDepthTest();
        resolvePipe = b.Build(device);
        if (resolvePipe == null)
            throw new InvalidOperationException($"smoke field resolve pipeline: {SDL_GetError()}");
    }

    static Vector3 F(Vec3d a) => new((float)a.X, (float)a.Y, (float)a.Z);

    static double Wrap(double m) => m - Math.Floor(m / GrainPeriodM) * GrainPeriodM;

    public void Dispose()
    {
        SDL_WaitForGPUIdle(device);
        if (accumPipe != null)
            SDL_ReleaseGPUGraphicsPipeline(device, accumPipe);
        if (resolvePipe != null)
            SDL_ReleaseGPUGraphicsPipeline(device, resolvePipe);
        if (collapsePipe != null)
            SDL_ReleaseGPUGraphicsPipeline(device, collapsePipe);
        if (litPipe != null)
            SDL_ReleaseGPUGraphicsPipeline(device, litPipe);
        ReleaseField();
        if (clearPipe != null)
            SDL_ReleaseGPUGraphicsPipeline(device, clearPipe);
        buf?.Dispose();
        wasBuf?.Dispose();
        hullBuf?.Dispose();
        SDL_ReleaseGPUShader(device, vsClear);
        SDL_ReleaseGPUShader(device, fsClear);
        SDL_ReleaseGPUSampler(device, sampler);
        SDL_ReleaseGPUShader(device, vs);
        SDL_ReleaseGPUShader(device, fs);
        SDL_ReleaseGPUShader(device, vsBlit);
        SDL_ReleaseGPUShader(device, fsResolve);
        SDL_ReleaseGPUShader(device, fsCollapse);
        SDL_ReleaseGPUShader(device, fsLay);
    }
}
