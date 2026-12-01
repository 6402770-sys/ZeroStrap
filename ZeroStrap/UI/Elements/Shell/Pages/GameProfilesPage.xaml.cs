using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

using Microsoft.Win32;

using CommunityToolkit.Mvvm.ComponentModel;

using ZeroStrap.FastFlagCollections;
using ZeroStrap.FastFlags;
using ZeroStrap.GameProfiles;
using ZeroStrap.Macros;
using ZeroStrap.UI.Elements.Dialogs;
using ZeroStrap.Utility;

namespace ZeroStrap.UI.Elements.Shell.Pages
{
    /// <summary>
    /// Game profiles: extra Fast Flags and a macro choice per game. Changes save by themselves a moment after the last edit
    /// (like Macro Studio) and when you leave the page, a flag row, a toggle or a dialog commits at once.
    /// </summary>
    public partial class GameProfilesPage : Page
    {
        private const string LOG_IDENT = "GameProfilesPage";

        private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(400);

        private readonly GameProfileStore _store = GameProfileStore.Default();
        private readonly List<GameProfile> _profiles;
        private readonly ObservableCollection<ProfileRowVm> _rows = new();
        private readonly ObservableCollection<FlagRowVm> _flagRows = new();
        private readonly ObservableCollection<MacroRowVm> _macroRows = new();
        private readonly DispatcherTimer _saveTimer;

        private static readonly object HeaderTag = new();

        private static IReadOnlyList<ImportedCollection> UserCollections
        {
            get
            {
                try
                {
                    return App.FastFlagCollections.Prop.Collections;
                }
                catch
                {
                    return Array.Empty<ImportedCollection>();
                }
            }
        }

        private ComboBoxItem? _missingItem;
        private HashSet<string>? _knownMacroIds;
        private GameProfile? _editing;
        private bool _loadingEditor;
        private bool _dirty;
        private bool _saveFailureShown;
        private Window? _window;

        public GameProfilesPage()
        {
            InitializeComponent();

            _profiles = _store.LoadAll();
            _knownMacroIds = LoadMacros().Select(m => m.Id).ToHashSet(StringComparer.Ordinal);

            _saveTimer = new DispatcherTimer { Interval = SaveDelay };
            _saveTimer.Tick += (_, _) => FlushSave();

            ProfileList.ItemsSource = _rows;
            FlagList.ItemsSource = _flagRows;
            MacroList.ItemsSource = _macroRows;

            CollectionCombo.Items.Add(new ComboBoxItem { Content = "None", Tag = null });

            foreach (var collection in ZeroCollectionCatalog.All)
                CollectionCombo.Items.Add(new ComboBoxItem { Content = collection.Name, Tag = collection.Id });

            if (UserCollections.Count > 0)
            {
                // a header that cannot be picked, then the user's own collections
                CollectionCombo.Items.Add(new ComboBoxItem { Content = "Your collections", Tag = HeaderTag, IsEnabled = false, FontWeight = FontWeights.SemiBold });

                foreach (var collection in UserCollections)
                    CollectionCombo.Items.Add(new ComboBoxItem { Content = collection.Name, Tag = ProfileCollectionIds.ForUser(collection.Id) });
            }

            foreach (var profile in _profiles)
                _rows.Add(NewRow(profile));

            UpdateEmptyState();

            Loaded += (_, _) =>
            {
                _window = Window.GetWindow(this);

                if (_window is not null)
                    _window.Closing += Window_Closing;
            };

            Unloaded += (_, _) =>
            {
                if (_window is not null)
                    _window.Closing -= Window_Closing;

                FlushSave();
            };
        }

        // ============================== LIST ==============================

        private ProfileRowVm NewRow(GameProfile profile) => new(profile, () => _knownMacroIds);

