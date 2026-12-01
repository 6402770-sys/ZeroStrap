using System.Windows;
using System.Windows.Controls;

using ZeroStrap.Backup;

namespace ZeroStrap.UI.Elements.Dialogs
{
    /// <summary>Preview before a restore: lists the parts the backup contains (all ticked) and what will happen.</summary>
    public partial class RestoreBackupDialog
    {
        private readonly List<(string Id, CheckBox Box)> _boxes = new();

        /// <summary>Part ids the user left ticked. Empty unless the dialog was confirmed.</summary>
        public IReadOnlyList<string> SelectedParts { get; private set; } = Array.Empty<string>();

        public RestoreBackupDialog(BackupInfo backup)
        {
            InitializeComponent();

            string title = $"Restore backup from {backup.CreatedLocal.ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture)}?";
            Title = title;
            TitleTextBlock.Text = title;
            NoteTextBlock.Text = "A safety backup of your current setup is taken first. ZeroStrap restarts afterwards.";

            foreach (var part in BackupPartIds.All.Select(id => backup.Parts.FirstOrDefault(p => p.Id == id)).Where(p => p is not null))
            {
                var box = new CheckBox
                {
                    Content = $"{BackupText.PartLabel(part!.Id)} · {part.Files} file{(part.Files == 1 ? "" : "s")}",
                    IsChecked = true,
                    Margin = new Thickness(0, 0, 0, 6),
                };
                box.Click += (_, _) => RestoreButton.IsEnabled = _boxes.Any(b => b.Box.IsChecked == true);
                _boxes.Add((part.Id, box));
                PartsPanel.Children.Add(box);
            }

            RestoreButton.IsEnabled = _boxes.Count > 0;
        }

        private void Restore_Click(object sender, RoutedEventArgs e)
        {
            SelectedParts = _boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Id).ToList();
            DialogResult = true;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
