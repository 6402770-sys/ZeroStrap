using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Xunit;

using ZeroStrap.GameProfiles;
using ZeroStrap.UI.Utility;
using ZeroStrap.UI.ViewModels.Shell;

namespace ZeroStrap.Tests
{
    public class HomeLogicTests
    {
        private static string Join(string utc, long place) =>
            $"{utc},0.1,abc,6 [FLog::Output] ! Joining game '0a1b2c3d-0a1b-0a1b-0a1b-0a1b2c3d4e5f' place {place} at 128.116.1.1";

        private static string Leave(string utc) => $"{utc},9.9,abc,6 [FLog::Network] Time to disconnect replication data: 0.1";

        private static DateTime Local(string utc) => DateTime.Parse(utc, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal).ToLocalTime();

        [Fact]
        public void Session_EndsAtDisconnect()
        {
            var sessions = HomeLogic.ParseSessions(new[] { Join("2026-11-01T10:00:00.000Z", 5), Leave("2026-11-01T11:12:00.000Z") }, DateTime.Now);

            var s = Assert.Single(sessions);
            Assert.Equal(5, s.PlaceId);
            Assert.Equal(Local("2026-11-01T10:00:00Z"), s.Start);
            Assert.Equal(TimeSpan.FromMinutes(72), s.Duration);
        }

        [Fact]
        public void Session_WithoutDisconnect_EndsAtNextJoin_ThenFileWriteTime()
        {
            var write = Local("2026-11-01T12:00:00Z");
            var sessions = HomeLogic.ParseSessions(new[] { Join("2026-11-01T10:00:00.000Z", 1), Join("2026-11-01T10:40:00.000Z", 2) }, write);

            Assert.Equal(2, sessions.Count);
            Assert.Equal(TimeSpan.FromMinutes(40), sessions[0].Duration);
            Assert.Equal(TimeSpan.FromMinutes(80), sessions[1].Duration);
        }

        [Fact]
        public void Session_DisconnectBelongsToTheJoinBeforeIt_AndOnlyFirstCounts()
        {
            var sessions = HomeLogic.ParseSessions(new[]
            {
                Join("2026-11-01T10:00:00.000Z", 1), Leave("2026-11-01T10:30:00.000Z"), Leave("2026-11-01T10:50:00.000Z"),
                Join("2026-11-01T11:00:00.000Z", 2), Leave("2026-11-01T11:20:00.000Z")
            }, DateTime.Now);

            Assert.Equal(TimeSpan.FromMinutes(30), sessions[0].Duration);
            Assert.Equal(TimeSpan.FromMinutes(20), sessions[1].Duration);
        }

        [Fact]
        public void Duration_UnderAMinuteOrOverADay_IsUnknown()
        {
            var sessions = HomeLogic.ParseSessions(new[]
            {
                Join("2026-11-01T10:00:00.000Z", 1), Leave("2026-11-01T10:00:30.000Z"),
                Join("2026-11-01T10:10:00.000Z", 2), Leave("2026-11-03T10:10:00.000Z")
            }, DateTime.Now);

            Assert.Null(sessions[0].Duration);
            Assert.Null(sessions[1].Duration);
            Assert.Null(HomeLogic.ValidDuration(null));
            Assert.Equal(TimeSpan.FromMinutes(1), HomeLogic.ValidDuration(TimeSpan.FromMinutes(1)));
            Assert.Equal(TimeSpan.FromHours(24), HomeLogic.ValidDuration(TimeSpan.FromHours(24)));
        }

        [Fact]
        public void Junk_IsIgnored_AndMissingTimestampFallsBackToFileTime()
        {
            var write = new DateTime(2026, 11, 1, 9, 0, 0);
            var sessions = HomeLogic.ParseSessions(new[]
            {
                "noise", "! Joining game 'bad' place 99 at x",
                "[FLog::Output] ! Joining game '0a1b2c3d-0a1b-0a1b-0a1b-0a1b2c3d4e5f' place 0 at 1.1.1.1",
                "[FLog::Output] ! Joining game '0a1b2c3d-0a1b-0a1b-0a1b-0a1b2c3d4e5f' place 7 at 1.1.1.1"
            }, write);

            var s = Assert.Single(sessions);
            Assert.Equal(7, s.PlaceId);
            Assert.Equal(write, s.Start);
            Assert.Null(s.Duration);
        }

