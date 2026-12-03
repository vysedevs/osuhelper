using OsuHelper.Core.Models;

namespace OsuHelper.Core.Interfaces;

public interface IOfflineScoreStore
{
    string StorageFilePath { get; }
    void SaveRecord(OfflineScoreRecord record);
    List<OfflineScoreRecord> LoadTodayRecords();
    List<OfflineScoreRecord> LoadAllRecords();
}
