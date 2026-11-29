// Laterna, напрям №8 (колаж Gemini, обраний власником 28.11.2026): монітор і телефон, віяло карток-шпалер
// летить із телефона на екран, об'ємна жовто-помаранчева «L», темне тло, глибина, теплі градієнти.
// Цей модуль — «рушій»: маленька 3D-проєкція площин і плит у SVG. Повний малюнок (≥ 48 dp, README) і
// спрощений знак (16–32 px, monochrome, трей) описано тут; gen.js збирає з них файли й аркуш.
// Юридичні межі (LEGAL 9.4/9.5): без ліхтаря-проєктора, променів, лампи, театру; монітор і телефон узагальнені
// (без «підборіддя», без «чубчика», без яблука); без синього Telegram і літачка; без ®/™.

const D2R = Math.PI / 180;
const f = n => (Math.round(n * 100) / 100).toString();

// ── Вектори ────────────────────────────────────────────────────────────────
const add = (a, b) => [a[0] + b[0], a[1] + b[1], a[2] + b[2]];
const mul = (a, k) => [a[0] * k, a[1] * k, a[2] * k];
const rot = (v, rx, ry, rz) => { // Z, потім X, потім Y (градуси)
  let [x, y, z] = v, c, s;
  c = Math.cos(rz * D2R); s = Math.sin(rz * D2R); [x, y] = [x * c - y * s, x * s + y * c];
  c = Math.cos(rx * D2R); s = Math.sin(rx * D2R); [y, z] = [y * c - z * s, y * s + z * c];
  c = Math.cos(ry * D2R); s = Math.sin(ry * D2R); [x, z] = [x * c + z * s, -x * s + z * c];
  return [x, y, z];
};
// Площина: центр o, кути повороту; локальні (a, b) → світ. b — угору.
const plane = (o, rx = 0, ry = 0, rz = 0) => {
  const u = rot([1, 0, 0], rx, ry, rz), v = rot([0, 1, 0], rx, ry, rz), n = rot([0, 0, 1], rx, ry, rz);
  return { o, u, v, n, at: (a, b, d = 0) => add(add(add(o, mul(u, a)), mul(v, b)), mul(n, d)) };
};
const rrect = (w, h, r, seg = 5) => { // локальний контур заокругленого прямокутника, центр (0,0)
  const pts = [], cs = [[w / 2 - r, h / 2 - r, 0], [-w / 2 + r, h / 2 - r, 90], [-w / 2 + r, -h / 2 + r, 180], [w / 2 - r, -h / 2 + r, 270]];
  for (const [cx, cy, a0] of cs) for (let i = 0; i <= seg; i++) { const a = (a0 + 90 * i / seg) * D2R; pts.push([cx + r * Math.cos(a), cy + r * Math.sin(a)]); }
  return pts;
};
const circle = (cx, cy, r, seg = 24) => Array.from({ length: seg }, (_, i) => [cx + r * Math.cos(i / seg * 2 * Math.PI), cy + r * Math.sin(i / seg * 2 * Math.PI)]);

