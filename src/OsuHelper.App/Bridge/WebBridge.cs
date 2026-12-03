using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using OsuHelper.Core.Interfaces;
using OsuHelper.Core.Services;
using OsuHelper.Infrastructure.Bridge;
using OsuHelper.Infrastructure.Interop;
using OsuHelper.Infrastructure.Osu;
using OsuHelper.Infrastructure.Services;
using Application = System.Windows.Application;

namespace OsuHelper.App.Bridge;

public sealed class WebBridge : IHostWindowController, IDisposable
{
    private readonly WebView2 _webView;
    private readonly Window _hostWindow;
    private readonly SharedWebBridge _shared;

    public WebBridge(
        WebView2 webView,
        Window hostWindow,
        IHostPlatform platform,
        AppStateCoordinator coordinator,
        IOverlayController overlayService,
        IOsuApiV2Client apiClient,
        ISettingsStore settingsStore,
        OsuMemoryAndWatcher watcher,
        SessionTracker sessionTracker)
    {
        _webView = webView;
        _hostWindow = hostWindow;
        _shared = new SharedWebBridge(
            this,
            platform,
            coordinator,
            overlayService,
            apiClient,
            settingsStore,
            watcher,
            sessionTracker);
    }

    public void Attach() => _webView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
        => _ = _shared.HandleRawMessageAsync(e.WebMessageAsJson);

    public void RequestClosePrompt() => _shared.RequestClosePrompt();

    public void RunOnUiThread(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted) return;
        if (dispatcher.CheckAccess())
            action();
        else
            dispatcher.BeginInvoke(action);
    }

    public void PostJsonMessage(string json)
    {
        try
        {
            _webView.CoreWebView2?.PostWebMessageAsJson(json);
        }
        catch
        {
            // Ignore if WebView2 isn't ready yet or is closing.
        }
    }

    public void MinimizeWindow() => _hostWindow.WindowState = WindowState.Minimized;

    public void ToggleMaximizeWindow() => _hostWindow.WindowState = _hostWindow.WindowState == WindowState.Maximized
        ? WindowState.Normal
        : WindowState.Maximized;

    public void HideToTrayOrMinimize() => _hostWindow.Hide();
    public void ExitApplication() => ((App)Application.Current).ShutdownApp();
    public void CloseWindow() => _hostWindow.Close();
    public void BeginDragWindow() => NativeMethods.BeginWindowDrag(_hostWindow);
    public void UpdateTrayLanguage(string language) => ((App)Application.Current).UpdateTrayLanguage(language);

    public void Dispose()
    {
        try
        {
            _webView.CoreWebView2.WebMessageReceived -= OnWebMessageReceived;
        }
        catch
        {
            // Ignore if WebView2 is already disposed.
        }
        _shared.Dispose();
    }
}
