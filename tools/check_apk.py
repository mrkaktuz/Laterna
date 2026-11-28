#!/usr/bin/env python3
"""Checks an Android APK of Laterna (stage 3, I0). Prints no secret values.

  check_apk.py align <apk>         every native library (lib/<abi>/*.so) has 16 KB aligned LOAD segments
                                   (Android 15+ devices with 16 KB pages) and is stored 16 KB aligned in the zip
  check_apk.py keys <apk>          the marker keys of the check build (TWP_API_ID / TWP_API_HASH in the environment)
                                   appear nowhere in the APK as text (ASCII or UTF-16), also inside the assemblies;
                                   build it with -p:AndroidEnableAssemblyCompression=false, or the scan proves nothing
  check_apk.py keep-abi <in> <out> <abi>   the APK without the native code of other ABIs (before signing)
  check_apk.py screen <png>        the first page was drawn: the screenshot (without the system bars) has text, i.e.
                                   enough pixels far from the background colour (an empty or one-colour frame fails)
  check_apk.py selftest            the traps: a 4 KB aligned library, a stored library at an unaligned offset and a
                                   plain-text key are caught
"""
import io
import os
import struct
import sys
import tempfile
import zipfile
import zlib
from collections import Counter

PAGE = 16 * 1024


def elf_load_aligns(data: bytes):
    """p_align of every PT_LOAD segment of a 64-bit little-endian ELF (the Android ABIs we ship)."""
    if data[:4] != b"\x7fELF" or data[4] != 2 or data[5] != 1:
        raise ValueError("not a 64-bit little-endian ELF")
    phoff, = struct.unpack_from("<Q", data, 0x20)
    phentsize, phnum = struct.unpack_from("<HH", data, 0x36)
    aligns = []
    for i in range(phnum):
        off = phoff + i * phentsize
        p_type, = struct.unpack_from("<I", data, off)
        if p_type == 1:  # PT_LOAD
            p_align, = struct.unpack_from("<Q", data, off + 0x30)
            aligns.append(p_align)
    return aligns


def stored_data_offset(apk: str, info: zipfile.ZipInfo) -> int:
    """Where the entry's data starts: the name and extra lengths of the LOCAL header (zipalign pads that extra field)."""
    with open(apk, "rb") as f:
        f.seek(info.header_offset)
        local = f.read(30)
    if local[:4] != b"PK\x03\x04":
        raise ValueError(f"{info.filename}: bad local header")
    name_len, extra_len = struct.unpack_from("<HH", local, 26)
    return info.header_offset + 30 + name_len + extra_len


def check_align(apk: str) -> list[str]:
    problems = []
    with zipfile.ZipFile(apk) as z:
        libs = [i for i in z.infolist() if i.filename.startswith("lib/") and i.filename.endswith(".so")]
        if not libs:
            problems.append("no native libraries found (not a .NET Android APK?)")
        for info in libs:
            aligns = elf_load_aligns(z.read(info))
            if not aligns or any(a < PAGE for a in aligns):
                problems.append(f"{info.filename}: LOAD segments aligned {sorted(set(aligns))}, need >= {PAGE}")
            if info.compress_type == zipfile.ZIP_STORED:
                data_start = stored_data_offset(apk, info)
                if data_start % PAGE:
                    problems.append(f"{info.filename}: stored at offset {data_start}, not {PAGE}-aligned in the zip")
    return problems


def needles(values):
    out = []
    for v in values:
        b = v.encode("ascii")
        out += [b, v.encode("utf-16-le")]
        if v.lower() != v:
            out += [v.lower().encode("ascii"), v.lower().encode("utf-16-le")]
    return out


def check_keys(apk: str, values) -> list[str]:
    found = []
    ns = needles(values)
    with zipfile.ZipFile(apk) as z:
        for info in z.infolist():
            data = z.read(info)
            for n in ns:
                if n in data:
                    found.append(f"{info.filename}: a key value appears as text")
                    break
    return found


