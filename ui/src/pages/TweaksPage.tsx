import { useEffect, useState, type CSSProperties } from 'react';
import { invoke, type ManyResult, type TweakCategory, type TweakView, type TweaksList } from '../bridge';
import { ExpertGate } from '../components/ExpertGate';
import { PageHeader } from '../components/PageHeader';
import { stamp } from '../components/Stamp';
import './tweaks.css';

const CATEGORIES: { id: TweakCategory | ''; label: string }[] = [
  { id: '', label: 'Все' },
  { id: 'games', label: 'Игры' },
  { id: 'system', label: 'Система' },
  { id: 'privacy', label: 'Приватность' },
  { id: 'network', label: 'Сеть' },
  { id: 'services', label: 'Службы' },
];

const RISK = {
  low: { kanji: '低', word: 'низкий' },
  medium: { kanji: '中', word: 'средний' },
  high: { kanji: '高', word: 'высокий' },
} as const;

const STATE: Record<TweakView['state'], string> = {
  applied: 'Включено',
  partial: 'Частично',
  notApplied: 'Не включено',
  unavailable: 'Недоступно на этом ПК',
};

const RESTART: Record<TweakView['restart'], string | null> = {
  none: null,
  signOut: 'После выхода из системы',
  reboot: 'После перезагрузки',
};

type Act = 'apply' | 'revert' | 'reset';

