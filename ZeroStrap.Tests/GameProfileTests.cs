using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Xunit;

using ZeroStrap.FastFlagCollections;
using ZeroStrap.GameProfiles;
using ZeroStrap.Macros;

namespace ZeroStrap.Tests
{
    public class LaunchPlaceParserTests
    {
        [Fact]
        public void PlayerUri_WithEncodedLauncherUrl_FindsPlace()
        {
            const string args = "roblox-player:1+launchmode:play+gameinfo:abc+launchtime:1700000000000+placelauncherurl:https%3A%2F%2Fassetgame.roblox.com%2Fgame%2FPlaceLauncher.ashx%3Frequest%3DRequestGameJob%26browserTrackerId%3D5%26placeId%3D107040934010858%26gameId%3D8f1c%26isPlayTogetherGame%3Dfalse+browsertrackerid:5+robloxLocale:en_us";

            Assert.True(LaunchPlaceParser.TryGetPlaceId(args, out long place));
            Assert.Equal(107040934010858, place);
        }

        [Fact]
        public void PlayerUri_DoubleEncoded_FindsPlace()
        {
            const string args = "roblox-player:1+placelauncherurl:https%253A%252F%252Fwww.roblox.com%252FGame%252FPlaceLauncher.ashx%253Frequest%253DRequestGame%2526placeId%253D606849621";

            Assert.True(LaunchPlaceParser.TryGetPlaceId(args, out long place));
            Assert.Equal(606849621, place);
        }

        [Fact]
        public void PlayerUri_RootPlaceIdIsNotAPlace_ButPlaceIdIs()
        {
            const string args = "roblox-player:1+placelauncherurl:https%3A%2F%2Fx%2Fa%3FrootPlaceId%3D111%26placeId%3D222";

            Assert.True(LaunchPlaceParser.TryGetPlaceId(args, out long place));
            Assert.Equal(222, place);
        }

        [Theory]
        [InlineData("roblox://experiences/start?placeId=920587237", 920587237)]
        [InlineData("roblox://experiences/start?placeId=920587237&gameInstanceId=abc-def&launchData=%7B%7D", 920587237)]
        [InlineData("roblox://placeId=4924922222", 4924922222)]
        [InlineData("roblox://navigation/game?PLACEID=5", 5)]
        [InlineData("roblox://experiences/start?gameInstanceId=x&placeId=77", 77)]
        public void RobloxScheme_FindsPlace(string args, long expected)
        {
            Assert.True(LaunchPlaceParser.TryGetPlaceId(args, out long place));
            Assert.Equal(expected, place);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("roblox-player:1+launchmode:play+gameinfo:abc")]
        [InlineData("roblox://experiences/start?placeId=")]
        [InlineData("roblox://experiences/start?placeId=abc")]
        [InlineData("roblox://experiences/start?placeId=0")]
        [InlineData("roblox://experiences/start?placeId=-4")]
        [InlineData("roblox://experiences/start?placeId=99999999999999999999999")]
        [InlineData("roblox-player:1+placelauncherurl:%ZZ%3FplaceId%3D")]
        [InlineData("noplaceId=5")]
        [InlineData("rootPlaceId=5")]
        [InlineData("-version version-abc123")]
        public void Junk_GivesNoPlace(string? args)
        {
            Assert.False(LaunchPlaceParser.TryGetPlaceId(args, out long place));
            Assert.Equal(0, place);
        }

        [Fact]
        public void VeryLongInput_IsRejectedNotScanned()
        {
            Assert.False(LaunchPlaceParser.TryGetPlaceId("x" + new string('a', 100_000) + "&placeId=5", out _));
        }

        [Theory]
        [InlineData("920587237", 920587237)]
        [InlineData("  920587237  ", 920587237)]
        [InlineData("https://www.roblox.com/games/920587237/Some-Game", 920587237)]
        [InlineData("https://www.roblox.com/es/games/920587237/Some-Game", 920587237)]
        [InlineData("roblox.com/games/920587237", 920587237)]
        [InlineData("https://www.roblox.com/games/920587237?privateServerLinkCode=1", 920587237)]
        [InlineData("roblox://experiences/start?placeId=12", 12)]
        public void GameInput_AcceptsLinksAndNumbers(string input, long expected)
        {
            Assert.True(LaunchPlaceParser.TryParseGameInput(input, out long place));
            Assert.Equal(expected, place);
        }

        [Theory]
        [InlineData("")]
        [InlineData("hello")]
        [InlineData("https://example.com/games/123")]
        [InlineData("https://www.roblox.com/users/123/profile")]
        [InlineData("0")]
        [InlineData("12 34")]
        public void GameInput_RejectsOthers(string input)
        {
            Assert.False(LaunchPlaceParser.TryParseGameInput(input, out _));
        }
    }

