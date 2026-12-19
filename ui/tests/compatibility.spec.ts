import { test, expect } from '@playwright/test';

for (const vendor of ['amd', 'intel'] as const) {
  test(`${vendor} with Windows counters and no NVML`, async ({ page }) => {
    await page.addInitScript(graphics => {
      sessionStorage.setItem('akuma.splashSeen', '1');
      window.__AKUMA_MOCK__ = { graphics, nvidiaMissing: true, missingRam: true };
    }, vendor);
    await page.goto('/');
    await expect(page.locator('.chip-gpu')).toContainText('48%');
    await page.getByRole('tab', { name: 'Мониторинг' }).click();
    await expect(page.getByTestId('stat-gpu-load')).toContainText('48');
    await expect(page.getByTestId('stat-gpu-temp')).toContainText('нет данных');
    await expect(page.getByTestId('stat-ram')).toContainText('нет данных');
    await page.getByRole('tab', { name: 'Драйверы' }).click();
    await expect(page.getByTestId('drv-gpu')).toContainText(vendor === 'amd' ? 'Radeon' : 'Arc');
    await expect(page.getByTestId('drv-gpu')).not.toContainText('NVIDIA');
    await page.getByRole('tab', { name: 'Игры' }).click();
    await page.getByTestId('session-card').first().click();
    await page.getByText('Подобрать настройки').click();
    await expect(page.getByText(/выбери лимит/)).toBeVisible();
    await expect(page.getByLabel('Лимит FPS')).toHaveCount(0);
    await expect(page.getByText('Запись клипов Xbox · все игры')).toBeVisible();
    await page.getByText('Включить оптимизацию оконных игр').click();
    await page.getByText('Вернуть оконный режим').click();
    await page.getByText('Отключить фоновую запись Xbox').click();
    await page.getByText('Откатить изменение записи').click();
    await expect(page.getByText('Отключить фоновую запись Xbox')).toBeEnabled();
    await page.getByRole('tab', { name: 'Графика' }).click();
    await expect(page.getByTestId('nv-missing')).toContainText('Настройки Windows');
    await expect(page.getByText('Аппаратное планирование GPU', {exact:true})).toBeVisible();
    await expect(page.getByText('Оптимизация оконных игр', {exact:true})).toBeVisible();
    await expect(page.getByTestId('nv-card')).toHaveCount(0);
  });
}

test('Windows 10 Radeon only shows supported settings across the app', async ({ page }) => {
  await page.addInitScript(() => {
    sessionStorage.setItem('akuma.splashSeen', '1');
    window.__AKUMA_MOCK__ = {graphics:'amd', nvidiaMissing:true, win10:true};
  });
  await page.goto('/');
  await expect(page.getByText('Windows 10 Pro (19045)')).toBeVisible();
  await page.getByRole('tab', {name:'Графика'}).click();
  await expect(page.getByTestId('tweak')).toHaveCount(2);
  await expect(page.locator('[data-id="windowed-flip"]')).toHaveCount(0);
  await page.getByRole('tab', {name:'Игры'}).click();
  await page.getByTestId('session-card').first().click();
  await page.getByText('Подобрать настройки').click();
  await expect(page.getByText('Отключить фоновую запись Xbox')).toBeVisible();
  await expect(page.getByText('Оконные игры · Windows 11')).toHaveCount(0);
  await page.getByRole('tab', {name:'Оптимизация'}).click();
  await expect(page.getByTestId('tweak')).toHaveCount(19);
  await expect(page.locator('[data-id="recall-off"],[data-id="windowed-flip"]')).toHaveCount(0);
});
