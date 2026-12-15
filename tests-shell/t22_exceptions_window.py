#!/usr/bin/env python3
"""Accepted-risk exceptions (with owner, reason, expiry) and the change window."""
from pathlib import Path
import datetime, glob, json, os, shutil, subprocess, tempfile
from render import render

bad = 0
def check(name, ok, extra=""):
    global bad
    print(("ok   " if ok else "FAIL ") + name)
    if not ok:
        bad += 1; print("     " + extra[:1800].replace("\n", "\n     "))

def run(shell, script, args, cwd):
    return subprocess.run([shell, str(script)] + args, cwd=cwd, stdin=subprocess.DEVNULL, text=True, capture_output=True)

def clean(root):
    for d in glob.glob(str(root / "scriptix_*")):
        shutil.rmtree(d, ignore_errors=True)

today = datetime.date.today()
future = (today + datetime.timedelta(days=30)).isoformat()
past = (today - datetime.timedelta(days=2)).isoformat()
ROOT = os.geteuid() == 0

for shell in [s for s in ("dash", "bash") if shutil.which(s)]:
    tag = f"[{shell}] "
    with tempfile.TemporaryDirectory(prefix="sx-exc-") as td:
        root = Path(td)
        m_a, m_b, m_c = root / "a.txt", root / "b.txt", root / "c.txt"
        s = root / "ro.sh"
        render([("RULE-A", f"touch '{m_a}'; false"), ("RULE-B", f"touch '{m_b}'; false"), ("RULE-C", f"touch '{m_c}'; true")],
               str(s), readonly=1)
        exf = root / "exceptions.conf"
        exf.write_text(f"# accepted risks\nRULE-A | {future} | alice | legacy app needs it | CHG-1\n"
                       f"RULE-B|{past}|bob|old waiver|CHG-2\n")
        exf.chmod(0o600)
        r = run(shell, s, ["-y", "--exceptions", str(exf), "--no-syslog"], root)
        out = glob.glob(str(root / "scriptix_apply_*"))
        check(tag + "an active exception skips the rule: it does not run, reason and owner are logged",
              not m_a.exists() and "accepted by alice until" in r.stdout and "legacy app needs it" in r.stdout and "(EXCEPTION)" in r.stdout, r.stdout + r.stderr)
        check(tag + "an expired exception does not hide the rule: it runs and warns",
              m_b.exists() and "expired on" in r.stdout and m_c.exists(), r.stdout)
        j = json.loads(Path(glob.glob(out[0] + "/summary_*.json")[0]).read_text()) if out else {}
        check(tag + "summary counts applied and expired exceptions; skipped includes the waived rule",
              j.get("exceptions_applied") == 1 and j.get("exceptions_expired") == 1 and j.get("skipped") == 1 and j.get("failed") == 1, str(j))
        au = Path(glob.glob(out[0] + "/audit_*.txt")[0]).read_text() if out else ""
        check(tag + "audit records exception use without the free-text reason",
              "event=exception_applied id=RULE-A" in au and "event=exception_expired id=RULE-B" in au and "legacy app" not in au, au)
        clean(root)

        bad_date = root / "bad.conf"
        bad_date.write_text("RULE-A|soon|alice|no date|\n"); bad_date.chmod(0o600)
        m_a.unlink(missing_ok=True)
        r = run(shell, s, ["-y", "--exceptions", str(bad_date)], root)
        check(tag + "an exception without a valid date is ignored with a warning (rule runs)",
              m_a.exists() and "no valid date" in r.stdout, r.stdout)
        clean(root)

        r = run(shell, s, ["-y", "--exceptions", str(root / "missing.conf")], root)
        check(tag + "a missing --exceptions file is refused (exit 3)", r.returncode == 3 and "not found" in r.stderr, r.stdout + r.stderr)
        clean(root)

        if ROOT:
            exf.chmod(0o666)
            m_a.unlink(missing_ok=True)
            r = run(shell, s, ["-y", "--exceptions", str(exf)], root)
            check(tag + "a world-writable exceptions file is refused (exit 3, nothing ran)",
                  r.returncode == 3 and "REFUSED" in r.stderr and not m_a.exists(), r.stdout + r.stderr)
            clean(root)
            exf.chmod(0o600)
            r = run(shell, s, ["--preflight", "--exceptions", str(exf)], root)
            check(tag + "preflight shows the exceptions file", "exceptions file" in r.stdout and "PASS" in r.stdout, r.stdout)

        # --- change window -----------------------------------------------------------------
        now = datetime.datetime.now()
        def win(a, b):
            return f"{(now + datetime.timedelta(minutes=a)).strftime('%H:%M')}-{(now + datetime.timedelta(minutes=b)).strftime('%H:%M')}"
        for bad_w in ("9:00-10:00", "25:00-26:00", "10:00-10:00", "abc"):
            r = run(shell, s, ["--window", bad_w], root)
            check(tag + f"--window {bad_w} is rejected (exit 2)", r.returncode == 2, r.stdout + r.stderr)
        if ROOT:
            cfg = root / "cfg"; cfg.mkdir(); (cfg / "a.conf").write_text("x\n")
            mk = root / "ran.txt"
            ap = root / "apply.sh"
            render([("W-1", f"touch '{mk}'")], str(ap), snapshot_roots=[str(cfg)])
            out_w = win(120, 180)
            r = run(shell, ap, ["-y", "--no-syslog", "--window", out_w], root)
            check(tag + "outside the window: refused, exit 3, nothing ran, no output folder",
                  r.returncode == 3 and "Outside the change window" in r.stderr and not mk.exists() and not glob.glob(str(root / "scriptix_apply_*")), r.stdout + r.stderr)
            r = run(shell, ap, ["--preflight", "--window", out_w], root)
            check(tag + "preflight FAILs outside the window", r.returncode == 3 and "change window" in r.stdout, r.stdout)
            r = run(shell, ap, ["-y", "--no-syslog", "--window", win(-60, 60)], root)
            check(tag + "inside the window: runs", r.returncode == 0 and mk.exists(), r.stdout + r.stderr)
            clean(root); mk.unlink(missing_ok=True)
            r = run(shell, ap, ["-y", "--no-syslog", "--dry-run", "--window", out_w], root)
            check(tag + "a dry run is allowed outside the window", r.returncode == 0 and not mk.exists(), r.stdout + r.stderr)
            clean(root)
            # a window that crosses midnight
            a, b = win(-30, 30).split("-")
            r = run(shell, ap, ["-y", "--no-syslog", "--window", f"{b}-{a}"], root)  # the complement
            check(tag + "a window that wraps past midnight is honoured (complement of 'now' refuses)", r.returncode == 3, r.stdout + r.stderr)
            clean(root)
print("ALL OK" if not bad else f"FAILED ({bad})")
raise SystemExit(1 if bad else 0)
