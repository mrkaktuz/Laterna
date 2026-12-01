// Laterna tray icons (Windows notification area) from the final L silhouette (variant B, SHORTEN=122).
// The glyph = layers/silhouette-1590crop.png, area-resampled per size with a small sub-pixel search (crisper edges),
// one tone per taskbar theme; the state badges are the same as in laterna-8 (bottom-right, cut-out ring).
// Writes tray/*.ico (same names as src/Twp.Desktop/Assets) + tray/png/<name>-<size>.png.
// Run: NODE_PATH=<node_modules with playwright> node tools/tray.js
const fs = require('fs'), path = require('path'), cp = require('child_process');
const ROOT = path.resolve(__dirname, '..'), OUT = process.env.OUT || path.join(ROOT, 'tray'), PNGD = path.join(OUT, 'png');
fs.mkdirSync(PNGD, { recursive: true });
const S = 1590;
const sil = (() => { const raw = cp.execFileSync('ffmpeg', ['-v', 'error', '-i', path.join(ROOT, 'layers/silhouette-1590crop.png'), '-vf', 'alphaextract', '-f', 'rawvideo', '-pix_fmt', 'gray', '-'], { maxBuffer: 1 << 26 });
  const a = new Float32Array(S * S); for (let k = 0; k < S * S; k++) a[k] = raw[k] / 255; return a; })();
const info = JSON.parse(fs.readFileSync(path.join(ROOT, 'info.json'), 'utf8'));
const [lx0, ly0, lx1, ly1] = info.L.bbox, bw = lx1 - lx0 + 1, bh = ly1 - ly0 + 1;

function weights(dn, srcN, off, scale) {
  const out = [];
  for (let i = 0; i < dn; i++) { const a = off + i * scale, b = a + scale, list = [];
    for (let s = Math.floor(a); s < Math.ceil(b); s++) { if (s < 0 || s >= srcN) continue; const w = Math.min(b, s + 1) - Math.max(a, s); if (w > 0) list.push([s, w / scale]); }
    out.push(list); }
  return out;
}
// glyph of height hPx, bbox top-left at (x0, y0) dst px
function glyph(N, hPx, x0, y0) {
  const scale = bh / hPx, offX = lx0 - x0 * scale, offY = ly0 - y0 * scale;
  const wx = weights(N, S, offX, scale), wy = weights(N, S, offY, scale);
  const tmp = new Float32Array(S * N), dst = new Float32Array(N * N);
  for (let j = ly0 - 2; j <= ly1 + 2; j++) for (let i = 0; i < N; i++) { let v = 0; for (const [s, w] of wx[i]) v += sil[j * S + s] * w; tmp[j * N + i] = v; }
  for (let j = 0; j < N; j++) for (let i = 0; i < N; i++) { let v = 0; for (const [s, w] of wy[j]) v += tmp[s * N + i] * w; dst[j * N + i] = Math.min(1, v); }
  return dst;
}
// Pick height / sub-pixel position: least "grey" (a·(1−a)) with the bbox kept near the centre (±0.5 px).
const FILL = 0.92; // glyph height / icon size
function best(N) {
  let top = null;
  for (let hk = 0.9; hk <= 0.945; hk += 0.0075) {
    const h = N * hk, w = h * bw / bh, cx = (N - w) / 2 - 0.25 * N / 16, cy = (N - h) / 2; // a touch left: the badge sits bottom-right
    for (let dx = -0.5; dx <= 0.5; dx += 0.125) for (let dy = -0.375; dy <= 0.375; dy += 0.125) {
      const g = glyph(N, h, cx + dx, cy + dy); let grey = 0, ink = 0;
      for (const a of g) { grey += a * (1 - a); ink += a; }
      const cost = grey / ink + 0.02 * (Math.abs(dx) + Math.abs(dy)) + 0.4 * Math.abs(hk - FILL);
      if (!top || cost < top.cost) top = { cost, g, h, x: cx + dx, y: cy + dy };
    }
  }
  return top;
}
const SIZES = [16, 20, 24, 32, 40, 48];
const FG = { light: [0x1C, 0x1C, 0x1C], dark: [0xFF, 0xFF, 0xFF] };
const enc = (rgba, N) => cp.execFileSync('ffmpeg', ['-v', 'error', '-f', 'rawvideo', '-pix_fmt', 'rgba', '-s', `${N}x${N}`, '-i', '-', '-f', 'image2pipe', '-vcodec', 'png', '-'], { input: rgba });
const glyphPng = (g, N, th) => { const b = Buffer.alloc(N * N * 4); for (let k = 0; k < N * N; k++) { b.set(FG[th], k * 4); b[k * 4 + 3] = Math.round(g[k] * 255); } return enc(b, N); };

