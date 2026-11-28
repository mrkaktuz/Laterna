// Генерує icons/*.svg (трей і застосунок), PNG і .ico.
// Запуск: NODE_PATH=<тека node_modules з playwright> node tools/icons.js
const fs = require('fs'), path = require('path');
const OUT = path.join(__dirname, '..', 'icons');
const FG = { light: '#1C1C1C', dark: '#FFFFFF' };      // колір знака на світлій / темній панелі задач
const CUT = { light: '#F3F3F3', dark: '#202020' };     // «виріз» навколо бейджа = колір панелі
const glyph = (fg, op = 1) => `<g fill="none" stroke="${fg}" stroke-width="1.25" stroke-linecap="round" stroke-linejoin="round" opacity="${op}">
<rect x="1.5" y="2.5" width="13" height="11" rx="2.5"/>
<path d="M1.6 11.2 5.3 7.7a1 1 0 0 1 1.4 0l4.4 4.3"/><path d="m9.7 10.5 1.1-1a1 1 0 0 1 1.4 0l2.2 2"/>
</g><circle cx="10.6" cy="6" r="1.25" fill="${fg}" opacity="${op}"/>`;
const badge = (fill, cut, mark) => `<circle cx="12.5" cy="12.5" r="3.6" fill="${fill}" stroke="${cut}" stroke-width="1.4"/>${mark || ''}`;
const SYNC_FRAMES = 8;
// Синк (0.2.0, HANDOFF розд. 8 → Ф2, переробка 26.11 на прохання власника): звичайний знак + бейдж
// у правому нижньому куті. Бейдж — коло r 4 з центром (12,12): квадрат 8×8 = 25 % площі, межі на
// цілих пікселях у 16. Під бейджем у знаку прозора вирізка r 5 (щілина 1 px) — маскою, а не
// кольором панелі, тож бейдж відділений на будь-якій панелі. Коло залите кольором знака, стрілки
// вирізані з нього (прозорі): дві дуги по 110° з залитими наконечниками — спрощені круглі стрілки,
// бо refresh-cw у 6 px зливається. Фігура симетрична на 180°, 8 кадрів × 22,5° = пів оберту.
const BC = 12, BR = 4, AR = 2.3, AW = 1.25;
const pt = (a, r) => { const t = a * Math.PI / 180; return [BC + r * Math.cos(t), BC + r * Math.sin(t)]; };
const f2 = n => n.toFixed(2).replace(/\.?0+$/, '');
const arcArrow = a0 => { // дуга за годинниковою від a0 на 110°, наконечник на кінці
  const a1 = a0 + 110, [x0, y0] = pt(a0, AR), [x1, y1] = pt(a1, AR), t = a1 * Math.PI / 180;
  const tx = -Math.sin(t), ty = Math.cos(t), nx = Math.cos(t), ny = Math.sin(t);
  const tip = [x1 + tx * 1.35, y1 + ty * 1.35], b1 = [x1 - tx * .15 + nx * 1.2, y1 - ty * .15 + ny * 1.2], b2 = [x1 - tx * .15 - nx * 1.2, y1 - ty * .15 - ny * 1.2];
  return `<path d="M${f2(x0)} ${f2(y0)}A${AR} ${AR} 0 0 1 ${f2(x1)} ${f2(y1)}" fill="none" stroke="#000" stroke-width="${AW}"/>`
    + `<path d="M${f2(tip[0])} ${f2(tip[1])}L${f2(b1[0])} ${f2(b1[1])}L${f2(b2[0])} ${f2(b2[1])}Z" fill="#000" stroke="#000" stroke-width=".3" stroke-linejoin="round"/>`;
};
const syncBadge = (fg, deg, id) => `<defs><mask id="c${id}"><rect width="16" height="16" fill="#fff"/><circle cx="${BC}" cy="${BC}" r="${BR + 1}" fill="#000"/></mask>`
  + `<mask id="b${id}"><circle cx="${BC}" cy="${BC}" r="${BR}" fill="#fff"/><g transform="rotate(${deg} ${BC} ${BC})">${arcArrow(-160)}${arcArrow(20)}</g></mask></defs>`
  + `<g mask="url(#c${id})">${glyph(fg)}</g><rect x="${BC - BR}" y="${BC - BR}" width="${2 * BR}" height="${2 * BR}" fill="${fg}" mask="url(#b${id})"/>`;
