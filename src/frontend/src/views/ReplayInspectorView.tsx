import { motion } from 'framer-motion';
import { FileSearch, Sparkles, AlertCircle, FolderOpen, Activity } from 'lucide-react';
import type { LocalReplayFileInfo, ReplayAnalysis } from '../types/osu';
import type { AppLanguage, I18nDict } from '../lib/i18n';
import { AnimatedNumber, Badge, Button, Card, springTransition } from '../components/ui/primitives';
import { HitErrorChart } from '../components/HitErrorChart';

interface Props {
  replay: ReplayAnalysis | null;
  recentLocals: LocalReplayFileInfo[];
  lang: AppLanguage;
  dict: I18nDict;
  onBrowseReplay: () => void;
  onInspectLocal: (path: string) => void;
}

export function ReplayInspectorView({
  replay,
  recentLocals,
  lang,
  dict,
  onBrowseReplay,
  onInspectLocal
}: Props) {
  return (
    <div className="space-y-3">
      <Card className="p-3 flex flex-wrap items-center justify-between gap-2.5">
        <div>
          <h3 className="text-xs font-semibold uppercase tracking-wider text-slate-200 flex items-center gap-1.5">
            <FileSearch className="w-3.5 h-3.5 text-[#FF66AA]" />
            {dict.replayTitle}
          </h3>
          <p className="text-[11px] text-muted-foreground">{dict.replaySub}</p>
        </div>

        <Button variant="primary" size="sm" onClick={onBrowseReplay}>
          <FolderOpen className="w-3.5 h-3.5" />
          {dict.chooseOsr}
        </Button>
      </Card>

      {recentLocals.length > 0 && (
        <div className="flex items-center gap-1.5 overflow-x-auto pb-0.5">
          <span className="text-[11px] text-muted-foreground shrink-0">{dict.recentFromOsu}</span>
          {recentLocals.slice(0, 6).map((r) => (
            <button
              key={r.filePath}
              type="button"
              onClick={() => onInspectLocal(r.filePath)}
              className={`shrink-0 rounded-lg border px-2.5 py-1 text-[11px] transition-colors ${
                replay?.filePath === r.filePath
                  ? 'border-[#FF66AA]/60 bg-[#FF66AA]/15 text-white'
                  : 'border-white/10 bg-white/[0.04] text-slate-300 hover:border-white/25'
              }`}
            >
              {r.quickBeatmapTitle || r.fileName}{' '}
              <span className="font-mono text-[#FF88C2]">+{r.quickMods.join('')}</span>
            </button>
          ))}
        </div>
      )}

      {!replay && (
        <Card className="py-12 text-center space-y-3">
          <FileSearch className="w-8 h-8 text-muted-foreground mx-auto opacity-70" />
          <div className="text-sm font-semibold text-white">{dict.noReplayTitle}</div>
          <p className="text-xs text-muted-foreground max-w-md mx-auto">{dict.noReplayDesc}</p>
          <div>
            <Button variant="secondary" size="md" onClick={onBrowseReplay}>
              <FolderOpen className="w-3.5 h-3.5" />
              {dict.openOsrBtn}
            </Button>
          </div>
        </Card>
      )}

      {replay && (
        <motion.div
          key={`${replay.fileName}-${replay.playedAt}`}
          initial={{ opacity: 0, y: 6 }}
          animate={{ opacity: 1, y: 0 }}
          transition={springTransition}
          className="space-y-3"
        >
          <Card className="p-3.5">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div className="flex items-center gap-3 min-w-0">
                <div className="flex h-11 w-11 items-center justify-center rounded-xl osu-gradient-bg text-lg font-black text-white shadow-glow shrink-0">
                  {replay.grade}
                </div>
                <div className="min-w-0">
                  <div className="flex items-center gap-1.5 flex-wrap">
                    <h4 className="text-sm font-bold text-white truncate">{replay.beatmapTitle}</h4>
                    <Badge tone="pink">+{replay.mods.join('')}</Badge>
                    <Badge tone={replay.beatmapMatchedToOsuFile ? 'mint' : 'cyan'}>
                      {replay.beatmapMatchedToOsuFile ? dict.osuMatched : dict.telemetryOnly}
                    </Badge>
                  </div>
                  <div className="text-[11px] text-muted-foreground">
                    {replay.playerName} •{' '}
                    <span className="font-mono text-white">
                      {replay.maxCombo}
                      {replay.beatmapMaxCombo ? `/${replay.beatmapMaxCombo}x` : 'x'}
                    </span>{' '}
                    • {replay.frameCount.toLocaleString(lang === 'ru' ? 'ru-RU' : 'en-US')} {dict.framesWord}
                  </div>
                </div>
              </div>

              <div className="grid grid-cols-6 gap-1.5">
                <MetricPill label="Acc" value={`${replay.accuracy.toFixed(2)}%`} accent="text-emerald-300" />
                <MetricPill label="UR" value={replay.unstableRate > 0 ? replay.unstableRate.toFixed(1) : '—'} accent="text-[#FF88C2]" />
                <MetricPill label="300" value={replay.count300.toString()} accent="text-sky-300" />
                <MetricPill label="100" value={replay.count100.toString()} accent="text-emerald-300" />
                <MetricPill label="50" value={replay.count50.toString()} accent="text-amber-300" />
                <MetricPill label="Miss" value={replay.countMiss.toString()} accent="text-rose-400" />
              </div>
            </div>

            <div className="mt-3">
              <HitErrorChart
                points={replay.hitErrors}
                earlyRatio={replay.earlyRatio}
                lateRatio={replay.lateRatio}
                meanErrorMs={replay.meanErrorMs}
                dict={dict}
              />
            </div>
          </Card>

          <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
            <Card className="p-3.5">
              <h4 className="text-xs font-semibold uppercase tracking-wider text-slate-300 flex items-center gap-1.5 mb-2">
                <AlertCircle className="w-3.5 h-3.5 text-rose-400" />
                {dict.breaksTitle} ({replay.mistakes.length})
              </h4>

              {replay.mistakes.length === 0 ? (
                <div className="rounded-lg border border-emerald-400/20 bg-emerald-500/10 p-3 text-[11px] text-emerald-200">
                  {dict.zeroMisses}
                </div>
              ) : (
                <div className="space-y-1.5 max-h-44 overflow-y-auto pr-1">
                  {replay.mistakes.map((m, idx) => (
                    <div
                      key={`${m.timeMs}-${idx}`}
                      className="rounded-lg border border-white/[0.07] bg-black/25 px-2.5 py-2"
                    >
                      <div className="flex items-center justify-between gap-2">
                        <div className="flex items-center gap-1.5">
                          <span className="font-mono text-[11px] font-bold text-[#FF88C2]">{m.timeFormatted}</span>
                          <Badge tone={m.patternType === 'Stream' || m.patternType === 'Стрим' ? 'violet' : 'rose'}>
                            {m.patternType}
                          </Badge>
                        </div>
                        <span className="text-[10.5px] font-mono text-muted-foreground">
                          {dict.beforeBreak} {m.comboBeforeDrop}x
                        </span>
                      </div>
                      <p className="mt-1 text-[11px] text-slate-300">{m.reasonHint}</p>
                    </div>
                  ))}
                </div>
              )}
            </Card>

            <Card className="p-3.5 border-[#FF66AA]/25 flex flex-col justify-between">
              <div>
                <h4 className="text-xs font-semibold uppercase tracking-wider text-slate-300 flex items-center gap-1.5 mb-2">
                  <Sparkles className="w-3.5 h-3.5 text-[#FF66AA]" />
                  {dict.coachVerdictTitle}
                </h4>

                <div className="rounded-lg bg-black/30 border border-white/[0.07] p-2.5 text-[11px] text-slate-200 leading-snug mb-2">
                  {replay.coachVerdict}
                </div>

                <div className="rounded-lg bg-gradient-to-br from-[#FF66AA]/12 to-[#7C5CFF]/12 border border-[#FF66AA]/30 p-2.5">
                  <div className="text-[10px] font-semibold uppercase tracking-wider text-[#FF99C8] mb-0.5">
                    {dict.adviceLabel}
                  </div>
                  <p className="text-[11px] text-white leading-snug">{replay.practicalAdvice}</p>
                </div>
              </div>

              <div className="mt-2.5 flex items-center justify-between text-[11px] text-muted-foreground pt-2 border-t border-white/[0.06]">
                <span className="flex items-center gap-1">
                  <Activity className="w-3 h-3 text-sky-400" />
                  {dict.convertedUr}
                </span>
                <span className="font-mono font-bold text-slate-100">
                  <AnimatedNumber value={replay.convertedUnstableRate} decimals={1} />
                </span>
              </div>
            </Card>
          </div>
        </motion.div>
      )}
    </div>
  );
}

function MetricPill({ label, value, accent }: { label: string; value: string; accent: string }) {
  return (
    <div className="rounded-lg border border-white/[0.07] bg-black/25 px-2 py-1.5 text-center">
      <div className="text-[9.5px] text-muted-foreground">{label}</div>
      <div className={`text-xs font-bold font-mono tabular-nums ${accent}`}>{value}</div>
    </div>
  );
}