def png_rows(data: bytes):
    """Width, height and the RGB rows of an 8-bit RGB / RGBA, non-interlaced PNG (what screencap writes)."""
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError("not a PNG")
    pos, idat, hdr = 8, b"", None
    while pos < len(data):
        length, kind = struct.unpack_from(">I4s", data, pos)
        body = data[pos + 8:pos + 8 + length]
        if kind == b"IHDR":
            hdr = struct.unpack(">IIBBBBB", body)
        elif kind == b"IDAT":
            idat += body
        pos += 12 + length
    w, h, depth, ctype, _, _, interlace = hdr
    if depth != 8 or ctype not in (2, 6) or interlace:
        raise ValueError(f"unsupported PNG (depth {depth}, colour type {ctype}, interlace {interlace})")
    bpp = 3 if ctype == 2 else 4
    raw, stride, prev, rows, i = zlib.decompress(idat), w * bpp, bytearray(w * bpp), [], 0
    for _ in range(h):
        f, line = raw[i], bytearray(raw[i + 1:i + 1 + stride]); i += 1 + stride
        for x in range(stride):
            a = line[x - bpp] if x >= bpp else 0
            b = prev[x]
            c = prev[x - bpp] if x >= bpp else 0
            if f == 1: line[x] = (line[x] + a) & 255
            elif f == 2: line[x] = (line[x] + b) & 255
            elif f == 3: line[x] = (line[x] + (a + b) // 2) & 255
            elif f == 4:
                pa, pb, pc = abs(b - c), abs(a - c), abs(a + b - 2 * c)
                line[x] = (line[x] + (a if pa <= pb and pa <= pc else b if pb <= pc else c)) & 255
        rows.append([tuple(line[x:x + 3]) for x in range(0, stride, bpp)])
        prev = line
    return w, h, rows


def check_screen(png: str) -> list[str]:
    """The page (10–90 % of the height: no system bars) has text: at least 0.3 % of its pixels far from its most common colour."""
    with open(png, "rb") as f:
        w, h, rows = png_rows(f.read())
    band = [px for row in rows[int(h * 0.1):int(h * 0.9)] for px in row]
    bg = Counter(band).most_common(1)[0][0]
    ink = sum(1 for px in band if sum(abs(p - q) for p, q in zip(px, bg)) > 200)
    need = max(50, len(band) * 3 // 1000)
    return [] if ink >= need else [f"{png}: {ink} text pixels on the page (need {need}): nothing drawn?"]


def selftest() -> int:
    def elf(align: int) -> bytes:
        # A minimal ELF64 header with one PT_LOAD program header.
        hdr = bytearray(64)
        hdr[:4] = b"\x7fELF"; hdr[4] = 2; hdr[5] = 1; hdr[6] = 1
        struct.pack_into("<Q", hdr, 0x20, 64)          # e_phoff
        struct.pack_into("<HH", hdr, 0x36, 56, 1)      # e_phentsize, e_phnum
        ph = bytearray(56)
        struct.pack_into("<I", ph, 0, 1)               # PT_LOAD
        struct.pack_into("<Q", ph, 0x30, align)        # p_align
        return bytes(hdr + ph)

    def apk(files, stored=()) -> str:
        buf = io.BytesIO()
        with zipfile.ZipFile(buf, "w", zipfile.ZIP_DEFLATED) as z:
            for name, data in files.items():
                z.writestr(name, data, compress_type=zipfile.ZIP_STORED if name in stored else zipfile.ZIP_DEFLATED)
        fd, path = tempfile.mkstemp(suffix=".apk", prefix="laterna-selftest-")
        with os.fdopen(fd, "wb") as f:
            f.write(buf.getvalue())
        return path

    good = apk({"lib/arm64-v8a/libgood.so": elf(PAGE)})
    bad = apk({"lib/arm64-v8a/libgood.so": elf(PAGE), "lib/arm64-v8a/libbad.so": elf(4096)})
    key = "0123456789abcdef0123456789abcdef"
    leaky = apk({"lib/arm64-v8a/libgood.so": elf(PAGE), "assemblies/Laterna.dll": b"..." + key.encode("utf-16-le") + b"..."})
    # A stored (uncompressed) library: its data must start on a 16 KB boundary in the file.
    unaligned = apk({"lib/arm64-v8a/libstored.so": elf(PAGE)}, stored={"lib/arm64-v8a/libstored.so"})
    ok = (not check_align(good) and any("libbad" in p for p in check_align(bad))
          and any("libstored" in p and "offset" in p for p in check_align(unaligned))
          and check_keys(leaky, ["1234567", key]) and not check_keys(good, ["1234567", key]))
    def png(rows) -> str:
        w, h = len(rows[0]), len(rows)
        raw = b"".join(b"\x00" + bytes(c for px in r for c in px) for r in rows)
        chunk = lambda k, d: struct.pack(">I", len(d)) + k + d + struct.pack(">I", zlib.crc32(k + d))
        data = (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(raw)) + chunk(b"IEND", b""))
        fd, path = tempfile.mkstemp(suffix=".png", prefix="laterna-selftest-")
        with os.fdopen(fd, "wb") as f:
            f.write(data)
        return path

    light = (244, 242, 238)
    blank = png([[light] * 100 for _ in range(100)])
    text = png([[(0, 0, 0) if 40 <= y < 50 and x % 3 == 0 else light for x in range(100)] for y in range(100)])
    ok = ok and check_screen(blank) and not check_screen(text)
    # keep-abi: the wanted ABI stays, the others go; an APK without it fails.
    both = apk({"lib/arm64-v8a/liba.so": elf(PAGE), "lib/x86_64/liba.so": elf(PAGE), "classes.dex": b"dex"})
    x64 = apk({"lib/x86_64/liba.so": elf(PAGE)})
    fd, kept_path = tempfile.mkstemp(suffix=".apk", prefix="laterna-selftest-"); os.close(fd)
    import contextlib
    with contextlib.redirect_stdout(io.StringIO()):
        good_keep = keep_abi(both, kept_path, "arm64-v8a") == 0
        with zipfile.ZipFile(kept_path) as z:
            good_keep = good_keep and sorted(z.namelist()) == ["classes.dex", "lib/arm64-v8a/liba.so"]
        good_keep = good_keep and keep_abi(x64, kept_path, "arm64-v8a") == 1
    ok = ok and good_keep
    for p in (both, x64, kept_path):
        os.remove(p)
    for p in (good, bad, leaky, unaligned, blank, text):
        os.remove(p)
    print("selftest:", "ok" if ok else "FAILED")
    return 0 if ok else 1


def keep_abi(src: str, dst: str, abi: str) -> int:
    """Copies the APK without the native code of other ABIs (lib/<other>/...), each entry stored as it was."""
    removed = kept = 0
    with zipfile.ZipFile(src) as zin, zipfile.ZipFile(dst, "w") as zout:
        for info in zin.infolist():
            parts = info.filename.split("/")
            if parts[0] == "lib" and len(parts) > 2:
                if parts[1] != abi:
                    removed += 1
                    continue
                kept += 1
            zout.writestr(info, zin.read(info), compress_type=info.compress_type)
    print(f"keep-abi: kept {kept} entries of {abi}, removed {removed} entries of other ABIs")
    if not kept:
        print(f"FAIL: no native code for {abi} in {src}")
    return 0 if kept and removed else 1


def main() -> int:
    if len(sys.argv) >= 2 and sys.argv[1] == "selftest":
        return selftest()
    if len(sys.argv) == 5 and sys.argv[1] == "keep-abi":
        return keep_abi(sys.argv[2], sys.argv[3], sys.argv[4])
    if len(sys.argv) != 3 or sys.argv[1] not in ("align", "keys", "screen"):
        print(__doc__)
        return 2
    cmd, apk = sys.argv[1], sys.argv[2]
    if cmd == "align":
        problems = check_align(apk)
    elif cmd == "screen":
        problems = check_screen(apk)
    else:
        values = [os.environ.get("TWP_API_ID", ""), os.environ.get("TWP_API_HASH", "")]
        if not all(values):
            print("keys: TWP_API_ID / TWP_API_HASH (the marker values of the check build) are not set")
            return 2
        problems = check_keys(apk, values)
    for p in problems:
        print("FAIL:", p)
    print(f"{cmd}: {'ok' if not problems else f'{len(problems)} problem(s)'}")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
