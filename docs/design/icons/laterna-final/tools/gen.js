// Laterna final icon: technical derivation from the approved JPEG (no redrawing).
// Usage: node gen.js <src.rgb 2048x2048 rgb24> <outDir>
const fs = require('fs'), path = require('path'), cp = require('child_process');
const SRC = process.argv[2], OUT = process.argv[3];
const W = 2048, H = 2048;
const raw = fs.readFileSync(SRC);
const P = (x, y, c) => raw[(y * W + x) * 3 + c];

// ---- 1. Tile geometry (measured): x 229..1818, y 213..1843 (1590 x 1631, not square).
const TX0 = 229, TX1 = 1819, TY0 = 213, TY1 = 1844; // exclusive ends
const TW = TX1 - TX0, TH = TY1 - TY0;
// Square crop of the tile's content: drop (TH-TW) rows of plain background, split top/bottom.
const CUT_TOP = Math.floor((TH - TW) / 2);           // 20
const SX0 = TX0, SY0 = TY0 + CUT_TOP, S = TW;        // square 1590 x 1590 in source coords

// ---- 2. Background model: least-squares cubic in (u,v) per channel on clean bg samples.
function isWhiteish(x, y) { return P(x, y, 0) > 200 && P(x, y, 1) > 200 && P(x, y, 2) > 200; }
// L region generous box (measured from grid): x 470..1580, y 380..1640 -> exclude from fit
const inLbox = (x, y) => x > 440 && x < 1600 && y > 360 && y < 1660;
const samples = [];
for (let y = TY0 + 24; y < TY1 - 24; y += 8) for (let x = TX0 + 24; x < TX1 - 24; x += 8) {
  if (inLbox(x, y)) continue;
  // skip corner zone outside the rounded tile
  let ok = true;
  for (let dy = -3; dy <= 3 && ok; dy++) for (let dx = -3; dx <= 3; dx++) if (isWhiteish(x + dx, y + dy)) { ok = false; break; }
  if (!ok) continue;
  let s = [0, 0, 0];
  for (let dy = -3; dy <= 3; dy++) for (let dx = -3; dx <= 3; dx++) for (let c = 0; c < 3; c++) s[c] += P(x + dx, y + dy, c);
  samples.push([(x - 1024) / 1024, (y - 1024) / 1024, s[0] / 49, s[1] / 49, s[2] / 49]);
}
const terms = (u, v) => [1, u, v, u * u, u * v, v * v, u * u * u, u * u * v, u * v * v, v * v * v];
function solve(A, b) { // normal equations, gaussian elimination
  const n = A[0].length, M = Array.from({ length: n }, () => new Float64Array(n + 1));
  for (let k = 0; k < A.length; k++) { const r = A[k]; for (let i = 0; i < n; i++) { for (let j = 0; j < n; j++) M[i][j] += r[i] * r[j]; M[i][n] += r[i] * b[k]; } }
  for (let i = 0; i < n; i++) { let p = i; for (let r = i + 1; r < n; r++) if (Math.abs(M[r][i]) > Math.abs(M[p][i])) p = r;[M[i], M[p]] = [M[p], M[i]];
    for (let r = 0; r < n; r++) if (r !== i) { const f = M[r][i] / M[i][i]; for (let j = i; j <= n; j++) M[r][j] -= f * M[i][j]; } }
  return Array.from({ length: n }, (_, i) => M[i][n] / M[i][i]);
}
const A = samples.map(s => terms(s[0], s[1]));
const coef = [0, 1, 2].map(c => solve(A, samples.map(s => s[2 + c])));
let maxRes = 0, sumRes = 0;
for (const s of samples) { const t = terms(s[0], s[1]); for (let c = 0; c < 3; c++) { const m = t.reduce((a, v, i) => a + v * coef[c][i], 0); const r = Math.abs(m - s[2 + c]); maxRes = Math.max(maxRes, r); sumRes += r; } }
// bg at source coords, clamped to the tile so the layer extends flat beyond it
function bgAt(x, y) {
  const cx = Math.min(TX1 - 1, Math.max(TX0, x)), cy = Math.min(TY1 - 1, Math.max(TY0, y));
  const t = terms((cx - 1024) / 1024, (cy - 1024) / 1024);
  return [0, 1, 2].map(c => t.reduce((a, v, i) => a + v * coef[c][i], 0));
}
const bgMean = (() => { let s = [0, 0, 0], n = 0; for (let y = SY0; y < SY0 + S; y += 4) for (let x = SX0; x < SX0 + S; x += 4) { const b = bgAt(x, y); for (let c = 0; c < 3; c++) s[c] += b[c]; n++; } return s.map(v => v / n); })();
const hex = a => '#' + a.map(v => Math.round(v).toString(16).padStart(2, '0')).join('').toUpperCase();

