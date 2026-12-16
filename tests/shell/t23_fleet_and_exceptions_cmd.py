#!/usr/bin/env python3
"""scriptix exceptions add/list/remove, and the ssh rollout stop (--max-fail), with a fake ssh that runs locally."""
from pathlib import Path
import os, shutil, subprocess, tempfile
from render import render

ROOT = Path(__file__).resolve().parents[2]
tpl = (ROOT / "src/ScriptIX.Core/Packaging/scriptix.sh").read_text()
bad = 0
def check(name, ok, extra=""):
    global bad
    print(("ok   " if ok else "FAIL ") + name)
    if not ok:
        bad += 1; print("     " + extra[:1800].replace("\n", "\n     "))

for w in ("scriptix exceptions", "--max-fail N", "--continue-on-fail", "--window HH:MM-HH:MM"):
    check(f"help mentions {w}", w in tpl.split("usage() {", 1)[1].split("\nEOF", 1)[0])

if os.geteuid() != 0:
    print("skip running the command (run as root)")
    raise SystemExit(1 if bad else 0)

LIB = Path("/usr/share/scriptix/scripts"); STATE = Path("/var/lib/scriptix"); ETC = Path("/etc/scriptix")
FAKE = Path("/usr/bin/ssh")
pre = (LIB.exists(), STATE.exists(), ETC.exists(), FAKE.exists())
backup_exc = ETC / "exceptions.conf"
saved = backup_exc.read_bytes() if backup_exc.exists() else None
LIB.mkdir(parents=True, exist_ok=True)
cmd = LIB.parent / "scriptix-test-cmd.sh"
script = LIB / "scriptix_t23.sh"
try:
    cmd.write_text(tpl.replace("{{PKGVERSION}}", "test"))
    render([("T-1", "true")], str(script), readonly=1)
    if backup_exc.exists():
        backup_exc.unlink()
    for shell in [s for s in ("dash", "bash") if shutil.which(s)]:
        tag = f"[{shell}] "
        def sx(*a, cwd="/"):
            return subprocess.run([shell, str(cmd), *a], stdin=subprocess.DEVNULL, text=True, capture_output=True, cwd=cwd)
        # --- exceptions command ----------------------------------------------------------
        r = sx("exceptions")
        check(tag + "exceptions list with none says so", r.returncode == 0 and "No exceptions" in r.stdout, r.stdout + r.stderr)
        r = sx("exceptions", "add", "RULE-1", "--until", "2099-12-31", "--reason", "legacy | app", "--owner", "alice", "--ticket", "CHG-5")
        check(tag + "add works", r.returncode == 0 and "Exception added" in r.stdout, r.stdout + r.stderr)
        mode = oct(backup_exc.stat().st_mode & 0o777) if backup_exc.exists() else ""
        check(tag + "the file is root-only (0600) and the reason cannot inject a field", mode == "0o600" and backup_exc.read_text().count("RULE-1|2099-12-31|alice|legacy / app|CHG-5") == 1, backup_exc.read_text() if backup_exc.exists() else "missing")
        r = sx("exceptions", "add", "OLD-1", "--until", "2001-01-01", "--reason", "x")
        check(tag + "a date in the past is refused", r.returncode == 2 and "past" in r.stderr, r.stdout + r.stderr)
        r = sx("exceptions", "add", "NODATE", "--reason", "x")
        check(tag + "an exception must expire (no --until: refused)", r.returncode == 2, r.stdout + r.stderr)
        r = sx("exceptions", "add", "NOREASON", "--until", "2099-01-01")
        check(tag + "a reason is required", r.returncode == 2 and "reason" in r.stderr, r.stdout + r.stderr)
        r = sx("exceptions", "add", "RULE-1", "--until", "2099-06-30", "--reason", "renewed", "--owner", "alice")
        txt = backup_exc.read_text()
        check(tag + "adding the same rule again replaces it (one line)", txt.count("RULE-1|") == 1 and "renewed" in txt and "legacy" not in txt, txt)
        r = sx("exceptions", "list")
        check(tag + "list shows state and owner", "RULE-1" in r.stdout and "active" in r.stdout and "alice" in r.stdout, r.stdout)
        r = sx("exceptions", "remove", "NOPE")
        check(tag + "removing an unknown rule fails (exit 2)", r.returncode == 2, r.stdout + r.stderr)
        r = sx("exceptions", "remove", "RULE-1")
        check(tag + "remove works", r.returncode == 0 and "RULE-1|" not in backup_exc.read_text(), r.stdout + r.stderr)
        backup_exc.unlink(missing_ok=True)

        # --- ssh rollout stop, with a fake ssh -------------------------------------------
        if FAKE.exists():
            print("skip fleet test: a real ssh is installed"); continue
        FAKE.write_text('''#!/bin/sh
for a in "$@"; do [ "$a" = "-G" ] && exit 255; done
for a in "$@"; do last=$a; done
host=''; prev=''
for a in "$@"; do host=$prev; prev=$a; done
case "$host" in down*) exit 255 ;; esac
mkdir -p "/tmp/fakessh-home/$host" && cd "/tmp/fakessh-home/$host" && exec sh -c "$last"
''')
        FAKE.chmod(0o755)
        with tempfile.TemporaryDirectory(prefix="sx-fleet-") as td:
            shutil.rmtree(STATE / "hosts", ignore_errors=True)
            r = sx("ssh", "-y", "--no-syslog", "--max-fail", "1", "root@h1", "root@down2", "root@h3", "root@h4", cwd=td)
            check(tag + "a failed server stops the rollout: the rest are NOT STARTED, exit 3",
                  r.returncode == 3 and "STOPPED" in r.stdout and r.stdout.count("NOT STARTED") == 2 and "h1" in r.stdout, r.stdout + r.stderr)
            r = sx("ssh", "-y", "--no-syslog", "--continue-on-fail", "root@h1", "root@down2", "root@h3", cwd=td)
            check(tag + "--continue-on-fail tries every server", "NOT STARTED" not in r.stdout and r.returncode == 3 and r.stdout.count("T-1") >= 2, r.stdout + r.stderr)
            r = sx("ssh", "-y", "--no-syslog", "root@h1", "root@h3", cwd=td)
            check(tag + "all servers fine: exit 0", r.returncode == 0, r.stdout + r.stderr)
            r = sx("ssh", "--max-fail", "x", "root@h1", cwd=td)
            check(tag + "--max-fail needs a number (exit 2)", r.returncode == 2, r.stdout + r.stderr)
            r = sx("ssh", "--window", "9-10", "root@h1", cwd=td)
            check(tag + "--window is validated (exit 2)", r.returncode == 2, r.stdout + r.stderr)
        FAKE.unlink(missing_ok=True)
        shutil.rmtree('/tmp/fakessh-home', ignore_errors=True)
finally:
    cmd.unlink(missing_ok=True); script.unlink(missing_ok=True)
    if not pre[3]:
        FAKE.unlink(missing_ok=True)
    shutil.rmtree(STATE / "hosts", ignore_errors=True)
    shutil.rmtree(STATE / "runs" / "t23", ignore_errors=True)
    if saved is not None:
        backup_exc.write_bytes(saved); backup_exc.chmod(0o600)
    else:
        backup_exc.unlink(missing_ok=True)
    if not pre[2]:
        shutil.rmtree(ETC, ignore_errors=True)
    if not pre[0]:
        shutil.rmtree(LIB.parent, ignore_errors=True)
    if not pre[1]:
        shutil.rmtree(STATE, ignore_errors=True)
print("ALL OK" if not bad else f"FAILED ({bad})")
raise SystemExit(1 if bad else 0)
