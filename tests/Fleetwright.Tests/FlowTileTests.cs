using System.Numerics;
using Fleetwright.Map.Smoke;
using SDL;
using static SDL.SDL3;

namespace Fleetwright.Tests;

/// <summary>The smoke's noise worked out once a frame into a tile (docs/visuals/hits-and-fires.md V11): what the GPU leaves in it,
/// read back, against the noise itself (flow.glsl's flowNoise, here in C#).</summary>
[Trait("Category", "Gpu")]
public unsafe class FlowTileTests
{
    const int Cells = 32, Size = 384;

    static (uint X, uint Y) Hash(int cx, int cy)
    {
        uint x = (uint)cx * 0x9E3779B1u, y = (uint)cy * 0x85EBCA77u;
        x ^= y >> 15; y ^= x >> 13;
        x = (x ^ y) * 0xC2B2AE3Du; x ^= x >> 16;
        y = (y + x) * 0x27D4EB2Fu; y ^= y >> 15;
        return (x, y);
    }

    static Vector3 Corner(int cx, int cy, Vector2 x, double turn)
    {
        float t = 0.5f - Vector2.Dot(x, x);
        if (t <= 0)
            return default;
        var h = Hash(cx & (Cells - 1), cy & (Cells - 1));
        double a = (h.X >> 8) * (2 * Math.PI / 16777216) + ((h.Y & 256) != 0 ? turn : -turn) * (2 + (h.Y >> 9) % 5);
        var g = new Vector2((float)Math.Cos(a), (float)Math.Sin(a));
        float t2 = t * t, t4 = t2 * t2, gx = Vector2.Dot(g, x);
        var slope = t4 * g - 8 * t2 * t * gx * x;
        return new Vector3(t4 * gx, slope.X, slope.Y);
    }

    /// <summary>The noise and its slope at a place on the lattice's skewed axes, s.</summary>
    static Vector3 Noise(Vector2 s, double turn)
    {
        const float G = 0.21132487f;
        var i = new Vector2(MathF.Floor(s.X), MathF.Floor(s.Y));
        var f = s - i;
        var x0 = f - new Vector2((f.X + f.Y) * G);
        int cx = (int)i.X, cy = (int)i.Y;
        var (ox, oy) = x0.X > x0.Y ? (1, 0) : (0, 1);
        return 99.2f * (Corner(cx, cy, x0, turn) + Corner(cx + ox, cy + oy, x0 - new Vector2(ox, oy) + new Vector2(G), turn)
            + Corner(cx + 1, cy + 1, x0 - Vector2.One + new Vector2(2 * G), turn));
    }

    [Fact]
    public void The_tile_holds_the_noise()
    {
        if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO))
        {
            SDL_SetHint(SDL_HINT_VIDEO_DRIVER, "offscreen");
            Assert.True(SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO), $"SDL_Init: {SDL_GetError()}");
        }
        var dev = SDL_CreateGPUDevice(SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_SPIRV, false, (byte*)null);
        Assert.True(dev != null, $"SDL_CreateGPUDevice: {SDL_GetError()}");
        try
        {
            using var tile = new FlowTile(dev);
            const float Clock = 1.234f;
            foreach (int layer in (int[])[0, 5, FlowTile.Layers - 1])
            {
                var got = Read(dev, tile, Clock, layer);
                double turn = (double)Clock * FlowTile.Rate(layer) % (2 * Math.PI), worst = 0, most = 0;
                for (int y = 0; y < Size; y += 3)
                    for (int x = 0; x < Size; x++)
                    {
                        var want = Noise(new Vector2((x + 0.5f) * Cells / Size, (y + 0.5f) * Cells / Size), turn);
                        int k = 4 * (y * Size + x);
                        var g = new Vector3((float)got[k], (float)got[k + 1], (float)got[k + 2]);
                        worst = Math.Max(worst, (g - want).Length());
                        most = Math.Max(most, Math.Abs(want.X));
                    }
                Assert.True(worst < 0.02, $"layer {layer}: {worst:G3} off the noise");
                Assert.InRange(most, 0.7, 1.1);   // about [-1, 1]
            }
        }
        finally
        {
            SDL_DestroyGPUDevice(dev);
        }
    }

    [Fact]
    public void It_repeats_without_a_seam_and_the_clock_wraps_at_a_whole_turn()
    {
        for (int k = 0; k < FlowTile.Layers; k++)
        {
            Assert.True(FlowTile.Rate(k) >= 1);
            for (int i = 0; i < 40; i++)
            {
                var s = new Vector2(0.37f * i, 0.81f * i);
                var a = Noise(s, 0.7);
                Assert.True((a - Noise(s + new Vector2(Cells, 0), 0.7)).Length() < 1e-2 && (a - Noise(s + new Vector2(0, Cells), 0.7)).Length() < 1e-2);
                Assert.True((a - Noise(s, 0.7 + 2 * Math.PI * FlowTile.Rate(k))).Length() < 1e-3);
            }
        }
    }

    static Half[] Read(SDL_GPUDevice* dev, FlowTile tile, float clock, int layer)
    {
        const uint Bytes = Size * Size * 8;
        var td = new SDL_GPUTransferBufferCreateInfo { usage = SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_DOWNLOAD, size = Bytes };
        var down = SDL_CreateGPUTransferBuffer(dev, &td);
        var cmd = SDL_AcquireGPUCommandBuffer(dev);
        tile.Bake(cmd, clock);
        var cp = SDL_BeginGPUCopyPass(cmd);
        var from = new SDL_GPUTextureRegion { texture = tile.Binding.texture, layer = (uint)layer, w = Size, h = Size, d = 1 };
        var to = new SDL_GPUTextureTransferInfo { transfer_buffer = down, pixels_per_row = Size, rows_per_layer = Size };
        SDL_DownloadFromGPUTexture(cp, &from, &to);
        SDL_EndGPUCopyPass(cp);
        var fence = SDL_SubmitGPUCommandBufferAndAcquireFence(cmd);
        SDL_WaitForGPUFences(dev, true, &fence, 1);
        SDL_ReleaseGPUFence(dev, fence);
        var r = new Span<Half>((void*)SDL_MapGPUTransferBuffer(dev, down, false), Size * Size * 4).ToArray();
        SDL_UnmapGPUTransferBuffer(dev, down);
        SDL_ReleaseGPUTransferBuffer(dev, down);
        return r;
    }
}
