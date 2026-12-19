import { test, expect, type Page } from '@playwright/test';

declare global {
  interface Window { __AKUMA_MOCK_CALLS__?: Record<string, number> }
}

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => sessionStorage.setItem('akuma.splashSeen', '1'));
});

/** Calls the bridge from inside the page (Vite serves the module source in tests). */
function invoke<T>(page: Page, method: string, params?: unknown): Promise<T> {
  return page.evaluate(
    `import('/src/bridge.ts').then(b => b.invoke(${JSON.stringify(method)}, ${JSON.stringify(params ?? null)}))`,
  ) as Promise<T>;
}

async function openGames(page: Page) {
  await page.goto('/');
  await page.getByRole('tab', { name: /Игры/ }).click();
}

test('games tab shows session cards', async ({ page }) => {
  await openGames(page);
  await expect(page.getByTestId('session-card')).toHaveCount(9);
  await expect(page.getByTestId('games-total')).toContainText('Сессий: 9');
  await expect(page.getByTestId('games-total')).toContainText('Наиграно: 9 ч 5 мин');
});

test('rank S card is rare', async ({ page }) => {
  await openGames(page);
  const s = page.locator('[data-testid=session-card][data-rank="S"]');
  await expect(s).toHaveCount(2);
  await expect(s.first()).toHaveClass(/rare/);
  await expect(page.locator('[data-testid=session-card][data-rank="B"]').first()).not.toHaveClass(/rare/);
});

test('filter by game', async ({ page }) => {
  await openGames(page);
  await page.getByRole('button', { name: 'Fortnite', exact: true }).click();
  await expect(page.getByTestId('session-card')).toHaveCount(3);
  await expect(page.getByTestId('games-total')).toContainText('Сессий: 3');
  await page.getByRole('button', { name: 'Все игры', exact: true }).click();
  await expect(page.getByTestId('session-card')).toHaveCount(9);
});

test('empty state explains minimum duration', async ({ page }) => {
  await page.addInitScript(() => { window.__AKUMA_MOCK__ = { noSessions: true }; });
  await openGames(page);
  await expect(page.getByTestId('games-empty')).toContainText('Пока ни одной сессии');

});

test('admin warning shown when recording unavailable', async ({ page }) => {
  await page.addInitScript(() => { window.__AKUMA_MOCK__ = { adminMissing: true }; });
  await openGames(page);
  await expect(page.getByTestId('admin-warning')).toContainText('Запись игр недоступна');
});

test('no admin warning normally', async ({ page }) => {
  await openGames(page);
  await expect(page.getByTestId('session-card')).toHaveCount(9);
  await expect(page.getByTestId('admin-warning')).toHaveCount(0);
});

const card = (page: Page, game: string, rank: string) =>
  page.locator(`[data-testid=session-card][data-rank="${rank}"]`).filter({ hasText: game });

test('card flips into session view', async ({ page }) => {
  await openGames(page);
  await card(page, 'Dota 2', 'S').click();
  const view = page.getByTestId('session-view');
  await expect(view).toBeVisible();
  await expect(view).toHaveClass(/flip-in/);
  await expect(view.getByTestId('sv-game')).toHaveText('Dota 2');
  await expect(view.getByTestId('sv-stats')).toContainText('158');
  await expect(view.getByTestId('chart-fps').locator('canvas')).toHaveCount(1);
  await view.getByRole('button', { name: /Назад/ }).click();
  await expect(page.getByTestId('session-card')).toHaveCount(9);
});

test('dips listed with cause text', async ({ page }) => {
  await openGames(page);
  await card(page, 'Cyberpunk 2077', 'D').click();
  const dips = page.getByTestId('dip');
  await expect(dips).toHaveCount(5);
  await expect(dips.first()).toContainText('Видеокарта упёрлась в лимит температуры');
  await expect(dips.first()).toContainText(/с \d+ до \d+ FPS/);
  await expect(page.getByTestId('advice')).toHaveCount(3);
  await expect(page.getByTestId('advice').first()).toContainText('Почисти от пыли');
});

test('protected culprit shows lock and no advice', async ({ page }) => {
  await openGames(page);
  await card(page, 'Counter-Strike 2', 'A').click();
  const vpn = page.getByTestId('culprit').filter({ hasText: 'AmneziaVPN' });
  await expect(vpn).toContainText('Защищено');
  await expect(vpn).not.toContainText('Закрой');
  const chrome = page.getByTestId('culprit').filter({ hasText: 'chrome' });
  await expect(chrome).toContainText('Закрой её перед игрой');
  await expect(chrome).not.toContainText('Защищено');
  const defender = page.getByTestId('culprit').filter({ hasText: 'MsMpEng' });
  await expect(defender).toContainText('Это часть Windows');
  await expect(defender).not.toContainText('Закрой');
});

test('a session file from an older Akuma still opens', async ({ page }) => {
  await page.addInitScript(() => { window.__AKUMA_MOCK__ = { legacySessions: true }; });
  await openGames(page);
  await card(page, 'Counter-Strike 2', 'A').click();
  await expect(page.getByTestId('chart-fps')).toBeVisible();
  await expect(page.getByText('Фоновые программы не мешали.')).toBeVisible();
});

