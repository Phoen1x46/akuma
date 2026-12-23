import { useEffect, useRef } from 'react';
import uPlot from 'uplot';
import 'uplot/dist/uPlot.min.css';
import type { Dip } from '../bridge';
import { formatNumber } from './Stat';

const HEIGHT = 190;

interface Props {
  values: (number | null)[];
  stepS: number;
  rgb: string;
  unit: string;
  testId: string;
  label: string;
  /** red bands where FPS dropped */
  dips?: Dip[];
  digits?: number;
}

/** A whole session over time: x in minutes, gaps where there were no frames (alt-tab, loading). */
const NO_DIPS: Dip[] = [];

export function SessionChart({ values, stepS, rgb, unit, testId, label, dips = NO_DIPS, digits = 0 }: Props) {
  const box = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const el = box.current!;
    const x = values.map((_, i) => (i * stepS) / 60);
    const axis = { stroke: '#6B6A6E', font: '11px Manrope, sans-serif', ticks: { show: false } };
    const bands = (u: uPlot) => {
      const { ctx } = u;
      ctx.save();
      ctx.fillStyle = 'rgba(224, 52, 43, 0.2)';
      for (const d of dips) {
        const from = u.valToPos(d.atS / 60, 'x', true);
        const to = u.valToPos((d.atS + Math.max(d.seconds, stepS)) / 60, 'x', true);
        ctx.fillRect(from, u.bbox.top, Math.max(3, to - from), u.bbox.height);
      }
      ctx.restore();
    };
    const opts: uPlot.Options = {
      width: Math.max(240, el.clientWidth),
      height: HEIGHT,
      legend: { show: false },
      cursor: { show: false },
      scales: { x: { time: false }, y: { range: (_u, _min, max) => [0, Math.max(10, (max ?? 0) * 1.12)] } },
      axes: [
        { ...axis, size: 26, gap: 6, grid: { show: false }, space: 60, incrs: [1 / 6, 0.5, 1, 2, 5, 10, 15, 30, 60, 120, 240],
          // whole minutes, or м:сс for a match of a few minutes
          values: (_u, ticks) => ticks.map(t => ticks.every(x => Number.isInteger(x)) ? `${t} мин` : `${Math.floor(t + 1e-6)}:${String(Math.round((t + 1e-6) % 1 * 60)).padStart(2, '0')}`) },
        {
          ...axis,
          size: 52,
          grid: { stroke: 'rgba(128,128,128,0.14)', width: 1 },
          values: (_u, ticks) => ticks.map(t => `${formatNumber(t, digits)} ${unit}`),
        },
      ],
      series: [
        {},
        {
          stroke: `rgb(${rgb})`,
          width: 1.6,
          points: { show: false },
          spanGaps: false,
          fill: u => {
            const g = u.ctx.createLinearGradient(0, u.bbox.top, 0, u.bbox.top + u.bbox.height);
            g.addColorStop(0, `rgba(${rgb},0.28)`);
            g.addColorStop(1, `rgba(${rgb},0)`);
            return g;
          },
        },
      ],
      hooks: { drawClear: [bands] },
    };
    const p = new uPlot(opts, [x, values], el);
    const ro = new ResizeObserver(() => p.setSize({ width: Math.max(240, el.clientWidth), height: HEIGHT }));
    ro.observe(el);
    return () => {
      ro.disconnect();
      p.destroy();
    };
  }, [values, stepS, rgb, unit, dips, digits]);

  return <div className="chart session-chart" ref={box} data-testid={testId} role="img" aria-label={label} />;
}
