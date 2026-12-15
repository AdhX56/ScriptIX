#!/usr/bin/env python3
"""scriptix ship / scan --ship / ssh --ship: reports and logs also go to a collector; the originals stay."""
from pathlib import Path
import glob, os, shutil, subprocess, tarfile, tempfile
from render import render

ROOT = Path(__file__).resolve().parents[1]
tpl = (ROOT / "src/ScriptIX.Core/Packaging/scriptix.sh").read_text()
bad = 0
def check(name, ok, extra=""):
    global bad
    print(("ok   " if ok else "FAIL ") + name)
    if not ok:
        bad += 1; print("     " + extra[:1800].replace("\\n", "\n").replace("\n", "\n     "))

for w in ("scriptix ship DEST", "--ship DEST", "--ship-when always|fail"):
    check(f"help mentions {w}", w in tpl.split("usage() {", 1)[1].split("\nEOF", 1)[0])
if os.geteuid() != 0:
    print("skip running (run as root)"); raise SystemExit(1 if bad else 0)

LIB = Path("/usr/share/scriptix/scripts"); STATE = Path("/var/lib/scriptix")
FAKE = {"ssh": '''#!/bin/sh
for a in "$@"; do [ "$a" = "-G" ] && exit 255; done
for a in "$@"; do last=$a; done
host=''; prev=''
for a in "$@"; do host=$prev; prev=$a; done
case "$host" in down*) echo "ssh: connection refused" >&2; exit 255 ;; esac
case "$last" in
  "mkdir -p "*) mkdir -p "/tmp/fake-collector/$host/${last#mkdir -p }" ;;
  *) mkdir -p "/tmp/fakessh-home/$host" && cd "/tmp/fakessh-home/$host" && exec sh -c "$last" ;;
esac
''', "scp": '''#!/bin/sh
files=''
while [ $# -gt 1 ]; do
  case "$1" in -o|-i|-P) shift 2 ;; -*) shift ;; *) files="$files $1"; shift ;; esac
done
dest=$1; host=${dest%%:*}; dir=${dest#*:}
case "$host" in down*) echo "scp: refused" >&2; exit 255 ;; esac
mkdir -p "/tmp/fake-collector/$host/$dir" && cp $files "/tmp/fake-collector/$host/$dir/"
'''}
can_fake = not any(Path("/usr/bin", n).exists() for n in FAKE)
pre = (LIB.exists(), STATE.exists())
LIB.mkdir(parents=True, exist_ok=True)
cmd = LIB.parent / "scriptix-test-cmd.sh"
script = LIB / "scriptix_t25.sh"
try:
    cmd.write_text(tpl.replace("{{PKGVERSION}}", "test"))
    render([("T-1", "true"), ("T-2", "false")], str(script), readonly=1)
    if can_fake:
        for n, b in FAKE.items():
            Path("/usr/bin", n).write_text(b); Path("/usr/bin", n).chmod(0o755)
    for shell in [s for s in ("dash", "bash") if shutil.which(s)]:
        tag = f"[{shell}] "
        def sx(*a, cwd="/"):
            return subprocess.run([shell, str(cmd), *a], stdin=subprocess.DEVNULL, text=True, capture_output=True, cwd=cwd)
        with tempfile.TemporaryDirectory(prefix="sx-shipc-") as td:
            coll = Path(td) / "c1"; coll2 = Path(td) / "c2"
            shutil.rmtree(STATE / "runs" / "t25", ignore_errors=True)
            r = sx("scan", "t25", "-q", "--ship", str(coll))
            check(tag + "scan --ship sends the scan's reports to a folder", r.returncode == 1 and len(glob.glob(str(coll / "*.tgz"))) == 1, r.stdout + r.stderr)
            r = sx("ship", str(coll2), "t25")
            arch = glob.glob(str(coll2 / "*.tgz"))
            check(tag + "scriptix ship DEST NAME sends the last run", r.returncode == 0 and len(arch) == 1 and "Shipped" in r.stdout, r.stdout + r.stderr)
            if arch:
                names = tarfile.open(arch[0]).getnames()
                check(tag + "the archive holds the results csv", any(n.startswith("results_") for n in names), str(names))
            check(tag + "the originals stay", len(glob.glob(str(STATE / "runs" / "t25" / "scriptix_*" / "results_*.csv"))) >= 1)
            shutil.rmtree(coll2, ignore_errors=True)
            r = sx("ship", "--ship-when", "fail", str(coll2), "t25")
            check(tag + "--ship-when fail ships the last run because it had a failure", len(glob.glob(str(coll2 / "*.tgz"))) == 1, r.stdout + r.stderr)
            for bad_d in ("nocolon", "../x", "a b"):
                r = sx("ship", bad_d, "t25")
                check(tag + f"bad destination {bad_d!r} is refused (exit 2)", r.returncode == 2, r.stdout + r.stderr)
            r = sx("ship", "t25")
            check(tag + "ship without a destination is refused (exit 2)", r.returncode == 2)
            r = sx("ship", "/proc/nope/x", "t25")
            check(tag + "an unwritable destination warns and exits 0", r.returncode == 0 and "WARNING" in r.stderr, r.stdout + r.stderr)
            if can_fake:
                shutil.rmtree("/tmp/fake-collector", ignore_errors=True)
                shutil.rmtree(STATE / "hosts", ignore_errors=True)
                r = sx("ssh", "-y", "--no-syslog", "--ship", "coll@vault:logs/in", "--ship", "down7:/x", "root@h1", cwd=td)
                got = glob.glob("/tmp/fake-collector/coll@vault/logs/in/*.tgz")
                check(tag + "ssh --ship sends each server's results to the collector; a dead collector only warns",
                      len(got) == 1 and "WARNING: could not ship to down7:/x" in r.stderr and r.returncode == 1, r.stdout + r.stderr)
                shutil.rmtree("/tmp/fake-collector", ignore_errors=True)
                r = sx("ssh", "-y", "--no-syslog", "--ship-when", "fail", "--ship", "coll@vault:logs", "root@h1", cwd=td)
                check(tag + "ssh --ship-when fail ships (the check has a failing rule)", len(glob.glob("/tmp/fake-collector/coll@vault/logs/*.tgz")) == 1, r.stdout + r.stderr)
finally:
    cmd.unlink(missing_ok=True); script.unlink(missing_ok=True)
    if can_fake:
        for n in FAKE:
            Path("/usr/bin", n).unlink(missing_ok=True)
    for d in ("/tmp/fake-collector", "/tmp/fakessh-home"):
        shutil.rmtree(d, ignore_errors=True)
    shutil.rmtree(STATE / "hosts", ignore_errors=True)
    shutil.rmtree(STATE / "runs" / "t25", ignore_errors=True)
    if not pre[0]:
        shutil.rmtree(LIB.parent, ignore_errors=True)
    if not pre[1]:
        shutil.rmtree(STATE, ignore_errors=True)
print("ALL OK" if not bad else f"FAILED ({bad})")
raise SystemExit(1 if bad else 0)
