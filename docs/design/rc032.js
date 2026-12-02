/* 0.3.2: тур «що це й навіщо» з карткою над аркушами й формами, перше завантаження з реальним прогресом, банер фонового
   докачування, стан «Готую першу картинку…», перемикач «Альбоми / Кожна» і значок «не скачано». Група 33 у prototype.html.
   Специфікація — HANDOFF розд. 18. Тексти — strings.js (блок «0.3.2» + змінені tr.*, fl.*). Бере функції rc031.js
   (tcard, hole, firstRun-стилі, wall32, chans32, addSheet32, newSheet32, rule32, pick32, change32, fitSheet32, mix32,
   chan32, fbar32, grid32, CH32, MIX32, NBW, NPK, TB) і rc14.js / prototype.html (ph, sheetW, tabPage32, I, T, t, esc, pic, av40, ev, cell). */

/* ---------- картка туру 0.3.2: «що це й навіщо» → що натиснути ---------- */
/* o: n, title, why, act, list, err, btn, next, wait {n,total}, top (вгорі екрана), col (згорнута), pos (above/below — плаваюча) */
function tcard33(o = {}) {
  const why = o.why ? `<p class="twhy">${o.why}</p>` : '';
  const act = o.act ? `<p class="ttx tact">${o.act}</p>` : '';
  const wait = o.wait ? `<div class="twait">${I('loader', 'spin i16')}<span class="tbar"><i style="width:${Math.round(o.wait.n / o.wait.total * 100)}%"></i></span></div>` : '';
  /* згорнута (лише поки відкрита клавіатура): назва кроку, «Крок n з 6», chevron-up */
  if (o.col) return `<div class="tcard t33top ttip col" data-pos="top" role="region" aria-label="${esc(o.title)}"><div class="tcrow"><div class="grow"><div class="tct sm">${esc(o.title)}</div><div class="tcs">${T('tr.step', { n: o.n, total: TB })}</div></div><span class="btn icon" aria-label="${T('tr.expand')}">${I('chevU')}</span></div></div>`;
  let h = tcard({ n: o.n, title: o.title, list: o.list, err: o.err, btn: o.btn, next: o.next, dock: !!o.list && !o.top, pos: o.top ? 'top' : o.pos, extra: why + act + wait });
  if (o.top) h = h.replace(/class="tcard( tdock)?( ttip t32)?/, 'class="tcard t33top ttip');
  return h;
}
/* форма на всю сторінку (правило, «Вибрати»): картка — перший рядок сторінки, сторінка нижче */
const topDock = (pg, card) => pg.replace('<div class="pg r14">', `<div class="pg r14">${card.replace('t33top ttip', 't33dock').replace(' data-pos="top"', '')}`);
/* аркуш під карткою: верх аркуша = низ картки + 8 (рахує layout33) */
const under = sheet => sheet.replace(/class="psheet r14sh([^"]*)"/, 'class="psheet r14sh$1 s33under"');

/* ---------- 1. Перше завантаження з прогресом (33a, 33a2, 33a3) ---------- */
function firstRun33(o = {}) {
  const chs = CH32().slice(0, 4);
  const P = [50, 50, 31, 0];
  const row = (c, i) => {
    const n = P[i], st = n >= 50 ? 'done' : n > 0 ? 'now' : 'wait';
    const right = st === 'done' ? `${I('check', 'i16')}<span>${T('fl.chDone')}</span>` : st === 'now' ? `<span class="tn">${T('fl.chProg', { n, total: 50 })}</span>` : `<span>${T('fl.chWait')}</span>`;
    const bar = st === 'now' ? `<span class="flcb"><i style="width:${n * 2}%"></i></span>` : '';
    return `<div class="flr f33">${av40(c)}<span class="grow"><span class="nm">@${c.u}</span>${bar}</span><span class="fls ${st}">${right}</span></div>`;
  };
  const done = P.reduce((a, b) => a + b, 0);
  const sz = UK() ? `${Math.round(done * 1.1)} МБ` : `${Math.round(done * 1.1)} MB`;
  const space = o.space ? `<p class="flwarn">${I('warn', 'i16')}<span>${T('fl.space', { free: UK() ? '180 МБ' : '180 MB', need: UK() ? '500 МБ' : '500 MB' })}</span></p>` : '';
  const body = `<div class="flw">${logo(56)}<h1 class="h1 fl1">${T('fl.title')}</h1><p class="lead fl2">${T('fl.body')}</p>
    ${space}<div class="fll">${chs.map(row).join('')}</div>
    <div class="bar flb"><i style="width:${Math.round(done / 2)}%"></i></div><p class="small flf tn">${T('fl.total', { k: 2, m: 4, size: sz })}</p>
    <p class="small flf">${T('fl.next')}</p></div>`;
  const foot = o.err ? `<div class="flfoot"><button class="btn primary block">${I('refresh', 'i16')}${T('login.retry')}</button><button class="btn ghost block muted">${T('set.logout')}</button></div>` : '';
  return ph(`<div class="pg r14 fl"><div class="r14s flsc">${body}</div>${foot}<div style="height:var(--nb);flex:none"></div></div>`, o);
}

