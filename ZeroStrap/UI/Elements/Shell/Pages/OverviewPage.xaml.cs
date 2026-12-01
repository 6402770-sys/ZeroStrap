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

using Wpf.Ui.Common;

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
        private bool _stacked;

        private static string RobloxLogsDirectory => Path.Combine(Paths.LocalAppData, "Roblox", "logs");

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
            var entries = ActivityLog.Entries.Select(e => (e.Title, e.Detail, e.Time, e.Kind)).ToList();
            var all = HomeLogic.ChangeRows(entries, HomeLogic.ChangesExpanded, DateTime.Now);
            bool more = all.Count > HomeLogic.ChangesCollapsed;

            if (!more)
                _changesExpanded = false;

            ChangesList.ItemsSource = (_changesExpanded ? all : all.Take(HomeLogic.ChangesCollapsed)).Select(r => new ChangeRowVm(r)).ToList();
            ChangesEmpty.Visibility = all.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            SeeAllLine.Visibility = more ? Visibility.Visible : Visibility.Collapsed;
            SeeAllRun.Text = HomeLogic.SeeAllLinkText(_changesExpanded);
        }

        private void PopulateWeek(List<GameSession> sessions)
        {
            var now = DateTime.Now;
            var week = HomeLogic.WeekSummary(sessions, now);
            bool any = week.Sessions > 0;

            WeekTotal.Text = HomeLogic.WeekTotalText(week);
            WeekTotal.SetResourceReference(TextBlock.ForegroundProperty, any ? "TextFillColorPrimaryBrush" : "TextFillColorTertiaryBrush");
            WeekTotal.FontWeight = any ? FontWeights.SemiBold : FontWeights.Normal;
            WeekCounts.Text = HomeLogic.WeekCountsText(week);
            WeekCounts.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            MostPlayedTitle.Visibility = any && week.MostPlayed.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            WeekChart.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            WeekChart.Days = HomeLogic.DayBuckets(sessions, now);

            var rows = week.MostPlayed.Select(m => new MostPlayedRow(m)).ToList();
            MostPlayedList.ItemsSource = rows;

            int generation = _generation;

            foreach (var row in rows)
                _ = ResolveNameAsync(row, generation);
        }

        private async Task ResolveNameAsync(MostPlayedRow row, int generation)
        {
            try
            {
                if (!GameCache.TryGetValue(row.PlaceId, out var info))
                {
                    var found = await new RobloxGameLookup().GetGameAsync(row.PlaceId);

                    if (found is null)
                        return;

                    GameCache[row.PlaceId] = info = found;
                }

                if (generation == _generation)
                    row.Apply(info);
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("OverviewPage::ResolveNameAsync", ex);
            }
        }

        private async Task LoadGamesAsync()
        {
            int generation = ++_generation;

            List<GameSession> latest;
            List<GameSession> all;
            List<GameProfile> profiles;
            int armed;

            try
            {
                (latest, all, profiles, armed) = await Task.Run(() =>
                {
                    var scanned = RecentGamesScanner.ScanSessions(RobloxLogsDirectory);
                    var sessions = HomeLogic.LatestPerPlace(scanned, MaxGames);
                    var stored = GameProfileStore.Default().LoadAll();

                    return (sessions, scanned, stored, MacroBackgroundHost.CountArmed());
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
            PopulateWeek(all);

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
            PopulateChanges();
        }

        /// <summary>Two equal columns; one column when the page is narrower than ~700px.</summary>
        private void InsightGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            bool stacked = e.NewSize.Width < 700;

            if (stacked == _stacked && e.PreviousSize.Width > 0)
                return;

            _stacked = stacked;

            if (stacked)
            {
                Grid.SetColumn(WeekPanel, 0);
                Grid.SetColumnSpan(WeekPanel, 3);
                Grid.SetRow(ChangesPanel, 1);
                Grid.SetColumn(ChangesPanel, 0);
                Grid.SetColumnSpan(ChangesPanel, 3);
                ChangesPanel.Margin = new Thickness(0, 24, 0, 0);
            }
            else
            {
                Grid.SetColumn(WeekPanel, 0);
                Grid.SetColumnSpan(WeekPanel, 1);
                Grid.SetRow(ChangesPanel, 0);
                Grid.SetColumn(ChangesPanel, 2);
                Grid.SetColumnSpan(ChangesPanel, 1);
                ChangesPanel.Margin = new Thickness(0);
            }
        }

        private void BackUpNow_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var path = BackupFlow.CreateEngine().Create();
                ActivityLog.Record(ActivityType.Backup, "Backup saved", Path.GetFileName(path));
                PopulateChanges();

                Frontend.ShowMessageBox("Backup saved.", MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("OverviewPage::BackUpNow_Click", ex);
                Frontend.ShowMessageBox($"Backup failed: {ex.Message}", MessageBoxImage.Error);
            }
        }

        // opening the Import file dialog from here would mean reaching into the Flags editor page; this goes to its tab
        private void ImportFlags_Click(object sender, RoutedEventArgs e) =>
            NavigationRequested?.Invoke(this, new ShellTarget(ShellSection.FastFlags, FastFlagsTab.Flags));

        private void RobloxLogs_Click(object sender, RoutedEventArgs e) => OpenFolder(RobloxLogsDirectory, "OverviewPage::RobloxLogs_Click");

        private void ZeroStrapLogs_Click(object sender, RoutedEventArgs e) => OpenFolder(Paths.Logs, "OverviewPage::ZeroStrapLogs_Click");

        private static void OpenFolder(string dir, string context)
        {
            try
            {
                if (Directory.Exists(dir))
                    Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                App.Logger.WriteException(context, ex);
            }
        }

        private sealed class ChangeRowVm
        {
            public ChangeRowVm(HomeChangeRow row)
            {
                When = row.When;
                Title = row.Title;
                Detail = row.Detail;
                Icon = Enum.TryParse<SymbolRegular>(row.IconKey, out var symbol) ? symbol : SymbolRegular.Info24;
            }

            public string When { get; }

            public string Title { get; }

            public string Detail { get; }

            public SymbolRegular Icon { get; }
        }

        private sealed class MostPlayedRow : INotifyPropertyChanged
        {
            private string _name;
            private Brush? _icon;

            public MostPlayedRow(HomeMostPlayed played)
            {
                PlaceId = played.PlaceId;
                Duration = HomeLogic.MostPlayedText(played);
                _name = HomeLogic.PlaceholderName(played.PlaceId);
            }

            public long PlaceId { get; }

            public string Duration { get; }

            public string Name => _name;

            public Brush? IconBrush => _icon;

            public void Apply(GameInfo info)
            {
                _name = info.Name;
                _icon = GameIcons.Get(info.IconUrl);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IconBrush)));
            }

            public event PropertyChangedEventHandler? PropertyChanged;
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
