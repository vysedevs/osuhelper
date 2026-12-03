using System.Reflection;
using System.Text;

namespace OsuHelper.Linux.Services;

public static class LinuxEmbeddedAssets
{
    private const string Prefix = "wwwroot/";
    private static readonly Lazy<Dictionary<string, string>> ResourceMap = new(BuildResourceMap);

    private static Dictionary<string, string> BuildResourceMap()
    {
        var asm = typeof(LinuxEmbeddedAssets).Assembly;
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var name in asm.GetManifestResourceNames())
        {
            var normalized = name.Replace('\\', '/');
            if (!normalized.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
                continue;

            var rel = normalized[Prefix.Length..].TrimStart('/');
            map[rel] = name;
        }

        return map;
    }

    public static Stream? HandleCustomScheme(object sender, string scheme, string url, out string contentType)
    {
        var relPath = ExtractRelativePath(url);
        if (string.IsNullOrEmpty(relPath))
            relPath = "index.html";

        if (ResourceMap.Value.TryGetValue(relPath, out var manifestName))
        {
            var stream = typeof(LinuxEmbeddedAssets).Assembly.GetManifestResourceStream(manifestName);
            if (stream is not null)
            {
                contentType = GetMimeType(relPath);
                return stream;
            }
        }

        contentType = "text/plain";
        return new MemoryStream(Encoding.UTF8.GetBytes($"Asset not found: {relPath}"));
    }

    public static string? EnsureIconFile()
    {
        try
        {
            var xdgCache = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
            var cacheRoot = !string.IsNullOrWhiteSpace(xdgCache)
                ? xdgCache
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache");

            var dir = Path.Combine(cacheRoot, "osu!helper");
            Directory.CreateDirectory(dir);
            var iconPath = Path.Combine(dir, "osu-helper-icon.png");

            using var stream = typeof(LinuxEmbeddedAssets).Assembly.GetManifestResourceStream("assets/osu-helper-icon.png");
            if (stream is null)
                return null;

            using var fs = File.Create(iconPath);
            stream.CopyTo(fs);
            return iconPath;
        }
        catch
        {
            return null;
        }
    }

    private static string ExtractRelativePath(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            var abs = uri.AbsolutePath.TrimStart('/');
            if (!string.IsNullOrEmpty(abs))
                return abs;

            if (!string.IsNullOrEmpty(uri.Host) && !uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
                return uri.Host;
        }

        return url.Replace("app://localhost/", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("app://", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Split('#', '?')[0]
            .TrimStart('/');
    }

    private static string GetMimeType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".html" => "text/html; charset=utf-8",
        ".js" or ".mjs" => "application/javascript; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".svg" => "image/svg+xml",
        ".png" => "image/png",
        ".ico" => "image/x-icon",
        ".json" => "application/json; charset=utf-8",
        ".woff2" => "font/woff2",
        ".woff" => "font/woff",
        _ => "application/octet-stream"
    };
}
