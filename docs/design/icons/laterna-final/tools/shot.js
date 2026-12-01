const { chromium } = require('playwright');
(async () => { const dir = process.argv[2]; const b = await chromium.launch(); const p = await b.newPage({ viewport: { width: 1228, height: 800 }, deviceScaleFactor: 1 });
  await p.goto('file://' + dir + '/sheet.html'); await p.waitForTimeout(400);
  await p.screenshot({ path: dir + '/preview/sheet-light.png', fullPage: true });
  for (const id of ['pv-circle', 'pv-squircle', 'pv-rounded', 'pv-themed-light', 'pv-themed-dark', 'pv-notif', 'pv-small-light', 'pv-small-dark']) await p.locator('#' + id).screenshot({ path: dir + '/preview/' + id.slice(3) + '.png', omitBackground: true });
  await p.evaluate(() => document.documentElement.dataset.theme = 'dark'); await p.screenshot({ path: dir + '/preview/sheet-dark.png', fullPage: true });
  const p2 = await b.newPage({ viewport: { width: 1228, height: 800 }, deviceScaleFactor: 3 }); await p2.goto('file://' + dir + '/sheet.html'); await p2.waitForTimeout(400);
  await p2.locator('#pv-notif').screenshot({ path: dir + '/preview/notif@3x.png' });
  await b.close(); })();
