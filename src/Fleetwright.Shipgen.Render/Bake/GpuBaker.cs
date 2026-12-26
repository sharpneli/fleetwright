using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using SDL;
using static SDL.SDL3;

namespace Fleetwright.Shipgen.Render.Bake;

/// <summary>A scene baked: its colour (straight alpha), its normal + AO (docs/visuals/ship-lighting.md: biased xyz in the
/// sprite's frame, x to the bow, y to starboard, z up; AO in a, 1 open), its material (straight: roughness, metallic, and
/// where wear shows, dirt and rust: Include/shipwear.glsl) and its height map (two channels, the tallest solid and what hangs clear over it, <see cref="HeightMap.HeightStepM"/>
/// a level).</summary>
public sealed record BakedLayers(Image8 Colour, Image8 Normal, Image8 Material, Image8 Height);

/// <summary>Bakes scenes on the GPU (SDL_GPU) and reads them back. Two passes a tile (docs/visuals/sprite-rework.md R2):
/// the scene drawn once at <see cref="Samples"/> x Samples samples a pixel, every layer together (shipbake.frag: colour
/// with its finish, material, wear, heights), then averaged down (shipresolve.frag: the normals and AO made there from
/// the heights). A tile is drawn with a border as wide as AO looks, so its edges don't show.
///
/// Fills are stencil-then-cover, the clip stack and opacity groups in the stencil. Stencil bits: 0-3 the winding count
/// of the fill being drawn (or 1 for a union), 4 an opacity group's "already drawn" flag, 5-7 the clip depth. A fill
/// counts its winding where the clip depth is the current one (and the group flag is clear), then covers its triangles
/// where the count is non-zero, clearing it (setting the flag in a group). A clip counts its winding the same way, then
/// raises the depth there; popping lowers it again over the same triangles. Ops arrive in order from Lower.</summary>
public sealed unsafe class GpuBaker : IDisposable
{
    /// <summary>Samples a pixel each way: a plank's seam is 0.4 px at 10 px/m.</summary>
    public const int Samples = 3;

    /// <summary>The drawn tile, samples; and the metres round a pixel its AO looks at (shipresolve.frag's Reach).</summary>
    public const int Tile = 2048;
    const double ReachM = 4.0;

    /// <summary>The steepest slope a normal shows (rise over run): about 63 degrees, so a wall is a rim; and how dark a
    /// pixel walled in on every side gets (1 - this).</summary>
    public const double MaxSlope = 2.0, AoStrength = 0.9;

    readonly SDL_GPUDevice* dev;
    readonly bool ownsSdl;   // the device and SDL are ours to close
    readonly SDL_GPUTextureFormat dsFormat;
    readonly SDL_GPUShader* vs, fs, resolveVs, resolveFs;
    readonly SDL_GPUGraphicsPipeline* wind, union, clipPush, clipPop, groupClear, resolve;
    readonly nint[] cover = new nint[6];    // by what of the heights it writes (none, the surface, a solid), in a group or not
    readonly nint[] drawn = new nint[4];    // the tile's layers: colour, material, wear, heights
    readonly nint[] results = new nint[4];  // colour, normal + AO, material, height map
    readonly SDL_GPUTexture* ds;
    readonly SDL_GPUSampler* sampler;

    static readonly SDL_GPUTextureFormat[] DrawnFormats =
    [
        SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM, SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM,
        SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM, SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R32G32_FLOAT,
    ];
    static readonly SDL_GPUTextureFormat[] ResultFormats =
    [
        SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM, SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM,
        SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM, SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8_UNORM,
    ];

    SDL_GPUBuffer* ebuf;
    uint ecap;
    SDL_GPUBuffer* vbuf;
    SDL_GPUTransferBuffer* up;
    uint vcap, upcap;
    readonly SDL_GPUTransferBuffer* down;

    public string Driver => SDL_GetGPUDeviceDriver(dev) ?? "?";

    /// <summary>A device of its own (SDL video initialised here, the offscreen driver if there is no display).</summary>
    public GpuBaker() : this(OwnDevice(), owns: true)
    {
    }