/* ---------- 2. Банер фонового докачування (33h–33h3) ---------- */
/* o.st: run | wifi | flood | space; o.compact — для «Каналів»/«Добірок» */
function dlBanner(o = {}) {
  const st = o.st || 'run';
  if (st === 'space') return `<div class="hb"><div class="dlb warn" role="status">${I('warn')}<div class="grow"><span class="t">${T('dl.space')}</span></div>${I('right', 'i16')}</div></div>`;
  const icon = st === 'wifi' ? I('wifi') : st === 'flood' ? I('hourglass') : I('download');
  const line2 = st === 'wifi' ? T('dl.wifi') : st === 'flood' ? T('dl.flood', { time: '14:42' }) : T('dl.prog', { n: 212, total: 1250, channel: 'interfacexforge' });
  const pct = Math.round(212 / 1250 * 100);
  return `<div class="hb"><div class="dlb${st === 'run' ? '' : ' paused'}" role="status" aria-label="${T('dl.name', { n: 212, total: 1250 })}">${icon}<div class="grow"><span class="t">${T('dl.title')}</span><span class="s tn">${line2}</span><span class="tbar"><i style="width:${pct}%"></i></span></div><span class="btn icon" aria-label="${T('dl.hide')}">${I('x', 'i16')}</span></div></div>`;
}
function wall33(o = {}) {
  const pg = wall32({ set: true, ...o });
  return pg.replace('<div class="r14s">', `<div class="r14s">${dlBanner(o)}`);
}
function chans33(o = {}) {
  const pg = chans32({ ...o });
  return pg.replace('<div class="r14s">', `<div class="r14s">${dlBanner(o)}`);
}

/* ---------- 3. Сторінка добірки: «докачую N з M…», значки по центру (33i) ---------- */
function mix33(o = {}) {
  const m = MIX32().find(x => x.k === 'bw');
  let pg = mix32({ mix: 'bw' });
  const cnt = `<span>${esc(plN('mix.count', 184))} · </span><span class="mdl">${o.queue ? '' : I('loader', 'spin i16')}<span class="tn">${T(o.queue ? 'mix.dlQueue' : 'mix.dlNow', { n: o.queue ? 73 : 111, total: 184 })}</span></span>`;
  pg = pg.replace(/<div class="mcount"><span>[^<]*<\/span>/, `<div class="mcount">${cnt}`);
  /* значок «не скачано» на 5 плитках з 15 */
  let i = 0;
  pg = pg.replace(/<div class="tile([^"]*)" style="([^"]*)"><\/div>/g, (all, cls, st) => {
    const nd = [3, 5, 8, 11, 14].includes(i++);
    return `<div class="tile${cls}" style="${st}">${nd ? `<span class="nd" title="${T('tile.notDl')}">${I('download')}</span>` : ''}</div>`;
  });
  return pg;
}
/* рядок каналу «Готую перші картинки» (33i2) */
function chans33prep() {
  return chans32({ noGear: false }).replace(/(<span class="un">@vizualhub<\/span><\/span>)/, `$1<span class="s ix">${I('loader', 'spin i16')}<span>${T('ch.prep', { n: 18, total: 50 })}</span></span>`);
}

