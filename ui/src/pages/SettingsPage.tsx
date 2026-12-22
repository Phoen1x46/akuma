import { useState, useEffect } from 'react';
import { invoke, type AutostartView } from '../bridge';
import { checkAkuma, setUpdateCheck, updateCheckOn } from '../hooks/update';
import { Confirm } from './clean/common';
import { setTheme, useTheme, type Theme } from '../secret/useSecret';
import { OniMask } from '../components/OniMask';
import { PageHeader } from '../components/PageHeader';
import { setReducedMotion, useAppInfo, useReducedMotion } from '../hooks/hooks';
import './settings.css';

function Switch({ label, hint, checked, disabled, onChange }: {
  label: string; hint: string; checked: boolean; disabled?: boolean; onChange: (v: boolean) => void;
}) {
  return (
    <label className="setting">
      <span className="setting-text">
        <span className="setting-label">{label}</span>
        <span className="setting-hint">{hint}</span>
      </span>
      <button
        type="button"
        role="switch"
        aria-checked={checked}
        aria-label={label}
        disabled={disabled}
        className={checked ? 'switch on' : 'switch'}
        onClick={() => onChange(!checked)}
      >
        <span className="switch-knob" />
      </button>
    </label>
  );
}

export function SettingsPage() {
  const reduced = useReducedMotion();
  const info = useAppInfo();
  const [follow, setFollow] = useState(() => localStorage.getItem('akuma.follow') !== '0');
  const systemReduced = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  const theme = useTheme();
  const [auto, setAuto] = useState<AutostartView | null>(null);
  const [autoNote, setAutoNote] = useState('');
  const [watch, setWatch] = useState(updateCheckOn);
  const [version, setVersion] = useState<{ text: string; newer?: boolean }>({ text: '' });
  useEffect(() => { invoke<AutostartView>('app.autostart').then(setAuto).catch(() => {}); }, []);

  const saveAuto = (on: boolean) => invoke<AutostartView>('app.setAutostart', { on })
    .then(v => { setAuto(v); setAutoNote(''); })
    .catch(e => setAutoNote(e instanceof Error ? e.message : String(e)));
  const ask = async () => {
    setVersion({ text: 'Проверяю…' });
    try {
      const u = await checkAkuma();
      setVersion(u.newer ? { text: `Вышла версия ${u.latest}.`, newer: true } : { text: 'У тебя последняя версия.' });
    } catch (e) { setVersion({ text: e instanceof Error ? e.message : String(e) }); }
  };
  const themes: [Theme, string][] = [['light', 'Светлая'], ['dark', 'Тёмная'], ['system', 'Как в Windows']];

  return (
    <div className="settings">
      <PageHeader title="Настройки" kanji="道" kicker="Путь демона" />

      <div className="settings-grid">
        <section className="card chamfer" data-stagger>
          <h3 className="card-title">Интерфейс</h3>
          <div className="setting-theme" role="radiogroup" aria-label="Тема">
            <span className="setting-theme-label">Тема</span>
            {themes.map(([id, label]) => (
              <button key={id} type="button" role="radio" aria-checked={theme === id} className={theme === id ? 'on' : undefined} onClick={() => setTheme(id)}>{label}</button>
            ))}
          </div>
          <Switch
            label="Уменьшенные анимации"
            hint={
              systemReduced
                ? 'Включено в настройках Windows — Akuma и так обходится без резких движений.'
                : 'Без разреза катаной и всплывающих блоков: только мягкое появление. Удобно на слабых ПК.'
            }
            checked={reduced}
            disabled={systemReduced}
            onChange={setReducedMotion}
          />
          <Switch label="Маска следит за курсором" hint="Движение останавливается, когда курсор неподвижен." checked={follow && !reduced} disabled={reduced}
            onChange={value => { localStorage.setItem('akuma.follow', value ? '1' : '0'); setFollow(value); }} />
          <h3 className="card-title setting-next">Запуск и обновления</h3>
          <Switch label="Запускать вместе с Windows"
            hint={autoNote || (auto?.available === false
              ? 'Работает у установленной Akuma. Сейчас программа запущена без установки.'
              : 'Akuma тихо ждёт игру в трее, окно не открывается. Без этого игра не запишется, если забыть открыть Akuma.')}
            checked={!!auto?.on} disabled={!auto || (!auto.available && !auto.on)} onChange={saveAuto} />
          <Switch label="Сообщать о новой версии" hint="Раз в день спрашивает у GitHub номер последней версии. Сама ничего не скачивает."
            checked={watch} onChange={v => { setUpdateCheck(v); setWatch(v); }} />
        </section>

        <section className="card chamfer settings-guard" data-stagger>
          <h3 className="card-title">Неприкосновенное</h3>
          <GuardEditor />
        </section>

        <section className="card card-crimson chamfer-lg smoke settings-about" data-stagger>
          <OniMask size={110} className="about-mask" />
          <div>
            <h3 className="card-title">О программе</h3>
            <div className="about-name">AKUMA</div>
            <div className="about-version" data-testid="app-version">Версия {info?.version ?? '…'}</div>
            <div className="about-update">
              <button type="button" className="btn btn-white chamfer" onClick={ask}>Проверить новую версию</button>
              {version.newer && <button type="button" className="btn btn-white chamfer" onClick={() => void invoke('app.openReleases')}>Открыть страницу загрузки</button>}
              <span role="status">{version.text}</span>
            </div>
            <ul className="about-facts">
              <li>Настройки твиков можно откатить</li>
              <li>Драйверы — только с официальных сайтов</li>
              <li>Проверка обновлений обращается к серверам производителей</li>
            </ul>
          </div>
          <span className="about-kanji" aria-hidden="true">悪魔</span>
        </section>
      </div>
    </div>
  );
}

