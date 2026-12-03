using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Views;

// The index is the position in the filter box: all, multiple skins, female, male.
internal static class CharacterFilter
{
    internal const int All = 0;
    internal const int MultipleSkins = 1;
    internal const int Female = 2;
    internal const int Male = 3;

    internal static bool Matches(Agent agent, string query, int filter, Func<string, IEnumerable<string>> namesOf)
    {
        var passes = filter switch
        {
            MultipleSkins => agent.Skins.Count > 1,
            Female => agent.Gender == "female",
            Male => agent.Gender == "male",
            _ => true
        };

        return passes && (string.IsNullOrWhiteSpace(query) || MatchesQuery(agent, query.Trim(), namesOf));
    }

    // Names and skins match in every installed language, not only the selected one.
    private static bool MatchesQuery(Agent agent, string query, Func<string, IEnumerable<string>> namesOf)
    {
        bool Contains(string value) => value.Contains(query, StringComparison.CurrentCultureIgnoreCase);

        return Contains(agent.Id) || Contains(PortraitLabels.FromId(agent.Id)) ||
            namesOf($"character.{agent.Id}").Any(Contains) ||
            agent.Skins.Any(skin => Contains(skin.Id) || PortraitLabels.SkinNames(skin.Id, namesOf).Any(Contains));
    }
}
