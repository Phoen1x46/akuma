import type { CSSProperties } from 'react';
import type { SealView } from '../../bridge';

const MONTHS = ['января', 'февраля', 'марта', 'апреля', 'мая', 'июня', 'июля', 'августа', 'сентября', 'октября', 'ноября', 'декабря'];
const day = (iso: string) => { const d = new Date(iso); return `${d.getDate()} ${MONTHS[d.getMonth()]}`; };

/** Hanko seals: earned ones are red stamps with the date, the rest are faint outlines with what earns them. */
export function Seals({ seals }: { seals: SealView[] }) {
  const earned = seals.filter(s => s.at).length;
  return (
    <section className="seals" data-testid="seals">
      <div className="seals-head" data-stagger>
        <h2 className="blur-title seals-title" data-text="ПЕЧАТИ"><span>ПЕЧАТИ</span></h2>
        <p className="lead">Получено <b>{earned} из {seals.length}</b>. Печать остаётся навсегда.</p>
      </div>
      <div className="seals-grid">
        {seals.map((s, i) => (
          <div key={s.id} className={`seal ${s.at ? 'earned' : ''}`} data-testid="seal" style={{ '--i': i } as CSSProperties}>
            <span className="seal-stamp" aria-hidden="true">{s.kanji}</span>
            <b>{s.title}</b>
            <small>{s.at ? `получена ${day(s.at)}` : s.text}</small>
          </div>
        ))}
      </div>
    </section>
  );
}
