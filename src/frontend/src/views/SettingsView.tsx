import { useEffect, useState } from 'react';
import {
  FolderSearch,
  CheckCircle2,
  AlertCircle,
  Keyboard,
  Globe,
  Monitor,
  Wifi,
  Languages
} from 'lucide-react';
import type { DisplayStatus, SettingsView as SettingsData } from '../types/osu';
import type { AppLanguage, I18nDict } from '../lib/i18n';
import { Badge, Button, Card, Input, Switch } from '../components/ui/primitives';

interface Props {
  settings: SettingsData;
  displayStatus: DisplayStatus;
  platform?: 'windows' | 'linux';
  supportsSystemTray?: boolean;
  defaultOsuPathPlaceholder?: string;
  dict: I18nDict;
  onSave: (patch: Record<string, unknown>) => Promise<void>;
  onTestConnection: () => Promise<{ success: boolean; message: string; expiresAt?: string | null }>;
  onBrowseOsuFolder: () => Promise<void>;
  onEnableBorderless: () => Promise<{ success: boolean; message: string }>;
}

const HOTKEY_PRESETS = ['F9', 'Shift+Tab', 'F8', 'F10', 'Ctrl+Shift+O'];

export function SettingsView({
  settings,
  displayStatus,
  platform = 'windows',
  supportsSystemTray = true,
  defaultOsuPathPlaceholder = 'C:\\Users\\...\\AppData\\Local\\osu!',
  dict,
  onSave,
  onTestConnection,
  onBrowseOsuFolder,
  onEnableBorderless
}: Props) {
  const [osuPath, setOsuPath] = useState(settings.osuInstallPath);
  const [hotkey, setHotkey] = useState(settings.overlayHotkey);
  const [mirror, setMirror] = useState(settings.mirrorProvider);
  const [language, setLanguage] = useState<AppLanguage>(settings.language || 'en');
  const [closeAction, setCloseAction] = useState<'ask' | 'tray' | 'exit'>(settings.closeAction || 'ask');
  const [showToasts, setShowToasts] = useState(settings.showToasts);
  const [pollRecent, setPollRecent] = useState(settings.pollRecentScores);

  const [saving, setSaving] = useState(false);
  const [testing, setTesting] = useState(false);
  const [testResult, setTestResult] = useState<{ success: boolean; message: string } | null>(null);
  const [borderlessMsg, setBorderlessMsg] = useState<{ success: boolean; message: string } | null>(null);

  useEffect(() => {
    setOsuPath(settings.osuInstallPath);
    setHotkey(settings.overlayHotkey);
    setMirror(settings.mirrorProvider);
    setLanguage(settings.language || 'en');
    setCloseAction(settings.closeAction || 'ask');
    setShowToasts(settings.showToasts);
    setPollRecent(settings.pollRecentScores);
  }, [settings]);

  const handleSave = async (overrideLang?: AppLanguage) => {
    setSaving(true);
    try {
      await onSave({
        osuInstallPath: osuPath,
        overlayHotkey: hotkey,
        mirrorProvider: mirror,
        language: overrideLang ?? language,
        closeAction,
        showToasts,
        pollRecentScores: pollRecent
      });
    } finally {
      setSaving(false);
    }
  };

  const handleSelectLanguage = async (nextLang: AppLanguage) => {
    setLanguage(nextLang);
    await handleSave(nextLang);
  };

  const handleTest = async () => {
    setTesting(true);
    try {
      const res = await onTestConnection();
      setTestResult(res);
    } finally {
      setTesting(false);
    }
  };

  const handleBorderlessFix = async () => {
    const res = await onEnableBorderless();
    setBorderlessMsg(res);
  };

  return (
    <div className="space-y-3 max-w-3xl">
      {/* Language Switcher */}
      <Card className="p-3.5 flex flex-wrap items-center justify-between gap-3">
        <div>
          <h3 className="text-xs font-semibold uppercase tracking-wider text-white flex items-center gap-1.5">
            <Languages className="w-3.5 h-3.5 text-[#FF66AA]" />
            {dict.langSectionTitle}
          </h3>
          <p className="text-[11px] text-muted-foreground mt-0.5">{dict.langSectionDesc}</p>
        </div>

        <div className="inline-flex rounded-lg border border-white/10 bg-black/30 p-0.5 gap-1">
          {(
            [
              { code: 'en', label: 'English' },
              { code: 'ru', label: 'Русский' }
            ] as const
          ).map((item) => (
            <button
              key={item.code}
              type="button"
              onClick={() => handleSelectLanguage(item.code)}
              className={`rounded-md px-3 py-1 text-xs font-semibold transition-colors ${
                language === item.code
                  ? 'osu-gradient-bg text-white shadow-glow'
                  : 'text-slate-300 hover:text-white'
              }`}
            >
              {item.label}
            </button>
          ))}
        </div>
      </Card>

      {/* Local osu! Folder & Watcher */}
      <Card className="p-3.5">
        <div className="flex items-center justify-between gap-3 mb-2.5">
          <div>
            <h3 className="text-xs font-semibold uppercase tracking-wider text-white flex items-center gap-1.5">
              <FolderSearch className="w-3.5 h-3.5 text-[#7C5CFF]" />
              {dict.folderTitle}
            </h3>
            <p className="text-[11px] text-muted-foreground">
              {platform === 'linux' ? dict.folderDescLinux : dict.folderDesc}
            </p>
          </div>
          <Badge tone={settings.activeOsuPath ? 'mint' : 'neutral'}>
            {settings.activeOsuPath ? dict.connected : dict.notSet}
          </Badge>
        </div>

        <div className="flex gap-2">
          <Input
            value={osuPath}
            onChange={(e) => setOsuPath(e.target.value)}
            placeholder={defaultOsuPathPlaceholder}
          />
          <Button variant="secondary" size="md" onClick={onBrowseOsuFolder}>
            {dict.browseBtn}
          </Button>
        </div>

        <div className="mt-2 flex flex-wrap items-center gap-4 text-[11px] text-muted-foreground">
          <span>
            {dict.autoDetected}{' '}
            <span className="font-mono text-slate-300">{settings.autoDetectedOsuPath || dict.notFound}</span>
          </span>
          <span>
            {dict.indexedMaps} <span className="font-mono text-white">{settings.indexedBeatmapsCount}</span>
          </span>
          <span>
            scores.db: <span className="font-mono text-white">{settings.localScoresCount}</span>
          </span>
        </div>
      </Card>

      {/* Borderless Fullscreen Check */}
      <Card className="p-3.5">
        <div className="flex items-center justify-between gap-3">
          <div>
            <h3 className="text-xs font-semibold uppercase tracking-wider text-white flex items-center gap-1.5">
              <Monitor className="w-3.5 h-3.5 text-[#FF66AA]" />
              {dict.displayTitle}
            </h3>
            <p className="text-[11px] text-muted-foreground mt-0.5">
              {displayStatus.isExclusiveFullscreen ? displayStatus.warningMessage : dict.displayOk}
            </p>
          </div>

          <div className="flex items-center gap-2 shrink-0">
            <Badge tone={displayStatus.isExclusiveFullscreen ? 'amber' : 'mint'}>
              {displayStatus.isExclusiveFullscreen ? dict.badgeFullscreen : dict.badgeBorderless}
            </Badge>
            {displayStatus.configFound && (
              <Button variant="secondary" size="sm" onClick={handleBorderlessFix}>
                {dict.fixBorderlessBtn}
              </Button>
            )}
          </div>
        </div>

        {borderlessMsg && (
          <div
            className={`mt-2 flex items-center gap-1.5 rounded-lg border px-2.5 py-1.5 text-[11px] ${
              borderlessMsg.success
                ? 'border-emerald-400/30 bg-emerald-500/10 text-emerald-200'
                : 'border-rose-400/30 bg-rose-500/10 text-rose-200'
            }`}
          >
            <span>{borderlessMsg.message}</span>
          </div>
        )}
      </Card>

      {/* Overlay, Hotkey, Mirror, Close Action & Behavior */}
      <Card className="p-3.5">
        <h3 className="text-xs font-semibold uppercase tracking-wider text-white flex items-center gap-1.5 mb-3">
          <Keyboard className="w-3.5 h-3.5 text-[#FF66AA]" />
          {dict.hotkeySectionTitle}
        </h3>

        <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
          <div>
            <label className="block text-[11px] font-medium text-slate-300 mb-1.5">{dict.hotkeyLabel}</label>
            <div className="flex flex-wrap gap-1 mb-1.5">
              {HOTKEY_PRESETS.map((preset) => (
                <button
                  key={preset}
                  type="button"
                  onClick={() => setHotkey(preset)}
                  className={`rounded-md border px-2 py-0.5 text-[11px] font-mono transition-colors ${
                    hotkey === preset
                      ? 'border-[#FF66AA] bg-[#FF66AA]/20 text-white'
                      : 'border-white/10 bg-white/[0.04] text-slate-300 hover:border-white/25'
                  }`}
                >
                  {preset}
                </button>
              ))}
            </div>
            <Input value={hotkey} onChange={(e) => setHotkey(e.target.value)} placeholder="F9 / Shift+Tab" />
          </div>

          <div>
            <label className="block text-[11px] font-medium text-slate-300 mb-1.5 flex items-center gap-1">
              <Globe className="w-3 h-3 text-sky-400" />
              {dict.mirrorLabel}
            </label>
            <div className="grid grid-cols-2 gap-2">
              {['Nerinyan', 'Mino'].map((m) => (
                <button
                  key={m}
                  type="button"
                  onClick={() => setMirror(m)}
                  className={`rounded-lg border p-2 text-left transition-colors ${
                    mirror === m
                      ? 'border-[#FF66AA]/60 bg-[#FF66AA]/12 text-white'
                      : 'border-white/10 bg-black/25 text-slate-300 hover:border-white/20'
                  }`}
                >
                  <div className="text-xs font-bold">{m}</div>
                  <div className="text-[10px] text-muted-foreground">
                    {m === 'Nerinyan' ? 'api.nerinyan.moe' : 'catboy.best'}
                  </div>
                </button>
              ))}
            </div>
          </div>
        </div>

        {/* Close Button Behavior (only when system tray is supported) */}
        {supportsSystemTray && (
          <div className="mt-3 border-t border-white/[0.07] pt-3">
            <label className="block text-[11px] font-medium text-slate-300 mb-1.5">{dict.closeActionLabel}</label>
            <div className="grid grid-cols-3 gap-2">
              {(
                [
                  { value: 'ask', label: dict.closeOptAsk },
                  { value: 'tray', label: dict.closeOptTray },
                  { value: 'exit', label: dict.closeOptExit }
                ] as const
              ).map((opt) => (
                <button
                  key={opt.value}
                  type="button"
                  onClick={() => setCloseAction(opt.value)}
                  className={`rounded-lg border px-2.5 py-1.5 text-[11px] font-medium transition-colors ${
                    closeAction === opt.value
                      ? 'border-[#FF66AA]/60 bg-[#FF66AA]/15 text-white'
                      : 'border-white/10 bg-black/25 text-slate-300 hover:border-white/20'
                  }`}
                >
                  {opt.label}
                </button>
              ))}
            </div>
          </div>
        )}

        <div className="mt-3 space-y-2 border-t border-white/[0.07] pt-3">
          <ToggleRow label={dict.toggleToasts} checked={showToasts} onChange={setShowToasts} />
          <ToggleRow label={dict.togglePoll} checked={pollRecent} onChange={setPollRecent} />
        </div>

        <div className="mt-3.5 flex flex-wrap items-center justify-between gap-2 pt-2 border-t border-white/[0.06]">
          <Button variant="secondary" size="sm" onClick={handleTest} disabled={testing}>
            <Wifi className="w-3.5 h-3.5" />
            {testing ? dict.testingApiBtn : dict.testApiBtn}
          </Button>
          <Button variant="primary" size="md" onClick={() => handleSave()} disabled={saving}>
            {saving ? dict.savingBtn : dict.saveBtn}
          </Button>
        </div>

        {testResult && (
          <div
            className={`mt-2.5 flex items-center gap-2 rounded-lg border px-3 py-2 text-[11px] ${
              testResult.success
                ? 'border-emerald-400/30 bg-emerald-500/10 text-emerald-200'
                : 'border-rose-400/30 bg-rose-500/10 text-rose-200'
            }`}
          >
            {testResult.success ? (
              <CheckCircle2 className="w-3.5 h-3.5 text-emerald-400 shrink-0" />
            ) : (
              <AlertCircle className="w-3.5 h-3.5 text-rose-400 shrink-0" />
            )}
            <span>{testResult.message}</span>
          </div>
        )}
      </Card>
    </div>
  );
}

function ToggleRow({
  label,
  checked,
  onChange
}: {
  label: string;
  checked: boolean;
  onChange: (next: boolean) => void;
}) {
  return (
    <div className="flex items-center justify-between gap-4">
      <span className="text-[11.5px] text-slate-200">{label}</span>
      <Switch checked={checked} onChange={onChange} label={label} />
    </div>
  );
}
