import { test, expect, type Page } from '@playwright/test';

/** Records whether the splash was ever in the DOM. */
async function watchSplash(page: Page) {
  await page.addInitScript(() => {
    const w = window as unknown as { __splashSeen: boolean };
    w.__splashSeen = false;
    new MutationObserver(() => {
      if (document.querySelector('[data-testid="splash"]')) w.__splashSeen = true;
    }).observe(document, { childList: true, subtree: true });
  });
}
const seen = (page: Page) => page.evaluate(() => (window as unknown as { __splashSeen: boolean }).__splashSeen);

test('splash plays once per session', async ({ page }) => {
  await page.goto('/');
  await expect(page.getByTestId('splash')).toBeVisible();
  await expect(page.getByTestId('splash')).toHaveCount(0, { timeout: 2000 });
  await page.reload();
  await page.waitForTimeout(300);
  await expect(page.getByTestId('splash')).toHaveCount(0);
});

test('click skips splash', async ({ page }) => {
  await page.goto('/');
  await page.getByTestId('splash').click();
  await expect(page.getByTestId('splash')).toHaveCount(0, { timeout: 400 });
});

test('reduced motion: no splash', async ({ page }) => {
  await watchSplash(page);
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await page.goto('/');
  await page.waitForTimeout(500);
  expect(await seen(page)).toBe(false);
});

test('window restored from tray skips splash', async ({ page }) => {
  await watchSplash(page);
  await page.goto('/?warm=1');
  await page.waitForTimeout(500);
  expect(await seen(page)).toBe(false);
});