export function TweaksPage({graphics}: {graphics?: {gpu:string; error:string|null}} = {}) {
  const [list, setList] = useState<TweaksList | null>(null);
  const [category, setCategory] = useState<TweakCategory | ''>('');
  const [picked, setPicked] = useState<Set<string>>(new Set());
  const [busy, setBusy] = useState(false);
  const [confirm, setConfirm] = useState<{ ids: string[]; point: string } | null>(null);
  const [expertOpen, setExpertOpen] = useState(false);
  const [restart, setRestart] = useState(false);

  useEffect(() => {
    invoke<TweaksList>('tweaks.list').then(setList).catch(() => stamp({ kanji: '誤', title: 'Не удалось прочитать твики' }));
  }, []);

  if (!list) return <div className="tweaks" />;

  const replace = (views: TweakView[]) => {
    setList(l => l && { ...l, tweaks: l.tweaks.map(t => views.find(v => v.id === t.id) ?? t) });
    // applying, reverting or resetting such a tweak only takes effect after a restart or a new sign-in
    if (views.some(v => v.restart !== 'none')) setRestart(true);
  };

  const say = (e: unknown) => stamp({ kanji: '誤', title: 'Не получилось', text: e instanceof Error ? e.message : String(e) }, 7000);
  // after an error part of a tweak may have changed anyway: the cards are read again from Windows
  const fail = (e: unknown) => {
    say(e);
    invoke<TweaksList>('tweaks.list').then(setList).catch(() => {});
  };

  const runMany = async (ids: string[], skipRestorePoint = false) => {
    setBusy(true);
    try {
      const r = await invoke<ManyResult>('tweaks.applyMany', { ids, skipRestorePoint });
      if (!r.applied) {
        setConfirm({ ids, point: r.restorePoint });
        return;
      }
      if (r.restorePoint === 'created') stamp({ kanji: '守', title: 'Точка восстановления создана' });
      if (r.restorePoint === 'recent') stamp({ kanji: '守', title: 'Точка восстановления уже есть за сегодня' });
      replace(r.applied);
      setPicked(new Set());
      if (r.applied.length > 0) stamp({ kanji: '印', title: `Применено твиков: ${r.applied.length}` });
      r.failed.forEach(f => say(new Error(f.error)));
      if (r.failed.length > 0) invoke<TweaksList>('tweaks.list').then(setList).catch(() => {});
    } catch (e) {
      fail(e);
    } finally {
      setBusy(false);
    }
  };

  const act = async (t: TweakView, what: Act) => {
    if (what === 'apply' && t.expert) return runMany([t.id]);
    setBusy(true);
    try {
      replace([await invoke<TweakView>(`tweaks.${what}`, { id: t.id })]);
    } catch (e) {
      fail(e);
    } finally {
      setBusy(false);
    }
  };

  const pick = (id: string, on: boolean) =>
    setPicked(p => {
      const next = new Set(p);
      if (on) next.add(id); else next.delete(id);
      return next;
    });

  const ordinary = list.tweaks.filter(t => !t.expert && (!graphics || ['gamedvr-off', 'windowed-flip', 'hags-on'].includes(t.id)));
  const shown = ordinary.filter(t => !category || t.category === category);
  const available = ordinary.filter(t => t.state !== 'unavailable');
  const on = available.filter(t => t.state === 'applied').length;
  // where to start: low-risk game settings without a warning that are not on yet
  const starters = graphics || category ? [] : ordinary.filter(t =>
    t.category === 'games' && t.risk === 'low' && !t.warning && (t.state === 'notApplied' || t.state === 'partial') && (list.admin || !t.needsAdmin));
  const experts = graphics ? [] : list.tweaks.filter(t => t.expert);

  const card = (t: TweakView, i: number) => (
    <TweakCard key={t.id} t={t} index={i} admin={list.admin} busy={busy}
      picked={picked.has(t.id)} onPick={t.expert ? undefined : pick} onAct={act} />
  );

  return (
    <div className="tweaks">
      {graphics ? <PageHeader title="Графика" kanji="画" kicker={graphics.gpu}>
        <p className="lead" data-testid="nv-missing">
          {/(radeon|amd|intel)/i.test(graphics.gpu) ? '' : (graphics.error || 'Видеокарта NVIDIA не найдена') + '. '}
          Настройки Windows действуют на все игры. Меняй по одной и сравнивай результаты в «Играх».
          Лимит FPS можно задать в меню самой игры.
        </p>
      </PageHeader> : <PageHeader title="Оптимизация" kanji="力" kicker="Сила без жертв">
        <p className="lead">
          Только твики с <em>настоящим эффектом</em> — без мифов. Перед каждым изменением Akuma запоминает, как было,
          и любой твик можно откатить.
        </p>
      </PageHeader>}

      {!list.admin && (
        <div className="tw-note chamfer" data-stagger>
          <span className="tw-note-seal" aria-hidden="true">権</span>
          <span>
            <b>Akuma запущена без прав администратора</b>
            <small>Твики системы, служб и задач заблокированы. Твики твоей учётной записи работают.</small>
          </span>
        </div>
      )}
      {list.journalBroken && (
        <div className="tw-note chamfer" data-stagger>
          <span className="tw-note-seal" aria-hidden="true">誌</span>
          <span>
            <b>Журнал изменений был повреждён и отложен в сторону</b>
            <small>Откат прежних изменений недоступен, «По умолчанию» работает.</small>
          </span>
        </div>
      )}
      {restart && (
        <div className="tw-note tw-restart chamfer" data-testid="tweak-restart">
          <span className="tw-note-seal" aria-hidden="true">再</span>
          <span><b>Часть изменений заработает после перезагрузки или нового входа в систему</b></span>
        </div>
      )}

      {!graphics && <div className="tw-bar" data-stagger>
        <div className="tw-cats" role="group" aria-label="Категории твиков">
          {CATEGORIES.map(c => (
            <button key={c.id || 'all'} type="button" className={c.id === category ? 'tw-cat on' : 'tw-cat'}
              aria-pressed={c.id === category} onClick={() => setCategory(c.id)}>
              {c.label}
            </button>
          ))}
        </div>
        <span className="tw-count">Включено {on} из {available.length}</span>
      </div>}

      {starters.length > 0 && (
        <section className="tw-start card chamfer" data-testid="tweak-starters">
          <div>
            <h2 className="card-title">С чего начать</h2>
            <p>Игровые настройки с низким риском: {starters.map(t => `«${t.title}»`).join(', ')}. Прочитай карточки ниже и сними галочку с того, что тебе не подходит.</p>
          </div>
          <button type="button" className="btn btn-crimson chamfer" disabled={busy || starters.every(t => picked.has(t.id))}
            onClick={() => setPicked(p => new Set([...p, ...starters.map(t => t.id)]))}>
            Отметить все ({starters.length})
          </button>
        </section>
      )}

      <div className="tw-grid">{shown.map(card)}</div>

      {experts.length > 0 && (
        expertOpen ? (
          <section className="tw-expert" data-testid="expert-section">
            <h2 className="tw-expert-title"><span aria-hidden="true">危</span> Экспертные</h2>
            <div className="tw-grid">{experts.map(card)}</div>
          </section>
        ) : (
          <ExpertGate onOpen={() => setExpertOpen(true)} />
        )
      )}

      {picked.size > 0 && (
        <div className="tw-batch chamfer" data-testid="tweak-batch">
          <span>Перед применением Akuma создаст точку восстановления Windows.</span>
          <button type="button" className="btn btn-crimson chamfer" disabled={busy} onClick={() => runMany([...picked])}>
            Применить выбранные ({picked.size})
          </button>
        </div>
      )}

      {confirm && (
        <div className="tw-dialog-back" role="presentation">
          <div className="tw-dialog card chamfer-lg" role="dialog" aria-modal="true" aria-labelledby="tw-dialog-title" data-testid="tweak-confirm">
            <h3 className="card-title" id="tw-dialog-title">Точку восстановления создать не удалось</h3>
            <p>
              {confirm.point === 'disabled'
                ? 'В Windows выключена «Защита системы». Включить её можно в «Панель управления → Восстановление → Настройка восстановления системы».'
                : 'Windows не ответила на просьбу создать точку. Подробности — в error.log.'}
            </p>
            <p>Применить без неё? Откатить твики всё равно можно — Akuma запомнила, как было.</p>
            <div className="tw-dialog-actions">
              <button type="button" className="btn btn-crimson chamfer" disabled={busy}
                onClick={() => { const ids = confirm.ids; setConfirm(null); void runMany(ids, true); }}>
                Применить без точки
              </button>
              <button type="button" className="btn btn-ghost chamfer" onClick={() => setConfirm(null)}>Отмена</button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}

function TweakCard({ t, index, admin, busy, picked, onPick, onAct }: {
  t: TweakView; index: number; admin: boolean; busy: boolean; picked: boolean;
  onPick?: (id: string, on: boolean) => void; onAct: (t: TweakView, what: Act) => void;
}) {
  const locked = t.needsAdmin && !admin;
  const unavailable = t.state === 'unavailable';
  const risk = RISK[t.risk];
  const restart = RESTART[t.restart];
  const canPick = onPick && !locked && !unavailable && t.state !== 'applied';

  return (
    <article className={`card tw-card chamfer risk-${t.risk}${unavailable ? ' off' : ''}`} data-testid="tweak" data-id={t.id}
      data-expert={t.expert ? '1' : undefined} style={{ '--i': Math.min(index, 12) } as CSSProperties}>
      <header className="tw-head">
        <span className="tw-risk" role="img" aria-label={`Риск: ${risk.word}`} title={`Риск: ${risk.word}`}>{risk.kanji}</span>
        <h3 className="tw-title">{t.title}</h3>
        {canPick && (
          <input type="checkbox" className="tw-pick" aria-label={`Выбрать: ${t.title}`} checked={picked}
            onChange={e => onPick(t.id, e.target.checked)} />
        )}
      </header>
      <p className="tw-what">{t.what}</p>
      <p className="tw-effect"><b>Что даст:</b> {t.effect}</p>
      {t.warning && <p className="tw-warning"><span aria-hidden="true">⚠</span> {t.warning}</p>}
      <div className="tw-chips">
        <span key={t.state} className={`tw-state ${t.state}`} data-testid="tweak-state">{STATE[t.state]}</span>
        {restart && <span className="tw-chip">{restart}</span>}
      </div>
      {!unavailable && (
        <div className="tw-actions">
          {t.state !== 'applied' && (
            <button type="button" className="btn btn-crimson chamfer" disabled={busy || locked} onClick={() => onAct(t, 'apply')}>Применить</button>
          )}
          {t.canRevert && (
            <button type="button" className="btn btn-ghost chamfer" disabled={busy || locked} onClick={() => onAct(t, 'revert')}>Откатить</button>
          )}
          {!t.atDefault && (
            <button type="button" className="btn btn-ghost chamfer tw-default" disabled={busy || locked} onClick={() => onAct(t, 'reset')}>По умолчанию</button>
          )}
          {locked && <small className="tw-locked">Нужны права администратора</small>}
        </div>
      )}
    </article>
  );
}
