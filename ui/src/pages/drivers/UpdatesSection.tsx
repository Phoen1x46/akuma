import { useState } from 'react';
import type { UpdateView } from '../../bridge';
import { Locked, Row, bytes } from '../clean/common';
import { day } from './day';

export function UpdatesSection({ updates, error, admin, busy, onInstall }: {
  updates: UpdateView[] | null; error: string | null; admin: boolean; busy: boolean; onInstall: (ids: string[]) => void;
}) {
  const [picked, setPicked] = useState<Set<string>>(new Set());
  const shown = updates ?? [];
  const ids = [...picked].filter(id => shown.some(u => u.id === id));

  const pick = (id: string, on: boolean) => setPicked(p => {
    const next = new Set(p);
    if (on) next.add(id); else next.delete(id);
    return next;
  });

  return (
    <section className="drv-section" data-testid="drv-updates" aria-labelledby="drv-wu-title">
      <h2 className="cl-group" id="drv-wu-title">Обновления Windows Update</h2>
      {error ? <p className="cl-empty drv-error">{error}</p>
        : shown.length === 0 ? <p className="cl-empty">Windows Update не предлагает новых драйверов для этого ПК.</p>
        : (
          <>
            <div className="cl-list">
              {shown.map((u, i) => (
                <Row key={u.id} index={i} className="drv-update">
                  <label className="drv-pick" data-testid="drv-update">
                    {u.protected ? <span className="drv-pick-gap" /> : (
                      <input type="checkbox" checked={picked.has(u.id)} disabled={busy} onChange={e => pick(u.id, e.target.checked)} />
                    )}
                    <span className="cl-main">
                      <span className="cl-name">{u.title}</span>
                      <span className="cl-sub">
                        {[u.deviceName ? `для «${u.deviceName}»` : u.classTitle, day(u.date), u.bytes > 0 ? bytes(u.bytes) : ''].filter(Boolean).join(' · ')}
                      </span>
                    </span>
                    {u.protected && <Locked />}
                  </label>
                </Row>
              ))}
            </div>
            <div className="drv-install-bar">
              <span>Перед установкой Akuma создаст точку восстановления Windows.</span>
              <button type="button" className="btn btn-crimson chamfer" disabled={!admin || busy || ids.length === 0}
                title={admin ? undefined : 'Нужны права администратора'} onClick={() => onInstall(ids)}>
                Установить выбранные ({ids.length})
              </button>
            </div>
          </>
        )}
    </section>
  );
}
