import { useEffect, useState } from 'react';
import { createPortal } from 'react-dom';
import { invoke, on, type DriversCheck, type DriversInstall, type DriversList, type DriversProgress, type NvidiaInstall, type RestorePoint } from '../../bridge';
import { PageHeader } from '../../components/PageHeader';
import { stamp } from '../../components/Stamp';
import { fail } from '../clean/common';
import { DevicesSection } from './DevicesSection';
import { GpuCard } from './GpuCard';
import { ProgressBar } from './ProgressBar';
import { UpdatesSection } from './UpdatesSection';
import './drivers.css';

/** What waits for «Установить»: the NVIDIA installer or the picked Windows Update drivers; point is set when Windows refused a restore point. */
type Ask = { kind: 'nvidia' } | { kind: 'wu'; ids: string[] };
type Pending = Ask & { point?: RestorePoint };


export function DriversPage() {
  const [list, setList] = useState<DriversList | null>(null);
  const [check, setCheck] = useState<DriversCheck | null>(null);
  const [checking, setChecking] = useState(false);
  const [busy, setBusy] = useState(false);
  const [progress, setProgress] = useState<DriversProgress | null>(null);
  const [pending, setPending] = useState<Pending | null>(null);
  const [reboot, setReboot] = useState(false);
  const [launched, setLaunched] = useState(false);

  const load = () => invoke<DriversList>('drivers.list').then(setList).catch(fail);
  useEffect(() => { void load(); }, []);
  useEffect(() => on<DriversProgress>('drivers.progress', setProgress), []);

  const runCheck = async () => {
    setChecking(true);
    try { setCheck(await invoke<DriversCheck>('drivers.check')); }
    catch (e) { fail(e); }
    finally { setChecking(false); }
  };

  const pointStamp = (p: RestorePoint) => {
    if (p === 'created') stamp({ kanji: '守', title: 'Точка восстановления создана' });
    if (p === 'recent') stamp({ kanji: '守', title: 'Точка восстановления уже есть за сегодня' });
  };

  const install = async (ask: Ask, skipRestorePoint = false) => {
    setPending(null);
    setBusy(true);
    setProgress(null);
    try {
      if (ask.kind === 'nvidia') {
        const r = await invoke<NvidiaInstall>('drivers.nvidiaInstall', { skipRestorePoint });
        if (!r.started) { setPending({ ...ask, point: r.restorePoint }); return; }
        pointStamp(r.restorePoint);
        setLaunched(true);
        stamp({ kanji: '魂', title: 'Установщик NVIDIA запущен', text: 'Дальше — шаги установщика NVIDIA в его окне' }, 7000);
      } else {
        const r = await invoke<DriversInstall>('drivers.install', { ids: ask.ids, skipRestorePoint });
        if (r.restorePoint === 'disabled' || r.restorePoint === 'failed') { setPending({ ...ask, point: r.restorePoint }); return; }
        pointStamp(r.restorePoint);
        if (r.installed > 0) stamp({ kanji: '印', title: `Установлено драйверов: ${r.installed}` });
        if (r.failed > 0) fail(new Error(`Не установилось: ${r.failed}. Подробности — в журнале Windows Update`));
        if (r.reboot) setReboot(true);
        if (r.failed === 0) setCheck(c => c && { ...c, windowsUpdate: c.windowsUpdate?.filter(u => !ask.ids.includes(u.id)) ?? null });
        else void runCheck();
        void load();
      }
    } catch (e) {
      fail(e);
    } finally {
      setBusy(false);
      setProgress(null);
    }
  };

  const properties = (id: string) => invoke('drivers.properties', { id }).catch(fail);

  if (!list) return <div className="drivers" />;
  const nvidia = check?.nvidia ?? null;

  return (
    <div className="drivers">
      <PageHeader title="Драйверы" kanji="魂" kicker="Душа железа">
        <p className="lead">
          Версии драйверов всех устройств и свежие — <em>только из официальных источников</em>: Windows Update и сайт NVIDIA.
          Akuma ничего не ставит сама — только по твоей кнопке и после точки восстановления.
        </p>
      </PageHeader>

      {(list.driversRestricted || list.backgroundLimited) && (
        <aside className="tw-note chamfer" data-testid="driver-policy">
          <div>
            {list.driversRestricted && <small>Политика Windows исключает драйверы из обычных обновлений. Проверь «Оптимизация → Драйверы через Windows Update».</small>}
            {list.backgroundLimited && <small>Скорость фоновых загрузок Windows ограничена. Если обновление идёт медленно, проверь «Оптимизация → Сеть».</small>}
          </div>
        </aside>
      )}
      {!list.admin && (
        <div className="tw-note chamfer" data-stagger data-testid="drv-admin">
          <span className="tw-note-seal" aria-hidden="true">権</span>
          <span>
            <b>Akuma запущена без прав администратора</b>
            <small>Смотреть и проверять можно, а установка драйверов заблокирована.</small>
          </span>
        </div>
      )}
      {reboot && (
        <div className="tw-note chamfer" data-testid="drv-reboot">
          <span className="tw-note-seal" aria-hidden="true">再</span>
          <span>
            <b>Нужна перезагрузка</b>
            <small>Новый драйвер заработает после перезапуска Windows.</small>
          </span>
        </div>
      )}

      <div className="drv-top" data-stagger>
        <GpuCard gpu={list.gpu} nvidia={nvidia} checked={!!check} admin={list.admin} busy={busy} launched={launched}
          onInstall={() => setPending({ kind: 'nvidia' })} />
        <div className="drv-check">
          <button type="button" className="btn btn-crimson chamfer drv-check-btn" disabled={checking} onClick={runCheck}>
            <span className={checking ? 'drv-seal spin' : 'drv-seal'} aria-hidden="true">探</span>
            Проверить обновления
          </button>
          <small>
            {checking ? 'Спрашиваю Windows Update и NVIDIA — до минуты…'
              : check ? `Проверено в ${new Date(check.checkedAt).toLocaleTimeString('ru-RU', { hour: '2-digit', minute: '2-digit' })}`
              : 'Akuma не проверяет сама: только по этой кнопке'}
          </small>
        </div>
      </div>

      {progress && <ProgressBar progress={progress} onCancel={() => invoke('drivers.cancel').catch(fail)} />}

      {check && (
        <UpdatesSection updates={check.windowsUpdate} error={check.windowsUpdateError} admin={list.admin} busy={busy}
          onInstall={ids => setPending({ kind: 'wu', ids })} />
      )}

      <DevicesSection devices={list.devices} onProperties={properties} />

      {pending && (
        <InstallDialog pending={pending} version={nvidia?.latest?.version} busy={busy}
          onYes={() => install(pending, !!pending.point)} onNo={() => setPending(null)} />
      )}
    </div>
  );
}

