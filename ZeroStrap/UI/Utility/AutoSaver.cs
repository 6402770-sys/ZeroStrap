using System.Text.Json;
using System.Windows.Threading;

using ZeroStrap.FastFlags;

namespace ZeroStrap.UI.Utility
{
    public enum AutoSaveState
    {
        Saved,
        Saving,
        Failed
    }

    /// <summary>
    /// Saves Settings, Fast Flags and the pending setting tasks on its own once they stop changing, so there is no Save button.
    /// The dirty/debounce decision lives in <see cref="AutoSavePolicy"/>; this class only reads the app state and writes.
    /// It also remembers the Fast Flags as they were before the latest edits, so a flag save can be undone.
    /// </summary>
    public sealed class AutoSaver
    {
        private const string LOG_IDENT = "AutoSaver";
        private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(700);
        private static readonly TimeSpan LogInterval = TimeSpan.FromMinutes(1);

        private static DateTime _lastLogged = DateTime.MinValue;

        private readonly DispatcherTimer _timer;
        private AutoSavePolicy _policy = null!;
        private Dictionary<string, string> _flagBaseline = new();
        private string _lastSettings = "";
        private bool _busy;
        private bool _started;
        private AutoSaveState _state = AutoSaveState.Saved;

        public AutoSaveState State => _state;

        /// <summary>Raised on the UI thread when the status shown in the header changes.</summary>
        public event Action<AutoSaveState>? StateChanged;

        /// <summary>Raised after Fast Flag changes were written; carries the flags as they were before those edits.</summary>
        public event Action<IReadOnlyDictionary<string, string>>? FlagsSaved;

        public AutoSaver()
        {
            _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TickInterval };
            _timer.Tick += (_, _) => OnTick();
        }

        public void Start()
        {
            if (_started)
                return;

            _started = true;
            _lastSettings = SerializeSettings();
            _policy = new AutoSavePolicy(_lastSettings);
            _flagBaseline = FlagUndoSnapshot.Capture(App.FastFlags.Prop);
            _timer.Start();
        }

        public void Stop()
        {
            _timer.Stop();
            _started = false;
        }

        /// <summary>Writes anything unsaved right now (Ctrl + S, closing the window).</summary>
        public void Flush()
        {
            if (!_started || _busy)
                return;

            string settings = SerializeSettings();

            if (_policy.Flush(settings, App.FastFlags.Changed, App.PendingSettingTasks.Count) == AutoSaveVerdict.Save)
                SaveNow(settings);
            else
                SetState(AutoSaveState.Saved);
        }

        /// <summary>Puts the Fast Flags back to <paramref name="snapshot"/> and saves them.</summary>
        public void UndoFlags(IReadOnlyDictionary<string, string> snapshot)
        {
            const string UNDO_IDENT = LOG_IDENT + "::UndoFlags";

            try
            {
                FlagUndoSnapshot.Restore(App.FastFlags.Prop, snapshot);
                App.FastFlags.Save();
                _flagBaseline = new Dictionary<string, string>(snapshot);

                FastFlagWorkspace.Instance.NotifyFlagsChanged();
                App.Logger.WriteLine(UNDO_IDENT, $"Fast Flags restored ({snapshot.Count} flag(s))");
            }
            catch (Exception ex)
            {
                App.Logger.WriteException(UNDO_IDENT, ex);
            }
        }

        private void OnTick()
        {
            if (_busy)
                return;

            try
            {
                string settings = SerializeSettings();
                bool flagsChanged = App.FastFlags.Changed;

                // the last tick that saw clean flags is the "before" state of whatever edits come next
                if (!flagsChanged)
                    _flagBaseline = FlagUndoSnapshot.Capture(App.FastFlags.Prop);

                string flags = flagsChanged ? FlagUndoSnapshot.Fingerprint(App.FastFlags.Prop) : "";

                switch (_policy.Tick(settings, flags, flagsChanged, App.PendingSettingTasks.Count))
                {
                    case AutoSaveVerdict.Clean:
                        SetState(AutoSaveState.Saved);
                        break;

                    case AutoSaveVerdict.Waiting:
                        SetState(AutoSaveState.Saving);
                        break;

                    case AutoSaveVerdict.Hold:
                        SetState(AutoSaveState.Failed);
                        break;

                    case AutoSaveVerdict.Save:
                        SaveNow(settings);
                        break;
                }
            }
            catch (Exception ex)
            {
                App.Logger.WriteException(LOG_IDENT + "::OnTick", ex);
            }
        }

        private void SaveNow(string settings)
        {
            const string SAVE_IDENT = LOG_IDENT + "::SaveNow";

            _busy = true;
            SetState(AutoSaveState.Saving);

            bool flagsDirty = false;
            bool failed = false;
            var before = _flagBaseline;

            try
            {
                flagsDirty = App.FastFlags.Changed;

                if (flagsDirty)
                    App.FastFlags.Save();

                App.Settings.Save();
                App.State.Save();

                foreach (var task in App.PendingSettingTasks.Values.ToList())
                    task.Execute();

                App.PendingSettingTasks.Clear();

                // FastFlagManager.Save reports an IO failure to the user and leaves the flags marked as changed
                failed = App.FastFlags.Changed;
            }
            catch (Exception ex)
            {
                failed = true;
                App.Logger.WriteException(SAVE_IDENT, ex);
            }

            string flags = App.FastFlags.Changed ? FlagUndoSnapshot.Fingerprint(App.FastFlags.Prop) : "";

            if (failed)
                _policy.Attempted(settings, flags, App.PendingSettingTasks.Count);
            else
                _policy.Saved(settings);

            _busy = false;
            SetState(failed ? AutoSaveState.Failed : AutoSaveState.Saved);

            if (failed)
                return;

            RecordActivity();

            if (flagsDirty && FlagUndoSnapshot.Differs(App.FastFlags.Prop, before))
            {
                _flagBaseline = FlagUndoSnapshot.Capture(App.FastFlags.Prop);
                FlagsSaved?.Invoke(before);
            }
        }

        private static void RecordActivity()
        {
            if (DateTime.UtcNow - _lastLogged < LogInterval)
                return;

            _lastLogged = DateTime.UtcNow;
            ActivityLog.Record(ActivityType.Configuration, "Configuration saved", "Settings and Fast Flags written to disk");
        }

        private string SerializeSettings()
        {
            try
            {
                return _lastSettings = JsonSerializer.Serialize(App.Settings.Prop);
            }
            catch (Exception ex)
            {
                App.Logger.WriteException(LOG_IDENT + "::SerializeSettings", ex);
                return _lastSettings;
            }
        }

        private void SetState(AutoSaveState state)
        {
            if (_state == state)
                return;

            _state = state;
            StateChanged?.Invoke(state);
        }
    }
}
