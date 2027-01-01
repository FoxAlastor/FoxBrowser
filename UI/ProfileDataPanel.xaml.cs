using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using FoxBrowser.Core;
using Microsoft.Web.WebView2.Core;

namespace FoxBrowser.UI;

public partial class ProfileDataPanel : System.Windows.Controls.UserControl
{
    private AppSettings _settings = new();
    private TabManager? _tabManager;
    private bool _loading;
    private string _lastReport = string.Empty;

    public ProfileDataPanel()
    {
        InitializeComponent();
    }

    public void Initialize(AppSettings settings, TabManager? tabManager)
    {
        _settings = settings;
        _tabManager = tabManager;
        _loading = true;
        KeepCookiesCheck.IsChecked = settings.KeepSessionCookies;
        _loading = false;
    }

    private void KeepCookies_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || KeepCookiesCheck is null) return;
        _settings = AppSettingsStore.Update(settings => settings.KeepSessionCookies = KeepCookiesCheck.IsChecked == true);
    }

    private async void ShowReport_Click(object sender, RoutedEventArgs e)
    {
        ReportBox.Text = "Збираю метадані профілю…";
        try
        {
            var basePath = AppContext.BaseDirectory;
            var profilePath = Path.Combine(basePath, "Profile");
            var metadata = await Task.Run(() => BuildFileReport(basePath, profilePath));
            var cookieLines = await BuildCookieReportAsync();
            var process = Process.GetCurrentProcess();
            string started;
            try { started = process.StartTime.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture); }
            catch { started = "недоступно"; }
            var lastClosedPath = Path.Combine(basePath, "profile-last-closed.txt");
            var lastClosed = "немає запису";
            try { if (File.Exists(lastClosedPath)) lastClosed = (await File.ReadAllTextAsync(lastClosedPath)).Trim(); }
            catch { lastClosed = "не вдалося прочитати дату"; }
            var core = _tabManager?.View.CoreWebView2;
            var settingsLine = $"AskToSavePasswords={AppSettingsStore.Load().AskToSavePasswords}; KeepSessionCookies={AppSettingsStore.Load().KeepSessionCookies}; IsGeneralAutofillEnabled={core?.Settings.IsGeneralAutofillEnabled.ToString() ?? "недоступно"}; IsPasswordAutosaveEnabled={core?.Settings.IsPasswordAutosaveEnabled.ToString() ?? "недоступно"}";
            _lastReport = string.Join(Environment.NewLine, new[]
            {
                "FoxBrowser — стан даних профілю",
                $"Профіль: {profilePath}",
                metadata,
                settingsLine,
                cookieLines,
                $"Процес: PID {process.Id}; старт {started}",
                $"Останнє закриття: {lastClosed}"
            });
            ReportBox.Text = _lastReport;
        }
        catch (Exception ex)
        {
            _lastReport = $"Помилка створення звіту: {ex.Message}";
            ReportBox.Text = _lastReport;
        }
    }

    private async Task<string> BuildCookieReportAsync()
    {
        try
        {
            var core = _tabManager?.View.CoreWebView2;
            if (core is null) return "Cookie: WebView2 ще не готовий.";
            var cookies = await core.CookieManager.GetCookiesAsync(null);
            var grouped = cookies.GroupBy(c => NormalizeCookieDomain(c.Domain), StringComparer.OrdinalIgnoreCase)
                .Select(group => new
                {
                    Domain = group.Key,
                    Session = group.Count(c => c.IsSession),
                    Persistent = group.Count(c => !c.IsSession)
                }).ToList();
            var totalSession = cookies.Count(c => c.IsSession);
            var totalPersistent = cookies.Count - totalSession;
            var nearest = cookies.Where(c => !c.IsSession && c.Expires > DateTime.UtcNow).Select(c => c.Expires).DefaultIfEmpty(DateTime.MaxValue).Min();
            var builder = new StringBuilder();
            builder.AppendLine($"Cookie: всього {cookies.Count}; сесійних {totalSession}; постійних {totalPersistent}; унікальних доменів {grouped.Count}.");
            builder.AppendLine(nearest == DateTime.MaxValue ? "Найближче завершення постійних cookie: немає даних." : $"Найближче завершення постійних cookie: {nearest.ToLocalTime():yyyy-MM-dd HH:mm:ss zzz}.");
            builder.AppendLine("Топ доменів (сесійні/постійні):");
            foreach (var item in grouped.OrderByDescending(x => x.Session + x.Persistent).ThenBy(x => x.Domain, StringComparer.OrdinalIgnoreCase).Take(15))
                builder.AppendLine($"  {item.Domain}: {item.Session}/{item.Persistent}");
            return builder.ToString().TrimEnd();
        }
        catch (Exception ex) { return $"Cookie-звіт недоступний: {ex.Message}"; }
    }

    private static string BuildFileReport(string basePath, string profilePath)
    {
        long folderSize = 0;
        string folderStatus;
        try
        {
            if (!Directory.Exists(profilePath)) folderStatus = "теки немає";
            else
            {
                foreach (var path in Directory.EnumerateFiles(profilePath, "*", SearchOption.AllDirectories))
                {
                    try { folderSize += new FileInfo(path).Length; } catch { }
                }
                folderStatus = $"розмір теки Profile: {FormatBytes(folderSize)}";
            }
        }
        catch (Exception ex) { folderStatus = $"не вдалося обчислити розмір Profile: {ex.Message}"; }
        var builder = new StringBuilder(folderStatus);
        AppendFileMetadata(builder, "passwords.dat", Path.Combine(basePath, "passwords.dat"));
        AppendFileMetadata(builder, @"Profile\Default\Network\Cookies", Path.Combine(profilePath, "Default", "Network", "Cookies"));
        AppendFileMetadata(builder, @"Profile\Local State", Path.Combine(profilePath, "Local State"));
        return builder.ToString();
    }

    private static void AppendFileMetadata(StringBuilder builder, string label, string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) { builder.AppendLine().Append($"{label}: немає"); return; }
            builder.AppendLine().Append($"{label}: {FormatBytes(info.Length)}; змінено {info.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}");
        }
        catch (Exception ex) { builder.AppendLine().Append($"{label}: помилка метаданих ({ex.Message})"); }
    }

    private static string NormalizeCookieDomain(string? domain) => string.IsNullOrWhiteSpace(domain) ? "(невідомий домен)" : domain.TrimStart('.').ToLowerInvariant();
    private static string FormatBytes(long bytes) => bytes.ToString("N0", CultureInfo.InvariantCulture) + " bytes";

    private void CopyReport_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_lastReport)) { ReportBox.Text = "Спочатку створіть звіт."; return; }
        try { System.Windows.Clipboard.SetText(_lastReport); }
        catch (Exception ex) { ReportBox.Text = _lastReport + Environment.NewLine + $"Не вдалося скопіювати: {ex.Message}"; }
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Profile");
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true }); }
        catch (Exception ex) { ReportBox.Text = $"Не вдалося відкрити теку профілю: {ex.Message}"; }
    }
}
