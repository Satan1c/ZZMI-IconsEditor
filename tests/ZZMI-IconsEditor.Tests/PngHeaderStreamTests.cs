using SkiaSharp;
using Xunit;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

public sealed class PngHeaderStreamTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("zzmi-pngheader-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void A_valid_header_file_reports_its_dimensions()
    {
        var path = Write("valid.png", TestImages.SolidPng(64, SKColors.Red));

        Assert.True(PngChunks.ReadHeaderFile(path, out var width, out var height));
        Assert.Equal((64, 64), (width, height));
    }

    [Fact]
    public void A_file_shorter_than_the_header_degrades_to_no_header()
    {
        var path = Write("short.png", new byte[23]);

        Assert.False(PngChunks.ReadHeaderFile(path, out _, out _));
    }

    [Fact]
    public void A_non_png_file_degrades_to_no_header()
    {
        var path = Write("not-a-png.png", TestImages.Text("not a png"));

        Assert.False(PngChunks.ReadHeaderFile(path, out _, out _));
    }

    [Fact]
    public void An_oversized_png_still_reads_its_header_without_buffering()
    {
        // A megabyte of trailing junk: the probe reads the 24-byte header regardless of file size.
        var path = Write("oversized.png",
            [.. TestImages.SolidPng(64, SKColors.Red), .. new byte[1024 * 1024]]);

        Assert.True(PngChunks.ReadHeaderFile(path, out var width, out var height));
        Assert.Equal((64, 64), (width, height));
    }

    [Fact]
    public void A_header_declaring_a_negative_size_is_reported_raw_for_the_caller_to_reject()
    {
        var header = TestImages.SolidPng(64, SKColors.Red)[..24];
        header[16] = 0xFF; // width 0xFF000040 as a signed int is negative

        Assert.True(PngChunks.ReadHeader(header, out var width, out var height));
        Assert.True(width < 0);
        Assert.Equal(64, height);
    }

    private string Write(string name, byte[] bytes)
    {
        var path = Path.Combine(_directory, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }
}