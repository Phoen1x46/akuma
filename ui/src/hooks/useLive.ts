import { useSyncExternalStore } from 'react';
import { invoke, on, type GamesStatus, type LiveStatus } from '../bridge';

// The game being recorded right now, shared by the title bar badge and the Monitor card.
let revision = 0;
let live: LiveStatus | null = null;
const subs = new Set<() => void>();
const set = (v: LiveStatus | null) => {
  revision++;
  live = v;
  subs.forEach(notify => notify());
};

function sync() {
  const request = ++revision;
  invoke<GamesStatus>('games.status').then(s => {
    if (request === revision) set(s.recording);
  }).catch(() => {});
}
sync();
window.addEventListener('focus', sync);
document.addEventListener('visibilitychange', () => { if (!document.hidden) sync(); });
on<LiveStatus>('game.live', set);
on('game.ended', () => set(null));

export function useLive(): LiveStatus | null {
  return useSyncExternalStore(
    notify => {
      subs.add(notify);
      return () => subs.delete(notify);
    },
    () => live,
  );
}

/** «12:34» or «1:02:03» */
export function formatClock(seconds: number): string {
  const s = Math.max(0, Math.floor(seconds));
  const pad = (n: number) => String(n).padStart(2, '0');
  const h = Math.floor(s / 3600);
  return h > 0 ? `${h}:${pad(Math.floor(s / 60) % 60)}:${pad(s % 60)}` : `${Math.floor(s / 60)}:${pad(s % 60)}`;
}
