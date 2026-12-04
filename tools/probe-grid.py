#!/usr/bin/env python3
"""Stage 5 (T2): reads a screenshot of the home screen with the tablet probe's grid as the wallpaper and says which part of
the picture is shown and at what scale. The grid (SelfChecks.ProbeGrid): 2400x1000, 12 columns x 5 rows of 200 px; the
colour is the place: red 20 + 20*(200 px step along the long side), green 20 + 40*(step along the short side), blue 200;
the tall grid (1000x2400) is the same turned (red along y). Pure Python (no Pillow on every runner).
Usage: probe-grid.py <screenshot.png> <label> [--size WxH | --tall] [--centred | --whole | --stretch] [--edges]  ->  one line of
facts (the grid 2400x1000 unless --size; --tall = 1000x2400). Exit 1 unless: --centred ("Fill") the middle of the
picture is shown (the shown part's centre within 5 % of the picture's) at proportions 1.00 +- 0.02; --whole ("Fit")
every step of the picture is seen, in the middle, at proportions 1.00 +- 0.02; --stretch every step is seen and the
picture spans the screen (its edges within 7 %: the home screen's zoom cuts about 5 % at each). Review: Fill and Fit check the scale too — 0.97..1.15 of the cover
(Fill: the larger of screen/picture per side) or of the fit (Fit: the smaller); the home screen zooms its wallpaper by
about 1.10, while a picture made for the other position shows at about 2.5-4.5 times the cover."""
import struct
import sys
import zlib
from statistics import median


def read_png(path):
    data = open(path, "rb").read()
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError("not a PNG")
    pos, idat, w = 8, b"", 0
    while pos < len(data):
        length, kind = struct.unpack(">I4s", data[pos:pos + 8])
        body = data[pos + 8:pos + 8 + length]
        if kind == b"IHDR":
            w, h, depth, ctype = struct.unpack(">IIBB", body[:10])
            if depth != 8 or ctype not in (2, 6):
                raise ValueError(f"unsupported PNG (depth {depth}, colour type {ctype})")
            bpp = 4 if ctype == 6 else 3
        elif kind == b"IDAT":
            idat += body
        pos += 12 + length
    raw = zlib.decompress(idat)
    stride = w * bpp
    rows, prev, i = [], bytearray(stride), 0
    for _ in range(h):
        f = raw[i]; line = bytearray(raw[i + 1:i + 1 + stride]); i += 1 + stride
        for x in range(stride):
            a = line[x - bpp] if x >= bpp else 0
            b = prev[x]
            c = prev[x - bpp] if x >= bpp else 0
            if f == 1: line[x] = (line[x] + a) & 255
            elif f == 2: line[x] = (line[x] + b) & 255
            elif f == 3: line[x] = (line[x] + ((a + b) >> 1)) & 255
            elif f == 4:
                p = a + b - c; pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                line[x] = (line[x] + (a if pa <= pb and pa <= pc else b if pb <= pc else c)) & 255
        rows.append(bytes(line)); prev = line
    return w, h, bpp, rows


def cell(rows, bpp, x, y, tall=False):
    """(step along x, step along y) of the picture under the pixel, or None."""
    r, g, b = rows[y][x * bpp], rows[y][x * bpp + 1], rows[y][x * bpp + 2]
    if abs(b - 200) > 14:
        return None
    a, s = round((r - 20) / 20), round((g - 20) / 40)
    if not (0 <= a < 12 and 0 <= s < 6) or abs(r - (20 + 20 * a)) > 7 or abs(g - (20 + 40 * s)) > 14:
        return None
    return (s, a) if tall else (a, s)


def edges(values):
    """(position, index after) where the index grows by one between two readable neighbours."""
    out, last = [], None
    for pos, v in values:
        if v is None:
            continue
        if last is not None and v == last[1] + 1 and pos - last[0] <= 3:
            out.append((pos, v))
        last = (pos, v)
    return out


