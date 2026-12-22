import { useCallback, useEffect, useMemo, useState } from 'react';
import { invoke, on, type GamesStatus, type SessionHeader } from '../bridge';
import { formatClock, useLive } from '../hooks/useLive';
import { OniMask } from '../components/OniMask';
import { PageHeader } from '../components/PageHeader';
import { SessionCard, formatDuration } from '../components/SessionCard';
import { useReducedMotion } from '../hooks/hooks';
import { SessionView } from './SessionView';
import { askedSession, sessionOpened } from './openSession';
import './games.css';

const ALL = '';

export function GamesPage() {
  const [sessions, setSessions] = useState<SessionHeader[] | null>(null);
  const [historyError, setHistoryError] = useState(false);
  const [status, setStatus] = useState<GamesStatus | null>(null);
  const [game, setGame] = useState(ALL);
  const [open, setOpen] = useState<string | null>(askedSession);
  const [flipping, setFlipping] = useState<string | null>(null);
  const live = useLive();
  useEffect(sessionOpened, []);
  const reduced = useReducedMotion();

  const reload = useCallback(() => {
    invoke<SessionHeader[]>('games.list').then(rows => { setHistoryError(false); setSessions(rows); }).catch(() => setHistoryError(true));
    invoke<GamesStatus>('games.status').then(setStatus).catch(() => {});
  }, []);

  useEffect(() => {
    reload();
    return on('game.ended', reload); // a game just finished: its card appears without reopening the tab
  }, [reload]);

  const games = useMemo(() => [...new Set((sessions ?? []).map(s => s.game))].sort((a, b) => a.localeCompare(b, 'ru')), [sessions]);
  useEffect(() => {
    if (sessions && game && !games.includes(game)) setGame(ALL);
  }, [sessions, games, game]);
  const shown = useMemo(() => (sessions ?? []).filter(s => game === ALL || s.game === game), [sessions, game]);
  const total = shown.reduce((sum, s) => sum + s.seconds, 0);

  /** The card turns away (half a flip), then the breakdown turns in: 450 ms in total. */
  const openSession = (id: string) => {
    if (flipping) return;
    const show = () => {
      setFlipping(null);
      setOpen(id);
      document.querySelector('.main')?.scrollTo(0, 0);
    };
    if (reduced) return show();
    setFlipping(id);
    window.setTimeout(show, 225);
  };

  const closeSession = () => {
    setOpen(null);
    document.querySelector('.main')?.scrollTo(0, 0);
  };

  if (open) {
    return (
      <div className="games">
        <SessionView
          key={open}
          id={open}
          flip={!reduced}
          onBack={closeSession}
          onDeleted={() => { closeSession(); reload(); }}
        />
      </div>
    );
  }

  return (
    <div className="games">
      <PageHeader title="Игры" kanji="戦" kicker="Летопись битв">
        <p className="lead">
          Akuma записывает FPS и находит причины просадок. В историю попадают сессии <em>от одной минуты</em>.
        </p>
      </PageHeader>

      {live && (
        <section className="games-live chamfer" aria-label="Текущая сессия">
          <span><i className="rec-dot" aria-hidden="true" /> Идёт запись</span>
          <strong>{live.game}</strong>
          <b>{Math.round(live.fps)} FPS</b>
          <time>{formatClock(live.seconds)}</time>
        </section>
      )}

      {status?.adminMissing && (
        <div className="games-warning chamfer" data-testid="admin-warning" data-stagger>
          <span className="games-warning-seal" aria-hidden="true">権</span>
          <span>
            <b>Запись игр недоступна: Akuma запущена без прав администратора</b>
            <small>Закрой Akuma через значок в трее и запусти снова, согласившись на запрос Windows. Без прав счётчик кадров не видит игру.</small>
          </span>
        </div>
      )}

      {historyError ? <section className="card chamfer" role="alert">
        <p>Не удалось прочитать историю игр. Проверь доступ к папке сессий.</p>
        <button className="btn btn-ghost" onClick={reload}>Повторить</button>
      </section> : sessions === null ? null : sessions.length === 0 ? live ? null : (
        <section className="games-empty card chamfer-lg" data-testid="games-empty" data-stagger>
          <OniMask size={120} className="games-empty-mask" />
          <div>
            <h3 className="card-title">Пока ни одной сессии</h3>
            <p className="lead">Запусти игру — Akuma запишет её сама. Сессии короче минуты не сохраняются.</p>
          </div>
        </section>
      ) : (
        <>
          <div className="games-bar" data-stagger>
            <div className="games-filter" role="group" aria-label="Фильтр по играм">
              {[ALL, ...games].map(g => (
                <button key={g || 'all'} type="button" className={g === game ? 'game-pill on' : 'game-pill'} aria-pressed={g === game} onClick={() => setGame(g)}>
                  {g || 'Все игры'}
                </button>
              ))}
            </div>
            <span className="games-total" data-testid="games-total">
              Сессий: {shown.length} · Наиграно: {formatDuration(total)}
            </span>
          </div>

          <div className="games-grid">
            {shown.map((s, i) => (
              <SessionCard key={s.id} s={s} index={i} flipping={flipping === s.id} onOpen={openSession} />
            ))}
          </div>
        </>
      )}
    </div>
  );
}