    public sealed class GameProfileStoreTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "zs-profiles-" + Guid.NewGuid().ToString("N"));
        private readonly List<string> _log = new();

        private string FilePath => Path.Combine(_dir, "GameProfiles.json");

        private GameProfileStore Store => new(FilePath, _log.Add);

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        private void WriteFile(string text)
        {
            Directory.CreateDirectory(_dir);
            File.WriteAllText(FilePath, text);
        }

        [Fact]
        public void MissingFile_GivesEmptyList()
        {
            Assert.Empty(Store.LoadAll());
        }

        [Fact]
        public void SaveThenLoad_RoundTripsEverything()
        {
            var profile = new GameProfile
            {
                UniverseId = 42,
                PlaceIds = { 1, 2 },
                Name = "Game",
                IconUrl = "https://tr.rbxcdn.com/x.png",
                Enabled = false,
                CollectionId = ZeroCollectionCatalog.LowPingId,
                ExtraFlags = { new ProfileFlag("DFIntB", "2"), new ProfileFlag("DFIntA", "1") },
                MacroMode = GameProfileMacroMode.Only,
                MacroIds = { "m1", "m2" }
            };

            Assert.True(Store.Save(new[] { profile }));

            var loaded = Assert.Single(Store.LoadAll());
            Assert.Equal(profile.Id, loaded.Id);
            Assert.Equal(42, loaded.UniverseId);
            Assert.Equal(new long[] { 1, 2 }, loaded.PlaceIds);
            Assert.Equal("Game", loaded.Name);
            Assert.Equal("https://tr.rbxcdn.com/x.png", loaded.IconUrl);
            Assert.False(loaded.Enabled);
            Assert.Equal(ZeroCollectionCatalog.LowPingId, loaded.CollectionId);
            Assert.Equal(new[] { "DFIntB", "DFIntA" }, loaded.ExtraFlags.Select(f => f.Name));
            Assert.Equal(new[] { "2", "1" }, loaded.ExtraFlags.Select(f => f.Value));
            Assert.Equal(GameProfileMacroMode.Only, loaded.MacroMode);
            Assert.Equal(new[] { "m1", "m2" }, loaded.MacroIds);
            Assert.Contains("\"macroMode\": \"Only\"", File.ReadAllText(FilePath));
            Assert.False(File.Exists(FilePath + ".tmp"));
        }

        [Fact]
        public void Save_OverwritesExistingFileAtomically()
        {
            Assert.True(Store.Save(new[] { new GameProfile { Name = "A" } }));
            Assert.True(Store.Save(new[] { new GameProfile { Name = "B" }, new GameProfile { Name = "C" } }));

            Assert.Equal(new[] { "B", "C" }, Store.LoadAll().Select(p => p.Name));
            Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
        }

        [Theory]
        [InlineData("not json at all")]
        [InlineData("[1,2,3]")]
        [InlineData("{\"profiles\": 5}")]
        [InlineData("{}")]
        [InlineData("")]
        public void CorruptFile_GivesEmptyAndIsKeptAside(string text)
        {
            WriteFile(text);

            Assert.Empty(Store.LoadAll());
            Assert.NotEmpty(_log);
            Assert.True(File.Exists(FilePath + ".bad"));
            Assert.Equal(text, File.ReadAllText(FilePath + ".bad"));
        }

        [Fact]
        public void DamagedProfile_IsSkipped_OthersLoad()
        {
            WriteFile(@"
                { ""profiles"": [
                    { ""id"": ""good1"", ""name"": ""One"", ""universeId"": 1 },
                    { ""id"": ""bad"", ""universeId"": ""not a number"" },
                    ""just a string"",
                    { ""id"": ""good2"", ""name"": ""Two"", ""universeId"": 2 }
                ] }
                ");

            Assert.Equal(new[] { "One", "Two" }, Store.LoadAll().Select(p => p.Name));
        }

        [Fact]
        public void OddValues_AreSanitised()
        {
            WriteFile(@"
                { ""profiles"": [ {
                    ""id"": ""bad id with spaces"", ""name"": ""  Spaced  "", ""universeId"": -5,
                    ""placeIds"": [0, -1, 7, 7, 8], ""iconUrl"": ""javascript:alert(1)"",
                    ""collectionId"": ""  "", ""macroMode"": ""something else"",
                    ""extraFlags"": [ null, { ""name"": """", ""value"": ""x"" }, { ""name"": "" DFIntA "", ""value"": null } ],
                    ""macroIds"": ["""", ""a"", ""a"", ""b""]
                } ] }
                ");

            var p = Assert.Single(Store.LoadAll());
            Assert.True(GameProfile.IsValidId(p.Id));
            Assert.NotEqual("bad id with spaces", p.Id);
            Assert.Equal("Spaced", p.Name);
            Assert.Equal(0, p.UniverseId);
            Assert.Equal(new long[] { 7, 8 }, p.PlaceIds);
            Assert.Null(p.IconUrl);
            Assert.Null(p.CollectionId);
            Assert.Equal(GameProfileMacroMode.Usual, p.MacroMode);
            var flag = Assert.Single(p.ExtraFlags);
            Assert.Equal("DFIntA", flag.Name);
            Assert.Equal("", flag.Value);
            Assert.Equal(new[] { "a", "b" }, p.MacroIds);
            Assert.True(p.Enabled);
        }

        [Fact]
        public void DuplicateIds_GetNewOnes()
        {
            WriteFile("{ \"profiles\": [ { \"id\": \"same\", \"name\": \"A\" }, { \"id\": \"same\", \"name\": \"B\" } ] }");

            var all = Store.LoadAll();

            Assert.Equal(2, all.Count);
            Assert.NotEqual(all[0].Id, all[1].Id);
        }

        [Fact]
        public void MacroMode_IsReadCaseInsensitively_AndNumbersMeanUsual()
        {
            WriteFile("{ \"profiles\": [ { \"id\": \"a\", \"macroMode\": \"only\" }, { \"id\": \"b\", \"macroMode\": 1 }, { \"id\": \"c\" } ] }");

            Assert.Equal(new[] { GameProfileMacroMode.Only, GameProfileMacroMode.Usual, GameProfileMacroMode.Usual }, Store.LoadAll().Select(p => p.MacroMode));
        }

        [Fact]
        public void TooManyProfiles_AreCut()
        {
            var many = Enumerable.Range(0, GameProfileStore.MaxProfiles + 20).Select(i => new GameProfile { Name = "g" + i });
            Store.Save(many);

            Assert.Equal(GameProfileStore.MaxProfiles, Store.LoadAll().Count);
        }

        [Fact]
        public void Find_ReturnsByIdOrNull()
        {
            var p = new GameProfile { Name = "X" };
            Store.Save(new[] { p });

            Assert.Equal("X", Store.Find(p.Id)?.Name);
            Assert.Null(Store.Find("nope"));
            Assert.Null(Store.Find(null));
        }

        [Fact]
        public void Save_ToUnwritableLocation_ReturnsFalse()
        {
            WriteFile("x");
            var blocked = new GameProfileStore(Path.Combine(FilePath, "inside.json"), _log.Add);

            Assert.False(blocked.Save(new[] { new GameProfile() }));
        }

        [Theory]
        [InlineData("abc123", true)]
        [InlineData("a-b_c", true)]
        [InlineData("", false)]
        [InlineData(null, false)]
        [InlineData("a b", false)]
        [InlineData("a\"b", false)]
        [InlineData("-x", true)]
        public void IsValidId_AcceptsPlainTokensOnly(string? id, bool valid)
        {
            Assert.Equal(valid, GameProfile.IsValidId(id));
        }
    }

    public sealed class ProfileMatcherTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "zs-match-" + Guid.NewGuid().ToString("N"));
        private readonly List<string> _log = new();

        private GameProfileStore Store => new(Path.Combine(_dir, "GameProfiles.json"), _log.Add);

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        private sealed class FakeResolver : IUniverseResolver
        {
            public Func<long, CancellationToken, Task<long?>> Handler { get; set; } = (_, _) => Task.FromResult<long?>(null);

            public int Calls;

            public Task<long?> ResolveUniverseAsync(long placeId, CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref Calls);
                return Handler(placeId, cancellationToken);
            }
        }

        [Fact]
        public async Task PlaceHit_NeedsNoWebRequest()
        {
            var profile = new GameProfile { Name = "Hit", UniverseId = 5, PlaceIds = { 100 } };
            Store.Save(new[] { profile });
            var resolver = new FakeResolver();

            var found = await new ProfileMatcher(Store, resolver, log: _log.Add).FindAsync(100);

            Assert.Equal(profile.Id, found?.Id);
            Assert.Equal(0, resolver.Calls);
        }

        [Fact]
        public async Task UniverseHit_AddsPlace_AndSaves_ThenNextTimeIsAPlaceHit()
        {
            var profile = new GameProfile { Name = "Uni", UniverseId = 5, PlaceIds = { 100 } };
            Store.Save(new[] { profile, new GameProfile { Name = "Other", UniverseId = 6, PlaceIds = { 200 } } });
            var resolver = new FakeResolver { Handler = (_, _) => Task.FromResult<long?>(5) };
            var matcher = new ProfileMatcher(Store, resolver, log: _log.Add);

            var found = await matcher.FindAsync(101);

            Assert.Equal(profile.Id, found?.Id);
            Assert.Equal(1, resolver.Calls);
            Assert.Equal(new long[] { 100, 101 }, Store.Find(profile.Id)!.PlaceIds);
            Assert.Equal(new long[] { 200 }, Store.LoadAll().Single(p => p.Name == "Other").PlaceIds);

            var again = await matcher.FindAsync(101);
            Assert.Equal(profile.Id, again?.Id);
            Assert.Equal(1, resolver.Calls);
        }

        [Fact]
        public async Task UniverseResolvesToUnknownGame_GivesNull_AndChangesNothing()
        {
            Store.Save(new[] { new GameProfile { Name = "A", UniverseId = 5, PlaceIds = { 100 } } });
            var resolver = new FakeResolver { Handler = (_, _) => Task.FromResult<long?>(99) };

            Assert.Null(await new ProfileMatcher(Store, resolver, log: _log.Add).FindAsync(101));
            Assert.Equal(new long[] { 100 }, Store.LoadAll().Single().PlaceIds);
        }

        [Fact]
        public async Task ResolverThrows_GivesNull_NeverThrows()
        {
            Store.Save(new[] { new GameProfile { Name = "A", UniverseId = 5, PlaceIds = { 100 } } });
            var resolver = new FakeResolver { Handler = (_, _) => throw new InvalidOperationException("offline") };

            Assert.Null(await new ProfileMatcher(Store, resolver, log: _log.Add).FindAsync(101));
            Assert.Contains(_log, l => l.Contains("offline"));
        }

        [Fact]
        public async Task ResolverFaultsAsynchronously_GivesNull()
        {
            Store.Save(new[] { new GameProfile { Name = "A", UniverseId = 5, PlaceIds = { 100 } } });
            var resolver = new FakeResolver { Handler = async (_, _) => { await Task.Yield(); throw new System.Net.Http.HttpRequestException("503"); } };

            Assert.Null(await new ProfileMatcher(Store, resolver, log: _log.Add).FindAsync(101));
        }

        [Fact]
        public async Task ResolverHangs_TimesOut_AndHonoursTimeout()
        {
            Store.Save(new[] { new GameProfile { Name = "A", UniverseId = 5, PlaceIds = { 100 } } });
            var resolver = new FakeResolver { Handler = async (_, _) => { await Task.Delay(TimeSpan.FromSeconds(30)); return 5; } };
            var started = DateTime.UtcNow;

            var found = await new ProfileMatcher(Store, resolver, TimeSpan.FromMilliseconds(150), _log.Add).FindAsync(101);

            Assert.Null(found);
            Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(5));
            Assert.Contains(_log, l => l.Contains("timed out"));
        }

        [Fact]
        public async Task ResolverThatIgnoresItsTokenAndFailsLate_IsObserved()
        {
            Store.Save(new[] { new GameProfile { Name = "A", UniverseId = 5, PlaceIds = { 100 } } });
            var resolver = new FakeResolver { Handler = async (_, _) => { await Task.Delay(300); throw new InvalidOperationException("late"); } };

            Assert.Null(await new ProfileMatcher(Store, resolver, TimeSpan.FromMilliseconds(50), _log.Add).FindAsync(101));
            await Task.Delay(500);
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        [Fact]
        public async Task NoProfiles_OrNoUniverseOnAnyProfile_MakesNoWebRequest()
        {
            var resolver = new FakeResolver { Handler = (_, _) => Task.FromResult<long?>(5) };
            var matcher = new ProfileMatcher(Store, resolver, log: _log.Add);

            Assert.Null(await matcher.FindAsync(1));

            Store.Save(new[] { new GameProfile { Name = "NoUniverse", UniverseId = 0, PlaceIds = { 7 } } });
            Assert.Null(await matcher.FindAsync(1));
            Assert.Equal(0, resolver.Calls);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-3)]
        public async Task InvalidPlace_GivesNull(long place)
        {
            Store.Save(new[] { new GameProfile { UniverseId = 5, PlaceIds = { 100 } } });

            Assert.Null(await new ProfileMatcher(Store, new FakeResolver(), log: _log.Add).FindAsync(place));
        }

        [Fact]
        public async Task CorruptStore_GivesNull()
        {
            Directory.CreateDirectory(_dir);
            File.WriteAllText(Path.Combine(_dir, "GameProfiles.json"), "garbage");

            Assert.Null(await new ProfileMatcher(Store, new FakeResolver(), log: _log.Add).FindAsync(1));
        }

        [Fact]
        public async Task DisabledProfile_IsStillFound_ButLaunchPlanSkipsIt()
        {
            Store.Save(new[] { new GameProfile { Name = "Off", UniverseId = 5, PlaceIds = { 100 }, Enabled = false, ExtraFlags = { new ProfileFlag("DFIntA", "1") } } });
            var matcher = new ProfileMatcher(Store, new FakeResolver(), log: _log.Add);

            Assert.NotNull(await matcher.FindAsync(100));
            Assert.Null(await GameProfileLaunch.PlanAsync("roblox://experiences/start?placeId=100", new Dictionary<string, string>(), matcher, 8, _log.Add));
        }
    }

    public class ProfileFlagMergerTests
    {
        private static Dictionary<string, string> Base(params (string, string)[] pairs) => pairs.ToDictionary(p => p.Item1, p => p.Item2);

        [Fact]
        public void EmptyProfile_ChangesNothing()
        {
            var result = ProfileFlagMerger.Merge(Base(("DFIntA", "1"), ("FFlagB", "True")), new GameProfile(), 8);

            Assert.Equal(new[] { "DFIntA", "FFlagB" }, result.Flags.Keys);
            Assert.Equal(0, result.ProfileFlagCount);
            Assert.Equal(0, result.SkippedInvalid);
            Assert.False(result.UnknownCollection);
        }

        [Fact]
        public void ExtraFlags_AddAndOverride_LaterWins()
        {
            var profile = new GameProfile
            {
                ExtraFlags =
                {
                    new ProfileFlag("DFIntA", "2"),
                    new ProfileFlag("DFIntNew", "9"),
                    new ProfileFlag("DFIntNew", "10")
                }
            };

            var result = ProfileFlagMerger.Merge(Base(("DFIntA", "1"), ("FFlagKeep", "True")), profile, 8);

            Assert.Equal("2", result.Flags["DFIntA"]);
            Assert.Equal("10", result.Flags["DFIntNew"]);
            Assert.Equal("True", result.Flags["FFlagKeep"]);
            Assert.Equal(3, result.Flags.Count);
            Assert.Equal(2, result.ProfileFlagCount);
        }

        [Fact]
        public void ExtraFlag_WithSameValueAsBase_IsNotCounted()
        {
            var result = ProfileFlagMerger.Merge(Base(("DFIntA", "1")), new GameProfile { ExtraFlags = { new ProfileFlag("DFIntA", "1") } }, 8);

            Assert.Equal(0, result.ProfileFlagCount);
        }

        [Fact]
        public void Collection_IsAppliedOverBase_ThenExtrasOverCollection()
        {
            var lowPing = ZeroCollectionCatalog.Find(ZeroCollectionCatalog.LowPingId)!;
            var template = lowPing.LoadTemplate();
            string key = template[0].Key;
            string value = template[0].Value;

            var profile = new GameProfile { CollectionId = lowPing.Id, ExtraFlags = { new ProfileFlag(key, "7777") } };

            var overBase = ProfileFlagMerger.Merge(Base((key, "base-value"), ("FFlagOnlyBase", "True")), new GameProfile { CollectionId = lowPing.Id }, 8);
            Assert.Equal(value, overBase.Flags[key]);
            Assert.Equal("True", overBase.Flags["FFlagOnlyBase"]);
            Assert.True(template.All(t => overBase.Flags[t.Key] == t.Value));

            var withExtra = ProfileFlagMerger.Merge(Base((key, "base-value")), profile, 8);
            Assert.Equal("7777", withExtra.Flags[key]);
            Assert.Equal(template.Count, withExtra.Flags.Count(f => template.Any(t => t.Key == f.Key)));
        }

        [Fact]
        public void Collection_ResolvesTheFpsPlaceholder_NeverWritesItLiterally()
        {
            var pure = ZeroCollectionCatalog.Find(ZeroCollectionCatalog.PureFpsId)!;

            var result = ProfileFlagMerger.Merge(Base(), new GameProfile { CollectionId = pure.Id }, 12);

            Assert.Equal("11", result.Flags["DFIntRuntimeConcurrency"]);
            Assert.DoesNotContain(result.Flags.Values, v => ZeroCollectionCatalog.IsPlaceholder(v));
        }

        [Fact]
        public void Collection_NeedingProcessorCount_ThrowsWhenUnknown()
        {
            Assert.Throws<CollectionResolveException>(() => ProfileFlagMerger.Merge(Base(), new GameProfile { CollectionId = ZeroCollectionCatalog.PureFpsId }, null));
        }

        [Fact]
        public void UnknownCollection_IsIgnored_AndReported()
        {
            var result = ProfileFlagMerger.Merge(Base(("DFIntA", "1")), new GameProfile { CollectionId = "gone", ExtraFlags = { new ProfileFlag("DFIntB", "2") } }, 8);

            Assert.True(result.UnknownCollection);
            Assert.Equal(2, result.Flags.Count);
        }

        [Fact]
        public void InvalidNames_AreSkippedAndCounted()
        {
            var profile = new GameProfile
            {
                ExtraFlags =
                {
                    new ProfileFlag("", "1"),
                    new ProfileFlag("NotAFlag", "1"),
                    new ProfileFlag("DFInt Bad Name", "1"),
                    new ProfileFlag("DFIntGood", "1")
                }
            };

            var result = ProfileFlagMerger.Merge(Base(), profile, 8);

            Assert.Equal(new[] { "DFIntGood" }, result.Flags.Keys);
            Assert.Equal(3, result.SkippedInvalid);
            Assert.Equal(1, result.ProfileFlagCount);
        }

        [Fact]
        public void BaseIsNeverMutated()
        {
            var baseFlags = Base(("DFIntA", "1"));

            ProfileFlagMerger.Merge(baseFlags, new GameProfile { ExtraFlags = { new ProfileFlag("DFIntA", "2") } }, 8);

            Assert.Equal("1", baseFlags["DFIntA"]);
        }
    }

    public class MacroArmingTests
    {
        private static Macro M(string id, bool enabled, string? hotkey) => new() { Id = id, Name = id, Enabled = enabled, Hotkey = hotkey };

        [Fact]
        public void Usual_ArmsEnabledMacrosWithAShortcut()
        {
            var macros = new[] { M("a", true, "F6"), M("b", false, "F7"), M("c", true, null), M("d", true, "  ") };

            Assert.Equal(new[] { "a" }, macros.Where(m => MacroArming.IsArmed(m, null)).Select(m => m.Id));
            Assert.Equal(1, MacroArming.Count(macros, null));
        }

        [Fact]
        public void Only_ArmsListedMacrosWithAShortcut_RegardlessOfEnabled()
        {
            var macros = new[] { M("a", true, "F6"), M("b", false, "F7"), M("c", false, null), M("d", true, "F8") };
            var only = new HashSet<string> { "b", "c", "missing" };

            Assert.Equal(new[] { "b" }, macros.Where(m => MacroArming.IsArmed(m, only)).Select(m => m.Id));
            Assert.Equal(1, MacroArming.Count(macros, only));
        }

        [Fact]
        public void Only_WithEmptySet_ArmsNothing_NotTheUsualOnes()
        {
            var macros = new[] { M("a", true, "F6") };

            Assert.Equal(0, MacroArming.Count(macros, new HashSet<string>()));
        }

        [Fact]
        public void OnlyIdsFor_FollowsMacroMode()
        {
            Assert.Null(MacroArming.OnlyIdsFor(null));
            Assert.Null(MacroArming.OnlyIdsFor(new GameProfile { MacroMode = GameProfileMacroMode.Usual, MacroIds = { "a" } }));

            var ids = MacroArming.OnlyIdsFor(new GameProfile { MacroMode = GameProfileMacroMode.Only, MacroIds = { "a", "b" } });
            Assert.Equal(2, ids!.Count);
            Assert.Contains("a", ids);

            Assert.Empty(MacroArming.OnlyIdsFor(new GameProfile { MacroMode = GameProfileMacroMode.Only })!);
        }
    }

    public sealed class GameProfileLaunchFileTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "zs-launch-" + Guid.NewGuid().ToString("N"));
        private readonly List<string> _log = new();

        private string VersionFile => Path.Combine(_dir, "Versions", "version-x", "ClientSettings", "ClientAppSettings.json");

        private string Marker => Path.Combine(_dir, GameProfileLaunch.MarkerFileName);

        public GameProfileLaunchFileTests() => Directory.CreateDirectory(_dir);

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        private void PutUserFile(string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(VersionFile)!);
            File.WriteAllText(VersionFile, text);
        }

        [Fact]
        public void SerializeFlags_IsIndentedJsonObjectOfStrings()
        {
            string json = GameProfileLaunch.SerializeFlags(new Dictionary<string, string> { ["DFIntA"] = "1", ["FFlagB"] = "True" });

            Assert.Equal("{\n  \"DFIntA\": \"1\",\n  \"FFlagB\": \"True\"\n}".Replace("\n", Environment.NewLine), json);
        }

        [Fact]
        public void Write_ReplacesTheUsersFile_AndRecordsAMarker()
        {
            PutUserFile("{ \"DFIntA\": \"1\" }");

            GameProfileLaunch.Write(VersionFile, Marker, new Dictionary<string, string> { ["DFIntA"] = "5" });

            Assert.Equal("5", System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(VersionFile))!["DFIntA"]);
            Assert.True(File.Exists(Marker));
        }

        [Fact]
        public void Write_WorksWithoutAnExistingFileOrFolder_AndOverReadOnly()
        {
            GameProfileLaunch.Write(VersionFile, Marker, new Dictionary<string, string> { ["DFIntA"] = "5" });
            File.SetAttributes(VersionFile, FileAttributes.ReadOnly);

            GameProfileLaunch.Write(VersionFile, Marker, new Dictionary<string, string> { ["DFIntA"] = "6" });

            Assert.Contains("\"6\"", File.ReadAllText(VersionFile));
        }

        [Fact]
        public void CleanupStale_RemovesTheProfileFile_AndTheMarker()
        {
            PutUserFile("{ \"DFIntA\": \"1\" }");
            GameProfileLaunch.Write(VersionFile, Marker, new Dictionary<string, string> { ["DFIntA"] = "5" });

            GameProfileLaunch.CleanupStale(Marker, _log.Add, Path.Combine(_dir, "Versions"));

            Assert.False(File.Exists(VersionFile));
            Assert.False(File.Exists(Marker));
        }

        [Fact]
        public void CleanupStale_LeavesAFileSomeoneElseChanged()
        {
            GameProfileLaunch.Write(VersionFile, Marker, new Dictionary<string, string> { ["DFIntA"] = "5" });
            File.WriteAllText(VersionFile, "{ \"DFIntA\": \"user\" }");

            GameProfileLaunch.CleanupStale(Marker, _log.Add, Path.Combine(_dir, "Versions"));

            Assert.True(File.Exists(VersionFile));
            Assert.Contains("user", File.ReadAllText(VersionFile));
            Assert.False(File.Exists(Marker));
        }

        [Fact]
        public void CleanupStale_WithNoMarker_OrBrokenMarker_DoesNothing()
        {
            PutUserFile("{ \"DFIntA\": \"1\" }");

            GameProfileLaunch.CleanupStale(Marker, _log.Add, Path.Combine(_dir, "Versions"));
            Assert.True(File.Exists(VersionFile));

            File.WriteAllText(Marker, "garbage");
            GameProfileLaunch.CleanupStale(Marker, _log.Add, Path.Combine(_dir, "Versions"));
            Assert.True(File.Exists(VersionFile));
        }

        [Fact]
        public void Write_Failure_PutsTheUsersFileBack_AndRemovesTheMarker()
        {
            PutUserFile("{ \"DFIntA\": \"1\" }");
            using var lockHandle = new FileStream(VersionFile, FileMode.Open, FileAccess.Read, FileShare.Read);

            Assert.ThrowsAny<IOException>(() => GameProfileLaunch.Write(VersionFile, Marker, new Dictionary<string, string> { ["DFIntA"] = "5" }));

            Assert.False(File.Exists(Marker));
            lockHandle.Dispose();
            Assert.Equal("{ \"DFIntA\": \"1\" }", File.ReadAllText(VersionFile));
        }
    }

    public sealed class GameProfileLaunchPlanTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "zs-plan-" + Guid.NewGuid().ToString("N"));
        private readonly List<string> _log = new();

        private GameProfileStore Store => new(Path.Combine(_dir, "GameProfiles.json"), _log.Add);

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        private sealed class NoResolver : IUniverseResolver
        {
            public Task<long?> ResolveUniverseAsync(long placeId, CancellationToken cancellationToken) => Task.FromResult<long?>(null);
        }

        private ProfileMatcher Matcher => new(Store, new NoResolver(), log: _log.Add);

        [Fact]
        public async Task EnabledProfile_GivesAPlanWithMergedFlags_AndALogLine()
        {
            Store.Save(new[]
            {
                new GameProfile { Name = "Obby", UniverseId = 1, PlaceIds = { 42 }, ExtraFlags = { new ProfileFlag("DFIntB", "2") }, MacroMode = GameProfileMacroMode.Only, MacroIds = { "a", "b", "c" } }
            });

            var plan = await GameProfileLaunch.PlanAsync(
                "roblox-player:1+placelauncherurl:https%3A%2F%2Fx%2Fy%3FplaceId%3D42%26gameId%3D1",
                new Dictionary<string, string> { ["DFIntA"] = "1" }, Matcher, 8, _log.Add);

            Assert.NotNull(plan);
            Assert.Equal(42, plan!.PlaceId);
            Assert.Equal(new[] { "DFIntA", "DFIntB" }, plan.Merge.Flags.Keys);
            Assert.Equal("Game profile 'Obby' applied (1 flags, macros: only 3)", plan.Describe());
        }

        [Fact]
        public async Task UsualMacros_AreDescribedAsUsual()
        {
            Store.Save(new[] { new GameProfile { Name = "G", PlaceIds = { 1 }, ExtraFlags = { new ProfileFlag("DFIntB", "2"), new ProfileFlag("DFIntC", "3") } } });

            var plan = await GameProfileLaunch.PlanAsync("roblox://experiences/start?placeId=1", new Dictionary<string, string>(), Matcher, 8, _log.Add);

            Assert.Equal("Game profile 'G' applied (2 flags, macros: usual)", plan!.Describe());
        }

        [Theory]
        [InlineData("roblox-player:1+launchmode:play")]
        [InlineData("roblox://experiences/start?placeId=999")]
        [InlineData("")]
        [InlineData(null)]
        public async Task NoPlaceOrNoProfile_GivesNoPlan(string? args)
        {
            Store.Save(new[] { new GameProfile { Name = "G", PlaceIds = { 1 } } });

            Assert.Null(await GameProfileLaunch.PlanAsync(args, new Dictionary<string, string>(), Matcher, 8, _log.Add));
        }

        [Fact]
        public async Task MergeError_IsLogged_AndGivesNoPlan()
        {
            Store.Save(new[] { new GameProfile { Name = "FPS", PlaceIds = { 1 }, CollectionId = ZeroCollectionCatalog.PureFpsId } });

            var plan = await GameProfileLaunch.PlanAsync("roblox://experiences/start?placeId=1", new Dictionary<string, string>(), Matcher, null, _log.Add);

            Assert.Null(plan);
            Assert.Contains(_log, l => l.Contains("Game profile skipped"));
        }
    }

    public sealed class RecentGamesScannerTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "zs-recent-" + Guid.NewGuid().ToString("N"));

        public RecentGamesScannerTests() => Directory.CreateDirectory(_dir);

        public void Dispose()
        {
            try { Directory.Delete(_dir, true); } catch { }
        }

        private static string Join(long place) =>
            $"2026-11-01T10:00:00.000Z,0.1,abc,6 [FLog::Output] ! Joining game '0a1b2c3d-0a1b-0a1b-0a1b-0a1b2c3d4e5f' place {place} at 128.116.1.1";

        private void Log(string name, DateTime written, params string[] lines)
        {
            string path = Path.Combine(_dir, name);
            File.WriteAllLines(path, lines);
            File.SetLastWriteTimeUtc(path, written);
        }

        [Fact]
        public void NewestFirst_Deduplicated_AcrossLogs()
        {
            Log("old.log", new DateTime(2026, 1, 1), Join(1), "noise", Join(2));
            Log("new.log", new DateTime(2026, 2, 1), Join(3), Join(2), Join(4));

            Assert.Equal(new long[] { 4, 2, 3, 1 }, RecentGamesScanner.Scan(_dir));
        }

        [Fact]
        public void LimitsPlaces_AndIgnoresJunkAndOtherFiles()
        {
            Log("a.log", new DateTime(2026, 1, 1), Join(1), Join(2), Join(3), "! Joining game 'bad' place 99 at x", "[FLog::Output] ! Joining game '0a1b2c3d-0a1b-0a1b-0a1b-0a1b2c3d4e5f' place 0 at 1.1.1.1");
            File.WriteAllText(Path.Combine(_dir, "notes.txt"), Join(77));

            Assert.Equal(new long[] { 3, 2 }, RecentGamesScanner.Scan(_dir, maxPlaces: 2));
        }

        [Fact]
        public void MissingFolder_OrOpenLog_GivesWhatItCan()
        {
            Assert.Empty(RecentGamesScanner.Scan(Path.Combine(_dir, "nope")));

            string open = Path.Combine(_dir, "open.log");
            using (var writer = new StreamWriter(new FileStream(open, FileMode.Create, FileAccess.Write, FileShare.ReadWrite)))
            {
                writer.WriteLine(Join(5));
                writer.Flush();

                Assert.Equal(new long[] { 5 }, RecentGamesScanner.Scan(_dir));
            }
        }
    }

    public class ProfileSummaryTests
    {
        [Fact]
        public void NothingSet_SaysNoChangesYet()
        {
            Assert.Equal("No changes yet", ProfileSummary.Describe(new GameProfile()));
        }

        [Fact]
        public void ExtraFlagsOnly_ShowsUsualMacros()
        {
            var p = new GameProfile { ExtraFlags = { new("DFIntA", "1"), new("DFIntB", "2"), new("DFIntC", "3"), new("DFIntD", "4"), new("", "ignored") } };

            Assert.Equal("4 extra flags · usual macros", ProfileSummary.Describe(p));
            Assert.Equal("1 extra flag · usual macros", ProfileSummary.Describe(new GameProfile { ExtraFlags = { new("DFIntA", "1") } }));
        }

        [Fact]
        public void CollectionAndOnlyMacros()
        {
            var p = new GameProfile { CollectionId = ZeroCollectionCatalog.LowPingId, MacroMode = GameProfileMacroMode.Only, MacroIds = { "a", "b" } };

            Assert.Equal("Collection \"Low Ping\" · 2 macros", ProfileSummary.Describe(p));
        }

        [Fact]
        public void OnlyMacros_Alone_AndEmpty()
        {
            Assert.Equal("1 macro", ProfileSummary.Describe(new GameProfile { MacroMode = GameProfileMacroMode.Only, MacroIds = { "a" } }));
            Assert.Equal("no macros", ProfileSummary.Describe(new GameProfile { MacroMode = GameProfileMacroMode.Only }));
        }

        [Fact]
        public void UnknownCollection_IsNotShown()
        {
            Assert.Equal("No changes yet", ProfileSummary.Describe(new GameProfile { CollectionId = "gone" }));
        }
    }
}
