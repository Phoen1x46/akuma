import { test, expect, type Page } from '@playwright/test';

// The bugs of the December review: what happens while something is still running, and what covers what.
type Opts = Record<string, unknown>;

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => sessionStorage.setItem('akuma.splashSeen', '1'));
});

async function open(page: Page, tab?: RegExp, o: Opts = {}) {
  await page.addInitScript(x => { (window as unknown as { __AKUMA_MOCK__: Opts }).__AKUMA_MOCK__ = x; }, o);
  await page.goto('/');
  if (tab) await page.getByRole('tab', { name: tab }).click();
}

for (const width of [900, 1280, 1920]) {
  test(`recording badge is one line and covers no buttons at ${width}px`, async ({ page }) => {
    await page.setViewportSize({ width, height: 800 });
    await open(page, /Игры/, { recording: true });
    await page.getByTestId('session-card').first().click();
    const badge = (await page.getByTestId('rec-badge').boundingBox())!;
    expect(badge.height).toBeLessThan(40);
    const del = page.getByRole('button', { name: 'Удалить сессию' });
    await del.click(); // Playwright refuses when another element would get the click
    await expect(page.getByTestId('delete-confirm')).toBeVisible();
    await page.getByTestId('delete-confirm').getByRole('button', { name: 'Отмена' }).click();
    await page.getByRole('tab', { name: /Мониторинг/ }).click();
    await page.getByRole('button', { name: /мини-виджет/i }).click();
  });
}

test('window buttons stay inside the smallest window', async ({ page }) => {
  await page.setViewportSize({ width: 900, height: 700 });
  await open(page);
  const close = (await page.getByRole('button', { name: 'Спрятать в трей' }).boundingBox())!;
  expect(close.x + close.width).toBeLessThanOrEqual(900);
});

test('cleaning in progress cannot be mistaken for a cancelled one', async ({ page }) => {
  await open(page, /Фон и очистка/, { slow: { 'clean.run': 700 } });
  await page.getByRole('button', { name: 'Очистка', exact: true }).click();
  await page.getByRole('button', { name: 'Очистить выбранное' }).click();
  const dialog = page.getByTestId('cl-confirm');
  await dialog.getByRole('button', { name: 'Очистить' }).click();
  await expect(dialog.getByRole('button', { name: 'Удаляю…' })).toBeDisabled();
  await expect(dialog.getByRole('button', { name: 'Отмена' })).toBeDisabled();
  await page.keyboard.press('Escape');
  await expect(dialog).toBeVisible();
  await expect(page.getByText(/Освобождено/)).toBeVisible();
  await expect(dialog).toHaveCount(0);
});

test('a dialog holds the keyboard and Escape closes it', async ({ page }) => {
  await open(page, /Фон и очистка/);
  await page.getByRole('button', { name: 'Процессы', exact: true }).click();
  const end = page.getByRole('button', { name: 'Завершить' }).first();
  await end.click();
  const dialog = page.getByTestId('cl-confirm');
  await expect(dialog).toBeFocused();
  for (let i = 0; i < 5; i++) {
    await page.keyboard.press('Tab');
    expect(await dialog.evaluate(d => d.contains(document.activeElement))).toBe(true);
  }
  await page.keyboard.press('Escape');
  await expect(dialog).toHaveCount(0);
  await expect(end).toBeFocused();
});

test('driver download survives a switch to another tab', async ({ page }) => {
  await open(page, /Драйверы/, { nvidiaNewer: true, slow: { 'drivers.nvidiaInstall': 1200 } });
  await page.getByRole('button', { name: 'Проверить обновления' }).click();
  await page.getByRole('button', { name: 'Скачать и установить' }).click();
  await page.getByTestId('drv-confirm').getByRole('button', { name: 'Установить' }).click();
  await expect(page.getByTestId('drv-progress')).toBeVisible();
  await page.getByRole('tab', { name: /Главная/ }).click();
  await expect(page.getByTestId('health')).toBeVisible();
  await page.getByRole('tab', { name: /Драйверы/ }).click();
  await expect(page.getByTestId('drv-progress')).toBeVisible();
  await expect(page.getByText('Установщик NVIDIA запущен — следуй его шагам')).toBeVisible();
  await expect(page.getByTestId('drv-progress')).toHaveCount(0);
});

test('a refused restore point is still asked about after a tab switch', async ({ page }) => {
  await open(page, /Драйверы/, { nvidiaNewer: true, restorePoint: 'disabled', slow: { 'drivers.nvidiaInstall': 900 } });
  await page.getByRole('button', { name: 'Проверить обновления' }).click();
  await page.getByRole('button', { name: 'Скачать и установить' }).click();
  await page.getByTestId('drv-confirm').getByRole('button', { name: 'Установить' }).click();
  await page.getByRole('tab', { name: /Главная/ }).click();
  await expect(page.getByText('Драйвер пока не установлен')).toBeVisible();
  await page.getByRole('tab', { name: /Драйверы/ }).click();
  await expect(page.getByTestId('drv-confirm')).toContainText('Точку восстановления создать не удалось');
});

