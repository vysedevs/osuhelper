import React, { useEffect, useState } from 'react';
import { motion } from 'framer-motion';
import { cn } from '../../lib/utils';

export const springTransition = {
  type: 'spring' as const,
  stiffness: 420,
  damping: 32,
  mass: 0.78
};

export function Card({
  className,
  interactive = false,
  children,
  ...props
}: React.HTMLAttributes<HTMLDivElement> & { interactive?: boolean }) {
  return (
    <div
      className={cn(
        'rounded-xl p-3.5',
        interactive ? 'glass-card-interactive' : 'glass-card',
        className
      )}
      {...props}
    >
      {children}
    </div>
  );
}

interface ButtonProps extends React.ButtonHTMLAttributes<HTMLButtonElement> {
  variant?: 'primary' | 'secondary' | 'ghost' | 'outline';
  size?: 'sm' | 'md' | 'lg';
}

export function Button({
  variant = 'primary',
  size = 'md',
  className,
  children,
  disabled,
  ...props
}: ButtonProps) {
  const variantStyles = {
    primary:
      'osu-gradient-bg text-white font-semibold shadow-glow hover:brightness-110 border border-white/15',
    secondary:
      'bg-white/[0.07] hover:bg-white/[0.12] text-foreground border border-white/10 font-medium',
    outline:
      'bg-transparent hover:bg-white/[0.06] text-foreground border border-white/15 font-medium',
    ghost:
      'bg-transparent hover:bg-white/[0.07] text-muted-foreground hover:text-foreground border border-transparent'
  }[variant];

  const sizeStyles = {
    sm: 'h-7 px-2.5 text-[11.5px] rounded-lg gap-1.5',
    md: 'h-8 px-3.5 text-xs rounded-lg gap-1.5',
    lg: 'h-10 px-4 text-sm rounded-xl gap-2'
  }[size];

  return (
    <motion.button
      whileTap={disabled ? undefined : { scale: 0.97 }}
      whileHover={disabled ? undefined : { y: -0.5 }}
      transition={{ type: 'spring', stiffness: 520, damping: 30 }}
      disabled={disabled}
      className={cn(
        'inline-flex items-center justify-center whitespace-nowrap transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-osu-pink/60 disabled:opacity-45 disabled:pointer-events-none select-none',
        variantStyles,
        sizeStyles,
        className
      )}
      {...(props as Record<string, unknown>)}
    >
      {children}
    </motion.button>
  );
}

export function Badge({
  children,
  tone = 'neutral',
  className
}: {
  children: React.ReactNode;
  tone?: 'neutral' | 'pink' | 'violet' | 'mint' | 'amber' | 'rose' | 'cyan';
  className?: string;
}) {
  const toneClass = {
    neutral: 'bg-white/[0.07] text-slate-200 border-white/10',
    pink: 'bg-[#FF66AA]/15 text-[#FF99C8] border-[#FF66AA]/35',
    violet: 'bg-[#7C5CFF]/15 text-[#C1B2FF] border-[#7C5CFF]/35',
    mint: 'bg-emerald-500/15 text-emerald-300 border-emerald-400/30',
    amber: 'bg-amber-500/15 text-amber-300 border-amber-400/30',
    rose: 'bg-rose-500/15 text-rose-300 border-rose-400/30',
    cyan: 'bg-sky-500/15 text-sky-300 border-sky-400/30'
  }[tone];

  return (
    <span
      className={cn(
        'inline-flex items-center gap-1 rounded-full border px-2 py-0.5 text-[10.5px] font-semibold tracking-wide',
        toneClass,
        className
      )}
    >
      {children}
    </span>
  );
}

export function Input({
  className,
  ...props
}: React.InputHTMLAttributes<HTMLInputElement>) {
  return (
    <input
      className={cn(
        'h-8 w-full rounded-lg border border-white/10 bg-black/35 px-3 text-xs text-foreground placeholder:text-muted-foreground/70 focus:border-[#FF66AA]/60 focus:outline-none focus:ring-2 focus:ring-[#FF66AA]/25 transition-colors',
        className
      )}
      {...props}
    />
  );
}

export function Switch({
  checked,
  onChange,
  label
}: {
  checked: boolean;
  onChange: (next: boolean) => void;
  label?: string;
}) {
  return (
    <button
      type="button"
      role="switch"
      aria-checked={checked}
      aria-label={label}
      onClick={() => onChange(!checked)}
      className={cn(
        'relative inline-flex h-5 w-9 shrink-0 cursor-pointer items-center rounded-full border transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-osu-pink/60',
        checked ? 'osu-gradient-bg border-white/20' : 'bg-white/10 border-white/10'
      )}
    >
      <motion.span
        layout
        transition={{ type: 'spring', stiffness: 520, damping: 32 }}
        className={cn(
          'pointer-events-none block h-3.5 w-3.5 rounded-full bg-white shadow-sm',
          checked ? 'translate-x-4' : 'translate-x-0.5'
        )}
      />
    </button>
  );
}

export function AnimatedNumber({
  value,
  decimals = 0,
  prefix = '',
  suffix = '',
  className
}: {
  value: number;
  decimals?: number;
  prefix?: string;
  suffix?: string;
  className?: string;
}) {
  const [display, setDisplay] = useState(value);

  useEffect(() => {
    const start = display;
    const end = Number.isFinite(value) ? value : 0;
    if (Math.abs(start - end) < 0.001) {
      setDisplay(end);
      return;
    }

    const duration = 450;
    const t0 = performance.now();
    let raf = 0;

    const tick = (now: number) => {
      const progress = Math.min(1, (now - t0) / duration);
      const eased = 1 - Math.pow(1 - progress, 3);
      setDisplay(start + (end - start) * eased);
      if (progress < 1) {
        raf = requestAnimationFrame(tick);
      }
    };

    raf = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(raf);
  }, [value]);

  const formatted = display.toLocaleString('ru-RU', {
    minimumFractionDigits: decimals,
    maximumFractionDigits: decimals
  });

  return (
    <span className={cn('tabular-nums', className)}>
      {prefix}
      {formatted}
      {suffix}
    </span>
  );
}
