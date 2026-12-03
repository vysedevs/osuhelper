using OsuHelper.Core.Interfaces;
using OsuHelper.Core.Localization;
using OsuHelper.Core.Models;

namespace OsuHelper.Core.Analysis;

public sealed class BeatmapRecommender
{
    private readonly IOsuApiV2Client _apiClient;

    public BeatmapRecommender(IOsuApiV2Client apiClient)
    {
        _apiClient = apiClient;
    }

    public async Task<RecommendationBundle> RecommendAsync(
        SkillProfile skillProfile,
        IReadOnlyList<OsuScore> userBestScores,
        string mirrorProvider = "Nerinyan",
        CancellationToken ct = default,
        string lang = "en")
    {
        var playedSetIds = userBestScores.Select(s => s.Beatmap.BeatmapSetId).ToHashSet();
        var comfortSr = Math.Clamp(skillProfile.ComfortStarRating, 2.5, 9.5);
        var comfortBpm = Math.Clamp(skillProfile.ComfortBpm, 120, 270);
        var strongest = skillProfile.Skills.OrderByDescending(s => s.Score).FirstOrDefault()?.Key ?? SkillKey.JumpAim;
        var weakest = skillProfile.Skills.OrderBy(s => s.Score).Take(2).ToList();
        var weakPrimary = weakest.FirstOrDefault()?.Key ?? SkillKey.Stamina;

        var pool = await FetchCandidatePoolAsync(comfortSr, strongest, weakPrimary, ct);
        if (pool.Count < 8)
        {
            // Broaden search range once if strict queries yielded few ranked maps
            var broad = await _apiClient.SearchBeatmapsAsync(
                $"stars>={Math.Max(1.5, comfortSr - 2.0):F1} stars<={comfortSr + 1.2:F1}",
                "ranked",
                "plays_desc",
                ct);
            pool.AddRange(broad);
        }

        // Deduplicate by BeatmapId and exclude maps already in player's top-100 if enough candidates exist.
        var deduped = pool
            .GroupBy(b => b.BeatmapId)
            .Select(g => g.First())
            .ToList();

        var freshPool = deduped.Where(b => !playedSetIds.Contains(b.BeatmapSetId)).ToList();
        if (freshPool.Count < 9)
            freshPool = deduped;

        var preferredMods = InferPreferredMods(userBestScores);

        var comfortList = BuildComfortFarm(freshPool, comfortSr, comfortBpm, strongest, preferredMods, mirrorProvider, lang);
        var weaknessList = BuildWeaknessTraining(freshPool, comfortSr, comfortBpm, weakest, mirrorProvider, lang);
        var warmUpList = BuildWarmUpPlan(freshPool, comfortSr, mirrorProvider, lang);

        return new RecommendationBundle
        {
            ComfortFarm = comfortList,
            WeaknessTraining = weaknessList,
            WarmUpPlan = warmUpList,
            WeakestSkillNames = weakest.Select(w => w.ShortLabel).ToList(),
            GeneratedAt = DateTimeOffset.UtcNow
        };
    }

    private async Task<List<OsuBeatmapInfo>> FetchCandidatePoolAsync(
        double comfortSr,
        SkillKey strongest,
        SkillKey weakest,
        CancellationToken ct)
    {
        var results = new List<OsuBeatmapInfo>();
        var queries = new[]
        {
            $"stars>={Math.Max(2.0, comfortSr - 1.4):F1} stars<={comfortSr + 0.9:F1}",
            BuildQueryForSkill(weakest, comfortSr),
            BuildQueryForSkill(strongest, comfortSr)
        };

        foreach (var q in queries.Distinct())
        {
            try
            {
                var found = await _apiClient.SearchBeatmapsAsync(q, "ranked", "plays_desc", ct);
                results.AddRange(found);
            }
            catch
            {
                // Continue gracefully with remaining queries or fallback pool.
            }
        }

        return results;
    }

    private static string BuildQueryForSkill(SkillKey skill, double comfortSr) => skill switch
    {
        SkillKey.Stamina => $"stars>={Math.Max(2.5, comfortSr - 0.5):F1} stars<={comfortSr + 0.6:F1} length>=150",
        SkillKey.Speed => $"stars>={Math.Max(2.5, comfortSr - 0.7):F1} stars<={comfortSr + 0.6:F1} bpm>=190",
        SkillKey.AccuracyRhythm => $"stars>={Math.Max(2.5, comfortSr - 0.4):F1} stars<={comfortSr + 0.5:F1} od>=8.8",
        SkillKey.Reading => $"stars>={Math.Max(2.5, comfortSr - 0.8):F1} stars<={comfortSr + 0.4:F1} ar<=8.8",
        SkillKey.FlowAim => $"stars>={Math.Max(2.5, comfortSr - 0.4):F1} stars<={comfortSr + 0.6:F1} length>=130",
        _ => $"stars>={Math.Max(2.5, comfortSr - 0.6):F1} stars<={comfortSr + 0.6:F1}"
    };

