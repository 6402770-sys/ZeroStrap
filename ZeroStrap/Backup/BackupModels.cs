using System.Text.Json;
using System.Text.Json.Serialization;

namespace ZeroStrap.Backup
{
    /// <summary>Ids of the parts a backup is made of. Stored in the manifest and used as top-level folders in the archive.</summary>
    public static class BackupPartIds
    {
        public const string Settings = "settings";
        public const string Flags = "flags";
        public const string Themes = "themes";
        public const string Mods = "mods";
        public const string Macros = "macros";
        public const string Profiles = "profiles";

        public static readonly string[] All = { Settings, Flags, Themes, Mods, Macros, Profiles };
    }

    public sealed class BackupManifestPart
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("files")] public int Files { get; set; }
        [JsonPropertyName("bytes")] public long Bytes { get; set; }
    }

    public sealed class BackupManifest
    {
        public const int CurrentSchema = 1;
        public const string FileName = "manifest.json";

        [JsonPropertyName("schema")] public int Schema { get; set; } = CurrentSchema;
        [JsonPropertyName("appVersion")] public string AppVersion { get; set; } = "";
        [JsonPropertyName("createdUtc")] public DateTime CreatedUtc { get; set; }
        [JsonPropertyName("automatic")] public bool Automatic { get; set; }
        [JsonPropertyName("parts")] public List<BackupManifestPart> Parts { get; set; } = new();

        internal static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    }

    /// <summary>One backup file in the Backups folder.</summary>
    public sealed record BackupInfo(string Path, string FileName, DateTime CreatedUtc, long SizeBytes, bool Automatic, IReadOnlyList<BackupManifestPart> Parts)
    {
        public DateTime CreatedLocal => CreatedUtc.ToLocalTime();
    }

    public sealed class BackupException : Exception
    {
        public BackupException(string message) : base(message) { }
        public BackupException(string message, Exception inner) : base(message, inner) { }
    }

    public sealed record BackupPartResult(string PartId, bool Success, string? Error);

    public sealed class RestoreResult
    {
        public string? SafetyBackupPath { get; init; }
        public List<BackupPartResult> Parts { get; } = new();

        public bool Succeeded => Parts.Count > 0 && Parts.All(p => p.Success);
        public bool AnySucceeded => Parts.Any(p => p.Success);
    }
}