// Badges: identical geometry to laterna-8 (16-unit grid).
// Badge in the TOP-right corner (laterna-8 had bottom-right): the L's empty quadrant, so the foot stays whole.
const BX = 12, BY = +(process.env.BADGE_Y || 4), BR = 4, AR = 2.3, AW = 1.25;
const FGH = { light: '#1C1C1C', dark: '#FFFFFF' };
const pt = (a, r) => { const t = a * Math.PI / 180; return [BX + r * Math.cos(t), BY + r * Math.sin(t)]; };
const f2 = n => n.toFixed(2).replace(/\.?0+$/, '');
const arcArrow = a0 => {
  const a1 = a0 + 110, [x0, y0] = pt(a0, AR), [x1, y1] = pt(a1, AR), t = a1 * Math.PI / 180;
  const tx = -Math.sin(t), ty = Math.cos(t), nx = Math.cos(t), ny = Math.sin(t);
  const tip = [x1 + tx * 1.35, y1 + ty * 1.35], b1 = [x1 - tx * .15 + nx * 1.2, y1 - ty * .15 + ny * 1.2], b2 = [x1 - tx * .15 - nx * 1.2, y1 - ty * .15 - ny * 1.2];
  return `<path d="M${f2(x0)} ${f2(y0)}A${AR} ${AR} 0 0 1 ${f2(x1)} ${f2(y1)}" fill="none" stroke="#000" stroke-width="${AW}"/>`
    + `<path d="M${f2(tip[0])} ${f2(tip[1])}L${f2(b1[0])} ${f2(b1[1])}L${f2(b2[0])} ${f2(b2[1])}Z" fill="#000" stroke="#000" stroke-width=".3" stroke-linejoin="round"/>`;
};
function traySvg(N, th, state, frame, glyphUri) {
  let defs = '', mark = `<image href="${glyphUri}" x="0" y="0" width="16" height="16" style="image-rendering:pixelated"/>`, extra = '';
  if (state === 'offline') mark = `<g opacity=".5">${mark}</g>`;
  if (state === 'sync' || state === 'error') {
    defs += `<mask id="cut" maskUnits="userSpaceOnUse" x="0" y="0" width="16" height="16"><rect width="16" height="16" fill="#fff"/><circle cx="${BX}" cy="${BY}" r="${BR + 1}" fill="#000"/></mask>`;
    mark = `<g mask="url(#cut)">${mark}</g>`;
  }
  if (state === 'sync') {
    defs += `<mask id="bd" maskUnits="userSpaceOnUse" x="0" y="0" width="16" height="16"><circle cx="${BX}" cy="${BY}" r="${BR}" fill="#fff"/><g transform="rotate(${frame * 22.5} ${BX} ${BY})">${arcArrow(-160)}${arcArrow(20)}</g></mask>`;
    extra = `<rect x="${BX - BR}" y="${BY - BR}" width="${2 * BR}" height="${2 * BR}" fill="${FGH[th]}" mask="url(#bd)"/>`;
  }
  if (state === 'error') extra = `<circle cx="${BX}" cy="${BY}" r="${BR}" fill="#D93A2B"/><path d="M${BX} ${BY - 2.1}v2.3" stroke="#fff" stroke-width="1.3" stroke-linecap="round"/><circle cx="${BX}" cy="${BY + 1.9}" r=".72" fill="#fff"/>`;
  return `<svg xmlns="http://www.w3.org/2000/svg" width="${N}" height="${N}" viewBox="0 0 16 16"><defs>${defs}</defs>${mark}${extra}</svg>`;
}
function ico(entries) {
  const h = Buffer.alloc(6 + 16 * entries.length); h.writeUInt16LE(0, 0); h.writeUInt16LE(1, 2); h.writeUInt16LE(entries.length, 4);
  let off = h.length;
  entries.forEach(([s, b], i) => { const o = 6 + 16 * i; h[o] = s; h[o + 1] = s; h.writeUInt16LE(1, o + 4); h.writeUInt16LE(32, o + 6); h.writeUInt32LE(b.length, o + 8); h.writeUInt32LE(off, o + 12); off += b.length; });
  return Buffer.concat([h, ...entries.map(e => e[1])]);
}
const FILES = [];
for (const th of ['light', 'dark']) {
  for (const st of ['normal', 'offline', 'error']) FILES.push([`tray-${st}-${th}`, th, st, 0]);
  FILES.push([`tray-sync-${th}`, th, 'sync', 0]);
  for (let i = 0; i < 8; i++) FILES.push([`tray-sync-${th}-${i}`, th, 'sync', i]);
}
(async () => {
  const G = {}, fit = {};
  for (const N of SIZES) { const b = best(N); G[N] = b.g; fit[N] = { h: +b.h.toFixed(3), x: +b.x.toFixed(3), y: +b.y.toFixed(3), grey: +b.cost.toFixed(4) }; }
  const { chromium } = require('playwright');
  const br = await chromium.launch(); const pg = await br.newPage();
  for (const [name, th, st, fr] of FILES) {
    const entries = [];
    for (const N of SIZES) {
      const uri = 'data:image/png;base64,' + glyphPng(G[N], N, th).toString('base64');
      await pg.setViewportSize({ width: N, height: N });
      await pg.setContent(`<html><body style="margin:0;background:transparent">${traySvg(N, th, st, fr, uri)}</body></html>`);
      const buf = await pg.screenshot({ omitBackground: true, clip: { x: 0, y: 0, width: N, height: N } });
      fs.writeFileSync(path.join(PNGD, `${name}-${N}.png`), buf); entries.push([N, buf]);
    }
    fs.writeFileSync(path.join(OUT, name + '.ico'), ico(entries));
  }
  await br.close();
  fs.writeFileSync(path.join(OUT, 'fit.json'), JSON.stringify({ source: 'layers/silhouette-1590crop.png', sizes: SIZES, fill: FILL, fit }, null, 1));
  console.log(JSON.stringify(fit));
})();
