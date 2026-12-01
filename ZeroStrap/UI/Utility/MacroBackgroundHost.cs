using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

using ZeroStrap.Macros;

namespace ZeroStrap.UI.Utility
{
    /// <summary>
    /// Keeps macros working while no ZeroStrap window is open: a small background process (<c>ZeroStrap.exe -macrohost</c>)
    /// that owns the macro shortcuts, playback and the in-game overlay, with a notification-area icon to stop or turn them off.
    /// It is started when the settings window closes after using Macro Studio and when the bootstrapper launches Roblox, but
    /// only if a macro is enabled with a shortcut. It hands over to the settings window when Macro Studio opens there
    /// (<see cref="MacroHostLock"/>), and quits by itself once Roblox has been closed for a little while.
    /// </summary>
    public static class MacroBackgroundHost
    {
        private const string LOG_IDENT = "MacroBackgroundHost";

        /// <summary>How long a new host waits for a closing settings window (or an older host) to let go.</summary>
        private static readonly TimeSpan AcquireTimeout = TimeSpan.FromSeconds(10);

        private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

        private static System.Windows.Forms.NotifyIcon? _tray;
        private static MacroHostLock? _lock;
        private static int _exiting;

        // Talks to the watcher's notification-area menu (status out, "stop playing" / "turn off" in). Null if it could not be created.
        private static MacroHostIpcServer? _ipc;
        private static int _armed;
        private static bool _watcherTrayPresent;
        private static bool _balloonForcesIcon;
        private static DispatcherTimer? _balloonTimer;

        /// <summary>How long a hidden icon stays visible for a balloon tip that is never reported closed.</summary>
        private static readonly TimeSpan BalloonIconTimeout = TimeSpan.FromSeconds(4);

        // Set for a game profile launch in "only these macros" mode; null is the usual rule.
        private static IReadOnlyCollection<string>? _onlyIds;

        /// <summary>True when at least one macro is armed (otherwise a background host has nothing to do).</summary>
        public static bool HasActiveShortcuts(IReadOnlyCollection<string>? onlyIds = null) => CountArmed(onlyIds) > 0;

        /// <summary>
        /// How many macros are armed: enabled with a shortcut, or with <paramref name="onlyIds"/> (a game profile's macros) those
        /// that have a shortcut, whether or not they are enabled.
        /// </summary>
        public static int CountArmed(IReadOnlyCollection<string>? onlyIds = null)
        {
            try
            {
                return GameProfiles.MacroArming.Count(new MacroStore(Paths.Macros).LoadAll(), onlyIds);
            }
            catch (Exception ex)
            {
                App.Logger.WriteException(LOG_IDENT, ex);
                return 0;
            }
        }

        /// <summary>
        /// Starts the background host process when there is something for it to do. With a profile (macro mode "only") the host
        /// is started as <c>-macrohost -macroprofile &lt;id&gt;</c> and arms just that profile's macros. Never throws.
        /// </summary>
        public static void StartProcess(GameProfiles.GameProfile? onlyProfile = null)
        {
            try
            {
                var onlyIds = GameProfiles.MacroArming.OnlyIdsFor(onlyProfile);

                if (!HasActiveShortcuts(onlyIds))
                    return;

                if (onlyIds is not null && GameProfiles.GameProfile.IsValidId(onlyProfile!.Id))
                {
                    App.Logger.WriteLine(LOG_IDENT, $"Starting the background macro host for game profile '{onlyProfile.Name}'");
                    Process.Start(Paths.Process, $"-macrohost -macroprofile {onlyProfile.Id}");
                    return;
                }

                App.Logger.WriteLine(LOG_IDENT, "Starting the background macro host");
                Process.Start(Paths.Process, "-macrohost");
            }
            catch (Exception ex)
            {
                App.Logger.WriteException(LOG_IDENT, ex);
            }
        }

