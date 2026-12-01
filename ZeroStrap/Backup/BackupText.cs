using System.Globalization;

namespace ZeroStrap.Backup
{
    /// <summary>User-facing wording for backups.</summary>
    public static class BackupText
    {
        public static string PartLabel(string partId) => partId switch
        {
            BackupPartIds.Settings => "Settings and activity",
            BackupPartIds.Flags => "Fast Flags and collections",
            BackupPartIds.Themes => "Themes",
            BackupPartIds.Mods => "Mods",
            BackupPartIds.Macros => "Macros",
            BackupPartIds.Profiles => "Game profiles",
            _ => partId,
        };

        public static string Size(long bytes)
        {
            if (bytes < 1024) return $"{bytes} B";
            if (bytes < 1024 * 1024) return $"{(bytes / 1024d).ToString("0.#", CultureInfo.InvariantCulture)} KB";
            if (bytes < 1024L * 1024 * 1024) return $"{(bytes / 1024d / 1024).ToString("0.#", CultureInfo.InvariantCulture)} MB";
            return $"{(bytes / 1024d / 1024 / 1024).ToString("0.##", CultureInfo.InvariantCulture)} GB";
        }

        public static string Describe(BackupInfo backup) =>
            $"{backup.CreatedLocal.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)} · {Size(backup.SizeBytes)}" + (backup.Automatic ? " · automatic" : "");
    }
}
