import { useEffect, useRef } from 'react';

/**
 * The keyboard belongs to an open question: focus moves into it, Tab stays inside, Escape is «Отмена», and closing gives the
 * focus back. The question itself is focused, not its red button: a stray Enter must not agree to anything.
 */
export function useDialog(onClose: () => void, busy = false) {
  const box = useRef<HTMLDivElement>(null);
  const close = useRef(onClose);
  close.current = busy ? () => {} : onClose;
  useEffect(() => {
    const before = document.activeElement as HTMLElement | null;
    box.current?.focus();
    const key = (e: KeyboardEvent) => {
      if (e.key === 'Escape') { e.preventDefault(); close.current(); }
      if (e.key !== 'Tab' || !box.current) return;
      e.preventDefault();
      const items = [...box.current.querySelectorAll<HTMLElement>('button:not(:disabled), input, select, a[href]')];
      const at = items.indexOf(document.activeElement as HTMLElement);
      items.at(e.shiftKey ? (at <= 0 ? -1 : at - 1) : (at + 1) % items.length)?.focus();
    };
    window.addEventListener('keydown', key);
    return () => { window.removeEventListener('keydown', key); before?.focus(); };
  }, []);
  return box;
}
