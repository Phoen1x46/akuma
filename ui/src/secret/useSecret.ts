import { useCallback, useLayoutEffect, useRef, useState, useSyncExternalStore } from 'react';
import { invoke } from '../bridge';
import { stamp } from '../components/Stamp';
import type { TabId } from '../tabs';
import { gong } from './gong';

const WORD = 'AKUMA';
const MODE_KEY = 'akuma.mode';
const COUNT_KEY = 'akuma.awakenings';
const CLICKS = 7;
const CLICK_RESET_MS = 1500;

export const DEMON_TAB_NAMES: Record<TabId, string> = {
  home: 'Логово',
  games: 'Охота',
  monitor: 'Око',
  tweaks: 'Сила',
  clean: 'Очищение',
  drivers: 'Души',
  nvidia: 'Нефрит',
  settings: 'Путь',
};

// ---- the theme (Settings: light / dark / as Windows) and demon mode (the secret: dark plus renamed tabs) ----
export type Theme = 'light' | 'dark' | 'system';
const THEME_KEY = 'akuma.theme';
let demon = localStorage.getItem(MODE_KEY) === 'demon';
let theme: Theme = (['light', 'dark', 'system'] as const).find(t => t === localStorage.getItem(THEME_KEY)) ?? 'light';
const subs = new Set<() => void>();
const systemDark = window.matchMedia('(prefers-color-scheme: dark)');
let dark = false;
systemDark.addEventListener?.('change', () => { applyMode(); subs.forEach(notify => notify()); });
applyMode();

/** Page theme plus the host window's frame colour behind the page (no light border in the dark theme). */
function applyMode() {
  dark = demon || theme === 'dark' || (theme === 'system' && systemDark.matches);
  document.documentElement.dataset.mode = dark ? 'demon' : '';
  invoke('window.setDark', { dark }).catch(() => {});
}

function setDemon(on: boolean) {
  demon = on;
  localStorage.setItem(MODE_KEY, on ? 'demon' : '');
  applyMode();
  subs.forEach(notify => notify());
}

/** An own choice of a theme also ends demon mode: it is always dark, and «Светлая» would do nothing. */
export function setTheme(t: Theme) {
  demon = false;
  localStorage.setItem(MODE_KEY, '');
  theme = t;
  localStorage.setItem(THEME_KEY, t);
  applyMode();
  subs.forEach(notify => notify());
}

export function useTheme(): Theme {
  return useSyncExternalStore(
    notify => {
      subs.add(notify);
      return () => subs.delete(notify);
    },
    () => theme,
  );
}

/** Is the page dark right now: the dark theme, Windows' own or demon mode. For what CSS cannot colour (charts). */
export function useDark(): boolean {
  return useSyncExternalStore(
    notify => {
      subs.add(notify);
      return () => subs.delete(notify);
    },
    () => dark,
  );
}

export function useDemonMode(): boolean {
  return useSyncExternalStore(
    notify => {
      subs.add(notify);
      return () => subs.delete(notify);
    },
    () => demon,
  );
}

export function awakenings(): number {
  return Number(localStorage.getItem(COUNT_KEY)) || 0;
}

export type Ritual = 'wake' | 'sleep';

/** Listens for the word typed anywhere (any keyboard layout) and for seven quick clicks on the logo. */
export function useSecret() {
  const [ritual, setRitual] = useState<Ritual | null>(null);
  const busy = useRef(false);
  const clicks = useRef({ n: 0, timer: 0 });

  const trigger = useCallback(() => {
    if (busy.current) return;
    busy.current = true;
    const kind: Ritual = demon ? 'sleep' : 'wake';
    gong(kind);
    setRitual(kind);
  }, []);

  /** The moment inside the animation when the theme flips. */
  const peak = useCallback(() => {
    if (demon) {
      setDemon(false);
      return;
    }
    localStorage.setItem(COUNT_KEY, String(awakenings() + 1));
    setDemon(true);
  }, []);

  const done = useCallback(() => {
    busy.current = false;
    setRitual(null);
    if (demon) stamp({ kanji: '覚醒', title: 'Демон пробуждён', text: `Пробуждений: ${awakenings()}. Повтори заклинание — и он уснёт.` });
    else stamp({ kanji: '眠', title: 'Демон уснул', text: 'Akuma снова в обычном облике.' });
  }, []);

  // layout effect: the listener is in place before the first paint
  useLayoutEffect(() => {
    let buffer = '';
    const onKey = (e: KeyboardEvent) => {
      if (e.ctrlKey || e.altKey || e.metaKey) return;
      const target = e.target as HTMLElement | null;
      if (target && (target.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(target.tagName))) return;
      // physical key, so it works with the Russian layout switched on too
      const letter = e.code.startsWith('Key') ? e.code.slice(3) : e.key.length === 1 ? e.key.toUpperCase() : '';
      if (!letter) return;
      buffer = (buffer + letter).slice(-WORD.length);
      if (buffer === WORD) {
        buffer = '';
        trigger();
      }
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [trigger]);

  const logoClick = useCallback(() => {
    const c = clicks.current;
    window.clearTimeout(c.timer);
    c.n += 1;
    if (c.n >= CLICKS) {
      c.n = 0;
      trigger();
      return;
    }
    c.timer = window.setTimeout(() => {
      c.n = 0;
    }, CLICK_RESET_MS);
  }, [trigger]);

  return { ritual, peak, done, logoClick };
}
