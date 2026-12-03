#!/usr/bin/env python3
"""Stage 5 (T2): reads a screenshot of the home screen with the tablet probe's grid as the wallpaper and says which part of
the picture is shown and at what scale. The grid (SelfChecks.ProbeGrid): 2400x1000, 12 columns x 5 rows of 200 px; the
colour is the place: red 20 + 20*column, green 20 + 40*row, blue 200. Pure Python (no Pillow on every runner).
Usage: probe-grid.py <screenshot.png> [label]  ->  one line of facts."""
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


def cell(rows, bpp, x, y):
    r, g, b = rows[y][x * bpp], rows[y][x * bpp + 1], rows[y][x * bpp + 2]
    if abs(b - 200) > 14:
        return None
    col, row = round((r - 20) / 20), round((g - 20) / 40)
    if not (0 <= col < 12 and 0 <= row < 5) or abs(r - (20 + 20 * col)) > 7 or abs(g - (20 + 40 * row)) > 14:
        return None
    return col, row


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


def main():
    path = sys.argv[1]; label = sys.argv[2] if len(sys.argv) > 2 else path
    w, h, bpp, rows = read_png(path)
    cols, rws, sx, sy, ex, ey = set(), set(), [], [], [], []
    for y in range(h // 10, h - h // 10, max(1, h // 24)):
        line = [(x, cell(rows, bpp, x, y)) for x in range(w)]
        for _, c in line:
            if c: cols.add(c[0]); rws.add(c[1])
        e = edges([(x, c[0] if c else None) for x, c in line])
        sx += [(b[0] - a[0]) / 200 for a, b in zip(e, e[1:]) if b[1] == a[1] + 1]
        ex += e
    for x in range(w // 10, w - w // 10, max(1, w // 24)):
        line = [(y, cell(rows, bpp, x, y)) for y in range(h)]
        e = edges([(y, c[1] if c else None) for y, c in line])
        sy += [(b[0] - a[0]) / 200 for a, b in zip(e, e[1:]) if b[1] == a[1] + 1]
        ey += e
    if not cols:
        print(f"{label}: {w}x{h}, no grid seen"); return
    fx, fy = (median(sx) if sx else 0), (median(sy) if sy else 0)
    txt = f"{label}: {w}x{h}, columns {min(cols)}..{max(cols)}, rows {min(rws)}..{max(rws)}"
    if fx and fy:
        ix0 = median(200 * col - x / fx for x, col in ex); iy0 = median(200 * row - y / fy for y, row in ey)
        txt += (f", scale {fx:.2f}x{fy:.2f} (proportions {fx / fy:.2f}), picture x {ix0:.0f}..{ix0 + w / fx:.0f} of 2400,"
                f" y {iy0:.0f}..{iy0 + h / fy:.0f} of 1000")
    else:
        txt += f", scale {fx:.2f}x{fy:.2f} (one column or row only)"
    print(txt)


if __name__ == "__main__":
    main()
