/* 0.3.1 (Д13 + Д12): перший запуск, тур з перевірками, «Вибрати», смуга фільтрів, панель вибору, індекс, порожні стани,
   «Почати з нуля», кеш/індекс, сповіщення. Група 32 у prototype.html. Специфікація — HANDOFF розд. 16.
   Тексти — strings.js (блоки «0.3.1, Д13» і «0.3.1, Д12»). Бере функції rc14.js (tabPage, subPage, sheetW, segH, tiles, cover,
   scrCard, intSegs, toast, inMixes, plN, colChip, COLS, swc, go, UK, icons31) і prototype.html (ph, pic, I, T, t, esc, logo, P,
   LANG, av40, num2, dlg4, suggRow, LAND, cell, syncSec, netSec, bar, page). */

function icons32() {
  icons31();
  if (P.ratio) return;
  Object.assign(P, {
    ratio: '<rect width="12" height="20" x="6" y="2" rx="2"/><rect width="20" height="12" x="2" y="6" rx="2"/>',
    album: '<path d="M7 2h10"/><path d="M5 6h14"/><rect width="18" height="12" x="3" y="10" rx="2"/>',
    grid4: '<rect width="7" height="7" x="3" y="3" rx="1"/><rect width="7" height="7" x="14" y="3" rx="1"/><rect width="7" height="7" x="14" y="14" rx="1"/><rect width="7" height="7" x="3" y="14" rx="1"/>',
    circle: '<circle cx="12" cy="12" r="10"/>',
    circleCheck: '<circle cx="12" cy="12" r="10"/><path d="m9 12 2 2 4-4"/>',
    circleAlert: '<circle cx="12" cy="12" r="10"/><line x1="12" x2="12" y1="8" y2="12"/><line x1="12" x2="12.01" y1="16" y2="16"/>',
    chevU: '<path d="m18 15-6-6-6 6"/>',
    bell: '<path d="M10.268 21a2 2 0 0 0 3.464 0"/><path d="M3.262 15.326A1 1 0 0 0 4 17h16a1 1 0 0 0 .74-1.673C19.41 13.956 18 12.499 18 8A6 6 0 0 0 6 8c0 4.499-1.411 5.956-2.738 7.326"/>',
    rotCcw: '<path d="M3 12a9 9 0 1 0 9-9 9.75 9.75 0 0 0-6.74 2.74L3 8"/><path d="M3 3v5h5"/>',
    route: '<circle cx="6" cy="19" r="3"/><path d="M9 19h8.5a3.5 3.5 0 0 0 0-7h-11a3.5 3.5 0 0 1 0-7H15"/><circle cx="18" cy="5" r="3"/>',
    hdd: '<line x1="22" x2="2" y1="12" y2="12"/><path d="M5.45 5.11 2 12v6a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2v-6l-3.45-6.89A2 2 0 0 0 16.76 4H7.24a2 2 0 0 0-1.79 1.11z"/><line x1="6" x2="6.01" y1="16" y2="16"/><line x1="10" x2="10.01" y1="16" y2="16"/>',
    wifiOff2: '<path d="M12 20h.01"/><path d="M8.5 16.429a5 5 0 0 1 7 0"/><path d="M5 12.859a10 10 0 0 1 5.17-2.69"/><path d="M19 12.859a10 10 0 0 0-2.007-1.523"/><path d="M2 8.82a15 15 0 0 1 4.177-2.643"/><path d="M22 8.82a15 15 0 0 0-11.288-3.764"/><path d="m2 2 20 20"/>',
    hourglass: '<path d="M5 22h14"/><path d="M5 2h14"/><path d="M17 22v-4.172a2 2 0 0 0-.586-1.414L12 12l-4.414 4.414A2 2 0 0 0 7 17.828V22"/><path d="M7 2v4.172a2 2 0 0 0 .586 1.414L12 12l4.414-4.414A2 2 0 0 0 17 6.172V2"/>',
  });
}

/* ---------- дані макета ---------- */
/* канали нового встановлення (RC031 1.2) + @vizualhub, який людина додає в турі */
const CH32 = () => [
  { u: 'asichakdesign', t: 'Asichak Design', av: 3 },
  { u: 'interfacexforge', t: 'Interface Forge', av: 5 },
  { u: 'wallpapers', t: 'Wallpapers', av: 2 },
  { u: 'androidwalls', t: 'Android Walls', av: 4 },
  { u: 'vizualhub', t: UK() ? 'Візуальний хаб' : 'Visual Hub', av: 1 },
];
const NBW = () => t('tr.nameBw'), NPK = () => t('tr.namePick');
const TB = 6; /* кроків туру */

/* ---------- каркас без панелі/шестерні (перший запуск, тур до фіналу) ---------- */
function tabPage32(tab, body, o = {}) {
  const title = tab === 'wall' ? t('app.name') : t(tab === 'mixes' ? 'nav.mixes' : 'nav.chans');
  const gear = o.noGear ? '' : `<span class="btn icon" aria-label="${T('gs.title')}">${I('gear')}</span>`;
  const head = `<div class="pg-bar brand">${tab === 'wall' ? logo(28) : ''}<span class="ttl">${esc(title)}</span>${gear}</div>`;
  return `<div class="pg r14">${head}<div class="r14s">${body}</div>${o.noNav ? `<div style="height:var(--nb);flex:none"></div>` : bnav(tab, o)}</div>`;
}

/* ---------- картка туру ---------- */
/* o: n (крок), title, text, list [[key, state ok|todo|bad, extra]], err, tip, next, skipStep, dock, col (згорнута), btn (для tr.allOk), pos */
function tcard(o = {}) {
  const dots = `<span class="tdots" aria-hidden="true">${Array.from({ length: TB }, (_, i) => `<i class="${i + 1 < o.n ? 'd' : i + 1 === o.n ? 'on' : ''}"></i>`).join('')}</span>`;
  const head = `<div class="tch"><span class="tcn">${T('tr.step', { n: o.n, total: TB })}</span>${dots}<span class="grow"></span>${o.noSkip ? '' : `<button class="btn ghost tsk">${T('tr.skipAll')}</button>`}</div>`;
  const left = (o.list || []).filter(x => x[1] !== 'ok').length;
  if (o.col) return `<div class="tcard tdock col" role="region" aria-label="${esc(o.title)}"><div class="tcrow"><div class="grow"><div class="tct sm">${esc(o.title)}</div><div class="tcs">${T('tr.step', { n: o.n, total: TB })} · ${left ? T('tr.left', { n: left }) : T('tr.allOk', { button: o.btn })}</div></div><span class="btn icon" aria-label="${T('tr.expand')}">${I('chevU')}</span></div></div>`;
  const list = o.list ? `<ul class="tlist" aria-label="${T('tr.listName')}">${o.list.map(([k, st, ex]) => `<li class="${st}">${I(st === 'ok' ? 'circleCheck' : st === 'bad' ? 'circleAlert' : 'circle', 'i16')}<span>${T(k)}${ex ? ` <em>${esc(ex)}</em>` : ''}</span></li>`).join('')}</ul>` : '';
  const err = o.err ? `<p class="terr">${I('alert', 'i16')}<span>${o.err}</span></p>` : '';
  const tip = o.tip ? `<p class="ttipline">${I('info', 'i16')}<span>${T(o.tip)}</span></p>` : '';
  const acts = o.skipStep ? `<div class="row tbtns"><button class="btn primary">${T('tr.skipStep')}</button></div>` : o.next ? `<div class="row tbtns"><button class="btn primary">${T(o.next)}</button></div>` : '';
  const text = o.err ? '' : o.text ? `<p class="ttx">${o.text}</p>` : '';
  const allOk = o.list && !left && !o.err ? `<p class="tok">${I('circleCheck', 'i16')}<span>${T('tr.allOk', { button: o.btn })}</span></p>` : '';
  const colBtn = o.dock ? `<span class="btn icon tcol" aria-label="${T('tr.collapse')}">${I('chevD')}</span>` : '';
  return `<div class="tcard${o.dock ? ' tdock' : ' ttip t32'}${o.err ? ' bad' : ''}"${o.pos ? ` data-pos="${o.pos}"` : ''}${o.style ? ` style="${o.style}"` : ''} role="region" aria-label="${esc(o.title)}">${head}<div class="tct">${o.err ? T('tr.notYet') + ' · ' : ''}${esc(o.title)}${colBtn}</div>${text}${o.extra || ''}${list}${err}${tip}${allOk}${acts}</div>`;
}
const hole = (tgt, circ) => tgt === 'none' ? '<div class="tdim"></div>' : `<div class="thole" data-for="${tgt}"${circ ? ' data-circ="1"' : ''}></div>`;

