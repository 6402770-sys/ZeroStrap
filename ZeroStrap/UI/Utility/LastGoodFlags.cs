using System.Text.Json;

namespace ZeroStrap.UI.Utility
{
    /// <summary>Snapshot of the Fast Flags from the last launch where Roblox opened its log, used by the launch failure dialog.</summary>
    internal static class LastGoodFlags
    {
        private sealed class Snapshot
        {
            public DateTime SavedAt { get; set; }
            public Dictionary<string, string> Flags { get; set; } = new();
        }

        public static string SnapshotPath => Path.Combine(Paths.Base, "LastGoodFlags.json");

        public static Dictionary<string, string> Normalize(IEnumerable<KeyValuePair<string, object>> flags)
            => flags.ToDictionary(kv => kv.Key, kv => kv.Value?.ToString() ?? "");

        /// <summary>Never throws.</summary>
        public static void Save(IEnumerable<KeyValuePair<string, object>> flags)
        {
            try
            {
                Directory.CreateDirectory(Paths.Base);
                var snap = new Snapshot { SavedAt = DateTime.Now, Flags = Normalize(flags) };
                File.WriteAllText(SnapshotPath, JsonSerializer.Serialize(snap, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine("LastGoodFlags::Save", $"Failed: {ex.Message}");
            }
        }

        /// <summary>Returns null when there is no readable snapshot.</summary>
        public static Dictionary<string, string>? Load()
        {
            try
            {
                if (!File.Exists(SnapshotPath))
                    return null;
                return JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(SnapshotPath))?.Flags;
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine("LastGoodFlags::Load", $"Failed: {ex.Message}");
                return null;
            }
        }

        /// <summary>Backs up the current flags, replaces them with the snapshot and saves. Returns the backup path.</summary>
        public static string Restore(Dictionary<string, string> snapshot)
        {
            string dir = Path.Combine(Paths.Base, "Backups");
            Directory.CreateDirectory(dir);
            string backup = Path.Combine(dir, $"FlagsBeforeRestore-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.WriteAllText(backup, JsonSerializer.Serialize(Normalize(App.FastFlags.Prop), new JsonSerializerOptions { WriteIndented = true }));

            App.FastFlags.Prop.Clear();
            foreach (var (k, v) in snapshot)
                App.FastFlags.Prop[k] = v;
            App.FastFlags.Save();
            return backup;
        }
    }
}