// ── Сцена → SVG ────────────────────────────────────────────────────────────
function Scene(cam) {
  const P = p => { // камера: поворот світу, легка перспектива
    let [x, y, z] = rot(p, cam.pitch, cam.yaw, 0); const k = cam.D / (cam.D - z);
    return [x * k, -y * k];
  };
  let out = '', defs = '', gid = 0; const all = [];
  const pts2 = arr => arr.map(p => { const q = P(p); all.push(q); return q; });
  const d = arr => 'M' + arr.map(q => `${f(q[0])} ${f(q[1])}`).join('L') + 'Z';
  const area = arr => arr.reduce((s, q, i) => { const r = arr[(i + 1) % arr.length]; return s + q[0] * r[1] - r[0] * q[1]; }, 0);
  const S = {
    P,
    // Градієнт уздовж площини: від локальної точки a до b, стопи [[offset, color, opacity?]]
    grad(pl, a, b, stops) {
      const id = `g${++gid}`, A = P(pl.at(...a)), B = P(pl.at(...b));
      defs += `<linearGradient id="${id}" gradientUnits="userSpaceOnUse" x1="${f(A[0])}" y1="${f(A[1])}" x2="${f(B[0])}" y2="${f(B[1])}">${stops.map(s => `<stop offset="${s[0]}" stop-color="${s[1]}"${s[2] != null ? ` stop-opacity="${s[2]}"` : ''}/>`).join('')}</linearGradient>`;
      return `url(#${id})`;
    },
    radial(cx, cy, r, stops) {
      const id = `g${++gid}`;
      defs += `<radialGradient id="${id}" gradientUnits="userSpaceOnUse" cx="${f(cx)}" cy="${f(cy)}" r="${f(r)}">${stops.map(s => `<stop offset="${s[0]}" stop-color="${s[1]}"${s[2] != null ? ` stop-opacity="${s[2]}"` : ''}/>`).join('')}</radialGradient>`;
      return `url(#${id})`;
    },
    // Пласка фігура на площині
    shape(pl, loc, fill, extra = '', depth = 0) { out += `<path d="${d(pts2(loc.map(([a, b]) => pl.at(a, b, depth))))}" fill="${fill}" ${extra}/>`; },
    clipStart(pl, loc, depth = 0) { const id = `c${++gid}`; defs += `<clipPath id="${id}"><path d="${d(loc.map(([a, b]) => P(pl.at(a, b, depth))))}"/></clipPath>`; out += `<g clip-path="url(#${id})">`; },
    clipEnd() { out += '</g>'; },
    // Плита: контур loc на площині, товщина dep назад; бокові грані — лише видимі, затінені sideFill(кут)
    slab(pl, loc, dep, front, side, extra = '') {
      if (loc.reduce((s, q, i) => { const r = loc[(i + 1) % loc.length]; return s + q[0] * r[1] - r[0] * q[1]; }, 0) < 0) loc = loc.slice().reverse(); // контур — проти годинникової
      const F = loc.map(([a, b]) => pl.at(a, b, 0)), B = loc.map(([a, b]) => pl.at(a, b, -dep));
      const f2 = F.map(P), b2 = B.map(P), facing = area(f2) < 0;
      const sides = [];
      for (let i = 0; i < loc.length; i++) {
        const j = (i + 1) % loc.length, q = [f2[i], f2[j], b2[j], b2[i]];
        const ar = area(q);
        if ((ar < 0) === facing) continue;
        const e = [F[j][0] - F[i][0], F[j][1] - F[i][1]], len = Math.hypot(...e) || 1;
        sides.push({ q, z: (B[i][2] + B[j][2]) / 2, tilt: e[0] / len });
      }
      const shades = sides.map(s => s);
      out += `<g ${extra}>`;
      for (const s of shades) { s.q.forEach(q => all.push(q)); out += `<path d="${d(s.q)}" fill="${typeof side === 'function' ? side(s.tilt) : side}" stroke="${typeof side === 'function' ? side(s.tilt) : side}" stroke-width=".25" stroke-linejoin="round"/>`; }
      f2.forEach(q => all.push(q));
      out += `<path d="${d(facing ? f2 : b2)}" fill="${front}"/></g>`;
    },
    raw(s) { out += s; },
    rawDef(s) { defs += s; },
    id: p => `${p}${++gid}`,
    get out() { return out; }, get defs() { return defs; }, get pts() { return all; },
  };
  return S;
}

