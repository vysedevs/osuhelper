using System.IO;
using System.Text;

namespace OsuHelper.Infrastructure.Osu;

public sealed class OsuDisplayConfigStatus
{
    public bool ConfigFound { get; init; }
    public string? ConfigFilePath { get; init; }
    public bool IsFullscreenEnabledInConfig { get; init; }
    public int ConfiguredWidth { get; init; }
    public int ConfiguredHeight { get; init; }
}

public static class OsuConfigHelper
{
    public static string? FindUserConfigPath(string? osuRoot)
    {
        if (string.IsNullOrWhiteSpace(osuRoot) || !Directory.Exists(osuRoot))
            return null;

        var preferred = Path.Combine(osuRoot, $"osu!.{Environment.UserName}.cfg");
        if (File.Exists(preferred))
            return preferred;

        try
        {
            return Directory.EnumerateFiles(osuRoot, "osu!.*.cfg", SearchOption.TopDirectoryOnly)
                .FirstOrDefault(p => !Path.GetFileName(p).Equals("osu!.cfg", StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return null;
        }
    }

    public static OsuDisplayConfigStatus ReadDisplayConfig(string? osuRoot)
    {
        var cfgPath = FindUserConfigPath(osuRoot);
        if (cfgPath is null || !File.Exists(cfgPath))
            return new OsuDisplayConfigStatus { ConfigFound = false };

        bool fullscreen = false;
        int width = 0;
        int height = 0;

        try
        {
            foreach (var rawLine in File.ReadAllLines(cfgPath, Encoding.UTF8))
            {
                var line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith('#')) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;

                var key = line[..eq].Trim();
                var val = line[(eq + 1)..].Trim();

                if (key.Equals("Fullscreen", StringComparison.OrdinalIgnoreCase))
                    fullscreen = val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase);
                else if (key.Equals("Width", StringComparison.OrdinalIgnoreCase) && int.TryParse(val, out var w))
                    width = w;
                else if (key.Equals("Height", StringComparison.OrdinalIgnoreCase) && int.TryParse(val, out var h))
                    height = h;
            }
        }
        catch
        {
            // Return best-known status if file is temporarily locked.
        }

        return new OsuDisplayConfigStatus
        {
            ConfigFound = true,
            ConfigFilePath = cfgPath,
            IsFullscreenEnabledInConfig = fullscreen,
            ConfiguredWidth = width,
            ConfiguredHeight = height
        };
    }

    public static (bool Success, string Message) EnableBorderlessMode(string? osuRoot, int nativeWidth, int nativeHeight)
    {
        var cfgPath = FindUserConfigPath(osuRoot);
        if (cfgPath is null || !File.Exists(cfgPath))
            return (false, "Файл конфигурации osu!.<User>.cfg не найден в папке игры.");

        try
        {
            var lines = File.ReadAllLines(cfgPath, Encoding.UTF8).ToList();
            bool hasFullscreen = false;
            bool hasWidth = false;
            bool hasHeight = false;

            for (int i = 0; i < lines.Count; i++)
            {
                var trimmed = lines[i].Trim();
                if (trimmed.StartsWith('#') || !trimmed.Contains('=')) continue;

                int eq = lines[i].IndexOf('=');
                var key = lines[i][..eq].Trim();

                if (key.Equals("Fullscreen", StringComparison.OrdinalIgnoreCase))
                {
                    lines[i] = "Fullscreen = 0";
                    hasFullscreen = true;
                }
                else if (key.Equals("Width", StringComparison.OrdinalIgnoreCase) && nativeWidth > 0)
                {
                    lines[i] = $"Width = {nativeWidth}";
                    hasWidth = true;
                }
                else if (key.Equals("Height", StringComparison.OrdinalIgnoreCase) && nativeHeight > 0)
                {
                    lines[i] = $"Height = {nativeHeight}";
                    hasHeight = true;
                }
            }

            if (!hasFullscreen) lines.Add("Fullscreen = 0");
            if (!hasWidth && nativeWidth > 0) lines.Add($"Width = {nativeWidth}");
            if (!hasHeight && nativeHeight > 0) lines.Add($"Height = {nativeHeight}");

            File.WriteAllLines(cfgPath, lines, Encoding.UTF8);
            return (true, "Режим «Без рамки» (Fullscreen = 0) записан в osu!.cfg. Если игра сейчас открыта — перезапустите osu! для применения.");
        }
        catch (Exception ex)
        {
            return (false, $"Не удалось обновить {Path.GetFileName(cfgPath)}: {ex.Message}");
        }
    }
}
