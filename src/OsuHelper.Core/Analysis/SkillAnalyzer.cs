using OsuHelper.Core.Localization;
using OsuHelper.Core.Models;

namespace OsuHelper.Core.Analysis;

public sealed class SkillAnalyzer
{
    public SkillProfile Analyze(
        OsuUserProfile profile,
        IReadOnlyList<OsuScore> bestScores,
        SkillProfile? previousProfile = null,
        string lang = "en")
    {
        var ordered = bestScores
            .OrderByDescending(s => s.Pp)
            .Take(100)
            .ToList();

        if (ordered.Count == 0)
        {
            return BuildEmptyProfile(profile, lang);
        }

        var jumpList = new List<(double Score, double Weight, string Title)>();
        var flowList = new List<(double Score, double Weight, string Title)>();
        var speedList = new List<(double Score, double Weight, string Title)>();
        var staminaList = new List<(double Score, double Weight, string Title)>();
        var accList = new List<(double Score, double Weight, string Title)>();
        var readingList = new List<(double Score, double Weight, string Title)>();
        var fingerList = new List<(double Score, double Weight, string Title)>();

        double weightedSrSum = 0;
        double weightedBpmSum = 0;
        double weightSum = 0;
        int fcCount = 0;
        int chokeCount = 0;
        double weightedComboRetention = 0;
        var accValues = new List<double>();

        for (int i = 0; i < ordered.Count; i++)
        {
            var s = ordered[i];
            double weight = Math.Pow(0.95, i);
            double acc = Math.Clamp(s.Accuracy, 50.0, 100.0);
            accValues.Add(acc);

            var attrs = s.Attributes ?? EstimateAttributes(s);
            double sr = Math.Max(0.5, attrs.StarRating);
            double aim = Math.Max(0.2, attrs.AimDifficulty);
            double speed = Math.Max(0.2, attrs.SpeedDifficulty);
            double effectiveBpm = ModMath.GetEffectiveBpm(s.Beatmap.Bpm > 0 ? s.Beatmap.Bpm : 160, s.Mods);
            double effectiveAr = attrs.ApproachRate > 0 ? attrs.ApproachRate : ModMath.GetEffectiveAr(s.Beatmap.Ar, s.Mods);
            double effectiveOd = attrs.OverallDifficulty > 0 ? attrs.OverallDifficulty : ModMath.GetEffectiveOd(s.Beatmap.Od, s.Mods);
            double effectiveCs = ModMath.GetEffectiveCs(s.Beatmap.Cs, s.Mods);
            double effectiveDrain = ModMath.GetEffectiveDrainSeconds(
                s.Beatmap.HitLengthSeconds > 0 ? s.Beatmap.HitLengthSeconds : 90,
                s.Mods);

            int maxCombo = attrs.MaxCombo > 0 ? attrs.MaxCombo : Math.Max(s.MaxCombo, s.Beatmap.MaxCombo);
            double comboRatio = maxCombo > 0 ? Math.Clamp((double)s.MaxCombo / maxCombo, 0.2, 1.0) : 0.85;
            bool isFc = s.CountMiss == 0 && (s.Perfect || comboRatio >= 0.96);
            bool isChoke = !isFc && s.CountMiss <= 3 && comboRatio >= 0.62;
            if (isFc) fcCount++;
            else if (isChoke) chokeCount++;

            weightedComboRetention += comboRatio * weight;
            weightedSrSum += sr * weight;
            weightedBpmSum += effectiveBpm * weight;
            weightSum += weight;

            double accNorm = Math.Clamp((acc - 88.0) / 12.0, 0.25, 1.04);
            double perfModBonus = (ModMath.HasMod(s.Mods, "HD") ? 1.5 : 0.0) + (ModMath.HasMod(s.Mods, "HR") ? 2.2 : 0.0);
            string mapLabel = $"{s.Beatmap.Title} [{s.Beatmap.Version}]" +
                              (s.Mods.Count > 0 ? $" +{string.Join("", s.Mods)}" : string.Empty);

            // 1. Jump Aim
            double csPrecisionFactor = 1.0 + Math.Clamp((effectiveCs - 4.0) * 0.055, -0.08, 0.20);
            double jumpBias = Math.Clamp(aim / Math.Max(0.4, speed), 0.75, 1.35);
            double jumpRaw = MapDifficultyToScore(aim * csPrecisionFactor * (0.90 + 0.10 * jumpBias), 4.65);
            double jumpScore = Math.Clamp(jumpRaw * (0.72 + 0.28 * accNorm) * (0.85 + 0.15 * comboRatio) + perfModBonus * 0.6, 5, 100);
            jumpList.Add((jumpScore, weight, mapLabel));

            // 2. Flow Aim
            int totalObjects = Math.Max(1, s.Beatmap.CountCircles + s.Beatmap.CountSliders);
            double speedNoteDensity = Math.Clamp(attrs.SpeedNoteCount / totalObjects, 0.08, 0.90);
            double flowCore = aim * 0.48 + speed * 0.52;
            double flowBonus = speedNoteDensity * 0.45 + Math.Clamp((attrs.SliderFactor - 1.0) * 0.5, 0, 0.35);
            double flowRaw = MapDifficultyToScore(flowCore * (0.78 + flowBonus), 4.45);
            double flowScore = Math.Clamp(flowRaw * (0.74 + 0.26 * accNorm) * (0.82 + 0.18 * comboRatio), 5, 100);
            flowList.Add((flowScore, weight, mapLabel));

            // 3. Speed
            double bpmFactor = Math.Clamp((effectiveBpm - 125.0) / 145.0, 0.15, 1.28);
            double streamVolume = Math.Clamp(attrs.SpeedNoteCount / 220.0, 0.42, 1.15);
            double speedRaw = MapDifficultyToScore(speed * (0.68 + 0.36 * bpmFactor) * Math.Sqrt(streamVolume), 4.35);
            double dtBoost = (ModMath.HasMod(s.Mods, "DT") || ModMath.HasMod(s.Mods, "NC")) && effectiveBpm >= 210 ? 4.0 : 0.0;
            double speedScore = Math.Clamp(speedRaw * (0.76 + 0.24 * accNorm) + dtBoost, 5, 100);
            speedList.Add((speedScore, weight, mapLabel));

            // 4. Stamina
            double lengthMultiplier = effectiveDrain switch
            {
                >= 220 => 1.24,
                >= 150 => 1.10 + (effectiveDrain - 150) / 500.0,
                >= 95 => 0.78 + (effectiveDrain - 95) / 172.0,
                _ => 0.48 + effectiveDrain / 316.0
            };
            double staminaRaw = MapDifficultyToScore((speed * 0.62 + sr * 0.24) * lengthMultiplier * Math.Clamp(attrs.SpeedNoteCount / 180.0, 0.55, 1.25), 4.55);
            double staminaScore = Math.Clamp(staminaRaw * (0.72 + 0.28 * comboRatio) * (0.80 + 0.20 * accNorm), 5, 100);
            staminaList.Add((staminaScore, weight, mapLabel));

            // 5. Accuracy & Rhythm
            double odFactor = Math.Clamp((effectiveOd - 5.0) / 5.5, 0.35, 1.16);
            double accSharpness = Math.Pow(Math.Clamp((acc - 91.0) / 9.0, 0.05, 1.0), 1.35);
            double accScore = Math.Clamp((36.0 + 62.0 * accSharpness * odFactor) * (0.72 + 0.28 * Math.Min(1.15, sr / 6.2)), 8, 100);
            accList.Add((accScore, weight, mapLabel));

            // 6. Reading
            double readingArBonus = effectiveAr switch
            {
                <= 7.8 => 22.0 + (7.8 - effectiveAr) * 5.0,
                <= 8.5 => 12.0 + (8.5 - effectiveAr) * 14.0,
                >= 10.6 => 20.0 + (effectiveAr - 10.6) * 18.0,
                >= 10.3 => 13.0 + (effectiveAr - 10.3) * 23.0,
                _ => 4.0
            };
            double visibilityBonus = (ModMath.HasMod(s.Mods, "HD") ? 9.5 : 0.0) +
                                     (ModMath.HasMod(s.Mods, "EZ") ? 14.0 : 0.0) +
                                     (ModMath.HasMod(s.Mods, "FL") ? 20.0 : 0.0);
            double strainComplexity = MapDifficultyToScore((attrs.AimDifficultStrainCount + attrs.SpeedDifficultStrainCount) / 8.5, 4.0) * 0.58;
            double readingScore = Math.Clamp(strainComplexity + readingArBonus + visibilityBonus + (sr * 2.2), 10, 100);
            readingList.Add((readingScore, weight, mapLabel));

            // 7. Finger Control
            double difficultStrainRatio = attrs.SpeedDifficultStrainCount / Math.Max(1.0, totalObjects * 0.04);
            double rhythmMix = Math.Clamp(speed * 0.65 + (attrs.SliderFactor - 0.9) * 1.1, 0.6, 5.5);
            double fingerBase = MapDifficultyToScore(rhythmMix * (0.78 + 0.28 * Math.Clamp(difficultStrainRatio, 0.4, 1.3)), 4.25);
            double fingerAccWeight = Math.Clamp((acc - 90.0) / 10.0, 0.35, 1.02);
            double fingerScore = Math.Clamp(fingerBase * (0.68 + 0.32 * fingerAccWeight) * (0.85 + 0.15 * odFactor), 8, 100);
            fingerList.Add((fingerScore, weight, mapLabel));
        }

        // 8. Consistency
        double avgComboRetention = weightSum > 0 ? weightedComboRetention / weightSum : 0.85;
        double fcRatio = (double)fcCount / ordered.Count;
        double chokePenalty = (double)chokeCount / ordered.Count * 18.0;
        double accStdDev = ComputeStdDev(accValues);
        double stabilityFromVariance = Math.Clamp(22.0 - accStdDev * 5.0, 0.0, 22.0);
        double consistencyScore = Math.Clamp(
            avgComboRetention * 46.0 + fcRatio * 34.0 + stabilityFromVariance - chokePenalty,
            10,
            100);

        var prevMap = previousProfile?.Skills.ToDictionary(x => x.Key, x => x.Score) ?? new Dictionary<SkillKey, double>();

        var skills = new List<SkillScoreItem>
        {
            BuildSkill(SkillKey.JumpAim, "Jump Aim", L10n.T(lang, "Jump Aim", "Резкий аим"), jumpList, prevMap,
                L10n.T(lang, "Precision and snap speed on wide jumps and sharp angles.", "Точность и скорость наведения на дальние джампы и острые углы.")),
            BuildSkill(SkillKey.FlowAim, "Flow Aim", L10n.T(lang, "Flow Aim", "Плавный аим"), flowList, prevMap,
                L10n.T(lang, "Cursor path control across streams, spaced streams, and curves.", "Контроль траектории курсора на стримах, спейс-стримах и дугах.")),
            BuildSkill(SkillKey.Speed, "Speed", L10n.T(lang, "Speed", "Скорость"), speedList, prevMap,
                L10n.T(lang, "Tapping speed at high BPM (190–250+ BPM) and under DT/NC.", "Скорость таппинга на высоком BPM (190–250+ BPM) и под DT/NC.")),
            BuildSkill(SkillKey.Stamina, "Stamina", L10n.T(lang, "Stamina", "Выносливость"), staminaList, prevMap,
                L10n.T(lang, "Endurance and tempo control on long maps (>150s) and long streams.", "Удержание темпа и точности на длинных картах (>150 сек) и затяжных стримах.")),
            BuildSkill(SkillKey.AccuracyRhythm, "Accuracy & Rhythm", L10n.T(lang, "Accuracy", "Точность и ритм"), accList, prevMap,
                L10n.T(lang, "Clean 300s (98.5%–100%) on high OD 9–10.5+.", "Чистота 300-ок (98.5%–100%) на высоком OD 9–10.5+.")),
            BuildSkill(SkillKey.Reading, "Reading", L10n.T(lang, "Reading", "Чтение карт"), readingList, prevMap,
                L10n.T(lang, "Confidence on low AR (<8.5 / EZ / HD) and ultra-fast AR 10.3+ (DT).", "Уверенность на низком AR (<8.5 / EZ / HD) и сверхбыстром AR 10.3+ (DT).")),
            BuildSkill(SkillKey.FingerControl, "Finger Control", L10n.T(lang, "Finger Control", "Контроль пальцев"), fingerList, prevMap,
                L10n.T(lang, "Bursts, triplets, tempo switches, and irregular rhythms.", "Бёрсты, триплеты, смена темпа и нестандартные ритмические рисунки.")),
            new SkillScoreItem
            {
                Key = SkillKey.Consistency,
                Name = "Consistency",
                ShortLabel = L10n.T(lang, "Consistency", "Стабильность"),
                Score = Math.Round(consistencyScore, 1),
                TierLabel = GetTierLabel(consistencyScore),
                Summary = L10n.T(lang,
                    $"FCs: {fcCount}/{ordered.Count} maps, chokes: {chokeCount}, combo retention {avgComboRetention * 100:F0}%.",
                    $"FC: {fcCount}/{ordered.Count} карт, срывов (Choke): {chokeCount}, удержание комбо {avgComboRetention * 100:F0}%."),
                DeltaFromPrevious = prevMap.TryGetValue(SkillKey.Consistency, out var prevCons)
                    ? Math.Round(consistencyScore - prevCons, 1)
                    : 0,
                TopContributingMaps = ordered
                    .Where(s => s.CountMiss == 0)
                    .Take(3)
                    .Select(s => $"{s.Beatmap.Title} [{s.Beatmap.Version}]")
                    .ToList()
            }
        };

        var sortedDesc = skills.OrderByDescending(s => s.Score).ToList();
        var sortedAsc = skills.OrderBy(s => s.Score).ToList();

        double overall = Math.Round(skills.Average(s => s.Score), 1);
        double comfortSr = weightSum > 0 ? Math.Round(weightedSrSum / weightSum, 2) : 5.2;
        double comfortBpm = weightSum > 0 ? Math.Round(weightedBpmSum / weightSum, 0) : 175;

        var tags = BuildStrongestTags(sortedDesc, ordered, lang);
        var advice = BuildTrainingRecommendations(sortedAsc, comfortSr, comfortBpm, fcRatio, lang);

        return new SkillProfile
        {
            Username = profile.Username,
            UserId = profile.Id,
            ComputedAt = DateTimeOffset.UtcNow,
            OverallRating = overall,
            ComfortStarRating = comfortSr,
            ComfortBpm = comfortBpm,
            Skills = skills,
            StrongestTags = tags,
            WeakestSkills = sortedAsc.Take(2).Select(s => s.Key).ToList(),
            Recommendations = advice,
            AnalyzedPlayCount = ordered.Count
        };
    }