def boundaries(values, jump=10, span=4):
    """Positions where the colour changes (a step's edge) along one line of (r, g, b) — compared over a few pixels, as a
    scaled picture blurs its edges."""
    out, run = [], []
    for i in range(span, len(values)):
        if sum(abs(a - b) for a, b in zip(values[i], values[i - span])) >= jump:
            run.append(i)
        elif run:
            out.append((run[0] + run[-1]) // 2 - span // 2)
            run = []
    return out


def edges_mode(rows, bpp, w, h, pw, ph, label, mode):
    """The lock screen tints the picture: the colours no longer say the place, the steps' edges still do. The spacing of
    the edges gives the scale; their phase gives which part of the picture is in the middle."""
    def px(x, y):
        return rows[y][x * bpp], rows[y][x * bpp + 1], rows[y][x * bpp + 2]
    xs, ys = [], []
    for y in range(h // 5, h - h // 5, max(1, h // 40)):
        xs.append(boundaries([px(x, y) for x in range(w)]))
    for x in range(w // 5, w - w // 5, max(1, w // 40)):
        ys.append(boundaries([px(x, y) for y in range(h)]))
    def regular(lines):
        # an edge of the grid runs across the whole screen: kept when most lines have it (text and icons do not)
        counts = {}
        for line in lines:
            for p in set(line):
                for q in range(p - 3, p + 4):
                    counts[q] = counts.get(q, 0) + 1
        keep, last = [], -100
        for p in sorted(q for q, c in counts.items() if c >= 0.5 * len(lines)):
            if p - last > 8:
                keep.append(p)
            last = p
        # the middle of a run of positions within ±3 is the edge
        keep = [p + 3 for p in keep]
        gaps = [b - a for a, b in zip(keep, keep[1:]) if b - a > 40]
        if not gaps:
            return 0, []
        return median(gaps), keep
    gx, bx = regular(xs); gy, by = regular(ys)
    if not gx or not gy:
        print(f"{label}: {w}x{h}, edges: too few to read"); return False
    fx, fy = gx / 200, gy / 200
    # the picture's middle on the screen's middle: an edge at w/2 + (200k - pw/2)*fx for some k
    def phase(bs, size, f, n):
        offs = [((b - size / 2) / f + n / 2) % 200 for b in bs]
        offs = [min(o, 200 - o) for o in offs]
        return median(offs)
    ox, oy = phase(bx, w, fx, pw), phase(by, h, fy, ph)
    cover, inside = max(w / pw, h / ph), min(w / pw, h / ph)
    zoom = fx / (inside if mode == "--whole" else cover)
    txt = (f"{label}: {w}x{h}, edges: scale {fx:.2f}x{fy:.2f} (proportions {fx / fy:.2f}), {zoom:.2f} of the "
           f"{'fit' if mode == '--whole' else 'cover'}, middle off by {ox:.0f}, {oy:.0f} px of the picture")
    middle = ox <= 20 and oy <= 20
    if mode == "--stretch":
        ok = middle
    else:
        ok = middle and abs(fx / fy - 1) <= 0.02 and 0.97 <= zoom <= 1.15
    print(txt + (" — right" if ok else ""))
    return ok


def main():
    path, label = sys.argv[1], sys.argv[2]
    centred, whole, stretch = "--centred" in sys.argv, "--whole" in sys.argv, "--stretch" in sys.argv
    pw, ph = (1000, 2400) if "--tall" in sys.argv else (2400, 1000)
    if "--size" in sys.argv:
        pw, ph = (int(v) for v in sys.argv[sys.argv.index("--size") + 1].split("x"))
    tall = ph > pw
    na, nb = -(-pw // 200), -(-ph // 200)  # steps along x and y
    w, h, bpp, rows = read_png(path)
    if "--edges" in sys.argv:  # the lock screen (tinted): by the steps' edges
        mode = "--whole" if whole else "--stretch" if stretch else "--centred"
        ok = edges_mode(rows, bpp, w, h, pw, ph, label, mode)
        sys.exit(0 if ok else 1)
    cols, rws, sx, sy, ex, ey = set(), set(), [], [], [], []
    for y in range(h // 20, h - h // 20, max(1, h // 100)):
        line = [(x, cell(rows, bpp, x, y, tall)) for x in range(w)]
        for _, c in line:
            if c: cols.add(c[0]); rws.add(c[1])
        e = edges([(x, c[0] if c else None) for x, c in line])
        sx += [(b[0] - a[0]) / 200 for a, b in zip(e, e[1:]) if b[1] == a[1] + 1]
        ex += e
    for x in range(w // 20, w - w // 20, max(1, w // 100)):
        line = [(y, cell(rows, bpp, x, y, tall)) for y in range(h)]
        e = edges([(y, c[1] if c else None) for y, c in line])
        sy += [(b[0] - a[0]) / 200 for a, b in zip(e, e[1:]) if b[1] == a[1] + 1]
        ey += e
    if not cols:
        print(f"{label}: {w}x{h}, no grid seen"); sys.exit(1 if centred or whole or stretch else 0)
    fx, fy = (median(sx) if sx else 0), (median(sy) if sy else 0)
    txt = f"{label}: {w}x{h}, steps x {min(cols)}..{max(cols)}, y {min(rws)}..{max(rws)}"
    ok = False
    if fx and fy:
        ix0 = median(200 * col - x / fx for x, col in ex); iy0 = median(200 * row - y / fy for y, row in ey)
        ix1, iy1 = ix0 + w / fx, iy0 + h / fy
        cx, cy = (ix0 + ix1) / 2 / pw, (iy0 + iy1) / 2 / ph
        txt += (f", scale {fx:.2f}x{fy:.2f} (proportions {fx / fy:.2f}), picture x {ix0:.0f}..{ix1:.0f} of {pw},"
                f" y {iy0:.0f}..{iy1:.0f} of {ph}, centre at {cx:.2f}, {cy:.2f}")
        every = set(range(na)) <= cols and set(range(nb)) <= rws  # a stray reading (an icon) may add one
        true_shape = abs(fx / fy - 1) <= 0.02
        middle = abs(cx - 0.5) <= 0.05 and abs(cy - 0.5) <= 0.05
        cover, inside = max(w / pw, h / ph), min(w / pw, h / ph)
        zoom = fx / (inside if whole else cover)
        right_scale = 0.97 <= zoom <= 1.15
        txt += f", {zoom:.2f} of the {'fit' if whole else 'cover'}"
        if stretch:
            # the home screen's own zoom (~1.10) cuts about 5 % at each edge
            ok = every and all(abs(v) <= 0.07 * n for v, n in ((ix0, pw), (ix1 - pw, pw), (iy0, ph), (iy1 - ph, ph)))
        elif whole:
            ok = every and true_shape and middle and right_scale
        else:
            ok = true_shape and middle and right_scale
        txt += f", every step {'seen' if every else 'not seen'}"
    else:
        txt += f", scale {fx:.2f}x{fy:.2f} (one step only along an axis)"
    print(txt + ((" — as stretched" if stretch else " — whole" if whole else " — middle") if ok else ""))
    if (centred or whole or stretch) and not ok:
        sys.exit(1)


if __name__ == "__main__":
    main()
