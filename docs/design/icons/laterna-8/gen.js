// Laterna, значок напряму №8 (обрав власник 28.11.2026 з колажу ідей): аркуш + файли.
// Пише <варіант>/*.svg (Android adaptive 108 dp: background, foreground, monochrome; app.svg — значок застосунку),
// main/ (трей: normal, sync 0–7, offline, error × light/dark панель, .svg + .ico; app.ico; splash.svg),
// png/ (лаунчер у масках, тематичний, полотно, app 1024/512/256, трей 16/32, головні екрани, заставка 480×300 і 960×600),
// sheet.html → sheet.png.
// Запуск: NODE_PATH=<тека node_modules з playwright> node gen.js   (нічого поза цією текою не змінює)
const fs = require('fs'), path = require('path');
const A = require('./art.js');
const DIR = __dirname, PNG = path.join(DIR, 'png'), MAIN = path.join(DIR, 'main');
fs.mkdirSync(PNG, { recursive: true }); fs.mkdirSync(MAIN, { recursive: true });

const CAM = { yaw: 0, pitch: 14, D: 260 };
const V = {
  '8': {
    title: '8 · Віяло на екран', small: 3,
    note: 'Як у колажі: шість карток летять дугою з телефона на монітор, праворуч об’ємна L. Найбільше руху й кольору.',
    cam: CAM, opt: {},
  },
  '8b': {
    title: '8b · Ближче, 4 картки', small: 2,
    note: 'Монітор розвернутий до нас, карток менше й вони більші, L більша. Спокійніше; на 48 dp читається краще за 8.',
    cam: CAM, opt: { nCards: 4, monYaw: -16, cardSize: 1.45, lSize: 1.5, lPos: [33, -20, 22], phoneYaw: 18 },
  },
  '8c': {
    title: '8c · Згори', small: 3,
    note: 'Камера вище, ізометрія виразніша: видно верхні грані L і підставки. Більше «іграшковості», як у колажі.',
    cam: { yaw: 0, pitch: 28, D: 260 }, opt: { nCards: 5, monYaw: -36, cardSize: 1.25, lSize: 1.35, lYaw: 38 },
  },
};
const FAV = '8';

// ── SVG-збирачі ────────────────────────────────────────────────────────────
const svg = (w, h, vb, inner) => `<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}" viewBox="${vb}">${inner}</svg>\n`;
const fg108 = k => svg(108, 108, '0 0 108 108', A.render(A.fullArt, V[k].cam, { type: 'circle', R: 32, cx: 54, cy: 54 }, V[k].opt));
const bg108 = () => svg(108, 108, '0 0 108 108', A.bgArt(108, 108));
// monochrome: спрощений знак 16 → 108, у безпечному колі (центр знака ≈ 7.9,7.9; k 3.05 → ~46 dp)
const markAt = (m, k, cx, cy) => `<defs>${m.defs}</defs><g transform="translate(${cx} ${cy}) scale(${k}) translate(-7.9 -7.9)">${m.body}</g>`;
const mono108 = k => svg(108, 108, '0 0 108 108', markAt(A.smallMark({ cards: V[k].small, mode: 'mono', id: 'm' }), 3.05, 54, 54));
// Значок застосунку (Windows, README): тло на заокругленому квадраті + повний малюнок
const appSvg = k => svg(1024, 1024, '0 0 100 100', `<defs><clipPath id="tile"><rect width="100" height="100" rx="22"/></clipPath></defs><g clip-path="url(#tile)">${A.bgArt(100, 100, 'ab')}${A.render(A.fullArt, V[k].cam, { type: 'box', side: 80, cx: 50, cy: 50 }, V[k].opt)}</g>`);
// Малий значок застосунку 16–32 (app.ico): спрощений знак на темній плитці
const appSmallSvg = k => svg(32, 32, '0 0 16 16', `<defs><linearGradient id="t" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="${A.PAL.bgCore}"/><stop offset="1" stop-color="${A.PAL.bgEdge}"/></linearGradient></defs><rect width="16" height="16" rx="3.4" fill="url(#t)"/>${markAt(A.smallMark({ cards: V[k].small, id: 'a' }), .78, 8, 8)}`);

