using System.Collections.Generic;

using Xunit;

using ZeroStrap.UI.Utility;

namespace ZeroStrap.Tests
{
    public class AutoSavePolicyTests
    {
        [Fact]
        public void Clean_WhenNothingDiffers()
        {
            var policy = new AutoSavePolicy("{}");

            Assert.Equal(AutoSaveVerdict.Clean, policy.Tick("{}", "", false, 0));
            Assert.Equal(AutoSaveVerdict.Clean, policy.Tick("{}", "", false, 0));
        }

        [Fact]
        public void SettingsChange_WaitsOneTick_ThenSaves()
        {
            var policy = new AutoSavePolicy("{}");

            Assert.Equal(AutoSaveVerdict.Waiting, policy.Tick("{\"a\":1}", "", false, 0));
            Assert.Equal(AutoSaveVerdict.Save, policy.Tick("{\"a\":1}", "", false, 0));
        }

        [Fact]
        public void ContinuousChange_NeverSaves_UntilItSettles()
        {
            var policy = new AutoSavePolicy("0");

            for (int i = 1; i <= 6; i++)
                Assert.Equal(AutoSaveVerdict.Waiting, policy.Tick(i.ToString(), "", false, 0));

            Assert.Equal(AutoSaveVerdict.Save, policy.Tick("6", "", false, 0));
        }

        [Fact]
        public void FlagChange_IsDirty_AndDebouncedOnTheFlagContent()
        {
            var policy = new AutoSavePolicy("{}");

            Assert.Equal(AutoSaveVerdict.Waiting, policy.Tick("{}", "A=1", true, 0));
            Assert.Equal(AutoSaveVerdict.Waiting, policy.Tick("{}", "A=1\nB=2", true, 0));
            Assert.Equal(AutoSaveVerdict.Save, policy.Tick("{}", "A=1\nB=2", true, 0));
        }

        [Fact]
        public void PendingTasks_AreDirty()
        {
            var policy = new AutoSavePolicy("{}");

            Assert.Equal(AutoSaveVerdict.Waiting, policy.Tick("{}", "", false, 1));
            Assert.Equal(AutoSaveVerdict.Save, policy.Tick("{}", "", false, 1));
        }

        [Fact]
        public void AfterSaved_IsCleanAgain_AndTheNewSnapshotIsTheBaseline()
        {
            var policy = new AutoSavePolicy("{}");
            policy.Tick("x", "", false, 0);
            Assert.Equal(AutoSaveVerdict.Save, policy.Tick("x", "", false, 0));

            policy.Saved("x");

            Assert.Equal(AutoSaveVerdict.Clean, policy.Tick("x", "", false, 0));
            Assert.Equal(AutoSaveVerdict.Waiting, policy.Tick("y", "", false, 0));
        }

        [Fact]
        public void ChangeRevertedToSavedValue_IsClean()
        {
            var policy = new AutoSavePolicy("saved");

            Assert.Equal(AutoSaveVerdict.Waiting, policy.Tick("other", "", false, 0));
            Assert.Equal(AutoSaveVerdict.Clean, policy.Tick("saved", "", false, 0));
        }

        [Fact]
        public void FailedSave_HoldsUntilTheStateChanges()
        {
            var policy = new AutoSavePolicy("{}");
            policy.Tick("{}", "A=1", true, 0);
            Assert.Equal(AutoSaveVerdict.Save, policy.Tick("{}", "A=1", true, 0));

            policy.Attempted("{}", "A=1", 0);

            Assert.Equal(AutoSaveVerdict.Hold, policy.Tick("{}", "A=1", true, 0));
            Assert.Equal(AutoSaveVerdict.Hold, policy.Tick("{}", "A=1", true, 0));

            // edited again: the debounce starts over and a new attempt is allowed
            Assert.Equal(AutoSaveVerdict.Waiting, policy.Tick("{}", "A=2", true, 0));
            Assert.Equal(AutoSaveVerdict.Save, policy.Tick("{}", "A=2", true, 0));
        }

        [Fact]
        public void Flush_SavesImmediately_WhenDirty_AndIsCleanOtherwise()
        {
            var policy = new AutoSavePolicy("{}");

            Assert.Equal(AutoSaveVerdict.Clean, policy.Flush("{}", false, 0));
            Assert.Equal(AutoSaveVerdict.Save, policy.Flush("{\"a\":1}", false, 0));
            Assert.Equal(AutoSaveVerdict.Save, policy.Flush("{}", true, 0));
            Assert.Equal(AutoSaveVerdict.Save, policy.Flush("{}", false, 2));
            Assert.True(policy.HasUnsaved("{\"a\":1}", false, 0));
            Assert.False(policy.HasUnsaved("{}", false, 0));
        }
    }

    public class FlagUndoSnapshotTests
    {
        private static Dictionary<string, object> Flags(params (string, object)[] items)
        {
            var d = new Dictionary<string, object>();

            foreach (var (k, v) in items)
                d[k] = v;

            return d;
        }

