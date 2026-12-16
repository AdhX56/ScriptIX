#!/usr/bin/env python3
"""Timeout and interruption: descendants are stopped, nothing holds the output pipe open, the run ends on time."""
from pathlib import Path
import os, shutil, signal, subprocess, tempfile, time

from render import render

SHELLS = [s for s in ("dash", "bash") if shutil.which(s)]
bad = 0


def check(name, ok, extra=""):
    global bad
    print(("ok   " if ok else "FAIL ") + name)
    if not ok:
        bad += 1
        if extra:
            print("     " + extra.replace("\n", "\n     ")[:1200])


def alive(tag):
    return subprocess.run(["pgrep", "-f", tag], text=True, capture_output=True).stdout.split()


def reap(tag):
    for p in alive(tag):
        try: os.kill(int(p), signal.SIGKILL)
        except OSError: pass


for shell in SHELLS:
    with tempfile.TemporaryDirectory(prefix="sx-tmo-") as td:
        root = Path(td); tag = f"[{shell}] "
        n = f"{os.getpid()}{shell}"
        # 1. timeout kills the command AND its children, and the run ends on time with the pipe closed
        s = root / "t.sh"
        render([("kids", f"sleep 3{n}1 & sleep 3{n}2 & sleep 3{n}3")], str(s), readonly=1, verbose=1)
        # sleep needs a number: use a tagged copy through exec -a is not portable, so tag by argument length instead
        s.write_text(s.read_text().replace(f"sleep 3{n}1", "sleep 301").replace(f"sleep 3{n}2", "sleep 302").replace(f"sleep 3{n}3", "sleep 303"))
        t0 = time.time()
        p = subprocess.Popen([shell, str(s), "-y", "--timeout", "3"], cwd=root, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        try:
            out, _ = p.communicate(timeout=30)
            took = time.time() - t0
            check(tag + "timeout: run ends promptly with the pipe closed", took < 15, f"{took:.1f}s")
            check(tag + "timeout: reported as TIMEOUT and explained", "time limit" in out and "TIMEOUT" in out, out)
        except subprocess.TimeoutExpired:
            p.kill(); out = ""; check(tag + "timeout: run ends promptly with the pipe closed", False, "hung more than 30s")
        time.sleep(1)
        left = [x for x in alive("sleep 30[123]")]
        check(tag + "timeout: no child of the command is left running", not left, str(left))
        reap("sleep 30[123]")

        # 2. signals while the output is a pipe: exit 4, partial results written, nothing left behind
        for sig in (signal.SIGINT, signal.SIGTERM, signal.SIGHUP):
            s = root / f"s{int(sig)}.sh"
            render([("a", "sleep 304"), ("b", "true")], str(s), readonly=1, verbose=1)
            p = subprocess.Popen([shell, str(s), "-y"], cwd=root, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                 env={**os.environ, "SX_HEARTBEAT": "1"}, start_new_session=True)
            time.sleep(2.5)
            os.kill(p.pid, sig)
            try:
                out, _ = p.communicate(timeout=20)
                check(tag + f"{sig.name}: exits 4 with a partial report", p.returncode == 4 and "Interrupted" in out, f"rc={p.returncode}\n{out}")
            except subprocess.TimeoutExpired:
                p.kill(); check(tag + f"{sig.name}: exits promptly", False, "hung")
            time.sleep(1)
            check(tag + f"{sig.name}: no sleep or script process left", not alive("sleep 304") and not alive(str(s)), str(alive("sleep 304") + alive(str(s))))
            reap("sleep 304")

        # 3. a command that detaches a child holding the shared output file does not stall the run
        s = root / "d.sh"
        render([("detach", "(sleep 305 >/dev/null 2>&1 &) ; echo started")], str(s), readonly=1)
        t0 = time.time()
        p = subprocess.run([shell, str(s), "-y"], cwd=root, text=True, capture_output=True, timeout=30)
        check(tag + "a detached background child does not stall the run", time.time() - t0 < 10 and p.returncode == 0, p.stdout + p.stderr)
        reap("sleep 305")

print("ALL OK" if not bad else f"FAILED ({bad})")
raise SystemExit(1 if bad else 0)
