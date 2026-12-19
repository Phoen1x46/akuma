import { useEffect, useMemo, useState } from 'react';
import { invoke, on as listen } from '../bridge';
import { Chart } from '../components/Chart';
import { formatClock, useLive } from '../hooks/useLive';
import { PageHeader } from '../components/PageHeader';
import { Stat, formatNumber } from '../components/Stat';
import { useAppInfo, useTelemetry, useTelemetryHistory } from '../hooks/hooks';
import { useDemonMode } from '../secret/useSecret';
import './monitor.css';

/** What each GPU limit means for the player, in plain words. */
const LIMIT_HELP: Record<string, string> = {
  'Лимит мощности': 'Видеокарта упёрлась в свой лимит потребления. Под полной нагрузкой в игре это нормально.',
  'Аппаратное замедление': 'Карта сама сбросила частоты: перегрев цепей питания или проблема с блоком питания.',
  'Лимит температуры': 'Карта снижает частоты из-за нагрева. Проверь обдув корпуса, пыль и кривую вентиляторов.',
  'Перегрев': 'Сильный перегрев — частоты резко урезаны. Охлаждение видеокарты нужно осмотреть.',
  'Аварийное снижение питания': 'Сработала защита по питанию. Возможно, блоку питания не хватает мощности.',
};

/** The native always-on-top plate (FPS, 1 % low, temperatures); also in the tray menu. */
function WidgetToggle() {
  const [on, setOn] = useState<boolean | null>(null);
  useEffect(() => {
    invoke<boolean>('widget.state').then(setOn).catch(() => {});
    return listen<boolean>('widget.changed', setOn); // toggled from the tray menu
  }, []);
  return (
    <button
      type="button"
      className={on ? 'btn btn-crimson chamfer widget-toggle' : 'btn btn-ghost widget-toggle'}
      data-testid="widget-toggle"
      aria-pressed={!!on}
      disabled={on === null}
      title="Маленькая плашка с FPS поверх окон — для второго монитора или игры в окне"
      onClick={() => invoke<boolean>('widget.toggle').then(setOn).catch(() => {})}
    >
      {on ? 'Скрыть мини-виджет' : 'Показать мини-виджет'}
    </button>
  );
}

/** While a game is recorded it comes first: FPS, 1 % low and how long it has been going. */
function GameCard() {
  const live = useLive();
  if (!live) return null;
  return (
    <section className="card chamfer-lg mon-game" data-testid="game-card" data-stagger>
      <div className="mon-game-name">
        <span className="stat-label"><span className="rec-dot" aria-hidden="true" />Идёт запись</span>
        <b>{live.game}</b>
      </div>
      <div className="mon-game-fps">
        <b data-testid="game-fps">{Math.round(live.fps)}</b>
        <span>FPS</span>
      </div>
      <div className="mon-game-more">
        <span><b>{Math.round(live.low1Fps)}</b> 1 % low за минуту</span>
        <span><b>{formatClock(live.seconds)}</b> в игре</span>
      </div>
      <span className="mon-game-kanji" aria-hidden="true">戦</span>
    </section>
  );
}