        [Fact]
        public void LatestPerPlace_KeepsNewestOfEachPlace_AndCaps()
        {
            var t = new DateTime(2026, 11, 1, 10, 0, 0);
            var all = new List<GameSession>
            {
                new(1, t, null), new(2, t.AddHours(1), null), new(1, t.AddHours(2), TimeSpan.FromMinutes(5)), new(3, t.AddHours(-1), null)
            };

            var result = HomeLogic.LatestPerPlace(all, 10);

            Assert.Equal(new long[] { 1, 2, 3 }, result.Select(s => s.PlaceId));
            Assert.Equal(TimeSpan.FromMinutes(5), result[0].Duration);
            Assert.Equal(new long[] { 1, 2 }, HomeLogic.LatestPerPlace(all, 2).Select(s => s.PlaceId));
        }

        [Fact]
        public void WhenText_TodayYesterdayDate()
        {
            var now = new DateTime(2026, 12, 1, 18, 0, 0);

            Assert.Equal("Today, 15:20", HomeLogic.WhenText(new DateTime(2026, 12, 1, 15, 20, 0), now));
            Assert.Equal("Yesterday", HomeLogic.WhenText(new DateTime(2026, 11, 30, 23, 59, 0), now));
            Assert.Equal("28 Nov", HomeLogic.WhenText(new DateTime(2026, 11, 28, 8, 0, 0), now));
            Assert.Equal("28 Nov 2025", HomeLogic.WhenText(new DateTime(2025, 11, 28, 8, 0, 0), now));
        }

        [Theory]
        [InlineData(40, "40 min")]
        [InlineData(1, "1 min")]
        [InlineData(60, "1 h")]
        [InlineData(72, "1 h 12 min")]
        [InlineData(125, "2 h 5 min")]
        public void DurationText(int minutes, string expected) =>
            Assert.Equal(expected, HomeLogic.DurationText(TimeSpan.FromMinutes(minutes)));

        [Fact]
        public void DetailText_JoinsKnownParts()
        {
            var now = new DateTime(2026, 12, 1, 18, 0, 0);
            var when = new DateTime(2026, 12, 1, 15, 20, 0);

            Assert.Equal("Today, 15:20 · 1 h 12 min · game profile on", HomeLogic.DetailText(when, TimeSpan.FromMinutes(72), "Adopt Me", now));
            Assert.Equal("Today, 15:20 · no profile", HomeLogic.DetailText(when, null, null, now));
            Assert.Equal("Today, 15:20 · no profile", HomeLogic.DetailText(when, TimeSpan.FromSeconds(10), " ", now));
        }

        [Fact]
        public void Chips_HideEmptyModsAndMacros_ButKeepFlagsAndMemory()
        {
            var none = HomeLogic.Chips(0, 0, 0, false);
            Assert.Equal(new[] { "0 flags", "Memory flags off" }, none.Select(c => c.Text));

            var all = HomeLogic.Chips(12, 3, 1, true);
            Assert.Equal(new[] { "12 flags", "3 mods on", "1 macro armed", "Memory flags on" }, all.Select(c => c.Text));
            Assert.Equal(new[] { HomeChipTarget.Flags, HomeChipTarget.Mods, HomeChipTarget.Macros, HomeChipTarget.Memory }, all.Select(c => c.Target));
            Assert.Equal("1 flag", HomeLogic.FlagsChipText(1));
            Assert.Equal("1 mod on", HomeLogic.ModsChipText(1));
        }

        [Fact]
        public void SeeAllLinkText_TogglesWithExpanded()
        {
            Assert.Equal("See all", HomeLogic.SeeAllLinkText(false));
            Assert.Equal("Show less", HomeLogic.SeeAllLinkText(true));
        }

        [Fact]
        public void ChangeRows_NewestFirst_CappedAtMax()
        {
            var now = new DateTime(2026, 12, 1, 18, 0, 0);
            var entries = Enumerable.Range(0, 40).Select(i => ($"Change {i}", "detail", now.AddMinutes(-i * 5), ActivityType.Configuration)).Reverse().ToList();

            var rows = HomeLogic.ChangeRows(entries, HomeLogic.ChangesExpanded, now);

            Assert.Equal(30, rows.Count);
            Assert.Equal("Change 0", rows[0].Title);
            Assert.Equal("18:00", rows[0].When);
            Assert.Equal("Change 29", rows[^1].Title);
            Assert.Equal("detail", rows[0].Detail);
            Assert.Equal(5, HomeLogic.ChangeRows(entries, HomeLogic.ChangesCollapsed, now).Count);
        }

