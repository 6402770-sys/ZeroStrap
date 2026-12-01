using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Xunit;

using ZeroStrap.GameProfiles;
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
        public void RecentChangesText_TakesThreeNewest_AndIsEmptyWithoutEntries()
        {
            var t = new DateTime(2026, 12, 1, 15, 20, 0);
            var entries = new[] { ("Theme changed", t), ("Backup saved", t.AddMinutes(-78)), ("Roblox launched", t.AddHours(-3)), ("Old", t.AddDays(-1)) };

            Assert.Equal("Recent changes: Theme changed 15:20, Backup saved 14:02, Roblox launched 12:20", HomeLogic.RecentChangesText(entries));
            Assert.Equal("", HomeLogic.RecentChangesText(Array.Empty<(string, DateTime)>()));
        }

        [Fact]
        public void SeeAllLinkText_TogglesWithExpanded()
        {
            Assert.Equal("See all", HomeLogic.SeeAllLinkText(false));
            Assert.Equal("Hide", HomeLogic.SeeAllLinkText(true));
        }

        [Fact]
        public void ChangeRows_NewestFirst_CappedAtMax()
        {
            var now = new DateTime(2026, 12, 1, 18, 0, 0);
            var entries = Enumerable.Range(0, 40).Select(i => ($"Change {i}", "detail", now.AddMinutes(-i * 5))).Reverse().ToList();

            var rows = HomeLogic.ChangeRows(entries, now);

            Assert.Equal(30, rows.Count);
            Assert.Equal("Change 0", rows[0].Title);
            Assert.Equal("Today, 18:00", rows[0].When);
            Assert.Equal("Change 29", rows[^1].Title);
            Assert.Equal("detail", rows[0].Detail);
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