        [Fact]
        public void Capture_StoresValuesAsStrings_AndIsIndependentOfTheSource()
        {
            var live = Flags(("FIntA", 5), ("FFlagB", "True"));

            var snapshot = FlagUndoSnapshot.Capture(live);
            live["FIntA"] = "9";
            live.Remove("FFlagB");

            Assert.Equal(2, snapshot.Count);
            Assert.Equal("5", snapshot["FIntA"]);
            Assert.Equal("True", snapshot["FFlagB"]);
        }

        [Fact]
        public void Restore_RemovesAddedFlags_RevertsEdits_AndReaddsDeleted()
        {
            var live = Flags(("Keep", "1"), ("Edit", "old"), ("Gone", "x"));
            var before = FlagUndoSnapshot.Capture(live);

            live["Edit"] = "new";
            live.Remove("Gone");
            live["Added"] = "1";

            FlagUndoSnapshot.Restore(live, before);

            Assert.Equal(3, live.Count);
            Assert.Equal("1", live["Keep"]);
            Assert.Equal("old", live["Edit"]);
            Assert.Equal("x", live["Gone"]);
            Assert.False(live.ContainsKey("Added"));
        }

        [Fact]
        public void Differs_DetectsAddEditRemove_AndEquality()
        {
            var live = Flags(("A", "1"), ("B", "2"));
            var before = FlagUndoSnapshot.Capture(live);

            Assert.False(FlagUndoSnapshot.Differs(live, before));

            live["C"] = "3";
            Assert.True(FlagUndoSnapshot.Differs(live, before));

            live.Remove("C");
            live["A"] = "9";
            Assert.True(FlagUndoSnapshot.Differs(live, before));

            live["A"] = "1";
            live.Remove("B");
            Assert.True(FlagUndoSnapshot.Differs(live, before));
        }

        [Fact]
        public void Fingerprint_IgnoresOrder_ButNotValues()
        {
            Assert.Equal(
                FlagUndoSnapshot.Fingerprint(Flags(("A", "1"), ("B", "2"))),
                FlagUndoSnapshot.Fingerprint(Flags(("B", "2"), ("A", "1"))));

            Assert.NotEqual(
                FlagUndoSnapshot.Fingerprint(Flags(("A", "1"))),
                FlagUndoSnapshot.Fingerprint(Flags(("A", "2"))));
        }
    }
}

namespace ZeroStrap.Tests
{
    /// <summary>
    /// Drives the real AutoSaver (Flush path, no dispatcher pump) against a temporary data folder.
    /// Paths is process-wide static: this is the only test class that initialises it, and it never points at real user data.
    /// </summary>
    public class AutoSaverIntegrationTests : System.IDisposable
    {
        private readonly string _dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "zs-autosave-" + System.Guid.NewGuid().ToString("N"));

        public AutoSaverIntegrationTests()
        {
            System.IO.Directory.CreateDirectory(_dir);
            Paths.Initialize(_dir);
            App.FastFlags.Prop.Clear();
            App.PendingSettingTasks.Clear();
        }

        public void Dispose()
        {
            try { System.IO.Directory.Delete(_dir, true); } catch { }
        }

        [Fact]
        public void Flush_WritesSettings_AndFlags_ThenUndoRestoresThem()
        {
            var saver = new AutoSaver();
            saver.Start();

            IReadOnlyDictionary<string, string>? before = null;
            saver.FlagsSaved += snapshot => before = snapshot;

            bool oldValue = App.Settings.Prop.ReduceMotion;
            App.Settings.Prop.ReduceMotion = !oldValue;
            App.FastFlags.Prop["FIntAutoSaveTest"] = "5";

            Assert.True(App.FastFlags.Changed);

            saver.Flush();

            Assert.False(App.FastFlags.Changed);
            Assert.Equal(AutoSaveState.Saved, saver.State);
            Assert.NotNull(before);
            Assert.Empty(before!);
            Assert.Contains("FIntAutoSaveTest", System.IO.File.ReadAllText(App.FastFlags.FileLocation));
            Assert.Contains("\"ReduceMotion\": " + (!oldValue).ToString().ToLowerInvariant(), System.IO.File.ReadAllText(App.Settings.FileLocation));

            saver.UndoFlags(before!);

            Assert.False(App.FastFlags.Prop.ContainsKey("FIntAutoSaveTest"));
            Assert.False(App.FastFlags.Changed);
            Assert.DoesNotContain("FIntAutoSaveTest", System.IO.File.ReadAllText(App.FastFlags.FileLocation));

            // a second flush with nothing changed writes nothing and raises nothing
            before = null;
            saver.Flush();
            Assert.Null(before);

            App.Settings.Prop.ReduceMotion = oldValue;
            saver.Stop();
        }
    }
}
