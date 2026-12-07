using System.Buffers.Binary;

namespace ZZMI.IconsEditor.Core;

/// <summary>Rewrites an encoded PNG to the chunk layout of the original tool: IHDR, sRGB, gAMA, IDAT, IEND.</summary>
internal static class PngChunks
{
    private const int SignatureLength = 8;
    private const int HeaderLength = 24;
    private const int WidthOffset = 16;
    private const int HeightOffset = 20;
    private const uint Gamma = 45455;
    private const int ChunkOverheadBytes = 12;
    private const uint CrcInitial = 0xFFFFFFFF;
    private const uint CrcFinalXor = 0xFFFFFFFF;

    private static readonly uint[] CrcTable = BuildCrcTable();

    private static ReadOnlySpan<byte> Signature => [137, 80, 78, 71, 13, 10, 26, 10];

    private static ReadOnlySpan<byte> IhdrChunkStart => "\0\0\0\rIHDR"u8;

    // Reads the signature, the IHDR chunk and the width/height it declares; a caller decides what to do with a rejection.
    internal static bool ReadHeader(ReadOnlySpan<byte> png, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (png.Length < HeaderLength || !png[..SignatureLength].SequenceEqual(Signature)
            || !png.Slice(SignatureLength, IhdrChunkStart.Length).SequenceEqual(IhdrChunkStart))
            return false;

        width = BinaryPrimitives.ReadInt32BigEndian(png[WidthOffset..]);
        height = BinaryPrimitives.ReadInt32BigEndian(png[HeightOffset..]);
        return true;
    }

    // The header straight from disk (the DefaultIcons pattern, extracted): a short file is
    // "no header", never a buffered whole-file read.
    internal static bool ReadHeaderFile(string path, out int width, out int height)
    {
        width = 0;
        height = 0;
        using var stream = File.OpenRead(path);
        Span<byte> header = stackalloc byte[HeaderLength];
        return stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) == header.Length
            && ReadHeader(header, out width, out height);
    }

    public static byte[] Normalize(byte[] png)
    {
        using var output = new MemoryStream(png.Length + 32);
        output.Write(png.AsSpan(0, SignatureLength));

        var position = SignatureLength;
        while (position + ChunkOverheadBytes <= png.Length)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(position));
            var type = png.AsSpan(position + 4, 4);
            var chunk = png.AsSpan(position, length + ChunkOverheadBytes);
            position += length + ChunkOverheadBytes;

            // Mirrors the original tool's PNG (IHDR, sRGB, gAMA, IDAT, IEND), so Skia's other ancillary chunks are dropped on purpose.
            if (type.SequenceEqual("IHDR"u8))
            {
                output.Write(chunk);
                Write(output, "sRGB"u8, [0]);
                Write(output, "gAMA"u8, BigEndian(Gamma));
            }
            else if (type.SequenceEqual("IDAT"u8) || type.SequenceEqual("IEND"u8))
            {
                output.Write(chunk);
            }
        }

        return output.ToArray();
    }

    private static byte[] BigEndian(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return bytes;
    }

    private static void Write(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(word, (uint)data.Length);
        output.Write(word);
        output.Write(type);
        output.Write(data);

        var crc = Crc(Crc(CrcInitial, type), data) ^ CrcFinalXor;
        BinaryPrimitives.WriteUInt32BigEndian(word, crc);
        output.Write(word);
    }

    private static uint Crc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (var value in data)
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);

        return crc;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < table.Length; n++)
        {
            var c = n;
            for (var bit = 0; bit < 8; bit++)
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;

            table[n] = c;
        }

        return table;
    }
}
