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
    public void Content_fit_centres_an_off_centre_rectangle_inside_the_frame()
    {
        using var source = new SKBitmap(200, 100);
        source.Erase(SKColors.Transparent);
        using (var canvas = new SKCanvas(source))
        using (var paint = new SKPaint { Color = SKColors.Red })
            canvas.DrawRect(SKRect.Create(20, 10, 60, 40), paint);

        var start = CropStart.ContentFit(source, 64, 64);
        using var rendered = SKBitmap.Decode(Crop.Render(source, null, 64, 64, start.Framing, gameOrientation: false, start.Partial));

        var (left, top, right, bottom) = (rendered.Width, rendered.Height, -1, -1);
        for (var y = 0; y < rendered.Height; y++)
            for (var x = 0; x < rendered.Width; x++)
                if (rendered.GetPixel(x, y).Alpha > CropStart.VisibleAlpha)
                    (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));

        Assert.True(left >= 0 && top >= 0 && right < 64 && bottom < 64);
        Assert.InRange((left + right + 1) / 2.0, 31, 33);
        Assert.InRange((top + bottom + 1) / 2.0, 31, 33);
    }

    [Fact]
    public void Content_fit_keeps_the_centred_framing_for_an_opaque_square()
    {
        using var source = new SKBitmap(32, 32);
        source.Erase(SKColors.Red);

        Assert.Equal(CropStart.Centered, CropStart.ContentFit(source, 64, 64));
    }

    [Fact]
    public void Thumbnails_are_downscaled_to_the_requested_size_and_never_upscaled()
    {
        var path = Path.Combine(_directory, "icon.png");
        File.WriteAllBytes(path, TestImages.SolidPng(ModFixture.TextureSize, SKColors.Red));

        using var small = SKBitmap.Decode(Crop.Upright(path, 16, IconKind.Menu));
        using var untouched = SKBitmap.Decode(Crop.Upright(path, 256, IconKind.Menu));

        Assert.Equal((16, 16), (small.Width, small.Height));
        Assert.Equal((ModFixture.TextureSize, ModFixture.TextureSize), (untouched.Width, untouched.Height));
    }

    [Fact]
    public void Menu_thumbnails_are_flipped_upright()
    {
        using var thumbnail = RedTopThumbnail(IconKind.Menu);

        Assert.True(IsBlue(thumbnail.GetPixel(4, 1)));
    }

    [Fact]
    public void Rectangle_thumbnails_are_left_unflipped()
    {
        using var thumbnail = RedTopThumbnail(IconKind.Rectangle);

        Assert.True(IsRed(thumbnail.GetPixel(4, 1)));
    }

    private SKBitmap RedTopThumbnail(IconKind kind)
    {
        var path = Path.Combine(_directory, "halves.png");
        using (var source = new SKBitmap(8, 8))
        {
            source.Erase(SKColors.Blue);
            using var canvas = new SKCanvas(source);
            using var red = new SKPaint { Color = SKColors.Red };
            canvas.DrawRect(0, 0, 8, 4, red);
            using var data = source.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(path, data.ToArray());
        }

        return SKBitmap.Decode(Crop.Upright(path, 8, kind));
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
    public void LoadUpright_flips_a_game_oriented_source_exactly_once()
    {
        // The normalization contract: a stored game-oriented PNG (upside-down to a person) is
        // flipped once at load, so the session bitmap shows the upright art: white top half on top.
        var path = Path.Combine(_directory, "game-oriented.png");
        File.WriteAllBytes(path, TestImages.FlipVertical(TestImages.TopWhiteBottomBlackPng(32)));

        using var upright = Crop.LoadUpright(path, gameOriented: true);

        Assert.Equal(SKColors.White, upright.GetPixel(16, 8));
        Assert.Equal(SKColors.Black, upright.GetPixel(16, 24));
    }

    [Fact]
    public void LoadUpright_keeps_an_already_upright_source_untouched()
    {
        // Uploads and full portraits are upright raw files; the flag off means no flip happens.
        var path = Path.Combine(_directory, "upright.png");
        File.WriteAllBytes(path, TestImages.TopWhiteBottomBlackPng(32));

        using var source = Crop.LoadUpright(path, gameOriented: false);

        Assert.Equal(SKColors.White, source.GetPixel(16, 8));
        Assert.Equal(SKColors.Black, source.GetPixel(16, 24));
    }

    [Fact]
    public void Normalizing_a_game_oriented_source_then_saving_once_matches_the_upright_render()
    {
        // The dialog pipeline end to end: normalize the stored game-oriented file to upright, then
        // apply the save render's single flip. The result must match the render of the stored
        // file's upright equivalent - the orientation the bundled default is displayed at.
        var upright = TestImages.TopWhiteBottomBlackPng(32);
        var stored = Path.Combine(_directory, "stored.png");
        File.WriteAllBytes(stored, TestImages.FlipVertical(upright));

        using var normalized = Crop.LoadUpright(stored, gameOriented: true);
        var saved = Crop.Render(normalized, null, 32, 32, Framing.Centered, gameOrientation: true);

        using var rendered = SKBitmap.Decode(saved);
        Assert.Equal(SKColors.Black, rendered.GetPixel(16, 8));   // upright bottom ends up on top
        Assert.Equal(SKColors.White, rendered.GetPixel(16, 24));
    }

    [Fact]
    public void Saved_texture_is_flipped_only_for_kinds_the_game_stores_flipped()
    {
        using var source = SKBitmap.Decode(TestImages.TopWhiteBottomBlackPng(32));

        using var menu = SKBitmap.Decode(Crop.Render(
            source, null, 32, 32, Framing.Centered, IconKind.Menu.IsStoredFlipped()));
        using var rectangle = SKBitmap.Decode(Crop.Render(
            source, null, 32, 32, Framing.Centered, IconKind.Rectangle.IsStoredFlipped()));

        Assert.Equal(SKColors.Black, menu.GetPixel(16, 8));
        Assert.Equal(SKColors.White, rectangle.GetPixel(16, 8));
    }

    [Theory]
    [InlineData(16, 32)] // no scaling needed: still a copy
    [InlineData(64, 16)] // downscaled
    public void PreScale_returns_a_new_bitmap_the_caller_owns(int sourceSize, int targetSize)
    {
        using var source = new SKBitmap(sourceSize, sourceSize);
        source.Erase(SKColors.Red);

        var scaled = Crop.PreScale(source, targetSize, targetSize);
        scaled.Dispose();

        Assert.NotSame(source, scaled);
        Assert.Equal(sourceSize, source.Width); // the source is still alive and untouched
        Assert.Equal(SKColors.Red, source.GetPixel(0, 0));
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