// ── Трей: ті самі стани, що в чинних tray-*.svg (бейдж у правому нижньому куті, виріз прозорий) ──
const FG = { light: '#1C1C1C', dark: '#FFFFFF' };
const BC = 12, BR = 4, AR = 2.3, AW = 1.25;
const pt = (a, r) => { const t = a * Math.PI / 180; return [BC + r * Math.cos(t), BC + r * Math.sin(t)]; };
const f2 = n => n.toFixed(2).replace(/\.?0+$/, '');
const arcArrow = a0 => {
  const a1 = a0 + 110, [x0, y0] = pt(a0, AR), [x1, y1] = pt(a1, AR), t = a1 * Math.PI / 180;
  const tx = -Math.sin(t), ty = Math.cos(t), nx = Math.cos(t), ny = Math.sin(t);
  const tip = [x1 + tx * 1.35, y1 + ty * 1.35], b1 = [x1 - tx * .15 + nx * 1.2, y1 - ty * .15 + ny * 1.2], b2 = [x1 - tx * .15 - nx * 1.2, y1 - ty * .15 - ny * 1.2];
  return `<path d="M${f2(x0)} ${f2(y0)}A${AR} ${AR} 0 0 1 ${f2(x1)} ${f2(y1)}" fill="none" stroke="#000" stroke-width="${AW}"/>`
    + `<path d="M${f2(tip[0])} ${f2(tip[1])}L${f2(b1[0])} ${f2(b1[1])}L${f2(b2[0])} ${f2(b2[1])}Z" fill="#000" stroke="#000" stroke-width=".3" stroke-linejoin="round"/>`;
};
const tray = (th, state, frame = 0, cards = 3) => {
  const offline = state === 'offline';
  const m = A.smallMark({ cards, mode: offline ? 'mono' : 'color', id: 't' });
  let mark = offline ? `<g fill="${FG[th]}" opacity=".5">${m.body.replace(/fill="#000"/g, `fill="${FG[th]}"`)}</g>` : m.body;
  let extra = '', defs = m.defs;
  if (state === 'sync' || state === 'error') {
    defs += `<mask id="cut" maskUnits="userSpaceOnUse" x="0" y="0" width="16" height="16"><rect width="16" height="16" fill="#fff"/><circle cx="${BC}" cy="${BC}" r="${BR + 1}" fill="#000"/></mask>`;
    mark = `<g mask="url(#cut)">${mark}</g>`;
  }
  if (state === 'sync') {
    defs += `<mask id="bd" maskUnits="userSpaceOnUse" x="0" y="0" width="16" height="16"><circle cx="${BC}" cy="${BC}" r="${BR}" fill="#fff"/><g transform="rotate(${frame * 22.5} ${BC} ${BC})">${arcArrow(-160)}${arcArrow(20)}</g></mask>`;
    extra = `<rect x="${BC - BR}" y="${BC - BR}" width="${2 * BR}" height="${2 * BR}" fill="${FG[th]}" mask="url(#bd)"/>`;
  }
  if (state === 'error') extra = `<circle cx="${BC}" cy="${BC}" r="${BR}" fill="#D93A2B"/><path d="M${BC} ${BC - 2.1}v2.3" stroke="#fff" stroke-width="1.3" stroke-linecap="round"/><circle cx="${BC}" cy="${BC + 1.9}" r=".72" fill="#fff"/>`;
  return svg(16, 16, '0 0 16 16', `<defs>${defs}</defs>${mark}${extra}`);
};

// ── Заставка (Velopack, 480×300): тло, малюнок ліворуч, «Laterna» праворуч ──
const FONT = `@font-face{font-family:InterL;src:url(data:font/woff2;base64,${fs.readFileSync(path.join(DIR, 'inter-latin.woff2')).toString('base64')}) format('woff2');font-weight:100 900}`;
const splashSvg = () => svg(480, 300, '0 0 480 300', `${A.bgArt(480, 300, 'sp')}${A.render(A.fullArt, CAM, { type: 'box', side: 200, cx: 140, cy: 150 }, V[FAV].opt)}
<text x="262" y="166" font-family="InterL, Inter, 'Segoe UI', sans-serif" font-weight="700" font-size="50" letter-spacing="-1" fill="#F6EDE0">Laterna</text>`);

