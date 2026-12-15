#!/usr/bin/env python3
"""--ship: reports and logs are also sent to another folder or server; the originals stay; snapshots never leave."""
from pathlib import Path
import glob, json, os, shutil, subprocess, tarfile, tempfile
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

FAKES = {"ssh": '''#!/bin/sh
for a in "$@"; do last=$a; done
host=''; prev=''
for a in "$@"; do host=$prev; prev=$a; done
case "$host" in down*) echo "ssh: connect to host $host port 22: Connection refused" >&2; exit 255 ;; esac
case "$last" in "mkdir -p "*) mkdir -p "/tmp/fake-collector/$host/${last#mkdir -p }" ;; true) ;; *) exit 1 ;; esac
''', "scp": '''#!/bin/sh
files=''
while [ $# -gt 1 ]; do
  case "$1" in -o|-i|-P) shift 2 ;; -*) shift ;; *) files="$files $1"; shift ;; esac
done
dest=$1; host=${dest%%:*}; dir=${dest#*:}
case "$host" in down*) echo "scp: connect refused" >&2; exit 255 ;; esac
mkdir -p "/tmp/fake-collector/$host/$dir" && cp $files "/tmp/fake-collector/$host/$dir/"
'''}
can_fake = os.geteuid() == 0 and not any(Path("/usr/bin", n).exists() for n in FAKES)

try:
    if can_fake:
        for n, body in FAKES.items():
            Path("/usr/bin", n).write_text(body); Path("/usr/bin", n).chmod(0o755)
    for shell in [s for s in ("dash", "bash") if shutil.which(s)]:
        tag = f"[{shell}] "
        with tempfile.TemporaryDirectory(prefix="sx-ship-") as td:
            root = Path(td); coll = root / "collector"
            s = root / "ro.sh"
            render([("A-1", "echo hello"), ("B-1", "false")], str(s), readonly=1)

            r = run(shell, s, ["-y", "--no-syslog", "--ship", str(coll)], root)
            arch = sorted(glob.glob(str(coll / "scriptix_*.tgz")))
            sidecar = sorted(glob.glob(str(coll / "scriptix_*.tgz.sha256")))
            check(tag + "a folder destination receives the archive and its checksum; exit code unchanged (1)",
                  r.returncode == 1 and len(arch) == 1 and len(sidecar) == 1 and "Shipped" in r.stdout, r.stdout + r.stderr)
            if arch:
                names = tarfile.open(arch[0]).getnames()
                check(tag + "the archive holds log, history, csv, summary and audit",
                      all(any(n.startswith(p) for n in names) for p in ("run_", "history_", "results_", "summary_", "audit_")), str(names))
                import hashlib
                good = hashlib.sha256(Path(arch[0]).read_bytes()).hexdigest()
                check(tag + "the checksum file matches", good in Path(sidecar[0]).read_text(), Path(sidecar[0]).read_text())
            check(tag + "the originals stay on the server", len(glob.glob(str(root / "scriptix_apply_*" / "results_*.csv"))) == 1)
            au = Path(glob.glob(str(root / "scriptix_apply_*" / "audit_*.txt"))[0]).read_text()
            check(tag + "audit records the shipment", "event=ship_ok" in au, au)
            clean(root); shutil.rmtree(coll, ignore_errors=True)

            r = run(shell, s, ["-y", "--no-syslog", "--ship", str(coll), "--ship-when", "fail"], root)
            check(tag + "--ship-when fail sends when something failed", len(glob.glob(str(coll / "*.tgz"))) == 1, r.stdout)
            clean(root); shutil.rmtree(coll, ignore_errors=True)
            ok = root / "ok.sh"; render([("A-1", "true")], str(ok), readonly=1)
            r = run(shell, ok, ["-y", "--no-syslog", "--ship", str(coll), "--ship-when", "fail"], root)
            check(tag + "--ship-when fail sends nothing when everything passed", r.returncode == 0 and not glob.glob(str(coll / "*")) and "nothing was sent" in r.stdout, r.stdout)
            clean(root)

            r = run(shell, s, ["-y", "--no-syslog", "--ship", "/proc/nope/x"], root)
            au = Path(glob.glob(str(root / "scriptix_apply_*" / "audit_*.txt"))[0]).read_text()
            check(tag + "a destination that fails is a warning, audited, and does not change the exit code",
                  r.returncode == 1 and "WARNING: could not ship" in r.stdout and "event=ship_failed" in au, r.stdout + r.stderr)
            clean(root)

            for bad_d in ("host", "a b:/x", "../etc", "h:../x", ";rm:/x"):
                r = run(shell, s, ["--ship", bad_d], root)
                check(tag + f"bad destination {bad_d!r} is rejected (exit 2)", r.returncode == 2, r.stdout + r.stderr)
            r = run(shell, s, ["--ship-when", "sometimes", "--ship", str(coll)], root)
            check(tag + "bad --ship-when is rejected (exit 2)", r.returncode == 2)
            r = run(shell, s, sum([["--ship", f"/tmp/d{i}"] for i in range(6)], []), root)
            check(tag + "more than 5 destinations is rejected (exit 2)", r.returncode == 2)

            if can_fake:
                shutil.rmtree("/tmp/fake-collector", ignore_errors=True)
                r = run(shell, s, ["-y", "--no-syslog", "--ship", "backup@coll1:reports/x", "--ship", str(coll), "--ship", "down9:/r", "--ship-key", "/tmp/k", "--ship-port", "2222"], root)
                got = glob.glob("/tmp/fake-collector/backup@coll1/reports/x/*.tgz")
                check(tag + "a server destination receives it, a local one too, a dead one only warns",
                      len(got) == 1 and len(glob.glob(str(coll / "*.tgz"))) == 1 and "could not ship to down9:/r" in r.stdout and r.returncode == 1, r.stdout + r.stderr)
                clean(root)
                r = run(shell, s, ["--preflight", "--ship", "backup@coll1:reports", "--ship", "down9:/r"], root)
                check(tag + "preflight checks every collector (one PASS, one FAIL)",
                      "collector" in r.stdout and r.stdout.count("PASS") >= 1 and "down9" in r.stdout and r.returncode == 3, r.stdout)
                shutil.rmtree("/tmp/fake-collector", ignore_errors=True)
        if not can_fake:
            print("skip server destination checks (need root and no real ssh)")
finally:
    if can_fake:
        for n in FAKES:
            Path("/usr/bin", n).unlink(missing_ok=True)
        shutil.rmtree("/tmp/fake-collector", ignore_errors=True)
print("ALL OK" if not bad else f"FAILED ({bad})")
raise SystemExit(1 if bad else 0)
