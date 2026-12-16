#!/usr/bin/env python3
"""Detached script signatures: --prod fails closed unless SCRIPT.sig verifies against a trusted key.
Includes the bypass found in review: edit a command, recompute the embedded SHA-256 and cksum."""
from pathlib import Path
import base64, glob, hashlib, json, os, re, shutil, subprocess, tempfile

from render import render, posix_cksum

SHELLS = [s for s in ("dash", "bash") if shutil.which(s)]
bad = 0


def check(name, ok, extra=""):
    global bad
    print(("ok   " if ok else "FAIL ") + name)
    if not ok:
        bad += 1
        if extra:
            print("     " + extra.replace("\n", "\n     ")[:1500])


def run(shell, script, args, cwd, env=None, path=None):
    e = dict(os.environ)
    if path:
        e["PATH"] = path
    e.update(env or {})
    return subprocess.run([shell, str(script)] + args, cwd=cwd, stdin=subprocess.DEVNULL,
                          text=True, capture_output=True, env=e)


def openssl(*a, **k):
    return subprocess.run(["openssl", *a], check=True, capture_output=True, **k)


def genkey(d, name):
    priv, pub = d / f"{name}.key", d / f"{name}.pem"
    openssl("genrsa", "-out", str(priv), "2048")
    openssl("rsa", "-in", str(priv), "-pubout", "-out", str(pub))
    return priv, pub


def sign(priv, f, sig=None):
    sig = sig or Path(str(f) + ".sig")
    raw = subprocess.run(["openssl", "dgst", "-sha256", "-sign", str(priv), str(f)], check=True, capture_output=True).stdout
    b = base64.b64encode(raw).decode()
    sig.write_text("\n".join(b[i:i + 64] for i in range(0, len(b), 64)) + "\n")
    return sig


def one(path, pattern):
    g = glob.glob(str(path / pattern))
    return Path(g[0]) if g else None


def clean(root):
    for d in glob.glob(str(root / "scriptix_apply_*")):
        shutil.rmtree(d, ignore_errors=True)


host = subprocess.run(["hostname"], text=True, capture_output=True).stdout.strip()
host = "".join(c if c.isalnum() or c in "._-" else "_" for c in host) or "unknown"
ROOT = os.geteuid() == 0

if not shutil.which("openssl"):
    print("SKIP: openssl is not installed on the test host")
    raise SystemExit(0)

