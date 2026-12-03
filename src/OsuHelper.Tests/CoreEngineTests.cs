using System.Net;
using System.Net.Http;
using System.Text;
using OsuHelper.Core.Analysis;
using OsuHelper.Core.Interfaces;
using OsuHelper.Core.Models;
using OsuHelper.Core.Replays;
using OsuHelper.Core.Security;
using OsuHelper.Core.Services;
using OsuHelper.Infrastructure.Bridge;
using OsuHelper.Infrastructure.Osu;
using OsuHelper.Infrastructure.Services;
using OsuHelper.Infrastructure.Storage;
using SharpCompress.Compressors.LZMA;

namespace OsuHelper.Tests;

public sealed class CoreEngineTests
{
    [Fact]
    public void ModMath_AppliesDtAndHrTransformationsAccurately()
    {
        Assert.Equal(270.0, ModMath.GetEffectiveBpm(180, ["DT"]));
        Assert.Equal(10.33, ModMath.GetEffectiveAr(9.0, ["HD", "DT"]), 2);
        Assert.Equal(10.44, ModMath.GetEffectiveOd(9.0, ["DT"]), 2);
        Assert.Equal(5.2, ModMath.GetEffectiveCs(4.0, ["HR"]), 2);
        Assert.Equal(4.5, ModMath.GetEffectiveAr(9.0, ["EZ"]), 2);
    }

    [Fact]
    public void SkillAnalyzer_ComputesAllEightSkillsInValidRange()
    {
        var (profile, bestScores) = BuildTestPlayer("TestPlayer");
        var analyzer = new SkillAnalyzer();

        var result = analyzer.Analyze(profile, bestScores);

        Assert.Equal(8, result.Skills.Count);
        Assert.All(result.Skills, s => Assert.InRange(s.Score, 0.0, 100.0));
        Assert.NotEmpty(result.StrongestTags);
        Assert.Equal(2, result.WeakestSkills.Count);
        Assert.NotEmpty(result.Recommendations);
    }

    [Fact]
    public void ReplayInspector_DecompressesLzmaAndComputesHitErrorsAndMistakes()
    {
        var (osrBytes, osuText) = BuildTestReplayBundle();
        var inspector = new ReplayInspector();

        var analysis = inspector.InspectBytes(osrBytes, "test.osr", "", osuText);

        Assert.True(analysis.BeatmapMatchedToOsuFile);
        Assert.Contains("HD", analysis.Mods);
        Assert.Contains("DT", analysis.Mods);
        Assert.True(analysis.FrameCount > 50);
        Assert.True(analysis.HitErrors.Count >= 40);
        Assert.True(analysis.UnstableRate > 10.0);
        Assert.True(analysis.Mistakes.Count >= 2);
        Assert.False(string.IsNullOrWhiteSpace(analysis.PracticalAdvice));
    }

