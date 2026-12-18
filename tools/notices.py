#!/usr/bin/env python3
"""Generates THIRD-PARTY-NOTICES.txt from the real package trees of the Windows and Android apps.

Sources (nothing is typed by hand except the two bundled assets below):
- every package in src/Twp.Desktop/packages.lock.json and src/Twp.Android/packages.lock.json: name, version,
  project URL, copyright and the full license
  text (the package's own license file, or the standard text of its SPDX expression with the package copyright),
  plus any THIRD-PARTY-NOTICES file the package ships (native Skia, HarfBuzz, ANGLE...);
- the .NET runtime that is bundled into the self-contained exe: LICENSE.TXT and THIRD-PARTY-NOTICES.TXT of
  Microsoft.NETCore.App.Runtime.win-x64 of the version given with --runtime (CI passes the SDK's bundled version);
- the runtime inside the APK: .NET for Android (Microsoft.Android.Runtime.36.android and its Mono host
  Microsoft.Android.Runtime.Mono.36.android-arm64, version --android-runtime) and the Mono runtime
  (Microsoft.NETCore.App.Runtime.Mono.android-arm64, version --runtime), from the workload packs (--packs-dir);
- assets compiled into Laterna without a package: Lucide icons (ISC, tools/notices/lucide-LICENSE.txt) and the Inter
  font license (OFL-1.1, tools/notices/inter-LICENSE.txt; the font comes with Avalonia.Fonts.Inter).

Fails (exit 1) on a package with a copyleft license (GPL/LGPL/AGPL/MPL...), an unknown license, or a package
missing from the NuGet cache. With --check it compares with the committed file instead of writing it.

Usage: python3 -I tools/notices.py --runtime 10.0.15 --android-runtime 36.1.118 [--packages DIR] [--packs-dir DIR] [--check]
"""
import argparse
import hashlib
import json
import os
import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
LOCKS = [ROOT / "src" / "Twp.Desktop" / "packages.lock.json", ROOT / "src" / "Twp.Android" / "packages.lock.json"]
ANDROID_API = "36"
OUT = ROOT / "THIRD-PARTY-NOTICES.txt"
BUNDLED = ROOT / "tools" / "notices"

COPYLEFT = re.compile(r"\b(A?GPL|LGPL|MPL|EPL|CDDL|EUPL|OSL|SSPL)\b", re.I)
# Copyleft names spelled out in a license text (checked in the package's own license, not in bundled notices).
COPYLEFT_TEXT = re.compile(r"GENERAL PUBLIC LICENSE|Mozilla Public License|European Union Public Licen[cs]e|"
                           r"Eclipse Public License|Common Development and Distribution License|Server Side Public License", re.I)
# Packages whose license is a file (no SPDX expression): each one reviewed by hand and listed with what it is and the
# SHA-256 of the reviewed text (normalized as read()); a changed text in a new version must be reviewed again.
REVIEWED_FILE_LICENSES = {
    # ANGLE (Google) license, reviewed 25.11.2026 (Avalonia.Angle.Windows.Natives 2.1.27548.20260419)
    "avalonia.angle.windows.natives": ("BSD-3-Clause", "9844c04b89eb2c53d9f9536fd6aeca21e13756e92a4b288099c1eaf090039b08"),
}
PERMISSIVE = {"MIT", "BSD-2-Clause", "BSD-3-Clause", "Apache-2.0", "ISC", "Zlib", "OFL-1.1"}

MIT_TEXT = """Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE."""

LICENSE_FILES = ("LICENSE.txt", "LICENSE.TXT", "LICENSE", "LICENSE.md", "license.txt", "licence.md", "License.txt")
NOTICE_FILES = ("THIRD-PARTY-NOTICES.txt", "THIRD-PARTY-NOTICES.TXT", "ThirdPartyNotices.txt")

# License texts the packages do not ship, taken from the projects' repositories (the copyright line next to the
# license text is the one the license asks to keep; the nuspec copyright is only a package description).
OWN_TEXT = {
    "avalonia": "avalonia-licence.md",          # every Avalonia.* package (github.com/AvaloniaUI/Avalonia/licence.md)
    "tmds.dbus.protocol": "tmds-dbus-COPYING",  # github.com/tmds/Tmds.DBus/COPYING
    "zxing.net": "zxing-net-COPYING",           # 0.4.4: github.com/micjahn/ZXing.Net/COPYING (the package ships none)
}

