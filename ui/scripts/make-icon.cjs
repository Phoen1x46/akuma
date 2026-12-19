// Renders the oni mask to PNGs with headless Chromium and packs them into an .ico (PNG entries).
// Usage: node scripts/make-icon.cjs <out.ico>
const fs = require('fs');
const { chromium } = require('@playwright/test');

// Same shapes as src/components/OniMask.tsx, on a crimson chamfered tile.
const svg = (size) => `<svg xmlns="http://www.w3.org/2000/svg" width="${size}" height="${size}" viewBox="0 0 64 64">
  <path d="M8 0 H64 V56 L56 64 H0 V8 Z" fill="#B3121B"/>
  <g transform="translate(5.5 4.5) scale(0.83)">
    <g fill="#0E0E10">
      <path d="M15 23 C7 15 7 6 12 1 C13.5 9 18 14 23 17.5 Z"/>
      <path d="M49 23 C57 15 57 6 52 1 C50.5 9 46 14 41 17.5 Z"/>
      <path d="M11 25 C11 14.5 21 9.5 32 9.5 C43 9.5 53 14.5 53 25 L53 35 C53 43 49.5 50 43.5 55.5 L36.5 61.5 L27.5 61.5 L20.5 55.5 C14.5 50 11 43 11 35 Z"/>
    </g>
    <g fill="#F3D9D6">
      <path d="M32 14.5 L34.3 18.8 L32 23 L29.7 18.8 Z"/>
      <path d="M16.5 29.5 L28.5 33 L27.2 37.6 L18 34.2 Z"/>
      <path d="M47.5 29.5 L35.5 33 L36.8 37.6 L46 34.2 Z"/>
      <path d="M19 46.5 Q32 55 45 46.5 L42.5 52.5 Q32 58.5 21.5 52.5 Z"/>
    </g>
    <g fill="#0E0E10">
      <path d="M23.5 47.6 L25.6 53.4 L27.6 49 Z"/>
      <path d="M40.5 47.6 L38.4 53.4 L36.4 49 Z"/>
    </g>
  </g>
</svg>`;

(async () => {
  const out = process.argv[2];
  const sizes = [16, 24, 32, 48, 64, 256];
  const browser = await chromium.launch();
  const page = await browser.newPage();
  const pngs = [];
  for (const s of sizes) {
    await page.setViewportSize({ width: s, height: s });
    await page.setContent(`<html><body style="margin:0;background:transparent">${svg(s)}</body></html>`);
    pngs.push(await page.screenshot({ omitBackground: true, clip: { x: 0, y: 0, width: s, height: s } }));
  }
  await browser.close();

  const header = Buffer.alloc(6);
  header.writeUInt16LE(0, 0); header.writeUInt16LE(1, 2); header.writeUInt16LE(sizes.length, 4);
  const dir = Buffer.alloc(16 * sizes.length);
  let offset = 6 + dir.length;
  sizes.forEach((s, i) => {
    const e = i * 16;
    dir.writeUInt8(s >= 256 ? 0 : s, e); dir.writeUInt8(s >= 256 ? 0 : s, e + 1);
    dir.writeUInt8(0, e + 2); dir.writeUInt8(0, e + 3);
    dir.writeUInt16LE(1, e + 4); dir.writeUInt16LE(32, e + 6);
    dir.writeUInt32LE(pngs[i].length, e + 8); dir.writeUInt32LE(offset, e + 12);
    offset += pngs[i].length;
  });
  fs.writeFileSync(out, Buffer.concat([header, dir, ...pngs]));
  console.log(`icon written: ${out} (${sizes.join(', ')})`);
})();
