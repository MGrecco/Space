// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Buffers.Binary;
using System.IO.Compression;

namespace FirstLight.BcConvert;

/// <summary>A picture: four bytes a pixel, red green blue alpha, from the top left.</summary>
internal sealed record Picture(int Width, int Height, byte[] Pixels)
{
    public bool UsesAlpha => Enumerable.Range(0, Width * Height).Any(i => Pixels[i * 4 + 3] != 255);

    /// <summary>Reads a TGA file: plain or run-length coded, in color, grey or with
    /// a palette.</summary>
    public static Picture ReadTga(byte[] b)
    {
        int id = b[0], kind = b[2], width = BitConverter.ToUInt16(b, 12), height = BitConverter.ToUInt16(b, 14), bits = b[16];
        var (paletteStart, paletteSize, paletteBits) = (BitConverter.ToUInt16(b, 3), BitConverter.ToUInt16(b, 5), b[7]);
        if ((kind & 7) is not (1 or 2 or 3)) throw new InvalidDataException($"TGA kind {kind} is not supported");
        var at = 18 + id;
        var palette = at;
        if (b[1] == 1) at += paletteSize * ((paletteBits + 7) / 8);

        var size = (bits + 7) / 8;
        var pixels = new byte[width * height * 4];
        var packed = kind >= 8;
        int run = 0, source = 0;
        var repeat = false;
        for (var i = 0; i < width * height; i++)
        {
            if (packed)
            {
                if (run == 0) { var head = b[at++]; (run, repeat) = ((head & 127) + 1, head >= 128); source = at; if (repeat) at += size; }
                if (!repeat) { source = at; at += size; }
                run--;
            }
            else { source = at; at += size; }

            var row = (b[17] & 0x20) != 0 ? i / width : height - 1 - i / width; // most are stored bottom up
            var to = (row * width + i % width) * 4;
            var (from, depth) = (kind & 7) == 1 ? (palette + ((size == 1 ? b[source] : BitConverter.ToUInt16(b, source)) - paletteStart) * ((paletteBits + 7) / 8), (int)paletteBits) : (source, (int)bits);
            switch (depth)
            {
                case 8: pixels[to] = pixels[to + 1] = pixels[to + 2] = b[from]; pixels[to + 3] = 255; break;
                case 15 or 16:
                    var v = BitConverter.ToUInt16(b, from);
                    (pixels[to], pixels[to + 1], pixels[to + 2], pixels[to + 3]) = ((byte)((v >> 10 & 31) * 255 / 31), (byte)((v >> 5 & 31) * 255 / 31), (byte)((v & 31) * 255 / 31), 255);
                    break;
                case 24: (pixels[to], pixels[to + 1], pixels[to + 2], pixels[to + 3]) = (b[from + 2], b[from + 1], b[from], 255); break;
                case 32: (pixels[to], pixels[to + 1], pixels[to + 2], pixels[to + 3]) = (b[from + 2], b[from + 1], b[from], b[from + 3]); break;
                default: throw new InvalidDataException($"TGA files with {depth} bits a pixel are not supported");
            }
        }
        return new(width, height, pixels);
    }

    public Picture Select(Func<byte, byte, byte, byte, (byte, byte, byte)> change)
    {
        var made = new byte[Pixels.Length];
        for (var i = 0; i < made.Length; i += 4)
        {
            (made[i], made[i + 1], made[i + 2]) = change(Pixels[i], Pixels[i + 1], Pixels[i + 2], Pixels[i + 3]);
            made[i + 3] = 255;
        }
        return new(Width, Height, made);
    }

    /// <summary>Writes the picture as a PNG without alpha.</summary>
    public byte[] ToPng()
    {
        using var file = new MemoryStream();
        file.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]);
        var head = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(head, Width);
        BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), Height);
        (head[8], head[9]) = (8, 2);
        Chunk("IHDR"u8, head);
        using var packed = new MemoryStream();
        using (var zip = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            var row = new byte[1 + Width * 3];
            row[0] = 1; // each byte is stored as the difference from the pixel before
            for (var y = 0; y < Height; y++)
            {
                for (var x = 0; x < Width; x++)
                    for (var c = 0; c < 3; c++)
                        row[1 + x * 3 + c] = (byte)(Pixels[(y * Width + x) * 4 + c] - (x > 0 ? Pixels[(y * Width + x - 1) * 4 + c] : 0));
                zip.Write(row);
            }
        }
        Chunk("IDAT"u8, packed.ToArray());
        Chunk("IEND"u8, []);
        return file.ToArray();

        void Chunk(ReadOnlySpan<byte> name, byte[] body)
        {
            Span<byte> number = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(number, body.Length);
            file.Write(number);
            byte[] all = [.. name, .. body];
            file.Write(all);
            BinaryPrimitives.WriteUInt32BigEndian(number, Checksum(all));
            file.Write(number);
        }
    }

    private static uint Checksum(byte[] bytes)
    {
        var sum = 0xFFFFFFFFu;
        foreach (var b in bytes)
        {
            sum ^= b;
            for (var i = 0; i < 8; i++) sum = (sum & 1) != 0 ? sum >> 1 ^ 0xEDB88320u : sum >> 1;
        }
        return ~sum;
    }
}
