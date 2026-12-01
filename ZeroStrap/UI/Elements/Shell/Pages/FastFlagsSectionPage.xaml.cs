using System.Windows;
using System.Windows.Controls;

using ZeroStrap.UI.Elements.Settings.Pages;
using ZeroStrap.UI.Utility;
using ZeroStrap.UI.ViewModels.Shell;

namespace ZeroStrap.UI.Elements.Shell.Pages
{
    /// <summary>Fast Flags: the flag editor, collections, engine settings and the flag catalog, one tab each.</summary>
    public partial class FastFlagsSectionPage : Page
    {
        public FastFlagsSectionPage(FastFlagsTab initialTab = FastFlagsTab.Flags)
        {
            InitializeComponent();
            SelectTab(initialTab);
        }

        public FastFlagsTab CurrentTab =>
            ReferenceEquals(FlagsTabs.SelectedItem, TabCollections) ? FastFlagsTab.Collections
            : ReferenceEquals(FlagsTabs.SelectedItem, TabEngine) ? FastFlagsTab.Engine
            : ReferenceEquals(FlagsTabs.SelectedItem, TabCatalog) ? FastFlagsTab.Catalog
            : FastFlagsTab.Flags;

        public void SelectTab(FastFlagsTab tab)
        {
            FlagsTabs.SelectedItem = tab switch
            {
                FastFlagsTab.Collections => TabCollections,
                FastFlagsTab.Engine => TabEngine,
                FastFlagsTab.Catalog => TabCatalog,
                _ => TabFlags
            };
        }

        private void FlagsTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // SelectionChanged bubbles up from combo boxes inside the hosted pages; only react to the tabs.
            if (!ReferenceEquals(e.OriginalSource, FlagsTabs) || !IsLoaded)
                return;

            if (FlagsTabs.SelectedContent is UIElement content)
                Motion.FadeRise(content, 0, 8, 300);
        }

        private static void NavigateOnce(object sender, Func<Page> create)
        {
            if (sender is Frame { Content: null } frame)
                frame.Navigate(create());
        }

        private void FlagsHost_Loaded(object sender, RoutedEventArgs e) => NavigateOnce(sender, () =>
        {
            var editor = new FastFlagEditorPage();
            editor.UseHostedLayout();
            return editor;
        });

        private void CollectionsHost_Loaded(object sender, RoutedEventArgs e) =>
            NavigateOnce(sender, () => new FastFlagsPage(FastFlagsPage.PageMode.Collections));

        private void EngineHost_Loaded(object sender, RoutedEventArgs e) =>
            NavigateOnce(sender, () => new FastFlagsPage(FastFlagsPage.PageMode.Engine));
    }
}