for shell in SHELLS:
    with tempfile.TemporaryDirectory(prefix="sx-sig-") as td:
        root = Path(td)
        tag = f"[{shell}] "
        cfg = root / "cfg"; cfg.mkdir(); (cfg / "a.conf").write_text("x\n")
        keys = root / "keys"; keys.mkdir()
        priv, pub = genkey(keys, "good")
        priv2, pub2 = genkey(keys, "other")
        marker = root / "ran.marker"
        prod = ["--prod", "--require-signature", "-y", "--confirm-host", host, "--no-syslog", "--pubkey", str(pub)]

        def make(name, cmd="touch '%s'" % marker):
            f = root / name
            render([("TOUCH", cmd)], str(f), snapshot_roots=[str(cfg)])
            return f

        # 1. properly signed script runs, and the run records who vouched for it ----------------
        s = make("ok.sh"); sign(priv, s)
        r = run(shell, s, ["--verify-signature", "--pubkey", str(pub)], root)
        check(tag + "--verify-signature accepts a script signed by the trusted key", r.returncode == 0 and "key id" in r.stdout + r.stderr, r.stdout + r.stderr)
        r = run(shell, s, prod, root)
        check(tag + "--prod runs a signed script", r.returncode == 0 and marker.exists(), r.stdout + r.stderr)
        summ = one(root, "scriptix_apply_*/summary_*.json")
        audit = one(root, "scriptix_apply_*/audit_*.txt")
        j = json.loads(summ.read_text()) if summ else {}
        check(tag + "summary records signature=verified and a key id", j.get("signature") == "verified" and len(j.get("signature_key_id", "")) == 16, str(j))
        check(tag + "audit trail records signature_verified", bool(audit) and "event=signature_verified" in audit.read_text(), audit.read_text() if audit else "no audit")
        marker.unlink(missing_ok=True); clean(root)

        # 2. unsigned: refused, unless explicitly overridden (and the override is audited) -------
        s = make("unsigned.sh")
        r = run(shell, s, prod, root)
        check(tag + "--prod refuses an unsigned script (exit 3, nothing ran, no output folder)",
              r.returncode == 3 and "REFUSED" in r.stderr and not marker.exists() and not glob.glob(str(root / "scriptix_apply_*")), r.stdout + r.stderr)
        r = run(shell, s, prod + ["--allow-unsigned"], root)
        audit = one(root, "scriptix_apply_*/audit_*.txt"); summ = one(root, "scriptix_apply_*/summary_*.json")
        check(tag + "--allow-unsigned runs it, warns, and audits unsigned_override",
              r.returncode == 0 and marker.exists() and "WITHOUT a verified signature" in r.stderr and audit and "event=unsigned_override" in audit.read_text()
              and summ and json.loads(summ.read_text()).get("signature") == "unsigned_override", r.stdout + r.stderr)
        marker.unlink(missing_ok=True); clean(root)

        # 3. THE review bypass: change a command, recompute SX_SHA256 and SX_CKSUM ---------------
        s = make("forged.sh"); sign(priv, s)
        text = s.read_text().replace("run_item ", "touch '%s.evil'\nrun_item " % marker, 1)
        assert ".evil" in text
        head, body = text.split("#__SCRIPTIX_BODY__\n", 1)
        head = re.sub(r"SX_SHA256='[0-9a-f]+'", "SX_SHA256='%s'" % hashlib.sha256(body.encode()).hexdigest(), head)
        head = re.sub(r"SX_CKSUM='[0-9 ]+'", "SX_CKSUM='%s'" % posix_cksum(body.encode()), head)
        s.write_text(head + "#__SCRIPTIX_BODY__\n" + body)
        r = run(shell, s, ["--verify"], root)
        check(tag + "(precondition) the forged script still passes the old self-contained --verify", r.returncode == 0, r.stdout + r.stderr)
        r = run(shell, s, ["--verify-signature", "--pubkey", str(pub)], root)
        check(tag + "--verify-signature rejects the forged script (exit 1)", r.returncode == 1 and "FAILED" in r.stdout + r.stderr, r.stdout + r.stderr)
        r = run(shell, s, prod, root)
        check(tag + "--prod refuses the forged script (exit 3, nothing ran)", r.returncode == 3 and not marker.exists() and not Path(str(marker) + ".evil").exists(), r.stdout + r.stderr)
        r = run(shell, s, prod + ["--allow-unsigned"], root)
        check(tag + "--allow-unsigned does NOT override a signature that is present but wrong", r.returncode == 3 and not marker.exists(), r.stdout + r.stderr)

        # 4. header-only edit: the old scheme never covered the header at all.
        #    NOTE: code added above the gate runs before the script can check itself. That is why the
        #    installed `scriptix apply` verifies from OUTSIDE (section 9) and why the docs say so.
        s = make("hdr.sh"); sign(priv, s)
        s.write_text(s.read_text().replace("SX_CKSUM=", "SX_HDR=1\nSX_CKSUM=", 1))
        r = run(shell, s, prod, root)
        check(tag + "a change above the BODY marker is caught by the gate too", r.returncode == 3 and not marker.exists(), r.stdout + r.stderr)

        # 5. wrong key, truncated script, truncated/garbage/empty/replaced signature --------------
        s = make("wrongkey.sh"); sign(priv2, s)
        r = run(shell, s, prod, root)
        check(tag + "signed by a key that is not trusted: refused", r.returncode == 3 and not marker.exists(), r.stdout + r.stderr)

        s = make("trunc.sh"); sign(priv, s)
        s.write_bytes(s.read_bytes()[:-40])
        r = run(shell, s, prod, root)
        check(tag + "truncated script: refused", r.returncode == 3 and not marker.exists(), r.stdout + r.stderr)

        s = make("sigtrunc.sh"); sg = sign(priv, s)
        sg.write_text(sg.read_text()[:100] + "\n")
        r = run(shell, s, prod, root)
        check(tag + "truncated signature: refused", r.returncode == 3 and not marker.exists(), r.stdout + r.stderr)

        for label, content in (("garbage", "not a signature !!!\n"), ("empty", "")):
            s = make(f"sig_{label}.sh"); Path(str(s) + ".sig").write_text(content)
            r = run(shell, s, prod + ["--allow-unsigned"], root)
            check(tag + f"{label} signature file: refused even with --allow-unsigned", r.returncode == 3 and not marker.exists(), r.stdout + r.stderr)

        a = make("a.sh"); b = make("b.sh", cmd="touch '%s.b'" % marker); sign(priv, a)
        shutil.copy(str(a) + ".sig", str(b) + ".sig")
        r = run(shell, b, prod, root)
        check(tag + "a valid signature copied from a different script: refused", r.returncode == 3 and not Path(str(marker) + ".b").exists(), r.stdout + r.stderr)

        # 6. cannot verify: no trusted key, piped script, no openssl ------------------------------
        s = make("nokey.sh"); sign(priv, s)
        r = run(shell, s, ["--prod", "--require-signature", "-y", "--confirm-host", host, "--no-syslog", "--pubkey", str(keys / "missing.pem")], root)
        check(tag + "trusted key file missing: refused", r.returncode == 3 and not marker.exists(), r.stdout + r.stderr)

        s = make("piped.sh"); sign(priv, s)
        p = subprocess.run(f"cat '{s}' | {shell} -s -- --prod --require-signature -y --confirm-host {host} --no-syslog --pubkey '{pub}'", shell=True, cwd=root,
                           text=True, capture_output=True)
        check(tag + "script piped in: cannot be verified, --prod refuses", p.returncode == 3 and "piped" in p.stderr and not marker.exists(), p.stdout + p.stderr)

        nb = root / "nobin"; nb.mkdir()
        for d in ("/usr/bin", "/bin", "/usr/sbin", "/sbin"):
            for f in glob.glob(d + "/*"):
                n = nb / os.path.basename(f)
                if os.path.basename(f) != "openssl" and not n.exists():
                    try: n.symlink_to(f)
                    except OSError: pass
        s = make("noossl.sh")
        t = s.read_text(); assert "PATH=/usr/bin:/bin:/usr/sbin:/sbin" in t
        s.write_text(t.replace("PATH=/usr/bin:/bin:/usr/sbin:/sbin", "PATH=%s" % nb, 1)); sign(priv, s)
        r = run(shell, s, prod, root)
        check(tag + "no openssl on the server: --prod refuses (fail closed)", r.returncode == 3 and "openssl" in r.stderr and not marker.exists(), r.stdout + r.stderr)

        # 7. trust anchor must not be writable by others (root only) ------------------------------
        if ROOT:
            s = make("perm.sh"); sign(priv, s)
            os.chmod(pub, 0o666)
            r = run(shell, s, prod, root)
            check(tag + "a world-writable trusted key is not trusted", r.returncode == 3 and not marker.exists(), r.stdout + r.stderr)
            os.chmod(pub, 0o644)

        # 8. preflight and verify wording ---------------------------------------------------------
        s = make("pf.sh"); sign(priv, s)
        r = run(shell, s, ["--preflight", "--pubkey", str(pub)], root)
        check(tag + "--preflight shows a PASS for script signature", re.search(r"PASS\s+script signature", r.stdout) is not None, r.stdout + r.stderr)
        s2 = make("pf2.sh")
        r = run(shell, s2, ["--preflight", "--prod", "--require-signature", "--pubkey", str(pub)], root)
        check(tag + "--preflight --prod FAILS an unsigned script", re.search(r"FAIL\s+script signature", r.stdout) is not None and r.returncode == 3, r.stdout + r.stderr)
        r = run(shell, s2, ["--preflight", "--pubkey", str(pub)], root)
        check(tag + "--preflight without --require-signature: signature not required", re.search(r"PASS\s+script signature\s+not required", r.stdout) is not None, r.stdout + r.stderr)
        r = run(shell, s, ["--verify"], root)
        check(tag + "--verify says a matching hash does not prove who made the script", "not who made it" in r.stdout + r.stderr, r.stdout + r.stderr)

