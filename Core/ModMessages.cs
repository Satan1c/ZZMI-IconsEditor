namespace ZZMI.IconsEditor.Core;

// One throw site per message key: fallbacks drift the moment a key is reworded.
internal static class ModMessages
{
    internal static ModException NotAMod() =>
        new("notAMod", "No default portraits were found in the app folder.");

    // The CSV message has no placeholder; the agent id is never part of the text.
    internal static ModException UnknownAgent() =>
        new("unknownAgent", "Unknown agent.");

    internal static ModException DuplicateDefaultSlot(string slot) =>
        new("duplicateDefaultSlot", "Duplicate default icon slot: {slot}", ("slot", slot));

    // The fallback is the CSV template itself; the slot travels only through the values.
    internal static ModException ConflictingDefaultSlot(string slot) =>
        new("conflictingDefaultSlot", "Conflicting default icon slot: {slot}", ("slot", slot));

    internal static ModException ConflictingDefaultIcons(string agentId) =>
        new("conflictingDefaultIcons", "Conflicting default icons for character: {agent}", ("agent", agentId));

    internal static ModException NoSlots() =>
        new("noSlots", "This character has no selectable icons.");

    internal static ModException CropSourceMissing() =>
        new("cropSourceMissing", "This icon has no stored source image to re-crop.");

    // The fallback carries the number through the same placeholder as the CSV, so it never hardcodes the limit.
    internal static ModException ImageTooLarge(long limitMegabytes) =>
        new("imageTooLarge", "Images cannot exceed {limit} MB.", ("limit", limitMegabytes));

    // The one capped-read failure across the mod files and settings; the fallback IS the CSV template.
    internal static ModException FileTooLarge(string path, long limitBytes) =>
        new("fileTooLarge", "Cannot read {path}: the file is larger than {limit}.",
            ("path", path), ("limit", LimitText(limitBytes)));

    // The cap carries its own unit so a sub-megabyte cap never reads as "0 MB".
    private static string LimitText(long bytes) =>
        bytes >= ByteUnits.Megabyte ? $"{bytes / ByteUnits.Megabyte} MB" : $"{bytes / ByteUnits.Kilobyte} KB";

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

    // The CSV template has no placeholder, so the invalid row is diagnostics and does not travel through values.
    internal static ModException ShapeDefaultsInvalid() =>
        new("shapeDefaultsInvalid", "The shape defaults roster has an invalid row.");
}
