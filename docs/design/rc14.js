/* rc.14 (Д11б): «Шпалери · Добірки · Канали» — остаточний варіант В «Картки екранів» + «вітрина» з А (група 31 у prototype.html).
   Специфікація — HANDOFF розд. 15. Тексти — strings.js (блок «rc.14, Д11б»).
   Функції prototype.html (ph, pic, I, T, t, esc, logo, P, LANG, CHN, av40, num2, fitSecP, syncSec, netSec, dlg4, tipHtml)
   викликаються лише під час render(). */

/* ---------- іконки (Lucide, той самий набір 24 / 1.75) ---------- */
function icons31() {
  if (P.layers) return;
  Object.assign(P, {
    layers: '<path d="M12.83 2.18a2 2 0 0 0-1.66 0L2.6 6.08a1 1 0 0 0 0 1.83l8.58 3.91a2 2 0 0 0 1.66 0l8.58-3.9a1 1 0 0 0 0-1.83z"/><path d="m2 12 8.58 3.91a2 2 0 0 0 1.66 0L21 12"/><path d="m2 17 8.58 3.91a2 2 0 0 0 1.66 0L21 17"/>',
    at: '<circle cx="12" cy="12" r="4"/><path d="M16 8v5a3 3 0 0 0 6 0v-1a10 10 0 1 0-4 8"/>',
    wand: '<path d="m21.64 3.64-1.28-1.28a1.21 1.21 0 0 0-1.72 0L2.36 18.64a1.21 1.21 0 0 0 0 1.72l1.28 1.28a1.2 1.2 0 0 0 1.72 0L21.64 5.36a1.2 1.2 0 0 0 0-1.72"/><path d="m14 7 3 3"/><path d="M5 6v4"/><path d="M19 14v4"/><path d="M10 2v2"/><path d="M7 8H3"/><path d="M21 16h-4"/><path d="M11 3H9"/>',
    pin: '<path d="M12 17v5"/><path d="M9 10.76a2 2 0 0 1-1.11 1.79l-1.78.9A2 2 0 0 0 5 15.24V16a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1v-.76a2 2 0 0 0-1.11-1.79l-1.78-.9A2 2 0 0 1 15 10.76V7a1 1 0 0 1 1-1 2 2 0 0 0 0-4H8a2 2 0 0 0 0 4 1 1 0 0 1 1 1z"/>',
    imgDown: '<path d="M10.3 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v10l-3.1-3.1a2 2 0 0 0-2.814.014L6 21"/><path d="m14 19 3 3v-5.5"/><path d="m17 22 3-3"/><circle cx="9" cy="9" r="2"/>',
    listPlus: '<path d="M11 12H3"/><path d="M16 6H3"/><path d="M16 18H3"/><path d="M18 9v6"/><path d="M21 12h-6"/>',
    minusC: '<circle cx="12" cy="12" r="10"/><path d="M8 12h8"/>',
    wallpaper: '<circle cx="8" cy="9" r="2"/><path d="m9 17 6.1-6.1a2 2 0 0 1 2.81.01L22 15V5a2 2 0 0 0-2-2H4a2 2 0 0 0-2 2v10a2 2 0 0 0 2 2h4"/><path d="M8 21h8"/><path d="M12 17v4"/>',
    smart: '<rect width="14" height="20" x="5" y="2" rx="2"/><path d="M12 18h.01"/>',
    chevD: '<path d="m6 9 6 6 6-6"/>',
    undo: '<path d="M9 14 4 9l5-5"/><path d="M4 9h10.5a5.5 5.5 0 0 1 5.5 5.5a5.5 5.5 0 0 1-5.5 5.5H11"/>',
    shuffle: '<path d="m18 14 4 4-4 4"/><path d="m18 2 4 4-4 4"/><path d="M2 18h1.973a4 4 0 0 0 3.3-1.7l5.454-7.6a4 4 0 0 1 3.3-1.7H22"/><path d="M2 6h1.972a4 4 0 0 1 3.6 2.2"/><path d="M22 18h-6.041a4 4 0 0 1-3.3-1.8l-.359-.45"/>',
    sortNew: '<path d="m3 16 4 4 4-4"/><path d="M7 20V4"/><path d="M11 4h10"/><path d="M11 8h7"/><path d="M11 12h4"/>',
    palette: '<path d="M12 22a1 1 0 0 1 0-20 10 9 0 0 1 10 9 5 5 0 0 1-5 5h-2.25a1.75 1.75 0 0 0-1.4 2.8l.3.4a1.75 1.75 0 0 1-1.4 2.8z"/><circle cx="13.5" cy="6.5" r=".5" fill="currentColor"/><circle cx="17.5" cy="10.5" r=".5" fill="currentColor"/><circle cx="6.5" cy="12.5" r=".5" fill="currentColor"/><circle cx="8.5" cy="7.5" r=".5" fill="currentColor"/>',
    scan: '<path d="M3 7V5a2 2 0 0 1 2-2h2"/><path d="M17 3h2a2 2 0 0 1 2 2v2"/><path d="M21 17v2a2 2 0 0 1-2 2h-2"/><path d="M7 21H5a2 2 0 0 1-2-2v-2"/><rect width="10" height="8" x="7" y="8" rx="1"/>',
    max2: '<path d="M15 3h6v6"/><path d="m21 3-7 7"/><path d="m3 21 7-7"/><path d="M9 21H3v-6"/>',
    sqCheck: '<path d="M21 10.5V19a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h12.5"/><path d="m9 11 3 3L22 4"/>',
    pencil: '<path d="M21.17 6.81a1 1 0 0 0-3.99-3.99L3.84 16.17a2 2 0 0 0-.5.83l-1.32 4.35a.5.5 0 0 0 .62.62l4.35-1.32a2 2 0 0 0 .83-.5z"/><path d="m15 5 4 4"/>',
  });
}

/* ---------- допоміжне ---------- */
const go = s => ` data-go="${s}" role="button" tabindex="0"`;
const UK = () => LANG === 'uk';
/* множина (у ресурсах — PLURALS; тут лише для макета) */
const plN = (k, n, v = {}) => {
  const F = {
    'mix.count': [['{n} картинка', '{n} картинки', '{n} картинок'], ['{n} picture', '{n} pictures']],
    'ch.mixesLoc': [['{n} добірці', '{n} добірках', '{n} добірках'], ['{n} mix', '{n} mixes']],
    'ch.mixesGen': [['{n} добірки', '{n} добірок', '{n} добірок'], ['{n} mix', '{n} mixes']],
    'ch.inMixes': [['{n} картинка в {mixes}', '{n} картинки в {mixes}', '{n} картинок у {mixes}'], ['{n} picture in {mixes}', '{n} pictures in {mixes}']],
    'ch.delBodyN': [['З {mixes} зникне {n} картинка. Канал можна додати знову — вона повернеться.', 'З {mixes} зникнуть {n} картинки. Канал можна додати знову — вони повернуться.', 'З {mixes} зникне {n} картинок. Канал можна додати знову — вони повернуться.'], ['{n} picture will leave {mixes}. You can add the channel again — it’ll come back.', '{n} pictures will leave {mixes}. You can add the channel again — they’ll come back.']],
  }[k];
  const m10 = n % 10, m100 = n % 100;
  const s = UK() ? F[0][m10 === 1 && m100 !== 11 ? 0 : m10 >= 2 && m10 <= 4 && (m100 < 12 || m100 > 14) ? 1 : 2] : F[1][n === 1 ? 0 : 1];
  return Object.entries(v).reduce((a, [kk, vv]) => a.split('{' + kk + '}').join(vv), s.split('{n}').join(n));
};
/* «N картинок у M добірках» */
const inMixes = (n, m) => m ? plN('ch.inMixes', n, { mixes: plN('ch.mixesLoc', m) }) : t('ch.inMixes0');
const ev = min => t({ 60: 'every.60', 180: 'every.180', 30: 'every.30', 1440: 'every.1440' }[min] || 'every.hour', { n: min / 60 });
const MIX = () => [
  { k: 'new', name: t('mix.new'), auto: true, n: 37, nd: 5, imgs: [1, 2, 6], on: 'home', built: true },
  { k: 'fav', name: t('mix.fav'), auto: false, n: 12, imgs: [4, 5, 2], built: true, fit: 'fit' },
  { k: 'bw', name: t('mix.bw'), auto: true, n: 23, imgs: [7, 3, 0], built: true, bw: true, on: 'lock', cols: ['bw'] },
  { k: 'night', name: UK() ? 'Ніч' : 'Night', auto: true, n: 18, imgs: [3, 0, 7], on: 'lock' },
  { k: 'autumn', name: UK() ? 'Осінь у Карпатах — туман, ліс і перші заморозки' : 'Autumn in the Carpathians — fog, forest and the first frost', auto: false, n: 9, imgs: [4, 0, 2] },
  { k: 'sea', name: UK() ? 'Море' : 'Sea', auto: false, n: 0, imgs: [] },
];
const mixBy = k => MIX().find(m => m.k === k);
/* кілька добірок одним рядком: «Ніч і ще 1» */
const mixNames = ks => ks.length > 1 ? t('mix.andMore', { name: mixBy(ks[0]).name, n: ks.length - 1 }) : mixBy(ks[0]).name;
/* кольорові мітки (11): зразки кольорів — сталі, не токени теми */
const COLS = ['red', 'orange', 'yellow', 'green', 'teal', 'blue', 'purple', 'pink', 'brown', 'multi', 'bw'];
const SW = { red: '#D7362E', orange: '#EC8526', yellow: '#F2C53D', green: '#3E9E52', teal: '#1E9E94', blue: '#2F6BD6', purple: '#8250C4', pink: '#E7799F', brown: '#8A5A36',
  multi: 'conic-gradient(#D7362E 0 25%,#F2C53D 0 50%,#3E9E52 0 75%,#2F6BD6 0)', bw: 'linear-gradient(135deg,#111 0 50%,#F4F4F4 0)' };
const swc = k => `<i class="sw" style="background:${SW[k]}"></i>`;
const colChip = (k, on) => `<span class="colc${on ? ' on' : ''}" role="checkbox" aria-checked="${!!on}">${on ? I('check', 'i16') : ''}${swc(k)}<span>${T('col.' + k)}</span></span>`;
/* стани екранів */
const HOME = { mode: 'coll', mixes: ['new'], ord: 'new', int: 180, cur: 1, nx: [2, 6, 4], time: '14:50' };
const LOCK = { mode: 'coll', mixes: ['night', 'bw'], ord: 'random', int: 360, cur: 3, nx: [7, 0, 5], bwNx: [false, true, false], time: '18:00' };
const SCR = {
  newbie: { home: { mode: 'unset' }, lock: { mode: 'unset' } },
  base: { home: HOME, lock: LOCK },
  one: { home: HOME, lock: { mode: 'one', cur: 0, was: ['night'] } },
  oneN: { home: HOME, lock: { mode: 'one', cur: 0, was: ['night', 'bw'] } },
  same: { home: { ...HOME, paused: true }, lock: { mode: 'same', cur: 1 } },
  off: { home: { ...HOME, mixes: ['sea'], empty: true, nx: [] }, lock: { mode: 'off' } },
};

