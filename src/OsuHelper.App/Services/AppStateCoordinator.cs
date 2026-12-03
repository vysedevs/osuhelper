using System.Diagnostics;
using OsuHelper.Core.Analysis;
using OsuHelper.Core.Interfaces;
using OsuHelper.Core.Localization;
using OsuHelper.Core.Models;
using OsuHelper.Core.Replays;
using OsuHelper.Core.Services;
using OsuHelper.Infrastructure.Interop;
using OsuHelper.Infrastructure.Osu;

namespace OsuHelper.App.Services;

public sealed class AppStateCoordinator : IDisposable
{
    private readonly ISettingsStore _settingsStore;
    private readonly IOfflineScoreStore _offlineStore;
    private readonly IOsuApiV2Client _apiClient;
    private readonly SkillAnalyzer _skillAnalyzer;
    private readonly BeatmapRecommender _recommender;
    private readonly OsuMemoryAndWatcher _watcher;
    private readonly SessionTracker _sessionTracker;
    private readonly CancellationTokenSource _cts = new();
    private readonly HashSet<long> _seenApiScoreIds = [];
    private readonly SemaphoreSlim _pollGate = new(1, 1);

    private bool _apiBaselineSeeded;
    private Task? _pollerTask;

    public OsuUserProfile? CurrentProfile { get; private set; }
    public List<OsuScore> CurrentBestScores { get; private set; } = [];
    public SkillProfile? CurrentSkillProfile { get; private set; }
    public RecommendationBundle? CurrentRecommendations { get; private set; }
    public ReplayAnalysis? LatestReplay { get; private set; }
    public SessionStats CurrentSession => _sessionTracker.GetSnapshot(_settingsStore.LoadSettings().Language);
    public string? LastLoadError { get; private set; }
    public bool IsOsuOnline { get; private set; }
    public string OfflineScoresPath => _offlineStore.StorageFilePath;

    public event Action? StateChanged;
    public event Action<CoachToastData>? ToastTriggered;
    public event Action<ReplayAnalysis>? ReplayUpdated;

    public AppStateCoordinator(
        ISettingsStore settingsStore,
        IOfflineScoreStore offlineStore,
        IOsuApiV2Client apiClient,
        SkillAnalyzer skillAnalyzer,
        BeatmapRecommender recommender,
        OsuMemoryAndWatcher watcher,
        SessionTracker sessionTracker)
    {
        _settingsStore = settingsStore;
        _offlineStore = offlineStore;
        _apiClient = apiClient;
        _skillAnalyzer = skillAnalyzer;
        _recommender = recommender;
        _watcher = watcher;
        _sessionTracker = sessionTracker;

        _watcher.OnlineReplayAnalyzed += OnWatcherOnlineReplayAnalyzed;
        _watcher.OfflineReplayCompleted += OnWatcherOfflineReplayCompleted;
        _watcher.OsuPathUpdated += _ => StateChanged?.Invoke();
    }

    public async Task InitializeAsync()
    {
        _watcher.Initialize();
        var settings = _settingsStore.LoadSettings();

        IsOsuOnline = await _apiClient.IsOsuReachableAsync(forceCheck: true);

        if (IsOsuOnline && !string.IsNullOrWhiteSpace(settings.LastUsername))
        {
            await LoadPlayerAsync(settings.LastUsername);
        }
        else if (!IsOsuOnline)
        {
            RestoreTodayOfflinePlays(settings.Language);
        }

        var locals = _watcher.GetRecentLocalReplays(1);
        if (locals.Count > 0)
        {
            try
            {
                LatestReplay = await _watcher.InspectReplayPathAsync(locals[0].FilePath);
            }
            catch
            {
                // Keep LatestReplay null if local file cannot be parsed.
            }
        }

        StartRecentScorePolling();
        StateChanged?.Invoke();
    }

