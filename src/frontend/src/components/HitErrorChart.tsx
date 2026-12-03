import { useMemo } from 'react';
import type { HitTimingPoint } from '../types/osu';
import type { I18nDict } from '../lib/i18n';

interface Props {
  points: HitTimingPoint[];
  earlyRatio: number;
  lateRatio: number;
  meanErrorMs: number;
  dict: I18nDict;
}

export function HitErrorChart({ points, earlyRatio, lateRatio, meanErrorMs, dict }: Props) {
  const width = 620;
  const height = 190;
  const padX = 28;
  const padY = 18;
  const maxAbsErr = 65;

  const { plotted, histogram } = useMemo(() => {
    const sample = points.length > 260
      ? points.filter((_, i) => i % Math.ceil(points.length / 260) === 0)
      : points;

    const minT = sample.length > 0 ? sample[0].timeMs : 0;
    const maxT = sample.length > 1 ? sample[sample.length - 1].timeMs : minT + 1000;
    const spanT = Math.max(1000, maxT - minT);

    const pts = sample.map((p) => {
      const x = padX + ((p.timeMs - minT) / spanT) * (width - padX * 2);
      const clampedErr = Math.max(-maxAbsErr, Math.min(maxAbsErr, p.errorMs));
      const y = height / 2 + (clampedErr / maxAbsErr) * (height / 2 - padY);
      return { ...p, x, y };
    });

    // 11 bins from -55ms to +55ms
    const bins = Array.from({ length: 11 }, (_, i) => ({
      centerMs: (i - 5) * 10,
      count: 0
    }));

    for (const p of points) {
      const idx = Math.max(0, Math.min(10, Math.round(p.errorMs / 10) + 5));
      bins[idx].count++;
    }
    const maxBin = Math.max(1, ...bins.map((b) => b.count));

    return {
      plotted: pts,
      histogram: bins.map((b) => ({ ...b, pct: (b.count / maxBin) * 100 }))
    };
  }, [points]);

  if (points.length === 0) {
    return (
      <div className="flex h-36 items-center justify-center rounded-xl border border-dashed border-white/10 text-xs text-muted-foreground">
        {dict.hitChartEmpty}
      </div>
    );
  }

  return (
    <div className="grid grid-cols-1 lg:grid-cols-3 gap-4">
      {/* Scatter Timeline */}
      <div className="lg:col-span-2 rounded-xl border border-white/[0.07] bg-black/25 p-3">
        <div className="flex items-center justify-between text-[11px] text-muted-foreground mb-2">
          <span>{dict.hitChartTitle}</span>
          <span className="font-mono tabular-nums text-slate-300">
            {dict.hitChartMean} {meanErrorMs > 0 ? `+${meanErrorMs.toFixed(1)}` : meanErrorMs.toFixed(1)} {dict.msUnit}
          </span>
        </div>

        <svg viewBox={`0 0 ${width} ${height}`} className="w-full h-32">
          {/* 300 tolerance band */}
          <rect
            x={padX}
            y={height / 2 - 22}
            width={width - padX * 2}
            height={44}
            rx={6}
            fill="rgba(52, 211, 153, 0.08)"
          />
          <line
            x1={padX}
            y1={height / 2}
            x2={width - padX}
            y2={height / 2}
            stroke="rgba(255,255,255,0.22)"
            strokeDasharray="4 4"
            strokeWidth={1}
          />
          <text x={4} y={24} className="fill-sky-300/75 text-[10px] font-mono">-50</text>
          <text x={8} y={height / 2 + 3} className="fill-emerald-300/80 text-[10px] font-mono">0</text>
          <text x={4} y={height - 14} className="fill-pink-300/75 text-[10px] font-mono">+50</text>

          {plotted.map((p, idx) => {
            const color =
              p.judgment === '300'
                ? '#34D399'
                : p.judgment === '100'
                  ? '#38BDF8'
                  : p.judgment === '50'
                    ? '#FBBF24'
                    : '#FB7185';
            return (
              <circle
                key={`${p.timeMs}-${idx}`}
                cx={p.x}
                cy={p.y}
                r={2.8}
                fill={color}
                fillOpacity={0.85}
              />
            );
          })}
        </svg>
      </div>

      {/* Early vs Late Histogram */}
      <div className="rounded-xl border border-white/[0.07] bg-black/25 p-3 flex flex-col justify-between">
        <div className="flex items-center justify-between text-[11px] text-muted-foreground">
          <span>Early vs Late</span>
          <span className="font-mono tabular-nums text-slate-300">
            {earlyRatio.toFixed(0)}% / {lateRatio.toFixed(0)}%
          </span>
        </div>

        <div className="my-2 flex h-28 items-end gap-1.5 px-1">
          {histogram.map((bin) => {
            const barColor =
              bin.centerMs === 0
                ? 'bg-emerald-400'
                : bin.centerMs < 0
                  ? 'bg-sky-400/85'
                  : 'bg-[#FF66AA]/85';
            return (
              <div key={bin.centerMs} className="flex-1 flex flex-col items-center justify-end h-full">
                <div
                  className={`w-full rounded-t-md ${barColor} transition-all`}
                  style={{ height: `${Math.max(6, bin.pct)}%` }}
                  title={`${bin.centerMs > 0 ? `+${bin.centerMs}` : bin.centerMs} мс: ${bin.count} нот`}
                />
              </div>
            );
          })}
        </div>

        <div className="flex justify-between text-[10px] font-mono text-muted-foreground">
          <span>-50 {dict.msUnit} Early</span>
          <span>0</span>
          <span>+50 {dict.msUnit} Late</span>
        </div>
      </div>
    </div>
  );
}
