namespace ZeroStrap.GameProfiles
{
    /// <summary>Finds the place a Roblox launch is going to join in the launch arguments. Never throws.</summary>
    public static class LaunchPlaceParser
    {
        private const int MaxInputLength = 16 * 1024;

        // "placeId" as its own parameter: after "?", "&", "/", "+" or the start, so "rootPlaceId" is not read as a place.
        private static readonly Regex PlaceParameter = new(@"(?:^|[?&/+\s])placeId=(\d{1,19})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));

        /// <summary>
        /// Handles <c>roblox-player:…placelauncherurl:…%26placeId%3D…</c> (the URL may be percent-encoded more than once),
        /// <c>roblox://experiences/start?placeId=N</c> and <c>roblox://placeId=N</c>.
        /// </summary>
        public static bool TryGetPlaceId(string? args, out long placeId)
        {
            placeId = 0;

            if (string.IsNullOrWhiteSpace(args) || args.Length > MaxInputLength)
                return false;

            try
            {
                string text = args;

                // The launcher URL sits inside the launch URI encoded once, sometimes twice.
                for (int pass = 0; pass < 3; pass++)
                {
                    var match = PlaceParameter.Match(text);

                    if (match.Success && long.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out long value) && value > 0)
                    {
                        placeId = value;
                        return true;
                    }

                    string decoded = Uri.UnescapeDataString(text);

                    if (decoded == text)
                        break;

                    text = decoded;
                }
            }
            catch (Exception)
            {
                // malformed escapes or a regex timeout: no place
            }

            return false;
        }

        /// <summary>
        /// The place of a Roblox game page link (<c>https://www.roblox.com/games/123/Name</c>, also with a locale segment) or a bare number.
        /// </summary>
        public static bool TryParseGameInput(string? input, out long placeId)
        {
            placeId = 0;

            if (string.IsNullOrWhiteSpace(input))
                return false;

            string text = input.Trim();

            if (text.Length > 2048)
                return false;

            if (text.All(c => c is >= '0' and <= '9'))
                return long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out placeId) && placeId > 0;

            try
            {
                var match = Regex.Match(text, @"(?:^|[/.])roblox\.com/(?:[a-z]{2}(?:-[a-z]{2,4})?/)?games/(\d{1,19})(?!\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));

                if (match.Success && long.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out placeId) && placeId > 0)
                    return true;
            }
            catch (Exception)
            {
            }

            return TryGetPlaceId(text, out placeId);
        }
    }
}
