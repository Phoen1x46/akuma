import { useEffect, useState } from 'react';
import { invoke, type NvidiaFound, type NvidiaGame } from '../../bridge';
import { fail } from '../clean/common';

export type Pick = { kind: 'profile'; name: string } | { kind: 'create'; game: string; exe: string };

export function ProfilePicker({ global, games, pick, onPick }: {
  global: string; games: NvidiaGame[]; pick: Pick | null; onPick: (p: Pick) => void;
}) {
  const [text, setText] = useState('');
  const [found, setFound] = useState<NvidiaFound[] | null>([]); // null: still searching

  useEffect(() => {
    const t = text.trim();
    if (!t) { setFound([]); return; }
    let current = true; // an answer for a text already changed is dropped
    setFound(null);
    const timer = setTimeout(() => invoke<NvidiaFound[]>('nvidia.search', { text: t })
      .then(list => { if (current) setFound(list); })
      .catch(e => { if (current) { setFound([]); fail(e); } }), 250);
    return () => { current = false; clearTimeout(timer); };
  }, [text]);

  const on = (name: string) => pick?.kind === 'profile' && pick.name === name;

  return (
    <aside className="nv-picker">
      <button type="button" className={`nv-pick nv-pick-global chamfer ${on(global) ? 'on' : ''}`}
        onClick={() => onPick({ kind: 'profile', name: global })}>
        <b>Глобальный профиль</b>
        <small>для всех игр</small>
      </button>

      <div className="kicker nv-picker-title">Твои игры</div>
      {games.length === 0 && <p className="nv-empty">Сыгранные с Akuma игры появятся здесь.</p>}
      {games.map(g => (
        <button key={g.exe} type="button" data-testid="nv-game"
          className={`nv-pick chamfer ${on(g.profile ?? '') || (pick?.kind === 'create' && pick.exe === g.exe) ? 'on' : ''}`}
          onClick={() => onPick(g.profile ? { kind: 'profile', name: g.profile } : { kind: 'create', game: g.game, exe: g.exe })}>
          <b>{g.game}</b>
          <small>{g.profile ? `профиль «${g.profile}»` : 'нет своего профиля'}</small>
        </button>
      ))}

      <div className="kicker nv-picker-title">Все профили</div>
      <input className="nv-search chamfer" type="search" placeholder="Найти профиль или exe" value={text}
        onChange={e => setText(e.target.value)} />
      {found?.map(f => (
        <button key={f.name} type="button" data-testid="nv-found" className={`nv-pick chamfer ${on(f.name) ? 'on' : ''}`}
          onClick={() => onPick({ kind: 'profile', name: f.name })}>
          <b>{f.name}</b>
          <small>{f.predefined ? 'от NVIDIA' : 'создан тобой'} · настроек: {f.settings}</small>
        </button>
      ))}
      {text.trim() && !found?.length && <p className="nv-empty">{found ? 'Ничего не нашлось.' : 'Ищу…'}</p>}
    </aside>
  );
}