// ── Запис SVG ──────────────────────────────────────────────────────────────
for (const k of Object.keys(V)) {
  const d = path.join(DIR, k); fs.mkdirSync(d, { recursive: true });
  fs.writeFileSync(path.join(d, 'ic_launcher_background.svg'), bg108());
  fs.writeFileSync(path.join(d, 'ic_launcher_foreground.svg'), fg108(k));
  fs.writeFileSync(path.join(d, 'ic_launcher_monochrome.svg'), mono108(k));
  fs.writeFileSync(path.join(d, 'app.svg'), appSvg(k));
  fs.writeFileSync(path.join(d, 'app-small.svg'), appSmallSvg(k));
  for (const th of ['light', 'dark']) fs.writeFileSync(path.join(d, `tray-normal-${th}.svg`), tray(th, 'normal', 0, V[k].small));
}
const TRAYFILES = [];
for (const th of ['light', 'dark']) {
  for (const st of ['normal', 'offline', 'error']) TRAYFILES.push([`tray-${st}-${th}.svg`, tray(th, st)]);
  TRAYFILES.push([`tray-sync-${th}.svg`, tray(th, 'sync', 0)]);
  for (let i = 0; i < 8; i++) TRAYFILES.push([`tray-sync-${th}-${i}.svg`, tray(th, 'sync', i)]);
}
for (const [n, s] of TRAYFILES) fs.writeFileSync(path.join(MAIN, n), s);
fs.writeFileSync(path.join(MAIN, 'splash.svg'), splashSvg());

// ── Аркуш ──────────────────────────────────────────────────────────────────
let uid = 0;
const uniq = s => { const p = `u${++uid}_`; return s.replace(/id="([^"]+)"/g, `id="${p}$1"`).replace(/url\(#([^)]+)\)/g, `url(#${p}$1)`); };
const read = (file, z) => uniq(fs.readFileSync(file, 'utf8').replace(/<svg ([^>]*?)width="\d+" height="\d+"/, `<svg $1width="${z}" height="${z}"`));
const b64 = file => `data:image/svg+xml;base64,${fs.readFileSync(file).toString('base64')}`;
const THEMED = { light: { bg: '#F4E3D3', fg: '#5A2A12' }, dark: { bg: '#3A2A20', fg: '#F2C9A8' } };
const masked = (k, z, r, mono) => {
  const th = mono ? THEMED[mono] : null, d = path.join(DIR, k), o = `position:absolute;left:${-z / 4}px;top:${-z / 4}px`;
  return `<div style="width:${z}px;height:${z}px;border-radius:${r};overflow:hidden;position:relative;flex:none;${th ? `background:${th.bg}` : ''}">
  ${th ? `<div style="${o};width:${z * 1.5}px;height:${z * 1.5}px;background:${th.fg};-webkit-mask:url(${b64(path.join(d, 'ic_launcher_monochrome.svg'))}) center/100% 100%"></div>`
    : `<div style="${o}">${read(path.join(d, 'ic_launcher_background.svg'), z * 1.5)}</div><div style="${o}">${read(path.join(d, 'ic_launcher_foreground.svg'), z * 1.5)}</div>`}</div>`;
};
const canvas = (k, z) => `<div style="position:relative;width:${z}px;height:${z}px;flex:none">
  <div style="position:absolute;inset:0">${read(path.join(DIR, k, 'ic_launcher_background.svg'), z)}</div>
  <div style="position:absolute;inset:0">${read(path.join(DIR, k, 'ic_launcher_foreground.svg'), z)}</div>
  <svg style="position:absolute;inset:0" width="${z}" height="${z}" viewBox="0 0 108 108" fill="none" stroke-width=".5" stroke-dasharray="2 1.5"><rect x="18" y="18" width="72" height="72" stroke="#fff6"/><circle cx="54" cy="54" r="33" stroke="#FF6B6Bcc"/></svg></div>`;
