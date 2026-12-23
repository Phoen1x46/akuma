import { useEffect, useState } from 'react';
import { invoke, type StartupItem } from '../../bridge';
import { Locked, Row, fail } from './common';

const SOURCE: Record<StartupItem['source'], string> = { run: 'Реестр', folder: 'Папка автозагрузки', task: 'Планировщик' };

export function StartupSection() {
  const [items, setItems] = useState<StartupItem[] | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    invoke<StartupItem[]>('startup.list').then(setItems).catch(e => setError(e instanceof Error ? e.message : String(e)));
  }, []);

  if (error) return <p className="cl-empty" data-testid="cl-error">Не удалось прочитать автозагрузку: {error}</p>;
  if (!items) return <p className="cl-loading">Смотрю, что запускается вместе с Windows…</p>;

  const toggle = async (s: StartupItem) => {
    setBusy(true);
    try {
      const v = await invoke<StartupItem>(s.enabled ? 'startup.disable' : 'startup.enable', { id: s.id });
      setItems(list => list && list.map(x => (x.id === v.id ? v : x)));
    } catch (e) {
      fail(e);
    } finally {
      setBusy(false);
    }
  };

  const on = items.filter(s => s.enabled);
  const off = items.filter(s => !s.enabled);
  let i = 0;
  const row = (s: StartupItem) => (
    <Row key={s.id} index={i++} dim={!s.enabled}>
      <div className="cl-main">
        <b className="cl-name">{s.name}</b>
        <small className="cl-sub">{[s.publisher, SOURCE[s.source], s.scope === 'machine' ? 'для всех пользователей' : null].filter(Boolean).join(' · ')}</small>
        <small className="cl-path" title={s.command}>{s.command}</small>
      </div>
      <span key={String(s.enabled)} className={`cl-state ${s.enabled ? 'on' : ''}`} data-testid="cl-state">{s.enabled ? 'Включено' : 'Отключено'}</span>
      <div className="cl-actions">
        {s.protected && !(s.canRevert && !s.enabled) ? <Locked /> : (
          <button type="button" className={`btn chamfer ${s.enabled ? 'btn-crimson' : 'btn-ghost'}`} disabled={busy} onClick={() => toggle(s)}>
            {s.enabled ? 'Отключить' : 'Включить'}
          </button>
        )}
      </div>
    </Row>
  );

  return (
    <section className="cl-section">
      <p className="cl-intro">
        «Отключить» — как в Диспетчере задач: программа остаётся установленной, просто не стартует с Windows.
        Вернуть можно в любой момент.
      </p>
      <div className="cl-summary" data-testid="cl-summary">Запускается с Windows: <b>{on.length}</b></div>
      {on.length > 0 && <h3 className="cl-group">Включено</h3>}
      <div className="cl-list">{on.map(row)}</div>
      {off.length > 0 && <h3 className="cl-group">Отключено</h3>}
      <div className="cl-list">{off.map(row)}</div>
    </section>
  );
}
