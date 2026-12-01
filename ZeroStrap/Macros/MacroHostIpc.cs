using System.IO.MemoryMappedFiles;

namespace ZeroStrap.Macros
{
    /// <summary>What the background macro host tells the watcher menu: how many macros have a shortcut and how many play right now.</summary>
    public readonly record struct MacroHostStatus(int Armed, int Playing)
    {
        public const int Size = 8;

        /// <summary>Both counters in one 64-bit value (armed in the low half) so a reader never sees a torn pair.</summary>
        public long Encode() => (long)(uint)Math.Max(0, Armed) | ((long)(uint)Math.Max(0, Playing) << 32);

        public static MacroHostStatus Decode(long value) => new((int)(uint)(value & 0xFFFFFFFF), (int)(uint)((value >> 32) & 0xFFFFFFFF));

        /// <summary>"Macros · 3 armed" or "Macros · 3 armed · 1 playing"; the formats are the localized strings.</summary>
        public string Header(string armedFormat, string playingFormat) =>
            Playing > 0
                ? string.Format(playingFormat, Armed, Playing)
                : string.Format(armedFormat, Armed);
    }

    /// <summary>
    /// The names of the objects the background macro host (<c>-macrohost</c>) and the watcher's notification-area menu use to
    /// talk to each other. Everything lives in the user's default kernel-object namespace, so it is shared between the processes
    /// of one session and disappears with the process that created it.
    /// </summary>
    public static class MacroHostIpc
    {
        public const string DefaultPrefix = MacroHostLock.DefaultName;

        /// <summary>Held by the watcher while its notification-area icon exists, so the host hides its own.</summary>
        public const string WatcherTrayName = "ZeroStrap-WatcherTray";

        public static string AliveName(string prefix = DefaultPrefix) => prefix + "-Alive";
        public static string StatusName(string prefix = DefaultPrefix) => prefix + "-Status";
        public static string StopPlayingName(string prefix = DefaultPrefix) => prefix + "-StopPlaying";
        public static string TurnOffName(string prefix = DefaultPrefix) => prefix + "-TurnOff";

        /// <summary>True while some watcher process shows its notification-area icon. Never throws.</summary>
        public static bool IsWatcherTrayPresent(string name = WatcherTrayName)
        {
            try
            {
                if (!EventWaitHandle.TryOpenExisting(name, out var handle))
                    return false;

                handle.Dispose();
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Marks the watcher's icon as present for as long as the returned handle lives. Null if it could not be created.</summary>
        public static EventWaitHandle? CreateWatcherTrayPresence(string name = WatcherTrayName)
        {
            try
            {
                return new EventWaitHandle(false, EventResetMode.ManualReset, name);
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    /// The host's end of the conversation: an "alive" marker, the published status and the two commands the watcher menu can
    /// send. Created by the process that owns the macros, disposed when it lets go of them.
    /// </summary>
    public sealed class MacroHostIpcServer : IDisposable
    {
        private readonly object _gate = new();
        private readonly EventWaitHandle _alive;
        private readonly MemoryMappedFile _status;
        private readonly MemoryMappedViewAccessor _view;
        private bool _disposed;

        public MacroHostIpcServer(string prefix = MacroHostIpc.DefaultPrefix)
        {
            EventWaitHandle? alive = null, stop = null, turnOff = null;
            MemoryMappedFile? status = null;

            try
            {
                alive = new EventWaitHandle(true, EventResetMode.ManualReset, MacroHostIpc.AliveName(prefix));
                stop = new EventWaitHandle(false, EventResetMode.AutoReset, MacroHostIpc.StopPlayingName(prefix));
                turnOff = new EventWaitHandle(false, EventResetMode.AutoReset, MacroHostIpc.TurnOffName(prefix));
                status = MemoryMappedFile.CreateOrOpen(MacroHostIpc.StatusName(prefix), MacroHostStatus.Size);

                // A command left over from before this process owned the macros is not meant for it.
                stop.Reset();
                turnOff.Reset();

                _view = status.CreateViewAccessor(0, MacroHostStatus.Size);
                _view.Write(0, 0L);
            }
            catch
            {
                alive?.Dispose();
                stop?.Dispose();
                turnOff?.Dispose();
                status?.Dispose();
                throw;
            }

            _alive = alive;
            _status = status;
            StopPlaying = stop;
            TurnOff = turnOff;
        }

        /// <summary>Signalled when the watcher menu asks to stop the macros that are playing. Auto-reset.</summary>
        public EventWaitHandle StopPlaying { get; }

        /// <summary>Signalled when the watcher menu asks to turn the macros off until the next launch. Auto-reset.</summary>
        public EventWaitHandle TurnOff { get; }

        /// <summary>Publishes the current counters. Safe from any thread; never throws.</summary>
        public void Publish(MacroHostStatus status)
        {
            lock (_gate)
            {
                if (_disposed)
                    return;

                try { _view.Write(0, status.Encode()); } catch { }
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed)
                    return;

                _disposed = true;
            }

            try { _view.Dispose(); } catch { }
            try { _status.Dispose(); } catch { }
            try { StopPlaying.Dispose(); } catch { }
            try { TurnOff.Dispose(); } catch { }
            try { _alive.Dispose(); } catch { }
        }
    }
}