# ---- 10. metadata, key ids, rotation, legacy mode and the server policy ------------------------------
def with_paths(path, **rep):
    t = path.read_text()
    for k, v in rep.items():
        assert k in t, k
        t = t.replace(k, v, 1)
    head, body = t.split("#__SCRIPTIX_BODY__\n", 1)   # keep the embedded hashes honest: only the signature is under test
    head = re.sub(r"SX_SHA256='[0-9a-f]+'", "SX_SHA256='%s'" % hashlib.sha256(body.encode()).hexdigest(), head)
    head = re.sub(r"SX_CKSUM='[0-9 ]+'", "SX_CKSUM='%s'" % posix_cksum(body.encode()), head)
    path.write_text(head + "#__SCRIPTIX_BODY__\n" + body)


def sign_meta(priv, f, keyid, signer="ops@corp"):
    sig = sign(priv, f)
    body = sig.read_text()
    sig.write_text(f"# scriptix-signature 1\n# alg=rsa-sha256-pkcs1\n# keyid={keyid}\n# signer={signer}\n# generated=2026-12-15T00:00:00Z\n" + body)
    return sig


def keyid(pub):
    der = subprocess.run(["openssl", "pkey", "-pubin", "-in", str(pub), "-outform", "DER"], check=True, capture_output=True).stdout
    return hashlib.sha256(der).hexdigest()[:16]


