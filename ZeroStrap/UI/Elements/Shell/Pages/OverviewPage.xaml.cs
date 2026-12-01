using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using ZeroStrap.GameProfiles;
using ZeroStrap.UI.Utility;
using ZeroStrap.UI.ViewModels.Shell;

namespace ZeroStrap.UI.Elements.Shell.Pages
{
    public partial class OverviewPage : Page
    {
        private const int MaxGames = 6;

        // name and icon of places already looked up, kept for the life of the launcher
        private static readonly Dictionary<long, GameInfo> GameCache = new();

        private readonly List<GameRow> _rows = new();
        private List<GameProfile> _profiles = new();
        private int _macrosArmed;
        private int _generation;
        private bool _changesExpanded;

        public event EventHandler<ShellTarget>? NavigationRequested;

        public OverviewPage()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                PopulateClient();
                PopulateChips();
                PopulateChanges();
                ModsStudioService.SummaryChanged -= PopulateChips;
                ModsStudioService.SummaryChanged += PopulateChips;
                _ = ModsStudioService.RefreshSummaryAsync();
                _ = LoadGamesAsync();
            };
            Unloaded += (_, _) =>
            {
                ModsStudioService.SummaryChanged -= PopulateChips;
                _generation++;
            };
        }

        private void PopulateClient()
        {
            bool installed = App.IsPlayerInstalled;
            ClientLine.Text = HomeLogic.ClientLine(installed, installed ? GetRobloxFileVersion() ?? App.PlayerState.Prop.VersionGuid : null);
        }

        private static string? GetRobloxFileVersion()
        {
            try
            {
                var exe = Path.Combine(Paths.Versions, App.PlayerState.Prop.VersionGuid, "RobloxPlayerBeta.exe");
                if (!File.Exists(exe))
                    return null;

                var info = FileVersionInfo.GetVersionInfo(exe);
                return $"{info.FileMajorPart}.{info.FileMinorPart}.{info.FileBuildPart}.{info.FilePrivatePart}";
            }
            catch
            {
                return null;
            }
        }

        private void PopulateChips()
        {
            int flags = 0;

            try { flags = App.FastFlags.Prop.Count; }
            catch { }

            int mods = ModsStudioService.HasSummary ? ModsStudioService.EnabledCount : 0;
            ChipList.ItemsSource = HomeLogic.Chips(flags, mods, _macrosArmed, App.Settings.Prop.UseMemoryFlagInjection);
        }

        private void PopulateChanges()
        {
            string text = HomeLogic.RecentChangesText(ActivityLog.Entries.Select(e => (e.Title, e.Time)));
            ChangesRun.Text = text;
            ChangesLine.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

            if (text.Length == 0)
                _changesExpanded = false;

            ChangesList.ItemsSource = HomeLogic.ChangeRows(ActivityLog.Entries.Select(e => (e.Title, e.Detail, e.Time)), DateTime.Now);
            ApplyChangesExpanded();
        }

        private void ApplyChangesExpanded()
        {
            ChangesList.Visibility = _changesExpanded && ChangesLine.Visibility == Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
            SeeAllRun.Text = HomeLogic.SeeAllLinkText(_changesExpanded);
        }

        private async Task LoadGamesAsync()
        {
            int generation = ++_generation;

            List<GameSession> latest;
            List<GameProfile> profiles;
            int armed;

            try
            {
                (latest, profiles, armed) = await Task.Run(() =>
                {
                    string logs = Path.Combine(Paths.LocalAppData, "Roblox", "logs");
                    var sessions = HomeLogic.LatestPerPlace(RecentGamesScanner.ScanSessions(logs), MaxGames);
                    var stored = GameProfileStore.Default().LoadAll();

                    return (sessions, stored, MacroBackgroundHost.CountArmed());
                });
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("OverviewPage::LoadGamesAsync", ex);
                return;
            }

            if (generation != _generation)
                return;

            _profiles = profiles;
            _macrosArmed = armed;
            PopulateChips();

            var now = DateTime.Now;
            _rows.Clear();
            _rows.AddRange(latest.Select(s => new GameRow(s, now, _profiles)));

            GameList.ItemsSource = _rows.ToList();
            GamesEmpty.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            await Task.WhenAll(_rows.Select(r => ResolveAsync(r, generation)));
        }

        private async Task ResolveAsync(GameRow row, int generation)
        {
            try
            {
                if (!GameCache.TryGetValue(row.Session.PlaceId, out var info))
                {
                    var found = await new RobloxGameLookup().GetGameAsync(row.Session.PlaceId);

                    if (found is null)
                        return;

                    GameCache[row.Session.PlaceId] = info = found;
                }

                if (generation == _generation)
                    row.Apply(info, _profiles);
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("OverviewPage::ResolveAsync", ex);
            }
        }

        private void LaunchButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (App.Settings.Prop.ConfirmLaunches)
                {
                    var ok = Frontend.ShowMessageBox("Launch Roblox now?", MessageBoxImage.Question, MessageBoxButton.YesNo);
                    if (ok != MessageBoxResult.Yes)
                        return;
                }

                LaunchHandler.LaunchRoblox(LaunchMode.Player);
                ActivityLog.Record(ActivityType.Launch, "Roblox launched", "Started from Home");
                PopulateChanges();
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("OverviewPage::LaunchButton_Click", ex);
            }
        }

        private void PlayGame_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: GameRow row })
            {
                // through the registered roblox: handler, so the normal launch path (and game profiles) apply
                Utilities.ShellExecute($"roblox://experiences/start?placeId={row.Session.PlaceId}");
            }
        }

        private void Chip_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: HomeChipTarget target })
                return;

            NavigationRequested?.Invoke(this, target switch
            {
                HomeChipTarget.Flags => new ShellTarget(ShellSection.FastFlags, FastFlagsTab.Flags),
                HomeChipTarget.Mods => new ShellTarget(ShellSection.ModsStudio),
                HomeChipTarget.Macros => new ShellTarget(ShellSection.MacroStudio),
                _ => new ShellTarget(ShellSection.FastFlags, FastFlagsTab.Engine)
            });
        }

        private void SeeAll_Click(object sender, RoutedEventArgs e)
        {
            _changesExpanded = !_changesExpanded;
            ApplyChangesExpanded();
        }

        private sealed class GameRow : INotifyPropertyChanged
        {
            private readonly DateTime _now;
            private string _name;
            private string _detail;
            private Brush? _icon;

            public GameRow(GameSession session, DateTime now, IReadOnlyList<GameProfile> profiles)
            {
                Session = session;
                _now = now;
                _name = HomeLogic.PlaceholderName(session.PlaceId);
                _detail = DetailFor(profiles.FirstOrDefault(p => p.HasPlace(session.PlaceId)));
            }

            public GameSession Session { get; }

            public string Name => _name;

            public string Detail => _detail;

            public Brush? IconBrush => _icon;

            public event PropertyChangedEventHandler? PropertyChanged;

            public void Apply(GameInfo info, IReadOnlyList<GameProfile> profiles)
            {
                _name = info.Name;
                _icon = GameIcons.Get(info.IconUrl);

                var profile = profiles.FirstOrDefault(p => p.HasPlace(Session.PlaceId))
                    ?? profiles.FirstOrDefault(p => p.UniverseId > 0 && p.UniverseId == info.UniverseId);
                _detail = DetailFor(profile);

                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Detail)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IconBrush)));
            }

            private string DetailFor(GameProfile? profile) =>
                HomeLogic.DetailText(Session.Start, Session.Duration, profile?.Name, _now);
        }
    }
}
