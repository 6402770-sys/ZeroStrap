using System;
using System.Threading;

using Xunit;

using ZeroStrap.Macros;
using ZeroStrap.UI.Utility;

namespace ZeroStrap.Tests
{
    /// <summary>The host and the watcher menu talk through named kernel objects; they behave the same in-process as across processes.</summary>
    public sealed class MacroHostIpcTests
    {
        private readonly string _prefix = "ZeroStrap-MacroHostTest-" + Guid.NewGuid().ToString("N");

        [Theory]
        [InlineData(0, 0)]
        [InlineData(3, 0)]
        [InlineData(2, 1)]
        [InlineData(int.MaxValue, int.MaxValue)]
        public void StatusSurvivesEncoding(int armed, int playing)
        {
            var status = new MacroHostStatus(armed, playing);
            Assert.Equal(status, MacroHostStatus.Decode(status.Encode()));
        }

        [Fact]
        public void NegativeCountsAreClampedToZero()
        {
            Assert.Equal(new MacroHostStatus(0, 0), MacroHostStatus.Decode(new MacroHostStatus(-1, -5).Encode()));
        }

        [Fact]
        public void HeaderOmitsThePlayingPartWhenNothingPlays()
        {
            const string armed = "Macros · {0} armed";
            const string playing = "Macros · {0} armed · {1} playing";

            Assert.Equal("Macros · 2 armed", new MacroHostStatus(2, 0).Header(armed, playing));
            Assert.Equal("Macros · 2 armed · 1 playing", new MacroHostStatus(2, 1).Header(armed, playing));
        }

        [Fact]
        public void NoHostMeansNotAliveAndNothingToSay()
        {
            var client = new MacroHostClient(_prefix);

            Assert.False(client.IsAlive());
            Assert.Null(client.ReadStatus());
            Assert.False(client.StopPlaying());
            Assert.False(client.TurnOff());
        }

        [Fact]
        public void ClientSeesThePublishedStatusWhileTheHostLives()
        {
            var client = new MacroHostClient(_prefix);

            using (var server = new MacroHostIpcServer(_prefix))
            {
                Assert.True(client.IsAlive());
                Assert.Equal(new MacroHostStatus(0, 0), client.ReadStatus());

                server.Publish(new MacroHostStatus(4, 2));
                Assert.Equal(new MacroHostStatus(4, 2), client.ReadStatus());

                server.Publish(new MacroHostStatus(4, 0));
                Assert.Equal(new MacroHostStatus(4, 0), client.ReadStatus());
            }

            Assert.False(client.IsAlive());
            Assert.Null(client.ReadStatus());
        }

        [Fact]
        public void CommandsReachTheHostOnceEach()
        {
            var client = new MacroHostClient(_prefix);
            using var server = new MacroHostIpcServer(_prefix);

            Assert.False(server.StopPlaying.WaitOne(0));
            Assert.False(server.TurnOff.WaitOne(0));

            Assert.True(client.StopPlaying());
            Assert.True(server.StopPlaying.WaitOne(1000));
            Assert.False(server.StopPlaying.WaitOne(0)); // auto-reset
            Assert.False(server.TurnOff.WaitOne(0));

            Assert.True(client.TurnOff());
            Assert.True(server.TurnOff.WaitOne(1000));
        }

        [Fact]
        public void ACommandLeftOverFromBeforeTheHostStartedIsDropped()
        {
            using (var first = new MacroHostIpcServer(_prefix))
            {
                // Keep the named events alive past the first server, as a second process holding them would.
                using var keepStop = new EventWaitHandle(false, EventResetMode.AutoReset, MacroHostIpc.StopPlayingName(_prefix));
                keepStop.Set();

                using var second = new MacroHostIpcServer(_prefix);
                Assert.False(second.StopPlaying.WaitOne(0));
            }
        }

        [Fact]
        public void PublishAfterDisposeDoesNothing()
        {
            var server = new MacroHostIpcServer(_prefix);
            server.Dispose();
            server.Dispose();

            server.Publish(new MacroHostStatus(1, 1)); // must not throw
        }

        [Fact]
        public void WatcherTrayPresenceFollowsTheHandle()
        {
            string name = "ZeroStrap-WatcherTrayTest-" + Guid.NewGuid().ToString("N");

            Assert.False(MacroHostIpc.IsWatcherTrayPresent(name));

            using (var presence = MacroHostIpc.CreateWatcherTrayPresence(name))
            {
                Assert.NotNull(presence);
                Assert.True(MacroHostIpc.IsWatcherTrayPresent(name));
            }

            Assert.False(MacroHostIpc.IsWatcherTrayPresent(name));
        }
    }
}
