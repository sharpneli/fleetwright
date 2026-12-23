using System.Numerics;
using Fleetwright.Gpu;
using SDL;
using static SDL.SDL3;

namespace Fleetwright;

/// <summary>Makes a drawn ship into a black and white aerial photograph of her under way (aerial.frag): the ship card's view
/// from above. In: the lit sprite and its shadows on a clear target; out: the print, one pixel for one.</summary>
public sealed unsafe class AerialPhoto : IDisposable
{
    readonly SDL_GPUDevice* device;
    readonly SDL_GPUGraphicsPipeline* pipe;
    readonly SDL_GPUSampler* sampler;
    public const SDL_GPUTextureFormat Format = SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM;

    /// <summary>The sun the card's ships are photographed by: bearing off the bow and height, high enough to see into the decks.</summary>
    public const float SunAzimuthDeg = 305, SunElevationDeg = 42;

    struct Params
    {
        public Vector4 Frame, Ship, Sun;
    }

    public AerialPhoto(SDL_GPUDevice* device)
    {
        this.device = device;
        var vs = GpuShader.Load(device, "Content/Shaders/Compiled/blit.vert.spv", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX, 0, 0, 0, 0);
        var fs = GpuShader.Load(device, "Content/Shaders/Compiled/aerial.frag.spv", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT, 1, 0, 0, 1);
        if (vs == null || fs == null)
            throw new InvalidOperationException("aerial photograph shaders failed to load");
        pipe = new GpuPipelineBuilder().SetShaders(vs, fs).SetCullMode(SDL_GPUCullMode.SDL_GPU_CULLMODE_NONE).SetColorFormat(Format).NoDepthTarget()
            .DisableDepthTest().DisableBlending().SetMultisampling(SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1).ClearVertexLayout().Build(device);
        SDL_ReleaseGPUShader(device, vs);
        SDL_ReleaseGPUShader(device, fs);
        var info = new SDL_GPUSamplerCreateInfo
        {
            min_filter = SDL_GPUFilter.SDL_GPU_FILTER_LINEAR, mag_filter = SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
            address_mode_u = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
            address_mode_v = SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
        };
        sampler = SDL_CreateGPUSampler(device, &info);
    }

    /// <summary>Prints ship (Resolve) into print, both one size, at zoom pixels a metre. grain: a film grain's size, pixels;
    /// seed: this ship's own sea and dust, 0-1.</summary>
    public void Render(SDL_GPUCommandBuffer* cmd, RenderTarget ship, RenderTarget print, float zoom, float lengthM, float beamM, float grain, float seed)
    {
        double a = SunAzimuthDeg * Math.PI / 180;
        var p = new Params
        {
            Frame = new(print.Width, print.Height, zoom, seed), Ship = new(lengthM, beamM, grain, 1), Sun = new((float)Math.Cos(a), (float)Math.Sin(a), 0, 0),
        };
        var pass = print.BeginPass(cmd, default, depth: false);
        SDL_BindGPUGraphicsPipeline(pass, pipe);
        var bind = new SDL_GPUTextureSamplerBinding { texture = ship.Resolve, sampler = sampler };
        SDL_BindGPUFragmentSamplers(pass, 0, &bind, 1);
        SDL_PushGPUFragmentUniformData(cmd, 0, (nint)(&p), (uint)sizeof(Params));
        SDL_DrawGPUPrimitives(pass, 3, 1, 0, 0);
        SDL_EndGPURenderPass(pass);
    }

    public void Dispose()
    {
        SDL_ReleaseGPUGraphicsPipeline(device, pipe);
        SDL_ReleaseGPUSampler(device, sampler);
    }
}
