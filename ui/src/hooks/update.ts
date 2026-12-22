// New versions of Akuma: at most one question a day to GitHub, and only when the user has not switched it off.
import { invoke, type AkumaUpdate } from '../bridge';

const OFF = 'akuma.updateCheck';
const LAST = 'akuma.updateCheckedAt';
const DAY = 24 * 3600 * 1000;

export const updateCheckOn = () => localStorage.getItem(OFF) !== '0';
export const setUpdateCheck = (on: boolean) => localStorage.setItem(OFF, on ? '1' : '0');

export async function checkAkuma(): Promise<AkumaUpdate> {
  const u = await invoke<AkumaUpdate>('app.checkUpdate');
  localStorage.setItem(LAST, String(Date.now()));
  return u;
}

/** The newer version's number, or null: nothing new, switched off, or already asked today. */
export async function dailyCheck(): Promise<string | null> {
  if (!updateCheckOn() || Date.now() - Number(localStorage.getItem(LAST) ?? 0) < DAY) return null;
  const u = await checkAkuma();
  return u.newer ? u.latest : null;
}