LINE = "=" * 40  # fits the About window without wrapping

# Sections ("%% <name> NOTICES AND INFORMATION BEGIN HERE") of the runtimes' notices that carry a copyleft license
# text, each reviewed: the notices of the runtimes are reproduced as Microsoft publishes them and also cover SDK build
# tools that are not part of Laterna. A new such section (after a runtime update) fails until it is reviewed.
KNOWN_COPYLEFT_SECTIONS = {
    "gnu/binutils": "GPL-3.0; the assembler/linker of the .NET for Android SDK, a build tool, not in the APK",
}
SECTION = re.compile(r"^%% (.+?) NOTICES,? AND INFORMATION BEGIN HERE\s*$", re.M | re.I)


def check_runtime_notices(title: str, text: str) -> None:
    """Fails on a section of a runtime's notices with a copyleft license text that is not reviewed."""
    starts = list(SECTION.finditer(text))
    for i, m in enumerate(starts):
        body = text[m.end():starts[i + 1].start() if i + 1 < len(starts) else len(text)]
        if COPYLEFT_TEXT.search(body) and m.group(1).strip().lower() not in KNOWN_COPYLEFT_SECTIONS:
            raise SystemExit(f"Copyleft text in the section {m.group(1)!r} of the notices of {title}: review it and add it "
                             "to KNOWN_COPYLEFT_SECTIONS")

# NOTICE files of Apache-2.0 projects inside the AndroidX/Kotlin bindings (section 4 d), taken from their repositories
# (the bindings' own notices carry only the license text): (title, file in tools/notices/, URL).
UPSTREAM_NOTICES = [
    ("Kotlin standard library (Xamarin.Kotlin.StdLib)", "kotlin-NOTICE.txt", "https://github.com/JetBrains/kotlin/tree/master/license"),
    ("kotlinx.coroutines (Xamarin.KotlinX.Coroutines.*)", "kotlinx-coroutines-NOTICE.txt", "https://github.com/Kotlin/kotlinx.coroutines/tree/master/license"),
    ("kotlinx.serialization (Xamarin.KotlinX.Serialization.*)", "kotlinx-serialization-NOTICE.txt", "https://github.com/Kotlin/kotlinx.serialization/tree/master/license"),
    ("ZXing (ported by ZXing.Net)", "zxing-NOTICE.txt", "https://github.com/zxing/zxing/blob/master/NOTICE"),
]


def norm(text: str) -> str:
    """LF line ends, no trailing spaces, no BOM; stable across Windows/Linux checkouts."""
    text = text.lstrip("﻿").replace("\r\n", "\n").replace("\r", "\n")
    return "\n".join(l.rstrip() for l in text.split("\n")).strip("\n")


def read(path: Path) -> str:
    return norm(path.read_text(encoding="utf-8", errors="replace"))


def find_file(directory: Path, names) -> Path | None:
    present = {p.name: p for p in directory.iterdir() if p.is_file()}
    for n in names:
        if n in present:
            return present[n]
    lower = {k.lower(): v for k, v in present.items()}
    for n in names:
        if n.lower() in lower:
            return lower[n.lower()]
    return None


def packages_from_lock() -> list[tuple[str, str]]:
    """Every package of both heads, once per (name, version)."""
    found: set[tuple[str, str]] = set()
    for lock in LOCKS:
        data = json.loads(lock.read_text(encoding="utf-8"))
        for deps in data["dependencies"].values():
            for name, info in deps.items():
                if info.get("type") == "Project":
                    continue
                found.add((name, info["resolved"]))
    return sorted(found, key=lambda kv: (kv[0].lower(), kv[1]))


