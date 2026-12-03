using System.ComponentModel;
using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using OsuHelper.App.Bridge;
using OsuHelper.App.Services;
using OsuHelper.Core.Interfaces;
using OsuHelper.Core.Services;
using OsuHelper.Infrastructure.Interop;
using OsuHelper.Infrastructure.Osu;
using OsuHelper.Infrastructure.Services;

namespace OsuHelper.App;

public partial class MainWindow : Window
{
    private readonly IHostPlatform _platform;
    private readonly AppStateCoordinator _coordinator;
    private readonly OverlayService _overlayService;
    private readonly IOsuApiV2Client _apiClient;
    private readonly ISettingsStore _settingsStore;
    private readonly OsuMemoryAndWatcher _watcher;
    private readonly SessionTracker _sessionTracker;

    private WebBridge? _bridge;
    private bool _allowExit;

    public MainWindow(
        IHostPlatform platform,
        AppStateCoordinator coordinator,
        OverlayService overlayService,
        IOsuApiV2Client apiClient,
        ISettingsStore settingsStore,
        OsuMemoryAndWatcher watcher,
        SessionTracker sessionTracker)
    {
        InitializeComponent();
        _platform = platform;
        _coordinator = coordinator;
        _overlayService = overlayService;
        _apiClient = apiClient;
        _settingsStore = settingsStore;
        _watcher = watcher;
        _sessionTracker = sessionTracker;

        SourceInitialized += (_, _) => NativeMethods.EnableDarkRoundedChrome(this);
        Loaded += OnLoaded;
        Closing += OnClosing;
    }

    public void ForceClose()
    {
        _allowExit = true;
        Close();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "osu!helper",
                "WebView2");
            Directory.CreateDirectory(userDataFolder);

            var env = await CoreWebView2Environment.CreateAsync(null, userDataFolder);
            await WebView.EnsureCoreWebView2Async(env);

            WebView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            WebView.CoreWebView2.Settings.IsStatusBarEnabled = false;
            WebView.CoreWebView2.Settings.AreDevToolsEnabled = true;
            WebView.CoreWebView2.Settings.IsNonClientRegionSupportEnabled = true;

            var wwwrootPath = ResolveWebRootFolder(userDataFolder);

            WebView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                "app.osuhelper.local",
                wwwrootPath,
                CoreWebView2HostResourceAccessKind.Allow);

            _bridge = new WebBridge(
                WebView,
                this,
                _platform,
                _coordinator,
                _overlayService,
                _apiClient,
                _settingsStore,
                _watcher,
                _sessionTracker);
            _bridge.Attach();

            await _coordinator.InitializeAsync();
            _overlayService.Start();

            WebView.CoreWebView2.Navigate("https://app.osuhelper.local/index.html");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                $"Ошибка инициализации WebView2: {ex.Message}\nУбедитесь, что установлен Microsoft Edge WebView2 Runtime.",
                "osu!helper",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!_allowExit)
        {
            var closeAction = _settingsStore.LoadSettings().CloseAction;
            if (string.Equals(closeAction, "tray", StringComparison.OrdinalIgnoreCase))
            {
                e.Cancel = true;
                Hide();
                return;
            }

            if (string.Equals(closeAction, "exit", StringComparison.OrdinalIgnoreCase))
            {
                e.Cancel = true;
                ((App)System.Windows.Application.Current).ShutdownApp();
                return;
            }

            e.Cancel = true;
            Show();
            Activate();
            _bridge?.RequestClosePrompt();
            return;
        }

        _bridge?.Dispose();
    }

    private static string ResolveWebRootFolder(string appLocalDataRoot)
    {
        var adjacentWwwroot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        if (File.Exists(Path.Combine(adjacentWwwroot, "index.html")))
            return adjacentWwwroot;

        var extractedRoot = Path.Combine(Path.GetDirectoryName(appLocalDataRoot)!, "wwwroot_bundle");
        if (Directory.Exists(extractedRoot))
            Directory.Delete(extractedRoot, recursive: true);
        Directory.CreateDirectory(extractedRoot);

        var asm = typeof(MainWindow).Assembly;
        const string prefix = "wwwroot/";
        foreach (var resName in asm.GetManifestResourceNames())
        {
            var normalized = resName.Replace('\\', '/');
            if (!normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                continue;

            var relPath = normalized[prefix.Length..].Replace('/', Path.DirectorySeparatorChar);
            var targetPath = Path.Combine(extractedRoot, relPath);
            Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);

            using var resStream = asm.GetManifestResourceStream(resName);
            if (resStream is null) continue;
            using var fs = File.Create(targetPath);
            resStream.CopyTo(fs);
        }

        return extractedRoot;
    }
}