/* ---------- 1. Перший запуск ---------- */
function firstRun(o = {}) {
  const chs = CH32().slice(0, 4);
  const st = ['done', 'done', 'now', 'wait'];
  const stx = { done: `${I('check', 'i16')}<span>${T('fl.chDone')}</span>`, now: `${I('loader', 'spin i16')}<span>${T('fl.chNow')}</span>`, wait: `<span>${T('fl.chWait')}</span>` };
  let body;
  if (!o.err) body = `<div class="flw">${logo(56)}<h1 class="h1 fl1">${T('fl.title')}</h1><p class="lead fl2">${T('fl.body')}</p>
    <div class="fll">${chs.map((c, i) => `<div class="flr">${av40(c)}<span class="grow">@${c.u}</span><span class="fls ${st[i]}">${stx[st[i]]}</span></div>`).join('')}</div>
    <div class="bar flb"><i style="width:55%"></i></div><p class="small flf"><span>${T('fl.found', { n: 64 })}</span></p><p class="small flf">${T('fl.next')}</p></div>`;
  else {
    const E = { off: ['wifiOff2', 'fl.offT', T('fl.offB')], flood: ['hourglass', 'fl.floodT', T('fl.floodB', { time: '14:42' })], err: ['alert', 'fl.errT', T('login.errBody')] }[o.err];
    body = `<div class="flw fe"><span class="flic${o.err === 'err' ? ' bad' : ''}">${I(E[0])}</span><h1 class="h1 fl1">${T(E[1])}</h1><p class="lead fl2">${E[2]}</p></div>`;
  }
  const foot = o.err ? `<div class="flfoot"><button class="btn primary block"${o.err === 'flood' ? ' disabled' : ''}>${I('refresh', 'i16')}${T('login.retry')}</button><button class="btn ghost block muted">${T('set.logout')}</button></div>` : '';
  return ph(`<div class="pg r14 fl"><div class="r14s flsc">${body}</div>${foot}<div style="height:var(--nb);flex:none"></div></div>`, o);
}

/* ---------- «Шпалери» у різних фазах ---------- */
const UNSET = { mode: 'unset' };
const HOME32 = { mode: 'coll', mixes: ['pick'], ord: 'random', int: 60, cur: 4, nx: [5, 2, 6], time: '13:30' };
const LOCK32 = { mode: 'coll', mixes: ['bw'], ord: 'new', int: 180, cur: 7, nx: [3, 0, 5], bwNx: [true, true, true], time: '15:30' };
/* добірки 0.3.1 (свої; вбудованих немає) */
const MIX32 = () => [
  { k: 'bw', name: NBW(), auto: true, n: 20, imgs: [7, 3, 0], bw: true, on: 'lock', cols: ['bw'] },
  { k: 'pick', name: NPK(), auto: false, n: 4, imgs: [4, 5, 2], on: 'home', fit: 'fit' },
];
function wall32(o = {}) {
  const mb = k => MIX32().find(m => m.k === k);
  const card = (k, s) => {
    if (s.mode !== 'coll') return scrCard(k, s, o).replace(`${go('sheet=change;which=' + k)}`, ` data-tour="set${k === 'home' ? 'H' : 'L'}"`);
    /* scrCard з rc14 бере назви з MIX(); підставляю свої */
    const html = scrCard(k, { ...s, mixes: ['night'] }, o);
    return html.replace(esc(mixBy('night').name), esc(mb(s.mixes[0]).name));
  };
  const noMix = o.noMix ? `<div class="intro card2"><div class="h1" style="font-size:18px;line-height:24px">${T('wall.noMixT')}</div><p class="lead">${T('wall.noMixB')}</p><button class="btn primary block">${I('plus', 'i16')}${T('mix.add')}</button></div>` : '';
  const offer = o.offer ? `<div class="ntoffer card2"><div class="nth">${I('bell')}<span class="grow">${T('nt.offerT')}</span></div><p class="lead">${T('nt.offerB')}</p><div class="row"><button class="btn">${T('nt.offerNo')}</button><button class="btn primary">${T('nt.offerYes')}</button></div></div>` : '';
  const S = o.set ? { home: HOME32, lock: LOCK32 } : { home: UNSET, lock: UNSET };
  return tabPage32('wall', `${offer}${noMix}${card('home', S.home)}${card('lock', S.lock)}`, o);
}

/* ---------- «Канали» з індексом і додаванням ---------- */
function chans32(o = {}) {
  const list = CH32().slice(0, o.four ? 4 : 5);
  const cnt = [[4, 1], [0, 0], [8, 2], [5, 1], [0, 0]];
  const idx = o.idx ? ['ok', 'run', 'q', 'ok', 'q'] : [];
  const rows = list.map((c, ci) => {
    const ix = idx[ci] === 'run' ? `<span class="s ix">${I('loader', 'spin i16')}<span>${T('idx.run', { n: 340 })}</span></span>` : idx[ci] === 'q' ? `<span class="s ix q">${I('clock', 'i16')}<span>${T('idx.queued')}</span></span>` : '';
    return `<div class="chr d9">${av40(c)}<div class="col"><span class="t">${esc(c.t)}</span><span class="s u"><span class="un">@${c.u}</span></span><span class="s im${cnt[ci][1] ? '' : ' z'}">${I('layers', 'i16')}<span>${esc(inMixes(...cnt[ci]))}</span></span>${ix}</div><span class="arr">${I('right')}</span></div>`;
  }).join('');
  const st = o.sync ? `<span class="small sy">${I('loader', 'spin i16')}${T('set.statusSync')}</span>` : `<span class="small">${T('set.statusTime', { time: '14:20' })}</span>`;
  return tabPage32('chans', `<div class="chh2"><div class="grow">${st}</div><button class="btn ghost" aria-label="${T('home.refreshName')}">${I('refresh', 'i16')}${T('home.refresh')}</button></div><div class="chl" style="margin:0">${rows}<div class="chr add" data-tour="add"><span class="addc">${I('plus')}</span><span class="grow">${T('ch.add')}</span></div></div>`, o);
}
const addSheet32 = (val, st) => `<div class="pscrim"></div><div class="psheet add" style="bottom:var(--kb);padding-bottom:16px" role="dialog" aria-label="${T('ch.add')}"><div class="hd"></div><div class="h1">${T('ch.add')}</div>
  <div class="input ${st === 'bad' ? 'bad' : 'focus'}" style="margin-top:12px"><span class="pre">@</span><span class="val">${esc(val)}${st === 'bad' ? '' : '<span class="caret"></span>'}</span></div>
  ${st === 'bad' ? `<p class="err">${I('alert', 'i16')}<span>${T('set.channelErr', { channel: val })}</span></p>` : `<p class="help">${T('ch.addHelp')}</p>`}
  <div class="row"><button class="btn" disabled>${T('set.cancel')}</button><button class="btn primary"${st === 'wrong' || st === 'bad' ? ' disabled' : ''}>${T('set.channelAdd')}</button></div></div>`;

/* ---------- смуга фільтрів 0.3.1 ---------- */
/* o.or all|port|land; o.alb true|false (null — без перемикача, сторінка добірки); o.cols */
function fbar32(o = {}) {
  const c = o.cols || [], or = o.or || 'all';
  const col = `<span class="fchip col${c.length ? ' on2' : ''}" aria-label="${T(c.length ? 'col.name' : 'col.nameAny', { list: c.map(k => t('col.' + k)).join(', ') })}">${c.length ? `<span class="sws">${c.slice(0, 3).map(swc).join('')}</span>` : ''}${T('col.title')}${c.length > 3 ? ` +${c.length - 3}` : ''}${I('chevD', 'i16')}</span>`;
  const ori = `<span class="fchip col${or !== 'all' ? ' on2' : ''}" data-tour="ori" aria-label="${T('flt.orientName', { value: t('gal.f.' + or) })}">${or === 'all' ? '' : I(or === 'port' ? 'rectV' : 'rectH', 'i16')}${T(or === 'all' ? 'gal.f.orient' : 'gal.f.' + or)}${I('chevD', 'i16')}</span>`;
  const alb = o.alb == null ? '' : `<span class="vseg" role="radiogroup" aria-label="${T('flt.viewName', { value: t(o.alb ? 'alb.albums' : 'alb.each') })}"><span class="${o.alb ? 'on' : ''}" role="radio" aria-checked="${!!o.alb}" aria-label="${T('alb.albums')}">${I('album', 'i16')}</span><span class="${o.alb ? '' : 'on'}" role="radio" aria-checked="${!o.alb}" aria-label="${T('alb.each')}">${I('grid4', 'i16')}</span></span>`;
  return `<div class="cfbar f32"><span class="fsc">${col}${ori}</span>${alb}</div>`;
}
/* сітка: o.sel (масив вибраних), o.ticks, o.land (горизонтальні індекси), o.bad (підсвічені Danger), o.alb (альбоми), o.inm, o.n */
function grid32(o = {}) {
  let s = '';
  const n = o.n || 15;
  for (let i = 0; i < n; i++) {
    const sel = o.sel && o.sel.includes(i), land = o.land && o.land.includes(i), bad = o.bad && o.bad.includes(i);
    const album = o.alb && [1, 4, 9].includes(i) ? `<span class="albb" aria-hidden="true">${I('images', 'i16')}${[5, 3, 4][[1, 4, 9].indexOf(i)]}</span>` : '';
    const bg = land ? `background:${LAND};background-size:cover;background-position:center` : pic(i + (o.off || 1));
    s += `<div class="tile${sel ? ' sel' : ''}${bad ? ' bad' : ''}" style="${bg}${o.bw ? ';filter:grayscale(1)' : ''}">${o.ticks ? `<span class="ck">${sel ? I('check', 'i16') : ''}</span>` : ''}${album}${o.inm && o.inm.includes(i) ? `<span class="inm" aria-hidden="true">${I('layers', 'i16')}</span>` : ''}</div>`;
  }
  return `<div class="pgrid">${s}</div>`;
}

