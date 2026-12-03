import { useMemo, useState } from 'react';
import { motion } from 'framer-motion';
import type { SkillScoreItem } from '../types/osu';

interface Props {
  skills: SkillScoreItem[];
  selectedKey: string | null;
  onSelectSkill: (skill: SkillScoreItem) => void;
}

export function SkillRadarChart({ skills, selectedKey, onSelectSkill }: Props) {
  const [hoveredIdx, setHoveredIdx] = useState<number | null>(null);
  const size = 290;
  const center = size / 2;
  const radius = 98;
  const levels = [25, 50, 75, 100];

  const ordered = useMemo(() => skills.slice(0, 8), [skills]);
  const count = Math.max(1, ordered.length);

  const getPoint = (index: number, value: number) => {
    const angle = (Math.PI * 2 * index) / count - Math.PI / 2;
    const r = (Math.max(0, Math.min(100, value)) / 100) * radius;
    return {
      x: center + r * Math.cos(angle),
      y: center + r * Math.sin(angle),
      angle
    };
  };

  const polygonPoints = ordered
    .map((s, idx) => {
      const pt = getPoint(idx, s.score);
      return `${pt.x.toFixed(1)},${pt.y.toFixed(1)}`;
    })
    .join(' ');

  return (
    <div className="relative flex items-center justify-center select-none">
      <svg viewBox={`0 0 ${size} ${size}`} className="w-full max-w-[270px] overflow-visible">
        <defs>
          <linearGradient id="osuRadarFill" x1="0%" y1="0%" x2="100%" y2="100%">
            <stop offset="0%" stopColor="#FF66AA" stopOpacity="0.42" />
            <stop offset="100%" stopColor="#7C5CFF" stopOpacity="0.34" />
          </linearGradient>
          <linearGradient id="osuRadarStroke" x1="0%" y1="0%" x2="100%" y2="100%">
            <stop offset="0%" stopColor="#FF7BB7" />
            <stop offset="100%" stopColor="#8E72FF" />
          </linearGradient>
          <filter id="radarGlow" x="-30%" y="-30%" width="160%" height="160%">
            <feGaussianBlur stdDeviation="4" result="blur" />
            <feMerge>
              <feMergeNode in="blur" />
              <feMergeNode in="SourceGraphic" />
            </feMerge>
          </filter>
        </defs>

        {levels.map((lvl) => {
          const pts = ordered
            .map((_, idx) => {
              const p = getPoint(idx, lvl);
              return `${p.x.toFixed(1)},${p.y.toFixed(1)}`;
            })
            .join(' ');
          return (
            <polygon
              key={lvl}
              points={pts}
              fill="none"
              stroke={lvl === 100 ? 'rgba(255,255,255,0.14)' : 'rgba(255,255,255,0.06)'}
              strokeWidth={lvl === 100 ? 1.1 : 0.9}
              strokeDasharray={lvl === 50 ? '3 3' : undefined}
            />
          );
        })}

        {ordered.map((s, idx) => {
          const outer = getPoint(idx, 100);
          const active = hoveredIdx === idx || selectedKey === s.key;
          return (
            <line
              key={s.key}
              x1={center}
              y1={center}
              x2={outer.x}
              y2={outer.y}
              stroke={active ? 'rgba(255,102,170,0.55)' : 'rgba(255,255,255,0.08)'}
              strokeWidth={active ? 1.4 : 0.9}
            />
          );
        })}

        {ordered.length > 2 && (
          <motion.polygon
            initial={{ opacity: 0, scale: 0.45 }}
            animate={{ opacity: 1, scale: 1 }}
            transition={{ type: 'spring', stiffness: 230, damping: 24 }}
            style={{ transformOrigin: `${center}px ${center}px` }}
            points={polygonPoints}
            fill="url(#osuRadarFill)"
            stroke="url(#osuRadarStroke)"
            strokeWidth="2.2"
            strokeLinejoin="round"
            filter="url(#radarGlow)"
          />
        )}

        {ordered.map((s, idx) => {
          const pt = getPoint(idx, s.score);
          const labelPt = getPoint(idx, 122);
          const active = hoveredIdx === idx || selectedKey === s.key;
          const anchor =
            Math.cos(labelPt.angle) > 0.25
              ? 'start'
              : Math.cos(labelPt.angle) < -0.25
                ? 'end'
                : 'middle';

          return (
            <g
              key={s.key}
              className="cursor-pointer"
              onMouseEnter={() => setHoveredIdx(idx)}
              onMouseLeave={() => setHoveredIdx(null)}
              onClick={() => onSelectSkill(s)}
            >
              <circle cx={pt.x} cy={pt.y} r={12} fill="transparent" />
              <motion.circle
                cx={pt.x}
                cy={pt.y}
                r={active ? 5.5 : 3.8}
                fill={active ? '#FF66AA' : '#FFFFFF'}
                stroke="#0B0D14"
                strokeWidth="1.8"
                animate={{ scale: active ? 1.2 : 1 }}
                transition={{ type: 'spring', stiffness: 450, damping: 25 }}
              />
              <text
                x={labelPt.x}
                y={labelPt.y - 3}
                textAnchor={anchor}
                className="fill-slate-200 text-[9.5px] font-semibold"
              >
                {s.shortLabel}
              </text>
              <text
                x={labelPt.x}
                y={labelPt.y + 8}
                textAnchor={anchor}
                className={`text-[9px] font-mono tabular-nums ${active ? 'fill-[#FF88C2] font-bold' : 'fill-slate-400'}`}
              >
                {s.score.toFixed(1)}
              </text>
            </g>
          );
        })}
      </svg>
    </div>
  );
}
