// Mock of the «Драйверы» bridge: a gaming PC with an NVIDIA card, a couple of problems and a VPN adapter.
import type { DeviceView, DriversCheck, DriversInstall, DriversList, DriversState, NvidiaInstall, RestorePoint } from './bridge';

export interface DriversMockOptions {
  graphics?: 'amd' | 'intel';
  notAdmin?: boolean;
  restrictedDrivers?: boolean;
  restorePoint?: 'created' | 'recent' | 'disabled' | 'failed';
  driversOffline?: boolean;
  nvidiaNewer?: boolean;
  /** the NVIDIA download hangs until «Отменить» */
  slowDownload?: boolean;
  /** how an install ended while Akuma was in the tray */
  driversNote?: string;
}

let cancelled = false;
let launched = false;

const dev = (id: string, name: string, cls: string, classTitle: string, provider: string | null, version: string | null,
  date: string | null, age: string, extra: Partial<DeviceView> = {}): DeviceView =>
  ({ id, name, class: cls, classTitle, provider, version, date, age, problem: null, off: false, important: true, protected: false, ...extra });

const DEVICES: DeviceView[] = [
  dev('PCI\\VEN_10DE&DEV_2482', 'NVIDIA GeForce RTX 3070 Ti', 'DISPLAY', 'Видеокарты', 'NVIDIA', '32.0.16.2147', '2026-11-28T00:00:00', 'новый'),
  dev('PCI\\VEN_10EC&DEV_8125', 'Realtek Gaming 2.5GbE Family Controller', 'NET', 'Сеть', 'Realtek', '10.68.815.2023', '2023-08-15T00:00:00', '3 года'),
  dev('ROOT\\NET\\0001', 'AmneziaWG Tunnel', 'NET', 'Сеть', 'WireGuard LLC', '0.14.0.0', '2024-03-01T00:00:00', '2 года', { protected: true }),
  dev('HDAUDIO\\FUNC_01&VEN_10EC', 'Realtek High Definition Audio', 'MEDIA', 'Звук', 'Realtek Semiconductor Corp.', '6.0.9600.1', '2023-09-18T00:00:00', '3 года'),
  dev('ROOT\\MEDIA\\0002', 'Oculus Virtual Audio Device', 'MEDIA', 'Звук', 'Oculus VR, LLC', '1.0.6.0', '2019-04-10T00:00:00', '7 лет',
    { problem: 'Устройство отключено', off: true }),
  dev('USB\\VID_046D&PID_C547', 'Беспроводной приёмник', 'HIDCLASS', 'Устройства ввода', null, null, null, '',
    { problem: 'Драйвер не установлен' }),
  dev('ACPI\\PNP0A08', 'PCI Express Root Complex', 'SYSTEM', 'Системные устройства', 'Microsoft', '10.0.26100.1', '2006-06-21T00:00:00', '20 лет',
    { important: false }),
  dev('ACPI\\PNP0C02', 'Системные ресурсы материнской платы', 'SYSTEM', 'Системные устройства', 'Microsoft', '10.0.26100.1', '2006-06-21T00:00:00', '20 лет',
    { important: false }),
];

const wait = (ms: number) => new Promise(r => setTimeout(r, ms));

