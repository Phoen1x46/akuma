import {test,expect} from '@playwright/test';
test.beforeEach(async ({page})=>{
  await page.addInitScript(()=>sessionStorage.setItem('akuma.splashSeen','1'));
  await page.goto('/');
});
test('face turns and settles',async({page})=>{
  const canvas=page.locator('.panel-oni');
  await expect(canvas).toBeVisible();
  const pixels=()=>canvas.evaluate((el:HTMLCanvasElement)=>el.toDataURL());
  await page.mouse.move(50,40);
  await page.waitForTimeout(950);
  const before=await pixels();
  await page.mouse.move(1230,710);
  await page.waitForTimeout(950);
  const after=await pixels();
  expect(after!==before).toBeTruthy();
  await page.waitForTimeout(200);
  expect((await pixels())===after).toBeTruthy();
});
test('guard rules persist across tabs and bottom reachable',async({page})=>{
  await page.setViewportSize({width:1100,height:700});
  await page.getByRole('tab',{name:'Настройки'}).click();
  await page.getByLabel('Имя программы').fill('Music');
  await page.getByRole('button',{name:'Добавить'}).click();
  const remove=page.getByRole('button',{name:'Снять защиту Music'});
  await expect(remove).toBeVisible();
  await page.getByRole('tab',{name:'Мониторинг'}).click();
  await expect(page.getByTestId('chart-gpu')).toBeVisible();
  await page.locator('.main').evaluate(el=>el.scrollTop=el.scrollHeight);
  await page.waitForTimeout(600);
  await page.locator('.main').evaluate(el=>el.scrollTop=el.scrollHeight);
  expect((await page.getByTestId('chart-gpu').boundingBox())!.y).toBeLessThan(500);
  await page.getByRole('tab',{name:'Настройки'}).click();
  await remove.click();
  await expect(remove).toHaveCount(0);
  await page.locator('.main').evaluate(el=>el.scrollTop=el.scrollHeight);
  await expect(page.getByTestId('app-version')).toBeInViewport();
});
test('rules locked by a personal build have no remove button',async({page})=>{
  await page.addInitScript(()=>{(window as any).__AKUMA_MOCK__={lockedGuards:['amneziavpn','vpn-lock']};});
  await page.goto('/');
  await page.getByRole('tab',{name:'Настройки'}).click();
  await expect(page.locator('.guard-locked',{hasText:'amneziavpn'})).toBeVisible();
  await expect(page.getByRole('button',{name:'Снять защиту amneziavpn'})).toHaveCount(0);
  await page.locator('.guard-defaults summary').click(); // the standard rules are folded away
  await expect(page.getByRole('button',{name:'Снять защиту happ',exact:true})).toBeVisible();
});
test('removing a standard VPN rule asks first',async({page})=>{
  await page.goto('/');
  await page.getByRole('tab',{name:'Настройки'}).click();
  await page.locator('.guard-defaults summary').click();
  await page.getByRole('button',{name:'Снять защиту *vpn*',exact:true}).click();
  await expect(page.getByTestId('cl-confirm')).toContainText('VPN');
  await page.keyboard.press('Escape');
  await expect(page.getByTestId('cl-confirm')).toHaveCount(0);
  await expect(page.getByRole('button',{name:'Снять защиту *vpn*',exact:true})).toBeVisible();
  await page.getByRole('button',{name:'Снять защиту *vpn*',exact:true}).click();
  await page.getByRole('button',{name:'Снять защиту',exact:true}).click();
  await expect(page.getByRole('button',{name:'Снять защиту *vpn*',exact:true})).toHaveCount(0);
});
test('the dark theme is a plain setting and keeps the usual tab names',async({page})=>{
  await page.goto('/');
  await page.getByRole('tab',{name:'Настройки'}).click();
  await page.getByRole('radio',{name:'Тёмная'}).click();
  await expect(page.locator('html')).toHaveAttribute('data-mode','demon');
  await expect(page.getByRole('tab',{name:'Мониторинг'})).toBeVisible(); // the renamed tabs stay a secret of demon mode
  await page.reload();
  await expect(page.locator('html')).toHaveAttribute('data-mode','demon');
  await page.getByRole('radio',{name:'Светлая'}).click();
  await expect(page.locator('html')).not.toHaveAttribute('data-mode','demon');
});
test('a background program near a dip is reported as a coincidence, not a verdict',async({page})=>{
  await page.goto('/');
  await page.getByRole('tab',{name:'Игры'}).click();
  await page.getByTestId('session-card').filter({hasText:'Counter-Strike 2'}).first().click();
  const dip=page.getByTestId('dip').filter({hasText:'процессор нагружал'}).first();
  await expect(dip).toContainText('влияние на FPS не подтверждено');
  await expect(page.getByText('Мешала фоновая программа')).toHaveCount(0);
});
test('session adjusts and restores only the game profile',async({page})=>{
  await page.getByRole('tab',{name:'Игры'}).click();
  await page.getByTestId('session-card').first().click();
  await page.getByText('Подобрать настройки').click();
  await page.getByLabel('Лимит FPS').selectOption({label:'120'});
  await page.getByText('Применить лимит').click();
  await page.getByText('Вернуть лимит').click();
  await expect(page.getByText('Лимит восстановлен.')).toBeVisible();
});

test('drivers report conflicts without changing policies', async({page})=>{
  await page.evaluate(()=>{window.__AKUMA_MOCK__={restrictedDrivers:true};});
  await page.getByRole('tab',{name:'Драйверы'}).click();
  await expect(page.getByTestId('driver-policy')).toContainText('исключает драйверы');
  await expect(page.getByTestId('driver-policy')).toContainText('Скорость фоновых загрузок');
  expect(await page.evaluate(()=>window.__AKUMA_MOCK_CALLS__?.['tweaks.apply']??0)).toBe(0);
});
