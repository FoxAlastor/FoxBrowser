using System.Windows;
using System.Windows.Controls;
using FoxBrowser.Core;

namespace FoxBrowser.UI;

internal enum PasswordPromptChoice { NotNow, Save, Never }

internal static class PasswordPromptWindow
{
    public static PasswordPromptChoice Show(string origin, string username)
    {
        var choice = PasswordPromptChoice.NotNow;
        var owner = System.Windows.Application.Current?.MainWindow;
        var window = new Window
        {
            Title = "Зберегти пароль?", Width = 430, Height = 205, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
            Owner = owner, Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x15, 0x17, 0x1A)), Foreground = System.Windows.Media.Brushes.White
        };
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = $"Зберегти пароль для {origin}?", TextWrapping = TextWrapping.Wrap, FontSize = 15, Margin = new Thickness(0, 0, 0, 8) });
        if (!string.IsNullOrWhiteSpace(username)) panel.Children.Add(new TextBlock { Text = $"Логін: {username}", TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 14) });
        else panel.Children.Add(new TextBlock { Text = "Логін не визначено — його можна додати пізніше.", Margin = new Thickness(0, 0, 0, 14) });
        var buttons = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        System.Windows.Controls.Button MakeButton(string text, PasswordPromptChoice value)
        {
            var button = new System.Windows.Controls.Button { Content = text, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(5, 0, 0, 0) };
            button.Click += (_, _) => { choice = value; window.Close(); };
            return button;
        }
        buttons.Children.Add(MakeButton("Ніколи для цього сайту", PasswordPromptChoice.Never));
        buttons.Children.Add(MakeButton("Не зараз", PasswordPromptChoice.NotNow));
        buttons.Children.Add(MakeButton("Зберегти", PasswordPromptChoice.Save));
        panel.Children.Add(buttons); window.Content = panel;
        window.ShowDialog();
        return choice;
    }

    public static PasswordEntry? SelectAccount(IReadOnlyList<PasswordEntry> entries)
    {
        if (entries.Count == 0) return null;
        if (entries.Count == 1) return entries[0];
        var owner = System.Windows.Application.Current?.MainWindow;
        var window = new Window
        {
            Title = "Вибрати акаунт", Width = 420, Height = 330,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
            Owner = owner, Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x15, 0x17, 0x1A)), Foreground = System.Windows.Media.Brushes.White
        };
        var panel = new DockPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock { Text = "Виберіть логін для заповнення:", Margin = new Thickness(0, 0, 0, 8) });
        var list = new System.Windows.Controls.ListBox { ItemsSource = entries, DisplayMemberPath = nameof(PasswordEntry.Username), MinHeight = 170, Background = System.Windows.Media.Brushes.Black, Foreground = System.Windows.Media.Brushes.White };
        DockPanel.SetDock(list, Dock.Top); panel.Children.Add(list);
        var buttons = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        PasswordEntry? selected = null;
        var cancel = new System.Windows.Controls.Button { Content = "Скасувати", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 0) };
        cancel.Click += (_, _) => window.Close();
        var use = new System.Windows.Controls.Button { Content = "Заповнити", Padding = new Thickness(12, 5, 12, 5), IsDefault = true };
        use.Click += (_, _) => { selected = list.SelectedItem as PasswordEntry; if (selected is not null) window.Close(); };
        buttons.Children.Add(cancel); buttons.Children.Add(use); DockPanel.SetDock(buttons, Dock.Bottom); panel.Children.Add(buttons);
        window.Content = panel; window.ShowDialog(); return selected;
    }
}
