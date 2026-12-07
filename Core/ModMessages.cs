namespace ZZMI.IconsEditor.Core;

// One throw site per message key: fallbacks drift the moment a key is reworded.
internal static class ModMessages
{
    internal static ModException NotAMod() =>
        new("notAMod", "No default portraits were found in the app folder.");

    internal static ModException UnknownAgent(string agentId) =>
        new("unknownAgent", "Unknown agent.", ("agentId", agentId));

    // The agent is missing before its id is known; the CSV message has no placeholder.
    internal static ModException UnknownAgent() =>
        new("unknownAgent", "Unknown agent.");

    internal static ModException DuplicateDefaultSlot(string slot) =>
        new("duplicateDefaultSlot", $"Duplicate default icon slot: {slot}", ("slot", slot));

    internal static ModException NoSlots() =>
        new("noSlots", "This character has no selectable icons.");

    internal static ModException CropSourceMissing() =>
        new("cropSourceMissing", "This artwork has no stored source image to re-crop.");

    // The fallback carries the number through the same placeholder as the CSV, so it never hardcodes the limit.
    internal static ModException ImageTooLarge(long limitMegabytes) =>
        new("imageTooLarge", "Images cannot exceed {limit} MB.", ("limit", limitMegabytes));

    internal static ModException ImageUnreadable() =>
        new("imageUnreadable", "Choose a readable PNG, JPEG or WebP image.");

    internal static ModException ImageTooManyPixels(long limitMillions) =>
        new("imageTooManyPixels", "The image exceeds {limit} million pixels.", ("limit", limitMillions));

    internal static ModException ImageDecodeFailed() =>
        new("imageDecodeFailed", "Could not decode the image.");

    internal static ModException DataFolderMissing(Exception cause) =>
        new("dataFolderMissing", "The app folder is missing its data folder.", cause);

    // A kind slot starts unconfigured, so "Restore bundled" has nothing to activate there.
    internal static ModException BundledArtworkMissing() =>
        new("bundledArtworkMissing", "This icon has no bundled default to restore.");
}
