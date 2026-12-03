using System.Globalization;
using System.Text;
using OsuHelper.Core.Localization;
using OsuHelper.Core.Models;
using SharpCompress.Compressors.LZMA;

namespace OsuHelper.Core.Replays;

public sealed class ReplayInspector
{
    public ReplayAnalysis InspectFile(
        string osrFilePath,
        string? osuBeatmapText = null,
        OsuBeatmapInfo? onlineBeatmapMeta = null,
        string lang = "en")
    {
        var bytes = File.ReadAllBytes(osrFilePath);
        return InspectBytes(bytes, Path.GetFileName(osrFilePath), osrFilePath, osuBeatmapText, onlineBeatmapMeta, lang);
    }

    public ReplayAnalysis InspectBytes(
        byte[] osrBytes,
        string fileName = "replay.osr",
        string filePath = "",
        string? osuBeatmapText = null,
        OsuBeatmapInfo? onlineBeatmapMeta = null,
        string lang = "en")
    {
        using var ms = new MemoryStream(osrBytes);
        using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true);

        byte gameMode = br.ReadByte();
        _ = br.ReadInt32(); // osu! version
        string beatmapMd5 = ReadOsuString(br);
        string playerName = ReadOsuString(br);
        _ = ReadOsuString(br); // replay MD5

        int c300 = br.ReadUInt16();
        int c100 = br.ReadUInt16();
        int c50 = br.ReadUInt16();
        int cGeki = br.ReadUInt16();
        int cKatu = br.ReadUInt16();
        int cMiss = br.ReadUInt16();

        uint totalScore = br.ReadUInt32();
        int maxCombo = br.ReadUInt16();
        bool perfect = br.ReadByte() == 1;
        uint modsMask = br.ReadUInt32();
        string lifeBarRaw = ReadOsuString(br);
        long timestampTicks = br.ReadInt64();

        int compressedLength = br.ReadInt32();
        byte[] compressedPayload = compressedLength > 0 && ms.Position + compressedLength <= ms.Length
            ? br.ReadBytes(compressedLength)
            : [];

        long onlineScoreId = 0;
        if (ms.Position + 8 <= ms.Length)
            onlineScoreId = br.ReadInt64();

        var mods = ModMath.ParseModMask(modsMask);
        var lifeBar = ParseLifeBar(lifeBarRaw);
        var frames = DecompressAndParseFrames(compressedPayload);

        var totalHits = Math.Max(1, c300 + c100 + c50 + cMiss);
        double accuracy = Math.Round((c300 * 300.0 + c100 * 100.0 + c50 * 50.0) / (totalHits * 300.0) * 100.0, 2);
        string grade = ComputeGrade(c300, c100, c50, cMiss, mods);
        DateTimeOffset playedAt = timestampTicks > 504_911_232_000_000_000L
            ? new DateTimeOffset(DateTime.FromFileTimeUtc(Math.Max(0, timestampTicks - 504_911_232_000_000_000L)), TimeSpan.Zero)
            : DateTimeOffset.UtcNow;

        var parsedMap = !string.IsNullOrWhiteSpace(osuBeatmapText)
            ? OsuBeatmapParser.Parse(osuBeatmapText)
            : null;

        List<HitTimingPoint> hitErrors;
        List<ReplayMistake> mistakes;
        bool matchedToOsu = parsedMap is not null && parsedMap.HitObjects.Count > 0;

        if (matchedToOsu && gameMode == 0)
        {
            (hitErrors, mistakes) = AnalyzeWithBeatmap(frames, parsedMap!, mods, lifeBar, maxCombo, cMiss, lang);
        }
        else
        {
            (hitErrors, mistakes) = AnalyzeReplayTelemetryOnly(frames, lifeBar, c100, c50, cMiss, maxCombo, mods, lang);
        }