        [Fact]
        public void ChangeRows_SkipsAutosave_AndCollapsesConsecutiveTitles()
        {
            var t = new DateTime(2026, 12, 1, 15, 20, 0);
            var entries = new[]
            {
                ("Theme changed", "a", t.AddMinutes(-3), ActivityType.Theme),
                ("Configuration saved", "", t.AddMinutes(-2), ActivityType.Theme),
                ("Theme changed", "b", t.AddMinutes(-1), ActivityType.Theme),
                ("Theme changed", "c", t, ActivityType.Theme),
                ("Backup saved", "x.zip", t.AddMinutes(-30), ActivityType.Theme),
                ("Theme changed", "d", t.AddMinutes(-60), ActivityType.Theme),
            };

            var rows = HomeLogic.ChangeRows(entries, 5, t);

            Assert.Equal(new[] { "Theme changed ×3", "Backup saved", "Theme changed" }, rows.Select(r => r.Title));
            Assert.Equal("15:20", rows[0].When);
            Assert.Equal("", rows[0].Detail);
            Assert.Equal("x.zip", rows[1].Detail);
        }

        [Fact]
        public void ChangeRows_DropsLongDetail_AndHandlesEmpty()
        {
            var t = new DateTime(2026, 12, 1, 9, 5, 0);

            Assert.Empty(HomeLogic.ChangeRows(Array.Empty<(string, string, DateTime, ActivityType)>(), 5, t));
            Assert.Equal("", HomeLogic.ChangeRows(new[] { ("Mod added", new string((char)120, 80), t, ActivityType.Configuration) }, 5, t)[0].Detail);
        }

        [Fact]
        public void WeekSummary_TimeFromKnownDurations_CountsFromAllSessionsInLastSevenDays()
        {
            var now = new DateTime(2026, 12, 1, 18, 0, 0);
            var sessions = new[]
            {
                new GameSession(1, now.AddHours(-2), TimeSpan.FromMinutes(100)),
                new GameSession(2, now.AddDays(-1), TimeSpan.FromMinutes(60)),
                new GameSession(1, now.AddDays(-3), TimeSpan.FromMinutes(40)),
                new GameSession(3, now.AddDays(-2), null),
                new GameSession(4, now.AddDays(-8), TimeSpan.FromMinutes(500)),
            };

            var week = HomeLogic.WeekSummary(sessions, now);

            Assert.Equal(TimeSpan.FromMinutes(200), week.Total);
            Assert.Equal(4, week.Sessions);
            Assert.Equal(3, week.Games);
            Assert.Equal(new long[] { 1, 2, 3 }, week.MostPlayed.Select(m => m.PlaceId));
            Assert.Equal((TimeSpan?)TimeSpan.FromMinutes(140), week.MostPlayed[0].Duration);
            Assert.Null(week.MostPlayed[2].Duration);
            Assert.Equal("3 h 20 min", HomeLogic.WeekTotalText(week));
            Assert.Equal("4 sessions · 3 games · played 4 of 7 days", HomeLogic.WeekCountsText(week));
        }

        [Fact]
        public void WeekSummary_EmptyAndTopLimit()
        {
            var now = new DateTime(2026, 12, 1, 18, 0, 0);
            var none = HomeLogic.WeekSummary(Array.Empty<GameSession>(), now);

            Assert.Equal("No games this week", HomeLogic.WeekTotalText(none));
            Assert.Equal("0 sessions · 0 games · played 0 of 7 days", HomeLogic.WeekCountsText(none));

            var many = Enumerable.Range(1, 5).Select(i => new GameSession(i, now.AddHours(-i), TimeSpan.FromMinutes(10 * i)));
            var week = HomeLogic.WeekSummary(many, now);

            Assert.Equal(3, week.MostPlayed.Count);
            Assert.Equal(5, week.MostPlayed[0].PlaceId);
            Assert.Equal("1 session · 1 game · played 1 of 7 days", HomeLogic.WeekCountsText(HomeLogic.WeekSummary(new[] { new GameSession(9, now.AddHours(-1), TimeSpan.FromMinutes(5)) }, now)));
        }

