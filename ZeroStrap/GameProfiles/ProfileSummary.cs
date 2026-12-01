using ZeroStrap.FastFlagCollections;

namespace ZeroStrap.GameProfiles
{
    /// <summary>The one-line description of a profile in the list.</summary>
    public static class ProfileSummary
    {
        /// <param name="knownMacroIds">The ids of the macros that exist; when given, a deleted macro in the profile is not counted.</param>
        /// <param name="userCollections">The user's own collections, so a profile pointing at one shows its name.</param>
        public static string Describe(GameProfile profile, IReadOnlyCollection<string>? knownMacroIds = null, IReadOnlyList<ImportedCollection>? userCollections = null)
        {
            var parts = new List<string>();

            if (ProfileCollectionIds.FindName(profile.CollectionId, userCollections) is { } collectionName)
                parts.Add($"Collection \"{collectionName}\"");

            // only flags that will apply: a name that is not valid is skipped at launch
            int extras = profile.ExtraFlags.Count(f => FastFlags.FastFlagRules.ValidateName(f.Name).IsValid);

            if (extras > 0)
                parts.Add(extras == 1 ? "1 extra flag" : $"{extras} extra flags");

            if (profile.MacroMode == GameProfileMacroMode.Only)
            {
                int macros = knownMacroIds is null ? profile.MacroIds.Count : profile.MacroIds.Count(id => knownMacroIds.Contains(id));
                parts.Add(macros switch { 0 => "no macros", 1 => "1 macro", var n => $"{n} macros" });
            }
            else if (parts.Count > 0)
                parts.Add("usual macros");

            return parts.Count == 0 ? "No changes yet" : string.Join(" · ", parts);
        }
    }
}