    private void RestoreTodayOfflinePlays(string lang)
    {
        foreach (var rec in _offlineStore.LoadTodayRecords())
        {
            _sessionTracker.RecordPlay(new SessionPlayEntry
            {
                Id = rec.Id,
                Timestamp = rec.Timestamp,
                Title = rec.Title,
                BeatmapId = rec.BeatmapId,
                Mods = rec.Mods,
                Accuracy = rec.Accuracy,
                Pp = 0,
                Rank = rec.Grade,
                MaxCombo = rec.MaxCombo,
                IsFullCombo = rec.IsFullCombo,
                IsChoke = rec.IsChoke,
                UnstableRate = rec.UnstableRate,
                Source = L10n.T(lang, "Local file (offline)", "Локальный файл (офлайн)")
            }, lang: lang);
        }
    }

    public async Task RefreshLanguageAsync()
    {
        var settings = _settingsStore.LoadSettings();
        var lang = settings.Language;

        if (CurrentProfile is not null && CurrentBestScores.Count > 0)
        {
            CurrentSkillProfile = _skillAnalyzer.Analyze(CurrentProfile, CurrentBestScores, null, lang);
            if (IsOsuOnline)
            {
                try
                {
                    CurrentRecommendations = await _recommender.RecommendAsync(
                        CurrentSkillProfile, CurrentBestScores, settings.MirrorProvider, CancellationToken.None, lang);
                }
                catch
                {
                    // Keep existing recommendations if offline.
                }
            }
        }

        if (LatestReplay is not null && !string.IsNullOrWhiteSpace(LatestReplay.FilePath) && System.IO.File.Exists(LatestReplay.FilePath))
        {
            try
            {
                LatestReplay = await _watcher.InspectReplayPathAsync(LatestReplay.FilePath);
            }
            catch
            {
                // Ignore if file moved.
            }
        }

        StateChanged?.Invoke();
    }

    public async Task<(bool Success, string? ErrorMessage)> LoadPlayerAsync(string usernameOrId, CancellationToken ct = default)
    {
        var settings = _settingsStore.LoadSettings();
        var lang = settings.Language;
        var cleanUser = usernameOrId.Trim();
        if (string.IsNullOrWhiteSpace(cleanUser))
            return (false, L10n.T(lang, "Enter an osu! username or player ID.", "Введите никнейм или ID игрока osu!."));

        IsOsuOnline = await _apiClient.IsOsuReachableAsync(forceCheck: true, ct);
        if (!IsOsuOnline)
        {
            LastLoadError = L10n.T(lang,
                "No internet connection to osu.ppy.sh. Offline mode active: local records will be saved to file.",
                "Нет интернет-соединения с osu.ppy.sh. Активен офлайн-режим: рекорды сохраняются локально.");
            StateChanged?.Invoke();
            return (false, LastLoadError);
        }

        try
        {
            var profile = await _apiClient.GetUserAsync(cleanUser, ct);
            if (profile is null)
            {
                LastLoadError = L10n.T(lang,
                    $"Player «{cleanUser}» was not found in osu! API v2.",
                    $"Игрок «{cleanUser}» не найден в osu! API v2.");
                StateChanged?.Invoke();
                return (false, LastLoadError);
            }

            var bestScores = await _apiClient.GetUserBestScoresAsync(profile.Id.ToString(), 100, ct);
            await _apiClient.EnrichScoresWithAttributesAsync(bestScores, maxConcurrent: 4, ct);

            settings.LastUsername = profile.Username;
            _settingsStore.SaveSettings(settings);

            var skillProfile = _skillAnalyzer.Analyze(profile, bestScores, CurrentSkillProfile, lang);
            var bundle = await _recommender.RecommendAsync(skillProfile, bestScores, settings.MirrorProvider, ct, lang);

            CurrentProfile = profile;
            CurrentBestScores = bestScores;
            CurrentSkillProfile = skillProfile;
            CurrentRecommendations = bundle;
            LastLoadError = null;
            _seenApiScoreIds.Clear();
            _apiBaselineSeeded = false;
            _sessionTracker.SetBaselinePp(profile.Pp);

            await PollRecentApiScoresOnceAsync(ct);

            StateChanged?.Invoke();
            return (true, null);
        }
        catch (Exception ex)
        {
            LastLoadError = ex.Message;
            StateChanged?.Invoke();
            return (false, ex.Message);
        }
    }

