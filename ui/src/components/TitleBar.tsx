import { useEffect, useState } from 'react';
import { motion } from 'motion/react';
import { invoke } from '../bridge';
import { useReducedMotion } from '../hooks/hooks';
import { TABS, type TabId } from '../tabs';
import { OniMask } from './OniMask';
import { RecordingBadge } from './RecordingBadge';
import './TitleBar.css';

interface Props {
  tab: TabId;
  onTab: (id: TabId) => void;
  labelOf?: (id: TabId, fallback: string) => string;
  onLogoClick?: () => void;
}

export function TitleBar({ tab, onTab, labelOf, onLogoClick }: Props) {
  const reduced = useReducedMotion();
  const [full, setFull] = useState(false);
  const toggle = () => invoke<boolean>('window.toggleFullscreen').then(setFull).catch(() => {});
  useEffect(() => {
    invoke<boolean>('window.fullscreen').then(setFull).catch(() => {});
  }, []);
  useEffect(() => {
    const key = (e: KeyboardEvent) => {
      if (e.defaultPrevented || e.ctrlKey || e.altKey || e.metaKey) return;
      if (e.key !== 'F11' && !(full && e.key === 'Escape' && !document.querySelector('[role="dialog"], dialog[open]'))) return;
      e.preventDefault();
      if (!e.repeat) void toggle();
    };
    window.addEventListener('keydown', key);
    return () => window.removeEventListener('keydown', key);
  }, [full]);
  const label = full ? 'Выйти из полноэкранного режима' : 'На весь экран';
  return (
    <header className="titlebar" data-fullscreen={full}>
      <button className="brand" onClick={onLogoClick} title="Akuma">
        <OniMask size={26} testId="oni-logo" />
        <span className="brand-word">AKUMA</span>
        <span className="brand-kanji">悪魔</span>
      </button>

      <nav className="tabs" role="tablist" aria-label="Разделы">
        {TABS.map(t => (
          <button
            key={t.id}
            role="tab"
            aria-selected={t.id === tab}
            className={t.id === tab ? 'pill active' : 'pill'}
            onClick={() => onTab(t.id)}
          >
            {t.id === tab && (
              // the red pill slides from the old tab to the new one
              <motion.span layoutId="tab-pill" className="pill-bg" transition={reduced ? { duration: 0 } : { type: 'spring', stiffness: 520, damping: 40 }} />
            )}
            <span className="pill-label">{labelOf ? labelOf(t.id, t.label) : t.label}</span>
          </button>
        ))}
      </nav>

      <div className="title-right">
        <RecordingBadge onClick={() => onTab('monitor')} />
        <div className="winbtns">
          <button title="Свернуть" aria-label="Свернуть" onClick={() => invoke('window.minimize')}>
            <svg width="12" height="12" viewBox="0 0 12 12"><path d="M1 6.5h10" stroke="currentColor" strokeWidth="1.6" /></svg>
          </button>
          <button title={label + ' (F11)'} aria-label={label} aria-pressed={full} aria-keyshortcuts="F11" onClick={toggle}>
            <svg width="14" height="14" viewBox="0 0 16 16" fill="none" stroke="currentColor" strokeWidth="1.6">
              <path d={full ? 'M1 5H5V1 M11 1V5H15 M15 11H11V15 M5 15V11H1' : 'M6 2H2V6 M10 2H14V6 M14 10V14H10 M6 14H2V10'} />
            </svg>
          </button>
          <button title="Спрятать в трей" aria-label="Спрятать в трей" className="close" onClick={() => invoke('window.hide')}>
            <svg width="12" height="12" viewBox="0 0 12 12"><path d="M2 2l8 8M10 2l-8 8" stroke="currentColor" strokeWidth="1.6" /></svg>
          </button>
        </div>
      </div>
    </header>
  );
}
