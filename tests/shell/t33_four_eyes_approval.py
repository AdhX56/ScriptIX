#!/usr/bin/env python3
"""Four-eyes approval: with --require-approval or /etc/scriptix/require_approval a modifying run needs
SCRIPT.approval, made by a SECOND person's key (not the key that signed the script), for this exact script,
not expired, verifying against /etc/scriptix/approver_keys. Approvals are built here with openssl in the
format scriptix-cli approve writes; when a Linux scriptix-cli is found (out/cli-linux), it is checked too."""
from pathlib import Path
import base64, datetime, glob, hashlib, os, re, shutil, subprocess, tempfile

from render import render, posix_cksum

SHELLS = [s for s in ("dash", "bash") if shutil.which(s)]
HERE = Path(__file__).resolve().parent
CLI = HERE.parents[1] / "out" / "cli-linux" / "scriptix-cli"
bad = 0


def check(name, ok, extra=""):
    global bad
    print(("ok   " if ok else "FAIL ") + name)
    if not ok:
        bad += 1
        if extra:
            print("     " + extra.replace("\n", "\n     ")[:1500])


def run(shell, script, args, cwd):
    return subprocess.run([shell, str(script)] + args, cwd=cwd, stdin=subprocess.DEVNULL, text=True, capture_output=True)


def openssl(*a):
    return subprocess.run(["openssl", *a], check=True, capture_output=True).stdout


def genkey(d, name):
    priv, pub = d / f"{name}.key", d / f"{name}.pem"
    openssl("genrsa", "-out", str(priv), "2048")
    openssl("rsa", "-in", str(priv), "-pubout", "-out", str(pub))
    return priv, pub


def keyid(pub):
    return hashlib.sha256(openssl("pkey", "-pubin", "-in", str(pub), "-outform", "DER")).hexdigest()[:16]


def b64lines(raw):
    b = base64.b64encode(raw).decode()
    return "".join(b[i:i + 64] + "\n" for i in range(0, len(b), 64))


def sign(priv, pub, f):
    raw = subprocess.run(["openssl", "dgst", "-sha256", "-sign", str(priv), str(f)], check=True, capture_output=True).stdout
    Path(str(f) + ".sig").write_text(f"# scriptix-signature 1\n# keyid={keyid(pub)}\n# signer=author\n" + b64lines(raw))


def approve(priv, pub, f, ticket="CHG100", who="Second Person", minutes=60, sha=None, tamper=None):
    exp = (datetime.datetime.now(datetime.timezone.utc) + datetime.timedelta(minutes=minutes)).strftime("%Y%m%d%H%M")
    sha = sha or hashlib.sha256(Path(f).read_bytes()).hexdigest()
    stmt = f"scriptix-approval 1\nscript-sha256 {sha}\nticket {ticket}\napprover {who}\nexpires {exp}\n"
    raw = subprocess.run(["openssl", "dgst", "-sha256", "-sign", str(priv)], input=stmt.encode(), check=True, capture_output=True).stdout
    if tamper:
        stmt = tamper(stmt)
    Path(str(f) + ".approval").write_text(f"# ScriptIX approval\n# keyid={keyid(pub)}\n" + stmt
                                           + "-----BEGIN SIGNATURE-----\n" + b64lines(raw) + "-----END SIGNATURE-----\n")


def with_paths(path, **rep):
    t = path.read_text()
    for k, v in rep.items():
        assert k in t, k
        t = t.replace(k, v, 1)
    head, body = t.split("#__SCRIPTIX_BODY__\n", 1)
    head = re.sub(r"SX_SHA256='[0-9a-f]+'", "SX_SHA256='%s'" % hashlib.sha256(body.encode()).hexdigest(), head)
    head = re.sub(r"SX_CKSUM='[0-9 ]+'", "SX_CKSUM='%s'" % posix_cksum(body.encode()), head)
    path.write_text(head + "#__SCRIPTIX_BODY__\n" + body)


def clean(root):
    for d in glob.glob(str(root / "scriptix_apply_*")):
        shutil.rmtree(d, ignore_errors=True)


host = subprocess.run(["hostname"], text=True, capture_output=True).stdout.strip()
host = "".join(c if c.isalnum() or c in "._-" else "_" for c in host) or "unknown"
if not shutil.which("openssl"):
    print("SKIP: openssl is not installed on the test host")
    raise SystemExit(0)

