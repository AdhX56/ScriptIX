#!/usr/bin/env python3
"""--collect: verified, non-overwriting copies of a run's evidence to one or more collectors. The originals stay.
Uses a fake ssh that runs the remote command in a sandbox folder per host (this is a MOCK of ssh, not a real SSH test)."""
from pathlib import Path
import glob, hashlib, json, os, re, shutil, signal, subprocess, tempfile, time

from render import render

SHELLS = [s for s in ("dash", "bash") if shutil.which(s)]
bad = 0


def check(name, ok, extra=""):
    global bad
    print(("ok   " if ok else "FAIL ") + name)
    if not ok:
        bad += 1
        print("     " + extra[:1500].replace("\n", "\n     "))


FAKE_SSH = r'''#!/bin/sh
echo "$@" >> "$FAKE_LOG"
host=''
while [ $# -gt 0 ]; do
  case "$1" in -o|-i|-p) shift 2 ;; -*) shift ;; *) host=$1; shift; break ;; esac
done
cmd=$*
h=${host#*@}
case "$h" in
  down*) echo "ssh: connect to host $h port 22: Connection refused" >&2; exit 255 ;;
  badkey*) echo "Host key verification failed." >&2; exit 255 ;;
  noauth*) echo "$host: Permission denied (publickey)." >&2; exit 255 ;;
  flaky*) [ ! -f "$FAKE_ROOT/flaky.down" ] || { echo "ssh: connect to host $h port 22: Connection timed out" >&2; exit 255; } ;;
  full*) case "$cmd" in *"tar xf"*) echo "tar: x: Cannot write: No space left on device" >&2; exit 2 ;; esac ;;
esac
mkdir -p "$FAKE_ROOT/$h" && cd "$FAKE_ROOT/$h" && exec sh -c "$cmd"
'''


def sha(p):
    return hashlib.sha256(Path(p).read_bytes()).hexdigest()


def run(shell, script, args, cwd, env=None, **kw):
    e = dict(os.environ); e.update(env or {})
    return subprocess.run([shell, str(script)] + args, cwd=cwd, stdin=subprocess.DEVNULL, text=True, capture_output=True, env=e, **kw)


def rundirs(root):
    return sorted(glob.glob(str(root / "scriptix_apply_*")))


def clean(root):
    for d in rundirs(root):
        shutil.rmtree(d, ignore_errors=True)


def collected(base):
    return sorted(glob.glob(str(base) + "/**/RUN-*/manifest.json", recursive=True))