// ── Палітра (тепла; синього Telegram немає) ─────────────────────────────────
const PAL = {
  bgCore: '#3A2A22', bgEdge: '#120F0D', glow: '#FF8A3D',
  bezel: ['#4A4440', '#25211E'], bezelSide: '#151210', stand: ['#5A534D', '#2C2724'],
  sky: ['#4A2A9C', '#D23C8A', '#FF7A45', '#FFC36B'], sun: '#FFE08A', hillBack: '#8A3478', hillFront: '#3A1A4A',
  L: ['#FFD95A', '#FFB02E', '#F2762A'], Lside: ['#C24E14', '#9C3A0E', '#E07A22'],
  cards: [ // [верх, низ, пагорб]
    ['#FFD866', '#FF7A2E', '#D0471A'],
    ['#FF8A70', '#F0407A', '#A82460'],
    ['#D27BFF', '#7A45F0', '#4A26B0'],
    ['#4FE3C0', '#1FA59C', '#16707A'],
    ['#FFB060', '#F04F86', '#B02A6A'],
    ['#FFE78A', '#FFA040', '#E0641E'],
  ],
};

// ── Повний малюнок ──────────────────────────────────────────────────────────
// opt: yaw/pitch камери, nCards, fanSpread, monitorYaw, lScale
function fullArt(S, opt = {}) {
  const o = Object.assign({ nCards: 6, monYaw: -30, phoneYaw: 24, cardTilt: 0, lSize: 1.25, lPos: [30, -21, 20], flight: 1, cardSize: 1.2, lYaw: 32, phonePos: [-37, -15, 18], monPos: [12, 10, -14] }, opt);
  const ids = S.id('x');
  // м'яка тінь під предметами
  S.rawDef(`<filter id="${ids}b" x="-50%" y="-50%" width="200%" height="200%"><feGaussianBlur stdDeviation="2.2"/></filter>`);
  const floor = (x, z, rx, rz, op) => { const pl = plane([x, -31, z], -90, 0, 0); S.shape(pl, circle(0, 0, 1, 28).map(([a, b]) => [a * rx, b * rz]), '#000', `opacity="${op}" filter="url(#${ids}b)"`); };

  // Монітор: екран, рамка-плита, ніжка, підставка. Без «підборіддя»: рамка однакова з усіх боків.
  const [mx, my, mz] = o.monPos;
  const W = 56, H = 35, bz = 2.2;
  const mon = plane([mx, my, mz], -4, o.monYaw, 0);
  floor(mx + 2, mz + 2, 16, 7, .55);
  // підставка
  const base = plane([mx + 1.5, -29.5, mz + 1], -90, o.monYaw, 0);
  S.slab(base, rrect(22, 12, 5), 1.6, S.grad(base, [-11, 6], [11, -6], [[0, PAL.stand[0]], [1, PAL.stand[1]]]), '#1C1916');
  const neck = plane([mx + 1.5, -19, mz - 3.2], -8, o.monYaw, 0);
  S.slab(neck, rrect(7, 21, 1.6), 2, S.grad(neck, [-3, 0], [3, 0], [[0, PAL.stand[0]], [1, PAL.stand[1]]]), '#1C1916');
  S.slab(mon, rrect(W + bz * 2, H + bz * 2, 3.2), 3.2, S.grad(mon, [-30, 20], [30, -20], [[0, PAL.bezel[0]], [1, PAL.bezel[1]]]), t => t > .5 ? '#1A1715' : '#2A2522');
  // екран
  const scr = rrect(W, H, 1.4);
  S.shape(mon, scr, S.grad(mon, [0, H / 2], [0, -H / 2], [[0, PAL.sky[0]], [.42, PAL.sky[1]], [.72, PAL.sky[2]], [1, PAL.sky[3]]]), '', .05);
  S.clipStart(mon, scr, .05);
  S.shape(mon, circle(9, -3, 13), S.radial(0, 0, 1, [[0, '#fff', 0]]), 'opacity="0"', .05);
  S.shape(mon, circle(9, -4, 8.5, 32), PAL.sun, 'opacity=".95"', .05);
  S.shape(mon, [[-30, -6], [-18, 2], [-8, -3], [4, 4], [16, -4], [30, 0], [30, -20], [-30, -20]], PAL.hillBack, '', .05);
  S.shape(mon, [[-30, -11], [-14, -6], [2, -12], [18, -7], [30, -10], [30, -20], [-30, -20]], PAL.hillFront, '', .05);
  // відблиск скла
  S.shape(mon, [[-28, 18], [-14, 18], [-34, -18], [-48, -18]], '#fff', 'opacity=".10"', .06);
  S.shape(mon, [[-10, 18], [-6, 18], [-26, -18], [-30, -18]], '#fff', 'opacity=".07"', .06);
  S.clipEnd();

  // Траєкторія карток: від екрана телефона до лівої частини екрана монітора
  const [px, py, pz] = o.phonePos;
  const A = [px + 5, py + 21, pz + 3], Bp = [mx - 8 * o.flight, my + 1, mz + 9], C = [px - 1, py + 58, pz + 6];
  const bez = t => [0, 1, 2].map(i => (1 - t) ** 2 * A[i] + 2 * (1 - t) * t * C[i] + t * t * Bp[i]);
  const n = o.nCards;
  const cards = [];
  for (let i = 0; i < n; i++) {
    const t = n === 1 ? .5 : .1 + .9 * (n - 1 - i) / (n - 1); // i=0 — найближча до телефона… малюємо від далекої
    cards.push({ t, i });
  }
  // далекі (ближче до монітора) — спершу
  floor(px + 2, pz + 1, 9, 5, .5);
  const drawCard = ({ t, i }) => {
    const pos = bez(t), sc = (.74 + .36 * t) * o.cardSize;
    const ry = o.phoneYaw + (o.monYaw - o.phoneYaw) * t, rz = -22 + 38 * t + o.cardTilt, rx = -6 + 10 * t;
    const pl = plane(pos, rx, ry, rz), w = 15 * sc, h = 20 * sc, col = PAL.cards[i % PAL.cards.length];
    const loc = rrect(w, h, 1.8 * sc);
    S.slab(pl, loc, .9 * sc, S.grad(pl, [-w / 2, h / 2], [w / 2, -h / 2], [[0, col[0]], [1, col[1]]]), col[2]);
    S.clipStart(pl, loc, 0);
    S.shape(pl, circle(w * .18, h * .14, w * .16, 20), '#FFF3D6', 'opacity=".85"');
    S.shape(pl, [[-w, -h * .08], [-w * .15, h * .1], [w * .2, -h * .05], [w, h * .05], [w, -h], [-w, -h]], col[2], 'opacity=".6"');
    S.shape(pl, [[-w / 2, h / 2], [-w / 2 + w * .5, h / 2], [-w / 2, h / 2 - h * .5]], '#fff', 'opacity=".18"');
    S.clipEnd();
  };

  // Телефон (за картками, що вже злетіли, але перед монітором). Без «чубчика»: рівна тонка рамка.
  const ph = plane([px, py, pz], 8, o.phoneYaw, -6);
  const PW = 17, PH = 33;
  const drawPhone = () => {
    S.slab(ph, rrect(PW, PH, 3.6), 2.2, S.grad(ph, [-PW / 2, PH / 2], [PW / 2, -PH / 2], [[0, '#4C4541'], [1, '#221E1B']]), t => t > .5 ? '#191614' : '#34302C');
    const s = rrect(PW - 2.6, PH - 2.6, 2.4);
    S.shape(ph, s, S.grad(ph, [0, PH / 2], [0, -PH / 2], [[0, '#4B2A8C'], [.5, '#E0457B'], [1, '#FFA552']]), '', .05);
    S.clipStart(ph, s, .05);
    S.shape(ph, circle(2, 1, 4.2, 24), PAL.sun, 'opacity=".9"', .05);
    S.shape(ph, [[-10, -2], [-3, 3], [3, -1], [10, 2], [10, -20], [-10, -20]], PAL.hillBack, '', .05);
    S.shape(ph, [[-10, -7], [-1, -3], [10, -8], [10, -20], [-10, -20]], PAL.hillFront, '', .05);
    S.shape(ph, [[-10, 17], [-4, 17], [-10, 4]], '#fff', 'opacity=".12"', .06);
    S.clipEnd();
  };
  // порядок: картки біля монітора → телефон → картки біля телефона? Картки летять ВІД телефона, тож усі перед ним.
  drawPhone();
  for (const c of cards) drawCard(c);

  // Об'ємна L
  const s = 1.0 * o.lSize;
  const [lx, ly, lz] = o.lPos;
  floor(lx, lz - 2, 11 * s, 5 * s, .6);
  const Lp = plane([lx, ly, lz], -4, o.lYaw, 0);
  const sw = 7.2 * s, Lh = 24 * s, Lw = 17 * s, ft = 7 * s;
  const L = [[-Lw / 2, Lh / 2], [-Lw / 2 + sw, Lh / 2], [-Lw / 2 + sw, -Lh / 2 + ft], [Lw / 2, -Lh / 2 + ft], [Lw / 2, -Lh / 2], [-Lw / 2, -Lh / 2]];
  S.slab(Lp, L, 7 * s, S.grad(Lp, [-Lw / 2, Lh / 2], [Lw / 2, -Lh / 2], [[0, PAL.L[0]], [.55, PAL.L[1]], [1, PAL.L[2]]]), t => t > .5 ? PAL.Lside[0] : t < -.5 ? PAL.Lside[1] : PAL.Lside[2]);
  // фаска-блиск по верхніх краях
  S.shape(Lp, [[-Lw / 2, Lh / 2], [-Lw / 2 + sw, Lh / 2], [-Lw / 2 + sw - .9 * s, Lh / 2 - .9 * s], [-Lw / 2 + .9 * s, Lh / 2 - .9 * s]], '#FFF4C2', 'opacity=".85"', .02);
  S.shape(Lp, [[-Lw / 2 + sw, -Lh / 2 + ft], [Lw / 2, -Lh / 2 + ft], [Lw / 2 - .9 * s, -Lh / 2 + ft - .9 * s], [-Lw / 2 + sw + .9 * s, -Lh / 2 + ft - .9 * s]], '#FFF4C2', 'opacity=".7"', .02);
  S.shape(Lp, [[-Lw / 2, Lh / 2], [-Lw / 2 + .9 * s, Lh / 2 - .9 * s], [-Lw / 2 + .9 * s, -Lh / 2 + .9 * s], [-Lw / 2, -Lh / 2]], '#FFF4C2', 'opacity=".45"', .02);

  // кілька теплих іскор уздовж польоту (рух, не промінь)
  for (const [t, r, op] of [[.35, .7, .8], [.5, .5, .6], [.62, .9, .9], [.78, .45, .5], [.9, .6, .7], [.25, .4, .5]]) {
    const q = S.P(add(bez(t), [-3 + 9 * (t % .3), 11 + 6 * Math.sin(t * 9), 4]));
    S.raw(`<circle cx="${f(q[0])}" cy="${f(q[1])}" r="${r}" fill="#FFD27A" opacity="${op}"/>`);
  }
}

