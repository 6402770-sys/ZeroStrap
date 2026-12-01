using System.Security.Cryptography;

namespace ZeroStrap.GameProfiles
{
    /// <summary>The profile chosen for a launch and the flags this launch uses with it.</summary>
    public sealed class ProfileLaunchPlan
    {
        public ProfileLaunchPlan(GameProfile profile, long placeId, ProfileMergeResult merge)
        {
            Profile = profile;
            PlaceId = placeId;
            Merge = merge;
        }

        public GameProfile Profile { get; }

        public long PlaceId { get; }

        public ProfileMergeResult Merge { get; }

        /// <summary>The line logged when the profile is applied.</summary>
        public string Describe() =>
            $"Game profile '{Profile.Name}' applied ({Merge.ProfileFlagCount} flags, macros: "
            + (Profile.MacroMode == GameProfileMacroMode.Only ? $"only {Profile.MacroIds.Count})" : "usual)");
    }

    /// <summary>
    /// Launch side of game profiles: picks the profile for a launch and writes the merged flags into the Roblox version
    /// folder for this launch only. The user's own flags file is never touched; a marker file remembers what was written so
    /// the next launch can take it out again before the usual file comparison puts the user's flags back.
    /// </summary>
    public static class GameProfileLaunch
    {
        public const string MarkerFileName = "GameProfileApplied.json";

        private sealed class Marker
        {
            public string Path { get; set; } = "";

            public string Hash { get; set; } = "";
        }

        /// <summary>
        /// Null when the launch has no place, no enabled matching profile, or the profile cannot be merged (logged); the launch
        /// then goes ahead with the user's flags. Never throws.
        /// </summary>
        public static async Task<ProfileLaunchPlan?> PlanAsync(
            string? launchArgs,
            IReadOnlyDictionary<string, string> baseFlags,
            ProfileMatcher matcher,
            int? logicalProcessors,
            Action<string> log,
            IReadOnlyList<FastFlagCollections.ImportedCollection>? userCollections = null)
        {
            try
            {
                if (!LaunchPlaceParser.TryGetPlaceId(launchArgs, out long placeId))
                    return null;

                var profile = await matcher.FindAsync(placeId);

                if (profile is null)
                    return null;

                if (!profile.Enabled)
                {
                    log($"Game profile '{profile.Name}' matches place {placeId} but is turned off");
                    return null;
                }

                var merge = ProfileFlagMerger.Merge(baseFlags, profile, logicalProcessors, userCollections);

                if (merge.UnknownCollection)
                    log($"Game profile '{profile.Name}' names a collection that is missing or cannot be read, ignoring the collection");

                if (merge.SkippedInvalid > 0)
                    log($"Game profile '{profile.Name}': {merge.SkippedInvalid} extra flag(s) with an invalid name were ignored");

                return new ProfileLaunchPlan(profile, placeId, merge);
            }
            catch (Exception ex)
            {
                log("Game profile skipped: " + ex.Message);
                return null;
            }
        }

        /// <summary>The text of ClientAppSettings.json for a flag map: an indented JSON object of string values, like the flags file.</summary>
        public static string SerializeFlags(IReadOnlyDictionary<string, string> flags) =>
            JsonSerializer.Serialize(flags, new JsonSerializerOptions { WriteIndented = true });

        /// <summary>
        /// Writes <paramref name="flags"/> as the version folder's ClientAppSettings.json and records it in the marker.
        /// On failure nothing is left behind and the exception is thrown.
        /// </summary>
        public static void Write(string versionFile, string markerPath, IReadOnlyDictionary<string, string> flags)
        {
            string contents = SerializeFlags(flags);
            string hash = HashText(contents);

            Directory.CreateDirectory(Path.GetDirectoryName(versionFile)!);

            // what is there now (the user's flags, copied in a moment ago) goes back if the write fails
            byte[]? previous = File.Exists(versionFile) ? File.ReadAllBytes(versionFile) : null;

            // the marker comes first: a crash after the file is written must still be cleaned up next time
            File.WriteAllText(markerPath, JsonSerializer.Serialize(new Marker { Path = versionFile, Hash = hash }));

            try
            {
                ClearReadOnly(versionFile);
                File.WriteAllText(versionFile, contents);
            }
            catch
            {
                try
                {
                    if (previous is null)
                        File.Delete(versionFile);
                    else
                        File.WriteAllBytes(versionFile, previous);
                }
                catch
                {
                }

                TryDelete(markerPath);
                throw;
            }
        }

        /// <summary>
        /// Removes the file a previous profile launch wrote, if it is still exactly that file, so that the normal
        /// "copy the user's flags into the version folder" step starts from the right state. Never throws.
        /// </summary>
        public static void CleanupStale(string markerPath, Action<string> log, string? versionsRoot = null)
        {
            versionsRoot ??= Paths.Versions;

            try
            {
                if (!File.Exists(markerPath))
                    return;

                var marker = JsonSerializer.Deserialize<Marker>(File.ReadAllText(markerPath));

                // only ever a ClientAppSettings.json inside a Roblox version folder, whatever the marker says
                if (marker is not null && !string.IsNullOrEmpty(marker.Path) && IsVersionFlagsFile(marker.Path, versionsRoot) && File.Exists(marker.Path)
                    && string.Equals(HashText(File.ReadAllText(marker.Path)), marker.Hash, StringComparison.Ordinal))
                {
                    ClearReadOnly(marker.Path);
                    File.Delete(marker.Path);
                    log("Removed the flags file written for the previous game profile launch");
                }

                File.Delete(markerPath);
            }
            catch (Exception ex)
            {
                log("Could not clean up after the previous game profile launch: " + ex.Message);
            }
        }

        private static bool IsVersionFlagsFile(string path, string versionsRoot)
        {
            if (string.IsNullOrEmpty(versionsRoot))
                return false;

            string full = Path.GetFullPath(path);
            string root = Path.GetFullPath(versionsRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                && string.Equals(Path.GetFileName(full), "ClientAppSettings.json", StringComparison.OrdinalIgnoreCase);
        }

        private static string HashText(string text) => Convert.ToHexString(SHA256.HashData(new UTF8Encoding(false).GetBytes(text)));

        private static void ClearReadOnly(string path)
        {
            if (File.Exists(path))
                File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
        }

        private static void TryDelete(string path)
        {
            try { File.Delete(path); } catch { }
        }
    }
}