    public void ClearActiveProfile()
    {
        var settings = _settingsStore.LoadSettings();
        settings.LastUsername = string.Empty;
        _settingsStore.SaveSettings(settings);

        CurrentProfile = null;
        CurrentBestScores = [];
        CurrentSkillProfile = null;
        CurrentRecommendations = null;
        LastLoadError = null;
        _seenApiScoreIds.Clear();
        _apiBaselineSeeded = false;
        StateChanged?.Invoke();
    }

    public async Task<ReplayAnalysis> InspectLocalReplayAsync(string filePath, CancellationToken ct = default)
    {
        var analysis = await _watcher.InspectReplayPathAsync(filePath, ct);
        LatestReplay = analysis;
        ReplayUpdated?.Invoke(analysis);
        StateChanged?.Invoke();
        return analysis;
    }

    public (bool IsExclusiveFullscreen, bool ConfigFound, string? ConfigPath, string WarningMessage) GetOsuDisplayStatus()
    {
        var lang = _settingsStore.LoadSettings().Language;
        NativeMethods.TryGetOsuWindowInfo(out _, out _, out bool isD3dExclusive);
        var cfg = OsuConfigHelper.ReadDisplayConfig(_watcher.ActiveOsuPath);
        bool isFullscreen = isD3dExclusive || cfg.IsFullscreenEnabledInConfig;

        string msg = isFullscreen
            ? L10n.T(lang,
                "To show the overlay above osu!, enable \"Borderless\" window mode in osu! settings.",
                "Для отображения оверлея поверх игры включите режим «Без рамки» (Borderless) в настройках osu!")
            : string.Empty;

        return (isFullscreen, cfg.ConfigFound, cfg.ConfigFilePath, msg);
    }