/* ---------- каркас: заголовок, вміст, нижня панель ---------- */
function bnav(tab, o = {}) {
  const it = (k, ic, lbl) => `<span class="bn${tab === k ? ' on' : ''}"${go('tab=' + k + ';view=;sheet=')} aria-label="${k === 'chans' && o.badge ? T('nav.chansIssue') : T(lbl)}"${tab === k ? ' aria-current="page"' : ''} data-tour="${k}"><span class="pill">${I(ic)}${k === 'chans' && o.badge ? '<i class="bdg"></i>' : ''}</span><span>${T(lbl)}</span></span>`;
  return `<nav class="bnav">${it('chans', 'at', 'nav.chans')}${it('wall', 'wallpaper', 'nav.wall')}${it('mixes', 'layers', 'nav.mixes')}</nav>`;
}
function tabPage(tab, body, o = {}) {
  const title = tab === 'wall' ? t('app.name') : t(tab === 'mixes' ? 'nav.mixes' : 'nav.chans');
  const head = `<div class="pg-bar brand">${tab === 'wall' ? logo(28) : ''}<span class="ttl">${esc(title)}</span>${o.headR || ''}<span class="btn icon" aria-label="${T('gs.title')}">${I('gear')}</span></div>`;
  return `<div class="pg r14">${head}<div class="r14s">${body}</div>${bnav(tab, o)}</div>`;
}
const subPage = (title, body, o = {}) => `<div class="pg r14">${bar(title, o.right || '').replace('class="btn icon"', `class="btn icon"${go('view=' + (o.backTo || '') + ';sheet=')}`)}<div class="r14s${o.flush ? ' flush' : ''}">${body}</div>${o.foot ? `<div class="r14foot">${o.foot}</div>` : ''}${o.nav ? bnav(o.nav, o) : ''}</div>`;
const toast = (txt, o = {}) => `<div class="ptoast r14t" role="status" style="bottom:calc(var(--nb) + ${o.noNav ? 16 : 76}px)"><span class="grow">${txt}</span>${o.act ? `<span class="tact">${o.act}</span>` : ''}${o.bar != null ? `<span class="tbar"><i style="width:${o.bar}%"></i></span>` : ''}</div>`;
const sheetW = (inner, lbl, cls = '') => `<div class="pscrim"${go('sheet=')}></div><div class="psheet r14sh ${cls}" role="dialog" aria-label="${esc(lbl)}"><div class="hd"></div>${inner}</div>`;
const segH = (arr, on, lbl) => `<div class="segs s${arr.length}" role="radiogroup"${lbl ? ` aria-label="${esc(lbl)}"` : ''}>${arr.map(([k, l]) => `<span class="${k === on ? 'on' : ''}">${esc(l)}</span>`).join('')}</div>`;
const intSegs = on => segH([['30', t('set.int.30')], ['60', t('set.int.60')], ['180', t('set.int.180')], ['1440', t('set.int.1440')], ['c', t('set.int.custom')]], on);
const cover = (m, cls) => m.imgs.length ? `<span class="cov ${cls}${m.bw ? ' bw' : ''}">${m.imgs.slice(0, cls === 'xs' ? 1 : 3).map((i, j) => `<i class="c${j}" style="${pic(i)}"></i>`).join('')}</span>` : `<span class="cov ${cls} e">${I('layers', 'i16')}</span>`;

/* ---------- «Шпалери»: прев'ю-вітрина і картки екранів ---------- */
function scrPrev(kind, s, w) {
  const h = Math.round(w * 16 / 9);
  if (s.mode === 'unset' || s.mode === 'off') return `<div class="sp ph0" style="width:${w}px;height:${h}px">${I(kind === 'home' ? 'smart' : 'lock', w < 60 ? 'i16' : 'i24')}${w < 60 ? '' : `<span>${T(s.mode === 'off' ? 'src.off' : 'src.notSet')}</span>`}</div>`;
  const ov = kind === 'lock' ? `<span class="lk"><b>12:30</b><i>${UK() ? 'вівторок, 1 грудня' : 'Tuesday, 1 December'}</i></span>` : `<span class="hm">${'<i></i>'.repeat(8)}</span><span class="dock">${'<i></i>'.repeat(4)}</span>`;
  return `<div class="sp" style="width:${w}px;height:${h}px;${pic(s.cur)}" role="button" aria-label="${T('scr.previewName', { screen: t(kind === 'home' ? 'scr.home' : 'scr.lock') })}" data-tour="${kind === 'home' ? 'hp' : 'lp'}">${ov}</div>`;
}
function scrCard(k, s, o = {}) {
  const sN = t(k === 'home' ? 'scr.homeS' : 'scr.lockS');
  const btn = s.mode === 'unset' ? `<span class="btn ghost"${go('sheet=change;which=' + k)}>${T('scr.setup')}</span>` : `<span class="btn ghost"${go('sheet=change;which=' + k)} aria-label="${T('scr.changeName', { screen: t(k === 'home' ? 'scr.home' : 'scr.lock') })}">${T('scr.change')}</span>`;
  const head = `<div class="sch">${I(k === 'home' ? 'smart' : 'lock')}<span class="grow">${T(k === 'home' ? 'scr.home' : 'scr.lock')}</span>${btn}</div>`;
  if (s.mode === 'unset') return `<div class="scard"${k === 'home' ? ' data-tour="hc"' : ''}>${head}<div class="scb mini">${scrPrev(k, s, 44)}<div class="grow"><div class="t">${T('src.notSet')}</div><div class="s">${T('src.notSetHelp')}</div></div></div></div>`;
  let right;
  if (s.mode === 'coll') {
    const line2 = s.empty ? `<div class="s warn">${I('warn', 'i16')}<span>${T(s.mixes.length > 1 ? 'src.emptyN' : 'src.empty')}</span></div>`
      : s.paused ? `<div class="s">${I('pause', 'i16')}<span>${T('player.paused')}</span></div>`
      : `<div class="s">${I('clock', 'i16')}<span><span class="nw">${esc(ev(s.int))} ·</span> <span class="nw">${T('ord.' + s.ord + 'S')} ·</span> <span class="nw">${T('scr.nextAt', { time: s.time })}</span></span></div>`;
    const nx = s.nx.length ? `<div class="nx" aria-hidden="true"><span class="s">${T('scr.upNext')}</span>${s.nx.map((i, j) => `<i style="${pic(i)}${s.bwNx && s.bwNx[j] ? ';filter:grayscale(1)' : ''}"></i>`).join('')}</div>` : '<div style="height:12px"></div>';
    const ctl = `<div class="ctl"><span class="btn icon" aria-label="${T('scr.prevName', { screen: sN })}">${I('prev')}</span><span class="btn icon${s.paused ? ' on' : ''}" aria-label="${T(s.paused ? 'scr.playName' : 'scr.pauseName', { screen: sN })}">${I(s.paused ? 'play' : 'pause')}</span><span class="btn icon"${s.empty ? ' aria-disabled="true"' : ''} aria-label="${T('scr.nextName', { screen: sN })}">${I('next')}</span></div>`;
    right = `<div class="t clamp2">${esc(mixNames(s.mixes))}</div>${line2}${nx}${ctl}`;
  } else if (s.mode === 'one') right = `<div class="t">${T('src.one')}</div><div class="s">${T('src.oneHelp')}</div>${s.was ? `<button class="btn sm3">${I('undo', 'i16')}<span>${s.was.length > 1 ? T('src.restoreN', { name: mixBy(s.was[0]).name, n: s.was.length - 1 }) : T('src.restore', { name: mixBy(s.was[0]).name })}</span></button>` : ''}`;
  else if (s.mode === 'same') right = `<div class="t">${T('src.same')}</div><div class="s">${T('src.sameHelp')}</div>`;
  else right = `<div class="t">${T('src.off')}</div><div class="s">${T('src.offHelp')}</div>`;
  return `<div class="scard"${k === 'home' ? ' data-tour="hc"' : ''}>${head}<div class="scb">${scrPrev(k, s.mode === 'same' ? { ...s, cur: SCR.same.home.cur } : s, o.wide ? 108 : 96)}<div class="grow">${right}</div></div></div>`;
}
const BAN = {
  login: () => `<div class="banner bad">${I('alert')}<span class="grow">${T('tray.st.login')}</span><button class="btn primary">${T('home.signin')}</button></div>`,
  offline: () => `<div class="banner warn">${I('wifiOff')}<span class="grow">${T('tray.st.offline')}</span></div>`,
  flood: () => `<div class="banner warn">${I('pending')}<span class="grow">${T('tray.st.flood', { min: 12 })}</span></div>`,
  issue: () => `<div class="banner warn"${go('tab=chans')}>${I('warn')}<span class="grow">${T('tray.st.channelsIssue', { n: 1 })}</span>${I('right', 'i16')}</div>`,
  upd: () => `<div class="ubanner">${I('download')}<span class="grow">${T('upd.banner', { version: '0.2.0-rc.15' })}</span><button class="btn">${T('selfupd.install')}</button><button class="btn icon" aria-label="${T('upd.dismiss')}">${I('x', 'i16')}</button></div>`,
  updDl: () => `<div class="ubanner dl">${I('download')}<div class="grow"><span>${T('selfupd.dl', { version: '0.2.0-rc.15', pct: 40 })}</span><span class="tbar"><i style="width:40%"></i></span></div></div>`,
};
function wallTab(o = {}) {
  const S = SCR[o.st || 'base'];
  const bans = (o.ban || []).map(b => `<div class="hb">${BAN[b]()}</div>`).join('');
  const intro = o.st === 'newbie' ? `<div class="intro card2"><div class="h1">${T('intro.title')}</div><p class="lead">${T('intro.body')}</p><button class="btn primary block"${o.sync ? ' disabled' : go('sheet=c1')}>${T('intro.start')}</button>${o.sync === 'bw' ? `<div class="isync">${I('loader', 'spin i16')}<span>${T('intro.waitBw', { m: 1, n: 2 })}</span></div><div class="bar"><i style="width:80%"></i></div>` : o.sync ? `<div class="isync">${I('loader', 'spin i16')}<span>${T('player.firstSync')} ${T('player.firstCount', { m: 3, n: 10 })}</span></div><div class="bar"><i style="width:30%"></i></div>` : ''}</div>` : '';
  return tabPage('wall', `${bans}${intro}${scrCard('home', S.home, o)}${scrCard('lock', S.lock, o)}`, o);
}

