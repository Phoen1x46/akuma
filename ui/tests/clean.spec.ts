import { test, expect, type Page } from '@playwright/test';

declare global {
  interface Window {
    __AKUMA_MOCK__?: { ritualActive?: boolean; failLists?: boolean; killFails?: boolean };
    __AKUMA_MOCK_CALLS__?: Record<string, number>;
  }
}

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => sessionStorage.setItem('akuma.splashSeen', '1'));
});

async function openClean(page: Page, section?: string) {
  await page.goto('/');
  await page.getByRole('tab', { name: /Фон и очистка/ }).click();
  if (section) await page.getByRole('button', { name: section, exact: true }).click();
}

const row = (page: Page, name: string) => page.locator('[data-testid="cl-row"]').filter({ hasText: name });
const state = (page: Page, name: string) => row(page, name).getByTestId('cl-state');

test('startup disable and enable', async ({ page }) => {
  await openClean(page);
  await expect(state(page, 'Discord')).toHaveText('Включено');
  await row(page, 'Discord').getByRole('button', { name: 'Отключить' }).click();
  await expect(state(page, 'Discord')).toHaveText('Отключено');
  await row(page, 'Discord').getByRole('button', { name: 'Включить' }).click();
  await expect(state(page, 'Discord')).toHaveText('Включено');
});

test('protected startup has no buttons', async ({ page }) => {
  await openClean(page);
  const lock = row(page, 'VPN-замок');
  await expect(lock).toContainText('Защищено');
  await expect(lock.getByRole('button')).toHaveCount(0);
  await expect(row(page, 'AmneziaVPN').getByRole('button')).toHaveCount(0);
});

test('disabled by task manager can be enabled', async ({ page }) => {
  await openClean(page);
  await expect(state(page, 'Steam')).toHaveText('Отключено');
  await row(page, 'Steam').getByRole('button', { name: 'Включить' }).click();
  await expect(state(page, 'Steam')).toHaveText('Включено');
});

test('startup count', async ({ page }) => {
  await openClean(page);
  await expect(page.getByTestId('cl-summary')).toContainText('Запускается с Windows: 6');
});

test('services manual and restore', async ({ page }) => {
  await openClean(page, 'Службы');
  const g = row(page, 'Google Update');
  await expect(g.getByTestId('cl-state')).toHaveText('Автоматически (с задержкой)');
  await g.getByRole('button', { name: 'Запускать вручную' }).click();
  await expect(g.getByTestId('cl-state')).toHaveText('Вручную');
  await g.getByRole('button', { name: 'Вернуть' }).click();
  await expect(g.getByTestId('cl-state')).toHaveText('Автоматически (с задержкой)');
  await expect(row(page, 'AmneziaVPN-service').getByRole('button')).toHaveCount(0);
});

test('process kill asks and says it cannot be undone', async ({ page }) => {
  await openClean(page, 'Процессы');
  await row(page, 'chrome').getByRole('button', { name: 'Завершить' }).click();
  const dialog = page.getByTestId('cl-confirm');
  await expect(dialog).toContainText('Это не откатывается');
  await expect(dialog).toContainText('chrome.exe');
  await dialog.getByRole('button', { name: 'Отмена' }).click();
  expect(await page.evaluate(() => window.__AKUMA_MOCK_CALLS__?.['processes.kill'] ?? 0)).toBe(0);
  await row(page, 'chrome').getByRole('button', { name: 'Завершить' }).click();
  await page.getByTestId('cl-confirm').getByRole('button', { name: 'Завершить' }).click();
  await expect(row(page, 'chrome')).toHaveCount(0);
});

test('windows and protected processes cannot be killed', async ({ page }) => {
  await openClean(page, 'Процессы');
  await expect(row(page, 'explorer')).toContainText('Это часть Windows');
  await expect(row(page, 'explorer').getByRole('button', { name: 'Завершить' })).toHaveCount(0);
  await expect(row(page, 'AmneziaVPN')).toContainText('Защищено');
  await expect(row(page, 'AmneziaVPN').getByRole('button')).toHaveCount(0);
});

