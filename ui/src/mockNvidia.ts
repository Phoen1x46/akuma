// Mock of the «NVIDIA» bridge: a driver database with a global profile, a few games and NVIDIA's own values.
import type { NvFullRow, NvidiaFound, NvidiaGame, NvidiaProfile, NvidiaStatus, NvItemView, NvSource } from './bridge';

export interface NvidiaMockOptions {
  /** no NVIDIA card / driver */
  nvidiaMissing?: boolean;
  notAdmin?: boolean;
  nvidiaJournalBroken?: boolean;
}

interface Def { key: string; group: string; title: string; what: string; choices: string[]; def: number; globalOnly?: boolean; id: number }

const DEFS: Def[] = [
  { key: 'frl', group: 'Задержка и кадры', title: 'Ограничение кадров', id: 0x10835002, def: 0,
    what: 'Не даёт видеокарте рисовать больше кадров, чем нужно: меньше нагрев и шум, ровнее время кадра.',
    choices: ['Выкл', '60', '120', '141', '144', '165', '237', '240'] },
  { key: 'latency', group: 'Задержка и кадры', title: 'Режим низкой задержки', id: 0x007BA09E, def: 0,
    what: 'Сколько кадров процессор готовит заранее. «1 кадр» уменьшает задержку ввода.',
    choices: ['Решает игра', '1 кадр', '2 кадра', '3 кадра'] },
  { key: 'vsync', group: 'Синхронизация', title: 'Вертикальная синхронизация', id: 0x00A879CF, def: 0,
    what: 'Убирает разрывы картинки ценой задержки.', choices: ['Решает игра', 'Выкл', 'Вкл', 'Быстрая', 'Половина частоты'] },
  { key: 'vrrmode', group: 'Синхронизация', title: 'Режим G-SYNC', id: 0x1194F158, def: 1, globalOnly: true,
    what: 'Где работает G-SYNC: только в полноэкранных играх или ещё и в окне.', choices: ['Выкл', 'Только полный экран', 'Полный экран и окно'] },
  { key: 'texquality', group: 'Качество картинки', title: 'Качество фильтрации текстур', id: 0x00CE2691, def: 1,
    what: 'На современных видеокартах почти не влияет на FPS.', choices: ['Высокое качество', 'Качество', 'Производительность', 'Высокая производительность'] },
  { key: 'aniso', group: 'Качество картинки', title: 'Анизотропная фильтрация', id: 0x10D2BB16, def: 0,
    what: 'Чёткость текстур под углом — дорог, полов, стен.', choices: ['Решает игра', '2×', '4×', '8×', '16×'] },
  { key: 'power', group: 'Питание и кэш', title: 'Режим управления питанием', id: 0x1057EB71, def: 0,
    what: '«Максимальная производительность» держит частоты высокими.',
    choices: ['Оптимальное энергопотребление', 'Адаптивный', 'Максимальная производительность', 'Постоянная производительность'] },
  { key: 'shadercache', group: 'Питание и кэш', title: 'Размер кэша шейдеров', id: 0x00AC8497, def: 2,
    what: 'Сколько места на диске хранить для готовых шейдеров игр.', choices: ['5 ГБ', '10 ГБ', '16 ГБ', '100 ГБ', 'Без ограничения'] },
];

const GLOBAL = 'Base Profile';
const NAMES = [GLOBAL, 'Counter-strike 2', 'Cyberpunk 2077', 'Dota 2', 'Fortnite', 'Apex Legends', 'Valorant', 'Minecraft', 'Elden Ring'];
const APPS: Record<string, string[]> = {
  'Counter-strike 2': ['csgos2.exe', 'cs2.exe'], 'Cyberpunk 2077': ['Cyberpunk2077.exe'], 'Dota 2': ['dota2.exe'],
  Fortnite: ['FortniteClient-Win64-Shipping.exe'], 'Apex Legends': ['r5apex.exe'], Valorant: ['VALORANT-Win64-Shipping.exe'],
  Minecraft: ['javaw.exe'], 'Elden Ring': ['eldenring.exe'],
};
/** NVIDIA's own values: what «По умолчанию» brings back */
const PREDEFINED: Record<string, Record<string, number>> = { 'Counter-strike 2': { power: 2 } };

