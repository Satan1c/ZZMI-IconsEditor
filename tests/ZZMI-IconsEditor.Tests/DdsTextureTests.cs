using System.Buffers.Binary;
using System.Text.Json;
using BCnEncoder.Decoder;
using BCnEncoder.Encoder;
using BCnEncoder.Shared;
using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

public sealed class DdsTextureTests : IDisposable
{
    private const uint Bc3UnormSrgb = 78;
    private const int Dx10HeaderLength = DdsHeader.Dx10HeaderLength;
    private const int Bc3BlockBytes = 16;
    private readonly ModFixture _mod = new();
    private readonly ModWorkspace _workspace;
    private readonly Slot _slot;

    public DdsTextureTests()
    {
        _workspace = _mod.Open();
        _slot = _mod.SlotOf(_workspace, ModFixture.AnbySlot);
    }

    public void Dispose() => _mod.Dispose();

    [Fact]
    public void Saved_slot_is_written_as_a_single_mip_bc3_srgb_dds()
    {
        _workspace.SaveArtwork(_slot, TestImages.SolidPng(ModFixture.TextureSize, SKColors.Green));

        var dds = File.ReadAllBytes(DdsPath());
        Assert.Equal("DDS "u8.ToArray(), dds[..4]);
        Assert.Equal(124u, UInt32(dds, 4));
        Assert.Equal((uint)ModFixture.TextureSize, UInt32(dds, 12));
        Assert.Equal((uint)ModFixture.TextureSize, UInt32(dds, 16));
        Assert.Equal(1u, UInt32(dds, 28));
        Assert.Equal("DX10"u8.ToArray(), dds[84..88]);
        Assert.Equal(Bc3UnormSrgb, UInt32(dds, 128));
        Assert.Equal(3u, UInt32(dds, 132));
        Assert.Equal(1u, UInt32(dds, 140));
        Assert.Equal(Dx10HeaderLength + Bc3BlockBytes * 16 * 16, dds.Length);
    }

    [Fact]
    public void Bc1_preference_persists_and_only_changes_future_dds_writes()
    {
        var before = File.ReadAllBytes(DdsPath());
        _workspace.SetDdsFormat(DdsFormat.Bc1);
        Assert.Equal(before, File.ReadAllBytes(DdsPath()));

        var reopened = _mod.Open();
        Assert.Equal(DdsFormat.Bc1, reopened.GetDdsFormat());
        var png = TopRedBottomBluePng();
        _workspace.SaveArtwork(_slot, png);

        var bc1 = File.ReadAllBytes(DdsPath());
        Assert.Equal(72u, UInt32(bc1, 128));
        Assert.Equal(Dx10HeaderLength + 8 * 16 * 16, bc1.Length);
        Assert.Equal(png, File.ReadAllBytes(reopened.GetLiveTexture(_slot)));

        reopened.SetDdsFormat(DdsFormat.Bc3);
        Assert.Equal(bc1, File.ReadAllBytes(DdsPath()));
        _mod.Open();
        Assert.Equal(bc1, File.ReadAllBytes(DdsPath()));

        reopened.ActivateArtwork(_slot, ModWorkspace.Bundled);
        Assert.Equal(Bc3UnormSrgb, UInt32(File.ReadAllBytes(DdsPath()), 128));
    }

    [Fact]
    public void Workspace_settings_preserve_legacy_preferences_and_allow_a_missing_profile_pack()
    {
        Assert.False(_workspace.GetShowProfileAvatars());
        Assert.False(_workspace.HasProfileAvatars());
        Assert.Null(_workspace.GetProfileAvatar(_workspace.Agents.First()));
        var legacyProfile = _mod.PathOf("settings", "profile-avatars");
        Directory.CreateDirectory(Path.GetDirectoryName(legacyProfile)!);
        File.WriteAllText(legacyProfile, "true");
        File.WriteAllText(_mod.PathOf("editor", "dds-format"), "bc1");

        var reopened = _mod.Open();
        Assert.True(reopened.GetShowProfileAvatars());
        Assert.Equal(DdsFormat.Bc1, reopened.GetDdsFormat());
        Assert.Null(reopened.GetProfileAvatar(reopened.Agents.First()));
        reopened.SetShowProfileAvatars(false);

        using var json = JsonDocument.Parse(File.ReadAllBytes(_mod.PathOf("editor", "settings.json")));
        Assert.False(json.RootElement.GetProperty("show_profile_avatars").GetBoolean());
        Assert.Equal("bc1", json.RootElement.GetProperty("dds_format").GetString());

        reopened.SetDdsFormat(DdsFormat.Bc3);
        reopened = _mod.Open();
        Assert.False(reopened.GetShowProfileAvatars());
        Assert.Equal(DdsFormat.Bc3, reopened.GetDdsFormat());
    }