def nuspec(pkg_dir: Path, name: str) -> dict:
    path = next(pkg_dir.glob("*.nuspec"), None)
    if path is None:
        raise SystemExit(f"No .nuspec for {name} in {pkg_dir}")
    root = ET.parse(path).getroot()
    ns = {"n": root.tag.split("}")[0].strip("{")} if root.tag.startswith("{") else {}
    meta = root.find("n:metadata", ns) if ns else root.find("metadata")

    def get(tag):
        el = meta.find(f"n:{tag}", ns) if ns else meta.find(tag)
        return el

    lic = get("license")
    repo = get("repository")
    return {
        "license_type": lic.get("type") if lic is not None else None,
        "license": (lic.text or "").strip() if lic is not None else None,
        "license_url": (get("licenseUrl").text or "").strip() if get("licenseUrl") is not None else "",
        "project_url": (get("projectUrl").text or "").strip() if get("projectUrl") is not None else "",
        "repo_url": repo.get("url", "") if repo is not None else "",
        "copyright": (get("copyright").text or "").strip() if get("copyright") is not None else "",
        "authors": (get("authors").text or "").strip() if get("authors") is not None else "",
    }


def package_section(name: str, version: str, packages: Path) -> tuple[str, str, str]:
    """The package's head lines, its license text and the notices it ships."""
    pkg_dir = packages / name.lower() / version.lower()
    if not pkg_dir.is_dir():
        raise SystemExit(f"Package {name} {version} is not in {packages} (run dotnet restore first)")
    m = nuspec(pkg_dir, name)
    expr = m["license"] if m["license_type"] == "expression" else None
    if expr and COPYLEFT.search(expr):
        raise SystemExit(f"Copyleft license in {name} {version}: {expr}")
    if m["license_type"] != "expression":
        # A license file or only a licenseUrl: allowed only after a review (a new package must be added by hand).
        reviewed = REVIEWED_FILE_LICENSES.get(name.lower())
        if reviewed is None:
            raise SystemExit(f"{name} {version} has no SPDX license expression: review its license and add it to "
                             "REVIEWED_FILE_LICENSES")
        lic_file = pkg_dir / m["license"] if m["license_type"] == "file" else find_file(pkg_dir, LICENSE_FILES)
        spdx, digest = reviewed
        if lic_file is None or not lic_file.is_file() or hashlib.sha256(read(lic_file).encode()).hexdigest() != digest:
            raise SystemExit(f"The license text of {name} {version} differs from the reviewed one: review it and update "
                             "REVIEWED_FILE_LICENSES")
    else:
        lic_file = find_file(pkg_dir, LICENSE_FILES)
        spdx = expr or ""
    if expr and not all(part in PERMISSIVE for part in re.split(r"\s+(?:OR|AND)\s+", expr.strip("()"))):
        raise SystemExit(f"Unknown license expression in {name} {version}: {expr} (add it to PERMISSIVE after review)")
    own = OWN_TEXT.get(name.lower()) or (OWN_TEXT["avalonia"] if name.lower().startswith("avalonia.")
                                          and name.lower() not in ("avalonia.angle.windows.natives", "avalonia.buildservices") else None)
    if own is not None:
        text = read(BUNDLED / own)
    elif lic_file is not None and lic_file.is_file():
        text = read(lic_file)
    elif expr == "MIT":
        holder = m["copyright"] or f"Copyright (c) {m['authors']}"
        text = f"MIT License\n\n{holder}\n\n{MIT_TEXT}"
    else:
        raise SystemExit(f"No license text for {name} {version} (license: {m['license']!r})")
    if COPYLEFT_TEXT.search(text) or COPYLEFT.search(text.split("\n", 1)[0]):
        raise SystemExit(f"Copyleft license text in {name} {version}")
    url = m["project_url"] or m["repo_url"] or f"https://www.nuget.org/packages/{name}/{version}"
    url = re.sub(r"[?&]utm_[^#]*$", "", url)  # tracking parameters say nothing to the reader
    head = [LINE, f"{name} {version}", f"License: {spdx}", f"URL: {url}"]
    if m["copyright"]:
        head.append(m["copyright"])
    head.append(LINE)
    notices = find_file(pkg_dir, NOTICE_FILES)
    extra = read(notices) if notices else ""
    return "\n".join(head), text, extra


