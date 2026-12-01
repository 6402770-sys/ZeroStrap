using System.Collections.Generic;
using System.Linq;

using Xunit;

using ZeroStrap.FastFlagCollections;
using ZeroStrap.GameProfiles;
using ZeroStrap.Utility;

namespace ZeroStrap.Tests
{
    public class FlagJsonFileTests
    {
        [Fact]
        public void Serialize_MatchesExactText()
        {
            string text = FlagJsonFile.Serialize(new[]
            {
                new KeyValuePair<string, string>("DFIntConnectionMTUSize", "1412"),
                new KeyValuePair<string, string>("DFFlagRakNetEnablePoll", "True")
            });

            Assert.Equal("{\n  \"DFIntConnectionMTUSize\": \"1412\",\n  \"DFFlagRakNetEnablePoll\": \"True\"\n}\n", text);
        }

        [Fact]
        public void Serialize_Empty_AndNoUnicodeEscaping()
        {
            Assert.Equal("{}\n", FlagJsonFile.Serialize(new List<KeyValuePair<string, string>>()));
            Assert.Contains("é+<", FlagJsonFile.Serialize(new[] { new KeyValuePair<string, string>("FStringA", "é+<") }));
        }

        [Fact]
        public void Parse_KeepsOrder_AndConvertsTypes()
        {
            var result = FlagJsonFile.Parse("{ \"B\": \"x\", \"A\": true, \"C\": false, \"D\": 12, \"E\": 1.50 }");

            Assert.Empty(result.Errors);
            Assert.Equal(new[] { "B=x", "A=True", "C=False", "D=12", "E=1.50" }, result.Flags.Select(f => f.Key + "=" + f.Value));
        }

        [Fact]
        public void Parse_ReportsNullObjectsAndArrays()
        {
            var result = FlagJsonFile.Parse("{ \"A\": null, \"B\": {}, \"C\": [], \"D\": \"ok\" }");

            Assert.Equal(3, result.Errors.Count);
            Assert.Single(result.Flags);
            Assert.Equal("D", result.Flags[0].Key);
        }

        [Theory]
        [InlineData("[1,2]")]
        [InlineData("\"text\"")]
        [InlineData("not json")]
        public void Parse_NonObjectRoot_IsAnError(string json)
        {
            var result = FlagJsonFile.Parse(json);

            Assert.Empty(result.Flags);
            Assert.Single(result.Errors);
        }

        [Fact]
        public void RoundTrip()
        {
            var flags = new[] { new KeyValuePair<string, string>("FFlagB", "True"), new KeyValuePair<string, string>("DFIntA", "5") };

            Assert.Equal(flags, FlagJsonFile.Parse(FlagJsonFile.Serialize(flags)).Flags);
        }
    }

    public class UserCollectionProfileTests
    {
        private static ImportedCollection User(string id, string name, string payload) => new() { Id = id, Name = name, PayloadText = payload };

        private static readonly ImportedCollection Mine = User("abc123", "My set", "{ \"DFIntA\": \"9\", \"FFlagNew\": true }");

        [Fact]
        public void Merger_ResolvesUserCollection()
        {
            var profile = new GameProfile { CollectionId = ProfileCollectionIds.ForUser("abc123"), ExtraFlags = { new ProfileFlag("FFlagNew", "False") } };
            var result = ProfileFlagMerger.Merge(new Dictionary<string, string> { ["DFIntA"] = "1" }, profile, 8, new[] { Mine });

            Assert.False(result.UnknownCollection);
            Assert.Equal("9", result.Flags["DFIntA"]);
            Assert.Equal("False", result.Flags["FFlagNew"]);
        }

        [Fact]
        public void Merger_ReadsOldUnprefixedUserId()
        {
            var result = ProfileFlagMerger.Merge(new Dictionary<string, string>(), new GameProfile { CollectionId = "abc123" }, 8, new[] { Mine });

            Assert.False(result.UnknownCollection);
            Assert.Equal("True", result.Flags["FFlagNew"]);
        }

        [Fact]
        public void Merger_MissingUserCollection_IsSkipped()
        {
            var profile = new GameProfile { CollectionId = "user:gone", ExtraFlags = { new ProfileFlag("DFIntB", "2") } };
            var result = ProfileFlagMerger.Merge(new Dictionary<string, string> { ["DFIntA"] = "1" }, profile, 8, new[] { Mine });

            Assert.True(result.UnknownCollection);
            Assert.Equal("1", result.Flags["DFIntA"]);
            Assert.Equal("2", result.Flags["DFIntB"]);
        }

        [Fact]
        public void Merger_UnreadableUserCollection_IsSkipped()
        {
            var broken = User("bad", "Broken", "not json");
            var result = ProfileFlagMerger.Merge(new Dictionary<string, string>(), new GameProfile { CollectionId = "user:bad" }, 8, new[] { broken });

            Assert.True(result.UnknownCollection);
        }

        [Fact]
        public void Merger_UserIdNamedLikeOfficial_DoesNotShadowOfficial()
        {
            var clash = User(ZeroCollectionCatalog.LowPingId, "Clash", "{ \"FFlagClash\": \"1\" }");
            var result = ProfileFlagMerger.Merge(new Dictionary<string, string>(), new GameProfile { CollectionId = ZeroCollectionCatalog.LowPingId }, 8, new[] { clash });

            Assert.DoesNotContain("FFlagClash", result.Flags.Keys);
        }

        [Fact]
        public void Summary_ShowsUserCollectionName()
        {
            var profile = new GameProfile { CollectionId = "user:abc123" };

            Assert.Equal("Collection \"My set\" · usual macros", ProfileSummary.Describe(profile, null, new[] { Mine }));
            Assert.Equal("No changes yet", ProfileSummary.Describe(new GameProfile { CollectionId = "user:gone" }, null, new[] { Mine }));
        }
    }
}