    [Fact]
    public void Profile_availability_requires_a_file_for_a_character_in_the_workspace()
    {
        var path = _mod.PathOf("editor", "profile-avatars", "anby.webp");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(path)!, "other-agent.webp"), [0]);
        Assert.False(_workspace.HasProfileAvatars());

        using var bitmap = new SKBitmap(2, 2);
        using var webp = bitmap.Encode(SKEncodedImageFormat.Webp, 90);
        File.WriteAllBytes(path, webp.ToArray());
        Assert.True(_workspace.HasProfileAvatars());
    }

    [Fact]
    public void Diagonal_carousel_defaults_on_for_existing_settings_and_can_be_disabled()
    {
        File.WriteAllText(_mod.PathOf("editor", "settings.json"), """{"dds_format":"bc1","show_profile_avatars":true}""");
        Assert.True(_workspace.GetDiagonalCarousel());

        _workspace.SetDiagonalCarousel(false);
        var reopened = _mod.Open();

        Assert.False(reopened.GetDiagonalCarousel());
        Assert.True(reopened.GetShowProfileAvatars());
        Assert.Equal(DdsFormat.Bc1, reopened.GetDdsFormat());
    }

    [Fact]
    public void Shape_inis_reference_dds_files_only()
    {
        var ini = File.ReadAllText(_mod.PathOf("Menu.ini"));

        Assert.Contains("filename = icons/default/female/anby/default/default.dds", ini, StringComparison.Ordinal);
        Assert.DoesNotContain(".png", ini, StringComparison.Ordinal);
    }

    [Fact]
    public void Reopening_does_not_rewrite_an_up_to_date_dds()
    {
        var path = DdsPath();
        var sentinel = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(path, sentinel);

        _mod.Open();

        Assert.Equal(sentinel, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public void Dds_rows_keep_the_order_of_the_live_png()
    {
        // The game-ready PNG is already flipped for the game, and the reference mods' DDS share its row order.
        _workspace.SaveArtwork(_slot, TopRedBottomBluePng());

        var pixels = Decode(File.ReadAllBytes(DdsPath()));

        var size = ModFixture.TextureSize;
        Assert.True(pixels[size / 2].r > 200 && pixels[size / 2].b < 60);
        Assert.True(pixels[(size - 1) * size + size / 2].b > 200 && pixels[(size - 1) * size + size / 2].r < 60);
    }

    [Fact]
    public void Balanced_quality_changes_the_encoded_bytes_but_not_the_frame()
    {
        // BCnEncoder only lets the quality levels diverge on blocks with real color variance:
        // on flat or two-tone blocks Fast's endpoints are already optimal, so Balanced returns
        // identical bytes. A vertical gradient separates them, proving the writer's Balanced
        // setting took effect without changing dimensions or format.
        using var bitmap = new SKBitmap(ModFixture.TextureSize, ModFixture.TextureSize, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using (var canvas = new SKCanvas(bitmap))
        using (var gradient = new SKPaint
        {
            Shader = SKShader.CreateLinearGradient(
                new SKPoint(0, 0), new SKPoint(0, ModFixture.TextureSize),
                [SKColors.White, SKColors.Black], null, SKShaderTileMode.Clamp)
        })
        {
            canvas.DrawRect(0, 0, bitmap.Width, bitmap.Height, gradient);
        }

        var balanced = DdsWriter.FromPng(Crop.Encode(bitmap), DdsFormat.Bc3);

        var encoder = new BcEncoder(CompressionFormat.Bc3);
        encoder.OutputOptions.GenerateMipMaps = false;
        encoder.OutputOptions.Quality = CompressionQuality.Fast;
        var fast = encoder.EncodeToRawBytes(bitmap.GetPixelSpan(), bitmap.Width, bitmap.Height, PixelFormat.Rgba32, 0, out _, out _);

        var payload = balanced[DdsHeader.Dx10HeaderLength..];
        Assert.Equal(fast.Length, payload.Length);   // same format: identical block count
        Assert.NotEqual(fast, payload);              // different quality: different bytes
        Assert.Equal((uint)ModFixture.TextureSize, UInt32(balanced, 12));
        Assert.Equal(Bc3UnormSrgb, UInt32(balanced, 128));
    }

    [Fact]
    public void An_oversized_dds_format_preference_fails_with_the_keyed_cap_error()
    {
        // The marker is read during Open's texture sync, so the cap failure escapes Open itself.
        File.WriteAllBytes(_mod.PathOf("editor", "dds-format"), new byte[1025]);

        var error = Assert.Throws<ModException>(() => _mod.Open());

        Assert.Equal("fileTooLarge", error.MessageKey);

        // The carried path is the symlink-resolved one (ModFiles canonicalizes symlinks; macOS
        // temp roots resolve /var to /private/var). Assert the shared tail the two spellings share.
        Assert.EndsWith(Path.Combine("editor", "dds-format"),
            (string)error.Values[0].Value, StringComparison.Ordinal);

        Assert.Equal("1 KB", error.Values.Single(value => value.Name == "limit").Value);
    }

    [Fact]
    public void The_reopened_dds_stays_current_after_the_quality_change()
    {
        // IsCurrent is dimension/mip/format-based, so a quality change must not make an existing
        // file look stale. No artwork is saved first: the staleness pass compares the active
        // variant PNG's timestamp against the DDS and rewrites it whenever the PNG is newer,
        // which would defeat the sentinel even with identical bytes.
        var path = DdsPath();
        var stamp = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(path, stamp);

        _mod.Open();

        Assert.Equal(stamp, File.GetLastWriteTimeUtc(path));
        Assert.True(DdsWriter.IsCurrent(path, ModFixture.TextureSize, ModFixture.TextureSize));
    }

    private string DdsPath() => _mod.PathOf("icons", "default", "female", "anby", "default", "default.dds");

    private static uint UInt32(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset));

    private static ColorRgba32[] Decode(byte[] dds)
    {
        using var payload = new MemoryStream(dds, Dx10HeaderLength, dds.Length - Dx10HeaderLength);
        return new BcDecoder().DecodeRaw(payload, ModFixture.TextureSize, ModFixture.TextureSize, CompressionFormat.Bc3);
    }

    private static byte[] TopRedBottomBluePng()
    {
        var size = ModFixture.TextureSize;
        using var bitmap = new SKBitmap(size, size, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using (var canvas = new SKCanvas(bitmap))
        {
            using var red = new SKPaint { Color = SKColors.Red };
            using var blue = new SKPaint { Color = SKColors.Blue };
            canvas.DrawRect(0, 0, size, size / 2f, red);
            canvas.DrawRect(0, size / 2f, size, size / 2f, blue);
        }

        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
