using Microsoft.Extensions.DependencyInjection;
using OsuHelper.Core.Analysis;
using OsuHelper.Core.Interfaces;
using OsuHelper.Core.Replays;
using OsuHelper.Core.Services;
using OsuHelper.Infrastructure.Bridge;
using OsuHelper.Infrastructure.Osu;
using OsuHelper.Infrastructure.Services;
using OsuHelper.Infrastructure.Storage;
using OsuHelper.Linux.Bridge;
using OsuHelper.Linux.Services;
using Photino.NET;

namespace OsuHelper.Linux;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        var sc = new ServiceCollection();
        sc.AddSingleton<LinuxHostPlatform>();
        sc.AddSingleton<IHostPlatform>(sp => sp.GetRequiredService<LinuxHostPlatform>());
        sc.AddSingleton<ISettingsStore, ProtectedSettingsStore>();
        sc.AddSingleton<IOfflineScoreStore, OfflineScoreStore>();
        sc.AddSingleton<HttpClient>();
        sc.AddSingleton<IOsuApiV2Client, OsuApiV2Client>();
        sc.AddSingleton<SkillAnalyzer>();
        sc.AddSingleton<BeatmapRecommender>();
        sc.AddSingleton<ReplayInspector>();
        sc.AddSingleton<SessionTracker>();
        sc.AddSingleton<OsuMemoryAndWatcher>();
        sc.AddSingleton<AppStateCoordinator>();
        sc.AddSingleton<LinuxOverlayController>();
        sc.AddSingleton<IOverlayController>(sp => sp.GetRequiredService<LinuxOverlayController>());
        sc.AddSingleton<PhotinoWindowController>();
        sc.AddSingleton<IHostWindowController>(sp => sp.GetRequiredService<PhotinoWindowController>());
        sc.AddSingleton<SharedWebBridge>();

        using var services = sc.BuildServiceProvider();

        var platform = services.GetRequiredService<LinuxHostPlatform>();
        var coordinator = services.GetRequiredService<AppStateCoordinator>();
        var overlay = services.GetRequiredService<LinuxOverlayController>();
        var windowController = services.GetRequiredService<PhotinoWindowController>();
        var bridge = services.GetRequiredService<SharedWebBridge>();

        var iconPath = LinuxEmbeddedAssets.EnsureIconFile();

        var mainWindow = new PhotinoWindow()
            .SetTitle("osu!helper — AI Coach & Analytics")
            .SetUseOsDefaultSize(false)
            .SetSize(980, 640)
            .SetMinSize(880, 560)
            .Center()
            .SetResizable(true)
            .SetNotificationsEnabled(true)
            .SetContextMenuEnabled(false)
            .SetDevToolsEnabled(true)
            .RegisterCustomSchemeHandler("app", LinuxEmbeddedAssets.HandleCustomScheme)
            .RegisterWebMessageReceivedHandler((_, raw) =>
            {
                _ = Task.Run(() => bridge.HandleRawMessageAsync(raw));
            });

        if (!string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath))
            mainWindow.SetIconFile(iconPath);

        var uiThreadId = Environment.CurrentManagedThreadId;
        platform.AttachMainWindow(mainWindow, uiThreadId);
        overlay.AttachHost(mainWindow, bridge.HandleRawMessageAsync, iconPath, uiThreadId);
        windowController.Attach(mainWindow, overlay, uiThreadId);

        coordinator.ToastTriggered += overlay.ShowToast;

        mainWindow.RegisterWindowCreatedHandler((_, _) =>
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await coordinator.InitializeAsync();
                }
                catch
                {
                    // Initialization error is surfaced via LastLoadError state snapshot.
                }
            });
        });

        mainWindow.Load("app://localhost/index.html");
        mainWindow.WaitForClose();

        coordinator.ToastTriggered -= overlay.ShowToast;
        bridge.Dispose();
        overlay.Dispose();
        coordinator.Dispose();
    }
}
