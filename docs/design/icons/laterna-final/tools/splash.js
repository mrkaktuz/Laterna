// Velopack splash (480x300 and @2x 960x600) with the final colour L — same composition as laterna-8:
// art on the left (centre 140,150), "Laterna" Inter Bold 50 to the right (x 262, baseline 166).
// Background = the app tile's own gradient (light top-right #22202D -> dark bottom-left #080815, see info.json).
// Run: NODE_PATH=<node_modules with playwright> node tools/splash.js
const fs = require('fs'), path = require('path');
const ROOT = path.resolve(__dirname, '..'), OUT = path.join(ROOT, 'tray');
const info = JSON.parse(fs.readFileSync(path.join(ROOT, 'info.json'), 'utf8'));
const [lx0, ly0, lx1, ly1] = info.L.bbox, S = 1590;
const FONT = fs.readFileSync(path.join(ROOT, '../laterna-8/inter-latin.woff2')).toString('base64');
const FG = fs.readFileSync(path.join(ROOT, 'layers/foreground-full-1590crop.png')).toString('base64');
const CROP = 232, CX = 140, CY = 150; // L bbox centred on the old art's centre, ~176 px tall like the old art
const k = CROP / S, left = CX - ((lx0 + lx1) / 2) * k, top = CY - ((ly0 + ly1) / 2) * k;
const html = z => `<html><head><style>@font-face{font-family:InterL;src:url(data:font/woff2;base64,${FONT}) format('woff2');font-weight:100 900}
body{margin:0}</style></head><body><svg xmlns="http://www.w3.org/2000/svg" width="${480 * z}" height="${300 * z}" viewBox="0 0 480 300">
<defs><linearGradient id="bg" x1="1" y1="0" x2="0" y2="1"><stop offset="0" stop-color="${info.bgTR}"/><stop offset=".5" stop-color="${info.bgMean}"/><stop offset="1" stop-color="${info.bgBL}"/></linearGradient>
<radialGradient id="glow" cx="${CX}" cy="${CY}" r="150" gradientUnits="userSpaceOnUse"><stop offset="0" stop-color="#7A4FD0" stop-opacity=".26"/><stop offset=".55" stop-color="#C2508F" stop-opacity=".08"/><stop offset="1" stop-color="#C2508F" stop-opacity="0"/></radialGradient></defs>
<rect width="480" height="300" fill="url(#bg)"/><rect width="480" height="300" fill="url(#glow)"/>
<image href="data:image/png;base64,${FG}" x="${left.toFixed(2)}" y="${top.toFixed(2)}" width="${CROP}" height="${CROP}"/>
<text x="262" y="166" font-family="InterL, Inter, 'Segoe UI', sans-serif" font-weight="700" font-size="50" letter-spacing="-1" fill="#F3F0F8">Laterna</text>
</svg></body></html>`;
(async () => {
  const { chromium } = require('playwright');
  const b = await chromium.launch(); const p = await b.newPage();
  for (const [z, name] of [[1, 'splash.png'], [2, 'splash@2x.png']]) {
    await p.setViewportSize({ width: 480 * z, height: 300 * z });
    await p.setContent(html(z)); await p.evaluate(() => document.fonts.ready); await p.waitForTimeout(100);
    await p.screenshot({ path: path.join(OUT, name), clip: { x: 0, y: 0, width: 480 * z, height: 300 * z } });
  }
  await b.close(); console.log('ok', { left: +left.toFixed(1), top: +top.toFixed(1), lHeight: +((ly1 - ly0) * k).toFixed(1) });
})();
