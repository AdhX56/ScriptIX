#!/usr/bin/env python3
"""Bugs must be easy to spot: --debug trace, and a loud report when a run stops before its report."""
from pathlib import Path
import glob, os, shutil, subprocess, tempfile
from render import render

bad = 0
def check(name, ok, extra=""):
    global bad
    print(("ok   " if ok else "FAIL ") + name)
    if not ok:
        bad += 1; print("     " + extra[:1500].replace("\n", "\n     "))

def run(shell, script, args, cwd):
    return subprocess.run([shell, str(script)] + args, cwd=cwd, stdin=subprocess.DEVNULL, text=True, capture_output=True)

def first(root, pat):
    g = glob.glob(str(root / "scriptix_apply_*" / pat))
    return Path(g[0]) if g else None

def clean(root):
    for d in glob.glob(str(root / "scriptix_apply_*")):
        shutil.rmtree(d, ignore_errors=True)

for shell in [s for s in ("dash", "bash") if shutil.which(s)]:
    tag = f"[{shell}] "
    with tempfile.TemporaryDirectory(prefix="sx-diag-") as td:
        root = Path(td)
        s = root / "ro.sh"
        render([("A-1", "echo SECRETWORD-OUTPUT"), ("B-1", "false")], str(s), readonly=1)
        r = run(shell, s, ["-y", "--debug", "--ticket", "T-1"], root)
        d = first(root, "debug_*.txt")
        t = d.read_text() if d else ""
        check(tag + "--debug writes debug_*.txt with settings and each item result",
              d is not None and "settings version=" in t and "ticket=T-1" in t and "item 1 A-1 -> PASS" in t and "item 2 B-1 -> FAIL" in t, r.stdout + r.stderr + t)
        check(tag + "debug file has the steps and no command output", "step commands" in t and "step report" in t and "SECRETWORD" not in t, t)
        clean(root)
        r = run(shell, s, ["-y"], root)
        check(tag + "no debug file without --debug", first(root, "debug_*.txt") is None)
        clean(root)

        # simulate a crash right before the report is written
        c = root / "crash.sh"
        c.write_text(s.read_text().replace("step report\nfinish", "step report\nexit 9\nfinish"))
        r = run(shell, c, ["-y"], root)
        a = first(root, "audit_*.txt")
        at = a.read_text() if a else ""
        check(tag + "a run that stops early says so (exit code kept, step named, audit event)",
              r.returncode == 9 and "stopped before it wrote its report" in r.stderr and "last step: report" in r.stderr and "event=aborted" in at and 'step="report"' in at,
              r.stdout + r.stderr + at)
        clean(root)
        r = run(shell, s, ["-y"], root)
        check(tag + "a normal run does not report an abort", "stopped before it wrote" not in r.stderr + r.stdout)
print("ALL OK" if not bad else f"FAILED ({bad})")
raise SystemExit(1 if bad else 0)