// Підганяє сцену: fit = 'circle' (у колі радіуса R навколо cx,cy) або 'box' (у квадраті side)
function render(build, cam, fit, opt) {
  const S = Scene(cam); build(S, opt);
  const xs = S.pts.map(p => p[0]), ys = S.pts.map(p => p[1]);
  const x0 = Math.min(...xs), x1 = Math.max(...xs), y0 = Math.min(...ys), y1 = Math.max(...ys);
  const cx = (x0 + x1) / 2, cy = (y0 + y1) / 2;
  let k;
  if (fit.type === 'circle') k = fit.R / Math.max(...S.pts.map(p => Math.hypot(p[0] - cx, p[1] - cy)));
  else k = fit.side / Math.max(x1 - x0, y1 - y0);
  return `<defs>${S.defs}</defs><g transform="translate(${f(fit.cx + (fit.dx || 0))} ${f(fit.cy + (fit.dy || 0))}) scale(${f(k)}) translate(${f(-cx)} ${f(-cy)})">${S.out}</g>`;
}

// ── Тло ─────────────────────────────────────────────────────────────────────
// Темне тепле тло з м'яким помаранчевим сяйвом за екраном (не промінь).
const bgArt = (w, h, id = 'bg') => `<defs><radialGradient id="${id}a" cx="58%" cy="40%" r="75%"><stop offset="0" stop-color="${PAL.bgCore}"/><stop offset="1" stop-color="${PAL.bgEdge}"/></radialGradient>
<radialGradient id="${id}b" cx="60%" cy="38%" r="40%"><stop offset="0" stop-color="${PAL.glow}" stop-opacity=".32"/><stop offset="1" stop-color="${PAL.glow}" stop-opacity="0"/></radialGradient></defs>
<rect width="${w}" height="${h}" fill="url(#${id}a)"/><rect width="${w}" height="${h}" fill="url(#${id}b)"/>`;

