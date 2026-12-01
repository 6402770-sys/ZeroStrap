namespace ZeroStrap.Backup
{
    /// <summary>One file or folder of user data that belongs to a backup part.</summary>
    /// <param name="ArchiveName">Name below the part folder inside the archive.</param>
    /// <param name="LivePath">Where it lives on disk.</param>
    /// <param name="ExcludeTopLevel">For folders: names of direct children that are never backed up.</param>
    public sealed record BackupItem(string PartId, string ArchiveName, string LivePath, bool IsDirectory, IReadOnlyCollection<string>? ExcludeTopLevel = null)
    {
        public string ArchivePath => PartId + "/" + ArchiveName;
    }

    /// <summary>
    /// Where the user data lives. Injectable so tests can run in a temp folder. Everything backed up is listed in
    /// <see cref="Items"/>; anything not listed (Versions, Downloads, Logs, FastFlagCatalog, FFlags, Backups, executables...) never is.
    /// </summary>
    public sealed class BackupRoots
    {
        public string Base { get; }
        public string BackupsDirectory { get; }
        public string FlagsFile { get; }
        public string Themes { get; }
        public string CustomThemes { get; }
        public string ThemeMedia { get; }
        public string Macros { get; }
        public string ModsStore { get; }

        public BackupRoots(string baseDirectory, string? flagsFile = null, string? themes = null, string? customThemes = null, string? themeMedia = null, string? macros = null)
        {
            Base = baseDirectory;
            BackupsDirectory = Path.Combine(Base, "Backups");
            FlagsFile = flagsFile ?? Path.Combine(Base, "Modifications", "ClientSettings", "ClientAppSettings.json");
            Themes = themes ?? Path.Combine(Base, "Themes");
            CustomThemes = customThemes ?? Path.Combine(Base, "CustomThemes");
            ThemeMedia = themeMedia ?? Path.Combine(Themes, "Media");
            Macros = macros ?? Path.Combine(Base, "Macros");
            ModsStore = Path.Combine(Base, "Mods");
        }

        public IReadOnlyList<BackupItem> Items
        {
            get
            {
                var list = new List<BackupItem>
                {
                    new(BackupPartIds.Settings, "Settings.json", Path.Combine(Base, "Settings.json"), false),
                    new(BackupPartIds.Settings, "State.json", Path.Combine(Base, "State.json"), false),
                    new(BackupPartIds.Settings, "PlayerState.json", Path.Combine(Base, "PlayerState.json"), false),
                    new(BackupPartIds.Settings, "ActivityLog.json", Path.Combine(Base, "ActivityLog.json"), false),

                    new(BackupPartIds.Flags, "ClientAppSettings.json", FlagsFile, false),
                    new(BackupPartIds.Flags, "FastFlagCollections.json", Path.Combine(Base, "FastFlagCollections.json"), false),
                    new(BackupPartIds.Flags, "FastFlagWorkspace.json", Path.Combine(Base, "FastFlagWorkspace.json"), false),
                    new(BackupPartIds.Flags, "LastGoodFlags.json", Path.Combine(Base, "LastGoodFlags.json"), false),

                    new(BackupPartIds.Themes, "Themes", Themes, true),
                    new(BackupPartIds.Themes, "CustomThemes", CustomThemes, true),

                    // the displaced-files safety folder of Mods Studio is not user data
                    new(BackupPartIds.Mods, "Mods", ModsStore, true, new[] { "Backups" }),

                    new(BackupPartIds.Macros, "Macros", Macros, true),

                    new(BackupPartIds.Profiles, "GameProfiles.json", Path.Combine(Base, "GameProfiles.json"), false),
                };

                // theme media normally sits inside Themes already; only list it separately when it does not
                if (!IsInside(ThemeMedia, Themes))
                    list.Add(new BackupItem(BackupPartIds.Themes, "ThemeMedia", ThemeMedia, true));

                return list;
            }
        }

        private static bool IsInside(string path, string parent)
        {
            string p = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string r = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return p.StartsWith(r, StringComparison.OrdinalIgnoreCase);
        }
    }
}
