import { test, expect, type Page } from '@playwright/test';

type Opts = { notAdmin?: boolean; restorePoint?: string; driversOffline?: boolean; nvidiaNewer?: boolean; slowDownload?: boolean };

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => sessionStorage.setItem('akuma.splashSeen', '1'));
});

async function openDrivers(page: Page, o: Opts = {}) {
  await page.addInitScript(x => { (window as unknown as { __AKUMA_MOCK__: Opts }).__AKUMA_MOCK__ = x; }, o);
  await page.goto('/');
  await page.getByRole('tab', { name: /Драйверы/ }).click();
}

const calls = (page: Page, m: string) =>
  page.evaluate(x => (window as unknown as { __AKUMA_MOCK_CALLS__?: Record<string, number> }).__AKUMA_MOCK_CALLS__?.[x] ?? 0, m);
const device = (page: Page, name: string) => page.locator('[data-testid="drv-device"]').filter({ hasText: name });
const gpu = (page: Page) => page.getByTestId('drv-gpu');
const dialog = (page: Page) => page.getByTestId('drv-confirm');
const check = (page: Page) => page.getByRole('button', { name: 'Проверить обновления' }).click();

test('shows gpu and version', async ({ page }) => {
  await openDrivers(page);
  await expect(gpu(page)).toContainText('NVIDIA GeForce RTX 3070 Ti');
  await expect(gpu(page)).toContainText('621.47');
});

test('check finds nvidia update and asks before install', async ({ page }) => {
  await openDrivers(page, { nvidiaNewer: true });
  await check(page);
  await expect(gpu(page)).toContainText('Есть 625.10');
  await gpu(page).getByRole('button', { name: 'Скачать и установить' }).click();
  await expect(dialog(page)).toContainText('не откатывается кнопкой Akuma');
  await expect(dialog(page)).toContainText('точку восстановления');
  await dialog(page).getByRole('button', { name: 'Отмена' }).click();
  await expect(dialog(page)).toHaveCount(0);
  expect(await calls(page, 'drivers.nvidiaInstall')).toBe(0);

  await gpu(page).getByRole('button', { name: 'Скачать и установить' }).click();
  await dialog(page).getByRole('button', { name: 'Установить' }).click();
  await expect(page.locator('.stamp').filter({ hasText: 'Установщик NVIDIA запущен' })).toBeVisible();
  await expect(page.getByTestId('drv-progress')).toHaveCount(0);
  await expect(gpu(page)).toContainText('Установщик NVIDIA запущен — следуй его шагам');
  await expect(gpu(page).getByRole('button', { name: 'Скачать и установить' })).toHaveCount(0);
  expect(await calls(page, 'drivers.nvidiaInstall')).toBe(1);
});

test('nvidia download shows progress and can be cancelled', async ({ page }) => {
  await openDrivers(page, { nvidiaNewer: true, slowDownload: true });
  await check(page);
  await gpu(page).getByRole('button', { name: 'Скачать и установить' }).click();
  await dialog(page).getByRole('button', { name: 'Установить' }).click();
  const bar = page.getByTestId('drv-progress');
  await expect(bar).toContainText('Скачиваю установщик с сервера NVIDIA');
  await bar.getByRole('button', { name: 'Отменить' }).click();
  await expect(page.locator('.stamp').filter({ hasText: 'Загрузка отменена' })).toBeVisible();
  await expect(bar).toHaveCount(0);
  await expect(gpu(page).getByRole('button', { name: 'Скачать и установить' })).toBeEnabled();
});

test('restore point disabled asks to continue without it', async ({ page }) => {
  await openDrivers(page, { nvidiaNewer: true, restorePoint: 'disabled' });
  await check(page);
  await gpu(page).getByRole('button', { name: 'Скачать и установить' }).click();
  await dialog(page).getByRole('button', { name: 'Установить' }).click();
  await expect(dialog(page)).toContainText('Защита системы выключена');
  await dialog(page).getByRole('button', { name: 'Продолжить без точки' }).click();
  await expect(page.locator('.stamp').filter({ hasText: 'Установщик NVIDIA запущен' })).toBeVisible();
  expect(await calls(page, 'drivers.nvidiaInstall')).toBe(2);
});

