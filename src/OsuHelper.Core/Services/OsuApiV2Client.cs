using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using OsuHelper.Core.Interfaces;
using OsuHelper.Core.Models;
using OsuHelper.Core.Security;

namespace OsuHelper.Core.Services;

public sealed class OsuApiV2Client : IOsuApiV2Client, IDisposable
{
    public const string OAuthBaseUrl = "https://osu.ppy.sh";
    public const string TokenEndpoint = "https://osu.ppy.sh/oauth/token";
    public const string ApiBaseUrl = "https://osu.ppy.sh/api/v2";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _http;
    private readonly ISettingsStore _settingsStore;
    private readonly Func<Func<string, string, Task<OAuthTokenCache>>, Task<OAuthTokenCache>> _credentialExecutor;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private readonly ConcurrentDictionary<string, BeatmapDifficultyAttributes> _attributeCache = new();
    private readonly CancellationTokenSource _lifecycleCts = new();

    private OAuthTokenCache? _cachedToken;
    private Task? _backgroundRefreshTask;
    private DateTimeOffset _lastReachabilityCheckUtc = DateTimeOffset.MinValue;
    private bool _lastReachableResult;

    public OsuApiV2Client(
        HttpClient httpClient,
        ISettingsStore settingsStore,
        Func<Func<string, string, Task<OAuthTokenCache>>, Task<OAuthTokenCache>>? credentialExecutor = null)
    {
        _http = httpClient;
        _http.Timeout = TimeSpan.FromSeconds(20);
        _settingsStore = settingsStore;
        _credentialExecutor = credentialExecutor ?? EmbeddedCredentialsVault.UseCredentialsAsync;
        _cachedToken = _settingsStore.LoadTokenCache();
        StartBackgroundTokenRefreshLoop();
    }

    private void StartBackgroundTokenRefreshLoop()
    {
        _backgroundRefreshTask = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
            try
            {
                while (await timer.WaitForNextTickAsync(_lifecycleCts.Token))
                {
                    var token = _cachedToken;
                    if (token is not null &&
                        !string.IsNullOrWhiteSpace(token.AccessToken) &&
                        token.ExpiresAtUtc - DateTimeOffset.UtcNow <= TimeSpan.FromMinutes(10))
                    {
                        try
                        {
                            await EnsureAccessTokenAsync(forceRefresh: true, _lifecycleCts.Token);
                        }
                        catch
                        {
                            // Retry on next demand or timer tick.
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Clean shutdown.
            }
        });
    }

    public async Task<bool> IsOsuReachableAsync(bool forceCheck = false, CancellationToken ct = default)
    {
        if (!forceCheck && DateTimeOffset.UtcNow - _lastReachabilityCheckUtc < TimeSpan.FromSeconds(8))
            return _lastReachableResult;

        if (!NetworkInterface.GetIsNetworkAvailable())
        {
            _lastReachableResult = false;
            _lastReachabilityCheckUtc = DateTimeOffset.UtcNow;
            return false;
        }

        bool reachable = false;
        try
        {
            using var pingCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            pingCts.CancelAfter(TimeSpan.FromMilliseconds(2500));
            using var req = new HttpRequestMessage(HttpMethod.Head, $"{OAuthBaseUrl}/");
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, pingCts.Token);
            reachable = (int)resp.StatusCode is >= 200 and < 500;
        }
        catch
        {
            try
            {
                using var icmp = new Ping();
                var reply = await icmp.SendPingAsync("osu.ppy.sh", 1800);
                reachable = reply.Status == IPStatus.Success;
            }
            catch
            {
                reachable = false;
            }
        }

        _lastReachableResult = reachable;
        _lastReachabilityCheckUtc = DateTimeOffset.UtcNow;
        return reachable;
    }

    public async Task<(bool Success, string Message, DateTimeOffset? ExpiresAt)> TestConnectionAsync(CancellationToken ct = default)
    {
        try
        {
            var token = await EnsureAccessTokenAsync(forceRefresh: true, ct);
            return (true, "Соединение с osu! API v2 установлено, OAuth 2.0 токен активен.", token.ExpiresAtUtc);
        }
        catch (Exception ex)
        {
            return (false, $"Ошибка авторизации osu! API v2: {ex.Message}", null);
        }
    }

