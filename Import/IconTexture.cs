using System.Buffers.Binary;
using System.Runtime.InteropServices;
using BCnEncoder.Decoder;
using BCnEncoder.Shared;
using SkiaSharp;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Localization;

namespace ZZMI.IconsEditor.Import;

internal sealed class IconTexture(Localizer text)
{
    private const int MaxDimension = 4096;
    private const int BlockSize = 4;
    private const int Bc1BlockBytes = 8;
    private const int Bc2To7BlockBytes = 16;
    private const int DdsHeaderLength = 128;
    private const int Dx10HeaderLength = 148;
    private const uint DdsHeaderSize = 124;
    private const uint DdsPixelFormatSize = 32;
    private const uint PixelFormatFourCcFlag = 4;
    private const uint Caps2CubemapOrVolume = 0x00200200;
    private const uint Dx10Texture2D = 3;
    private const uint Dx10CubeFlag = 4;
    private const int HeaderSizeOffset = 4;
    private const int HeightOffset = 12;
    private const int WidthOffset = 16;
    private const int PixelFormatSizeOffset = 76;
    private const int PixelFormatFlagsOffset = 80;
    private const int FourCcOffset = 84;
    private const int Caps2Offset = 112;
    private const int DxgiFormatOffset = 128;
    private const int Dx10DimensionOffset = 132;
    private const int Dx10MiscFlagOffset = 136;
    private const int Dx10ArraySizeOffset = 140;

    private static readonly SKSamplingOptions Sampling = new(SKCubicResampler.Mitchell);

    internal byte[] Prepare(byte[] bytes, int width, int height)
    {
        using var input = bytes.AsSpan().StartsWith("DDS "u8) ? DecodeDds(bytes) : DecodeImage(bytes);
        using var resized = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul));

        // Mod INIs reference game-ready images. Their rows and alpha already match game space.
        if (!input.ScalePixels(resized, Sampling))
            throw text.Invalid("textureResize");

        using var png = resized.Encode(SKEncodedImageFormat.Png, 100)
            ?? throw text.Invalid("textureEncode");
        return PngChunks.Normalize(png.ToArray());
    }

    private SKBitmap DecodeImage(byte[] bytes)
    {
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data) ?? throw text.Invalid("textureUnsupported");
        if (codec.EncodedFormat is not (SKEncodedImageFormat.Png or SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Webp))
            throw text.Invalid("textureFormat");

        ValidateDimensions(codec.Info.Width, codec.Info.Height);
        var bitmap = new SKBitmap(new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) == SKCodecResult.Success)
            return bitmap;

        bitmap.Dispose();
        throw text.Invalid("textureDecode");
    }

    private SKBitmap DecodeDds(byte[] bytes)
    {
        if (bytes.Length < DdsHeaderLength || UInt32(bytes, HeaderSizeOffset) != DdsHeaderSize ||
            UInt32(bytes, PixelFormatSizeOffset) != DdsPixelFormatSize)
            throw text.Invalid("ddsHeader");

        var height = (int)UInt32(bytes, HeightOffset);
        var width = (int)UInt32(bytes, WidthOffset);
        ValidateDimensions(width, height);
        if ((UInt32(bytes, Caps2Offset) & Caps2CubemapOrVolume) != 0 ||
            (UInt32(bytes, PixelFormatFlagsOffset) & PixelFormatFourCcFlag) == 0)
            throw text.Invalid("ddsLayout");

        var format = DdsFormat(bytes, out var offset, out var blockBytes);
        var size = ((width + BlockSize - 1) / BlockSize) * ((height + BlockSize - 1) / BlockSize) * blockBytes;
        if (size > bytes.Length - offset)
            throw text.Invalid("ddsIncomplete");

        using var pixels = new MemoryStream(bytes, offset, size, writable: false);
        var colors = new BcDecoder().DecodeRaw(pixels, width, height, format);
        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        MemoryMarshal.AsBytes(colors.AsSpan()).CopyTo(bitmap.GetPixelSpan());
        return bitmap;
    }

    private CompressionFormat DdsFormat(byte[] bytes, out int offset, out int blockBytes)
    {
        var fourCc = bytes.AsSpan(FourCcOffset, 4);
        offset = DdsHeaderLength;

        if (fourCc.SequenceEqual("DX10"u8))
        {
            if (bytes.Length < Dx10HeaderLength || UInt32(bytes, Dx10DimensionOffset) != Dx10Texture2D ||
                UInt32(bytes, Dx10ArraySizeOffset) != 1 || (UInt32(bytes, Dx10MiscFlagOffset) & Dx10CubeFlag) != 0)
                throw text.Invalid("ddsDx10");

            offset = Dx10HeaderLength;
            return BlockFormat(UInt32(bytes, DxgiFormatOffset), out blockBytes);
        }

        blockBytes = fourCc.SequenceEqual("DXT1"u8) ? Bc1BlockBytes : Bc2To7BlockBytes;
        if (fourCc.SequenceEqual("DXT1"u8))
            return CompressionFormat.Bc1WithAlpha;
        if (fourCc.SequenceEqual("DXT3"u8))
            return CompressionFormat.Bc2;
        if (fourCc.SequenceEqual("DXT5"u8))
            return CompressionFormat.Bc3;

        throw text.Invalid("ddsCompression");
    }

    private CompressionFormat BlockFormat(uint format, out int blockBytes)
    {
        blockBytes = format is 70 or 71 or 72 ? Bc1BlockBytes : Bc2To7BlockBytes;
        return format switch
        {
            70 or 71 or 72 => CompressionFormat.Bc1WithAlpha,
            73 or 74 or 75 => CompressionFormat.Bc2,
            76 or 77 or 78 => CompressionFormat.Bc3,
            97 or 98 or 99 => CompressionFormat.Bc7,
            _ => throw text.Invalid("ddsCompression")
        };
    }

    private static uint UInt32(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset, 4));

    private void ValidateDimensions(int width, int height)
    {
        if (width <= 0 || height <= 0 || width > MaxDimension || height > MaxDimension)
            throw text.Invalid("textureDimensions", ("limit", MaxDimension));
    }
}
