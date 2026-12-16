#!/usr/bin/env python3
"""Enterprise controls: audit trail, JSON summary, --preflight, disk gate, --prod integrity gate, --ticket."""
from pathlib import Path
import glob, json, os, shutil, subprocess, tempfile

from render import render

SHELLS = [s for s in ("dash", "bash") if shutil.which(s)]
ROOT = os.geteuid() == 0
bad = 0


def check(name, ok, extra=""):
    global bad
    print(("ok   " if ok else "FAIL ") + name)
    if not ok:
        bad += 1
        if extra:
            print("     " + extra.replace("\n", "\n     ")[:1500])


def run(shell, script, args, cwd, env=None):
    e = dict(os.environ)
    e.update(env or {})
    return subprocess.run([shell, str(script)] + args, cwd=cwd, stdin=subprocess.DEVNULL,
                          text=True, capture_output=True, env=e)


def one(path, pattern):
    g = glob.glob(str(path / pattern))
    return Path(g[0]) if g else None


for shell in SHELLS:
    with tempfile.TemporaryDirectory(prefix="sx-ent-") as td:
        root = Path(td)
        cfg = root / "cfg"; cfg.mkdir(); (cfg / "a.conf").write_text("x\n")
        tag = f"[{shell}] "

        # --- preflight: ready, and refuses a changed script -------------------------------
        s = root / "ro.sh"
        render([("OK-1", "true")], str(s), readonly=1)
        r = run(shell, s, ["--preflight"], root)
        check(tag + "preflight reports READY and exits 0", r.returncode == 0 and "READY:" in r.stdout and "script integrity" in r.stdout, r.stdout + r.stderr)
        check(tag + "preflight changed nothing (no output folder)", not glob.glob(str(root / "scriptix_*")))
        t = root / "tampered.sh"
        t.write_text(s.read_text() + "\n# tampered\n")
        r = run(shell, t, ["--preflight"], root)
        check(tag + "preflight flags a changed script as NOT READY (exit 3)", r.returncode == 3 and "CHANGED" in r.stdout and "NOT READY" in r.stdout, r.stdout)
        r = run(shell, s, ["--preflight"], root, {"SX_MINFREE_MB": "999999999"})
        check(tag + "preflight fails on low disk space", r.returncode == 3 and "disk space" in r.stdout and "FAIL" in r.stdout, r.stdout)

        # --- ticket validation ------------------------------------------------------------
        r = run(shell, s, ["--ticket", "bad;rm -rf /"], root)
        check(tag + "unsafe --ticket is rejected (exit 2)", r.returncode == 2, r.stdout + r.stderr)
        r = run(shell, s, ["--ticket", "x" * 65], root)
        check(tag + "over-long --ticket is rejected (exit 2)", r.returncode == 2)

        # --- checks run: audit + summary + exit code 1 ------------------------------------
        s2 = root / "ro2.sh"
        render([("PASS-1", "true"), ("FAIL-1", "false")], str(s2), readonly=1)
        r = run(shell, s2, ["-y", "--ticket", "CHG0012345", "--no-syslog"], root)
        out = one(root, "scriptix_apply_*")
        sm = one(out, "summary_*.json") if out else None
        au = one(out, "audit_*.txt") if out else None
        check(tag + "failed check exits 1 and writes summary + audit", r.returncode == 1 and sm and au, r.stdout + r.stderr)
        if sm and au:
            j = json.loads(sm.read_text())
            check(tag + "summary is valid JSON with counts, ticket and exit code",
                  j["passed"] == 1 and j["failed"] == 1 and j["exit_code"] == 1 and j["ticket"] == "CHG0012345"
                  and j["dry_run"] is False and j["planned"] == 2 and j["schema"] == 1 and len(j["script_sha256"]) == 64, str(j))
            a = au.read_text()
            check(tag + "audit file names host, operator, ticket and events",
                  "ticket=CHG0012345" in a and "operator=" in a and "event=started" in a and "event=finished" in a, a)
            check(tag + "audit file carries no command text", "false" not in a.replace("failed=1", "") and "PASS-1" not in a, a)
        shutil.rmtree(out, ignore_errors=True) if out else None

        # --- dry run summary ----------------------------------------------------------------
        r = run(shell, s2, ["--dry-run", "-y"], root)
        out = one(root, "scriptix_apply_*")
        sm = one(out, "summary_*.json") if out else None
        j = json.loads(sm.read_text()) if sm else {}
        check(tag + "dry run is marked dry_run in the summary", j.get("dry_run") is True, r.stdout + r.stderr)
        shutil.rmtree(out, ignore_errors=True) if out else None

        if not ROOT:
            print("skip modifying-run controls (run as root)")
            continue

        # --- modifying run: snapshot + audit events + rolled-back summary -------------------
        marker = root / "ran.txt"
        s3 = root / "apply.sh"
        render([("CHANGE", f"echo changed > '{cfg / 'a.conf'}'"), ("BOOM", "false")], str(s3),
               snapshot_roots=[str(cfg)])
        r = run(shell, s3, ["-y", "--ticket", "CHG-77", "--no-syslog"], root)
        out = one(root, "scriptix_apply_*")
        j = json.loads(one(out, "summary_*.json").read_text()) if out and one(out, "summary_*.json") else {}
        a = one(out, "audit_*.txt").read_text() if out and one(out, "audit_*.txt") else ""
        check(tag + "failed change run rolls back: exit 5, summary says rolled_back",
              r.returncode == 5 and j.get("rolled_back") is True and j.get("exit_code") == 5, r.stdout + r.stderr)
        check(tag + "audit records snapshot and rollback events",
              all(x in a for x in ("event=snapshot_ready", "event=rollback_started", "event=rollback_finished", "event=finished")), a)
        check(tag + "the config file was put back", (cfg / "a.conf").read_text() == "x\n")
        shutil.rmtree(out, ignore_errors=True) if out else None

        # --- low disk gate stops before any change ------------------------------------------
        s4 = root / "gate.sh"
        render([("TOUCH", f"touch '{marker}'")], str(s4), snapshot_roots=[str(cfg)])
        r = run(shell, s4, ["-y"], root, {"SX_MINFREE_MB": "999999999"})
        check(tag + "low disk space refuses the run before any change (exit 3)",
              r.returncode == 3 and not marker.exists() and "free" in r.stderr and not glob.glob(str(root / "scriptix_apply_*")), r.stdout + r.stderr)

        # --- --prod refuses a changed script -------------------------------------------------
        host = subprocess.run(["hostname"], text=True, capture_output=True).stdout.strip()
        host = "".join(c if c.isalnum() or c in "._-" else "_" for c in host) or "unknown"
        s5 = root / "prod.sh"
        render([("TOUCH", f"touch '{marker}'")], str(s5), snapshot_roots=[str(cfg)])
        good = run(shell, s5, ["--prod", "--allow-unsigned", "-y", "--confirm-host", host, "--no-syslog"], root)
        check(tag + "--prod with an untouched script runs", good.returncode == 0 and marker.exists(), good.stdout + good.stderr)
        marker.unlink(missing_ok=True)
        for d in glob.glob(str(root / "scriptix_apply_*")):
            shutil.rmtree(d, ignore_errors=True)
        s5.write_text(s5.read_text() + "\ntouch /tmp/should-not-exist-sx\n")
        r = run(shell, s5, ["--prod", "--allow-unsigned", "-y", "--confirm-host", host, "--no-syslog"], root)
        check(tag + "--prod refuses a script changed after generation (exit 3, nothing ran)",
              r.returncode == 3 and "REFUSED" in r.stderr and not marker.exists() and not glob.glob(str(root / "scriptix_apply_*")), r.stdout + r.stderr)

print("ALL OK" if not bad else f"FAILED ({bad})")
raise SystemExit(1 if bad else 0)
