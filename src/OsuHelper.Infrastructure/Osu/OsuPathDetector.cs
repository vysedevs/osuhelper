using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace OsuHelper.Infrastructure.Osu;

public static class OsuPathDetector
{
    public static string? DetectOsuDirectory()
    {
        // 1. Running osu! process path (highest accuracy when game is active)
        try
        {
            foreach (var procName in new[] { "osu!", "osu!lazer" })
            {
                foreach (var proc in Process.GetProcessesByName(procName))
                {
                    try
                    {
                        var exePath = proc.MainModule?.FileName;
                        if (!string.IsNullOrWhiteSpace(exePath))
                        {
                            var dir = Path.GetDirectoryName(exePath);
                            if (IsValidOsuDirectory(dir))
                                return dir;
                        }
                    }
                    catch
                    {
                        // Process might be elevated or exiting.
                    }
                    finally
                    {
                        proc.Dispose();
                    }
                }
            }
        }
        catch
        {
            // Ignore process enumeration issues.
        }

        // 2. Windows Registry URI handler & install keys
        foreach (var candidate in ReadRegistryCandidates())
        {
            if (IsValidOsuDirectory(candidate))
                return candidate;
        }

        // 3. Standard installation paths
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var programFiles86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var standardCandidates = new[]
        {
            Path.Combine(localAppData, "osu!"),
            Path.Combine(localAppData, "osulazer"),
            Path.Combine(programFiles86, "osu!"),
            @"C:\osu!",
            @"D:\osu!",
            @"C:\Games\osu!",
            @"D:\Games\osu!",
            @"E:\osu!"
        };

        foreach (var path in standardCandidates)
        {
            if (IsValidOsuDirectory(path))
                return path;
        }

        return null;
    }

    public static bool IsValidOsuDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            return false;

        return File.Exists(Path.Combine(path, "osu!.exe")) ||
               File.Exists(Path.Combine(path, "osu!.db")) ||
               Directory.Exists(Path.Combine(path, "Data", "r")) ||
               Directory.Exists(Path.Combine(path, "Replays")) ||
               Directory.Exists(Path.Combine(path, "Songs"));
    }

    public static IReadOnlyList<string> GetReplayWatchFolders(string osuRoot)
    {
        var folders = new List<string>();
        var dataR = Path.Combine(osuRoot, "Data", "r");
        var replays = Path.Combine(osuRoot, "Replays");

        if (Directory.Exists(dataR)) folders.Add(dataR);
        if (Directory.Exists(replays)) folders.Add(replays);
        return folders;
    }

    private static IEnumerable<string?> ReadRegistryCandidates()
    {
        yield return TryExtractFolderFromCommand(Registry.ClassesRoot, @"osu\shell\open\command");
        yield return TryExtractFolderFromCommand(Registry.CurrentUser, @"Software\Classes\osu\shell\open\command");
        yield return TryExtractFolderFromCommand(Registry.LocalMachine, @"SOFTWARE\Classes\osu\shell\open\command");
        yield return TryReadValue(Registry.CurrentUser, @"Software\osu!", "InstallPath");
        yield return TryExtractFolderFromCommand(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Uninstall\osu!", "DisplayIcon");
        yield return TryExtractFolderFromCommand(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\osu!", "DisplayIcon");
    }

    private static string? TryReadValue(RegistryKey hive, string subKey, string valueName)
    {
        try
        {
            using var key = hive.OpenSubKey(subKey);
            return key?.GetValue(valueName)?.ToString();
        }
        catch
        {
            return null;
        }
    }

    private static string? TryExtractFolderFromCommand(RegistryKey hive, string subKey, string? valueName = null)
    {
        try
        {
            using var key = hive.OpenSubKey(subKey);
            var raw = key?.GetValue(valueName)?.ToString();
            if (string.IsNullOrWhiteSpace(raw)) return null;

            raw = raw.Trim();
            string exePath;
            if (raw.StartsWith('"'))
            {
                int endQuote = raw.IndexOf('"', 1);
                if (endQuote <= 1) return null;
                exePath = raw[1..endQuote];
            }
            else
            {
                int exeIdx = raw.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                exePath = exeIdx > 0 ? raw[..(exeIdx + 4)] : raw.Split(' ')[0];
            }

            return Path.GetDirectoryName(exePath);
        }
        catch
        {
            return null;
        }
    }
}
