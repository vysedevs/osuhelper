using OsuHelper.Core.Interfaces;
using OsuHelper.Linux.Services;
using Photino.NET;

namespace OsuHelper.Linux.Bridge;

public sealed class PhotinoWindowController : IHostWindowController
{
    private PhotinoWindow? _mainWindow;
    private LinuxOverlayController? _overlay;
    private int _uiThreadId;
    private volatile bool _isReady;
    private volatile bool _isClosing;

    public void Attach(PhotinoWindow mainWindow, LinuxOverlayController overlay, int uiThreadId)
    {
        _mainWindow = mainWindow;
        _overlay = overlay;
        _uiThreadId = uiThreadId;
        _mainWindow.RegisterWindowCreatedHandler((_, _) => _isReady = true);
        _mainWindow.RegisterWindowClosingHandler((_, _) =>
        {
            _isClosing = true;
            return false;
        });
    }

    public void RunOnUiThread(Action action)
    {
        if (_mainWindow is null || !_isReady || _isClosing)
            return;

        try
        {
            if (Environment.CurrentManagedThreadId == _uiThreadId)
                action();
            else
                _mainWindow.Invoke(action);
        }
        catch
        {
            // Window may already be shutting down.
        }
    }

    public void PostJsonMessage(string json)
    {
        if (_mainWindow is null || !_isReady || _isClosing)
            return;

        try
        {
            _mainWindow.SendWebMessage(json);
        }
        catch
        {
            // Ignore if main window is closing.
        }

        _overlay?.PostMessageIfOpen(json);
    }

    public void MinimizeWindow()
    {
        if (_mainWindow is not null && !_isClosing)
            _mainWindow.Minimized = true;
    }

    public void ToggleMaximizeWindow()
    {
        if (_mainWindow is not null && !_isClosing)
            _mainWindow.Maximized = !_mainWindow.Maximized;
    }

    public void HideToTrayOrMinimize() => MinimizeWindow();
    public void ExitApplication() => CloseWindow();

    public void CloseWindow()
    {
        if (_mainWindow is null || _isClosing)
            return;

        _isClosing = true;
        _mainWindow.Close();
    }

    public void BeginDragWindow() { }
    public void UpdateTrayLanguage(string language) { }
}
