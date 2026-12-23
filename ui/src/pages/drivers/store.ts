import { useSyncExternalStore } from 'react';
import { invoke, on, type DriversCheck, type DriversInstall, type DriversProgress, type DriversState, type NvidiaInstall, type RestorePoint } from '../../bridge';
import { stamp } from '../../components/Stamp';
import { fail } from '../clean/common';

/** What waits for «Установить»: the NVIDIA installer or the picked Windows Update drivers; point is set when Windows refused a restore point. */
export type Ask = { kind: 'nvidia' } | { kind: 'wu'; ids: string[] };
export type Pending = Ask & { point?: RestorePoint };

interface State {
  check: DriversCheck | null;
  checking: boolean;
  busy: boolean;
  progress: DriversProgress | null;
  pending: Pending | null;
  reboot: boolean;
  launched: boolean;
  /** grows when drivers were installed: the list of devices is read again */
  installs: number;
}

// Kept outside the page: a download takes minutes, and its result must not be lost with a switch to another tab.
let state: State = { check: null, checking: false, busy: false, progress: null, pending: null, reboot: false, launched: false, installs: 0 };
const subs = new Set<() => void>();
const set = (p: Partial<State>) => { state = { ...state, ...p }; subs.forEach(notify => notify()); };

export function useDrivers(): State {
  return useSyncExternalStore(
    notify => { subs.add(notify); return () => subs.delete(notify); },
    () => state,
  );
}

// The host remembers an install too: hidden in the tray, Akuma has no page at all.
const SEEN = 'akuma.driversSeen';
let mine = false; // this page asked for the install and gets its answer
function fromHost(s: DriversState) {
  const busy = s.busy || mine;
  set({ busy, progress: busy ? s.progress ?? state.progress : null, launched: s.launched, reboot: s.reboot || state.reboot });
  if (s.busy || !s.note || localStorage.getItem(SEEN) === String(s.at)) return;
  localStorage.setItem(SEEN, String(s.at));
  if (mine) return;
  stamp({ kanji: s.failed ? '誤' : '印', title: s.failed ? 'Драйвер не установлен' : 'Установка драйвера', text: s.note }, 12000);
  set({ installs: state.installs + 1 });
}
on<DriversProgress>('drivers.progress', progress => set({ progress }));
on<DriversState>('drivers.state', fromHost);
export const syncDrivers = () => { invoke<DriversState>('drivers.state').then(fromHost).catch(() => {}); };
syncDrivers();

export const ask = (pending: Pending | null) => set({ pending });

export async function runCheck() {
  if (state.checking) return;
  set({ checking: true });
  try { set({ check: await invoke<DriversCheck>('drivers.check') }); }
  catch (e) { fail(e); }
  finally { set({ checking: false }); }
}

const pointStamp = (p: RestorePoint) => {
  if (p === 'created') stamp({ kanji: '守', title: 'Точка восстановления создана' });
  if (p === 'recent') stamp({ kanji: '守', title: 'Точка восстановления уже есть за сегодня' });
};

/** Windows made no restore point: the question is asked again, on the «Драйверы» tab wherever the user is now. */
const refused = (pending: Pending) => {
  set({ pending });
  if (subs.size === 0) stamp({ kanji: '誤', title: 'Драйвер пока не установлен', text: 'Не удалось создать точку восстановления. Открой «Драйверы» и реши, продолжать ли без неё.' }, 12000);
};

export async function install(what: Ask, skipRestorePoint = false) {
  if (state.busy) return;
  mine = true;
  set({ pending: null, busy: true, progress: null });
  try {
    if (what.kind === 'nvidia') {
      const r = await invoke<NvidiaInstall>('drivers.nvidiaInstall', { skipRestorePoint });
      if (!r.started) return refused({ ...what, point: r.restorePoint });
      pointStamp(r.restorePoint);
      set({ launched: true });
      stamp({ kanji: '魂', title: 'Установщик NVIDIA запущен', text: 'Дальше — шаги установщика NVIDIA в его окне' }, 7000);
    } else {
      const r = await invoke<DriversInstall>('drivers.install', { ids: what.ids, skipRestorePoint });
      if (r.restorePoint === 'disabled' || r.restorePoint === 'failed') return refused({ ...what, point: r.restorePoint });
      pointStamp(r.restorePoint);
      if (r.installed > 0) stamp({ kanji: '印', title: `Установлено драйверов: ${r.installed}` });
      if (r.failed > 0) fail(new Error(`Не установилось: ${r.failed}. Подробности — в журнале Windows Update`));
      if (r.reboot) set({ reboot: true });
      if (r.failed > 0) void runCheck();
      else if (state.check) set({ check: { ...state.check, windowsUpdate: state.check.windowsUpdate?.filter(u => !what.ids.includes(u.id)) ?? null } });
      set({ installs: state.installs + 1 });
    }
  } catch (e) {
    fail(e);
  } finally {
    mine = false;
    set({ busy: false, progress: null });
  }
}