/* ---------- сторінка каналу 0.3.1 ---------- */
function chan32(o = {}) {
  const c = CH32()[2];
  const ix = o.idx ? `<span class="ix">${I('loader', 'spin i16')}<span>${T('idx.run', { n: 340 })}</span></span>` : '';
  const head = `<div class="chsub3"><span class="u">@${c.u}</span><span class="im">${I('layers', 'i16')}<b>${esc(inMixes(8, 2))}</b></span>${ix}</div>`;
  const body = `${o.sel ? '' : head}${fbar32({ or: o.or, alb: o.alb ?? true, cols: o.cols })}${o.end ? endGrid() : grid32({ alb: o.alb ?? true, inm: [2, 5, 10], ticks: !!o.sel, sel: o.sel, land: o.or === 'port' ? [] : [3, 8] })}`;
  if (o.sel) {
    const n = o.sel.length;
    const top = `<div class="pg-bar selbar2"><span class="btn icon" aria-label="${T('sel.exit')}">${I('x')}</span><span class="ttl">${T('sel.count', { n: '\u0001' }).replace('\u0001', `<b class="acc">${n}</b>`)}</span><span class="btn icon" aria-label="${T('gal.selMenuName')}">${I('dots')}</span></div>`;
    return `<div class="pg r14">${top}<div class="r14s">${body}</div><div class="r14foot"><button class="btn primary block">${I('listPlus', 'i16')}${T('sel.addTo', { n })}</button></div></div>`;
  }
  return subPage(c.t, body, { nav: 'chans', right: `<span class="btn icon" aria-label="${T('gal.selMenuName')}">${I('dots')}</span>` });
}
/* межа індексу в сітці */
function endGrid() {
  let a = '', b = '';
  for (let i = 0; i < 6; i++) a += `<div class="tile" style="${pic(i + 3)}"></div>`;
  for (let i = 0; i < 3; i++) b += `<div class="tile" style="${pic(i + 6)}"></div>`;
  return `<div class="pgrid">${a}<div class="idxend" role="separator"><span>${T('idx.end')}</span></div>${b}<div class="tile sk"></div><div class="tile sk"></div><div class="tile sk"></div></div>`;
}
const oriMenu = (or = 'all') => `<div class="pscrim" style="background:transparent"></div><div class="pmenu r14m omenu" role="menu" aria-label="${T('gal.f.orient')}">${['all', 'port', 'land'].map(k => `<div class="mi${k === or ? ' on' : ''}" role="menuitemradio" aria-checked="${k === or}">${I(k === 'port' ? 'rectV' : k === 'land' ? 'rectH' : 'ratio', 'i16')}<span class="grow">${T('gal.f.' + k)}</span>${k === or ? I('check', 'i16') : ''}</div>`).join('')}</div>`;

/* ---------- сторінка добірки (смуга без альбомів) ---------- */
function mix32(o = {}) {
  const m = MIX32().find(x => x.k === (o.mix || 'bw'));
  const fitV = o.fit || m.fit || 'fill';
  const fitRow = `<div class="rrow" data-tour="fitrow" aria-label="${T('mix.fitName', { value: t('set.fitP.' + fitV) })}"><span class="ic">${I('scan')}</span><div class="grow"><div class="t">${T('set.fitP')}</div><div class="s">${T('set.fitP.' + fitV)}</div></div><span class="arr">${I('right')}</span></div>`;
  const sum = t('rule.sum', { chans: t('rule.sumAll'), take: t('rule.sumNew', { n: 5 }), orient: t('ch.orient.port').toLowerCase() }) + ' · ' + t('col.bw').toLowerCase();
  const top = m.auto ? `<div class="rgrp"><div class="rrow"><span class="ic">${I('wand')}</span><div class="grow"><div class="t">${T('mix.rule')}</div><div class="s">${esc(sum)}</div></div><span class="arr">${I('right')}</span></div>${fitRow}</div>`
    : `<button class="btn block addfrom">${I('plus', 'i16')}${T('mix.addFrom')}</button><div class="rgrp" style="margin-top:8px">${fitRow}</div>`;
  const onK = m.on ? `<span class="onchip">${I(m.on === 'lock' ? 'lock' : 'smart', 'i16')}${T(m.on === 'lock' ? 'mix.onLock' : 'mix.onHome')}</span>` : '';
  const body = `${top}<div class="mcount"><span>${esc(plN('mix.count', m.n))}</span>${onK}</div>${fbar32({ or: o.or || 'all', alb: null, cols: o.cols })}${grid32({ n: m.auto ? 15 : 4, bw: m.bw, off: m.auto ? 1 : 4 })}`;
  return subPage(m.name, body, { nav: 'mixes', right: `<span class="btn icon" aria-label="${T('mix.menu')}">${I('dots')}</span>` });
}

/* ---------- «Нова добірка»: Нові / За словом / Вибрати ---------- */
function newSheet32(o = {}) {
  const take = o.take || 'new', name = o.name || (UK() ? 'Море' : 'Sea');
  const r = (k, ttl, help) => `<div class="kind${take === k ? ' on' : ''}" role="radio" aria-checked="${take === k}"><span class="dot"></span><div class="grow"><div class="t">${T(ttl)}</div><div class="s">${T(help)}</div></div></div>`;
  const auto = take !== 'pick' ? `<div class="tgl-row nauto"><div class="txt">${T('new.auto')}<div class="s">${T('new.autoHelp')}</div></div><span class="tgl on" role="switch" aria-checked="true"></span></div>` : '';
  const cancel = `<button class="btn"${o.tour ? ' disabled' : ''}>${T('set.cancel')}</button>`;
  return sheetW(`<div class="h1">${T('new.title')}</div>
    <div class="sub" style="margin-top:12px"><span class="label">${T('new.name')}</span><div class="input"><span class="val">${esc(name)}</span></div></div>
    <div class="sub" style="margin-top:16px"><span class="label">${T('rule.take')}</span><div role="radiogroup" aria-label="${T('rule.take')}">${r('new', 'new.takeNew', 'new.takeNewHelp')}${r('word', 'new.takeWord', 'new.takeWordHelp')}${r('pick', 'new.takePick', 'new.takePickHelp')}</div>${auto}</div>
    ${o.card || ''}
    <div class="row">${cancel}<button class="btn primary"${o.tour ? ' data-tour="tgt"' : ''}>${T(take === 'pick' ? 'new.pickGo' : 'new.next')}</button></div>`, t('new.title'), 'tall3');
}

