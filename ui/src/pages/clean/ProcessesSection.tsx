import { useCallback, useEffect, useRef, useState, type CSSProperties } from 'react';
import { invoke, type ProcessItem, type StartupItem } from '../../bridge';
import { stamp } from '../../components/Stamp';
import { Confirm, Locked, Row, bytes, fail } from './common';

const POLL_MS = 5000;

export function ProcessesSection() {
  const [items, setItems] = useState<ProcessItem[] | null>(null);
  const [busy, setBusy] = useState(false);
  const [kill, setKill] = useState<ProcessItem | null>(null);
  const [failed, setFailed] = useState(false);

  // an answer to a question asked before the last action would bring the closed program back for a moment
  const asked = useRef(0);
  const load = useCallback(() => {
    const n = ++asked.current;
    return invoke<ProcessItem[]>('processes.top').then(list => { if (n === asked.current) { setItems(list); setFailed(false); } }).catch(() => setFailed(true));
  }, []);

  // polled only while this section is open
  useEffect(() => {
    load();
    const t = window.setInterval(load, POLL_MS);
    return () => window.clearInterval(t);
  }, [load]);

  if (!items) return <p className="cl-loading">{failed ? 'Не удалось прочитать список процессов. Пробую снова…' : 'Измеряю, кто ест память и процессор…'}</p>;

  const patch = (name: string, p: Partial<ProcessItem>) => setItems(list => list && list.map(x => (x.name === name ? { ...x, ...p } : x)));

  const run = async (work: () => Promise<void>) => {
    setBusy(true);
    asked.current++;
    try { await work(); } catch (e) { fail(e); } finally { asked.current++; setBusy(false); }
  };

  const doKill = (g: ProcessItem) => run(async () => {
    const r = await invoke<{ killed: number; failed: number }>('processes.kill', { name: g.name, path: g.path });
    setKill(null);
    if (r.killed === 0) {
      stamp({ kanji: '誤', title: `«${g.title}» не закрылась`, text: 'Windows не дала завершить её процессы.' });
      return;
    }
    if (r.failed > 0) await load(); // some processes are still there: show the real numbers
    else setItems(list => list && list.filter(x => x.name !== g.name));
    stamp({ kanji: '斬', title: `«${g.title}» завершена`, text: r.failed > 0 ? `Не удалось закрыть процессов: ${r.failed}` : undefined });
  });

  const unstartup = (g: ProcessItem) => run(async () => {
    await invoke<StartupItem>('startup.disable', { id: g.startupId });
    patch(g.name, { startupId: null });
    stamp({ kanji: '浄', title: `«${g.title}» убран из автозагрузки`, text: 'Вернуть можно в «Автозагрузке».' });
  });

  const ritual = (g: ProcessItem) => run(async () => {
    await invoke(g.inRitual ? 'ritual.remove' : 'ritual.add', g.inRitual ? { name: g.name } : { name: g.name, path: g.path });
    patch(g.name, { inRitual: !g.inRitual });
  });

  const heaviest = Math.max(1, ...items.map(g => g.memoryBytes));

  return (
    <section className="cl-section">
      <p className="cl-intro">
        Здесь показана собственная оперативная память программ. Знак ≈ означает, что в оценку могла войти общая память. «Завершить» закрывает все их процессы сразу, «В ритуал» — программа будет
        закрываться перед игрой одной кнопкой.
      </p>
      <div className="cl-list">
        {items.map((g, i) => (
          <Row key={g.name} index={i} className="cl-proc">
            <div className="cl-main">
              <b className="cl-name">{g.title}{g.count > 1 && <span className="cl-count">×{g.count}</span>}</b>
              <small className="cl-sub">{g.publisher ?? g.path ?? ''}</small>
              <div className="cl-meter" aria-hidden="true"><span style={{ '--w': g.memoryBytes / heaviest } as CSSProperties} /></div>
            </div>
            <div className="cl-nums">
              <b>{g.estimated ? '≈ ' : ''}{bytes(g.memoryBytes)}</b>
              <small>{g.cpu.toFixed(1).replace('.', ',')} % ЦП</small>
            </div>
            <div className="cl-actions">
              {g.protected ? <Locked /> : g.windows ? (
                <small className="cl-windows">{g.name.toLowerCase() === 'msedgewebview2' ? 'Общий движок приложений, включая Akuma. Для экономии памяти спрячь Akuma в трей.' : 'Это часть Windows — закрывать её не нужно'}</small>
              ) : !g.path ? (
                <small className="cl-windows">Не удалось определить единый путь к программе. Закрой её вручную.</small>
              ) : (
                <>
                  <button type="button" className="btn btn-crimson chamfer" disabled={busy} onClick={() => setKill(g)}>Завершить</button>
                  {g.startupId && (
                    <button type="button" className="btn btn-ghost chamfer" disabled={busy} onClick={() => unstartup(g)}>Убрать из автозагрузки</button>
                  )}
                  {g.path && (
                    <button type="button" className={`btn chamfer ${g.inRitual ? 'btn-white cl-in-ritual' : 'btn-ghost'}`} disabled={busy} onClick={() => ritual(g)}>
                      {g.inRitual ? 'Из ритуала' : 'В ритуал'}
                    </button>
                  )}
                </>
              )}
            </div>
          </Row>
        ))}
      </div>
      {kill && (
        <Confirm title={`Завершить «${kill.title}»?`} action="Завершить" doing="Завершаю…" busy={busy} onYes={() => doKill(kill)} onNo={() => setKill(null)}>
          <small style={{overflowWrap:"anywhere"}}>{kill.path}</small>
          <p>Все процессы «{kill.title}» ({kill.count}) будут закрыты. Несохранённое в этой программе пропадёт.</p>
          <small>Загрузка или установка драйвера через эту программу может прерваться. Дождись завершения установки.</small>
        </Confirm>
      )}
    </section>
  );
}
