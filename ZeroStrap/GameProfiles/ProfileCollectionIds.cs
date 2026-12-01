using ZeroStrap.FastFlagCollections;

namespace ZeroStrap.GameProfiles
{
    /// <summary>
    /// A profile stores the id of an official collection as is ("pure-fps") and the id of one of the user's collections with a
    /// "user:" prefix, so the two can never collide. An unprefixed id that is not official is still looked up among the user's.
    /// </summary>
    public static class ProfileCollectionIds
    {
        public const string UserPrefix = "user:";

        public static string ForUser(string collectionId) => UserPrefix + collectionId;

        /// <summary>The user's collection a stored id points to, or null.</summary>
        public static ImportedCollection? FindUser(string? storedId, IReadOnlyList<ImportedCollection>? userCollections)
        {
            if (string.IsNullOrEmpty(storedId) || userCollections is null)
                return null;

            bool prefixed = storedId.StartsWith(UserPrefix, StringComparison.Ordinal);

            if (!prefixed && ZeroCollectionCatalog.Find(storedId) is not null)
                return null;

            string id = prefixed ? storedId[UserPrefix.Length..] : storedId;

            return userCollections.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.Ordinal));
        }

        /// <summary>The name to show for a stored id, or null when it names no collection that exists.</summary>
        public static string? FindName(string? storedId, IReadOnlyList<ImportedCollection>? userCollections)
        {
            if (string.IsNullOrEmpty(storedId))
                return null;

            if (!storedId.StartsWith(UserPrefix, StringComparison.Ordinal) && ZeroCollectionCatalog.Find(storedId) is { } official)
                return official.Name;

            return FindUser(storedId, userCollections) is { } user ? user.Name : null;
        }
    }
}
