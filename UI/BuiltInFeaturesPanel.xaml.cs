using System.Windows;
using FoxBrowser.Core;

namespace FoxBrowser.UI;

public partial class BuiltInFeaturesPanel : System.Windows.Controls.UserControl
{
    private AppSettings _settings = new();
    private TabManager? _tabManager;
    private bool _loading;

    public BuiltInFeaturesPanel()
    {
        InitializeComponent();
    }

    public void Initialize(AppSettings settings, TabManager? tabManager)
    {
        _settings = settings;
        _tabManager = tabManager;
        _loading = true;
        YouTubeNonStopCheck.IsChecked = settings.YouTubeNonStopEnabled;
        _loading = false;
    }

    private async void YouTubeNonStop_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || YouTubeNonStopCheck is null) return;
        var enabled = YouTubeNonStopCheck.IsChecked == true;
        _settings = AppSettingsStore.Update(settings => settings.YouTubeNonStopEnabled = enabled);
        if (_tabManager is not null)
            await _tabManager.SetYouTubeNonStopEnabledAsync(enabled);
    }
}
