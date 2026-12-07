using System.Buffers.Binary;
using BCnEncoder.Encoder;
using BCnEncoder.Shared;
using SkiaSharp;

namespace ZZMI.IconsEditor.Core;

internal enum DdsFormat { Bc3, Bc1 }

// The DDS header layout in one place; both the writer and the zip-import reader reference it.
// Sizes are easy to confuse: Dx10HeaderLength (148) is the full header a written file carries;
// HeaderSize (124) is only the value the file stores at HeaderSizeOffset (a fixed DDS field, not a length);
// a plain legacy DDS file is 128 bytes of header (Import's IconTexture.DdsHeaderStoredLength).
internal static class DdsHeader
{
    internal const int BlockSize = 4;

    // Total header bytes up to and including the DX10 extension (124 + 24), as written files store it.
    internal const int Dx10HeaderLength = 148;

    // The fixed value stored at offset 4 naming the DDS header structure size; not the header's total length.
    internal const uint HeaderSize = 124;
    internal const uint PixelFormatSize = 32;
    internal const uint PixelFormatFourCcFlag = 4;
    internal const uint Dx10Texture2D = 3;
    internal const int HeaderSizeOffset = 4;
    internal const int HeightOffset = 12;
    internal const int WidthOffset = 16;
    internal const int PixelFormatSizeOffset = 76;
    internal const int PixelFormatFlagsOffset = 80;
    internal const int FourCcOffset = 84;
    internal const int DxgiFormatOffset = 128;
    internal const int Dx10DimensionOffset = 132;
    internal const int Dx10ArraySizeOffset = 140;
}

/// <summary>Encodes a PNG as a single-mip sRGB DDS with a DX10 header.</summary>
internal static class DdsWriter
{
    private const uint FlagsCapsSizeFormatLinear = 0x000A1007;
    private const uint CapsTexture = 0x1000;
    private const uint Bc1UnormSrgb = 72;
    private const uint Bc3UnormSrgb = 78;
    private const uint SingleMip = 1;
    private const int LinearSizeOffset = 20;
    private const int DepthOffset = 24;
    private const int MipCountOffset = 28;
    private const int CapsOffset = 108;

    internal static bool IsCurrent(string path, int width, int height)
    {
        using var stream = File.OpenRead(path);
        Span<byte> header = stackalloc byte[DdsHeader.Dx10HeaderLength];
        if (stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) != header.Length
            || !header[..4].SequenceEqual("DDS "u8)
            || !header[DdsHeader.FourCcOffset..(DdsHeader.FourCcOffset + 4)].SequenceEqual("DX10"u8)
            || Get(header, DdsHeader.HeaderSizeOffset) != DdsHeader.HeaderSize
            || Get(header, DdsHeader.WidthOffset) != width
            || Get(header, DdsHeader.HeightOffset) != height
            || Get(header, MipCountOffset) != SingleMip
            || Get(header, DdsHeader.Dx10DimensionOffset) != DdsHeader.Dx10Texture2D
            || Get(header, DdsHeader.Dx10ArraySizeOffset) != 1)
        {
            return false;
        }

        return Get(header, DdsHeader.DxgiFormatOffset) switch
        {
            Bc1UnormSrgb => stream.Length == Length(width, height, DdsFormat.Bc1),
            Bc3UnormSrgb => stream.Length == Length(width, height),
            _ => false
        };
    }

    internal static int Length(int width, int height, DdsFormat format = DdsFormat.Bc3) =>
        DdsHeader.Dx10HeaderLength + PayloadLength(width, height, FormatInfo(format).BlockBytes);

    internal static byte[] FromPng(byte[] png, DdsFormat format = DdsFormat.Bc3)
    {
        using var bitmap = Decode(png);

        var info = FormatInfo(format);
        // Balanced is the library's own default; Fast ("low quality, especially bad with
        // gradients") was the visible blemish on the small shape textures. BestQuality is too
        // slow to run inside every save. Single-mip stays: the DX10 header contract is frozen.
        var encoder = new BcEncoder(info.Compression);
        encoder.OutputOptions.GenerateMipMaps = false;
        encoder.OutputOptions.Quality = CompressionQuality.Balanced;
        var payload = encoder.EncodeToRawBytes(bitmap.GetPixelSpan(), bitmap.Width, bitmap.Height, PixelFormat.Rgba32, 0, out _, out _);

        var dds = new byte[DdsHeader.Dx10HeaderLength + payload.Length];
        WriteHeader(dds, bitmap.Width, bitmap.Height, info.Dxgi, payload.Length);
        payload.CopyTo(dds, DdsHeader.Dx10HeaderLength);
        return dds;
    }

    // The default arm is unreachable for the closed enum but silences the unnamed-value warning;
    // a new DdsFormat member lands here and fails loudly instead of defaulting silently.
    private static (CompressionFormat Compression, uint Dxgi, int BlockBytes) FormatInfo(DdsFormat format) => format switch
    {
        DdsFormat.Bc1 => (CompressionFormat.Bc1WithAlpha, Bc1UnormSrgb, 8),
        DdsFormat.Bc3 => (CompressionFormat.Bc3, Bc3UnormSrgb, 16),
        _ => throw new ArgumentOutOfRangeException(nameof(format))
    };

    private static int PayloadLength(int width, int height, int blockBytes) =>
        (width + DdsHeader.BlockSize - 1) / DdsHeader.BlockSize * ((height + DdsHeader.BlockSize - 1) / DdsHeader.BlockSize) * blockBytes;

    private static SKBitmap Decode(byte[] png)
    {
        using var data = SKData.CreateCopy(png);
        using var codec = SKCodec.Create(data) ?? throw new ModException("texturePngUnreadable", "The texture is not a readable PNG.");

        var bitmap = new SKBitmap(new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) == SKCodecResult.Success)
            return bitmap;

        bitmap.Dispose();
        throw new ModException("texturePngDecodeFailed", "The texture PNG could not be decoded.");
    }

    private static void WriteHeader(Span<byte> dds, int width, int height, uint dxgi, int payloadLength)
    {
        "DDS "u8.CopyTo(dds);
        Put(dds, DdsHeader.HeaderSizeOffset, DdsHeader.HeaderSize);
        Put(dds, 8, FlagsCapsSizeFormatLinear);
        Put(dds, DdsHeader.HeightOffset, (uint)height);
        Put(dds, DdsHeader.WidthOffset, (uint)width);
        Put(dds, LinearSizeOffset, (uint)payloadLength);
        Put(dds, DepthOffset, 1);
        Put(dds, MipCountOffset, SingleMip);
        Put(dds, DdsHeader.PixelFormatSizeOffset, DdsHeader.PixelFormatSize);
        Put(dds, DdsHeader.PixelFormatFlagsOffset, DdsHeader.PixelFormatFourCcFlag);
        "DX10"u8.CopyTo(dds[DdsHeader.FourCcOffset..]);
        Put(dds, CapsOffset, CapsTexture);
        Put(dds, DdsHeader.DxgiFormatOffset, dxgi);
        Put(dds, DdsHeader.Dx10DimensionOffset, DdsHeader.Dx10Texture2D);
        Put(dds, DdsHeader.Dx10ArraySizeOffset, 1);
    }

    private static uint Get(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]);

    private static void Put(Span<byte> bytes, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[offset..], value);
}
