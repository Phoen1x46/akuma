import { useSyncExternalStore } from 'react';
import './Stamp.css';

// Notifications look like a hanko seal slammed into the corner of the screen.

interface Toast {
  id: number;
  kanji: string;
  title: string;
  text?: string;
  leaving?: boolean;
}

let list: Toast[] = [];
let seq = 0;
const subs = new Set<() => void>();
const emit = () => subs.forEach(notify => notify());

export function stamp(t: { kanji: string; title: string; text?: string }, ms = 5000) {
  const id = ++seq;
  list = [...list, { ...t, id }];
  emit();
  window.setTimeout(() => dismiss(id), ms);
}

function dismiss(id: number) {
  if (!list.some(t => t.id === id && !t.leaving)) return;
  list = list.map(t => (t.id === id ? { ...t, leaving: true } : t));
  emit();
  window.setTimeout(() => {
    list = list.filter(t => t.id !== id);
    emit();
  }, 220);
}

export function Stamps() {
  const items = useSyncExternalStore(
    notify => {
      subs.add(notify);
      return () => subs.delete(notify);
    },
    () => list,
  );

  return (
    <div className="stamps" aria-live="polite">
      {items.map(t => (
        <div key={t.id} className={t.leaving ? 'stamp chamfer leaving' : 'stamp chamfer'} data-testid="toast" onClick={() => dismiss(t.id)}>
          <span className="stamp-seal" aria-hidden="true">{t.kanji}</span>
          <span className="stamp-body">
            <b>{t.title}</b>
            {t.text && <span>{t.text}</span>}
          </span>
        </div>
      ))}
    </div>
  );
}
