import { test, expect, type Page } from '@playwright/test';

type Opts = { perfectPc?: boolean; newSeal?: boolean; healthFails?: boolean };

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => sessionStorage.setItem('akuma.splashSeen', '1'));
});

async function openHome(page: Page, o: Opts = {}) {
  await page.addInitScript(x => { (window as unknown as { __AKUMA_MOCK__: Opts }).__AKUMA_MOCK__ = x; }, o);
  await page.goto('/');
}

const health = (page: Page) => page.getByTestId('health');
const issue = (page: Page, text: string) => page.getByTestId('health-issue').filter({ hasText: text });
const seal = (page: Page, title: string) => page.getByTestId('seal').filter({ hasText: title });

test('shows score and issues', async ({ page }) => {
  await openHome(page);
  await expect(page.getByTestId('health-score')).toHaveText('79');
  await expect(health(page)).toContainText('Есть над чем поработать');
  await expect(page.getByTestId('health-issue')).toHaveCount(3);
  await expect(issue(page, 'Проблемные устройства: 1')).toContainText('−15');
});

test('fix opens the tab', async ({ page }) => {
  await openHome(page);
  await issue(page, 'Можно применить игровые твики').getByRole('button', { name: 'Посмотреть' }).click();
  await expect(page.getByRole('tab', { name: /Оптимизация/ })).toHaveAttribute('aria-selected', 'true');
});

test('perfect pc has no issues', async ({ page }) => {
  await openHome(page, { perfectPc: true });
  await expect(page.getByTestId('health-score')).toHaveText('100');
  await expect(page.getByTestId('health-issue')).toHaveCount(0);
  await expect(health(page)).toContainText('Мешать нечему');
});

test('seals earned and locked', async ({ page }) => {
  await openHome(page);
  await expect(page.getByTestId('seal')).toHaveCount(8);
  await expect(seal(page, 'Первый клинок')).toHaveClass(/earned/);
  await expect(seal(page, 'Первый клинок')).toContainText('8 декабря');
  await expect(seal(page, 'Страж')).not.toHaveClass(/earned/);
  await expect(seal(page, 'Страж')).toContainText('Довести здоровье ПК до 90');
  await expect(page.getByTestId('seals')).toContainText('3 из 8');
});

test('new seal is stamped', async ({ page }) => {
  await openHome(page, { newSeal: true });
  await expect(page.getByTestId('toast').filter({ hasText: 'Новая печать: Зелёный демон' })).toBeVisible();
  await expect(seal(page, 'Зелёный демон')).toHaveClass(/earned/);
});

test('check again recomputes', async ({ page }) => {
  await openHome(page);
  await expect(page.getByTestId('health-score')).toHaveText('79');
  await page.getByRole('button', { name: 'Проверить снова' }).click();
  await expect(page.getByTestId('health-score')).toHaveText('79');
  const calls = await page.evaluate(() => (window as unknown as { __AKUMA_MOCK_CALLS__: Record<string, number> }).__AKUMA_MOCK_CALLS__['home.health']);
  expect(calls).toBe(2);
});

test('reduced motion: score shows at once', async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem('akuma.reducedMotion', '1'));
  await openHome(page);
  const score = page.getByTestId('health-score');
  await score.waitFor();
  expect(await score.textContent()).toBe('79'); // the very first frame, not after a count-up
});

test('failed check says so', async ({ page }) => {
  await openHome(page, { healthFails: true });
  await expect(health(page)).toContainText('Не удалось осмотреть ПК');
  await expect(page.getByTestId('health-error')).toContainText('Windows не ответила');
  await expect(page.getByTestId('seals')).toHaveCount(0);
});
