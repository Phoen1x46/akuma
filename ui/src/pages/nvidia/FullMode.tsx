import { useState } from 'react';
import type { NvFullRow, NvidiaProfile } from '../../bridge';
import { fail } from '../clean/common';
import { SOURCE } from './FriendlyMode';
import type { Write } from './NvidiaPage';

/** 0x10 or 16 → 16; anything else → null. */
export function parseValue(text: string): number | null {
  const t = text.trim();
  const v = /^0x[0-9a-f]{1,8}$/i.test(t) ? parseInt(t.slice(2), 16) : /^\d{1,10}$/.test(t) ? Number(t) : NaN;
  return Number.isInteger(v) && v >= 0 && v <= 0xFFFFFFFF ? v : null;
}

export function FullMode({ profile, locked, write }: { profile: NvidiaProfile; locked: boolean; write: Write }) {
  const [filter, setFilter] = useState('');
  const f = filter.trim().toLowerCase();
  const rows = f ? profile.full.filter(r => `${r.idText} ${r.title} ${r.name}`.toLowerCase().includes(f)) : profile.full;
  return (
    <div className="nv-full">
      <div className="nv-full-bar">
        <input className="nv-search chamfer" type="search" placeholder="Фильтр по ID или имени" value={filter} onChange={e => setFilter(e.target.value)} />
        <small>Настроек: {rows.length}. Менять можно только числовые (DWORD); значение — десятичное или 0x…</small>
      </div>
      <div className="nv-table" role="table" aria-label="Все настройки профиля">
        {rows.map(r => <FullRow key={r.id} row={r} profile={profile.name} locked={locked} write={write} />)}
      </div>
    </div>
  );
}

function FullRow({ row, profile, locked, write }: { row: NvFullRow; profile: string; locked: boolean; write: Write }) {
  const [text, setText] = useState('');
  const save = () => {
    const v = parseValue(text);
    if (v === null) { fail(new Error('Нужно число: десятичное (16) или шестнадцатеричное (0x10)')); return; }
    void write('nvidia.setRaw', { profile, id: row.id, value: v }).then(ok => ok && setText(''));
  };
  return (
    <div className={`nv-row src-${row.source}`} role="row" data-testid="nv-row">
      <code className="nv-id" role="cell">{row.idText}</code>
      <span className="nv-name" role="cell">
        {row.title}
        {row.name && row.name !== row.title && <small>{row.name}</small>}
      </span>
      <span className="nv-value" role="cell">{row.value}</span>
      <span className={`nv-src src-${row.source}`} role="cell">{SOURCE[row.source]}</span>
      <span className="nv-edit" role="cell">
        {row.editable ? (
          <>
            <input type="text" className="chamfer" aria-label={`Новое значение ${row.idText}`} value={text} placeholder="0x…"
              disabled={locked} onChange={e => setText(e.target.value)} onKeyDown={e => e.key === 'Enter' && save()} />
            <button type="button" className="btn btn-ghost chamfer" disabled={locked || !text.trim()} onClick={save}>Записать</button>
          </>
        ) : <small className="nv-readonly">{row.type}, только чтение</small>}
        {row.canRevert && (
          <button type="button" className="btn btn-ghost chamfer" disabled={locked}
            onClick={() => write('nvidia.revert', { profile, id: row.id })}>Откатить</button>
        )}
      </span>
    </div>
  );
}
