import { useEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { invoke, type NvidiaGame, type NvidiaProfile, type NvidiaStatus } from '../../bridge';
import { PageHeader } from '../../components/PageHeader';
import { stamp } from '../../components/Stamp';
import { fail } from '../clean/common';
import { FriendlyMode } from './FriendlyMode';
import { FullMode } from './FullMode';
import { ProfilePicker, type Pick } from './ProfilePicker';
import { TweaksPage } from '../TweaksPage';
import { useAppInfo } from '../../hooks/hooks';
import './nvidia.css';

const MONTHS = ['января', 'февраля', 'марта', 'апреля', 'мая', 'июня', 'июля', 'августа', 'сентября', 'октября', 'ноября', 'декабря'];

/** «9 декабря, 18:30» from …\nvidia-20261209-183005.txt */
export function backupTime(path: string): string {
  const m = /nvidia-(\d{4})(\d{2})(\d{2})-(\d{2})(\d{2})/.exec(path);
  return m ? `${Number(m[3])} ${MONTHS[Number(m[2]) - 1]}, ${m[4]}:${m[5]}` : path;
}

export type Write = (method: string, params: Record<string, unknown>) => Promise<boolean>;

export function NvidiaPage() {
  const info = useAppInfo();
  const [status, setStatus] = useState<NvidiaStatus | null>(null);
  const [games, setGames] = useState<NvidiaGame[]>([]);
  const [pick, setPick] = useState<Pick | null>(null);
  const [profile, setProfile] = useState<NvidiaProfile | null>(null);
  const [mode, setMode] = useState<'friendly' | 'full'>('friendly');
  const [busy, setBusy] = useState(false);
  const [asking, setAsking] = useState(false);

  /** The profile on screen should be the last one asked for: a late reply for another one is dropped. */
  const wanted = useRef<string | null>(null);
  const open = async (name: string) => {
    wanted.current = name;
    try {
      const p = await invoke<NvidiaProfile>('nvidia.profile', { name });
      if (wanted.current === name) setProfile(p);
    } catch (e) {
      if (wanted.current === name) setProfile(null);
      fail(e);
    }
  };
  const loadGames = () => invoke<NvidiaGame[]>('nvidia.games').then(setGames).catch(fail);

  useEffect(() => {
    invoke<NvidiaStatus>('nvidia.status').then(s => {
      setStatus(s);
      if (!s.available || !s.global) return;
      setPick({ kind: 'profile', name: s.global });
      void open(s.global);
      void loadGames();
    }).catch(() => setStatus({available:false, admin:false, backup:null, global:null, error:'Драйвер NVIDIA не ответил.'}));
  }, []);

  const select = (p: Pick) => {
    setPick(p);
    if (p.kind === 'profile') void open(p.name);
    else { wanted.current = null; setProfile(null); }
  };

  /** Every change answers with the profile as it is now; the first one of a session also made a backup. */
  const write: Write = async (method, params) => {
    setBusy(true);
    try {
      const next = await invoke<NvidiaProfile>(method, params);
      if (next.backup && next.backup !== status?.backup) {
        stamp({ kanji: '写', title: 'Резервная копия сохранена', text: 'Перед первым изменением Akuma сохранила все профили NVIDIA' }, 6000);
        setStatus(s => s && { ...s, backup: next.backup });
      }
      if (method === 'nvidia.createProfile') { wanted.current = next.name; setPick({ kind: 'profile', name: next.name }); }
      if (wanted.current === next.name) setProfile(next);
      return true;
    } catch (e) { fail(e); return false; }
    finally { setBusy(false); }
  };

  const create = async (game: string, exe: string) => {
    if (await write('nvidia.createProfile', { game, exe })) void loadGames();
  };

  const restore = async () => {
    setAsking(false);
    setBusy(true);
    try {
      setStatus(await invoke<NvidiaStatus>('nvidia.restoreBackup'));
      stamp({ kanji: '戻', title: 'Профили NVIDIA вернулись к копии',
        text: 'Настройки до возврата тоже сохранены — «Вернуть как было» ещё раз отменит возврат' }, 7000);
      if (profile) await open(profile.name);
      void loadGames();
    } catch (e) { fail(e); }
    finally { setBusy(false); }
  };

  if (!status) return <div className="nvidia" />;

  if (!status.available) return <TweaksPage graphics={{ gpu: info?.gpu || 'Видеоадаптер', error: status.error }} />;

  return (
    <div className="nvidia">
      <PageHeader title="NVIDIA" kanji="緑" kicker="Сила зелёного демона">
        <p className="lead">
          Настройки драйвера NVIDIA для всех игр и для каждой отдельно. Перед первым изменением Akuma сохраняет
          <em> резервную копию всех профилей</em>, а каждую настройку можно откатить.
        </p>
      </PageHeader>

        <>
          {!status.admin && (
            <div className="tw-note chamfer" data-stagger data-testid="nv-admin">
              <span className="tw-note-seal" aria-hidden="true">権</span>
              <span>
                <b>Akuma запущена без прав администратора</b>
                <small>Смотреть настройки можно, а менять их драйвер не даст.</small>
              </span>
            </div>
          )}
          {status.journalBroken && (
            <div className="tw-note chamfer" data-stagger data-testid="nv-journal">
              <span className="tw-note-seal" aria-hidden="true">損</span>
              <span>
                <b>Журнал изменений NVIDIA был повреждён</b>
                <small>Он сохранён рядом как nvidia-journal.json.broken. Прежние изменения нельзя откатить по одному, но резервные копии на месте.</small>
              </span>
            </div>
          )}
          <div className="nv-layout" data-stagger>
            <ProfilePicker global={status.global!} games={games} pick={pick} onPick={select} />
            <section className="nv-main">
              {pick?.kind === 'create' ? (
                <div className="card chamfer-lg nv-create">
                  <span className="nv-create-kanji" aria-hidden="true">新</span>
                  <h2 className="card-title">У {pick.game} нет своего профиля NVIDIA</h2>
                  <p>Сейчас игра берёт настройки из глобального профиля. Akuma создаст профиль «{pick.game}» для {pick.exe} — в нём
                    можно менять настройки только для этой игры.</p>
                  <button type="button" className="btn btn-crimson chamfer" disabled={busy || !status.admin}
                    onClick={() => create(pick.game, pick.exe)}>Создать профиль</button>
                </div>
              ) : profile && (
                <>
                  <div className="nv-profile-head">
                    <div>
                      <div className="kicker">{profile.isGlobal ? 'Для всех игр' : 'Профиль игры'}</div>
                      <h2 className="nv-profile-name" data-testid="nv-profile-name">
                        {profile.isGlobal ? 'Глобальный профиль' : profile.name}
                      </h2>
                      {profile.apps.length > 0 && (
                        <div className="nv-apps" data-testid="nv-apps">{profile.apps.map(a => <code key={a}>{a}</code>)}</div>
                      )}
                    </div>
                    <div className="nv-modes" role="group" aria-label="Режим">
                      {(['friendly', 'full'] as const).map(m => (
                        <button key={m} type="button" className={`chamfer ${mode === m ? 'on' : ''}`} aria-pressed={mode === m}
                          onClick={() => setMode(m)}>{m === 'friendly' ? 'Понятный' : 'Полный'}</button>
                      ))}
                    </div>
                  </div>
                  {mode === 'friendly'
                    ? <FriendlyMode profile={profile} locked={busy || !status.admin} write={write} />
                    : <FullMode profile={profile} locked={busy || !status.admin} write={write} />}
                </>
              )}
            </section>
          </div>

          <div className="nv-backup chamfer" data-testid="nv-backup">
            <span className="nv-backup-seal" aria-hidden="true">写</span>
            <span>{status.backup ? <>Резервная копия: <b>{backupTime(status.backup)}</b></> : 'Резервной копии ещё нет — Akuma сделает её перед первым изменением'}</span>
            <button type="button" className="btn btn-ghost chamfer" disabled={!status.backup || busy || !status.admin}
              onClick={() => setAsking(true)}>Вернуть как было</button>
          </div>
        </>

      {asking && status.backup && createPortal(
        <div className="tw-dialog-back" role="presentation">
          <div className="tw-dialog card chamfer-lg" role="dialog" aria-modal="true" aria-labelledby="nv-confirm-title" data-testid="nv-confirm">
            <h3 className="card-title" id="nv-confirm-title">Вернуть профили NVIDIA?</h3>
            <p>Все профили NVIDIA вернутся к копии от {backupTime(status.backup)}. Изменения, сделанные после неё — в Akuma, в приложении
              NVIDIA или в игре, — пропадут.</p>
            <div className="tw-dialog-actions">
              <button type="button" className="btn btn-crimson chamfer" onClick={restore}>Вернуть</button>
              <button type="button" className="btn btn-ghost chamfer" onClick={() => setAsking(false)}>Отмена</button>
            </div>
          </div>
        </div>,
        document.body,
      )}
    </div>
  );
}
