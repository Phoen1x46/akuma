import { test, expect, type Page } from '@playwright/test';

type Opts = { autostart?: boolean; portable?: boolean; newAkuma?: boolean; updateFails?: boolean; noSessions?: boolean; recording?: boolean; adminMissing?: boolean };

async function open(page: Page, o: Opts = {}) {
  await page.addInitScript(x => {
    sessionStorage.setItem('akuma.splashSeen', '1');
    (window as unknown as { __AKUMA_MOCK__: Opts }).__AKUMA_MOCK__ = x;
  }, o);
  await page.goto('/');
}
const tab = (page: Page, name: RegExp) => page.getByRole('tab', { name }).click();
const calls = (page: Page, m: string) =>
  page.evaluate(x => (window as unknown as { __AKUMA_MOCK_CALLS__?: Record<string, number> }).__AKUMA_MOCK_CALLS__?.[x] ?? 0, m);

test('home offers autostart when it is off and turns it on', async ({ page }) => {
  await open(page);
  const status = page.getByTestId('rec-status');
  await expect(status).toContainText('не запускается вместе с Windows');
  await status.getByRole('button', { name: 'Включить автозапуск' }).click();
  await expect(status).toContainText('Просто запусти игру');
  await expect(status.getByRole('button')).toHaveCount(0);
  await tab(page, /Настройки/);
  await expect(page.getByRole('switch', { name: 'Запускать вместе с Windows' })).toHaveAttribute('aria-checked', 'true');
});

test('a copy that is not installed cannot start with Windows', async ({ page }) => {
  await open(page, { portable: true });
  await expect(page.getByTestId('rec-status').getByRole('button')).toHaveCount(0);
  await tab(page, /Настройки/);
  await expect(page.getByRole('switch', { name: 'Запускать вместе с Windows' })).toBeDisabled();
});

test('home shows recording and missing rights', async ({ page }) => {
  await open(page, { recording: true });
  await expect(page.getByTestId('rec-status')).toContainText('Идёт запись');
});

test('home says when recording is impossible', async ({ page }) => {
  await open(page, { adminMissing: true });
  await expect(page.getByTestId('rec-status')).toContainText('Запись недоступна');
});

test('last match opens its breakdown', async ({ page }) => {
  await open(page);
  const last = page.getByTestId('last-match');
  await expect(last).toContainText('Dota 2');
  await expect(last).toContainText('Просадок не было');
  await last.getByRole('button', { name: 'Открыть разбор' }).click();
  await expect(page.getByTestId('sv-game')).toContainText('Dota 2');
  // the next visit to «Игры» starts from the collection again
  await tab(page, /Главная/);
  await expect(page.getByTestId('last-match')).toBeVisible();
  await tab(page, /Игры/);
  await expect(page.getByTestId('session-card').first()).toBeVisible();
});

test('no matches yet', async ({ page }) => {
  await open(page, { noSessions: true });
  await expect(page.getByTestId('last-match')).toContainText('Пока ни одной записи');
});

test('compares two matches of the same game', async ({ page }) => {
  await open(page);
  await page.getByRole('button', { name: 'Открыть разбор' }).click();
  const cmp = page.getByTestId('compare');
  await expect(cmp.locator('option')).toHaveCount(2); // the prompt and the other Dota 2 match
  await cmp.getByRole('combobox').selectOption({ index: 1 });
  await expect(cmp.getByRole('row', { name: /1 % low/ })).toContainText('+50 лучше');
  await expect(cmp.getByRole('row', { name: /Просадок в час/ })).toContainText('лучше');
});

test('starters pick only low-risk game tweaks', async ({ page }) => {
  await open(page);
  await tab(page, /Оптимизация/);
  await page.getByTestId('tweak-starters').getByRole('button').click();
  await expect(page.getByTestId('tweak-batch')).toContainText('Применить выбранные (3)');
});

test('new version: asked once a day, can be switched off', async ({ page }) => {
  await open(page, { newAkuma: true });
  await expect(page.getByTestId('toast').filter({ hasText: 'Вышла Akuma 0.9.7' })).toBeVisible();
  await page.reload();
  await expect(page.getByTestId('rec-status')).toBeVisible();
  expect(await calls(page, 'app.checkUpdate')).toBe(0);
  await tab(page, /Настройки/);
  await page.getByRole('switch', { name: 'Сообщать о новой версии' }).click();
  await page.evaluate(() => localStorage.removeItem('akuma.updateCheckedAt'));
  await page.reload();
  await expect(page.getByTestId('app-version')).toBeVisible();
  expect(await calls(page, 'app.checkUpdate')).toBe(0);
  await page.getByRole('button', { name: 'Проверить новую версию' }).click();
  await page.getByRole('button', { name: 'Открыть страницу загрузки' }).click();
  expect(await calls(page, 'app.openReleases')).toBe(1);
});

test('no answer from GitHub is said plainly', async ({ page }) => {
  await open(page, { updateFails: true });
  await tab(page, /Настройки/);
  await page.getByRole('button', { name: 'Проверить новую версию' }).click();
  await expect(page.getByText('Не удалось связаться с GitHub')).toBeVisible();
});
