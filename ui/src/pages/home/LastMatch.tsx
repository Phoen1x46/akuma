import { useCallback, useEffect, useState } from 'react';
import { invoke, on, type AutostartView, type GamesStatus, type SessionHeader, type SessionRecord } from '../../bridge';
import { RANK_WORD, RankSeal, formatDate, formatDuration } from '../../components/SessionCard';
import { formatNumber } from '../../components/Stat';
import { stamp } from '../../components/Stamp';
import { useLive } from '../../hooks/useLive';
import type { TabId } from '../../tabs';
import { causeOf } from '../causes';
import { askSession } from '../openSession';

const plural = (n: number, one: string, few: string, many: string) =>
  `${n} ${n % 10 === 1 && n % 100 !== 11 ? one : n % 10 >= 2 && n % 10 <= 4 && (n % 100 < 12 || n % 100 > 14) ? few : many}`;

const lower = (s: string) => s[0].toLowerCase() + s.slice(1); // «процесс Windows» keeps its capital

/** Is Akuma ready to record, and will it be there next time? */
export function RecordStatus() {
  const live = useLive();
  const [status, setStatus] = useState<GamesStatus | null>(null);
  const [auto, setAuto] = useState<AutostartView | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    invoke<GamesStatus>('games.status').then(setStatus).catch(() => {});
    invoke<AutostartView>('app.autostart').then(setAuto).catch(() => {});
  }, []);

  const enable = async () => {
    setBusy(true);
    try {
      setAuto(await invoke<AutostartView>('app.setAutostart', { on: true }));
      stamp({ kanji: '起', title: 'Автозапуск включён', text: 'Akuma будет ждать игру в трее после входа в Windows.' });
    } catch (e) {
      stamp({ kanji: '誤', title: 'Не получилось', text: e instanceof Error ? e.message : String(e) }, 7000);
    } finally { setBusy(false); }
  };

  const off = !!status?.adminMissing;
  return (
    <div className="rec-status chamfer" data-testid="rec-status" data-state={live ? 'live' : off ? 'off' : 'ready'}>
      <i className={live ? 'rec-dot' : 'rec-lamp'} aria-hidden="true" />
      <span className="rec-text">
        <b>{live ? `Идёт запись: ${live.game}` : off ? 'Запись недоступна' : 'Запись готова'}</b>
        <small>
          {live ? `${formatNumber(live.fps, 0)} FPS · ${formatDuration(live.seconds)}`
            : off ? 'Akuma запущена без прав администратора: закрой её в трее и запусти снова.'
            : auto && !auto.on && !auto.problem ? 'Но Akuma не запускается вместе с Windows: забудешь открыть её — игра не запишется.'
            : 'Просто запусти игру: Akuma запишет её сама.'}
        </small>
      </span>
      {!live && auto && !auto.on && !auto.problem && (
        <button type="button" className="btn btn-crimson chamfer" disabled={busy} onClick={enable}>Включить автозапуск</button>
      )}
    </div>
  );
}

/** The latest recorded match: how it went and what got in the way most often. */
export function LastMatch({ go }: { go: (tab: TabId) => void }) {
  const [last, setLast] = useState<SessionHeader | null | undefined>(undefined);
  const [record, setRecord] = useState<SessionRecord | null>(null);
  const [failed, setFailed] = useState(false);

  const load = useCallback(() => {
    invoke<SessionHeader[]>('games.list').then(async rows => {
      const first = rows[0] ?? null;
      setFailed(false);
      setLast(first);
      setRecord(first && await invoke<SessionRecord | null>('games.get', { id: first.id }).catch(() => null));
    }).catch(() => setFailed(true));
  }, []);
  useEffect(() => {
    load();
    return on('game.ended', load);
  }, [load]);

  if (failed) return <section className="card chamfer last-match"><h3 className="card-title">Последний матч</h3><p className="last-none">Не удалось прочитать историю игр.</p></section>;
  if (last === undefined) return <section className="card chamfer last-match" aria-busy="true" />;
  if (last === null) return (
    <section className="card chamfer last-match" data-testid="last-match">
      <h3 className="card-title">Последний матч</h3>
      <p className="last-none">Пока ни одной записи. Сыграй дольше минуты — здесь появятся FPS и причины просадок.</p>
    </section>
  );

  const dips = record?.id === last.id ? record.dips ?? [] : null;
  const counts = new Map<string, number>();
  dips?.forEach(d => counts.set(d.cause, (counts.get(d.cause) ?? 0) + 1));
  const top = [...counts].sort((a, b) => b[1] - a[1])[0];

  return (
    <section className="card chamfer last-match" data-testid="last-match">
      <RankSeal rank={last.rank} />
      <div className="last-head">
        <span className="last-when">Последний матч · {formatDate(last.start)} · {formatDuration(last.seconds)}</span>
        <h3 className="last-game" title={last.game}>{last.game}</h3>
      </div>
      <div className="last-stats">
        <span><b>{formatNumber(last.avgFps, 0)}</b><small>FPS</small></span>
        <span><b>{formatNumber(last.low1Fps, 0)}</b><small>1 % low</small></span>
        <span><b>{last.smoothness}</b><small>плавность</small></span>
      </div>
      <p className="last-why">
        {dips === null ? RANK_WORD[last.rank]
          : dips.length === 0 ? 'Просадок не было — кадры шли ровно.'
          : <><b>{plural(dips.length, 'просадка', 'просадки', 'просадок')}.</b> Чаще всего: {lower(causeOf(top[0]).what)}.</>}
      </p>
      <button type="button" className="btn btn-crimson chamfer" onClick={() => { askSession(last.id); go('games'); }}>Открыть разбор</button>
    </section>
  );
}
