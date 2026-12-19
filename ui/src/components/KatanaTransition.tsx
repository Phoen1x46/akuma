import { AnimatePresence, motion, type Variants } from 'motion/react';
import { useEffect, useLayoutEffect, useRef, type ReactNode } from 'react';
import './KatanaTransition.css';

/** Blocks after the fifth share one delay, so the whole change stays under 650 ms. */
const STAGGER_CAP = 5;

// Angles include direction: a half turn reverses the leading edge.
const strokes = [
  { name: 'fall', angles: [22] },
  { name: 'rise', angles: [-26] },
  { name: 'backhand', angles: [158] },
  { name: 'reverse', angles: [202] },
  { name: 'cross', angles: [31, 149] },
  { name: 'twin', angles: [-9, -9] },
];

/** Deal each stroke once before reshuffling, including across slow tab changes. */
export function createSlashPicker() {
  let pool: typeof strokes = [];
  let last: typeof strokes[number] | undefined;
  return () => {
    if (!pool.length) pool = [...strokes];
    const options = pool.filter(item => item !== last);
    const next = options[Math.floor(Math.random() * options.length)];
    pool.splice(pool.indexOf(next), 1);
    last = next;
    return next;
  };
}

export function KatanaSlash({ stroke, onDone }: { stroke: typeof strokes[number]; onDone: () => void }) {
  useEffect(() => {
    const t = window.setTimeout(onDone, 400);
    return () => window.clearTimeout(t);
  }, [onDone]);

  return (
    <div className="katana tab-slash" data-testid="katana" data-stroke={stroke.name} aria-hidden="true">
      {stroke.angles.map((angle, index) => (
        <div key={index} className="katana-line" style={{ transform: `translate(-50%, -50%) rotate(${angle}deg)` }}>
          <div className="katana-trail" />
          <div className="katana-blade" />
        </div>
      ))}
      <div className="katana-flash" />
    </div>
  );
}

const FULL: Variants = {
  enter: { opacity: 0 },
  show: { opacity: 1, transition: { duration: 0.12 } },
  leave: { opacity: 0, x: -18, filter: 'blur(6px)', transition: { duration: 0.2, ease: [0.4, 0, 1, 1] } },
};

const REDUCED: Variants = {
  enter: { opacity: 0 },
  show: { opacity: 1, transition: { duration: 0.075 } },
  leave: { opacity: 0, transition: { duration: 0.075 } },
};

function PageFrame({ reduced, children }: { reduced: boolean; children: ReactNode }) {
  const ref = useRef<HTMLDivElement>(null);

  // number the blocks marked data-stagger: CSS delays each by 40 ms
  useLayoutEffect(() => {
    if (reduced) return;
    ref.current?.querySelectorAll<HTMLElement>('[data-stagger]').forEach((el, i) => {
      el.style.setProperty('--i', String(Math.min(i, STAGGER_CAP)));
    });
  }, [reduced]);

  return (
    <motion.div
      ref={ref}
      className={reduced ? 'page' : 'page stagger'}
      variants={reduced ? REDUCED : FULL}
      initial="enter"
      animate="show"
      exit="leave"
    >
      {children}
    </motion.div>
  );
}

/** Old page leaves (shift + blur), then the new one rises block by block. */
export function PageTransition({ id, reduced, onSwap, children }: { id: string; reduced: boolean; onSwap?: () => void; children: ReactNode }) {
  return (
    <AnimatePresence mode="wait" initial={false} onExitComplete={onSwap}>
      <PageFrame key={id} reduced={reduced}>
        {children}
      </PageFrame>
    </AnimatePresence>
  );
}
