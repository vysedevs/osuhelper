import { useEffect, useState } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import { Minimize2, Power, X } from 'lucide-react';
import type { I18nDict } from '../lib/i18n';
import { Button, springTransition } from './ui/primitives';

interface Props {
  open: boolean;
  dict: I18nDict;
  onCancel: () => void;
  onResolve: (action: 'tray' | 'exit', remember: boolean) => void;
}

export function CloseConfirmModal({ open, dict, onCancel, onResolve }: Props) {
  const [remember, setRemember] = useState(false);

  useEffect(() => {
    if (!open) return;
    setRemember(false);
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onCancel();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [open, onCancel]);

  return (
    <AnimatePresence>
      {open && (
        <motion.div
          initial={{ opacity: 0 }}
          animate={{ opacity: 1 }}
          exit={{ opacity: 0 }}
          transition={{ duration: 0.16 }}
          onClick={onCancel}
          className="fixed inset-0 z-50 flex items-center justify-center bg-black/65 backdrop-blur-sm p-4"
        >
          <motion.div
            initial={{ opacity: 0, scale: 0.94, y: 8 }}
            animate={{ opacity: 1, scale: 1, y: 0 }}
            exit={{ opacity: 0, scale: 0.96, y: 4 }}
            transition={springTransition}
            onClick={(e) => e.stopPropagation()}
            className="w-full max-w-sm rounded-2xl glass-card border border-white/15 p-5 shadow-2xl"
          >
            <div className="flex items-start justify-between gap-3">
              <div>
                <h3 className="text-sm font-bold text-white">{dict.closeModalTitle}</h3>
                <p className="mt-1 text-xs text-muted-foreground leading-relaxed">
                  {dict.closeModalDesc}
                </p>
              </div>
              <button
                type="button"
                onClick={onCancel}
                className="flex h-6 w-6 items-center justify-center rounded-md text-slate-400 hover:bg-white/10 hover:text-white transition-colors"
                aria-label={dict.btnCancel}
              >
                <X className="w-3.5 h-3.5" />
              </button>
            </div>

            <label className="mt-4 flex items-center gap-2.5 cursor-pointer select-none rounded-lg border border-white/[0.07] bg-black/25 px-3 py-2">
              <input
                type="checkbox"
                checked={remember}
                onChange={(e) => setRemember(e.target.checked)}
                className="h-3.5 w-3.5 rounded border-white/20 bg-black/40 accent-[#FF66AA]"
              />
              <span className="text-xs text-slate-200">{dict.rememberChoice}</span>
            </label>

            <div className="mt-4 flex items-center justify-end gap-2">
              <Button variant="ghost" size="sm" onClick={onCancel}>
                {dict.btnCancel}
              </Button>
              <Button variant="secondary" size="md" onClick={() => onResolve('tray', remember)}>
                <Minimize2 className="w-3.5 h-3.5 text-[#7C5CFF]" />
                {dict.btnMinimizeTray}
              </Button>
              <Button variant="primary" size="md" onClick={() => onResolve('exit', remember)}>
                <Power className="w-3.5 h-3.5" />
                {dict.btnExitFull}
              </Button>
            </div>
          </motion.div>
        </motion.div>
      )}
    </AnimatePresence>
  );
}