    private static SkillScoreItem BuildSkill(
        SkillKey key,
        string name,
        string shortLabel,
        List<(double Score, double Weight, string Title)> entries,
        Dictionary<SkillKey, double> prevMap,
        string summary)
    {
        // Combine weighted mean across all top plays with top-15% peak focus so spike skills are rewarded fairly.
        double wSum = entries.Sum(e => e.Weight);
        double weightedAvg = wSum > 0 ? entries.Sum(e => e.Score * e.Weight) / wSum : 0;
        double peakAvg = entries.OrderByDescending(e => e.Score).Take(Math.Max(3, entries.Count / 5)).Average(e => e.Score);
        double finalScore = Math.Round(Math.Clamp(weightedAvg * 0.62 + peakAvg * 0.38, 0, 100), 1);

        var topMaps = entries
            .OrderByDescending(e => e.Score)
            .Select(e => e.Title)
            .Distinct()
            .Take(3)
            .ToList();

        return new SkillScoreItem
        {
            Key = key,
            Name = name,
            ShortLabel = shortLabel,
            Score = finalScore,
            TierLabel = GetTierLabel(finalScore),
            Summary = summary,
            DeltaFromPrevious = prevMap.TryGetValue(key, out var prev) ? Math.Round(finalScore - prev, 1) : 0,
            TopContributingMaps = topMaps
        };
    }

