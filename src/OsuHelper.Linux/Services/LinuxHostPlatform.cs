using System.Diagnostics;
using OsuHelper.Core.Interfaces;
using Photino.NET;

namespace OsuHelper.Linux.Services;

public sealed class LinuxHostPlatform : IHostPlatform
{
    private PhotinoWindow? _mainWindow;
    private int _uiThreadId;

    public HostPlatformInfo Info { get; } = new(
        Platform: "linux",
        SupportsSystemTray: false,
        SupportsFramelessWindowControls: false,
        DefaultOsuPathPlaceholder: "~/.local/share/osu-wine/osu!");

    public void AttachMainWindow(PhotinoWindow mainWindow, int uiThreadId)
    {
        _mainWindow = mainWindow;
        _uiThreadId = uiThreadId;
    }

    public bool IsOsuExclusiveFullscreen() => false;

    public (int Width, int Height) GetPrimaryScreenResolution()
    {
        if (_mainWindow is null)
            return (1920, 1080);

        var res = (1920, 1080);
        try
        {
            InvokeOnUi(() =>
            {
                var area = _mainWindow.MainMonitor.MonitorArea;
                if (area.Width > 0 && area.Height > 0)
                    res = (area.Width, area.Height);
            });
        }
        catch
        {
            // Keep safe fallback if monitor query is unsupported on current compositor.
        }
        return res;
    }

    public void OpenExternalUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return;

        try
        {
            var psi = new ProcessStartInfo("xdg-open")
            {
                UseShellExecute = false
            };
            psi.ArgumentList.Add(url);

            // Prevent AppImage env overrides from leaking into the user's browser or osu!.
            var origLd = Environment.GetEnvironmentVariable("OSU_HELPER_ORIG_LD_LIBRARY_PATH");
            if (origLd is not null)
                psi.Environment["LD_LIBRARY_PATH"] = origLd;
            else if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("APPIMAGE")))
                psi.Environment.Remove("LD_LIBRARY_PATH");

            psi.Environment.Remove("APPIMAGE");
            psi.Environment.Remove("APPDIR");
            psi.Environment.Remove("OWD");

            Process.Start(psi);
        }
        catch
        {
            // Ignore launch failures when xdg-open handler isn't configured.
        }
    }

    public string? BrowseOsuDirectory(string title)
    {
        if (_mainWindow is null)
            return null;

        string? selected = null;
        var defaultDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        try
        {
            InvokeOnUi(() =>
            {
                var result = _mainWindow.ShowOpenFolder(title, defaultDir, multiSelect: false);
                selected = result is { Length: > 0 } ? result[0] : null;
            });
        }
        catch
        {
            return null;
        }
        return selected;
    }

    public string? BrowseReplayFile(string title, string? initialDirectory)
    {
        if (_mainWindow is null)
            return null;

        string? selected = null;
        var startDir = !string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory)
            ? initialDirectory
            : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        try
        {
            InvokeOnUi(() =>
            {
                var filters = new (string Name, string[] Extensions)[]
                {
                    ("osu! Replay", ["*.osr"]),
                    ("All Files", ["*"])
                };
                var result = _mainWindow.ShowOpenFile(title, startDir, multiSelect: false, filters);
                selected = result is { Length: > 0 } ? result[0] : null;
            });
        }
        catch
        {
            return null;
        }
        return selected;
    }

    private void InvokeOnUi(Action action)
    {
        if (_mainWindow is null) return;
        if (Environment.CurrentManagedThreadId == _uiThreadId)
            action();
        else
            _mainWindow.Invoke(action);
    }
}
