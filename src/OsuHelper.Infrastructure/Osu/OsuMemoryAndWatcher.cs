using System.IO;
using OsuHelper.Core.Interfaces;
using OsuHelper.Core.Localization;
using OsuHelper.Core.Models;
using OsuHelper.Core.Replays;
using OsuHelper.Core.Services;

namespace OsuHelper.Infrastructure.Osu;

public sealed class OsuMemoryAndWatcher : IDisposable
{
    private readonly ISettingsStore _settingsStore;
    private readonly IOfflineScoreStore _offlineStore;
    private readonly IOsuApiV2Client _apiClient;
    private readonly ReplayInspector _replayInspector;
    private readonly SessionTracker _sessionTracker;
    private readonly OsuDatabaseReader _dbReader = new();
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly HashSet<string> _processedPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _sync = new();

    private Dictionary<string, LocalBeatmapEntry> _localBeatmaps = new(StringComparer.OrdinalIgnoreCase);
    private string? _activeOsuPath;

    public event Action<ReplayAnalysis>? OnlineReplayAnalyzed;
    public event Action<ReplayAnalysis, CoachToastData>? OfflineReplayCompleted;
    public event Action<string?>? OsuPathUpdated;

    public OsuMemoryAndWatcher(
        ISettingsStore settingsStore,
        IOfflineScoreStore offlineStore,
        IOsuApiV2Client apiClient,
        ReplayInspector replayInspector,
        SessionTracker sessionTracker)
    {
        _settingsStore = settingsStore;
        _offlineStore = offlineStore;
        _apiClient = apiClient;
        _replayInspector = replayInspector;
        _sessionTracker = sessionTracker;
    }

    public string? ActiveOsuPath => _activeOsuPath;
    public int IndexedLocalBeatmapsCount => _localBeatmaps.Count;
    public int LocalScoreEntriesCount { get; private set; }

    public void Initialize()
    {
        var settings = _settingsStore.LoadSettings();
        var detected = OsuPathDetector.DetectOsuDirectory();
        if (!string.IsNullOrWhiteSpace(detected))
        {
            settings.AutoDetectedOsuPath = detected;
            if (string.IsNullOrWhiteSpace(settings.OsuInstallPath))
                settings.OsuInstallPath = detected;
            _settingsStore.SaveSettings(settings);
        }

        var effectivePath = OsuPathDetector.IsValidOsuDirectory(settings.OsuInstallPath)
            ? settings.OsuInstallPath
            : detected;

        ConfigureWatchPath(effectivePath);
    }