    private static BeatmapDifficultyAttributes EstimateAttributes(OsuScore score)
    {
        double modSrBoost = 1.0;
        if (ModMath.HasMod(score.Mods, "DT") || ModMath.HasMod(score.Mods, "NC")) modSrBoost *= 1.28;
        else if (ModMath.HasMod(score.Mods, "HT")) modSrBoost *= 0.78;
        if (ModMath.HasMod(score.Mods, "HR")) modSrBoost *= 1.08;
        else if (ModMath.HasMod(score.Mods, "EZ")) modSrBoost *= 0.85;

        double sr = Math.Max(1.0, score.Beatmap.StarRating * modSrBoost);
        int objCount = Math.Max(40, score.Beatmap.CountCircles + score.Beatmap.CountSliders);
        double circleRatio = (double)Math.Max(1, score.Beatmap.CountCircles) / objCount;

        return new BeatmapDifficultyAttributes
        {
            StarRating = sr,
            MaxCombo = score.Beatmap.MaxCombo > 0 ? score.Beatmap.MaxCombo : objCount,
            AimDifficulty = sr * (0.48 + (1.0 - circleRatio) * 0.08),
            SpeedDifficulty = sr * (0.40 + circleRatio * 0.14),
            SliderFactor = 1.02,
            SpeedNoteCount = objCount * Math.Clamp(circleRatio * 0.65, 0.2, 0.75),
            AimDifficultStrainCount = sr * 2.1,
            SpeedDifficultStrainCount = sr * 1.6,
            ApproachRate = ModMath.GetEffectiveAr(score.Beatmap.Ar, score.Mods),
            OverallDifficulty = ModMath.GetEffectiveOd(score.Beatmap.Od, score.Mods)
        };
    }

