import { motion } from 'framer-motion';
import { Activity, Flame, Layers, RotateCcw, AlertTriangle, CheckCircle2, Wifi, WifiOff } from 'lucide-react';
import type { SessionStats } from '../types/osu';
import type { I18nDict } from '../lib/i18n';
import { AnimatedNumber, Badge, Button, Card, springTransition } from '../components/ui/primitives';

interface Props {
  session: SessionStats | null;
  hotkey: string;
  isOsuOnline: boolean;
  offlineScoresPath: string;
  dict: I18nDict;
  onToggleOverlay: () => void;
  onResetSession: () => void;
}

export function SessionTrackerView({
  session,
  hotkey,
  isOsuOnline,
  offlineScoresPath,
  dict,
  onToggleOverlay,
  onResetSession
}: Props) {
  const s = session ?? {
    sessionStartedAt: new Date().toISOString(),
    mapsPlayed: 0,
    netPpGain: 0,
    averageAccuracy: 0,
    fullCombos: 0,
    chokes: 0,
    consecutiveAccuracyDrops: 0,
    tiltWarningActive: false,
    tiltMessage: '',
    recentPlays: []
  };

  return (
    <div className="space-y-3">
      <Card className="p-3 flex flex-wrap items-center justify-between gap-2.5">
        <div>
          <div className="flex items-center gap-2">
            <h3 className="text-xs font-semibold uppercase tracking-wider text-slate-200 flex items-center gap-1.5">
              <Activity className="w-3.5 h-3.5 text-[#FF66AA]" />
              {dict.sessionTitle}
            </h3>
            <Badge tone={isOsuOnline ? 'mint' : 'amber'}>
              {isOsuOnline ? <Wifi className="w-2.5 h-2.5" /> : <WifiOff className="w-2.5 h-2.5" />}
              {isOsuOnline ? dict.badgeOnline : dict.badgeOffline}
            </Badge>
          </div>
          <p className="text-[11px] text-muted-foreground mt-0.5">
            {isOsuOnline
              ? dict.sessionDescOnline
              : `${dict.sessionDescOffline} ${offlineScoresPath || 'offline_scores.json'}`}
          </p>
        </div>

        <div className="flex items-center gap-2">
          <Button variant="primary" size="sm" onClick={onToggleOverlay}>
            <Layers className="w-3.5 h-3.5" />
            {dict.overlayBtn} ({hotkey})
          </Button>
          <Button variant="ghost" size="sm" onClick={onResetSession}>
            <RotateCcw className="w-3.5 h-3.5" />
            {dict.resetBtn}
          </Button>
        </div>
      </Card>

      {s.tiltWarningActive && (
        <motion.div
          initial={{ opacity: 0, scale: 0.98 }}
          animate={{ opacity: 1, scale: 1 }}
          transition={springTransition}
          className="rounded-xl border border-amber-400/35 bg-amber-500/12 p-3 flex items-start gap-2.5"
        >
          <AlertTriangle className="w-4 h-4 text-amber-400 shrink-0 mt-0.5" />
          <div>
            <div className="text-xs font-semibold text-amber-200">{dict.accDropTitle}</div>
            <p className="text-[11px] text-amber-100/90 mt-0.5">{s.tiltMessage}</p>
          </div>
        </motion.div>
      )}

      <div className="grid grid-cols-4 gap-2.5">
        <Card className="p-3">
          <div className="text-[11px] text-muted-foreground">{dict.kpiMaps}</div>
          <div className="mt-0.5 text-2xl font-extrabold text-white">
            <AnimatedNumber value={s.mapsPlayed} />
          </div>
        </Card>

        <Card className="p-3">
          <div className="text-[11px] text-muted-foreground">{dict.kpiPp}</div>
          <div className="mt-0.5 text-2xl font-extrabold osu-gradient-text">
            <AnimatedNumber value={s.netPpGain} decimals={1} prefix="+" suffix=" pp" />
          </div>
        </Card>

        <Card className="p-3">
          <div className="text-[11px] text-muted-foreground">{dict.kpiAcc}</div>
          <div className="mt-0.5 text-2xl font-extrabold text-emerald-300">
            <AnimatedNumber value={s.averageAccuracy} decimals={2} suffix="%" />
          </div>
        </Card>

        <Card className="p-3">
          <div className="text-[11px] text-muted-foreground">{dict.kpiFcChoke}</div>
          <div className="mt-0.5 text-2xl font-extrabold text-[#C1B2FF] tabular-nums">
            {s.fullCombos} <span className="text-muted-foreground text-base">/</span> {s.chokes}
          </div>
        </Card>
      </div>

      <Card className="p-3.5">
        <div className="flex items-center justify-between mb-2.5">
          <h4 className="text-xs font-semibold uppercase tracking-wider text-slate-300 flex items-center gap-1.5">
            <Flame className="w-3.5 h-3.5 text-[#FF66AA]" />
            {dict.sessionHistory} ({s.recentPlays.length})
          </h4>
          <span className="text-[11px] text-muted-foreground font-mono">
            {dict.dropsInRow} {s.consecutiveAccuracyDrops}/3
          </span>
        </div>

        {s.recentPlays.length === 0 ? (
          <div className="rounded-lg border border-dashed border-white/10 py-8 text-center text-xs text-muted-foreground">
            {dict.sessionEmpty}
          </div>
        ) : (
          <div className="space-y-1.5">
            {s.recentPlays.map((p, idx) => (
              <motion.div
                key={p.id}
                initial={{ opacity: 0, y: 4 }}
                animate={{ opacity: 1, y: 0 }}
                transition={{ ...springTransition, delay: idx * 0.025 }}
                className="flex items-center justify-between gap-2.5 rounded-lg border border-white/[0.07] bg-black/25 px-3 py-2"
              >
                <div className="flex items-center gap-2.5 min-w-0">
                  <div className="flex h-7 w-7 shrink-0 items-center justify-center rounded-md osu-gradient-bg text-xs font-black text-white">
                    {p.rank}
                  </div>
                  <div className="min-w-0">
                    <div className="text-xs font-semibold text-white truncate">{p.title}</div>
                    <div className="flex items-center gap-2 text-[10.5px] text-muted-foreground">
                      <span className="font-mono text-[#FF88C2]">+{p.mods.join('')}</span>
                      <span className="tabular-nums">{p.maxCombo}x</span>
                      {p.unstableRate ? <span className="font-mono">UR {p.unstableRate.toFixed(1)}</span> : null}
                      <span>• {p.source}</span>
                    </div>
                  </div>
                </div>

                <div className="flex items-center gap-2 shrink-0">
                  {p.isFullCombo && (
                    <Badge tone="mint">
                      <CheckCircle2 className="w-2.5 h-2.5" /> FC
                    </Badge>
                  )}
                  {p.isChoke && <Badge tone="amber">Choke</Badge>}
                  <div className="text-right">
                    <div className="text-xs font-bold font-mono text-emerald-300 tabular-nums">
                      {p.accuracy.toFixed(2)}%
                    </div>
                    {p.pp > 0 && (
                      <div className="text-[10.5px] font-mono text-slate-300 tabular-nums">{p.pp.toFixed(0)} pp</div>
                    )}
                  </div>
                </div>
              </motion.div>
            ))}
          </div>
        )}
      </Card>
    </div>
  );
}
