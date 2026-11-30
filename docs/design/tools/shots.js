// Знімки макетів: png/<lang>-<theme>-<id>.png
// NODE_PATH=<тека node_modules з playwright> node tools/shots.js [uk-light]
// IDS='^(9|10|11|12)' … — лише стани, чий id збігається з регуляркою
const path = require('path'), fs = require('fs');
(async () => {
  const { chromium } = require('playwright');
  const b = await chromium.launch();
  const pg = await b.newPage({ viewport: { width: 1600, height: 1000 }, deviceScaleFactor: 1 });
  const out = path.join(__dirname, '..', 'png'); fs.mkdirSync(out, { recursive: true });
  const only = process.argv[2];
  for (const lang of ['uk', 'en']) for (const theme of ['light', 'dark']) {
    if (only && only !== `${lang}-${theme}`) continue;
    await pg.goto('file://' + path.join(__dirname, '..', 'prototype.html') + `?lang=${lang}&theme=${theme}`);
    await pg.evaluate(() => document.fonts.ready); await pg.waitForTimeout(400);
    await pg.addStyleTag({ content: '*,.spin{animation:none!important}.tool{display:none!important}' });
    for (const c of await pg.$$('.cell')) {
      const id = (await c.$eval('.cap b', e => e.textContent)).trim();
      if (process.env.IDS && !new RegExp(process.env.IDS).test(id)) continue;
      await c.screenshot({ path: path.join(out, `${lang}-${theme}-${id}.png`) });
    }
  }
  await b.close(); console.log('done');
})();
