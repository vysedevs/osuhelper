namespace OsuHelper.Core.Models;

public enum SkillKey
{
    JumpAim,
    FlowAim,
    Speed,
    Stamina,
    AccuracyRhythm,
    Reading,
    FingerControl,
    Consistency
}

public sealed class SkillScoreItem
{
    public SkillKey Key { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ShortLabel { get; set; } = string.Empty;
    public double Score { get; set; }
    public string TierLabel { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public double DeltaFromPrevious { get; set; }
    public List<string> TopContributingMaps { get; set; } = [];
}

public sealed class SkillProfile
{
    public string Username { get; set; } = string.Empty;
    public long UserId { get; set; }
    public DateTimeOffset ComputedAt { get; set; } = DateTimeOffset.UtcNow;
    public double OverallRating { get; set; }
    public double ComfortStarRating { get; set; }
    public double ComfortBpm { get; set; }
    public List<SkillScoreItem> Skills { get; set; } = [];
    public List<string> StrongestTags { get; set; } = [];
    public List<SkillKey> WeakestSkills { get; set; } = [];
    public List<string> Recommendations { get; set; } = [];
    public int AnalyzedPlayCount { get; set; }
}