test('process startup link disables the startup entry', async ({ page }) => {
  await openClean(page, 'Процессы');
  await row(page, 'Discord').getByRole('button', { name: 'Убрать из автозагрузки' }).click();
  await expect(page.getByTestId('toast').first()).toContainText('убран из автозагрузки');
  await page.getByRole('button', { name: 'Автозагрузка', exact: true }).click();
  await expect(state(page, 'Discord')).toHaveText('Отключено');
});

test('cleaning shows sizes and asks', async ({ page }) => {
  await openClean(page, 'Очистка');
  const shaders = page.locator('[data-testid="cl-junk"][data-id="shaders"]');
  await expect(shaders.getByRole('checkbox')).not.toBeChecked();
  await expect(page.locator('[data-testid="cl-junk"][data-id="temp"]').getByRole('checkbox')).toBeChecked();
  await expect(page.getByTestId('cl-total')).toContainText('Можно освободить');
  await page.getByRole('button', { name: 'Очистить выбранное' }).click();
  const dialog = page.getByTestId('cl-confirm');
  await expect(dialog).toContainText('Это не откатывается');
  await dialog.getByRole('button', { name: 'Очистить' }).click();
  await expect(page.getByTestId('toast').first()).toContainText('Освобождено');
  await expect(page.getByTestId('toast').first()).toContainText('Пропущено занятых файлов: 3');
});

test('ritual add start stop', async ({ page }) => {
  await openClean(page, 'Процессы');
  await row(page, 'Discord').getByRole('button', { name: 'В ритуал' }).click();
  await expect(row(page, 'Discord').getByRole('button', { name: 'Из ритуала' })).toBeVisible();
  await page.getByRole('button', { name: 'Ритуал', exact: true }).click();
  await expect(page.getByTestId('cl-ritual')).toContainText('Discord');
  await page.getByRole('button', { name: 'Начать ритуал' }).click();
  await expect(page.getByTestId('cl-confirm')).toContainText('Discord'); // names what will be closed before closing it
  await page.getByRole('button', { name: 'Закрыть и начать' }).click();
  await expect(page.getByTestId('toast').first()).toContainText('Ритуал начат');
  await page.getByRole('button', { name: 'Снять ритуал' }).click();
  await expect(page.getByTestId('toast').filter({ hasText: 'Ритуал снят' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Начать ритуал' })).toBeVisible();
});

test('active ritual after restart can be lifted', async ({ page }) => {
  await page.addInitScript(() => { window.__AKUMA_MOCK__ = { ritualActive: true }; });
  await openClean(page, 'Ритуал');
  await expect(page.getByTestId('cl-ritual')).toContainText('Ритуал идёт');
  await page.getByRole('button', { name: 'Снять ритуал' }).click();
  await expect(page.getByTestId('toast').filter({ hasText: 'Ритуал снят' })).toBeVisible();
});

test('failed list says so instead of an empty list', async ({ page }) => {
  await page.addInitScript(() => { window.__AKUMA_MOCK__ = { failLists: true }; });
  await openClean(page);
  await expect(page.getByTestId('cl-error')).toContainText('Не удалось прочитать автозагрузку');
  await expect(page.getByTestId('cl-summary')).toHaveCount(0);
});

test('kill that ends nothing keeps the row', async ({ page }) => {
  await page.addInitScript(() => { window.__AKUMA_MOCK__ = { killFails: true }; });
  await openClean(page, 'Процессы');
  await row(page, 'chrome').getByRole('button', { name: 'Завершить' }).click();
  await page.getByTestId('cl-confirm').getByRole('button', { name: 'Завершить' }).click();
  await expect(page.getByTestId('toast').filter({ hasText: 'не закрылась' })).toBeVisible();
  await expect(row(page, 'chrome')).toHaveCount(1);
});

test('section is remembered', async ({ page }) => {
  await openClean(page, 'Очистка');
  await page.getByRole('tab', { name: /Главная/ }).click();
  await page.getByRole('tab', { name: /Фон и очистка/ }).click();
  await expect(page.getByRole('button', { name: 'Очистка', exact: true })).toHaveAttribute('aria-pressed', 'true');
});

test('reduced motion: the tab still works', async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem('akuma.reducedMotion', '1'));
  await openClean(page);
  await row(page, 'Discord').getByRole('button', { name: 'Отключить' }).click();
  await expect(state(page, 'Discord')).toHaveText('Отключено');
});
