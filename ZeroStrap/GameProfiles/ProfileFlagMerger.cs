using ZeroStrap.FastFlagCollections;
using ZeroStrap.FastFlags;

namespace ZeroStrap.GameProfiles
{
    /// <summary>The flags a launch uses with a profile and how much the profile changed.</summary>
    public sealed class ProfileMergeResult
    {
        public ProfileMergeResult(Dictionary<string, string> flags, int profileFlagCount, int skippedInvalid, bool unknownCollection)
        {
            Flags = flags;
            ProfileFlagCount = profileFlagCount;
            SkippedInvalid = skippedInvalid;
            UnknownCollection = unknownCollection;
        }

        /// <summary>Base flags with the profile applied on top; keeps the order of the base flags, then new ones in the order they came.</summary>
        public Dictionary<string, string> Flags { get; }

        /// <summary>How many flags the profile added or gave a different value than the base had.</summary>
        public int ProfileFlagCount { get; }

        /// <summary>Extra flags ignored because their name is not a valid Fast Flag name.</summary>
        public int SkippedInvalid { get; }

        /// <summary>The profile names a collection this version does not have.</summary>
        public bool UnknownCollection { get; }
    }

    /// <summary>effective = base flags, then the profile's collection, then its extra flags; a later value wins.</summary>
    public static class ProfileFlagMerger
    {
        /// <exception cref="CollectionResolveException">The collection cannot be resolved (it needs the processor count).</exception>
        /// <param name="userCollections">The user's own collections; a profile may point at one (see <see cref="ProfileCollectionIds"/>).</param>
        public static ProfileMergeResult Merge(IReadOnlyDictionary<string, string> baseFlags, GameProfile profile, int? logicalProcessors,
            IReadOnlyList<ImportedCollection>? userCollections = null)
        {
            var merged = new Dictionary<string, string>(baseFlags, StringComparer.Ordinal);
            bool unknownCollection = false;

            if (!string.IsNullOrEmpty(profile.CollectionId))
            {
                var official = profile.CollectionId.StartsWith(ProfileCollectionIds.UserPrefix, StringComparison.Ordinal)
                    ? null
                    : ZeroCollectionCatalog.Find(profile.CollectionId);

                if (official is not null)
                {
                    foreach (var (key, value) in CollectionResolver.Resolve(official.LoadTemplate(), official.Parameters, logicalProcessors))
                        merged[key] = value;
                }
                else if (ProfileCollectionIds.FindUser(profile.CollectionId, userCollections) is { } user)
                {
                    var parsed = CollectionPayload.Parse(user.PayloadText);

                    // a user collection that no longer reads as a collection is treated like a missing one
                    if (parsed.Success)
                        foreach (var (key, value) in CollectionResolver.Resolve(parsed.Entries, Array.Empty<CollectionParameter>(), logicalProcessors))
                            merged[key] = value;
                    else
                        unknownCollection = true;
                }
                else
                    unknownCollection = true;
            }

            int skipped = 0;

            foreach (var flag in profile.ExtraFlags)
            {
                if (flag is null || !FastFlagRules.ValidateName(flag.Name).IsValid)
                {
                    skipped++;
                    continue;
                }

                merged[flag.Name] = flag.Value ?? "";
            }

            int changed = 0;

            foreach (var (key, value) in merged)
            {
                if (!baseFlags.TryGetValue(key, out string? original) || !string.Equals(original, value, StringComparison.Ordinal))
                    changed++;
            }

            return new ProfileMergeResult(merged, changed, skipped, unknownCollection);
        }
    }
}