/* ---------- «Добірки» ---------- */
function mixesTab(o = {}) {
  const onK = { home: 'mix.onHome', lock: 'mix.onLock', both: 'mix.onBoth' };
  const row = m => `<div class="crow"${go('view=mix;mix=' + m.k)}>${cover(m, 'sm')}<div class="col"><span class="t clamp2">${esc(m.name)}</span><span class="s">${I(m.auto ? 'wand' : 'pin', 'i16')}<span>${m.n ? esc(plN('mix.count', m.n)) : T('mix.empty')} · ${T(m.auto ? 'mix.auto' : 'mix.static')}</span></span>${m.on ? `<span class="onchip">${I(m.on === 'lock' ? 'lock' : 'smart', 'i16')}${T(onK[m.on])}</span>` : ''}</div><span class="arr">${I('right')}</span></div>`;
  const add = o.max ? `<div class="crow add dis" aria-disabled="true"><span class="addc">${I('plus')}</span><span class="grow">${T('mix.max')}</span></div>` : `<div class="crow add"${go('sheet=new')}><span class="addc">${I('plus')}</span><span class="grow">${T('mix.add')}</span></div>`;
  return tabPage('mixes', `<div class="clist">${MIX().map(row).join('')}${add}</div>`, o);
}
const tiles = (n, o = {}) => { let s = ''; for (let i = 0; i < n; i++) {
  const sel = o.ticks && (o.selSet ? o.selSet.includes(i) : i % 4 !== 3), inm = o.inMix && o.inMix.includes(i);
  s += `<div class="tile${o.ticks && sel ? ' sel' : ''}${o.press === i ? ' press' : ''}" style="${pic(i + (o.off || 1))}${o.bw ? ';filter:grayscale(1)' : ''}"${o.open ? go('view=viewer') : o.ctx ? go('sheet=ctx') : ''}>${o.ticks ? `<span class="ck">${sel ? I('check', 'i16') : ''}</span>` : ''}${inm ? `<span class="inm" aria-hidden="true">${I('layers', 'i16')}</span>` : ''}</div>`; } return s; };
/* смуга фільтрів: «Колір» першим (кнопка-список), далі орієнтація */
const fbar = (o = {}) => {
  const c = o.cols || [];
  const col = `<span class="fchip col${c.length ? ' on2' : ''}"${go('sheet=col')} aria-label="${T(c.length ? 'col.name' : 'col.nameAny', { list: c.map(k => t('col.' + k)).join(', ') })}">${c.length ? `<span class="sws">${c.slice(0, 3).map(swc).join('')}</span>` : I('palette', 'i16')}${T('col.title')}${c.length > 3 ? ` +${c.length - 3}` : ''}${I('chevD', 'i16')}</span>`;
  return `<div class="cfbar">${col}<span class="fsep"></span><span class="fchip on">${T('gal.f.all')}</span><span class="fchip">${I('rectV', 'i16')}${T('gal.f.port')}</span><span class="fchip">${I('rectH', 'i16')}${T('gal.f.land')}</span></div>${o.pending ? `<p class="pinfo" style="margin:0 0 8px">${I('loader', 'i16')}<span>${T('col.pending', { n: o.pending })}</span></p>` : ''}`;
};
function mixPage(o = {}) {
  const m = mixBy(o.mix || 'new');
  const more = m.built && m.k !== 'bw' ? '' : `<span class="btn icon"${go('sheet=mixmenu')} aria-label="${T('mix.menu')}">${I('dots')}</span>`;
  const cols = o.cols || m.cols || [];
  const colSum = cols.length === 1 ? t('col.' + cols[0]).toLowerCase() : cols.length ? t('rule.sumColN', { n: cols.length }) : '';
  const sum = t('rule.sum', { chans: t('rule.sumAll'), take: t('rule.sumNew', { n: m.k === 'bw' ? 5 : 10 }), orient: t('ch.orient.port').toLowerCase() }) + (colSum ? ' · ' + colSum : '');
  const fitV = o.fit || m.fit || 'fill';
  const fitRow = `<div class="rrow"${go('sheet=fit')} aria-label="${T('mix.fitName', { value: t('set.fitP.' + fitV) })}"><span class="ic">${I('scan')}</span><div class="grow"><div class="t">${T('set.fitP')}</div><div class="s">${T('set.fitP.' + fitV)}</div></div><span class="arr">${I('right')}</span></div>`;
  const top = m.auto ? `<div class="rgrp"><div class="rrow"${go('view=rule')}><span class="ic">${I('wand')}</span><div class="grow"><div class="t">${T('mix.rule')}</div><div class="s">${esc(sum)}</div></div><span class="arr">${I('right')}</span></div>${fitRow}</div>`
    : `<button class="btn block addfrom"${go('tab=chans;view=chan;sel=pre')}>${I('plus', 'i16')}${T('mix.addFrom')}</button><div class="rgrp" style="margin-top:8px">${fitRow}</div>`;
  const onK = m.on ? `<span class="onchip">${I(m.on === 'lock' ? 'lock' : 'smart', 'i16')}${T(m.on === 'lock' ? 'mix.onLock' : 'mix.onHome')}</span>` : '';
  let body;
  if (o.empty === 'static') body = `${top}<div class="estate">${I('layers', 'i48')}<div class="t">${T('mix.emptyT')}</div><p>${T('mix.emptyB')}</p></div>`;
  else if (o.empty === 'rule') body = `${top}<div class="estate">${I('wand', 'i48')}<div class="t">${T('mix.ruleEmptyT')}</div><p>${T('mix.ruleEmptyB')}</p><button class="btn"${go('view=rule')}>${T('mix.editRule')}</button></div>`;
  else if (o.empty === 'bw') body = `${top}<div class="estate">${I('palette', 'i48')}<div class="t">${T('mix.bwEmptyT')}</div><p>${T('mix.bwEmptyB')}</p></div>`;
  else body = `${top}<div class="mcount"><span>${esc(plN('mix.count', m.n))}${m.nd ? ` · ${T('mix.notDl', { n: m.nd })}` : ''}</span>${onK}</div>${fbar(o)}<div class="pgrid">${tiles(18, { open: true, bw: m.bw })}</div>`;
  const name = o.empty === 'static' ? (UK() ? 'Море' : 'Sea') : o.empty === 'rule' ? (UK() ? 'Ніч' : 'Night') : m.name;
  return subPage(name, body, { backTo: '', right: o.empty === 'rule' ? `<span class="btn icon" aria-label="${T('mix.menu')}">${I('dots')}</span>` : more, nav: 'mixes' });
}
function rulePage(o = {}) {
  const chs = CHN().slice(0, 5);
  const nm = o.newName || (UK() ? 'Ніч' : 'Night');
  const rc = o.ruleCols || [];
  const body = `<div style="margin-top:${-(o.scroll || 0)}px">
    <div class="sec"><span class="label">${T('rule.chans')}</span><div class="oradios"><div class="orow"><span class="dot"></span><span>${T('rule.all')}</span></div><div class="orow on"><span class="dot"></span><span>${T('rule.some')}</span></div></div>
      <div class="chips">${chs.map((c, i) => `<span class="cchip${i === 0 || i === 2 || i === 4 ? ' on' : ''}" role="checkbox" aria-checked="${i === 0 || i === 2 || i === 4}">${i === 0 || i === 2 || i === 4 ? I('check', 'i16') : ''}@${c.u}</span>`).join('')}</div></div>
    <div class="sec"><span class="label">${T('rule.take')}</span>${segH([['n', t('rule.newest')], ['w', t('rule.word')]], 'n')}<div class="sub" style="margin-top:12px"><span class="label">${T('rule.count')}</span>${num2(o.count || 10)}</div></div>
    <div class="sec"><span class="label">${T('gal.f.orient')}</span>${segH([['a', t('gal.f.all')], ['l', t('gal.f.land')], ['p', t('gal.f.port')]], 'p')}</div>
    <div class="sec"><span class="label">${T('col.title')}</span><div class="colgrid">${`<span class="colc any${rc.length ? '' : ' on'}" role="checkbox" aria-checked="${!rc.length}">${rc.length ? '' : I('check', 'i16')}<span>${T('col.any')}</span></span>`}${COLS.map(k => colChip(k, rc.includes(k))).join('')}</div><p class="help">${T('col.help')}</p></div>
    <div class="sec"><span class="label">${T('rule.per')}</span><div class="perl">${[chs[0], chs[2], chs[4]].map((c, i) => `<div class="perr">${av40(c)}<span class="grow">@${c.u}</span><span class="v">${esc(i === 1 ? t('rule.perOff') : i === 2 ? t('rule.sumNew', { n: 5 }) : t('rule.perSame'))}</span>${I('right', 'i16')}</div>`).join('')}</div></div></div>`;
  const foot = o.create ? `<span class="small fcnt">${T('rule.found', { n: 18 })}</span><button class="btn primary">${T('new.create')}</button>` : `<span class="small fcnt">${T('rule.found', { n: 18 })}</span>`;
  return subPage(t('rule.title', { name: nm }), body, { backTo: 'mix', foot });
}

/* ---------- перегляд добірки (вигляд плеєра, нічого не ставить) ---------- */
function viewerPage(o = {}) {
  const m = mixBy('new'), wide = o.wide, cw = wide ? 216 : 184, sw = wide ? 72 : 64;
  const cwH = o.noHint ? cw : cw;
  const body = `<div class="hero r14h v"><div class="hbd" style="${pic(1)}"></div><div class="hov"></div>
    <div class="phead">${I('images', 'i16')}<b>${T('view.of', { m: 12, n: m.n })}</b></div>
    <div class="stage" style="--cw:${cwH}px;--sw:${sw}px"><div class="side" role="button" aria-label="${T('view.prevName')}"><div class="pt" style="${pic(5)}"></div></div><div class="cur" aria-label="${T('view.ofName', { m: 12, n: m.n })}"><div class="pt" style="${pic(1)}">${o.saving ? `<span class="dlring" aria-hidden="true"></span>` : ''}</div></div><div class="side" role="button" aria-label="${T('view.nextName')}"><div class="pt" style="${pic(2)}"></div></div></div>
    <div class="vfrom">${T('player.viewFrom', { channel: 'mountain_walls', post: '1184' })}</div>
    ${o.noHint ? '' : `<div class="vhint">${I('info', 'i16')}<span>${T('view.hint')}</span></div>`}</div>
    <div class="vact"><button class="btn primary block"${go('sheet=put')}>${I('wallpaper', 'i16')}${T('view.set')}</button>
    <div class="vrow"><span class="va"${go('sheet=to')}>${I('listPlus')}<span>${T('view.toMix')}</span></span><span class="va"${go('sheet=saved')} aria-label="${T('view.saveName')}">${I('imgDown')}<span>${T('view.save')}</span></span><span class="va"${go('sheet=more')}>${I('dots')}<span>${T('view.more')}</span></span></div></div>`;
  return subPage(m.name, body, { backTo: 'mix', nav: 'mixes', flush: true });
}

