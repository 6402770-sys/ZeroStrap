namespace ZeroStrap.GameProfiles
{
    /// <summary>Which macros are armed for a game launched with a profile.</summary>
    public enum GameProfileMacroMode
    {
        /// <summary>Unchanged: the macros that are enabled with a shortcut.</summary>
        Usual,

        /// <summary>Only the profile's macros (that have a shortcut), whether or not they are enabled.</summary>
        Only
    }

    /// <summary>Reads "Usual" / "Only" (any case); anything else, including a number, means Usual so one odd value never drops a profile.</summary>
    internal sealed class MacroModeConverter : JsonConverter<GameProfileMacroMode>
    {
        public override GameProfileMacroMode Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String
                && Enum.TryParse(reader.GetString(), true, out GameProfileMacroMode mode)
                && Enum.IsDefined(mode))
                return mode;

            reader.Skip();
            return GameProfileMacroMode.Usual;
        }

        public override void Write(Utf8JsonWriter writer, GameProfileMacroMode value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToString());
    }

    /// <summary>One extra Fast Flag of a profile. Values are always text, like the Fast Flags file.</summary>
    public sealed class ProfileFlag
    {
        public string Name { get; set; } = "";

        public string Value { get; set; } = "";

        public ProfileFlag()
        {
        }

        public ProfileFlag(string name, string value)
        {
            Name = name;
            Value = value;
        }

        public ProfileFlag Clone() => new(Name, Value);
    }

    /// <summary>Extra Fast Flags and a macro choice that apply when Roblox is launched into one game.</summary>
    public sealed class GameProfile
    {
        public string Id { get; set; } = NewId();

        public long UniverseId { get; set; }

        /// <summary>Places of the game seen so far (the game's page place plus any other place that resolved to the same universe).</summary>
        public List<long> PlaceIds { get; set; } = new();

        public string Name { get; set; } = "";

        public string? IconUrl { get; set; }

        public bool Enabled { get; set; } = true;

        /// <summary>Id of a Zero collection (<see cref="FastFlagCollections.ZeroCollectionCatalog"/>) applied on top of the base flags, or null.</summary>
        public string? CollectionId { get; set; }

        /// <summary>Applied after the collection, in order; a later entry with the same name wins.</summary>
        public List<ProfileFlag> ExtraFlags { get; set; } = new();

        [JsonConverter(typeof(MacroModeConverter))]
        public GameProfileMacroMode MacroMode { get; set; } = GameProfileMacroMode.Usual;

        public List<string> MacroIds { get; set; } = new();

        public static string NewId() => Guid.NewGuid().ToString("N");

        /// <summary>Ids end up on a command line (<c>-macroprofile</c>) and in file names; only a plain token is accepted.</summary>
        public static bool IsValidId(string? id) =>
            !string.IsNullOrEmpty(id) && id.Length <= 64 && id.All(c => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-' or '_');

        public bool HasPlace(long placeId) => PlaceIds.Contains(placeId);

        public GameProfile Clone() => new()
        {
            Id = Id,
            UniverseId = UniverseId,
            PlaceIds = new List<long>(PlaceIds),
            Name = Name,
            IconUrl = IconUrl,
            Enabled = Enabled,
            CollectionId = CollectionId,
            ExtraFlags = ExtraFlags.Select(f => f.Clone()).ToList(),
            MacroMode = MacroMode,
            MacroIds = new List<string>(MacroIds)
        };
    }
}