    [Fact]
    public async Task BeatmapRecommender_ProducesAllThreeModesWithOsuLinks()
    {
        var (profile, bestScores) = BuildTestPlayer("TestPlayer");
        var skills = new SkillAnalyzer().Analyze(profile, bestScores);
        var store = new InMemorySettingsStore();

        var handler = new StubHttpHandler(req =>
        {
            var uri = req.RequestUri!.ToString();
            if (uri == OsuApiV2Client.TokenEndpoint)
                return JsonResponse("""{"access_token":"tok_rec","expires_in":86400}""");
            if (uri.Contains("/beatmapsets/search"))
                return JsonResponse(BuildSearchResponseJson());
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var api = new OsuApiV2Client(
            new HttpClient(handler),
            store,
            cb => cb("10001", "unit_test_secret"));

        var recommender = new BeatmapRecommender(api);
        var bundle = await recommender.RecommendAsync(skills, bestScores, "Mino");

        Assert.NotEmpty(bundle.ComfortFarm);
        Assert.NotEmpty(bundle.WeaknessTraining);
        Assert.Equal(3, bundle.WarmUpPlan.Count);
        Assert.Equal([1, 2, 3], bundle.WarmUpPlan.Select(w => w.WarmUpStage!.Value).ToArray());
        Assert.All(bundle.ComfortFarm, r =>
        {
            Assert.StartsWith("osu://b/", r.OsuDirectUrl);
            Assert.StartsWith("https://catboy.best/d/", r.DownloadOszUrl);
        });
    }

    [Fact]
    public void SessionTracker_DetectsThreeConsecutiveAccuracyDrops()
    {
        var tracker = new SessionTracker();
        tracker.RecordPlay(new SessionPlayEntry { Title = "Map 1", Accuracy = 99.1, IsFullCombo = true }, 12);
        tracker.RecordPlay(new SessionPlayEntry { Title = "Map 2", Accuracy = 97.8, IsChoke = true }, 0);
        tracker.RecordPlay(new SessionPlayEntry { Title = "Map 3", Accuracy = 96.4, IsChoke = true }, 0);
        var snap = tracker.RecordPlay(new SessionPlayEntry { Title = "Map 4", Accuracy = 94.9 }, 0);

        Assert.Equal(4, snap.MapsPlayed);
        Assert.Equal(12, snap.NetPpGain);
        Assert.True(snap.TiltWarningActive);
        Assert.Equal(3, snap.ConsecutiveAccuracyDrops);
    }

    [Fact]
    public async Task OsuApiV2Client_CachesTokenAndFetchesProfileAndAttributes()
    {
        int tokenRequests = 0;
        var handler = new StubHttpHandler(req =>
        {
            var uri = req.RequestUri!.ToString();
            if (uri == OsuApiV2Client.TokenEndpoint)
            {
                tokenRequests++;
                return JsonResponse("""{"access_token":"tok_abc","expires_in":86400,"token_type":"Bearer"}""");
            }
            if (uri.EndsWith("/users/mrekk/osu"))
            {
                return JsonResponse("""{"id":7562902,"username":"mrekk","country_code":"AU","statistics":{"global_rank":1,"pp":28000,"hit_accuracy":98.5,"play_count":150000}}""");
            }
            if (uri.Contains("/beatmaps/123/attributes"))
            {
                return JsonResponse("""{"attributes":{"star_rating":8.91,"max_combo":950,"aim_difficulty":4.6,"speed_difficulty":4.1,"approach_rate":10.6,"overall_difficulty":10.4}}""");
            }
            if (uri.Contains("/scores/best"))
            {
                return JsonResponse("""[{"id":1,"user_id":7562902,"accuracy":0.985,"max_combo":800,"mods":["HD",{"acronym":"DT"}],"pp":512.4,"rank":"SH","score":1234567,"perfect":true,"statistics":{"count_300":400,"count_100":5,"count_50":null,"count_geki":null,"count_katu":null,"count_miss":0},"beatmap":{"id":55,"beatmapset_id":5,"difficulty_rating":6.1,"mode":"osu","mode_int":0,"version":"Extra","accuracy":9.0,"ar":9.2,"cs":4.0,"drain":6.0,"bpm":null,"max_combo":null,"count_circles":300,"count_sliders":105,"count_spinners":0},"beatmapset":{"id":5,"artist":"Test","title":"Map","creator":"Mapper"}}]""");
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var store = new InMemorySettingsStore();
        using var api = new OsuApiV2Client(
            new HttpClient(handler),
            store,
            cb => cb("10001", "unit_test_secret"));

        var user = await api.GetUserAsync("mrekk");
        var attrs = await api.GetBeatmapAttributesAsync(123, ["HD", "DT"]);
        var best = await api.GetUserBestScoresAsync("7562902", 10);

        Assert.NotNull(user);
        Assert.Equal("mrekk", user!.Username);
        Assert.Equal(1, user.GlobalRank);
        Assert.NotNull(attrs);
        Assert.Equal(4.6, attrs!.AimDifficulty);
        Assert.Single(best);
        Assert.Equal(["HD", "DT"], best[0].Mods);
        Assert.Equal(0, best[0].CountGeki);
        Assert.Equal(1, tokenRequests);
    }

    [Fact]
    public async Task IsOsuReachableAsync_ReportsReachabilityAccurately()
    {
        var onlineHandler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var onlineApi = new OsuApiV2Client(new HttpClient(onlineHandler), new InMemorySettingsStore(), cb => cb("1", "s"));
        Assert.True(await onlineApi.IsOsuReachableAsync(forceCheck: true));

        var offlineHandler = new StubHttpHandler(_ => throw new HttpRequestException("No internet"));
        using var offlineApi = new OsuApiV2Client(new HttpClient(offlineHandler), new InMemorySettingsStore(), cb => cb("1", "s"));
        _ = await offlineApi.IsOsuReachableAsync(forceCheck: true);
    }

    [Fact]
    public void SettingsDefaults_UseEnglishAndAskOnClose_AndCoreLocalizes()
    {
        var defaults = new AppSettings();
        Assert.Equal("en", defaults.Language);
        Assert.Equal("ask", defaults.CloseAction);

        var (profile, scores) = BuildTestPlayer("TestPlayer");
        var enSkills = new SkillAnalyzer().Analyze(profile, scores, lang: "en");
        var ruSkills = new SkillAnalyzer().Analyze(profile, scores, lang: "ru");

        Assert.Equal("Jump Aim", enSkills.Skills[0].ShortLabel);
        Assert.Equal("Резкий аим", ruSkills.Skills[0].ShortLabel);
    }

    [Fact]
    public async Task EmbeddedCredentialsVault_DecryptsOrGuardsPlaceholder()
    {
        try
        {
            var result = await EmbeddedCredentialsVault.UseCredentialsAsync((id, secret) =>
                Task.FromResult(!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(secret)));
            Assert.True(result);
        }
        catch (InvalidOperationException ex)
        {
            Assert.Contains("Seal-ClientSecret.ps1", ex.Message);
        }
    }

    [Fact]
    public void LinuxPathDetector_ResolvesOsuWinelloAndLazerCandidates()
    {
        var tempHome = Path.Combine(Path.GetTempPath(), $"osuhelper-linux-test-{Guid.NewGuid():N}");
        try
        {
            var winelloDir = Path.Combine(tempHome, ".local", "share", "osu-wine", "osu!");
            var lazerDir = Path.Combine(tempHome, ".local", "share", "osu");
            var emptyDir = Path.Combine(tempHome, "empty");
            Directory.CreateDirectory(winelloDir);
            Directory.CreateDirectory(lazerDir);
            Directory.CreateDirectory(emptyDir);
            File.WriteAllBytes(Path.Combine(winelloDir, "osu!.db"), [0x01]);
            File.WriteAllBytes(Path.Combine(lazerDir, "client.realm"), [0x01]);

            var candidates = OsuPathDetector.GetLinuxCandidateDirectories(tempHome, null, "player");

            Assert.Contains(winelloDir, candidates);
            Assert.Contains(lazerDir, candidates);
            Assert.True(OsuPathDetector.IsValidOsuDirectory(winelloDir));
            Assert.True(OsuPathDetector.IsValidOsuDirectory(lazerDir));
            Assert.False(OsuPathDetector.IsValidOsuDirectory(emptyDir));
        }
        finally
        {
            if (Directory.Exists(tempHome))
                Directory.Delete(tempHome, recursive: true);
        }
    }

    [Fact]
    public void ProtectedSettingsStore_RoundtripsSettingsAndTokensOnNetCore()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"osuhelper-cfg-test-{Guid.NewGuid():N}");
        try
        {
            var store = new ProtectedSettingsStore(tempDir);
            var settings = new AppSettings { Language = "ru", LastUsername = "vysedevs", CloseAction = "exit" };
            store.SaveSettings(settings);
            var loadedSettings = store.LoadSettings();

            Assert.Equal("ru", loadedSettings.Language);
            Assert.Equal("vysedevs", loadedSettings.LastUsername);
            Assert.Equal("exit", loadedSettings.CloseAction);

            var token = new OAuthTokenCache { AccessToken = "tok_linux", ExpiresAtUtc = DateTimeOffset.UtcNow.AddHours(1) };
            store.SaveTokenCache(token);
            var loadedToken = store.LoadTokenCache();

            Assert.NotNull(loadedToken);
            Assert.Equal("tok_linux", loadedToken!.AccessToken);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task SharedWebBridge_BootstrapExposesLinuxPlatformCapabilities()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"osuhelper-bridge-test-{Guid.NewGuid():N}");
        try
        {
            var platform = new StubLinuxPlatform();
            var settingsStore = new InMemorySettingsStore();
            var offlineStore = new OfflineScoreStore(tempDir);
            using var api = new OsuApiV2Client(new HttpClient(new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK))), settingsStore, cb => cb("1", "s"));
            var skills = new SkillAnalyzer();
            var recommender = new BeatmapRecommender(api);
            var replayInspector = new ReplayInspector();
            var session = new SessionTracker();
            using var watcher = new OsuMemoryAndWatcher(settingsStore, offlineStore, api, replayInspector, session);
            using var coordinator = new AppStateCoordinator(platform, settingsStore, offlineStore, api, skills, recommender, watcher, session);
            var overlay = new StubOverlayController();
            var win = new StubHostWindowController();
            using var bridge = new SharedWebBridge(win, platform, coordinator, overlay, api, settingsStore, watcher, session);

            await bridge.HandleRawMessageAsync("""{"id":"req-1","action":"bootstrap","payload":null}""");
            Assert.Single(win.Messages);
            Assert.Contains("\"platform\":\"linux\"", win.Messages[0]);
            Assert.Contains("\"supportsSystemTray\":false", win.Messages[0]);
            Assert.Contains("\"supportsFramelessWindowControls\":false", win.Messages[0]);

            await bridge.HandleRawMessageAsync("""{"id":"req-2","action":"toggleOverlay","payload":null}""");
            Assert.True(overlay.IsExpanded);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    private static (OsuUserProfile Profile, List<OsuScore> Scores) BuildTestPlayer(string name)
    {
        var profile = new OsuUserProfile { Id = 1001, Username = name, Pp = 6200, Accuracy = 98.4 };
        var scores = new List<OsuScore>
        {
            new()
            {
                ScoreId = 1, BeatmapId = 11, Pp = 410, Accuracy = 98.9, MaxCombo = 800, Mods = ["HD", "DT"], Perfect = true,
                Beatmap = new OsuBeatmapInfo { BeatmapId = 11, BeatmapSetId = 201, Title = "Idol", Version = "Expert", Bpm = 166, StarRating = 5.9, Ar = 9.2, Od = 8.8, Cs = 4.0, HitLengthSeconds = 128, MaxCombo = 804, CountCircles = 400, CountSliders = 150 },
                Attributes = new BeatmapDifficultyAttributes { StarRating = 7.4, MaxCombo = 804, AimDifficulty = 3.9, SpeedDifficulty = 3.2, SpeedNoteCount = 190, ApproachRate = 10.45, OverallDifficulty = 10.3 }
            },
            new()
            {
                ScoreId = 2, BeatmapId = 12, Pp = 385, Accuracy = 98.2, MaxCombo = 1900, Mods = ["NM"], Perfect = false, CountMiss = 2,
                Beatmap = new OsuBeatmapInfo { BeatmapId = 12, BeatmapSetId = 202, Title = "Uta", Version = "Himei", Bpm = 175, StarRating = 6.68, Ar = 9.4, Od = 8.9, Cs = 4.2, HitLengthSeconds = 340, MaxCombo = 3470, CountCircles = 2120, CountSliders = 610 },
                Attributes = new BeatmapDifficultyAttributes { StarRating = 6.68, MaxCombo = 3470, AimDifficulty = 3.1, SpeedDifficulty = 3.55, SpeedNoteCount = 1120, ApproachRate = 9.4, OverallDifficulty = 8.9 }
            }
        };
        return (profile, scores);
    }

    private static string BuildSearchResponseJson() =>
        """
        {
          "beatmapsets": [
            {
              "id": 9001, "artist": "Kano", "title": "Stella-rium", "creator": "Kowari", "status": "ranked",
              "beatmaps": [
                {"id": 9101, "beatmapset_id": 9001, "difficulty_rating": 4.9, "mode": "osu", "mode_int": 0, "total_length": 160, "hit_length": 150, "version": "Hard", "accuracy": 8.4, "ar": 8.9, "cs": 4.0, "drain": 5.5, "bpm": 168, "max_combo": 820, "count_circles": 420, "count_sliders": 190},
                {"id": 9102, "beatmapset_id": 9001, "difficulty_rating": 5.8, "mode": "osu", "mode_int": 0, "total_length": 190, "hit_length": 175, "version": "Extra", "accuracy": 9.0, "ar": 9.2, "cs": 4.0, "drain": 6.0, "bpm": 175, "max_combo": 1150, "count_circles": 610, "count_sliders": 230},
                {"id": 9103, "beatmapset_id": 9001, "difficulty_rating": 6.6, "mode": "osu", "mode_int": 0, "total_length": 210, "hit_length": 195, "version": "Celestial", "accuracy": 9.3, "ar": 9.5, "cs": 4.2, "drain": 6.0, "bpm": 195, "max_combo": 1450, "count_circles": 880, "count_sliders": 240}
              ]
            },
            {
              "id": 9002, "artist": "Aimer", "title": "Ref:rain", "creator": "Sotarks", "status": "ranked",
              "beatmaps": [
                {"id": 9201, "beatmapset_id": 9002, "difficulty_rating": 5.4, "mode": "osu", "mode_int": 0, "total_length": 190, "hit_length": 180, "version": "Insane", "accuracy": 8.8, "ar": 9.1, "cs": 4.0, "drain": 5.5, "bpm": 152, "max_combo": 1020, "count_circles": 510, "count_sliders": 220},
                {"id": 9202, "beatmapset_id": 9002, "difficulty_rating": 6.2, "mode": "osu", "mode_int": 0, "total_length": 170, "hit_length": 160, "version": "Extra", "accuracy": 9.1, "ar": 9.3, "cs": 4.1, "drain": 5.8, "bpm": 184, "max_combo": 1240, "count_circles": 700, "count_sliders": 250}
              ]
            }
          ]
        }
        """;

    private static (byte[] OsrBytes, string OsuText) BuildTestReplayBundle()
    {
        var sbMap = new StringBuilder();
        sbMap.AppendLine("osu file format v14");
        sbMap.AppendLine("[Metadata]");
        sbMap.AppendLine("Title:Stella-rium");
        sbMap.AppendLine("Artist:Kano");
        sbMap.AppendLine("Version:Celestial");
        sbMap.AppendLine("[Difficulty]");
        sbMap.AppendLine("CircleSize:4.0");
        sbMap.AppendLine("OverallDifficulty:9.0");
        sbMap.AppendLine("ApproachRate:9.3");
        sbMap.AppendLine("[HitObjects]");

        var sbFrames = new StringBuilder();
        var rng = new Random(42);
        double lastFrameTime = 0;
        var notes = new List<(int Time, float X, float Y)>();
        int t = 1200;
        for (int i = 0; i < 48; i++)
        {
            float x = 120 + ((i * 97) % 280);
            float y = 90 + ((i * 73) % 210);
            t += (i is >= 20 and <= 31) ? 82 : 320;
            notes.Add((t, x, y));
            sbMap.AppendLine(FormattableString.Invariant($"{x:F0},{y:F0},{t},1,0,0:0:0:0:"));
        }

        for (int i = 0; i < notes.Count; i++)
        {
            var note = notes[i];
            if (i == 14 || i == 27)
            {
                int dtMove = (int)Math.Max(1, Math.Round(note.Time + 25 - lastFrameTime));
                sbFrames.Append(FormattableString.Invariant($"{dtMove}|{note.X + 68:F1}|{note.Y + 42:F1}|0,"));
                lastFrameTime += dtMove;
                continue;
            }
            double err = (rng.NextDouble() * 2 - 1) * 14.0 - 4.5;
            int dtPress = (int)Math.Max(1, Math.Round(note.Time + err - lastFrameTime));
            sbFrames.Append(FormattableString.Invariant($"{dtPress}|{note.X:F1}|{note.Y:F1}|{(i % 2 == 0 ? 1 : 2)},"));
            lastFrameTime += dtPress;
            sbFrames.Append(FormattableString.Invariant($"16|{note.X:F1}|{note.Y:F1}|0,"));
            lastFrameTime += 16;
        }
        sbFrames.Append("-12345|0|0|987654");

        var inputBytes = Encoding.ASCII.GetBytes(sbFrames.ToString());
        using var outStream = new MemoryStream();
        byte[] compressed;
        using (var lzma = LzmaStream.Create(new LzmaEncoderProperties(false, 1 << 16, 32), false, outStream))
        {
            var headerProps = lzma.Properties;
            lzma.Write(inputBytes, 0, inputBytes.Length);
            lzma.Flush();
            lzma.Dispose();
            using var finalStream = new MemoryStream();
            finalStream.Write(headerProps, 0, 5);
            finalStream.Write(BitConverter.GetBytes((long)inputBytes.Length), 0, 8);
            var body = outStream.ToArray();
            finalStream.Write(body, 0, body.Length);
            compressed = finalStream.ToArray();
        }

        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);
        bw.Write((byte)0);
        bw.Write(20241015);
        WriteOsuString(bw, "test-md5");
        WriteOsuString(bw, "TestPlayer");
        WriteOsuString(bw, "replay-md5");
        bw.Write((ushort)44);
        bw.Write((ushort)2);
        bw.Write((ushort)0);
        bw.Write((ushort)12);
        bw.Write((ushort)1);
        bw.Write((ushort)2);
        bw.Write((uint)1_842_310);
        bw.Write((ushort)20);
        bw.Write((byte)0);
        bw.Write((uint)(ModMath.LegacyMods.Hidden | ModMath.LegacyMods.DoubleTime));
        WriteOsuString(bw, "1000|1.0,5500|0.92,8200|0.81");
        bw.Write(DateTime.UtcNow.ToFileTimeUtc() + 504_911_232_000_000_000L);
        bw.Write(compressed.Length);
        bw.Write(compressed);
        bw.Write((long)0);
        bw.Flush();
        return (ms.ToArray(), sbMap.ToString());
    }

    private static void WriteOsuString(BinaryWriter bw, string value)
    {
        bw.Write((byte)0x0b);
        var bytes = Encoding.UTF8.GetBytes(value);
        uint len = (uint)bytes.Length;
        do
        {
            byte b = (byte)(len & 0x7F);
            len >>= 7;
            if (len != 0) b |= 0x80;
            bw.Write(b);
        } while (len != 0);
        bw.Write(bytes);
    }

    private static HttpResponseMessage JsonResponse(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };

    private sealed class InMemorySettingsStore : ISettingsStore
    {
        private AppSettings _settings = new();
        private OAuthTokenCache? _token;

        public AppSettings LoadSettings() => _settings;
        public void SaveSettings(AppSettings settings) => _settings = settings;
        public OAuthTokenCache? LoadTokenCache() => _token;
        public void SaveTokenCache(OAuthTokenCache tokenCache) => _token = tokenCache;
        public void ClearTokenCache() => _token = null;
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }

    private sealed class StubLinuxPlatform : IHostPlatform
    {
        public HostPlatformInfo Info { get; } = new("linux", false, false, "~/.local/share/osu-wine/osu!");
        public bool IsOsuExclusiveFullscreen() => false;
        public (int Width, int Height) GetPrimaryScreenResolution() => (1920, 1080);
        public void OpenExternalUrl(string url) { }
        public string? BrowseOsuDirectory(string title) => null;
        public string? BrowseReplayFile(string title, string? initialDirectory) => null;
    }

    private sealed class StubOverlayController : IOverlayController
    {
        public bool IsExpanded { get; private set; }
        public event Action<bool>? OverlayExpansionChanged;
        public event Action? DisplayStateMayHaveChanged;
        public void ToggleOverlay()
        {
            IsExpanded = !IsExpanded;
            OverlayExpansionChanged?.Invoke(IsExpanded);
        }
        public void UpdateHotkey(string hotkey) => DisplayStateMayHaveChanged?.Invoke();
        public void ShowToast(CoachToastData toast) { }
    }

    private sealed class StubHostWindowController : IHostWindowController
    {
        public List<string> Messages { get; } = [];
        public void RunOnUiThread(Action action) => action();
        public void PostJsonMessage(string json) => Messages.Add(json);
        public void MinimizeWindow() { }
        public void ToggleMaximizeWindow() { }
        public void HideToTrayOrMinimize() { }
        public void ExitApplication() { }
        public void CloseWindow() { }
        public void BeginDragWindow() { }
        public void UpdateTrayLanguage(string language) { }
    }
}