        [Fact]
        public void DayBuckets_SevenDaysOldestFirst_TodayLast_EmptyDaysKept()
        {
            var now = new DateTime(2026, 12, 1, 0, 30, 0);
            var sessions = new[]
            {
                new GameSession(1, new DateTime(2026, 12, 1, 0, 0, 0), TimeSpan.FromMinutes(5)),      // local midnight belongs to today
                new GameSession(1, new DateTime(2026, 11, 30, 23, 59, 59), TimeSpan.FromMinutes(10)), // last second of yesterday
                new GameSession(2, new DateTime(2026, 11, 30, 12, 0, 0), null),
                new GameSession(3, new DateTime(2026, 11, 25, 8, 0, 0), TimeSpan.FromMinutes(30)),    // oldest day (now - 6 days)
                new GameSession(4, new DateTime(2026, 11, 24, 23, 59, 0), TimeSpan.FromMinutes(99)),  // outside
            };

            var buckets = HomeLogic.DayBuckets(sessions, now);

            Assert.Equal(7, buckets.Count);
            Assert.Equal(new DateTime(2026, 11, 25), buckets[0].Date);
            Assert.Equal(new DateTime(2026, 12, 1), buckets[6].Date);
            Assert.Equal(new[] { 1, 0, 0, 0, 0, 2, 1 }, buckets.Select(b => b.Sessions));
            Assert.Equal(TimeSpan.FromMinutes(30), buckets[0].KnownTime);
            Assert.Equal(TimeSpan.FromMinutes(10), buckets[5].KnownTime);
            Assert.Equal(TimeSpan.FromMinutes(5), buckets[6].KnownTime);
            Assert.Equal(3, HomeLogic.DaysPlayed(buckets));
            Assert.Equal(0, HomeLogic.DaysPlayed(HomeLogic.DayBuckets(Array.Empty<GameSession>(), now)));
        }

        [Fact]
        public void DayLetterAndTooltip()
        {
            var tue = new DateTime(2026, 12, 1);

            Assert.Equal("T", HomeLogic.DayLetter(tue));
            Assert.Equal("S", HomeLogic.DayLetter(tue.AddDays(5)));
            Assert.Equal("M", HomeLogic.DayLetter(tue.AddDays(-1)));
            Assert.Equal("Tue 1 Dec · 4 sessions · 5 min", HomeLogic.DayTooltip(new HomeDayBucket(tue, 4, TimeSpan.FromMinutes(5))));
            Assert.Equal("Tue 1 Dec · 1 session", HomeLogic.DayTooltip(new HomeDayBucket(tue, 1, TimeSpan.Zero)));
            Assert.Equal("Tue 1 Dec · No games", HomeLogic.DayTooltip(new HomeDayBucket(tue, 0, TimeSpan.Zero)));
        }

        [Fact]
        public void MostPlayed_RankedByKnownTime_ThenSessions_UnknownLast()
        {
            var now = new DateTime(2026, 12, 1, 18, 0, 0);
            var sessions = new[]
            {
                new GameSession(10, now.AddHours(-1), TimeSpan.FromMinutes(20)),
                new GameSession(20, now.AddHours(-2), TimeSpan.FromMinutes(10)),
                new GameSession(20, now.AddHours(-3), TimeSpan.FromMinutes(10)),   // 20 min in total, ties 5 and 10 on time, wins on sessions
                new GameSession(30, now.AddHours(-4), null),
                new GameSession(30, now.AddHours(-5), null),
                new GameSession(40, now.AddHours(-6), null),                       // fewer sessions than 30
                new GameSession(5, now.AddHours(-7), TimeSpan.FromMinutes(20)),    // ties 10 on time and sessions, lower id first
            };

            var week = HomeLogic.WeekSummary(sessions, now, top: 10);

            Assert.Equal(new long[] { 20, 5, 10, 30, 40 }, week.MostPlayed.Select(m => m.PlaceId));
            Assert.Equal(2, week.MostPlayed[0].Sessions);
            Assert.Null(week.MostPlayed[3].Duration);
            Assert.Equal("2 sessions · 20 min", HomeLogic.MostPlayedText(week.MostPlayed[0]));
            Assert.Equal("1 session", HomeLogic.MostPlayedText(week.MostPlayed[4]));
        }

