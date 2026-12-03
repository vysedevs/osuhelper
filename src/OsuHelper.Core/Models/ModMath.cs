namespace OsuHelper.Core.Models;

public static class ModMath
{
    [Flags]
    public enum LegacyMods : uint
    {
        None = 0,
        NoFail = 1 << 0,
        Easy = 1 << 1,
        TouchDevice = 1 << 2,
        Hidden = 1 << 3,
        HardRock = 1 << 4,
        SuddenDeath = 1 << 5,
        DoubleTime = 1 << 6,
        Relax = 1 << 7,
        HalfTime = 1 << 8,
        Nightcore = 1 << 9,
        Flashlight = 1 << 10,
        Autoplay = 1 << 11,
        SpunOut = 1 << 12,
        Relax2 = 1 << 13,
        Perfect = 1 << 14,
        TargetPractice = 1 << 23
    }

    public static List<string> ParseModMask(uint modMask)
    {
        var mods = new List<string>();
        var mask = (LegacyMods)modMask;

        if (mask.HasFlag(LegacyMods.NoFail)) mods.Add("NF");
        if (mask.HasFlag(LegacyMods.Easy)) mods.Add("EZ");
        if (mask.HasFlag(LegacyMods.Hidden)) mods.Add("HD");
        if (mask.HasFlag(LegacyMods.HardRock)) mods.Add("HR");
        if (mask.HasFlag(LegacyMods.Nightcore)) mods.Add("NC");
        else if (mask.HasFlag(LegacyMods.DoubleTime)) mods.Add("DT");
        if (mask.HasFlag(LegacyMods.HalfTime)) mods.Add("HT");
        if (mask.HasFlag(LegacyMods.Flashlight)) mods.Add("FL");
        if (mask.HasFlag(LegacyMods.SuddenDeath)) mods.Add("SD");
        if (mask.HasFlag(LegacyMods.Perfect)) mods.Add("PF");
        if (mask.HasFlag(LegacyMods.SpunOut)) mods.Add("SO");
        if (mask.HasFlag(LegacyMods.Relax)) mods.Add("RX");
        if (mask.HasFlag(LegacyMods.TargetPractice)) mods.Add("TP");

        return mods;
    }

    public static double GetClockRate(IReadOnlyCollection<string> mods)
    {
        if (mods.Contains("DT", StringComparer.OrdinalIgnoreCase) ||
            mods.Contains("NC", StringComparer.OrdinalIgnoreCase))
        {
            return 1.5;
        }

        if (mods.Contains("HT", StringComparer.OrdinalIgnoreCase))
        {
            return 0.75;
        }

        return 1.0;
    }

    public static double GetEffectiveBpm(double baseBpm, IReadOnlyCollection<string> mods)
        => Math.Round(baseBpm * GetClockRate(mods), 1);

    public static double GetEffectiveDrainSeconds(double baseDrainSeconds, IReadOnlyCollection<string> mods)
        => Math.Round(baseDrainSeconds / GetClockRate(mods), 1);

    public static double GetEffectiveCs(double baseCs, IReadOnlyCollection<string> mods)
    {
        if (mods.Contains("HR", StringComparer.OrdinalIgnoreCase))
            return Math.Round(Math.Min(10.0, baseCs * 1.3), 2);
        if (mods.Contains("EZ", StringComparer.OrdinalIgnoreCase))
            return Math.Round(baseCs * 0.5, 2);
        return Math.Round(baseCs, 2);
    }

    public static double GetEffectiveAr(double baseAr, IReadOnlyCollection<string> mods)
    {
        double ar = baseAr;
        if (mods.Contains("HR", StringComparer.OrdinalIgnoreCase))
            ar = Math.Min(10.0, ar * 1.4);
        else if (mods.Contains("EZ", StringComparer.OrdinalIgnoreCase))
            ar *= 0.5;

        double preemptMs = ar <= 5.0
            ? 1800.0 - 120.0 * ar
            : 1200.0 - 150.0 * (ar - 5.0);

        preemptMs /= GetClockRate(mods);

        double effectiveAr = preemptMs >= 1200.0
            ? (1800.0 - preemptMs) / 120.0
            : 5.0 + (1200.0 - preemptMs) / 150.0;

        return Math.Round(Math.Clamp(effectiveAr, 0.0, 11.5), 2);
    }

    public static double GetEffectiveOd(double baseOd, IReadOnlyCollection<string> mods)
    {
        double od = baseOd;
        if (mods.Contains("HR", StringComparer.OrdinalIgnoreCase))
            od = Math.Min(10.0, od * 1.4);
        else if (mods.Contains("EZ", StringComparer.OrdinalIgnoreCase))
            od *= 0.5;

        double hitWindow300 = (80.0 - 6.0 * od) / GetClockRate(mods);
        double effectiveOd = (80.0 - hitWindow300) / 6.0;
        return Math.Round(Math.Clamp(effectiveOd, 0.0, 11.5), 2);
    }

    public static (double w300, double w100, double w50) GetHitWindowsMs(double baseOd, IReadOnlyCollection<string> mods)
    {
        double od = baseOd;
        if (mods.Contains("HR", StringComparer.OrdinalIgnoreCase))
            od = Math.Min(10.0, od * 1.4);
        else if (mods.Contains("EZ", StringComparer.OrdinalIgnoreCase))
            od *= 0.5;

        double rate = GetClockRate(mods);
        return (
            (80.0 - 6.0 * od) / rate,
            (140.0 - 8.0 * od) / rate,
            (200.0 - 10.0 * od) / rate
        );
    }

    public static double GetCircleRadiusOsuPx(double baseCs, IReadOnlyCollection<string> mods)
    {
        double cs = GetEffectiveCs(baseCs, mods);
        return Math.Max(8.0, 54.4 - 4.48 * cs);
    }

    public static bool HasMod(IReadOnlyCollection<string> mods, string mod)
        => mods.Contains(mod, StringComparer.OrdinalIgnoreCase);
}
