using System.Globalization;

using ZeroStrap.UI.Utility;

namespace ZeroStrap.UI.ViewModels.Shell
{
    /// <summary>One time a game was joined, as read from a Roblox log. <see cref="Duration"/> is null when it is unknown or implausible.</summary>
    public sealed record GameSession(long PlaceId, DateTime Start, TimeSpan? Duration);

    public enum HomeChipTarget { Flags, Mods, Macros, Memory }

    public sealed record HomeChip(string Text, HomeChipTarget Target);

    /// <summary>One line of the recent-changes list: "HH:mm", the (possibly "x3") title and a short detail.</summary>
    public sealed record HomeChangeRow(string When, string Title, string Detail, string IconKey = "Info24");

    /// <summary>One place within the week: its session count and total known play time (null when no session had a known length).</summary>
    public sealed record HomeMostPlayed(long PlaceId, TimeSpan? Duration, int Sessions);

    /// <summary>One calendar day of the week chart: sessions started that day and the sum of their known durations.</summary>
    public sealed record HomeDayBucket(DateTime Date, int Sessions, TimeSpan KnownTime);

    /// <summary>The "This week" block: sessions that started in the last 7 days.</summary>
    public sealed record HomeWeek(TimeSpan Total, int Sessions, int Games, IReadOnlyList<HomeMostPlayed> MostPlayed, int DaysPlayed = 0);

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

        /// <summary>"Roblox 0.600.1", or "Roblox isn't installed". Nothing checks for a newer client here, so no "up to date" claim.</summary>
        public static string ClientLine(bool installed, string? version) =>
            !installed ? "Roblox isn't installed" : $"Roblox {version}";

        /// <summary>Text of the link under the recent-changes list.</summary>
        public static string SeeAllLinkText(bool expanded) => expanded ? "Show less" : "See all";

        public const string AutosaveTitle = "Configuration saved";
        public const int ChangesCollapsed = 5;
        public const int ChangesExpanded = 30;
        private const int ShortDetailLength = 60;

        /// <summary>
        /// Recent-changes rows: newest first, "Configuration saved" skipped, runs of the same title collapsed into "Title ×n"
        /// (time of the newest), at most <paramref name="max"/> rows. Detail is kept only for a single entry and only when short.
        /// </summary>
        public static List<HomeChangeRow> ChangeRows(IEnumerable<(string Title, string Detail, DateTime Time, ActivityType Kind)> entries, int max, DateTime now)
        {
            var rows = new List<HomeChangeRow>();
            string? runTitle = null;
            DateTime runTime = default;
            ActivityType runKind = default;
            string runDetail = "";
            int runCount = 0;

            void Flush()
            {
                if (runCount == 0)
                    return;

                string title = runCount > 1 ? $"{runTitle} ×{runCount}" : runTitle!;
                string detail = runCount == 1 && runDetail.Length <= ShortDetailLength ? runDetail : "";
                rows.Add(new HomeChangeRow(ChangeTimeText(runTime, now), title, detail, ChangeIconKey(runKind, runTitle!)));
                runCount = 0;
            }

            foreach (var e in entries.OrderByDescending(e => e.Time))
            {
                if (string.Equals(e.Title, AutosaveTitle, StringComparison.Ordinal))
                    continue;

                if (runCount > 0 && string.Equals(e.Title, runTitle, StringComparison.Ordinal))
                {
                    runCount++;
                    continue;
                }

                Flush();

                if (rows.Count >= max)
                    return rows;

                runTitle = e.Title;
                runTime = e.Time;
                runKind = e.Kind;
                runDetail = e.Detail ?? "";
                runCount = 1;
            }

            Flush();

            return rows.Count > max ? rows.GetRange(0, max) : rows;
        }

