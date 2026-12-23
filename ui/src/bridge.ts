import { mockInvoke, mockOn } from './mock';

// ---- types mirrored from C# records (camelCase) ----
export interface AppInfo {
  version: string;
  os: string;
  cpu: string;
  gpu: string;
  ramGb: number;
}

/** problem: why Akuma cannot start with Windows here (not installed, another account); null when it can */
export interface AutostartView { on: boolean; problem: string | null }
export interface AkumaUpdate { latest: string | null; newer: boolean }

export interface GpuSnapshot {
  name: string;
  loadPct: number | null;
  tempC: number | null;
  coreClockMhz: number | null;
  powerW: number | null;
  vramUsedGb: number | null;
  vramTotalGb: number | null;
  /** null — unknown (no vendor data), [] — nothing limits the GPU */
  limitReasons: string[] | null;
  fanPct: number | null;
}

export interface TelemetrySnapshot {
  at: string;
  cpuLoadPct: number | null;
  cpuClockMhz: number | null;
  ramUsedGb: number;
  ramTotalGb: number;
  diskActivePct: number | null;
  gpu: GpuSnapshot | null;
}

// ---- games ----
export type Rank = 'S' | 'A' | 'B' | 'C' | 'D';

export interface SessionHeader {
  id: string;
  game: string;
  start: string;
  seconds: number;
  avgFps: number;
  low1Fps: number;
  smoothness: number;
  rank: Rank;
  source: string;
}

export interface FrameSummary {
  frames: number;
  seconds: number;
  avgFps: number;
  low1Fps: number;
  low01Fps: number;
  medianMs: number;
  p99Ms: number;
  stutters: number;
  stuttersPerMin: number;
  smoothness: number;
  rank: Rank;
  gpuBoundPct: number;
  cpuBoundPct: number;
  /** share of frames held by an FPS cap; absent in matches recorded before 23.12.2026 */
  cappedPct?: number;
}

/** A drop in FPS; cause codes: gpu-thermal, gpu-power, disk, ram, background, cpu, gpu, unknown. */
export interface Dip {
  atS: number;
  seconds: number;
  fromFps: number;
  toFps: number;
  cause: string;
  culprit: string | null;
}

export interface Culprit {
  name: string;
  avgCpuPct: number;
  peakCpuPct: number;
  /** part of Windows (Defender, svchost…): no advice to close it; absent in older sessions */
  system?: boolean;
  /** Protected at the time of recording */
  protected: boolean;
}

export interface SessionRecord {
  id: string;
  game: string;
  exe: string;
  start: string;
  end: string;
  source: string;
  summary: FrameSummary;
  /** one point per stepS seconds; null — no frames then (alt-tab, loading) */
  fps: (number | null)[];
  worstMs: (number | null)[];
  stepS: number;
  cpu: (number | null)[];
  gpu: (number | null)[];
  gpuTemp: (number | null)[];
  dips: Dip[];
  culprits: Culprit[];
  /** codes: the dip causes above, plus stutters and cpu-bound */
  advice: string[];
  gpuName: string | null;
}

export interface LiveStatus {
  game: string;
  fps: number;
  low1Fps: number;
  seconds: number;
}

export interface GamesStatus {
  recording: LiveStatus | null;
  adminMissing: boolean;
  /** Debug builds only */
  launches: number | null;
}

// ---- tweaks ----
export type TweakCategory = 'games' | 'system' | 'privacy' | 'network' | 'services';
export type TweakState = 'applied' | 'partial' | 'notApplied' | 'unavailable';

export interface TweakView {
  id: string;
  category: TweakCategory;
  risk: 'low' | 'medium' | 'high';
  expert: boolean;
  restart: 'none' | 'signOut' | 'reboot';
  title: string;
  what: string;
  effect: string;
  warning: string | null;
  needsAdmin: boolean;
  state: TweakState;
  canRevert: boolean;
  atDefault: boolean;
  appliedAt: string | null;
}

export interface TweaksList {
  admin: boolean;
  windows: 10 | 11;
  journalBroken: boolean;
  tweaks: TweakView[];
}

export type RestorePoint = 'created' | 'recent' | 'disabled' | 'failed' | 'skipped';

export interface ManyResult {
  restorePoint: RestorePoint;
  /** null — nothing was applied: the restore point could not be made */
  applied: TweakView[] | null;
  failed: { id: string; error: string }[];
}

interface WebView {
  postMessage(message: string): void;
  addEventListener(type: 'message', cb: (e: MessageEvent) => void): void;
}

declare global {
  interface Window {
    chrome?: { webview?: WebView };
  }
}

// ── «Фон и очистка» ──
export interface StartupItem {
  id: string;
  name: string;
  command: string;
  source: 'run' | 'folder' | 'task';
  scope: 'user' | 'machine';
  publisher: string | null;
  enabled: boolean;
  protected: boolean;
  canRevert: boolean;
}

export type StartMode = 'automatic' | 'automaticDelayed' | 'manual' | 'disabled';

export interface ServiceItem {
  name: string;
  title: string;
  description: string | null;
  publisher: string | null;
  mode: StartMode;
  running: boolean;
  protected: boolean;
  canRevert: boolean;
}

export interface ProcessItem {
  name: string;
  title: string;
  publisher: string | null;
  count: number;
  memoryBytes: number;
  estimated?: boolean;
  cpu: number;
  protected: boolean;
  windows: boolean;
  path: string | null;
  inRitual: boolean;
  startupId: string | null;
}

