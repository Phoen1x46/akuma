// Dev helper: capture screenshots of every tab from the running dev server.
// Usage: node scripts/screens.cjs <outDir> [tabLabel ...]   (dev server must be running on :5173)
const { chromium } = require('@playwright/test');

(async () => {
  const [outDir, ...only] = process.argv.slice(2);
  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 1280, height: 800 } });
  await page.addInitScript(() => sessionStorage.setItem('akuma.splashSeen', '1'));
  await page.goto('http://localhost:5173');
  await page.waitForTimeout(1200);

  const tabs = await page.getByRole('tab').allInnerTexts();
  for (const label of tabs) {
    if (only.length && !only.includes(label)) continue;
    await page.getByRole('tab', { name: label, exact: true }).click();
    await page.waitForTimeout(1500);
    const name = label.replace(/\s+/g, '_');
    await page.screenshot({ path: `${outDir}/${name}.png` });
    const scrollable = await page.locator('.main').evaluate(e => e.scrollHeight > e.clientHeight + 4);
    if (scrollable) {
      await page.locator('.main').evaluate(e => e.scrollTo(0, e.scrollHeight));
      await page.waitForTimeout(300);
      await page.screenshot({ path: `${outDir}/${name}-bottom.png` });
      await page.locator('.main').evaluate(e => e.scrollTo(0, 0));
    }
  }
  await browser.close();
})();