// ── Спрощений знак (16 px сітка): 3 картки віялом + L у передній ────────────
// cards: 2 або 3; mode: 'color' | 'mono' (усе одним кольором, щілини прозорі)
function smallMark(opt = {}) {
  const o = Object.assign({ cards: 3, mode: 'color', id: 's' }, opt);
  const id = o.id, mono = o.mode === 'mono';
  // Сходинка: задня картка вгорі праворуч, передня внизу ліворуч — «летять» до кута, як у повному малюнку.
  const W = 7.6, H = 9.8, R = 1.5;
  const all = [
    { dx: 6.6, dy: -5.4, rot: 12, fill: ['#C86BFF', '#6A3BD1'] },
    { dx: 3.3, dy: -2.7, rot: 6, fill: ['#FF7A6B', '#D63A6A'] },
    { dx: 0, dy: 0, rot: 0, fill: ['#FFD24D', '#F06A1E'] },
  ].slice(3 - o.cards);
  const x0 = .7, y0 = 5.6;
  const el = (c, attrs) => `<rect x="${x0 + c.dx}" y="${y0 + c.dy}" width="${W}" height="${H}" rx="${R}" transform="rotate(${c.rot} ${x0 + c.dx + W / 2} ${y0 + c.dy + H / 2})" ${attrs}/>`;
  const Lx = x0 + 1.9, Ly = y0 + 1.9, Lsw = 2.1, Lh = 6.2, Lw = 4.3;
  const Lpath = `M${Lx} ${Ly}h${Lsw}v${Lh - Lsw}h${Lw - Lsw}v${Lsw}H${Lx}Z`;
  let defs = '', body = '';
  all.forEach((c, i) => {
    const front = i === all.length - 1;
    if (!front) defs += `<mask id="${id}m${i}" maskUnits="userSpaceOnUse" x="-4" y="-4" width="24" height="24"><rect x="-4" y="-4" width="24" height="24" fill="#fff"/>${el(all[i + 1], 'fill="#000" stroke="#000" stroke-width="1.7"')}</mask>`;
    else defs += `<mask id="${id}m${i}" maskUnits="userSpaceOnUse" x="-4" y="-4" width="24" height="24"><rect x="-4" y="-4" width="24" height="24" fill="#fff"/>${mono ? `<path d="${Lpath}" fill="#000"/>` : ''}</mask>`;
    if (!mono) defs += `<linearGradient id="${id}g${i}" x1="0" y1="0" x2=".6" y2="1"><stop offset="0" stop-color="${c.fill[0]}"/><stop offset="1" stop-color="${c.fill[1]}"/></linearGradient>`;
    body += `<g mask="url(#${id}m${i})">${el(c, `fill="${mono ? '#000' : `url(#${id}g${i})`}"`)}</g>`;
  });
  if (!mono) body += `<path d="${Lpath}" fill="#2B2A28"/>`;
  return { defs, body };
}

module.exports = { Scene, render, fullArt, bgArt, smallMark, PAL, plane, rrect, circle, f };