/* ---------- «Канали» ---------- */
function chansTab(o = {}) {
  const list = CHN().slice(0, 5).map((c, i) => i === 3 && o.issue ? { ...c, bad: true } : c);
  const cnt = [[24, 3], [12, 2], [0, 0], [1, 1], [41, 4]];
  const rows = list.map((c, ci) => `<div class="chr d9"${go('view=chan')}>${av40(c)}<div class="col"><span class="t">${c.t ? esc(c.t) : '@' + c.u}</span><span class="s u"><span class="un">@${c.u}</span></span><span class="s im${cnt[ci][1] ? '' : ' z'}">${I('layers', 'i16')}<span>${esc(inMixes(...cnt[ci]))}</span></span>${c.bad ? `<span class="s bad">${I('alert', 'i16')}<span>${T('chp.notFoundBody').split(':')[0]}</span></span>` : ''}</div><span class="arr">${I('right')}</span></div>`).join('');
  const st = o.sync ? `<span class="small sy">${I('loader', 'spin i16')}${T('set.statusSync')}</span>` : `<span class="small">${T('set.statusTime', { time: '14:20' })}</span>`;
  return tabPage('chans', `<div class="chh2"><div class="grow">${st}</div><button class="btn ghost"${o.sync ? ' disabled' : ''} aria-label="${T('home.refreshName')}">${I('refresh', 'i16')}${T('home.refresh')}</button></div><div class="chl" style="margin:0">${rows}<div class="chr add"><span class="addc">${I('plus')}</span><span class="grow">${T('ch.add')}</span></div></div>`, { ...o, badge: o.issue });
}
const SEL = [0, 2, 3, 7], INMIX = [1, 4, 5, 9, 12];
function chanPage(o = {}) {
  const c = CHN()[1], sel = o.sel, selSet = sel === 'pre' ? [0, 4] : sel === 'one' ? [4] : SEL;
  const head = `<div class="chsub2"><div class="c"><span class="u">@${c.u}</span><span class="im">${I('layers', 'i16')}<b>${esc(inMixes(24, 3))}</b></span></div><button class="btn danger-ghost" aria-label="${T('ch.removeName', { channel: c.u })}"${go('sheet=delch')}>${I('trash', 'i16')}${T('chp.delete')}</button></div>`;
  const hint = o.noHint || sel ? '' : `<p class="pinfo" style="margin:0 0 4px">${I('info', 'i16')}<span>${T('chp.selHint')}</span></p>`;
  const grid = o.colEmpty ? `<div class="estate">${I('palette', 'i48')}<div class="t">${T('col.none')}</div><button class="btn">${T('col.reset')}</button></div>`
    : `<div class="pgrid">${tiles(15, { ticks: !!sel, selSet, inMix: INMIX, ctx: !sel, press: o.press })}</div>`;
  const body = `${sel ? '' : head}${hint}${fbar(o)}${grid}`;
  if (sel) {
    const n = selSet.length, pre = sel === 'pre' ? mixBy('sea') : null;
    const top = `<div class="pg-bar selbar"><span class="btn icon" aria-label="${T('sel.exit')}"${go('sel=;view=chan')}>${I('x')}</span><span class="ttl">${T('sel.count', { n })}</span><span class="btn icon" aria-label="${T('gal.selMenuName')}"${go('sheet=selmenu')}>${I('dots')}</span></div>`;
    const foot = `<button class="btn primary block"${go('sheet=addto')}>${I('listPlus', 'i16')}${T('sel.addTo', { n })}</button>`;
    return `<div class="pg r14">${top}<div class="r14s">${body}</div><div class="r14foot">${foot}</div></div>`;
  }
  return subPage(c.t, body, { backTo: '', nav: o.from || 'chans', right: `<span class="btn icon"${go('sheet=chmenu')} aria-label="${T('gal.selMenuName')}">${I('dots')}</span>` });
}

/* ---------- налаштування (шестерня) ---------- */
function gsPage14(o = {}) {
  const theme = `<div class="sec"><span class="label">${T('set.theme')}</span>${segH([['s', t('set.theme.system')], ['l', t('set.theme.light')], ['d', t('set.theme.dark')]], 's')}</div>`;
  const lang = `<div class="sec"><label class="label">${T('set.lang')}</label><div class="input"><span class="val">${T('set.lang.system')}</span>${I('chev', 'i16')}</div></div>`;
  const cache = `<div class="sec"><label class="label">${T('set.cache')}</label><div class="row wrap">${num2(2)}<span>${T('set.cacheUnit')}</span><span class="small grow">${T('set.cacheUsed', { used: UK() ? '1,3' : '1.3', limit: 2 })}</span></div></div>`;
  const upd = `<div class="sec card" style="padding:0 16px"><div class="tgl-row"><div class="txt"><div>${T('upd.auto')}</div><div class="small">${T('selfupd.autoHelp')}</div></div><span class="tgl on"></span></div></div>`;
  const links = `<div class="gsl"><div class="ln">${I('help')}<span class="grow">${T('gs.hints')}</span></div><div class="ln">${I('info')}<span class="grow">${T('set.about')}</span>${I('right')}</div><div class="ln dng">${I('logout')}<span class="grow">${T('set.logout')}</span></div></div>`;
  const body = `<div style="margin-top:${-(o.scroll || 0)}px"><div class="gh">${T('gs.dl')}</div>${syncSec({})}${netSec({})}${cache}<div class="gh sep">${T('gs.app')}</div>${theme}${lang}${upd}${links}</div>`;
  return page(bar(t('gs.title')), body);
}

