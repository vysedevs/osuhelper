import { useState } from 'react';
import { motion, AnimatePresence } from 'framer-motion';
import { Download, ExternalLink, Flame, Dumbbell, Sunrise, Sparkles } from 'lucide-react';
import type { BeatmapRecommendation, RecommendationBundle } from '../types/osu';
import type { I18nDict } from '../lib/i18n';
import { Badge, Button, Card, springTransition } from '../components/ui/primitives';
import { formatDuration } from '../lib/utils';

interface Props {
  bundle: RecommendationBundle | null;
  dict: I18nDict;
  onLaunchUrl: (url: string) => void;
}

type ModeKey = 'comfortFarm' | 'weaknessTraining' | 'warmUpPlan';

export function BeatmapRecommenderView({ bundle, dict, onLaunchUrl }: Props) {
  const [mode, setMode] = useState<ModeKey>('comfortFarm');

  const tabs: { key: ModeKey; label: string; desc: string; icon: typeof Flame }[] = [
    {
      key: 'comfortFarm',
      label: dict.tabComfort,
      desc: dict.tabComfortDesc,
      icon: Flame
    },
    {
      key: 'weaknessTraining',
      label: dict.tabWeakness,
      desc: bundle?.weakestSkillNames?.length
        ? bundle.weakestSkillNames.join(' + ')
        : dict.tabWeaknessDescDefault,
      icon: Dumbbell
    },
    {
      key: 'warmUpPlan',
      label: dict.tabWarmup,
      desc: dict.tabWarmupDesc,
      icon: Sunrise
    }
  ];

  const items: BeatmapRecommendation[] = bundle ? bundle[mode] : [];

  return (
    <div className="space-y-3">
      <div className="grid grid-cols-3 gap-2.5">
        {tabs.map((tab) => {
          const Icon = tab.icon;
          const active = mode === tab.key;
          return (
            <button
              key={tab.key}
              type="button"
              onClick={() => setMode(tab.key)}
              className={`text-left rounded-xl border p-2.5 transition-colors ${
                active
                  ? 'border-[#FF66AA]/55 bg-[#FF66AA]/12 shadow-glow'
                  : 'border-white/[0.08] bg-white/[0.03] hover:border-white/20'
              }`}
            >
              <div className="flex items-center gap-2">
                <div
                  className={`flex h-7 w-7 shrink-0 items-center justify-center rounded-lg ${
                    active ? 'osu-gradient-bg text-white' : 'bg-white/[0.07] text-slate-300'
                  }`}
                >
                  <Icon className="w-3.5 h-3.5" />
                </div>
                <div className="min-w-0">
                  <div className="text-xs font-semibold text-white truncate">{tab.label}</div>
                  <div className="text-[10.5px] text-muted-foreground truncate">{tab.desc}</div>
                </div>
              </div>
            </button>
          );
        })}
      </div>

      <AnimatePresence mode="wait">
        <motion.div
          key={mode}
          initial={{ opacity: 0, y: 6 }}
          animate={{ opacity: 1, y: 0 }}
          exit={{ opacity: 0, y: -4 }}
          transition={springTransition}
          className="grid grid-cols-1 md:grid-cols-2 gap-3"
        >
          {items.length === 0 && (
            <Card className="md:col-span-2 text-center py-8 text-xs text-muted-foreground">
              {dict.noMapsFound}
            </Card>
          )}

          {items.map((rec, idx) => (
            <motion.div
              key={`${mode}-${rec.beatmap.beatmapId}-${idx}`}
              initial={{ opacity: 0, y: 6 }}
              animate={{ opacity: 1, y: 0 }}
              transition={{ ...springTransition, delay: idx * 0.03 }}
            >
              <Card interactive className="h-full flex flex-col justify-between gap-2.5 p-3">
                <div>
                  <div className="flex gap-2.5">
                    <div className="relative h-16 w-24 shrink-0 overflow-hidden rounded-lg border border-white/10 bg-black/40">
                      {rec.beatmap.cardUrl || rec.beatmap.coverUrl ? (
                        <img
                          src={rec.beatmap.cardUrl || rec.beatmap.coverUrl}
                          alt={rec.beatmap.title}
                          className="h-full w-full object-cover"
                        />
                      ) : null}
                      <div className="absolute inset-0 bg-gradient-to-t from-black/75 via-transparent to-transparent" />
                      <span className="absolute bottom-1 left-1 rounded bg-black/80 px-1 py-0.5 font-mono text-[10px] font-bold text-[#FF88C2]">
                        {rec.effectiveSr.toFixed(2)}★
                      </span>
                    </div>

                    <div className="min-w-0 flex-1">
                      <div className="flex items-start justify-between gap-1.5">
                        <div className="min-w-0">
                          <h4 className="text-xs font-bold text-white truncate">
                            {rec.beatmap.artist} — {rec.beatmap.title}
                          </h4>
                          <p className="text-[10.5px] text-muted-foreground truncate">
                            [{rec.beatmap.version}] • {rec.beatmap.creator}
                          </p>
                        </div>
                        <Badge tone={mode === 'weaknessTraining' ? 'amber' : 'mint'} className="shrink-0">
                          {rec.warmUpStage ? `${dict.stageLabel} ${rec.warmUpStage}/3` : `${rec.matchScore}%`}
                        </Badge>
                      </div>

                      <div className="mt-1.5 flex flex-wrap items-center gap-1">
                        <Badge tone="pink">+{rec.recommendedMods.join('')}</Badge>
                        <Badge tone="neutral">{rec.effectiveBpm.toFixed(0)} BPM</Badge>
                        <Badge tone="neutral">AR {rec.effectiveAr.toFixed(1)}</Badge>
                        <Badge tone="neutral">OD {rec.effectiveOd.toFixed(1)}</Badge>
                        <Badge tone="neutral">{formatDuration(rec.beatmap.hitLengthSeconds)}</Badge>
                      </div>
                    </div>
                  </div>

                  <div className="mt-2 flex items-start gap-1.5 rounded-lg bg-black/25 border border-white/[0.06] px-2.5 py-1.5 text-[11px] text-slate-200 leading-snug">
                    <Sparkles className="w-3 h-3 text-[#FF66AA] shrink-0 mt-0.5" />
                    <span>{rec.reason}</span>
                  </div>
                </div>

                <div className="flex items-center gap-2">
                  <Button
                    variant="primary"
                    size="sm"
                    className="flex-1"
                    onClick={() => onLaunchUrl(rec.osuDirectUrl)}
                  >
                    <ExternalLink className="w-3 h-3" />
                    {dict.openInOsu}
                  </Button>
                  <Button
                    variant="secondary"
                    size="sm"
                    onClick={() => onLaunchUrl(rec.downloadOszUrl)}
                  >
                    <Download className="w-3 h-3" />
                    .osz
                  </Button>
                </div>
              </Card>
            </motion.div>
          ))}
        </motion.div>
      </AnimatePresence>
    </div>
  );
}
