import { test, expect, type Page } from '@playwright/test';

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => sessionStorage.setItem('akuma.splashSeen', '1'));
});

const mode = (page: Page) => page.evaluate(() => document.documentElement.dataset.mode ?? '');

/** Open the app and wait until it is on screen, like a person would before typing. */
async function open(page: Page) {
  await page.goto('/');
  await expect(page.getByRole('tab').first()).toBeVisible();
}

test('typing AKUMA awakens demon', async ({ page }) => {
  await open(page);
  await page.keyboard.type('akuma');
  await expect.poll(() => mode(page)).toBe('demon');
  await expect(page.getByRole('tab', { name: 'Логово' })).toBeVisible();
  expect(await page.evaluate(() => localStorage.getItem('akuma.awakenings'))).toBe('1');
});

test('awakening stamps a seal', async ({ page }) => {
  await open(page);
  await page.keyboard.type('akuma');
  await expect(page.getByTestId('toast').filter({ hasText: 'Демон пробуждён' })).toBeVisible({ timeout: 4000 });
  await expect(page.getByTestId('awakenings')).toContainText('1');
});

test('typing again puts demon to sleep', async ({ page }) => {
  await open(page);
  await page.keyboard.type('akuma');
  await expect.poll(() => mode(page)).toBe('demon');
  await page.waitForTimeout(3200); // let the awakening finish
  await page.keyboard.type('akuma');
  await expect.poll(() => mode(page)).toBe('');
  await expect(page.getByRole('tab', { name: 'Главная' })).toBeVisible();
});

test('seven clicks on mask', async ({ page }) => {
  await page.goto('/');
  const logo = page.getByTestId('oni-logo');
  for (let i = 0; i < 7; i++) await logo.click();
  await expect.poll(() => mode(page)).toBe('demon');
});

test('typing in input does not trigger', async ({ page }) => {
  await page.goto('/');
  await page.evaluate(() => {
    const input = document.createElement('input');
    input.id = 'probe';
    document.body.appendChild(input);
  });
  await page.locator('#probe').fill('');
  await page.locator('#probe').pressSequentially('akuma');
  await page.waitForTimeout(400);
  expect(await mode(page)).toBe('');
});

test('reduced motion short version', async ({ page }) => {
  await page.addInitScript(() => {
    const w = window as unknown as { __rainSeen: boolean };
    w.__rainSeen = false;
    new MutationObserver(() => {
      if (document.querySelector('[data-testid="kanji-rain"]')) w.__rainSeen = true;
    }).observe(document, { childList: true, subtree: true });
  });
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await open(page);
  await page.keyboard.type('akuma');
  await expect.poll(() => mode(page)).toBe('demon');
  await page.waitForTimeout(1500);
  await expect(page.locator('[data-testid="kanji-rain"]')).toHaveCount(0);
  expect(await page.evaluate(() => (window as unknown as { __rainSeen: boolean }).__rainSeen)).toBe(false);
});

test('demon mode survives reload', async ({ page }) => {
  await open(page);
  await page.keyboard.type('akuma');
  await expect.poll(() => mode(page)).toBe('demon');
  await page.reload();
  await expect.poll(() => mode(page)).toBe('demon');
  await expect(page.getByRole('tab', { name: 'Логово' })).toBeVisible();
});