for shell in SHELLS:
    with tempfile.TemporaryDirectory(prefix="sx-4eyes-") as td:
        root = Path(td); tag = f"[{shell}] "
        os.chmod(root, 0o755)
        cfg = root / "cfg"; cfg.mkdir(); (cfg / "a.conf").write_text("x\n")
        marker = root / "ran.marker"
        tk = root / "trusted"; tk.mkdir(); ak = root / "approvers"; ak.mkdir()
        os.chmod(tk, 0o755); os.chmod(ak, 0o755)
        a_priv, a_pub = genkey(root, "author"); b_priv, b_pub = genkey(root, "approver"); x_priv, x_pub = genkey(root, "outsider")
        shutil.copy(a_pub, tk / "author.pem")
        shutil.copy(b_pub, ak / "approver.pem")
        policy = root / "require_approval"

        def mk(name):
            f = root / name
            render([("TOUCH", "touch '%s'" % marker)], str(f), snapshot_roots=[str(cfg)])
            with_paths(f, **{"SIGDIR=/etc/scriptix/trusted_keys": "SIGDIR=%s" % tk,
                             "APPRDIR=/etc/scriptix/approver_keys": "APPRDIR=%s" % ak,
                             "REQAPPR=/etc/scriptix/require_approval": "REQAPPR=%s" % policy})
            return f

        base = ["-y", "--confirm-host", host, "--no-syslog"]
        need = base + ["--require-approval"]

        def refused(r):
            return r.returncode == 3 and "REFUSED" in r.stderr and not marker.exists()

        # 1. signed and approved by a second person: runs, and the audit trail names both -----------
        s = mk("ok.sh"); sign(a_priv, a_pub, s); approve(b_priv, b_pub, s)
        r = run(shell, s, need, root)
        audit = glob.glob(str(root / "scriptix_apply_*/audit_*.txt"))
        at = Path(audit[0]).read_text() if audit else ""
        check(tag + "signed + approved by a second key: runs", r.returncode == 0 and marker.exists(), r.stdout + r.stderr)
        check(tag + "audit records approval_verified with approver, ticket and author key",
              "event=approval_verified" in at and "approver=Second Person" in at and "ticket=CHG100" in at and f"author_keyid={keyid(a_pub)}" in at, at)
        check(tag + "the approval's ticket becomes the run's ticket", "ticket=CHG100 " in at, at)
        marker.unlink(missing_ok=True); clean(root)

        # 2. refusals ----------------------------------------------------------------------------
        s = mk("noappr.sh"); sign(a_priv, a_pub, s)
        r = run(shell, s, need, root)
        check(tag + "no approval: refused and told how to get one", refused(r) and "scriptix-cli approve" in r.stderr, r.stdout + r.stderr)

        s = mk("self.sh"); sign(a_priv, a_pub, s); shutil.copy(a_pub, ak / "author.pem"); approve(a_priv, a_pub, s)
        r = run(shell, s, need, root)
        check(tag + "approved with the author's own key (even if it is an approver key): refused", refused(r) and "same key" in r.stderr, r.stdout + r.stderr)
        (ak / "author.pem").unlink()

        s = mk("outsider.sh"); sign(a_priv, a_pub, s); approve(x_priv, x_pub, s)
        r = run(shell, s, need, root)
        check(tag + "approved by a key that is not an approver key: refused", refused(r), r.stdout + r.stderr)

        s = mk("expired.sh"); sign(a_priv, a_pub, s); approve(b_priv, b_pub, s, minutes=-5)
        r = run(shell, s, need, root)
        check(tag + "expired approval: refused", refused(r) and "expired" in r.stderr, r.stdout + r.stderr)

        s = mk("other.sh"); sign(a_priv, a_pub, s); approve(b_priv, b_pub, s, sha="0" * 64)
        r = run(shell, s, need, root)
        check(tag + "approval for another script: refused", refused(r) and "another script" in r.stderr, r.stdout + r.stderr)

        s = mk("edited.sh"); sign(a_priv, a_pub, s); approve(b_priv, b_pub, s, tamper=lambda t: t.replace("ticket CHG100", "ticket CHG999"))
        r = run(shell, s, need, root)
        check(tag + "approval text edited after signing (ticket changed): refused", refused(r), r.stdout + r.stderr)

        s = mk("tkt.sh"); sign(a_priv, a_pub, s); approve(b_priv, b_pub, s)
        r = run(shell, s, need + ["--ticket", "CHG555"], root)
        check(tag + "run ticket differs from the approved ticket: refused", refused(r) and "CHG100" in r.stderr, r.stdout + r.stderr)

        s = mk("unsigned.sh"); approve(b_priv, b_pub, s)
        r = run(shell, s, need + ["--allow-unsigned"], root)
        check(tag + "approved but unsigned: refused, --allow-unsigned does not help", refused(r), r.stdout + r.stderr)

        # 3. the server policy file cannot be bypassed and ignores --approver-keys ---------------------
        policy.write_text("")
        s = mk("pol.sh"); sign(a_priv, a_pub, s)
        r = run(shell, s, base, root)
        check(tag + "policy file present: an unapproved run is refused without any flag", refused(r), r.stdout + r.stderr)
        rogue = root / "rogue"; rogue.mkdir(); os.chmod(rogue, 0o755); shutil.copy(x_pub, rogue / "x.pem")
        s = mk("pol2.sh"); sign(a_priv, a_pub, s); approve(x_priv, x_pub, s)
        r = run(shell, s, base + ["--approver-keys", str(rogue)], root)
        check(tag + "policy file present: --approver-keys cannot bring in another approver", refused(r) and "ignored" in r.stderr, r.stdout + r.stderr)
        s = mk("pol3.sh"); sign(a_priv, a_pub, s); approve(b_priv, b_pub, s)
        r = run(shell, s, base, root)
        check(tag + "policy file present: a proper approval runs", r.returncode == 0 and marker.exists(), r.stdout + r.stderr)
        marker.unlink(missing_ok=True); clean(root); policy.unlink()

        # 4. off by default, read-only and dry runs need nothing, preflight reports it ---------------
        s = mk("free.sh")
        r = run(shell, s, base, root)
        check(tag + "without the policy or flag, no approval is needed", r.returncode == 0 and marker.exists(), r.stdout + r.stderr)
        marker.unlink(missing_ok=True); clean(root)
        s = mk("dry.sh")
        r = run(shell, s, need + ["--dry-run"], root)
        check(tag + "--dry-run with --require-approval needs no approval", r.returncode == 0 and not marker.exists(), r.stdout + r.stderr)
        clean(root)
        s = mk("pf.sh"); sign(a_priv, a_pub, s); approve(b_priv, b_pub, s)
        r = run(shell, s, ["--preflight", "--require-approval"], root)
        check(tag + "--preflight shows PASS approval with the approver", re.search(r"PASS\s+approval\s+approved by Second Person", r.stdout) is not None, r.stdout + r.stderr)
        s = mk("pf2.sh"); sign(a_priv, a_pub, s)
        r = run(shell, s, ["--preflight", "--require-approval"], root)
        check(tag + "--preflight shows FAIL approval when there is none", re.search(r"FAIL\s+approval", r.stdout) is not None and r.returncode == 3, r.stdout + r.stderr)

        # 5. the real scriptix-cli writes approvals the runtime accepts ---------------------------------
        if CLI.exists():
            s = mk("cli.sh"); sign(a_priv, a_pub, s)
            p = subprocess.run([str(CLI), "approve", str(s), "--key", str(b_priv), "--ticket", "CHG-7/a", "--approver", "Pat Q", "--valid", "2h"], text=True, capture_output=True)
            check(tag + "scriptix-cli approve writes SCRIPT.approval", p.returncode == 0 and Path(str(s) + ".approval").exists(), p.stdout + p.stderr)
            r = run(shell, s, need, root)
            check(tag + "an approval made by scriptix-cli is accepted by the script", r.returncode == 0 and marker.exists() and "Approved by Pat Q" in r.stdout + r.stderr, r.stdout + r.stderr)
            marker.unlink(missing_ok=True); clean(root)
            p = subprocess.run([str(CLI), "verify-approval", str(s), "--pub", str(b_pub)], text=True, capture_output=True)
            check(tag + "scriptix-cli verify-approval accepts it", p.returncode == 0 and "CHG-7/a" in p.stdout, p.stdout + p.stderr)
            p = subprocess.run([str(CLI), "approve", str(s), "--key", str(a_priv)], text=True, capture_output=True)
            check(tag + "scriptix-cli approve refuses the author's own key", p.returncode != 0 and "second person" in p.stdout + p.stderr, p.stdout + p.stderr)
        else:
            print("skip scriptix-cli round trip (no out/cli-linux/scriptix-cli)")

print("t33:", "PASS" if bad == 0 else f"{bad} FAILED")
raise SystemExit(1 if bad else 0)
