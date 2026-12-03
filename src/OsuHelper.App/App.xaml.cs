using System.Drawing;
using System.Net.Http;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using OsuHelper.App.Services;
using OsuHelper.Core.Analysis;
using OsuHelper.Core.Interfaces;
using OsuHelper.Core.Localization;
using OsuHelper.Core.Replays;
using OsuHelper.Core.Services;
using OsuHelper.Infrastructure.Interop;
using OsuHelper.Infrastructure.Osu;
using OsuHelper.Infrastructure.Services;
using OsuHelper.Infrastructure.Storage;
using Application = System.Windows.Application;

namespace OsuHelper.App;

public partial class App : Application
{
    private ServiceProvider? _services;
    private System.Windows.Forms.NotifyIcon? _trayIcon;
    private System.Windows.Forms.ToolStripItem? _trayOpenItem;
    private System.Windows.Forms.ToolStripItem? _trayOverlayItem;
    private System.Windows.Forms.ToolStripItem? _trayExitItem;
    private MainWindow? _mainWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var sc = new ServiceCollection();
        sc.AddSingleton<IHostPlatform, WindowsHostPlatform>();
        sc.AddSingleton<ISettingsStore, ProtectedSettingsStore>();
        sc.AddSingleton<IOfflineScoreStore, OfflineScoreStore>();
        sc.AddSingleton<HttpClient>();
        sc.AddSingleton<IOsuApiV2Client, OsuApiV2Client>();
        sc.AddSingleton<SkillAnalyzer>();
        sc.AddSingleton<BeatmapRecommender>();
        sc.AddSingleton<ReplayInspector>();
        sc.AddSingleton<SessionTracker>();
        sc.AddSingleton<OsuMemoryAndWatcher>();
        sc.AddSingleton<GlobalHotkeyService>();
        sc.AddSingleton<ForegroundZOrderWatcher>();
        sc.AddSingleton<AppStateCoordinator>();
        sc.AddSingleton<OverlayService>();
        sc.AddSingleton<IOverlayController>(sp => sp.GetRequiredService<OverlayService>());
        sc.AddSingleton<MainWindow>();

        _services = sc.BuildServiceProvider();

        InitializeTrayIcon();
        _mainWindow = _services.GetRequiredService<MainWindow>();
        MainWindow = _mainWindow;
        _mainWindow.Show();
    }

    private void InitializeTrayIcon()
    {
        var lang = _services?.GetRequiredService<ISettingsStore>().LoadSettings().Language ?? "en";
        var menu = new System.Windows.Forms.ContextMenuStrip();
        _trayOpenItem = menu.Items.Add("", null, (_, _) => ShowMainWindow());
        _trayOverlayItem = menu.Items.Add("", null, (_, _) => _services?.GetRequiredService<OverlayService>().ToggleOverlay());
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        _trayExitItem = menu.Items.Add("", null, (_, _) => ShutdownApp());

        Icon trayIconImage = SystemIcons.Application;
        try
        {
            var iconStream = GetResourceStream(new Uri("pack://application:,,,/Assets/osu-helper.ico"))?.Stream;
            if (iconStream is not null)
                trayIconImage = new Icon(iconStream);
        }
        catch
        {
            // Fallback to default application icon.
        }

        _trayIcon = new System.Windows.Forms.NotifyIcon
        {
            Icon = trayIconImage,
            Visible = true,
            ContextMenuStrip = menu
        };
        _trayIcon.DoubleClick += (_, _) => ShowMainWindow();
        UpdateTrayLanguage(lang);
    }

    public void UpdateTrayLanguage(string lang)
    {
        if (_trayOpenItem is not null) _trayOpenItem.Text = L10n.T(lang, "Open osu!helper", "Открыть osu!helper");
        if (_trayOverlayItem is not null) _trayOverlayItem.Text = L10n.T(lang, "Toggle Overlay", "Переключить оверлей");
        if (_trayExitItem is not null) _trayExitItem.Text = L10n.T(lang, "Exit", "Выход");
        if (_trayIcon is not null) _trayIcon.Text = L10n.T(lang, "osu!helper — AI Coach & Overlay", "osu!helper — Тренер и оверлей");
    }

    private void ShowMainWindow()
    {
        if (_mainWindow is null) return;
        _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized)
            _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
    }

    public void ShutdownApp()
    {
        _trayIcon?.Dispose();
        _trayIcon = null;
        _mainWindow?.ForceClose();
        _services?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _trayIcon?.Dispose();
        _services?.Dispose();
        base.OnExit(e);
    }
}
