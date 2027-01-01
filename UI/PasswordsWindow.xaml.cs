using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using FoxBrowser.Core;
using FoxBrowser.Native;

namespace FoxBrowser.UI;

public partial class PasswordsWindow : Window
{
    private readonly PasswordStore _store = new();
    private readonly ObservableCollection<PasswordRow> _rows = new();
    private long _clipboardWriteVersion;

    public PasswordsWindow()
    {
        InitializeComponent();
        SourceInitialized += Window_SourceInitialized;
        SavedItems.ItemsSource = _rows;
        Loaded += (_, _) => RefreshData();
    }

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        Win32Interop.ApplyDarkTitleBar(hwnd, true);
        Win32Interop.SetWindowCaptionColor(hwnd, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF);
        Win32Interop.SetWindowClassBackground(hwnd, 0x15, 0x17, 0x1A);
        var source = HwndSource.FromHwnd(hwnd);
        if (source?.CompositionTarget is not null)
            source.CompositionTarget.BackgroundColor = System.Windows.Media.Color.FromRgb(0x15, 0x17, 0x1A);
    }

    private void RefreshData()
    {
        try
        {
            var snapshot = _store.GetSnapshot();
            _rows.Clear();
            foreach (var entry in snapshot.Entries.OrderBy(x => x.Origin).ThenBy(x => x.Username))
                _rows.Add(new PasswordRow(entry));
            ExceptionsList.ItemsSource = snapshot.ExcludedDomains.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
            StatusText.Text = $"Збережено записів: {_rows.Count}; винятків: {snapshot.ExcludedDomains.Count}.";
        }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
            System.Windows.MessageBox.Show(this, ex.Message, "Сховище паролів", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void Show_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as System.Windows.Controls.Button)?.Tag is not PasswordRow row) return;
        if (row.IsPasswordVisible)
        {
            row.IsPasswordVisible = false;
            if (sender is System.Windows.Controls.Button hideButton) hideButton.Content = "Показати";
            return;
        }

        if (!await ConfirmPasswordActionAsync("показати збережений пароль")) return;
        row.IsPasswordVisible = true;
        if (sender is System.Windows.Controls.Button showButton) showButton.Content = "Сховати";
    }

    private void CopyUsername_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as System.Windows.Controls.Button)?.Tag is not PasswordRow row) return;
        if (SetClipboard(row.Entry.Username))
            StatusText.Text = "Логін скопійовано.";
    }

    private async void CopyPassword_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as System.Windows.Controls.Button)?.Tag is not PasswordRow row) return;
        if (!await ConfirmPasswordActionAsync("скопіювати збережений пароль")) return;

        try
        {
            var password = row.Entry.Password;
            if (string.IsNullOrEmpty(password))
            {
                StatusText.Text = "У записі немає пароля для копіювання.";
                return;
            }

            var clipboardData = new Windows.ApplicationModel.DataTransfer.DataPackage();
            clipboardData.SetText(password);
            var clipboardOptions = new Windows.ApplicationModel.DataTransfer.ClipboardContentOptions
            {
                IsAllowedInHistory = false,
                IsRoamable = false
            };
            if (!Windows.ApplicationModel.DataTransfer.Clipboard.SetContentWithOptions(clipboardData, clipboardOptions))
            {
                StatusText.Text = "Windows не підтвердила запис пароля в буфер обміну.";
                return;
            }
            if (!System.Windows.Clipboard.ContainsText(System.Windows.TextDataFormat.UnicodeText)
                || !string.Equals(System.Windows.Clipboard.GetText(System.Windows.TextDataFormat.UnicodeText), password, StringComparison.Ordinal))
            {
                StatusText.Text = "Windows не підтвердив запис пароля в буфер обміну.";
                return;
            }

            var writeVersion = Interlocked.Increment(ref _clipboardWriteVersion);
            StatusText.Text = "Пароль скопійовано; його не буде додано до історії Win+V і буфер буде очищено через 30 секунд, якщо вміст не зміниться.";
            await Task.Delay(TimeSpan.FromSeconds(30));
            if (writeVersion != Interlocked.Read(ref _clipboardWriteVersion)) return;
            for (var attempt = 0; attempt < 4; attempt++)
            {
                if (writeVersion != Interlocked.Read(ref _clipboardWriteVersion)) return;
                try
                {
                    if (!System.Windows.Clipboard.ContainsText(System.Windows.TextDataFormat.UnicodeText)
                        || !string.Equals(System.Windows.Clipboard.GetText(System.Windows.TextDataFormat.UnicodeText), password, StringComparison.Ordinal))
                        return;
                    System.Windows.Clipboard.Clear();
                    return;
                }
                catch (System.Runtime.InteropServices.ExternalException)
                {
                    if (attempt == 3)
                    {
                        StatusText.Text = "Пароль скопійовано, але Windows тимчасово не дозволила очистити буфер обміну.";
                        return;
                    }
                    await Task.Delay(TimeSpan.FromMilliseconds(250));
                }
            }
        }
        catch (Exception ex) { StatusText.Text = $"Не вдалося скопіювати пароль: {ex.Message}"; }
    }

    private bool SetClipboard(string value)
    {
        try
        {
            System.Windows.Clipboard.SetDataObject(value, true);
            var copied = System.Windows.Clipboard.ContainsText()
                && string.Equals(System.Windows.Clipboard.GetText(), value, StringComparison.Ordinal);
            if (!copied) StatusText.Text = "Windows не підтвердив запис у буфер обміну.";
            return copied;
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Не вдалося скопіювати: {ex.Message}";
            return false;
        }
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as System.Windows.Controls.Button)?.Tag is not PasswordRow row) return;
        var editor = new PasswordEntryEditorWindow(row.Entry, () => ConfirmPasswordActionAsync("зберегти зміни пароля")) { Owner = this };
        if (editor.ShowDialog() != true) return;
        try
        {
            _store.UpdateEntry(row.Entry, editor.Username, editor.Password);
            RefreshData();
        }
        catch (Exception ex) { ShowError(ex); }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as System.Windows.Controls.Button)?.Tag is not PasswordRow row) return;
        var answer = System.Windows.MessageBox.Show(this,
            $"Видалити запис для {row.Entry.Origin}?", "Видалити пароль",
            MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;
        try { _store.DeleteEntry(row.Entry); RefreshData(); }
        catch (Exception ex) { ShowError(ex); }
    }

    private void AddException_Click(object sender, RoutedEventArgs e)
    {
        var input = PromptWindow.Show(this, "Додати домен-виняток", "Адреса або домен:");
        if (input is null) return;
        try { _store.AddExcludedDomain(input); RefreshData(); }
        catch (Exception ex) { ShowError(ex); }
    }

    private void RemoveException_Click(object sender, RoutedEventArgs e)
    {
        if (ExceptionsList.SelectedItem is not string domain) return;
        try { _store.RemoveExcludedDomain(domain); RefreshData(); }
        catch (Exception ex) { ShowError(ex); }
    }

    private void ExceptionsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RemoveExceptionButton.IsEnabled = ExceptionsList.SelectedItem is string;
    }

    private void ShowError(Exception ex) => System.Windows.MessageBox.Show(this, ex.Message, "Паролі", MessageBoxButton.OK, MessageBoxImage.Error);

    private async Task<bool> ConfirmPasswordActionAsync(string action)
    {
        var result = await PasswordReauthentication.VerifyAsync(this, action);
        if (!result.Verified) StatusText.Text = result.Message;
        return result.Verified;
    }

    private sealed class PasswordRow : INotifyPropertyChanged
    {
        public PasswordEntry Entry { get; }
        public string Origin => Entry.Origin;
        public string Username => string.IsNullOrEmpty(Entry.Username) ? "(логін не збережено)" : Entry.Username;
        public string PasswordDisplay => IsPasswordVisible ? Entry.Password : new string('●', Math.Clamp(Entry.Password.Length, 8, 24));
        private bool _isPasswordVisible;
        public bool IsPasswordVisible
        {
            get => _isPasswordVisible;
            set { _isPasswordVisible = value; OnPropertyChanged(); OnPropertyChanged(nameof(PasswordDisplay)); }
        }
        public PasswordRow(PasswordEntry entry) => Entry = entry;
        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

internal sealed class PasswordEntryEditorWindow : Window
{
    private readonly Func<Task<bool>> _authorizeSave;
    private readonly System.Windows.Controls.TextBox _usernameBox = new() { MinWidth = 300, Margin = new Thickness(0, 4, 0, 12), Background = System.Windows.Media.Brushes.Black, Foreground = System.Windows.Media.Brushes.White };
    private readonly System.Windows.Controls.PasswordBox _passwordBox = new() { MinWidth = 300, Margin = new Thickness(0, 4, 0, 12), Background = System.Windows.Media.Brushes.Black, Foreground = System.Windows.Media.Brushes.White };
    public string Username => _usernameBox.Text;
    public string Password => _passwordBox.Password;

    public PasswordEntryEditorWindow(PasswordEntry entry, Func<Task<bool>> authorizeSave)
    {
        _authorizeSave = authorizeSave;
        Title = "Змінити збережений пароль"; Width = 420; Height = 250; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x15, 0x17, 0x1A)); Foreground = System.Windows.Media.Brushes.White;
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = entry.Origin });
        panel.Children.Add(new TextBlock { Text = "Логін" }); _usernameBox.Text = entry.Username; panel.Children.Add(_usernameBox);
        panel.Children.Add(new TextBlock { Text = "Пароль" }); _passwordBox.Password = entry.Password; panel.Children.Add(_passwordBox);
        var buttons = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        var cancel = new System.Windows.Controls.Button { Content = "Скасувати", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 0) };
        cancel.Click += (_, _) => { DialogResult = false; };
        var save = new System.Windows.Controls.Button { Content = "Зберегти", Padding = new Thickness(12, 5, 12, 5) };
        save.Click += async (_, _) =>
        {
            save.IsEnabled = false;
            try
            {
                if (await _authorizeSave()) DialogResult = true;
            }
            finally { save.IsEnabled = true; }
        };
        buttons.Children.Add(cancel); buttons.Children.Add(save); panel.Children.Add(buttons); Content = panel;
    }
}