    private async Task<OAuthTokenCache> EnsureAccessTokenAsync(bool forceRefresh, CancellationToken ct)
    {
        if (!forceRefresh &&
            _cachedToken is not null &&
            !string.IsNullOrWhiteSpace(_cachedToken.AccessToken) &&
            _cachedToken.ExpiresAtUtc - DateTimeOffset.UtcNow > TimeSpan.FromMinutes(2))
        {
            return _cachedToken;
        }

        await _tokenLock.WaitAsync(ct);
        try
        {
            if (!forceRefresh &&
                _cachedToken is not null &&
                !string.IsNullOrWhiteSpace(_cachedToken.AccessToken) &&
                _cachedToken.ExpiresAtUtc - DateTimeOffset.UtcNow > TimeSpan.FromMinutes(2))
            {
                return _cachedToken;
            }

            var cache = await _credentialExecutor(async (clientId, clientSecret) =>
            {
                using var form = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["client_id"] = clientId,
                    ["client_secret"] = clientSecret,
                    ["grant_type"] = "client_credentials",
                    ["scope"] = "public"
                });

                using var request = new HttpRequestMessage(HttpMethod.Post, TokenEndpoint) { Content = form };
                using var response = await _http.SendAsync(request, ct);
                var rawBody = await response.Content.ReadAsStringAsync(ct);

                if (!response.IsSuccessStatusCode)
                    throw new HttpRequestException($"OAuth HTTP {(int)response.StatusCode}: {ExtractOAuthError(rawBody)}");

                var tokenDto = JsonSerializer.Deserialize<OAuthTokenResponseDto>(rawBody, JsonOptions)
                               ?? throw new InvalidOperationException("Пустой ответ от OAuth-сервера.");

                if (string.IsNullOrWhiteSpace(tokenDto.AccessToken))
                    throw new InvalidOperationException("OAuth-сервер не вернул access_token.");

                return new OAuthTokenCache
                {
                    AccessToken = tokenDto.AccessToken,
                    ExpiresAtUtc = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, tokenDto.ExpiresIn))
                };
            });

            _cachedToken = cache;
            _settingsStore.SaveTokenCache(cache);
            return cache;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private static string ExtractOAuthError(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "Неизвестная ошибка";
        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.TryGetProperty("message", out var msg))
                return msg.GetString() ?? raw;
            if (doc.RootElement.TryGetProperty("error_description", out var desc))
                return desc.GetString() ?? raw;
            if (doc.RootElement.TryGetProperty("error", out var err))
                return err.GetString() ?? raw;
        }
        catch
        {
            // Ignore malformed JSON.
        }
        return raw.Length > 200 ? raw[..200] : raw;
    }

    private async Task<T?> SendAuthorizedAsync<T>(HttpMethod method, string relativeUrl, object? jsonBody = null, CancellationToken ct = default)
    {
        const int maxAttempts = 3;
        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            var token = await EnsureAccessTokenAsync(forceRefresh: false, ct);
            using var req = new HttpRequestMessage(method, $"{ApiBaseUrl}{relativeUrl}");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            if (jsonBody is not null)
            {
                req.Content = new StringContent(JsonSerializer.Serialize(jsonBody, JsonOptions), Encoding.UTF8, "application/json");
            }

            using var resp = await _http.SendAsync(req, ct);

            if (resp.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
            {
                _cachedToken = null;
                await EnsureAccessTokenAsync(forceRefresh: true, ct);
                continue;
            }

            if ((int)resp.StatusCode == 429 && attempt < maxAttempts - 1)
            {
                var delay = TimeSpan.FromMilliseconds(900 * (attempt + 1));
                await Task.Delay(delay, ct);
                continue;
            }

            if (resp.StatusCode == HttpStatusCode.NotFound)
                return default;

            if (!resp.IsSuccessStatusCode)
            {
                var body = await resp.Content.ReadAsStringAsync(ct);
                throw new HttpRequestException($"API {(int)resp.StatusCode} ({relativeUrl}): {ExtractOAuthError(body)}");
            }

            var stream = await resp.Content.ReadAsStreamAsync(ct);
            return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, ct);
        }

        return default;
    }

    public async Task<OsuUserProfile?> GetUserAsync(string userOrId, CancellationToken ct = default)
    {
        var encoded = Uri.EscapeDataString(userOrId.Trim());
        var dto = await SendAuthorizedAsync<UserResponseDto>(HttpMethod.Get, $"/users/{encoded}/osu", null, ct);
        if (dto is null) return null;

        return new OsuUserProfile
        {
            Id = dto.Id,
            Username = dto.Username ?? userOrId,
            AvatarUrl = dto.AvatarUrl ?? string.Empty,
            CoverUrl = dto.CoverUrl ?? dto.Cover?.Url ?? string.Empty,
            CountryCode = dto.CountryCode ?? "UN",
            CountryName = dto.Country?.Name ?? string.Empty,
            GlobalRank = dto.Statistics?.GlobalRank,
            CountryRank = dto.Statistics?.CountryRank,
            Pp = dto.Statistics?.Pp ?? 0,
            Accuracy = dto.Statistics?.HitAccuracy ?? 0,
            PlayCount = dto.Statistics?.PlayCount ?? 0,
            PlayTimeSeconds = dto.Statistics?.PlayTime ?? 0,
            Level = (dto.Statistics?.Level?.Current ?? 0) + ((dto.Statistics?.Level?.Progress ?? 0) / 100.0),
            MaxCombo = dto.Statistics?.MaximumCombo ?? 0,
            IsSupporter = dto.IsSupporter ?? false
        };
    }

    public async Task<List<OsuScore>> GetUserBestScoresAsync(string userOrId, int limit = 100, CancellationToken ct = default)
    {
        var user = await ResolveUserIdAsync(userOrId, ct);
        var clamped = Math.Clamp(limit, 1, 100);
        var dtos = await SendAuthorizedAsync<List<ScoreResponseDto>>(
            HttpMethod.Get,
            $"/users/{user}/scores/best?mode=osu&limit={clamped}",
            null,
            ct);

        return dtos?.Select(MapScore).ToList() ?? [];
    }

    public async Task<List<OsuScore>> GetUserRecentScoresAsync(string userOrId, bool includeFails = true, int limit = 20, CancellationToken ct = default)
    {
        var user = await ResolveUserIdAsync(userOrId, ct);
        var clamped = Math.Clamp(limit, 1, 50);
        var failsFlag = includeFails ? 1 : 0;
        var dtos = await SendAuthorizedAsync<List<ScoreResponseDto>>(
            HttpMethod.Get,
            $"/users/{user}/scores/recent?mode=osu&include_fails={failsFlag}&limit={clamped}",
            null,
            ct);

        return dtos?.Select(MapScore).ToList() ?? [];
    }

    private async Task<string> ResolveUserIdAsync(string userOrId, CancellationToken ct)
    {
        var trimmed = userOrId.Trim();
        if (long.TryParse(trimmed, out _))
            return trimmed;

        var profile = await GetUserAsync(trimmed, ct);
        return profile is not null ? profile.Id.ToString() : Uri.EscapeDataString(trimmed);
    }

    public async Task<OsuBeatmapInfo?> GetBeatmapAsync(long beatmapId, CancellationToken ct = default)
    {
        var dto = await SendAuthorizedAsync<BeatmapResponseDto>(HttpMethod.Get, $"/beatmaps/{beatmapId}", null, ct);
        return dto is null ? null : MapBeatmap(dto, dto.Beatmapset);
    }

    public async Task<OsuBeatmapInfo?> LookupBeatmapByChecksumAsync(string checksum, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(checksum)) return null;
        var dto = await SendAuthorizedAsync<BeatmapResponseDto>(
            HttpMethod.Get,
            $"/beatmaps/lookup?checksum={Uri.EscapeDataString(checksum)}",
            null,
            ct);
        return dto is null ? null : MapBeatmap(dto, dto.Beatmapset);
    }

    public async Task<BeatmapDifficultyAttributes?> GetBeatmapAttributesAsync(long beatmapId, IReadOnlyCollection<string> mods, CancellationToken ct = default)
    {
        var normalizedMods = NormalizeModsForAttributes(mods);
        var cacheKey = $"{beatmapId}:{string.Join(',', normalizedMods)}";
        if (_attributeCache.TryGetValue(cacheKey, out var cached))
            return cached;

        var payload = new
        {
            mods = normalizedMods,
            ruleset = "osu"
        };

        var dto = await SendAuthorizedAsync<BeatmapAttributesEnvelopeDto>(
            HttpMethod.Post,
            $"/beatmaps/{beatmapId}/attributes",
            payload,
            ct);

        if (dto?.Attributes is null)
            return null;

        var a = dto.Attributes;
        var result = new BeatmapDifficultyAttributes
        {
            StarRating = a.StarRating ?? 0,
            MaxCombo = a.MaxCombo ?? 0,
            AimDifficulty = a.AimDifficulty ?? 0,
            SpeedDifficulty = a.SpeedDifficulty ?? 0,
            FlashlightDifficulty = a.FlashlightDifficulty ?? 0,
            SliderFactor = a.SliderFactor ?? 1.0,
            SpeedNoteCount = a.SpeedNoteCount ?? 0,
            AimDifficultSliderCount = a.AimDifficultSliderCount ?? 0,
            AimDifficultStrainCount = a.AimDifficultStrainCount ?? 0,
            SpeedDifficultStrainCount = a.SpeedDifficultStrainCount ?? 0,
            ApproachRate = a.ApproachRate ?? 0,
            OverallDifficulty = a.OverallDifficulty ?? 0
        };

        _attributeCache[cacheKey] = result;
        return result;
    }

    public async Task EnrichScoresWithAttributesAsync(IReadOnlyList<OsuScore> scores, int maxConcurrent = 4, CancellationToken ct = default)
    {
        using var gate = new SemaphoreSlim(Math.Max(1, maxConcurrent));
        var topScores = scores.Take(35).ToList();

        var tasks = topScores.Select(async score =>
        {
            if (score.BeatmapId <= 0 || score.Attributes is not null)
                return;

            await gate.WaitAsync(ct);
            try
            {
                score.Attributes = await GetBeatmapAttributesAsync(score.BeatmapId, score.Mods, ct);
            }
            catch
            {
                // Fallback estimation happens in SkillAnalyzer if individual map attributes fail.
            }
            finally
            {
                gate.Release();
            }
        });

        await Task.WhenAll(tasks);
    }

    public async Task<List<OsuBeatmapInfo>> SearchBeatmapsAsync(
        string query = "",
        string status = "ranked",
        string sort = "plays_desc",
        CancellationToken ct = default)
    {
        var sb = new StringBuilder("/beatmapsets/search?m=0");
        if (!string.IsNullOrWhiteSpace(query))
            sb.Append("&q=").Append(Uri.EscapeDataString(query));
        if (!string.IsNullOrWhiteSpace(status))
            sb.Append("&s=").Append(Uri.EscapeDataString(status));
        if (!string.IsNullOrWhiteSpace(sort))
            sb.Append("&sort=").Append(Uri.EscapeDataString(sort));

        var dto = await SendAuthorizedAsync<BeatmapsetSearchResponseDto>(HttpMethod.Get, sb.ToString(), null, ct);
        if (dto?.Beatmapsets is null)
            return [];

        var maps = new List<OsuBeatmapInfo>();
        foreach (var set in dto.Beatmapsets)
        {
            if (set.Beatmaps is null) continue;
            foreach (var map in set.Beatmaps.Where(b => b.ModeInt == 0 || string.Equals(b.Mode, "osu", StringComparison.OrdinalIgnoreCase)))
            {
                maps.Add(MapBeatmap(map, set));
            }
        }

        return maps;
    }

    public async Task<string?> DownloadBeatmapOsuTextAsync(long beatmapId, CancellationToken ct = default)
    {
        if (beatmapId <= 0) return null;
        try
        {
            using var resp = await _http.GetAsync($"{OAuthBaseUrl}/osu/{beatmapId}", ct);
            if (!resp.IsSuccessStatusCode) return null;
            return await resp.Content.ReadAsStringAsync(ct);
        }
        catch
        {
            return null;
        }
    }

    private static string[] NormalizeModsForAttributes(IReadOnlyCollection<string> mods)
    {
        var difficultyMods = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "EZ", "HR", "DT", "NC", "HT", "FL", "HD", "TD"
        };

        return mods
            .Select(m => m.Equals("NC", StringComparison.OrdinalIgnoreCase) ? "DT" : m.ToUpperInvariant())
            .Where(m => difficultyMods.Contains(m))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(m => m, StringComparer.Ordinal)
            .ToArray();
    }

    private static OsuScore MapScore(ScoreResponseDto dto)
    {
        var beatmap = dto.Beatmap is not null
            ? MapBeatmap(dto.Beatmap, dto.Beatmapset)
            : new OsuBeatmapInfo { BeatmapId = dto.Beatmap?.Id ?? 0 };

        return new OsuScore
        {
            ScoreId = dto.Id ?? 0,
            UserId = dto.UserId ?? 0,
            BeatmapId = beatmap.BeatmapId,
            Pp = dto.Pp ?? 0,
            Accuracy = Math.Round((dto.Accuracy ?? 0) * 100.0, 2),
            MaxCombo = dto.MaxCombo ?? 0,
            Rank = dto.Rank ?? "A",
            Mods = ExtractModAcronyms(dto.Mods),
            TotalScore = dto.Score ?? 0,
            Perfect = dto.Perfect ?? false,
            Passed = dto.Passed ?? true,
            CreatedAt = dto.CreatedAt ?? DateTimeOffset.UtcNow,
            Count300 = dto.Statistics?.Count300 ?? 0,
            Count100 = dto.Statistics?.Count100 ?? 0,
            Count50 = dto.Statistics?.Count50 ?? 0,
            CountGeki = dto.Statistics?.CountGeki ?? 0,
            CountKatu = dto.Statistics?.CountKatu ?? 0,
            CountMiss = dto.Statistics?.CountMiss ?? 0,
            Beatmap = beatmap
        };
    }

    private static List<string> ExtractModAcronyms(List<JsonElement>? rawMods)
    {
        if (rawMods is null || rawMods.Count == 0)
            return [];

        var list = new List<string>(rawMods.Count);
        foreach (var item in rawMods)
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                var s = item.GetString();
                if (!string.IsNullOrWhiteSpace(s)) list.Add(s);
            }
            else if (item.ValueKind == JsonValueKind.Object &&
                     item.TryGetProperty("acronym", out var acr))
            {
                var s = acr.GetString();
                if (!string.IsNullOrWhiteSpace(s)) list.Add(s);
            }
        }
        return list;
    }

    private static OsuBeatmapInfo MapBeatmap(BeatmapResponseDto dto, BeatmapsetCompactDto? set)
    {
        return new OsuBeatmapInfo
        {
            BeatmapId = dto.Id,
            BeatmapSetId = dto.BeatmapsetId is > 0 ? dto.BeatmapsetId.Value : set?.Id ?? 0,
            Title = set?.Title ?? string.Empty,
            TitleUnicode = set?.TitleUnicode ?? set?.Title ?? string.Empty,
            Artist = set?.Artist ?? string.Empty,
            ArtistUnicode = set?.ArtistUnicode ?? set?.Artist ?? string.Empty,
            Version = dto.Version ?? string.Empty,
            Creator = set?.Creator ?? string.Empty,
            CoverUrl = set?.Covers?.Cover ?? set?.Covers?.Card ?? string.Empty,
            CardUrl = set?.Covers?.Card ?? set?.Covers?.Cover ?? string.Empty,
            Checksum = dto.Checksum ?? string.Empty,
            Status = dto.Status ?? set?.Status ?? "ranked",
            Bpm = dto.Bpm ?? 0,
            StarRating = dto.DifficultyRating ?? 0,
            Ar = dto.Ar ?? 0,
            Od = dto.Accuracy ?? 0,
            Cs = dto.Cs ?? 0,
            Hp = dto.Drain ?? 0,
            TotalLengthSeconds = dto.TotalLength ?? 0,
            HitLengthSeconds = dto.HitLength ?? 0,
            MaxCombo = dto.MaxCombo ?? 0,
            CountCircles = dto.CountCircles ?? 0,
            CountSliders = dto.CountSliders ?? 0,
            CountSpinners = dto.CountSpinners ?? 0,
            PassCount = dto.PassCount ?? 0,
            PlayCount = dto.PlayCount ?? 0
        };
    }

    public void Dispose()
    {
        _lifecycleCts.Cancel();
        _lifecycleCts.Dispose();
        _tokenLock.Dispose();
    }

    private sealed class OAuthTokenResponseDto
    {
        [JsonPropertyName("access_token")] public string? AccessToken { get; set; }
        [JsonPropertyName("expires_in")] public int ExpiresIn { get; set; }
        [JsonPropertyName("token_type")] public string? TokenType { get; set; }
    }

    private sealed class UserResponseDto
    {
        [JsonPropertyName("id")] public long Id { get; set; }
        [JsonPropertyName("username")] public string? Username { get; set; }
        [JsonPropertyName("avatar_url")] public string? AvatarUrl { get; set; }
        [JsonPropertyName("cover_url")] public string? CoverUrl { get; set; }
        [JsonPropertyName("country_code")] public string? CountryCode { get; set; }
        [JsonPropertyName("is_supporter")] public bool? IsSupporter { get; set; }
        [JsonPropertyName("country")] public CountryDto? Country { get; set; }
        [JsonPropertyName("cover")] public CoverDto? Cover { get; set; }
        [JsonPropertyName("statistics")] public UserStatsDto? Statistics { get; set; }
    }

    private sealed class CountryDto
    {
        [JsonPropertyName("name")] public string? Name { get; set; }
    }

    private sealed class CoverDto
    {
        [JsonPropertyName("url")] public string? Url { get; set; }
    }

    private sealed class UserStatsDto
    {
        [JsonPropertyName("global_rank")] public int? GlobalRank { get; set; }
        [JsonPropertyName("country_rank")] public int? CountryRank { get; set; }
        [JsonPropertyName("pp")] public double? Pp { get; set; }
        [JsonPropertyName("hit_accuracy")] public double? HitAccuracy { get; set; }
        [JsonPropertyName("play_count")] public int? PlayCount { get; set; }
        [JsonPropertyName("play_time")] public long? PlayTime { get; set; }
        [JsonPropertyName("maximum_combo")] public int? MaximumCombo { get; set; }
        [JsonPropertyName("level")] public LevelDto? Level { get; set; }
    }

    private sealed class LevelDto
    {
        [JsonPropertyName("current")] public int? Current { get; set; }
        [JsonPropertyName("progress")] public int? Progress { get; set; }
    }

    private sealed class ScoreResponseDto
    {
        [JsonPropertyName("id")] public long? Id { get; set; }
        [JsonPropertyName("user_id")] public long? UserId { get; set; }
        [JsonPropertyName("accuracy")] public double? Accuracy { get; set; }
        [JsonPropertyName("max_combo")] public int? MaxCombo { get; set; }
        [JsonPropertyName("mods")] public List<JsonElement>? Mods { get; set; }
        [JsonPropertyName("pp")] public double? Pp { get; set; }
        [JsonPropertyName("rank")] public string? Rank { get; set; }
        [JsonPropertyName("score")] public long? Score { get; set; }
        [JsonPropertyName("perfect")] public bool? Perfect { get; set; }
        [JsonPropertyName("passed")] public bool? Passed { get; set; }
        [JsonPropertyName("created_at")] public DateTimeOffset? CreatedAt { get; set; }
        [JsonPropertyName("statistics")] public ScoreStatsDto? Statistics { get; set; }
        [JsonPropertyName("beatmap")] public BeatmapResponseDto? Beatmap { get; set; }
        [JsonPropertyName("beatmapset")] public BeatmapsetCompactDto? Beatmapset { get; set; }
    }

    private sealed class ScoreStatsDto
    {
        [JsonPropertyName("count_300")] public int? Count300 { get; set; }
        [JsonPropertyName("count_100")] public int? Count100 { get; set; }
        [JsonPropertyName("count_50")] public int? Count50 { get; set; }
        [JsonPropertyName("count_geki")] public int? CountGeki { get; set; }
        [JsonPropertyName("count_katu")] public int? CountKatu { get; set; }
        [JsonPropertyName("count_miss")] public int? CountMiss { get; set; }
    }

    private sealed class BeatmapsetSearchResponseDto
    {
        [JsonPropertyName("beatmapsets")] public List<BeatmapsetCompactDto>? Beatmapsets { get; set; }
    }

    private sealed class BeatmapsetCompactDto
    {
        [JsonPropertyName("id")] public long Id { get; set; }
        [JsonPropertyName("artist")] public string? Artist { get; set; }
        [JsonPropertyName("artist_unicode")] public string? ArtistUnicode { get; set; }
        [JsonPropertyName("title")] public string? Title { get; set; }
        [JsonPropertyName("title_unicode")] public string? TitleUnicode { get; set; }
        [JsonPropertyName("creator")] public string? Creator { get; set; }
        [JsonPropertyName("status")] public string? Status { get; set; }
        [JsonPropertyName("covers")] public BeatmapCoversDto? Covers { get; set; }
        [JsonPropertyName("beatmaps")] public List<BeatmapResponseDto>? Beatmaps { get; set; }
    }

    private sealed class BeatmapCoversDto
    {
        [JsonPropertyName("cover")] public string? Cover { get; set; }
        [JsonPropertyName("card")] public string? Card { get; set; }
    }

    private sealed class BeatmapResponseDto
    {
        [JsonPropertyName("id")] public long Id { get; set; }
        [JsonPropertyName("beatmapset_id")] public long? BeatmapsetId { get; set; }
        [JsonPropertyName("difficulty_rating")] public double? DifficultyRating { get; set; }
        [JsonPropertyName("mode")] public string? Mode { get; set; }
        [JsonPropertyName("mode_int")] public int ModeInt { get; set; }
        [JsonPropertyName("status")] public string? Status { get; set; }
        [JsonPropertyName("total_length")] public int? TotalLength { get; set; }
        [JsonPropertyName("hit_length")] public int? HitLength { get; set; }
        [JsonPropertyName("version")] public string? Version { get; set; }
        [JsonPropertyName("accuracy")] public double? Accuracy { get; set; }
        [JsonPropertyName("ar")] public double? Ar { get; set; }
        [JsonPropertyName("cs")] public double? Cs { get; set; }
        [JsonPropertyName("drain")] public double? Drain { get; set; }
        [JsonPropertyName("bpm")] public double? Bpm { get; set; }
        [JsonPropertyName("max_combo")] public int? MaxCombo { get; set; }
        [JsonPropertyName("count_circles")] public int? CountCircles { get; set; }
        [JsonPropertyName("count_sliders")] public int? CountSliders { get; set; }
        [JsonPropertyName("count_spinners")] public int? CountSpinners { get; set; }
        [JsonPropertyName("passcount")] public int? PassCount { get; set; }
        [JsonPropertyName("playcount")] public int? PlayCount { get; set; }
        [JsonPropertyName("checksum")] public string? Checksum { get; set; }
        [JsonPropertyName("beatmapset")] public BeatmapsetCompactDto? Beatmapset { get; set; }
    }

    private sealed class BeatmapAttributesEnvelopeDto
    {
        [JsonPropertyName("attributes")] public BeatmapAttributesDto? Attributes { get; set; }
    }

    private sealed class BeatmapAttributesDto
    {
        [JsonPropertyName("star_rating")] public double? StarRating { get; set; }
        [JsonPropertyName("max_combo")] public int? MaxCombo { get; set; }
        [JsonPropertyName("aim_difficulty")] public double? AimDifficulty { get; set; }
        [JsonPropertyName("speed_difficulty")] public double? SpeedDifficulty { get; set; }
        [JsonPropertyName("flashlight_difficulty")] public double? FlashlightDifficulty { get; set; }
        [JsonPropertyName("slider_factor")] public double? SliderFactor { get; set; }
        [JsonPropertyName("speed_note_count")] public double? SpeedNoteCount { get; set; }
        [JsonPropertyName("aim_difficult_slider_count")] public double? AimDifficultSliderCount { get; set; }
        [JsonPropertyName("aim_difficult_strain_count")] public double? AimDifficultStrainCount { get; set; }
        [JsonPropertyName("speed_difficult_strain_count")] public double? SpeedDifficultStrainCount { get; set; }
        [JsonPropertyName("approach_rate")] public double? ApproachRate { get; set; }
        [JsonPropertyName("overall_difficulty")] public double? OverallDifficulty { get; set; }
    }
}