const PANEL = { light: '#F3F3F3', dark: '#202020' };
const trayRow = (files, th) => `<div class="tray" style="background:${PANEL[th]}">${files.map(([n, f16, f32]) => `<figure><div class="ti"><img src="${f16}" width="16" height="16" alt=""><img src="${f32}" width="32" height="32" alt=""><img class="px" src="${f16}" width="64" height="64" alt=""></div><figcaption style="color:${th === 'dark' ? '#BBB' : '#555'}">${n}</figcaption></figure>`).join('')}</div>`;

const homeScreen = (wall, labelDark) => `<div class="home ${wall}">${Object.keys(V).map(k => `<figure>${masked(k, 56, '50%')}<figcaption>Laterna</figcaption></figure>`).join('')}
${['#6E8B6A', '#E3D3B8', '#4E6C8A'].map(c => `<figure><div style="width:56px;height:56px;border-radius:50%;background:${c};opacity:.9"></div><figcaption>&nbsp;</figcaption></figure>`).join('')}
${Object.keys(V).map(k => `<figure>${masked(k, 56, '32%')}<figcaption>Laterna</figcaption></figure>`).join('')}
<figure>${masked(FAV, 56, '50%', labelDark ? 'dark' : 'light')}<figcaption>тематичний</figcaption></figure></div>`;

const STATES = [['звичайний', 'normal'], ['синк', 'sync'], ['офлайн', 'offline'], ['помилка', 'error']];
const page = `<!doctype html><html lang="uk"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Значок Laterna 8</title>
<style>
${FONT}
:root{--bg:#F6F4F0;--card:#fff;--text:#1F1C19;--mute:#5F574E;--line:#E4DED5;--acc:#A8431A;color-scheme:light dark}
@media (prefers-color-scheme:dark){:root:not([data-theme=light]){--bg:#191816;--card:#24221F;--text:#F2EEE8;--mute:#B5ADA2;--line:#3A3631;--acc:#F2915F}}
:root[data-theme=dark]{--bg:#191816;--card:#24221F;--text:#F2EEE8;--mute:#B5ADA2;--line:#3A3631;--acc:#F2915F}
*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--text);font:15px/1.45 InterL,"Segoe UI",system-ui,sans-serif;padding:32px 16px}
.wrap{max-width:1180px;margin:0 auto}h1{font-size:26px;margin:0 0 4px}h2{font-size:18px;margin:36px 0 12px}
.sub{color:var(--mute);margin:0 0 8px;max-width:840px}
.grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(330px,1fr));gap:16px}
.card{background:var(--card);border:1px solid var(--line);border-radius:16px;padding:18px;min-width:0}
.card h3{margin:0 0 4px;font-size:17px}.card p{margin:6px 0 12px;color:var(--mute);font-size:13.5px}
.fav{outline:2px solid var(--acc);outline-offset:-1px}.badge{display:inline-block;font-size:12px;font-weight:600;color:var(--acc);border:1px solid var(--acc);border-radius:999px;padding:1px 8px;margin-left:6px;vertical-align:2px}
.masks{display:flex;gap:10px;align-items:center;flex-wrap:wrap;margin:10px 0}
.lbl{font-size:12px;color:var(--mute);margin:12px 0 4px}
.tray{display:flex;gap:18px;align-items:flex-end;padding:12px;border-radius:10px;margin-bottom:6px;flex-wrap:wrap}
.tray figure{margin:0}.tray figcaption{font-size:11.5px;margin-top:4px}.ti{display:flex;gap:10px;align-items:center}
.px{image-rendering:pixelated}
.home{display:flex;gap:18px;padding:20px;border-radius:16px;flex-wrap:wrap;margin-bottom:12px}
.home figure{margin:0;text-align:center;font-size:12.5px;width:72px;display:flex;flex-direction:column;align-items:center}
.home figcaption{margin-top:6px;white-space:nowrap}
.h-light{background:linear-gradient(165deg,#F7E6CF 0%,#E9B98F 45%,#B9876A 100%)}.h-light figure{color:#2A1E16}
.h-dark{background:linear-gradient(165deg,#22273A 0%,#141520 55%,#0B0B10 100%)}.h-dark figure{color:#EEE}
.row{display:flex;gap:18px;flex-wrap:wrap;align-items:flex-end}.row figure{margin:0;font-size:12.5px;color:var(--mute)}
.row img{display:block;border-radius:8px;max-width:100%;height:auto}
.ask{background:var(--card);border:1px solid var(--line);border-left:4px solid var(--acc);border-radius:12px;padding:14px 18px}
.ask li{margin:4px 0}
ul.legal{margin:0;padding-left:20px;color:var(--mute)}
</style></head><body><div class="wrap">
<h1>Laterna: значок, напрям 8</h1>
<p class="sub">28.11.2026 · за обраним варіантом №8 з колажу: монітор і телефон, віяло яскравих карток-шпалер летить на екран, об’ємна жовто-помаранчева L, темне тепле тло. Усе — вектор (SVG з градієнтами), PNG — рендери.</p>

<h2>Три варіанти</h2>
<div class="grid">${Object.entries(V).map(([k, v]) => `<div class="card${k === FAV ? ' fav' : ''}">
  <h3>${v.title}${k === FAV ? '<span class="badge">рекомендую</span>' : ''}</h3><p>${v.note}</p>
  <div class="lbl">Android: коло · сквіркл · квадрат</div>
  <div class="masks">${masked(k, 80, '50%')}${masked(k, 80, '32%')}${masked(k, 80, '16%')}</div>
  <div class="lbl">Тематичний (monochrome — спрощений знак): світла · темна тема</div>
  <div class="masks">${masked(k, 64, '50%', 'light')}${masked(k, 64, '50%', 'dark')}</div>
  <div class="lbl">Полотно 108 dp: пунктир — видима зона 72 і безпечне коло 66</div>
  ${canvas(k, 200)}
  <div class="lbl">Трей Windows (спрощений знак, ${v.small} картки): 16 · 32 · 16 ×4</div>
  ${trayRow([['звичайний', `png/${k}-tray-normal-light-16.png`, `png/${k}-tray-normal-light-32.png`]], 'light')}
  ${trayRow([['звичайний', `png/${k}-tray-normal-dark-16.png`, `png/${k}-tray-normal-dark-32.png`]], 'dark')}
