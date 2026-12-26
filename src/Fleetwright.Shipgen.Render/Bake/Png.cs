using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Fleetwright.Shipgen.Render.Bake;

/// <summary>An 8-bit image: RGBA (straight alpha) or grey, rows top to bottom.</summary>
public sealed class Image8
{
    public readonly int Width, Height, Channels;
    public readonly byte[] Data;

    public Image8(int width, int height, int channels) : this(width, height, channels, new byte[width * height * channels])
    {
    }

    Image8(int width, int height, int channels, byte[] data) => (Width, Height, Channels, Data) = (width, height, channels, data);

    /// <summary>One whose every byte is about to be written: whatever was in its memory until then.</summary>
    internal static Image8 Unwritten(int width, int height, int channels) =>
        new(width, height, channels, GC.AllocateUninitializedArray<byte>(width * height * channels));
}

/// <summary>Just enough PNG: writes 8-bit RGBA or grey, reads the same (non-interlaced, any filter), which is what
/// cairosvg and PIL wrote for the goldens.</summary>
public static class Png
{
    static readonly byte[] Sig = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0d, 0x0a, 0x1a, 0x0a];

    public static void Save(string path, Image8 im)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var fs = File.Create(path);
        fs.Write(Sig);
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, im.Width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), im.Height);
        ihdr[8] = 8;
        ihdr[9] = (byte)(im.Channels switch { 4 => 6, 2 => 4, _ => 0 });   // two channels: grey and alpha
        Chunk(fs, "IHDR", ihdr);
        int stride = im.Width * im.Channels;
        using var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Optimal, leaveOpen: true))
        {
            var row = new byte[stride + 1];
            var prev = new byte[stride];
            for (int y = 0; y < im.Height; y++)
            {
                // filter "up" for every row but the first: cheap and good on flat sprites
                var cur = im.Data.AsSpan(y * stride, stride);
                row[0] = (byte)(y == 0 ? 0 : 2);
                for (int i = 0; i < stride; i++)
                    row[i + 1] = (byte)(cur[i] - (y == 0 ? 0 : prev[i]));
                z.Write(row);
                cur.CopyTo(prev);
            }
        }
        Chunk(fs, "IDAT", raw.ToArray());
        Chunk(fs, "IEND", []);
    }

    static void Chunk(Stream s, string type, byte[] data)
    {
        Span<byte> b4 = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(b4, data.Length);
        s.Write(b4);
        var td = new byte[4 + data.Length];
        for (int i = 0; i < 4; i++)
            td[i] = (byte)type[i];
        data.CopyTo(td, 4);
        s.Write(td);
        BinaryPrimitives.WriteUInt32BigEndian(b4, HullArt.Crc32(td));
        s.Write(b4);
    }

    public static Image8 Load(string path)
    {
        var f = File.ReadAllBytes(path);
        if (!f.AsSpan(0, 8).SequenceEqual(Sig))
            throw new InvalidDataException($"{path}: not a PNG");
        int pos = 8, w = 0, h = 0, ch = 0;
        using var idat = new MemoryStream();
        while (pos < f.Length)
        {
            int len = BinaryPrimitives.ReadInt32BigEndian(f.AsSpan(pos));
            string type = System.Text.Encoding.ASCII.GetString(f, pos + 4, 4);
            var data = f.AsSpan(pos + 8, len);
            if (type == "IHDR")
            {
                w = BinaryPrimitives.ReadInt32BigEndian(data);
                h = BinaryPrimitives.ReadInt32BigEndian(data[4..]);
                if (data[8] != 8 || data[12] != 0 || data[9] is not (6 or 0 or 2 or 4))
                    throw new InvalidDataException($"{path}: only 8-bit non-interlaced RGBA, RGB, grey or grey+alpha");
                ch = data[9] switch { 6 => 4, 2 => 3, 4 => 2, _ => 1 };
            }
            else if (type == "IDAT")
                idat.Write(data);
            pos += 12 + len;
        }
        idat.Position = 0;
        using var z = new ZLibStream(idat, CompressionMode.Decompress);
        int stride = w * ch;
        var raw = new byte[(stride + 1) * h];
        z.ReadExactly(raw);
        var px = new byte[stride * h];
        for (int y = 0; y < h; y++)
        {
            int ft = raw[y * (stride + 1)];
            var src = raw.AsSpan(y * (stride + 1) + 1, stride);
            var dst = px.AsSpan(y * stride, stride);
            var up = y > 0 ? px.AsSpan((y - 1) * stride, stride) : new byte[stride];
            for (int i = 0; i < stride; i++)
            {
                int a = i >= ch ? dst[i - ch] : 0, b = up[i], c = i >= ch ? up[i - ch] : 0;
                int pred = ft switch
                {
                    0 => 0,
                    1 => a,
                    2 => b,
                    3 => (a + b) / 2,
                    4 => Paeth(a, b, c),
                    _ => throw new InvalidDataException($"{path}: filter {ft}"),
                };
                dst[i] = (byte)(src[i] + pred);
            }
        }
        // widen grey+alpha and RGB to the two layouts the rest uses
        if (ch == 4 || ch == 1)
        {
            var im = new Image8(w, h, ch);
            px.CopyTo(im.Data, 0);
            return im;
        }
        var o = new Image8(w, h, 4);
        for (int i = 0; i < w * h; i++)
            if (ch == 3)
                (o.Data[i * 4], o.Data[i * 4 + 1], o.Data[i * 4 + 2], o.Data[i * 4 + 3]) = (px[i * 3], px[i * 3 + 1], px[i * 3 + 2], 255);
            else
                (o.Data[i * 4], o.Data[i * 4 + 1], o.Data[i * 4 + 2], o.Data[i * 4 + 3]) = (px[i * 2], px[i * 2], px[i * 2], px[i * 2 + 1]);
        return o;
    }

    static int Paeth(int a, int b, int c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }
}

