import { useCallback, useEffect, useRef, useState } from 'react';
import { createSlashPicker, KatanaSlash, PageTransition } from './components/KatanaTransition';
import { Splash } from './components/Splash';
import { Stamps, stamp } from './components/Stamp';
import { invoke } from './bridge';
import { TitleBar } from './components/TitleBar';
import { useAppInfo, useReducedMotion } from './hooks/hooks';
import { dailyCheck } from './hooks/update';
import { GamesPage } from './pages/GamesPage';
import { HomePage } from './pages/HomePage';
import { MonitorPage } from './pages/MonitorPage';
import { SettingsPage } from './pages/SettingsPage';
import { StubPage } from './pages/StubPage';
import { sessionOpened } from './pages/openSession';
import { TweaksPage } from './pages/TweaksPage';
import { CleanPage } from './pages/clean/CleanPage';
import { DriversPage } from './pages/drivers/DriversPage';
import { NvidiaPage } from './pages/nvidia/NvidiaPage';
import { Awakening } from './secret/Awakening';
import { DEMON_TAB_NAMES, useDemonMode, useSecret } from './secret/useSecret';
import './secret/demon.css';
import { TABS, loadTab, saveTab, type TabId } from './tabs';

const SPLASH_KEY = 'akuma.splashSeen';

/** Once per app start; the host adds ?warm=1 when the window comes back from the tray. */
function wantsSplash(reduced: boolean) {
  return !reduced && !sessionStorage.getItem(SPLASH_KEY) && !new URLSearchParams(location.search).has('warm');
}

export function App() {
  const [tab, setTab] = useState<TabId>(loadTab);
  const [pickSlash] = useState(createSlashPicker);
  const [slash, setSlash] = useState<ReturnType<typeof pickSlash> | null>(null);
  const reduced = useReducedMotion();
  const [splash, setSplash] = useState(() => wantsSplash(reduced));
  const demon = useDemonMode();
  const gpu = useAppInfo()?.gpu;
  const otherGpu = gpu && !/NVIDIA|GeForce|Quadro/i.test(gpu);
  const secret = useSecret();
  const main = useRef<HTMLElement>(null);

  useEffect(() => {
    document.documentElement.dataset.reduced = reduced ? '1' : '0';
  }, [reduced]);

  useEffect(() => {
    if (splash) sessionStorage.setItem(SPLASH_KEY, '1');
  }, [splash]);

  // once per start: e.g. old data that could not be moved yet — the user should hear it, not find it in a log
  useEffect(() => {
    if (new URLSearchParams(location.search).has('warm')) return; // back from the tray: already said
    invoke<string | null>('app.notice').then(n => { if (n) stamp({ kanji: '告', title: 'Важно', text: n }, 15000); }).catch(() => {});
  }, []);

  useEffect(() => {
    dailyCheck().then(latest => {
      if (latest) stamp({ kanji: '新', title: `Вышла Akuma ${latest}`, text: 'Скачать можно в «Настройки» → «Проверить новую версию».' }, 12000);
    }).catch(() => {}); // no internet: tomorrow is fine
  }, []);

  const go = (id: TabId) => {
    if (id !== 'games') sessionOpened(); // «Открыть разбор» was followed by another tab: no match waits any more
    if (id === tab) return;
    setTab(id);
    saveTab(id);
    if (!reduced) setSlash(pickSlash());
  };
  const slashDone = useCallback(() => setSlash(null), []);
  const splashDone = useCallback(() => setSplash(false), []);
  const toTop = useCallback(() => main.current?.scrollTo(0, 0), []);

  const def = TABS.find(t => t.id === tab)!;

  return (
    <div className="app">
      <TitleBar
        tab={tab}
        onTab={go}
        labelOf={(id, label) => id === 'nvidia' && otherGpu ? 'Графика' : demon ? DEMON_TAB_NAMES[id] : label}
        onLogoClick={() => {
          secret.logoClick();
          go('home');
        }}
      />
      <main className="main" ref={main}>
        <PageTransition id={tab} reduced={reduced} onSwap={toTop}>
          {tab === 'home' ? (
            <HomePage go={go} />
          ) : tab === 'games' ? (
            <GamesPage />
          ) : tab === 'monitor' ? (
            <MonitorPage />
          ) : tab === 'tweaks' ? (
            <TweaksPage />
          ) : tab === 'clean' ? (
            <CleanPage />
          ) : tab === 'drivers' ? (
            <DriversPage />
          ) : tab === 'nvidia' ? (
            <NvidiaPage />
          ) : tab === 'settings' ? (
            <SettingsPage />
          ) : (
            <StubPage tab={def} />
          )}
        </PageTransition>
      </main>
      {slash && !reduced && <KatanaSlash key={slash.name} stroke={slash} onDone={slashDone} />}
      {secret.ritual && <Awakening kind={secret.ritual} reduced={reduced} onPeak={secret.peak} onDone={secret.done} />}
      <Stamps />
      {splash && <Splash onDone={splashDone} />}
    </div>
  );
}
