// Fake bridge for development in a plain browser and for Playwright tests.
// Tests can shape data via window.__AKUMA_MOCK__ before the app loads.
import type { AppInfo, GamesStatus, LiveStatus, TelemetrySnapshot } from './bridge';
import { header, mockSessions } from './mockGames';
import { cleanInvoke } from './mockClean';
import { driversInvoke } from './mockDrivers';
import { nvidiaInvoke } from './mockNvidia';
import { homeInvoke } from './mockHome';
import { tweaksInvoke } from './mockTweaks';

export interface MockOptions {
  gpu?: null;
  /** rules locked by a personal build (cannot be removed) */
  lockedGuards?: string[];
  notice?: string;
  win10?: boolean;
  graphics?: 'amd' | 'intel';
  /** Akuma already starts with Windows / runs from a folder, not installed */
  autostart?: boolean;
  portable?: boolean;
  /** GitHub has a newer Akuma / no answer */
  newAkuma?: boolean;
  updateFails?: boolean;
  missingRam?: boolean;
  restrictedDrivers?: boolean;
  limitReasons?: string[] | null;
  /** start with an empty games collection */
  noSessions?: boolean;
  /** a game is being recorded: game.live ticks every second */
  recording?: boolean;
  /** Akuma runs without administrator rights: recording is unavailable */
  adminMissing?: boolean;
  /** session files from an older Akuma: no advice, culprits, dips or worst-frame series */
  legacySessions?: boolean;
  /** Akuma without administrator rights: HKLM, service and task tweaks are locked */
  notAdmin?: boolean;
  /** what Windows answers when a restore point is asked for (default: created) */
  restorePoint?: 'created' | 'recent' | 'disabled' | 'failed';
  revertHalf?: string;
  /** a pre-game ritual is in progress */
  ritualActive?: boolean;
  /** «Фон и очистка»: lists fail to load / «Завершить» ends nothing */
  failLists?: boolean;
  killFails?: boolean;
  /** «Драйверы»: no internet for the check / NVIDIA has a newer driver */
  driversOffline?: boolean;
  nvidiaNewer?: boolean;
  slowDownload?: boolean;
  /** «NVIDIA»: no NVIDIA card or driver */
  nvidiaMissing?: boolean;
  nvidiaJournalBroken?: boolean;
  /** «Главная»: nothing to fix / a seal earned on this check */
  perfectPc?: boolean;
  newSeal?: boolean;
  healthFails?: boolean;
  healthUnread?: boolean;
  /** «Драйверы»: how an install ended while Akuma was in the tray */
  driversNote?: string;
  /** answers of these methods take so many ms, as on a real PC */
  slow?: Record<string, number>;
}

declare global {
  interface Window {
    __AKUMA_MOCK__?: MockOptions;
    /** how many times each host method was called (tests check side effects with it) */
    __AKUMA_MOCK_CALLS__?: Record<string, number>;
  }
}

let widgetOn = false;

const info: AppInfo = {
  version: '0.9.6-dev',
  os: 'Windows 11 Pro (26300)',
  cpu: '12th Gen Intel(R) Core(TM) i5-12600KF',
  gpu: 'NVIDIA GeForce RTX 3070 Ti',
  ramGb: 16,
};

const defaults = ['*vpn*', '*wireguard*', '*amneziawg*', '*zapret*', 'happ', 'happd', 'happservice', 'winws', 'tun2socks', 'xray', 'sing-box', 'v2ray', 'ck-client'];
let guards = defaults;
let fullscreen = false;
let autostart: boolean | null = null;
const opts = () => window.__AKUMA_MOCK__ ?? {};
const idOf = (params: unknown) => (params as { id?: string } | null)?.id;

export async function mockInvoke(method: string, params?: unknown): Promise<unknown> {
  const answer = await answerOf(method, params);
  const ms = opts().slow?.[method];
  if (ms) await new Promise(r => setTimeout(r, ms));
  return answer;
}

