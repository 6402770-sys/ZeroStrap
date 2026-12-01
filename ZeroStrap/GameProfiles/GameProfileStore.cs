namespace ZeroStrap.GameProfiles
{
    /// <summary>
    /// GameProfiles.json: loading never throws (an unreadable file gives no profiles, is kept aside and is logged; a damaged
    /// profile inside a readable file is skipped) and saving is atomic (temp file, then swap).
    /// </summary>
    public sealed class GameProfileStore
    {
        public const string FileName = "GameProfiles.json";

        public const long MaxFileBytes = 4 * 1024 * 1024;
        public const int MaxProfiles = 200;
        public const int MaxFlagsPerProfile = 2000;
        public const int MaxPlacesPerProfile = 200;
        public const int MaxMacrosPerProfile = 200;

        private static readonly JsonSerializerOptions Options = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private readonly string _path;
        private readonly Action<string> _log;

        public string FilePath => _path;

        public GameProfileStore(string path, Action<string>? log = null)
        {
            _path = path;
            _log = log ?? (_ => { });
        }

        /// <summary>The store in the ZeroStrap data folder (the file the backup engine covers).</summary>
        public static GameProfileStore Default() =>
            new(Path.Combine(ZeroStrap.Paths.Base, FileName), message => App.Logger.WriteLine("GameProfileStore", message));

        public List<GameProfile> LoadAll()
        {
            var profiles = new List<GameProfile>();

            try
            {
                if (!File.Exists(_path))
                    return profiles;

                if (new FileInfo(_path).Length > MaxFileBytes)
                {
                    _log("GameProfiles.json is too large, ignoring it");
                    KeepAside();
                    return profiles;
                }

                using var document = JsonDocument.Parse(File.ReadAllText(_path), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });

                if (document.RootElement.ValueKind != JsonValueKind.Object
                    || !document.RootElement.TryGetProperty("profiles", out var list)
                    || list.ValueKind != JsonValueKind.Array)
                {
                    _log("GameProfiles.json has no profile list, ignoring it");
                    KeepAside();
                    return profiles;
                }

                var seen = new HashSet<string>(StringComparer.Ordinal);

                foreach (var element in list.EnumerateArray())
                {
                    if (profiles.Count >= MaxProfiles)
                    {
                        _log($"More than {MaxProfiles} profiles, ignoring the rest");
                        break;
                    }

                    GameProfile? profile = null;

                    try
                    {
                        profile = element.Deserialize<GameProfile>(Options);
                    }
                    catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
                    {
                        _log("Skipped a damaged profile: " + ex.Message);
                    }

                    if (profile is null)
                        continue;

                    Sanitize(profile);

                    if (!seen.Add(profile.Id))
                        profile.Id = NewUnusedId(seen);

                    profiles.Add(profile);
                }
            }
            catch (Exception ex)
            {
                _log("Could not read GameProfiles.json: " + ex.Message);
                KeepAside();
                profiles.Clear();
            }

            return profiles;
        }

        /// <summary>Writes all profiles. Returns false (and logs) when the file could not be written.</summary>
        public bool Save(IEnumerable<GameProfile> profiles)
        {
            string temp = _path + ".tmp";

            try
            {
                string? directory = Path.GetDirectoryName(_path);

                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                string json = JsonSerializer.Serialize(new FileRoot { Profiles = profiles.ToList() }, Options);

                File.WriteAllText(temp, json, new UTF8Encoding(false));

                if (File.Exists(_path))
                    File.Replace(temp, _path, null);
                else
                    File.Move(temp, _path);

                return true;
            }
            catch (Exception ex)
            {
                _log("Could not save GameProfiles.json: " + ex.Message);

                try { File.Delete(temp); } catch { }

                return false;
            }
        }

        public GameProfile? Find(string? id) => string.IsNullOrEmpty(id) ? null : LoadAll().FirstOrDefault(p => p.Id == id);

        private sealed class FileRoot
        {
            public int Version { get; set; } = 1;

            public List<GameProfile> Profiles { get; set; } = new();
        }

        // A file that cannot be understood is copied next to itself so the next save does not destroy it.
        private void KeepAside()
        {
            try
            {
                File.Copy(_path, _path + ".bad", true);
            }
            catch (Exception)
            {
            }
        }

        private static string NewUnusedId(HashSet<string> seen)
        {
            string id;

            do
                id = GameProfile.NewId();
            while (!seen.Add(id));

            return id;
        }

        /// <summary>Makes a profile read from disk safe to use: no nulls, valid id, bounded lists, sane values.</summary>
        internal static void Sanitize(GameProfile profile)
        {
            if (!GameProfile.IsValidId(profile.Id))
                profile.Id = GameProfile.NewId();

            profile.Name = (profile.Name ?? "").Trim();

            if (profile.Name.Length > 200)
                profile.Name = profile.Name[..200];

            if (profile.UniverseId < 0)
                profile.UniverseId = 0;

            profile.PlaceIds = (profile.PlaceIds ?? new()).Where(p => p > 0).Distinct().Take(MaxPlacesPerProfile).ToList();

            if (string.IsNullOrWhiteSpace(profile.IconUrl) || !Uri.TryCreate(profile.IconUrl, UriKind.Absolute, out var icon) || icon.Scheme != Uri.UriSchemeHttps)
                profile.IconUrl = null;

            if (string.IsNullOrWhiteSpace(profile.CollectionId))
                profile.CollectionId = null;

            profile.ExtraFlags = (profile.ExtraFlags ?? new())
                .Where(f => f is not null && !string.IsNullOrWhiteSpace(f.Name))
                .Take(MaxFlagsPerProfile)
                .Select(f => new ProfileFlag(f.Name.Trim(), f.Value ?? ""))
                .ToList();

            profile.MacroIds = (profile.MacroIds ?? new()).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).Take(MaxMacrosPerProfile).ToList();

            if (!Enum.IsDefined(profile.MacroMode))
                profile.MacroMode = GameProfileMacroMode.Usual;
        }
    }
}
