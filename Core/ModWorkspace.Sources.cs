namespace ZZMI.IconsEditor.Core;

// Which stored image the shape-setup paths render from, per slot.
internal sealed partial class ModWorkspace
{
    // Circle and rectangle crop copies use the uncropped character portrait.
    internal string? PreferredKindSource(Slot slot) =>
        slot.Kind == IconKind.Menu
            ? null
            : GetFullImage(slot, Agents.First(candidate => candidate.Id == slot.AgentId));

    internal string? GetFullImage(Slot slot, Agent agent)
    {
        if (slot.FullSource is null)
            return GetFullImage(agent);

        var path = GetDefaultSource(slot);
        return File.Exists(path) ? path : null;
    }

    internal string? GetMindscapePortrait(Agent agent)
    {
        var path = _files.PathInside(ModLayout.MindscapePortrait(agent));
        return File.Exists(path) ? path : null;
    }
}
