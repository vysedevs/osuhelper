namespace OsuHelper.Core.Models;

public sealed class ReplayFrame
{
    public double TimeMs { get; set; }
    public int DeltaMs { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public int KeysMask { get; set; }
}

public sealed class LifeBarSample
{
    public int TimeMs { get; set; }
    public double Health { get; set; }
}

public sealed class HitTimingPoint
{
    public double TimeMs { get; set; }
    public double ErrorMs { get; set; }
    public string Judgment { get; set; } = "300";
    public string PatternType { get; set; } = "Нота";
    public float X { get; set; }
    public float Y { get; set; }
}

public sealed class ReplayMistake
{
    public int TimeMs { get; set; }
    public string TimeFormatted { get; set; } = "00:00";
    public string PatternType { get; set; } = "Джамп";
    public string Description { get; set; } = string.Empty;
    public int ComboBeforeDrop { get; set; }
    public string ReasonHint { get; set; } = string.Empty;
}

public sealed class ReplayAnalysis
{
    public string FilePath { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string BeatmapTitle { get; set; } = string.Empty;
    public string BeatmapChecksum { get; set; } = string.Empty;
    public long? BeatmapId { get; set; }
    public string PlayerName { get; set; } = string.Empty;
    public List<string> Mods { get; set; } = [];
    public long TotalScore { get; set; }
    public int MaxCombo { get; set; }
    public int? BeatmapMaxCombo { get; set; }
    public double Accuracy { get; set; }
    public string Grade { get; set; } = "A";
    public int Count300 { get; set; }
    public int Count100 { get; set; }
    public int Count50 { get; set; }
    public int CountGeki { get; set; }
    public int CountKatu { get; set; }
    public int CountMiss { get; set; }
    public double UnstableRate { get; set; }
    public double ConvertedUnstableRate { get; set; }
    public double MeanErrorMs { get; set; }
    public double EarlyRatio { get; set; }
    public double LateRatio { get; set; }
    public List<HitTimingPoint> HitErrors { get; set; } = [];
    public List<ReplayMistake> Mistakes { get; set; } = [];
    public List<LifeBarSample> LifeBar { get; set; } = [];
    public string CoachVerdict { get; set; } = string.Empty;
    public string PracticalAdvice { get; set; } = string.Empty;
    public bool BeatmapMatchedToOsuFile { get; set; }
    public DateTimeOffset PlayedAt { get; set; } = DateTimeOffset.UtcNow;
    public int FrameCount { get; set; }
}