</div>`).join('')}</div>

<h2>Два рівні деталізації</h2>
<p class="sub">Повний малюнок — від 48 dp і в README; на 16–32 px і в monochrome — спрощений знак: три картки сходинкою (летять у кут) і L, вирізана в передній. Кольори ті самі: фіолетова, коралова, жовто-помаранчева.</p>
<div class="row">
  <figure><img src="png/8-app-256.png" width="256" height="256" alt="Повний значок 256"><br>повний · 256</figure>
  <figure><img src="png/8-app-512.png" width="128" height="128" alt=""><br>128</figure>
  <figure><img src="png/8-app-48.png" width="48" height="48" alt=""><br>48</figure>
  <figure><img src="png/8-app-small-32.png" width="32" height="32" alt=""><br>спрощений · 32</figure>
  <figure><img src="png/8-app-small-24.png" width="24" height="24" alt=""><br>24</figure>
  <figure><img src="png/8-app-small-16.png" width="16" height="16" alt=""><br>16</figure>
  <figure><img class="px" src="png/8-app-small-16.png" width="64" height="64" alt=""><br>16 ×4</figure>
</div>

<h2>Трей: стани (варіант 8)</h2>
<p class="sub">Як у чинних значках: синк і помилка — бейдж у правому нижньому куті з прозорим вирізом навколо; синк — 8 кадрів по 100 мс (кадр 0 = нерухомий); офлайн — знак одним кольором панелі на 50 %.</p>
${trayRow(STATES.map(([n, s]) => [n, `png/tray-${s}-light-16.png`, `png/tray-${s}-light-32.png`]), 'light')}
${trayRow(STATES.map(([n, s]) => [n, `png/tray-${s}-dark-16.png`, `png/tray-${s}-dark-32.png`]), 'dark')}
<div class="tray" style="background:${PANEL.dark}">${Array.from({ length: 8 }, (_, i) => `<img class="px" src="png/tray-sync-dark-${i}-16.png" width="48" height="48" alt="">`).join('')}</div>

<h2>На головному екрані</h2>
<p class="sub">Світлі й темні шпалери; коло і сквіркл; останній — тематичний значок Android 13+.</p>
<img src="png/home-light.png" width="1180" height="128" alt="Головний екран, світлі шпалери" style="border-radius:16px;margin-bottom:12px;max-width:100%;height:auto;display:block">
<img src="png/home-dark.png" width="1180" height="128" alt="Головний екран, темні шпалери" style="border-radius:16px;max-width:100%;height:auto;display:block">

<h2>Заставка (Velopack)</h2>
<div class="row"><figure><img src="png/splash.png" width="480" height="300" alt="Заставка Laterna"><br>480×300 (є @2x 960×600)</figure></div>

<h2>Межі, які тримав</h2>
<ul class="legal">
<li>Без ліхтаря-проєктора, променя, лампи, абажура, театральних мотивів; сяйво за екраном — розмите тло, не промінь.</li>
<li>Монітор узагальнений: рамка однакова з усіх боків (без «підборіддя»), підставка проста. Телефон — рівна рамка без вирізу й «чубчика». Без яблука, без логотипів.</li>
<li>Без синього Telegram і літачка; без ®/™; у заставці лише «Laterna».</li>
</ul>

<h2>Що вибрати</h2>
<div class="ask"><ol>
<li><b>Варіант:</b> 8, 8b чи 8c. Рекомендую <b>8</b>: найближчий до картинки, яку ви обрали, і найживіший; <b>8b</b> — якщо хочеться спокійніше й чіткіше на дрібних розмірах.</li>
<li><b>Трей:</b> три картки (8) чи дві (8b) — у 16 px обидва читаються; три — багатше.</li>
<li>Після вибору: заміню icons/ (трей, app.ico, splash) і icons/android/ на файли обраного варіанта.</li>
</ol></div>
</div></body></html>`;
fs.writeFileSync(path.join(DIR, 'sheet.html'), page);