export type CleanId = 'temp' | 'wintemp' | 'shaders' | 'updates' | 'dumps' | 'reports' | 'recycle';

export interface CleanItem { id: CleanId; bytes: number; files: number; needsAdmin: boolean }
export interface CleanTotal { freed: number; deleted: number; skipped: number }

export interface RitualProgram { name: string; path: string }
export interface RitualView {
  programs: RitualProgram[];
  power: boolean;
  active: { startedAt: string; previousScheme: string | null; closed: RitualProgram[] } | null;
  highPerformance: boolean;
}
export interface RitualStart { state: RitualView; closed: string[]; notClosed: string[] }
export interface RitualStop { state: RitualView; started: string[]; failed: string[] }

// ── «Драйверы» ──
export interface DeviceView {
  id: string;
  name: string;
  class: string;
  classTitle: string;
  provider: string | null;
  version: string | null;
  date: string | null;
  age: string;
  problem: string | null;
  /** switched off or not plugged in: not a fault */
  off: boolean;
  important: boolean;
  protected: boolean;
}
export interface DriversList {
  driversRestricted?: boolean;
  backgroundLimited?: boolean;
  devices: DeviceView[];
  gpu: { name: string; version: string | null; vendor: 'nvidia' | 'amd' | 'intel' | 'other' } | null;
  admin: boolean;
}
export interface UpdateView {
  id: string;
  title: string;
  classTitle: string;
  manufacturer: string | null;
  date: string | null;
  bytes: number;
  deviceName: string | null;
  protected: boolean;
}
export interface DriversCheck {
  windowsUpdate: UpdateView[] | null;
  windowsUpdateError: string | null;
  nvidia: { latest: { version: string; date: string | null; size: string | null; url: string } | null; newer: boolean; error: string | null } | null;
  checkedAt: string;
}
export interface DriversInstall { restorePoint: RestorePoint; installed: number; failed: number; reboot: boolean }
export interface NvidiaInstall { restorePoint: RestorePoint; started: boolean }
/** What an install is doing, or how it ended while no page was open (note; at tells one end from another). */
export interface DriversState { busy: boolean; progress: DriversProgress | null; launched: boolean; reboot: boolean; note: string | null; failed: boolean; at: number }
export interface DriversProgress { source: 'nvidia' | 'wu'; stage: 'restore' | 'download' | 'install' | 'verify'; percent: number }

// ── «NVIDIA» ──
/** profile: set by the user; nvidia: NVIDIA's own value for this game; global: from the global profile; default: the driver's default */
export type NvSource = 'profile' | 'nvidia' | 'global' | 'default';
export interface NvItemView {
  key: string;
  group: string;
  title: string;
  what: string;
  choices: string[];
  /** index in choices, -1 for a value of its own */
  current: number;
  currentText: string;
  source: NvSource;
  canRevert: boolean;
}
export interface NvFullRow {
  id: number;
  idText: string;
  title: string;
  name: string;
  type: string;
  value: string;
  source: NvSource;
  editable: boolean;
  canRevert: boolean;
}
export interface NvidiaStatus { available: boolean; error: string | null; admin: boolean; global: string | null; backup: string | null; journalBroken?: boolean }
export interface NvidiaGame { game: string; exe: string; profile: string | null }
export interface NvidiaFound { name: string; predefined: boolean; settings: number }
export interface NvidiaProfile {
  name: string;
  isGlobal: boolean;
  apps: string[];
  friendly: NvItemView[];
  full: NvFullRow[];
  backup: string | null;
}

// ── «Главная»: здоровье и печати ──
export interface HealthIssue { key: string; title: string; text: string; penalty: number; tab: string }
export interface SealView { id: string; kanji: string; title: string; text: string; at: string | null }
export interface HealthView {
  score: number;
  verdict: string;
  issues: HealthIssue[];
  seals: SealView[];
  newSeals: SealView[];
  checkedAt: string;
  /** what Windows would not tell, in the accusative: «не удалось проверить …» */
  unread: string[];
}

export const isHost = !!window.chrome?.webview;

type Listener = (data: unknown) => void;
const pending = new Map<number, { resolve: (v: unknown) => void; reject: (e: Error) => void }>();
const listeners = new Map<string, Set<Listener>>();
let seq = 0;

if (isHost) {
  window.chrome!.webview!.addEventListener('message', e => {
    const msg = typeof e.data === 'string' ? JSON.parse(e.data) : e.data;
    if (msg && typeof msg.event === 'string') {
      listeners.get(msg.event)?.forEach(cb => cb(msg.data));
      return;
    }
    const p = pending.get(msg?.id);
    if (!p) return;
    pending.delete(msg.id);
    if (msg.ok) p.resolve(msg.result);
    else p.reject(new Error(msg.error ?? 'Ошибка'));
  });
}

export function invoke<T>(method: string, params?: unknown): Promise<T> {
  if (!isHost) return mockInvoke(method, params) as Promise<T>;
  const id = ++seq;
  return new Promise<T>((resolve, reject) => {
    pending.set(id, { resolve: resolve as (v: unknown) => void, reject });
    window.chrome!.webview!.postMessage(JSON.stringify({ id, method, params }));
  });
}

export function on<T>(event: string, cb: (data: T) => void): () => void {
  if (!isHost) return mockOn(event, cb as Listener);
  let set = listeners.get(event);
  if (!set) listeners.set(event, (set = new Set()));
  set.add(cb as Listener);
  return () => set!.delete(cb as Listener);
}