// ---- 4. Rounded-tile mask for the square: original corner alpha (unmixed from white), top half from the
// original top rows, bottom half from the original bottom rows (the middle of the sides is straight).
const N = S * S;
const tileMask = new Float32Array(N);
for (let j = 0; j < S; j++) { const sy = j < S / 2 ? TY0 + j : TY1 - (S - j); for (let i = 0; i < S; i++) {
  const sx = TX0 + i, b = bgAt(sx, sy); let a = 0;
  for (let c = 0; c < 3; c++) a += (255 - P(sx, sy, c)) / Math.max(1, 255 - b[c]);
  a /= 3; tileMask[j * S + i] = Math.max(0, Math.min(1, a)); } }
// Only the white margin and its anti-aliased rim (connected to the crop border) may be non-opaque.
{ const out = new Uint8Array(N), st = []; const go = k => { if (!out[k] && tileMask[k] < 0.96) { out[k] = 1; st.push(k); } };
  for (let i = 0; i < S; i++) { go(i); go((S - 1) * S + i); go(i * S); go(i * S + S - 1); }
  while (st.length) { const k = st.pop(), i = k % S, j = (k - i) / S; if (i > 0) go(k - 1); if (i < S - 1) go(k + 1); if (j > 0) go(k - S); if (j < S - 1) go(k + S); }
  for (let k = 0; k < N; k++) if (!out[k]) tileMask[k] = 1; }
// JPEG noise: snap near-opaque to opaque
for (let k = 0; k < N; k++) if (tileMask[k] > 0.96) tileMask[k] = 1; else if (tileMask[k] < 0.03) tileMask[k] = 0;
// corner radius estimate: first opaque pixel along the diagonal
let diag = 0; while (tileMask[diag * S + diag] < 0.5) diag++;

// ---- 3. Separate the L from the background (inside the square crop only).
const fgA = new Float32Array(N), fgR = new Float32Array(N), fgG = new Float32Array(N), fgB = new Float32Array(N);
const bgL = new Float32Array(N * 3);
const dist = new Float32Array(N);
for (let j = 0; j < S; j++) for (let i = 0; i < S; i++) {
  const x = SX0 + i, y = SY0 + j, b = bgAt(x, y), k = j * S + i;
  bgL[k * 3] = b[0]; bgL[k * 3 + 1] = b[1]; bgL[k * 3 + 2] = b[2];
  const d0 = P(x, y, 0) - b[0], d1 = P(x, y, 1) - b[1], d2 = P(x, y, 2) - b[2];
  dist[k] = Math.sqrt(d0 * d0 + d1 * d1 + d2 * d2);
  if (tileMask[k] < 1 || Math.min(i, j, S - 1 - i, S - 1 - j) < 3) dist[k] = 0; // outside the tile = background
}
// Flood the background from the crop border through "close to bg" pixels; the rest is the L (incl. enclosed holes).
const T = 38;
const reach = new Uint8Array(N); const stack = [];
const push = k => { if (!reach[k] && dist[k] < T) { reach[k] = 1; stack.push(k); } };
for (let i = 0; i < S; i++) { push(i); push((S - 1) * S + i); push(i * S); push(i * S + S - 1); }
while (stack.length) { const k = stack.pop(), i = k % S, j = (k - i) / S;
  if (i > 0) push(k - 1); if (i < S - 1) push(k + 1); if (j > 0) push(k - S); if (j < S - 1) push(k + S); }
