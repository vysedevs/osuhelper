import { useEffect, useState } from 'react';
import { Flame, Layers, ExternalLink, Minimize2 } from 'lucide-react';
import type { DashboardSnapshot } from '../types/osu';
import { bridge } from '../lib/bridge';

export function LinuxOverlayView() {
  const [snapshot, setSnapshot] = useState<DashboardSnapshot | null>(null);

  useEffect(() => {
    bridge
      .call<DashboardSnapshot>('bootstrap')
      .then(setSnapshot)
      .catch(() => undefined);

    return bridge.on<DashboardSnapshot>('stateUpdated', setSnapshot);
  }, []);

  const lang = snapshot?.settings?.language === 'ru' ? 'ru' : 'en';
  const session = snapshot?.session;
  const quickMaps = snapshot?.recommendations?.comfortFarm?.slice(0, 3) ?? [];
  const replay = snapshot?.latestReplay;

  return (
    <div className="flex h-screen w-screen flex-col justify-between overflow-y-auto bg-[#0D101B] p-3 text-[#F4F6FB]">
      <div className="space-y-2.5">
        <div className="flex items-center justify-between border-b border-white/10 pb-2">
          <div className="flex items-center gap-2">
            <div className="flex h-5 w-5 items-center justify-center rounded-md osu-gradient-bg">
              <span className="text-[10px] font-black text-white">o!</span>
            </div>
            <span className="text-xs font-bold tracking-tight">osu!helper</span>
            <span className="rounded bg-[#FF66AA]/20 px-1.5 py-0.5 text-[10px] font-mono text-[#FF88BD]">
              <Layers className="inline w-2.5 h-2.5 mr-1" />
              {lang === 'ru' ? 'Оверлей' : 'Overlay'}
            </span>
          </div>

          <button
            type="button"
            onClick={() => bridge.call('toggleOverlay').catch(() => undefined)}
            className="flex items-center gap-1 rounded-md border border-white/15 bg-white/5 px-2 py-0.5 text-[11px] text-slate-300 hover:bg-white/10 hover:text-white"
          >
            <Minimize2 className="w-3 h-3" />
            {lang === 'ru' ? 'Свернуть' : 'Hide'}
          </button>
        </div>

        {/* Session KPIs */}
        <div className="grid grid-cols-4 gap-1.5 rounded-lg border border-white/10 bg-black/30 p-2 text-center">
          <div>
            <div className="text-[10px] text-slate-400">{lang === 'ru' ? 'Карт' : 'Maps'}</div>
            <div className="text-xs font-bold font-mono">{session?.mapsPlayed ?? 0}</div>
          </div>
          <div>
            <div className="text-[10px] text-slate-400">PP</div>
            <div className="text-xs font-bold font-mono text-emerald-300">
              +{(session?.netPpGain ?? 0).toFixed(1)}
            </div>
          </div>
          <div>
            <div className="text-[10px] text-slate-400">Acc</div>
            <div className="text-xs font-bold font-mono">
              {(session?.mapsPlayed ?? 0) > 0 ? `${session!.averageAccuracy.toFixed(1)}%` : '—'}
            </div>
          </div>
          <div>
            <div className="text-[10px] text-slate-400">FC/Choke</div>
            <div className="text-xs font-bold font-mono">
              {session?.fullCombos ?? 0}/{session?.chokes ?? 0}
            </div>
          </div>
        </div>

        {session?.tiltWarningActive && (
          <div className="flex items-center gap-1.5 rounded-lg border border-amber-400/35 bg-amber-500/15 px-2.5 py-1.5 text-[11px] text-amber-200">
            <Flame className="w-3.5 h-3.5 shrink-0 text-amber-400" />
            <span className="truncate">{session.tiltMessage}</span>
          </div>
        )}

        {/* Quick Picks */}
        {quickMaps.length > 0 && (
          <div className="space-y-1">
            <div className="text-[10px] font-semibold uppercase tracking-wider text-slate-400">
              {lang === 'ru' ? 'Подбор под скилл' : 'Skill Picks'}
            </div>
            {quickMaps.map((m) => (
              <button
                key={m.beatmap.beatmapId}
                type="button"
                onClick={() => bridge.call('launchUrl', { url: m.osuDirectUrl }).catch(() => undefined)}
                className="flex w-full items-center justify-between rounded-md border border-white/10 bg-white/[0.04] px-2 py-1 text-left hover:border-[#FF66AA]/50 hover:bg-white/[0.08]"
              >
                <div className="min-w-0 pr-2">
                  <div className="truncate text-[11px] font-medium text-white">
                    {m.beatmap.artist} - {m.beatmap.title}
                  </div>
                  <div className="text-[10px] font-mono text-slate-400">
                    {m.effectiveSr.toFixed(2)}★ • {m.effectiveBpm.toFixed(0)} BPM • +{m.recommendedMods.join('') || 'NM'}
                  </div>
                </div>
                <ExternalLink className="w-3 h-3 shrink-0 text-[#FF66AA]" />
              </button>
            ))}
          </div>
        )}

        {/* Last Replay */}
        <div className="rounded-lg border border-white/10 bg-black/25 p-2">
          <div className="flex items-center justify-between text-[10px] text-slate-400">
            <span className="font-semibold uppercase tracking-wider">
              {lang === 'ru' ? 'Последний реплей' : 'Last Replay'}
            </span>
            <span className="font-mono text-[#FF88BD]">
              {replay
                ? replay.unstableRate > 0
                  ? `UR ${replay.unstableRate.toFixed(1)} • ${replay.accuracy.toFixed(2)}%`
                  : `${replay.accuracy.toFixed(2)}% • ${replay.countMiss} miss`
                : lang === 'ru'
                  ? 'Ожидание .osr'
                  : 'Waiting .osr'}
            </span>
          </div>
          {replay && (
            <>
              <div className="mt-1 truncate text-[11px] font-medium text-white">{replay.beatmapTitle}</div>
              <div className="mt-0.5 line-clamp-2 text-[10.5px] text-slate-300">{replay.practicalAdvice}</div>
            </>
          )}
        </div>
      </div>
    </div>
  );
}
