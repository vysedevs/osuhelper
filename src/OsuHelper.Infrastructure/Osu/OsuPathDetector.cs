using System.Diagnostics;
using System.IO;
#if WINDOWS_HOST
using Microsoft.Win32;
#endif

namespace OsuHelper.Infrastructure.Osu;

public static class OsuPathDetector
{
    public static string? DetectOsuDirectory()
    {
        // 1. Running osu! process path (highest accuracy when game is active)
        if (TryDetectFromRunningProcesses() is { } activeDir)
            return activeDir;

#if WINDOWS_HOST
        // 2. Windows Registry URI handler & install keys
        if (OperatingSystem.IsWindows())
        {
            foreach (var candidate in ReadRegistryCandidates())
            {
                if (IsValidOsuDirectory(candidate))
                    return candidate;
            }
        }
#endif

        // 3. Standard OS installation paths
        IEnumerable<string> candidates = OperatingSystem.IsLinux()
            ? GetLinuxCandidateDirectories(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetEnvironmentVariable("XDG_DATA_HOME"),
                Environment.UserName)
            : GetWindowsCandidateDirectories();

        foreach (var path in candidates)
        {
            if (IsValidOsuDirectory(path))
                return path;
        }

        return null;
    }

    public static IReadOnlyList<string> GetLinuxCandidateDirectories(
        string homeDir,
        string? xdgDataHome = null,
        string? userName = null)
    {
        if (string.IsNullOrWhiteSpace(homeDir))
            return [];

        var dataHome = string.IsNullOrWhiteSpace(xdgDataHome)
            ? Path.Combine(homeDir, ".local", "share")
            : xdgDataHome;
        var user = string.IsNullOrWhiteSpace(userName) ? "steamuser" : userName;

        var list = new List<string>
        {
            // osu-winello (most common osu! stable installer on Linux)
            Path.Combine(dataHome, "osu-wine", "osu!"),
            Path.Combine(homeDir, ".local", "share", "osu-wine", "osu!"),
            Path.Combine(dataHome, "osu-wine", "WINE.win32", "drive_c", "osu!"),
            Path.Combine(dataHome, "osu-wine", "WINE.win32", "drive_c", "users", user, "AppData", "Local", "osu!"),
            // Lutris / generic Wine prefixes
            Path.Combine(homeDir, "Games", "osu!"),
            Path.Combine(homeDir, "Games", "osu"),
            Path.Combine(homeDir, "Games", "osu!", "drive_c", "osu!"),
            Path.Combine(homeDir, "Games", "osu", "drive_c", "osu!"),
            Path.Combine(homeDir, ".wine", "drive_c", "osu!"),
            Path.Combine(homeDir, ".wine", "drive_c", "users", user, "AppData", "Local", "osu!"),
            // Native osu!lazer (AppImage / Flatpak / distro packages)
            Path.Combine(dataHome, "osu"),
            Path.Combine(homeDir, ".local", "share", "osu"),
            Path.Combine(homeDir, ".var", "app", "sh.ppy.osu", "data", "osu")
        };

        return list.Distinct(StringComparer.Ordinal).ToList();
    }

    private static IReadOnlyList<string> GetWindowsCandidateDirectories()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var programFiles86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        return
        [
            Path.Combine(localAppData, "osu!"),
            Path.Combine(localAppData, "osulazer"),
            Path.Combine(programFiles86, "osu!"),
            @"C:\osu!",
            @"D:\osu!",
            @"C:\Games\osu!",
            @"D:\Games\osu!",
            @"E:\osu!"
        ];
    }

    private static string? TryDetectFromRunningProcesses()
    {
        try
        {
            foreach (var procName in new[] { "osu!", "osu!.exe", "osu!lazer" })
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
                        // Process might be elevated, Wine-wrapped, or exiting.
                    }
                    finally
                    {
                        proc.Dispose();
                    }
                }
            }

            if (OperatingSystem.IsLinux())
                return TryDetectFromLinuxProc();
        }
        catch
        {
            // Ignore process enumeration issues.
        }

        return null;
    }

    private static string? TryDetectFromLinuxProc()
    {
        if (!Directory.Exists("/proc"))
            return null;

        try
        {
            foreach (var dir in Directory.EnumerateDirectories("/proc"))
            {
                var name = Path.GetFileName(dir);
                if (!int.TryParse(name, out _))
                    continue;

                var cmdlinePath = Path.Combine(dir, "cmdline");
                if (!File.Exists(cmdlinePath))
                    continue;

                try
                {
                    var raw = File.ReadAllText(cmdlinePath);
                    if (!raw.Contains("osu!", StringComparison.OrdinalIgnoreCase))
                        continue;

                    foreach (var arg in raw.Split('\0', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var trimmed = arg.Trim().Trim('"');
                        if (trimmed.EndsWith("osu!.exe", StringComparison.OrdinalIgnoreCase) && Path.IsPathRooted(trimmed))
                        {
                            var candidate = Path.GetDirectoryName(trimmed);
                            if (IsValidOsuDirectory(candidate))
                                return candidate;
                        }
                    }
                }
                catch
                {
                    // Skip unreadable /proc/<pid> owned by other users.
                }
            }
        }
        catch
        {
            // Ignore /proc traversal errors.
        }

        return null;
    }

    public static bool IsValidOsuDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            return false;

        return File.Exists(Path.Combine(path, "osu!.exe")) ||
               File.Exists(Path.Combine(path, "osu!.db")) ||
               File.Exists(Path.Combine(path, "client.realm")) ||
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

#if WINDOWS_HOST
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
#endif
}