// distance (chebyshev, in px) from reachable pixel to nearest inside pixel, up to 4
const near = new Uint8Array(N).fill(255);
for (let k = 0; k < N; k++) if (!reach[k]) near[k] = 0;
for (let pass = 1; pass <= 4; pass++) for (let j = 0; j < S; j++) for (let i = 0; i < S; i++) { const k = j * S + i; if (near[k] !== 255) continue;
  for (let dj = -1; dj <= 1; dj++) for (let di = -1; di <= 1; di++) { const ii = i + di, jj = j + dj; if (ii < 0 || jj < 0 || ii >= S || jj >= S) continue; if (near[jj * S + ii] === pass - 1) { near[k] = pass; } } }
let shadowPx = 0, edgePx = 0;
const LB = (() => { let a = [S, S, 0, 0]; for (let j = 0; j < S; j++) for (let i = 0; i < S; i++) if (!reach[j * S + i]) { a[0] = Math.min(a[0], i); a[1] = Math.min(a[1], j); a[2] = Math.max(a[2], i); a[3] = Math.max(a[3], j); } return [a[0] - 80, a[1] - 80, a[2] + 80, a[3] + 80]; })();
for (let j = 0; j < S; j++) for (let i = 0; i < S; i++) {
  const k = j * S + i, x = SX0 + i, y = SY0 + j;
  const p = [P(x, y, 0), P(x, y, 1), P(x, y, 2)], b = [bgL[k * 3], bgL[k * 3 + 1], bgL[k * 3 + 2]];
  if (!reach[k]) { fgA[k] = 1; fgR[k] = p[0]; fgG[k] = p[1]; fgB[k] = p[2]; continue; }
  if (near[k] <= 3) { // anti-aliased rim: project onto (local inside colour - bg)
    let s = [0, 0, 0], n = 0;
    for (let dj = -4; dj <= 4; dj++) for (let di = -4; di <= 4; di++) { const ii = i + di, jj = j + dj; if (ii < 0 || jj < 0 || ii >= S || jj >= S) continue; const kk = jj * S + ii; if (!reach[kk]) { s[0] += P(SX0 + ii, SY0 + jj, 0); s[1] += P(SX0 + ii, SY0 + jj, 1); s[2] += P(SX0 + ii, SY0 + jj, 2); n++; } }
    if (n) { const f = s.map(v => v / n), fd = f.map((v, c) => v - b[c]), pd = p.map((v, c) => v - b[c]);
      const den = fd[0] ** 2 + fd[1] ** 2 + fd[2] ** 2; let a = den > 1 ? (pd[0] * fd[0] + pd[1] * fd[1] + pd[2] * fd[2]) / den : 0; a = Math.max(0, Math.min(1, a));
      if (a > 0.02) { // colour that recomposes exactly to p over b
        const col = p.map((v, c) => Math.max(0, Math.min(255, b[c] + (v - b[c]) / a)));
        fgA[k] = a; fgR[k] = col[0]; fgG[k] = col[1]; fgB[k] = col[2]; edgePx++; continue; }
    }
  }
  // shadow / glow on the background: minimal alpha that recomposes exactly; ignore JPEG noise
  if (dist[k] < 10) continue;
  if (i < LB[0] || i > LB[2] || j < LB[1] || j > LB[3]) continue; // only around the L
  let a = 0; for (let c = 0; c < 3; c++) { const d = p[c] - b[c]; a = Math.max(a, d > 0 ? d / (255 - b[c]) : -d / b[c]); }
  if (a < 0.06) continue;
  a = Math.min(1, a);
  const col = p.map((v, c) => Math.max(0, Math.min(255, b[c] + (v - b[c]) / a)));
  fgA[k] = a; fgR[k] = col[0]; fgG[k] = col[1]; fgB[k] = col[2]; shadowPx++;
}
// recomposition check
let recMax = 0, recSum = 0;
for (let k = 0; k < N; k++) { if (tileMask[k] < 0.999) continue; const i = k % S, j = (k - i) / S; for (let c = 0; c < 3; c++) {
  const f = [fgR, fgG, fgB][c][k], v = fgA[k] * f + (1 - fgA[k]) * bgL[k * 3 + c], e = Math.abs(v - P(SX0 + i, SY0 + j, c)); recSum += e; if (e > recMax) recMax = e; } }
