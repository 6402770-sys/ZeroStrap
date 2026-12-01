namespace ZeroStrap.GameProfiles
{
    /// <summary>A game as the Roblox web APIs describe it.</summary>
    public sealed record GameInfo(long UniverseId, long PlaceId, string Name, string? IconUrl, long RootPlaceId = 0);

    /// <summary>Place to universe and universe to name/icon, over the shared HTTP client and the existing universe details helper.</summary>
    public sealed class RobloxGameLookup : IUniverseResolver
    {
        public async Task<long?> ResolveUniverseAsync(long placeId, CancellationToken cancellationToken)
        {
            using var response = await App.HttpClient.GetAsync($"https://apis.roblox.com/universes/v1/places/{placeId}/universe", cancellationToken);

            if (!response.IsSuccessStatusCode)
                return null;

            try
            {
                string json = await response.Content.ReadAsStringAsync(cancellationToken);
                long id = JsonSerializer.Deserialize<UniverseIdResponse>(json)?.UniverseId ?? 0;

                return id > 0 ? id : null;
            }
            catch (JsonException)
            {
                // {"universeId":null}: the place is not part of a game
                return null;
            }
        }

        /// <summary>Name and icon of the game of <paramref name="placeId"/>, or null when it cannot be found. Never throws.</summary>
        public async Task<GameInfo?> GetGameAsync(long placeId)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                long? universe = await ResolveUniverseAsync(placeId, cts.Token);

                if (universe is not > 0)
                    return null;

                return await GetByUniverseAsync(universe.Value, placeId);
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine("RobloxGameLookup::GetGameAsync", $"Place {placeId}: {ex.Message}");
                return null;
            }
        }

        public async Task<GameInfo?> GetByUniverseAsync(long universeId, long placeId)
        {
            var details = UniverseDetails.LoadFromCache(universeId);

            if (details is null)
            {
                await UniverseDetails.FetchSingle(universeId);
                details = UniverseDetails.LoadFromCache(universeId);
            }

            if (details?.Data is null || string.IsNullOrWhiteSpace(details.Data.Name))
                return null;

            return new GameInfo(universeId, placeId, details.Data.Name, details.Thumbnail?.ImageUrl, details.Data.RootPlaceId);
        }
    }
}