    private static List<string> InferPreferredMods(IReadOnlyList<OsuScore> bestScores)
    {
        if (bestScores.Count == 0) return ["NM"];
        int dt = bestScores.Take(25).Count(s => ModMath.HasMod(s.Mods, "DT") || ModMath.HasMod(s.Mods, "NC"));
        int hd = bestScores.Take(25).Count(s => ModMath.HasMod(s.Mods, "HD"));
        int hr = bestScores.Take(25).Count(s => ModMath.HasMod(s.Mods, "HR"));

        var mods = new List<string>();
        if (hd >= 10) mods.Add("HD");
        if (dt >= 9) mods.Add("DT");
        else if (hr >= 8) mods.Add("HR");
        return mods.Count == 0 ? ["NM"] : mods;
    }

    private static List<BeatmapRecommendation> BuildComfortFarm(
        List<OsuBeatmapInfo> pool,
        double comfortSr,
        double comfortBpm,
        SkillKey strongest,
        List<string> preferredMods,
        string mirrorProvider,
        string lang)
    {
        var candidates = new List<BeatmapRecommendation>();

        foreach (var map in pool)
        {
            var mods = SelectModsForTargetSr(map, comfortSr * 0.985, preferredMods);
            var effSr = EstimateEffectiveSr(map.StarRating, mods);
            var ratio = effSr / Math.Max(1.0, comfortSr);
            if (ratio < 0.88 || ratio > 1.07) continue;

            double srFit = 100.0 - Math.Abs(ratio - 0.985) * 420.0;
            double bpmFit = 100.0 - Math.Min(40.0, Math.Abs(ModMath.GetEffectiveBpm(map.Bpm, mods) - comfortBpm) * 0.4);
            double match = Math.Clamp(srFit * 0.68 + bpmFit * 0.32, 60, 99);

            candidates.Add(CreateRecommendation(
                map,
                RecommendationMode.ComfortFarm,
                strongest,
                GetSkillName(strongest, lang),
                null,
                mods,
                effSr,
                match,
                L10n.T(lang,
                    $"Sweet spot ({ratio * 100:F0}% of your level), strong synergy with {GetSkillName(strongest, lang)}.",
                    $"Попадает в зону комфорта ({ratio * 100:F0}% от вашего уровня), сильная синергия с {GetSkillName(strongest, lang)}."),
                mirrorProvider));
        }

        return candidates
            .OrderByDescending(c => c.MatchScore)
            .Take(5)
            .ToList();
    }

    private static List<BeatmapRecommendation> BuildWeaknessTraining(
        List<OsuBeatmapInfo> pool,
        double comfortSr,
        double comfortBpm,
        List<SkillScoreItem> weakestSkills,
        string mirrorProvider,
        string lang)
    {
        var primary = weakestSkills.FirstOrDefault()?.Key ?? SkillKey.Stamina;
        var secondary = weakestSkills.Skip(1).FirstOrDefault()?.Key ?? SkillKey.Reading;
        var results = new List<BeatmapRecommendation>();

        foreach (var target in new[] { primary, secondary }.Distinct())
        {
            var scored = pool.Select(map =>
            {
                var mods = SuggestTrainingMods(map, target, comfortSr);
                var effSr = EstimateEffectiveSr(map.StarRating, mods);
                var effBpm = ModMath.GetEffectiveBpm(map.Bpm, mods);
                var effDrain = ModMath.GetEffectiveDrainSeconds(map.HitLengthSeconds, mods);
                var effAr = ModMath.GetEffectiveAr(map.Ar, mods);
                var effOd = ModMath.GetEffectiveOd(map.Od, mods);

                double targetRatio = effSr / Math.Max(1.0, comfortSr);
                double diffPenalty = Math.Abs(targetRatio - 1.06) * 180.0;
                double relevance = target switch
                {
                    SkillKey.Stamina => effDrain >= 150 ? 96 : (effDrain >= 120 ? 80 : 52),
                    SkillKey.Speed => effBpm >= Math.Max(190, comfortBpm * 1.04) ? 95 : 65,
                    SkillKey.Reading => (effAr <= 8.6 || effAr >= 10.3 || mods.Contains("HD")) ? 94 : 62,
                    SkillKey.AccuracyRhythm => effOd >= 9.0 ? 94 : 68,
                    SkillKey.FlowAim => map.HitLengthSeconds >= 130 && map.CountCircles > map.CountSliders * 1.3 ? 92 : 68,
                    SkillKey.FingerControl => map.Bpm is >= 150 and <= 205 && map.CountSliders >= 120 ? 90 : 66,
                    _ => 80
                };

                double match = Math.Clamp(relevance - diffPenalty * 0.35, 55, 99);
                var reason = BuildTrainingReason(target, effSr, effBpm, effDrain, effAr, effOd, lang);
                return CreateRecommendation(
                    map,
                    RecommendationMode.WeaknessTraining,
                    target,
                    GetSkillName(target, lang),
                    null,
                    mods,
                    effSr,
                    match,
                    reason,
                    mirrorProvider);
            })
            .OrderByDescending(r => r.MatchScore)
            .Take(3);

            results.AddRange(scored);
        }

        return results
            .GroupBy(r => r.Beatmap.BeatmapId)
            .Select(g => g.First())
            .Take(5)
            .ToList();
    }

