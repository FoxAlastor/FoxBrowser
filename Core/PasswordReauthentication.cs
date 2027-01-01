using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows;
using System.Windows.Interop;
using Windows.Security.Credentials.UI;

namespace FoxBrowser.Core;

internal readonly record struct PasswordReauthenticationResult(bool Verified, string Message);

internal static class PasswordReauthentication
{
    private const int WindowsHelloDesktopInteropBuild = 22000;
    private const uint ErrorCancelled = 1223;
    private const uint CredUiFlagsDoNotPersist = 0x00002;
    private const uint CredUiFlagsExcludeCertificates = 0x00008;
    private const uint CredUiFlagsAlwaysShowUi = 0x00080;
    private const uint CredUiFlagsGenericCredentials = 0x40000;
    private const uint CredUiFlagsKeepUsername = 0x100000;
    private const int Logon32LogonInteractive = 2;
    private const int Logon32ProviderDefault = 0;
    private const int MaxUsernameLength = 513;
    private const int MaxPasswordLength = 256;

    public static async Task<PasswordReauthenticationResult> VerifyAsync(Window owner, string action)
    {
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, WindowsHelloDesktopInteropBuild))
        {
            try
            {
                var hwnd = new WindowInteropHelper(owner).Handle;
                if (hwnd == 0)
                    return Failed("Не вдалося відкрити системну перевірку. Дію скасовано.");

                var result = await UserConsentVerifierInterop.RequestVerificationForWindowAsync(
                    hwnd,
                    $"FoxBrowser: підтвердьте особу, щоб {action}.");

                if (result == UserConsentVerificationResult.Verified)
                    return new PasswordReauthenticationResult(true, "Перевірку Windows Hello пройдено.");

                if (result is UserConsentVerificationResult.NotConfiguredForUser or UserConsentVerificationResult.DeviceNotPresent)
                    return VerifyWithLocalWindowsPassword(owner, action);

                return result switch
                {
                    UserConsentVerificationResult.Canceled => Failed("Перевірку скасовано. Пароль не показано, не скопійовано й не змінено."),
                    UserConsentVerificationResult.RetriesExhausted => Failed("Вичерпано спроби Windows Hello. Дію скасовано."),
                    UserConsentVerificationResult.DisabledByPolicy => Failed("Windows Hello вимкнено системною політикою. Дію скасовано."),
                    UserConsentVerificationResult.DeviceBusy => Failed("Засіб Windows Hello зайнятий. Спробуйте ще раз."),
                    _ => Failed("Windows Hello не підтвердив особу. Дію скасовано.")
                };
            }
            catch (Exception ex) when (IsHelloInteropUnavailable(ex))
            {
                // The desktop interop is not registered on older Windows builds; use only the verified local-password fallback.
            }
            catch
            {
                return Failed("Не вдалося виконати Windows Hello. Дію скасовано без fallback після помилки перевірки.");
            }
        }

        return VerifyWithLocalWindowsPassword(owner, action);
    }

    private static PasswordReauthenticationResult VerifyWithLocalWindowsPassword(Window owner, string action)
    {
        using var currentIdentity = WindowsIdentity.GetCurrent();
        var currentSid = currentIdentity.User;
        var accountName = currentIdentity.Name;
        var separator = accountName.LastIndexOf('\\');

        if (currentSid is null || separator <= 0 || separator == accountName.Length - 1)
            return UnsupportedLocalAccount();

        var accountDomain = accountName[..separator];
        var localUsername = accountName[(separator + 1)..];
        if (accountDomain.Equals("MicrosoftAccount", StringComparison.OrdinalIgnoreCase))
            return Failed("Цей Microsoft account не можна безпечно перевірити локальним CredUI fallback. Дію заблоковано.");
        if (!accountDomain.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase))
            return UnsupportedLocalAccount();

        var usernameBuffer = IntPtr.Zero;
        var passwordBuffer = IntPtr.Zero;
        try
        {
            usernameBuffer = Marshal.AllocHGlobal((MaxUsernameLength + 1) * sizeof(char));
            passwordBuffer = Marshal.AllocHGlobal((MaxPasswordLength + 1) * sizeof(char));
            ClearBuffer(usernameBuffer, MaxUsernameLength + 1);
            ClearBuffer(passwordBuffer, MaxPasswordLength + 1);
            WriteUnicodeBuffer(usernameBuffer, MaxUsernameLength + 1, accountName);

            var info = new CredUiInfo
            {
                Size = Marshal.SizeOf<CredUiInfo>(),
                Parent = new WindowInteropHelper(owner).Handle,
                MessageText = $"FoxBrowser просить підтвердити особу, щоб {action}. Введіть пароль поточного локального облікового запису Windows. Він перевіряється лише в локальній базі цього ПК, не зберігається й не передається мережею. PIN у цьому fallback не приймається.",
                CaptionText = "Підтвердження облікових даних Windows",
                Banner = IntPtr.Zero
            };

            var save = 0;
            var flags = CredUiFlagsDoNotPersist
                | CredUiFlagsExcludeCertificates
                | CredUiFlagsAlwaysShowUi
                | CredUiFlagsGenericCredentials
                | CredUiFlagsKeepUsername;
            var promptResult = CredUIPromptForCredentialsW(
                ref info,
                "FoxBrowser Password Manager",
                IntPtr.Zero,
                0,
                usernameBuffer,
                MaxUsernameLength + 1,
                passwordBuffer,
                MaxPasswordLength + 1,
                ref save,
                flags);

            if (promptResult == ErrorCancelled)
                return Failed("Перевірку скасовано. Пароль не показано, не скопійовано й не змінено.");
            if (promptResult != 0)
                return Failed("Системний запит облікових даних не завершився. Дію заблоковано.");

            var enteredAccount = Marshal.PtrToStringUni(usernameBuffer);
            if (!string.Equals(enteredAccount, accountName, StringComparison.OrdinalIgnoreCase))
                return Failed("CredUI повернув інший обліковий запис. Дію заблоковано.");

            IntPtr token = IntPtr.Zero;
            try
            {
                // A dot as the domain forces LogonUser to validate against this PC's local account database only.
                if (!LogonUserW(localUsername, ".", passwordBuffer, Logon32LogonInteractive, Logon32ProviderDefault, out token))
                    return Failed("Windows не підтвердив пароль локального облікового запису. Дію заблоковано.");

                using var verifiedIdentity = new WindowsIdentity(token);
                if (verifiedIdentity.User is null || !verifiedIdentity.User.Equals(currentSid))
                    return Failed("Перевірений обліковий запис не збігається з поточним користувачем Windows. Дію заблоковано.");

                return new PasswordReauthenticationResult(true, "Локальний пароль Windows підтверджено.");
            }
            finally
            {
                if (token != IntPtr.Zero)
                    CloseHandle(token);
            }
        }
        catch
        {
            return Failed("Не вдалося перевірити локальний пароль Windows. Дію заблоковано.");
        }
        finally
        {
            if (usernameBuffer != IntPtr.Zero)
            {
                ClearBuffer(usernameBuffer, MaxUsernameLength + 1);
                Marshal.FreeHGlobal(usernameBuffer);
            }
            if (passwordBuffer != IntPtr.Zero)
            {
                ClearBuffer(passwordBuffer, MaxPasswordLength + 1);
                Marshal.FreeHGlobal(passwordBuffer);
            }
        }
    }

    private static bool IsHelloInteropUnavailable(Exception exception) => exception switch
    {
        PlatformNotSupportedException => true,
        TypeLoadException => true,
        COMException com when com.HResult is unchecked((int)0x80040154) or unchecked((int)0x80004002) => true,
        _ => false
    };

    private static void WriteUnicodeBuffer(IntPtr buffer, int capacity, string value)
    {
        var length = Math.Min(value.Length, capacity - 1);
        for (var i = 0; i < length; i++)
            Marshal.WriteInt16(buffer, i * sizeof(char), (short)value[i]);
        Marshal.WriteInt16(buffer, length * sizeof(char), 0);
    }

    private static void ClearBuffer(IntPtr buffer, int capacity)
    {
        for (var i = 0; i < capacity; i++)
            Marshal.WriteInt16(buffer, i * sizeof(char), 0);
    }

    private static PasswordReauthenticationResult UnsupportedLocalAccount() =>
        Failed("Локальна перевірка підтримує лише локальний обліковий запис цього ПК. Для цього типу облікового запису доступ заблоковано.");

    private static PasswordReauthenticationResult Failed(string message) => new(false, message);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CredUiInfo
    {
        public int Size;
        public IntPtr Parent;
        [MarshalAs(UnmanagedType.LPWStr)] public string? MessageText;
        [MarshalAs(UnmanagedType.LPWStr)] public string? CaptionText;
        public IntPtr Banner;
    }

    [DllImport("credui.dll", EntryPoint = "CredUIPromptForCredentialsW", CharSet = CharSet.Unicode)]
    private static extern uint CredUIPromptForCredentialsW(
        ref CredUiInfo uiInfo,
        string targetName,
        IntPtr context,
        uint authError,
        IntPtr username,
        uint usernameBufferSize,
        IntPtr password,
        uint passwordBufferSize,
        ref int save,
        uint flags);

    [DllImport("advapi32.dll", EntryPoint = "LogonUserW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LogonUserW(
        string username,
        string domain,
        IntPtr password,
        int logonType,
        int logonProvider,
        out IntPtr token);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
