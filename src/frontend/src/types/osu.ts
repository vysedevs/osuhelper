export type SkillKey =
  | 'jumpAim'
  | 'flowAim'
  | 'speed'
  | 'stamina'
  | 'accuracyRhythm'
  | 'reading'
  | 'fingerControl'
  | 'consistency';

export interface OsuUserProfile {
  id: number;
  username: string;
  avatarUrl: string;
  coverUrl: string;
  countryCode: string;
  countryName: string;
  globalRank: number | null;
  countryRank: number | null;
  pp: number;
  accuracy: number;
  playCount: number;
  playTimeSeconds: number;
  level: number;
  maxCombo: number;
  isSupporter: boolean;
}

export interface OsuBeatmapInfo {
  beatmapId: number;
  beatmapSetId: number;
  title: string;
  titleUnicode: string;
  artist: string;
  artistUnicode: string;
  version: string;
  creator: string;
  coverUrl: string;
  cardUrl: string;
  checksum: string;
  status: string;
  bpm: number;
  starRating: number;
  ar: number;
  od: number;
  cs: number;
  hp: number;
  totalLengthSeconds: number;
  hitLengthSeconds: number;
  maxCombo: number;
  countCircles: number;
  countSliders: number;
  countSpinners: number;
  fullDisplayTitle: string;
}

export interface OsuScore {
  scoreId: number;
  beatmapId: number;
  pp: number;
  accuracy: number;
  maxCombo: number;
  rank: string;
  mods: string[];
  perfect: boolean;
  countMiss: number;
  createdAt: string;
  beatmap: OsuBeatmapInfo;
}

export interface SkillScoreItem {
  key: SkillKey;
  name: string;
  shortLabel: string;
  score: number;
  tierLabel: string;
  summary: string;
  deltaFromPrevious: number;
  topContributingMaps: string[];
}

export interface SkillProfile {
  username: string;
  userId: number;
  computedAt: string;
  overallRating: number;
  comfortStarRating: number;
  comfortBpm: number;
  skills: SkillScoreItem[];
  strongestTags: string[];
  weakestSkills: SkillKey[];
  recommendations: string[];
  analyzedPlayCount: number;
}

export interface BeatmapRecommendation {
  beatmap: OsuBeatmapInfo;
  mode: 'comfortFarm' | 'weaknessTraining' | 'warmUpPlan';
  targetSkill: SkillKey | null;
  targetSkillLabel: string;
  warmUpStage: number | null;
  recommendedMods: string[];
  effectiveSr: number;
  effectiveBpm: number;
  effectiveAr: number;
  effectiveOd: number;
  matchScore: number;
  reason: string;
  osuDirectUrl: string;
  downloadOszUrl: string;
  mirrorName: string;
}

export interface RecommendationBundle {
  comfortFarm: BeatmapRecommendation[];
  weaknessTraining: BeatmapRecommendation[];
  warmUpPlan: BeatmapRecommendation[];
  weakestSkillNames: string[];
  generatedAt: string;
}

export interface HitTimingPoint {
  timeMs: number;
  errorMs: number;
  judgment: string;
  patternType: string;
}

export interface ReplayMistake {
  timeMs: number;
  timeFormatted: string;
  patternType: string;
  description: string;
  comboBeforeDrop: number;
  reasonHint: string;
}

export interface ReplayAnalysis {
  filePath: string;
  fileName: string;
  beatmapTitle: string;
  beatmapId: number | null;
  playerName: string;
  mods: string[];
  totalScore: number;
  maxCombo: number;
  beatmapMaxCombo: number | null;
  accuracy: number;
  grade: string;
  count300: number;
  count100: number;
  count50: number;
  countGeki: number;
  countKatu: number;
  countMiss: number;
  unstableRate: number;
  convertedUnstableRate: number;
  meanErrorMs: number;
  earlyRatio: number;
  lateRatio: number;
  hitErrors: HitTimingPoint[];
  mistakes: ReplayMistake[];
  coachVerdict: string;
  practicalAdvice: string;
  beatmapMatchedToOsuFile: boolean;
  playedAt: string;
  frameCount: number;
}

export interface LocalReplayFileInfo {
  filePath: string;
  fileName: string;
  lastModifiedUtc: string;
  sizeBytes: number;
  quickBeatmapTitle: string | null;
  quickPlayerName: string | null;
  quickMods: string[];
}

export interface SessionPlayEntry {
  id: string;
  timestamp: string;
  title: string;
  beatmapId: number | null;
  mods: string[];
  accuracy: number;
  pp: number;
  rank: string;
  maxCombo: number;
  isFullCombo: boolean;
  isChoke: boolean;
  unstableRate: number | null;
  source: string;
}

export interface SessionStats {
  sessionStartedAt: string;
  mapsPlayed: number;
  netPpGain: number;
  averageAccuracy: number;
  fullCombos: number;
  chokes: number;
  consecutiveAccuracyDrops: number;
  tiltWarningActive: boolean;
  tiltMessage: string;
  recentPlays: SessionPlayEntry[];
}

export interface DisplayStatus {
  isExclusiveFullscreen: boolean;
  configFound: boolean;
  configPath: string;
  warningMessage: string;
}

export interface SettingsView {
  osuInstallPath: string;
  autoDetectedOsuPath: string;
  activeOsuPath: string;
  indexedBeatmapsCount: number;
  localScoresCount: number;
  lastUsername: string;
  overlayHotkey: string;
  mirrorProvider: string;
  language: 'en' | 'ru';
  closeAction: 'ask' | 'tray' | 'exit';
  showToasts: boolean;
  pollRecentScores: boolean;
}

export interface DashboardSnapshot {
  platform?: 'windows' | 'linux';
  supportsSystemTray?: boolean;
  supportsFramelessWindowControls?: boolean;
  defaultOsuPathPlaceholder?: string;
  profile: OsuUserProfile | null;
  bestScores: OsuScore[];
  skillProfile: SkillProfile | null;
  recommendations: RecommendationBundle | null;
  latestReplay: ReplayAnalysis | null;
  recentLocalReplays: LocalReplayFileInfo[];
  session: SessionStats | null;
  lastError: string | null;
  isOsuOnline: boolean;
  offlineScoresPath: string;
  displayStatus: DisplayStatus;
  settings: SettingsView;
  overlayExpanded: boolean;
}
