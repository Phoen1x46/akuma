import type { CSSProperties, PointerEvent } from 'react';
import type { Rank, SessionHeader } from '../bridge';
import { formatNumber } from './Stat';

const MONTHS = ['янв', 'фев', 'мар', 'апр', 'мая', 'июн', 'июл', 'авг', 'сен', 'окт', 'ноя', 'дек'];
const pad = (n: number) => String(n).padStart(2, '0');

/** «8 дек, 18:36»; the year only when it is another one */
export function formatDate(iso: string): string {
  const d = new Date(iso);
  const year = d.getFullYear() === new Date().getFullYear() ? '' : ` ${d.getFullYear()}`;
  return `${d.getDate()} ${MONTHS[d.getMonth()]}${year}, ${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

/** «1 ч 14 мин», «38 мин», «45 с» */
export function formatDuration(seconds: number): string {
  if (seconds < 60) return `${Math.round(seconds)} с`;
  const minutes = Math.round(seconds / 60);
  const h = Math.floor(minutes / 60);
  return h > 0 ? `${h} ч ${minutes % 60} мин` : `${minutes} мин`;
}

/** What each rank says about the session, in one word. */
export const RANK_WORD: Record<Rank, string> = {
  S: 'Безупречно',
  A: 'Отлично',
  B: 'Хорошо',
  C: 'С рывками',
  D: 'Тяжело',
};

/** The rank letter in a hanko seal. */
export function RankSeal({ rank, size = 'md' }: { rank: Rank; size?: 'md' | 'lg' }) {
  return (
    <span className={`rank-seal rank-seal-${size}`} data-rank={rank} aria-label={`Ранг ${rank}`}>
      {rank}
    </span>
  );
}

/** Rank S cards catch the light where the pointer is (holo foil); the others just lift. */
function moveFoil(e: PointerEvent<HTMLButtonElement>) {
  const r = e.currentTarget.getBoundingClientRect();
  e.currentTarget.style.setProperty('--mx', `${((e.clientX - r.left) / r.width) * 100}%`);
  e.currentTarget.style.setProperty('--my', `${((e.clientY - r.top) / r.height) * 100}%`);
}

export function SessionCard({ s, index, flipping, onOpen }: {
  s: SessionHeader; index: number; flipping: boolean; onOpen: (id: string) => void;
}) {
  const rare = s.rank === 'S';
  return (
    <button
      type="button"
      className={`session-card chamfer rank-${s.rank}${rare ? ' rare' : ''}${flipping ? ' flipping' : ''}`}
      data-testid="session-card"
      data-rank={s.rank}
      data-stagger
      style={{ '--i': Math.min(index, 8) } as CSSProperties}
      onPointerMove={rare ? moveFoil : undefined}
      onClick={() => onOpen(s.id)}
    >
      <span className="sc-ghost" aria-hidden="true">{s.rank}</span>
      <span className="sc-top">
        <span className="sc-date">{formatDate(s.start)}</span>
      </span>
      <span className="sc-game" title={s.game}>{s.game}</span>
      <span className="sc-duration">{formatDuration(s.seconds)}</span>
      <RankSeal rank={s.rank} />
      <span className="sc-word">{RANK_WORD[s.rank]}</span>
      <span className="sc-stats">
        <span><b>{formatNumber(s.avgFps, 0)}</b><small>FPS</small></span>
        <span><b>{formatNumber(s.low1Fps, 0)}</b><small>1 % low</small></span>
        <span><b>{s.smoothness}</b><small>плавность</small></span>
      </span>
      <span className="sc-meter" aria-hidden="true"><i style={{ width: `${s.smoothness}%` }} /></span>
    </button>
  );
}
