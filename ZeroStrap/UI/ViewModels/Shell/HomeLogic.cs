using System.Globalization;

namespace ZeroStrap.UI.ViewModels.Shell
{
    /// <summary>One time a game was joined, as read from a Roblox log. <see cref="Duration"/> is null when it is unknown or implausible.</summary>
    public sealed record GameSession(long PlaceId, DateTime Start, TimeSpan? Duration);

    public enum HomeChipTarget { Flags, Mods, Macros, Memory }

    public sealed record HomeChip(string Text, HomeChipTarget Target);

    /// <summary>One line of the expanded recent-changes list.</summary>
    public sealed record HomeChangeRow(string When, string Title, string Detail);

    /// <summary>The pure parts of the Home page: log pairing, grouping and the short texts.</summary>
    public static class HomeLogic
    {
        private const string JoiningMarker = "! Joining game";
        private const string DisconnectMarker = "[FLog::Network] Time to disconnect replication data:";

        private static readonly Regex JoinPattern = new(@"! Joining game '[0-9a-fA-F\-]{36}' place ([0-9]{1,19}) at ", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

        public static readonly TimeSpan MinDuration = TimeSpan.FromMinutes(1);
        public static readonly TimeSpan MaxDuration = TimeSpan.FromHours(24);

        /// <summary>
        /// Sessions of one log, oldest first. A session ends at the first disconnect line after it, else when the next game is
        /// joined, else (the last one) at <paramref name="fileLastWrite"/>.
        /// </summary>
        public static List<GameSession> ParseSessions(IEnumerable<string> lines, DateTime fileLastWrite)
        {
            var joins = new List<(long Place, DateTime Start, DateTime? End)>();

            foreach (string line in lines)
            {
                if (line.Contains(JoiningMarker, StringComparison.Ordinal))
                {
                    var match = JoinPattern.Match(line);

                    if (match.Success && long.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out long place) && place > 0)
                        joins.Add((place, ParseTimestamp(line) ?? fileLastWrite, null));
                }
                else if (joins.Count > 0 && joins[^1].End is null && line.Contains(DisconnectMarker, StringComparison.Ordinal))
                {
                    var last = joins[^1];
                    joins[^1] = last with { End = ParseTimestamp(line) };
                }
            }

            var sessions = new List<GameSession>(joins.Count);

            for (int i = 0; i < joins.Count; i++)
            {
                var (place, start, end) = joins[i];
                DateTime? finish = end ?? (i + 1 < joins.Count ? joins[i + 1].Start : fileLastWrite);

                sessions.Add(new GameSession(place, start, ValidDuration(finish - start)));
            }

            return sessions;
        }

        /// <summary>The leading "2026-11-01T10:00:00.000Z" of a Roblox log line as local time, or null.</summary>
        public static DateTime? ParseTimestamp(string line)
        {
            int comma = line.IndexOf(',');

            if (comma < 10 || comma > 40)
                return null;

            return DateTime.TryParse(line.AsSpan(0, comma), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var utc)
                ? DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime()
                : null;
        }

        /// <summary>The duration when it is plausible (a minute to a day), else null.</summary>
        public static TimeSpan? ValidDuration(TimeSpan? duration) =>
            duration is { } d && d >= MinDuration && d <= MaxDuration ? d : null;

        /// <summary>Newest session of each place, newest first, at most <paramref name="max"/>.</summary>
        public static List<GameSession> LatestPerPlace(IEnumerable<GameSession> sessions, int max)
        {
            var seen = new HashSet<long>();
            var result = new List<GameSession>();

            foreach (var session in sessions.OrderByDescending(s => s.Start))
            {
                if (seen.Add(session.PlaceId))
                {
                    result.Add(session);

                    if (result.Count >= max)
                        break;
                }
            }

            return result;
        }

        /// <summary>"Today, 15:20", "Yesterday", "28 Nov" (with the year when it is not this one).</summary>
        public static string WhenText(DateTime when, DateTime now)
        {
            var culture = CultureInfo.InvariantCulture;

            if (when.Date == now.Date)
                return "Today, " + when.ToString("HH:mm", culture);

            if (when.Date == now.Date.AddDays(-1))
                return "Yesterday";

            return when.Year == now.Year ? when.ToString("d MMM", culture) : when.ToString("d MMM yyyy", culture);
        }

