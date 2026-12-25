using System.Text.Json;

using Xunit;

using ZeroStrap.Models.Persistable;

namespace ZeroStrap.Tests
{
    /// <summary>Settings files written by older versions keep loading after a setting is removed.</summary>
    public class SettingsCompatibilityTests
    {
        [Fact]
        public void RemovedAnalyticsSettings_AreIgnoredAndDropped()
        {
            const string json = @"{ ""CheckForUpdates"": false, ""EnableAnalytics"": true, ""WebEnvironment"": ""Staging"", ""Locale"": ""es-ES"" }";

            var settings = JsonSerializer.Deserialize<Settings>(json)!;

            Assert.False(settings.CheckForUpdates);
            Assert.Equal("es-ES", settings.Locale);

            string saved = JsonSerializer.Serialize(settings);
            Assert.DoesNotContain("EnableAnalytics", saved);
            Assert.DoesNotContain("WebEnvironment", saved);
        }
    }
}
