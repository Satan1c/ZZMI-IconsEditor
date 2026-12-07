using Xunit;
using ZZMI.IconsEditor.Core;
using ZZMI.IconsEditor.Localization;

namespace ZZMI.IconsEditor.Tests;

public sealed class ReadCapTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("zzmi-readcap-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void A_file_over_the_cap_throws_the_keyed_failure_with_path_and_limit()
    {
        // Over the shrunken 1 MB cap below; the gate reads only length metadata, so no bytes are buffered.
        var path = Path.Combine(_directory, "huge.bin");
        File.WriteAllBytes(path, new byte[2 * 1024 * 1024]);

        var error = Assert.Throws<ModException>(() =>
            BoundedRead.EnsureWithin(path, 2 * 1024 * 1024, 1 * ByteUnits.Megabyte));

        Assert.Equal("fileTooLarge", error.MessageKey);
        Assert.Equal(path, error.Values.Single(value => value.Name == "path").Value);
        Assert.Equal("1 MB", error.Values.Single(value => value.Name == "limit").Value);

        // The fallback is the CSV template itself; the limit only travels through the values.
        Assert.Equal(new Localizer(_directory)["fileTooLarge"], error.Message);
    }

    [Fact]
    public void A_file_at_the_cap_passes_and_a_smaller_limit_refuses()
    {
        var path = Path.Combine(_directory, "tiny.bin");
        File.WriteAllBytes(path, [1, 2, 3]);

        BoundedRead.EnsureWithin(path, 3, 3);
        Assert.Equal(new byte[] { 1, 2, 3 }, BoundedRead.ReadAllBytes(path, 3));

        Assert.Throws<ModException>(() => BoundedRead.EnsureWithin(path, 3, 2));
    }

    [Fact]
    public void The_read_entry_points_gate_before_reading()
    {
        var path = Path.Combine(_directory, "huge.bin");
        File.WriteAllBytes(path, new byte[2 * 1024 * 1024]);

        var bytes = Assert.Throws<ModException>(() => BoundedRead.ReadAllBytes(path, 1 * ByteUnits.Megabyte));
        var text = Assert.Throws<ModException>(() => BoundedRead.ReadAllText(path, 1 * ByteUnits.Megabyte));

        Assert.Equal("fileTooLarge", bytes.MessageKey);
        Assert.Equal(path, bytes.Values.Single(value => value.Name == "path").Value);
        Assert.Equal("1 MB", bytes.Values.Single(value => value.Name == "limit").Value);

        Assert.Equal("fileTooLarge", text.MessageKey);
        Assert.Equal(path, text.Values.Single(value => value.Name == "path").Value);
        Assert.Equal("1 MB", text.Values.Single(value => value.Name == "limit").Value);
    }

    [Fact]
    public void The_caps_name_the_production_sizes()
    {
        Assert.Equal(16L * 1024 * 1024, BoundedRead.MaxJournalBytes);
        Assert.Equal(16L * 1024 * 1024, BoundedRead.MaxDataFileBytes);
        Assert.Equal(1024L, BoundedRead.MaxMarkerBytes);
        Assert.Equal(1024L, BoundedRead.MaxThemeBytes);
        Assert.Equal(40L * 1024 * 1024, Crop.MaxImportBytes);
    }

    [Fact]
    public void A_missing_file_reads_through_the_gate_as_a_plain_io_error()
    {
        var missing = Path.Combine(_directory, "missing.bin");

        // The gate is length-only, so it lets a missing path through untouched.
        BoundedRead.EnsureWithin(missing, 0, 1 * ByteUnits.Megabyte);

        // The over-cap refusal must never mask the plain IO error a missing file raises.
        Assert.Throws<FileNotFoundException>(() => BoundedRead.ReadAllBytes(missing, 1 * ByteUnits.Megabyte));
    }
}