    public void ConfigureWatchPath(string? osuRoot)
    {
        lock (_sync)
        {
            DisposeWatchers();
            _activeOsuPath = OsuPathDetector.IsValidOsuDirectory(osuRoot) ? osuRoot : null;
            _localBeatmaps.Clear();
            LocalScoreEntriesCount = 0;

            if (_activeOsuPath is null)
            {
                OsuPathUpdated?.Invoke(null);
                return;
            }

            var rootSnapshot = _activeOsuPath;
            _ = Task.Run(() =>
            {
                _localBeatmaps = _dbReader.ReadBeatmapIndex(rootSnapshot);
                LocalScoreEntriesCount = _dbReader.CountLocalScores(rootSnapshot);
            });

            foreach (var folder in OsuPathDetector.GetReplayWatchFolders(rootSnapshot))
            {
                var watcher = new FileSystemWatcher(folder, "*.osr")
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.CreationTime | NotifyFilters.LastWrite,
                    EnableRaisingEvents = true
                };

                watcher.Created += OnReplayFileCreatedOrChanged;
                watcher.Renamed += OnReplayFileCreatedOrChanged;
                _watchers.Add(watcher);
            }

            OsuPathUpdated?.Invoke(_activeOsuPath);
        }
    }

    public List<LocalReplayFileInfo> GetRecentLocalReplays(int limit = 15)
    {
        if (string.IsNullOrWhiteSpace(_activeOsuPath))
            return [];

        var files = new List<FileInfo>();
        foreach (var folder in OsuPathDetector.GetReplayWatchFolders(_activeOsuPath))
        {
            try
            {
                files.AddRange(new DirectoryInfo(folder).GetFiles("*.osr"));
            }
            catch
            {
                // Ignore inaccessible folder.
            }
        }

        return files
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Take(limit)
            .Select(f =>
            {
                var (hash, player, mods) = ReplayInspector.PeekHeader(f.FullName);
                string? title = null;
                if (!string.IsNullOrWhiteSpace(hash) && _localBeatmaps.TryGetValue(hash, out var entry))
                {
                    title = $"{entry.Artist} - {entry.Title} [{entry.Version}]";
                }

                return new LocalReplayFileInfo
                {
                    FilePath = f.FullName,
                    FileName = f.Name,
                    LastModifiedUtc = f.LastWriteTimeUtc,
                    SizeBytes = f.Length,
                    QuickBeatmapTitle = title ?? Path.GetFileNameWithoutExtension(f.Name),
                    QuickPlayerName = player,
                    QuickMods = mods.Count == 0 ? ["NM"] : mods
                };
            })
            .ToList();
    }

    public async Task<ReplayAnalysis> InspectReplayPathAsync(string osrPath, CancellationToken ct = default)
    {
        var (hash, _, _) = ReplayInspector.PeekHeader(osrPath);
        string? osuText = null;
        OsuBeatmapInfo? onlineMeta = null;

        if (!string.IsNullOrWhiteSpace(hash))
        {
            if (_activeOsuPath is not null)
            {
                osuText = _dbReader.FindOsuFileContentByHash(_activeOsuPath, hash, _localBeatmaps);
                if (_localBeatmaps.TryGetValue(hash, out var localEntry))
                {
                    onlineMeta = new OsuBeatmapInfo
                    {
                        BeatmapId = localEntry.BeatmapId,
                        BeatmapSetId = localEntry.BeatmapSetId,
                        Artist = localEntry.Artist,
                        Title = localEntry.Title,
                        Version = localEntry.Version,
                        Creator = localEntry.Creator,
                        Bpm = localEntry.BaseBpm,
                        Ar = localEntry.Ar,
                        Od = localEntry.Od,
                        Cs = localEntry.Cs,
                        Hp = localEntry.Hp,
                        StarRating = localEntry.StarRatingNoMod
                    };
                }
            }

            if (await _apiClient.IsOsuReachableAsync(ct: ct))
            {
                try
                {
                    var apiMeta = await _apiClient.LookupBeatmapByChecksumAsync(hash, ct);
                    if (apiMeta is not null)
                    {
                        onlineMeta = apiMeta;
                        if (string.IsNullOrWhiteSpace(osuText))
                            osuText = await _apiClient.DownloadBeatmapOsuTextAsync(apiMeta.BeatmapId, ct);
                    }
                }
                catch
                {
                    // API lookup failure shouldn't block local replay inspection.
                }
            }
        }

        var lang = _settingsStore.LoadSettings().Language;
        return _replayInspector.InspectFile(osrPath, osuText, onlineMeta, lang);
    }

    private void OnReplayFileCreatedOrChanged(object sender, FileSystemEventArgs e)
    {
        lock (_processedPaths)
        {
            if (!_processedPaths.Add(e.FullPath))
                return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await WaitForFileReadyAsync(e.FullPath);
                var lang = _settingsStore.LoadSettings().Language;
                var analysis = await InspectReplayPathAsync(e.FullPath);
                bool osuOnline = await _apiClient.IsOsuReachableAsync(forceCheck: true);

                if (osuOnline)
                {
                    // Online mode: session records come ONLY from osu! API v2, not from local .osr duplicates.
                    OnlineReplayAnalyzed?.Invoke(analysis);
                    return;
                }

                // Offline mode: persist record into local JSON file and track in current session.
                bool isFc = analysis.CountMiss == 0 &&
                            (!analysis.BeatmapMaxCombo.HasValue || analysis.MaxCombo >= analysis.BeatmapMaxCombo.Value * 0.96);
                bool isChoke = !isFc && analysis.CountMiss <= 3 &&
                               analysis.BeatmapMaxCombo is > 0 && analysis.MaxCombo >= analysis.BeatmapMaxCombo.Value * 0.65;

                var offlineRecord = new OfflineScoreRecord
                {
                    Title = analysis.BeatmapTitle,
                    BeatmapChecksum = analysis.BeatmapChecksum,
                    BeatmapId = analysis.BeatmapId,
                    PlayerName = analysis.PlayerName,
                    Mods = analysis.Mods,
                    TotalScore = analysis.TotalScore,
                    MaxCombo = analysis.MaxCombo,
                    Accuracy = analysis.Accuracy,
                    Grade = analysis.Grade,
                    Count300 = analysis.Count300,
                    Count100 = analysis.Count100,
                    Count50 = analysis.Count50,
                    CountMiss = analysis.CountMiss,
                    UnstableRate = analysis.UnstableRate,
                    IsFullCombo = isFc,
                    IsChoke = isChoke,
                    Timestamp = DateTimeOffset.UtcNow
                };

                _offlineStore.SaveRecord(offlineRecord);

                _sessionTracker.RecordPlay(new SessionPlayEntry
                {
                    Id = offlineRecord.Id,
                    Timestamp = offlineRecord.Timestamp,
                    Title = offlineRecord.Title,
                    BeatmapId = offlineRecord.BeatmapId,
                    Mods = offlineRecord.Mods,
                    Accuracy = offlineRecord.Accuracy,
                    Pp = 0,
                    Rank = offlineRecord.Grade,
                    MaxCombo = offlineRecord.MaxCombo,
                    IsFullCombo = isFc,
                    IsChoke = isChoke,
                    UnstableRate = offlineRecord.UnstableRate,
                    Source = L10n.T(lang, "Local file (offline)", "Локальный файл (офлайн)")
                }, lang: lang);

                var toast = new CoachToastData
                {
                    Title = analysis.BeatmapTitle,
                    Subtitle = $"{string.Join("+", analysis.Mods)} • {analysis.MaxCombo}x • {L10n.T(lang, "Offline", "Офлайн")}",
                    PpText = isFc ? "FC!" : $"{analysis.CountMiss} miss",
                    AccuracyText = $"{analysis.Accuracy:F2}%",
                    UnstableRateText = analysis.UnstableRate > 0 ? $"UR {analysis.UnstableRate:F1}" : "UR —",
                    SkillDeltaText = L10n.T(lang, "Saved locally", "Сохранено локально"),
                    CoachTip = analysis.PracticalAdvice,
                    IsChokeOrMiss = analysis.CountMiss > 0,
                    Grade = analysis.Grade
                };

                OfflineReplayCompleted?.Invoke(analysis, toast);
            }
            catch
            {
                // Ignore transient corrupt/in-progress replay files.
            }
        });
    }

    private static async Task WaitForFileReadyAsync(string path)
    {
        for (int i = 0; i < 10; i++)
        {
            await Task.Delay(250);
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
                if (stream.Length > 32)
                    return;
            }
            catch
            {
                // File still locked by osu!.
            }
        }
    }

    private void DisposeWatchers()
    {
        foreach (var w in _watchers)
        {
            w.EnableRaisingEvents = false;
            w.Created -= OnReplayFileCreatedOrChanged;
            w.Renamed -= OnReplayFileCreatedOrChanged;
            w.Dispose();
        }
        _watchers.Clear();
    }

    public void Dispose()
    {
        lock (_sync)
        {
            DisposeWatchers();
        }
    }
}
