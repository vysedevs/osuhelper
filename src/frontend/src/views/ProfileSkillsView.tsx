import { useEffect, useState } from 'react';
import { motion } from 'framer-motion';
import {
  Search,
  Sparkles,
  TrendingUp,
  Award,
  Flame,
  Target,
  CheckCircle2,
  AlertCircle,
  LogOut
} from 'lucide-react';
import type { OsuScore, OsuUserProfile, SkillProfile, SkillScoreItem } from '../types/osu';
import type { AppLanguage, I18nDict } from '../lib/i18n';
import { AnimatedNumber, Badge, Button, Card, Input, springTransition } from '../components/ui/primitives';
import { SkillRadarChart } from '../components/SkillRadarChart';
import { formatPlayTimeHours } from '../lib/utils';

interface Props {
  profile: OsuUserProfile;
  skillProfile: SkillProfile | null;
  bestScores: OsuScore[];
  isLoading: boolean;
  errorMessage: string | null;
  lang: AppLanguage;
  dict: I18nDict;
  onSearchPlayer: (username: string) => void;
  onLogoutUser: () => void;
}

export function ProfileSkillsView({
  profile,
  skillProfile,
  bestScores,
  isLoading,
  errorMessage,
  lang,
  dict,
  onSearchPlayer,
  onLogoutUser
}: Props) {
  const [query, setQuery] = useState(profile.username);
  const [selectedSkill, setSelectedSkill] = useState<SkillScoreItem | null>(null);

  useEffect(() => {
    setQuery(profile.username);
  }, [profile.username]);

  useEffect(() => {
    if (skillProfile?.skills.length) {
      setSelectedSkill((prev) =>
        prev
          ? skillProfile.skills.find((s) => s.key === prev.key) ?? skillProfile.skills[0]
          : skillProfile.skills[0]
      );
    }
  }, [skillProfile]);

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    if (query.trim()) onSearchPlayer(query.trim());
  };

  return (
    <div className="space-y-3">
      <Card className="p-3">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-3 min-w-0">
            <img
              src={profile.avatarUrl || 'https://osu.ppy.sh/images/layout/avatar-guest.png'}
              alt={profile.username}
              className="h-11 w-11 rounded-xl object-cover border border-white/15 shrink-0"
            />
            <div className="min-w-0">
              <div className="flex items-center gap-1.5 flex-wrap">
                <h2 className="text-base font-bold text-white truncate">{profile.username}</h2>
                <Badge tone="neutral">{profile.countryCode}</Badge>
                <span className="text-xs font-bold text-white tabular-nums ml-1">
                  #{profile.globalRank ? profile.globalRank.toLocaleString(lang === 'ru' ? 'ru-RU' : 'en-US') : '—'}
                </span>
                <span className="text-xs font-bold osu-gradient-text ml-1">
                  <AnimatedNumber value={profile.pp} decimals={0} suffix=" pp" />
                </span>
                <span className="text-xs font-semibold text-emerald-300 ml-1">
                  <AnimatedNumber value={profile.accuracy} decimals={2} suffix="%" />
                </span>
                <span className="text-[11px] text-muted-foreground ml-1">
                  • {formatPlayTimeHours(profile.playTimeSeconds, lang)}
                </span>
              </div>

              <div className="mt-1 flex flex-wrap items-center gap-1">
                {skillProfile?.strongestTags.slice(0, 3).map((tag) => (
                  <Badge key={tag} tone="pink">
                    <Sparkles className="w-2.5 h-2.5" />
                    {tag}
                  </Badge>
                ))}
              </div>
            </div>
          </div>

          <form onSubmit={handleSubmit} className="flex items-center gap-1.5 shrink-0">
            <div className="relative w-44">
              <Search className="w-3.5 h-3.5 text-muted-foreground absolute left-2.5 top-1/2 -translate-y-1/2 pointer-events-none" />
              <Input
                value={query}
                onChange={(e) => setQuery(e.target.value)}
                placeholder={dict.searchPlaceholder}
                className="pl-8"
              />
            </div>
            <Button type="submit" size="md" disabled={isLoading}>
              {isLoading ? '...' : dict.findBtn}
            </Button>
            <Button type="button" variant="ghost" size="sm" onClick={onLogoutUser} title={dict.logoutTitle}>
              <LogOut className="w-3.5 h-3.5" />
            </Button>
          </form>
        </div>

        {errorMessage && (
          <div className="mt-2 flex items-center gap-2 rounded-lg border border-rose-400/30 bg-rose-500/10 px-3 py-1.5 text-[11px] text-rose-200">
            <AlertCircle className="w-3.5 h-3.5 text-rose-400 shrink-0" />
            <span>{errorMessage}</span>
          </div>
        )}
      </Card>

      {skillProfile && (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-3">
          <Card className="lg:col-span-5 flex flex-col justify-between p-3.5">
            <div className="flex items-center justify-between mb-1">
              <div>
                <h3 className="text-xs font-semibold uppercase tracking-wider text-slate-300">
                  {dict.radarTitle}
                </h3>
                <p className="text-[10.5px] text-muted-foreground">{dict.radarHint}</p>
              </div>
              <div className="text-right">
                <span className="text-base font-extrabold osu-gradient-text">
                  <AnimatedNumber value={skillProfile.overallRating} decimals={1} suffix="/100" />
                </span>
              </div>
            </div>

            <SkillRadarChart
              skills={skillProfile.skills}
              selectedKey={selectedSkill?.key ?? null}
              onSelectSkill={setSelectedSkill}
            />

            {selectedSkill && (
              <motion.div
                key={selectedSkill.key}
                initial={{ opacity: 0, y: 4 }}
                animate={{ opacity: 1, y: 0 }}
                transition={springTransition}
                className="mt-1.5 rounded-lg border border-white/10 bg-black/30 p-2.5"
              >
                <div className="flex items-center justify-between gap-2">
                  <div className="flex items-center gap-1.5">
                    <span className="text-xs font-semibold text-white">{selectedSkill.name}</span>
                    <Badge tone="violet">{selectedSkill.tierLabel}</Badge>
                  </div>
                  <span className="font-mono text-xs font-bold text-[#FF82BC] tabular-nums">
                    {selectedSkill.score.toFixed(1)}
                  </span>
                </div>
                <p className="mt-1 text-[11px] text-slate-300 leading-snug">{selectedSkill.summary}</p>
              </motion.div>
            )}
          </Card>

          <div className="lg:col-span-7 flex flex-col gap-3">
            <Card className="p-3.5">
              <div className="flex items-center justify-between mb-2.5">
                <h3 className="text-xs font-semibold uppercase tracking-wider text-slate-300 flex items-center gap-1.5">
                  <Award className="w-3.5 h-3.5 text-[#FF66AA]" />
                  {dict.skillBarsTitle}
                </h3>
                <span className="text-[11px] text-muted-foreground tabular-nums">
                  {dict.comfortPrefix} {skillProfile.comfortStarRating.toFixed(2)}★ • {skillProfile.comfortBpm} BPM
                </span>
              </div>

              <div className="grid grid-cols-2 gap-2">
                {skillProfile.skills.map((skill, idx) => {
                  const isWeak = skillProfile.weakestSkills.includes(skill.key);
                  const isSelected = selectedSkill?.key === skill.key;
                  return (
                    <motion.button
                      key={skill.key}
                      type="button"
                      onClick={() => setSelectedSkill(skill)}
                      initial={{ opacity: 0, y: 6 }}
                      animate={{ opacity: 1, y: 0 }}
                      transition={{ ...springTransition, delay: idx * 0.025 }}
                      whileTap={{ scale: 0.98 }}
                      className={`text-left rounded-lg border p-2 transition-colors ${
                        isSelected
                          ? 'border-[#FF66AA]/55 bg-[#FF66AA]/10'
                          : 'border-white/[0.07] bg-black/25 hover:border-white/20'
                      }`}
                    >
                      <div className="flex items-center justify-between gap-1 mb-1">
                        <span className="text-[11px] font-semibold text-white truncate">{skill.shortLabel}</span>
                        <span className="font-mono text-[11px] font-bold text-slate-100 tabular-nums">
                          {skill.score.toFixed(1)}
                        </span>
                      </div>

                      <div className="h-1.5 w-full rounded-full bg-white/[0.08] overflow-hidden">
                        <motion.div
                          initial={{ scaleX: 0 }}
                          animate={{ scaleX: Math.max(0.03, skill.score / 100) }}
                          transition={{ type: 'spring', stiffness: 200, damping: 24, delay: idx * 0.03 }}
                          style={{ transformOrigin: 'left center' }}
                          className={`h-full w-full rounded-full ${
                            isWeak
                              ? 'bg-gradient-to-r from-amber-400 to-orange-500'
                              : 'bg-gradient-to-r from-[#FF66AA] to-[#7C5CFF]'
                          }`}
                        />
                      </div>
                    </motion.button>
                  );
                })}
              </div>
            </Card>

            <Card className="p-3.5 border-[#7C5CFF]/25 flex-1">
              <h3 className="text-xs font-semibold uppercase tracking-wider text-slate-300 flex items-center gap-1.5 mb-2">
                <Target className="w-3.5 h-3.5 text-[#7C5CFF]" />
                {dict.nextStepsTitle}
              </h3>
              <div className="space-y-1.5">
                {skillProfile.recommendations.map((rec, i) => (
                  <div
                    key={i}
                    className="flex items-start gap-2 rounded-lg bg-black/25 border border-white/[0.06] px-2.5 py-2 text-[11px] text-slate-200 leading-snug"
                  >
                    <TrendingUp className="w-3.5 h-3.5 text-[#FF66AA] shrink-0 mt-0.5" />
                    <span>{rec}</span>
                  </div>
                ))}
              </div>
            </Card>
          </div>
        </div>
      )}

      {bestScores.length > 0 && (
        <Card className="p-3.5">
          <div className="flex items-center justify-between mb-2">
            <h3 className="text-xs font-semibold uppercase tracking-wider text-slate-300 flex items-center gap-1.5">
              <Flame className="w-3.5 h-3.5 text-[#FF66AA]" />
              {dict.topPlaysTitle}
            </h3>
            <span className="text-[11px] text-muted-foreground">
              {dict.analyzedLabel} {skillProfile?.analyzedPlayCount ?? bestScores.length}
            </span>
          </div>

          <div className="grid grid-cols-1 md:grid-cols-2 gap-1.5">
            {bestScores.slice(0, 8).map((s) => (
              <div
                key={s.scoreId}
                className="flex items-center justify-between gap-2 rounded-lg border border-white/[0.06] bg-black/25 px-2.5 py-1.5"
              >
                <div className="min-w-0">
                  <div className="text-[11.5px] font-semibold text-white truncate">
                    {s.beatmap.artist} — {s.beatmap.title} [{s.beatmap.version}]
                  </div>
                  <div className="flex items-center gap-1.5 text-[10.5px] text-muted-foreground">
                    <span className="font-mono text-[#FF88C2]">
                      {s.mods.length ? `+${s.mods.join('')}` : 'NM'}
                    </span>
                    <span className="tabular-nums">{s.maxCombo}x</span>
                    {s.countMiss === 0 && (
                      <span className="inline-flex items-center gap-0.5 text-emerald-300">
                        <CheckCircle2 className="w-2.5 h-2.5" /> FC
                      </span>
                    )}
                  </div>
                </div>
                <div className="text-right shrink-0">
                  <div className="text-xs font-bold osu-gradient-text tabular-nums">{s.pp.toFixed(0)} pp</div>
                  <div className="text-[10.5px] font-mono text-slate-300 tabular-nums">{s.accuracy.toFixed(2)}%</div>
                </div>
              </div>
            ))}
          </div>
        </Card>
      )}
    </div>
  );
}