for shell in SHELLS:
    with tempfile.TemporaryDirectory(prefix="sx-rot-") as td:
        root = Path(td); tag = f"[{shell}] "
        cfg = root / "cfg"; cfg.mkdir(); (cfg / "a.conf").write_text("x\n")
        marker = root / "ran.marker"
        tk = root / "trusted"; tk.mkdir(); os.chmod(tk, 0o755)
        old_priv, old_pub = genkey(root, "old"); new_priv, new_pub = genkey(root, "new"); evil_priv, evil_pub = genkey(root, "evil")
        shutil.copy(old_pub, tk / "old.pem")
        def mk(name):
            f = root / name
            render([("TOUCH", "touch '%s'" % marker)], str(f), snapshot_roots=[str(cfg)])
            with_paths(f, **{"SIGDIR=/etc/scriptix/trusted_keys": "SIGDIR=%s" % tk, "REQSIG=/etc/scriptix/require_signed": "REQSIG=%s" % (root / "require_signed")})
            return f
        prod = ["--prod", "--require-signature", "-y", "--confirm-host", host, "--no-syslog"]

        s = mk("m1.sh"); sign_meta(old_priv, s, keyid(old_pub))
        r = run(shell, s, ["--verify-signature"], root)
        out = r.stdout + r.stderr
        check(tag + "verification output shows key id, signer, algorithm, version and digest",
              r.returncode == 0 and keyid(old_pub) in out and "ops@corp" in out and "RSA with SHA-256" in out and "ScriptIX" in out
              and hashlib.sha256(s.read_bytes()).hexdigest() in out, out)

        s = mk("m2.sh"); sign_meta(evil_priv, s, keyid(evil_pub))
        r = run(shell, s, prod, root)
        check(tag + "unknown key id is named as such and refused", r.returncode == 3 and "unknown key id" in r.stderr and not marker.exists(), r.stdout + r.stderr)
        s = mk("m3.sh"); sign_meta(old_priv, s, keyid(old_pub)); s.write_text(s.read_text() + "\n# tampered\n")
        r = run(shell, s, prod, root)
        check(tag + "trusted key id but altered script is named as altered and refused", r.returncode == 3 and "was changed" in r.stderr and not marker.exists(), r.stdout + r.stderr)

        # rotation: trust the new key next to the old one, then retire the old one
        shutil.copy(new_pub, tk / "new.pem")
        s = mk("r_new.sh"); sign_meta(new_priv, s, keyid(new_pub))
        r = run(shell, s, prod, root)
        check(tag + "rotation: both keys trusted, a script signed with the NEW key runs", r.returncode == 0 and marker.exists(), r.stdout + r.stderr)
        marker.unlink(missing_ok=True); clean(root)
        s = mk("r_old.sh"); sign_meta(old_priv, s, keyid(old_pub))
        r = run(shell, s, prod, root)
        check(tag + "rotation: the OLD key still works while it is trusted", r.returncode == 0 and marker.exists(), r.stdout + r.stderr)
        marker.unlink(missing_ok=True); clean(root)
        (tk / "old.pem").unlink()
        r = run(shell, s, prod, root)
        check(tag + "rotation: after the old key is removed, its scripts are refused", r.returncode == 3 and not marker.exists(), r.stdout + r.stderr)

        # legacy unsigned scripts: fine without --prod, refused with --prod, never silently trusted
        s = mk("legacy.sh")
        r = run(shell, s, ["-y", "--no-syslog"], root)
        check(tag + "legacy: an unsigned script still runs without --prod", r.returncode == 0 and marker.exists(), r.stdout + r.stderr)
        marker.unlink(missing_ok=True); clean(root)
        r = run(shell, s, prod, root)
        check(tag + "legacy: the same script is refused with --prod", r.returncode == 3 and not marker.exists(), r.stdout + r.stderr)

        # server policy: require_signed makes EVERY modifying run need a signature, and --allow-unsigned is ignored
        (root / "require_signed").write_text("")
        r = run(shell, s, ["-y", "--no-syslog"], root)
        check(tag + "policy: an unsigned script is refused even without --prod", r.returncode == 3 and not marker.exists(), r.stdout + r.stderr)
        r = run(shell, s, ["-y", "--no-syslog", "--allow-unsigned"], root)
        check(tag + "policy: --allow-unsigned cannot override the server policy", r.returncode == 3 and not marker.exists(), r.stdout + r.stderr)
        r = run(shell, s, ["--dry-run", "--no-syslog"], root)
        check(tag + "policy: a dry run is still allowed", r.returncode == 0, r.stdout + r.stderr)
        s = mk("pol_ok.sh"); sign_meta(new_priv, s, keyid(new_pub))
        r = run(shell, s, ["-y", "--no-syslog"], root)
        check(tag + "policy: a signed script runs", r.returncode == 0 and marker.exists(), r.stdout + r.stderr)
        marker.unlink(missing_ok=True); clean(root)
        if ROOT:
            os.chmod(root / "require_signed", 0o666)
            r = run(shell, s, ["-y", "--no-syslog"], root)
            check(tag + "policy: a world-writable policy file is not trusted", r.returncode == 3 and not marker.exists(), r.stdout + r.stderr)

