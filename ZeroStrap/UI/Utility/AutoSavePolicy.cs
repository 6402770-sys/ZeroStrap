namespace ZeroStrap.UI.Utility
{
    public enum AutoSaveVerdict
    {
        /// <summary>Nothing differs from what was last saved.</summary>
        Clean,

        /// <summary>Something is unsaved but changed since the previous check: wait until it settles.</summary>
        Waiting,

        /// <summary>Unsaved and unchanged since the previous check: write it now.</summary>
        Save,

        /// <summary>A save was already attempted for exactly this state and it is still unsaved: do not retry until it changes.</summary>
        Hold
    }

    /// <summary>
    /// The pure "is it dirty / has it settled" decision behind <see cref="AutoSaver"/>. Fed one reading per tick; it keeps
    /// the previous reading so a change that keeps happening (a slider drag, typing) is not written on every tick.
    /// </summary>
    public sealed class AutoSavePolicy
    {
        private string _savedSettings;
        private string? _previousKey;
        private string? _attemptedKey;

        /// <param name="savedSettings">Serialized settings as they are on disk now.</param>
        public AutoSavePolicy(string savedSettings) => _savedSettings = savedSettings;

        private static string KeyOf(string settings, string flags, int pendingTasks)
            => string.Concat(settings, "\u0001", flags, "\u0001", pendingTasks.ToString());

        private bool IsDirty(string settings, bool flagsChanged, int pendingTasks)
            => flagsChanged || pendingTasks > 0 || !string.Equals(settings, _savedSettings, StringComparison.Ordinal);

        /// <summary>Unsaved work exists (used to decide whether a flush has anything to do).</summary>
        public bool HasUnsaved(string settings, bool flagsChanged, int pendingTasks) => IsDirty(settings, flagsChanged, pendingTasks);

        /// <summary>One periodic reading.</summary>
        public AutoSaveVerdict Tick(string settings, string flags, bool flagsChanged, int pendingTasks)
        {
            string key = KeyOf(settings, flags, pendingTasks);
            bool stable = key == _previousKey;
            _previousKey = key;

            if (!IsDirty(settings, flagsChanged, pendingTasks))
            {
                _attemptedKey = null;
                return AutoSaveVerdict.Clean;
            }

            if (key == _attemptedKey)
                return AutoSaveVerdict.Hold;

            return stable ? AutoSaveVerdict.Save : AutoSaveVerdict.Waiting;
        }

        /// <summary>A flush (closing, Ctrl + S): saves at once when anything is unsaved, whatever the debounce says.</summary>
        public AutoSaveVerdict Flush(string settings, bool flagsChanged, int pendingTasks)
            => IsDirty(settings, flagsChanged, pendingTasks) ? AutoSaveVerdict.Save : AutoSaveVerdict.Clean;

        /// <summary>Call after every write attempt with the reading that was written.</summary>
        public void Attempted(string settings, string flags, int pendingTasks)
        {
            _attemptedKey = KeyOf(settings, flags, pendingTasks);
            _previousKey = null;
        }

        /// <summary>Call when the write succeeded: <paramref name="settings"/> is now what is on disk.</summary>
        public void Saved(string settings)
        {
            _savedSettings = settings;
            _attemptedKey = null;
            _previousKey = null;
        }
    }

    /// <summary>
    /// Fast Flag snapshots for Undo. Values are stored as strings (the flag file stores every value as a string).
    /// </summary>
    public static class FlagUndoSnapshot
    {
        public static Dictionary<string, string> Capture(IEnumerable<KeyValuePair<string, object>> flags)
        {
            var snapshot = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (var pair in flags)
                snapshot[pair.Key] = pair.Value?.ToString() ?? "";

            return snapshot;
        }

        /// <summary>A stable text form used to notice that the flags changed again while a save was pending.</summary>
        public static string Fingerprint(IEnumerable<KeyValuePair<string, object>> flags)
            => string.Join("\n", flags.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value));

        /// <summary>Makes <paramref name="target"/> hold exactly the snapshot (keys the snapshot lacks are removed).</summary>
        public static void Restore(IDictionary<string, object> target, IReadOnlyDictionary<string, string> snapshot)
        {
            target.Clear();

            foreach (var pair in snapshot)
                target[pair.Key] = pair.Value;
        }

        /// <summary>Whether the live flags differ from the snapshot (an Undo would change something).</summary>
        public static bool Differs(IEnumerable<KeyValuePair<string, object>> flags, IReadOnlyDictionary<string, string> snapshot)
        {
            var current = Capture(flags);

            if (current.Count != snapshot.Count)
                return true;

            foreach (var pair in snapshot)
            {
                if (!current.TryGetValue(pair.Key, out var value) || value != pair.Value)
                    return true;
            }

            return false;
        }
    }
}
