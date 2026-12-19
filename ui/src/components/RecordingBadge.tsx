import { AnimatePresence, motion } from 'motion/react';
import { useLive } from '../hooks/useLive';
import { useReducedMotion } from '../hooks/hooks';

/** «● Запись · Dota 2 · 143 FPS» in the title bar while a game is recorded; a click opens Monitor. */
export function RecordingBadge({ onClick }: { onClick: () => void }) {
  const live = useLive();
  const reduced = useReducedMotion();
  return (
    <AnimatePresence>
      {live && (
        <motion.button
          key="rec"
          type="button"
          className="rec-badge"
          data-testid="rec-badge"
          title="Идёт запись игры — открыть мониторинг"
          onClick={onClick}
          initial={reduced ? { opacity: 0 } : { opacity: 0, x: 12 }}
          animate={{ opacity: 1, x: 0 }}
          exit={{ opacity: 0 }}
          transition={{ duration: reduced ? 0.08 : 0.25 }}
        >
          <span className="rec-dot" aria-hidden="true" />
          <span className="rec-text">
            Запись · <span className="rec-game">{live.game}</span> · <b>{Math.round(live.fps)} FPS</b>
          </span>
        </motion.button>
      )}
    </AnimatePresence>
  );
}