test('windows update install selected', async ({ page }) => {
  await openDrivers(page);
  await check(page);
  const updates = page.getByTestId('drv-updates');
  const realtek = updates.locator('[data-testid="drv-update"]').filter({ hasText: 'Realtek' });
  const wg = updates.locator('[data-testid="drv-update"]').filter({ hasText: 'WireGuard' });
  await expect(wg).toContainText('Защищено');
  await expect(wg.getByRole('checkbox')).toHaveCount(0);
  await realtek.getByRole('checkbox').check();
  await updates.getByRole('button', { name: 'Установить выбранные (1)' }).click();
  await dialog(page).getByRole('button', { name: 'Отмена' }).click();
  await expect(realtek.getByRole('checkbox')).toBeChecked();
  await updates.getByRole('button', { name: 'Установить выбранные (1)' }).click();
  await dialog(page).getByRole('button', { name: 'Установить' }).click();
  await expect(page.locator('.stamp').filter({ hasText: 'Установлено драйверов: 1' })).toBeVisible();
  await expect(page.getByTestId('drv-reboot')).toBeVisible();
  await expect(realtek).toHaveCount(0);
});

test('offline shows error but devices stay', async ({ page }) => {
  await openDrivers(page, { driversOffline: true });
  await check(page);
  await expect(page.getByTestId('drv-updates')).toContainText('Нет связи с сервером Windows Update');
  await expect(gpu(page)).toContainText('Нет связи с сервером NVIDIA');
  await expect(device(page, 'Realtek Gaming 2.5GbE')).toBeVisible();
});

test('problem devices listed with text', async ({ page }) => {
  await openDrivers(page);
  const problems = page.getByTestId('drv-problems');
  await expect(problems).not.toContainText('Oculus Virtual Audio Device');
  await expect(problems).toContainText('Драйвер не установлен');
  await expect(problems.getByRole('button', { name: 'Свойства устройства' }).first()).toBeVisible();
});

test('show all devices', async ({ page }) => {
  await openDrivers(page);
  await expect(device(page, 'Realtek High Definition Audio')).toBeVisible();
  await expect(device(page, 'PCI Express Root Complex')).toHaveCount(0);
  await page.getByRole('button', { name: 'Показать все (8)' }).click();
  await expect(device(page, 'PCI Express Root Complex')).toBeVisible();
  await page.getByRole('button', { name: 'Только главное' }).click();
  await expect(device(page, 'PCI Express Root Complex')).toHaveCount(0);
});

test('protected vpn adapter has no buttons', async ({ page }) => {
  await openDrivers(page);
  const vpn = device(page, 'AmneziaWG Tunnel');
  await expect(vpn).toContainText('Защищено');
  await expect(vpn.getByRole('button')).toHaveCount(0);
  await device(page, 'Realtek Gaming 2.5GbE').getByRole('button', { name: 'Вернуть прежний драйвер…' }).click();
  expect(await calls(page, 'drivers.properties')).toBe(1);
});

test('no admin disables install', async ({ page }) => {
  await openDrivers(page, { notAdmin: true, nvidiaNewer: true });
  await expect(page.getByTestId('drv-admin')).toContainText('без прав администратора');
  await check(page);
  await expect(gpu(page).getByRole('button', { name: 'Скачать и установить' })).toBeDisabled();
});

test('reduced motion: the tab still works', async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem('akuma.reducedMotion', '1'));
  await openDrivers(page, { nvidiaNewer: true });
  await check(page);
  await expect(gpu(page)).toContainText('Есть 625.10');
});

test('a switched off device is not a problem', async ({ page }) => {
  await openDrivers(page);
  const off = page.getByTestId('drv-off');
  await off.locator('summary').click();
  await expect(off).toContainText('Oculus Virtual Audio Device');
  await expect(off).toContainText('Это не ошибка');
});