// solid silhouette: inside + rim/shadow with alpha >= .5
const sil = new Float32Array(N); for (let k = 0; k < N; k++) sil[k] = !reach[k] ? 1 : (near[k] <= 3 && fgA[k] >= 0.5 ? 1 : 0);
// ---- 3b. Optional: shorten the horizontal bar of the L (owner's request 01.12). SHORTEN = px in crop space.
// Column warp of the separated L only (bg untouched): ribbons zone compressed fully, the landscape card mildly,
// the corner/stem and the curled tip untouched (tip just moves left). Smooth cosine ramps -> no seams.
const WARP = { d: +(process.env.SHORTEN || 0), z0: 721, z1: 991, z2: 1191, ramp: 34, wl: +(process.env.WL || 0.4), optical: +(process.env.OPTICAL || 0.25) };
let warpInfo = null;
if (WARP.d > 0) {
  const R = 8, U = S * R; // forward map F on a 1/8 px grid
  const sm = t => t <= 0 ? 0 : t >= 1 ? 1 : (1 - Math.cos(Math.PI * t)) / 2;
  const w = u => { if (u < WARP.z0 || u > WARP.z2) return 0; const up = sm((u - WARP.z0) / WARP.ramp), down = sm((WARP.z2 - u) / WARP.ramp), mid = 1 - (1 - WARP.wl) * sm((u - (WARP.z1 - WARP.ramp / 2)) / WARP.ramp); return Math.min(up, down) * mid; };
  let wsum = 0; for (let q = 0; q < U; q++) wsum += w((q + 0.5) / R) / R;
  const k = WARP.d / wsum;
  const F = new Float64Array(U + 1); for (let q = 0; q < U; q++) F[q + 1] = F[q] + (1 - k * w((q + 0.5) / R)) / R;
  const Finv = x => { if (x <= 0) return x; if (x >= F[U]) return S + (x - F[U]); let lo = 0, hi = U; while (hi - lo > 1) { const m = (lo + hi) >> 1; if (F[m] <= x) lo = m; else hi = m; } return (lo + (x - F[lo]) / (F[hi] - F[lo])) / R; };
  const layers = [fgR.map((v, q) => v * fgA[q]), fgG.map((v, q) => v * fgA[q]), fgB.map((v, q) => v * fgA[q]), Float32Array.from(fgA), Float32Array.from(sil)];
  const apply = shift => { const cols = []; for (let x = 0; x < S; x++) { const u0 = Finv(x - shift), u1 = Finv(x + 1 - shift), list = []; for (let u = Math.floor(u0); u < Math.ceil(u1); u++) { if (u < 0 || u >= S) continue; const ww = Math.min(u1, u + 1) - Math.max(u0, u); if (ww > 0) list.push([u, ww / (u1 - u0)]); } cols.push(list); }
    return layers.map(src => { const dst = new Float32Array(N); for (let j = 0; j < S; j++) { const r = j * S; for (let x = 0; x < S; x++) { let v = 0; for (const [u, ww] of cols[x]) v += src[r + u] * ww; dst[r + x] = v; } } return dst; }); };
  const meas = a => { let x0 = S, x1 = 0, cx = 0, m = 0; for (let j = 0; j < S; j++) for (let i = 0; i < S; i++) { const v = a[j * S + i]; if (v > 0.5) { x0 = Math.min(x0, i); x1 = Math.max(x1, i); } cx += v * i; m += v; } return { x0, x1, bc: (x0 + x1 + 1) / 2, cx: cx / m }; };
  const before = meas(sil);
  let out = apply(0); const m1 = meas(out[4]);
  // recentre: bbox centre to the tile centre, then nudge toward the mass centroid rule (optical)
  const shift = (S / 2 - m1.bc) + WARP.optical * (m1.bc - m1.cx);
  out = apply(shift); const m2 = meas(out[4]);
  for (let q = 0; q < N; q++) { const a = Math.min(1, out[3][q]); fgA[q] = a; if (a > 0.0005) { fgR[q] = out[0][q] / a; fgG[q] = out[1][q] / a; fgB[q] = out[2][q] / a; } sil[q] = out[4][q] >= 0.5 ? 1 : 0; }
  const barBefore = before.x1 - 706, barAfter = m2.x1 - (706 + shift);
  warpInfo = { d: WARP.d, k: +k.toFixed(4), ribbonScale: +(1 - k).toFixed(3), landscapeScale: +(1 - k * WARP.wl).toFixed(3), shift: +shift.toFixed(1),
    widthBefore: before.x1 - before.x0 + 1, widthAfter: m2.x1 - m2.x0 + 1, barBefore, barAfter: +barAfter.toFixed(0), barPct: +(100 * (1 - barAfter / barBefore)).toFixed(1), centroidBefore: +before.cx.toFixed(1), bboxCentreAfter: m2.bc, centroidAfter: +m2.cx.toFixed(1) };
}
// L extent and max radius from the crop centre (in crop px)
let lx0 = S, lx1 = 0, ly0 = S, ly1 = 0, rmax = 0;
for (let j = 0; j < S; j++) for (let i = 0; i < S; i++) if (sil[j * S + i]) { lx0 = Math.min(lx0, i); lx1 = Math.max(lx1, i); ly0 = Math.min(ly0, j); ly1 = Math.max(ly1, j);
  rmax = Math.max(rmax, Math.hypot(i + 0.5 - S / 2, j + 0.5 - S / 2)); }
