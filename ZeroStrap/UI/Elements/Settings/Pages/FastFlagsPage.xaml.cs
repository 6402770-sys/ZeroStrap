using System.Windows;
using System.Windows.Threading;

using ZeroStrap.Enums.FlagPresets;
using ZeroStrap.UI.ViewModels.Settings;
using Wpf.Ui.Mvvm.Contracts;

namespace ZeroStrap.UI.Elements.Settings.Pages
{
    /// <summary>
    /// Interaction logic for FastFlagsPage.xaml
    /// </summary>
    public partial class FastFlagsPage
    {
        /// <summary>Which parts of the page are shown. The shell's Fast Flags section uses two instances, one per tab.</summary>
        public enum PageMode
        {
            /// <summary>Everything (the original single page, used by the legacy settings window).</summary>
            All,

            /// <summary>Zero FastFlags and imported collections.</summary>
            Collections,

            /// <summary>Engine presets and the advanced flag options.</summary>
            Engine
        }

        private bool _initialLoad = false;

        private FastFlagsViewModel _viewModel = null!;

        /// <summary>Raised when the editor entry is used while hosted in the shell; the Configure page owns the workspace.</summary>
        public event EventHandler? OpenEditorRequested;

        public FastFlagsPage() : this(PageMode.All)
        {
        }

        public FastFlagsPage(PageMode mode)
        {
            SetupViewModel();
            InitializeComponent();
            ApplyMode(mode);
            UpdateConfiguredCount();
        }

        private void ApplyMode(PageMode mode)
        {
            if (mode == PageMode.All)
                return;

            // the editor lives on its own tab in the shell; the page keeps only its own section(s)
            OpenEditorButton.Visibility = Visibility.Collapsed;

            bool collections = mode == PageMode.Collections;
            CollectionsSection.Visibility = collections ? Visibility.Visible : Visibility.Collapsed;
            EngineSection.Visibility = collections ? Visibility.Collapsed : Visibility.Visible;
            AdvancedSection.Visibility = collections ? Visibility.Collapsed : Visibility.Visible;

            // the first title sits at the top of the tab: no section gap above it
            if (collections)
                CollectionsTitle.Margin = new Thickness(0);
            else
            {
                // the tab is already named "Engine settings": drop the duplicate heading, keep the description
                EngineTitle.Visibility = Visibility.Collapsed;
                EngineDescription.Margin = new Thickness(0, 0, 0, 14);
            }
        }

        private void SetupViewModel()
        {
            _viewModel = new FastFlagsViewModel();

            _viewModel.OpenFlagEditorEvent += OpenFlagEditor;
            _viewModel.RequestPageReloadEvent += (_, _) => SetupViewModel();

            DataContext = _viewModel;
            UpdateConfiguredCount();
        }

        /// <summary>Re-reads everything from the flag store (after the editor closed) and puts focus back on the editor entry.</summary>
        public void Reload()
        {
            SetupViewModel();
            RefreshCollections();
            Dispatcher.BeginInvoke(() => OpenEditorButton.Focus(), DispatcherPriority.Input);
        }

        private void UpdateConfiguredCount()
        {
            // the XAML-created element does not exist yet when SetupViewModel runs from the constructor
            if (ConfiguredCountText is null)
                return;

            try
            {
                ConfiguredCountText.Text = $"{App.FastFlags.Prop.Count} configured";
            }
            catch
            {
                ConfiguredCountText.Text = "";
            }
        }

        private void OpenFlagEditor(object? sender, EventArgs e)
        {
            if (Window.GetWindow(this) is INavigationWindow window)
                window.Navigate(typeof(FastFlagEditorPage));
            else if (OpenEditorRequested is not null)
                OpenEditorRequested(this, EventArgs.Empty); // hosted in the Obsidian shell
            else
                NavigationService?.Navigate(new FastFlagEditorPage());
        }

        private void MsaaReset_Click(object sender, RoutedEventArgs e) => MsaaList.SelectedItem = MSAAMode.Default;

        private void TextureReset_Click(object sender, RoutedEventArgs e) => TextureList.SelectedItem = TextureQuality.Default;

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            // refresh datacontext on page load to synchronize with editor page

            RefreshCollections();

            if (!_initialLoad)
            {
                _initialLoad = true;
                return;
            }

            SetupViewModel();
        }
    }
}
