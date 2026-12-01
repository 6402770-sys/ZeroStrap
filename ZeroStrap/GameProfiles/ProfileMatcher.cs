namespace ZeroStrap.GameProfiles
{
    /// <summary>Looks up the universe a place belongs to. Implementations must honour the cancellation token.</summary>
    public interface IUniverseResolver
    {
        /// <summary>The universe id, or null when it is unknown. May throw; <see cref="ProfileMatcher"/> catches.</summary>
        Task<long?> ResolveUniverseAsync(long placeId, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Finds the profile for a launch: by a place it already lists, otherwise by the universe of the launched place
    /// (a game with several places). A universe hit adds the place to the profile so the next launch needs no web request.
    /// </summary>
    public sealed class ProfileMatcher
    {
        public static readonly TimeSpan DefaultResolveTimeout = TimeSpan.FromSeconds(3);

        private readonly GameProfileStore _store;
        private readonly IUniverseResolver _resolver;
        private readonly TimeSpan _timeout;
        private readonly Action<string> _log;

        public ProfileMatcher(GameProfileStore store, IUniverseResolver resolver, TimeSpan? timeout = null, Action<string>? log = null)
        {
            _store = store;
            _resolver = resolver;
            _timeout = timeout ?? DefaultResolveTimeout;
            _log = log ?? (_ => { });
        }

        /// <summary>The profile for <paramref name="placeId"/> (enabled or not), or null. Never throws.</summary>
        public async Task<GameProfile?> FindAsync(long placeId)
        {
            try
            {
                if (placeId <= 0)
                    return null;

                var profiles = _store.LoadAll();

                if (profiles.Count == 0)
                    return null;

                var byPlace = profiles.FirstOrDefault(p => p.HasPlace(placeId));

                if (byPlace is not null)
                    return byPlace;

                // no web request unless a profile could match by universe
                if (!profiles.Any(p => p.UniverseId > 0))
                    return null;

                long? universe = await ResolveWithTimeout(placeId);

                if (universe is not > 0)
                    return null;

                var byUniverse = profiles.FirstOrDefault(p => p.UniverseId == universe);

                if (byUniverse is null)
                    return null;

                byUniverse.PlaceIds.Add(placeId);
                _store.Save(profiles);
                _log($"Place {placeId} belongs to the universe of profile '{byUniverse.Name}', remembered");

                return byUniverse;
            }
            catch (Exception ex)
            {
                _log("Profile lookup failed: " + ex.Message);
                return null;
            }
        }

        private async Task<long?> ResolveWithTimeout(long placeId)
        {
            using var cts = new CancellationTokenSource(_timeout);

            try
            {
                var work = _resolver.ResolveUniverseAsync(placeId, cts.Token);
                var finished = await Task.WhenAny(work, Task.Delay(_timeout, cts.Token));

                if (finished != work)
                {
                    cts.Cancel();
                    _log($"Resolving the universe of place {placeId} timed out");
                    ObserveLater(work);
                    return null;
                }

                return await work;
            }
            catch (Exception ex)
            {
                _log($"Could not resolve the universe of place {placeId}: {ex.Message}");
                return null;
            }
        }

        // a resolver that ignores its token and fails later must not raise an unobserved task exception
        private static void ObserveLater(Task task) => task.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
    }
}