        private void UpdateEmptyState()
        {
            EmptyState.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            FooterNote.Visibility = _rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private static ProfileRowVm? RowOf(object sender) => (sender as FrameworkElement)?.DataContext as ProfileRowVm;

        private void OpenProfile_Click(object sender, RoutedEventArgs e)
        {
            if (RowOf(sender) is { } row)
                BeginEdit(row.Profile);
        }

        private void RowToggle_Click(object sender, RoutedEventArgs e)
        {
            if (RowOf(sender) is not { } row || sender is not System.Windows.Controls.Primitives.ToggleButton toggle)
                return;

            row.Profile.Enabled = toggle.IsChecked == true;
            row.Refresh();
            MarkDirty();
        }

        private void AddGame_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new AddGameDialog(_profiles) { Owner = Window.GetWindow(this) };
            dialog.ShowDialog();

            if (dialog.Result is not { } game)
                return;

            // a game that already has a profile just opens it
            var existing = _profiles.FirstOrDefault(p => (game.UniverseId > 0 && p.UniverseId == game.UniverseId) || p.HasPlace(game.PlaceId));

            if (existing is not null)
            {
                if (!existing.HasPlace(game.PlaceId))
                {
                    existing.PlaceIds.Add(game.PlaceId);
                    MarkDirty();
                }

                BeginEdit(existing);
                return;
            }

            var profile = new GameProfile
            {
                Name = game.Name,
                UniverseId = game.UniverseId,
                IconUrl = game.IconUrl
            };

            profile.PlaceIds.Add(game.PlaceId);

            if (game.RootPlaceId > 0 && game.RootPlaceId != game.PlaceId)
                profile.PlaceIds.Add(game.RootPlaceId);

            _profiles.Add(profile);
            _rows.Add(NewRow(profile));
            UpdateEmptyState();

            // a new profile is written right away so it exists even if the window is closed next
            FlushSave(force: true);

            BeginEdit(profile);
        }

        // ============================== EDITOR ==============================

        private void BeginEdit(GameProfile profile)
        {
            _loadingEditor = true;

            try
            {
                _editing = profile;

                EditorName.Text = profile.Name;
                EditorName.ToolTip = profile.Name;
                EditorIcon.Background = GameIcons.Get(profile.IconUrl);

                RemoveMissingItem();

                ComboBoxItem? item = null;

                if (!string.IsNullOrEmpty(profile.CollectionId))
                {
                    // an old unprefixed id of one of the user's collections is read as that collection
                    string tag = ProfileCollectionIds.FindUser(profile.CollectionId, UserCollections) is { } user
                        ? ProfileCollectionIds.ForUser(user.Id)
                        : profile.CollectionId;

                    item = CollectionCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.IsEnabled && Equals(i.Tag, tag));

                    if (item is null)
                    {
                        // the collection is gone: keep what the profile has until the user picks something else
                        item = new ComboBoxItem { Content = "Missing collection", Tag = profile.CollectionId };
                        CollectionCombo.Items.Add(item);
                        _missingItem = item;
                    }
                }

                CollectionCombo.SelectedItem = item ?? CollectionCombo.Items[0];

                _flagRows.Clear();

                foreach (var flag in profile.ExtraFlags)
                    _flagRows.Add(new FlagRowVm(flag, FlagChanged));

                _macroRows.Clear();

                var macros = LoadMacros();

                foreach (var macro in macros)
                    _macroRows.Add(new MacroRowVm(macro, profile.MacroIds.Contains(macro.Id), SetMacroSelected));

                NoMacrosText.Visibility = macros.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

                UsualMacrosRadio.IsChecked = profile.MacroMode == GameProfileMacroMode.Usual;
                OnlyMacrosRadio.IsChecked = profile.MacroMode == GameProfileMacroMode.Only;
                SetMacroListEnabled(profile.MacroMode == GameProfileMacroMode.Only);

                EditorSummary.Text = ProfileSummary.Describe(profile, _knownMacroIds, UserCollections);

                ListPanel.Visibility = Visibility.Collapsed;
                EditorPanel.Visibility = Visibility.Visible;
                Scroller.ScrollToTop();
            }
            finally
            {
                _loadingEditor = false;
            }
        }