    private static List<BeatmapRecommendation> BuildWarmUpPlan(
        List<OsuBeatmapInfo> pool,
        double comfortSr,
        string mirrorProvider,
        string lang)
    {
        var targets = new[]
        {
            (Stage: 1, TargetRatio: 0.77,
                Label: L10n.T(lang, "Warm-up hands & reading", "Разогрев кисти и глаз"),
                Reason: L10n.T(lang, "Stage 1/3: relaxed pace (~77% of peak) to ease into rhythm.", "Этап 1/3: спокойный темп (~77% от пика) для плавного входа в ритм.")),
            (Stage: 2, TargetRatio: 0.90,
                Label: L10n.T(lang, "Speed & aim ramp-up", "Разгон скорости и аима"),
                Reason: L10n.T(lang, "Stage 2/3: moderate acceleration (~90% difficulty) to stabilize timings.", "Этап 2/3: умеренное ускорение (~90% сложности) для стабилизации таймингов.")),
            (Stage: 3, TargetRatio: 1.00,
                Label: L10n.T(lang, "Peak readiness", "Выход на рабочую форму"),
                Reason: L10n.T(lang, "Stage 3/3: full working intensity (100%) before farm attempts.", "Этап 3/3: полная рабочая нагрузка (100%) перед фарма-попытками."))
        };

        var usedIds = new HashSet<long>();
        var plan = new List<BeatmapRecommendation>();

        foreach (var stage in targets)
        {
            var best = pool
                .Where(m => !usedIds.Contains(m.BeatmapId))
                .Select(m =>
                {
                    var mods = SelectModsForTargetSr(m, comfortSr * stage.TargetRatio, ["NM"]);
                    var effSr = EstimateEffectiveSr(m.StarRating, mods);
                    var delta = Math.Abs(effSr - comfortSr * stage.TargetRatio);
                    var match = Math.Clamp(99.0 - delta * 28.0, 62, 99);
                    return (Map: m, Mods: mods, EffSr: effSr, Delta: delta, Match: match);
                })
                .OrderBy(x => x.Delta)
                .FirstOrDefault();

            if (best.Map is not null)
            {
                usedIds.Add(best.Map.BeatmapId);
                plan.Add(CreateRecommendation(
                    best.Map,
                    RecommendationMode.WarmUpPlan,
                    null,
                    stage.Label,
                    stage.Stage,
                    best.Mods,
                    best.EffSr,
                    best.Match,
                    stage.Reason,
                    mirrorProvider));
            }
        }

        return plan;
    }

    private static List<string> SelectModsForTargetSr(OsuBeatmapInfo map, double targetSr, List<string> preferredMods)
    {
        var baseSr = Math.Max(0.5, map.StarRating);
        if (Math.Abs(baseSr - targetSr) <= 0.35 && !preferredMods.Contains("DT"))
            return preferredMods.Contains("HD") ? ["HD"] : ["NM"];

        if (baseSr * 1.28 <= targetSr + 0.35 && baseSr * 1.28 >= targetSr - 0.45)
            return preferredMods.Contains("HD") ? ["HD", "DT"] : ["DT"];

        if (baseSr * 1.08 <= targetSr + 0.30 && baseSr * 1.08 >= targetSr - 0.35 && preferredMods.Contains("HR"))
            return preferredMods.Contains("HD") ? ["HD", "HR"] : ["HR"];

        return ["NM"];
    }

