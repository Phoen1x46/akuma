import { useEffect, useMemo, useState } from 'react';
import { invoke, type ProcessItem, type RitualView, type SessionRecord } from '../bridge';
import { RANK_WORD, RankSeal, formatDate, formatDuration } from '../components/SessionCard';
import { SessionCompare } from './SessionCompare';
import { SessionControls } from './SessionControls';
import { SessionChart } from '../components/SessionChart';
import { stamp } from '../components/Stamp';
import { formatNumber } from '../components/Stat';
import { useDark } from '../secret/useSecret';
import { causeOf, dipText } from './causes';

const pad = (n: number) => String(n).padStart(2, '0');
const clock = (startIso: string, atS: number) => {
  const d = new Date(new Date(startIso).getTime() + atS * 1000);
  return `${pad(d.getHours())}:${pad(d.getMinutes())}`;
};
const hasData = (v: (number | null)[]) => v.some(x => x != null);

function Lock() {
  return (
    <svg width="13" height="13" viewBox="0 0 16 16" aria-hidden="true">
      <path d="M4 7V5a4 4 0 0 1 8 0v2h1v8H3V7h1Zm2 0h4V5a2 2 0 0 0-4 0v2Z" fill="currentColor" />
    </svg>
  );
}

function BackgroundRule({name}: {name: string}) {
  const [item, setItem] = useState<ProcessItem>();
  const [note, setNote] = useState('');
  const [busy, setBusy] = useState(false);

  async function change() {
    setBusy(true);
    setNote('');
    try {
      if (!item) {
        const match = await invoke<ProcessItem | null>('processes.find', { name });
        if (!match) setNote('Сейчас эта программа не запущена. Открой её и проверь снова.');
        else if (!match.path) setNote('Не удалось определить единый путь к программе. Ритуал её не закроет.');
        else if (match.protected || match.windows) setNote('Программа защищена. Ритуал её не закроет.');
        else if (match.inRitual) {
          const state = await invoke<RitualView>('ritual.get');
          if (state.programs.some(p => p.name.toLowerCase() === name.toLowerCase() && p.path.toLowerCase() === match.path?.toLowerCase())) setItem(match);
          else setNote('Путь изменился. Проверь список в «Фон и очистка».');
        } else setItem(match);
        return;
      }
      const result = await invoke<RitualView>(item.inRitual ? 'ritual.remove' : 'ritual.add',
        item.inRitual ? {name: item.name} : {name: item.name, path: item.path});
      const entry = result.programs.find(p => p.name.toLowerCase() === item.name.toLowerCase());
      if (entry && entry.path.toLowerCase() !== item.path?.toLowerCase()) {
        setItem(undefined);
        setNote('В ритуале уже есть одноимённая программа из другой папки. Проверь список в «Фон и очистка».');
        return;
      }
      setItem({...item, inRitual: !!entry});
      setNote(entry ? 'Добавлено. Сейчас программа продолжает работать.' : 'Убрано из ритуала.');
    } catch {
      setNote('Не удалось изменить список. Проверь защиту программы и повтори попытку.');
    } finally { setBusy(false); }
  }

  return <div className="sv-rule">
    {item && <small>{item.path}<br/>При ручном запуске ритуала в «Фон и очистка» программа закроется для любой игры. Сохрани работу заранее.</small>}
    <button className="btn btn-ghost" disabled={busy} onClick={change}>
      {busy ? 'Проверяю…' : !item ? 'Проверить для ритуала' : item.inRitual ? 'Убрать из ритуала' : 'Добавить в ритуал'}
    </button>
    {note && <small role="status">{note}</small>}
  </div>;
}

function Tile({ label, value, unit, digits = 0 }: { label: string; value: number | null; unit?: string; digits?: number }) {
  return (
    <div className="sv-tile">
      <span className="stat-label">{label}</span>
      <b>{value == null ? '—' : formatNumber(value, digits)}{value != null && unit ? <small>{unit}</small> : null}</b>
    </div>
  );
}

