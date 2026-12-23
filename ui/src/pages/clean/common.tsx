import { useEffect, useState, type CSSProperties, type ReactNode } from 'react';
import { createPortal } from 'react-dom';
import { stamp } from '../../components/Stamp';
import { useReducedMotion } from '../../hooks/hooks';
import { useDialog } from '../../hooks/useDialog';

/** 1,4 ГБ · 620 МБ · 12 КБ */
export function bytes(n: number): string {
  if (n >= 1024 ** 3) return `${(n / 1024 ** 3).toFixed(1).replace('.', ',')} ГБ`;
  if (n >= 1024 ** 2) return `${Math.round(n / 1024 ** 2)} МБ`;
  if (n > 0) return `${Math.max(1, Math.round(n / 1024))} КБ`;
  return '0 МБ';
}

export const fail = (e: unknown) =>
  stamp({ kanji: '誤', title: 'Не получилось', text: e instanceof Error ? e.message : String(e) }, 7000);

/** A row of a list: name, small text under it, chips, buttons on the right. */
export function Row({ index, children, dim, className = '' }: { index: number; children: ReactNode; dim?: boolean; className?: string }) {
  return (
    <div className={`card cl-row chamfer ${dim ? 'dim' : ''} ${className}`} data-testid="cl-row" style={{ '--i': Math.min(index, 14) } as CSSProperties}>
      {children}
    </div>
  );
}

export function Locked() {
  return <span className="cl-lock" title="Защита программы настраивается в разделе «Настройки». Системные ограничения действуют всегда."><span aria-hidden="true">🔒</span> Защищено</span>;
}

/** While the work runs (busy) the question cannot be cancelled any more: a closed dialog would only look like a cancelled one. */
export function Confirm({ title, children, action, busy, doing, onYes, onNo, note = 'Это не откатывается.', testId = 'cl-confirm' }: {
  title: string; children: ReactNode; action: string; busy?: boolean; doing?: string; onYes: () => void; onNo: () => void; note?: string | null; testId?: string;
}) {
  const box = useDialog(onNo, busy);
  // a portal: the section's entrance animation would otherwise trap the fixed backdrop inside it
  return createPortal(
    <div className="tw-dialog-back" role="presentation">
      <div ref={box} tabIndex={-1} className="tw-dialog card chamfer-lg" role="dialog" aria-modal="true" aria-labelledby="cl-confirm-title" data-testid={testId}>
        <h3 className="card-title" id="cl-confirm-title">{title}</h3>
        {children}
        {note && <p className="cl-undo"><span aria-hidden="true">⚠</span> {note}</p>}
        <div className="tw-dialog-actions">
          <button type="button" className="btn btn-crimson chamfer" disabled={busy} onClick={onYes}>{busy && doing ? doing : action}</button>
          <button type="button" className="btn btn-ghost chamfer" disabled={busy} onClick={onNo}>Отмена</button>
        </div>
      </div>
    </div>,
    document.body,
  );
}

/** A number that runs up to its value (at once with reduced motion). */
export function useCountUp(value: number, ms = 700): number {
  const reduced = useReducedMotion();
  const [shown, setShown] = useState(reduced ? value : 0);
  useEffect(() => {
    if (reduced) { setShown(value); return; }
    let raf = 0;
    const from = shown;
    const start = performance.now();
    const step = (now: number) => {
      const k = Math.max(0, Math.min(1, (now - start) / ms)); // see RollingNumber in Stat.tsx
      setShown(from + (value - from) * (1 - (1 - k) ** 3));
      if (k < 1) raf = requestAnimationFrame(step);
    };
    raf = requestAnimationFrame(step);
    return () => cancelAnimationFrame(raf);
    // eslint-disable-next-line react-hooks/exhaustive-deps -- runs from the current shown value on each change
  }, [value, ms, reduced]);
  return shown;
}
