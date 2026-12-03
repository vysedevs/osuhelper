namespace OsuHelper.Core.Models;

public sealed class SessionPlayEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
    public string Title { get; set; } = string.Empty;
    public long? BeatmapId { get; set; }
    public List<string> Mods { get; set; } = [];
    public double Accuracy { get; set; }
    public double Pp { get; set; }
    public string Rank { get; set; } = "A";
    public int MaxCombo { get; set; }
    public bool IsFullCombo { get; set; }
    public bool IsChoke { get; set; }
    public double? UnstableRate { get; set; }
    public string Source { get; set; } = "Replay";
}

public sealed class SessionStats
{
    public DateTimeOffset SessionStartedAt { get; set; } = DateTimeOffset.UtcNow;
    public int MapsPlayed { get; set; }
    public double NetPpGain { get; set; }
    public double AverageAccuracy { get; set; }
    public int FullCombos { get; set; }
    public int Chokes { get; set; }
    public int ConsecutiveAccuracyDrops { get; set; }
    public bool TiltWarningActive { get; set; }
    public string TiltMessage { get; set; } = string.Empty;
    public List<SessionPlayEntry> RecentPlays { get; set; } = [];
}

public sealed class CoachToastData
{
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string PpText { get; set; } = string.Empty;
    public string AccuracyText { get; set; } = string.Empty;
    public string UnstableRateText { get; set; } = string.Empty;
    public string SkillDeltaText { get; set; } = string.Empty;
    public string CoachTip { get; set; } = string.Empty;
    public bool IsChokeOrMiss { get; set; }
    public string Grade { get; set; } = "S";
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class AppSettings
{
    public string? OsuInstallPath { get; set; }
    public string? AutoDetectedOsuPath { get; set; }
    public string LastUsername { get; set; } = string.Empty;
    public string OverlayHotkey { get; set; } = "F9";
    public string MirrorProvider { get; set; } = "Nerinyan";
    public string Language { get; set; } = "en";
    public string CloseAction { get; set; } = "ask"; // "ask" | "tray" | "exit"
    public bool ShowToasts { get; set; } = true;
    public bool PollRecentScores { get; set; } = true;
}

public sealed class OAuthTokenCache
{
    public string AccessToken { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAtUtc { get; set; }
}

public sealed class LocalReplayFileInfo
{
    public string FilePath { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public DateTimeOffset LastModifiedUtc { get; set; }
    public long SizeBytes { get; set; }
    public string? QuickBeatmapTitle { get; set; }
    public string? QuickPlayerName { get; set; }
    public List<string> QuickMods { get; set; } = [];
}

public sealed class LocalBeatmapEntry
{
    public string Checksum { get; set; } = string.Empty;
    public string Artist { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Creator { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string FolderName { get; set; } = string.Empty;
    public string OsuFileName { get; set; } = string.Empty;
    public int BeatmapId { get; set; }
    public int BeatmapSetId { get; set; }
    public float Ar { get; set; }
    public float Cs { get; set; }
    public float Hp { get; set; }
    public float Od { get; set; }
    public double BaseBpm { get; set; }
    public int DrainTimeSeconds { get; set; }
    public int TotalTimeSeconds { get; set; }
    public double StarRatingNoMod { get; set; }
}

public sealed class OfflineScoreRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
    public string Title { get; set; } = string.Empty;
    public string BeatmapChecksum { get; set; } = string.Empty;
    public long? BeatmapId { get; set; }
    public string PlayerName { get; set; } = string.Empty;
    public List<string> Mods { get; set; } = [];
    public long TotalScore { get; set; }
    public int MaxCombo { get; set; }
    public double Accuracy { get; set; }
    public string Grade { get; set; } = "A";
    public int Count300 { get; set; }
    public int Count100 { get; set; }
    public int Count50 { get; set; }
    public int CountMiss { get; set; }
    public double UnstableRate { get; set; }
    public bool IsFullCombo { get; set; }
    public bool IsChoke { get; set; }
}
