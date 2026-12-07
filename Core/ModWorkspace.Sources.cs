namespace ZZMI.IconsEditor.Core;

// Which stored image the shape-setup paths render from, per slot.
internal sealed partial class ModWorkspace
{
    // Kind slots prefer the agent's full portrait (editor/sources/<agent>.png) over the live
    // menu-card texture: the portrait is the uncropped original, so seeds and adjusts keep the
    // most detail. Null when no portrait exists (callers fall back to the live texture) or when
    // the slot is a menu slot, whose card art IS the interop frame.
    internal string? PreferredKindSource(Slot slot) =>
        slot.Kind == IconKind.Menu
            ? null
            : GetFullImage(Agents.First(candidate => candidate.Id == slot.AgentId));
}