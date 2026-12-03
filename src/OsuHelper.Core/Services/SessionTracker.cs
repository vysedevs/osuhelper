using OsuHelper.Core.Localization;
using OsuHelper.Core.Models;

namespace OsuHelper.Core.Services;

public sealed class SessionTracker
{
    private readonly object _gate = new();
    private readonly List<SessionPlayEntry> _plays = [];
    private readonly DateTimeOffset _startedAt = DateTimeOffset.UtcNow;
    private double _baselineProfilePp;
    private double _netPpGain;

    public void SetBaselinePp(double currentProfilePp)
    {
        lock (_gate)
        {
            if (_baselineProfilePp <= 0 && currentProfilePp > 0)
                _baselineProfilePp = currentProfilePp;
            else if (currentProfilePp > _baselineProfilePp && _baselineProfilePp > 0)
                _netPpGain = Math.Round(currentProfilePp - _baselineProfilePp, 2);
        }
    }

    public SessionStats RecordPlay(SessionPlayEntry entry, double? estimatedPpGain = null, string lang = "en")
    {
        lock (_gate)
        {
            _plays.Add(entry);
            if (estimatedPpGain.HasValue && estimatedPpGain.Value > 0)
            {
                _netPpGain = Math.Round(_netPpGain + estimatedPpGain.Value, 2);
            }

            return BuildSnapshotUnsafe(lang);
        }
    }

    public SessionStats GetSnapshot(string lang = "en")
    {
        lock (_gate)
        {
            return BuildSnapshotUnsafe(lang);
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _plays.Clear();
            _netPpGain = 0;
        }
    }

    private SessionStats BuildSnapshotUnsafe(string lang)
    {
        int mapsPlayed = _plays.Count;
        double avgAcc = mapsPlayed > 0 ? Math.Round(_plays.Average(p => p.Accuracy), 2) : 0;
        int fcs = _plays.Count(p => p.IsFullCombo);
        int chokes = _plays.Count(p => p.IsChoke);

        int drops = 0;
        for (int i = _plays.Count - 1; i >= 1; i--)
        {
            if (_plays[i].Accuracy < _plays[i - 1].Accuracy - 0.15)
                drops++;
            else
                break;
        }

        bool tiltActive = drops >= 3;
        string tiltMsg = tiltActive
            ? L10n.T(lang,
                "Accuracy dropped for 3 maps in a row — fatigue or tilt may be building up. Take a 5-minute break.",
                "Точность снижается 3 карты подряд — возможно, накопилась усталость рук или тильт. Сделайте перерыв на 5 минут.")
            : string.Empty;

        return new SessionStats
        {
            SessionStartedAt = _startedAt,
            MapsPlayed = mapsPlayed,
            NetPpGain = Math.Round(_netPpGain, 2),
            AverageAccuracy = avgAcc,
            FullCombos = fcs,
            Chokes = chokes,
            ConsecutiveAccuracyDrops = drops,
            TiltWarningActive = tiltActive,
            TiltMessage = tiltMsg,
            RecentPlays = _plays.AsEnumerable().Reverse().Take(20).ToList()
        };
    }
}
