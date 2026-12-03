namespace OsuHelper.Core.Localization;

public static class L10n
{
    public static bool IsRussian(string? lang) =>
        string.Equals(lang, "ru", StringComparison.OrdinalIgnoreCase);

    public static string T(string? lang, string en, string ru) =>
        IsRussian(lang) ? ru : en;
}