function answerOf(method: string, params?: unknown): Promise<unknown> {
  const empty = !!opts().noSessions;
  const calls = (window.__AKUMA_MOCK_CALLS__ ??= {});
  calls[method] = (calls[method] ?? 0) + 1;
  switch (method) {
    case 'app.notice': return Promise.resolve(opts().notice ?? null);
    case 'app.setAutostart': autostart = (params as { on: boolean }).on; return Promise.resolve({ on: autostart, problem: null });
    case 'app.autostart': return Promise.resolve({ on: autostart ?? !!opts().autostart, problem: opts().portable ? 'Работает у установленной Akuma. Сейчас программа запущена без установки.' : null });
    case 'app.checkUpdate': return opts().updateFails ? Promise.reject(new Error('Не удалось связаться с GitHub. Проверь интернет и попробуй позже.'))
      : Promise.resolve({ latest: opts().newAkuma ? '0.9.7' : '0.9.6', newer: !!opts().newAkuma });
    case 'app.openReleases': return Promise.resolve(true);
    case 'guards.list': return Promise.resolve({ names: guards, defaults, locked: opts().lockedGuards ?? [] });
    case 'guards.save': guards = (params as {names:string[]}).names; return Promise.resolve(guards);
    case 'window.fullscreen': return Promise.resolve(fullscreen);
    case 'window.toggleFullscreen': return Promise.resolve(fullscreen = !fullscreen);
    case 'widget.state': return Promise.resolve(widgetOn);
    case 'widget.toggle': return Promise.resolve((widgetOn = !widgetOn));
    case 'app.info': return Promise.resolve({ ...info, os: opts().win10 ? 'Windows 10 Pro (19045)' : info.os, gpu: opts().graphics ? snapshot().gpu?.name : info.gpu });
    case 'games.list': return Promise.resolve(mockSessions(empty).map(header));
    case 'games.get': {
      const s = mockSessions(empty).find(x => x.id === idOf(params)) ?? null;
      if (!s || !window.__AKUMA_MOCK__?.legacySessions) return Promise.resolve(s);
      const { advice, culprits, dips, worstMs, ...old } = s;
      void advice; void culprits; void dips; void worstMs;
      return Promise.resolve(old);
    }
    case 'games.delete': {
      const list = mockSessions(empty);
      const i = list.findIndex(s => s.id === idOf(params));
      if (i >= 0) list.splice(i, 1);
      return Promise.resolve(i >= 0);
    }
    case 'games.status': {
      const status: GamesStatus = { recording: opts().recording ? live() : null, adminMissing: !!opts().adminMissing, launches: null };
      return Promise.resolve(status);
    }
  }
  if (method.startsWith('tweaks.')) {
    try { return Promise.resolve(tweaksInvoke(method, params, opts())); }
    catch (e) { return Promise.reject(e); }
  }
  if (/^(startup|services|processes|clean|ritual)\./.test(method)) {
    try { return Promise.resolve(cleanInvoke(method, params, opts())); }
    catch (e) { return Promise.reject(e); }
  }
  if (method.startsWith('drivers.')) return driversInvoke(method, params, opts(), mockEmit);
  if (method === 'home.health') return homeInvoke(params, opts());
  if (method.startsWith('nvidia.')) {
    try { return Promise.resolve(nvidiaInvoke(method, params, opts())); }
    catch (e) { return Promise.reject(e); }
  }
  if (method.startsWith('window.') || method === 'app.exit') return Promise.resolve(null);
  return Promise.reject(new Error(`Неизвестный метод: ${method}`));
}

type Listener = (data: unknown) => void;
const listeners = new Map<string, Set<Listener>>();
let timer: number | undefined;
let t = 0;

function snapshot(): TelemetrySnapshot {
  const o = opts();
  const wave = (base: number, amp: number, speed: number) => base + amp * Math.sin(t * speed);
  return {
    at: new Date().toISOString(),
    cpuLoadPct: wave(24, 12, 0.7),
    cpuClockMhz: wave(4300, 300, 0.4),
    ramUsedGb: wave(11.2, 0.6, 0.2),
    ramTotalGb: o.missingRam ? 0 : 15.8,
    diskActivePct: Math.abs(wave(4, 6, 1.3)),
    gpu: o.gpu === null ? null : o.graphics ? {
      name: o.graphics === 'amd' ? 'AMD Radeon RX 7800 XT' : 'Intel Arc A770',
      loadPct: 48, vramUsedGb: 1.4, tempC: null, coreClockMhz: null, powerW: null,
      fanPct: null, limitReasons: null, vramTotalGb: null,
    } : {
      name: info.gpu,
      loadPct: wave(58, 30, 0.5),
      tempC: wave(66, 6, 0.3),
      coreClockMhz: wave(1900, 60, 0.6),
      powerW: wave(210, 50, 0.5),
      vramUsedGb: wave(4.8, 0.4, 0.2),
      vramTotalGb: 8,
      limitReasons: o.limitReasons === undefined ? [] : o.limitReasons,
      fanPct: wave(52, 8, 0.25),
    },
  };
}

function live(): LiveStatus {
  return { game: 'Dota 2', fps: Math.round(143 + 12 * Math.sin(t * 0.9)), low1Fps: 98, seconds: 754 + t };
}

/** Everything the host pushes: telemetry always, game.live only while «recording». */
function emit() {
  t += 1;
  listeners.get('telemetry.tick')?.forEach(l => l(snapshot()));
  if (opts().recording) listeners.get('game.live')?.forEach(l => l(live()));
}

/** An event as the host would push it (drivers.progress). */
export function mockEmit(event: string, data: unknown) {
  listeners.get(event)?.forEach(l => l(data));
}

export function mockOn(event: string, cb: Listener): () => void {
  let set = listeners.get(event);
  if (!set) listeners.set(event, (set = new Set()));
  set.add(cb);
  if (event === 'telemetry.tick') cb(snapshot());
  if (event === 'game.live' && opts().recording) cb(live());
  timer ??= window.setInterval(emit, 1000);
  return () => {
    set!.delete(cb);
    if ([...listeners.values()].every(s => s.size === 0) && timer !== undefined) {
      clearInterval(timer);
      timer = undefined;
    }
  };
}
