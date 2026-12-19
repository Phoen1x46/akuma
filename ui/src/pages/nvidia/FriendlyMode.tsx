import type { CSSProperties } from 'react';
import type { NvidiaProfile, NvSource } from '../../bridge';
import type { Write } from './NvidiaPage';

export const SOURCE: Record<NvSource, string> = {
  profile: 'в этом профиле',
  nvidia: 'задано NVIDIA',
  global: 'из глобального профиля',
  default: 'как в драйвере',
};

export function FriendlyMode({ profile, locked, write }: { profile: NvidiaProfile; locked: boolean; write: Write }) {
  const groups = [...new Set(profile.friendly.map(i => i.group))];
  let n = 0;
  return (
    <div className="nv-friendly">
      {groups.map(g => (
        <section key={g} className="nv-group">
          <h3 className="nv-group-title">{g}</h3>
          <div className="nv-cards">
            {profile.friendly.filter(i => i.group === g).map(i => (
              <article key={i.key} className={`card chamfer nv-card src-${i.source}`} data-testid="nv-card" style={{ '--i': Math.min(n++, 14) } as CSSProperties}>
                <div className="nv-card-head">
                  <h4>{i.title}</h4>
                  <span className={`nv-src src-${i.source}`}>{SOURCE[i.source]}</span>
                </div>
                <p className="nv-what">{i.what}</p>
                <div className="nv-pills" role="group" aria-label={i.title}>
                  {i.choices.map((c, k) => (
                    <button key={c} type="button" className={`nv-pill chamfer ${k === i.current ? 'on' : ''}`} aria-pressed={k === i.current}
                      disabled={locked} onClick={() => k !== i.current && write('nvidia.choose', { profile: profile.name, key: i.key, choice: k })}>
                      {c}
                    </button>
                  ))}
                </div>
                {i.current < 0 && <div className="nv-own">{i.currentText}</div>}
                {(i.canRevert || i.source === 'profile') && (
                  <div className="nv-card-actions">
                    {i.canRevert && (
                      <button type="button" className="btn btn-ghost chamfer" disabled={locked}
                        onClick={() => write('nvidia.revert', { profile: profile.name, key: i.key })}>Откатить</button>
                    )}
                    {i.source === 'profile' && (
                      <button type="button" className="btn btn-ghost chamfer" disabled={locked}
                        onClick={() => write('nvidia.default', { profile: profile.name, key: i.key })}>По умолчанию</button>
                    )}
                  </div>
                )}
              </article>
            ))}
          </div>
        </section>
      ))}
    </div>
  );
}
