import { useEffect, useRef } from 'react';
import uPlot from 'uplot';
import 'uplot/dist/uPlot.min.css';

const HEIGHT = 168;

function toData(values: (number | null)[]): uPlot.AlignedData {
  // x = seconds relative to now: -59 … 0
  return [values.map((_, i) => i - (values.length - 1)), values];
}

/** Last-minute load chart (0–100 %). Redrawn once per telemetry tick, never per animation frame. */
export function Chart({ values, rgb, testId, label }: { values: (number | null)[]; rgb: string; testId: string; label: string }) {
  const box = useRef<HTMLDivElement>(null);
  const plot = useRef<uPlot | null>(null);
  const latest = useRef(values);
  latest.current = values;

  useEffect(() => {
    const el = box.current!;
    const axis = { stroke: '#6B6A6E', font: '11px Manrope, sans-serif', ticks: { show: false } };
    const opts: uPlot.Options = {
      width: Math.max(200, el.clientWidth),
      height: HEIGHT,
      legend: { show: false },
      cursor: { show: false },
      scales: { x: { time: false, range: [-59, 0] }, y: { range: [0, 100] } },
      axes: [
        { ...axis, size: 26, gap: 6, grid: { show: false }, space: 70, values: (_u, ticks) => ticks.map(t => (t === 0 ? 'сейчас' : `${-t} с`)) },
        { ...axis, size: 46, grid: { stroke: 'rgba(128,128,128,0.14)', width: 1 }, splits: () => [0, 25, 50, 75, 100], values: (_u, ticks) => ticks.map(t => `${t}%`) },
      ],
      series: [
        {},
        {
          stroke: `rgb(${rgb})`,
          width: 2,
          points: { show: false },
          fill: u => {
            const g = u.ctx.createLinearGradient(0, u.bbox.top, 0, u.bbox.top + u.bbox.height);
            g.addColorStop(0, `rgba(${rgb},0.32)`);
            g.addColorStop(1, `rgba(${rgb},0)`);
            return g;
          },
        },
      ],
    };
    const p = new uPlot(opts, toData(latest.current), el);
    plot.current = p;
    const ro = new ResizeObserver(() => p.setSize({ width: Math.max(200, el.clientWidth), height: HEIGHT }));
    ro.observe(el);
    return () => {
      ro.disconnect();
      p.destroy();
      plot.current = null;
    };
  }, [rgb]);

  useEffect(() => {
    plot.current?.setData(toData(values));
  }, [values]);

  return <div className="chart" ref={box} data-testid={testId} role="img" aria-label={label} />;
}
