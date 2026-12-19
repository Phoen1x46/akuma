import { test, expect, type Page } from '@playwright/test';

type Opts = { notAdmin?: boolean; nvidiaMissing?: boolean; nvidiaJournalBroken?: boolean };

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => sessionStorage.setItem('akuma.splashSeen', '1'));
});

async function openNvidia(page: Page, o: Opts = {}) {
  await page.addInitScript(x => { (window as unknown as { __AKUMA_MOCK__: Opts }).__AKUMA_MOCK__ = x; }, o);
  await page.goto('/');
  await page.getByRole('tab', { name: /NVIDIA/ }).click();
}

const calls = (page: Page, m: string) =>
  page.evaluate(x => (window as unknown as { __AKUMA_MOCK_CALLS__?: Record<string, number> }).__AKUMA_MOCK_CALLS__?.[x] ?? 0, m);
const card = (page: Page, title: string) => page.getByTestId('nv-card').filter({ hasText: title });
const pill = (page: Page, title: string, label: string) => card(page, title).getByRole('button', { name: label, exact: true });
const profileTitle = (page: Page) => page.getByTestId('nv-profile-name');
const pickGame = (page: Page, name: string) => page.getByTestId('nv-game').filter({ hasText: name }).click();

test('missing nvidia says so', async ({ page }) => {
  await openNvidia(page, { nvidiaMissing: true });
  await expect(page.getByTestId('nv-missing')).toContainText('Видеокарта NVIDIA не найдена');
  await expect(page.getByTestId('nv-card')).toHaveCount(0);
});

test('global friendly shows current and source', async ({ page }) => {
  await openNvidia(page);
  await expect(profileTitle(page)).toContainText('Глобальный профиль');
  await expect(pill(page, 'Ограничение кадров', 'Выкл')).toHaveAttribute('aria-pressed', 'true');
  await expect(card(page, 'Ограничение кадров')).toContainText('как в драйвере');
  await expect(card(page, 'Режим G-SYNC')).toBeVisible(); // global only
  await expect(page.getByTestId('nv-backup')).toContainText('Резервной копии ещё нет');
});

test('choose writes and shows revert', async ({ page }) => {
  await openNvidia(page);
  await pill(page, 'Ограничение кадров', '141').click();
  await expect(pill(page, 'Ограничение кадров', '141')).toHaveAttribute('aria-pressed', 'true');
  await expect(card(page, 'Ограничение кадров')).toContainText('в этом профиле');
  await expect(card(page, 'Ограничение кадров').getByRole('button', { name: 'Откатить' })).toBeVisible();
  await expect(page.getByTestId('toast').filter({ hasText: 'Резервная копия' })).toBeVisible();
  await expect(page.getByTestId('nv-backup')).toContainText('9 декабря, 18:30');
  expect(await calls(page, 'nvidia.choose')).toBe(1);
});

test('revert and default', async ({ page }) => {
  await openNvidia(page);
  await pill(page, 'Ограничение кадров', '60').click();
  await card(page, 'Ограничение кадров').getByRole('button', { name: 'Откатить' }).click();
  await expect(pill(page, 'Ограничение кадров', 'Выкл')).toHaveAttribute('aria-pressed', 'true');
  await expect(card(page, 'Ограничение кадров').getByRole('button', { name: 'Откатить' })).toHaveCount(0);

  await pickGame(page, 'Counter-Strike 2');
  await expect(profileTitle(page)).toContainText('Counter-strike 2');
  await expect(card(page, 'Режим G-SYNC')).toHaveCount(0);
  await expect(pill(page, 'Режим управления питанием', 'Максимальная производительность')).toHaveAttribute('aria-pressed', 'true');
  await expect(card(page, 'Режим управления питанием')).toContainText('задано NVIDIA');
  await pill(page, 'Режим управления питанием', 'Адаптивный').click();
  await card(page, 'Режим управления питанием').getByRole('button', { name: 'По умолчанию' }).click();
  await expect(pill(page, 'Режим управления питанием', 'Максимальная производительность')).toHaveAttribute('aria-pressed', 'true');
  await expect(card(page, 'Режим управления питанием')).toContainText('задано NVIDIA');
});

test('own value shown', async ({ page }) => {
  await openNvidia(page);
  await page.getByPlaceholder('Найти профиль или exe').fill('cyber');
  await page.getByTestId('nv-found').filter({ hasText: 'Cyberpunk 2077' }).click();
  await expect(card(page, 'Ограничение кадров')).toContainText('Своё значение (0x0000004D)');
  await expect(card(page, 'Ограничение кадров').locator('[aria-pressed="true"]')).toHaveCount(0);
});

