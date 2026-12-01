using System.Collections.Generic;

using Xunit;

using ZeroStrap.UI.Utility;

namespace ZeroStrap.Tests
{
    public sealed class LaunchFailureDiagnosisTests
    {
        private const string Closed = "Roblox closed right after starting";

        [Fact]
        public void ExitedAfterMemoryWrite_BlamesMemoryFlags_AndOffersLaunchWithout()
        {
            var d = LaunchFailureDiagnosis.Build(true, MemoryInjectionState.Wrote, 5);
            Assert.Equal(Closed, d.Title);
            Assert.Equal("Likely cause: memory flags written into Roblox.", d.Cause);
            Assert.Equal(LaunchFailureAction.LaunchWithoutMemoryFlags, d.Primary);
            Assert.True(d.Actions.HasFlag(LaunchFailureAction.LaunchWithoutMemoryFlags));
            Assert.True(d.Actions.HasFlag(LaunchFailureAction.RestoreFlags));
            Assert.True(d.Actions.HasFlag(LaunchFailureAction.OpenLog));
        }

        [Fact]
        public void ExitedWithChangedFlags_BlamesFlags()
        {
            var d = LaunchFailureDiagnosis.Build(true, MemoryInjectionState.NotUsed, 3);
            Assert.Equal(Closed, d.Title);
            Assert.Equal("Likely cause: Fast Flags changed since your last working launch (3).", d.Cause);
            Assert.Equal(LaunchFailureAction.Close, d.Primary);
            Assert.True(d.Actions.HasFlag(LaunchFailureAction.RestoreFlags));
            Assert.False(d.Actions.HasFlag(LaunchFailureAction.LaunchWithoutMemoryFlags));
        }

        [Fact]
        public void ExitedWithRefusedMemoryAndChangedFlags_BlamesFlags()
        {
            var d = LaunchFailureDiagnosis.Build(true, MemoryInjectionState.Refused, 1);
            Assert.Contains("Fast Flags changed", d.Cause);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public void ExitedOtherwise_IsUnknown(int changed)
        {
            var d = LaunchFailureDiagnosis.Build(true, MemoryInjectionState.NotUsed, changed);
            Assert.Equal(Closed, d.Title);
            Assert.Equal("ZeroStrap couldn't find the cause. It may not be a ZeroStrap issue.", d.Cause);
            Assert.Equal(LaunchFailureAction.Close, d.Primary);
            Assert.False(d.Actions.HasFlag(LaunchFailureAction.RestoreFlags));
            Assert.True(d.Actions.HasFlag(LaunchFailureAction.OpenLog));
        }

        [Fact]
        public void StillRunning_IsSlowStart()
        {
            var d = LaunchFailureDiagnosis.Build(false, MemoryInjectionState.NotUsed, 0);
            Assert.Equal("Roblox is taking a long time to start", d.Title);
            Assert.Equal("Roblox is still running but hasn't opened its log yet.", d.Cause);
        }

        [Fact]
        public void StillRunning_NeverOffersRelaunch()
        {
            var d = LaunchFailureDiagnosis.Build(false, MemoryInjectionState.Wrote, 0);
            Assert.False(d.Actions.HasFlag(LaunchFailureAction.LaunchWithoutMemoryFlags));
            Assert.Equal(LaunchFailureAction.Close, d.Primary);
        }

        [Fact]
        public void Details_ExitedWroteChanged()
        {
            var d = LaunchFailureDiagnosis.Build(true, MemoryInjectionState.Wrote, 2);
            Assert.Equal("Checked: Roblox closed within 15 s · memory flags written · 2 flags changed since last good launch", d.Details);
        }

        [Fact]
        public void Details_RunningRefusedNoSnapshot()
        {
            var d = LaunchFailureDiagnosis.Build(false, MemoryInjectionState.Refused, -1);
            Assert.Equal("Checked: Roblox still running · memory flags skipped (offsets for another version) · no last good launch saved", d.Details);
        }

        [Fact]
        public void Details_NotUsed()
        {
            var d = LaunchFailureDiagnosis.Build(true, MemoryInjectionState.NotUsed, 0);
            Assert.Contains("memory flags not used", d.Details);
            Assert.Contains("0 flags changed since last good launch", d.Details);
        }

        [Fact]
        public void CountChangedFlags_CountsChangedAddedAndRemoved()
        {
            var snap = new Dictionary<string, string> { ["A"] = "1", ["B"] = "2", ["C"] = "3" };
            var cur = new Dictionary<string, string> { ["A"] = "1", ["B"] = "9", ["D"] = "4" };
            Assert.Equal(3, LaunchFailureDiagnosis.CountChangedFlags(snap, cur)); // B changed, D added, C removed
            Assert.Equal(0, LaunchFailureDiagnosis.CountChangedFlags(snap, snap));
        }
    }
}
