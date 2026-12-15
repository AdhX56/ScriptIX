#!/usr/bin/env python3
"""Per-command live progress (--verbose): a start line, a heartbeat while the command runs, an end line.
The point: a slow command must be distinguishable from a stuck one, and every command must visibly start and end."""
from pathlib import Path
import os
import re
import subprocess
import tempfile
import time

from render import render

FAILS = []


def check(name, ok, detail=""):
    print(("ok   " if ok else "FAIL ") + name + ("" if ok else "  " + detail))
    if not ok:
        FAILS.append(name)


def run(sh, script, cwd, *args, hb="1"):
    t = time.time()
    r = subprocess.run([sh, str(script), "-y", *args], cwd=cwd, text=True, capture_output=True,
                       env={**os.environ, "SX_HEARTBEAT": hb}, timeout=120)
    return r, time.time() - t


def logs(cwd):
    return "\n".join(p.read_text(errors="replace") for p in Path(cwd).rglob("run_*.txt"))


def main():
    items = [
        ("fast", "echo hello"),
        ("slow", "echo begin; sleep 3; echo end"),
        ("silent", "sleep 3"),
        ("hang", "echo before; sleep 20"),
    ]
    for sh in ("dash", "bash"):
        with tempfile.TemporaryDirectory(prefix="scriptix-verbose-") as td:
            root = Path(td)
            script = root / "check.sh"
            render(items, str(script), readonly=1, verbose=1)
            r, took = run(sh, script, root, "--timeout", "5")
            out = r.stdout
            print(f"--- {sh}: rc={r.returncode} {took:.1f}s")
            check(f"{sh}: header announces live progress", "Live progress: on" in out, out[:400])
            check(f"{sh}: every command prints a start line", len(re.findall(r"   >> started \d\d:\d\d:\d\d  shell=", out)) == 4, out)
            check(f"{sh}: every command prints an end line", len(re.findall(r"   << (finished in|stopped:)", out)) == 4, out)
            check(f"{sh}: end line carries exit code and output size", re.search(r"finished in [0-2]s, exit code 0, 6 byte\(s\) of output", out) is not None, out)
            check(f"{sh}: heartbeat appears for a slow command", re.search(r"   \.\. still running: [1-3]s \(limit 5s\)", out) is not None, out)
            check(f"{sh}: heartbeat shows the last output line", "| last: begin" in out, out)
            check(f"{sh}: heartbeat flags a silent command", "no new output for" in out, out)
            check(f"{sh}: timeout is explained", re.search(r"<< stopped: it reached the 5s time limit and was killed \(ran [5-9]s\)", out), out)
            check(f"{sh}: killed command's last output line is still shown", "| last: before" in out, out)
            check(f"{sh}: fast command gets no heartbeat", out.split("=== [2/4]")[0].count("still running") == 0, out)
            check(f"{sh}: no shell Killed/Terminated noise", all(w not in out + r.stderr for w in ("Killed", "Terminated")), r.stderr + out)
            check(f"{sh}: run took about the expected time (no process held the pipe open)", took < 20, f"{took:.1f}s")
            lg = logs(root)
            check(f"{sh}: log keeps start/end lines", len(lg) > 0 and ">> started" in lg and "<< finished" in lg, lg[:300])
            check(f"{sh}: log was actually found", len(lg) > 0, "no run_*.txt under the temp dir")
            check(f"{sh}: log does not fill with heartbeats", "still running" not in lg, lg[:300])
            check(f"{sh}: results are still correct (fast=PASS, hang=FAIL TIMEOUT)",
                  "-> PASS" in out and "-> FAIL (timed out after 5s)" in out, out)

    with tempfile.TemporaryDirectory(prefix="scriptix-quiet-") as td:
        root = Path(td)
        script = root / "check.sh"
        render(items[:3], str(script), readonly=1, verbose=1)
        r, _ = run("dash", script, root, "-q")
        check("-q: no progress lines at all", all(x not in r.stdout for x in (">> started", "<< finished", "still running", "Live progress")), r.stdout)
        check("-q: results still printed", "-> PASS" in r.stdout)

        script2 = root / "check2.sh"
        render(items[:3], str(script2), readonly=1, verbose=0)
        r, _ = run("dash", script2, root)
        check("baked off: quiet by default", ">> started" not in r.stdout)
        r, _ = run("dash", script2, root, "-v")
        check("baked off: -v turns it on", ">> started" in r.stdout and "Live progress: on" in r.stdout)
        r, _ = run("dash", script2, root, "--verbose", "--dry-run")
        check("dry-run + verbose: runs cleanly", r.returncode == 0, r.stdout + r.stderr)

        # the heartbeat interval can be tuned and defaults to 5s (times are whole seconds and a busy machine runs late,
        # so the checks only require the first line to come after about 5s, never after 1s)
        script3 = root / "check3.sh"
        render([("s", "sleep 7")], str(script3), readonly=1, verbose=1)
        r, _ = run("dash", script3, root, hb="")
        check("default interval is 5s", (lambda v: len(v) > 0 and min(v) >= 4)([int(x) for x in re.findall(r"still running: (\d+)s", r.stdout)]), r.stdout)

    # a running script must leave no heartbeat or sleep process behind when it is interrupted
    with tempfile.TemporaryDirectory(prefix="scriptix-int-") as td:
        root = Path(td)
        script = root / "check.sh"
        render([("long", "sleep 30")], str(script), readonly=1, verbose=1)
        p = subprocess.Popen(["dash", str(script), "-y"], cwd=root, text=True, stdout=subprocess.PIPE,
                             stderr=subprocess.STDOUT, env={**os.environ, "SX_HEARTBEAT": "1"})
        time.sleep(3)
        p.terminate()
        try:
            out, _ = p.communicate(timeout=20)
            check("interrupt: script exits promptly and cleanly", p.returncode == 4 and "Interrupted" in out, f"rc={p.returncode}\n{out}")
        except subprocess.TimeoutExpired:
            p.kill(); check("interrupt: script exits promptly", False, "still running after 20s")
        time.sleep(1)
        left = subprocess.run(["pgrep", "-f", str(script)], text=True, capture_output=True).stdout.split()
        check("interrupt: no orphaned script/heartbeat processes", not left, str(left))

    print("ALL OK" if not FAILS else "FAILED: " + ", ".join(FAILS))
    return 1 if FAILS else 0


if __name__ == "__main__":
    raise SystemExit(main())