internal static class PromptWindow
{
    public static string? Show(Window owner, string title, string label)
    {
        var input = new System.Windows.Controls.TextBox
        {
            MinWidth = 320,
            Margin = new Thickness(0, 6, 0, 12),
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x10, 0x12, 0x16)),
            Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF2, 0xF4, 0xF7)),
            BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x33, 0x40, 0x4E)),
            CaretBrush = System.Windows.Media.Brushes.White,
            Padding = new Thickness(10, 6, 10, 6)
        };
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock { Text = label }); panel.Children.Add(input);
        var buttons = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        var dialog = new Window
        {
            Title = title,
            Width = 390,
            MinWidth = 390,
            SizeToContent = SizeToContent.Height,
            Owner = owner,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = panel,
            ResizeMode = ResizeMode.NoResize,
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x15, 0x17, 0x1A)),
            Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF2, 0xF4, 0xF7)),
            UseLayoutRounding = true,
            SnapsToDevicePixels = true
        };
        dialog.SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(dialog).Handle;
            Win32Interop.ApplyDarkTitleBar(hwnd, true);
            Win32Interop.SetWindowCaptionColor(hwnd, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF);
            Win32Interop.SetWindowClassBackground(hwnd, 0x15, 0x17, 0x1A);
            var source = HwndSource.FromHwnd(hwnd);
            if (source?.CompositionTarget is not null)
                source.CompositionTarget.BackgroundColor = System.Windows.Media.Color.FromRgb(0x15, 0x17, 0x1A);
        };
        dialog.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        var cancel = new System.Windows.Controls.Button { Content = "Скасувати", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
        var ok = new System.Windows.Controls.Button { Content = "Додати", Padding = new Thickness(10, 4, 10, 4), IsDefault = true };
        ok.Click += (_, _) => dialog.DialogResult = true;
        buttons.Children.Add(cancel); buttons.Children.Add(ok); panel.Children.Add(buttons);
        return dialog.ShowDialog() == true ? input.Text : null;
    }
}