/* ---------- аркуші й діалоги ---------- */
function over31(kind, o) {
  const opt = (ic, txt, sub, cls = '') => `<div class="shopt ${cls}"${go('sheet=')}>${I(ic)}<div class="grow"><div>${esc(txt)}</div>${sub ? `<div class="s">${esc(sub)}</div>` : ''}</div></div>`;
  const srcSub = s => s.mode === 'coll' ? `${mixNames(s.mixes)} · ${ev(s.int)}` : t({ one: 'src.one', same: 'src.same', off: 'src.off', unset: 'src.notSet' }[s.mode]);
  const S = SCR[o.st || 'base'];
  if (kind === 'c1') {
    const row = (k, m, imgs, bw) => `<div class="c1r">${I(k === 'home' ? 'smart' : 'lock')}<div class="grow"><div class="t">${T(k === 'home' ? 'scr.home' : 'scr.lock')}</div><div class="s">${esc(m)}</div><div class="c1mini">${imgs.map(i => `<i style="${pic(i)}${bw ? ';filter:grayscale(1)' : ''}"></i>`).join('')}</div></div><span class="tgl on" role="switch" aria-checked="true" aria-label="${T(k === 'home' ? 'scr.home' : 'scr.lock')}"></span></div>`;
    return sheetW(`<div class="h1">${T('c1.titleN')}</div><p class="help" style="margin:4px 0 4px">${T('c1.lead')}</p>
      ${row('home', t('mix.new'), [1, 2, 6, 4], false)}${row('lock', t('mix.bw'), [7, 3, 0, 5], true)}
      <div class="sub" style="margin-top:12px"><span class="label">${T('c1.often')}</span>${intSegs('180')}</div>
      <p class="help" style="margin-top:12px">${T('c1.note')}</p>
      <div class="row"><button class="btn"${go('sheet=')}>${T('c1.later')}</button><button class="btn primary"${go('sheet=;st=base')}>${T('c1.go')}</button></div>`, t('c1.titleN'));
  }
  if (kind === 'change') {
    const lock = o.which === 'lock', on = o.chg || 'coll', cur = lock ? LOCK : HOME;
    const r = (k, txt, sub, dis) => `<div class="orow2${on === k ? ' on' : ''}${dis ? ' dis' : ''}"${dis ? ' aria-disabled="true"' : ''}><span class="dot"></span><div class="grow"><div>${T(txt)}</div><div class="s">${T(sub)}</div></div></div>`;
    const ms = cur.mixes.map(mixBy);
    const field = `<div class="input dd2"${go('sheet=pick;which=' + o.which)} aria-label="${T('chg.mixesName', { names: ms.map(m => m.name).join(', ') })}"><span class="covs">${ms.slice(0, 3).map(m => cover(m, 'xs')).join('')}</span><span class="val">${esc(ms.map(m => m.name).join(', '))}</span>${I('chevD', 'i16')}</div><p class="help">${T('chg.total', { count: plN('mix.count', lock ? 41 : 37) })}</p>`;
    const coll = on === 'coll' ? `<div class="sub" style="margin-top:8px"><span class="label">${T('chg.mix')}</span>${field}</div>
      <div class="sub" style="margin-top:16px"><span class="label">${T('chg.order')}</span>${segH([['random', t('ord.random')], ['new', t('ord.new')]], cur.ord, t('chg.order'))}<p class="help">${T('ord.' + cur.ord + 'Help')}${ms.length > 1 ? ' ' + T('ord.turns') : ''}</p></div>
      <div class="sub" style="margin-top:16px"><span class="label">${T('chg.often')}</span>${intSegs(lock ? 'c' : '180')}${lock ? `<div class="custom">${num2('6', 'focus')}<div class="input unit"><span class="val">${T('set.int.unitHour')}</span>${I('chev', 'i16')}</div></div><p class="help">${T('set.int.helpPhone')}</p>` : ''}</div>` : '';
    return sheetW(`<div class="h1">${T(lock ? 'scr.lock' : 'scr.home')}</div><div class="shs"><div style="margin-top:${-(o.sc || 0)}px"><span class="label" style="margin-top:8px">${T('chg.what')}</span>
      <div class="oradios">${r('coll', 'src.coll', 'src.collHelp')}${r('one', 'src.one', 'src.oneHelp')}${lock ? r('same', 'src.same', 'src.sameHelp') : ''}${r('off', 'src.off', 'src.offHelp')}</div>${coll}</div></div>
      <div class="row"><button class="btn"${go('sheet=')}>${T('set.cancel')}</button><button class="btn primary"${go('sheet=')}>${T('chg.done')}</button></div>`, t('scr.change'), on === 'coll' ? 'tall' : '');
  }
  if (kind === 'pick') { const on = (o.which === 'home' ? HOME : LOCK).mixes; return sheetW(`<div class="h1">${T('chg.pick')}</div><p class="help" style="margin:4px 0 0">${T('chg.pickHelp')}</p><div class="shl">${MIX().map(m => { const c = on.includes(m.k); return `<div class="shopt ck2">${cover(m, 'xs')}<div class="grow"><div class="nm1">${esc(m.name)}</div><div class="s">${m.n ? esc(plN('mix.count', m.n)) : T('mix.empty')}</div></div><span class="cbx${c ? ' on' : ''}" role="checkbox" aria-checked="${c}">${c ? I('check', 'i16') : ''}</span></div>`; }).join('')}</div><div class="row"><button class="btn primary block"${go('sheet=change')}>${T('chg.done')}</button></div>`, t('chg.pick')); }
  if (kind === 'put') return sheetW(`<div class="h1">${T('put.title')}</div><div class="sub" style="margin-top:12px"><span class="label">${T('set.fitP')}</span>${segH([['fill', t('set.fitP.fill')], ['fit', t('set.fitP.fit')], ['stretch', t('set.fitP.stretch')]], 'fill', t('set.fitP'))}<p class="help">${o.from === 'ch' ? T('put.fitHelpCh') : T('put.fitHelp', { name: t('mix.new') })}</p></div><div class="shl">${opt('smart', t('put.home'), srcSub(S.home))}${opt('lock', t('put.lock'), srcSub(S.lock))}${opt('layers', t('put.both'))}</div>`, t('put.title'));
  if (kind === 'warn' || kind === 'warnBoth') {
    const both = kind === 'warnBoth';
    const body = both ? `<ul class="wl"><li>${I('smart', 'i16')}<span>${T('warn.rowHome', { name: t('mix.new'), every: ev(180) })}</span></li><li>${I('lock', 'i16')}<span>${T('warn.rowLockN', { name: mixBy('night').name, n: 1, every: ev(360) })}</span></li></ul><p class="lead">${T('warn.body')}</p>`
      : `<p class="lead">${T('warn.nowN', { name: mixBy('night').name, n: 1, every: ev(360) })} ${T('warn.body')}</p>`;
    return `<div class="pdlg"><div class="dlg-c" role="alertdialog"><h1 class="h1" style="font-size:18px;line-height:24px">${T(both ? 'warn.titleBoth' : 'warn.titleLock')}</h1>${body}<div class="row"><button class="btn focus">${T('set.cancel')}</button><button class="btn primary">${T('warn.ok')}</button></div></div></div>`;
  }
  if (kind === 'addto') {
    const n = o.sel === 'pre' ? 2 : SEL.length, pre = o.sel === 'pre';
    const rows = MIX().map(m => { const c = pre ? m.k === 'sea' : m.k === 'fav' || m.k === 'autumn', al = !pre && m.k === 'fav' ? 1 : 0;
      return `<div class="shopt ck2">${cover(m, 'xs')}<div class="grow"><div class="nm1">${esc(m.name)}</div><div class="s">${I(m.auto ? 'wand' : 'pin', 'i16')}<span>${m.n ? esc(plN('mix.count', m.n)) : T('mix.empty')}${al ? ' · ' + T('sel.alreadyN', { n: al }) : ''}</span></div></div><span class="cbx${c ? ' on' : ''}" role="checkbox" aria-checked="${c}">${c ? I('check', 'i16') : ''}</span></div>`; }).join('');
    return sheetW(`<div class="h1">${T('sel.pickT', { n })}</div><div class="shl">${rows}<div class="shopt acc"${go('sheet=new')}>${I('plus')}<div class="grow">${T('toMix.new')}</div></div></div><div class="row"><button class="btn"${go('sheet=')}>${T('set.cancel')}</button><button class="btn primary"${go('sheet=added;sel=')}>${T('sel.add')}</button></div>`, t('sel.pickT', { n }), 'tall2');
  }
  if (kind === 'to') return sheetW(`<div class="h1">${T('toMix.title')}</div><div class="shl">${MIX().map((m, i) => { const on = i === 0 || i === 3; return `<div class="shopt ck2">${cover(m, 'xs')}<div class="grow"><div class="nm1">${esc(m.name)}</div><div class="s">${m.n ? esc(plN('mix.count', m.n)) : T('mix.empty')}${i === 0 ? ' · ' + T('toMix.byRule') : ''}</div></div><span class="cbx${on ? ' on' : ''}" role="checkbox" aria-checked="${on}">${on ? I('check', 'i16') : ''}</span></div>`; }).join('')}<div class="shopt acc"${go('sheet=new')}>${I('plus')}<div class="grow">${T('toMix.new')}</div></div></div><div class="row"><button class="btn primary block"${go('sheet=')}>${T('chg.done')}</button></div>`, t('toMix.title'));
  if (kind === 'more') return sheetW(`<div class="shl">${opt('minusC', t('more.remove', { name: t('mix.new') }), t('more.removeRule'))}${opt('eyeOff', t('player.hide'), t('more.hideHelp'), 'dng')}</div>`, t('view.more'));
  if (kind === 'hide') return dlg4(T('player.hideTitle'), T('hide.body'), T('set.cancel'), T('player.hide'), true);
  if (kind === 'new' || kind === 'newErr') {
    const err = kind === 'newErr';
    return sheetW(`<div class="h1">${T('new.title')}</div>
      <div class="sub" style="margin-top:12px"><span class="label">${T('new.name')}</span><div class="input focus${err ? ' bad' : ''}"><span class="val">${err ? (UK() ? 'ніч' : 'night') : (UK() ? 'Море' : 'Sea')}<span class="caret"></span></span></div>${err ? `<p class="err">${I('alert', 'i16')}<span>${T('new.errDup')}</span></p>` : ''}</div>
      ${err ? '' : `<div class="sub" style="margin-top:16px"><span class="label">${T('new.how')}</span>
        <div class="kind on"><span class="dot"></span><div class="grow"><div class="t">${T('new.rule')}</div><div class="s">${T('new.ruleHelp')}</div>
          <div class="tgl-row" style="min-height:48px;padding:4px 0 0"><div class="txt">${T('new.auto')}<div class="s">${T('new.autoHelp')}</div></div><span class="tgl on"></span></div></div></div>
        <div class="kind"><span class="dot"></span><div class="grow"><div class="t">${T('new.empty')}</div><div class="s">${T('new.emptyHelp')}</div></div></div></div>`}
      <div class="row"><button class="btn"${go('sheet=')}>${T('set.cancel')}</button><button class="btn primary"${err ? ' disabled' : go('sheet=;view=rule')}>${T('new.next')}</button></div>`, t('new.title'), err ? 'kb' : '');
  }
  if (kind === 'mixmenu') return `<div class="pscrim"${go('sheet=')}></div><div class="pmenu r14m" role="menu">${o.mix === 'bw' ? '' : `<div class="mi"${go('sheet=rename')}>${I('pencil', 'i16')}<span>${T('mix.rename')}</span></div>`}<div class="mi dng"${go('sheet=delmix')}>${I('trash', 'i16')}<span>${T('mix.delete')}</span></div></div>`;
  if (kind === 'delmix' && o.mix === 'bw') return dlg4(T('mix.delTitle', { name: t('mix.bw') }), `${T('mix.delBody')}</p><p class="lead">${T('mix.delBuiltin')}</p><p class="lead">${T('mix.delShared', { screen: t('scr.lockS') })}`, T('set.cancel'), T('mix.delOk'), true);
  if (kind === 'delmix') return dlg4(T('mix.delTitle', { name: mixBy('night').name }), `${T('mix.delBody')}</p><p class="lead">${T('mix.delShared', { screen: t('scr.lockS') })}`, T('set.cancel'), T('mix.delOk'), true);
  if (kind === 'rename') return `<div class="pdlg kbup"><div class="dlg-c"><h1 class="h1" style="font-size:18px;line-height:24px">${T('rename.title')}</h1><div class="sub" style="margin-top:12px"><span class="label">${T('new.name')}</span><div class="input focus"><span class="val">${UK() ? 'Ніч у місті' : 'City night'}<span class="caret"></span></span></div></div><div class="row"><button class="btn">${T('set.cancel')}</button><button class="btn primary">${T('rename.ok')}</button></div></div></div>`;
  if (kind === 'delch') return `<div class="pdlg"><div class="dlg-c"><h1 class="h1" style="font-size:18px;line-height:24px">${T('ch.delTitle', { channel: 'mountain_walls' })}</h1><p class="lead">${esc(plN('ch.delBodyN', 24, { mixes: plN('ch.mixesGen', 3) }))}</p><div class="row"><button class="btn focus">${T('set.cancel')}</button><button class="btn primary" style="background:var(--danger);border-color:var(--danger);color:var(--surface)">${T('ch.delOk')}</button></div></div></div>`;
  if (kind === 'perm') return sheetW(`<div class="h1">${T('selfupd.permT')}</div><p class="lead" style="margin-top:8px">${T('selfupd.permB')}</p><div class="row"><button class="btn">${T('c1.later')}</button><button class="btn primary">${T('selfupd.permGo')}</button></div>`, t('selfupd.permT'));
  if (kind === 'fit') { const v = o.fit || 'fill'; return sheetW(`<div class="h1">${T('set.fitP')}</div><p class="help" style="margin:4px 0 12px">${T('fit.note')}</p>${segH([['fill', t('set.fitP.fill')], ['fit', t('set.fitP.fit')], ['stretch', t('set.fitP.stretch')]], v, t('set.fitP'))}<p class="help">${T('set.fitP.' + v + 'Help')}</p><div class="row"><button class="btn primary block"${go('sheet=')}>${T('chg.done')}</button></div>`, t('set.fitP')); }
  if (kind === 'col') { const c = o.cols || []; return sheetW(`<div class="h1">${T('col.title')}</div><p class="help" style="margin:4px 0 12px">${T('col.help')}</p><div class="colgrid">${COLS.map(k => colChip(k, c.includes(k))).join('')}</div>${o.pending ? `<p class="pinfo">${I('loader', 'i16')}<span>${T('col.pending', { n: o.pending })}</span></p>` : ''}<div class="row"><button class="btn"${c.length ? '' : ' disabled'}>${T('col.reset')}</button><button class="btn primary"${go('sheet=')}>${T('chg.done')}</button></div>`, t('col.title')); }
  if (kind === 'ctx') return `<div class="pscrim"${go('sheet=')}></div><div class="pmenu r14m ctx" role="menu" aria-label="${T('ctx.name')}"><div class="mi">${I('max2', 'i16')}<span>${T('ctx.view')}</span></div><div class="mi"${go('sheet=put;from=ch')}>${I('wallpaper', 'i16')}<span>${T('view.set')}</span></div><div class="mi"${go('sheet=to')}>${I('listPlus', 'i16')}<span>${T('ctx.toMix')}</span></div><div class="mi">${I('imgDown', 'i16')}<span>${T('view.saveName')}</span></div><div class="mi dng">${I('eyeOff', 'i16')}<span>${T('player.hide')}</span></div></div>`;
  if (kind === 'chmenu') return `<div class="pscrim"${go('sheet=')}></div><div class="pmenu r14m" role="menu"><div class="mi"${go('sheet=;sel=1')}>${I('sqCheck', 'i16')}<span>${T('sel.start')}</span></div></div>`;
  if (kind === 'selmenu') return `<div class="pscrim"${go('sheet=')}></div><div class="pmenu r14m wide" role="menu"><div class="mi">${T('gal.selAll')}</div><div class="mi">${T('gal.selNone')}</div><div class="mi">${T('gal.selInvert')}</div><p class="mnote">${T('sel.menuNote')}</p></div>`;
  if (kind === 'added') return toast(o.sel2 === 'full' ? T('sel.full', { name: mixBy('fav').name, n: 2 }) : T('sel.addedN', { n: 2 }), o.sel2 === 'full' ? {} : { act: T('view.undo') });
  if (kind === 'saved') return toast(T('save.done'));
  if (kind === 'saving') return toast(T('save.dl', { done: UK() ? '2,4' : '2.4', total: UK() ? '6,1' : '6.1' }), { bar: 39 });
  if (kind === 'saveErr') return toast(T('save.offline'));
  if (kind === 'removed') return toast(T('view.removed', { name: t('mix.new') }), { act: T('view.undo') });
  if (kind === 'tour') return `<div class="thole" data-for="hc"></div>${tipHtml('tour.r1', 1, 3, 'below')}`;
  return '';
}

