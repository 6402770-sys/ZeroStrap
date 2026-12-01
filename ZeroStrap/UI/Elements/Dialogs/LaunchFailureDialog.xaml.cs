using System.Diagnostics;
using System.Windows;

using ZeroStrap.UI.Utility;

namespace ZeroStrap.UI.Elements.Dialogs
{
    /// <summary>Shown when Roblox did not open its log after launch: says the likely cause and offers fixes.</summary>
    public partial class LaunchFailureDialog
    {
        private const string HelpUrl = "https://bloxstraplabs.com/wiki/help/roblox-crashes-or-does-not-launch/";

        private readonly LaunchFailureDiagnosis _diagnosis;
        private readonly Dictionary<string, string>? _snapshot;

        internal LaunchFailureDialog(LaunchFailureDiagnosis diagnosis, Dictionary<string, string>? snapshot)
        {
            InitializeComponent();

            _diagnosis = diagnosis;
            _snapshot = snapshot;

            Title = diagnosis.Title;
            TitleTextBlock.Text = diagnosis.Title;
            CauseTextBlock.Text = diagnosis.Cause;
            DetailsTextBlock.Text = diagnosis.Details;
            HelpTextBlock.MarkdownText = string.Format(Strings.Dialog_LaunchFailure_Help, HelpUrl);

            Setup(OpenLogButton, LaunchFailureAction.OpenLog, Strings.Dialog_LaunchFailure_Button_OpenLog, OpenLog);
            Setup(RestoreButton, LaunchFailureAction.RestoreFlags, Strings.Dialog_LaunchFailure_Button_Restore, Restore);
            Setup(NoMemoryButton, LaunchFailureAction.LaunchWithoutMemoryFlags, Strings.Dialog_LaunchFailure_Button_NoMemory, LaunchWithoutMemoryFlags);
            Setup(CloseButton, LaunchFailureAction.Close, Strings.Common_Close, Close);

            // the primary action gets the accent style; Close is primary only when there is nothing better to offer
            if (diagnosis.Primary == LaunchFailureAction.Close)
            {
                CloseButton.Style = (Style)FindResource("ZeroButtonPrimary");
                CloseButton.IsDefault = true;
                NoMemoryButton.Style = (Style)FindResource("ZeroButtonGhost");
            }
            else
            {
                NoMemoryButton.IsDefault = true;
            }
        }

        private void Setup(Wpf.Ui.Controls.Button button, LaunchFailureAction action, string text, Action onClick)
        {
            button.Content = text;
            button.Visibility = _diagnosis.Actions.HasFlag(action) ? Visibility.Visible : Visibility.Collapsed;
            button.Click += (_, _) => onClick();
        }

        private static void OpenLog()
        {
            if (App.Logger.Initialized && !string.IsNullOrEmpty(App.Logger.FileLocation))
                Utilities.ShellExecute(App.Logger.FileLocation);
            else
                Utilities.ShellExecute(Paths.Logs);
        }

        private void Restore()
        {
            if (_snapshot is null)
                return;

            var confirm = Frontend.ShowMessageBox(
                string.Format(Strings.Dialog_LaunchFailure_Restore_Confirm, App.FastFlags.Prop.Count, _snapshot.Count),
                MessageBoxImage.Question, MessageBoxButton.YesNo);
            if (confirm != MessageBoxResult.Yes)
                return;

            try
            {
                string backup = LastGoodFlags.Restore(_snapshot);
                Frontend.ShowMessageBox(string.Format(Strings.Dialog_LaunchFailure_Restore_Done, backup), MessageBoxImage.Information);
                RestoreButton.IsEnabled = false;
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("LaunchFailureDialog::Restore", ex);
                Frontend.ShowMessageBox(string.Format(Strings.Dialog_LaunchFailure_Restore_Failed, ex.Message), MessageBoxImage.Error);
            }
        }

        private static string Quote(string arg)
            => arg.Length > 0 && arg.IndexOfAny(new[] { ' ', '\t', '"' }) < 0 ? arg : "\"" + arg.Replace("\"", "\\\"") + "\"";

        private void LaunchWithoutMemoryFlags()
        {
            try
            {
                var args = App.LaunchSettings.Args.Select(Quote).ToList();
                args.Add("-nomemflags");
                Process.Start(new ProcessStartInfo
                {
                    FileName = Paths.Process,
                    Arguments = string.Join(' ', args),
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("LaunchFailureDialog::LaunchWithoutMemoryFlags", ex);
            }
            Close();
        }
    }
}