        private static readonly Regex ModsWord = new(@"\bmods?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

        /// <summary>Name of the WPF-UI symbol for a change row, from its title first and its type second ("Info24" when nothing fits).</summary>
        public static string ChangeIconKey(ActivityType kind, string title)
        {
            title ??= "";

            if (ModsWord.IsMatch(title))
                return "PuzzlePiece24";

            if (title.Contains("macro", StringComparison.OrdinalIgnoreCase))
                return "Record24";

            if (title.Contains("profile", StringComparison.OrdinalIgnoreCase))
                return "Games24";

            if (title.Contains("flag", StringComparison.OrdinalIgnoreCase) || title.Contains("collection", StringComparison.OrdinalIgnoreCase))
                return "Flag24";

            return kind switch
            {
                ActivityType.Theme => "Color24",
                ActivityType.Launch => "Play24",
                ActivityType.Update => "ArrowSync24",
                ActivityType.Backup => title.Contains("restor", StringComparison.OrdinalIgnoreCase) ? "History24" : "Save24",
                ActivityType.Configuration => "Flag24",
                _ => "Info24"
            };
        }

        /// <summary>"15:20" for today, "Yesterday", else "28 Nov" (with the year when it is not this one).</summary>
        public static string ChangeTimeText(DateTime when, DateTime now)
        {
            var culture = CultureInfo.InvariantCulture;

            if (when.Date == now.Date)
                return when.ToString("HH:mm", culture);

            if (when.Date == now.Date.AddDays(-1))
                return "Yesterday";

            return when.Year == now.Year ? when.ToString("d MMM", culture) : when.ToString("d MMM yyyy", culture);
        }

        /// <summary>The 7 local calendar days ending with today (oldest first): sessions started on each and their known play time.</summary>
        public static List<HomeDayBucket> DayBuckets(IEnumerable<GameSession> sessions, DateTime now)
        {
            var today = now.Date;
            var list = sessions.ToList();
            var buckets = new List<HomeDayBucket>(7);

            for (int i = 6; i >= 0; i--)
            {
                var day = today.AddDays(-i);
                var onDay = list.Where(s => s.Start.Date == day).ToList();
                var time = TimeSpan.FromTicks(onDay.Where(s => s.Duration is not null).Sum(s => s.Duration!.Value.Ticks));
                buckets.Add(new HomeDayBucket(day, onDay.Count, time));
            }

            return buckets;
        }

        /// <summary>How many of the buckets have at least one session.</summary>
        public static int DaysPlayed(IEnumerable<HomeDayBucket> buckets) => buckets.Count(b => b.Sessions > 0);

        /// <summary>The M T W T F S S letter of a day.</summary>
        public static string DayLetter(DateTime date) => "SMTWTFS"[(int)date.DayOfWeek].ToString();

        /// <summary>"Tue 1 Dec · 4 sessions · 5 min"; time omitted when unknown, "No games" for an empty day.</summary>
        public static string DayTooltip(HomeDayBucket day)
        {
            string head = day.Date.ToString("ddd d MMM", CultureInfo.InvariantCulture);

            if (day.Sessions == 0)
                return head + " · No games";

            string text = $"{head} · {day.Sessions} session{(day.Sessions == 1 ? "" : "s")}";

            return day.KnownTime >= MinDuration ? text + " · " + DurationText(day.KnownTime) : text;
        }

        /// <summary>"3 sessions · 5 min", or just the sessions when no length is known.</summary>
        public static string MostPlayedText(HomeMostPlayed played)
        {
            string sessions = $"{played.Sessions} session{(played.Sessions == 1 ? "" : "s")}";

            return played.Duration is { } d ? sessions + " · " + DurationText(d) : sessions;
        }

        /// <summary>Sessions that started in the 7 days before <paramref name="now"/>, summed and ranked by place (known time, then sessions).</summary>
        public static HomeWeek WeekSummary(IEnumerable<GameSession> sessions, DateTime now, int top = 3)
        {
            var since = now.AddDays(-7);
            var week = sessions.Where(s => s.Start >= since && s.Start <= now).ToList();

            // every session counts as played; only the ones with a known length add time
            var counted = week.Where(s => s.Duration is not null).ToList();

            var ranked = week
                .GroupBy(s => s.PlaceId)
                .Select(g =>
                {
                    var known = g.Where(s => s.Duration is not null).ToList();
                    TimeSpan? time = known.Count == 0 ? null : TimeSpan.FromTicks(known.Sum(s => s.Duration!.Value.Ticks));
                    return new HomeMostPlayed(g.Key, time, g.Count());
                })
                .OrderByDescending(m => m.Duration ?? TimeSpan.MinValue)
                .ThenByDescending(m => m.Sessions)
                .ThenBy(m => m.PlaceId)
                .ToList();

            return new HomeWeek(
                TimeSpan.FromTicks(counted.Sum(s => s.Duration!.Value.Ticks)),
                week.Count,
                week.Select(s => s.PlaceId).Distinct().Count(),
                ranked.Take(top).ToList(),
                DaysPlayed(DayBuckets(week, now)));
        }

        /// <summary>"6 h 40 min", or "No games this week".</summary>
        public static string WeekTotalText(HomeWeek week) =>
            week.Sessions == 0 ? "No games this week"
            : week.Total < TimeSpan.FromMinutes(1) ? "Under a minute"
            : DurationText(week.Total);

        /// <summary>"3 sessions · 2 games · played 2 of 7 days".</summary>
        public static string WeekCountsText(HomeWeek week) =>
            $"{week.Sessions} session{(week.Sessions == 1 ? "" : "s")} · {week.Games} game{(week.Games == 1 ? "" : "s")} · played {week.DaysPlayed} of 7 days";
    }
}
