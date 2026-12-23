import { useEffect, useState, useSyncExternalStore } from 'react';
import { invoke, on, type AppInfo, type TelemetrySnapshot } from '../bridge';

const REDUCED_KEY = 'akuma.reducedMotion';
export const SETTINGS_EVENT = 'akuma:settings';

function readReduced(): boolean {
  return window.matchMedia('(prefers-reduced-motion: reduce)').matches || localStorage.getItem(REDUCED_KEY) === '1';
}

export function setReducedMotion(on: boolean) {
  localStorage.setItem(REDUCED_KEY, on ? '1' : '0');
  window.dispatchEvent(new Event(SETTINGS_EVENT));
}

export function useReducedMotion(): boolean {
  const [reduced, setReduced] = useState(readReduced);
  useEffect(() => {
    const update = () => setReduced(readReduced());
    const mq = window.matchMedia('(prefers-reduced-motion: reduce)');
    mq.addEventListener('change', update);
    window.addEventListener(SETTINGS_EVENT, update);
    return () => {
      mq.removeEventListener('change', update);
      window.removeEventListener(SETTINGS_EVENT, update);
    };
  }, []);
  return reduced;
}

export function useTelemetry(): TelemetrySnapshot | null {
  // the latest one right away: the next tick is up to a second off, and «нет данных» would flash
  const [snap, setSnap] = useState<TelemetrySnapshot | null>(() => Date.now() - lastTick < 3000 ? history.at(-1) ?? null : null);
  useEffect(() => on<TelemetrySnapshot>('telemetry.tick', setSnap), []);
  return snap;
}

// The last minute of snapshots is collected from app start, so charts are already full when the tab opens.
const HISTORY = 60;
let history: TelemetrySnapshot[] = [];
let lastTick = 0;
const historySubs = new Set<() => void>();
on<TelemetrySnapshot>('telemetry.tick', s => {
  const now = Date.now();
  if (now - lastTick > 5000) history = []; // the window was minimized: that old minute is not the last one any more
  lastTick = now;
  history = history.length >= HISTORY ? [...history.slice(history.length - HISTORY + 1), s] : [...history, s];
  historySubs.forEach(notify => notify());
});

export function useTelemetryHistory(): TelemetrySnapshot[] {
  return useSyncExternalStore(
    notify => {
      historySubs.add(notify);
      return () => historySubs.delete(notify);
    },
    () => history,
  );
}

let infoCache: Promise<AppInfo> | null = null;
export function useAppInfo(): AppInfo | null {
  const [info, setInfo] = useState<AppInfo | null>(null);
  useEffect(() => {
    infoCache ??= invoke<AppInfo>('app.info');
    let alive = true;
    infoCache.then(i => alive && setInfo(i)).catch(() => { infoCache = null; });
    return () => { alive = false; };
  }, []);
  return info;
}