# 9. the installed command verifies from outside the script ----------------------------------------
if os.geteuid() == 0:
    ROOTD = Path(__file__).resolve().parents[2]
    tpl = (ROOTD / "src/ScriptIX.Core/Packaging/scriptix.sh").read_text()
    LIB = Path("/usr/share/scriptix/scripts"); STATE = Path("/var/lib/scriptix")
    pre = (LIB.exists(), STATE.exists())
    LIB.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="sx-pk-") as td:
        td = Path(td); tk = td / "trusted"; tk.mkdir(); os.chmod(tk, 0o755)
        priv, pub = genkey(td, "good"); priv2, pub2 = genkey(td, "other")
        shutil.copy(pub, tk / "good.pem")
        cmd = LIB.parent / "scriptix-test-sig.sh"
        cmd.write_text(tpl.replace("{{PKGVERSION}}", "test").replace("/etc/scriptix/trusted_keys", str(tk)))
        mine = LIB / "scriptix_t26.sh"
        try:
            for shell in SHELLS:
                tag = f"[{shell}] [package] "
                shutil.rmtree(STATE / "runs" / "t26", ignore_errors=True)
                def sx(*a):
                    return subprocess.run([shell, str(cmd), *a], stdin=subprocess.DEVNULL, text=True, capture_output=True, cwd="/")
                render([("T-1", "true")], str(mine), readonly=1)
                sg = Path(str(mine) + ".sig"); sg.unlink(missing_ok=True)
                r = sx("apply", "t26", "--prod", "--require-signature", "--preflight")
                check(tag + "apply --prod with no signature: refused before the script starts", r.returncode == 3 and "--require-signature was given" in r.stderr, r.stdout + r.stderr)
                r = sx("apply", "t26", "--prod", "--require-signature", "--allow-unsigned", "--preflight")
                check(tag + "apply --prod --allow-unsigned goes on to the script", "script signature" in r.stdout, r.stdout + r.stderr)
                sign(priv, mine)
                r = sx("apply", "t26", "--prod", "--require-signature", "--preflight", "--pubkey", str(tk / "good.pem"))
                check(tag + "apply with a good signature runs the script", r.returncode == 0 and "READY" in r.stdout, r.stdout + r.stderr)
                # tampered script whose own checks were removed: only the outside check can stop it
                t = mine.read_text().replace("run_item ", "touch /tmp/sx-t26-evil\nrun_item ", 1)
                mine.write_text(t)
                r = sx("apply", "t26", "-y", "--require-signature")
                check(tag + "apply refuses a tampered script even without --prod (signature present, wrong)",
                      r.returncode == 3 and "does NOT verify" in r.stderr and not Path("/tmp/sx-t26-evil").exists(), r.stdout + r.stderr)
                sign(priv2, mine)
                r = sx("apply", "t26", "--preflight", "--require-signature")
                check(tag + "apply refuses a script signed by an untrusted key", r.returncode == 3 and "does NOT verify" in r.stderr, r.stdout + r.stderr)
        finally:
            cmd.unlink(missing_ok=True); mine.unlink(missing_ok=True); Path(str(mine) + ".sig").unlink(missing_ok=True)
            shutil.rmtree(STATE / "runs" / "t26", ignore_errors=True)
            if not pre[0]: shutil.rmtree(LIB.parent, ignore_errors=True)
            if not pre[1]: shutil.rmtree(STATE, ignore_errors=True)