    private static double MapDifficultyToScore(double difficultyMetric, double eliteCeiling)
    {
        // Smooth concave mapping from osu! strain value [0.5 .. eliteCeiling] into [15 .. 98]
        double normalized = Math.Clamp(difficultyMetric / eliteCeiling, 0.08, 1.35);
        return Math.Clamp(100.0 * (1.0 - Math.Exp(-1.65 * normalized)), 5, 99);
    }

    private static double ComputeStdDev(IReadOnlyList<double> values)
    {
        if (values.Count < 2) return 0;
        double avg = values.Average();
        double sumSq = values.Sum(v => (v - avg) * (v - avg));
        return Math.Sqrt(sumSq / values.Count);
    }

    private static string GetTierLabel(double score) => score switch
    {
        >= 90 => "Grandmaster",
        >= 80 => "Master",
        >= 70 => "Diamond",
        >= 58 => "Platinum",
        >= 45 => "Gold",
        >= 30 => "Silver",
        _ => "Bronze"
    };

    private static List<string> BuildStrongestTags(List<SkillScoreItem> sortedDesc, List<OsuScore> scores, string lang)
    {
        var tags = new List<string>();
        var topTwo = sortedDesc.Take(2).Select(s => s.Key).ToHashSet();

        if (topTwo.Contains(SkillKey.JumpAim)) tags.Add(L10n.T(lang, "Sharp Jump Aim", "Острый Jump Aim"));
        if (topTwo.Contains(SkillKey.FlowAim)) tags.Add(L10n.T(lang, "Smooth Flow & Streams", "Плавный Flow & Стримы"));
        if (topTwo.Contains(SkillKey.Speed)) tags.Add(L10n.T(lang, "High-BPM Speed", "Скоростной Таппинг"));
        if (topTwo.Contains(SkillKey.AccuracyRhythm)) tags.Add(L10n.T(lang, "Sniper Accuracy (OD9.5+)", "Снайперская Точность (OD9.5+)"));
        if (topTwo.Contains(SkillKey.Stamina)) tags.Add(L10n.T(lang, "Marathon Stamina", "Марафон-выносливость"));
        if (topTwo.Contains(SkillKey.Reading)) tags.Add(L10n.T(lang, "Sharp Reading", "Уверенный Reading"));
        if (topTwo.Contains(SkillKey.FingerControl)) tags.Add(L10n.T(lang, "Technical Finger Control", "Техничный Finger Control"));
        if (topTwo.Contains(SkillKey.Consistency)) tags.Add(L10n.T(lang, "Consistent FCs", "Стабильные FC"));

        int dtCount = scores.Count(s => ModMath.HasMod(s.Mods, "DT") || ModMath.HasMod(s.Mods, "NC"));
        int hdCount = scores.Count(s => ModMath.HasMod(s.Mods, "HD"));
        int hrCount = scores.Count(s => ModMath.HasMod(s.Mods, "HR"));

        if (dtCount >= scores.Count * 0.35) tags.Add(L10n.T(lang, "DT/NC Main", "DT/NC Мейн"));
        if (hdCount >= scores.Count * 0.40) tags.Add(L10n.T(lang, "Hidden Specialist", "Hidden Специалист"));
        if (hrCount >= scores.Count * 0.30) tags.Add(L10n.T(lang, "HardRock Precision", "HardRock Точность"));

        return tags.Distinct().Take(4).ToList();
    }

