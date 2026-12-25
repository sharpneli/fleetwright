using System.Numerics;
using Fleetwright.Gpu;
using SDL;
using static SDL.SDL3;

namespace Fleetwright.Map.Smoke;

/// <summary>The smoke's noise for the frame, on the GPU (docs/visuals/hits-and-fires.md V11; flow.glsl's flowStir reads it): the
/// eddies turn by the sea's clock alone, the same all over the smoke, so each size's noise is worked out once a frame into a tile that
/// repeats, where every pixel of every overlapping puff worked it out for itself. A layer a size of eddy from 256 m (and all above, which
/// turn as it does) down to a quarter of a metre.</summary>
public sealed unsafe class FlowTile : IDisposable
{
    /// <summary>flow.glsl's FLOW_LAYERS and FLOW_TOP: the layers, and the size of the first's eddies (2^this m).</summary>
    public const int Layers = 11, TopOctave = 8;

    /// <summary>A layer's texels a side: 12 to a cell of the lattice's 32.</summary>
    const int Size = 384;

    readonly SDL_GPUDevice* device;
    readonly SDL_GPUComputePipeline* bake;
    readonly SDL_GPUTexture* tile;
    readonly SDL_GPUSampler* sampler;
    float baked = float.NaN;

    public FlowTile(SDL_GPUDevice* device)
    {
        this.device = device;
        bake = GpuShader.LoadCompute(device, "Content/Shaders/Compiled/flowtile.comp.spv", 0, 0, 1, 1, 8, 8);
        var info = new SDL_GPUTextureCreateInfo
        {
            type = SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D_ARRAY, format = SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R16G16B16A16_FLOAT,
            usage = SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER | SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_COMPUTE_STORAGE_WRITE,
            width = Size, height = Size, layer_count_or_depth = Layers, num_levels = 1, sample_count = SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1,
        };
        tile = SDL_CreateGPUTexture(device, &info);
        var si = new SDL_GPUSamplerCreateInfo
        {
            min_filter = SDL_GPUFilter.SDL_GPU_FILTER_LINEAR, mag_filter = SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
            mipmap_mode = SDL_GPUSamplerMipmapMode.SDL_GPU_SAMPLERMIPMAPMODE_NEAREST,
            address_mode_u = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_REPEAT,
            address_mode_v = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_REPEAT,
            address_mode_w = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
        };
        sampler = SDL_CreateGPUSampler(device, &si);
        if (bake == null || tile == null || sampler == null)
            throw new InvalidOperationException($"smoke noise tile: {SDL_GetError()}");
    }

    public SDL_GPUTextureSamplerBinding Binding => new() { texture = tile, sampler = sampler };

    /// <summary>The eddies' clock, radians, at the sea's, s: wrapped at a whole turn, which every layer's whole rate allows.</summary>
    public static float Clock(double seaS) => (float)(seaS * SmokeFieldRenderer.EddyTurn / 4 % (2 * Math.PI));

    /// <summary>How many times faster than the clock a layer turns: flow.glsl's flowRate, about as an eddy's size to the -2/3.</summary>
    public static int Rate(int layer) => (int)Math.Max(Math.Floor(Math.Pow(2, layer * 0.6667) + 0.5), 1);

    /// <summary>The layers at the eddies' clock, before the frame's render passes; nothing when it stands still (paused).</summary>
    public void Bake(SDL_GPUCommandBuffer* cmd, float clock)
    {
        if (clock == baked)
            return;
        baked = clock;
        for (int k = 0; k < Layers; k++)
        {
            var rw = new SDL_GPUStorageTextureReadWriteBinding { texture = tile, layer = (uint)k, cycle = k == 0 };
            var pass = SDL_BeginGPUComputePass(cmd, &rw, 1, null, 0);
            SDL_BindGPUComputePipeline(pass, bake);
            var info = new Vector4((float)((double)clock * Rate(k) % (2 * Math.PI)), 0, 0, 0);
            SDL_PushGPUComputeUniformData(cmd, 0, (nint)(&info), (uint)sizeof(Vector4));
            SDL_DispatchGPUCompute(pass, Size / 8, Size / 8, 1);
            SDL_EndGPUComputePass(pass);
        }
    }

    public void Dispose()
    {
        SDL_WaitForGPUIdle(device);
        SDL_ReleaseGPUComputePipeline(device, bake);
        SDL_ReleaseGPUTexture(device, tile);
        SDL_ReleaseGPUSampler(device, sampler);
    }
}
