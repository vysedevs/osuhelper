import { useState } from 'react';
import { motion } from 'framer-motion';
import { AlertCircle, ArrowRight, FolderCheck, Search, Sparkles } from 'lucide-react';
import type { I18nDict } from '../lib/i18n';
import { Button, Card, Input, springTransition } from '../components/ui/primitives';

interface Props {
  isLoading: boolean;
  errorMessage: string | null;
  osuPath: string;
  dict: I18nDict;
  onSubmitUsername: (username: string) => void;
  onOpenSettings: () => void;
}

export function OnboardingView({
  isLoading,
  errorMessage,
  osuPath,
  dict,
  onSubmitUsername,
  onOpenSettings
}: Props) {
  const [username, setUsername] = useState('');

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    if (username.trim()) onSubmitUsername(username.trim());
  };

  return (
    <div className="flex min-h-[calc(100vh-88px)] items-center justify-center p-4">
      <motion.div
        initial={{ opacity: 0, y: 12, scale: 0.98 }}
        animate={{ opacity: 1, y: 0, scale: 1 }}
        transition={springTransition}
        className="w-full max-w-md"
      >
        <Card className="relative overflow-hidden p-6">
          <div
            className="pointer-events-none absolute inset-0 opacity-25"
            style={{
              background:
                'radial-gradient(circle at 85% 10%, rgba(255, 102, 170, 0.4), transparent 55%), radial-gradient(circle at 10% 90%, rgba(124, 92, 255, 0.35), transparent 50%)'
            }}
          />

          <div className="relative space-y-5">
            <div className="flex items-center gap-3">
              <div className="flex h-11 w-11 items-center justify-center rounded-xl osu-gradient-bg shadow-glow">
                <span className="text-base font-black text-white">o!</span>
              </div>
              <div>
                <h1 className="text-lg font-bold tracking-tight text-white">osu!helper</h1>
                <p className="text-xs text-muted-foreground">{dict.onboardingSubtitle}</p>
              </div>
            </div>

            <div className="space-y-1.5">
              <div className="flex items-center gap-1.5 text-xs font-medium text-slate-200">
                <Sparkles className="w-3.5 h-3.5 text-[#FF66AA]" />
                {dict.onboardingTitle}
              </div>
              <p className="text-xs text-muted-foreground leading-relaxed">{dict.onboardingDesc}</p>
            </div>

            <form onSubmit={handleSubmit} className="space-y-3">
              <div className="relative">
                <Search className="w-3.5 h-3.5 text-muted-foreground absolute left-3 top-1/2 -translate-y-1/2 pointer-events-none" />
                <Input
                  value={username}
                  onChange={(e) => setUsername(e.target.value)}
                  placeholder={dict.onboardingPlaceholder}
                  className="h-10 pl-9 text-sm"
                  autoFocus
                />
              </div>

              <Button type="submit" size="lg" className="w-full" disabled={isLoading || !username.trim()}>
                {isLoading ? dict.onboardingLoading : dict.onboardingSubmit}
                {!isLoading && <ArrowRight className="w-4 h-4" />}
              </Button>
            </form>

            {errorMessage && (
              <motion.div
                initial={{ opacity: 0, y: -4 }}
                animate={{ opacity: 1, y: 0 }}
                className="flex items-start gap-2 rounded-xl border border-rose-400/35 bg-rose-500/12 p-3 text-xs text-rose-200"
              >
                <AlertCircle className="w-4 h-4 text-rose-400 shrink-0 mt-0.5" />
                <span>{errorMessage}</span>
              </motion.div>
            )}

            <div className="flex items-center justify-between border-t border-white/[0.08] pt-3 text-[11px]">
              <div className="flex items-center gap-1.5 text-muted-foreground truncate max-w-[260px]">
                <FolderCheck className="w-3.5 h-3.5 text-emerald-400 shrink-0" />
                <span className="truncate">
                  {osuPath ? `${dict.onboardingDetected} ${osuPath}` : dict.onboardingNotDetected}
                </span>
              </div>
              <button
                type="button"
                onClick={onOpenSettings}
                className="text-[#FF88C2] hover:underline font-medium shrink-0"
              >
                {dict.onboardingConfigure}
              </button>
            </div>
          </div>
        </Card>
      </motion.div>
    </div>
  );
}