else:
    print("skip package checks (run as root)")


# default: signatures are OFF, --prod works without any key
for shell in SHELLS:
    with tempfile.TemporaryDirectory(prefix="sx-sig-off-") as td:
        r0 = Path(td); host = subprocess.run(["hostname"], capture_output=True, text=True).stdout.strip()
        marker = r0 / "ran.marker"
        f = r0 / "plain.sh"; render([("TOUCH", f"touch '{marker}'")], str(f), readonly=0)
        r = run(shell, f, ["--prod", "-y", "--confirm-host", host, "--no-syslog"], r0)
        check(f"[{shell}] DEFAULT: --prod runs an unsigned script, no keys needed", r.returncode == 0 and marker.exists(), r.stdout + r.stderr)
        r = run(shell, f, ["--preflight", "--prod"], r0)
        check(f"[{shell}] DEFAULT: preflight says signature is not required", "not required" in r.stdout, r.stdout)
        marker.unlink(missing_ok=True)
        r = run(shell, f, ["--prod", "--require-signature", "-y", "--confirm-host", host, "--no-syslog"], r0)
        check(f"[{shell}] --require-signature turns it on: unsigned is refused", r.returncode == 3 and not marker.exists(), r.stdout + r.stderr)
print("ALL OK" if not bad else f"FAILED ({bad})")
raise SystemExit(1 if bad else 0)
