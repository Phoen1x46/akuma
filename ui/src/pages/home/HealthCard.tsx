import type { CSSProperties } from 'react';
import type { HealthView } from '../../bridge';
import type { TabId } from '../../tabs';
import { useReducedMotion } from '../../hooks/hooks';
import { askSection } from '../clean/CleanPage';
import { useCountUp } from '../clean/common';

const R = 70;
const LEN = 2 * Math.PI * R;

/** PC health: the score in a ring, the verdict, what gets in the way and where to fix it. */
export function HealthCard({ health, error, checking, onCheck, go }: {
  health: HealthView | null; error: string | null; checking: boolean; onCheck: () => void; go: (tab: TabId) => void;
}) {
  const score = health?.score ?? 0;
  const reduced = useReducedMotion();
  const counted = Math.round(useCountUp(score, 900));
  const shown = reduced ? score : counted;
  const level = score >= 85 ? 'good' : score >= 60 ? 'mid' : 'bad';

  return (
    <section className={`health card chamfer-lg level-${health ? level : 'none'}`} data-testid="health" data-stagger>
      <div className="health-ring">
        <svg viewBox="0 0 160 160" aria-hidden="true">
          <circle className="ring-back" cx="80" cy="80" r={R} />
          <circle className="ring-value" cx="80" cy="80" r={R} strokeDasharray={LEN}
            strokeDashoffset={health ? LEN * (1 - shown / 100) : LEN} />
        </svg>
        <div className="health-num">
          {health ? <b data-testid="health-score">{shown}</b> : <b className={error ? '' : 'health-wait'}>{error ? '?' : '…'}</b>}
          <small>из 100</small>
        </div>
      </div>

      <div className="health-body">
        <div className="kicker">Здоровье ПК</div>
        <h2 className="health-verdict">{health ? health.verdict : error ? 'Не удалось осмотреть ПК' : 'Демон осматривает ПК…'}</h2>
        {!health && error && <p className="health-clean" data-testid="health-error">{error}</p>}
        {health && health.unread.length > 0 && (
          <p className="health-clean" data-testid="health-unread">Не удалось проверить {health.unread.join(', ')}: Windows не ответила. Оценка — без этого.</p>
        )}
        {health && health.issues.length === 0 && health.unread.length === 0 && (
          <p className="health-clean">Мешать нечему: драйверы, диск, автозагрузка, твики и последние игры в порядке.</p>
        )}
        {health && health.issues.length > 0 && (
          <ul className="health-issues">
            {health.issues.map((i, n) => (
              <li key={i.key} className="health-issue" data-testid="health-issue" style={{ '--i': n } as CSSProperties}>
                <span className="health-penalty">{i.penalty > 0 ? `−${i.penalty}` : 'совет'}</span>
                <span className="health-what">
                  <b>{i.title}</b>
                  <small>{i.text}</small>
                </span>
                <button type="button" className="btn btn-crimson chamfer" onClick={() => { if (i.tab === 'clean') askSection(i.key === 'startup' ? 'startup' : 'junk'); go(i.tab as TabId); }}>{i.penalty > 0 ? 'Исправить' : 'Посмотреть'}</button>
              </li>
            ))}
          </ul>
        )}
        <div className="health-foot">
          <button type="button" className="btn btn-ghost chamfer" disabled={checking} onClick={onCheck}>{checking ? 'Проверяю…' : 'Проверить снова'}</button>
          {health && (
            <small>Проверено в {new Date(health.checkedAt).toLocaleTimeString('ru-RU', { hour: '2-digit', minute: '2-digit' })}.
              «Исправить» только открывает нужный раздел — сама Akuma ничего не меняет.</small>
          )}
        </div>
      </div>
    </section>
  );
}
