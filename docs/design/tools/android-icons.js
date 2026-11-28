// Значок Android (етап 3, HANDOFF розділ 9 → п. 7): adaptive icon (тло + передній план) і monochrome.
// Пише icons/android/*.svg і PNG-перегляди в icons/android/png/. Ресурси Android (mipmap/xml) робить виконавець.
// Запуск: NODE_PATH=<тека node_modules з playwright> node tools/android-icons.js
const fs = require('fs'), path = require('path');
const OUT = path.join(__dirname, '..', 'icons', 'android');
fs.mkdirSync(path.join(OUT, 'png'), { recursive: true });

// Полотно 108×108 dp. Видима зона 72 (центр), безпечна — коло 66. Знак «рамка з пейзажем» (сітка 24,
// межі 18×16 з центром у 12,12) масштабовано до 38 dp завширшки: з штрихом ≈ 42×38, діагональ ≈ 57 < 66.
const S = 38 / 18, T = 54 - 12 * S;
const mark = (c) => `<g transform="translate(${T.toFixed(3)} ${T.toFixed(3)}) scale(${S.toFixed(4)})">
  <g fill="none" stroke="${c}" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="4" width="18" height="16" rx="3.5"/><path d="M3 16.5 8.3 11.6a1.6 1.6 0 0 1 2.2 0L16 17"/><path d="m14 15 1.6-1.4a1.6 1.6 0 0 1 2.1 0L21 16.5"/></g>
  <circle cx="15.5" cy="9" r="1.8" fill="${c}"/></g>`;
const svg = inner => `<svg xmlns="http://www.w3.org/2000/svg" width="108" height="108" viewBox="0 0 108 108">${inner}</svg>\n`;
const files = {
  'ic_launcher_background.svg': svg('<rect width="108" height="108" fill="#A8431A"/>'),
  'ic_launcher_foreground.svg': svg(mark('#FFF6EF')),
  // monochrome: система бере лише альфу й фарбує сама (тематичні значки Android 13+)
  'ic_launcher_monochrome.svg': svg(mark('#000000')),
};
for (const [n, s] of Object.entries(files)) fs.writeFileSync(path.join(OUT, n), s);

(async () => {
  const { chromium } = require('playwright');
  const b = await chromium.launch(); const pg = await b.newPage();
  const shot = async (html, w, h) => {
    await pg.setViewportSize({ width: w, height: h });
    await pg.setContent(`<html><body style="margin:0;background:transparent">${html}</body></html>`);
    return pg.screenshot({ omitBackground: true, clip: { x: 0, y: 0, width: w, height: h } });
  };
  const sized = (f, z) => fs.readFileSync(path.join(OUT, f), 'utf8').replace('width="108" height="108"', `width="${z}" height="${z}"`);
  // шари 432 px = 108 dp × 4 (xxxhdpi) — для перегляду, не для res/
  for (const f of Object.keys(files)) fs.writeFileSync(path.join(OUT, 'png', f.replace('.svg', '-432.png')), await shot(sized(f, 432), 432, 432));
  // зведення в масках лаунчерів, 192 px = 48 dp × 4: видима зона 72 з 108
  const comp = r => `<div style="width:192px;height:192px;border-radius:${r};overflow:hidden;position:relative">
    <div style="position:absolute;left:-48px;top:-48px">${sized('ic_launcher_background.svg', 288)}</div>
    <div style="position:absolute;left:-48px;top:-48px">${sized('ic_launcher_foreground.svg', 288)}</div></div>`;
  for (const [n, r] of [['circle', '50%'], ['squircle', '34%'], ['rounded', '18%']]) fs.writeFileSync(path.join(OUT, 'png', `preview-${n}-192.png`), await shot(comp(r), 192, 192));
  await b.close(); console.log('ok', Object.keys(files).length, 'svg');
})();
