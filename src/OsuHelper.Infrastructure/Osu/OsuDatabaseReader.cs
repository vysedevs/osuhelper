using System.IO;
using System.Security.Cryptography;
using System.Text;
using OsuHelper.Core.Models;

namespace OsuHelper.Infrastructure.Osu;

public sealed class OsuDatabaseReader
{
    public Dictionary<string, LocalBeatmapEntry> ReadBeatmapIndex(string osuRoot)
    {
        var mapByHash = new Dictionary<string, LocalBeatmapEntry>(StringComparer.OrdinalIgnoreCase);
        var dbPath = Path.Combine(osuRoot, "osu!.db");
        if (!File.Exists(dbPath))
            return mapByHash;

        try
        {
            using var fs = new FileStream(dbPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var br = new BinaryReader(fs, Encoding.UTF8);

            int version = br.ReadInt32();
            _ = br.ReadInt32(); // folder count
            _ = br.ReadBoolean(); // account unlocked
            _ = br.ReadInt64(); // date unlocked
            _ = ReadOsuString(br); // player name
            int beatmapCount = br.ReadInt32();

            for (int i = 0; i < beatmapCount && fs.Position < fs.Length; i++)
            {
                if (version < 20191106)
                    _ = br.ReadInt32(); // entry byte size

                string artist = ReadOsuString(br);
                _ = ReadOsuString(br); // artist unicode
                string title = ReadOsuString(br);
                _ = ReadOsuString(br); // title unicode
                string creator = ReadOsuString(br);
                string versionName = ReadOsuString(br);
                _ = ReadOsuString(br); // audio filename
                string md5 = ReadOsuString(br);
                string osuFileName = ReadOsuString(br);
                _ = br.ReadByte(); // ranked status
                _ = br.ReadUInt16(); // hitcircles
                _ = br.ReadUInt16(); // sliders
                _ = br.ReadUInt16(); // spinners
                _ = br.ReadInt64(); // last modification

                float ar = version < 20140609 ? br.ReadByte() : br.ReadSingle();
                float cs = version < 20140609 ? br.ReadByte() : br.ReadSingle();
                float hp = version < 20140609 ? br.ReadByte() : br.ReadSingle();
                float od = version < 20140609 ? br.ReadByte() : br.ReadSingle();
                _ = br.ReadDouble(); // slider velocity

                double noModSr = 0;
                if (version >= 20140609)
                {
                    noModSr = ReadStarRatingPairs(br, version); // osu!std
                    _ = ReadStarRatingPairs(br, version); // taiko
                    _ = ReadStarRatingPairs(br, version); // ctb
                    _ = ReadStarRatingPairs(br, version); // mania
                }

                int drainTime = br.ReadInt32();
                int totalTime = br.ReadInt32();
                _ = br.ReadInt32(); // preview time

                int timingPointCount = br.ReadInt32();
                double baseBpm = 0;
                for (int tp = 0; tp < timingPointCount; tp++)
                {
                    double beatLen = br.ReadDouble();
                    _ = br.ReadDouble(); // offset
                    bool uninherited = br.ReadBoolean();
                    if (uninherited && beatLen > 0 && baseBpm <= 0)
                        baseBpm = Math.Round(60000.0 / beatLen, 1);
                }

                int beatmapId = br.ReadInt32();
                int beatmapSetId = br.ReadInt32();
                _ = br.ReadInt32(); // thread id
                _ = br.ReadByte(); // grade std
                _ = br.ReadByte(); // grade taiko
                _ = br.ReadByte(); // grade ctb
                _ = br.ReadByte(); // grade mania
                _ = br.ReadInt16(); // local offset
                _ = br.ReadSingle(); // stack leniency
                byte mode = br.ReadByte();
                _ = ReadOsuString(br); // song source
                _ = ReadOsuString(br); // song tags
                _ = br.ReadInt16(); // online offset
                _ = ReadOsuString(br); // font used
                _ = br.ReadBoolean(); // unplayed
                _ = br.ReadInt64(); // last played
                _ = br.ReadBoolean(); // is osz2
                string folderName = ReadOsuString(br);
                _ = br.ReadInt64(); // last checked
                _ = br.ReadBoolean(); // ignore sound
                _ = br.ReadBoolean(); // ignore skin
                _ = br.ReadBoolean(); // disable storyboard
                _ = br.ReadBoolean(); // disable video
                _ = br.ReadBoolean(); // visual override
                if (version < 20140609)
                    _ = br.ReadInt16();
                _ = br.ReadInt32(); // last mod time int
                _ = br.ReadByte(); // mania scroll speed

                if (mode == 0 && !string.IsNullOrWhiteSpace(md5))
                {
                    mapByHash[md5] = new LocalBeatmapEntry
                    {
                        Checksum = md5,
                        Artist = artist,
                        Title = title,
                        Creator = creator,
                        Version = versionName,
                        FolderName = folderName,
                        OsuFileName = osuFileName,
                        BeatmapId = beatmapId,
                        BeatmapSetId = beatmapSetId,
                        Ar = ar,
                        Cs = cs,
                        Hp = hp,
                        Od = od,
                        BaseBpm = baseBpm,
                        DrainTimeSeconds = drainTime,
                        TotalTimeSeconds = totalTime,
                        StarRatingNoMod = noModSr
                    };
                }
            }
        }
        catch
        {
            // Partial map index is still usable if format diverges; Songs folder fallback handles lookup too.
        }

        return mapByHash;
    }

    public int CountLocalScores(string osuRoot)
    {
        var scoresPath = Path.Combine(osuRoot, "scores.db");
        if (!File.Exists(scoresPath)) return 0;

        try
        {
            using var fs = new FileStream(scoresPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var br = new BinaryReader(fs, Encoding.UTF8);
            _ = br.ReadInt32(); // version
            int beatmapEntryCount = br.ReadInt32();
            return Math.Max(0, beatmapEntryCount);
        }
        catch
        {
            return 0;
        }
    }

    public string? FindOsuFileContentByHash(string osuRoot, string checksum, Dictionary<string, LocalBeatmapEntry> index)
    {
        if (string.IsNullOrWhiteSpace(checksum)) return null;

        if (index.TryGetValue(checksum, out var entry))
        {
            var path = Path.Combine(osuRoot, "Songs", entry.FolderName, entry.OsuFileName);
            if (File.Exists(path))
                return File.ReadAllText(path, Encoding.UTF8);
        }

        // Targeted fallback scan if osu!.db wasn't indexed or missed a newly added map
        var songsDir = Path.Combine(osuRoot, "Songs");
        if (!Directory.Exists(songsDir)) return null;

        try
        {
            foreach (var osuFile in Directory.EnumerateFiles(songsDir, "*.osu", SearchOption.AllDirectories))
            {
                using var stream = File.OpenRead(osuFile);
                var hash = Convert.ToHexString(MD5.HashData(stream)).ToLowerInvariant();
                if (string.Equals(hash, checksum, StringComparison.OrdinalIgnoreCase))
                {
                    return File.ReadAllText(osuFile, Encoding.UTF8);
                }
            }
        }
        catch
        {
            // Ignore locked files during scan.
        }

        return null;
    }

    private static double ReadStarRatingPairs(BinaryReader br, int version)
    {
        int count = br.ReadInt32();
        double noModSr = 0;
        for (int i = 0; i < count; i++)
        {
            _ = br.ReadByte(); // 0x08 int tag
            int modMask = br.ReadInt32();
            _ = br.ReadByte(); // 0x0d double or 0x0c float tag
            double sr = version >= 20250107 ? br.ReadSingle() : br.ReadDouble();
            if (modMask == 0) noModSr = sr;
        }
        return Math.Round(noModSr, 2);
    }

    private static string ReadOsuString(BinaryReader br)
    {
        byte indicator = br.ReadByte();
        if (indicator == 0x00) return string.Empty;
        if (indicator != 0x0b) return string.Empty;

        int length = 0;
        int shift = 0;
        while (true)
        {
            byte b = br.ReadByte();
            length |= (b & 0x7F) << shift;
            if ((b & 0x80) == 0) break;
            shift += 7;
        }

        if (length <= 0) return string.Empty;
        return Encoding.UTF8.GetString(br.ReadBytes(length));
    }
}