/* ---------- 4. Картка екрана «Готую першу картинку…» (33k) ---------- */
function prepCard(k) {
  const m = MIX32().find(x => x.k === (k === 'home' ? 'pick' : 'bw'));
  const head = `<div class="sch">${I(k === 'home' ? 'smart' : 'lock')}<span class="grow">${T(k === 'home' ? 'scr.home' : 'scr.lock')}</span><span class="btn ghost">${T('scr.change')}</span></div>`;
  const prev = `<div class="sp prep33" style="width:96px;height:171px">${I('loader', 'spin i16')}<span>${T('scr.prep')}</span></div>`;
  const right = `<div class="t clamp2">${esc(m.name)}</div><div class="s">${I('clock', 'i16')}<span><span class="nw">${esc(ev(k === 'home' ? 60 : 180))} ·</span> <span class="nw">${T(k === 'home' ? 'ord.randomS' : 'ord.newS')}</span></span></div><div class="nx" aria-hidden="true"><span class="s">${T('scr.upNext')}</span>${m.imgs.map(i => `<i style="${pic(i)}${m.bw ? ';filter:grayscale(1)' : ''}"></i>`).join('')}</div>`;
  return `<div class="scard">${head}<div class="scb">${prev}<div class="grow">${right}</div></div></div>`;
}
const wall33prep = () => tabPage32('wall', prepCard('home') + prepCard('lock'), {});

/* ---------- 5. Деталі: перемикач «Альбоми / Кожна» і значок «не скачано» (33j) ---------- */
function spec33() {
  const sw = (dark, bad) => `<div class="spx${dark ? ' dk' : ''}"><span class="vseg33${bad ? ' old' : ''}"><span class="on">${I('album')}</span><i></i><span>${I('grid4')}</span></span></div>`;
  const nd = bad => `<div class="spx"><span class="ndz${bad ? ' old' : ''}">${I('download')}</span></div>`;
  const note = s => `<p class="spn">${s}</p>`;
  return `<div class="spec33">
    <div class="sph">${UK() ? 'Перемикач «Альбоми / Кожна» · ×3' : 'Albums / Each toggle · ×3'}</div>
    <div class="spr">${sw(false, true)}${note(UK() ? 'Було: радіус 18 при висоті 38, заливка сегмента квадратна й налазить на обвідку, лінія не доходить до рамки' : 'Before: radius 18 at height 38, square segment fill over the stroke, the divider stops short')}</div>
    <div class="spr">${sw(false)}${sw(true)}${note(UK() ? 'Стало: рамка 36 (разом з обвідкою 1), радіус 18 = висота/2; сегменти 44×34 усередині обвідки з радіусом лише зовнішніх кутів 17,0,0,17 / 0,17,17,0; лінія 1×34 Border на всю внутрішню висоту' : 'After: frame 36 incl. 1 stroke, radius 18 = height/2; segments 44×34 inside the stroke, outer corners only 17,0,0,17 / 0,17,17,0; divider 1×34 Border, full inner height')}</div>
    <div class="sph">${UK() ? 'Значок «не скачано» · ×3' : '“Not downloaded” badge · ×3'}</div>
    <div class="spr">${nd(true)}${nd(false)}${note(UK() ? 'Коло 18, #000 62 %; іконка download 12 білим по центру (HorizontalAlignment/VerticalAlignment = Center), відступ 6 від правого й нижнього краю плитки' : 'Circle 18, #000 62 %; download icon 12 white, centred (Horizontal/VerticalAlignment = Center), 6 from the tile’s right and bottom edges')}</div>
  </div>`;
}

