#!/usr/bin/env python3
"""scriptix collect NAME --to DEST: the installed command hands the last run to the collection engine."""
from pathlib import Path
import glob, json, os, shutil, subprocess, tempfile
from render import render

ROOT = Path(__file__).resolve().parents[2]
tpl = (ROOT / "src/ScriptIX.Core/Packaging/scriptix.sh").read_text()
bad = 0
def check(name, ok, extra=""):
    global bad
    print(("ok   " if ok else "FAIL ") + name)
    if not ok:
        bad += 1; print("     " + extra[:1800].replace("\n", "\n     "))

h = tpl.split("usage() {", 1)[1].split("\nEOF", 1)[0]
for w in ("scriptix collect", "--to DEST", "--include CATS", "--status", "--retry"):
    check(f"help mentions {w}", w in h)
if os.geteuid() != 0:
    print("skip running (run as root)"); raise SystemExit(1 if bad else 0)

LIB = Path("/usr/share/scriptix/scripts"); STATE = Path("/var/lib/scriptix")
LIB.mkdir(parents=True, exist_ok=True)
cmd = LIB.parent / "scriptix-test-cmd30.sh"; script = LIB / "scriptix_t30.sh"
try:
    cmd.write_text(tpl.replace("{{PKGVERSION}}", "test"))
    render([("T-1", "true"), ("T-2", "false")], str(script), readonly=1)
    for shell in [s for s in ("dash", "bash") if shutil.which(s)]:
        tag = f"[{shell}] "
        def sx(*a):
            return subprocess.run([shell, str(cmd), *a], stdin=subprocess.DEVNULL, text=True, capture_output=True, cwd="/")
        with tempfile.TemporaryDirectory(prefix="sx-pc-") as td:
            c1 = Path(td) / "c1"; c2 = Path(td) / "c2"
            shutil.rmtree(STATE / "runs" / "t30", ignore_errors=True)
            sx("scan", "t30", "-q")
            r = sx("collect", "t30", "--status")
            check(tag + "--status before any delivery says nothing was sent", "Nothing was sent" in r.stdout, r.stdout + r.stderr)
            r = sx("collect", "t30", "--include", "summary,csv", "--to", str(c1), "--include", "all", "--to", str(c2))
            m1 = glob.glob(str(c1 / "**/manifest.json"), recursive=True); m2 = glob.glob(str(c2 / "**/manifest.json"), recursive=True)
            check(tag + "two destinations, different categories", r.returncode == 0 and len(m1) == 1 and len(m2) == 1
                  and len(json.load(open(m1[0]))["files"]) == 2 and len(json.load(open(m2[0]))["files"]) > 2, r.stdout + r.stderr)
            r = sx("collect", "t30", "--status")
            check(tag + "--status lists the deliveries", r.stdout.count("|delivered|") == 2, r.stdout)
            r = sx("collect", "t30", "--retry")
            check(tag + "--retry with everything delivered sends nothing, exit 0", r.returncode == 0 and "nothing to send" in r.stdout, r.stdout + r.stderr)
            check(tag + "originals stay", len(glob.glob(str(STATE / "runs" / "t30" / "*" / "results_*.csv"))) >= 1)
            for a, why in ((["collect", "t30"], "no destination"), (["collect", "t30", "--to", "../x"], "bad destination"),
                           (["collect", "t30", "--bogus"], "unknown option"), (["collect", "t30", "--to", str(c1), "--include", "passwords"], "unknown category")):
                r = sx(*a)
                check(tag + f"refused with exit 2: {why}", r.returncode == 2, r.stdout + r.stderr)
            r = sx("collect", "nosuchscript", "--to", str(c1))
            check(tag + "unknown script name is refused", r.returncode != 0, r.stdout + r.stderr)
finally:
    shutil.rmtree(STATE / "runs" / "t30", ignore_errors=True)
    for p in (cmd, script): p.unlink(missing_ok=True)
print("ALL OK" if not bad else f"FAILED ({bad})"); raise SystemExit(1 if bad else 0)