        [Theory]
        [InlineData(ActivityType.Theme, "Theme changed", "Color24")]
        [InlineData(ActivityType.Launch, "Roblox launched", "Play24")]
        [InlineData(ActivityType.Update, "Application updated", "ArrowSync24")]
        [InlineData(ActivityType.Backup, "Backup saved", "Save24")]
        [InlineData(ActivityType.Backup, "Backup restored", "History24")]
        [InlineData(ActivityType.Configuration, "Settings imported", "Flag24")]
        [InlineData(ActivityType.Configuration, "Fast Flags imported", "Flag24")]
        [InlineData(ActivityType.Configuration, "Flag collection applied", "Flag24")]
        [InlineData(ActivityType.Configuration, "Game profile saved", "Games24")]
        [InlineData(ActivityType.Configuration, "Mod added", "PuzzlePiece24")]
        [InlineData(ActivityType.Configuration, "Macro recorded", "Record24")]
        [InlineData(ActivityType.Update, "Something else", "ArrowSync24")]
        public void ChangeIconKey_ByTitleThenType(ActivityType kind, string title, string expected)
        {
            Assert.Equal(expected, HomeLogic.ChangeIconKey(kind, title));
            Assert.True(Enum.TryParse<Wpf.Ui.Common.SymbolRegular>(expected, out _));
        }

        [Fact]
        public void ChangeIconKey_UnknownFallsBackToInfo()
        {
            Assert.Equal("Info24", HomeLogic.ChangeIconKey((ActivityType)99, "Whatever"));
        }

        [Fact]
        public void ChangeTimeText_TodayYesterdayOlder()
        {
            var now = new DateTime(2026, 12, 1, 18, 0, 0);

            Assert.Equal("09:05", HomeLogic.ChangeTimeText(new DateTime(2026, 12, 1, 9, 5, 0), now));
            Assert.Equal("Yesterday", HomeLogic.ChangeTimeText(new DateTime(2026, 11, 30, 23, 59, 0), now));
            Assert.Equal("28 Nov", HomeLogic.ChangeTimeText(new DateTime(2026, 11, 28, 10, 0, 0), now));
            Assert.Equal("28 Nov 2025", HomeLogic.ChangeTimeText(new DateTime(2025, 11, 28, 10, 0, 0), now));
        }

        [Fact]
        public void ChangeRows_CarryIconAndTimeText()
        {
            var now = new DateTime(2026, 12, 1, 18, 0, 0);
            var rows = HomeLogic.ChangeRows(new[]
            {
                ("Roblox launched", "x", now.AddMinutes(-5), ActivityType.Launch),
                ("Theme changed", "y", now.AddDays(-1), ActivityType.Theme),
                ("Backup saved", "z", now.AddDays(-4), ActivityType.Backup),
            }, 5, now);

            Assert.Equal(new[] { "17:55", "Yesterday", "27 Nov" }, rows.Select(r => r.When));
            Assert.Equal(new[] { "Play24", "Color24", "Save24" }, rows.Select(r => r.IconKey));
        }

        [Fact]
        public void ClientLine_ForInstalledAndMissing()
        {
            Assert.Equal("Roblox 0.600.1.2", HomeLogic.ClientLine(true, "0.600.1.2"));
            Assert.Equal("Roblox isn't installed", HomeLogic.ClientLine(false, null));
            Assert.Equal("Place 42", HomeLogic.PlaceholderName(42));
        }
    }

    public sealed class RecentSessionsScannerTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "zs-sessions-" + Guid.NewGuid().ToString("N"));

        public RecentSessionsScannerTests() => Directory.CreateDirectory(_dir);

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        [Fact]
        public void ReadsSessionsFromLogs_NewestLogFirst_AndToleratesMissingFolder()
        {
            string line(string utc, long place) => $"{utc},0.1,abc,6 [FLog::Output] ! Joining game '0a1b2c3d-0a1b-0a1b-0a1b-0a1b2c3d4e5f' place {place} at 1.1.1.1";

            string old = Path.Combine(_dir, "old.log");
            File.WriteAllLines(old, new[] { line("2026-11-01T10:00:00.000Z", 1), "2026-11-01T10:30:00.000Z,9,abc,6 [FLog::Network] Time to disconnect replication data: 0.1" });
            File.SetLastWriteTimeUtc(old, new DateTime(2026, 1, 1));

            string fresh = Path.Combine(_dir, "new.log");
            File.WriteAllLines(fresh, new[] { line("2026-11-02T10:00:00.000Z", 2) });
            File.SetLastWriteTimeUtc(fresh, new DateTime(2026, 2, 1));

            var sessions = RecentGamesScanner.ScanSessions(_dir);

            Assert.Equal(new long[] { 2, 1 }, sessions.Select(s => s.PlaceId));
            Assert.Equal(TimeSpan.FromMinutes(30), sessions[1].Duration);
            Assert.Empty(RecentGamesScanner.ScanSessions(Path.Combine(_dir, "nope")));
        }
    }
}