        /// <summary>"40 min", "1 h 12 min", "2 h".</summary>
        public static string DurationText(TimeSpan duration)
        {
            int minutes = Math.Max(1, (int)Math.Round(duration.TotalMinutes));

            if (minutes < 60)
                return $"{minutes} min";

            int hours = minutes / 60;
            int rest = minutes % 60;

            return rest == 0 ? $"{hours} h" : $"{hours} h {rest} min";
        }

        /// <summary>"Today, 15:20 · 1 h 12 min · profile "Name"" (duration and profile parts as known).</summary>
        public static string DetailText(DateTime when, TimeSpan? duration, string? profileName, DateTime now)
        {
            var parts = new List<string> { WhenText(when, now) };

            if (ValidDuration(duration) is { } d)
                parts.Add(DurationText(d));

            // profiles are named after their game, so repeating the name says nothing
            parts.Add(string.IsNullOrWhiteSpace(profileName) ? "no profile" : "game profile on");

            return string.Join(" · ", parts);
        }

        public static string PlaceholderName(long placeId) => $"Place {placeId}";

        public static string FlagsChipText(int count) => count == 1 ? "1 flag" : $"{count} flags";

        public static string ModsChipText(int count) => count == 1 ? "1 mod on" : $"{count} mods on";

        public static string MacrosChipText(int count) => count == 1 ? "1 macro armed" : $"{count} macros armed";

        public static string MemoryChipText(bool on) => on ? "Memory flags on" : "Memory flags off";

        /// <summary>Flags and memory always show; mods and macros only when there are some.</summary>
        public static List<HomeChip> Chips(int flags, int modsOn, int macrosArmed, bool memoryOn)
        {
            var chips = new List<HomeChip> { new(FlagsChipText(flags), HomeChipTarget.Flags) };

            if (modsOn > 0)
                chips.Add(new(ModsChipText(modsOn), HomeChipTarget.Mods));

            if (macrosArmed > 0)
                chips.Add(new(MacrosChipText(macrosArmed), HomeChipTarget.Macros));

            chips.Add(new(MemoryChipText(memoryOn), HomeChipTarget.Memory));

            return chips;
        }

        /// <summary>"Recent changes: Theme changed 15:20, Backup saved 14:02" (without the "See all" link); empty when there is nothing.</summary>
        public static string RecentChangesText(IEnumerable<(string Title, DateTime Time)> entries, int max = 3)
        {
            // autosave writes "Configuration saved" all the time; it isn't a change worth listing here
            var items = entries
                .Where(e => !string.Equals(e.Title, "Configuration saved", StringComparison.Ordinal))
                .Take(max)
                .Select(e => $"{e.Title} {e.Time.ToString("HH:mm", CultureInfo.InvariantCulture)}")
                .ToList();

            return items.Count == 0 ? "" : "Recent changes: " + string.Join(", ", items);
        }

        /// <summary>"Roblox 0.600.1", or "Roblox isn't installed". Nothing checks for a newer client here, so no "up to date" claim.</summary>
        public static string ClientLine(bool installed, string? version) =>
            !installed ? "Roblox isn't installed" : $"Roblox {version}";

        /// <summary>Text of the link after the recent-changes line.</summary>
        public static string SeeAllLinkText(bool expanded) => expanded ? "Hide" : "See all";

        /// <summary>Rows of the expanded recent-changes list: newest first, at most <paramref name="max"/>.</summary>
        public static List<HomeChangeRow> ChangeRows(IEnumerable<(string Title, string Detail, DateTime Time)> entries, DateTime now, int max = 30) =>
            entries
                .OrderByDescending(e => e.Time)
                .Take(max)
                .Select(e => new HomeChangeRow(WhenText(e.Time, now), e.Title, e.Detail ?? ""))
                .ToList();
    }
}