let fx0 = S, fx1 = 0, fy0 = S, fy1 = 0; // full fg incl. faint shadow
for (let j = 0; j < S; j++) for (let i = 0; i < S; i++) if (fgA[j * S + i] > 0.03) { fx0 = Math.min(fx0, i); fx1 = Math.max(fx1, i); fy0 = Math.min(fy0, j); fy1 = Math.max(fy1, j); }

// ---- 5. Generic area resampler. Source layer: function returning premultiplied rgba arrays of size S*S.
function weights(dn, srcN, off, scale) { // dst px i covers src [off + i*scale, off + (i+1)*scale)
  const out = [];
  for (let i = 0; i < dn; i++) { const a = off + i * scale, b = a + scale, list = [];
    for (let s = Math.floor(a); s < Math.ceil(b); s++) { if (s < 0 || s >= srcN) continue; const w = Math.min(b, s + 1) - Math.max(a, s); if (w > 0) list.push([s, w / scale]); }
    out.push(list); }
  return out;
}
function resample(ch, dn, off, scale) { // ch: array of Float32Array(S*S) (premultiplied); returns arrays dn*dn
  const wx = weights(dn, S, off, scale), wy = wx;
  return ch.map(src => { const tmp = new Float32Array(S * dn), dst = new Float32Array(dn * dn);
    for (let j = 0; j < S; j++) for (let i = 0; i < dn; i++) { let v = 0; for (const [s, w] of wx[i]) v += src[j * S + s] * w; tmp[j * dn + i] = v; }
    for (let j = 0; j < dn; j++) for (let i = 0; i < dn; i++) { let v = 0; for (const [s, w] of wy[j]) v += tmp[s * dn + i] * w; dst[j * dn + i] = v; }
    return dst; });
}
// layers (premultiplied)
const L_fg = [fgR.map((v, k) => v * fgA[k]), fgG.map((v, k) => v * fgA[k]), fgB.map((v, k) => v * fgA[k]), fgA];
const full = [0, 1, 2].map(c => { const a = new Float32Array(N); const f = [fgR, fgG, fgB][c]; for (let k = 0; k < N; k++) a[k] = fgA[k] * f[k] + (1 - fgA[k]) * bgL[k * 3 + c]; return a; });
// Full-bleed square = the picture itself (original pixels are what the bg+fg recompose to; use originals directly)
const orig = [0, 1, 2].map(c => { const a = new Float32Array(N); for (let k = 0; k < N; k++) { const i = k % S, j = (k - i) / S; a[k] = P(SX0 + i, SY0 + j, c); } return a; });
// but the outer 4 px ring of the crop carries the white anti-aliasing / dark rim: take the model there
for (let k = 0; k < N; k++) { const i = k % S, j = (k - i) / S; if (Math.min(i, j, S - 1 - i, S - 1 - j) < 6 || tileMask[k] < 0.999) for (let c = 0; c < 3; c++) orig[c][k] = full[c][k]; }
const ones = new Float32Array(N).fill(1);
if (WARP.d > 0) for (let c = 0; c < 3; c++) orig[c].set(full[c]);
const L_full = [...orig, ones];
const L_round = [orig[0].map((v, k) => v * tileMask[k]), orig[1].map((v, k) => v * tileMask[k]), orig[2].map((v, k) => v * tileMask[k]), tileMask];
const L_bg = [0, 1, 2].map(c => { const a = new Float32Array(N); for (let k = 0; k < N; k++) a[k] = bgL[k * 3 + c]; return a; }).concat([ones]);
const L_sil = [sil, sil, sil, sil]; // white premultiplied