interface Cell { choice: number; own?: string; source: NvSource; prior?: { choice: number; source: NvSource } | null }
interface Raw { id: number; value: number; source: NvSource; type: string; text?: string; prior?: number | null }

let cells: Record<string, Record<string, Cell>> = {};
let raws: Record<string, Raw[]> = {};
let backup: string | null = null;
let created: string[] = [];

function reset() {
  cells = Object.fromEntries(NAMES.map(n => [n, {}]));
  cells['Counter-strike 2'].power = { choice: 2, source: 'nvidia' };
  cells['Cyberpunk 2077'].frl = { choice: -1, own: '0x0000004D', source: 'profile' };
  raws = Object.fromEntries(NAMES.map(n => [n, []]));
  raws['Counter-strike 2'] = [
    { id: 0x00313537, value: 4, source: 'nvidia', type: 'DWORD' },
    { id: 0x100D51F7, value: 0, source: 'nvidia', type: 'WSTRING', text: 'Buffers=(Depth)' },
  ];
  for (const n of created) delete APPS[n];
  created = [];
}
reset();

const hex = (v: number) => '0x' + (v >>> 0).toString(16).toUpperCase().padStart(8, '0');

function fail(text: string): never { throw new Error(text); }

function cell(profile: string, d: Def): Cell {
  const own = cells[profile]?.[d.key];
  if (own) return own;
  const g = cells[GLOBAL][d.key];
  if (g && profile !== GLOBAL) return { choice: g.choice, own: g.own, source: 'global' };
  return { choice: d.def, source: 'default' };
}

function friendly(profile: string): NvItemView[] {
  return DEFS.filter(d => profile === GLOBAL || !d.globalOnly).map(d => {
    const c = cell(profile, d);
    return {
      key: d.key, group: d.group, title: d.title, what: d.what, choices: d.choices, current: c.choice,
      currentText: c.choice >= 0 ? d.choices[c.choice] : `Своё значение (${c.own})`, source: c.source,
      canRevert: cells[profile]?.[d.key]?.prior !== undefined,
    };
  });
}

function full(profile: string): NvFullRow[] {
  const items = DEFS.filter(d => profile === GLOBAL || !d.globalOnly).map(d => {
    const c = cell(profile, d);
    const v = c.choice >= 0 ? c.choice : 77;
    return { id: d.id, idText: hex(d.id), title: d.title, name: d.title, type: 'DWORD', value: `${hex(v)} (${v})`, source: c.source,
      editable: true, canRevert: cells[profile]?.[d.key]?.prior !== undefined };
  });
  const own = (raws[profile] ?? []).map(r => ({
    id: r.id, idText: hex(r.id), title: hex(r.id), name: '', type: r.type, value: r.text ?? `${hex(r.value)} (${r.value})`,
    source: r.source, editable: r.type === 'DWORD', canRevert: r.prior !== undefined,
  }));
  return [...own.filter(r => r.source !== 'default'), ...items];
}

function view(name: string): NvidiaProfile {
  if (!cells[name]) fail('Профиль не найден');
  return { name, isGlobal: name === GLOBAL, apps: APPS[name] ?? [], friendly: friendly(name), full: full(name), backup };
}

function write(o: NvidiaMockOptions) {
  if (o.notAdmin) fail('Нужны права администратора');
  backup ??= 'C:\\Users\\Игрок\\AppData\\Local\\Akuma\\backups\\nvidia-20261209-183005.txt';
}

const status = (o: NvidiaMockOptions): NvidiaStatus =>
  ({ available: true, error: null, admin: !o.notAdmin, global: GLOBAL, backup, journalBroken: !!o.nvidiaJournalBroken });

const GAMES: NvidiaGame[] = [
  { game: 'Dota 2', exe: 'dota2.exe', profile: 'Dota 2' },
  { game: 'Counter-Strike 2', exe: 'cs2.exe', profile: 'Counter-strike 2' },
  { game: 'Hades II', exe: 'Hades2.exe', profile: null },
];

