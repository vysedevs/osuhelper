using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using OsuHelper.App.Services;
using OsuHelper.Core.Interfaces;
using OsuHelper.Core.Models;
using OsuHelper.Core.Services;
using OsuHelper.Infrastructure.Interop;
using OsuHelper.Infrastructure.Osu;
using Application = System.Windows.Application;

namespace OsuHelper.App.Bridge;

public sealed class WebBridge : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private readonly WebView2 _webView;
    private readonly Window _hostWindow;
    private readonly AppStateCoordinator _coordinator;
    private readonly OverlayService _overlayService;
    private readonly IOsuApiV2Client _apiClient;
    private readonly ISettingsStore _settingsStore;
    private readonly OsuMemoryAndWatcher _watcher;
    private readonly SessionTracker _sessionTracker;

    public WebBridge(
        WebView2 webView,
        Window hostWindow,
        AppStateCoordinator coordinator,
        OverlayService overlayService,
        IOsuApiV2Client apiClient,
        ISettingsStore settingsStore,
        OsuMemoryAndWatcher watcher,
        SessionTracker sessionTracker)
    {
        _webView = webView;
        _hostWindow = hostWindow;
        _coordinator = coordinator;
        _overlayService = overlayService;
        _apiClient = apiClient;
        _settingsStore = settingsStore;
        _watcher = watcher;
        _sessionTracker = sessionTracker;

        _coordinator.StateChanged += OnCoordinatorStateChanged;
        _overlayService.OverlayExpansionChanged += OnOverlayExpansionChanged;
        _overlayService.DisplayStateMayHaveChanged += OnCoordinatorStateChanged;
    }

    public void Attach()
    {
        _webView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        _ = HandleMessageAsync(e.WebMessageAsJson);
    }

    private async Task HandleMessageAsync(string rawJson)
    {
        BridgeRequest? req = null;
        try
        {
            req = JsonSerializer.Deserialize<BridgeRequest>(rawJson, JsonOptions);
            if (req is null || string.IsNullOrWhiteSpace(req.Action))
                return;

            object? result = req.Action switch
            {
                "bootstrap" => BuildDashboardSnapshot(),
                "loadPlayer" => await HandleLoadPlayerAsync(req.Payload),
                "logoutUser" => HandleLogoutUser(),
                "testConnection" => await HandleTestConnectionAsync(),
                "saveSettings" => await HandleSaveSettingsAsync(req.Payload),
                "browseOsuFolder" => HandleBrowseOsuFolder(),
                "enableBorderlessMode" => HandleEnableBorderlessMode(),
                "inspectReplayFile" => await HandleInspectReplayFileAsync(req.Payload),
                "browseAndInspectReplay" => await HandleBrowseReplayAsync(),
                "launchUrl" => HandleLaunchUrl(req.Payload),
                "toggleOverlay" => HandleToggleOverlay(),
                "resetSession" => HandleResetSession(),
                "resolveClose" => HandleResolveClose(req.Payload),
                "windowAction" => HandleWindowAction(req.Payload),
                _ => throw new InvalidOperationException($"Неизвестное действие: {req.Action}")
            };

            SendResponse(req.Id, ok: true, data: result, error: null);
        }
        catch (Exception ex)
        {
            if (req is not null)
                SendResponse(req.Id, ok: false, data: null, error: ex.Message);
        }
    }

    private DashboardSnapshotDto BuildDashboardSnapshot()
    {
        var settings = _settingsStore.LoadSettings();
        var (isFullscreen, cfgFound, cfgPath, fsWarning) = _coordinator.GetOsuDisplayStatus();

        return new DashboardSnapshotDto
        {
            Profile = _coordinator.CurrentProfile,
            BestScores = _coordinator.CurrentBestScores.Take(25).ToList(),
            SkillProfile = _coordinator.CurrentSkillProfile,
            Recommendations = _coordinator.CurrentRecommendations,
            LatestReplay = _coordinator.LatestReplay,
            RecentLocalReplays = _watcher.GetRecentLocalReplays(15),
            Session = _coordinator.CurrentSession,
            LastError = _coordinator.LastLoadError,
            IsOsuOnline = _coordinator.IsOsuOnline,
            OfflineScoresPath = _coordinator.OfflineScoresPath,
            DisplayStatus = new DisplayStatusDto
            {
                IsExclusiveFullscreen = isFullscreen,
                ConfigFound = cfgFound,
                ConfigPath = cfgPath ?? string.Empty,
                WarningMessage = fsWarning
            },
            Settings = new SettingsViewDto
            {
                OsuInstallPath = settings.OsuInstallPath ?? string.Empty,
                AutoDetectedOsuPath = settings.AutoDetectedOsuPath ?? string.Empty,
                ActiveOsuPath = _watcher.ActiveOsuPath ?? string.Empty,
                IndexedBeatmapsCount = _watcher.IndexedLocalBeatmapsCount,
                LocalScoresCount = _watcher.LocalScoreEntriesCount,
                LastUsername = settings.LastUsername,
                OverlayHotkey = settings.OverlayHotkey,
                MirrorProvider = settings.MirrorProvider,
                Language = settings.Language,
                CloseAction = settings.CloseAction,
                ShowToasts = settings.ShowToasts,
                PollRecentScores = settings.PollRecentScores
            },
            OverlayExpanded = _overlayService.IsExpanded
        };
    }

    private async Task<object> HandleLoadPlayerAsync(JsonElement? payload)
    {
        string username = payload?.TryGetProperty("username", out var u) == true ? u.GetString() ?? string.Empty : string.Empty;
        var (success, error) = await _coordinator.LoadPlayerAsync(username);
        return new
        {
            success,
            error,
            snapshot = BuildDashboardSnapshot()
        };
    }

    private DashboardSnapshotDto HandleLogoutUser()
    {
        _coordinator.ClearActiveProfile();
        return BuildDashboardSnapshot();
    }

    private async Task<object> HandleTestConnectionAsync()
    {
        var (success, message, expiresAt) = await _apiClient.TestConnectionAsync();
        return new { success, message, expiresAt };
    }

    private async Task<object> HandleSaveSettingsAsync(JsonElement? payload)
    {
        if (payload is null)
            throw new ArgumentException("Missing settings payload.");

        var settings = _settingsStore.LoadSettings();
        var prevLang = settings.Language;

        if (payload.Value.TryGetProperty("osuInstallPath", out var osuEl))
            settings.OsuInstallPath = osuEl.GetString()?.Trim();

        if (payload.Value.TryGetProperty("overlayHotkey", out var hkEl))
            settings.OverlayHotkey = hkEl.GetString()?.Trim() ?? "F9";

        if (payload.Value.TryGetProperty("mirrorProvider", out var mpEl))
            settings.MirrorProvider = mpEl.GetString()?.Trim() ?? "Nerinyan";

        if (payload.Value.TryGetProperty("language", out var langEl))
        {
            var nextLang = langEl.GetString()?.Trim();
            settings.Language = string.Equals(nextLang, "ru", StringComparison.OrdinalIgnoreCase) ? "ru" : "en";
        }

        if (payload.Value.TryGetProperty("closeAction", out var closeEl))
        {
            var ca = closeEl.GetString()?.Trim()?.ToLowerInvariant();
            settings.CloseAction = ca is "tray" or "exit" ? ca : "ask";
        }

        if (payload.Value.TryGetProperty("showToasts", out var toastEl))
            settings.ShowToasts = toastEl.GetBoolean();

        if (payload.Value.TryGetProperty("pollRecentScores", out var pollEl))
            settings.PollRecentScores = pollEl.GetBoolean();

        _settingsStore.SaveSettings(settings);
        _overlayService.UpdateHotkey(settings.OverlayHotkey);

        if (!string.Equals(settings.OsuInstallPath, _watcher.ActiveOsuPath, StringComparison.OrdinalIgnoreCase))
            _watcher.ConfigureWatchPath(settings.OsuInstallPath);

        if (!string.Equals(prevLang, settings.Language, StringComparison.OrdinalIgnoreCase))
        {
            Application.Current.Dispatcher.Invoke(() => ((App)Application.Current).UpdateTrayLanguage(settings.Language));
            await _coordinator.RefreshLanguageAsync();
        }

        return BuildDashboardSnapshot();
    }

    private object HandleBrowseOsuFolder()
    {
        string? selected = null;
        Application.Current.Dispatcher.Invoke(() =>
        {
            using var dialog = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "Выберите папку с установленной игрой osu! (где лежит osu!.exe или Data/r)",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = false
            };

            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                selected = dialog.SelectedPath;
        });

        if (!string.IsNullOrWhiteSpace(selected))
        {
            var settings = _settingsStore.LoadSettings();
            settings.OsuInstallPath = selected;
            _settingsStore.SaveSettings(settings);
            _watcher.ConfigureWatchPath(selected);
        }

        return new { selectedPath = selected, isValid = OsuPathDetector.IsValidOsuDirectory(selected) };
    }

    private object HandleEnableBorderlessMode()
    {
        var (success, message) = _coordinator.EnableBorderlessInOsuConfig();
        return new { success, message, snapshot = BuildDashboardSnapshot() };
    }

    private async Task<ReplayAnalysis> HandleInspectReplayFileAsync(JsonElement? payload)
    {
        var path = payload?.TryGetProperty("filePath", out var p) == true ? p.GetString() : null;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new FileNotFoundException("Файл реплея .osr не найден.", path);

        return await _coordinator.InspectLocalReplayAsync(path);
    }

    private async Task<ReplayAnalysis?> HandleBrowseReplayAsync()
    {
        string? chosenFile = null;
        Application.Current.Dispatcher.Invoke(() =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Выберите файл реплея osu! (.osr)",
                Filter = "osu! Replay (*.osr)|*.osr|Все файлы (*.*)|*.*"
            };

            if (!string.IsNullOrWhiteSpace(_watcher.ActiveOsuPath))
            {
                var dataR = Path.Combine(_watcher.ActiveOsuPath, "Data", "r");
                var replays = Path.Combine(_watcher.ActiveOsuPath, "Replays");
                if (Directory.Exists(replays)) dlg.InitialDirectory = replays;
                else if (Directory.Exists(dataR)) dlg.InitialDirectory = dataR;
            }

            if (dlg.ShowDialog() == true)
                chosenFile = dlg.FileName;
        });

        if (string.IsNullOrWhiteSpace(chosenFile))
            return null;

        return await _coordinator.InspectLocalReplayAsync(chosenFile);
    }

    private object HandleLaunchUrl(JsonElement? payload)
    {
        var url = payload?.TryGetProperty("url", out var u) == true ? u.GetString() : null;
        if (!string.IsNullOrWhiteSpace(url))
            _coordinator.LaunchUrlExternal(url);
        return new { launched = true };
    }

    private object HandleToggleOverlay()
    {
        _overlayService.ToggleOverlay();
        return new { expanded = _overlayService.IsExpanded };
    }

    private object HandleResetSession()
    {
        _sessionTracker.Reset();
        var lang = _settingsStore.LoadSettings().Language;
        return _sessionTracker.GetSnapshot(lang);
    }

    private object HandleResolveClose(JsonElement? payload)
    {
        var action = payload?.TryGetProperty("action", out var a) == true ? a.GetString()?.ToLowerInvariant() : "tray";
        bool remember = payload?.TryGetProperty("remember", out var r) == true && r.GetBoolean();

        if (remember && action is "tray" or "exit")
        {
            var settings = _settingsStore.LoadSettings();
            settings.CloseAction = action;
            _settingsStore.SaveSettings(settings);
            PushEvent("stateUpdated", BuildDashboardSnapshot());
        }

        Application.Current.Dispatcher.BeginInvoke(() =>
        {
            if (action == "exit")
                ((App)Application.Current).ShutdownApp();
            else
                _hostWindow.Hide();
        });

        return new { action, remember };
    }

    public void RequestClosePrompt() => PushEvent("closePromptRequested", new { });

    private object HandleWindowAction(JsonElement? payload)
    {
        var cmd = payload?.TryGetProperty("command", out var c) == true ? c.GetString() : string.Empty;
        Application.Current.Dispatcher.Invoke(() =>
        {
            switch (cmd)
            {
                case "minimize":
                    _hostWindow.WindowState = WindowState.Minimized;
                    break;
                case "maximize":
                    _hostWindow.WindowState = _hostWindow.WindowState == WindowState.Maximized
                        ? WindowState.Normal
                        : WindowState.Maximized;
                    break;
                case "minimizeToTray":
                    _hostWindow.Hide();
                    break;
                case "exitApp":
                    ((App)Application.Current).ShutdownApp();
                    break;
                case "close":
                    _hostWindow.Close();
                    break;
                case "drag":
                    NativeMethods.BeginWindowDrag(_hostWindow);
                    break;
            }
        });
        return new { ok = true };
    }

    private void OnCoordinatorStateChanged() => PushEvent("stateUpdated", BuildDashboardSnapshot());
    private void OnOverlayExpansionChanged(bool expanded) => PushEvent("overlayToggled", new { expanded });

    private void SendResponse(string id, bool ok, object? data, string? error)
    {
        var msg = JsonSerializer.Serialize(new { type = "response", id, ok, data, error }, JsonOptions);
        Application.Current.Dispatcher.BeginInvoke(() =>
        {
            try
            {
                _webView.CoreWebView2?.PostWebMessageAsJson(msg);
            }
            catch
            {
                // Ignore if closing.
            }
        });
    }

    private void PushEvent(string eventName, object payload)
    {
        var msg = JsonSerializer.Serialize(new { type = "event", eventName, payload }, JsonOptions);
        Application.Current.Dispatcher.BeginInvoke(() =>
        {
            try
            {
                _webView.CoreWebView2?.PostWebMessageAsJson(msg);
            }
            catch
            {
                // Ignore if WebView2 isn't ready yet or is closing.
            }
        });
    }

    public void Dispose()
    {
        _coordinator.StateChanged -= OnCoordinatorStateChanged;
        _overlayService.OverlayExpansionChanged -= OnOverlayExpansionChanged;
        _overlayService.DisplayStateMayHaveChanged -= OnCoordinatorStateChanged;
    }

    private sealed class BridgeRequest
    {
        public string Id { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public JsonElement? Payload { get; set; }
    }

    private sealed class DashboardSnapshotDto
    {
        public OsuUserProfile? Profile { get; set; }
        public List<OsuScore> BestScores { get; set; } = [];
        public SkillProfile? SkillProfile { get; set; }
        public RecommendationBundle? Recommendations { get; set; }
        public ReplayAnalysis? LatestReplay { get; set; }
        public List<LocalReplayFileInfo> RecentLocalReplays { get; set; } = [];
        public SessionStats? Session { get; set; }
        public string? LastError { get; set; }
        public bool IsOsuOnline { get; set; }
        public string OfflineScoresPath { get; set; } = string.Empty;
        public DisplayStatusDto DisplayStatus { get; set; } = new();
        public SettingsViewDto? Settings { get; set; }
        public bool OverlayExpanded { get; set; }
    }

    private sealed class DisplayStatusDto
    {
        public bool IsExclusiveFullscreen { get; set; }
        public bool ConfigFound { get; set; }
        public string ConfigPath { get; set; } = string.Empty;
        public string WarningMessage { get; set; } = string.Empty;
    }

    private sealed class SettingsViewDto
    {
        public string OsuInstallPath { get; set; } = string.Empty;
        public string AutoDetectedOsuPath { get; set; } = string.Empty;
        public string ActiveOsuPath { get; set; } = string.Empty;
        public int IndexedBeatmapsCount { get; set; }
        public int LocalScoresCount { get; set; }
        public string LastUsername { get; set; } = string.Empty;
        public string OverlayHotkey { get; set; } = "F9";
        public string MirrorProvider { get; set; } = "Nerinyan";
        public string Language { get; set; } = "en";
        public string CloseAction { get; set; } = "ask";
        public bool ShowToasts { get; set; }
        public bool PollRecentScores { get; set; }
    }
}