        /// <summary>Entry point of the <c>-macrohost</c> process, on the UI thread. Returns at once; the process ends through <see cref="Exit"/>.</summary>
        public static void Run()
        {
            _onlyIds = ResolveProfileMacros();
            _armed = CountArmed(_onlyIds);

            if (_armed == 0)
            {
                App.Logger.WriteLine(LOG_IDENT, _onlyIds is null ? "No enabled macro has a shortcut, closing" : "None of the game profile's macros has a shortcut, closing");
                App.Terminate();
                return;
            }

            _lock = MacroHostLock.Acquire(AcquireTimeout, requestRelease: false);

            if (_lock is null)
            {
                App.Logger.WriteLine(LOG_IDENT, "Another ZeroStrap process runs the macros, closing");
                App.Terminate();
                return;
            }

            MacroHostLock.Current = _lock;

            EventWaitHandle releaseRequest = MacroHostLock.OpenReleaseRequest();
            releaseRequest.Reset(); // a request left over from before we owned the lock is not meant for us

            try
            {
                _ipc = new MacroHostIpcServer();
            }
            catch (Exception ex)
            {
                // The macros work without it; only the watcher menu loses its Macros section.
                App.Logger.WriteException(LOG_IDENT, ex);
            }

            var dispatcher = Dispatcher.CurrentDispatcher;
            MacroRuntime runtime;

            try
            {
                runtime = MacroRuntime.Instance;
                runtime.ArmOnlyIds = _onlyIds;
                runtime.ReloadHotkeys();
                MacroOverlayHost.EnsureStarted(runtime);
            }
            catch (Exception ex)
            {
                App.Logger.WriteException(LOG_IDENT, ex);
                Exit("the macros could not start");
                return;
            }

            ShowTrayIcon(runtime);

            runtime.StateChanged += _ => PublishStatus(runtime);
            PublishStatus(runtime);

            var watch = new Thread(() => Watch(releaseRequest, runtime, dispatcher)) { IsBackground = true, Name = "ZeroStrap macro host watch" };
            watch.Start();

            App.Logger.WriteLine(LOG_IDENT, "Macros are running in the background");
        }

        // -macroprofile <id>: the ids of that game profile's macros when it asks for "only these macros"; otherwise (no flag, an
        // unknown or damaged profile, or mode "usual") null, the usual rule. Never throws.
        private static IReadOnlyCollection<string>? ResolveProfileMacros()
        {
            try
            {
                var flag = App.LaunchSettings.MacroProfileFlag;

                if (!flag.Active)
                    return null;

                var profile = GameProfiles.GameProfileStore.Default().Find(flag.Data);

                if (profile is null)
                {
                    App.Logger.WriteLine(LOG_IDENT, "The game profile for this host was not found, arming the usual macros");
                    return null;
                }

                var ids = GameProfiles.MacroArming.OnlyIdsFor(profile);

                App.Logger.WriteLine(LOG_IDENT, ids is null
                    ? $"Game profile '{profile.Name}' uses the usual macros"
                    : $"Game profile '{profile.Name}': arming only its {ids.Count} macro(s)");

                return ids;
            }
            catch (Exception ex)
            {
                App.Logger.WriteException(LOG_IDENT, ex);
                return null;
            }
        }

        // Waits for a hand-over request or a command from the watcher menu and, every couple of seconds, publishes the status,
        // keeps the icon in step with the watcher's and checks whether Roblox is still around.
        private static void Watch(EventWaitHandle releaseRequest, MacroRuntime runtime, Dispatcher dispatcher)
        {
            var clock = Stopwatch.StartNew();
            var lifetime = new MacroHostLifetime(clock.Elapsed);

            // Index 0 is the hand-over request; the commands exist only while the status channel does.
            WaitHandle[] handles = _ipc is { } ipc
                ? new WaitHandle[] { releaseRequest, ipc.StopPlaying, ipc.TurnOff }
                : new WaitHandle[] { releaseRequest };

            try
            {
                while (Volatile.Read(ref _exiting) == 0)
                {
                    int signalled = WaitHandle.WaitAny(handles, PollInterval);

                    if (signalled == 0)
                    {
                        dispatcher.BeginInvoke(new Action(() => Exit("the settings window took over the macros")));
                        return;
                    }

                    if (signalled == 1)
                    {
                        App.Logger.WriteLine(LOG_IDENT, "Stopping the playing macros (asked from the ZeroStrap menu)");
                        Task.Run(() => runtime.Stop());
                        PublishStatus(runtime);
                        continue;
                    }

                    if (signalled == 2)
                    {
                        dispatcher.BeginInvoke(new Action(() => Exit("turned off from the ZeroStrap menu")));
                        return;
                    }

                    PublishStatus(runtime);

                    bool watcherPresent = MacroHostIpc.IsWatcherTrayPresent();
                    dispatcher.BeginInvoke(new Action(() => SetWatcherTrayPresent(watcherPresent)));

                    if (lifetime.ShouldExit(IsRobloxRunning(), clock.Elapsed))
                    {
                        dispatcher.BeginInvoke(new Action(() => Exit("Roblox is not running")));
                        return;
                    }
                }
            }
            catch (Exception ex) when (Volatile.Read(ref _exiting) != 0)
            {
                // Exit already disposed the handles this loop was waiting on.
                _ = ex;
            }
            catch (Exception ex)
            {
                App.Logger.WriteException(LOG_IDENT, ex);
                dispatcher.BeginInvoke(new Action(() => Exit("the watch failed")));
            }
            finally
            {
                releaseRequest.Dispose();
            }
        }

        private static void PublishStatus(MacroRuntime runtime)
        {
            try
            {
                _ipc?.Publish(new MacroHostStatus(_armed, runtime.RunningCount));
            }
            catch
            {
            }
        }

