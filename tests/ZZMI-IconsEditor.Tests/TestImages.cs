using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using SkiaSharp;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

internal static class TestImages
{
    // A bundled-style default written under the caller's temp mod folder. Discovery reads it on the
    // next open; callers use the returned path to replace, delete or compare it.
    internal static string WriteDefault(string directory, string relativePath, int size)
    {
        var path = Path.Combine(directory, "editor", "defaults", relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, SolidPng(size, SKColors.Green));
        return path;
    }

    // Alice's circle (256x256) and rectangle (128x64) defaults next to her menu card, so discovery finds all three shapes.
    internal static void WriteShapeDefaults(string directory)
    {
        WriteDefault(directory, "female/alice/default/default.circle.4c8624e0.png", 256, 256);
        WriteDefault(directory, "female/alice/default/default.rectangle.93ef2127.png", 128, 64);
    }

    internal static string WriteDefault(string directory, string relativePath, int width, int height)
    {
        var path = Path.Combine(directory, "editor", "defaults", relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, SolidPng(width, height, SKColors.Green));
        return path;
    }

    internal static byte[] SolidPng(int size, SKColor color) => SolidPng(size, size, color);

    internal static byte[] SolidPng(int width, int height, SKColor color)
    {
        using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        bitmap.Erase(color);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>A PNG whose top half is white and bottom half black, so a vertical flip is detectable.</summary>
    internal static byte[] TopWhiteBottomBlackPng(int size)
    {
        using var bitmap = new SKBitmap(size, size, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using (var canvas = new SKCanvas(bitmap))
        {
            using var white = new SKPaint { Color = SKColors.White };
            using var black = new SKPaint { Color = SKColors.Black };
            canvas.DrawRect(0, 0, size, size / 2f, white);
            canvas.DrawRect(0, size / 2f, size, size - size / 2f, black);
        }

        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>The same image vertically flipped, mirroring how a stored game-orientation texture looks.</summary>
    internal static byte[] FlipVertical(byte[] png)
    {
        using var source = SKBitmap.Decode(png);
        using var flipped = new SKBitmap(source.Width, source.Height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using (var canvas = new SKCanvas(flipped))
        {
            // Mirror about the horizontal mid-line: y' = height - y.
            canvas.Translate(0, source.Height);
            canvas.Scale(1, -1);
            canvas.DrawImage(SKImage.FromBitmap(source), new SKRect(0, 0, source.Width, source.Height),
                new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None));
        }

        using var data = flipped.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>A JPEG whose left half is red and right half blue, tagged with the given EXIF orientation.</summary>
    internal static byte[] TwoToneJpeg(int width, int height, ushort orientation)
    {
        using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using (var canvas = new SKCanvas(bitmap))
        {
            using var red = new SKPaint { Color = SKColors.Red };
            using var blue = new SKPaint { Color = SKColors.Blue };
            canvas.DrawRect(0, 0, width / 2f, height, red);
            canvas.DrawRect(width / 2f, 0, width / 2f, height, blue);
        }

        using var data = bitmap.Encode(SKEncodedImageFormat.Jpeg, 100);
        return WithOrientation(data.ToArray(), orientation);
    }

    /// <summary>A solid BC1 (DXT1) DDS, the format most mod packs ship.</summary>
    internal static byte[] Dds(int size)
    {
        // A plain legacy DDS: 128 header bytes (the stored 124 plus the 4-byte "DXT1" fourCC), then blocks.
        const int headerBytes = 128;
        const int blockBytes = 8;
        var blocks = (size / DdsHeader.BlockSize) * (size / DdsHeader.BlockSize);
        var bytes = new byte[headerBytes + blocks * blockBytes];
        "DDS "u8.CopyTo(bytes);
        WriteUInt32(bytes, DdsHeader.HeaderSizeOffset, DdsHeader.HeaderSize);
        WriteUInt32(bytes, DdsHeader.HeightOffset, (uint)size);
        WriteUInt32(bytes, DdsHeader.WidthOffset, (uint)size);
        WriteUInt32(bytes, DdsHeader.PixelFormatSizeOffset, DdsHeader.PixelFormatSize);
        WriteUInt32(bytes, DdsHeader.PixelFormatFlagsOffset, DdsHeader.PixelFormatFourCcFlag);
        "DXT1"u8.CopyTo(bytes.AsSpan(DdsHeader.FourCcOffset));

        for (var block = 0; block < blocks; block++)
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(headerBytes + block * blockBytes), 0xF800);

        return bytes;
    }

    internal static byte[] Zip(params (string Name, byte[] Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var entryStream = archive.CreateEntry(name).Open();
                entryStream.Write(content);
            }
        }

        return stream.ToArray();
    }

    internal static byte[] Text(string text) => Encoding.UTF8.GetBytes(text);

    internal static string[] ChunkTypes(byte[] png)
    {
        const int signatureLength = 8;
        var types = new List<string>();
        for (var position = signatureLength; position + 8 <= png.Length;)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(position));
            types.Add(Encoding.ASCII.GetString(png, position + 4, 4));
            position += length + 12;
        }

        return [.. types];
    }

    private static void WriteUInt32(byte[] bytes, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset), value);

    // A minimal little-endian TIFF block inside an APP1 segment, directly after the JPEG start marker.
    private static byte[] WithOrientation(byte[] jpeg, ushort orientation)
    {
        byte[] tiff =
        [
            .. "Exif\0\0"u8.ToArray(),
            (byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0,
            1, 0,
            0x12, 0x01, 3, 0, 1, 0, 0, 0, (byte)orientation, (byte)(orientation >> 8), 0, 0,
            0, 0, 0, 0
        ];
        var segment = new byte[4 + tiff.Length];
        segment[0] = 0xFF;
        segment[1] = 0xE1;
        BinaryPrimitives.WriteUInt16BigEndian(segment.AsSpan(2), (ushort)(tiff.Length + 2));
        tiff.CopyTo(segment, 4);

        return [.. jpeg.AsSpan(0, 2), .. segment, .. jpeg.AsSpan(2)];
    }
}
