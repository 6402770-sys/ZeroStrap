using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ZeroStrap.UI.ViewModels.Shell
{
    /// <summary>A section plus, for Fast Flags and Settings, which tab or item to open.</summary>
    public readonly record struct ShellTarget(ShellSection Section, FastFlagsTab FlagsTab = FastFlagsTab.Flags, SettingsTab SettingsTab = SettingsTab.Launch);

    public enum ShellSection
    {
        Overview,
        FastFlags,
        GameProfiles,
        ModsStudio,
        MacroStudio,
        Appearance,
        System,
        Settings
    }

    /// <summary>Tabs of the Fast Flags section, addressed by name rather than position.</summary>
    public enum FastFlagsTab
    {
        Flags,
        Collections,
        Engine,
        Catalog
    }

    /// <summary>Items of the Settings section's left list.</summary>
    public enum SettingsTab
    {
        Launch,
        Integrations,
        Shortcuts,
        About
    }

    public partial class ShellViewModel : ObservableObject
    {
        [ObservableProperty]
        private ShellSection _currentSection = ShellSection.Overview;

        [ObservableProperty]
        private string _searchText = string.Empty;

        public event EventHandler? RequestCloseWindowEvent;

        public IRelayCommand CloseWindowCommand => new RelayCommand(() => RequestCloseWindowEvent?.Invoke(this, EventArgs.Empty));
        public IRelayCommand OpenAboutCommand => new RelayCommand(OpenAbout);

        private void OpenAbout()
        {
            new UI.Elements.About.MainWindow().ShowDialog();
        }
    }
}
