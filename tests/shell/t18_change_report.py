#!/usr/bin/env python3
"""docs/engineering/CHANGE_REPORT.md must ship with the project and stay current: it exists, names the current version, carries a
'Last updated' date, is linked from the README, and every file path in its 'Files changed' table exists."""
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
FAILS = []


def check(name, ok, detail=""):
    print(("ok   " if ok else "FAIL ") + name + ("" if ok else "  " + detail))
    if not ok:
        FAILS.append(name)


rep = ROOT / "docs" / "engineering" / "CHANGE_REPORT.md"
check("report exists", rep.is_file(), str(rep))
if rep.is_file():
    text = rep.read_text(encoding="utf-8")
    version = re.search(r'Version = "([^"]+)"', (ROOT / "src/ScriptIX.Core/Domain/Models.cs").read_text()).group(1)
    check("report names the current version", f"ScriptIX {version}" in text.splitlines()[0], text.splitlines()[0])
    check("report has a 'Last updated: YYYY-MM-DD' line", re.search(r"^Last updated: \d{4}-\d{2}-\d{2}$", text, re.M) is not None)
    check("README links the report", "docs/engineering/CHANGE_REPORT.md" in (ROOT / "README.md").read_text(encoding="utf-8"))
    sect = text.split("## Files changed", 1)[1].split("\n## ", 1)[0] if "## Files changed" in text else ""
    paths = re.findall(r"^\| `([^`]+)`", sect, re.M)
    check("'Files changed' lists files", len(paths) > 0)
    missing = [p for p in paths if not (ROOT / p).exists()]
    check("every listed file exists", not missing, ", ".join(missing))
print("ALL OK" if not FAILS else "FAILED: " + ", ".join(FAILS))
raise SystemExit(1 if FAILS else 0)