test('an install that ended in the tray is told once', async ({ page }) => {
  await open(page, undefined, { driversNote: 'Установлено драйверов: 2' });
  await expect(page.getByText('Установлено драйверов: 2')).toBeVisible();
  await page.reload();
  await expect(page.getByTestId('health')).toBeVisible();
  await expect(page.getByText('Установлено драйверов: 2')).toHaveCount(0);
});

test('slow pages show their title and what they wait for', async ({ page }) => {
  await open(page, /Драйверы/, { slow: { 'drivers.list': 1500, 'tweaks.list': 1500 } });
  await expect(page.getByText('Читаю список устройств…')).toBeVisible();
  await page.getByRole('tab', { name: /Оптимизация/ }).click();
  await expect(page.getByText('Читаю настройки Windows…')).toBeVisible();
  await expect(page.locator('[data-testid="tweak"]').first()).toBeVisible();
});

test('a tweak applied by its own button is no longer picked', async ({ page }) => {
  await open(page, /Оптимизация/);
  const card = page.locator('[data-testid="tweak"][data-id="ad-id-off"]');
  await card.getByRole('checkbox').check();
  await expect(page.getByTestId('tweak-batch')).toBeVisible();
  await card.getByRole('button', { name: 'Применить' }).click();
  await expect(card.getByTestId('tweak-state')).toHaveText('Твик применён');
  await expect(page.getByTestId('tweak-batch')).toHaveCount(0);
});

test('a double click deletes a match once', async ({ page }) => {
  await open(page, /Игры/, { slow: { 'games.delete': 300 } });
  await page.getByTestId('session-card').first().click();
  await page.getByRole('button', { name: 'Удалить сессию' }).click();
  await page.getByRole('button', { name: 'Да, удалить' }).dblclick();
  await expect(page.getByText('Сессия удалена')).toBeVisible();
  await page.waitForTimeout(500);
  await expect(page.getByText('Не удалось удалить сессию')).toHaveCount(0);
});

test('profile search says it is searching and drops late answers', async ({ page }) => {
  await open(page, /NVIDIA/, { slow: { 'nvidia.search': 600 } });
  const box = page.getByPlaceholder('Найти профиль или exe');
  await box.fill('dota');
  await expect(page.getByText('Ищу…')).toBeVisible();
  await expect(page.getByText('Ничего не нашлось.')).toHaveCount(0);
  await page.waitForTimeout(400);
  await box.fill('');
  await page.waitForTimeout(700);
  await expect(page.getByTestId('nv-found')).toHaveCount(0);
});

test('fixing junk leads to the cleaning section', async ({ page }) => {
  await open(page);
  await page.getByTestId('health-issue').filter({ hasText: 'Мусора' }).getByRole('button').click();
  await expect(page.getByRole('button', { name: 'Очистка', exact: true })).toHaveAttribute('aria-pressed', 'true');
});

test('health names what Windows did not tell', async ({ page }) => {
  await open(page, undefined, { healthUnread: true, perfectPc: true });
  await expect(page.getByTestId('health-unread')).toContainText('устройства, автозагрузку');
  await expect(page.getByText('Мешать нечему')).toHaveCount(0);
});

test('a light theme picked in demon mode is light', async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem('akuma.mode', 'demon'));
  await open(page);
  await page.getByRole('tab').last().click();
  await expect(page.locator('html')).toHaveAttribute('data-mode', 'demon');
  await page.getByRole('radio', { name: 'Светлая' }).click();
  await expect(page.locator('html')).toHaveAttribute('data-mode', '');
});

test('an unopened match does not wait for the next visit to «Игры»', async ({ page }) => {
  await open(page);
  await page.getByRole('button', { name: 'Открыть разбор' }).click();
  await page.getByRole('tab', { name: /Мониторинг/ }).click();
  await expect(page.getByTestId('stat-cpu')).toBeVisible();
  await page.getByRole('tab', { name: /Игры/ }).click();
  await expect(page.getByTestId('session-card').first()).toBeVisible();
});

test('restore button of NVIDIA profiles is readable in the dark theme', async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem('akuma.theme', 'dark'));
  await open(page, /NVIDIA/);
  const color = await page.getByRole('button', { name: 'Вернуть как было' }).evaluate(b => getComputedStyle(b).color);
  expect(color).toBe('rgb(233, 232, 230)');
});
