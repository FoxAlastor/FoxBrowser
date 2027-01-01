using System.Windows;
using FoxBrowser.Core;

namespace FoxBrowser.UI;

public partial class PasswordSettingsPanel : System.Windows.Controls.UserControl
{
    private bool _loading;
    private AppSettings _settings = new();

    public PasswordSettingsPanel()
    {
        InitializeComponent();
    }

    public void Initialize(AppSettings settings)
    {
        _settings = settings;
        _loading = true;
        AskToSaveCheck.IsChecked = settings.AskToSavePasswords;
        _loading = false;
    }

    private void AskToSave_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || AskToSaveCheck is null) return;
        _settings = AppSettingsStore.Update(settings => settings.AskToSavePasswords = AskToSaveCheck.IsChecked == true);
    }

    private void Manage_Click(object sender, RoutedEventArgs e)
    {
        var window = new PasswordsWindow { Owner = Window.GetWindow(this) };
        window.ShowDialog();
    }
}
