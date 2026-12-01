using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

using ZeroStrap.Utility;

namespace ZeroStrap.UI.Elements.Shell.Pages
{
    public partial class SystemPage : Page
    {
        public SystemPage()
        {
            InitializeComponent();
            Loaded += (_, _) => Refresh();
        }

        private void Refresh()
        {
            SetDiag(DiagRoblox, DiagRobloxDot, App.IsPlayerInstalled,
                App.IsPlayerInstalled ? App.PlayerState.Prop.VersionGuid : "Not installed — installs on first launch");

            SetDiag(DiagStudio, DiagStudioDot, App.IsStudioInstalled,
                App.IsStudioInstalled ? App.StudioState.Prop.VersionGuid : "Not installed", idleWhenMissing: true);

            SetDiag(DiagConfig, DiagConfigDot, App.Settings.Loaded, Paths.Base);
            DiagConfig.ToolTip = Paths.Base;

            try
            {
                var drive = new DriveInfo(Path.GetPathRoot(Paths.Base)!);
                double freeGb = drive.AvailableFreeSpace / 1024d / 1024 / 1024;
                SetDiag(DiagDisk, DiagDiskDot, freeGb >= 5, $"{freeGb:0.0} GB free on {drive.Name.TrimEnd('\\')}");
            }
            catch
            {
                SetDiag(DiagDisk, DiagDiskDot, true, "Unknown");
            }

            try
            {
                int logs = Directory.Exists(Paths.Logs) ? Directory.GetFiles(Paths.Logs, "*.log").Length : 0;
                LogsDescription.Text = $"{logs} log file{(logs == 1 ? "" : "s")} · one per session.";
            }
            catch { }

            RefreshBackups();

            UpdatesDescription.Text = $"This build: v{App.Version}. Compares against the latest GitHub release.";
        }

        private void SetDiag(TextBlock text, System.Windows.Shapes.Ellipse dot, bool ok, string detail, bool idleWhenMissing = false)
        {
            text.Text = detail;
            dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, ok ? "ZeroStatusHealthyBrush" : idleWhenMissing ? "ZeroStatusIdleBrush" : "ZeroStatusWarningBrush");
        }

