# FoxBrowser
<img width="1174" height="757" alt="FoxBrowser screenshot" src="https://github.com/user-attachments/assets/eb700b96-4484-463b-a969-af950a6440b3" />

FoxBrowser is a Windows-first browser shell built with **C# / .NET 8 WPF / WebView2**, optimized for background use with as few live renderers as possible.

Rules for hidden elements are stored in `blocked-elements.json` next to `FoxBrowser.exe`, so the portable version does not create separate files for them in the user's profile.

## Download

The ready-to-use portable build is available in **[Releases](https://github.com/FoxAlastor/FoxBrowser/releases/latest)**:

1. Download the latest release `.zip`.
2. Extract it to any folder.
3. Run `FoxBrowser.exe`.

No installer is required. Settings such as `blocked-elements.json` are stored next to the `.exe`, so you can move the folder together with those files.

**Requirements:** Windows 10 version 1809 or later and the Microsoft Edge WebView2 Runtime (Evergreen). It is included with Windows 11 and is usually already installed on Windows 10.

## Current memory architecture

FoxBrowser uses **one WebView2 for the entire application**. Logical tabs are metadata-only objects containing a URL, title, scroll position, media position, and Audio Mode flag.

```text
20 logical tabs = 1 live WebView2 + 19 state records
```

When you switch tabs, the current document's basic state is saved and the single WebView2 navigates to the new tab's URL. This is a deliberate trade-off: a tab is restored through navigation, but it does not keep a separate renderer in memory.

## Implemented optimizations

- One shared `WebView2` instead of one WebView2 per tab.
- A resource firewall using `WebResourceRequested`.
- Blocking of known advertising and analytics domains.
- Audio/Minimized mode blocks images and fonts.
- Third-party iframes are blocked in Audio/Minimized mode.
- `preload`, `prefetch`, and `next` links are removed.
- CSS injection hides unneeded images, canvas elements, and video visuals.
- When the window is minimized normally, it stays on the taskbar, new navigations are blocked, and the visual layer is collapsed. Hiding the window to the system tray remains a separate action.
- A watchdog checks the process Working Set every 30 seconds.
- If the process exceeds 850 MB, the active page is soft-reloaded while preserving its URL, scroll position, and media position.
- Active video/audio state is restored after a reload to the extent allowed by the site.

## YouTube Minimal Mode

The **♫ Audio** button enables a mode that also hides unnecessary YouTube UI: recommendations, comments, chat, Shorts, extra shelves, and engagement panels. The video element remains available for audio playback, but its visual layer is collapsed to an invisible size.

This reduces traffic, GPU usage, and unnecessary DOM nodes, but it cannot remove YouTube's underlying JavaScript runtime or the audio/video decoder. That would require a separate audio player.

## Build from source

Requirements: Windows 10 version 1809 or later, the .NET 8 SDK, and the Microsoft Edge WebView2 Runtime (Evergreen).

```powershell
git clone https://github.com/FoxAlastor/FoxBrowser.git
cd FoxBrowser
dotnet restore
dotnet build -c Debug
dotnet run --project .\FoxBrowser.csproj
```

Alternatively, open `FoxBrowser.sln` in Visual Studio.

## Measuring performance

Compare the same scenario: identical URLs, the same runtime duration, and the same WebView2 Runtime. Record the FoxBrowser process Working Set after 1, 5, and 20 minutes in three modes: normal, Audio Mode, and Audio Mode with the window minimized. Separately, check whether audio playback is interrupted after a soft reload.

## Navigation and PiP

The address bar recognizes domains, ports, `localhost`, local IPv4/IPv6 addresses, `.local` hosts, and IDN domains, and adds the appropriate `http://` or `https://` scheme. Text containing spaces, single-word addresses, and unknown schemes are sent to Google Search. Because the browser does not maintain a TLD list, inputs such as `readme.md` may be treated as domains—`.md` is a valid top-level domain.

The `⧉` button and `Ctrl+Shift+P` shortcut toggle system Chromium Picture-in-Picture for supported video. PiP uses video in the main frame; videos in cross-origin `iframe` elements and Shadow DOM are not available through this method. Switching logical tabs or navigating closes PiP because the application uses one shared WebView2.

## Manual updates

The settings include an **Updates** section. GitHub Releases are checked only when the user clicks the button; there are no automatic checks on startup or on a timer. The updater validates the portable ZIP, its size, and its SHA-256 hash when available, protects extraction against zip-slip, and preserves user files and folders next to `FoxBrowser.exe`.

## Passwords and sign-in

FoxBrowser can optionally store passwords in `passwords.dat`, encrypted with DPAPI for the current Windows account. The file cannot be moved between Windows profiles as a readable copy. Password-save prompts and the list of saved entries are managed under **Settings → Passwords**.

Before showing or copying a saved password, or saving changes to one, FoxBrowser asks you to verify your identity with Windows Hello when its desktop API is available. If Hello is not configured or its desktop API is unavailable, FoxBrowser uses the system CredUI prompt for the current local Windows account on this PC. `LogonUser` verifies the password against the local account database only; the password is not stored or sent over the network. This fallback accepts a password, not a PIN. Microsoft accounts and domain/organization accounts are not guaranteed to work with this local fallback. If Windows cannot verify the credentials or the account type is unsupported, the action is blocked. The Windows Hello desktop call is unavailable on Windows 10, so only this limited fallback is available there. A copied password is excluded from Windows clipboard history and cross-device sync. The active clipboard is cleared after 30 seconds if its contents have not changed.

The **Keep me signed in between sessions (session cookies)** setting in profile settings converts session cookies into local cookies that last up to 30 days. This happens when you exit, hide the browser to the system tray, and during periodic saves. This may keep you signed in longer than a site intended: sites that would normally end a session when the browser closes will not do so. A site's server-side expiration can still sign you out.

## Built-in YouTube NonStop

FoxBrowser can automatically confirm the “Continue watching?” dialog on YouTube and YouTube Music. You can disable this feature under **Settings → Built-in features**.

The hash published with the same GitHub release protects against download corruption, but it is not a digital signature and does not protect against tampering with the release itself.