/// <summary>Mip atlases (ShipSprites.MipRects' packing): colour layers halve with a 2x2 box on premultiplied alpha (no
/// dark fringes), the height map with a 2x2 max (a coarser level never lowers a column, so shadows stay long
/// enough).</summary>
public static class Mips
{
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]   // every pixel of a sprite, a few times a ship
    public static Image8 Half(Image8 im, bool max)
    {
        if (im.Width % 2 != 0 || im.Height % 2 != 0)
            throw new ArgumentException($"odd size {im.Width}x{im.Height}");
        var o = new Image8(im.Width / 2, im.Height / 2, im.Channels);
        int c = im.Channels, wide = im.Width * c;
        for (int y = 0; y < o.Height; y++)
        {
            ReadOnlySpan<byte> p = im.Data.AsSpan(2 * y * wide, wide), q = im.Data.AsSpan((2 * y + 1) * wide, wide);
            var to = o.Data.AsSpan(y * o.Width * c, o.Width * c);
            if (max)
            {
                int done = 0;
                if (c == 2)
                    for (; done + 8 <= to.Length; done += 8)
                    {
                        var m = Vector128.Max(Vector128.Create(p.Slice(2 * done, 16)), Vector128.Create(q.Slice(2 * done, 16))).AsUInt32();
                        // the two pixels of each pair over each other: the low half of each 32 bits
                        var best = Vector128.Max(m.AsByte(), (m >>> 16).AsByte()).AsUInt32() & Vector128.Create(0xFFFFu);
                        MemoryMarshal.Write(to[done..], Vector128.Narrow(best, best).AsUInt64().ToScalar());
                    }
                for (int oi = done; oi < to.Length; oi += c)
                    for (int k = 0; k < c; k++)
                    {
                        int i = 2 * oi + k;
                        to[oi + k] = Math.Max(Math.Max(p[i], p[i + c]), Math.Max(q[i], q[i + c]));
                    }
                continue;
            }
            // premultiply, average, unpremultiply
            for (int oi = 0; oi + 4 <= to.Length; oi += 4)
            {
                int i = 2 * oi, a0 = p[i + 3], a1 = p[i + 7], a2 = q[i + 3], a3 = q[i + 7];
                if ((a0 | a1 | a2 | a3) == 0)
                    continue;   // nothing there: left clear
                if ((a0 & a1 & a2 & a3) == 255)
                {
                    // solid: the plain mean, a half to the even as Math.Round has it
                    for (int k = 0; k < 3; k++)
                        to[oi + k] = Quarter(p[i + k] + p[i + 4 + k] + q[i + k] + q[i + 4 + k]);
                    to[oi + 3] = 255;
                    continue;
                }
                double l0 = a0 / 255.0, l1 = a1 / 255.0, l2 = a2 / 255.0, l3 = a3 / 255.0, a = l0 + l1 + l2 + l3;
                for (int k = 0; k < 3; k++)
                    to[oi + k] = (byte)Math.Clamp(Math.Round((p[i + k] * l0 + p[i + 4 + k] * l1 + q[i + k] * l2 + q[i + 4 + k] * l3) / a), 0, 255);
                to[oi + 3] = (byte)Math.Clamp(Math.Round(a / 4 * 255), 0, 255);
            }
        }
        return o;
    }

    /// <summary>A quarter of a sum of bytes to the nearest, a half to the even.</summary>
    internal static byte Quarter(int sum)
    {
        int q = sum >> 2, left = sum & 3;
        return (byte)(q + (left > 2 || left == 2 && (q & 1) != 0 ? 1 : 0));
    }

    /// <summary>A height map at half the size: the tallest solid of the four, so a coarser level never lowers a column; and what
    /// hangs clear over it where at least two of them have it, so a yard goes with its colour rather than growing to a
    /// pixel's width.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static Image8 Heights(Image8 im)
    {
        if (im.Channels != 2)
            throw new ArgumentException("a height map has two channels");
        var o = Half(im, max: true);
        int row = im.Width * 2;
        for (int y = 0; y < o.Height; y++)
            for (int x = 0; x < o.Width; x++)
            {
                int i = 2 * y * row + 4 * x + 1, n = 0;
                foreach (int k in (ReadOnlySpan<int>)[i, i + 2, i + row, i + row + 2])
                    n += im.Data[k] > 0 ? 1 : 0;
                if (n < 2)
                    o.Data[(y * o.Width + x) * 2 + 1] = 0;
            }
        return o;
    }

    /// <summary>The pixels a side of a ceiling's finest cell (<see cref="Ceilings"/>; shipshadow.glsl's CeilCell).</summary>
    public const int CeilingCell = 8;

    /// <summary>A height map's ceilings: the most anything stands or hangs in cells of 8, 16, 32 and 64 of its pixels a side,
    /// so a shadow's ray passes over a whole cell it clears (docs/visuals/ship-lighting.md "The march"). A coarser level of the
    /// map never stands over its own cell's ceiling. Padded with nothing to whole cells of the coarsest.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static Image8[] Ceilings(Image8 height)
    {
        if (height.Channels != 2)
            throw new ArgumentException("a height map has two channels");
        const int Levels = 4, Coarsest = CeilingCell << (Levels - 1);
        var o = new Image8((height.Width + Coarsest - 1) / Coarsest * (Coarsest / CeilingCell),
            (height.Height + Coarsest - 1) / Coarsest * (Coarsest / CeilingCell), 1);
        for (int y = 0; y < height.Height; y++)
        {
            var row = height.Data.AsSpan(y * height.Width * 2, height.Width * 2);
            var cells = o.Data.AsSpan(y / CeilingCell * o.Width, o.Width);
            for (int i = 0; i < row.Length; i++)
                if (row[i] > cells[i / (2 * CeilingCell)])
                    cells[i / (2 * CeilingCell)] = row[i];
        }
        var levels = new Image8[Levels];
        levels[0] = o;
        for (int k = 1; k < Levels; k++)
        {
            var a = levels[k - 1];
            var b = levels[k] = new Image8(a.Width / 2, a.Height / 2, 1);
            for (int i = 0; i < a.Data.Length; i++)
            {
                int j = i / a.Width / 2 * b.Width + i % a.Width / 2;
                b.Data[j] = Math.Max(b.Data[j], a.Data[i]);
            }
        }
        return levels;
    }

    /// <summary>Every channel of a's pixels by what <paramref name="alpha"/> covers (its fourth channel), into to, which may be a's own
    /// (its fourth channel then stays when <paramref name="keepAlpha"/>): (v a + 127) / 255.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void Premultiply(ReadOnlySpan<byte> a, ReadOnlySpan<byte> alpha, Span<byte> to, bool keepAlpha)
    {
        var from = MemoryMarshal.Cast<byte, uint>(a);
        var cover = MemoryMarshal.Cast<byte, uint>(alpha);
        var o = MemoryMarshal.Cast<byte, uint>(to);
        for (int i = 0; i < o.Length; i++)
        {
            uint l = cover[i] >> 24, v = from[i];
            if (l == 255)
                o[i] = v;
            else if (l == 0)
                o[i] = keepAlpha ? v & 0xFF000000 : 0;
            else
                o[i] = Of(v & 255, l) | Of(v >> 8 & 255, l) << 8 | Of(v >> 16 & 255, l) << 16 | (keepAlpha ? v >> 24 : Of(v >> 24, l)) << 24;
        }
        static uint Of(uint v, uint l) => (v * l + 127) / 255;
    }

    /// <summary>Half the size, every channel the mean of its four pixels.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static Image8 Mean(Image8 im)
    {
        int c = im.Channels, row = im.Width * c;
        var o = new Image8(im.Width / 2, im.Height / 2, c);
        if (c == 4)
        {
            for (int y = 0; y < o.Height; y++)
            {
                var p = MemoryMarshal.Cast<byte, ulong>(im.Data.AsSpan(2 * y * row, o.Width * 8));   // two pixels each
                var q = MemoryMarshal.Cast<byte, ulong>(im.Data.AsSpan((2 * y + 1) * row, o.Width * 8));
                var to = MemoryMarshal.Cast<byte, uint>(o.Data.AsSpan(y * o.Width * 4, o.Width * 4));
                for (int x = 0; x < to.Length; x++)
                {
                    if ((p[x] | q[x]) == 0)
                        continue;
                    var sum = Vector128.WidenLower(Vector128.CreateScalar(p[x]).AsByte()) + Vector128.WidenLower(Vector128.CreateScalar(q[x]).AsByte());
                    var mean = Vector64.ShiftRightLogical(sum.GetLower() + sum.GetUpper() + Vector64.Create((ushort)2), 2);
                    to[x] = Vector64.Narrow(mean, mean).AsUInt32().ToScalar();
                }
            }
            return o;
        }
        for (int y = 0; y < o.Height; y++)
            for (int x = 0; x < o.Width; x++)
                for (int k = 0; k < c; k++)
                {
                    int i = 2 * y * row + 2 * x * c + k;
                    o.Data[(y * o.Width + x) * c + k] = (byte)((im.Data[i] + im.Data[i + c] + im.Data[i + row] + im.Data[i + row + c] + 2) / 4);
                }
        return o;
    }

    /// <summary>Level 0 and its halvings packed at rects ([x, y, w, h] each, level 0 first).</summary>
    public static Image8 Atlas(Image8 im, IReadOnlyList<long[]> rects, bool max)
    {
        var r1 = rects.Count > 1 ? rects[1] : null;
        int w = r1 != null ? (int)(r1[0] + r1[2]) : im.Width;
        var atlas = new Image8(w, im.Height, im.Channels);
        var level = im;
        for (int k = 0; k < rects.Count; k++)
        {
            var r = rects[k];
            if (k > 0)
                level = max ? Heights(level) : Half(level, max);
            int x0 = (int)r[0], y0 = (int)r[1];
            if (level.Width != r[2] || level.Height != r[3])
                throw new InvalidOperationException($"mip {k}: {level.Width}x{level.Height} vs rect [{string.Join(", ", r)}]");
            int c = im.Channels;
            for (int y = 0; y < level.Height; y++)
                Buffer.BlockCopy(level.Data, y * level.Width * c, atlas.Data, ((y0 + y) * atlas.Width + x0) * c, level.Width * c);
        }
        return atlas;
    }
}
