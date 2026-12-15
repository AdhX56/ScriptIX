#!/usr/bin/env python3
"""The scriptix command inside every package exposes the 2.9.5 features: preflight, ticket, no-syslog, audit, summary."""
from pathlib import Path
import json, os, shutil, subprocess, sys, tempfile
from render import render

ROOT = Path(__file__).resolve().parents[1]
tpl = (ROOT / "src/ScriptIX.Core/Packaging/scriptix.sh").read_text()
bad = 0
def check(name, ok, extra=""):
    global bad
    print(("ok   " if ok else "FAIL ") + name)
    if not ok:
        bad += 1; print("     " + extra[:1500].replace("\n", "\n     "))

# static: every feature is documented in the command's help, and in the man page
usage = tpl.split("usage() {", 1)[1].split("\nEOF", 1)[0]
for w in ("scriptix preflight", "scriptix audit", "scriptix summary", "--ticket REF", "--no-syslog", "--debug", "interrupted, 5 rolled back"):
    check(f"help mentions {w}", w in usage)
man = (ROOT / "src/ScriptIX.Core/Packaging/Packages.cs").read_text()
for w in ("scriptix preflight", "scriptix audit", "\\-\\-ticket"):
    check(f"man page mentions {w}", w in man)

if os.geteuid() != 0:
    print("skip running the command (run as root)")
else:
    LIB = Path("/usr/share/scriptix/scripts"); STATE = Path("/var/lib/scriptix")
    pre = (LIB.exists(), STATE.exists())
    LIB.mkdir(parents=True, exist_ok=True)
    cmd = LIB.parent / "scriptix-test-cmd.sh"
    mine = LIB / "scriptix_t21.sh"
    try:
        cmd.write_text(tpl.replace("{{PKGVERSION}}", "test"))
        render([("T-1", "true"), ("T-2", "false")], str(mine), readonly=1)
        for shell in [s for s in ("dash", "bash") if shutil.which(s)]:
            tag = f"[{shell}] "
            shutil.rmtree(STATE / "runs" / "t21", ignore_errors=True)
            def sx(*a):
                return subprocess.run([shell, str(cmd), *a], stdin=subprocess.DEVNULL, text=True, capture_output=True, cwd="/")
            r = sx("preflight", "t21")
            check(tag + "scriptix preflight NAME reports READY", r.returncode == 0 and "READY:" in r.stdout, r.stdout + r.stderr)
            r = sx("audit", "t21")
            check(tag + "audit before any run says there is nothing yet", r.returncode == 3 and "no audit trail yet" in r.stderr, r.stdout + r.stderr)
            r = sx("scan", "t21", "--ticket", "CHG-9", "--no-syslog", "-q")
            check(tag + "scan --ticket --no-syslog runs (exit 1: one rule fails)", r.returncode == 1, r.stdout + r.stderr)
            r = sx("scan", "t21", "--ticket", "bad;x")
            check(tag + "scan rejects an unsafe ticket (exit 2)", r.returncode == 2, r.stdout + r.stderr)
            r = sx("audit", "t21")
            check(tag + "scriptix audit shows the ticket and events", r.returncode == 0 and "ticket=CHG-9" in r.stdout and "event=finished" in r.stdout, r.stdout + r.stderr)
            r = sx("summary", "t21")
            body = r.stdout.split("\n", 1)[1] if r.stdout.startswith("#") else r.stdout
            try:
                j = json.loads(body)
            except Exception:
                j = {}
            check(tag + "scriptix summary prints valid JSON", j.get("ticket") == "CHG-9" and j.get("failed") == 1 and j.get("exit_code") == 1, r.stdout + r.stderr)
            r = sx("apply", "t21", "--preflight")
            check(tag + "apply passes --preflight through", r.returncode == 0 and "READY:" in r.stdout, r.stdout + r.stderr)
            r = sx("ssh", "--ticket", "bad;x", "root@h1")
            check(tag + "ssh rejects an unsafe ticket (exit 2)", r.returncode == 2, r.stdout + r.stderr)
    finally:
        cmd.unlink(missing_ok=True); mine.unlink(missing_ok=True)
        shutil.rmtree(STATE / "runs" / "t21", ignore_errors=True)
        if not pre[0]:
            shutil.rmtree(LIB.parent, ignore_errors=True)
        if not pre[1]:
            shutil.rmtree(STATE, ignore_errors=True)
print("ALL OK" if not bad else f"FAILED ({bad})")
raise SystemExit(1 if bad else 0)
