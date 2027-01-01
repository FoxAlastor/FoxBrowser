using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FoxBrowser.Core;

public sealed record PasswordEntry(string Origin, string Username, string Password);

public sealed record PasswordStoreSnapshot(
    IReadOnlyList<PasswordEntry> Entries,
    IReadOnlyList<string> ExcludedDomains);

public sealed class PasswordStore
{
    private sealed class StoreData
    {
        public List<PasswordEntry> Entries { get; set; } = new();
        public List<string> ExcludedDomains { get; set; } = new();
    }

    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };
    public static string StorePath => Path.Combine(AppContext.BaseDirectory, "passwords.dat");

    public PasswordStoreSnapshot GetSnapshot()
    {
        lock (Gate)
        {
            var data = ReadData();
            return new PasswordStoreSnapshot(data.Entries.ToArray(), data.ExcludedDomains.ToArray());
        }
    }

    public IReadOnlyList<PasswordEntry> GetEntriesForOrigin(string origin)
    {
        var canonical = CanonicalOrigin(origin);
        lock (Gate)
            return ReadData().Entries.Where(x => string.Equals(x.Origin, canonical, StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    public bool IsExcludedOrigin(string origin)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)) return false;
        var host = uri.Host.TrimEnd('.').ToLowerInvariant();
        lock (Gate)
        {
            var exclusions = ReadData().ExcludedDomains;
            return exclusions.Any(domain => host.Equals(domain, StringComparison.OrdinalIgnoreCase) ||
                host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase));
        }
    }

    public void SaveEntry(string origin, string username, string password)
    {
        var canonical = CanonicalOrigin(origin);
        ArgumentNullException.ThrowIfNull(username);
        ArgumentNullException.ThrowIfNull(password);
        lock (Gate)
        {
            var data = ReadData();
            var existing = data.Entries.FindIndex(x =>
                string.Equals(x.Origin, canonical, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(x.Username, username, StringComparison.Ordinal));
            var entry = new PasswordEntry(canonical, username, password);
            if (existing >= 0) data.Entries[existing] = entry;
            else data.Entries.Add(entry);
            WriteData(data);
        }
    }

    public void UpdateEntry(PasswordEntry oldEntry, string username, string password)
    {
        ArgumentNullException.ThrowIfNull(oldEntry);
        var canonical = CanonicalOrigin(oldEntry.Origin);
        lock (Gate)
        {
            var data = ReadData();
            var index = data.Entries.FindIndex(x =>
                string.Equals(x.Origin, canonical, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(x.Username, oldEntry.Username, StringComparison.Ordinal) &&
                string.Equals(x.Password, oldEntry.Password, StringComparison.Ordinal));
            if (index < 0) return;
            data.Entries[index] = new PasswordEntry(canonical, username, password);
            WriteData(data);
        }
    }

    public void DeleteEntry(PasswordEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        lock (Gate)
        {
            var data = ReadData();
            data.Entries.RemoveAll(x =>
                string.Equals(x.Origin, entry.Origin, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(x.Username, entry.Username, StringComparison.Ordinal) &&
                string.Equals(x.Password, entry.Password, StringComparison.Ordinal));
            WriteData(data);
        }
    }

    public void AddExcludedDomain(string input)
    {
        var domain = NormalizeDomain(input);
        lock (Gate)
        {
            var data = ReadData();
            if (!data.ExcludedDomains.Contains(domain, StringComparer.OrdinalIgnoreCase))
            {
                data.ExcludedDomains.Add(domain);
                WriteData(data);
            }
        }
    }

    public void RemoveExcludedDomain(string domain)
    {
        var normalized = NormalizeDomain(domain);
        lock (Gate)
        {
            var data = ReadData();
            if (data.ExcludedDomains.RemoveAll(x => string.Equals(x, normalized, StringComparison.OrdinalIgnoreCase)) > 0)
                WriteData(data);
        }
    }

    public static string CanonicalOrigin(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && IsLocalhost(uri.Host))))
            throw new ArgumentException("Дозволені лише HTTPS-сайти та localhost.", nameof(value));
        return uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
    }

    public static string NormalizeDomain(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) throw new ArgumentException("Введіть домен.", nameof(input));
        var value = input.Trim();
        if (!value.Contains("://", StringComparison.Ordinal)) value = "https://" + value;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || string.IsNullOrWhiteSpace(uri.Host) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) || !string.IsNullOrEmpty(uri.UserInfo))
            throw new ArgumentException("Введіть повний домен (наприклад, google.com), URL або localhost.", nameof(input));
        var host = uri.Host.Trim('[', ']').TrimEnd('.').ToLowerInvariant();
        if (host.StartsWith("www.", StringComparison.Ordinal)) host = host[4..];
        if (string.Equals(host, "localhost", StringComparison.Ordinal)) return host;
        if (System.Net.IPAddress.TryParse(host, out var address)) return address.ToString().ToLowerInvariant();
        if (host.Length > 253 || !host.Contains('.', StringComparison.Ordinal))
            throw new ArgumentException("Домен має бути повним, наприклад google.com. Також можна вказати localhost.", nameof(input));

        string asciiHost;
        try { asciiHost = new System.Globalization.IdnMapping().GetAscii(host).ToLowerInvariant(); }
        catch (ArgumentException) { throw new ArgumentException("Некоректний домен.", nameof(input)); }
        var labels = asciiHost.Split('.');
        if (Uri.CheckHostName(asciiHost) != UriHostNameType.Dns ||
            labels.Any(label => label.Length is 0 or > 63 || label[0] == '-' || label[^1] == '-' ||
                                label.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')))
            throw new ArgumentException("Некоректний домен.", nameof(input));
        return asciiHost;
    }

    public static bool IsLocalhost(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(host, "127.0.0.1", StringComparison.Ordinal) ||
        string.Equals(host, "::1", StringComparison.Ordinal);

    private static StoreData ReadData()
    {
        if (!File.Exists(StorePath)) return new StoreData();
        try
        {
            var protectedBytes = File.ReadAllBytes(StorePath);
            var clearBytes = ProtectedData.Unprotect(protectedBytes, optionalEntropy: null, DataProtectionScope.CurrentUser);
            var data = JsonSerializer.Deserialize<StoreData>(clearBytes, JsonOptions)
                ?? throw new InvalidDataException("Сховище паролів порожнє або має невідомий формат.");
            data.Entries ??= new List<PasswordEntry>();
            data.ExcludedDomains ??= new List<string>();
            var originalDomains = data.ExcludedDomains.ToArray();
            var normalizedDomains = new List<string>();
            foreach (var domain in originalDomains)
            {
                try
                {
                    var normalized = NormalizeDomain(domain);
                    if (!normalizedDomains.Contains(normalized, StringComparer.OrdinalIgnoreCase))
                        normalizedDomains.Add(normalized);
                }
                catch (ArgumentException) { }
            }
            data.ExcludedDomains = normalizedDomains;
            if (!originalDomains.SequenceEqual(normalizedDomains, StringComparer.OrdinalIgnoreCase))
                WriteData(data);
            return data;
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException("Не вдалося розшифрувати або прочитати passwords.dat. Файл не змінено.", ex);
        }
    }

    private static void WriteData(StoreData data)
    {
        // ReadData must succeed before this method is reached; a failed DPAPI read is never overwritten.
        var clearBytes = JsonSerializer.SerializeToUtf8Bytes(data, JsonOptions);
        var protectedBytes = ProtectedData.Protect(clearBytes, optionalEntropy: null, DataProtectionScope.CurrentUser);
        var tempPath = StorePath + ".tmp";
        try
        {
            File.WriteAllBytes(tempPath, protectedBytes);
            File.Move(tempPath, StorePath, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
        }
    }
}
