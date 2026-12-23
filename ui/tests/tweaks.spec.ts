import { test, expect, type Page } from '@playwright/test';

declare global {
  interface Window {
    __AKUMA_MOCK__?: { notAdmin?: boolean; restorePoint?: 'created' | 'recent' | 'disabled' | 'failed'; revertHalf?: string };
    __AKUMA_MOCK_CALLS__?: Record<string, number>;
  }
}

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => sessionStorage.setItem('akuma.splashSeen', '1'));
});

async function openTweaks(page: Page) {
  await page.goto('/');
  await page.getByRole('tab', { name: /Оптимизация/ }).click();
  await expect(page.getByTestId('tweak').first()).toBeVisible();
}

const tweak = (page: Page, id: string) => page.locator(`[data-testid="tweak"][data-id="${id}"]`);

test('lists ordinary tweaks, experts stay behind the gate', async ({ page }) => {
  await openTweaks(page);
  await expect(page.getByTestId('tweak')).toHaveCount(21);
  await expect(tweak(page, 'sysmain-off')).toHaveCount(0);
  await page.getByRole('button', { name: 'Службы', exact: true }).click();
  await expect(page.getByTestId('tweak')).toHaveCount(3);
});

test('apply then revert', async ({ page }) => {
  await openTweaks(page);
  const card = tweak(page, 'ad-id-off');
  await expect(card.getByTestId('tweak-state')).toHaveText('Твик не применён');
  await card.getByRole('button', { name: 'Применить' }).click();
  await expect(card.getByTestId('tweak-state')).toHaveText('Твик применён');
  await card.getByRole('button', { name: 'Откатить' }).click();
  await expect(card.getByTestId('tweak-state')).toHaveText('Твик не применён');
  await expect(card.getByRole('button', { name: 'Откатить' })).toHaveCount(0);
});

test('without admin rights system tweaks are locked, user tweaks work', async ({ page }) => {
  await page.addInitScript(() => { window.__AKUMA_MOCK__ = { notAdmin: true }; });
  await openTweaks(page);
  const locked = tweak(page, 'fast-startup-off');
  await expect(locked).toContainText('Нужны права администратора');
  await expect(locked.getByRole('button', { name: 'Применить' })).toBeDisabled();
  await expect(locked.getByRole('checkbox')).toHaveCount(0);
  await expect(tweak(page, 'ad-id-off').getByRole('button', { name: 'Применить' })).toBeEnabled();
});

test('unavailable tweak has no buttons', async ({ page }) => {
  await openTweaks(page);
  const fax = tweak(page, 'fax-off');
  await expect(fax.getByTestId('tweak-state')).toHaveText('Недоступно на этом ПК');
  await expect(fax.getByRole('button')).toHaveCount(0);
});

test('batch apply makes a restore point first', async ({ page }) => {
  await openTweaks(page);
  await tweak(page, 'ad-id-off').getByRole('checkbox').check();
  await tweak(page, 'tailored-off').getByRole('checkbox').check();
  await page.getByTestId('tweak-batch').getByRole('button', { name: 'Применить выбранные (2)' }).click();
  await expect(page.getByTestId('toast').first()).toContainText('Точка восстановления создана');
  await expect(tweak(page, 'ad-id-off').getByTestId('tweak-state')).toHaveText('Твик применён');
  await expect(tweak(page, 'tailored-off').getByTestId('tweak-state')).toHaveText('Твик применён');
  await expect(page.getByTestId('tweak-batch')).toHaveCount(0);
});

test('no restore point: asks, cancel changes nothing', async ({ page }) => {
  await page.addInitScript(() => { window.__AKUMA_MOCK__ = { restorePoint: 'disabled' }; });
  await openTweaks(page);
  await tweak(page, 'ad-id-off').getByRole('checkbox').check();
  await page.getByRole('button', { name: 'Применить выбранные (1)' }).click();
  const dialog = page.getByTestId('tweak-confirm');
  await expect(dialog).toContainText('Точку восстановления создать не удалось');
  await expect(dialog).toContainText('Защита системы');
  await dialog.getByRole('button', { name: 'Отмена' }).click();
  await expect(dialog).toHaveCount(0);
  expect(await page.evaluate(() => window.__AKUMA_MOCK_CALLS__?.['tweaks.applyMany'])).toBe(1);
  await expect(tweak(page, 'ad-id-off').getByTestId('tweak-state')).toHaveText('Твик не применён');
});

