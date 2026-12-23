// Mock of the «Фон и очистка» bridge: a small believable PC, state kept in memory.
import type {
  CleanItem, CleanTotal, ProcessItem, RitualStart, RitualStop, RitualView, ServiceItem, StartupItem,
} from './bridge';

const GB = 1024 ** 3;
const MB = 1024 ** 2;

let startup: StartupItem[] | null = null;
let services: ServiceItem[] | null = null;
let processes: ProcessItem[] | null = null;
let junk: CleanItem[] | null = null;
let ritual: RitualView | null = null;
const startupBefore = new Map<string, boolean>(); // what Akuma changed: id → enabled before
const serviceBefore = new Map<string, ServiceItem['mode']>();

function reset(active: boolean) {
  startup = [
    { id: 'run:HKCU:Discord', name: 'Discord', command: 'C:\\Users\\Oni\\AppData\\Local\\Discord\\Update.exe --processStart Discord.exe', source: 'run', scope: 'user', publisher: 'Discord Inc.', enabled: true, protected: false, canRevert: false },
    { id: 'run:HKCU:Steam', name: 'Steam', command: '"C:\\Program Files (x86)\\Steam\\steam.exe" -silent', source: 'run', scope: 'user', publisher: 'Valve Corporation', enabled: false, protected: false, canRevert: false },
    { id: 'run:HKLM:SecurityHealth', name: 'SecurityHealth', command: '%windir%\\system32\\SecurityHealthSystray.exe', source: 'run', scope: 'machine', publisher: 'Microsoft Corporation', enabled: true, protected: false, canRevert: false },
    { id: 'run:HKCU:AmneziaVPN', name: 'AmneziaVPN', command: '"C:\\Program Files\\AmneziaVPN\\AmneziaVPN.exe" --autostart', source: 'run', scope: 'user', publisher: 'AmneziaVPN', enabled: true, protected: true, canRevert: false },
    { id: 'folder:user:Telegram.lnk', name: 'Telegram', command: 'C:\\Users\\Oni\\AppData\\Roaming\\Microsoft\\Windows\\Start Menu\\Programs\\Startup\\Telegram.lnk', source: 'folder', scope: 'user', publisher: null, enabled: true, protected: false, canRevert: false },
    { id: 'task:\\VPN-замок', name: 'VPN-замок', command: '"C:\\Program Files\\VPN-Lock\\VPN-Lock.exe"', source: 'task', scope: 'machine', publisher: null, enabled: true, protected: true, canRevert: false },
    { id: 'task:\\GoogleUpdateTaskMachineUA', name: 'GoogleUpdateTaskMachineUA', command: '"C:\\Program Files (x86)\\Google\\Update\\GoogleUpdate.exe" /ua', source: 'task', scope: 'machine', publisher: 'Google LLC', enabled: true, protected: false, canRevert: false },
  ];
  services = [
    { name: 'gupdate', title: 'Служба Google Update', description: 'Поддерживает программы Google в актуальном состоянии.', publisher: 'Google LLC', mode: 'automaticDelayed', running: false, protected: false, canRevert: false },
    { name: 'AmneziaVPN-service', title: 'AmneziaVPN-service', description: null, publisher: 'AmneziaVPN', mode: 'automatic', running: true, protected: true, canRevert: false },
    { name: 'ArmouryCrateService', title: 'ARMOURY CRATE Service', description: 'Утилита ASUS для подсветки и вентиляторов.', publisher: 'ASUSTeK COMPUTER INC.', mode: 'automatic', running: true, protected: false, canRevert: false },
  ];
  processes = [
    { name: 'chrome', title: 'chrome', publisher: 'Google LLC', count: 12, memoryBytes: 1.4 * GB, cpu: 2.1, protected: false, windows: false, path: 'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe', inRitual: false, startupId: null },
    { name: 'Discord', title: 'Discord', publisher: 'Discord Inc.', count: 5, memoryBytes: 620 * MB, cpu: 0.6, protected: false, windows: false, path: 'C:\\Users\\Oni\\AppData\\Local\\Discord\\app-1.0\\Discord.exe', inRitual: false, startupId: 'run:HKCU:Discord' },
    { name: 'explorer', title: 'explorer', publisher: 'Microsoft Corporation', count: 1, memoryBytes: 310 * MB, cpu: 0.3, protected: false, windows: true, path: 'C:\\Windows\\explorer.exe', inRitual: false, startupId: null },
    { name: 'AmneziaVPN', title: 'AmneziaVPN', publisher: 'AmneziaVPN', count: 1, memoryBytes: 140 * MB, cpu: 0.1, protected: true, windows: false, path: 'C:\\Program Files\\AmneziaVPN\\AmneziaVPN.exe', inRitual: false, startupId: null },
    { name: 'steamwebhelper', title: 'steamwebhelper', publisher: 'Valve Corporation', count: 6, memoryBytes: 420 * MB, cpu: 0.4, protected: false, windows: false, path: 'C:\\Program Files (x86)\\Steam\\bin\\cef\\cef.win7x64\\steamwebhelper.exe', inRitual: false, startupId: null },
  ];
  junk = [
    { id: 'temp', bytes: 2.3 * GB, files: 4120, needsAdmin: false },
    { id: 'wintemp', bytes: 180 * MB, files: 96, needsAdmin: true },
    { id: 'shaders', bytes: 1.1 * GB, files: 812, needsAdmin: false },
    { id: 'updates', bytes: 3.4 * GB, files: 51, needsAdmin: true },
    { id: 'dumps', bytes: 0, files: 0, needsAdmin: true },
    { id: 'reports', bytes: 42 * MB, files: 17, needsAdmin: true },
    { id: 'recycle', bytes: 760 * MB, files: 33, needsAdmin: false },
  ];
  ritual = active
    ? { programs: [{ name: 'Discord', path: processes[1].path! }], power: true, highPerformance: true,
        active: { startedAt: new Date().toISOString(), previousScheme: '381b4222-f694-41f0-9685-ff5bb260df2e', closed: [{ name: 'Discord', path: processes[1].path! }] } }
    : { programs: [], power: true, active: null, highPerformance: true };
}

