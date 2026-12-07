using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor;

// Toggling the DDS format for future writes.
internal sealed partial class EditorWindow
{
    private DdsFormat ddsFormat;

    private Task ToggleDdsFormat() => Run(async () =>
    {
        var current = RequireWorkspace();
        var next = ddsFormat == DdsFormat.Bc1 ? DdsFormat.Bc3 : DdsFormat.Bc1;

        if (next == DdsFormat.Bc1 && !await Confirm(L("ddsBc1Title"), L("ddsBc1Warning")))
            return;

        await Task.Run(() => current.SetDdsFormat(next));
        ddsFormat = next;
    });
}
