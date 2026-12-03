namespace OsuHelper.Core.Models;

public enum RecommendationMode
{
    ComfortFarm,
    WeaknessTraining,
    WarmUpPlan
}

public sealed class BeatmapRecommendation
{
    public OsuBeatmapInfo Beatmap { get; set; } = new();
    public RecommendationMode Mode { get; set; }
    public SkillKey? TargetSkill { get; set; }
    public string TargetSkillLabel { get; set; } = string.Empty;
    public int? WarmUpStage { get; set; }
    public List<string> RecommendedMods { get; set; } = [];
    public double EffectiveSr { get; set; }
    public double EffectiveBpm { get; set; }
    public double EffectiveAr { get; set; }
    public double EffectiveOd { get; set; }
    public double MatchScore { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string OsuDirectUrl { get; set; } = string.Empty;
    public string DownloadOszUrl { get; set; } = string.Empty;
    public string MirrorName { get; set; } = "Nerinyan";
}

public sealed class RecommendationBundle
{
    public List<BeatmapRecommendation> ComfortFarm { get; set; } = [];
    public List<BeatmapRecommendation> WeaknessTraining { get; set; } = [];
    public List<BeatmapRecommendation> WarmUpPlan { get; set; } = [];
    public List<string> WeakestSkillNames { get; set; } = [];
    public DateTimeOffset GeneratedAt { get; set; } = DateTimeOffset.UtcNow;
}
