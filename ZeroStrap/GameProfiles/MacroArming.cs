using ZeroStrap.Macros;

namespace ZeroStrap.GameProfiles
{
    /// <summary>Which macros the macro runtime arms: the enabled ones with a shortcut, or (for a profile launch) only the profile's.</summary>
    public static class MacroArming
    {
        /// <param name="onlyIds">null for the usual rule; otherwise only these macros, whether or not they are enabled.</param>
        public static bool IsArmed(Macro macro, IReadOnlyCollection<string>? onlyIds)
        {
            if (string.IsNullOrWhiteSpace(macro.Hotkey))
                return false;

            return onlyIds is null ? macro.Enabled : onlyIds.Contains(macro.Id);
        }

        public static int Count(IEnumerable<Macro> macros, IReadOnlyCollection<string>? onlyIds) => macros.Count(m => IsArmed(m, onlyIds));

        /// <summary>The macro ids to arm for a profile launch, or null (usual rule) when the profile does not restrict them.</summary>
        public static IReadOnlyCollection<string>? OnlyIdsFor(GameProfile? profile) =>
            profile is { MacroMode: GameProfileMacroMode.Only } ? new HashSet<string>(profile.MacroIds, StringComparer.Ordinal) : null;
    }
}
