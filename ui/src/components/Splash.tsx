import { useEffect, useState } from 'react';
import { OniSculpture } from './OniSculpture';
import './Splash.css';

export function Splash({ onDone }: { onDone: () => void }) {
  const [leaving, setLeaving] = useState(false);

  useEffect(() => {
    const fade = window.setTimeout(() => setLeaving(true), 950);
    const end = window.setTimeout(onDone, 1200);
    return () => {
      window.clearTimeout(fade);
      window.clearTimeout(end);
    };
  }, [onDone]);

  const skip = () => {
    setLeaving(true);
    window.setTimeout(onDone, 150);
  };

  return (
    <div className={leaving ? 'splash leaving' : 'splash'} data-testid="splash" onClick={skip} title="Нажми, чтобы пропустить">
      <div className="intro-sun"><OniSculpture intro /></div>
      <div className="blur-title splash-word" data-text="AKUMA">
        <span>AKUMA</span>
      </div>
      <div className="splash-kanji">悪魔</div>
    </div>
  );
}
