import { test, expect, type Page } from '@playwright/test';

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => sessionStorage.setItem('akuma.splashSeen', '1'));
});

async function openMonitor(page: Page) {
  await page.goto('/');
  await page.getByRole('tab', { name: /Мониторинг/ }).click();
}

test('shows live cpu', async ({ page }) => {
  await openMonitor(page);
  await expect(page.getByTestId('stat-cpu')).toHaveText(/\d+\s?%/, { timeout: 2000 });
});

test('no gpu → нет данных', async ({ page }) => {
  await page.addInitScript(() => { window.__AKUMA_MOCK__ = { gpu: null }; });
  await openMonitor(page);
  await expect(page.getByTestId('stat-gpu-temp')).toContainText('нет данных');
  await expect(page.getByTestId('stat-gpu-load')).toContainText('нет данных');
});

test('shows limit reason', async ({ page }) => {
  await page.addInitScript(() => { window.__AKUMA_MOCK__ = { limitReasons: ['Лимит мощности'] }; });
  await openMonitor(page);
  await expect(page.getByTestId('limit-badge').filter({ hasText: 'Лимит мощности' })).toBeVisible();
});

test('unknown limits (AMD/Intel) say нет данных, not "nothing"', async ({ page }) => {
  await page.addInitScript(() => { window.__AKUMA_MOCK__ = { limitReasons: null }; });
  await openMonitor(page);
  await expect(page.getByTestId('limits')).toContainText('нет данных');
  await expect(page.getByTestId('limits')).not.toContainText('свободно');
});

test('no limits says the card runs free', async ({ page }) => {
  await page.addInitScript(() => { window.__AKUMA_MOCK__ = { limitReasons: [] }; });
  await openMonitor(page);
  await expect(page.getByTestId('limits')).toContainText('свободно');
});

test('charts are drawn', async ({ page }) => {
  await openMonitor(page);
  await expect(page.getByTestId('chart-cpu').locator('canvas')).toHaveCount(1);
  await expect(page.getByTestId('chart-gpu').locator('canvas')).toHaveCount(1);
});
