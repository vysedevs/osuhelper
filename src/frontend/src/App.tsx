import { useEffect, useState } from 'react';
import { motion, AnimatePresence } from 'framer-motion';
import {
  Radar,
  Compass,
  FileSearch,
  Activity,
  Settings,
  Layers,
  Minus,
  Square,
  X,
  AlertTriangle
} from 'lucide-react';
import type { DashboardSnapshot, ReplayAnalysis } from './types/osu';
import { bridge } from './lib/bridge';
import { getDict } from './lib/i18n';
import { Badge, Button, springTransition } from './components/ui/primitives';
import { CloseConfirmModal } from './components/CloseConfirmModal';
import { OnboardingView } from './views/OnboardingView';
import { ProfileSkillsView } from './views/ProfileSkillsView';
import { BeatmapRecommenderView } from './views/BeatmapRecommenderView';
import { ReplayInspectorView } from './views/ReplayInspectorView';
import { SessionTrackerView } from './views/SessionTrackerView';
import { SettingsView } from './views/SettingsView';

type NavTab = 'skills' | 'maps' | 'replay' | 'session' | 'settings';

export function App() {
  const [snapshot, setSnapshot] = useState<DashboardSnapshot | null>(null);
  const [activeTab, setActiveTab] = useState<NavTab>('skills');
  const [loadingPlayer, setLoadingPlayer] = useState(false);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [closeModalOpen, setCloseModalOpen] = useState(false);

  useEffect(() => {
    bridge
      .call<DashboardSnapshot>('bootstrap')
      .then((data) => {
        setSnapshot(data);
        setErrorMessage(data.lastError ?? null);
      })
      .catch((err) => {
        setErrorMessage(err instanceof Error ? err.message : 'Initialization error');
      });

    const unsubState = bridge.on<DashboardSnapshot>('stateUpdated', (next) => {
      setSnapshot(next);
      if (next.lastError) setErrorMessage(next.lastError);
    });

    const unsubOverlay = bridge.on<{ expanded: boolean }>('overlayToggled', ({ expanded }) => {
      setSnapshot((prev) => (prev ? { ...prev, overlayExpanded: expanded } : prev));
    });

    const unsubClose = bridge.on('closePromptRequested', () => {
      setCloseModalOpen(true);
    });

    return () => {
      unsubState();
      unsubOverlay();
      unsubClose();
    };
  }, []);

  const lang = snapshot?.settings?.language ?? 'en';
  const dict = getDict(lang);

  const handleSearchPlayer = async (username: string) => {
    setLoadingPlayer(true);
    setErrorMessage(null);
    try {
      const res = await bridge.call<{
        success: boolean;
        error: string | null;
        snapshot: DashboardSnapshot;
      }>('loadPlayer', { username });
      setSnapshot(res.snapshot);
      setErrorMessage(res.error ?? null);
      if (res.success && activeTab !== 'skills') setActiveTab('skills');
    } catch (err) {
      setErrorMessage(err instanceof Error ? err.message : 'Error loading player');
    } finally {
      setLoadingPlayer(false);
    }
  };

  const handleLogoutUser = async () => {
    const next = await bridge.call<DashboardSnapshot>('logoutUser');
    setSnapshot(next);
    setErrorMessage(null);
    setActiveTab('skills');
  };

  const handleSaveSettings = async (patch: Record<string, unknown>) => {
    const next = await bridge.call<DashboardSnapshot>('saveSettings', patch);
    setSnapshot(next);
  };

  const handleTestConnection = () =>
    bridge.call<{ success: boolean; message: string; expiresAt?: string | null }>('testConnection');

  const handleBrowseOsuFolder = async () => {
    await bridge.call('browseOsuFolder');
    const next = await bridge.call<DashboardSnapshot>('bootstrap');
    setSnapshot(next);
  };

  const handleEnableBorderless = async () => {
    const res = await bridge.call<{ success: boolean; message: string; snapshot: DashboardSnapshot }>(
      'enableBorderlessMode'
    );
    setSnapshot(res.snapshot);
    return { success: res.success, message: res.message };
  };

  const handleBrowseReplay = async () => {
    const res = await bridge.call<ReplayAnalysis | null>('browseAndInspectReplay');
    if (res) {
      setSnapshot((prev) => (prev ? { ...prev, latestReplay: res } : prev));
    }
  };

  const handleInspectLocalReplay = async (filePath: string) => {
    const res = await bridge.call<ReplayAnalysis>('inspectReplayFile', { filePath });
    setSnapshot((prev) => (prev ? { ...prev, latestReplay: res } : prev));
  };

  const handleLaunchUrl = (url: string) => {
    bridge.call('launchUrl', { url });
  };

  const handleToggleOverlay = async () => {
    await bridge.call('toggleOverlay');
  };

  const handleResetSession = async () => {
    const sess = await bridge.call('resetSession');
    setSnapshot((prev) => (prev ? { ...prev, session: sess as DashboardSnapshot['session'] } : prev));
  };

  const handleCloseClick = () => {
    const pref = snapshot?.settings?.closeAction ?? 'ask';
    if (pref === 'tray') {
      bridge.call('windowAction', { command: 'minimizeToTray' });
    } else if (pref === 'exit') {
      bridge.call('windowAction', { command: 'exitApp' });
    } else {
      setCloseModalOpen(true);
    }
  };

  const handleResolveClose = async (action: 'tray' | 'exit', remember: boolean) => {
    setCloseModalOpen(false);
    await bridge.call('resolveClose', { action, remember });
  };

  const navItems: { id: NavTab; label: string; icon: typeof Radar }[] = [
    { id: 'skills', label: dict.navSkills, icon: Radar },
    { id: 'maps', label: dict.navMaps, icon: Compass },
    { id: 'replay', label: dict.navReplay, icon: FileSearch },
    { id: 'session', label: dict.navSession, icon: Activity },
    { id: 'settings', label: dict.navSettings, icon: Settings }
  ];

  const hotkey = snapshot?.settings?.overlayHotkey || 'F9';
  const showFramelessControls = snapshot?.supportsFramelessWindowControls ?? true;
  const showOnboarding = !snapshot?.profile && activeTab === 'skills';

  return (
    <div className="relative flex h-screen w-screen flex-col overflow-hidden bg-[#0B0D14] text-[#F4F6FB]">
      <div
        className="pointer-events-none fixed inset-0 z-0"
        style={{
          background:
            'radial-gradient(circle at 15% 10%, rgba(255, 102, 170, 0.10), transparent 38%), radial-gradient(circle at 88% 85%, rgba(124, 92, 255, 0.11), transparent 42%)'
        }}
      />

      {/* Compact Titlebar */}
      <header
        onMouseDown={(e) => {
          if (!showFramelessControls) return;
          if ((e.target as HTMLElement).closest('button')) return;
          bridge.call('windowAction', { command: 'drag' });
        }}
        className={`${showFramelessControls ? 'titlebar-drag ' : ''}relative z-20 flex h-10 shrink-0 items-center justify-between border-b border-white/[0.07] bg-black/35 px-3.5 backdrop-blur-md select-none`}
      >
        <div className="flex items-center gap-2.5">
          <div className="flex h-6 w-6 items-center justify-center rounded-md osu-gradient-bg shadow-glow">
            <span className="text-[11px] font-black text-white">o!</span>
          </div>
          <span className="text-xs font-bold tracking-tight text-white">osu!helper</span>
        </div>

        <div className="titlebar-no-drag flex items-center gap-1.5">
          <button
            type="button"
            onClick={handleToggleOverlay}
            className={`titlebar-no-drag flex items-center gap-1.5 rounded-md border px-2 py-1 text-[11px] font-medium transition-colors ${
              snapshot?.overlayExpanded
                ? 'border-[#FF66AA]/60 bg-[#FF66AA]/20 text-white'
                : 'border-white/10 bg-white/[0.05] text-slate-300 hover:border-[#FF66AA]/40'
            }`}
          >
            <Layers className="w-3 h-3 text-[#FF66AA]" />
            <span>{dict.overlayBtn}</span>
            <Badge tone="pink" className="py-0 px-1 text-[9.5px]">
              {hotkey}
            </Badge>
          </button>

          {showFramelessControls && (
            <div className="titlebar-no-drag ml-1.5 flex items-center gap-0.5">
              <WindowControlBtn
                icon={Minus}
                label={dict.minimizeWin}
                onClick={() => bridge.call('windowAction', { command: 'minimize' })}
              />
              <WindowControlBtn
                icon={Square}
                label={dict.maximizeWin}
                onClick={() => bridge.call('windowAction', { command: 'maximize' })}
              />
              <WindowControlBtn
                icon={X}
                label={dict.closeWin}
                danger
                onClick={handleCloseClick}
              />
            </div>
          )}
        </div>
      </header>

      {/* Exclusive Fullscreen Alert Banner */}
      {snapshot?.displayStatus?.isExclusiveFullscreen && (
        <div className="relative z-20 flex items-center justify-between gap-3 border-b border-amber-400/30 bg-amber-500/15 px-4 py-1.5 text-[11.5px] text-amber-100">
          <div className="flex items-center gap-2">
            <AlertTriangle className="w-3.5 h-3.5 text-amber-400 shrink-0" />
            <span>{snapshot.displayStatus.warningMessage}</span>
          </div>
          {snapshot.displayStatus.configFound && (
            <Button size="sm" variant="secondary" onClick={handleEnableBorderless}>
              {dict.fixBorderlessBtn}
            </Button>
          )}
        </div>
      )}

      {/* Main Workspace */}
      <div className="relative z-10 flex flex-1 overflow-hidden">
        <aside className="w-48 shrink-0 border-r border-white/[0.07] bg-black/20 p-2.5 flex flex-col justify-between">
          <nav className="space-y-1">
            {navItems.map((item) => {
              const Icon = item.icon;
              const active = activeTab === item.id;
              return (
                <button
                  key={item.id}
                  type="button"
                  onClick={() => setActiveTab(item.id)}
                  className={`relative w-full flex items-center gap-2.5 rounded-lg px-3 py-2 text-xs font-medium transition-colors ${
                    active ? 'text-white' : 'text-muted-foreground hover:text-slate-200 hover:bg-white/[0.04]'
                  }`}
                >
                  {active && (
                    <motion.div
                      layoutId="activeNavPill"
                      transition={springTransition}
                      className="absolute inset-0 rounded-lg bg-gradient-to-r from-[#FF66AA]/22 to-[#7C5CFF]/18 border border-[#FF66AA]/35"
                    />
                  )}
                  <Icon className={`relative z-10 w-3.5 h-3.5 ${active ? 'text-[#FF7EB9]' : ''}`} />
                  <span className="relative z-10">{item.label}</span>
                </button>
              );
            })}
          </nav>

          <div className="rounded-lg border border-white/[0.07] bg-black/30 p-2.5 space-y-1.5 text-[10.5px]">
            <div className="flex items-center justify-between">
              <span className="text-muted-foreground">{dict.sidebarPlayer}</span>
              <span className="text-white font-semibold truncate max-w-[96px]">
                {snapshot?.profile?.username ?? dict.sidebarNoPlayer}
              </span>
            </div>
            <div className="flex items-center justify-between">
              <span className="text-muted-foreground">{dict.sidebarMode}</span>
              <span className={snapshot?.isOsuOnline ? 'text-emerald-300 font-semibold' : 'text-amber-300 font-semibold'}>
                {snapshot?.isOsuOnline ? dict.sidebarOnline : dict.sidebarOffline}
              </span>
            </div>
            <div className="flex items-center justify-between">
              <span className="text-muted-foreground">{dict.sidebarFolder}</span>
              <span className={snapshot?.settings.activeOsuPath ? 'text-emerald-300 font-semibold' : 'text-slate-400'}>
                {snapshot?.settings.activeOsuPath ? dict.sidebarWatcherOn : dict.sidebarUnset}
              </span>
            </div>
            <div className="flex items-center justify-between">
              <span className="text-muted-foreground">{dict.sidebarSession}</span>
              <span className="font-mono text-white">
                {snapshot?.session?.mapsPlayed ?? 0} • +{(snapshot?.session?.netPpGain ?? 0).toFixed(1)}pp
              </span>
            </div>
          </div>
        </aside>

        <main className="flex-1 overflow-y-auto p-4">
          <AnimatePresence mode="wait">
            <motion.div
              key={showOnboarding ? `onboarding-${lang}` : `${activeTab}-${lang}`}
              initial={{ opacity: 0, y: 6 }}
              animate={{ opacity: 1, y: 0 }}
              exit={{ opacity: 0, y: -4 }}
              transition={springTransition}
            >
              {showOnboarding ? (
                <OnboardingView
                  isLoading={loadingPlayer}
                  errorMessage={errorMessage}
                  osuPath={snapshot?.settings?.activeOsuPath ?? ''}
                  dict={dict}
                  onSubmitUsername={handleSearchPlayer}
                  onOpenSettings={() => setActiveTab('settings')}
                />
              ) : (
                <>
                  {activeTab === 'skills' && snapshot?.profile && (
                    <ProfileSkillsView
                      profile={snapshot.profile}
                      skillProfile={snapshot.skillProfile}
                      bestScores={snapshot.bestScores}
                      isLoading={loadingPlayer}
                      errorMessage={errorMessage}
                      lang={lang}
                      dict={dict}
                      onSearchPlayer={handleSearchPlayer}
                      onLogoutUser={handleLogoutUser}
                    />
                  )}
                  {activeTab === 'maps' && (
                    <BeatmapRecommenderView
                      bundle={snapshot?.recommendations ?? null}
                      dict={dict}
                      onLaunchUrl={handleLaunchUrl}
                    />
                  )}
                  {activeTab === 'replay' && (
                    <ReplayInspectorView
                      replay={snapshot?.latestReplay ?? null}
                      recentLocals={snapshot?.recentLocalReplays ?? []}
                      lang={lang}
                      dict={dict}
                      onBrowseReplay={handleBrowseReplay}
                      onInspectLocal={handleInspectLocalReplay}
                    />
                  )}
                  {activeTab === 'session' && (
                    <SessionTrackerView
                      session={snapshot?.session ?? null}
                      hotkey={hotkey}
                      isOsuOnline={snapshot?.isOsuOnline ?? false}
                      offlineScoresPath={snapshot?.offlineScoresPath ?? ''}
                      dict={dict}
                      onToggleOverlay={handleToggleOverlay}
                      onResetSession={handleResetSession}
                    />
                  )}
                  {activeTab === 'settings' && snapshot?.settings && (
                    <SettingsView
                      settings={snapshot.settings}
                      displayStatus={snapshot.displayStatus}
                      platform={snapshot.platform}
                      supportsSystemTray={snapshot.supportsSystemTray}
                      defaultOsuPathPlaceholder={snapshot.defaultOsuPathPlaceholder}
                      dict={dict}
                      onSave={handleSaveSettings}
                      onTestConnection={handleTestConnection}
                      onBrowseOsuFolder={handleBrowseOsuFolder}
                      onEnableBorderless={handleEnableBorderless}
                    />
                  )}
                </>
              )}
            </motion.div>
          </AnimatePresence>
        </main>
      </div>

      <CloseConfirmModal
        open={closeModalOpen}
        dict={dict}
        onCancel={() => setCloseModalOpen(false)}
        onResolve={handleResolveClose}
      />
    </div>
  );
}

function WindowControlBtn({
  icon: Icon,
  label,
  danger,
  onClick
}: {
  icon: typeof Minus;
  label: string;
  danger?: boolean;
  onClick: () => void;
}) {
  return (
    <button
      type="button"
      aria-label={label}
      onClick={onClick}
      className={`flex h-6 w-6 items-center justify-center rounded-md text-slate-400 transition-colors ${
        danger ? 'hover:bg-rose-500/80 hover:text-white' : 'hover:bg-white/10 hover:text-white'
      }`}
    >
      <Icon className="w-3.5 h-3.5" />
    </button>
  );
}

export default App;