function InstallDialog({ pending, version, busy, onYes, onNo }: {
  pending: Pending; version?: string; busy: boolean; onYes: () => void; onNo: () => void;
}) {
  const what = pending.kind === 'nvidia'
    ? `драйвер NVIDIA ${version ?? ''}`.trim()
    : pending.ids.length === 1 ? 'драйвер из Windows Update' : `драйверы из Windows Update (${pending.ids.length})`;
  return createPortal(
    <div className="tw-dialog-back" role="presentation">
      <div className="tw-dialog card chamfer-lg" role="dialog" aria-modal="true" aria-labelledby="drv-dialog-title" data-testid="drv-confirm">
        {pending.point ? (
          <>
            <h3 className="card-title" id="drv-dialog-title">Точку восстановления создать не удалось</h3>
            <p>
              {pending.point === 'disabled'
                ? 'Защита системы выключена на системном диске, поэтому Windows не может сохранить точку.'
                : 'Windows не ответила на просьбу создать точку. Подробности — в error.log.'}
            </p>
            <p className="cl-undo"><span aria-hidden="true">⚠</span> Без точки вернуть прежний драйвер можно только через свойства устройства.</p>
          </>
        ) : (
          <>
            <h3 className="card-title" id="drv-dialog-title">Установить {what}?</h3>
            {pending.kind === 'nvidia'
              ? <p>Akuma скачает установщик с сервера NVIDIA, проверит его подпись и откроет окно установщика — дальше шаги NVIDIA.</p>
              : <p>Windows Update скачает и установит драйвер сама. Это может занять несколько минут.</p>}
            <p>Перед этим Akuma создаст точку восстановления Windows.</p>
            <p className="cl-undo">
              <span aria-hidden="true">⚠</span> Установка драйвера не откатывается кнопкой Akuma: вернуть прежний можно через точку
              восстановления или «Откатить» в свойствах устройства.
            </p>
          </>
        )}
        <div className="tw-dialog-actions">
          <button type="button" className="btn btn-crimson chamfer" disabled={busy} onClick={onYes}>
            {pending.point ? 'Продолжить без точки' : 'Установить'}
          </button>
          <button type="button" className="btn btn-ghost chamfer" onClick={onNo}>Отмена</button>
        </div>
      </div>
    </div>,
    document.body,
  );
}