export function SessionView({ id, flip, onBack, onDeleted }: { id: string; flip: boolean; onBack: () => void; onDeleted: () => void }) {
  const [r, setR] = useState<SessionRecord | null | undefined>(undefined);
  const [confirm, setConfirm] = useState(false);
  const [deleting, setDeleting] = useState(false);
  const dark = useDark();

  useEffect(() => {
    let alive = true;
    invoke<SessionRecord | null>('games.get', { id }).then(x => alive && setR(x && complete(x))).catch(() => alive && setR(null));
    return () => { alive = false; };
  }, [id]);

  const dips = useMemo(() => [...(r?.dips ?? [])].sort((a, b) => a.atS - b.atS), [r]);

  const remove = async () => {
    setDeleting(true);
    const ok = await invoke<boolean>('games.delete', { id }).catch(() => false);
    stamp(ok ? { kanji: '消', title: 'Сессия удалена' } : { kanji: '誤', title: 'Не удалось удалить сессию' });
    if (ok) onDeleted(); else setDeleting(false);
  };

  const s = r?.summary;
  return (
    <div className={flip ? 'session-view flip-in' : 'session-view'} data-testid="session-view">
      <div className="sv-bar">
        <button className="btn btn-ghost" onClick={onBack}>← Назад к коллекции</button>
        {r && (confirm ? (
          <div className="sv-confirm chamfer" data-testid="delete-confirm">
            <span>Удалить эту сессию навсегда?</span>
            <button className="btn btn-crimson" disabled={deleting} onClick={remove}>Да, удалить</button>
            <button className="btn btn-ghost" disabled={deleting} onClick={() => setConfirm(false)}>Отмена</button>
          </div>
        ) : (
          <button className="btn btn-ghost sv-delete" onClick={() => setConfirm(true)}>Удалить сессию</button>
        ))}
      </div>

      {r === null && <p className="lead">Сессия не найдена — возможно, её файл удалён.</p>}

      {r && s && (
        <>
          <section className={`sv-hero chamfer-lg smoke rank-${s.rank}`}>
            <RankSeal rank={s.rank} size="lg" />
            <div className="sv-hero-text">
              <div className="sv-when">
                {formatDate(r.start)} · {formatDuration(s.seconds)}
              </div>
              <h2 className="blur-title sv-title" data-text={r.game.toUpperCase()} data-testid="sv-game"><span>{r.game}</span></h2>
              <div className="sv-sub">
                {RANK_WORD[s.rank]} · плавность {s.smoothness} из 100{r.gpuName ? ` · ${r.gpuName}` : ''}
              </div>
            </div>
            <span className="sv-hero-kanji" aria-hidden="true">戦</span>
          </section>

          <div className="sv-stats" data-testid="sv-stats">
            <Tile label="Средний FPS" value={s.avgFps} />
            <Tile label="1 % low" value={s.low1Fps} />
            <Tile label="0,1 % low" value={s.low01Fps || null} />
            <Tile label="Рывков в минуту" value={s.stuttersPerMin} digits={1} />
            {s.gpuBoundPct + s.cpuBoundPct + (s.cappedPct ?? 0) > 0 && (
              <>
                <Tile label="Упор в видеокарту" value={s.gpuBoundPct} unit="%" />
                <Tile label="Упор в процессор" value={s.cpuBoundPct} unit="%" />
                {(s.cappedPct ?? 0) >= 1 && <Tile label="Упор в лимит кадров" value={s.cappedPct!} unit="%" />}
              </>
            )}
          </div>

          <SessionCompare session={r} />

          <section className="card chamfer sv-chart-card">
            <h3 className="card-title">FPS по времени <small>красным — просадки</small></h3>
            <SessionChart values={r.fps} stepS={r.stepS} rgb="179,18,27" unit="" dips={dips} testId="chart-fps" label="График FPS за сессию" />
          </section>

          <div className="sv-charts">
            {hasData(r.worstMs) && (
              <section className="card chamfer">
                <h3 className="card-title">Худший кадр <small>чем ниже, тем ровнее</small></h3>
                <SessionChart values={r.worstMs} stepS={r.stepS} rgb={dark ? '242,240,238' : '14,14,16'} unit="мс" testId="chart-worst" label="График худшего кадра" />
              </section>
            )}
            {hasData(r.gpuTemp) && (
              <section className="card chamfer">
                <h3 className="card-title">Температура видеокарты</h3>
                <SessionChart values={r.gpuTemp} stepS={r.stepS} rgb="224,52,43" unit="°C" testId="chart-temp" label="График температуры видеокарты" />
              </section>
            )}
          </div>

          <div className="sv-columns">
            <section className="card chamfer">
              <h3 className="card-title">Просадки</h3>
              {dips.length === 0 ? (
                <p className="sv-none">Просадок не было — кадры шли ровно.</p>
              ) : (
                <ul className="sv-dips">
                  {dips.map((d, i) => (
                    <li key={i} className="dip" data-testid="dip">
                      <span className="dip-time">{clock(r.start, d.atS)}</span>
                      <span className="dip-kanji" aria-hidden="true">{causeOf(d.cause).kanji}</span>
                      <span className="dip-body">
                        <b>с {formatNumber(d.fromFps, 0)} до {formatNumber(d.toFps, 0)} FPS, {formatNumber(d.seconds, 0)} с — {dipText(d.cause, d.culprit, { dips: dips.filter(x => x.culprit === d.culprit).length, total: dips.length })}</b>
                        <small>{causeOf(d.cause).fix}</small>
                      </span>
                    </li>
                  ))}
                </ul>
              )}
            </section>

            <div className="sv-side">
              <SessionControls session={r} />
              <section className="card card-crimson chamfer-lg smoke sv-fix">
                <h3 className="card-title">Что исправить</h3>
                {r.advice.length === 0 ? (
                  <p className="sv-none">Исправлять нечего — игра идёт как надо.</p>
                ) : (
                  <ol className="sv-advice">
                    {r.advice.slice(0, 3).map(code => (
                      <li key={code} data-testid="advice">
                        <span className="advice-kanji" aria-hidden="true">{causeOf(code).kanji}</span>
                        <span><b>{causeOf(code).what}</b><small>{causeOf(code).fix}</small></span>
                      </li>
                    ))}
                  </ol>
                )}
              </section>

              <section className="card chamfer">
                <h3 className="card-title">Фоновые виновники</h3>
                {r.culprits.length === 0 ? (
                  <p className="sv-none">Фоновые программы не мешали.</p>
                ) : (
                  <ul className="sv-culprits">
                    {r.culprits.map(c => (
                      <li key={c.name} data-testid="culprit" className={c.protected ? 'protected' : undefined}>
                        <span className="culprit-head">
                          <b>{c.name}</b>
                          {c.protected && <span className="culprit-lock"><Lock /> Защищено</span>}
                        </span>
                        <small>
                          в среднем {formatNumber(c.avgCpuPct, 1)} % процессора, пик {formatNumber(c.peakCpuPct, 0)} %
                        </small>
                        <small className="culprit-hint">
                          {c.protected
                            ? 'Во время записи для программы действовала защита.'
                            : c.system ? 'Это часть Windows — закрывать её не нужно.' : causeOf('background').fix}
                        </small>
                        {!c.system && !c.protected && <BackgroundRule name={c.name} />}
                      </li>
                    ))}
                  </ul>
                )}
              </section>
            </div>
          </div>
        </>
      )}
    </div>
  );
}

/** A session file from an older or newer Akuma may lack some lists: show what is there instead of failing. */
function complete(r: SessionRecord): SessionRecord {
  return {
    ...r,
    fps: r.fps ?? [], worstMs: r.worstMs ?? [], cpu: r.cpu ?? [], gpu: r.gpu ?? [], gpuTemp: r.gpuTemp ?? [],
    dips: r.dips ?? [], culprits: r.culprits ?? [], advice: r.advice ?? [],
  };
}
