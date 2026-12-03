using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using OsuHelper.Core.Interfaces;
using OsuHelper.Core.Localization;
using OsuHelper.Core.Models;
using OsuHelper.Core.Services;
using OsuHelper.Infrastructure.Osu;
using OsuHelper.Infrastructure.Services;

namespace OsuHelper.Infrastructure.Bridge;

public sealed class SharedWebBridge : IDisposable
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly IHostWindowController _window;
    private readonly IHostPlatform _platform;
    private readonly AppStateCoordinator _coordinator;
    private readonly IOverlayController _overlayController;
    private readonly IOsuApiV2Client _apiClient;
    private readonly ISettingsStore _settingsStore;
    private readonly OsuMemoryAndWatcher _watcher;
    private readonly SessionTracker _sessionTracker;

    public SharedWebBridge(
        IHostWindowController window,
        IHostPlatform platform,
        AppStateCoordinator coordinator,
        IOverlayController overlayController,
        IOsuApiV2Client apiClient,
        ISettingsStore settingsStore,
        OsuMemoryAndWatcher watcher,
        SessionTracker sessionTracker)
    {
        _window = window;
        _platform = platform;
        _coordinator = coordinator;
        _overlayController = overlayController;
        _apiClient = apiClient;
        _settingsStore = settingsStore;
        _watcher = watcher;
        _sessionTracker = sessionTracker;

        _coordinator.StateChanged += OnCoordinatorStateChanged;
        _overlayController.OverlayExpansionChanged += OnOverlayExpansionChanged;
        _overlayController.DisplayStateMayHaveChanged += OnCoordinatorStateChanged;
    }

    public DashboardSnapshotDto BuildDashboardSnapshot()
    {
        var settings = _settingsStore.LoadSettings();
        var (isFullscreen, cfgFound, cfgPath, fsWarning) = _coordinator.GetOsuDisplayStatus();

        return new DashboardSnapshotDto
        {
            Platform = _platform.Info.Platform,
            SupportsSystemTray = _platform.Info.SupportsSystemTray,
            SupportsFramelessWindowControls = _platform.Info.SupportsFramelessWindowControls,
            DefaultOsuPathPlaceholder = _platform.Info.DefaultOsuPathPlaceholder,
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
            OverlayExpanded = _overlayController.IsExpanded
        };
    }

    public async Task HandleRawMessageAsync(string rawJson)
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
                _ => throw new InvalidOperationException($"Unknown action: {req.Action}")
            };

            SendResponse(req.Id, ok: true, data: result, error: null);
        }
        catch (Exception ex)
        {
            if (req is not null)
                SendResponse(req.Id, ok: false, data: null, error: ex.Message);
        }
    }

    public void RequestClosePrompt() => PushEvent("closePromptRequested", new { });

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
        _overlayController.UpdateHotkey(settings.OverlayHotkey);

        if (!string.Equals(settings.OsuInstallPath, _watcher.ActiveOsuPath, PathComparison))
            _watcher.ConfigureWatchPath(settings.OsuInstallPath);

        if (!string.Equals(prevLang, settings.Language, StringComparison.OrdinalIgnoreCase))
        {
            _window.RunOnUiThread(() => _window.UpdateTrayLanguage(settings.Language));
            await _coordinator.RefreshLanguageAsync();
        }

        return BuildDashboardSnapshot();
    }

    private object HandleBrowseOsuFolder()
    {
        var lang = _settingsStore.LoadSettings().Language;
        var title = L10n.T(lang,
            "Select your osu! game folder (containing osu!.exe, osu!.db, or Songs)",
            "Выберите папку с установленной игрой osu! (где лежит osu!.exe, osu!.db или Songs)");
        var selected = _platform.BrowseOsuDirectory(title);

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
            throw new FileNotFoundException("Replay file (.osr) not found.", path);

        return await _coordinator.InspectLocalReplayAsync(path);
    }

    private async Task<ReplayAnalysis?> HandleBrowseReplayAsync()
    {
        var lang = _settingsStore.LoadSettings().Language;
        var title = L10n.T(lang, "Select an osu! replay file (.osr)", "Выберите файл реплея osu! (.osr)");

        string? initialDir = null;
        if (!string.IsNullOrWhiteSpace(_watcher.ActiveOsuPath))
        {
            var replays = Path.Combine(_watcher.ActiveOsuPath, "Replays");
            var dataR = Path.Combine(_watcher.ActiveOsuPath, "Data", "r");
            if (Directory.Exists(replays)) initialDir = replays;
            else if (Directory.Exists(dataR)) initialDir = dataR;
        }

        var chosenFile = _platform.BrowseReplayFile(title, initialDir);
        if (string.IsNullOrWhiteSpace(chosenFile) || !File.Exists(chosenFile))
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
        _overlayController.ToggleOverlay();
        return new { expanded = _overlayController.IsExpanded };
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

        if (!_platform.Info.SupportsSystemTray && action == "tray")
            action = "exit";

        if (remember && action is "tray" or "exit")
        {
            var settings = _settingsStore.LoadSettings();
            settings.CloseAction = action;
            _settingsStore.SaveSettings(settings);
            PushEvent("stateUpdated", BuildDashboardSnapshot());
        }

        _window.RunOnUiThread(() =>
        {
            if (action == "exit")
                _window.ExitApplication();
            else
                _window.HideToTrayOrMinimize();
        });

        return new { action, remember };
    }

    private object HandleWindowAction(JsonElement? payload)
    {
        var cmd = payload?.TryGetProperty("command", out var c) == true ? c.GetString() : string.Empty;
        _window.RunOnUiThread(() =>
        {
            switch (cmd)
            {
                case "minimize":
                    _window.MinimizeWindow();
                    break;
                case "maximize":
                    _window.ToggleMaximizeWindow();
                    break;
                case "minimizeToTray":
                    _window.HideToTrayOrMinimize();
                    break;
                case "exitApp":
                    _window.ExitApplication();
                    break;
                case "close":
                    _window.CloseWindow();
                    break;
                case "drag":
                    _window.BeginDragWindow();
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
        _window.RunOnUiThread(() => _window.PostJsonMessage(msg));
    }

    private void PushEvent(string eventName, object payload)
    {
        var msg = JsonSerializer.Serialize(new { type = "event", eventName, payload }, JsonOptions);
        _window.RunOnUiThread(() => _window.PostJsonMessage(msg));
    }

    public void Dispose()
    {
        _coordinator.StateChanged -= OnCoordinatorStateChanged;
        _overlayController.OverlayExpansionChanged -= OnOverlayExpansionChanged;
        _overlayController.DisplayStateMayHaveChanged -= OnCoordinatorStateChanged;
    }

    private sealed class BridgeRequest
    {
        public string Id { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public JsonElement? Payload { get; set; }
    }

    public sealed class DashboardSnapshotDto
    {
        public string Platform { get; set; } = "windows";
        public bool SupportsSystemTray { get; set; } = true;
        public bool SupportsFramelessWindowControls { get; set; } = true;
        public string DefaultOsuPathPlaceholder { get; set; } = @"C:\Users\...\AppData\Local\osu!";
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

    public sealed class DisplayStatusDto
    {
        public bool IsExclusiveFullscreen { get; set; }
        public bool ConfigFound { get; set; }
        public string ConfigPath { get; set; } = string.Empty;
        public string WarningMessage { get; set; } = string.Empty;
    }

    public sealed class SettingsViewDto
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