    public (bool Success, string Message) EnableBorderlessInOsuConfig()
    {
        var bounds = System.Windows.Forms.Screen.PrimaryScreen?.Bounds ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);
        var result = OsuConfigHelper.EnableBorderlessMode(_watcher.ActiveOsuPath, bounds.Width, bounds.Height);
        StateChanged?.Invoke();
        return result;
    }

    public void LaunchUrlExternal(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    private void OnWatcherOnlineReplayAnalyzed(ReplayAnalysis analysis)
    {
        LatestReplay = analysis;
        IsOsuOnline = true;
        ReplayUpdated?.Invoke(analysis);
        StateChanged?.Invoke();

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(1400, _cts.Token);
                await PollRecentApiScoresOnceAsync(_cts.Token);
            }
            catch
            {
                // Ignore cancellation or transient network issues.
            }
        });
    }

    private void OnWatcherOfflineReplayCompleted(ReplayAnalysis analysis, CoachToastData toast)
    {
        LatestReplay = analysis;
        IsOsuOnline = false;
        ReplayUpdated?.Invoke(analysis);
        StateChanged?.Invoke();

        if (_settingsStore.LoadSettings().ShowToasts)
        {
            ToastTriggered?.Invoke(toast);
        }
    }

    public async Task PollRecentApiScoresOnceAsync(CancellationToken ct = default)
    {
        if (!await _pollGate.WaitAsync(0, ct))
            return;

        try
        {
            bool online = await _apiClient.IsOsuReachableAsync(forceCheck: true, ct);
            if (online != IsOsuOnline)
            {
                IsOsuOnline = online;
                StateChanged?.Invoke();
            }

            if (!online || CurrentProfile is null)
                return;

            var settings = _settingsStore.LoadSettings();
            var lang = settings.Language;
            if (!settings.PollRecentScores)
                return;

            var recent = await _apiClient.GetUserRecentScoresAsync(CurrentProfile.Id.ToString(), includeFails: false, limit: 10, ct);
            if (recent.Count == 0)
            {
                _apiBaselineSeeded = true;
                return;
            }

            if (!_apiBaselineSeeded)
            {
                foreach (var item in recent)
                {
                    if (item.ScoreId > 0)
                        _seenApiScoreIds.Add(item.ScoreId);
                }
                _apiBaselineSeeded = true;
                return;
            }

            var newScores = recent
                .Where(s => s.ScoreId > 0 && !_seenApiScoreIds.Contains(s.ScoreId))
                .OrderBy(s => s.CreatedAt)
                .ToList();

            foreach (var score in newScores)
            {
                _seenApiScoreIds.Add(score.ScoreId);
                if (DateTimeOffset.UtcNow - score.CreatedAt > TimeSpan.FromMinutes(15))
                    continue;

                bool isFc = score.CountMiss == 0 && (score.Perfect || score.MaxCombo >= score.Beatmap.MaxCombo * 0.96);
                bool isChoke = !isFc && score.CountMiss <= 3 && score.MaxCombo >= score.Beatmap.MaxCombo * 0.65;

                double? correlatedUr = null;
                string? coachAdvice = null;
                if (LatestReplay is not null &&
                    LatestReplay.BeatmapId == score.BeatmapId &&
                    Math.Abs((DateTimeOffset.UtcNow - LatestReplay.PlayedAt).TotalMinutes) < 5)
                {
                    correlatedUr = LatestReplay.UnstableRate > 0 ? LatestReplay.UnstableRate : null;
                    coachAdvice = LatestReplay.PracticalAdvice;
                }

                _sessionTracker.RecordPlay(new SessionPlayEntry
                {
                    Title = score.Beatmap.FullDisplayTitle,
                    BeatmapId = score.BeatmapId,
                    Mods = score.Mods,
                    Accuracy = score.Accuracy,
                    Pp = score.Pp,
                    Rank = score.Rank,
                    MaxCombo = score.MaxCombo,
                    IsFullCombo = isFc,
                    IsChoke = isChoke,
                    UnstableRate = correlatedUr,
                    Source = "osu! API v2"
                }, estimatedPpGain: score.Pp > 0 ? Math.Round(score.Pp * 0.05, 2) : null, lang: lang);

                StateChanged?.Invoke();

                if (settings.ShowToasts)
                {
                    ToastTriggered?.Invoke(new CoachToastData
                    {
                        Title = score.Beatmap.FullDisplayTitle,
                        Subtitle = $"{(score.Mods.Count > 0 ? string.Join("+", score.Mods) : "NM")} • {score.MaxCombo}x",
                        PpText = score.Pp > 0 ? $"{score.Pp:F0} pp" : (isFc ? "FC!" : $"{score.CountMiss} miss"),
                        AccuracyText = $"{score.Accuracy:F2}%",
                        UnstableRateText = correlatedUr.HasValue ? $"UR {correlatedUr.Value:F1}" : "API v2",
                        SkillDeltaText = isFc
                            ? L10n.T(lang, "Great FC!", "Отличный FC!")
                            : (isChoke ? L10n.T(lang, "Close Choke", "Близкий Choke") : L10n.T(lang, "API v2 Score", "Скор API v2")),
                        CoachTip = coachAdvice ?? (isChoke
                            ? L10n.T(lang,
                                $"So close to FC ({score.CountMiss} misses). Lock in your rhythm and try again.",
                                $"Не хватило чуть-чуть до FC ({score.CountMiss} промаха). Зафиксируйте темп.")
                            : L10n.T(lang,
                                "Score fetched from osu! API v2 and added to session.",
                                "Скор получен из osu! API v2 и добавлен в сессию.")),
                        IsChokeOrMiss = score.CountMiss > 0,
                        Grade = score.Rank
                    });
                }
            }
        }
        catch
        {
            // Transient network failure handled gracefully on next poll cycle.
        }
        finally
        {
            _pollGate.Release();
        }
    }

    private void StartRecentScorePolling()
    {
        _pollerTask = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
            try
            {
                while (await timer.WaitForNextTickAsync(_cts.Token))
                {
                    await PollRecentApiScoresOnceAsync(_cts.Token);
                }
            }
            catch (OperationCanceledException)
            {
                // Clean shutdown.
            }
        });
    }

    public void Dispose()
    {
        _watcher.OnlineReplayAnalyzed -= OnWatcherOnlineReplayAnalyzed;
        _watcher.OfflineReplayCompleted -= OnWatcherOfflineReplayCompleted;
        _cts.Cancel();
        _cts.Dispose();
        _pollGate.Dispose();
    }
}
