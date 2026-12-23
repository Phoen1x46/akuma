import { useEffect, useLayoutEffect, useRef } from 'react';
import { useReducedMotion } from '../hooks/hooks';
import './Stat.css';

const formats = new Map<number, Intl.NumberFormat>();
export function formatNumber(v: number, digits = 0): string {
  let f = formats.get(digits);
  if (!f) formats.set(digits, (f = new Intl.NumberFormat('ru-RU', { minimumFractionDigits: digits, maximumFractionDigits: digits })));
  return f.format(v);
}

/** Number that runs from its previous value to the new one (200 ms). Writes the DOM directly: no React re-render per frame. */
function RollingNumber({ value, digits }: { value: number; digits: number }) {
  const ref = useRef<HTMLSpanElement>(null);
  const shown = useRef(value);
  const reduced = useReducedMotion();

  useLayoutEffect(() => {
    ref.current!.textContent = formatNumber(shown.current, digits);
  }, [digits]);

  useEffect(() => {
    const el = ref.current!;
    const from = shown.current;
    if (reduced || from === value) {
      shown.current = value;
      el.textContent = formatNumber(value, digits);
      return;
    }
    const start = performance.now();
    let raf = 0;
    const step = (now: number) => {
      // a frame's time may be earlier than start (a busy PC): below 0 the easing would shoot past the old value
      const k = Math.max(0, Math.min(1, (now - start) / 200));
      shown.current = from + (value - from) * (1 - (1 - k) ** 3);
      el.textContent = formatNumber(shown.current, digits);
      if (k < 1) raf = requestAnimationFrame(step);
    };
    raf = requestAnimationFrame(step);
    return () => cancelAnimationFrame(raf);
  }, [value, digits, reduced]);

  return <span ref={ref} />;
}

export interface StatProps {
  label: string;
  value: number | null | undefined;
  unit: string;
  testId: string;
  digits?: number;
  /** 0–100: draws a thin bar under the value */
  meter?: number | null;
  sub?: string;
}

export function Stat({ label, value, unit, testId, digits = 0, meter, sub }: StatProps) {
  const has = value != null && Number.isFinite(value);
  return (
    <div className="stat">
      <div className="stat-label">{label}</div>
      <div className={has ? 'stat-value' : 'stat-value stat-none'} data-testid={testId}>
        {has ? (
          <>
            <RollingNumber value={value} digits={digits} />
            <span className="stat-unit">{unit}</span>
          </>
        ) : (
          'нет данных'
        )}
      </div>
      {meter !== undefined && (
        <div className="stat-meter" aria-hidden="true">
          <i style={{ width: `${Math.max(0, Math.min(100, meter ?? 0))}%` }} />
        </div>
      )}
      {sub && <div className="stat-sub">{sub}</div>}
    </div>
  );
}