        double ur = ComputeUnstableRate(hitErrors);
        double clock = ModMath.GetClockRate(mods);
        double convertedUr = clock > 0 ? Math.Round(ur / clock, 2) : ur;
        double meanError = hitErrors.Count > 0 ? Math.Round(hitErrors.Average(h => h.ErrorMs), 2) : 0;
        int earlyCount = hitErrors.Count(h => h.ErrorMs < -2.0);
        int lateCount = hitErrors.Count(h => h.ErrorMs > 2.0);
        int nonZeroCount = Math.Max(1, earlyCount + lateCount);
        double earlyRatio = Math.Round((double)earlyCount / nonZeroCount * 100.0, 1);
        double lateRatio = Math.Round((double)lateCount / nonZeroCount * 100.0, 1);

        var title = !string.IsNullOrWhiteSpace(onlineBeatmapMeta?.FullDisplayTitle)
            ? onlineBeatmapMeta.FullDisplayTitle
            : parsedMap is not null && !string.IsNullOrWhiteSpace(parsedMap.Title)
                ? $"{parsedMap.Artist} - {parsedMap.Title} [{parsedMap.Version}]"
                : Path.GetFileNameWithoutExtension(fileName);

        var (verdict, advice) = BuildCoachVerdict(
            accuracy, ur, convertedUr, meanError, earlyRatio, lateRatio,
            cMiss, maxCombo, onlineBeatmapMeta?.MaxCombo, mistakes, matchedToOsu, mods, lang);