// ---- 6. Writers
function toRGBA(arr, dn, { dither = false, white = false, opaque = false } = {}) {
  const buf = Buffer.alloc(dn * dn * 4);
  let seed = 12345; const rnd = () => ((seed = (seed * 1103515245 + 12345) & 0x7fffffff) / 0x7fffffff) - 0.5;
  for (let k = 0; k < dn * dn; k++) { const a = opaque ? 1 : Math.max(0, Math.min(1, arr[3][k]));
    for (let c = 0; c < 3; c++) { let v = white ? 255 : (a > 0.0005 ? arr[c][k] / (opaque ? 1 : a) : 0); if (dither) v += rnd() * 0.9; buf[k * 4 + c] = Math.max(0, Math.min(255, Math.round(v))); }
    buf[k * 4 + 3] = Math.round(a * 255); }
  return buf;
}
function png(file, buf, w, h, rgbOnly) {
  fs.mkdirSync(path.dirname(file), { recursive: true });
  const tmp = file + '.raw'; fs.writeFileSync(tmp, buf);
  cp.execFileSync('ffmpeg', ['-v', 'error', '-y', '-f', 'rawvideo', '-pix_fmt', 'rgba', '-s', `${w}x${h}`, '-i', tmp, '-pix_fmt', rgbOnly ? 'rgb24' : 'rgba', '-compression_level', '9', file]);
  fs.unlinkSync(tmp);
}
// Place the crop (S px) into a canvas of dn px where the crop spans `cropPx` dst px, centred, optionally offset.
function render(layer, dn, cropPx, opts) { const scale = S / cropPx, off = -((dn - cropPx) / 2) * scale; return toRGBA(resample(layer, dn, off, scale), dn, opts); }
function ico(file, entries) { // entries: [size, pngBuffer]
  const head = Buffer.alloc(6 + 16 * entries.length); head.writeUInt16LE(0, 0); head.writeUInt16LE(1, 2); head.writeUInt16LE(entries.length, 4);
  let off = head.length; const bodies = [];
  entries.forEach(([s, b], i) => { const o = 6 + 16 * i; head[o] = s >= 256 ? 0 : s; head[o + 1] = s >= 256 ? 0 : s; head[o + 2] = 0; head[o + 3] = 0; head.writeUInt16LE(1, o + 4); head.writeUInt16LE(32, o + 6); head.writeUInt32LE(b.length, o + 8); head.writeUInt32LE(off, o + 12); off += b.length; bodies.push(b); });
  fs.writeFileSync(file, Buffer.concat([head, ...bodies]));
}