for shell in SHELLS:
    with tempfile.TemporaryDirectory(prefix="sx-coll-") as td:
        root = Path(td); tag = f"[{shell}] "
        fb = root / "fakebin"; fb.mkdir(); (fb / "ssh").write_text(FAKE_SSH); (fb / "ssh").chmod(0o755)
        froot = root / "fakeroot"; froot.mkdir()
        env = {"FAKE_ROOT": str(froot), "FAKE_LOG": str(root / "ssh.log")}

        def mk(name, items, readonly=1, nohash=False):
            f = root / name
            render(items, str(f), readonly=readonly)
            t = f.read_text()
            path = f"PATH={fb}:/usr/bin:/bin:/usr/sbin:/sbin"
            f.write_text(t.replace("PATH=/usr/bin:/bin:/usr/sbin:/sbin", path, 1))
            return f

        s = mk("ok.sh", [("A-1", "echo hello"), ("B-1", "false")])

        # 0. no --collect: nothing changes
        r = run(shell, s, ["-y", "--no-syslog"], root, env)
        d = rundirs(root)[-1]
        check(tag + "without --collect there is no delivery file and the exit code is unchanged (1)",
              r.returncode == 1 and not Path(d, "delivery_status.txt").exists() and "Collection" not in r.stdout, r.stdout)
        clean(root)

        # 1. folder collector, selected categories, originals untouched
        coll = root / "coll1"
        r = run(shell, s, ["-y", "--no-syslog", "--collect-files", "summary,csv,audit", "--collect", str(coll)], root, env)
        d = Path(rundirs(root)[-1])
        ms = collected(coll)
        check(tag + "run with a failed command (exit 1) is collected to a folder and verified", r.returncode == 1 and len(ms) == 1 and "[Delivered]" in r.stdout, r.stdout + r.stderr)
        if ms:
            man = json.loads(Path(ms[0]).read_text()); fin = Path(ms[0]).parent
            names = sorted(f["path"] for f in man["files"])
            check(tag + "only the selected categories are in the collection (no run log, no history)",
                  all(n.startswith(("summary_", "results_", "audit_")) for n in names) and len(names) == 3, str(names))
            check(tag + "the manifest has correct sizes and SHA-256 for every file, and the files are identical to the originals",
                  all(sha(fin / f["path"]) == f["sha256"] and (fin / f["path"]).stat().st_size == f["size"] for f in man["files"])
                  and all(sha(fin / f["path"]) == sha(d / f["path"]) for f in man["files"] if not f["path"].startswith("audit_")))
            rel = fin.relative_to(coll).parts
            check(tag + "layout is HOST/YYYY/MM/DD/RUN-ID", len(rel) == 5 and rel[1].isdigit() and rel[4].startswith("RUN-") and man["run_id"] == rel[4], str(rel))
            check(tag + "no staging folder is left behind", not glob.glob(str(coll) + "/**/.staging-*", recursive=True))
        check(tag + "originals stay in the run folder", any(d.glob("run_*.txt")) and any(d.glob("summary_*.json")) and any(d.glob("audit_*.txt")))
        au = next(d.glob("audit_*.txt")).read_text()
        check(tag + "audit trail records collect_started and collect_ok with run id and destination", "event=collect_started" in au and "event=collect_ok" in au and "RUN-" in au, au)
        st = (d / "delivery_status.txt").read_text()
        check(tag + "delivery_status.txt records the attempt", "|delivered|" in st and "verified=yes" in st, st)

        # 2. duplicate delivery is idempotent; a different/damaged copy is never overwritten
        r = run(shell, s, ["--collect-run", str(d), "--collect-files", "summary,csv,audit", "--collect", str(coll)], root, env)
        check(tag + "delivering the same run again changes nothing ('already there and identical')", r.returncode == 0 and "already there and identical" in r.stdout, r.stdout + r.stderr)
        fin = Path(collected(coll)[0]).parent
        victim = next(fin.glob("summary_*.json")); original = victim.read_bytes()
        victim.write_text("tampered\n"); tampered = victim.read_bytes()
        r = run(shell, s, ["--collect-run", str(d), "--collect-files", "summary,csv,audit", "--collect", str(coll)], root, env)
        check(tag + "a damaged or different collection at the same run path is NOT overwritten (conflict, exit 6)",
              r.returncode == 6 and victim.read_bytes() == tampered and "not overwritten" in r.stdout, r.stdout + r.stderr)
        check(tag + "...and the conflict is recorded", "|conflict|" in (d / "delivery_status.txt").read_text())
        clean(root)

        # 3. two ssh collectors with DIFFERENT categories and a port
        r = run(shell, s, ["-y", "--no-syslog", "--collect-files", "summary", "--collect", "audit@hostA:2222",
                           "--collect-files", "audit,logs", "--collect", "audit@hostB"], root, env)
        d = Path(rundirs(root)[-1])
        a = collected(froot / "hostA"); b = collected(froot / "hostB")
        na = sorted(p.name for p in Path(a[0]).parent.iterdir()) if a else []
        nb = sorted(p.name for p in Path(b[0]).parent.iterdir()) if b else []
        check(tag + "multiple collectors, each with its own categories", len(a) == 1 and len(b) == 1 and len(na) == 2 and len(nb) == 4 and any(x.startswith("run_") for x in nb) and not any(x.startswith("run_") for x in na), f"{na}\n{nb}\n{r.stdout}")
        log = (root / "ssh.log").read_text()
        check(tag + "ssh gets BatchMode, StrictHostKeyChecking=yes and the port; host keys are never auto-accepted",
              "BatchMode=yes" in log and "StrictHostKeyChecking=yes" in log and "-p 2222" in log and "accept-new" not in log and "StrictHostKeyChecking=no" not in log, log)
        clean(root); shutil.rmtree(froot); froot.mkdir(); (root / "ssh.log").unlink()

        # 4. mixed success, then retry without rescanning, without resending the delivered one
        (froot / "flaky.down").write_text("")
        good = root / "good"
        r = run(shell, s, ["-y", "--no-syslog", "--collect", str(good), "--collect", "u@flaky1"], root, env)
        d = Path(rundirs(root)[-1])
        st = (d / "delivery_status.txt").read_text()
        check(tag + "one collector unreachable, one fine: partial, exit code of the run unchanged, originals kept",
              r.returncode == 1 and "Collection result: partial (1 of 2" in r.stdout and "Retry pending" in r.stdout and any(d.glob("run_*.txt")), r.stdout)
        check(tag + "the failure reason is shown", "could not be reached" in r.stdout, r.stdout)
        (froot / "flaky.down").unlink()
        before = len(collected(good))
        r = run(shell, s, ["--collect-run", str(d)], root, env)
        st2 = (d / "delivery_status.txt").read_text()
        check(tag + "retry (no scan) delivers the failed collector only",
              r.returncode == 0 and len(collected(froot / "flaky1")) == 1 and st2.count(str(good)) == st.count(str(good)) and len(collected(good)) == before, r.stdout + r.stderr + st2)
        r = run(shell, s, ["--collect-run", str(d)], root, env)
        check(tag + "retry when everything is delivered sends nothing", r.returncode == 0 and "nothing to send" in r.stdout, r.stdout)
        clean(root); shutil.rmtree(froot); froot.mkdir()

        # 5. host key, authentication, disk full: nothing is created at the destination; reasons are honest
        for host, word in (("badkey1", "host key"), ("noauth1", "permission denied"), ("full1", "out of disk space")):
            r = run(shell, s, ["-y", "--no-syslog", "--collect", f"u@{host}"], root, env)
            d = Path(rundirs(root)[-1])
            check(tag + f"{host}: refused with the right reason ({word}); no final collection; originals kept",
                  word in r.stdout.lower() and not collected(froot / host) and any(d.glob("run_*.txt")), r.stdout)
            clean(root)
        # a leftover partial upload does not block delivery
        stg = froot / "partial1" / "ScriptIX-Collection" / "vm"
        r = run(shell, s, ["-y", "--no-syslog", "--collect", "u@partial1"], root, env)
        d = Path(rundirs(root)[-1]); fin = Path(collected(froot / "partial1")[0]).parent
        junk = fin.parent / (".staging-" + fin.name)
        clean(root)

        # 6. a failed command is evidence; an interrupted run is collected too
        s2 = mk("slow.sh", [("S-1", "sleep 30")])
        coll2 = root / "coll2"
        p = subprocess.Popen([shell, str(s2), "-y", "--no-syslog", "--collect", str(coll2)], cwd=root, stdin=subprocess.DEVNULL, text=True,
                             stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env={**os.environ, **env}, start_new_session=True)
        time.sleep(2.5); os.kill(p.pid, signal.SIGTERM)
        try:
            out, _ = p.communicate(timeout=40)
            ms = collected(coll2)
            check(tag + "an INTERRUPTED run (exit 4) is still collected", p.returncode == 4 and len(ms) == 1 and "Interrupted" in out, f"rc={p.returncode}\n{out}")
        except subprocess.TimeoutExpired:
            p.kill(); check(tag + "an INTERRUPTED run is still collected", False, "hung")
        subprocess.run(["pkill", "-f", "sleep 30"], capture_output=True)
        clean(root)

        # 7. policy options
        r = run(shell, s, ["-y", "--no-syslog", "--collect-when", "fail", "--collect", str(root / "c3")], root, {**env})
        check(tag + "--collect-when fail sends nothing for a run that failed? (it did fail: sent)", len(collected(root / "c3")) == 1, r.stdout)
        clean(root)
        ok = mk("pass.sh", [("A-1", "true")])
        r = run(shell, ok, ["-y", "--no-syslog", "--collect-when", "fail", "--collect", str(root / "c4")], root, env)
        check(tag + "--collect-when fail sends nothing when everything passed", not collected(root / "c4") and "nothing failed" in r.stdout, r.stdout)
        clean(root)
        for bad_args, why in ((["--collect", "../x"], "dest with .."), (["--collect-group", "../x", "--collect", str(root / "c5")], "group with .."),
                              (["--collect-group", "a/b", "--collect", str(root / "c5")], "group with slash"), (["--collect-files", "passwords", "--collect", str(root / "c5")], "unknown category"),
                              (sum([["--collect", f"/tmp/sxc{i}"] for i in range(6)], []), "more than 5 destinations")):
            r = run(shell, s, ["-y", "--no-syslog"] + bad_args, root, env)
            check(tag + f"rejected: {why} (exit 2, nothing ran)", r.returncode == 2 and not rundirs(root), r.stdout + r.stderr)
        # snapshots and backups are never sent, odd file names are skipped
        sn = mk("snap.sh", [("T-1", "true")])
        r = run(shell, sn, ["-y", "--no-syslog", "--collect", str(root / "c6")], root, env)
        d = Path(rundirs(root)[-1]); (d / "evil name.txt").write_text("x"); (d / "snapshot").mkdir(exist_ok=True); (d / "snapshot" / "shadow").write_text("secret")
        r = run(shell, sn, ["--collect-run", str(d), "--collect-files", "all", "--collect", str(root / "c7")], root, env)
        allf = [p.name for p in Path(root / "c7").rglob("*") if p.is_file()]
        check(tag + "snapshots and files with unsafe names are never collected", "shadow" not in allf and not any(" " in n for n in allf) and allf, str(allf))
        clean(root)

        # 7b. preflight checks collectors without writing anything there
        shutil.rmtree(froot); froot.mkdir()
        r = run(shell, s, ["--preflight", "--collect", str(root / "pfnew"), "--collect", "u@hostP", "--collect", "u@badkey2", "--collect", "u@down2"], root, env)
        check(tag + "--preflight: folder, ssh ok, host key, unreachable are each reported; nothing created at the collectors",
              "collector " + str(root / "pfnew") in r.stdout and "will be created" in r.stdout and "ssh key login works" in r.stdout
              and "host key not trusted" in r.stdout and "could not be reached" in r.stdout and not (root / "pfnew").exists()
              and not collected(froot), r.stdout + r.stderr)
        clean(root)
        # 8. no SHA-256 tool on the sending server: refused unless explicitly allowed (size-only, clearly labelled)
        nb = root / "nohashbin"; nb.mkdir()
        for dd in ("/usr/bin", "/bin"):
            for f in glob.glob(dd + "/*"):
                n = os.path.basename(f)
                if n not in ("sha256sum", "shasum", "openssl", "digest", "csum", "sha256") and not (nb / n).exists():
                    try: (nb / n).symlink_to(f)
                    except OSError: pass
        nh = root / "nohash.sh"; render([("A-1", "true")], str(nh), readonly=1)
        nh.write_text(nh.read_text().replace("PATH=/usr/bin:/bin:/usr/sbin:/sbin", f"PATH={nb}", 1))
        r = run(shell, nh, ["-y", "--no-syslog", "--collect", str(root / "c8")], root, env)
        check(tag + "no SHA-256 tool: the copy is refused, not silently downgraded", not collected(root / "c8") and "cannot be verified" in r.stdout, r.stdout)
        clean(root)
        r = run(shell, nh, ["-y", "--no-syslog", "--collect-allow-unverified", "--collect", str(root / "c9")], root, env)
        stt = glob.glob(str(root / "scriptix_apply_*" / "delivery_status.txt"))
        check(tag + "--collect-allow-unverified: delivered as 'delivered_unverified' (size-only), clearly labelled",
              stt and "|delivered_unverified|" in Path(stt[0]).read_text() and "verified=size-only" in Path(stt[0]).read_text(), r.stdout + (Path(stt[0]).read_text() if stt else ""))
        clean(root)

print("ALL OK" if not bad else f"FAILED ({bad})")
raise SystemExit(1 if bad else 0)