/* ---------- збирання екрана за станом ---------- */
function scr31(s = {}) {
  icons31();
  s = { tab: 'wall', st: 'base', ...s };
  let pg;
  if (s.view === 'rule') pg = rulePage(s);
  else if (s.view === 'chan') pg = chanPage(s);
  else if (s.view === 'viewer') pg = viewerPage(s);
  else if (s.view === 'mix') pg = mixPage(s);
  else if (s.view === 'gs') pg = gsPage14(s);
  else if (s.tab === 'wall') pg = wallTab(s);
  else if (s.tab === 'mixes') pg = mixesTab(s);
  else pg = chansTab(s);
  return ph(pg, { wide: s.wide, kbd: s.kbd, over: s.sheet ? over31(s.sheet, s) : '' });
}

/* ---------- клікабельне демо ---------- */
const DEMO31 = { st: 'newbie' };
document.addEventListener('click', e => {
  const el = e.target.closest('[data-go]'), box = e.target.closest('.demo31');
  if (!el || !box) return;
  el.dataset.go.split(';').forEach(p => { const [k, val] = p.split('='); DEMO31[k] = val || undefined; });
  if (DEMO31.sheet === 'saved') setTimeout(() => { if (DEMO31.sheet === 'saved') { DEMO31.sheet = undefined; box.innerHTML = scr31(DEMO31); } }, 1800);
  box.innerHTML = scr31(DEMO31);
});

function g31() {
  icons31();
  const c = (id, cap, s) => cell(`<b>${id}</b> ${cap}`, scr31(s));
  const both = (id, cap, s) => c(id, cap, s) + c(id + '-412', cap + ' — 412 dp', { ...s, wide: true });
  return `
  <h2 class="group">31. 0.3.0 (Д11в): «Шпалери · Добірки · Канали» — варіант В + вітрина з А</h2>
  <p class="group-note">Розділ 15 HANDOFF (Д11б + правки Д11в: кілька добірок на екран і порядок, спосіб установки в добірці, «Чорно-білі», фільтр кольору, лічильники каналів, вибір у галереї каналу). Лише Android. Нижня панель на всіх кореневих сторінках; стартова вкладка — «Шпалери». Перегляд добірки нічого не ставить; ставить лише «Поставити…». Перша комірка — клікабельне демо (вкладки, «Почати», картки, «Змінити», добірка → плитка → перегляд → аркуші).</p>
  <div class="grid">
    ${cell('<b>31-demo</b> Клікабельно', `<div class="demo31">${scr31(DEMO31)}</div>`)}
  </div>
  <h2 class="group" style="font-size:16px">«Шпалери»: два екрани</h2>
  <div class="grid">
    ${c('31a', 'Новачок: перший синк іде, «Почати» неактивна', { st: 'newbie', sync: true })}
    ${c('31a2', 'Д11в: синк пройшов, чекаю 2 чорно-білі для блокування', { st: 'newbie', sync: 'bw' })}
    ${c('31b', 'С1 (Д11в): головний «Нове», блокування «Чорно-білі»', { st: 'newbie', sheet: 'c1' })}
    ${both('31c', 'Звичайний: обидва на добірках', { st: 'base' })}
    ${c('31c2', 'Головний на паузі, блокування «Як головний»', { st: 'same' })}
    ${both('31d', 'Після «Поставити → Блокування» (С2): одна картинка + «Повернути добірку»', { st: 'one' })}
    ${c('31d2', 'Д11в: до цього на блокуванні було дві добірки', { st: 'oneN' })}
    ${c('31e', 'Добірка порожня (головний), блокування вимкнено', { st: 'off' })}
    ${c('31f', 'Банери: оновлення завантажується + офлайн', { st: 'base', ban: ['updDl', 'offline'] })}
    ${c('31f2', 'Банер «Потрібно увійти» + бейдж на «Канали»', { st: 'base', ban: ['login'], badge: true })}
    ${c('31f3', 'Є нова версія («Оновити») + проблема з каналом', { st: 'base', ban: ['upd', 'issue'], badge: true })}
    ${c('31g', '«Змінити» блокування: верх аркуша', { st: 'base', sheet: 'change', which: 'lock' })}
    ${c('31g4', 'Д11в: прокручено — дві добірки, порядок, «Свій…» 6 год', { st: 'base', sheet: 'change', which: 'lock', sc: 120 })}
    ${c('31g2', 'Д11в: вибір добірок (1–5, галки)', { st: 'base', sheet: 'pick', which: 'lock' })}
    ${c('31g3', '«Змінити» головний: «Одна картинка»', { st: 'base', sheet: 'change', which: 'home', chg: 'one' })}
    ${c('31h', 'Тур rc.14, крок 1 з 3', { st: 'base', sheet: 'tour' })}
    ${c('31i', 'Перше оновлення: дозвіл Android', { st: 'base', ban: ['upd'], sheet: 'perm' })}
  </div>
  <h2 class="group" style="font-size:16px">«Добірки»</h2>
  <div class="grid">
    ${both('31k', 'Список: вбудовані, свої, довга назва, порожня', { tab: 'mixes' })}
    ${c('31k2', '«Нова добірка»', { tab: 'mixes', sheet: 'new' })}
    ${c('31k3', 'Назва вже є (клавіатура)', { tab: 'mixes', sheet: 'newErr', kbd: 'text' })}
    ${c('31k4', 'Своїх 20: «Нова добірка» неактивна', { tab: 'mixes', max: true })}
    ${c('31l', 'Правило нової добірки (футер «Створити»)', { tab: 'mixes', view: 'rule', create: true, newName: UK() ? 'Море' : 'Sea', ruleCols: ['blue', 'teal'] })}
    ${c('31l2', 'Д11в: прокручено — колір (сині + бірюзові)', { tab: 'mixes', view: 'rule', create: true, newName: UK() ? 'Море' : 'Sea', ruleCols: ['blue', 'teal'], scroll: 300 })}
    ${c('31l3', 'Д11в: правило вбудованої «Чорно-білі»', { tab: 'mixes', view: 'rule', newName: t('mix.bw'), ruleCols: ['bw'], count: 5, scroll: 300 })}
    ${c('31m', 'Сторінка авто-добірки: правило + сітка', { tab: 'mixes', view: 'mix', mix: 'new' })}
    ${c('31m2', 'Статична порожня', { tab: 'mixes', view: 'mix', mix: 'sea', empty: 'static' })}
    ${c('31m3', 'Авто, під правило нічого', { tab: 'mixes', view: 'mix', mix: 'night', empty: 'rule' })}
    ${c('31m4', '⋮ → «Перейменувати»', { tab: 'mixes', view: 'mix', mix: 'night', sheet: 'rename', kbd: 'text' })}
    ${c('31m5', '⋮ → «Видалити»: добірка на блокуванні', { tab: 'mixes', view: 'mix', mix: 'night', sheet: 'delmix' })}
    ${c('31m6', 'Меню ⋮ своєї добірки', { tab: 'mixes', view: 'mix', mix: 'autumn', sheet: 'mixmenu' })}
    ${c('31m7', 'Д11в: «Спосіб установки» добірки «Вибране»', { tab: 'mixes', view: 'mix', mix: 'fav', sheet: 'fit', fit: 'fit' })}
    ${c('31m8', 'Д11в: вбудована «Чорно-білі»', { tab: 'mixes', view: 'mix', mix: 'bw' })}
    ${c('31m9', 'Д11в: «Чорно-білі» поки порожня', { tab: 'mixes', view: 'mix', mix: 'bw', empty: 'bw' })}
    ${c('31m10', 'Д11в: ⋮ «Чорно-білі» — лише «Видалити»', { tab: 'mixes', view: 'mix', mix: 'bw', sheet: 'mixmenu' })}
    ${c('31m11', 'Д11в: видалити вбудовану «Чорно-білі»', { tab: 'mixes', view: 'mix', mix: 'bw', sheet: 'delmix' })}
  </div>
  <h2 class="group" style="font-size:16px">Перегляд добірки й дії</h2>
  <div class="grid">
    ${both('31n', 'Перегляд з підказкою «Лише перегляд»', { tab: 'mixes', view: 'viewer' })}
    ${c('31n2', 'Без підказки; «Зберегти» докачує оригінал', { tab: 'mixes', view: 'viewer', noHint: true, sheet: 'saving' })}
    ${c('31o', '«Поставити…» зі способом установки', { tab: 'mixes', view: 'viewer', sheet: 'put' })}
    ${both('31o2', 'Попередження: блокування перестане мінятися', { tab: 'mixes', view: 'viewer', sheet: 'warn' })}
    ${c('31o3', 'Попередження для «Обидва»', { tab: 'mixes', view: 'viewer', sheet: 'warnBoth' })}
    ${c('31p', '«В добірку»', { tab: 'mixes', view: 'viewer', sheet: 'to' })}
    ${c('31q', '«Ще»', { tab: 'mixes', view: 'viewer', sheet: 'more' })}
    ${c('31q2', '«Не показувати» — підтвердження', { tab: 'mixes', view: 'viewer', sheet: 'hide' })}
    ${c('31r', 'Тост «Збережено»', { tab: 'mixes', view: 'viewer', noHint: true, sheet: 'saved' })}
    ${c('31r2', 'Тост «Прибрано» з «Скасувати»', { tab: 'mixes', view: 'viewer', noHint: true, sheet: 'removed' })}
    ${c('31r3', 'Тост: зберегти не вдалося (офлайн)', { tab: 'mixes', view: 'viewer', noHint: true, sheet: 'saveErr' })}
  </div>
  <h2 class="group" style="font-size:16px">«Канали» і налаштування</h2>
  <div class="grid">
    ${both('31s', 'Канали: канал не знайдено, бейдж', { tab: 'chans', issue: true })}
    ${c('31s2', 'Синк іде', { tab: 'chans', sync: true })}
    ${both('31t', 'Сторінка каналу: лічильник, підказка, позначка «вже в добірці»', { tab: 'chans', view: 'chan' })}
    ${c('31t2', 'Д11в: тап по картинці — контекстне меню', { tab: 'chans', view: 'chan', sheet: 'ctx', press: 4 })}
 ${c('31t2b', 'Д11в: «Поставити…» з контекстного меню (типово «Заповнити»)', { tab: 'chans', view: 'chan', sheet: 'put', from: 'ch' })}
    ${c('31t7', 'Д11в: одна картинка → «Додати в добірку…» (членство)', { tab: 'chans', view: 'chan', sheet: 'to' })}
    ${both('31t5', 'Д11в: довге утримання — режим вибору', { tab: 'chans', view: 'chan', sel: '1' })}
    ${c('31t12', 'Д11в: ⋮ у режимі вибору', { tab: 'chans', view: 'chan', sel: '1', sheet: 'selmenu' })}
    ${c('31t3', 'Д11в: «Додати в добірку…» для вибраних', { tab: 'chans', view: 'chan', sel: '1', sheet: 'addto' })}
    ${c('31t6', 'Д11в: після додавання', { tab: 'chans', view: 'chan', sheet: 'added' })}
    ${c('31t6b', 'Д11в: добірка повна', { tab: 'chans', view: 'chan', sheet: 'added', sel2: 'full' })}
    ${c('31t8', 'Д11в: з «Додати з каналів» добірки «Море»', { tab: 'chans', view: 'chan', sel: 'pre', sheet: 'addto' })}
    ${c('31t9', 'Д11в: фільтр кольору', { tab: 'chans', view: 'chan', sheet: 'col', cols: ['blue', 'teal'], pending: 12 })}
    ${c('31t10', 'Д11в: фільтр увімкнено', { tab: 'chans', view: 'chan', cols: ['blue', 'teal'], pending: 12, noHint: true })}
    ${c('31t11', 'Д11в: фільтр — нічого немає', { tab: 'chans', view: 'chan', cols: ['red'], colEmpty: true, noHint: true })}
    ${c('31t4', 'Видалити канал: скільки картинок і з яких добірок', { tab: 'chans', view: 'chan', sheet: 'delch' })}
    ${c('31u', 'Налаштування: верх (Д11в: без «Спосіб установки»)', { view: 'gs' })}
    ${c('31u2', 'Налаштування: низ', { view: 'gs', scroll: 560 })}
  </div>`;
}