export interface CleanMockOptions { ritualActive?: boolean; failLists?: boolean; killFails?: boolean }

const copy = <T>(x: T): T => structuredClone(x);
const refuse = () => { throw new Error('Akuma не трогает защищённые программы'); };

export function cleanInvoke(method: string, params: unknown, o: CleanMockOptions): unknown {
  if (!startup) reset(!!o.ritualActive);
  const p = (params ?? {}) as { id?: string; name?: string; path?: string; ids?: string[]; on?: boolean };
  switch (method) {
    case 'startup.list':
      if (o.failLists) throw new Error('реестр недоступен');
      return copy(startup);
    case 'startup.disable':
    case 'startup.enable': {
      const s = startup!.find(x => x.id === p.id);
      if (!s) throw new Error('Этого элемента автозагрузки больше нет');
      if (s.protected) refuse();
      const on = method === 'startup.enable';
      if (!on && !startupBefore.has(s.id)) startupBefore.set(s.id, s.enabled);
      if (on) startupBefore.delete(s.id);
      Object.assign(s, { enabled: on, canRevert: startupBefore.has(s.id) });
      return copy(s);
    }
    case 'services.list': return copy(services);
    case 'services.manual':
    case 'services.restore': {
      const s = services!.find(x => x.name === p.name)!;
      if (s.protected) refuse();
      if (method === 'services.manual') {
        if (!serviceBefore.has(s.name)) serviceBefore.set(s.name, s.mode);
        s.mode = 'manual';
      } else {
        s.mode = serviceBefore.get(s.name) ?? 'automatic';
        serviceBefore.delete(s.name);
      }
      s.canRevert = serviceBefore.has(s.name);
      return copy(s);
    }
    case 'processes.top': return copy(processes);
    case 'processes.find': return copy(processes!.find(x => x.name.toLowerCase() === p.name?.toLowerCase()) ?? null);
    case 'processes.kill': {
      const i = processes!.findIndex(x => x.name === p.name);
      const g = processes![i];
      if (g.protected) refuse();
      if (g.windows) throw new Error('Это часть Windows — закрывать её не нужно');
      if (!p.path || p.path !== g.path) throw new Error('Путь программы изменился');
      if (o.killFails) return { killed: 0, failed: g.count };
      processes!.splice(i, 1);
      return { killed: g.count, failed: 0 };
    }
    case 'clean.scan': return copy(junk);
    case 'clean.run': {
      let freed = 0, deleted = 0;
      for (const j of junk!) {
        if (!p.ids!.includes(j.id)) continue;
        freed += j.bytes; deleted += j.files;
        j.bytes = 0; j.files = 0;
      }
      return { freed, deleted, skipped: deleted > 0 ? 3 : 0 } satisfies CleanTotal;
    }
    case 'ritual.get': return copy(ritual);
    case 'ritual.add': {
      if (/vpn|happ|zapret/i.test(p.name!)) refuse();
      if (!ritual!.programs.some(x => x.name.toLowerCase() === p.name!.toLowerCase())) ritual!.programs.push({ name: p.name!, path: p.path! });
      processes!.forEach(x => { if (x.name === p.name) x.inRitual = true; });
      return copy(ritual);
    }
    case 'ritual.remove': {
      ritual!.programs = ritual!.programs.filter(x => x.name !== p.name);
      processes!.forEach(x => { if (x.name === p.name) x.inRitual = false; });
      return copy(ritual);
    }
    case 'ritual.setPower': ritual!.power = !!p.on; return copy(ritual);
    case 'ritual.start': {
      if (ritual!.active) throw new Error('Ритуал уже начат');
      const running = ritual!.programs.filter(x => processes!.some(g => g.name === x.name));
      ritual!.active = { startedAt: new Date().toISOString(), previousScheme: ritual!.power ? 'balanced' : null, closed: running };
      return { state: copy(ritual!), closed: running.map(x => x.name), notClosed: [] } satisfies RitualStart;
    }
    case 'ritual.stop': {
      if (!ritual!.active) throw new Error('Ритуал не начат');
      const started = ritual!.active.closed.map(x => x.name);
      ritual!.active = null;
      return { state: copy(ritual!), started, failed: [] } satisfies RitualStop;
    }
  }
  return undefined;
}
