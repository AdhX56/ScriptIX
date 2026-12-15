#!/usr/bin/env python3
"""The SSH path sends the detached signature inside the remote command (base64, one line). Prove the exact command shape works,
and that the C# plumbing (whitelist, regex, placement in both transfer modes) is present."""
from pathlib import Path
import base64, os, re, shutil, subprocess, tempfile

from render import render

ROOT = Path(__file__).resolve().parents[1]
bad = 0


def check(name, ok, extra=""):
    global bad
    print(("ok   " if ok else "FAIL ") + name)
    if not ok:
        bad += 1
        print("     " + extra[:1200].replace("\n", "\n     "))


src = (ROOT / "src/ScriptIX.Core/Engine/SshRun.cs").read_text()
check("SshJob carries the signature", "string Signature = \"\"" in src)
check("signature is validated as one-line base64 in Script() and Batch()", src.count('^[A-Za-z0-9+/=]{0,4000}$') == 2)
check("signature is written next to the script in the one-login mode", re.search(r'var all = mk \+ \(p\.Length > 0 \? \$" && cat > \{p\}" : ""\) \+ sg \+ prep', src) is not None)
check("signature is written next to the script in the scp/sftp mode", "{mk}{mv}{sg}{prep}" in src)
check("--allow-unsigned and --verify-signature are allowed run arguments", '"--allow-unsigned"' in src and '"--verify-signature"' in src)
vm = (ROOT / "src/ScriptIX.Core/ViewModels/ScriptViewModel.cs").read_text()
check("the app signs when a key is configured and refuses to send if signing fails", "SignIfConfigured" in vm and "Nothing was sent" in vm)

if shutil.which("openssl"):
    with tempfile.TemporaryDirectory(prefix="sx-sshsig-") as td:
        root = Path(td)
        subprocess.run(["openssl", "genrsa", "-out", str(root / "k.key"), "2048"], check=True, capture_output=True)
        subprocess.run(["openssl", "rsa", "-in", str(root / "k.key"), "-pubout", "-out", str(root / "k.pem")], check=True, capture_output=True)
        s = root / "scriptix_apply.sh"
        render([("T", "true")], str(s), readonly=1)
        raw = subprocess.run(["openssl", "dgst", "-sha256", "-sign", str(root / "k.key"), str(s)], check=True, capture_output=True).stdout
        one_line = base64.b64encode(raw).decode()
        for shell in [x for x in ("dash", "bash") if shutil.which(x)]:
            d = f"scriptix_t_{shell}"
            cmd = f"umask 077; mkdir {d} && cd {d} && cat > scriptix_apply.sh && echo {one_line} > scriptix_apply.sh.sig && sh scriptix_apply.sh --verify-signature --pubkey {root}/k.pem"
            r = subprocess.run([shell, "-c", f"sh -c '{cmd}'"], cwd=root, stdin=open(s, "rb"), text=True, capture_output=True)
            check(f"[{shell}] the remote command shape: script on stdin + one-line signature verifies", r.returncode == 0 and "OK:" in r.stdout + r.stderr, r.stdout + r.stderr)
            shutil.rmtree(root / d, ignore_errors=True)
            bad_sig = one_line[:-8] + "AAAAAAAA"
            r = subprocess.run([shell, "-c", f"sh -c '{cmd.replace(one_line, bad_sig)}'"], cwd=root, stdin=open(s, "rb"), text=True, capture_output=True)
            check(f"[{shell}] a damaged signature in that command is rejected", r.returncode == 1, r.stdout + r.stderr)
            shutil.rmtree(root / d, ignore_errors=True)
print("ALL OK" if not bad else f"FAILED ({bad})")
raise SystemExit(1 if bad else 0)
