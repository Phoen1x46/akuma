import { useCallback, useEffect, useState, type CSSProperties } from 'react';
import { invoke, type CleanId, type CleanItem, type CleanTotal } from '../../bridge';
import { stamp } from '../../components/Stamp';
import { Confirm, bytes, fail, useCountUp } from './common';

const TEXT: Record<CleanId, { title: string; what: string }> = {
  temp: { title: 'Временные файлы', what: 'Остатки установщиков и программ старше суток.' },
  wintemp: { title: 'Временные файлы Windows', what: 'То же самое для самой Windows, тоже старше суток.' },
  shaders: { title: 'Кэш шейдеров', what: 'Игры соберут шейдеры заново — первые минуты возможны рывки. Чистить стоит после обновления драйвера или при графических ошибках.' },
  updates: { title: 'Загрузки Windows Update', what: 'Файлы уже установленных обновлений. Если понадобятся, Windows скачает их снова.' },
  dumps: { title: 'Дампы сбоев', what: 'Снимки памяти после «синих экранов» и вылетов программ.' },
  reports: { title: 'Отчёты об ошибках', what: 'Отчёты, которые Windows собирала для Microsoft.' },
  recycle: { title: 'Корзина', what: 'Всё, что лежит в корзине на всех дисках.' },
};

export function JunkSection() {
  const [items, setItems] = useState<CleanItem[] | null>(null);
  const [picked, setPicked] = useState<Set<CleanId>>(new Set());
  const [ask, setAsk] = useState(false);
  const [busy, setBusy] = useState(false);

  const scan = useCallback((first: boolean) => invoke<CleanItem[]>('clean.scan').then(list => {
    setItems(list);
    if (first) setPicked(new Set(list.filter(x => x.id !== 'shaders').map(x => x.id)));
  }).catch(e => { fail(e); setItems(s => s ?? []); }), []);

  useEffect(() => { scan(true); }, [scan]);

  const total = (items ?? []).filter(x => picked.has(x.id)).reduce((s, x) => s + x.bytes, 0);
  const shown = useCountUp(total);

  if (!items) return <p className="cl-loading">Считаю мусор…</p>;

  const toggle = (id: CleanId, on: boolean) => setPicked(p => {
    const next = new Set(p);
    if (on) next.add(id); else next.delete(id);
    return next;
  });

  const clean = async () => {
    setBusy(true);
    try {
      const r = await invoke<CleanTotal>('clean.run', { ids: [...picked] });
      setAsk(false);
      stamp({ kanji: '浄', title: `Освобождено ${bytes(r.freed)}`, text: r.skipped > 0 ? `Пропущено занятых файлов: ${r.skipped}` : 'Ничего лишнего не осталось.' }, 7000);
      await scan(false);
    } catch (e) {
      setAsk(false);
      fail(e);
    } finally {
      setBusy(false);
    }
  };

  return (
    <section className="cl-section">
      <p className="cl-intro">Сначала Akuma только считает. Удаляется лишь то, что отмечено, и только после подтверждения. Занятые файлы пропускаются.</p>
      <div className="cl-junk-grid">
        {items.map((x, i) => (
          <label key={x.id} className={`card cl-junk chamfer ${picked.has(x.id) ? 'on' : ''}`} data-testid="cl-junk" data-id={x.id}
            style={{ '--i': i } as CSSProperties}>
            <input type="checkbox" checked={picked.has(x.id)} onChange={e => toggle(x.id, e.target.checked)} aria-label={TEXT[x.id].title} />
            <span className="cl-junk-size">{bytes(x.bytes)}</span>
            <b className="cl-name">{TEXT[x.id].title}</b>
            <small className="cl-sub">{TEXT[x.id].what}</small>
            <small className="cl-files">Файлов: {x.files}</small>
          </label>
        ))}
      </div>
      <div className="cl-total chamfer" data-testid="cl-total">
        <span>Можно освободить: <b>{bytes(shown)}</b></span>
        <button type="button" className="btn btn-crimson chamfer" disabled={busy || total === 0} onClick={() => setAsk(true)}>Очистить выбранное</button>
      </div>
      {ask && (
        <Confirm title="Удалить выбранное?" action="Очистить" doing="Удаляю…" busy={busy} onYes={clean} onNo={() => setAsk(false)}>
          <p>Будет удалено примерно {bytes(total)}: {items.filter(x => picked.has(x.id)).map(x => `«${TEXT[x.id].title}»`).join(', ')}.</p>
        </Confirm>
      )}
    </section>
  );
}
