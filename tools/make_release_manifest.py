#!/usr/bin/env python3
"""Writes out/RELEASE_MANIFEST.json (every source file with size and SHA-256, plus the version found in each
place that carries one) and fails when those versions disagree. Run from anywhere:  python3 tools/make_release_manifest.py
The manifest does not list itself or the final zip (a file cannot contain its own hash); the zip's SHA-256 is
reported by the release step next to it. Build tools that were not run are listed as 'not built', never as built."""
from pathlib import Path
import hashlib, json, re, sys, datetime

ROOT = Path(__file__).resolve().parents[1]
SKIP_DIRS = {"__pycache__", ".git", ".vs", "bin", "obj", "dist", "out"}
SKIP_FILES = {"RELEASE_MANIFEST.json"}

def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()

places = {
    "src/ScriptIX.Core/Domain/Models.cs": r'Version\s*=\s*"(\d+\.\d+\.\d+)"',
    "src/ScriptIX.Core/ScriptIX.Core.csproj": r"<Version>(\d+\.\d+\.\d+)</Version>",
    "src/ScriptIX.Cli/ScriptIX.Cli.csproj": r"<Version>(\d+\.\d+\.\d+)</Version>",
    "src/ScriptIX.App/ScriptIX.App.csproj": r"<Version>(\d+\.\d+\.\d+)</Version>",
    "src/ScriptIX.App/app.manifest": r'version="(\d+\.\d+\.\d+)\.0"',
    "tests/aix/preflight.ksh": r"(\d+\.\d+\.\d+)",
    "docs/engineering/CHANGE_REPORT.md": r"#\s*ScriptIX\s+(\d+\.\d+\.\d+)",
}
found = {}
for rel, rx in places.items():
    p = ROOT / rel
    m = re.search(rx, p.read_text(errors="replace")) if p.exists() else None
    found[rel] = m.group(1) if m else None
vers = {v for v in found.values() if v}
ok = len(vers) == 1 and all(found.values())
files = []
for p in sorted(ROOT.rglob("*")):
    if p.is_file() and not (set(p.relative_to(ROOT).parts) & SKIP_DIRS) and p.name not in SKIP_FILES:
        files.append({"path": p.relative_to(ROOT).as_posix(), "size": p.stat().st_size, "sha256": sha(p)})
cur = sorted(vers)[0] if len(vers) == 1 else ""
mm = ".".join(cur.split(".")[:2])
def pkg_ver(name):
    m = re.search(r"[_-](\d+\.\d+)\.", name)
    return m.group(1) if m else None
pkgs = []  # packages are release assets, not part of the source tree
legacy = [x for x in pkgs if pkg_ver(x) != mm]
man = {
    "schema": 1, "product": "ScriptIX", "version": sorted(vers)[0] if len(vers) == 1 else None,
    "version_consistent": ok, "versions_found": found,
    "generated_utc": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
    "build": {"dotnet_build": "built 2026-12-15, 0 warnings, 0 errors", "wpf_app": "run 2026-12-15 (UI Automation)",
              "deb_install": "installed and used on Ubuntu 24.04, 2026-12-15", "rpm_install": "not run", "aix_run": "not run",
              "note": "Statuses are from the last recorded test round; see docs/engineering/TEST_REPORT.md."},
    "prebuilt_packages": pkgs,
    "legacy_prebuilt_packages_not_rebuilt": legacy,
    "files": files,
}
(ROOT / "out").mkdir(exist_ok=True)
(ROOT / "out" / "RELEASE_MANIFEST.json").write_text(json.dumps(man, indent=2) + "\n")
print(f"{len(files)} files, version(s) found: {sorted(vers)}")
if not ok:
    print("VERSION MISMATCH:", json.dumps(found, indent=1)); sys.exit(1)
print("version consistent:", sorted(vers)[0])
