using System.Globalization;
using OsuHelper.Core.Models;

namespace OsuHelper.Core.Replays;

public sealed class ParsedHitObject
{
    public float X { get; set; }
    public float Y { get; set; }
    public int TimeMs { get; set; }
    public int TypeMask { get; set; }
    public bool IsCircle => (TypeMask & 1) != 0;
    public bool IsSlider => (TypeMask & 2) != 0;
    public bool IsSpinner => (TypeMask & 8) != 0;
    public string PatternType { get; set; } = "Одиночная нота";
}

public sealed class ParsedOsuBeatmap
{
    public string Title { get; set; } = string.Empty;
    public string Artist { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string Creator { get; set; } = string.Empty;
    public long? BeatmapId { get; set; }
    public long? BeatmapSetId { get; set; }
    public double Hp { get; set; } = 5.0;
    public double Cs { get; set; } = 4.0;
    public double Od { get; set; } = 8.0;
    public double Ar { get; set; } = 9.0;
    public List<ParsedHitObject> HitObjects { get; set; } = [];
}

public static class OsuBeatmapParser
{
    public static ParsedOsuBeatmap Parse(string osuContent)
    {
        var map = new ParsedOsuBeatmap();
        if (string.IsNullOrWhiteSpace(osuContent))
            return map;

        string section = string.Empty;
        var lines = osuContent.Split(["\r\n", "\n"], StringSplitOptions.None);

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith("//", StringComparison.Ordinal))
                continue;

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                section = line[1..^1];
                continue;
            }

            if (section is "Metadata" or "Difficulty")
            {
                var sep = line.IndexOf(':');
                if (sep <= 0) continue;
                var key = line[..sep].Trim();
                var val = line[(sep + 1)..].Trim();

                if (section == "Metadata")
                {
                    switch (key)
                    {
                        case "Title": map.Title = val; break;
                        case "Artist": map.Artist = val; break;
                        case "Version": map.Version = val; break;
                        case "Creator": map.Creator = val; break;
                        case "BeatmapID" when long.TryParse(val, out var bid): map.BeatmapId = bid; break;
                        case "BeatmapSetID" when long.TryParse(val, out var sid): map.BeatmapSetId = sid; break;
                    }
                }
                else
                {
                    if (!double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                        continue;

                    switch (key)
                    {
                        case "HPDrainRate": map.Hp = d; break;
                        case "CircleSize": map.Cs = d; break;
                        case "OverallDifficulty": map.Od = d; break;
                        case "ApproachRate": map.Ar = d; break;
                    }
                }
            }
            else if (section == "HitObjects")
            {
                var parts = line.Split(',');
                if (parts.Length < 4) continue;
                if (!float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)) continue;
                if (!float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y)) continue;
                if (!int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var time)) continue;
                if (!int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var typeMask)) continue;

                map.HitObjects.Add(new ParsedHitObject
                {
                    X = x,
                    Y = y,
                    TimeMs = time,
                    TypeMask = typeMask
                });
            }
        }

        ClassifyPatterns(map.HitObjects);
        return map;
    }

    private static void ClassifyPatterns(List<ParsedHitObject> objects)
    {
        if (objects.Count == 0) return;

        // First mark consecutive fast-tap runs so streams (>=5) vs bursts (2..4) are cleanly distinguished.
        var isFastStep = new bool[objects.Count];
        for (int i = 1; i < objects.Count; i++)
        {
            int dt = objects[i].TimeMs - objects[i - 1].TimeMs;
            if (dt > 0 && dt <= 145 && !objects[i].IsSpinner && !objects[i - 1].IsSpinner)
            {
                isFastStep[i] = true;
            }
        }

        var fastRunLen = new int[objects.Count];
        int idx = 0;
        while (idx < objects.Count)
        {
            if (!isFastStep[idx])
            {
                idx++;
                continue;
            }

            int start = idx - 1;
            int end = idx;
            while (end + 1 < objects.Count && isFastStep[end + 1])
                end++;

            int len = end - start + 1;
            for (int k = start; k <= end; k++)
                fastRunLen[k] = len;

            idx = end + 1;
        }

        for (int i = 0; i < objects.Count; i++)
        {
            var obj = objects[i];
            if (obj.IsSpinner)
            {
                obj.PatternType = "Спиннер";
                continue;
            }

            if (obj.IsSlider)
            {
                obj.PatternType = fastRunLen[i] >= 5 ? "Стрим" : "Слайдер";
                continue;
            }

            if (fastRunLen[i] >= 5)
            {
                obj.PatternType = "Стрим";
                continue;
            }

            if (fastRunLen[i] >= 2)
            {
                obj.PatternType = "Бёрст";
                continue;
            }

            if (i > 0)
            {
                var prev = objects[i - 1];
                double dist = MathCompat.hypot(obj.X - prev.X, obj.Y - prev.Y);
                if (dist >= 105.0)
                {
                    obj.PatternType = "Джамп";
                    continue;
                }
            }

            obj.PatternType = "Одиночная нота";
        }
    }
}

internal static class MathCompat
{
    public static double hypot(double a, double b) => Math.Sqrt(a * a + b * b);
}