test('game without profile can create one', async ({ page }) => {
  await openNvidia(page);
  await expect(page.getByTestId('nv-game').filter({ hasText: 'Hades II' })).toContainText('нет своего профиля');
  await pickGame(page, 'Hades II');
  await page.getByRole('button', { name: 'Создать профиль' }).click();
  await expect(profileTitle(page)).toContainText('Hades II');
  await expect(page.getByTestId('nv-apps')).toContainText('Hades2.exe');
  await expect(page.getByTestId('nv-game').filter({ hasText: 'Hades II' })).not.toContainText('нет своего профиля');
});

test('search finds profile', async ({ page }) => {
  await openNvidia(page);
  await page.getByPlaceholder('Найти профиль или exe').fill('dota');
  await page.getByTestId('nv-found').filter({ hasText: 'Dota 2' }).click();
  await expect(profileTitle(page)).toContainText('Dota 2');
  await expect(page.getByTestId('nv-apps')).toContainText('dota2.exe');
});

test('full mode edits dword and refuses text', async ({ page }) => {
  await openNvidia(page);
  await pickGame(page, 'Counter-Strike 2');
  await page.getByRole('button', { name: 'Полный', exact: true }).click();
  const dword = page.getByTestId('nv-row').filter({ hasText: '0x00313537' });
  await dword.getByRole('textbox').fill('0x10');
  await dword.getByRole('button', { name: 'Записать' }).click();
  await expect(dword).toContainText('0x00000010 (16)');
  await expect(dword.getByRole('button', { name: 'Откатить' })).toBeVisible();

  await dword.getByRole('textbox').fill('12abc');
  await dword.getByRole('button', { name: 'Записать' }).click();
  await expect(page.getByTestId('toast').filter({ hasText: 'Нужно число' })).toBeVisible();

  const text = page.getByTestId('nv-row').filter({ hasText: '0x100D51F7' });
  await expect(text).toContainText('Buffers=(Depth)');
  await expect(text.getByRole('textbox')).toHaveCount(0);
  await expect(text).toContainText('только чтение');
});

test('restore backup asks first', async ({ page }) => {
  await openNvidia(page);
  await expect(page.getByRole('button', { name: 'Вернуть как было' })).toBeDisabled();
  await pill(page, 'Ограничение кадров', '120').click();
  await page.getByRole('button', { name: 'Вернуть как было' }).click();
  const dialog = page.getByTestId('nv-confirm');
  await expect(dialog).toContainText('Все профили NVIDIA вернутся к копии от 9 декабря, 18:30');
  await dialog.getByRole('button', { name: 'Отмена' }).click();
  expect(await calls(page, 'nvidia.restoreBackup')).toBe(0);

  await page.getByRole('button', { name: 'Вернуть как было' }).click();
  await dialog.getByRole('button', { name: 'Вернуть' }).click();
  await expect(pill(page, 'Ограничение кадров', 'Выкл')).toHaveAttribute('aria-pressed', 'true');
  expect(await calls(page, 'nvidia.restoreBackup')).toBe(1);
  await expect(page.getByTestId('toast').filter({ hasText: 'отменит возврат' })).toBeVisible();
  await expect(page.getByTestId('nv-backup')).toContainText('18:45'); // the copy made before the restore
});

test('broken journal is reported', async ({ page }) => {
  await openNvidia(page, { nvidiaJournalBroken: true });
  await expect(page.getByTestId('nv-journal')).toContainText('nvidia-journal.json.broken');
});

test('no admin disables writes', async ({ page }) => {
  await openNvidia(page, { notAdmin: true });
  await expect(page.getByTestId('nv-admin')).toContainText('без прав администратора');
  await expect(pill(page, 'Ограничение кадров', '60')).toBeDisabled();
  await page.getByRole('button', { name: 'Полный', exact: true }).click();
  await expect(page.getByTestId('nv-row').first().getByRole('button', { name: 'Записать' })).toBeDisabled();
});

test('reduced motion: the tab still works', async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem('akuma.reducedMotion', '1'));
  await openNvidia(page);
  await pill(page, 'Ограничение кадров', '144').click();
  await expect(pill(page, 'Ограничение кадров', '144')).toHaveAttribute('aria-pressed', 'true');
});