        private void Back_Click(object sender, RoutedEventArgs e)
        {
            FlushSave();

            foreach (var row in _rows)
                row.Refresh();

            _editing = null;
            EditorPanel.Visibility = Visibility.Collapsed;
            ListPanel.Visibility = Visibility.Visible;
            Scroller.ScrollToTop();
        }

        private void RemoveProfile_Click(object sender, RoutedEventArgs e)
        {
            if (_editing is not { } profile)
                return;

            var answer = Frontend.ShowMessageBox($"Remove the profile for \"{profile.Name}\"? Its extra flags and macro choice will be deleted.", MessageBoxImage.Warning, MessageBoxButton.YesNo);

            if (answer != MessageBoxResult.Yes)
                return;

            _profiles.Remove(profile);

            var row = _rows.FirstOrDefault(r => ReferenceEquals(r.Profile, profile));

            if (row is not null)
                _rows.Remove(row);

            _editing = null;
            UpdateEmptyState();
            FlushSave(force: true);

            EditorPanel.Visibility = Visibility.Collapsed;
            ListPanel.Visibility = Visibility.Visible;
            Scroller.ScrollToTop();
        }

        private void CollectionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loadingEditor || _editing is null || CollectionCombo.SelectedItem is not ComboBoxItem item)
                return;

            _editing.CollectionId = item.Tag as string;

            if (!ReferenceEquals(item, _missingItem))
            {
                // leaving the "Missing collection" state for good
                _loadingEditor = true;

                try
                {
                    RemoveMissingItem();
                }
                finally
                {
                    _loadingEditor = false;
                }
            }

            Changed();
        }

        private void RemoveMissingItem()
        {
            if (_missingItem is null)
                return;

            CollectionCombo.Items.Remove(_missingItem);
            _missingItem = null;
        }

        // ============================== FLAG FILES ==============================

        private void ExportFlags_Click(object sender, RoutedEventArgs e)
        {
            if (_editing is not { } profile)
                return;

            string name = string.IsNullOrWhiteSpace(profile.Name) ? "game" : profile.Name;

            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');

            var dialog = new SaveFileDialog
            {
                Filter = "JSON (*.json)|*.json",
                FileName = $"{name}-flags.json",
                DefaultExt = ".json",
                AddExtension = true
            };

            if (dialog.ShowDialog(Window.GetWindow(this)) != true)
                return;

            try
            {
                var flags = profile.ExtraFlags
                    .Where(f => f is not null && !string.IsNullOrWhiteSpace(f.Name))
                    .Select(f => new KeyValuePair<string, string>(f.Name, f.Value ?? ""))
                    .ToList();

                File.WriteAllText(dialog.FileName, FlagJsonFile.Serialize(flags), new UTF8Encoding(false));
                Frontend.ShowMessageBox($"Exported {flags.Count} flags.", MessageBoxImage.Information);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Frontend.ShowMessageBox($"Couldn't export the flags: {ex.Message}", MessageBoxImage.Error);
            }
        }

        private void ImportFlags_Click(object sender, RoutedEventArgs e)
        {
            if (_editing is not { } profile)
                return;

            var dialog = new OpenFileDialog { Filter = "JSON (*.json)|*.json", CheckFileExists = true };

            if (dialog.ShowDialog(Window.GetWindow(this)) != true)
                return;

            string text;

            try
            {
                text = File.ReadAllText(dialog.FileName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Frontend.ShowMessageBox($"Couldn't read that file: {ex.Message}", MessageBoxImage.Error);
                return;
            }

            var parsed = FlagJsonFile.Parse(text);
            var skipped = new List<string>(parsed.Errors);
            int imported = 0;

            foreach (var (name, value) in parsed.Flags)
            {
                if (!FastFlagRules.ValidateName(name).IsValid)
                {
                    skipped.Add(name);
                    continue;
                }

                var existing = profile.ExtraFlags.FirstOrDefault(f => f is not null && f.Name == name);

                if (existing is not null)
                    existing.Value = value;
                else
                    profile.ExtraFlags.Add(new ProfileFlag(name, value));

                imported++;
            }

            // rebuild the rows from the profile
            _flagRows.Clear();

            foreach (var flag in profile.ExtraFlags)
                _flagRows.Add(new FlagRowVm(flag, FlagChanged));

            Changed();

            if (imported > 0)
                FlushSave();

            string message = $"Imported {imported} flags.";

            if (skipped.Count > 0)
            {
                string list = string.Join(", ", skipped.Take(10));
                message += $" Skipped {skipped.Count}: {list}" + (skipped.Count > 10 ? ", ..." : "");
            }

            Frontend.ShowMessageBox(message, skipped.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
        }

        private void AddFlag_Click(object sender, RoutedEventArgs e)
        {
            if (_editing is null)
                return;

            var flag = new ProfileFlag();
            _editing.ExtraFlags.Add(flag);

            var row = new FlagRowVm(flag, FlagChanged);
            _flagRows.Add(row);

            // a blank row has nothing to save yet; the first keystroke marks the profile changed
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                FlagList.UpdateLayout();

                if (FlagList.ItemContainerGenerator.ContainerFromIndex(_flagRows.Count - 1) is DependencyObject container
                    && FindChild<TextBox>(container) is { } box)
                    box.Focus();
            }));
        }

        private void RemoveFlag_Click(object sender, RoutedEventArgs e)
        {
            if (_editing is null || (sender as FrameworkElement)?.DataContext is not FlagRowVm row)
                return;

            _editing.ExtraFlags.Remove(row.Flag);
            _flagRows.Remove(row);
            Changed();
        }

        private void FlagChanged() => Changed();

        private void MacroMode_Checked(object sender, RoutedEventArgs e)
        {
            if (_loadingEditor || _editing is null)
                return;

            _editing.MacroMode = OnlyMacrosRadio.IsChecked == true ? GameProfileMacroMode.Only : GameProfileMacroMode.Usual;
            SetMacroListEnabled(_editing.MacroMode == GameProfileMacroMode.Only);
            Changed();
        }

        // The checklist only matters in "Only these macros" mode: otherwise it is dimmed and cannot be clicked.
        private void SetMacroListEnabled(bool enabled)
        {
            MacroList.IsEnabled = enabled;
            MacroChoice.Opacity = enabled ? 1 : 0.45;
        }

        private void SetMacroSelected(string macroId, bool selected)
        {
            if (_loadingEditor || _editing is null)
                return;

            if (selected && !_editing.MacroIds.Contains(macroId))
                _editing.MacroIds.Add(macroId);
            else if (!selected)
                _editing.MacroIds.Remove(macroId);

            Changed();
        }

        // An edit in the editor: refresh the summary and schedule the save.
        private void Changed()
        {
            if (_loadingEditor || _editing is null)
                return;

            EditorSummary.Text = ProfileSummary.Describe(_editing, _knownMacroIds, UserCollections);
            MarkDirty();
        }

        // ============================== SAVING ==============================

        private void MarkDirty()
        {
            _dirty = true;
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e) => FlushSave();

        private void FlushSave(bool force = false)
        {
            _saveTimer.Stop();

            if (!_dirty && !force)
                return;

            _dirty = false;

            if (_store.Save(_profiles))
                return;

            App.Logger.WriteLine(LOG_IDENT, "Could not save the profiles");

            if (!_saveFailureShown)
            {
                _saveFailureShown = true;
                Frontend.ShowMessageBox("Couldn't save your game profiles. See the log for details.", MessageBoxImage.Warning);
            }
        }

        // ============================== HELPERS ==============================

        private List<Macro> LoadMacros()
        {
            try
            {
                return new MacroStore(Paths.Macros).LoadAll();
            }
            catch (Exception ex)
            {
                App.Logger.WriteException(LOG_IDENT, ex);
                return new List<Macro>();
            }
        }

        private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);

                if (child is T match)
                    return match;

                if (FindChild<T>(child) is { } deeper)
                    return deeper;
            }

            return null;
        }

        // ============================== ROW MODELS ==============================

        internal sealed class ProfileRowVm : ObservableObject
        {
            private readonly Func<HashSet<string>?> _known;

            public ProfileRowVm(GameProfile profile, Func<HashSet<string>?> known)
            {
                Profile = profile;
                _known = known;
            }

            public GameProfile Profile { get; }

            public string Name => string.IsNullOrWhiteSpace(Profile.Name) ? "Unnamed game" : Profile.Name;

            public string Summary => ProfileSummary.Describe(Profile, _known(), UserCollections);

            public bool Enabled => Profile.Enabled;

            public Brush? IconBrush => GameIcons.Get(Profile.IconUrl);

            public void Refresh()
            {
                OnPropertyChanged(nameof(Name));
                OnPropertyChanged(nameof(Summary));
                OnPropertyChanged(nameof(Enabled));
            }
        }

        internal sealed class FlagRowVm : ObservableObject
        {
            private readonly Action _changed;
            private string _error = "";

            public FlagRowVm(ProfileFlag flag, Action changed)
            {
                Flag = flag;
                _changed = changed;
                _error = Validate(flag.Name);
            }

            public ProfileFlag Flag { get; }

            public string Name
            {
                get => Flag.Name;
                set
                {
                    if (Flag.Name == (value ?? "").Trim())
                        return;

                    // a flag name has no spaces, so the model keeps it trimmed while the box shows what was typed
                    Flag.Name = (value ?? "").Trim();
                    Error = Validate(Flag.Name);
                    OnPropertyChanged();
                    _changed();
                }
            }

            public string Value
            {
                get => Flag.Value;
                set
                {
                    if (Flag.Value == value)
                        return;

                    Flag.Value = value ?? "";
                    OnPropertyChanged();
                    _changed();
                }
            }

            public string Error
            {
                get => _error;
                private set
                {
                    if (SetProperty(ref _error, value))
                        OnPropertyChanged(nameof(ErrorVisibility));
                }
            }

            public Visibility ErrorVisibility => string.IsNullOrEmpty(_error) ? Visibility.Collapsed : Visibility.Visible;

            private static string Validate(string name) =>
                string.IsNullOrWhiteSpace(name) ? "" : FastFlagRules.ValidateName(name) is { IsValid: false } result ? result.Error ?? "" : "";
        }

        internal sealed class MacroRowVm : ObservableObject
        {
            private readonly Action<string, bool> _selected;
            private bool _isSelected;

            public MacroRowVm(Macro macro, bool selected, Action<string, bool> onSelected)
            {
                Macro = macro;
                _isSelected = selected;
                _selected = onSelected;
            }

            public Macro Macro { get; }

            public string Name => string.IsNullOrWhiteSpace(Macro.Name) ? "Untitled macro" : Macro.Name;

            public string Shortcut => string.IsNullOrWhiteSpace(Macro.Hotkey) ? "No shortcut" : Macro.Hotkey!;

            public bool Selected
            {
                get => _isSelected;
                set
                {
                    if (SetProperty(ref _isSelected, value))
                        _selected(Macro.Id, value);
                }
            }
        }
    }

    /// <summary>Game icons for the rows: one shared brush per URL, loaded in the background by WPF.</summary>
    internal static class GameIcons
    {
        private static readonly Dictionary<string, Brush?> Cache = new(StringComparer.Ordinal);

        /// <summary>The icon as a brush, or null (the caller shows a neutral square). Never throws.</summary>
        public static Brush? Get(string? url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return null;

            if (Cache.TryGetValue(url, out var cached))
                return cached;

            Brush? brush = null;

            try
            {
                if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
                {
                    var image = new BitmapImage();
                    image.BeginInit();
                    image.UriSource = uri;
                    image.DecodePixelWidth = 96;
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.EndInit();

                    brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
                }
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine("GameIcons::Get", ex.Message);
            }

            Cache[url] = brush;
            return brush;
        }
    }
}
