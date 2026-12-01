using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using CommunityToolkit.Mvvm.ComponentModel;

using ZeroStrap.GameProfiles;
using ZeroStrap.UI.Elements.Shell.Pages;

namespace ZeroStrap.UI.Elements.Dialogs
{
    /// <summary>Pick the game for a new profile: a game link or place ID, or one of the games joined recently.</summary>
    public partial class AddGameDialog
    {
        private const int MaxRecentGames = 6;

        private readonly ObservableCollection<RecentGameVm> _recent = new();
        private readonly IReadOnlyList<GameProfile> _existing;
        private readonly RobloxGameLookup _lookup = new();
        private bool _closed;
        private bool _busy;

        /// <summary>The chosen game, or null when the dialog was cancelled.</summary>
        public GameInfo? Result { get; private set; }

        public AddGameDialog(IReadOnlyList<GameProfile> existingProfiles)
        {
            InitializeComponent();

            _existing = existingProfiles;
            RecentList.ItemsSource = _recent;

            Loaded += async (_, _) =>
            {
                InputBox.Focus();
                await LoadRecentAsync();
            };

            Closed += (_, _) => _closed = true;
        }

        private void InputBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            AddButton.IsEnabled = !_busy && !string.IsNullOrWhiteSpace(InputBox.Text);
            ShowError(null);
        }

        private async void Add_Click(object sender, RoutedEventArgs e)
        {
            if (_busy)
                return;

            if (!LaunchPlaceParser.TryParseGameInput(InputBox.Text, out long placeId))
            {
                ShowError("That doesn't look like a Roblox game link.");
                return;
            }

            SetBusy(true);

            GameInfo? game = null;

            try
            {
                game = await _lookup.GetGameAsync(placeId);
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("AddGameDialog::Add", ex);
            }

            if (_closed)
                return;

            SetBusy(false);

            if (game is null)
            {
                ShowError("Couldn't find that game.");
                return;
            }

            Result = game;
            Close();
        }

        private void Recent_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not RecentGameVm row)
                return;

            Result = row.Game;
            Close();
        }

        // Places from Roblox's own logs, resolved one at a time so each shows up as soon as it is known.
        private async Task LoadRecentAsync()
        {
            IReadOnlyList<long> places;

            try
            {
                string logs = Path.Combine(Paths.LocalAppData, "Roblox", "logs");
                places = await Task.Run(() => RecentGamesScanner.Scan(logs));
            }
            catch (Exception)
            {
                places = Array.Empty<long>();
            }

            var seenUniverses = new HashSet<long>(_existing.Where(p => p.UniverseId > 0).Select(p => p.UniverseId));

            foreach (long place in places)
            {
                if (_closed || _recent.Count >= MaxRecentGames)
                    break;

                if (_existing.Any(p => p.HasPlace(place)))
                    continue;

                GameInfo? game = await _lookup.GetGameAsync(place);

                if (_closed)
                    return;

                if (game is null || !seenUniverses.Add(game.UniverseId))
                    continue;

                _recent.Add(new RecentGameVm(game));
                RecentStatus.Visibility = Visibility.Collapsed;
            }

            if (_closed)
                return;

            RecentStatus.Text = "Games you join from now on will show up here.";
            RecentStatus.Visibility = _recent.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            InputBox.IsEnabled = !busy;
            AddButton.IsEnabled = !busy && !string.IsNullOrWhiteSpace(InputBox.Text);
            AddButton.Content = busy ? "Looking up…" : "Add game";
        }

        private void ShowError(string? message)
        {
            ErrorText.Text = message ?? "";
            ErrorText.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
        }

        internal sealed class RecentGameVm : ObservableObject
        {
            public RecentGameVm(GameInfo game) => Game = game;

            public GameInfo Game { get; }

            public string Name => Game.Name;

            public Brush? IconBrush => GameIcons.Get(Game.IconUrl);
        }
    }
}
