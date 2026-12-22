import { useEffect, useState } from 'react';
import { invoke, type SessionHeader, type SessionRecord } from '../bridge';
import { formatDate, formatDuration } from '../components/SessionCard';
import { formatNumber } from '../components/Stat';

interface Metric { label: string; of: (r: SessionRecord) => number | null; digits: number; /** true: a higher number is better */ up: boolean; unit?: string }

const perHour = (r: SessionRecord) => r.dips && r.summary.seconds > 0 ? (r.dips.length * 3600) / r.summary.seconds : null;
const peak = (r: SessionRecord) => {
  const t = (r.gpuTemp ?? []).filter((x): x is number => x != null);
  return t.length ? Math.max(...t) : null;
};
const METRICS: Metric[] = [
  { label: 'Средний FPS', of: r => r.summary.avgFps, digits: 0, up: true },
  { label: '1 % low', of: r => r.summary.low1Fps, digits: 0, up: true },
  { label: 'Плавность', of: r => r.summary.smoothness, digits: 0, up: true },
  { label: 'Рывков в минуту', of: r => r.summary.stuttersPerMin, digits: 1, up: false },
  { label: 'Просадок в час', of: perHour, digits: 1, up: false },
  { label: 'Пик температуры видеокарты', of: peak, digits: 0, up: false, unit: ' °C' },
];
/** Two matches are never the same: a difference this small says nothing. */
const NOISE = 0.05;

/** This match next to another one of the same game: did the change help? */
export function SessionCompare({ session }: { session: SessionRecord }) {
  const [others, setOthers] = useState<SessionHeader[]>([]);
  const [id, setId] = useState('');
  const [other, setOther] = useState<SessionRecord | null>(null);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    invoke<SessionHeader[]>('games.list').then(rows => setOthers(rows.filter(s => s.game === session.game && s.id !== session.id))).catch(() => {});
  }, [session.game, session.id]);
  useEffect(() => {
    setOther(null);
    setFailed(false);
    if (!id) return;
    let alive = true;
    invoke<SessionRecord | null>('games.get', { id })
      .then(r => { if (alive) { setOther(r); setFailed(!r); } })
      .catch(() => alive && setFailed(true));
    return () => { alive = false; };
  }, [id]);

  if (others.length === 0) return null;
  const num = (m: Metric, v: number | null) => (v == null ? '—' : formatNumber(v, m.digits) + (m.unit ?? ''));

  return (
    <section className="card chamfer sv-compare" data-testid="compare">
      <div className="cmp-head">
        <h3 className="card-title">Сравнить с другим матчем</h3>
        <select aria-label="Матч для сравнения" value={id} onChange={e => setId(e.target.value)}>
          <option value="">Выбери матч…</option>
          {others.map(s => <option key={s.id} value={s.id}>{formatDate(s.start)} · {formatDuration(s.seconds)} · {formatNumber(s.avgFps, 0)} FPS</option>)}
        </select>
      </div>
      {failed && <p className="sv-none">Не удалось открыть этот матч.</p>}
      {other && (
        <>
          <table className="cmp-table">
            <thead><tr><th scope="col">Показатель</th><th scope="col">{formatDate(other.start)}</th><th scope="col">Этот матч</th><th scope="col">Разница</th></tr></thead>
            <tbody>
              {METRICS.map(m => {
                const [was, now] = [m.of(other), m.of(session)];
                const diff = was == null || now == null ? null : now - was;
                const same = diff == null || Math.abs(diff) <= Math.max(Math.abs(was!) * NOISE, 10 ** -m.digits / 2);
                const word = diff == null ? '—' : same ? 'почти так же' : `${diff > 0 ? '+' : '−'}${formatNumber(Math.abs(diff), m.digits)}`;
                return (
                  <tr key={m.label}>
                    <th scope="row">{m.label}</th><td>{num(m, was)}</td><td>{num(m, now)}</td>
                    <td className={same ? undefined : (diff! > 0) === m.up ? 'cmp-good' : 'cmp-bad'}>
                      {word}{!same && <small>{(diff! > 0) === m.up ? ' лучше' : ' хуже'}</small>}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
          <p className="setting-hint">Карта, режим и настройки графики тоже меняют цифры. Чтобы проверить одну перемену, сравнивай похожие матчи, лучше по два-три.</p>
        </>
      )}
    </section>
  );
}
