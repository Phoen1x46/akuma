import { useEffect, useState } from 'react';
import { invoke, type ServiceItem, type StartMode } from '../../bridge';
import { Locked, Row, fail } from './common';

const MODE: Record<StartMode, string> = {
  automatic: 'Автоматически',
  automaticDelayed: 'Автоматически (с задержкой)',
  manual: 'Вручную',
  disabled: 'Отключена',
};

export function ServicesSection() {
  const [items, setItems] = useState<ServiceItem[] | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    invoke<ServiceItem[]>('services.list').then(setItems).catch(e => setError(e instanceof Error ? e.message : String(e)));
  }, []);

  if (error) return <p className="cl-empty" data-testid="cl-error">Не удалось прочитать службы: {error}</p>;
  if (!items) return <p className="cl-loading">Ищу службы других программ…</p>;

  const act = async (s: ServiceItem, method: 'services.manual' | 'services.restore') => {
    setBusy(true);
    try {
      const v = await invoke<ServiceItem>(method, { name: s.name });
      setItems(list => list && list.map(x => (x.name === v.name ? v : x)));
    } catch (e) {
      fail(e);
    } finally {
      setBusy(false);
    }
  };

  return (
    <section className="cl-section">
      <p className="cl-intro">
        Службы других программ, которые стартуют вместе с Windows. «Вручную» — служба запустится, только когда понадобится
        своей программе. Заработает после перезагрузки. Если служба нужна устройству (вентиляторы, подсветка, звук),
        оно может перестать работать — тогда нажми «Вернуть». Остановка службы обновления может прервать установку драйвера.
      </p>
      {items.length === 0 && <p className="cl-empty">Сторонних служб с автозапуском нет — чисто.</p>}
      <div className="cl-list">
        {items.map((s, i) => {
          const auto = s.mode === 'automatic' || s.mode === 'automaticDelayed';
          return (
            <Row key={s.name} index={i} dim={!auto}>
              <div className="cl-main">
                <b className="cl-name">{s.title}</b>
                <small className="cl-sub">{[s.publisher, s.running ? 'работает сейчас' : 'не запущена'].filter(Boolean).join(' · ')}</small>
                {s.description && <small className="cl-path">{s.description}</small>}
              </div>
              <span key={s.mode} className={`cl-state ${auto ? 'on' : ''}`} data-testid="cl-state">{MODE[s.mode]}</span>
              <div className="cl-actions">
                {s.protected && !s.canRevert ? <Locked /> : (
                  <>
                    {auto && !s.protected && (
                      <button type="button" className="btn btn-crimson chamfer" disabled={busy} onClick={() => act(s, 'services.manual')}>
                        Запускать вручную
                      </button>
                    )}
                    {(s.canRevert || !auto) && (
                      <button type="button" className="btn btn-ghost chamfer" disabled={busy} onClick={() => act(s, 'services.restore')}>
                        Вернуть
                      </button>
                    )}
                  </>
                )}
              </div>
            </Row>
          );
        })}
      </div>
    </section>
  );
}
