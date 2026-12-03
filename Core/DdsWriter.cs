using System.Buffers.Binary;
using BCnEncoder.Encoder;
using BCnEncoder.Shared;
using SkiaSharp;

namespace ZZMI.IconsEditor.Core;

internal enum DdsFormat { Bc3, Bc1 }

/// <summary>Encodes a PNG as a single-mip sRGB DDS with a DX10 header.</summary>
internal static class DdsWriter
{
    private const int BlockSize = 4;
    private const int HeaderLength = 148;
    private const uint HeaderSize = 124;
    private const uint PixelFormatSize = 32;
    private const uint FlagsCapsSizeFormatLinear = 0x000A1007;
    private const uint PixelFormatFourCcFlag = 4;
    private const uint CapsTexture = 0x1000;
    private const uint Bc1UnormSrgb = 72;
    private const uint Bc3UnormSrgb = 78;
    private const uint Dx10Texture2D = 3;
    private const uint SingleMip = 1;
    private const int HeaderSizeOffset = 4;
    private const int HeightOffset = 12;
    private const int WidthOffset = 16;
    private const int LinearSizeOffset = 20;
    private const int DepthOffset = 24;
    private const int MipCountOffset = 28;
    private const int PixelFormatSizeOffset = 76;
    private const int PixelFormatFlagsOffset = 80;
    private const int FourCcOffset = 84;
    private const int CapsOffset = 108;
    private const int DxgiFormatOffset = 128;
    private const int Dx10DimensionOffset = 132;
    private const int Dx10ArraySizeOffset = 140;

    internal static bool IsCurrent(string path, int width, int height)
    {
        using var stream = File.OpenRead(path);
        Span<byte> header = stackalloc byte[HeaderLength];
        if (stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) != header.Length
            || !header[..4].SequenceEqual("DDS "u8)
            || !header[FourCcOffset..(FourCcOffset + 4)].SequenceEqual("DX10"u8)
            || Get(header, HeaderSizeOffset) != HeaderSize
            || Get(header, WidthOffset) != width
            || Get(header, HeightOffset) != height
            || Get(header, MipCountOffset) != SingleMip
            || Get(header, Dx10DimensionOffset) != Dx10Texture2D
            || Get(header, Dx10ArraySizeOffset) != 1)
        {
            return false;
        }

        return Get(header, DxgiFormatOffset) switch
        {
            Bc1UnormSrgb => stream.Length == Length(width, height, DdsFormat.Bc1),
            Bc3UnormSrgb => stream.Length == Length(width, height),
            _ => false
        };
    }

    internal static int Length(int width, int height, DdsFormat format = DdsFormat.Bc3) =>
        HeaderLength + PayloadLength(width, height, FormatInfo(format).BlockBytes);

    internal static byte[] FromPng(byte[] png, DdsFormat format = DdsFormat.Bc3)
    {
        using var bitmap = Decode(png);

        var info = FormatInfo(format);
        var encoder = new BcEncoder(info.Compression);
        encoder.OutputOptions.GenerateMipMaps = false;
        encoder.OutputOptions.Quality = CompressionQuality.Fast;
        var payload = encoder.EncodeToRawBytes(bitmap.GetPixelSpan(), bitmap.Width, bitmap.Height, PixelFormat.Rgba32, 0, out _, out _);

        var dds = new byte[HeaderLength + payload.Length];
        WriteHeader(dds, bitmap.Width, bitmap.Height, info.Dxgi, payload.Length);
        payload.CopyTo(dds, HeaderLength);
        return dds;
    }

    private static (CompressionFormat Compression, uint Dxgi, int BlockBytes) FormatInfo(DdsFormat format) => format switch
    {
        DdsFormat.Bc1 => (CompressionFormat.Bc1WithAlpha, Bc1UnormSrgb, 8),
        DdsFormat.Bc3 => (CompressionFormat.Bc3, Bc3UnormSrgb, 16),
        _ => throw new ArgumentOutOfRangeException(nameof(format))
    };

    private static int PayloadLength(int width, int height, int blockBytes) =>
        (width + BlockSize - 1) / BlockSize * ((height + BlockSize - 1) / BlockSize) * blockBytes;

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
        Put(dds, HeaderSizeOffset, HeaderSize);
        Put(dds, 8, FlagsCapsSizeFormatLinear);
        Put(dds, HeightOffset, (uint)height);
        Put(dds, WidthOffset, (uint)width);
        Put(dds, LinearSizeOffset, (uint)payloadLength);
        Put(dds, DepthOffset, 1);
        Put(dds, MipCountOffset, SingleMip);
        Put(dds, PixelFormatSizeOffset, PixelFormatSize);
        Put(dds, PixelFormatFlagsOffset, PixelFormatFourCcFlag);
        "DX10"u8.CopyTo(dds[FourCcOffset..]);
        Put(dds, CapsOffset, CapsTexture);
        Put(dds, DxgiFormatOffset, dxgi);
        Put(dds, Dx10DimensionOffset, Dx10Texture2D);
        Put(dds, Dx10ArraySizeOffset, 1);
    }

    private static uint Get(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]);

    private static void Put(Span<byte> bytes, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[offset..], value);
}
