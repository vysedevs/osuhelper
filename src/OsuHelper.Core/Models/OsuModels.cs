namespace OsuHelper.Core.Models;

public sealed class OsuUserProfile
{
    public long Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string AvatarUrl { get; set; } = string.Empty;
    public string CoverUrl { get; set; } = string.Empty;
    public string CountryCode { get; set; } = "RU";
    public string CountryName { get; set; } = string.Empty;
    public int? GlobalRank { get; set; }
    public int? CountryRank { get; set; }
    public double Pp { get; set; }
    public double Accuracy { get; set; }
    public int PlayCount { get; set; }
    public long PlayTimeSeconds { get; set; }
    public double Level { get; set; }
    public int MaxCombo { get; set; }
    public bool IsSupporter { get; set; }
}

public sealed class OsuBeatmapInfo
{
    public long BeatmapId { get; set; }
    public long BeatmapSetId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string TitleUnicode { get; set; } = string.Empty;
    public string Artist { get; set; } = string.Empty;
    public string ArtistUnicode { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string Creator { get; set; } = string.Empty;
    public string CoverUrl { get; set; } = string.Empty;
    public string CardUrl { get; set; } = string.Empty;
    public string Checksum { get; set; } = string.Empty;
    public string Status { get; set; } = "ranked";
    public double Bpm { get; set; }
    public double StarRating { get; set; }
    public double Ar { get; set; }
    public double Od { get; set; }
    public double Cs { get; set; }
    public double Hp { get; set; }
    public int TotalLengthSeconds { get; set; }
    public int HitLengthSeconds { get; set; }
    public int MaxCombo { get; set; }
    public int CountCircles { get; set; }
    public int CountSliders { get; set; }
    public int CountSpinners { get; set; }
    public int PassCount { get; set; }
    public int PlayCount { get; set; }

    public string FullDisplayTitle =>
        string.IsNullOrWhiteSpace(Artist)
            ? Title
            : $"{Artist} - {Title} [{Version}]";
}

public sealed class BeatmapDifficultyAttributes
{
    public double StarRating { get; set; }
    public int MaxCombo { get; set; }
    public double AimDifficulty { get; set; }
    public double SpeedDifficulty { get; set; }
    public double FlashlightDifficulty { get; set; }
    public double SliderFactor { get; set; }
    public double SpeedNoteCount { get; set; }
    public double AimDifficultSliderCount { get; set; }
    public double AimDifficultStrainCount { get; set; }
    public double SpeedDifficultStrainCount { get; set; }
    public double ApproachRate { get; set; }
    public double OverallDifficulty { get; set; }
}

public sealed class OsuScore
{
    public long ScoreId { get; set; }
    public long UserId { get; set; }
    public long BeatmapId { get; set; }
    public double Pp { get; set; }
    public double Accuracy { get; set; }
    public int MaxCombo { get; set; }
    public string Rank { get; set; } = "A";
    public List<string> Mods { get; set; } = [];
    public long TotalScore { get; set; }
    public bool Perfect { get; set; }
    public bool Passed { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public int Count300 { get; set; }
    public int Count100 { get; set; }
    public int Count50 { get; set; }
    public int CountGeki { get; set; }
    public int CountKatu { get; set; }
    public int CountMiss { get; set; }
    public OsuBeatmapInfo Beatmap { get; set; } = new();
    public BeatmapDifficultyAttributes? Attributes { get; set; }
}
