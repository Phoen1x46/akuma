import type { DriversCheck, DriversList } from '../../bridge';
import { day } from './day';

/** NVIDIA writes «1.05 GB» */
const size = (s: string) => s.replace('.', ',').replace('GB', 'ГБ').replace('MB', 'МБ');

export function GpuCard({ gpu, nvidia, checked, admin, busy, launched, onInstall }: {
  gpu: DriversList['gpu']; nvidia: DriversCheck['nvidia']; checked: boolean; admin: boolean; busy: boolean;
  launched: boolean; onInstall: () => void;
}) {
  if (!gpu) {
    return <section className="drv-gpu card-crimson chamfer-lg" data-testid="drv-gpu"><p>Видеокарта не найдена.</p></section>;
  }
  const latest = nvidia?.latest;
  return (
    <section className="drv-gpu card-crimson chamfer-lg smoke" data-testid="drv-gpu" aria-label="Видеокарта">
      <span className="drv-gpu-kanji" aria-hidden="true">魂</span>
      <div className="kicker">Видеокарта</div>
      <h2 className="drv-gpu-name">{gpu.name}</h2>
      <div className="drv-gpu-ver">Драйвер <b>{gpu.version ?? '—'}</b></div>

      {gpu.vendor !== 'nvidia' ? (
        <p className="drv-gpu-say">
          Свежий драйвер {gpu.vendor === 'amd' ? 'AMD' : gpu.vendor === 'intel' ? 'Intel' : 'для этой видеокарты'} — на сайте производителя
          или через Windows Update ниже.
        </p>
      ) : !checked ? (
        <p className="drv-gpu-say">Нажми «Проверить обновления» — Akuma спросит сайт NVIDIA.</p>
      ) : nvidia?.error ? (
        <p className="drv-gpu-say">{nvidia.error}</p>
      ) : latest && nvidia?.newer ? (
        <div className="drv-gpu-new">
          <p className="drv-gpu-say">
            Есть {latest.version}{latest.date ? ` от ${day(latest.date)}` : ''}{latest.size ? `, ${size(latest.size)}` : ''}
          </p>
          {launched ? (
            <span className="drv-launched">Установщик NVIDIA запущен — следуй его шагам</span>
          ) : (
            <button type="button" className="btn btn-white chamfer" disabled={!admin || busy} onClick={onInstall}
              title={admin ? undefined : 'Нужны права администратора'}>
              Скачать и установить
            </button>
          )}
        </div>
      ) : latest ? (
        <p className="drv-gpu-say drv-fresh"><span aria-hidden="true">✓</span> Свежий драйвер — новее {latest.version} у NVIDIA нет</p>
      ) : null}

    </section>
  );
}