// ---- 7. Adaptive icon: 108 dp canvas, the tile = 72 dp visible area; L must sit in the 66 dp safe circle.
const DP = 4, AD = 108 * DP;               // 432 px, xxxhdpi
const tile72 = 72 * DP;                    // crop -> 288 px
const rmaxDp = rmax / S * 72;              // radius of L at 1:1 in dp
const shrink = Math.min(1, 33 / rmaxDp);   // proportional only
const fgCrop = tile72 * shrink;
const R = {};
// bg: map crop to full 108 canvas so the gradient reads the same inside the 72 dp window
R.bg = (() => { const dn = AD; const buf = Buffer.alloc(dn * dn * 4); let seed = 7; const rnd = () => ((seed = (seed * 1103515245 + 12345) & 0x7fffffff) / 0x7fffffff) - 0.5;
  for (let j = 0; j < dn; j++) for (let i = 0; i < dn; i++) { const sx = SX0 + ((i + 0.5 - dn / 2) / tile72) * S + S / 2, sy = SY0 + ((j + 0.5 - dn / 2) / tile72) * S + S / 2; const b = bgAt(sx, sy); const k = (j * dn + i) * 4;
    for (let c = 0; c < 3; c++) buf[k + c] = Math.max(0, Math.min(255, Math.round(b[c] + rnd() * 0.9))); buf[k + 3] = 255; } return buf; })();
R.fg = render(L_fg, AD, fgCrop);
R.mono = render(L_sil, AD, fgCrop, { white: true });
const A_DIR = path.join(OUT, 'android');
png(path.join(A_DIR, 'drawable-nodpi/icon_background.png'), R.bg, AD, AD, true);
png(path.join(A_DIR, 'drawable-nodpi/icon_foreground.png'), R.fg, AD, AD);
png(path.join(A_DIR, 'drawable-nodpi/icon_monochrome.png'), R.mono, AD, AD);
// legacy mipmaps: rounded tile 44/48 of the canvas (Material legacy keyline), transparent outside
for (const [d, s] of [['mdpi', 48], ['hdpi', 72], ['xhdpi', 96], ['xxhdpi', 144], ['xxxhdpi', 192]]) {
  png(path.join(A_DIR, `mipmap-${d}/icon.png`), render(L_round, s, s * 44 / 48), s, s); }
png(path.join(A_DIR, 'drawable/icon.png'), render(L_round, 192, 192 * 44 / 48), 192, 192);
// notification small icon 24 dp: white silhouette, fitted into the 20 dp live area (by its own bbox, centred)
const sbw = lx1 - lx0 + 1, sbh = ly1 - ly0 + 1, sbs = Math.max(sbw, sbh);
function silIcon(dn, live) { const scale = sbs / live; const offX = lx0 + sbw / 2 - (dn / 2) * scale, offY = ly0 + sbh / 2 - (dn / 2) * scale;
  const wx = weights(dn, S, offX, scale), wy = weights(dn, S, offY, scale);
  const tmp = new Float32Array(S * dn), dst = new Float32Array(dn * dn);
  for (let j = 0; j < S; j++) for (let i = 0; i < dn; i++) { let v = 0; for (const [s, w] of wx[i]) v += sil[j * S + s] * w; tmp[j * dn + i] = v; }
  for (let j = 0; j < dn; j++) for (let i = 0; i < dn; i++) { let v = 0; for (const [s, w] of wy[j]) v += tmp[s * dn + i] * w; dst[j * dn + i] = v; }
  const buf = Buffer.alloc(dn * dn * 4); for (let k = 0; k < dn * dn; k++) { buf[k * 4] = buf[k * 4 + 1] = buf[k * 4 + 2] = 255; buf[k * 4 + 3] = Math.round(Math.min(1, dst[k]) * 255); } return buf; }