export function nvidiaInvoke(method: string, params: unknown, o: NvidiaMockOptions): unknown {
  const p = (params ?? {}) as { name?: string; text?: string; profile?: string; key?: string; choice?: number; id?: number;
    value?: number; game?: string; exe?: string };
  if (o.nvidiaMissing) {
    if (method === 'nvidia.status') return { available: false, error: 'Видеокарта NVIDIA не найдена', admin: !o.notAdmin, global: null, backup: null };
    fail('Видеокарта NVIDIA не найдена');
  }
  switch (method) {
    case 'nvidia.status': return status(o);
    case 'nvidia.games':
      return GAMES.map(g => ({ ...g, profile: g.profile ?? Object.keys(APPS).find(n => APPS[n].includes(g.exe)) ?? null }));
    case 'nvidia.search': {
      const t = (p.text ?? '').trim().toLowerCase();
      if (!t) return [];
      return Object.keys(cells).filter(n => n.toLowerCase().includes(t) || (APPS[n] ?? []).some(a => a.toLowerCase() === t))
        .map((n): NvidiaFound => ({ name: n, predefined: !created.includes(n), settings: Object.keys(cells[n]).length }));
    }
    case 'nvidia.profile': return view(p.name!);
    case 'nvidia.choose': {
      write(o);
      const d = DEFS.find(x => x.key === p.key) ?? fail('Нет такой настройки');
      const was = cells[p.profile!][d.key];
      cells[p.profile!][d.key] = { choice: p.choice!, source: 'profile', prior: was?.prior !== undefined ? was.prior : was ? { choice: was.choice, source: was.source } : null };
      return view(p.profile!);
    }
    case 'nvidia.revert': {
      write(o);
      const key = p.key ?? DEFS.find(d => d.id === p.id)?.key ?? '';
      const was = cells[p.profile!][key];
      if (was?.prior === null) delete cells[p.profile!][key];
      else if (was?.prior) cells[p.profile!][key] = { ...was.prior };
      const r = raws[p.profile!].find(x => x.id === p.id);
      if (r && r.prior !== undefined) {
        if (r.prior === null) raws[p.profile!] = raws[p.profile!].filter(x => x !== r);
        else { r.value = r.prior; delete r.prior; }
      }
      return view(p.profile!);
    }
    case 'nvidia.default': {
      write(o);
      const nv = PREDEFINED[p.profile!]?.[p.key ?? ''];
      if (nv !== undefined) cells[p.profile!][p.key!] = { choice: nv, source: 'nvidia' };
      else delete cells[p.profile!][p.key ?? ''];
      return view(p.profile!);
    }
    case 'nvidia.setRaw': {
      write(o);
      const list = raws[p.profile!];
      const r = list.find(x => x.id === p.id);
      if (r?.type !== undefined && r.type !== 'DWORD') fail('Эту настройку можно только смотреть');
      const d = DEFS.find(x => x.id === p.id);
      if (d && !r) {
        const i = d.choices.findIndex((_, n) => n === p.value);
        const was = cells[p.profile!][d.key];
        cells[p.profile!][d.key] = i >= 0 ? { choice: i, source: 'profile', prior: was ? { choice: was.choice, source: was.source } : null }
          : { choice: -1, own: hex(p.value!), source: 'profile', prior: was ? { choice: was.choice, source: was.source } : null };
      } else if (r) { if (r.prior === undefined) r.prior = r.value; r.value = p.value!; r.source = 'profile'; }
      else list.push({ id: p.id!, value: p.value!, source: 'profile', type: 'DWORD', prior: null });
      return view(p.profile!);
    }
    case 'nvidia.createProfile': {
      write(o);
      const exe = (p.exe ?? '').trim();
      if (!/^[^\\/]+\.exe$/i.test(exe)) fail('Нужно имя exe-файла игры');
      const existing = Object.keys(APPS).find(n => APPS[n].some(a => a.toLowerCase() === exe.toLowerCase()));
      if (existing) return view(existing);
      let name = p.game || exe.replace(/\.exe$/i, '');
      if (cells[name]) name += ' (Akuma)';
      cells[name] = {};
      raws[name] = [];
      APPS[name] = [exe];
      created.push(name);
      return view(name);
    }
    case 'nvidia.restoreBackup': {
      if (o.notAdmin) fail('Нужны права администратора');
      if (!backup) fail('Резервной копии ещё нет');
      reset();
      backup = 'C:\\Users\\Игрок\\AppData\\Local\\Akuma\\backups\\nvidia-20261209-184512.txt'; // the state before the restore
      return status(o);
    }
  }
  fail(`Неизвестный метод: ${method}`);
}