test('no restore point: apply without it', async ({ page }) => {
  await page.addInitScript(() => { window.__AKUMA_MOCK__ = { restorePoint: 'disabled' }; });
  await openTweaks(page);
  await tweak(page, 'ad-id-off').getByRole('checkbox').check();
  await page.getByRole('button', { name: 'Применить выбранные (1)' }).click();
  await page.getByTestId('tweak-confirm').getByRole('button', { name: 'Применить без точки' }).click();
  await expect(tweak(page, 'ad-id-off').getByTestId('tweak-state')).toHaveText('Твик применён');
});

test('expert gate opens only after the risks are accepted', async ({ page }) => {
  await openTweaks(page);
  const gate = page.getByTestId('expert-gate');
  await gate.scrollIntoViewIfNeeded();
  const open = gate.getByRole('button', { name: 'Открыть' });
  await expect(open).toBeDisabled();
  await gate.getByRole('checkbox', { name: 'Я понимаю риски' }).check();
  await open.click();
  await expect(page.locator('[data-testid="tweak"][data-expert="1"]')).toHaveCount(5);
  // an expert tweak goes through the restore point
  await tweak(page, 'sysmain-off').getByRole('button', { name: 'Применить' }).click();
  await expect(page.getByTestId('toast').first()).toContainText('Точка восстановления создана');
  await expect(tweak(page, 'sysmain-off').getByTestId('tweak-state')).toHaveText('Твик применён');
});

test('reboot tweak shows the restart strip', async ({ page }) => {
  await openTweaks(page);
  await expect(page.getByTestId('tweak-restart')).toHaveCount(0);
  await tweak(page, 'hags-on').getByRole('button', { name: 'Применить' }).click();
  await expect(page.getByTestId('tweak-restart')).toContainText('после перезагрузки');
});

test('reset to default is offered only when not at default', async ({ page }) => {
  await openTweaks(page);
  const sticky = tweak(page, 'sticky-keys-off');
  await sticky.getByRole('button', { name: 'По умолчанию' }).click();
  await expect(sticky.getByTestId('tweak-state')).toHaveText('Твик не применён');
  await expect(sticky.getByRole('button', { name: 'По умолчанию' })).toHaveCount(0);
  await expect(tweak(page, 'tailored-off').getByRole('button', { name: 'По умолчанию' })).toHaveCount(0);
});

test('reduced motion: the tab still works', async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem('akuma.reducedMotion', '1'));
  await openTweaks(page);
  await tweak(page, 'ad-id-off').getByRole('button', { name: 'Применить' }).click();
  await expect(tweak(page, 'ad-id-off').getByTestId('tweak-state')).toHaveText('Твик применён');
});

test('after a failed revert the card shows the real state', async ({ page }) => {
  await page.addInitScript(() => { window.__AKUMA_MOCK__ = { revertHalf: 'ad-id-off' }; });
  await openTweaks(page);
  const card = tweak(page, 'ad-id-off');
  await card.getByRole('button', { name: 'Применить' }).click();
  await expect(card.getByTestId('tweak-state')).toHaveText('Твик применён');
  await card.getByRole('button', { name: 'Откатить' }).click();
  await expect(page.getByTestId('toast').first()).toContainText('Не все настройки удалось вернуть');
  await expect(card.getByTestId('tweak-state')).toHaveText('Твик применён частично');
});

test('revert or reset of a restart tweak also shows the restart strip', async ({ page }) => {
  await openTweaks(page);
  await tweak(page, 'sticky-keys-off').getByRole('button', { name: 'По умолчанию' }).click();
  await expect(page.getByTestId('tweak-restart')).toBeVisible();
});

test('network bandwidth limit is optional and reversible', async ({page}) => {
  await openTweaks(page);
  await page.getByRole('button', {name:'Сеть', exact:true}).click();
  const card=tweak(page,'delivery-background');
  await expect(card).toContainText('20 %');
  await card.getByRole('button',{name:'Применить'}).click();
  await expect(card.getByTestId('tweak-state')).toHaveText('Твик применён');
  await card.getByRole('button',{name:'Откатить'}).click();
  await expect(card.getByTestId('tweak-state')).toHaveText('Твик не применён');
});