/* ---------- група 33 ---------- */
function g33() {
  icons32();
  const c = (id, cap, html) => cell(`<b>${id}</b> ${cap}`, html);
  const P0 = (pg, o = {}) => ph(pg, o);
  const tw = (o = {}) => wall32({ noGear: true, ...o });
  const L2 = (bad, done = []) => ['tr.c.allCh', 'tr.c.n5', 'tr.c.port', 'tr.c.bw', 'tr.c.skip1'].map(k => [k, bad === k ? 'bad' : done.includes(k) ? 'ok' : 'todo']);
  const card2 = (o = {}) => tcard33({ n: 2, title: t('tr.s2T'), act: T('tr.s2d', { button: t('new.create') }), list: L2(o.bad, o.done), btn: t('new.create'), top: true, ...o });
  const L3 = (s3, s2, sp) => [['tr.c.pick3', s3[0], s3[1]], ['tr.c.pick2', s2], ['tr.c.pickPort', sp]];
  const every = ev(180);
  return `
  <h2 class="group">33. 0.3.2: тур «що це й навіщо», картка над аркушами, перше завантаження з прогресом, фонове докачування</h2>
  <p class="group-note">Розділ 18 HANDOFF. Лише Android. Картка туру над аркушем чи формою стоїть угорі екрана, одразу розгорнута, і не закриває жодного елемента аркуша: аркуш (чи сторінка форми) починається під нею. Кожен крок відкривається поясненням (сірим), далі — що натиснути.</p>
  <h2 class="group" style="font-size:16px">Перше завантаження (п. 1, 34)</h2>
  <div class="grid">
    ${c('33a', 'По 50 з кожного каналу: прогрес каналів і загальний', firstRun33({}))}
    ${c('33a2', 'Мало місця: попередження, завантаження йде', firstRun33({ space: true }))}
  </div>
  <h2 class="group" style="font-size:16px">Тур: пояснення, картка вгорі (пп. 4–21)</h2>
  <div class="grid">
    ${c('33b', 'Крок 1: «що це й навіщо» + що натиснути', P0(tw({}), { over: hole('chans') + tcard33({ n: 1, title: t('tr.s1T'), why: T('tr.s1W'), act: T('tr.s1a'), pos: 'above' }) }))}
    ${c('33b2', 'Крок 1: аркуш з клавіатурою — картка над ним', P0(chans32({ four: true, noGear: true }), { kbd: 'text', over: addSheet32('vizualhub', 'ok') + tcard33({ n: 1, title: t('tr.s1T'), act: T('tr.s1c'), top: true }) }))}
    ${c('33b3', 'Крок 1: перші 50 з @vizualhub, «Далі» ще немає', P0(chans32({ noGear: true }), { over: hole('none') + tcard33({ n: 1, title: t('tr.s1T'), act: T('tr.s1Wait', { n: 31, total: 50 }), wait: { n: 31, total: 50 }, pos: 'above' }).replace('class="tcard ttip t32"', 'class="tcard ttip t32" style="top:auto;bottom:calc(var(--nb) + 80px)"') }))}
    ${c('33b4', 'Крок 2: пояснення, що таке добірка', P0(tw({}), { over: hole('mixes') + tcard33({ n: 2, title: t('tr.s2T'), why: T('tr.s2W'), act: T('tr.s2a'), pos: 'above' }) }))}
    ${c('33c', 'Крок 2: аркуш без автофокуса — картка над ним', P0(mixes32empty({ noGear: true }), { over: under(newSheet32({ name: NBW(), take: 'new', tour: true })) + tcard33({ n: 2, title: t('tr.s2T'), act: T('tr.s2c', { button: t('new.next') }), top: true }) }))}
    ${c('33c2', 'Крок 2: клавіатура відкрита — картка в рядок', P0(mixes32empty({ noGear: true }), { kbd: 'text', over: nameSheet33(NBW()) + tcard33({ n: 2, title: t('tr.s2T'), col: true }) }))}
    ${c('33c3', 'Крок 3: «Вибрати» — кнопку названо, як її видно', P0(mixes32({ noGear: true }), { over: under(newSheet32({ name: NPK(), take: 'pick', tour: true })) + tcard33({ n: 3, title: t('tr.s3T'), act: T('tr.s3b', { button: t('new.pickGo') }), top: true }) }))}
    ${c('33d', 'Крок 2: правило — завдання вгорі, розгорнуте; сторінка нижче', P0(topDock(rule32({ name: NBW(), tour: true, count: 5 }), card2({ done: ['tr.c.allCh', 'tr.c.port'] }))))}
    ${c('33d2', 'Крок 2: «Створити» з помилкою', P0(topDock(rule32({ name: NBW(), tour: true, scroll: 330, ruleCols: ['bw', 'blue'], count: 5, badSec: 'bw' }), card2({ bad: 'tr.c.bw', done: ['tr.c.allCh', 'tr.c.n5', 'tr.c.port'], err: T('tr.e.bw') }))))}
    ${c('33e', 'Крок 3: «Вибрати» — завдання вгорі', P0(topDock(pick32({ name: NPK(), tour: true, ch: 0, per: [2, 0, 0, 0, 0], sel: [0, 4] }), tcard33({ n: 3, title: t('tr.s3T'), act: T('tr.s3c'), list: L3(['todo', UK() ? '(2 з 3)' : '(2 of 3)'], 'todo', 'ok'), btn: t('pick.done'), top: true }))))}
    ${c('33f', 'Крок 4: аркуш «Спосіб установки» — картка над аркушем', P0(mix32({ mix: 'pick', fit: 'fill' }), { over: fitSheet32('fill') + hole('fitseg') + tcard33({ n: 4, title: t('tr.s4T'), act: T('tr.s4b'), top: true }) }))}
    ${c('33f2', 'Крок 4: сторінка добірки — пояснення способу', P0(mix32({ mix: 'pick', fit: 'fill' }), { over: hole('fitrow') + tcard33({ n: 4, title: t('tr.s4T'), why: T('tr.s4W'), act: T('tr.s4a', { name: NPK() }), pos: 'below' }) }))}
    ${c('33g', 'Крок 5: головний — навіщо добірка + редакція власника', P0(tw({}), { over: under(change32({ which: 'home', tour: true, ord: 'random', int: '60' })) + tcard33({ n: 5, title: t('tr.s5T'), why: T('tr.s5hW'), act: T('tr.s5c', { name: NPK() }), list: [['tr.c.what', 'ok'], ['tr.c.oneH', 'ok'], ['tr.c.intH', 'ok']], btn: t('chg.done'), top: true }) }))}
    ${c('33g2', 'Крок 5: блокування — {every} інший, ніж на головному', P0(tw({}), { over: under(change32({ which: 'lock', tour: true, ord: 'random', int: '60' })) + tcard33({ n: 5, title: t('tr.s5T'), why: T('tr.s5lW'), act: T('tr.s5e', { name: NBW(), every }), list: [['tr.c.what', 'ok'], ['tr.c.one', 'ok'], ['tr.c.ord', 'todo'], ['tr.c.int', 'todo']], btn: t('chg.done'), top: true }) }))}
  </div>
  <h2 class="group" style="font-size:16px">Фонове докачування (п. 34), сторінка добірки (пп. 28, 29), перша картинка (п. 19)</h2>
  <div class="grid">
    ${c('33h', '«Шпалери»: банер докачування над картками', P0(wall33({})))}
    ${c('33h1', '«Канали»: той самий банер угорі', P0(chans33({})))}
    ${c('33h2', 'Пауза: чекаю на Wi-Fi', P0(wall33({ st: 'wifi' })))}
    ${c('33h3', 'Мало місця: банер-попередження', P0(wall33({ st: 'space' })))}
    ${c('33i', 'Добірка: «докачую N з M…», значки по центру', P0(mix33({})))}
    ${c('33i2', 'Канал готується: перші 50', P0(chans33prep()))}
    ${c('33k', 'Екрани: «Готую першу картинку…»', P0(wall33prep()))}
    ${c('33j', 'Деталі: перемикач і значок (було / стало)', spec33())}
  </div>`;
}
/* аркуш «Нова добірка» з клавіатурою: «Що брати» сховано (як у коді), лише назва й кнопки */
function nameSheet33(name) {
  return sheetW(`<div class="h1">${T('new.title')}</div><div class="sub" style="margin-top:12px"><span class="label">${T('new.name')}</span><div class="input focus"><span class="val">${esc(name)}<span class="caret"></span></span></div></div>
    <div class="row"><button class="btn" disabled>${T('set.cancel')}</button><button class="btn primary">${T('new.next')}</button></div>`, t('new.title'), 'kb');
}