export async function driversInvoke(method: string, params: unknown, o: DriversMockOptions,
  emit: (event: string, data: unknown) => void): Promise<unknown> {
  const p = (params ?? {}) as { ids?: string[]; skipRestorePoint?: boolean; id?: string };
  const point = (): RestorePoint => (p.skipRestorePoint ? 'skipped' : o.restorePoint ?? 'created');
  switch (method) {
    case 'drivers.list':
      if (o.graphics) {
        const name = o.graphics === 'amd' ? 'AMD Radeon RX 7800 XT' : 'Intel Arc A770';
        const device = { ...DEVICES[0], name, id: o.graphics, provider: o.graphics, version: '32.0.1' };
        return { devices: [device, ...DEVICES.slice(1)], gpu: { name, vendor: o.graphics, version: device.version }, admin: true } satisfies DriversList;
      }
      return { driversRestricted:o.restrictedDrivers, backgroundLimited:o.restrictedDrivers, devices: structuredClone(DEVICES), gpu: { name: 'NVIDIA GeForce RTX 3070 Ti', version: '621.47', vendor: 'nvidia' }, admin: !o.notAdmin } satisfies DriversList;
    case 'drivers.check': {
      await wait(400);
      if (o.driversOffline)
        return { windowsUpdate: null, windowsUpdateError: 'Нет связи с сервером Windows Update', nvidia: { latest: null, newer: false, error: 'Нет связи с сервером NVIDIA' }, checkedAt: new Date().toISOString() } satisfies DriversCheck;
      return {
        windowsUpdate: [
          { id: 'u-realtek', title: 'Realtek Semiconductor Corp. - Net - 10.70.1023.2024', classTitle: 'Сеть', manufacturer: 'Realtek', date: '2024-10-23T00:00:00', bytes: 2_400_000, deviceName: 'Realtek Gaming 2.5GbE Family Controller', protected: false },
          { id: 'u-wg', title: 'WireGuard LLC - Net - 0.15.0.0', classTitle: 'Сеть', manufacturer: 'WireGuard LLC', date: '2025-01-10T00:00:00', bytes: 900_000, deviceName: 'AmneziaWG Tunnel', protected: true },
        ],
        windowsUpdateError: null,
        nvidia: o.graphics ? null : o.nvidiaNewer
          ? { latest: { version: '625.10', date: '2027-01-14T00:00:00', size: '1.05 GB', url: 'https://us.download.nvidia.com/x.exe' }, newer: true, error: null }
          : { latest: { version: '621.47', date: '2026-12-01T00:00:00', size: '1.04 GB', url: 'https://us.download.nvidia.com/x.exe' }, newer: false, error: null },
        checkedAt: new Date().toISOString(),
      } satisfies DriversCheck;
    }
    case 'drivers.install': {
      if (o.notAdmin) throw new Error('Нужны права администратора');
      const rp = point();
      if (rp === 'disabled' || rp === 'failed') return { restorePoint: rp, installed: 0, failed: 0, reboot: false } satisfies DriversInstall;
      emit('drivers.progress', { source: 'wu', stage: 'download', percent: 0 });
      await wait(200);
      emit('drivers.progress', { source: 'wu', stage: 'install', percent: 100 });
      return { restorePoint: rp, installed: p.ids?.length ?? 0, failed: 0, reboot: true } satisfies DriversInstall;
    }
    case 'drivers.nvidiaInstall': {
      if (o.notAdmin) throw new Error('Нужны права администратора');
      const rp = point();
      if (rp === 'disabled' || rp === 'failed') return { restorePoint: rp, started: false } satisfies NvidiaInstall;
      cancelled = false;
      for (const x of [0, 35, 70, 100]) {
        emit('drivers.progress', { source: 'nvidia', stage: 'download', percent: x });
        await wait(120);
        while (o.slowDownload && !cancelled) await wait(50);
        if (cancelled) throw new Error('Загрузка отменена');
      }
      emit('drivers.progress', { source: 'nvidia', stage: 'verify', percent: 100 });
      launched = true;
      return { restorePoint: rp, started: true } satisfies NvidiaInstall;
    }
    case 'drivers.state':
      return { busy: false, progress: null, launched, reboot: false, note: o.driversNote ?? null, failed: false, at: 1 } satisfies DriversState;
    case 'drivers.cancel':
      cancelled = true;
      return null;
    case 'drivers.properties':
      if (DEVICES.find(d => d.id === p.id)?.protected) throw new Error('Akuma не трогает защищённые программы');
      return null;
  }
  throw new Error(`Неизвестный метод: ${method}`);
}