/* ---------- правило (редактор) з підказками слів і карткою туру ---------- */
function rule32(o = {}) {
  const chs = CH32();
  const nm = o.name || (UK() ? 'Море' : 'Sea');
  const word = o.take === 'word';
  const rc = o.ruleCols || [];
  const bad = o.badSec || '';
  const sec = (id, inner) => `<div class="sec${bad === id ? ' badsec' : ''}">${inner}</div>`;
  const wordBlock = word ? `<div class="sub" style="margin-top:12px"><span class="label">${T('set.cfg.words')}</span><div class="input${o.kbd ? ' focus' : ''}"><span class="val">${esc(o.wv ?? (UK() ? 'море, #хвилі' : 'sea, #waves'))}${o.kbd ? '<span class="caret"></span>' : ''}</span></div>${o.words === 'wait' ? `<p class="pinfo">${I('loader', 'spin i16')}<span>${T('rule.wordsWait')}</span></p>` : o.words === 'none' ? `<p class="pinfo">${I('info', 'i16')}<span>${T('rule.noCaptions')}</span></p>` : suggRow('idle').replace(T('chp.suggestList'), T('rule.suggName'))}<p class="help">${T('set.src.wordHelp')}</p></div>`
    : `<div class="sub" style="margin-top:12px"><span class="label">${T('rule.count')}</span>${num2(o.count || 10, bad === 'n5' ? 'bad' : '')}</div>`;
  const perV = i => o.per && o.per[i] ? t(o.per[i] === 'off' ? 'rule.perOff' : 'rule.perSame') : t('rule.perSame');
  const body = `<div style="margin-top:${-(o.scroll || 0)}px">
    ${sec('chans', `<span class="label">${T('rule.chans')}</span><div class="oradios"><div class="orow${o.some ? '' : ' on'}"><span class="dot"></span><span>${T('rule.all')}</span></div><div class="orow${o.some ? ' on' : ''}"><span class="dot"></span><span>${T('rule.some')}</span></div></div>`)}
    ${sec('take', `<span class="label">${T('rule.take')}</span>${segH([['n', t('rule.newest')], ['w', t('rule.word')]], word ? 'w' : 'n')}${wordBlock}`)}
    ${sec('port', `<span class="label">${T('gal.f.orient')}</span>${segH([['a', t('gal.f.all')], ['l', t('gal.f.land')], ['p', t('gal.f.port')]], o.or || 'p')}`)}
    ${sec('bw', `<span class="label">${T('col.title')}</span><div class="colgrid"><span class="colc any${rc.length ? '' : ' on'}">${rc.length ? '' : I('check', 'i16')}<span>${T('col.any')}</span></span>${COLS.map(k => colChip(k, rc.includes(k))).join('')}</div><p class="help">${T('col.help')}</p>`)}
    ${sec('skip', `<span class="label">${T('rule.per')}</span><div class="perl">${chs.map((c, i) => `<div class="perr">${av40(c)}<span class="grow">@${c.u}</span><span class="v${o.per && o.per[i] === 'off' ? ' off' : ''}">${esc(perV(i))}</span>${I('right', 'i16')}</div>`).join('')}</div>`)}</div>`;
  const create = o.edit ? '' : `<button class="btn primary${o.tour ? ' tgt' : ''}">${T('new.create')}</button>`;
  const foot = `${o.card || ''}<div class="r14foot"><span class="small fcnt">${T('rule.found', { n: o.found ?? 18 })}</span>${create}</div>`;
  const back = o.tour ? '' : `<span class="btn icon" aria-label="${T('about.back')}">${I('back')}</span>`;
  return `<div class="pg r14"><div class="pg-bar">${back}<span class="ttl"${o.tour ? ' style="padding-left:12px"' : ''}>${esc(t('rule.title', { name: nm }))}</span></div><div class="r14s">${body}</div>${foot}</div>`;
}
/* «Окремо для каналу» з підказками */
function perSheet32(o = {}) {
  const r = (k, on) => `<div class="orow2${on ? ' on' : ''}"><span class="dot"></span><div class="grow"><div>${esc(k)}</div></div></div>`;
  const words = `<div class="perw"><div class="input focus"><span class="val">${UK() ? 'ніч, ' : 'night, '}<span class="caret"></span></span></div>${o.words === 'wait' ? `<p class="pinfo">${I('loader', 'spin i16')}<span>${T('rule.wordsWait')}</span></p>` : o.words === 'none' ? `<p class="pinfo">${I('info', 'i16')}<span>${T('chp.noCaptions')}</span></p>` : suggRow('idle1')}</div>`;
  return sheetW(`<div class="h1">@wallpapers</div><p class="help" style="margin:2px 0 8px">${T('rule.per')}</p><div class="oradios">${r(t('rule.perSame'))}${r(t('rule.newest'))}${r(t('rule.word'), true)}${words}${r(t('rule.perOff'))}</div><div class="row"><button class="btn">${T('set.cancel')}</button><button class="btn primary">${T('chg.done')}</button></div>`, '@wallpapers', 'kb');
}

/* ---------- «Вибрати»: галереї кількох каналів ---------- */
/* o.ch (активний 0..4), o.per [кількість вибраних по каналах], o.sel (вибрані в активному), o.or, o.land, o.bad, o.card, o.tour */
function pick32(o = {}) {
  const chs = CH32(), per = o.per || [0, 0, 0, 0, 0], ch = o.ch ?? 0;
  const tot = per.reduce((a, b) => a + b, 0), nch = per.filter(Boolean).length;
  const strip = `<div class="pstrip" role="tablist" aria-label="${T('pick.chansName')}"><span class="pin" style="margin-left:${ch >= 2 ? -150 * (ch - 1) : 0}px">${chs.map((c, i) => `<span class="pch${i === ch ? ' on' : ''}" role="tab" aria-selected="${i === ch}" aria-label="${T('pick.chipName', { channel: c.u, n: per[i] })}">${av40(c)}<span>@${c.u}</span>${per[i] ? `<b class="pcn">${per[i]}</b>` : ''}</span>`).join('')}</span></div>`;
  const hint = tot || o.tour ? '' : `<p class="pinfo" style="margin:0 0 4px">${I('info', 'i16')}<span>${T('pick.hint')}</span></p>`;
  const body = `${strip}${hint}${fbar32({ or: o.or || 'all', alb: true })}${grid32({ ticks: true, sel: o.sel || [], land: o.or === 'port' ? [] : (o.land || [2, 7]), bad: o.bad, alb: true, off: ch * 3 + 1 })}`;
  const sum = tot ? `<span class="small fcnt">${T('pick.sum', { n: '\u0001', m: nch }).replace('\u0001', `<b>${tot}</b>`)}</span>` : `<span class="small fcnt">${T('pick.zero')}</span>`;
  const foot = `${o.card || ''}<div class="r14foot">${sum}<button class="btn primary${o.tour ? ' tgt' : ''}">${T('pick.done')}</button></div>`;
  return `<div class="pg r14"><div class="pg-bar">${o.tour ? '' : `<span class="btn icon" aria-label="${T('set.cancel')}">${I('x')}</span>`}<span class="ttl"${o.tour ? ' style="padding-left:12px"' : ''}>${esc(t('rule.title', { name: o.name || NPK() }))}</span></div><div class="r14s">${body}</div>${foot}</div>`;
}

/* ---------- «Змінити» екран (у турі; без добірок) ---------- */
function change32(o = {}) {
  const lock = o.which === 'lock';
  const r = (k, txt, sub) => `<div class="orow2${(o.chg || 'coll') === k ? ' on' : ''}"><span class="dot"></span><div class="grow"><div>${T(txt)}</div><div class="s">${T(sub)}</div></div></div>`;
  let mixF;
  if (o.noMix) mixF = `<div class="nomix"><p class="help" style="margin:0 0 8px">${T('chg.noMix')}</p><button class="btn">${I('plus', 'i16')}${T('mix.add')}</button></div>`;
  else { const m = MIX32().find(x => x.k === (lock ? 'bw' : 'pick')); mixF = `<div class="input dd2">${cover(m, 'xs')}<span class="val">${esc(m.name)}</span>${I('chevD', 'i16')}</div><p class="help">${T('chg.total', { count: plN('mix.count', m.n) })}</p>`; }
  const bad = o.badSec;
  const coll = `<div class="sub" style="margin-top:8px"><span class="label">${T('chg.mix')}</span>${mixF}</div>
    ${o.noMix ? '' : `<div class="sub" style="margin-top:16px"><span class="label">${T('chg.order')}</span>${segH([['random', t('ord.random')], ['new', t('ord.new')]], o.ord || 'random')}</div>
    <div class="sub${bad === 'int' ? ' badsec' : ''}" style="margin-top:16px"><span class="label">${T('chg.often')}</span>${intSegs(o.int || '60')}</div>`}`;
  return sheetW(`<div class="h1">${T(lock ? 'scr.lock' : 'scr.home')}</div><div class="shs"><div style="margin-top:${-(o.sc || 0)}px"><span class="label" style="margin-top:8px">${T('chg.what')}</span>
    <div class="oradios">${r('coll', 'src.coll', 'src.collHelp')}${r('one', 'src.one', 'src.oneHelp')}${lock ? r('same', 'src.same', 'src.sameHelp') : ''}${r('off', 'src.off', 'src.offHelp')}</div>${coll}</div></div>
    ${o.card || ''}<div class="row"><button class="btn"${o.tour ? ' disabled' : ''}>${T('set.cancel')}</button><button class="btn primary${o.tour ? ' tgt' : ''}"${o.noMix ? ' disabled' : ''}>${T('chg.done')}</button></div>`, t('scr.change'), 'tall');
}
const fitSheet32 = (v, tour) => sheetW(`<div class="h1">${T('set.fitP')}</div><p class="help" style="margin:4px 0 12px">${T('fit.note')}</p><div class="segs s3" role="radiogroup" aria-label="${T('set.fitP')}">${['fill', 'fit', 'stretch'].map(k => `<span class="${k === v ? 'on' : ''}"${k === 'fit' ? ' data-tour="fitseg"' : ''}>${T('set.fitP.' + k)}</span>`).join('')}</div><p class="help">${T('set.fitP.' + v + 'Help')}</p><div class="row"><button class="btn primary block">${T('chg.done')}</button></div>`, t('set.fitP'));