// ── PNG і ICO ──────────────────────────────────────────────────────────────
function ico(pngs) {
  const h = Buffer.alloc(6 + 16 * pngs.length); h.writeUInt16LE(0, 0); h.writeUInt16LE(1, 2); h.writeUInt16LE(pngs.length, 4);
  let off = h.length;
  pngs.forEach((p, i) => { const o = 6 + 16 * i; h[o] = p.size >= 256 ? 0 : p.size; h[o + 1] = p.size >= 256 ? 0 : p.size; h.writeUInt16LE(1, o + 4); h.writeUInt16LE(32, o + 6); h.writeUInt32LE(p.buf.length, o + 8); h.writeUInt32LE(off, o + 12); off += p.buf.length; });
  return Buffer.concat([h, ...pngs.map(p => p.buf)]);
}
(async () => {
  const { chromium } = require('playwright');
  const b = await chromium.launch(); const pg = await b.newPage();
  const shotHtml = async (html, w, h, file, bg = 'transparent') => {
    await pg.setViewportSize({ width: w, height: h });
    await pg.setContent(`<html><head><style>${FONT}body{margin:0;background:${bg};font-family:InterL,sans-serif}</style></head><body>${html}</body></html>`);
    await pg.evaluate(() => document.fonts.ready); await pg.waitForTimeout(60);
    const buf = await pg.screenshot({ omitBackground: bg === 'transparent', clip: { x: 0, y: 0, width: w, height: h } });
    if (file) fs.writeFileSync(path.join(PNG, file), buf);
    return buf;
  };
  const shotSvg = (file, z, out) => shotHtml(read(file, z), z, z, out);
  for (const k of Object.keys(V)) {
    for (const [n, r] of [['circle', '50%'], ['squircle', '32%'], ['rounded', '16%']]) await shotHtml(masked(k, 192, r), 192, 192, `${k}-${n}-192.png`);
    for (const t of ['light', 'dark']) await shotHtml(masked(k, 192, '50%', t), 192, 192, `${k}-themed-${t}-192.png`);
    await shotHtml(canvas(k, 432), 432, 432, `${k}-canvas-432.png`);
    for (const z of [1024, 512, 256, 48]) await shotSvg(path.join(DIR, k, 'app.svg'), z, `${k}-app-${z}.png`);
    for (const z of [16, 24, 32]) await shotSvg(path.join(DIR, k, 'app-small.svg'), z, `${k}-app-small-${z}.png`);
    for (const t of ['light', 'dark']) for (const z of [16, 32]) await shotSvg(path.join(DIR, k, `tray-normal-${t}.svg`), z, `${k}-tray-normal-${t}-${z}.png`);
  }
  // Основний варіант: трей .ico (16, 20, 24, 32, 48) і app.ico (16, 24, 32 — спрощений; 48, 256 — повний)
  for (const [n] of TRAYFILES) {
    const pngs = [];
    const frame = /sync-(light|dark)-\d/.test(n);
    for (const z of [16, 20, 24, 32, 48]) {
      const keep = frame ? z === 16 : z === 16 || z === 32;
      pngs.push({ size: z, buf: await shotSvg(path.join(MAIN, n), z, keep ? n.replace('.svg', `-${z}.png`) : null) });
    }
    fs.writeFileSync(path.join(MAIN, n.replace('.svg', '.ico')), ico(pngs));
  }
  const apng = [];
  for (const z of [16, 24, 32]) apng.push({ size: z, buf: fs.readFileSync(path.join(PNG, `8-app-small-${z}.png`)) });
  for (const z of [48, 256]) apng.push({ size: z, buf: fs.readFileSync(path.join(PNG, `8-app-${z}.png`)) });
  fs.writeFileSync(path.join(MAIN, 'app.ico'), ico(apng));
  // заставка
  const sp = fs.readFileSync(path.join(MAIN, 'splash.svg'), 'utf8');
  await shotHtml(sp, 480, 300, 'splash.png');
  await shotHtml(sp.replace('width="480" height="300"', 'width="960" height="600"'), 960, 600, 'splash@2x.png');
  // головні екрани
  await shotHtml(`<style>.home{display:flex;gap:18px;padding:22px;flex-wrap:wrap;width:1180px;height:128px;box-sizing:border-box}.home figure{margin:0;text-align:center;font-size:12.5px;width:72px;display:flex;flex-direction:column;align-items:center}.home figcaption{margin-top:6px;white-space:nowrap}.h-light{background:linear-gradient(165deg,#F7E6CF 0%,#E9B98F 45%,#B9876A 100%)}.h-light figure{color:#2A1E16}.h-dark{background:linear-gradient(165deg,#22273A 0%,#141520 55%,#0B0B10 100%)}.h-dark figure{color:#EEE}</style>${homeScreen('h-light', false)}`, 1180, 128, 'home-light.png');
  await shotHtml(`<style>.home{display:flex;gap:18px;padding:22px;flex-wrap:wrap;width:1180px;height:128px;box-sizing:border-box}.home figure{margin:0;text-align:center;font-size:12.5px;width:72px;display:flex;flex-direction:column;align-items:center}.home figcaption{margin-top:6px;white-space:nowrap}.h-dark{background:linear-gradient(165deg,#22273A 0%,#141520 55%,#0B0B10 100%)}.h-dark figure{color:#EEE}</style>${homeScreen('h-dark', true)}`, 1180, 128, 'home-dark.png');
  // аркуш (світла й темна тема сторінки)
  const p2 = await b.newPage({ deviceScaleFactor: 1, colorScheme: 'light' });
  await p2.setViewportSize({ width: 1240, height: 900 });
  await p2.goto('file://' + path.join(DIR, 'sheet.html')); await p2.waitForTimeout(500);
  fs.writeFileSync(path.join(DIR, 'sheet.png'), await p2.screenshot({ fullPage: true }));
  await b.close(); console.log('ok');
})();