/* аркуш під карткою туру: верх аркуша = низ картки + 8 */
function layout33() {
  document.querySelectorAll('.pf').forEach(pf => {
    const card = pf.querySelector('.t33top'), sh = pf.querySelector('.s33under');
    if (!card || !sh) return;
    const P0 = pf.getBoundingClientRect(), r = card.getBoundingClientRect();
    sh.style.top = (r.bottom - P0.top + 8) + 'px';
  });
}

/* ---------- стилі групи 33 ---------- */
document.head.insertAdjacentHTML('beforeend', `<style>
.tn{font-variant-numeric:tabular-nums}
.twhy{margin:4px 4px 0 0;font-size:14px;line-height:20px;color:var(--muted)}
.ttx.tact{margin-top:8px}
.twhy+.ttx.tact{margin-top:8px}
.tct+.ttx.tact{margin-top:4px}
.twait{display:flex;align-items:center;gap:8px;margin:10px 4px 0 0;color:var(--accent)}
.twait .tbar{flex:1;margin:0;color:var(--muted)}
.tcard.t33top{position:absolute;z-index:10;left:8px;right:8px;top:calc(var(--sb) + 8px)}
.tcard.t33top.col{padding:6px 4px 6px 14px}
.tcard.t33dock{margin:8px 8px 0;flex:none;position:relative;z-index:2;border:1px solid var(--border)}
[data-theme="dark"] .tcard.t33dock{border-color:var(--border-strong)}
.psheet.s33under{top:auto;max-height:none;display:flex;flex-direction:column;overflow:hidden}
.psheet.s33under.tall .shs{flex:1;min-height:0;overflow:hidden}
/* перше завантаження */
.flr.f33 .grow{min-width:0;display:flex;flex-direction:column;gap:4px}
.flr.f33 .nm{overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.flcb{display:block;height:3px;border-radius:2px;background:var(--border);overflow:hidden;margin-right:4px}
.flcb i{display:block;height:100%;background:var(--accent);border-radius:2px}
.flcb.paused i,.flb.paused i{background:var(--muted)}
.flwarn{align-self:stretch;display:flex;gap:6px;align-items:flex-start;text-align:left;margin:0 0 12px;padding:8px 10px;border-radius:10px;background:var(--warn-soft);color:var(--warn);font-size:12px;line-height:16px}.flwarn svg{flex:none;margin-top:0}
/* банер докачування */
.dlb{display:flex;gap:10px;align-items:center;border-radius:12px;background:var(--surface);border:1px solid var(--border);padding:10px 4px 10px 12px;min-height:64px}
.dlb>svg{flex:none;color:var(--accent);width:24px;height:24px}
.dlb .grow{min-width:0;display:flex;flex-direction:column}
.dlb .t{font-size:14px;line-height:20px;font-weight:500}
.dlb .s{font-size:12px;line-height:16px;color:var(--muted);overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.dlb .tbar{margin-top:6px;color:var(--muted)}
.dlb .btn.icon{flex:none;width:44px;height:44px}
.dlb.paused>svg{color:var(--muted)}.dlb.paused .tbar i{background:var(--muted)}
.dlb.warn{background:var(--warn-soft);border-color:transparent;min-height:48px;padding:6px 14px 6px 12px;cursor:pointer}
.dlb.warn>svg{color:var(--warn)}.dlb.warn .t{color:var(--warn)}.dlb.warn>svg:last-child{width:16px;height:16px}
/* сторінка добірки */
.mdl{display:inline-flex;gap:4px;align-items:center}.mdl svg{color:var(--accent)}
.tile .nd{position:absolute;right:6px;bottom:6px;width:18px;height:18px;border-radius:9px;background:rgba(0,0,0,.62);color:#fff;display:grid;place-items:center}
.tile .nd svg{width:12px;height:12px}
/* «Готую першу картинку» */
.sp.prep33{background:var(--surface-2);box-shadow:none;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:8px;padding:8px;color:var(--muted);font-size:12px;line-height:16px;text-align:center}
.sp.prep33 svg{color:var(--accent)}
/* деталі */
.spec33{width:372px;background:var(--bg);border:1px solid var(--border);border-radius:16px;padding:16px;box-sizing:border-box}
.sph{font-weight:600;font-size:14px;margin:8px 0}
.spr{display:flex;gap:12px;align-items:center;flex-wrap:wrap;margin-bottom:12px}
.spn{flex-basis:100%;margin:0;font-size:12px;line-height:16px;color:var(--muted)}
.spx{padding:12px;border-radius:12px;background:#F6F4F0;--a:#A8431A;--as:#F3E2D8;--bd:#E4DFD7;--bs:#CFC8BD;--m:#6E675E}
.spx.dk{background:#191816;--a:#F2915F;--as:#3A2A22;--bd:#34312C;--bs:#4A463F;--m:#A39C92}
.vseg33{display:inline-flex;align-items:stretch;height:108px;border:3px solid var(--bs);border-radius:54px;box-sizing:border-box;overflow:hidden}
.vseg33>span{width:132px;display:grid;place-items:center;color:var(--m)}
.vseg33>span svg{width:48px;height:48px}
.vseg33>span.on{background:var(--as);color:var(--a);border-radius:51px 0 0 51px}
.vseg33>i{width:3px;background:var(--bd)}
.vseg33.old{border-radius:54px;overflow:visible;position:relative;height:114px}
.vseg33.old>span.on{border-radius:0;margin:-3px 0 -3px -3px}
.vseg33.old>i{margin:12px 0}
.ndz{width:54px;height:54px;border-radius:27px;background:rgba(0,0,0,.62);color:#fff;display:grid;place-items:center}
.ndz svg{width:36px;height:36px}
.ndz.old{place-items:start}
</style>`);