/* ---------- «Добірки» порожньо ---------- */
const mixes32empty = (o = {}) => tabPage32('mixes', `<div class="estate">${I('layers', 'i48')}<div class="t">${T('mix.noneT')}</div><p>${T('mix.noneB')}</p><button class="btn primary" data-tour="newmix">${I('plus', 'i16')}${T('mix.add')}</button></div>`, o);
function mixes32(o = {}) {
  const onK = { home: 'mix.onHome', lock: 'mix.onLock' };
  const row = m => `<div class="crow">${cover(m, 'sm')}<div class="col"><span class="t clamp2">${esc(m.name)}</span><span class="s">${I(m.auto ? 'wand' : 'pin', 'i16')}<span>${m.n ? esc(plN('mix.count', m.n)) : T('mix.empty')} · ${T(m.auto ? 'mix.auto' : 'mix.static')}</span></span></div><span class="arr">${I('right')}</span></div>`;
  return tabPage32('mixes', `<div class="clist">${MIX32().slice(0, 1).map(row).join('')}<div class="crow add" data-tour="newmix"><span class="addc">${I('plus')}</span><span class="grow">${T('mix.add')}</span></div></div>`, o);
}

/* ---------- налаштування ---------- */
function gs32(o = {}) {
  const theme = `<div class="sec"><span class="label">${T('set.theme')}</span>${segH([['s', t('set.theme.system')], ['l', t('set.theme.light')], ['d', t('set.theme.dark')]], 's')}</div>`;
  const cache = `<div class="sec"><label class="label">${T('set.cache')}</label><div class="row wrap">${num2(2)}<span>${T('set.cacheUnit')}</span></div></div>`;
  const store = `<div class="sec"><span class="label">${T('gs.store')}</span><div class="stc"><div class="str"><span class="grow">${T('gs.storePics')}</span><span class="v">${T('set.cacheUsed', { used: UK() ? '1,3' : '1.3', limit: 2 })}</span></div><div class="bar"><i style="width:65%"></i></div><div class="str"><span class="grow">${T('gs.storeIdx')}</span><span class="v">${T('gs.storeIdxV', { size: UK() ? '4,2 МБ' : '4.2 MB', n: UK() ? '4 870' : '4,870' })}</span></div></div><p class="help">${T('gs.storeHelp')}</p><button class="btn" style="margin-top:12px">${I('trash', 'i16')}${T('gs.clear')}</button></div>`;
  const off = o.ntOff;
  const tg = (k, h, on) => `<div class="tgl-row${off ? ' dis' : ''}"><div class="txt"><div>${T(k)}</div><div class="small${off ? ' wn' : ''}">${off ? T('nt.sysOff') : T(h)}</div></div><span class="tgl${on && !off ? ' on' : ''}" role="switch" aria-checked="${on && !off}"${off ? ' aria-disabled="true"' : ''}></span></div>`;
  const nt = `<div class="gh sep">${T('gs.nt')}</div><div class="sec card" style="padding:0 16px">${tg('nt.new', 'nt.newHelp', true)}${tg('nt.upd', 'nt.updHelp', true)}</div>${off ? `<button class="btn" style="margin:-12px 0 24px">${T('nt.sysOpen')}${I('ext', 'i16')}</button>` : ''}`;
  const upd = `<div class="sec card" style="padding:0 16px"><div class="tgl-row"><div class="txt"><div>${T('upd.auto')}</div><div class="small">${T('selfupd.autoHelp')}</div></div><span class="tgl on"></span></div></div>`;
  const tourRow = o.tourFull ? `<div class="ln dis" aria-disabled="true">${I('route')}<span class="grow"><span>${T('gs.tour')}</span><span class="small" style="display:block">${T('gs.tourFull', { n: 19 })}</span></span></div>` : `<div class="ln" data-tour="gstour">${I('route')}<span class="grow">${T('gs.tour')}</span></div>`;
  const links = `<div class="gsl">${tourRow}<div class="ln">${I('help')}<span class="grow">${T('gs.hints')}</span></div><div class="ln">${I('info')}<span class="grow">${T('set.about')}</span>${I('right')}</div><div class="ln dng">${I('logout')}<span class="grow">${T('set.logout')}</span></div></div>`;
  const diag = `<div class="gh sep">${T('gs.diag')}</div><div class="sec"><span class="label">${T('set.updCh')}</span>${segH([['s', t('set.updCh.stable')], ['b', t('set.updCh.beta')], ['d', t('set.updCh.dev')]], 'd')}</div><div class="gsl"><div class="ln">${I('file')}<span class="grow">${T('set.logSave')}</span></div><div class="ln dng tall">${I('rotCcw')}<span class="grow"><span>${T('gs.reset')}</span><span class="small" style="display:block">${T('gs.resetHelp')}</span></span></div></div>`;
  const body = `<div style="margin-top:${-(o.scroll || 0)}px"><div class="gh">${T('gs.dl')}</div>${syncSec({})}${netSec({})}${cache}${store}${nt}<div class="gh sep">${T('gs.app')}</div>${theme}${upd}${links}${o.diag ? diag : ''}<div style="height:24px"></div></div>`;
  return page(bar(t('gs.title')), body);
}

/* ---------- шторка Android зі сповіщеннями ---------- */
function shade32() {
  const n = (title, body, when, img) => `<div class="ntn"><div class="ntt">${logo(20)}<span>${T('app.name')}</span><span class="small">· ${when}</span><span class="grow"></span>${I('chevD', 'i16')}</div><div class="ntb"><div class="grow"><div class="t">${title}</div><div class="s">${body}</div></div>${img ? `<i class="nti" style="${pic(img)}"></i>` : ''}</div></div>`;
  const nt = plN2('nt.newBody', 12, { chans: plN2('nt.chans', 3) });
  return `<div class="pg shade"><div class="shq">${['wifi', 'bell', 'lock', 'smart'].map(i => `<span>${I(i)}</span>`).join('')}</div>
    ${n(T('nt.new'), esc(nt), UK() ? 'щойно' : 'now', 2)}${n(T('nt.updTitle', { version: '0.3.2-dev' }), T('nt.updBody'), UK() ? '2 год' : '2h')}</div>`;
}
const plN2 = (k, n, v = {}) => {
  const F = {
    'nt.newBody': [['+{n} нова в {chans}', '+{n} нові в {chans}', '+{n} нових у {chans}'], ['+{n} new in {chans}', '+{n} new in {chans}']],
    'nt.chans': [['{n} каналі', '{n} каналах', '{n} каналах'], ['{n} channel', '{n} channels']],
  }[k];
  const m10 = n % 10, m100 = n % 100;
  const s = UK() ? F[0][m10 === 1 && m100 !== 11 ? 0 : m10 >= 2 && m10 <= 4 && (m100 < 12 || m100 > 14) ? 1 : 2] : F[1][n === 1 ? 0 : 1];
  return Object.entries(v).reduce((a, [kk, vv]) => a.split('{' + kk + '}').join(vv), s.split('{n}').join(n));
};

