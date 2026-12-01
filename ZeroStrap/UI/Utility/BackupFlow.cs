using System.Diagnostics;
using System.Windows;

using ZeroStrap.Backup;
using ZeroStrap.Macros;

namespace ZeroStrap.UI.Utility
{
    /// <summary>Glue between the backup engine and the running app: real paths, macro hand-over, mods lock, restart.</summary>
    internal static class BackupFlow
    {
        public static BackupEngine CreateEngine() => new(
            new BackupRoots(Paths.Base, App.FastFlags.FileLocation, Paths.Themes, Paths.CustomThemes, Paths.ThemeMedia, Paths.Macros),
            App.Version,
            log: message => App.Logger.WriteLine("BackupEngine", message));

        /// <summary>
        /// Restores the selected parts and, when at least one part was restored, restarts ZeroStrap into the settings window.
        /// Returns true when the process is about to exit (the caller must leave the UI alone). Never saves the in-memory
        /// settings, state or flags over the restored files: the old process exits through <see cref="App.Terminate"/>.
        /// </summary>
        public static async Task<bool> RestoreAsync(BackupInfo backup, IReadOnlyList<string> parts)
        {
            const string LOG_IDENT = "BackupFlow::RestoreAsync";

            bool macros = parts.Contains(BackupPartIds.Macros);

            if (macros && !await TakeMacroOwnershipAsync())
            {
                Frontend.ShowMessageBox(
                    "Your macros are running in another ZeroStrap process. Turn them off from its notification area icon, then try again.",
                    MessageBoxImage.Warning);
                return false;
            }

            var engine = CreateEngine();
            RestoreResult result;

            try
            {
                result = await Task.Run(() =>
                {
                    // the mutex belongs to the thread that took it, so take and release it inside this task
                    using var gate = parts.Contains(BackupPartIds.Mods) ? new ZeroStrap.Utility.InterProcessLock("ModStudio", TimeSpan.FromSeconds(10)) : null;

                    if (gate is not null && !gate.IsAcquired)
                        throw new BackupException("Another ZeroStrap process is changing mods right now. Try again in a moment.");

                    return engine.Restore(backup.Path, parts);
                });
            }
            catch (BackupException ex)
            {
                App.Logger.WriteLine(LOG_IDENT, "Restore refused: " + ex.Message);
                Frontend.ShowMessageBox("The backup was not restored: " + ex.Message, MessageBoxImage.Error);
                return false;
            }

            foreach (var part in result.Parts)
                App.Logger.WriteLine(LOG_IDENT, $"{part.PartId}: {(part.Success ? "restored" : "failed (" + part.Error + ")")}");

            if (!result.AnySucceeded)
            {
                Frontend.ShowMessageBox(Failures(result, "Nothing could be restored. Your current setup was left as it is."), MessageBoxImage.Error);
                return false;
            }

            if (!result.Succeeded)
                Frontend.ShowMessageBox(Failures(result, "Some parts could not be restored and were left as they were. ZeroStrap restarts now with the rest."), MessageBoxImage.Warning);

            // the activity log is part of "settings": writing to it now would put the old in-memory log over the restored file
            if (!result.Parts.Any(p => p.PartId == BackupPartIds.Settings && p.Success))
                ActivityLog.Record(ActivityType.Backup, "Backup restored", backup.FileName);

            Restart();
            return true;
        }

        private static string Failures(RestoreResult result, string footer)
        {
            var lines = result.Parts.Where(p => !p.Success).Select(p => $"{BackupText.PartLabel(p.PartId)}: {p.Error}");
            return string.Join("\n", lines) + "\n\n" + footer;
        }

        /// <summary>Makes sure no other process and no runtime of this one is using Macros\ (same hand-over Macro Studio does).</summary>
        private static async Task<bool> TakeMacroOwnershipAsync()
        {
            if (MacroHostLock.Current is null)
            {
                var hostLock = await MacroHostLock.AcquireAsync(TimeSpan.FromSeconds(3), requestRelease: true);

                if (hostLock is null)
                    return false;

                MacroHostLock.Current = hostLock;
            }

            MacroOverlayHost.Shutdown();
            MacroRuntime.TryDispose();
            return true;
        }

        /// <summary>
        /// The settings window holds the "Settings" mutex until this process is gone, so the new one is started by a short
        /// delayed command and this process exits right away without saving anything.
        /// </summary>
        private static void Restart()
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c ping 127.0.0.1 -n 3 >nul & start \"\" \"{Paths.Process}\" -settings",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                });
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("BackupFlow::Restart", ex);
            }

            App.Terminate();
        }
    }
}
