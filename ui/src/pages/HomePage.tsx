import { useEffect, useState } from 'react';
import { invoke, type HealthView } from '../bridge';
import { OniSculpture } from '../components/OniSculpture';
import { OniMask } from '../components/OniMask';
import { stamp } from '../components/Stamp';
import { formatNumber } from '../components/Stat';
import { useAppInfo, useTelemetry } from '../hooks/hooks';
import { awakenings, useDemonMode } from '../secret/useSecret';
import { TABS, type TabId } from '../tabs';
import { fail } from './clean/common';
import { HealthCard } from './home/HealthCard';
import { Seals } from './home/Seals';
import type { PageProps } from './types';
import './home.css';

const MODULES: { id: TabId; text: string }[] = [
  { id: 'games', text: 'FPS, рывки и разбор просадок каждой игровой сессии' },
  { id: 'tweaks', text: 'Твики Windows с откатом в один клик' },
  { id: 'clean', text: 'Автозагрузка, службы, тяжёлые процессы и мусор' },
  { id: 'drivers', text: 'Обновления только из официальных источников' },
  { id: 'nvidia', text: 'Профили драйвера видеокарты — понятным языком' },
];

const fmt = (v: number | null | undefined, digits = 0) => (v == null ? '—' : formatNumber(v, digits));

export function HomePage({ go }: PageProps) {
  const info = useAppInfo();
  const snap = useTelemetry();
  const demon = useDemonMode();
  const [health, setHealth] = useState<HealthView | null>(null);
  const [checking, setChecking] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const check = async (fresh: boolean) => {
    setChecking(true);
    try {
      const h = await invoke<HealthView>('home.health', { fresh });
      setHealth(h);
      setError(null);
      h.newSeals.forEach((s, i) => setTimeout(() => stamp({ kanji: s.kanji, title: `Новая печать: ${s.title}`, text: s.text }, 6000), i * 700));
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
      fail(e);
    } finally { setChecking(false); }
  };
  useEffect(() => { void check(false); }, []);

  return (
    <div className="home">
      <section className="hero">
        <div className="hero-left" data-stagger>
          <div className="kicker">Демон-хранитель твоего ПК</div>
          <h1 className="blur-title hero-title" data-text="AKUMA"><span>AKUMA</span></h1>
          <div className="hero-line2">
            <OniMask size={58} className="hero-mask" />
            <span className="blur-title hero-sub" data-text="НА СТРАЖЕ"><span>НА СТРАЖЕ</span></span>
          </div>
          <p className="lead">
            Следит за играми и находит, <em>из-за чего рывки</em>. Чистит фон, обновляет драйверы
            и настраивает Windows и видеокарту. <em>Твики можно откатить</em>.
          </p>
          <div className="hero-actions">
            <button className="btn btn-crimson chamfer" onClick={() => go('monitor')}>Открыть мониторинг</button>
            <button className="btn btn-ghost" onClick={() => go('settings')}>Настройки</button>
            {demon && (
              <div className="awakened chamfer" data-testid="awakenings">
                <span className="awakened-seal" aria-hidden="true">覚醒</span>
                <span>
                  <b>Демон пробуждён</b>
                  <small>Пробуждений: {awakenings()}</small>
                </span>
              </div>
            )}
          </div>

          <div className="card chamfer sys-card">
            <span className="sys-kanji" aria-hidden="true">機</span>
            <h3 className="card-title">Система</h3>
            <dl className="kv">
              <dt>Процессор</dt><dd data-testid="sys-cpu" title={info?.cpu}>{info?.cpu ?? '…'}</dd>
              <dt>Видеокарта</dt><dd data-testid="sys-gpu" title={info?.gpu}>{info?.gpu ?? '…'}</dd>
              <dt>Память</dt><dd data-testid="sys-ram">{info ? (info.ramGb > 0 ? `${info.ramGb} ГБ` : 'нет данных') : '…'}</dd>
              <dt>Windows</dt><dd data-testid="sys-os">{info?.os ?? '…'}</dd>
            </dl>
          </div>
        </div>

        <div className="hero-panel card-crimson chamfer-lg smoke" data-stagger>
          <span className="panel-kanji" aria-hidden="true">悪魔の眼</span>
          <OniSculpture />
          <div className="chip chip-cpu"><b>{fmt(snap?.cpuLoadPct)}%</b><span>процессор</span></div>
          <div className="chip chip-gpu"><b>{snap?.gpu?.tempC != null ? `${fmt(snap.gpu.tempC)}°` : snap?.gpu?.loadPct != null ? `${fmt(snap.gpu.loadPct)}%` : '—'}</b><span>{snap?.gpu?.tempC != null ? 'видеокарта' : 'нагрузка GPU'}</span></div>
          <div className="chip chip-ram"><b>{fmt(snap && snap.ramTotalGb > 0 ? snap.ramUsedGb : null, 1)}</b><span>ГБ памяти занято</span></div>
          <button className="panel-mini" onClick={() => go('monitor')} title="Мониторинг">
            <OniMask size={34} />
          </button>
        </div>
      </section>

      <HealthCard health={health} error={error} checking={checking} onCheck={() => check(true)} go={go} />

      <section className="arsenal">
        <div className="arsenal-head" data-stagger>
          <h2 className="blur-title arsenal-title" data-text="АРСЕНАЛ"><span>АРСЕНАЛ</span></h2>
          <p className="lead">Пять клинков вместо пяти программ.</p>
        </div>
        <div className="arsenal-cards">
          {MODULES.map((m, i) => {
            const tab = TABS.find(t => t.id === m.id)!;
            return (
              <button key={m.id} className={`module chamfer ${i === 2 ? 'module-featured' : 'card-crimson'}`} onClick={() => go(m.id)} data-stagger>
                <span className="module-kanji" aria-hidden="true">{tab.kanji}</span>
                <span className="module-num">0{i + 1}</span>
                <span className="module-name">{tab.label}</span>
                <span className="module-text">{m.text}</span>
                <span className="module-open">Открыть</span>
              </button>
            );
          })}
        </div>
      </section>

      {health && health.seals.length > 0 && <Seals seals={health.seals} />}
    </div>
  );
}