for (const [d, m] of [['mdpi', 1], ['hdpi', 1.5], ['xhdpi', 2], ['xxhdpi', 3], ['xxxhdpi', 4]]) { const s = 24 * m; png(path.join(A_DIR, `drawable-${d}/ic_stat_laterna.png`), silIcon(s, 20 * m), s, s); }

// ---- 8. Windows / desktop / store
const D_DIR = path.join(OUT, 'desktop'), P_DIR = path.join(OUT, 'png');
const sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256];
const entries = [];
for (const s of sizes) { const f = path.join(P_DIR, `app-${s}.png`); png(f, render(L_round, s, s), s, s); if ([16, 20, 24, 32, 40, 48, 64, 256].includes(s)) entries.push([s, fs.readFileSync(f)]); }
for (const s of [512, 1024]) png(path.join(P_DIR, `app-${s}.png`), render(L_round, s, s), s, s);
fs.mkdirSync(D_DIR, { recursive: true });
ico(path.join(D_DIR, 'app.ico'), entries);
fs.copyFileSync(path.join(P_DIR, 'app-64.png'), path.join(D_DIR, 'app-64.png'));
fs.copyFileSync(path.join(P_DIR, 'app-128.png'), path.join(D_DIR, 'app-128.png'));
png(path.join(OUT, 'store/play-512.png'), render(L_full, 512, 512, { opaque: true }), 512, 512, true);
png(path.join(OUT, 'store/full-bleed-1590.png'), render(L_full, S, S, { opaque: true }), S, S, true);
png(path.join(OUT, 'store/tile-1590.png'), render(L_round, S, S), S, S);
// separated layers at full resolution (for any future size)
const big = Math.round(S * 108 / 72); // 2385
png(path.join(OUT, 'layers/foreground-full-1590crop.png'), render(L_fg, S, S), S, S);
png(path.join(OUT, 'layers/silhouette-1590crop.png'), render(L_sil, S, S, { white: true }), S, S);

const info = { warp: warpInfo, tile: { x: [TX0, TX1], y: [TY0, TY1], w: TW, h: TH }, crop: { x: SX0, y: SY0, size: S, cutTop: CUT_TOP },
  bgFit: { samples: samples.length, maxRes: +maxRes.toFixed(2), meanRes: +(sumRes / samples.length / 3).toFixed(2) },
  bgMean: hex(bgMean), bgTop: hex(bgAt(1024, SY0 + 10)), bgBottom: hex(bgAt(1024, SY0 + S - 10)), bgCentre: hex(bgAt(1024, 1024)),
  bgTL: hex(bgAt(SX0 + 60, SY0 + 60)), bgTR: hex(bgAt(SX0 + S - 60, SY0 + 60)), bgBL: hex(bgAt(SX0 + 60, SY0 + S - 60)), bgBR: hex(bgAt(SX0 + S - 60, SY0 + S - 60)),
  recompose: { max: +recMax.toFixed(2), mean: +(recSum / N / 3).toFixed(3) }, edgePx, shadowPx,
  L: { bbox: [lx0, ly0, lx1, ly1], wPct: +((lx1 - lx0 + 1) / S * 100).toFixed(1), hPct: +((ly1 - ly0 + 1) / S * 100).toFixed(1), rmaxDp: +rmaxDp.toFixed(2) },
  fgFull: [fx0, fy0, fx1, fy1], shrink: +shrink.toFixed(4), cornerDiagPx: diag };
fs.writeFileSync(path.join(OUT, 'info.json'), JSON.stringify(info, null, 2));
console.log(JSON.stringify(info, null, 1));
