namespace ZeroStrap.UI.Utility
{
    internal enum MemoryInjectionState { NotUsed, Refused, Wrote }

    [Flags]
    internal enum LaunchFailureAction
    {
        None = 0,
        OpenLog = 1,
        RestoreFlags = 2,
        LaunchWithoutMemoryFlags = 4,
        Close = 8
    }

    /// <summary>Pure decision logic behind the launch failure dialog. Text comes from Strings; see LaunchFailureDiagnosis.Build.</summary>
    internal sealed record LaunchFailureDiagnosis(
        string Title,
        string Cause,
        string Details,
        LaunchFailureAction Actions,
        LaunchFailureAction Primary)
    {
        public static LaunchFailureDiagnosis Build(bool robloxExited, MemoryInjectionState memory, int flagsChangedSinceLastGood)
        {
            bool wrote = memory == MemoryInjectionState.Wrote;
            bool changed = flagsChangedSinceLastGood > 0;

            string title, cause;
            if (!robloxExited)
            {
                title = Strings.Dialog_LaunchFailure_Title_Slow;
                cause = Strings.Dialog_LaunchFailure_Cause_Slow;
            }
            else if (wrote)
            {
                title = Strings.Dialog_LaunchFailure_Title_Closed;
                cause = Strings.Dialog_LaunchFailure_Cause_Memory;
            }
            else if (changed)
            {
                title = Strings.Dialog_LaunchFailure_Title_Closed;
                cause = string.Format(Strings.Dialog_LaunchFailure_Cause_FlagsChanged, flagsChangedSinceLastGood);
            }
            else
            {
                title = Strings.Dialog_LaunchFailure_Title_Closed;
                cause = Strings.Dialog_LaunchFailure_Cause_Unknown;
            }

            string roblox = robloxExited ? Strings.Dialog_LaunchFailure_Checked_Closed : Strings.Dialog_LaunchFailure_Checked_Running;
            string mem = memory switch
            {
                MemoryInjectionState.Wrote => Strings.Dialog_LaunchFailure_Checked_MemWritten,
                MemoryInjectionState.Refused => Strings.Dialog_LaunchFailure_Checked_MemSkipped,
                _ => Strings.Dialog_LaunchFailure_Checked_MemNotUsed
            };
            string flags = flagsChangedSinceLastGood < 0
                ? Strings.Dialog_LaunchFailure_Checked_NoSnapshot
                : string.Format(Strings.Dialog_LaunchFailure_Checked_Changed, flagsChangedSinceLastGood);
            string details = string.Format(Strings.Dialog_LaunchFailure_Details, roblox, mem, flags);

            var actions = LaunchFailureAction.OpenLog;
            if (changed) actions |= LaunchFailureAction.RestoreFlags;
            LaunchFailureAction primary;
            // Relaunching while the first Roblox is still running would start a second one.
            if (wrote && robloxExited)
            {
                actions |= LaunchFailureAction.LaunchWithoutMemoryFlags;
                primary = LaunchFailureAction.LaunchWithoutMemoryFlags;
            }
            else
            {
                primary = LaunchFailureAction.Close;
            }
            actions |= LaunchFailureAction.Close;

            return new LaunchFailureDiagnosis(title, cause, details, actions, primary);
        }

        /// <summary>Number of keys whose value differs, was added, or was removed compared to the snapshot (key + value, string-compared).</summary>
        public static int CountChangedFlags(IReadOnlyDictionary<string, string> snapshot, IReadOnlyDictionary<string, string> current)
        {
            int n = 0;
            foreach (var (k, v) in current)
                if (!snapshot.TryGetValue(k, out var old) || old != v)
                    n++;
            foreach (var k in snapshot.Keys)
                if (!current.ContainsKey(k))
                    n++;
            return n;
        }
    }
}