test('delete asks then removes', async ({ page }) => {
  await openGames(page);
  await card(page, 'Fortnite', 'B').first().click();
  await page.getByRole('button', { name: 'Удалить сессию' }).click();
  await expect(page.getByTestId('delete-confirm')).toContainText('Удалить эту сессию навсегда?');
  await page.getByRole('button', { name: 'Отмена' }).click();
  await expect(page.getByTestId('delete-confirm')).toHaveCount(0);
  await page.getByRole('button', { name: 'Удалить сессию' }).click();
  await page.getByRole('button', { name: 'Да, удалить' }).click();
  await expect(page.getByTestId('toast')).toContainText('Сессия удалена');
  await expect(page.getByTestId('session-card')).toHaveCount(8);
});

test('reduced motion skips flip', async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem('akuma.reducedMotion', '1'));
  await openGames(page);
  await card(page, 'Dota 2', 'S').click();
  const view = page.getByTestId('session-view');
  await expect(view).toBeVisible();
  await expect(view).not.toHaveClass(/flip-in/);
});

test('recording badge appears while recording', async ({ page }) => {
  await page.addInitScript(() => { window.__AKUMA_MOCK__ = { recording: true }; });
  await page.goto('/');
  const badge = page.getByTestId('rec-badge');
  await expect(badge).toContainText('Dota 2');
  await expect(badge).toContainText(/\d+ FPS/);
  await badge.click();
  await expect(page.getByRole('tab', { name: /Мониторинг/ })).toHaveAttribute('aria-selected', 'true');
});

test('no recording badge without a game', async ({ page }) => {
  await page.goto('/');
  await expect(page.getByTestId('oni-logo')).toBeVisible();
  await expect(page.getByTestId('rec-badge')).toHaveCount(0);
});

test('monitor shows game card while recording', async ({ page }) => {
  await page.addInitScript(() => { window.__AKUMA_MOCK__ = { recording: true }; });
  await page.goto('/');
  await page.getByRole('tab', { name: /Мониторинг/ }).click();
  const card = page.getByTestId('game-card');
  await expect(card).toContainText('Dota 2');
  await expect(card.getByTestId('game-fps')).toHaveText(/^\d+$/);
  await expect(card).toContainText('1 % low');
});

test('widget toggle calls host', async ({ page }) => {
  await page.goto('/');
  await page.getByRole('tab', { name: /Мониторинг/ }).click();
  const toggle = page.getByTestId('widget-toggle');
  await expect(toggle).toHaveAttribute('aria-pressed', 'false');
  await toggle.click();
  await expect(toggle).toHaveAttribute('aria-pressed', 'true');
  expect(await page.evaluate(() => window.__AKUMA_MOCK_CALLS__?.['widget.toggle'])).toBe(1);
  await toggle.click();
  await expect(toggle).toHaveAttribute('aria-pressed', 'false');
});

test('bridge lists sessions from mock', async ({ page }) => {
  await page.goto('/');
  const list = await invoke<{ id: string; rank: string; source: string }[]>(page, 'games.list');
  expect(list).toHaveLength(9);
  expect(new Set(list.map(s => s.rank))).toEqual(new Set(['S', 'A', 'B', 'C', 'D']));
  expect(list.every(s => s.source === 'akuma')).toBeTruthy();

  const one = await invoke<{ id: string; dips: unknown[] } | null>(page, 'games.get', { id: list[0].id });
  expect(one?.id).toBe(list[0].id);
  expect(await invoke(page, 'games.get', { id: 'nope' })).toBeNull();
});

test('returning from tray clears stale recording in Games and title bar', async ({ page }) => {
  await page.addInitScript(() => { window.__AKUMA_MOCK__ = { recording: true }; });
  await openGames(page);
  const current = page.getByRole('region', { name: 'Текущая сессия' });
  await expect(current).toContainText('Dota 2');
  await page.evaluate(() => {
    window.__AKUMA_MOCK__ = { recording: false };
    window.dispatchEvent(new Event('focus'));
  });
  await expect(current).toHaveCount(0);
  await expect(page.getByTestId('rec-badge')).toHaveCount(0);
});

test('prepare a background program from a session without closing it', async ({ page }) => {
  await openGames(page);
  await card(page, 'Counter-Strike 2', 'A').click();
  const row = page.getByTestId('culprit').filter({hasText:'chrome'});
  await expect(page.getByTestId('culprit').filter({hasText:/MsMpEng|AmneziaVPN/}).getByRole('button')).toHaveCount(0);
  await row.getByText('Проверить для ритуала').click();
  await expect(row).toContainText('chrome.exe');
  await row.getByText('Добавить в ритуал').click();
  await expect(row).toContainText('Сейчас программа продолжает работать');
  expect(await invoke(page, 'ritual.get')).toMatchObject({programs:[{name:'chrome'}],active:null});
  await row.getByText('Убрать из ритуала').click();
  await expect(row).toContainText('Убрано из ритуала');
  expect(await invoke(page, 'ritual.get')).toMatchObject({programs:[],active:null});
});
