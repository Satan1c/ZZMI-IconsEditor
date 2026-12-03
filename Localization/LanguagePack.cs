using System.Text.Json.Serialization;

namespace ZZMI.IconsEditor.Localization;

internal sealed record LanguagePack(string Id, string Name, IReadOnlyDictionary<string, string> Messages)
{
    public override string ToString() => Name;
}

internal sealed record PackManifest(string? Id, string? Name, string? Version);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PackManifest))]
internal sealed partial class PackJson : JsonSerializerContext;