function GuardEditor() {
  const [data, setData] = useState<{names:string[]; defaults:string[]; locked?:string[]; problem?:string|null}>();
  const [text, setText] = useState('');
  const [busy, setBusy] = useState(false);
  const [note, setNote] = useState('');
  const [ask, setAsk] = useState<string | null>(null);
  useEffect(() => {
    invoke<{names:string[]; defaults:string[]; locked?:string[]; problem?:string|null}>('guards.list').then(d => { setData(d); if (d.problem) setNote(d.problem); }).catch(() => setNote('Не удалось прочитать список.'));
  }, []);
  async function save(names: string[]) {
    setBusy(true);
    try {
      const saved = await invoke<string[]>('guards.save', {names});
      setData(old => old && {...old, names:saved});
      setText(''); setNote('Список сохранён');
    } catch (e) { setNote(e instanceof Error ? e.message : 'Не удалось сохранить'); }
    finally { setBusy(false); }
  }
  const locked = data?.locked ?? [];
  // the user's own rules in sight, the standard ones (and those locked in this build) folded away below them
  const list = (names: string[], withLocked: boolean) => (withLocked && locked.length) || names.length ? (
    <ul className="guard-list">
      {withLocked && locked.map(n => <li key={'locked:' + n} className="guard-locked" title="Закреплено в этой сборке — не снимается">{n}<span aria-hidden="true">🔒</span></li>)}
      {names.map(n => <li key={n}>{n}<button type="button" aria-label={'Снять защиту ' + n} disabled={busy}
        onClick={() => data!.defaults.includes(n) ? setAsk(n) : save(data!.names.filter(x => x !== n))}>×</button></li>)}
    </ul>
  ) : null;
  return <>
    <p className="setting-hint">Защита от завершения, отключения служб и удаления из автозагрузки. Удали правило крестиком, чтобы разрешить эти действия. Службы Windows и сетевые драйверы защищены отдельно.</p>
    {data && <>
      <form className="guard-form" onSubmit={e => {e.preventDefault(); if (!busy && text.trim()) void save([...data.names, text.trim()]);}}>
        <input aria-label="Имя программы" maxLength={104} value={text} placeholder="discord.exe или *vpn*" onChange={e => setText(e.target.value)} />
        <button className="btn btn-crimson chamfer" disabled={busy || !text.trim()}>Добавить</button>
      </form>
      <small className="setting-hint">Звёздочки с двух сторон означают поиск по части имени. Правила действуют сразу, включая ритуал перед игрой.</small>
      <p className="setting-hint guard-help">Здесь правила защиты. По этому списку нельзя определить, какие программы установлены или запущены.</p>
      {list(data.names.filter(n => !data.defaults.includes(n) && !locked.includes(n)), true)}
      <details className="guard-defaults">
        <summary>Предустановленные правила ({data.names.filter(n => data.defaults.includes(n) && !locked.includes(n)).length})</summary>
        <p className="setting-hint">Стандартные шаблоны защищают VPN и сетевые туннели от случайного отключения. Например, v2ray — имя для сравнения, а не результат сканирования.</p>
        {list(data.names.filter(n => data.defaults.includes(n) && !locked.includes(n)), false)}
      </details>
      <button className="btn btn-ghost guard-reset" disabled={busy} onClick={() => save([...new Set([...data.names, ...data.defaults])])}>Вернуть стандартные правила</button>
    </>}
    {ask && data && (
      <Confirm title={`Снять защиту ${ask}?`} action="Снять защиту" busy={busy} note={null} onNo={() => setAsk(null)}
        onYes={() => { const n = ask; setAsk(null); void save(data.names.filter(x => x !== n)); }}>
        <p>Это стандартное правило. Без него Akuma сможет завершать, отключать и убирать из автозагрузки такие программы — например, VPN. Вернуть можно кнопкой «Вернуть стандартные правила».</p>
      </Confirm>
    )}
    <div role="status" className="setting-hint">{note}</div>
  </>;
}
