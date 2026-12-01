using ZeroStrap.UI.ViewModels.Shell;

namespace ZeroStrap.GameProfiles
{
    /// <summary>
    /// The games joined lately, read from Roblox's own log files (the same "Joining game ... place N" lines the activity
    /// watcher reads; the watcher's history lives in another process and is not kept on disk).
    /// </summary>
    public static class RecentGamesScanner
    {
        private const string JoiningMarker = "! Joining game";

        private static readonly Regex JoinPattern = new(@"! Joining game '[0-9a-fA-F\-]{36}' place ([0-9]{1,19}) at ", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

        /// <summary>Most recently joined places first, without repeats. Never throws.</summary>
        public static IReadOnlyList<long> Scan(string logDirectory, int maxPlaces = 12, int maxFiles = 15)
        {
            var places = new List<long>();

            try
            {
                if (!Directory.Exists(logDirectory))
                    return places;

                var files = new DirectoryInfo(logDirectory)
                    .EnumerateFiles("*.log")
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .Take(maxFiles)
                    .ToList();

                foreach (var file in files)
                {
                    foreach (long place in PlacesIn(file.FullName).AsEnumerable().Reverse())
                    {
                        if (!places.Contains(place))
                            places.Add(place);

                        if (places.Count >= maxPlaces)
                            return places;
                    }
                }
            }
            catch (Exception)
            {
                // a log that disappears or cannot be opened just means fewer suggestions
            }

            return places;
        }

        /// <summary>Every session of the newest logs with its start and (when known) length, newest log first. Never throws.</summary>
        public static List<GameSession> ScanSessions(string logDirectory, int maxFiles = 15)
        {
            var sessions = new List<GameSession>();

            try
            {
                if (!Directory.Exists(logDirectory))
                    return sessions;

                var files = new DirectoryInfo(logDirectory)
                    .EnumerateFiles("*.log")
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .Take(maxFiles)
                    .ToList();

                foreach (var file in files)
                {
                    try
                    {
                        using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        using var reader = new StreamReader(stream);

                        sessions.AddRange(HomeLogic.ParseSessions(ReadLines(reader), file.LastWriteTime));
                    }
                    catch (Exception)
                    {
                        // one unreadable log just means fewer entries
                    }
                }
            }
            catch (Exception)
            {
            }

            return sessions;
        }

        private static IEnumerable<string> ReadLines(StreamReader reader)
        {
            string? line;

            while ((line = reader.ReadLine()) is not null)
            {
                if (line.Contains(JoiningMarker, StringComparison.Ordinal) || line.Contains("Time to disconnect replication data:", StringComparison.Ordinal))
                    yield return line;
            }
        }

        /// <summary>The places a log joined, oldest first.</summary>
        internal static List<long> PlacesIn(string logFile)
        {
            var found = new List<long>();

            try
            {
                using var stream = new FileStream(logFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);

                string? line;

                while ((line = reader.ReadLine()) is not null)
                {
                    if (!line.Contains(JoiningMarker, StringComparison.Ordinal))
                        continue;

                    var match = JoinPattern.Match(line);

                    if (match.Success && long.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out long place) && place > 0)
                        found.Add(place);
                }
            }
            catch (Exception)
            {
            }

            return found;
        }
    }
}
