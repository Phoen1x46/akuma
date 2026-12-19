import { test, expect } from '@playwright/test';

test.beforeEach(async ({ page }) => {
  // skip the startup splash in shell tests
  await page.addInitScript(() => sessionStorage.setItem('akuma.splashSeen', '1'));
});

test('renders 8 tabs', async ({ page }) => {
  await page.goto('/');
  const tabs = page.getByRole('tab');
  await expect(tabs).toHaveCount(8);
  await expect(tabs.first()).toHaveText(/Главная/);
  await expect(tabs.first()).toHaveAttribute('aria-selected', 'true');
});

test('switches tab', async ({ page }) => {
  await page.goto('/');
  await page.getByRole('tab', { name: /Мониторинг/ }).click();
  await expect(page.getByRole('heading', { level: 1 })).toContainText('МОНИТОРИНГ');
});

test('remembers last tab', async ({ page }) => {
  await page.goto('/');
  await page.getByRole('tab', { name: /Драйверы/ }).click();
  await expect(page.getByRole('heading', { level: 1 })).toContainText('ДРАЙВЕРЫ');
  await page.reload();
  await expect(page.getByRole('tab', { name: /Драйверы/ })).toHaveAttribute('aria-selected', 'true');
});

test('home shows system info from bridge', async ({ page }) => {
  await page.goto('/');
  await expect(page.getByTestId('sys-cpu')).toContainText('i5-12600KF');
});

/** Records whether the katana element was ever in the DOM, even for a single frame. */
async function watchKatana(page: import('@playwright/test').Page) {
  await page.addInitScript(() => {
    const w = window as unknown as { __katanaSeen: boolean };
    w.__katanaSeen = false;
    new MutationObserver(() => {
      if (document.querySelector('[data-testid="katana"]')) w.__katanaSeen = true;
    }).observe(document, { childList: true, subtree: true });
  });
}

test('katana plays on tab change', async ({ page }) => {
  await page.goto('/');
  await page.getByRole('tab', { name: /Игры/ }).click();
  await expect(page.getByTestId('katana')).toBeVisible();
  await expect(page.getByTestId('katana')).toHaveCount(0, { timeout: 1000 });
  await expect(page.getByRole('heading', { level: 1 })).toContainText('ИГРЫ');
});

test('reduced motion toggle', async ({ page }) => {
  await watchKatana(page);
  await page.goto('/');
  await page.getByRole('tab', { name: /Настройки/ }).click();
  const toggle = page.getByRole('switch', { name: /Уменьшенные анимации/ });
  await toggle.click();
  await expect(toggle).toHaveAttribute('aria-checked', 'true');
  await page.waitForTimeout(500); // let the slash into Settings finish
  await page.evaluate(() => { (window as unknown as { __katanaSeen: boolean }).__katanaSeen = false; });
  await page.getByRole('tab', { name: /Игры/ }).click();
  await page.waitForTimeout(700);
  expect(await page.evaluate(() => (window as unknown as { __katanaSeen: boolean }).__katanaSeen)).toBe(false);
  expect(await page.evaluate(() => localStorage.getItem('akuma.reducedMotion'))).toBe('1');
});

test('settings shows version', async ({ page }) => {
  await page.goto('/');
  await page.getByRole('tab', { name: /Настройки/ }).click();
  await expect(page.getByTestId('app-version')).toContainText('0.9.5');
});

test('reduced motion switch is locked on when Windows asks for it', async ({ page }) => {
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await page.goto('/');
  await page.getByRole('tab', { name: /Настройки/ }).click();
  const toggle = page.getByRole('switch', { name: /Уменьшенные анимации/ });
  await expect(toggle).toHaveAttribute('aria-checked', 'true');
  await expect(toggle).toBeDisabled();
});

test('reduced motion skips katana', async ({ page }) => {
  await watchKatana(page);
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await page.goto('/');
  await page.getByRole('tab', { name: /Игры/ }).click();
  await page.waitForTimeout(700);
  await expect(page.getByTestId('katana')).toHaveCount(0);
  expect(await page.evaluate(() => (window as unknown as { __katanaSeen: boolean }).__katanaSeen)).toBe(false);
  await expect(page.getByRole('heading', { level: 1 })).toContainText('ИГРЫ');
});

test('six distinct slashes per round, no consecutive repeats', async ({ page }) => {
  await page.goto('/');
  const seen: string[] = [];
  for (let i = 0; i < 12; i++) {
    await page.getByRole('tab').nth(i % 2 + 1).click();
    const overlay = page.getByTestId('katana');
    const stroke = await overlay.getAttribute('data-stroke', { timeout: 1000 });
    expect(stroke).toBeTruthy();
    expect(stroke).not.toBe(seen.at(-1));
    seen.push(stroke!);
    if (i === 3) await expect(overlay).toHaveCount(0);
  }
  expect(new Set(seen.slice(0, 6)).size).toBe(6);
  expect(new Set(seen.slice(6)).size).toBe(6);
  await expect(page.getByTestId('katana')).toHaveCount(0);
});

test('fullscreen button, Escape and F11 stay in sync', async ({ page }) => {
  await page.goto('/');
  const enter = page.getByRole('button', { name: 'На весь экран' });
  const exit = page.getByRole('button', { name: 'Выйти из полноэкранного режима' });
  await enter.click();
  await expect(exit).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(enter).toBeVisible();
  await page.keyboard.press('F11');
  await expect(exit).toBeVisible();
  await exit.click();
  await expect(enter).toBeVisible();
});