        private static bool IsRobloxRunning()
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(RobloxFocusGate.RobloxImageName);
            var processes = Process.GetProcessesByName(name);

            foreach (var process in processes)
                process.Dispose();

            return processes.Length > 0;
        }

        private static void ShowTrayIcon(MacroRuntime runtime)
        {
            var menu = new System.Windows.Forms.ContextMenuStrip { ShowItemToolTips = true };

            var stop = menu.Items.Add("Stop playing macros", null, (_, _) => Task.Run(() => runtime.Stop()));
            stop.ToolTipText = "Stops the macros that are playing right now and releases their keys. Their shortcuts keep working.";

            var open = menu.Items.Add("Open ZeroStrap", null, (_, _) => OpenSettings());
            open.ToolTipText = "Opening Macro Studio moves the macros back into the ZeroStrap window.";

            var off = menu.Items.Add("Turn off macros until next launch", null, (_, _) => Exit("turned off from the notification area"));
            off.ToolTipText = "Stops everything and closes the background macros: no shortcut works until you open ZeroStrap or launch Roblox again.";

            // While the watcher shows its own icon (it has a Macros section) this one stays hidden: one icon while playing.
            _watcherTrayPresent = MacroHostIpc.IsWatcherTrayPresent();

            _tray = new System.Windows.Forms.NotifyIcon
            {
                Icon = Properties.Resources.IconZeroStrap,
                Text = "ZeroStrap macros: shortcuts active",
                ContextMenuStrip = menu,
                Visible = !_watcherTrayPresent
            };

            _tray.BalloonTipClosed += (_, _) => EndBalloonVisibility();
            _tray.BalloonTipClicked += (_, _) => EndBalloonVisibility();

            // The only way to hear about a refused start (8 already running), a blocked key or the emergency stop without a window.
            // With the icon hidden it is shown just for the balloon.
            var dispatcher = Dispatcher.CurrentDispatcher;
            runtime.Warning += message => dispatcher.BeginInvoke(new Action(() => ShowBalloon(message)));
        }

        // Runs on the dispatcher thread.
        private static void SetWatcherTrayPresent(bool present)
        {
            if (Volatile.Read(ref _exiting) != 0 || _tray is null)
                return;

            _watcherTrayPresent = present;

            if (!present)
                _balloonForcesIcon = false;

            try
            {
                if (!(present && _balloonForcesIcon))
                    _tray.Visible = !present;
            }
            catch
            {
            }
        }

        // Runs on the dispatcher thread.
        private static void ShowBalloon(string message)
        {
            if (Volatile.Read(ref _exiting) != 0 || _tray is null)
                return;

            try
            {
                if (!_tray.Visible)
                {
                    _tray.Visible = true;
                    _balloonForcesIcon = true;

                    _balloonTimer ??= new DispatcherTimer { Interval = BalloonIconTimeout };
                    _balloonTimer.Tick -= BalloonTimer_Tick;
                    _balloonTimer.Tick += BalloonTimer_Tick;
                    _balloonTimer.Stop();
                    _balloonTimer.Start();
                }

                _tray.ShowBalloonTip(3000, "ZeroStrap macros", message, System.Windows.Forms.ToolTipIcon.Info);
            }
            catch
            {
            }
        }

        private static void BalloonTimer_Tick(object? sender, EventArgs e) => EndBalloonVisibility();

        // The balloon is gone: hide the icon again if the watcher's icon is the one to show.
        private static void EndBalloonVisibility()
        {
            _balloonTimer?.Stop();
            _balloonForcesIcon = false;

            if (Volatile.Read(ref _exiting) != 0 || _tray is null)
                return;

            try
            {
                if (_watcherTrayPresent)
                    _tray.Visible = false;
            }
            catch
            {
            }
        }

        private static void OpenSettings()
        {
            try
            {
                Process.Start(Paths.Process, "-settings");
            }
            catch (Exception ex)
            {
                App.Logger.WriteException(LOG_IDENT, ex);
            }
        }

        /// <summary>Releases every key, removes the shortcuts, overlay and icon, gives up the lock and ends the process.</summary>
        private static void Exit(string reason)
        {
            if (Interlocked.Exchange(ref _exiting, 1) != 0)
                return;

            App.Logger.WriteLine(LOG_IDENT, "Closing: " + reason);

            try { MacroOverlayHost.Shutdown(); } catch { }
            try { MacroRuntime.TryDispose(); } catch { }
            try { _balloonTimer?.Stop(); } catch { }
            try { _ipc?.Dispose(); } catch { }

            try
            {
                if (_tray is not null)
                {
                    _tray.Visible = false;
                    _tray.Dispose();
                }
            }
            catch
            {
            }

            // Only after the runtime is gone: the next owner must never overlap with our shortcuts or held keys.
            MacroHostLock.Current = null;
            _lock?.Dispose();

            App.Terminate();
        }
    }
}