/* ---------- стилі групи 31 ---------- */
document.head.insertAdjacentHTML('beforeend', `<style>
.pg.r14{display:flex;flex-direction:column}
.r14s{flex:1;min-height:0;overflow:hidden;padding:8px 16px 16px;position:relative}
.r14s.flush{padding:0}
.r14foot{flex:none;display:flex;gap:12px;align-items:center;padding:12px 16px calc(12px + var(--nb));border-top:1px solid var(--border);background:var(--bg)}
.r14foot .fcnt{flex:1;font-size:13px;line-height:18px}
.bnav{flex:none;display:flex;border-top:1px solid var(--border);background:var(--surface);padding-bottom:var(--nb)}
.bn{flex:1;min-height:64px;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:4px;font-size:12px;line-height:16px;font-weight:500;color:var(--muted);cursor:pointer}
.bn .pill{width:56px;height:30px;border-radius:15px;display:grid;place-items:center;position:relative}
.bn.on{color:var(--text);font-weight:600}
.bn.on .pill{background:var(--accent-soft);color:var(--accent)}
.bn .bdg{position:absolute;top:2px;right:12px;width:8px;height:8px;border-radius:50%;background:var(--danger);box-shadow:0 0 0 2px var(--surface)}
[data-go]{cursor:pointer}
.r14 .pt,.sp{container-type:inline-size}
.sp{border-radius:14px;position:relative;overflow:hidden;box-shadow:0 6px 20px rgba(0,0,0,.22);flex:none}
.sp.ph0{box-shadow:none;background:var(--surface-2);border:1px dashed var(--border-strong);display:flex;flex-direction:column;align-items:center;justify-content:center;gap:8px;color:var(--muted);font-size:12px;line-height:16px;text-align:center;padding:8px}
.lk{position:absolute;top:13%;left:0;right:0;text-align:center;color:#fff;text-shadow:0 1px 6px rgba(0,0,0,.35)}
.lk b{display:block;font-size:24cqw;line-height:1.1;font-weight:500;letter-spacing:-.5px}
.lk i{font-style:normal;font-size:7.5cqw;line-height:1.3;display:block}
.hm{position:absolute;left:10%;right:10%;bottom:22%;display:grid;grid-template-columns:repeat(4,1fr);gap:9cqw 8cqw}
.hm i,.dock i{aspect-ratio:1;border-radius:30%;background:rgba(255,255,255,.34)}
.dock{position:absolute;left:6%;right:6%;bottom:4%;padding:4cqw;border-radius:8cqw;background:rgba(255,255,255,.18);display:grid;grid-template-columns:repeat(4,1fr);gap:8cqw}
.hb{margin-bottom:12px}
.hb .banner{align-items:center;border-radius:12px;padding:6px 6px 6px 12px;min-height:48px;margin:0}
.hb .banner .btn{min-height:44px;padding:0 14px;flex:none}
.hb .ubanner{margin:0}
.hb .ubanner.dl{padding:10px 12px}
.ubanner .grow{min-width:0}
.tbar{display:block;height:4px;border-radius:2px;background:color-mix(in srgb,currentColor 18%,transparent);margin-top:6px;overflow:hidden}
.tbar i{display:block;height:100%;background:var(--accent);border-radius:2px}
.intro.card2{background:var(--surface);border:1px solid var(--border);border-radius:16px;padding:16px;margin-bottom:12px}
.intro .h1{font-size:20px;line-height:26px;margin:0}
.intro .lead{margin:6px 0 16px}
.isync{display:flex;gap:8px;align-items:center;font-size:12px;line-height:16px;color:var(--muted);margin-top:12px}
.intro .bar{margin-top:8px}
.scard{background:var(--surface);border:1px solid var(--border);border-radius:16px;padding:2px 4px 14px 14px;margin-bottom:12px}
.sch{display:flex;align-items:center;gap:8px;min-height:48px;font-weight:600;font-size:16px;line-height:22px}
.sch>svg{color:var(--accent)}
.sch .btn.ghost{flex:none;min-height:44px}
.scb{display:flex;gap:14px;padding-right:10px;align-items:flex-start}
.scb.mini{align-items:center}
.scb .grow{min-width:0}
.scb .t{font-weight:600;line-height:20px}
.clamp2{display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical;overflow:hidden;word-break:break-word}
.scb .s,.crow .s,.rrow .s,.shopt .s,.orow2 .s,.kind .s{font-size:12px;line-height:16px;color:var(--muted);display:flex;gap:4px;align-items:flex-start;margin-top:2px}
.scb .s svg,.crow .s svg{flex:none}
.scb .s.warn{color:var(--warn)}
.nw{white-space:nowrap}
.nx{display:flex;gap:6px;align-items:center;margin:10px 0 6px}
.nx i{width:28px;height:50px;border-radius:5px;flex:none}
.nx .s{margin:0 2px 0 0}
.ctl{display:flex;gap:4px;margin-left:-2px}
.ctl .btn.icon{border-color:var(--border);background:var(--surface);color:var(--text)}
.ctl .btn.icon.on{background:var(--accent-soft);border-color:var(--accent);color:var(--accent)}
.ctl .btn.icon[aria-disabled="true"]{opacity:.4}
.btn.sm3{margin-top:12px;min-height:44px;padding:6px 12px;white-space:normal;line-height:18px;text-align:left;justify-content:flex-start;gap:8px;max-width:100%}
.cov{position:relative;overflow:hidden;background:var(--surface-2);border-radius:14px;aspect-ratio:1;flex:none}
.cov i{position:absolute}
.cov i.c0{left:0;top:0;bottom:0;width:calc(50% - 1px)}
.cov i.c1{right:0;top:0;width:calc(50% - 1px);height:calc(50% - 1px)}
.cov i.c2{right:0;bottom:0;width:calc(50% - 1px);height:calc(50% - 1px)}
.cov.sm{width:56px;height:56px;border-radius:10px}
.cov.xs{width:36px;height:36px;border-radius:8px}
.cov.xs i.c0{width:100%}
.cov.e{display:grid;place-items:center;color:var(--muted)}
.clist{background:var(--surface);border:1px solid var(--border);border-radius:16px;overflow:hidden}
.crow{display:flex;gap:12px;align-items:center;min-height:84px;padding:12px 0 12px 12px;border-top:1px solid var(--border)}
.crow:first-child{border-top:0}
.crow .col{flex:1;min-width:0;display:flex;flex-direction:column;gap:2px;align-items:flex-start}
.crow .t{font-weight:500}
.onchip{display:inline-flex;gap:4px;align-items:center;font-size:12px;line-height:16px;padding:2px 8px 2px 6px;border-radius:10px;background:var(--accent-soft);color:var(--text);font-weight:500;margin-top:2px;flex:none}
.onchip svg{color:var(--accent)}
.arr{width:44px;height:44px;display:grid;place-items:center;color:var(--muted);flex:none}
.crow.add{min-height:64px;color:var(--accent);font-weight:500}
.crow.add.dis{color:var(--muted);font-weight:400;font-size:13px;line-height:18px}
.crow .addc{width:56px;height:40px;display:grid;place-items:center;flex:none}
.rrow{display:flex;align-items:center;gap:12px;background:var(--surface);border:1px solid var(--border);border-radius:16px;padding:8px 0 8px 12px;min-height:64px}
.rrow .ic{width:40px;height:40px;border-radius:50%;background:var(--accent-soft);color:var(--accent);display:grid;place-items:center;flex:none}
.rrow .grow{min-width:0}.rrow .s{display:block;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.rrow .t{font-weight:600}
.btn.addfrom{gap:8px}
.mcount{display:flex;align-items:center;gap:8px;flex-wrap:wrap;margin:12px 0 0;font-size:13px;line-height:18px;color:var(--muted)}
.mcount .onchip{margin:0}
.cfbar{display:flex;gap:8px;margin:8px 0 8px;overflow:hidden}
.fchip{min-height:36px;padding:0 12px;border-radius:18px;border:1px solid var(--border);display:inline-flex;gap:6px;align-items:center;font-weight:500;font-size:13px;background:var(--surface);white-space:nowrap;flex:none;margin:4px 0}
.fchip.on{background:var(--accent);color:var(--on-accent);border-color:var(--accent)}
.estate{text-align:center;padding:40px 16px 0;color:var(--muted);display:flex;flex-direction:column;align-items:center;gap:8px}
.estate .i48{width:48px;height:48px}
.estate .t{color:var(--text);font-weight:600;font-size:16px;line-height:22px;margin-top:8px}
.estate p{margin:0 0 8px;font-size:14px;line-height:20px}
.chips{display:flex;flex-wrap:wrap;gap:8px;margin-top:4px}
.cchip{min-height:36px;padding:0 12px;border-radius:18px;border:1px solid var(--border);display:inline-flex;gap:4px;align-items:center;font-size:13px;font-weight:500;background:var(--surface);margin:4px 0}
.cchip.on{background:var(--accent-soft);border-color:var(--accent)}
.cchip.on svg{color:var(--accent)}
.perl{background:var(--surface);border:1px solid var(--border);border-radius:12px;overflow:hidden}
.perr{display:flex;align-items:center;gap:12px;min-height:56px;padding:0 12px;border-top:1px solid var(--border)}
.perr:first-child{border-top:0}
.perr .av{width:32px;height:32px}
.perr .v{color:var(--muted);font-size:13px}
.perr>svg{color:var(--muted)}
.r14h.v{padding:4px 0 8px}
.r14h.v .phead{justify-content:center}
.vfrom{text-align:center;font-size:12px;line-height:16px;color:var(--muted);margin-top:10px}
.vhint{display:flex;gap:6px;align-items:flex-start;margin:6px 24px 0;font-size:12px;line-height:16px;color:var(--muted)}
.vhint svg{flex:none}
.vact{padding:8px 16px 12px}
.vrow{display:grid;grid-template-columns:repeat(3,1fr);gap:8px;margin-top:8px}
.va{min-height:56px;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:2px;font-size:12px;line-height:16px;font-weight:500;border-radius:12px;background:var(--surface);border:1px solid var(--border);text-align:center;padding:4px}
.dlring{position:absolute;right:8px;bottom:8px;width:28px;height:28px;border-radius:50%;background:conic-gradient(var(--accent) 0 39%,rgba(255,255,255,.35) 39% 100%);-webkit-mask:radial-gradient(circle,transparent 9px,#000 10px);mask:radial-gradient(circle,transparent 9px,#000 10px)}
.chh2{display:flex;align-items:center;gap:8px;min-height:48px;margin:0 0 8px}
.chh2 .small{display:flex;gap:6px;align-items:center;font-size:13px;line-height:18px}
.chr .s.bad{color:var(--danger);display:flex;gap:4px;align-items:center;font-size:12px;line-height:16px}
.tgtbar{display:flex;align-items:center;gap:8px;margin:0 0 4px}
.tgtbar .small{font-size:13px;line-height:18px;flex:none}
.dd{display:inline-flex;gap:6px;align-items:center;min-height:44px;padding:0 10px;border:1px solid var(--border-strong);border-radius:8px;background:var(--surface);font-weight:500;min-width:0}
.dd .nm{overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.dd svg{flex:none}.dd svg:first-child{color:var(--accent)}
.pinfo{display:flex;gap:6px;align-items:flex-start;margin:6px 0 0;font-size:12px;line-height:16px;color:var(--muted)}
.pinfo svg{flex:none}
.r14sh .shl{margin-top:4px}
.r14sh.kb{bottom:var(--kb)}
.shopt{display:flex;gap:14px;align-items:center;min-height:56px;padding:6px 4px}
.shopt .grow{min-width:0}
.shopt .nm1{overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.shopt.dng{color:var(--danger)}.shopt.dng .s{color:var(--danger)}
.shopt.acc{color:var(--accent);font-weight:500}
.shopt.rad .dot{margin-right:8px}
.shopt.rad.on .dot{border-color:var(--accent);border-width:2px}
.shopt.rad.on .dot::after{content:"";width:10px;height:10px;border-radius:50%;background:var(--accent)}
.cbx{width:22px;height:22px;border-radius:6px;border:2px solid var(--border-strong);display:grid;place-items:center;flex:none;margin-right:11px}
.cbx.on{background:var(--accent);border-color:var(--accent);color:var(--on-accent)}
.orow2{display:flex;gap:12px;align-items:flex-start;min-height:52px;padding:6px 0}
.orow2.dis{opacity:.5}
.orow2.on .dot,.kind.on .dot{border-color:var(--accent);border-width:2px}
.orow2.on .dot::after,.kind.on .dot::after{content:"";width:10px;height:10px;border-radius:50%;background:var(--accent)}
.kind{display:flex;gap:12px;padding:12px;border:1px solid var(--border);border-radius:12px;margin-top:8px;background:var(--surface)}
.kind.on{border-color:var(--accent);box-shadow:0 0 0 1px var(--accent)}
.kind .t{font-weight:600}
.kind .tgl-row .txt .s{display:block;margin-top:2px}
.input.dd2{gap:10px;padding-left:6px}
.c1prev{display:flex;gap:6px;margin-top:12px}
.c1prev i{flex:1;aspect-ratio:9/16;border-radius:8px}
.r14sh .sub .label,.r14sh>.label{display:block;margin-bottom:8px}
.r14sh .custom{margin-top:12px}
.wl{list-style:none;margin:8px 0 0;padding:0;display:flex;flex-direction:column;gap:6px}
.wl li{display:flex;gap:8px;align-items:flex-start;font-size:14px;line-height:20px;font-weight:500}
.wl li svg{color:var(--accent);margin-top:2px;flex:none}
.pdlg.kbup{align-items:flex-start;padding-top:120px}
.pmenu.r14m{position:absolute;z-index:7;top:calc(var(--sb) + 52px);right:8px;width:240px;background:var(--surface);border-radius:12px;box-shadow:var(--shadow);padding:6px 0}
[data-theme="dark"] .pmenu.r14m{border:1px solid var(--border)}
.pmenu.r14m .mi{display:flex;gap:12px;align-items:center;min-height:48px;padding:0 16px}
.pmenu.r14m .mi.dng{color:var(--danger)}
.ptoast.r14t{display:flex;align-items:center;gap:12px;flex-wrap:wrap}
.ptoast.r14t .tact{font-weight:600;color:#F2915F;min-height:44px;display:flex;align-items:center;margin:-12px -4px -12px 0;padding:0 4px}
[data-theme="dark"] .ptoast.r14t .tact{color:#A8431A}
.ptoast.r14t .tbar{flex-basis:100%;margin-top:0;background:color-mix(in srgb,var(--bg) 25%,transparent)}
.ptoast.r14t .tbar i{background:#F2915F}
[data-theme="dark"] .ptoast.r14t .tbar i{background:#A8431A}
/* Д11в */
.c1r{display:flex;gap:12px;align-items:center;min-height:72px;padding:8px 0;border-top:1px solid var(--border)}
.c1r:first-of-type{border-top:0}
.c1r>svg{color:var(--accent);flex:none}
.c1r .t{font-weight:600;line-height:20px}.c1r .s{font-size:12px;line-height:16px;color:var(--muted)}
.c1mini{display:flex;gap:4px;margin-top:6px}.c1mini i{width:22px;height:39px;border-radius:4px}
.cov.bw i{filter:grayscale(1)}
.rgrp{background:var(--surface);border:1px solid var(--border);border-radius:16px;overflow:hidden}
.rgrp .rrow{border:0;border-radius:0;background:none}
.rgrp .rrow+.rrow{border-top:1px solid var(--border)}
.covs{display:flex;flex:none}
.covs .cov.xs+.cov.xs{margin-left:-16px;box-shadow:0 0 0 2px var(--surface)}
.input.dd2 .val{overflow:hidden;text-overflow:ellipsis;white-space:nowrap;min-width:0;flex:1}
.sw{display:inline-block;width:20px;height:20px;border-radius:50%;flex:none;box-shadow:inset 0 0 0 1px rgba(0,0,0,.2)}
[data-theme="dark"] .sw{box-shadow:inset 0 0 0 1px rgba(255,255,255,.28)}
.colgrid{display:flex;flex-wrap:wrap;gap:0 8px}
.colc{min-height:36px;padding:0 12px 0 8px;border-radius:18px;border:1px solid var(--border);display:inline-flex;gap:6px;align-items:center;font-size:13px;font-weight:500;background:var(--surface);margin:4px 0}
.colc.any{padding-left:12px}
.colc.on{background:var(--accent-soft);border-color:var(--accent)}
.colc.on>svg{color:var(--accent)}
.fchip.col{gap:6px;padding:0 8px 0 10px}
.fchip.col.on2{background:var(--accent-soft);border-color:var(--accent)}
.sws{display:inline-flex}.sws .sw{width:14px;height:14px}.sws .sw+.sw{margin-left:-4px}
.fsep{width:1px;background:var(--border);margin:10px 0;flex:none}
.tile .inm{position:absolute;right:4px;bottom:4px;width:24px;height:24px;border-radius:12px;background:rgba(20,18,16,.72);color:#fff;display:grid;place-items:center}
.tile .inm svg{width:14px;height:14px}
.tile.press{box-shadow:0 0 0 3px var(--accent);transform:scale(.96)}
.pmenu.r14m.ctx{top:calc(var(--sb) + 330px);right:auto;left:72px;width:248px}
.pmenu.r14m.wide{width:288px}
.pmenu.r14m .mnote{margin:4px 0 0;padding:8px 16px 4px;border-top:1px solid var(--border);font-size:12px;line-height:16px;color:var(--muted)}
.chr .s.im{display:flex;gap:4px;align-items:center;font-size:12px;line-height:16px;color:var(--text)}
.chr .s.im svg{color:var(--accent);flex:none}
.chr .s.im.z{color:var(--muted)}.chr .s.im.z svg{color:var(--muted)}
.chsub2 .im{display:inline-flex;gap:4px;align-items:center}.chsub2 .im svg{color:var(--accent);flex:none}
.selbar{background:var(--accent-soft)}
.r14sh.tall{top:calc(var(--sb) + 40px);display:flex;flex-direction:column}
.r14sh.tall .shs{flex:1;min-height:0;overflow:hidden}
</style>`);
