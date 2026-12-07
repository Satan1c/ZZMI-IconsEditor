using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Localization;

namespace ZZMI.IconsEditor.Tests;

public sealed class CropTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("zzmi-crop-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void Rendered_png_uses_the_original_chunk_order()
    {
        using var source = new SKBitmap(16, 16);
        source.Erase(SKColors.Red);
        using var mask = new SKBitmap(16, 16);
        mask.Erase(SKColors.White);

        var png = Crop.Render(source, mask, ModFixture.TextureSize, ModFixture.TextureSize, Framing.Centered, gameOrientation: true);

        Assert.Equal(["IHDR", "sRGB", "gAMA", "IDAT", "IEND"], TestImages.ChunkTypes(png));
    }

    [Fact]
    public void Thumbnails_are_downscaled_to_the_requested_size_and_never_upscaled()
    {
        var path = Path.Combine(_directory, "icon.png");
        File.WriteAllBytes(path, TestImages.SolidPng(ModFixture.TextureSize, SKColors.Red));

        using var small = SKBitmap.Decode(Crop.Upright(path, 16));
        using var untouched = SKBitmap.Decode(Crop.Upright(path, 256));

        Assert.Equal((16, 16), (small.Width, small.Height));
        Assert.Equal((ModFixture.TextureSize, ModFixture.TextureSize), (untouched.Width, untouched.Height));
    }

    [Fact]
    public void Exif_rotated_jpeg_is_loaded_upright()
    {
        var path = Path.Combine(_directory, "photo.jpg");
        File.WriteAllBytes(path, TestImages.TwoToneJpeg(32, 16, orientation: 6));

        using var bitmap = Crop.Load(path, import: true);

        Assert.Equal((16, 32), (bitmap.Width, bitmap.Height));
        Assert.True(IsRed(bitmap.GetPixel(8, 4)), "the left half of the file must end up on top when rotated 90 degrees clockwise");
        Assert.True(IsBlue(bitmap.GetPixel(8, 28)));
    }

    [Fact]
    public void Jpeg_without_orientation_keeps_its_size()
    {
        var path = Path.Combine(_directory, "plain.jpg");
        File.WriteAllBytes(path, TestImages.TwoToneJpeg(32, 16, orientation: 1));

        using var bitmap = Crop.Load(path, import: true);

        Assert.Equal((32, 16), (bitmap.Width, bitmap.Height));
        Assert.True(IsRed(bitmap.GetPixel(4, 8)));
    }

    [Fact]
    public void Non_image_files_are_refused_on_import()
    {
        var path = Path.Combine(_directory, "notes.txt");
        File.WriteAllText(path, "not an image");

        Assert.Throws<ModException>(() => Crop.Load(path, import: true));
    }

    [Fact]
    public void A_file_over_the_import_limit_is_refused_before_being_read_back()
    {
        // Over the shrunken 1 MB cap below; the bytes are never decoded, the length check is the whole test.
        var path = Path.Combine(_directory, "huge.png");
        File.WriteAllBytes(path, new byte[2 * 1024 * 1024]);

        var error = Assert.Throws<ModException>(() =>
        {
            // Guards the crop-save re-read, where the 40 MB production cap is shrunk so the test stays small.
            using var stream = File.OpenRead(path);
            Crop.EnsureWithinImportLimit(stream.Length, 1 * ByteUnits.Megabyte);
        });

        Assert.Equal("imageTooLarge", error.MessageKey);
        Assert.Equal(("limit", 1L), error.Values.Single());

        // The fallback is the CSV template itself; the number only travels through the values.
        Assert.Equal(new Localizer(_directory)["imageTooLarge"], error.Message);
    }

    [Fact]
    public void A_file_under_the_import_limit_passes_the_re_read_check()
    {
        var path = Path.Combine(_directory, "small.png");
        File.WriteAllBytes(path, new byte[1024]);

        using var stream = File.OpenRead(path);
        Crop.EnsureWithinImportLimit(stream.Length, 1 * ByteUnits.Megabyte);
    }

    private static bool IsRed(SKColor color) => color.Red > 200 && color.Blue < 80;

    private static bool IsBlue(SKColor color) => color.Blue > 200 && color.Red < 80;
}