/* ---------- група 32 ---------- */
function g32() {
  icons32();
  const c = (id, cap, html) => cell(`<b>${id}</b> ${cap}`, html);
  const P0 = (pg, o = {}) => ph(pg, o);
  /* пункти туру */
  const L2 = (bad, done = ['tr.c.allCh', 'tr.c.n5', 'tr.c.port']) => ['tr.c.allCh', 'tr.c.n5', 'tr.c.port', 'tr.c.bw', 'tr.c.skip1'].map(k => [k, bad === k ? 'bad' : done.includes(k) ? 'ok' : 'todo']);
  const card2 = (o = {}) => tcard({ n: 2, title: t('tr.s2T'), text: T('tr.form', { button: t('new.create') }), list: L2(o.bad, o.done), dock: true, btn: t('new.create'), ...o });
  const L3 = (s3, s2, sp) => [['tr.c.pick3', s3[0], s3[1]], ['tr.c.pick2', s2], ['tr.c.pickPort', sp]];
  const tourWall = (o = {}) => wall32({ noGear: true, ...o });
  return `
  <h2 class="group">32. 0.3.1 (Д13 + Д12): перший запуск, тур, «Вибрати», смуга фільтрів, індекс, сповіщення</h2>
  <p class="group-note">Розділ 16 HANDOFF. Лише Android. Вбудованих добірок немає: «Чорно-білі» й «Вибрані» на знімках — ті, що людина створює в турі. Канали нового встановлення — 4, п’ятий (@vizualhub) додається в турі. Аватарки, «Видалити» в ⋮, альбоми й карусель (MixViewer) уже в коді — тут не перемальовано.</p>
  <h2 class="group" style="font-size:16px">Перший запуск (Е6)</h2>
  <div class="grid">
    ${c('32a', 'Очікування першого синку: без панелі, шестерні й кнопок', firstRun({}))}
    ${c('32a2', 'Немає зв’язку: «Спробувати знову» + «Вийти з Telegram»', firstRun({ err: 'off' }))}
    ${c('32a3', 'FLOOD: продовжу сам, кнопка неактивна до часу', firstRun({ err: 'flood' }))}
    ${c('32a4', 'Інша помилка', firstRun({ err: 'err' }))}
  </div>
  <h2 class="group" style="font-size:16px">Тур: 6 кроків з блокуванням і перевірками (Е6)</h2>
  <div class="grid">
    ${c('32b', 'Початок туру: що буде, «Почати» / «Пропустити тур»', P0(tourWall({ noNav: true }), { over: `<div class="pdlg"><div class="dlg-c tintro"><h1 class="h1">${T('tr.introT')}</h1><p class="lead">${T('tr.introB')}</p><ul class="wl">${[['at', 'tr.intro1'], ['layers', 'tr.intro2'], ['smart', 'tr.intro3']].map(([i, k]) => `<li>${I(i, 'i16')}<span>${T(k)}</span></li>`).join('')}</ul><button class="btn primary block" style="margin-top:20px">${T('tr.start')}</button><button class="btn ghost block muted" style="margin-top:4px">${T('tr.skipAll')}</button></div></div>` }))}
    ${c('32b2', 'Пропустити тур: підтвердження «Розберуся без туру»', P0(tourWall({ noNav: true }), { over: `<div class="pdlg"><div class="dlg-c"><h1 class="h1" style="font-size:18px;line-height:24px">${T('tr.skipT')}</h1><p class="lead">${T('tr.skipB')}</p><div class="row col2"><button class="btn focus">${T('tr.skipBack')}</button><button class="btn primary">${T('tr.skipOk')}</button></div></div></div>` }))}
    ${c('32b3', 'Після пропуску: де шукати тур', P0(wall32({ noMix: true }), { over: `<div class="pdlg"><div class="dlg-c"><h1 class="h1" style="font-size:18px;line-height:24px">${T('tr.againT')}</h1><p class="lead">${T('tr.againB')}</p><div class="row"><button class="btn primary">${T('tour.done')}</button></div></div></div>` }))}
    ${c('32c', 'Крок 1: підсвічено вкладку «Канали», решта заблокована', P0(tourWall({}), { over: hole('chans') + tcard({ n: 1, title: t('tr.s1T'), text: T('tr.s1a'), pos: 'above' }) }))}
    ${c('32c1', 'Крок 1: «Додати канал»', P0(chans32({ four: true, noGear: true }), { over: hole('add') + tcard({ n: 1, title: t('tr.s1T'), text: T('tr.s1b'), pos: 'above' }) }))}
    ${c('32c2', 'Крок 1: вписано інший канал — «Додати» неактивна', P0(chans32({ four: true, noGear: true }), { kbd: 'text', over: addSheet32('vizualhab', 'wrong') + tcard({ n: 1, title: t('tr.s1T'), err: T('tr.s1Bad'), pos: 'top', style: 'top:calc(var(--sb) + 8px);bottom:auto' }) }))}
    ${c('32c3', 'Крок 1: канал недоступний — «Пропустити цей крок»', P0(chans32({ four: true, noGear: true }), { kbd: 'text', over: addSheet32('vizualhub', 'bad') + tcard({ n: 1, title: t('tr.s1T'), text: `${T('tr.s1Gone')} ${T('tr.skipStepB')}`, skipStep: true, style: 'top:calc(var(--sb) + 8px);bottom:auto' }) }))}
    ${c('32c4', 'Крок 1 зроблено: «Далі»', P0(chans32({ noGear: true }), { over: hole('none') + tcard({ n: 1, title: t('tr.s1T'), text: T('tr.s1Done'), next: 'tour.next', style: 'top:auto;bottom:calc(var(--nb) + 80px)' }) }))}
    ${c('32d', 'Крок 2: аркуш «Нова добірка» з назвою «Чорно-білі»', P0(mixes32empty({ noGear: true }), { over: newSheet32({ name: NBW(), take: 'new', tour: true }) + tcard({ n: 2, title: t('tr.s2T'), text: T('tr.s2c'), style: 'top:calc(var(--sb) + 8px);bottom:auto' }) }))}
    ${c('32d2', 'Крок 2: правило, картка туру згорнута над «Створити»', P0(rule32({ name: NBW(), tour: true, count: 5, card: card2({ col: true }) })))}
    ${c('32d3', 'Крок 2: картка розгорнута — що лишилось', P0(rule32({ name: NBW(), tour: true, scroll: 330, ruleCols: [], count: 5, card: card2({}) })))}
    ${c('32d4', 'Крок 2: «Створити» з помилкою — поле названо й підсвічено', P0(rule32({ name: NBW(), tour: true, scroll: 330, ruleCols: ['bw', 'blue'], count: 5, badSec: 'bw', card: card2({ bad: 'tr.c.bw', err: T('tr.e.bw') }) })))}
    ${c('32e', 'Крок 3: «Вибрати» — 2 картинки з одного каналу + порада', P0(pick32({ name: NPK(), tour: true, ch: 0, per: [2, 0, 0, 0, 0], sel: [0, 4], card: tcard({ n: 3, title: t('tr.s3T'), text: T('tr.s3c'), list: L3(['todo', UK() ? '(2 з 3)' : '(2 of 3)'], 'todo', 'ok'), tip: 'tr.s3tip', dock: true, btn: t('pick.done') }) })))}
    ${c('32e2', 'Крок 3: «Готово» з горизонтальною — плитку підсвічено', P0(pick32({ name: NPK(), tour: true, ch: 1, per: [2, 2, 0, 0, 0], sel: [0, 2], land: [2, 7], bad: [2], card: tcard({ n: 3, title: t('tr.s3T'), list: L3(['ok'], 'ok', 'bad'), err: T('tr.e.pickLand', { n: 1 }), dock: true, btn: t('pick.done') }) })))}
    ${c('32e3', 'Крок 3: усе як треба (вертикальні, 2 канали)', P0(pick32({ name: NPK(), tour: true, ch: 1, or: 'port', per: [2, 2, 0, 0, 0], sel: [0, 3], card: tcard({ n: 3, title: t('tr.s3T'), list: L3(['ok'], 'ok', 'ok'), dock: true, col: true, btn: t('pick.done') }) })))}
    ${c('32f', 'Крок 4: сторінка «Вибраних» — «Спосіб установки»', P0(mix32({ mix: 'pick', fit: 'fill' }), { over: hole('fitrow') + tcard({ n: 4, title: t('tr.s4T'), text: T('tr.s4a'), pos: 'below' }) }))}
    ${c('32f2', 'Крок 4: аркуш — підсвічено «Вписати»', P0(mix32({ mix: 'pick', fit: 'fill' }), { over: fitSheet32('fill') + hole('fitseg') + tcard({ n: 4, title: t('tr.s4T'), text: T('tr.s4b'), pos: 'above' }) }))}
    ${c('32g', 'Крок 5: «Налаштувати» головний', P0(tourWall({}), { over: hole('setH') + tcard({ n: 5, title: t('tr.s5T'), text: T('tr.s5b'), pos: 'below' }) }))}
    ${c('32g2', 'Крок 5: блокування — інтервал як на головному', P0(tourWall({}), { over: change32({ which: 'lock', tour: true, ord: 'new', int: '60', badSec: 'int', sc: 150, card: tcard({ n: 5, title: t('tr.s5T'), list: [['tr.c.what', 'ok'], ['tr.c.one', 'ok'], ['tr.c.ord', 'ok'], ['tr.c.int', 'bad']], err: T('tr.e.sameInt', { every: ev(60) }), dock: true, btn: t('chg.done') }) }) }))}
    ${c('32h', 'Фінал: панель і шестерня з’явились', P0(wall32({ set: true }), { over: `<div class="pdlg"><div class="dlg-c tintro"><span class="tdone">${I('circleCheck')}</span><h1 class="h1">${T('tr.s6T')}</h1><p class="lead">${T('tr.s6b')}</p><button class="btn primary block" style="margin-top:20px">${T('tour.done')}</button></div></div>` }))}
  </div>
  <h2 class="group" style="font-size:16px">«Нова добірка → Що брати», «Вибрати», підказки слів (Е4)</h2>
  <div class="grid">
    ${c('32k', '«Нова добірка»: Нові / За словом / Вибрати', P0(mixes32({}), { over: newSheet32({ take: 'new' }) }))}
    ${c('32k2', '«Вибрати»: без автооновлення', P0(mixes32({}), { over: newSheet32({ take: 'pick' }) }))}
    ${c('32l', 'Правило «За словом»: підказки з індексу каналів', P0(rule32({ take: 'word', scroll: 0 })))}
    ${c('32l2', 'Слова ще збираються (індекс порожній)', P0(rule32({ take: 'word', words: 'wait' })))}
    ${c('32l3', 'Немає підписів у каналах правила', P0(rule32({ take: 'word', words: 'none' })))}
    ${c('32l4', '«Окремо для каналу» → «За словом»: підказки цього каналу', P0(rule32({ take: 'word', scroll: 520 }), { kbd: 'text', over: perSheet32({}) }))}
    ${c('32m', '«Вибрати»: перший канал, вибрано 2', P0(pick32({ name: UK() ? 'Море' : 'Sea', ch: 0, per: [2, 0, 0, 0, 0], sel: [0, 4] })))}
    ${both32('32m2', '«Вибрати»: інший канал, «Вертикальні», 5 з 2 каналів', { name: UK() ? 'Море' : 'Sea', ch: 2, or: 'port', per: [2, 0, 3, 0, 0], sel: [0, 3, 5] })}
    ${c('32m3', '«Вибрати» з 0 — буде порожня', P0(pick32({ name: UK() ? 'Море' : 'Sea', ch: 0, tour: false })))}
    ${c('32m4', '× з вибраними — «Не створювати добірку?»', P0(pick32({ name: UK() ? 'Море' : 'Sea', ch: 0, per: [2, 0, 3, 0, 0], sel: [0, 4] }), { over: dlg4(T('new.discardT'), T('pick.discardB'), T('new.discardKeep'), T('new.discardOk'), true) }))}
  </div>
  <h2 class="group" style="font-size:16px">Смуга фільтрів, панель вибору, індекс (Е5, Е2)</h2>
  <div class="grid">
    ${c('32n', 'Канал: «Колір ▾ | Орієнтація ▾ | Альбоми/Кожна» + індексую', P0(chan32({ idx: true })))}
    ${c('32n-412', 'Канал — 412 dp', P0(chan32({ idx: true }), { wide: true }))}
    ${c('32n2', 'Меню «Орієнтація»', P0(chan32({}), { over: oriMenu('all') }))}
    ${c('32n3', '«Вертикальні» + «Кожна окремо»', P0(chan32({ or: 'port', alb: false })))}
    ${c('32n4', 'Сторінка добірки: «Колір ▾ | Орієнтація ▾», без альбомів', P0(mix32({ mix: 'bw', or: 'port' })))}
    ${c('32p', 'Панель вибору: шапка на тлі сторінки, число акцентом', P0(chan32({ sel: [0, 4, 6, 11] })))}
    ${c('32p-412', 'Панель вибору — 412 dp', P0(chan32({ sel: [0, 4, 6, 11] }), { wide: true }))}
    ${c('32q', 'Канали: один індексується, два в черзі', P0(chans32({ idx: true })))}
    ${c('32q2', 'Сітка: межа індексу, далі — з Telegram', P0(chan32({ end: true })))}
  </div>
  <h2 class="group" style="font-size:16px">Без вбудованих добірок (Е4)</h2>
  <div class="grid">
    ${c('32r', '«Добірки» порожньо', P0(mixes32empty({})))}
    ${c('32r2', '«Шпалери» без добірок (тур пропущено)', P0(wall32({ noMix: true })))}
    ${c('32r3', '«Налаштувати» екран без добірок', P0(wall32({ noMix: true }), { over: change32({ which: 'home', noMix: true }) }))}
  </div>
  <h2 class="group" style="font-size:16px">Налаштування: тур, «Почати з нуля», місце (Е6, Е9)</h2>
  <div class="grid">
    ${c('32s', 'Налаштування: «Місце на телефоні» (Е9)', P0(gs32({ scroll: 250 })))}
    ${c('32s1', 'Сповіщення і «Пройти тур знову»', P0(gs32({ scroll: 700 })))}
    ${c('32s2', '«Пройти тур знову?»', P0(gs32({ scroll: 700 }), { over: dlg4(T('gs.tourT'), T('gs.tourB'), T('set.cancel'), T('tr.start')) }))}
    ${c('32s2b', 'Тур недоступний: добірок 19', P0(gs32({ scroll: 700, tourFull: true })))}
    ${c('32s3', '«Діагностика»: «Почати з нуля»', P0(gs32({ scroll: 1010, diag: true })))}
    ${c('32s4', '«Почати з нуля?»', P0(gs32({ scroll: 1010, diag: true }), { over: dlg4(T('gs.resetT'), T('gs.resetB'), T('set.cancel'), T('gs.reset'), true) }))}
    ${c('32s5', '«Очистити кеш?» (Е9)', P0(gs32({ scroll: 250 }), { over: dlg4(T('gs.clearT'), T('gs.clearB', { size: UK() ? '1,1 ГБ' : '1.1 GB' }), T('set.cancel'), T('gs.clearOk')) }))}
  </div>
  <h2 class="group" style="font-size:16px">Сповіщення (Д12, Е8)</h2>
  <div class="grid">
    ${c('32t', 'Пропозиція на «Шпалерах» після туру', P0(wall32({ set: true, offer: true })))}
    ${c('32t2', 'Налаштування: вимкнено в Android', P0(gs32({ scroll: 700, ntOff: true })))}
    ${c('32t3', 'Шторка: «Нові шпалери» і «Нова версія»', P0(shade32(), {}))}
  </div>`;
}
const both32 = (id, cap, o) => cell(`<b>${id}</b> ${cap}`, ph(pick32(o))) + cell(`<b>${id}-412</b> ${cap} — 412 dp`, ph(pick32(o), { wide: true }));

