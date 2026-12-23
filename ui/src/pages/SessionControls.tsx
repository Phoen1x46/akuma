import { useState } from 'react';
import { invoke, type NvidiaProfile, type NvidiaGame, type NvidiaStatus, type SessionRecord, type TweaksList, type TweakView } from '../bridge';

export function SessionControls({session}: {session:SessionRecord}) {
  const [open, setOpen] = useState(false);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState('');
  const [profile, setProfile] = useState<NvidiaProfile>();
  const [create, setCreate] = useState(false);
  const [flip, setFlip] = useState<TweakView>();
  const [dvr, setDvr] = useState<TweakView>();
  const [choice, setChoice] = useState(-1);
  const [hint, setHint] = useState('');
  const exe = session.exe?.toLowerCase();
  const limit = profile?.friendly.find(item => item.key === 'frl');
  const target = Math.max(30, Math.floor(session.summary.low1Fps / 5) * 5);
  function show(p:NvidiaProfile) {
    if (p.isGlobal || !p.apps.some(a => a.toLowerCase().split(/[\\/]/).pop() === exe)) throw Error('Профиль не соответствует игре. Проверь список приложений в разделе NVIDIA.');
    setProfile(p); setCreate(false);
    setChoice(p.friendly.find(item => item.key === 'frl')?.current ?? -1);
  }
  async function run(work:()=>Promise<void>) {
    if (busy) return;
    setBusy(true); setMessage('');
    try { await work(); }
    catch (e) { setMessage(e instanceof Error ? e.message : 'Не удалось изменить настройки'); }
    finally { setBusy(false); }
  }
  async function load() {
    setOpen(true);
    const list = await invoke<TweaksList>('tweaks.list').catch(() => null);
    if (list && !list.journalBroken) {
      setDvr(list.tweaks.find(x => x.id === 'gamedvr-off' && x.state !== 'unavailable'));
      setFlip(list.tweaks.find(x => x.id === 'windowed-flip' && x.state !== 'unavailable'));
    }
    if (!exe) { setHint('В записи нет имени файла игры.'); return; }
    const status = await invoke<NvidiaStatus>('nvidia.status').catch(() => null);
    if (!status) { setHint('Драйвер NVIDIA не ответил. Проверь его на вкладке NVIDIA.'); return; }
    if (!status.available) { setHint('На этом ПК выбери лимит в настройках самой игры.'); return; }
    if (!status.admin || status.journalBroken) { setHint('Изменение профиля недоступно. Проверь права и журнал NVIDIA.'); return; }
    const game = (await invoke<NvidiaGame[]>('nvidia.games')).find(g => g.exe.toLowerCase() === exe);
    if (!game) { setHint('Файл игры не найден в списке профилей.'); return; }
    if (!game.profile) { setCreate(true); return; }
    show(await invoke<NvidiaProfile>('nvidia.profile', {name:game.profile}));
  }
  const cpu = session.advice.includes('cpu');
  return <section className="card chamfer session-controls">
    <h3 className="card-title">Настроить игру</h3>
    <p>{cpu ? 'При упоре в процессор начни с лимита кадров и снизь дальность прорисовки.' : 'Лимит кадров может уменьшить скачки времени кадра и нагрев.'}</p>
    {session.summary.low1Fps >= 30 && <small>Ориентир по 1 % low этой сессии — {target} FPS. Сравни плавность в следующей игре.</small>}
    {!open ? <button className="btn btn-crimson chamfer" onClick={() => run(load)}>Подобрать настройки</button> : <>
      {busy && <small role="status">Обработка…</small>}
      {hint && <small>{hint}</small>}
      {create && <button className="btn btn-ghost" disabled={busy} onClick={() => run(async () => show(await invoke<NvidiaProfile>('nvidia.createProfile',{game:session.game,exe:session.exe})))}>Создать профиль NVIDIA для {exe}</button>}
      {profile && limit && <>
        <strong>Лимит FPS · {profile.name}</strong>
        <small>Профиль NVIDIA действует на {profile.apps.join(', ')}. После изменения перезапусти игру.</small>
        <div className="session-actions">
          <select aria-label="Лимит FPS" value={choice} onChange={e => setChoice(Number(e.target.value))} disabled={busy}>
            {limit.current < 0 && <option value={-1}>{limit.currentText}</option>}
            {limit.choices.map((c,i) => <option key={c} value={i}>{c}</option>)}
          </select>
          <button className="btn btn-crimson chamfer" disabled={busy || choice < 0 || choice === limit.current} onClick={() => run(async () => {
            show(await invoke<NvidiaProfile>('nvidia.choose',{profile:profile.name,key:'frl',choice})); setMessage('Лимит сохранён в профиле NVIDIA.');
          })}>Применить лимит</button>
          {limit.canRevert && <button className="btn btn-ghost" disabled={busy} onClick={() => run(async () => {
            show(await invoke<NvidiaProfile>('nvidia.revert',{profile:profile.name,key:'frl'})); setMessage('Лимит восстановлен.');
          })}>Вернуть лимит</button>}
        </div>
      </>}
      {flip && <>
        <strong>Оконные игры · Windows 11</strong>
        <small>Для всех игр DirectX 10 и 11 в окне или без рамки. При мерцании или проблемах с захватом изображения верни прежнюю настройку.</small>
        {flip.state === 'applied' && !flip.canRevert ? <small>Уже включено</small> :
          <button className="btn btn-ghost" disabled={busy} onClick={() => run(async () => {
            setFlip(await invoke<TweakView>(flip.canRevert ? 'tweaks.revert' : 'tweaks.apply',{id:flip.id}));
            setMessage('Настройки оконных игр обновлены. Перезапусти игру.');
          })}>{flip.canRevert ? 'Вернуть оконный режим' : 'Включить оптимизацию оконных игр'}</button>}
      </>}
      {dvr && <>
        <strong>Запись клипов Xbox · все игры</strong>
        <small>При отключении нельзя сохранить последние минуты игры. Статистика Akuma продолжит записываться.</small>
        {dvr.state === 'applied' && !dvr.canRevert ? <small>Уже отключена</small> :
          <button className="btn btn-ghost" disabled={busy} onClick={() => run(async () => {
            setDvr(await invoke<TweakView>(dvr.canRevert ? 'tweaks.revert' : 'tweaks.apply',{id:dvr.id}));
            setMessage('Настройка записи обновлена.');
          })}>{dvr.canRevert ? 'Откатить изменение записи' : 'Отключить фоновую запись Xbox'}</button>}
      </>}
      {message && <small role="status">{message}</small>}
    </>}
  </section>;
}
