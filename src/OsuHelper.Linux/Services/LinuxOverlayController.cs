using OsuHelper.Core.Interfaces;
using OsuHelper.Core.Models;
using Photino.NET;

namespace OsuHelper.Linux.Services;

public sealed class LinuxOverlayController : IOverlayController, IDisposable
{
    private readonly ISettingsStore _settingsStore;
    private PhotinoWindow? _mainWindow;
    private PhotinoWindow? _overlayWindow;
    private Func<string, Task>? _messageDispatcher;
    private string? _iconPath;
    private int _uiThreadId;
    private volatile bool _isExpanded;
    private volatile bool _disposing;

    public bool IsExpanded => _isExpanded;
    public event Action<bool>? OverlayExpansionChanged;
    public event Action? DisplayStateMayHaveChanged;

    public LinuxOverlayController(ISettingsStore settingsStore)
    {
        _settingsStore = settingsStore;
    }

    public void AttachHost(PhotinoWindow mainWindow, Func<string, Task> messageDispatcher, string? iconPath, int uiThreadId)
    {
        _mainWindow = mainWindow;
        _messageDispatcher = messageDispatcher;
        _iconPath = iconPath;
        _uiThreadId = uiThreadId;
    }

    public void ToggleOverlay()
    {
        if (_mainWindow is null || _disposing)
            return;

        InvokeOnUi(() =>
        {
            if (_overlayWindow is not null)
            {
                CloseOverlayInternal();
                return;
            }

            CreateOverlayInternal();
        });
    }

    public void UpdateHotkey(string hotkey)
    {
        // Global OS hotkeys on Wayland require compositor portals; UI button remains active.
        _ = Task.Run(() => DisplayStateMayHaveChanged?.Invoke());
    }

    public void ShowToast(CoachToastData toast)
    {
        if (_mainWindow is null || _disposing || !_settingsStore.LoadSettings().ShowToasts)
            return;

        try
        {
            var title = $"{toast.Grade} • {toast.AccuracyText} ({toast.UnstableRateText})";
            var body = $"{toast.Title}\n{toast.CoachTip}";
            InvokeOnUi(() => _mainWindow.SendNotification(title, body));
        }
        catch
        {
            // Ignore notification failures on minimal Linux environments without a notification daemon.
        }
    }

    public void PostMessageIfOpen(string json)
    {
        var overlay = _overlayWindow;
        if (overlay is null || _disposing)
            return;

        try
        {
            overlay.SendWebMessage(json);
        }
        catch
        {
            // Overlay window may already be closing.
        }
    }

    private void CreateOverlayInternal()
    {
        if (_mainWindow is null)
            return;

        const int overlayWidth = 340;
        const int overlayHeight = 320;
        var workArea = _mainWindow.MainMonitor.WorkArea;
        int left = workArea.Width > overlayWidth + 24 ? workArea.Left + workArea.Width - overlayWidth - 16 : 24;
        int top = workArea.Height > 48 ? workArea.Top + 20 : 24;

        var overlay = new PhotinoWindow(_mainWindow)
            .SetTitle("osu!helper Overlay")
            .SetUseOsDefaultLocation(false)
            .SetUseOsDefaultSize(false)
            .SetSize(overlayWidth, overlayHeight)
            .SetLocation(new System.Drawing.Point(left, top))
            .SetMinSize(280, 220)
            .SetResizable(true)
            .SetTopMost(true)
            .SetContextMenuEnabled(false)
            .SetDevToolsEnabled(false)
            .RegisterCustomSchemeHandler("app", LinuxEmbeddedAssets.HandleCustomScheme)
            .RegisterWebMessageReceivedHandler((_, raw) =>
            {
                if (_messageDispatcher is not null)
                    _ = Task.Run(() => _messageDispatcher(raw));
            })
            .RegisterWindowClosingHandler((_, _) =>
            {
                _overlayWindow = null;
                _isExpanded = false;
                _ = Task.Run(() => OverlayExpansionChanged?.Invoke(false));
                return false;
            });

        if (!string.IsNullOrWhiteSpace(_iconPath) && File.Exists(_iconPath))
            overlay.SetIconFile(_iconPath);

        _overlayWindow = overlay;
        _isExpanded = true;
        _ = Task.Run(() => OverlayExpansionChanged?.Invoke(true));
        overlay.Load("app://localhost/index.html#overlay");
    }

    private void CloseOverlayInternal()
    {
        var overlay = _overlayWindow;
        _overlayWindow = null;
        _isExpanded = false;

        try
        {
            overlay?.Close();
        }
        catch
        {
            // Ignore if already closed.
        }

        _ = Task.Run(() => OverlayExpansionChanged?.Invoke(false));
    }

    private void InvokeOnUi(Action action)
    {
        if (_mainWindow is null) return;
        if (Environment.CurrentManagedThreadId == _uiThreadId)
            action();
        else
            _mainWindow.Invoke(action);
    }

    public void Dispose()
    {
        _disposing = true;
        var overlay = _overlayWindow;
        _overlayWindow = null;
        try
        {
            overlay?.Close();
        }
        catch
        {
            // Ignore during shutdown.
        }
    }
}