export function MonitorPage() {
  const info = useAppInfo();
  const snap = useTelemetry();
  const hist = useTelemetryHistory();
  const demon = useDemonMode();
  const gpu = snap?.gpu ?? null;

  const cpuSeries = useMemo(() => hist.map(s => s.cpuLoadPct), [hist]);
  const gpuSeries = useMemo(() => hist.map(s => s.gpu?.loadPct ?? null), [hist]);

  const ramPct = snap && snap.ramTotalGb > 0 ? (snap.ramUsedGb / snap.ramTotalGb) * 100 : null;
  const vramPct = gpu?.vramUsedGb != null && gpu.vramTotalGb ? (gpu.vramUsedGb / gpu.vramTotalGb) * 100 : undefined;

  return (
    <div className="monitor">
      <PageHeader title="Мониторинг" kanji="眼" kicker="Око демона">
        <p className="lead">
          Данные обновляются каждую секунду. Графики показывают <em>последнюю минуту</em>.
        </p>
        <WidgetToggle />
      </PageHeader>

      <GameCard />

      <div className="mon-grid">
        <section className="card chamfer mon-cpu" data-stagger>
          <header className="mon-head">
            <h3 className="card-title">Процессор</h3>
            <span className="mon-name" title={info?.cpu}>{info?.cpu ?? ''}</span>
          </header>
          <div className="mon-stats">
            <Stat label="Нагрузка" value={snap?.cpuLoadPct} unit="%" testId="stat-cpu" meter={snap?.cpuLoadPct} />
            <Stat label="Частота" value={snap?.cpuClockMhz != null ? snap.cpuClockMhz / 1000 : null} unit="ГГц" digits={2} testId="stat-cpu-clock" />
          </div>
        </section>

        <div className="mon-small">
          <section className="card chamfer" data-stagger>
            <Stat
              label="Оперативная память"
              value={ramPct != null ? snap?.ramUsedGb : null}
              unit="ГБ"
              digits={1}
              meter={ramPct}
              sub={snap && snap.ramTotalGb > 0 ? `из ${formatNumber(snap.ramTotalGb, 1)} ГБ` : undefined}
              testId="stat-ram"
            />
          </section>
          <section className="card chamfer" data-stagger>
            <Stat label="Активность диска" value={snap?.diskActivePct} unit="%" meter={snap?.diskActivePct} testId="stat-disk" />
          </section>
        </div>

        <section className="card card-crimson chamfer-lg smoke mon-gpu" data-stagger>
          <span className="mon-gpu-kanji" aria-hidden="true">熱</span>
          <header className="mon-head">
            <h3 className="card-title">Видеокарта</h3>
            <span className="mon-name" title={gpu?.name ?? info?.gpu}>{gpu?.name ?? info?.gpu ?? ''}</span>
          </header>
          <div className="mon-stats mon-stats-gpu">
            <Stat label="Нагрузка" value={gpu?.loadPct} unit="%" meter={gpu?.loadPct} testId="stat-gpu-load" />
            <Stat label="Температура" value={gpu?.tempC} unit="°C" testId="stat-gpu-temp" />
            <Stat label="Частота" value={gpu?.coreClockMhz} unit="МГц" testId="stat-gpu-clock" />
            <Stat label="Мощность" value={gpu?.powerW} unit="Вт" testId="stat-gpu-power" />
            <Stat
              label="Видеопамять"
              value={gpu?.vramUsedGb}
              unit="ГБ"
              digits={1}
              meter={vramPct}
              sub={gpu?.vramTotalGb ? `из ${formatNumber(gpu.vramTotalGb, 0)} ГБ` : undefined}
              testId="stat-gpu-vram"
            />
            <Stat label="Вентиляторы" value={gpu?.fanPct} unit="%" meter={gpu?.fanPct} testId="stat-gpu-fan" />
          </div>
          <div className="mon-limits" data-testid="limits">
            <div className="stat-label">{gpu?.limitReasons == null ? 'Доступность датчиков' : 'Что сдерживает частоты'}</div>
            {!gpu ? (
              <span className="mon-ok">Нет данных о видеокарте</span>
            ) : !gpu.limitReasons ? (
              <span className="mon-ok">нет данных · Windows передаёт только часть показателей. Остальные датчики недоступны через этот драйвер.</span>
            ) : gpu.limitReasons.length === 0 ? (
              <span className="mon-ok">Ничего — карта работает свободно</span>
            ) : (
              <div className="mon-badges">
                {gpu.limitReasons.map(r => (
                  <span key={r} className="limit-badge chamfer" data-testid="limit-badge" title={LIMIT_HELP[r]}>
                    {r}
                  </span>
                ))}
              </div>
            )}
          </div>
        </section>
      </div>

      <div className="mon-charts">
        <section className="card chamfer" data-stagger>
          <h3 className="card-title">Процессор <small>последние 60 секунд</small></h3>
          <Chart values={cpuSeries} rgb={demon ? '242,240,238' : '14,14,16'} testId="chart-cpu" label="График нагрузки процессора" />
        </section>
        <section className="card chamfer" data-stagger>
          <h3 className="card-title">Видеокарта <small>последние 60 секунд</small></h3>
          <Chart values={gpuSeries} rgb="179,18,27" testId="chart-gpu" label="График нагрузки видеокарты" />
        </section>
      </div>
    </div>
  );
}