    private static List<string> SuggestTrainingMods(OsuBeatmapInfo map, SkillKey target, double comfortSr) => target switch
    {
        SkillKey.Speed when map.StarRating * 1.28 <= comfortSr + 0.9 => ["DT"],
        SkillKey.Reading when map.Ar >= 9.0 && map.StarRating * 1.28 <= comfortSr + 0.9 => ["HD", "DT"],
        SkillKey.Reading when map.Ar <= 8.7 => ["HD"],
        SkillKey.AccuracyRhythm when map.Od <= 8.5 && map.StarRating * 1.08 <= comfortSr + 0.8 => ["HR"],
        _ => ["NM"]
    };

    private static double EstimateEffectiveSr(double baseSr, List<string> mods)
    {
        double mult = 1.0;
        if (mods.Contains("DT") || mods.Contains("NC")) mult *= 1.28;
        else if (mods.Contains("HT")) mult *= 0.78;
        if (mods.Contains("HR")) mult *= 1.08;
        else if (mods.Contains("EZ")) mult *= 0.85;
        return Math.Round(baseSr * mult, 2);
    }

    private static BeatmapRecommendation CreateRecommendation(
        OsuBeatmapInfo map,
        RecommendationMode mode,
        SkillKey? targetSkill,
        string targetSkillLabel,
        int? warmUpStage,
        List<string> mods,
        double effSr,
        double matchScore,
        string reason,
        string mirrorProvider)
    {
        var cleanMods = mods.Count == 0 ? ["NM"] : mods;
        var downloadUrl = mirrorProvider.Equals("Mino", StringComparison.OrdinalIgnoreCase)
            ? $"https://catboy.best/d/{map.BeatmapSetId}"
            : $"https://api.nerinyan.moe/d/{map.BeatmapSetId}";

        return new BeatmapRecommendation
        {
            Beatmap = map,
            Mode = mode,
            TargetSkill = targetSkill,
            TargetSkillLabel = targetSkillLabel,
            WarmUpStage = warmUpStage,
            RecommendedMods = cleanMods,
            EffectiveSr = effSr,
            EffectiveBpm = ModMath.GetEffectiveBpm(map.Bpm, cleanMods),
            EffectiveAr = ModMath.GetEffectiveAr(map.Ar, cleanMods),
            EffectiveOd = ModMath.GetEffectiveOd(map.Od, cleanMods),
            MatchScore = Math.Round(matchScore, 0),
            Reason = reason,
            OsuDirectUrl = $"osu://b/{map.BeatmapId}",
            DownloadOszUrl = downloadUrl,
            MirrorName = mirrorProvider
        };
    }

    private static string BuildTrainingReason(SkillKey target, double sr, double bpm, double drain, double ar, double od, string lang) =>
        target switch
        {
            SkillKey.Stamina => L10n.T(lang,
                $"Stamina drill: {drain:F0}s drain, {sr:F2}★ at {bpm:F0} BPM.",
                $"Тренировка выносливости: длительность {drain:F0} сек, {sr:F2}★ при {bpm:F0} BPM."),
            SkillKey.Speed => L10n.T(lang,
                $"Speed push: {bpm:F0} BPM ({sr:F2}★) to raise tapping ceiling.",
                $"Разгон таппинга: {bpm:F0} BPM ({sr:F2}★) для уверенной скорости пальцев."),
            SkillKey.Reading => L10n.T(lang,
                $"Pattern reading: AR {ar:F1} at {sr:F2}★ trains visual focus.",
                $"Чтение паттернов: нестандартный AR {ar:F1} на {sr:F2}★ прокачивает фокус."),
            SkillKey.AccuracyRhythm => L10n.T(lang,
                $"Rhythm precision: high OD {od:F1} ({sr:F2}★) for 99%+ consistency.",
                $"Чистота ритма: высокий OD {od:F1} ({sr:F2}★) для шлифовки 99%+."),
            SkillKey.FlowAim => L10n.T(lang,
                $"Flow control: streams & curves at {sr:F2}★ ({bpm:F0} BPM).",
                $"Плавный контроль: поток нот и слайдеры на {sr:F2}★ ({bpm:F0} BPM)."),
            _ => L10n.T(lang,
                $"Targeted drill for {GetSkillName(target, lang)} (+5–10% load).",
                $"Целевая тренировка навыка «{GetSkillName(target, lang)}» (+5–10% к нагрузке).")
        };

    public static string GetSkillName(SkillKey key, string lang = "en") => key switch
    {
        SkillKey.JumpAim => "Jump Aim",
        SkillKey.FlowAim => "Flow Aim",
        SkillKey.Speed => "Speed",
        SkillKey.Stamina => "Stamina",
        SkillKey.AccuracyRhythm => "Accuracy",
        SkillKey.Reading => "Reading",
        SkillKey.FingerControl => "Finger Control",
        SkillKey.Consistency => "Consistency",
        _ => key.ToString()
    };
}