/* ---------- стилі групи 32 ---------- */
document.head.insertAdjacentHTML('beforeend', `<style>
.fl .flsc{display:flex;flex-direction:column;justify-content:center;padding:16px 24px}
.flw{display:flex;flex-direction:column;align-items:center;text-align:center}
.flw .fl1{margin-top:20px}
.flw .fl2{margin:8px 0 24px;font-size:14px;line-height:20px}
.fll{align-self:stretch;background:var(--surface);border:1px solid var(--border);border-radius:16px;padding:4px 14px;text-align:left}
.flr{display:flex;align-items:center;gap:12px;min-height:52px;font-size:14px;line-height:20px;font-weight:500}
.flr+.flr{border-top:1px solid var(--border)}
.flr .av{width:32px;height:32px;border-radius:50%;flex:none;overflow:hidden}
.flr .av.ph{background:var(--accent-soft);display:grid;place-items:center;font-size:14px}
.fls{display:inline-flex;gap:4px;align-items:center;font-size:12px;line-height:16px;font-weight:400;color:var(--muted)}
.fls.done{color:var(--text)}.fls.done svg{color:var(--accent)}
.flb{align-self:stretch;margin-top:16px}
.flb,.stc .bar{height:4px;border-radius:2px;background:var(--border);overflow:hidden}
.flb i,.stc .bar i{display:block;height:100%;background:var(--accent);border-radius:2px}
.flf{margin:8px 0 0}
.flic{width:72px;height:72px;border-radius:50%;background:var(--surface-2);display:grid;place-items:center;color:var(--muted)}
.flic svg{width:32px;height:32px}
.flic.bad{background:var(--danger-soft);color:var(--danger)}
.flfoot{flex:none;padding:12px 16px 8px;display:flex;flex-direction:column;gap:4px}
.btn.block{width:100%}
.btn.ghost.muted{color:var(--muted)}
/* картка туру */
.tcard{background:var(--surface);border-radius:16px;box-shadow:var(--shadow);padding:6px 12px 14px 16px}
[data-theme="dark"] .tcard{border:1px solid var(--border-strong)}
.ttip.t32{padding:6px 12px 14px 16px}
.tch{display:flex;align-items:center;gap:10px;min-height:44px}
.tcn{font-size:12px;line-height:16px;font-weight:500;color:var(--muted)}
.tdots{display:flex;gap:4px}.tdots i{width:6px;height:6px;border-radius:3px;background:var(--border-strong)}
.tdots i.d{background:var(--accent);opacity:.45}.tdots i.on{background:var(--accent);width:16px}
.btn.ghost.tsk{color:var(--muted);padding:0 8px;margin-right:-4px;font-size:13px}
.tct{font-size:16px;line-height:22px;font-weight:600;display:flex;align-items:center;gap:8px;padding-right:4px}
.tct.sm{font-size:14px;line-height:20px}
.tcard.bad .tct{color:var(--danger)}
.tct .tcol{margin:-10px -8px -10px auto;color:var(--muted)}
.ttx{margin:4px 4px 0 0;font-size:14px;line-height:20px}
.tlist{list-style:none;margin:8px 0 0;padding:0;display:grid;grid-template-columns:1fr 1fr;gap:4px 12px}
.tlist li{display:flex;gap:6px;align-items:flex-start;font-size:13px;line-height:18px;color:var(--muted)}
.tlist li svg{flex:none;margin-top:1px}
.tlist li.ok{color:var(--text)}.tlist li.ok svg{color:var(--accent)}
.tlist li.bad{color:var(--danger);font-weight:500}
.tlist em{font-style:normal;color:var(--muted)}
.terr{display:flex;gap:6px;align-items:flex-start;margin:10px 0 0;padding:8px 10px;border-radius:10px;background:var(--danger-soft);color:var(--danger);font-size:13px;line-height:18px;font-weight:500}
.terr svg,.ttipline svg,.tok svg{flex:none;margin-top:1px}
.ttipline,.tok{display:flex;gap:6px;align-items:flex-start;margin:8px 0 0;font-size:12px;line-height:16px;color:var(--muted)}
.tok{color:var(--text);font-weight:500}.tok svg{color:var(--accent)}
.tbtns{justify-content:flex-end;margin-top:12px}
.tcard.tdock{margin:0 8px 8px;flex:none;position:relative;z-index:2}
.tcard.tdock.col{padding:6px 4px 6px 14px}
.tcrow{display:flex;align-items:center;gap:12px;min-height:48px}
.tcrow .tdots{flex-direction:column;gap:2px}.tcrow .tdots i{width:4px;height:4px}.tcrow .tdots i.on{height:10px;width:4px}
.tcs{font-size:12px;line-height:16px;color:var(--muted)}
.btn.tgt{box-shadow:0 0 0 2px var(--bg),0 0 0 4px var(--accent)}
.badsec>.label{color:var(--danger)}
.badsec .colgrid,.badsec>.segs{border-radius:12px;box-shadow:0 0 0 2px var(--danger);outline-offset:4px}
.badsec .colgrid{padding:2px 6px}
.sub.badsec>.label{color:var(--danger)}
.sub.badsec .segs{box-shadow:0 0 0 2px var(--danger)}
.tile.bad::after{content:"";position:absolute;inset:0;border-radius:6px;box-shadow:inset 0 0 0 3px var(--danger)}
.tintro{text-align:left}
.tintro .wl{margin-top:16px;gap:10px}
.tdone{display:grid;place-items:center;width:56px;height:56px;border-radius:50%;background:var(--accent-soft);color:var(--accent);margin-bottom:12px}
.tdone svg{width:32px;height:32px}
.dlg-c .row.col2{flex-direction:column-reverse;align-items:stretch;gap:8px}
/* «Нова добірка» */
.tdim{position:absolute;inset:0;z-index:9;background:rgba(10,9,8,.66)}
.psheet .tcard.tdock{margin:12px 0 0;box-shadow:none;border:1px solid var(--border-strong)}
.r14sh .kind{padding:10px 12px;margin-top:8px}
.r14sh .kind .s{display:block}
.nauto{border-top:0;margin-top:4px;min-height:52px}
.nauto .txt .s{font-size:12px;line-height:16px;color:var(--muted);margin-top:2px}
/* правило */
.perr .av{width:32px;height:32px;border-radius:50%;flex:none;overflow:hidden}
.perr .av.ph{background:var(--accent-soft);display:grid;place-items:center}
.perr .v.off{color:var(--text);font-weight:500}
.perw{margin:0 0 4px 32px}
.perw .sugg{margin:4px -16px 0 -48px;padding-left:48px}
/* «Вибрати» */
.pstrip{overflow:hidden;margin:0 -16px 8px;padding:4px 16px}
.pstrip .pin{display:flex;gap:8px}
.pch{flex:none;display:inline-flex;align-items:center;gap:6px;min-height:40px;padding:0 10px 0 4px;border-radius:20px;border:1px solid var(--border);background:var(--surface);font-size:13px;font-weight:500;margin:2px 0}
.pch .av{width:28px;height:28px;border-radius:50%;flex:none;overflow:hidden}
.pch.on{background:var(--accent-soft);border-color:var(--accent);box-shadow:inset 0 0 0 1px var(--accent)}
.pcn{min-width:20px;height:20px;border-radius:10px;background:var(--accent);color:var(--on-accent);font-size:12px;line-height:20px;text-align:center;padding:0 5px;font-weight:600}
.fcnt b{font-weight:600;color:var(--text)}
/* смуга фільтрів */
.cfbar.f32{align-items:center;gap:8px}
.f32 .fsc{flex:1;min-width:0;display:flex;gap:8px;overflow:hidden}
.f32 .fchip.col{padding:0 8px 0 12px}
.vseg{display:inline-flex;border:1px solid var(--border-strong);border-radius:18px;overflow:hidden;flex:none;height:36px;margin:4px 0}
.vseg span{width:44px;display:grid;place-items:center;color:var(--muted)}
.vseg span+span{border-left:1px solid var(--border)}
.vseg span.on{background:var(--accent-soft);color:var(--accent)}
.albb{position:absolute;left:4px;top:4px;height:22px;border-radius:11px;padding:0 6px 0 4px;background:rgba(20,18,16,.72);color:#fff;display:inline-flex;gap:2px;align-items:center;font-size:11px;font-weight:600}
.albb svg{width:14px;height:14px}
.pmenu.r14m.omenu{top:calc(var(--sb) + 150px);left:112px;right:auto;width:220px}
.omenu .mi.on{color:var(--accent);font-weight:600}
/* сторінка каналу */
.chsub3{display:flex;flex-wrap:wrap;gap:2px 12px;align-items:center;font-size:13px;line-height:18px;color:var(--muted);margin:0 0 4px}
.chsub3 .im{display:inline-flex;gap:4px;align-items:center;color:var(--text)}.chsub3 .im svg{color:var(--accent)}
.chsub3 .im b{font-weight:600}
.chsub3 .ix,.chr .s.ix{flex-basis:100%;display:flex;gap:4px;align-items:center;font-size:12px;line-height:16px;color:var(--muted)}
.chr .s.ix.q svg{color:var(--muted)}
.selbar2{background:var(--bg);border-bottom:1px solid var(--border)}
.selbar2 .ttl b.acc{color:var(--accent)}
.idxend{grid-column:1/-1;display:flex;align-items:center;gap:10px;min-height:40px;font-size:12px;line-height:16px;color:var(--muted)}
.idxend::before,.idxend::after{content:"";flex:1;height:1px;background:var(--border-strong)}
.tile.sk{background:var(--surface-2)}
/* порожні */
.nomix{background:var(--surface-2);border-radius:12px;padding:12px}
/* налаштування */
.stc{background:var(--surface);border:1px solid var(--border);border-radius:12px;padding:6px 16px 4px}
.str{display:flex;align-items:center;gap:12px;min-height:44px;font-size:14px}
.str .v{font-size:13px;color:var(--muted)}
.stc .bar{margin:-6px 0 6px}
.gsl .ln.dis{opacity:.5}
.gsl .ln.tall{min-height:64px;padding-top:8px;padding-bottom:8px}
.tgl-row.dis .tgl{opacity:.4}
.small.wn{color:var(--warn)}
/* сповіщення */
.ntoffer{background:var(--surface);border:1px solid var(--border);border-radius:16px;padding:12px 16px 16px;margin-bottom:12px}
.nth{display:flex;align-items:center;gap:10px;font-size:16px;line-height:22px;font-weight:600;min-height:32px}
.nth svg{color:var(--accent)}
.ntoffer .lead{margin:4px 0 12px;font-size:14px;line-height:20px}
.ntoffer .row{justify-content:flex-end}
.pg.shade{background:color-mix(in srgb,var(--bg) 70%,#000);padding:calc(var(--sb) + 8px) 12px 0;display:flex;flex-direction:column;gap:8px}
.shq{display:flex;gap:12px;justify-content:center;margin:8px 0 8px}
.shq span{width:56px;height:56px;border-radius:18px;background:var(--surface);display:grid;place-items:center;color:var(--muted)}
.ntn{background:var(--surface);border-radius:20px;padding:12px 14px}
.ntt{display:flex;gap:6px;align-items:center;font-size:12px;line-height:16px;color:var(--muted)}
.ntt>span:first-of-type{color:var(--text);font-weight:500}
.ntb{display:flex;gap:12px;align-items:flex-start;margin-top:6px}
.ntb .t{font-weight:600;font-size:14px;line-height:20px}.ntb .s{font-size:14px;line-height:20px;color:var(--muted)}
.nti{width:40px;height:40px;border-radius:8px;flex:none}
</style>`);