        private void Refresh_Click(object sender, RoutedEventArgs e)
        {
            Refresh();

            if (ZeroStrap.UI.Utility.Motion.Enabled && RefreshGlyph.RenderTransform is System.Windows.Media.RotateTransform spin)
            {
                spin.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty,
                    new System.Windows.Media.Animation.DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(560))
                    { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut } });
            }
        }

        private void OpenLogs_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var dir = Paths.Logs;
                if (Directory.Exists(dir))
                    Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("SystemPage::OpenLogs_Click", ex);
            }
        }

        private void CopyLog_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var dir = Paths.Logs;
                if (!Directory.Exists(dir))
                    return;

                var newest = new DirectoryInfo(dir).GetFiles("*.log").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
                if (newest is null)
                    return;

                Clipboard.SetText(File.ReadAllText(newest.FullName));
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("SystemPage::CopyLog_Click", ex);
            }
        }

        private void OpenInstall_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = Paths.Base, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("SystemPage::OpenInstall_Click", ex);
            }
        }

        // once an update has been found, the button turns into a link to the release page for this session
        private bool _showReleasePage;

        private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
        {
            if (_showReleasePage)
            {
                Utilities.ShellExecute(App.ProjectDownloadLink);
                return;
            }

            CheckUpdatesButton.IsEnabled = false;
            UpdatesDescription.Text = "Checking for updates…";

            try
            {
                var release = await App.GetLatestRelease();
                var result = UpdateChecker.Evaluate(App.Version, release);

                switch (result.State)
                {
                    case UpdateState.UpToDate:
                        UpdatesDescription.Text = $"Up to date · v{App.Version}";
                        break;

                    case UpdateState.UpdateAvailable:
                        UpdatesDescription.Text = App.Settings.Prop.CheckForUpdates
                            ? $"Update available · {result.LatestTag} (this build: v{App.Version}). It installs the next time ZeroStrap launches Roblox."
                            : $"Update available · {result.LatestTag}. Automatic updates are off; download it from the release page.";
                        CheckUpdatesButton.Content = "Open release page";
                        _showReleasePage = true;
                        break;

                    case UpdateState.UnknownVersion:
                        UpdatesDescription.Text = "This build's version couldn't be read, so updates can't be compared.";
                        break;

                    default:
                        UpdatesDescription.Text = "Couldn't check for updates. Check your connection and try again.";
                        break;
                }
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("SystemPage::CheckUpdates_Click", ex);
                UpdatesDescription.Text = "Couldn't check for updates. Check your connection and try again.";
            }
            finally
            {
                CheckUpdatesButton.IsEnabled = true;
            }
        }

        private static string BackupsRoot => Path.Combine(Paths.Base, "Backups");

        private const int BackupsShownByDefault = 5;
        private bool _showAllBackups;

        private void RefreshBackups()
        {
            BackupsList.Children.Clear();

            IReadOnlyList<ZeroStrap.Backup.BackupInfo> backups;

            try
            {
                backups = ZeroStrap.UI.Utility.BackupFlow.CreateEngine().List();
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("SystemPage::RefreshBackups", ex);
                backups = Array.Empty<ZeroStrap.Backup.BackupInfo>();
            }

            BackupsEmptyText.Visibility = backups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            foreach (var backup in backups.Take(_showAllBackups ? int.MaxValue : BackupsShownByDefault))
                BackupsList.Children.Add(BuildBackupRow(backup));

            if (backups.Count > BackupsShownByDefault)
            {
                BackupsShowAllButton.Content = _showAllBackups ? "Show fewer" : $"Show all ({backups.Count})";
                BackupsShowAllButton.Visibility = Visibility.Visible;
            }
            else
            {
                BackupsShowAllButton.Visibility = Visibility.Collapsed;
            }
        }

        private UIElement BuildBackupRow(ZeroStrap.Backup.BackupInfo backup)
        {
            var grid = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var text = new TextBlock
            {
                Text = ZeroStrap.Backup.BackupText.Describe(backup),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = backup.FileName,
            };
            text.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
            text.SetResourceReference(TextBlock.FontSizeProperty, "ZeroFontSize14");
            grid.Children.Add(text);

            var restore = RowButton("Restore", () => RestoreBackup(backup));
            Grid.SetColumn(restore, 1);
            restore.Margin = new Thickness(8, 0, 0, 0);
            var export = RowButton("Export", () => ExportBackup(backup));
            Grid.SetColumn(export, 2);
            export.Margin = new Thickness(6, 0, 0, 0);
            grid.Children.Add(restore);
            grid.Children.Add(export);

            return grid;
        }

        private Wpf.Ui.Controls.Button RowButton(string label, Action click)
        {
            var button = new Wpf.Ui.Controls.Button { Content = label };
            button.SetResourceReference(StyleProperty, "ZeroButtonGhostSmall");
            System.Windows.Automation.AutomationProperties.SetName(button, label);
            button.Click += (_, _) => click();
            return button;
        }

        private void ShowAllBackups_Click(object sender, RoutedEventArgs e)
        {
            _showAllBackups = !_showAllBackups;
            RefreshBackups();
        }

        private void ExportConfig_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var path = ZeroStrap.UI.Utility.BackupFlow.CreateEngine().Create();
                ZeroStrap.UI.Utility.ActivityLog.Record(ZeroStrap.UI.Utility.ActivityType.Backup, "Backup saved", Path.GetFileName(path));
                RefreshBackups();

                Frontend.ShowMessageBox("Backup saved.", MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("SystemPage::ExportConfig_Click", ex);
                Frontend.ShowMessageBox($"Backup failed: {ex.Message}", MessageBoxImage.Error);
            }
        }

        private void ExportBackup(ZeroStrap.Backup.BackupInfo backup)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export backup",
                FileName = backup.FileName,
                Filter = "ZeroStrap backup (*.zsbackup)|*.zsbackup",
                DefaultExt = ".zsbackup",
                AddExtension = true,
                OverwritePrompt = true,
            };

            if (dialog.ShowDialog() != true)
                return;

            try
            {
                File.Copy(backup.Path, dialog.FileName, overwrite: true);
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("SystemPage::ExportBackup", ex);
                Frontend.ShowMessageBox($"Export failed: {ex.Message}", MessageBoxImage.Error);
            }
        }

        private void ImportBackup_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Import backup",
                Filter = "ZeroStrap backup (*.zsbackup)|*.zsbackup",
                CheckFileExists = true,
            };

            if (dialog.ShowDialog() != true)
                return;

            try
            {
                var engine = ZeroStrap.UI.Utility.BackupFlow.CreateEngine();
                string imported = engine.Import(dialog.FileName);
                RefreshBackups();

                var info = engine.List().FirstOrDefault(b => string.Equals(b.Path, imported, StringComparison.OrdinalIgnoreCase));

                if (info is not null)
                    RestoreBackup(info);
            }
            catch (ZeroStrap.Backup.BackupException ex)
            {
                Frontend.ShowMessageBox(ex.Message, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("SystemPage::ImportBackup_Click", ex);
                Frontend.ShowMessageBox($"Import failed: {ex.Message}", MessageBoxImage.Error);
            }
        }

        private async void RestoreBackup(ZeroStrap.Backup.BackupInfo backup)
        {
            var window = Window.GetWindow(this);
            var dialog = new ZeroStrap.UI.Elements.Dialogs.RestoreBackupDialog(backup);

            if (window is not null)
                dialog.Owner = window;

            if (dialog.ShowDialog() != true || dialog.SelectedParts.Count == 0)
                return;

            // nothing else may touch settings while the files are being replaced
            if (window is not null)
                window.IsEnabled = false;

            bool restarting = false;

            try
            {
                restarting = await ZeroStrap.UI.Utility.BackupFlow.RestoreAsync(backup, dialog.SelectedParts);
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("SystemPage::RestoreBackup", ex);
                Frontend.ShowMessageBox($"Restore failed: {ex.Message}", MessageBoxImage.Error);
            }
            finally
            {
                if (!restarting && window is not null)
                    window.IsEnabled = true;
            }

            if (!restarting)
                RefreshBackups();
        }

        private void OpenBackups_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(BackupsRoot);
                Process.Start(new ProcessStartInfo { FileName = BackupsRoot, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("SystemPage::OpenBackups_Click", ex);
            }
        }

        private void Uninstall_Click(object sender, RoutedEventArgs e)
        {
            var confirm = Frontend.ShowMessageBox(
                "Uninstall ZeroStrap now?\n\nYour saved Fast Flags, settings and mods will be kept unless you clear them separately.",
                MessageBoxImage.Warning,
                MessageBoxButton.YesNo);

            if (confirm != MessageBoxResult.Yes)
                return;

            try
            {
                ZeroStrap.Installer.DoUninstall(keepData: true);
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("SystemPage::Uninstall_Click", ex);
                Frontend.ShowMessageBox($"Uninstall failed: {ex.Message}", MessageBoxImage.Error);
            }
        }

        private static void CopyIfExists(string from, string to)
        {
            if (File.Exists(from))
                File.Copy(from, to, overwrite: true);
        }
    }
}
