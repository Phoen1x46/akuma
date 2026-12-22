import { useState } from 'react';
import type { DeviceView } from '../../bridge';
import { Locked, Row } from '../clean/common';
import { day } from './day';

const microsoft = (d: DeviceView) => !d.provider || /microsoft/i.test(d.provider);

function Device({ d, index, onProperties }: { d: DeviceView; index: number; onProperties: (id: string) => void }) {
  return (
    <Row index={index} className="drv-device">
      <div className="drv-device-in" data-testid="drv-device">
        <span className="cl-main">
          <span className="cl-name">{d.name}</span>
          <span className="cl-sub">
            {d.problem ? <b className={d.off ? undefined : 'drv-problem'}>{d.problem}</b>
              : [d.provider, d.version, day(d.date), d.age].filter(Boolean).join(' · ') || 'Без отдельного драйвера'}
          </span>
        </span>
        <span className="cl-actions">
          {d.protected ? <Locked />
            : d.problem ? <button type="button" className="btn btn-ghost chamfer" onClick={() => onProperties(d.id)}>Свойства устройства</button>
            : !microsoft(d) && (
              <button type="button" className="btn btn-ghost chamfer" title="Откроется окно устройства Windows: кнопка «Откатить» на вкладке «Драйвер»"
                onClick={() => onProperties(d.id)}>
                Вернуть прежний драйвер…
              </button>
            )}
        </span>
      </div>
    </Row>
  );
}

export function DevicesSection({ devices, onProperties }: { devices: DeviceView[]; onProperties: (id: string) => void }) {
  const [all, setAll] = useState(false);
  const problems = devices.filter(d => d.problem && !d.off);
  const off = devices.filter(d => d.off);
  const shown = devices.filter(d => !d.problem && (all || d.important));
  const groups = new Map<string, DeviceView[]>();
  for (const d of shown) groups.set(d.classTitle, [...(groups.get(d.classTitle) ?? []), d]);
  let i = 0;

  return (
    <>
      {problems.length > 0 && (
        <section className="drv-section" data-testid="drv-problems" aria-labelledby="drv-problems-title">
          <h2 className="cl-group drv-problems-title" id="drv-problems-title">Проблемные устройства <span className="cl-count">{problems.length}</span></h2>
          <div className="cl-list">{problems.map((d, n) => <Device key={d.id} d={d} index={n} onProperties={onProperties} />)}</div>
        </section>
      )}

      {off.length > 0 && (
        <details className="drv-section drv-off" data-testid="drv-off">
          <summary className="cl-group">Отключены или не подключены <span className="cl-count">{off.length}</span></summary>
          <p className="setting-hint">Это не ошибка: устройство выключили в Windows или оно сейчас не подключено.</p>
          <div className="cl-list">{off.map((d, n) => <Device key={d.id} d={d} index={n} onProperties={onProperties} />)}</div>
        </details>
      )}

      <section className="drv-section" aria-labelledby="drv-devices-title">
        <div className="drv-devices-head">
          <h2 className="cl-group" id="drv-devices-title">{all ? 'Все устройства' : 'Главное'}</h2>
          <button type="button" className="btn btn-ghost chamfer" onClick={() => setAll(a => !a)}>
            {all ? 'Только главное' : `Показать все (${devices.length})`}
          </button>
        </div>
        {[...groups].map(([title, list]) => (
          <div key={title} className="drv-class">
            <h3 className="drv-class-title">{title} <span className="cl-count">{list.length}</span></h3>
            <div className="cl-list">{list.map(d => <Device key={d.id} d={d} index={i++} onProperties={onProperties} />)}</div>
          </div>
        ))}
      </section>
    </>
  );
}
