using System.IO;
using System.Text;
using System.Text.Json;
using OsuHelper.Core.Interfaces;
using OsuHelper.Core.Models;

namespace OsuHelper.Infrastructure.Storage;

public sealed class OfflineScoreStore : IOfflineScoreStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly object _lock = new();

    public string StorageFilePath { get; }

    public OfflineScoreStore(string? customDirectory = null)
    {
        var dir = customDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "osu!helper");
        Directory.CreateDirectory(dir);
        StorageFilePath = Path.Combine(dir, "offline_scores.json");
    }

    public void SaveRecord(OfflineScoreRecord record)
    {
        lock (_lock)
        {
            var all = LoadAllRecordsUnsafe();
            all.Add(record);
            if (all.Count > 500)
                all = all.Skip(all.Count - 500).ToList();

            var json = JsonSerializer.Serialize(all, JsonOptions);
            File.WriteAllText(StorageFilePath, json, Encoding.UTF8);
        }
    }

    public List<OfflineScoreRecord> LoadTodayRecords()
    {
        lock (_lock)
        {
            var today = DateTimeOffset.Now.Date;
            return LoadAllRecordsUnsafe()
                .Where(r => r.Timestamp.ToLocalTime().Date == today)
                .ToList();
        }
    }

    public List<OfflineScoreRecord> LoadAllRecords()
    {
        lock (_lock)
        {
            return LoadAllRecordsUnsafe();
        }
    }

    private List<OfflineScoreRecord> LoadAllRecordsUnsafe()
    {
        if (!File.Exists(StorageFilePath))
            return [];

        try
        {
            var json = File.ReadAllText(StorageFilePath, Encoding.UTF8);
            return JsonSerializer.Deserialize<List<OfflineScoreRecord>>(json, JsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
    }
}
