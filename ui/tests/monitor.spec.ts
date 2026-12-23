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

test('a late frame does not make the number shoot past its values', async ({ page }) => {
  // on a busy PC the frame time handed to the animation is older than the moment it was started
  await page.addInitScript(() => {
    const raf = window.requestAnimationFrame.bind(window);
    window.requestAnimationFrame = cb => raf(t => cb(t - 100));
  });
  await openMonitor(page);
  const seen = await page.getByTestId('stat-cpu').evaluate(el => new Promise<number[]>(done => {
    const values: number[] = [];
    const watch = new MutationObserver(() => values.push(parseFloat(el.textContent!.replace('−', '-').replace(',', '.'))));
    watch.observe(el, { childList: true, characterData: true, subtree: true });
    setTimeout(() => { watch.disconnect(); done(values); }, 5000);
  }));
  expect(seen.length).toBeGreaterThan(5);
  // the mock load moves between 12 and 36 %
  expect(Math.min(...seen)).toBeGreaterThanOrEqual(12);
  expect(Math.max(...seen)).toBeLessThanOrEqual(36);
});