    private static List<string> BuildTrainingRecommendations(
        List<SkillScoreItem> sortedAsc,
        double comfortSr,
        double comfortBpm,
        double fcRatio,
        string lang)
    {
        var list = new List<string>();
        foreach (var weak in sortedAsc.Take(2))
        {
            var tip = weak.Key switch
            {
                SkillKey.Stamina => L10n.T(lang,
                    $"Stamina is lagging ({weak.Score:F0}/100): rotate 2.5–3+ minute maps (drain >150s) around {Math.Max(155, comfortBpm - 10):F0} BPM.",
                    $"Проседает Stamina ({weak.Score:F0}/100): добавьте в ротацию карты длиннее 2.5–3 минут (drain >150 сек) на {Math.Max(155, comfortBpm - 10):F0} BPM."),
                SkillKey.Reading => L10n.T(lang,
                    $"Growth area — Reading ({weak.Score:F0}/100): practice low AR (8.0–8.5) with HD or high AR 10.3+ with DT.",
                    $"Зона роста — Reading ({weak.Score:F0}/100): тренируйте карты с низким AR (8.0–8.5) с HD или высокий AR 10.3+ с DT."),
                SkillKey.AccuracyRhythm => L10n.T(lang,
                    $"Accuracy ({weak.Score:F0}/100) can grow on OD 9.2–10.0 maps targeting 99%+ and stable UR.",
                    $"Accuracy ({weak.Score:F0}/100) можно поднять за счёт игры на OD 9.2–10.0 с фокусом на 99%+ точности и стабильный UR."),
                SkillKey.Speed => L10n.T(lang,
                    $"Tapping Speed ({weak.Score:F0}/100): push tempo with short burst maps and DT +10–15 BPM above comfort.",
                    $"Скорость таппинга ({weak.Score:F0}/100): повышайте темп короткими бёрст-картами и DT-практикой на +10–15 BPM выше комфорта."),
                SkillKey.FlowAim => L10n.T(lang,
                    $"Flow Aim ({weak.Score:F0}/100): play spaced stream maps around ~{comfortSr:F2}★ and keep your eyes tracking the curve.",
                    $"Flow Aim ({weak.Score:F0}/100): играйте спейс-стрим карты ~{comfortSr:F2}★ без резких рывков, отслеживая курсор глазами."),
                SkillKey.JumpAim => L10n.T(lang,
                    $"Jump Aim ({weak.Score:F0}/100): focus on wide angles and CS 4.2+ around ~{comfortSr + 0.15:F2}★ with deliberate snaps.",
                    $"Jump Aim ({weak.Score:F0}/100): сфокусируйтесь на широких углах и CS 4.2+ на ~{comfortSr + 0.15:F2}★ с доводкой каждого клика."),
                SkillKey.FingerControl => L10n.T(lang,
                    $"Finger Control ({weak.Score:F0}/100): pick alt/tech maps with bursts and triplets at 155–185 BPM.",
                    $"Finger Control ({weak.Score:F0}/100): подберите техно/альтернативные карты с бёрстами и триплетами на 155–185 BPM."),
                _ => L10n.T(lang,
                    $"Consistency ({weak.Score:F0}/100): FC rate is {fcRatio * 100:F0}%. Try finishing full runs without early restarts.",
                    $"Consistency ({weak.Score:F0}/100): сейчас доля чистых FC составляет {fcRatio * 100:F0}%. Старайтесь доигрывать длинные попытки без рестартов.")
            };
            list.Add(tip);
        }

        list.Add(L10n.T(lang,
            $"Optimal comfort difficulty for PP right now: {comfortSr:F2}★ (~{comfortBpm:F0} BPM).",
            $"Оптимальная рабочая сложность для фарма прямо сейчас: {comfortSr:F2}★ (темп ~{comfortBpm:F0} BPM)."));
        return list;
    }

    private static SkillProfile BuildEmptyProfile(OsuUserProfile profile, string lang) => new()
    {
        Username = profile.Username,
        UserId = profile.Id,
        OverallRating = 0,
        ComfortStarRating = 4.5,
        ComfortBpm = 165,
        Skills = Enum.GetValues<SkillKey>().Select(k => new SkillScoreItem
        {
            Key = k,
            Name = k.ToString(),
            ShortLabel = k.ToString(),
            Score = 0,
            TierLabel = "Unranked"
        }).ToList(),
        Recommendations = [L10n.T(lang,
            "Player has no osu!standard top plays yet to compute a skill profile.",
            "У игрока пока нет топ-скоров osu!standard для расчёта профиля.")]
    };
}
