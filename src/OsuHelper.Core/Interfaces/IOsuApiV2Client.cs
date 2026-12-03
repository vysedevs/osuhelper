using OsuHelper.Core.Models;

namespace OsuHelper.Core.Interfaces;

public interface IOsuApiV2Client
{
    Task<bool> IsOsuReachableAsync(bool forceCheck = false, CancellationToken ct = default);
    Task<(bool Success, string Message, DateTimeOffset? ExpiresAt)> TestConnectionAsync(CancellationToken ct = default);
    Task<OsuUserProfile?> GetUserAsync(string userOrId, CancellationToken ct = default);
    Task<List<OsuScore>> GetUserBestScoresAsync(string userOrId, int limit = 100, CancellationToken ct = default);
    Task<List<OsuScore>> GetUserRecentScoresAsync(string userOrId, bool includeFails = true, int limit = 20, CancellationToken ct = default);
    Task<OsuBeatmapInfo?> GetBeatmapAsync(long beatmapId, CancellationToken ct = default);
    Task<OsuBeatmapInfo?> LookupBeatmapByChecksumAsync(string checksum, CancellationToken ct = default);
    Task<BeatmapDifficultyAttributes?> GetBeatmapAttributesAsync(long beatmapId, IReadOnlyCollection<string> mods, CancellationToken ct = default);
    Task<List<OsuBeatmapInfo>> SearchBeatmapsAsync(string query = "", string status = "ranked", string sort = "plays_desc", CancellationToken ct = default);
    Task EnrichScoresWithAttributesAsync(IReadOnlyList<OsuScore> scores, int maxConcurrent = 4, CancellationToken ct = default);
    Task<string?> DownloadBeatmapOsuTextAsync(long beatmapId, CancellationToken ct = default);
}
