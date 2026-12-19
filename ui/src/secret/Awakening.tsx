import { useEffect, useMemo, useState } from 'react';
import { OniMask } from '../components/OniMask';
import type { Ritual } from './useSecret';
import './awakening.css';

/** When the theme flips (peak), when the overlay starts fading (leave) and when it is gone (done), in ms. */
const TIMELINE = {
  wake: { full: { peak: 1000, leave: 2350, done: 2750 }, reduced: { peak: 250, leave: 650, done: 850 } },
  sleep: { full: { peak: 500, leave: 800, done: 1100 }, reduced: { peak: 150, leave: 400, done: 550 } },
};

const GLYPHS = ['悪魔', '鬼', '覚醒', '悪', '魔', '鬼', '覚', '醒'];
const INKS = ['#B3121B', '#E0342B', '#7A0C12', '#B3121B', '#F2F0EE'];

function makeRain() {
  return Array.from({ length: 30 }, (_, i) => ({
    id: i,
    text: GLYPHS[Math.floor(Math.random() * GLYPHS.length)],
    left: Math.random() * 100,
    size: 18 + Math.random() * 46,
    duration: 1.3 + Math.random() * 0.9,
    delay: 0.9 + Math.random() * 0.6,
    color: INKS[Math.floor(Math.random() * INKS.length)],
  }));
}

export function Awakening({ kind, reduced, onPeak, onDone }: { kind: Ritual; reduced: boolean; onPeak: () => void; onDone: () => void }) {
  const [leaving, setLeaving] = useState(false);
  const full = !reduced;
  const rain = useMemo(() => (kind === 'wake' && full ? makeRain() : []), [kind, full]);
  const title = kind === 'wake' ? 'ДЕМОН ПРОБУЖДЁН' : 'ДЕМОН ЗАСЫПАЕТ';

  useEffect(() => {
    const t = TIMELINE[kind][full ? 'full' : 'reduced'];
    const timers = [
      window.setTimeout(onPeak, t.peak),
      window.setTimeout(() => setLeaving(true), t.leave),
      window.setTimeout(onDone, t.done),
    ];
    return () => timers.forEach(id => window.clearTimeout(id));
  }, []); // once per ritual: the parent mounts a fresh overlay for the next one

  const cls = ['awaken', `awaken-${kind}`, full ? '' : 'awaken-reduced', leaving ? 'leaving' : ''].filter(Boolean).join(' ');

  return (
    <div className={cls} aria-hidden="true">
      <div className="awaken-backdrop" />
      <div className="awaken-center">
        <span className="awaken-kanji">{kind === 'wake' ? '覚醒' : '眠'}</span>
        <OniMask size={220} className="awaken-mask" />
        <div className="blur-title awaken-title" data-text={title}>
          <span>{title}</span>
        </div>
      </div>

      {kind === 'wake' && full && (
        <>
          <div className="katana awaken-slash">
            <div className="katana-line">
              <div className="katana-trail" />
              <div className="katana-blade" />
            </div>
            <div className="katana-flash" />
          </div>
          <div className="kanji-rain" data-testid="kanji-rain">
            {rain.map(r => (
              <span
                key={r.id}
                style={{
                  left: `${r.left}%`,
                  fontSize: `${r.size}px`,
                  color: r.color,
                  animationDuration: `${r.duration}s`,
                  animationDelay: `${r.delay}s`,
                }}
              >
                {r.text}
              </span>
            ))}
          </div>
        </>
      )}
    </div>
  );
}