def generate(packages: Path, runtime: str, packs: Path, android_runtime: str) -> str:
    parts = [
        "THIRD-PARTY SOFTWARE NOTICES AND INFORMATION",
        "",
        "Laterna (unofficial app: wallpapers from Telegram channels) for Windows and Android includes, or is built with, the",
        "components listed below (both apps in one list). Build-time packages (Microsoft.NET.ILLink.Tasks,",
        "Avalonia.BuildServices) and native assets for other platforms (Linux, macOS, WebAssembly) are listed for",
        "completeness.",
        "",
        "Source code of the SkiaSharp and HarfBuzzSharp native libraries, including files under the Mozilla Public",
        "License 1.1, is available at https://github.com/mono/SkiaSharp and https://github.com/mono/skia.",
        "",
        "The notices of the .NET and .NET for Android runtimes are reproduced as published by Microsoft; they also cover",
        "SDK build tools (for example GNU binutils, GPL-3.0) that are not part of Laterna and are not distributed with it.",
        "",
        "This software is based in part on the work of the Independent JPEG Group.",
        "Portions of this software are copyright © The FreeType Project (www.freetype.org). All rights reserved.",
        "",
    ]
    extras: list[tuple[str, str]] = []
    licenses: dict[str, str] = {}  # a license text given in full once (the AndroidX bindings share one)
    for name, version in packages_from_lock():
        head, text, extra = package_section(name, version, packages)
        if text in licenses:
            parts.append(head + f"\n\nLicense text: the same as for {licenses[text]} above.\n")
        else:
            licenses[text] = f"{name} {version}"
            parts.append(head + "\n\n" + text + "\n")
        if extra:
            extras.append((f"{name} {version}", extra))

    # Assets compiled into Laterna without a NuGet package.
    parts.append("\n".join([LINE, "Lucide icons (line icons drawn in the app)",
                            "License: ISC", "URL: https://lucide.dev", LINE]) + "\n\n" + read(BUNDLED / "lucide-LICENSE.txt") + "\n")
    parts.append("\n".join([LINE, "Inter font (bundled through Avalonia.Fonts.Inter)", "License: OFL-1.1",
                            "URL: https://github.com/rsms/inter", LINE]) + "\n\n" + read(BUNDLED / "inter-LICENSE.txt") + "\n")

    for title, file, url in UPSTREAM_NOTICES:
        parts.append("\n".join([LINE, f"NOTICE of {title}", "License: Apache-2.0", f"URL: {url}", LINE]) + "\n\n" + read(BUNDLED / file) + "\n")

    runtime_dir = packages / "microsoft.netcore.app.runtime.win-x64" / runtime
    lic = find_file(runtime_dir, ("LICENSE.TXT",)) if runtime_dir.is_dir() else None
    tpn = find_file(runtime_dir, NOTICE_FILES) if runtime_dir.is_dir() else None
    if lic is None or tpn is None:
        raise SystemExit(f".NET runtime pack {runtime} not found in {runtime_dir} (publish once for win-x64)")
    parts.append("\n".join([LINE, f".NET runtime {runtime} (Microsoft.NETCore.App, bundled into Laterna.exe)", "License: MIT",
                            "URL: https://github.com/dotnet/runtime", LINE]) + "\n\n" + read(lic) + "\n")

    # The runtime inside the APK: .NET for Android (Mono.Android, its Mono host) and the Mono runtime.
    android_notices: list[tuple[str, str]] = []
    for pack, version, title, url in [
        (f"Microsoft.Android.Runtime.{ANDROID_API}.android", android_runtime, f".NET for Android {android_runtime} (Mono.Android, in the APK)",
         "https://github.com/dotnet/android"),
        (f"Microsoft.Android.Runtime.Mono.{ANDROID_API}.android-arm64", android_runtime, f".NET for Android {android_runtime} Mono host (in the APK)",
         "https://github.com/dotnet/android"),
        ("Microsoft.NETCore.App.Runtime.Mono.android-arm64", runtime, f".NET runtime {runtime} for Android (Mono, in the APK)",
         "https://github.com/dotnet/runtime"),
    ]:
        pack_dir = packs / pack / version
        plic = find_file(pack_dir, ("LICENSE.TXT",)) if pack_dir.is_dir() else None
        ptpn = find_file(pack_dir, NOTICE_FILES) if pack_dir.is_dir() else None
        if plic is None:
            raise SystemExit(f"{pack} {version} not found in {packs} (dotnet workload install android)")
        # The test APK also carries x64 (emulators): its packs must say the same, or they would need their own blocks.
        twin = packs / pack.replace("-arm64", "-x64") / version
        if pack.endswith("-arm64") and twin.is_dir():
            tl, tt = find_file(twin, ("LICENSE.TXT",)), find_file(twin, NOTICE_FILES)
            if (tl and read(tl)) != read(plic) or (tt and read(tt)) != (ptpn and read(ptpn)):
                raise SystemExit(f"The x64 pack of {pack} {version} has other license or notices texts than arm64")
        if COPYLEFT_TEXT.search(read(plic)):
            raise SystemExit(f"Copyleft license text in {pack} {version}")
        parts.append("\n".join([LINE, title, "License: MIT", f"URL: {url}", LINE]) + "\n\n" + read(plic) + "\n")
        if ptpn is not None:
            android_notices.append((title.split(" (")[0], read(ptpn)))

    # Notices of third-party code inside the runtime / packages (native Skia, HarfBuzz, ANGLE, zlib...). The runtime
    # comes first, so the full block carries its name (build-only packages ship the same text).
    seen: dict[str, str] = {}
    # Windows native assets before other platforms: the full block is named after what Laterna for Windows ships.
    extras.sort(key=lambda e: (".NativeAssets." in e[0] and ".Win32" not in e[0], e[0].lower()))
    for title, text in [(f".NET runtime {runtime}", read(tpn))] + android_notices:
        check_runtime_notices(title, text)
    for title, text in [(f".NET runtime {runtime}", read(tpn))] + android_notices + extras:
        if text in seen:
            parts.append("\n".join([LINE, f'Third-party notices of {title}: same as "Third-party notices of {seen[text]}" above', LINE]) + "\n")
            continue
        seen[text] = title
        parts.append("\n".join([LINE, f"Third-party notices of {title}", LINE]) + "\n\n" + text + "\n")
    parts.append("(Generated by tools/notices.py from src/Twp.Desktop/packages.lock.json and src/Twp.Android/packages.lock.json;"
                 " do not edit by hand.)")
    return "\n".join(parts).rstrip("\n") + "\n"


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--runtime", required=True, help="Microsoft.NETCore.App runtime pack version, e.g. 10.0.15")
    ap.add_argument("--android-runtime", required=True, help="Microsoft.Android.Runtime pack version (the workload's), e.g. 36.1.118")
    ap.add_argument("--packages", default=os.environ.get("NUGET_PACKAGES") or str(Path.home() / ".nuget" / "packages"))
    dotnet_root = os.environ.get("DOTNET_ROOT") or str(Path.home() / ".dotnet")
    ap.add_argument("--packs-dir", default=str(Path(dotnet_root) / "packs"), help="the SDK's packs folder (workload packs)")
    ap.add_argument("--check", action="store_true", help="fail if the committed file differs")
    a = ap.parse_args()
    for v in (a.runtime, a.android_runtime):
        if not re.fullmatch(r"\d+\.\d+\.\d+(-[0-9A-Za-z.]+)?", v):
            raise SystemExit(f"Bad runtime version: {v}")
    text = generate(Path(a.packages), a.runtime, Path(a.packs_dir), a.android_runtime)
    if a.check:
        current = norm(OUT.read_text(encoding="utf-8")) + "\n" if OUT.exists() else ""
        if current != text:
            print("THIRD-PARTY-NOTICES.txt is out of date: run tools/notices.py and commit it.", file=sys.stderr)
            return 1
        print(f"THIRD-PARTY-NOTICES.txt is up to date ({len(packages_from_lock())} packages).")
        return 0
    OUT.write_text(text, encoding="utf-8", newline="\n")
    print(f"Wrote {OUT.name}: {len(packages_from_lock())} packages, {len(text) // 1024} KB.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