    /// <summary>Bake on a device someone else owns (the game's or the viewer's); Dispose leaves it alone.</summary>
    public GpuBaker(SDL_GPUDevice* device) : this(device, owns: false)
    {
    }

    /// <summary>A device for bakers alone, theirs to share and the caller's to destroy, SDL's video already up: beside a window's,
    /// whose queue its frames hold up (each submission waited for one, vsync and all: docs/profiling.md, 2026-12-26).</summary>
    public static SDL_GPUDevice* DeviceForBakes()
    {
        var d = SDL_CreateGPUDevice(SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_SPIRV, Environment.GetEnvironmentVariable("FLEETWRIGHT_GPU_DEBUG") == "1", (byte*)null);
        return d != null ? d : throw new InvalidOperationException($"SDL_CreateGPUDevice: {SDL_GetError()}");
    }

    static SDL_GPUDevice* OwnDevice()
    {
        if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO))
        {
            SDL_SetHint(SDL_HINT_VIDEO_DRIVER, "offscreen");
            if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO))
                throw new InvalidOperationException($"SDL_Init: {SDL_GetError()}");
        }
        var d = SDL_CreateGPUDevice(SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_SPIRV, false, (byte*)null);
        if (d == null)
            throw new InvalidOperationException($"SDL_CreateGPUDevice: {SDL_GetError()}");
        return d;
    }

    GpuBaker(SDL_GPUDevice* device, bool owns)
    {
        dev = device;
        ownsSdl = owns;
        dsFormat = SDL_GPUTextureSupportsFormat(dev, SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D32_FLOAT_S8_UINT,
            SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D, SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET)
            ? SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D32_FLOAT_S8_UINT : SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D24_UNORM_S8_UINT;

        vs = Shader("shipbake.vert.spv", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX);
        fs = Shader("shipbake.frag.spv", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT, buffers: 1);
        resolveVs = Shader("shipresolve.vert.spv", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX);
        resolveFs = Shader("shipresolve.frag.spv", SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT, samplers: 4);

        const SDL_GPUStencilOp inc = SDL_GPUStencilOp.SDL_GPU_STENCILOP_INCREMENT_AND_WRAP;
        const SDL_GPUStencilOp dec = SDL_GPUStencilOp.SDL_GPU_STENCILOP_DECREMENT_AND_WRAP;
        const SDL_GPUStencilOp rep = SDL_GPUStencilOp.SDL_GPU_STENCILOP_REPLACE;
        const SDL_GPUStencilOp zero = SDL_GPUStencilOp.SDL_GPU_STENCILOP_ZERO;
        const SDL_GPUCompareOp eq = SDL_GPUCompareOp.SDL_GPU_COMPAREOP_EQUAL;
        const SDL_GPUCompareOp ne = SDL_GPUCompareOp.SDL_GPU_COMPAREOP_NOT_EQUAL;
        wind = Pipe(-1, inc, dec, eq, 0xF0, 0x0F);          // count the winding where the clip depth is current and the group flag clear (ref = depth << 5)
        union = Pipe(-1, rep, rep, eq, 0xF0, 0x0F);         // set coverage 1 (ref = depth << 5 | 1)
        clipPush = Pipe(-1, rep, rep, ne, 0x0F, 0xFF);      // raise the clip depth where the count is non-zero, clearing it (ref = (depth + 1) << 5)
        clipPop = Pipe(-1, dec, dec, eq, 0xE0, 0xE0);       // lower the clip depth where it is the current one (ref = depth << 5)
        groupClear = Pipe(-1, zero, zero, eq, 0x10, 0x10);  // clear the group flag (ref = 0x10)
        for (int h = 0; h < 3; h++)
        {
            cover[h] = (nint)Pipe(h, zero, zero, ne, 0x0F, 0x0F);      // paint where the count is non-zero and clear it (ref = 0)
            cover[h + 3] = (nint)Pipe(h, rep, rep, ne, 0x0F, 0x1F);    // the same in an opacity group, setting its flag (ref = 0x10)
        }
        resolve = ResolvePipe();

        var target = SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_COLOR_TARGET;
        for (int i = 0; i < 4; i++)
        {
            drawn[i] = (nint)Texture(DrawnFormats[i], target | SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER, Tile);
            results[i] = (nint)Texture(ResultFormats[i], target, OutTile);
        }
        ds = Texture(dsFormat, SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET, Tile);
        var si = new SDL_GPUSamplerCreateInfo();   // nearest: the resolve fetches
        sampler = SDL_CreateGPUSampler(dev, &si);
        var di = new SDL_GPUTransferBufferCreateInfo
        {
            usage = SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_DOWNLOAD,
            size = OutTile * OutTile * 14,
        };
        down = SDL_CreateGPUTransferBuffer(dev, &di);
    }

    /// <summary>The most a tile gives, pixels each way (with no border at all).</summary>
    const int OutTile = Tile / Samples;

    SDL_GPUShader* Shader(string name, SDL_GPUShaderStage stage, uint samplers = 0, uint buffers = 0)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
                      ?? throw new InvalidOperationException($"{name} is not embedded");
        var code = new byte[s.Length];
        s.ReadExactly(code);
        var entry = "main"u8.ToArray().Append((byte)0).ToArray();
        fixed (byte* c = code, e = entry)
        {
            var info = new SDL_GPUShaderCreateInfo
            {
                code = c,
                code_size = (nuint)code.Length,
                entrypoint = e,
                format = SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_SPIRV,
                stage = stage,
                num_uniform_buffers = name == "shipresolve.vert.spv" ? 0u : 1u,
                num_samplers = samplers,
                num_storage_buffers = buffers,
            };
            var sh = SDL_CreateGPUShader(dev, &info);
            if (sh == null)
                throw new InvalidOperationException($"shader {name}: {SDL_GetError()}");
            return sh;
        }
    }

    SDL_GPUTexture* Texture(SDL_GPUTextureFormat format, SDL_GPUTextureUsageFlags usage, int size)
    {
        var info = new SDL_GPUTextureCreateInfo
        {
            type = SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
            format = format,
            usage = usage,
            width = (uint)size,
            height = (uint)size,
            layer_count_or_depth = 1,
            num_levels = 1,
            sample_count = SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1,
        };
        var t = SDL_CreateGPUTexture(dev, &info);
        if (t == null)
            throw new InvalidOperationException($"texture {format}: {SDL_GetError()}");
        return t;
    }

    static SDL_GPUStencilOpState Op(SDL_GPUStencilOp pass, SDL_GPUCompareOp cmp) => new()
    {
        fail_op = SDL_GPUStencilOp.SDL_GPU_STENCILOP_KEEP,
        depth_fail_op = SDL_GPUStencilOp.SDL_GPU_STENCILOP_KEEP,
        pass_op = pass,
        compare_op = cmp,
    };

    /// <summary>A pipeline of the drawing pass. heights: what it writes of the heights layer, 0 none (paint), 1 the surface
    /// alone (what hangs clear), 2 the surface and the solid under it; -1: a stencil pass, no colour at all.</summary>
    SDL_GPUGraphicsPipeline* Pipe(int heights, SDL_GPUStencilOp front, SDL_GPUStencilOp back, SDL_GPUCompareOp cmp, byte cmpMask, byte writeMask)
    {
        const SDL_GPUColorComponentFlags R = SDL_GPUColorComponentFlags.SDL_GPU_COLORCOMPONENT_R, G = SDL_GPUColorComponentFlags.SDL_GPU_COLORCOMPONENT_G;
        const SDL_GPUColorComponentFlags All = R | G | SDL_GPUColorComponentFlags.SDL_GPU_COLORCOMPONENT_B | SDL_GPUColorComponentFlags.SDL_GPU_COLORCOMPONENT_A;
        var attr = new SDL_GPUVertexAttribute { location = 0, buffer_slot = 0, format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT2 };
        var buf = new SDL_GPUVertexBufferDescription { slot = 0, pitch = 8, input_rate = SDL_GPUVertexInputRate.SDL_GPU_VERTEXINPUTRATE_VERTEX };
        var ctd = stackalloc SDL_GPUColorTargetDescription[4];
        for (int i = 0; i < 4; i++)
            ctd[i] = new SDL_GPUColorTargetDescription
            {
                format = DrawnFormats[i],
                blend_state = new SDL_GPUColorTargetBlendState
                {
                    enable_blend = i < 3 && heights >= 0,
                    src_color_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE,
                    dst_color_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE_MINUS_SRC_ALPHA,
                    color_blend_op = SDL_GPUBlendOp.SDL_GPU_BLENDOP_ADD,
                    src_alpha_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE,
                    dst_alpha_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE_MINUS_SRC_ALPHA,
                    alpha_blend_op = SDL_GPUBlendOp.SDL_GPU_BLENDOP_ADD,
                    enable_color_write_mask = true,
                    color_write_mask = heights < 0 ? 0 : i < 3 ? All : heights == 2 ? R | G : heights == 1 ? R : 0,
                },
            };
        var info = new SDL_GPUGraphicsPipelineCreateInfo
        {
            vertex_shader = vs,
            fragment_shader = fs,
            vertex_input_state = new SDL_GPUVertexInputState
            {
                vertex_buffer_descriptions = &buf,
                num_vertex_buffers = 1,
                vertex_attributes = &attr,
                num_vertex_attributes = 1,
            },
            primitive_type = SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_TRIANGLELIST,
            rasterizer_state = new SDL_GPURasterizerState
            {
                fill_mode = SDL_GPUFillMode.SDL_GPU_FILLMODE_FILL,
                cull_mode = SDL_GPUCullMode.SDL_GPU_CULLMODE_NONE,
                front_face = SDL_GPUFrontFace.SDL_GPU_FRONTFACE_COUNTER_CLOCKWISE,
            },
            depth_stencil_state = new SDL_GPUDepthStencilState
            {
                enable_stencil_test = true,
                front_stencil_state = Op(front, cmp),
                back_stencil_state = Op(back, cmp),
                compare_mask = cmpMask,
                write_mask = writeMask,
            },
            target_info = new SDL_GPUGraphicsPipelineTargetInfo
            {
                color_target_descriptions = ctd,
                num_color_targets = 4,
                depth_stencil_format = dsFormat,
                has_depth_stencil_target = true,
            },
        };
        return Made(SDL_CreateGPUGraphicsPipeline(dev, &info));
    }

    SDL_GPUGraphicsPipeline* ResolvePipe()
    {
        var ctd = stackalloc SDL_GPUColorTargetDescription[4];
        for (int i = 0; i < 4; i++)
            ctd[i] = new SDL_GPUColorTargetDescription { format = ResultFormats[i] };
        var info = new SDL_GPUGraphicsPipelineCreateInfo
        {
            vertex_shader = resolveVs,
            fragment_shader = resolveFs,
            primitive_type = SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_TRIANGLELIST,
            target_info = new SDL_GPUGraphicsPipelineTargetInfo { color_target_descriptions = ctd, num_color_targets = 4 },
        };
        return Made(SDL_CreateGPUGraphicsPipeline(dev, &info));
    }

    static SDL_GPUGraphicsPipeline* Made(SDL_GPUGraphicsPipeline* p) =>
        p != null ? p : throw new InvalidOperationException($"pipeline: {SDL_GetError()}");

    /// <summary>The scene's triangles, and its chamfered outlines, on the GPU.</summary>
    void Upload(DrawList dl)
    {
        uint vsize = (uint)(dl.Verts.Count * 8), esize = (uint)(dl.Edges.Count * 16);
        void Grow(ref SDL_GPUBuffer* b, ref uint cap, uint size, SDL_GPUBufferUsageFlags usage)
        {
            if (size <= cap)
                return;
            if (b != null)
                SDL_ReleaseGPUBuffer(dev, b);
            cap = Math.Max(size, cap * 2);
            var bi = new SDL_GPUBufferCreateInfo { usage = usage, size = cap };
            b = SDL_CreateGPUBuffer(dev, &bi);
        }
        Grow(ref vbuf, ref vcap, Math.Max(vsize, 1024), SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX);
        Grow(ref ebuf, ref ecap, Math.Max(esize, 1024), SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_GRAPHICS_STORAGE_READ);
        if (vsize + esize == 0)
            return;
        if (vsize + esize > upcap)
        {
            if (up != null)
                SDL_ReleaseGPUTransferBuffer(dev, up);
            upcap = Math.Max(vsize + esize, upcap * 2);
            var ti = new SDL_GPUTransferBufferCreateInfo { usage = SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD, size = upcap };
            up = SDL_CreateGPUTransferBuffer(dev, &ti);
        }
        var p = (byte*)SDL_MapGPUTransferBuffer(dev, up, true);
        CollectionsMarshal.AsSpan(dl.Verts).CopyTo(new Span<Vector2>(p, dl.Verts.Count));
        CollectionsMarshal.AsSpan(dl.Edges).CopyTo(new Span<Vector4>(p + vsize, dl.Edges.Count));
        SDL_UnmapGPUTransferBuffer(dev, up);
        var cmd = SDL_AcquireGPUCommandBuffer(dev);
        var cp = SDL_BeginGPUCopyPass(cmd);
        void Copy(SDL_GPUBuffer* b, uint off, uint size)
        {
            if (size == 0)
                return;
            var src = new SDL_GPUTransferBufferLocation { transfer_buffer = up, offset = off };
            var dst = new SDL_GPUBufferRegion { buffer = b, offset = 0, size = size };
            SDL_UploadToGPUBuffer(cp, &src, &dst, false);
        }
        Copy(vbuf, 0, vsize);
        Copy(ebuf, vsize, esize);
        SDL_EndGPUCopyPass(cp);
        SDL_SubmitGPUCommandBuffer(cmd);
    }

    /// <summary>A scene's layers, in these materials.</summary>
    public BakedLayers Bake(Scene sc, Materials materials)
    {
        var dl = Lower.Run(sc, Samples);
        int w = sc.WidthPx, h = sc.HeightPx;
        double pxPerM = sc.Scale;
        var strips = File(dl);
        Upload(dl);
        var boxes = Boxes(dl);
        var o = new BakedLayers(new Image8(w, h, 4), new Image8(w, h, 4), new Image8(w, h, 4), new Image8(w, h, 2));
        Image8[] layers = [o.Colour, o.Normal, o.Material, o.Height];
        int border = (int)Math.Ceiling(ReachM * pxPerM) + 2, step = Tile / Samples - 2 * border;
        if (w <= Tile / Samples && h <= Tile / Samples)   // one tile holds it all: nothing past its edges to miss
            (border, step) = (0, Tile / Samples);
        for (int ty = 0; ty < h; ty += step)
            for (int tx = 0; tx < w; tx += step)
                BakeTile(dl, boxes, strips, materials, sc, layers, tx, ty, Math.Min(step, w - tx), Math.Min(step, h - ty), border);
        return o;
    }

    /// <summary>An outline's edges filed by strips along the canvas (N of them, 0: it isn't; the first's entry at First).</summary>
    readonly record struct Strips(int First, int N, float Left, float PerPx);

    /// <summary>The long outlines' edges filed by where they lie along the canvas, after the list's own: an entry a strip (its first edge
    /// and how many), then each strip's edges, those the chamfer can reach from it. The shader asks every sample's distance to its
    /// outline, and a deck's has hundreds of edges, all but a few of them far off.</summary>
    static Strips[] File(DrawList dl)
    {
        const int Few = 12;
        const float Wide = 48;   // samples
        var filed = new Strips[dl.Ops.Count];
        for (int i = 0; i < filed.Length; i++)
        {
            var op = dl.Ops[i];
            if (op.Kind != OpKind.Fill || op.Edges <= Few || op.Relief.BevelPx <= 0)
                continue;
            float left = float.PositiveInfinity, right = float.NegativeInfinity, reach = op.Relief.BevelPx + 1;
            for (int e = op.FirstEdge; e < op.FirstEdge + op.Edges; e++)
                (left, right) = (Math.Min(left, Math.Min(dl.Edges[e].X, dl.Edges[e].Z)), Math.Max(right, Math.Max(dl.Edges[e].X, dl.Edges[e].Z)));
            int n = Math.Clamp((int)((right - left) / Wide), 1, 512), first = dl.Edges.Count;
            if (n < 2)
                continue;
            float wide = (right - left) / n;
            for (int k = 0; k < n; k++)
                dl.Edges.Add(default);
            for (int k = 0; k < n; k++)
            {
                float from = left + k * wide - reach, to = left + (k + 1) * wide + reach;
                int at = dl.Edges.Count;
                for (int e = op.FirstEdge; e < op.FirstEdge + op.Edges; e++)
                    if (dl.Edges[e] is var ab && Math.Min(ab.X, ab.Z) <= to && Math.Max(ab.X, ab.Z) >= from)
                        dl.Edges.Add(ab);
                dl.Edges[first + k] = new Vector4(at, dl.Edges.Count - at, 0, 0);
            }
            filed[i] = new Strips(first, n, left, 1 / wide);
        }
        return filed;
    }

    /// <summary>Each op's box, canvas samples: its corners' least x and y, then their most.</summary>
    static Vector4[] Boxes(DrawList dl)
    {
        var verts = CollectionsMarshal.AsSpan(dl.Verts);
        var boxes = new Vector4[dl.Ops.Count];
        for (int i = 0; i < boxes.Length; i++)
        {
            var op = dl.Ops[i];
            Vector2 lo = new(float.PositiveInfinity), hi = new(float.NegativeInfinity);
            foreach (var v in verts.Slice(op.First, op.Count))
                (lo, hi) = (Vector2.Min(lo, v), Vector2.Max(hi, v));
            boxes[i] = new Vector4(lo, hi.X, hi.Y);
        }
        return boxes;
    }

    void BakeTile(DrawList dl, Vector4[] boxes, Strips[] strips, Materials materials, Scene sc, Image8[] layers, int tx, int ty, int tw, int th, int border)
    {
        var cmd = SDL_AcquireGPUCommandBuffer(dev);
        var targets = stackalloc SDL_GPUColorTargetInfo[4];
        for (int i = 0; i < 4; i++)
            targets[i] = new SDL_GPUColorTargetInfo
            {
                texture = (SDL_GPUTexture*)drawn[i], load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR, store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE,
            };
        var dti = new SDL_GPUDepthStencilTargetInfo
        {
            texture = ds,
            load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
            store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_DONT_CARE,
            stencil_load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
            stencil_store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_DONT_CARE,
        };
        int ox = (tx - border) * Samples, oy = (ty - border) * Samples;   // the drawn tile's corner, samples
        var pass = SDL_BeginGPURenderPass(cmd, targets, 4, &dti);
        if (dl.Verts.Count > 0)
        {
            // only what the resolve can read of the tile: its own pixels, the border round them, and as far past as AO looks
            int look = (int)Math.Ceiling(ReachM * sc.Scale) + 2;
            int dw = Math.Min(Tile, (2 * border + tw + look) * Samples), dh = Math.Min(Tile, (2 * border + th + look) * Samples);
            var bind = new SDL_GPUBufferBinding { buffer = vbuf, offset = 0 };
            SDL_BindGPUVertexBuffers(pass, 0, &bind, 1);
            var e = ebuf;
            SDL_BindGPUFragmentStorageBuffers(pass, 0, &e, 1);
            var xf = new Vector4(2f / Tile, -2f / Tile, -1f - 2f * ox / Tile, 1f + 2f * oy / Tile);
            SDL_PushGPUVertexUniformData(cmd, 0, (nint)(&xf), 16);
            Draw(cmd, pass, dl, boxes, strips, new Vector4(ox - 1, oy - 1, ox + dw + 1, oy + dh + 1), materials, sc);
        }
        SDL_EndGPURenderPass(pass);

        for (int i = 0; i < 4; i++)
            targets[i].texture = (SDL_GPUTexture*)results[i];
        pass = SDL_BeginGPURenderPass(cmd, targets, 4, null);
        SDL_BindGPUGraphicsPipeline(pass, resolve);
        // only what's read back (not by a scissor: SDL's debug layer, several bakers at once, held some to another's target and stopped)
        var view = new SDL_GPUViewport { w = tw, h = th, max_depth = 1 };
        SDL_SetGPUViewport(pass, &view);
        var tex = stackalloc SDL_GPUTextureSamplerBinding[4];
        for (int i = 0; i < 4; i++)
            tex[i] = new SDL_GPUTextureSamplerBinding { texture = (SDL_GPUTexture*)drawn[i], sampler = sampler };
        SDL_BindGPUFragmentSamplers(pass, 0, tex, 4);
        var rp = stackalloc Vector4[2];
        rp[0] = new Vector4(border * Samples, border * Samples, Samples, (float)(sc.Scale * Samples));
        rp[1] = new Vector4((float)MaxSlope, (float)AoStrength, (float)(1 / (255 * sc.HeightStepM)), sc.Worn.X);
        SDL_PushGPUFragmentUniformData(cmd, 0, (nint)rp, 32);
        SDL_DrawGPUPrimitives(pass, 3, 1, 0, 0);
        SDL_EndGPURenderPass(pass);

        var cp = SDL_BeginGPUCopyPass(cmd);
        uint off = 0;
        var at = stackalloc uint[4];
        for (int i = 0; i < 4; i++)
        {
            var region = new SDL_GPUTextureRegion { texture = (SDL_GPUTexture*)results[i], w = (uint)tw, h = (uint)th, d = 1 };
            var tinfo = new SDL_GPUTextureTransferInfo { transfer_buffer = down, offset = off, pixels_per_row = (uint)tw, rows_per_layer = (uint)th };
            SDL_DownloadFromGPUTexture(cp, &region, &tinfo);
            at[i] = off;
            off += (uint)(tw * th * layers[i].Channels);
        }
        SDL_EndGPUCopyPass(cp);
        var fence = SDL_SubmitGPUCommandBufferAndAcquireFence(cmd);
        SDL_WaitForGPUFences(dev, true, &fence, 1);
        SDL_ReleaseGPUFence(dev, fence);
        var px = (byte*)SDL_MapGPUTransferBuffer(dev, down, false);
        for (int i = 0; i < 4; i++)
        {
            var im = layers[i];
            int c = im.Channels;
            for (int y = 0; y < th; y++)
                new Span<byte>(px + at[i] + y * tw * c, tw * c).CopyTo(im.Data.AsSpan(((ty + y) * im.Width + tx) * c, tw * c));
        }
        SDL_UnmapGPUTransferBuffer(dev, down);
    }

    /// <summary>shipbake.frag's Paint block.</summary>
    struct BakePaint
    {
        public Vector4 Colour, P0, P1, Relief, Material, Frame, Worn, Strips;
    }

    static void Use(SDL_GPURenderPass* pass, ref SDL_GPUGraphicsPipeline* bound, SDL_GPUGraphicsPipeline* p, int stencilRef)
    {
        if (p != bound)
        {
            SDL_BindGPUGraphicsPipeline(pass, p);
            bound = p;
        }
        SDL_SetGPUStencilReference(pass, (byte)stencilRef);
    }

    /// <summary>The ops in order, but those whose box is clear of the part of the canvas the tile draws: they'd touch no sample (a
    /// clip's depth still counts).</summary>
    void Draw(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, DrawList dl, Vector4[] boxes, Strips[] strips, Vector4 part, Materials materials, Scene sc)
    {
        int depth = 0;
        SDL_GPUGraphicsPipeline* bound = null;
        var frame = new Vector4((float)sc.X, (float)sc.Y, (float)(1 / (sc.Scale * Samples)), sc.Seed);
        for (int i = 0; i < boxes.Length; i++)
        {
            var op = dl.Ops[i];
            if (op.Count == 0)
                continue;
            var box = boxes[i];
            if (box.X > part.Z || box.Z < part.X || box.Y > part.W || box.W < part.Y)
            {
                depth += op.Kind == OpKind.PushClip ? 1 : op.Kind == OpKind.PopClip ? -1 : 0;
                continue;
            }
            uint n = (uint)op.Count, first = (uint)op.First;
            switch (op.Kind)
            {
                case OpKind.Fill:
                    {
                        if (op.Union)
                            Use(pass, ref bound, union, depth << 5 | 1);
                        else
                            Use(pass, ref bound, wind, depth << 5);
                        SDL_DrawGPUPrimitives(pass, n, 1, first, 0);
                        var (rough, metal) = materials[op.Mat];
                        var paint = new BakePaint
                        {
                            Colour = op.Colour, P0 = op.Relief.P0, P1 = op.Relief.P1,
                            Relief = new Vector4((float)op.Relief.Kind, op.Edges > 0 ? op.Relief.BevelPx : 0, op.Relief.BevelM, strips[i].N > 0 ? strips[i].First : op.FirstEdge),
                            Material = new Vector4((float)rough, (float)metal, (float)op.Finish, op.Edges), Frame = frame, Worn = sc.Worn,
                            Strips = new Vector4(strips[i].Left, strips[i].PerPx, strips[i].N, 0),
                        };
                        if (op.Finish >= Finish.Soot)
                            paint.P0 = op.Mark;
                        SDL_PushGPUFragmentUniformData(cmd, 0, (nint)(&paint), (uint)sizeof(BakePaint));
                        int h = op.Relief.Kind == 0 ? 0 : op.Relief.Hangs ? 1 : 2;
                        Use(pass, ref bound, (SDL_GPUGraphicsPipeline*)cover[op.InGroup ? h + 3 : h], op.InGroup ? 0x10 : 0);
                        SDL_DrawGPUPrimitives(pass, n, 1, first, 0);
                        break;
                    }
                case OpKind.PushClip:
                    Use(pass, ref bound, wind, depth << 5);
                    SDL_DrawGPUPrimitives(pass, n, 1, first, 0);
                    depth++;
                    Use(pass, ref bound, clipPush, depth << 5);
                    SDL_DrawGPUPrimitives(pass, n, 1, first, 0);
                    break;
                case OpKind.PopClip:
                    Use(pass, ref bound, clipPop, depth << 5);
                    SDL_DrawGPUPrimitives(pass, n, 1, first, 0);
                    depth--;
                    break;
                case OpKind.GroupEnd:
                    Use(pass, ref bound, groupClear, 0x10);
                    SDL_DrawGPUPrimitives(pass, n, 1, first, 0);
                    break;
            }
        }
    }

    public void Dispose()
    {
        if (dev == null)
            return;
        SDL_WaitForGPUIdle(dev);
        foreach (var p in new[] { (nint)wind, (nint)union, (nint)clipPush, (nint)clipPop, (nint)groupClear, (nint)resolve }.Concat(cover))
            SDL_ReleaseGPUGraphicsPipeline(dev, (SDL_GPUGraphicsPipeline*)p);
        foreach (var t in drawn.Concat(results).Append((nint)ds))
            SDL_ReleaseGPUTexture(dev, (SDL_GPUTexture*)t);
        SDL_ReleaseGPUSampler(dev, sampler);
        if (ebuf != null)
            SDL_ReleaseGPUBuffer(dev, ebuf);
        if (vbuf != null)
            SDL_ReleaseGPUBuffer(dev, vbuf);
        if (up != null)
            SDL_ReleaseGPUTransferBuffer(dev, up);
        SDL_ReleaseGPUTransferBuffer(dev, down);
        SDL_ReleaseGPUShader(dev, vs);
        SDL_ReleaseGPUShader(dev, fs);
        SDL_ReleaseGPUShader(dev, resolveVs);
        SDL_ReleaseGPUShader(dev, resolveFs);
        if (ownsSdl)
        {
            SDL_DestroyGPUDevice(dev);
            SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_VIDEO);   // reference-counted: another baker may still use it
        }
    }
}
