using System.Text.Json;

namespace ZZMI.IconsEditor.Core;

internal sealed partial class ModWorkspace
{
    internal DdsFormat GetDdsFormat()
    {
        using var access = _files.Acquire();
        return ReadDdsFormat();
    }

    // Existing DDS files remain usable across preference changes, so only future writes use the new format.
    internal void SetDdsFormat(DdsFormat format)
    {
        var value = format switch
        {
            DdsFormat.Bc1 => "bc1",
            DdsFormat.Bc3 => "bc3",

            // Unreachable for the closed enum; a new member fails loudly instead of defaulting silently.
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };

        UpdateSettings(settings => settings with { DdsFormat = value });
    }

    private DdsFormat ReadDdsFormat() => ResolveDdsFormat(ReadSettings());

    private DdsFormat ResolveDdsFormat(WorkspaceSettings settings)
    {
        var stored = settings.DdsFormat;
        if (stored is null)
        {
            var legacy = _files.PathInside(ModLayout.EditorDirectory, "dds-format");
            stored = File.Exists(legacy) ? BoundedRead.ReadAllText(legacy, BoundedRead.MaxMarkerBytes).Trim() : "bc3";
        }

        return stored switch
        {
            "bc1" => DdsFormat.Bc1,
            "bc3" => DdsFormat.Bc3,
            _ => throw new ModException("ddsFormatInvalid", "Invalid DDS format preference.")
        };
    }

    internal bool GetShowProfileAvatars()
    {
        using var access = _files.Acquire();
        return ReadSettings().ShowProfileAvatars ?? LegacyShowProfileAvatars();
    }

    internal void SetShowProfileAvatars(bool show) =>
        UpdateSettings(settings => settings with { ShowProfileAvatars = show });

    internal bool GetDiagonalCarousel()
    {
        using var access = _files.Acquire();
        return ReadSettings().DiagonalCarousel;
    }

    internal void SetDiagonalCarousel(bool enabled) =>
        UpdateSettings(settings => settings with { DiagonalCarousel = enabled });

    private bool LegacyShowProfileAvatars()
    {
        var path = _files.PathInside("settings", "profile-avatars");
        return File.Exists(path) && BoundedRead.ReadAllText(path, BoundedRead.MaxMarkerBytes).Trim() == "true";
    }

    private WorkspaceSettings ReadSettings()
    {
        var path = _files.PathInside(ModLayout.Settings);
        return File.Exists(path) ? ReadJson(path, ModJson.Default.WorkspaceSettings) : new();
    }

    private void UpdateSettings(Func<WorkspaceSettings, WorkspaceSettings> update)
    {
        using var access = _files.Acquire();
        var settings = update(ReadSettings());
        settings = settings with
        {
            DdsFormat = settings.DdsFormat ?? (ResolveDdsFormat(settings) == DdsFormat.Bc1 ? "bc1" : "bc3"),
            ShowProfileAvatars = settings.ShowProfileAvatars ?? LegacyShowProfileAvatars()
        };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(settings, ModJson.Default.WorkspaceSettings);
        _files.Write(new Dictionary<string, byte[]?> { [_files.PathInside(ModLayout.Settings)] = bytes });
    }
}
