import { useEffect, useState } from 'react';
import { invoke, type RitualStart, type RitualStop, type RitualView } from '../../bridge';
import { stamp } from '../../components/Stamp';
import { Confirm, fail } from './common';

const time = (iso: string) => new Date(iso).toLocaleTimeString('ru-RU', { hour: '2-digit', minute: '2-digit' });

export function RitualSection() {
  const [r, setR] = useState<RitualView | null>(null);
  const [busy, setBusy] = useState(false);
  const [ask, setAsk] = useState(false);

  useEffect(() => {
    invoke<RitualView>('ritual.get').then(setR).catch(fail);
  }, []);

  if (!r) return null;

  const run = async (work: () => Promise<void>) => {
    setBusy(true);
    try {
      await work();
    } catch (e) {
      fail(e);
      // the ritual may have half-started: show what is really on disk
      await invoke<RitualView>('ritual.get').then(setR).catch(() => undefined);
    } finally {
      setBusy(false);
    }
  };

  const start = () => run(async () => {
    setAsk(false);
    const x = await invoke<RitualStart>('ritual.start');
    setR(x.state);
    const parts = [x.closed.length ? `Закрыто: ${x.closed.join(', ')}` : null, x.notClosed.length ? `Не закрылись: ${x.notClosed.join(', ')}` : null];
    stamp({ kanji: '儀', title: 'Ритуал начат', text: parts.filter(Boolean).join('. ') || 'Можно играть.' });
  });

  const stop = () => run(async () => {
    const x = await invoke<RitualStop>('ritual.stop');
    setR(x.state);
    const parts = [x.started.length ? `Снова запущены: ${x.started.join(', ')}` : null, x.failed.length ? `Не запустились: ${x.failed.join(', ')}` : null];
    stamp({ kanji: '儀', title: 'Ритуал снят', text: parts.filter(Boolean).join('. ') || 'Всё как было.' });
  });

  return (
    <section className="cl-section">
      <div className={`cl-ritual card-crimson chamfer-lg smoke ${r.active ? 'active' : ''}`} data-testid="cl-ritual">
        <span className="cl-ritual-seal" aria-hidden="true">儀</span>
        <div className="cl-ritual-body">
          <div className="kicker">Ритуал перед игрой</div>
          {!r.active && <small>Сохрани работу и дождись окончания загрузок. Повторный запуск программы не восстанавливает несохранённые данные.</small>}
          {r.active ? (
            <>
              <h3 className="card-title">Ритуал идёт с {time(r.active.startedAt)}</h3>
              <p>
                {r.active.closed.length ? `Закрыто: ${r.active.closed.map(p => p.name).join(', ')}.` : 'Программы не закрывались.'}
                {r.active.previousScheme ? ' Включён план питания «Высокая производительность».' : ''}
              </p>
              <p>«Снять ритуал» вернёт план питания и снова запустит закрытые программы.</p>
              <button type="button" className="btn btn-white chamfer" disabled={busy} onClick={stop}>Снять ритуал</button>
            </>
          ) : (
            <>
              <h3 className="card-title">Одна кнопка перед игрой</h3>
              <p>Закрывает выбранные фоновые программы и включает быстрый план питания. После игры «Снять ритуал» вернёт план питания и запустит закрытые программы.</p>
              {r.programs.length === 0 ? (
                <p className="cl-ritual-empty">Добавь программы кнопкой «В ритуал» в разделе «Процессы».</p>
              ) : (
                <ul className="cl-ritual-list">
                  {r.programs.map(p => (
                    <li key={p.name}>
                      <span>{p.name}</span>
                      <button type="button" className="cl-x" aria-label={`Убрать ${p.name} из ритуала`} disabled={busy}
                        onClick={() => run(async () => setR(await invoke<RitualView>('ritual.remove', { name: p.name })))}>×</button>
                    </li>
                  ))}
                </ul>
              )}
              {r.highPerformance && (
                <label className="cl-ritual-power">
                  <input type="checkbox" checked={r.power} disabled={busy}
                    onChange={e => run(async () => setR(await invoke<RitualView>('ritual.setPower', { on: e.target.checked })))} />
                  <span>План питания «Высокая производительность» на время игры</span>
                </label>
              )}
              <button type="button" className="btn btn-white chamfer" disabled={busy || (r.programs.length === 0 && !(r.power && r.highPerformance))} onClick={() => r.programs.length ? setAsk(true) : start()}>
                Начать ритуал
              </button>
            </>
          )}
        </div>
      </div>
      {ask && r && (
        <Confirm title="Начать ритуал?" action="Закрыть и начать" busy={busy} onYes={start} onNo={() => setAsk(false)}
          note="Несохранённая работа в этих программах пропадёт. «Снять ритуал» запустит их снова.">
          <p>Akuma закроет: {r.programs.map(p => p.name).join(', ')}.</p>
        </Confirm>
      )}
    </section>
  );
}
