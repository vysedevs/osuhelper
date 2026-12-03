using System.IO;
using System.Text;
using System.Text.Json;
using OsuHelper.Core.Interfaces;
using OsuHelper.Core.Models;
using System.Security.Cryptography;

namespace OsuHelper.Infrastructure.Storage;

public sealed class ProtectedSettingsStore : ISettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _appDataDir;
    private readonly string _configPath;
    private readonly string _tokenPath;
    private readonly object _lock = new();

    public ProtectedSettingsStore(string? customDirectory = null)
    {
        _appDataDir = customDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "osu!helper");
        Directory.CreateDirectory(_appDataDir);
        _configPath = Path.Combine(_appDataDir, "config.json");
        _tokenPath = Path.Combine(_appDataDir, "oauth_token.dpapi");
    }

    public AppSettings LoadSettings()
    {
        lock (_lock)
        {
            if (!File.Exists(_configPath))
            {
                var defaults = new AppSettings();
                SaveSettings(defaults);
                return defaults;
            }

            try
            {
                var json = File.ReadAllText(_configPath, Encoding.UTF8);
                var dto = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
                dto.Language = string.Equals(dto.Language, "ru", StringComparison.OrdinalIgnoreCase) ? "ru" : "en";
                var ca = dto.CloseAction?.ToLowerInvariant();
                dto.CloseAction = ca is "tray" or "exit" ? ca : "ask";
                return dto;
            }
            catch
            {
                return new AppSettings();
            }
        }
    }

    public void SaveSettings(AppSettings settings)
    {
        lock (_lock)
        {
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(_configPath, json, Encoding.UTF8);
        }
    }

    public OAuthTokenCache? LoadTokenCache()
    {
        lock (_lock)
        {
            if (!File.Exists(_tokenPath)) return null;
            try
            {
                var protectedBytes = File.ReadAllBytes(_tokenPath);
                var plainBytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
                var json = Encoding.UTF8.GetString(plainBytes);
                return JsonSerializer.Deserialize<OAuthTokenCache>(json, JsonOptions);
            }
            catch
            {
                return null;
            }
        }
    }

    public void SaveTokenCache(OAuthTokenCache tokenCache)
    {
        lock (_lock)
        {
            var json = JsonSerializer.Serialize(tokenCache, JsonOptions);
            var plainBytes = Encoding.UTF8.GetBytes(json);
            var protectedBytes = ProtectedData.Protect(plainBytes, null, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(_tokenPath, protectedBytes);
        }
    }

    public void ClearTokenCache()
    {
        lock (_lock)
        {
            if (File.Exists(_tokenPath))
                File.Delete(_tokenPath);
        }
    }
}
