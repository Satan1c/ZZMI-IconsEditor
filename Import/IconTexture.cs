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

    // DXGI_FORMAT ranges of each BC family: typeless, UNORM, UNORM_SRGB.
    private const uint Bc1First = 70;
    private const uint Bc1Last = 72;
    private const uint Bc2First = 73;
    private const uint Bc2Last = 75;
    private const uint Bc3First = 76;
    private const uint Bc3Last = 78;
    private const uint Bc7First = 97;
    private const uint Bc7Last = 99;
    private const int Bc1BlockBytes = 8;
    private const int Bc2To7BlockBytes = 16;

    // Header bytes before the DX10 extension begins (offset of DxgiFormatOffset in DdsHeader):
    // 124 bytes of DDS header + 4 bytes of "DX10" fourCC. Distinct from DdsHeader.HeaderSize (the stored 124)
    // and DdsHeader.Dx10HeaderLength (the 148-byte written header).
    private const int DdsHeaderStoredLength = 128;
    private const uint Caps2CubemapOrVolume = 0x00200200;
    private const uint Dx10CubeFlag = 4;
    private const int Caps2Offset = 112;
    private const int Dx10MiscFlagOffset = 136;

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
        if (bytes.Length < DdsHeaderStoredLength || UInt32(bytes, DdsHeader.HeaderSizeOffset) != DdsHeader.HeaderSize ||
            UInt32(bytes, DdsHeader.PixelFormatSizeOffset) != DdsHeader.PixelFormatSize)
            throw text.Invalid("ddsHeader");

        var height = (int)UInt32(bytes, DdsHeader.HeightOffset);
        var width = (int)UInt32(bytes, DdsHeader.WidthOffset);
        ValidateDimensions(width, height);
        if ((UInt32(bytes, Caps2Offset) & Caps2CubemapOrVolume) != 0 ||
            (UInt32(bytes, DdsHeader.PixelFormatFlagsOffset) & DdsHeader.PixelFormatFourCcFlag) == 0)
            throw text.Invalid("ddsLayout");

        var format = DdsFormat(bytes, out var offset, out var blockBytes);
        var size = ((width + DdsHeader.BlockSize - 1) / DdsHeader.BlockSize) * ((height + DdsHeader.BlockSize - 1) / DdsHeader.BlockSize) * blockBytes;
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
        var fourCc = bytes.AsSpan(DdsHeader.FourCcOffset, 4);
        offset = DdsHeaderStoredLength;

        if (fourCc.SequenceEqual("DX10"u8))
        {
            if (bytes.Length < DdsHeader.Dx10HeaderLength || UInt32(bytes, DdsHeader.Dx10DimensionOffset) != DdsHeader.Dx10Texture2D ||
                UInt32(bytes, DdsHeader.Dx10ArraySizeOffset) != 1 || (UInt32(bytes, Dx10MiscFlagOffset) & Dx10CubeFlag) != 0)
                throw text.Invalid("ddsDx10");

            offset = DdsHeader.Dx10HeaderLength;
            return BlockFormat(UInt32(bytes, DdsHeader.DxgiFormatOffset), out blockBytes);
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
        blockBytes = format is >= Bc1First and <= Bc1Last ? Bc1BlockBytes : Bc2To7BlockBytes;
        return format switch
        {
            >= Bc1First and <= Bc1Last => CompressionFormat.Bc1WithAlpha,
            >= Bc2First and <= Bc2Last => CompressionFormat.Bc2,
            >= Bc3First and <= Bc3Last => CompressionFormat.Bc3,
            >= Bc7First and <= Bc7Last => CompressionFormat.Bc7,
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