const svg = inner => `<svg xmlns="http://www.w3.org/2000/svg" width="16" height="16" viewBox="0 0 16 16">${inner}</svg>\n`;
const files = {};
for (const th of ['light', 'dark']) {
  files[`tray-normal-${th}.svg`] = svg(glyph(FG[th]));
  files[`tray-offline-${th}.svg`] = svg(glyph(FG[th], .5));
  // Синк: знак + бейдж зі стрілками (див. syncBadge), 8 кадрів по 22,5°, показ по 100 мс.
  // tray-sync-<тема>.svg = кадр 0 — нерухомий варіант (вимкнена анімація в Windows, перший показ).
  for (let f = 0; f < SYNC_FRAMES; f++) {
    const s = svg(syncBadge(FG[th], f * 180 / SYNC_FRAMES, f));
    files[`tray-sync-${th}-${f}.svg`] = s;
    if (f === 0) files[`tray-sync-${th}.svg`] = s;
  }
  files[`tray-error-${th}.svg`] = svg(glyph(FG[th]) + badge('#D93A2B', CUT[th], '<path d="M12.5 10.9v1.8" stroke="#fff" stroke-width="1.2" stroke-linecap="round"/><circle cx="12.5" cy="14.1" r=".65" fill="#fff"/>'));
}
// Значок застосунку (exe, вікно, сповіщення): теракотовий квадрат + світлий знак
files['app.svg'] = `<svg xmlns="http://www.w3.org/2000/svg" width="256" height="256" viewBox="0 0 48 48"><rect width="48" height="48" rx="11" fill="#A8431A"/>
<g transform="translate(8 8) scale(1.333)" fill="none" stroke="#FFF6EF" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="4" width="18" height="16" rx="3.5"/><path d="M3 16.5 8.3 11.6a1.6 1.6 0 0 1 2.2 0L16 17"/><path d="m14 15 1.6-1.4a1.6 1.6 0 0 1 2.1 0L21 16.5"/></g><circle cx="28.7" cy="20" r="2.4" fill="#FFF6EF"/></svg>\n`;
for (const [n, s] of Object.entries(files)) fs.writeFileSync(path.join(OUT, n), s);

// PNG + ICO
function ico(pngs) { // [{size, buf}]
  const h = Buffer.alloc(6 + 16 * pngs.length); h.writeUInt16LE(0, 0); h.writeUInt16LE(1, 2); h.writeUInt16LE(pngs.length, 4);
  let off = h.length;
  pngs.forEach((p, i) => { const o = 6 + 16 * i; h[o] = p.size >= 256 ? 0 : p.size; h[o + 1] = p.size >= 256 ? 0 : p.size; h.writeUInt16LE(1, o + 4); h.writeUInt16LE(32, o + 6); h.writeUInt32LE(p.buf.length, o + 8); h.writeUInt32LE(off, o + 12); off += p.buf.length; });
  return Buffer.concat([h, ...pngs.map(p => p.buf)]);
}
(async () => {
  const { chromium } = require('playwright');
  const b = await chromium.launch(); const pg = await b.newPage();
  const shot = async (file, size) => {
    const s = fs.readFileSync(path.join(OUT, file), 'utf8').replace(/width="\d+" height="\d+"/, `width="${size}" height="${size}"`);
    await pg.setViewportSize({ width: size, height: size });
    await pg.setContent(`<html><body style="margin:0;background:transparent">${s}</body></html>`);
    return pg.screenshot({ omitBackground: true, clip: { x: 0, y: 0, width: size, height: size } });
  };
  fs.mkdirSync(path.join(OUT, 'png'), { recursive: true });
  for (const f of Object.keys(files).filter(f => f.startsWith('tray-'))) {
    const pngs = [];
    for (const z of [16, 20, 24, 32, 48]) { const buf = await shot(f, z); pngs.push({ size: z, buf }); fs.writeFileSync(path.join(OUT, 'png', f.replace('.svg', `-${z}.png`)), buf); }
    fs.writeFileSync(path.join(OUT, f.replace('.svg', '.ico')), ico(pngs));
  }
  const apng = [];
  for (const z of [16, 24, 32, 48, 64, 128, 256]) { const buf = await shot('app.svg', z); apng.push({ size: z, buf }); fs.writeFileSync(path.join(OUT, 'png', `app-${z}.png`), buf); }
  fs.writeFileSync(path.join(OUT, 'app.ico'), ico(apng));
  await b.close(); console.log('ok', Object.keys(files).length, 'svg');
})();
