using System.Windows;
using System.Windows.Controls;

using ZeroStrap.UI.Elements.Settings.Pages;
using ZeroStrap.UI.ViewModels.Shell;

namespace ZeroStrap.UI.Elements.Shell.Pages
{
    /// <summary>Settings: a short list on the left (Launch, Integrations, Shortcuts, About) and the chosen page on the right.</summary>
    public partial class SettingsSectionPage : Page
    {
        public SettingsSectionPage(SettingsTab initialTab = SettingsTab.Launch)
        {
            InitializeComponent();

            // no journal: pages are rebuilt on every visit
            ItemHost.Navigated += (_, _) =>
            {
                while (ItemHost.CanGoBack)
                    ItemHost.RemoveBackEntry();
            };

            SelectTab(initialTab);
        }

        public void SelectTab(SettingsTab tab)
        {
            var item = tab switch
            {
                SettingsTab.Integrations => ItemIntegrations,
                SettingsTab.Shortcuts => ItemShortcuts,
                SettingsTab.About => ItemAbout,
                _ => ItemLaunch
            };

            if (item.IsChecked == true)
                return;

            item.IsChecked = true; // raises Item_Checked, which shows the page
        }

        private void Item_Checked(object sender, RoutedEventArgs e)
        {
            if (sender is not RadioButton { Tag: string tag } || !Enum.TryParse<SettingsTab>(tag, out var tab))
                return;

            Page page = tab switch
            {
                SettingsTab.Integrations => new IntegrationsPage(),
                SettingsTab.Shortcuts => new ShortcutsPage(),
                SettingsTab.About => new AboutPage(),
                _ => new BehaviourPage()
            };

            ItemHost.Navigate(page);
        }
    }
}