        return new ReplayAnalysis
        {
            FilePath = filePath,
            FileName = fileName,
            BeatmapTitle = title,
            BeatmapChecksum = beatmapMd5,
            BeatmapId = onlineBeatmapMeta?.BeatmapId ?? parsedMap?.BeatmapId,
            PlayerName = string.IsNullOrWhiteSpace(playerName) ? "Unknown" : playerName,
            Mods = mods.Count == 0 ? ["NM"] : mods,
            TotalScore = totalScore,
            MaxCombo = maxCombo,
            BeatmapMaxCombo = onlineBeatmapMeta?.MaxCombo,
            Accuracy = accuracy,
            Grade = grade,
            Count300 = c300,
            Count100 = c100,
            Count50 = c50,
            CountGeki = cGeki,
            CountKatu = cKatu,
            CountMiss = cMiss,
            UnstableRate = Math.Round(ur, 2),
            ConvertedUnstableRate = convertedUr,
            MeanErrorMs = meanError,
            EarlyRatio = earlyRatio,
            LateRatio = lateRatio,
            HitErrors = hitErrors,
            Mistakes = mistakes,
            LifeBar = lifeBar,
            CoachVerdict = verdict,
            PracticalAdvice = advice,
            BeatmapMatchedToOsuFile = matchedToOsu,
            PlayedAt = playedAt,
            FrameCount = frames.Count
        };
    }

    public static (string? BeatmapHash, string? PlayerName, List<string> Mods) PeekHeader(string osrFilePath)
    {
        try
        {
            using var fs = File.OpenRead(osrFilePath);
            using var br = new BinaryReader(fs, Encoding.UTF8);
            _ = br.ReadByte();
            _ = br.ReadInt32();
            var hash = ReadOsuString(br);
            var player = ReadOsuString(br);
            _ = ReadOsuString(br);
            fs.Position += 12; // 6 shorts
            fs.Position += 4 + 2 + 1; // score + combo + perfect
            uint modsMask = br.ReadUInt32();
            return (hash, player, ModMath.ParseModMask(modsMask));
        }
        catch
        {
            return (null, null, []);
        }
    }

    private static string LocalizePattern(string rawPattern, string lang) => rawPattern switch
    {
        "Стрим" => L10n.T(lang, "Stream", "Стрим"),
        "Бёрст" => L10n.T(lang, "Burst", "Бёрст"),
        "Джамп" => L10n.T(lang, "Jump", "Джамп"),
        "Слайдер" => L10n.T(lang, "Slider", "Слайдер"),
        "Спиннер" => L10n.T(lang, "Spinner", "Спиннер"),
        _ => L10n.T(lang, "Circle", "Одиночная нота")
    };

    private static (List<HitTimingPoint> HitErrors, List<ReplayMistake> Mistakes) AnalyzeWithBeatmap(
        List<ReplayFrame> frames,
        ParsedOsuBeatmap beatmap,
        List<string> mods,
        List<LifeBarSample> lifeBar,
        int maxCombo,
        int recordedMisses,
        string lang)
    {
        var hitErrors = new List<HitTimingPoint>();
        var mistakes = new List<ReplayMistake>();
        if (frames.Count == 0 || beatmap.HitObjects.Count == 0)
            return (hitErrors, mistakes);

        var (w300, w100, w50) = ModMath.GetHitWindowsMs(beatmap.Od, mods);
        double missWindow = Math.Max(w50 + 45.0, 165.0);
        double circleRadius = ModMath.GetCircleRadiusOsuPx(beatmap.Cs, mods) * 1.45;
        bool hardRock = ModMath.HasMod(mods, "HR");

        // Extract rising-edge click events (K1|M1 and K2|M2 pairs prevent double counting when mouse buttons enabled).
        var clicks = new List<(double TimeMs, float X, float Y)>();
        int prevKeys = 0;
        foreach (var frame in frames)
        {
            int cur = frame.KeysMask;
            bool k1Pressed = (cur & (1 | 4)) != 0 && (prevKeys & (1 | 4)) == 0;
            bool k2Pressed = (cur & (2 | 8)) != 0 && (prevKeys & (2 | 8)) == 0;
            if (k1Pressed || k2Pressed)
            {
                clicks.Add((frame.TimeMs, frame.X, frame.Y));
            }
            prevKeys = cur;
        }

        var usedClickIndices = new HashSet<int>();
        int clickCursor = 0;
        int currentCombo = 0;

        foreach (var obj in beatmap.HitObjects)
        {
            if (obj.IsSpinner)
            {
                currentCombo++;
                continue;
            }

            float objX = obj.X;
            float objY = hardRock ? 384f - obj.Y : obj.Y;

            while (clickCursor < clicks.Count && clicks[clickCursor].TimeMs < obj.TimeMs - missWindow)
                clickCursor++;

            int bestIdx = -1;
            double bestAbsDt = double.MaxValue;

            for (int c = clickCursor; c < clicks.Count && clicks[c].TimeMs <= obj.TimeMs + missWindow; c++)
            {
                if (usedClickIndices.Contains(c)) continue;
                var click = clicks[c];
                double dist = Math.Sqrt(Math.Pow(click.X - objX, 2) + Math.Pow(click.Y - objY, 2));
                if (dist > circleRadius) continue;

                double absDt = Math.Abs(click.TimeMs - obj.TimeMs);
                if (absDt < bestAbsDt)
                {
                    bestAbsDt = absDt;
                    bestIdx = c;
                }
            }

            if (bestIdx >= 0)
            {
                usedClickIndices.Add(bestIdx);
                double err = clicks[bestIdx].TimeMs - obj.TimeMs;
                double absErr = Math.Abs(err);

                string judgment = absErr <= w300 ? "300" :
                                  absErr <= w100 ? "100" :
                                  absErr <= w50 ? "50" : "Miss";

                var pattern = LocalizePattern(obj.PatternType, lang);
                hitErrors.Add(new HitTimingPoint
                {
                    TimeMs = obj.TimeMs,
                    ErrorMs = Math.Round(err, 2),
                    Judgment = judgment,
                    PatternType = pattern,
                    X = objX,
                    Y = objY
                });

                if (judgment == "Miss")
                {
                    mistakes.Add(CreateMistake(obj.TimeMs, pattern, currentCombo,
                        err < 0
                            ? L10n.T(lang, "Clicked too early outside the 50 window", "Слишком раннее нажатие мимо окна 50")
                            : L10n.T(lang, "Clicked too late (late reaction)", "Слишком позднее нажатие (не успели прочитать)"), lang));
                    currentCombo = 0;
                }
                else
                {
                    currentCombo++;
                }
            }
            else
            {
                var pattern = LocalizePattern(obj.PatternType, lang);
                var nearFrame = FindNearestFrame(frames, obj.TimeMs);
                double missDist = nearFrame is not null
                    ? Math.Sqrt(Math.Pow(nearFrame.X - objX, 2) + Math.Pow(nearFrame.Y - objY, 2))
                    : 999;

                string hint = missDist > circleRadius
                    ? L10n.T(lang, $"Aim missed by {missDist - circleRadius * 0.7:F0} px (under/over-aim)", $"Недовёл курсор на {missDist - circleRadius * 0.7:F0} px (аим-промах)")
                    : L10n.T(lang, "Missed tap / finger rhythm slip", "Пропуск нажатия / сбой ритма пальцев");

                mistakes.Add(CreateMistake(obj.TimeMs, pattern, currentCombo, hint, lang));
                hitErrors.Add(new HitTimingPoint
                {
                    TimeMs = obj.TimeMs,
                    ErrorMs = 0,
                    Judgment = "Miss",
                    PatternType = pattern,
                    X = objX,
                    Y = objY
                });
                currentCombo = 0;
            }
        }

        if (mistakes.Count == 0 && recordedMisses == 0 && maxCombo < beatmap.HitObjects.Count * 0.92)
        {
            AppendLifeBarDips(lifeBar, mistakes, maxCombo, lang);
        }

        return (hitErrors.Where(h => h.Judgment != "Miss").ToList(), mistakes.Take(16).ToList());
    }

    private static (List<HitTimingPoint> HitErrors, List<ReplayMistake> Mistakes) AnalyzeReplayTelemetryOnly(
        List<ReplayFrame> frames,
        List<LifeBarSample> lifeBar,
        int c100,
        int c50,
        int cMiss,
        int maxCombo,
        List<string> mods,
        string lang)
    {
        var points = new List<HitTimingPoint>();
        var mistakes = new List<ReplayMistake>();

        var tapTimes = new List<(double TimeMs, float X, float Y)>();
        int prevKeys = 0;
        foreach (var frame in frames)
        {
            int cur = frame.KeysMask;
            bool k1 = (cur & (1 | 4)) != 0 && (prevKeys & (1 | 4)) == 0;
            bool k2 = (cur & (2 | 8)) != 0 && (prevKeys & (2 | 8)) == 0;
            if (k1 || k2)
                tapTimes.Add((frame.TimeMs, frame.X, frame.Y));
            prevKeys = cur;
        }

        if (tapTimes.Count >= 4)
        {
            var deltas = new List<double>();
            for (int i = 1; i < tapTimes.Count; i++)
            {
                double dt = tapTimes[i].TimeMs - tapTimes[i - 1].TimeMs;
                if (dt is >= 45 and <= 260) deltas.Add(dt);
            }

            if (deltas.Count >= 4)
            {
                double medianDelta = deltas.OrderBy(d => d).ElementAt(deltas.Count / 2);
                for (int i = 1; i < tapTimes.Count; i++)
                {
                    double dt = tapTimes[i].TimeMs - tapTimes[i - 1].TimeMs;
                    if (dt is < 45 or > 260) continue;

                    double residual = Math.Clamp(dt - medianDelta, -45, 45);
                    string pattern = medianDelta <= 125
                        ? L10n.T(lang, "Stream", "Стрим")
                        : L10n.T(lang, "Burst", "Бёрст");
                    string judgment = Math.Abs(residual) <= 18 ? "300" : Math.Abs(residual) <= 32 ? "100" : "50";
                    points.Add(new HitTimingPoint
                    {
                        TimeMs = tapTimes[i].TimeMs,
                        ErrorMs = Math.Round(residual, 2),
                        Judgment = judgment,
                        PatternType = pattern,
                        X = tapTimes[i].X,
                        Y = tapTimes[i].Y
                    });
                }
            }
        }

        AppendLifeBarDips(lifeBar, mistakes, maxCombo, lang);
        if (mistakes.Count == 0 && cMiss > 0)
        {
            mistakes.Add(new ReplayMistake
            {
                TimeMs = 0,
                TimeFormatted = "—",
                PatternType = L10n.T(lang, "Combo break", "Срыв комбо"),
                Description = L10n.T(lang,
                    $"Recorded misses: {cMiss} (exact pattern needs local .osu beatmap file).",
                    $"Зафиксировано промахов: {cMiss} (без локального .osu файла точный паттерн определяется приблизительно)."),
                ComboBeforeDrop = maxCombo,
                ReasonHint = L10n.T(lang,
                    "Set your osu! folder in Settings so .osu beatmaps can be matched automatically.",
                    "Укажите папку osu! в настройках для точного сопоставления .osu файла карты.")
            });
        }

        return (points, mistakes);
    }

    private static void AppendLifeBarDips(List<LifeBarSample> lifeBar, List<ReplayMistake> mistakes, int maxCombo, string lang)
    {
        for (int i = 1; i < lifeBar.Count; i++)
        {
            double drop = lifeBar[i - 1].Health - lifeBar[i].Health;
            if (drop >= 0.065)
            {
                mistakes.Add(CreateMistake(
                    lifeBar[i].TimeMs,
                    L10n.T(lang, "HP Drop / Break", "Просадка HP / Срыв"),
                    maxCombo,
                    L10n.T(lang,
                        $"Sharp HP bar drop (-{drop * 100:F0}%), likely miss or sliderbreak.",
                        $"Резкое падение полоски HP (-{drop * 100:F0}%), вероятный промах или слайдербрейк."),
                    lang));
            }
        }
    }

    private static ReplayMistake CreateMistake(int timeMs, string patternType, int comboBefore, string hint, string lang)
    {
        var ts = TimeSpan.FromMilliseconds(Math.Max(0, timeMs));
        var timeStr = $"{(int)ts.TotalMinutes:00}:{ts.Seconds:00}";
        return new ReplayMistake
        {
            TimeMs = timeMs,
            TimeFormatted = timeStr,
            PatternType = patternType,
            ComboBeforeDrop = comboBefore,
            ReasonHint = hint,
            Description = L10n.T(lang, $"{patternType} at {timeStr}", $"{patternType} на {timeStr}")
        };
    }

    private static ReplayFrame? FindNearestFrame(List<ReplayFrame> frames, int targetTimeMs)
    {
        int lo = 0, hi = frames.Count - 1;
        while (lo <= hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (frames[mid].TimeMs < targetTimeMs) lo = mid + 1;
            else hi = mid - 1;
        }
        if (lo >= frames.Count) return frames.LastOrDefault();
        if (lo == 0) return frames[0];
        return Math.Abs(frames[lo].TimeMs - targetTimeMs) < Math.Abs(frames[lo - 1].TimeMs - targetTimeMs)
            ? frames[lo]
            : frames[lo - 1];
    }

    private static double ComputeUnstableRate(List<HitTimingPoint> points)
    {
        if (points.Count < 2) return 0;
        double mean = points.Average(p => p.ErrorMs);
        double variance = points.Sum(p => Math.Pow(p.ErrorMs - mean, 2)) / points.Count;
        return 10.0 * Math.Sqrt(variance);
    }

    private static string ComputeGrade(int c300, int c100, int c50, int cMiss, List<string> mods)
    {
        int total = Math.Max(1, c300 + c100 + c50 + cMiss);
        double r300 = (double)c300 / total;
        double r50 = (double)c50 / total;
        bool silver = ModMath.HasMod(mods, "HD") || ModMath.HasMod(mods, "FL");

        if (c100 == 0 && c50 == 0 && cMiss == 0) return silver ? "XH" : "X";
        if (r300 > 0.90 && r50 <= 0.01 && cMiss == 0) return silver ? "SH" : "S";
        if ((r300 > 0.80 && cMiss == 0) || r300 > 0.90) return "A";
        if ((r300 > 0.70 && cMiss == 0) || r300 > 0.80) return "B";
        if (r300 > 0.60) return "C";
        return "D";
    }

    private static (string Verdict, string Advice) BuildCoachVerdict(
        double acc,
        double ur,
        double convertedUr,
        double meanError,
        double earlyRatio,
        double lateRatio,
        int cMiss,
        int maxCombo,
        int? mapMaxCombo,
        List<ReplayMistake> mistakes,
        bool matchedToOsu,
        List<string> mods,
        string lang)
    {
        var urText = ModMath.GetClockRate(mods) > 1.05
            ? L10n.T(lang, $"UR {ur:F1} (conv. {convertedUr:F1})", $"UR {ur:F1} (конверт. {convertedUr:F1})")
            : $"UR {ur:F1}";

        string urTier = convertedUr switch
        {
            > 0 and <= 75 => L10n.T(lang, "elite rhythm control", "элитный контроль ритма"),
            <= 95 => L10n.T(lang, "very steady tapping", "очень стабильный таппинг"),
            <= 120 => L10n.T(lang, "solid working rhythm", "хороший рабочий ритм"),
            <= 150 => L10n.T(lang, "noticeable timing spread", "есть заметный разброс по таймингам"),
            _ when convertedUr > 150 => L10n.T(lang, "high hit instability", "высокая нестабильность нажатий"),
            _ => L10n.T(lang, "insufficient timing data", "недостаточно данных по таймингам")
        };

        string biasText = Math.Abs(meanError) switch
        {
            < 3.5 => L10n.T(lang, "Early/Late balance is neutral", "баланс Early/Late в норме"),
            _ when meanError < 0 => L10n.T(lang,
                $"tending early (Early {earlyRatio:F0}%, avg {meanError:F1} ms)",
                $"тенденция нажимать раньше (Early {earlyRatio:F0}%, средн. {meanError:F1} мс)"),
            _ => L10n.T(lang,
                $"tending late (Late {lateRatio:F0}%, avg +{meanError:F1} ms)",
                $"тенденция опаздывать (Late {lateRatio:F0}%, средн. +{meanError:F1} мс)")
        };

        string patternSummary = mistakes.Count > 0
            ? L10n.T(lang,
                $"Main breaks: {string.Join(", ", mistakes.GroupBy(m => m.PatternType).OrderByDescending(g => g.Count()).Take(2).Select(g => $"{g.Key} ×{g.Count()}"))}",
                $"Основные срывы: {string.Join(", ", mistakes.GroupBy(m => m.PatternType).OrderByDescending(g => g.Count()).Take(2).Select(g => $"{g.Key} ×{g.Count()}"))}")
            : (cMiss == 0
                ? L10n.T(lang, "Clean pass with zero misses!", "Чистое прохождение без промахов!")
                : L10n.T(lang, $"Recorded misses: {cMiss}.", $"Зафиксировано {cMiss} промахов."));

        string verdict = $"{urText} — {urTier}; {biasText}. {patternSummary}";

        string advice;
        if (mistakes.Any(m => m.PatternType is "Stream" or "Стрим"))
        {
            advice = L10n.T(lang,
                "Stream breaks detected: match cursor speed to your tapping instead of rushing ahead with your eyes; run 2–3 maps slightly slower in BPM.",
                "Срыв на стримах: проверьте синхронизацию скорости курсора с таппингом — не перегоняйте поток глазами и сделайте 2–3 карты на чуть меньшем BPM.");
        }
        else if (mistakes.Any(m => m.PatternType is "Jump" or "Джамп"))
        {
            advice = L10n.T(lang,
                "Jump misses detected: ensure your click lands after the cursor stops on the circle rather than mid-travel.",
                "Промахи пришлись на джампы: следите, чтобы клик происходил уже после остановки курсора на ноте, а не «по пути».");
        }
        else if (meanError <= -6.0)
        {
            advice = L10n.T(lang,
                $"Hitting early (~{Math.Abs(meanError):F1} ms). Focus on beat-snap rhythm or try Local Offset -5 to -8 ms.",
                $"Вы жмёте раньше музыки (~{Math.Abs(meanError):F1} мс Early). Вслушивайтесь в бит-снэп или попробуйте Local Offset -5..-8 мс.");
        }
        else if (meanError >= 6.0)
        {
            advice = L10n.T(lang,
                $"Hitting late (~+{meanError:F1} ms). Read approach circles slightly earlier and stay relaxed on AR.",
                $"Есть запаздывание (~+{meanError:F1} мс Late). Читайте подходные круги чуть раньше и сфокусируйтесь на скорости реакции на AR.");
        }
        else if (mapMaxCombo is > 0 && cMiss <= 2 && maxCombo >= mapMaxCombo.Value * 0.72)
        {
            advice = L10n.T(lang,
                $"Close choke at {maxCombo}/{mapMaxCombo}x! You clearly have the skill for this FC — calm down and replay without watching combo.",
                $"Обидный Choke на {maxCombo}/{mapMaxCombo}x! Технически карта уже ваша — сделайте пару спокойных траев без взгляда на счётчик комбо.");
        }
        else if (!matchedToOsu)
        {
            advice = L10n.T(lang,
                "Configure your osu! folder in Settings so .osu hitobjects can be matched for exact per-note Hit Error analysis.",
                "Для по-нотного разбора Hit Error укажите папку osu! в настройках, чтобы подтянуть .osu файл карты.");
        }
        else
        {
            advice = L10n.T(lang,
                $"Great accuracy ({acc:F2}%): push +0.15★ higher or try HR/HD at this BPM to raise your ceiling.",
                $"Отличная точность ({acc:F2}%): переходите к картам на +0.15★ выше или тренируйте этот же BPM с HR/HD для поднятия потолка.");
        }

        return (verdict, advice);
    }

    public static List<ReplayFrame> DecompressAndParseFrames(byte[] compressedPayload)
    {
        if (compressedPayload.Length < 13)
            return [];

        try
        {
            byte[] props = compressedPayload[..5];
            long uncompressedSize = BitConverter.ToInt64(compressedPayload, 5);
            using var inStream = new MemoryStream(compressedPayload, 13, compressedPayload.Length - 13);
            using var lzma = LzmaStream.Create(props, inStream, inStream.Length, uncompressedSize);
            using var outReader = new StreamReader(lzma, Encoding.ASCII);
            string rawFrames = outReader.ReadToEnd();

            var frames = new List<ReplayFrame>(2048);
            double currentTime = 0;

            foreach (var token in rawFrames.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = token.Split('|');
                if (parts.Length < 4) continue;
                if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int delta)) continue;
                if (delta == -12345) continue; // Trailing RNG seed

                if (!float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)) continue;
                if (!float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)) continue;
                if (!int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int keys)) continue;

                currentTime += delta;
                frames.Add(new ReplayFrame
                {
                    DeltaMs = delta,
                    TimeMs = currentTime,
                    X = x,
                    Y = y,
                    KeysMask = keys
                });
            }

            return frames;
        }
        catch
        {
            return [];
        }
    }

    private static List<LifeBarSample> ParseLifeBar(string raw)
    {
        var list = new List<LifeBarSample>();
        if (string.IsNullOrWhiteSpace(raw)) return list;

        foreach (var entry in raw.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = entry.Split('|');
            if (parts.Length < 2) continue;
            if (int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int t) &&
                double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double hp))
            {
                list.Add(new LifeBarSample { TimeMs = t, Health = Math.Clamp(hp, 0, 1) });
            }
        }
        return list;
    }

    private static string ReadOsuString(BinaryReader br)
    {
        byte indicator = br.ReadByte();
        if (indicator == 0x00) return string.Empty;
        if (indicator != 0x0b) return string.Empty;

        int length = ReadUleb128(br);
        if (length <= 0) return string.Empty;
        var bytes = br.ReadBytes(length);
        return Encoding.UTF8.GetString(bytes);
    }

    private static int ReadUleb128(BinaryReader br)
    {
        int result = 0;
        int shift = 0;
        while (true)
        {
            byte b = br.ReadByte();
            result |= (b & 0x7F) << shift;
            if ((b & 0x80) == 0)
                break;
            shift += 7;
        }
        return result;
    }
}
