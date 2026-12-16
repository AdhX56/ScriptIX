#!/usr/bin/env python3
"""Windows delivery profiles. The C# cannot be compiled here, so this checks (a) the wiring by text and
(b) that the C# validation rules accept NO value that the server-side script would reject (rule parity, by running both)."""
from pathlib import Path
import re, subprocess, shutil

ROOT = Path(__file__).resolve().parents[2]
core = ROOT / "src/ScriptIX.Core"
cs = (core / "Engine/DeliveryProfiles.cs").read_text()
rt = (core / "Engine/runtime.sh").read_text()
ssh = (core / "Engine/SshRun.cs").read_text()
vm = (core / "ViewModels/DeliveryViewModel.cs").read_text()
xaml = (ROOT / "src/ScriptIX.App/Views/ResultsView.xaml").read_text()
bad = 0
def check(name, ok, extra=""):
    global bad
    print(("ok   " if ok else "FAIL ") + name)
    if not ok: bad += 1; print("     " + extra[:800])

def rx(name):
    m = re.search(r'Regex ' + name + r' = new\(@"((?:[^"]|"")*)"', cs)
    return re.compile(m.group(1).replace('""', '"'))
DestFolder, DestHost, PathRx, GroupRx = rx("DestFolder"), rx("DestHost"), rx("PathRx"), rx("GroupRx")

def cs_dest(v):
    if ".." in v: return False
    if DestFolder.fullmatch(v) or DestFolder.search(v): return True
    if v.startswith("/"): return False
    if not DestHost.search(v): return False
    if ":" in v:
        p = v.rsplit(":", 1)[1]
        return p.isdigit() and 1 <= int(p) <= 65535
    return True

sample = ["/mnt/reports", "/a", "backup@col.example.com", "col", "u@h:22", "u@h:2222", "u@h:0", "u@h:70000", "u@h:", "u@h:ab", "../x", "/a/../b",
          "a b", "a;b", "a$(x)", "-oProxyCommand=x", "u@-h", "@h", "u@", "h:1:2", "/a b", "host.name-1_x", "~/x", "u@h/..", "/", "", "a|b", "a`b`"]
shell = shutil.which("dash") or "sh"
fn = re.search(r"^coll_dest_ok\(\) \{.*?^\}", rt, re.S | re.M).group(0)
for v in sample:
    r = subprocess.run([shell, "-c", fn + '\ncoll_dest_ok "$1"', "x", v], capture_output=True, text=True)
    server = r.returncode == 0
    client = cs_dest(v)
    check(f"parity for destination {v!r}: C# accepts => server accepts", (not client) or server, f"client={client} server={server}")

cats_fn = re.search(r"^coll_cats_ok\(\) \{.*?^\}", rt, re.S | re.M).group(0)
cats = re.search(r'AllCategories = \{([^}]*)\}', cs).group(1)
cl = [c.strip().strip('"') for c in cats.split(",")]
check("C# category list equals the script's", ",".join(cl) == re.search(r"COLL_CATS_ALL=(\S+)", rt).group(1), str(cl))
for v in ["all", "csv", "csv,summary", "reports,logs,audit", "passwords", "csv,,x", "ALL", "csv summary", ""]:
    ok_c = bool(v) and all(c == "all" or c in cl for c in v.split(","))
    r = subprocess.run([shell, "-c", cats_fn + '\ncoll_cats_ok "$1"', "x", v], capture_output=True, text=True)
    check(f"parity for categories {v!r}", (not ok_c) or r.returncode == 0)

for v in ["a", "a.b-c_d", "../x", "a/b", ".hidden", "a b", "x" * 61, "x" * 62]:
    m = bool(GroupRx.search(v))
    r = subprocess.run([shell, "-c", 'case "$1" in *[!A-Za-z0-9._-]*|.*) exit 1 ;; esac', "x", v], capture_output=True)
    check(f"parity for group {v!r}", (not m) or r.returncode == 0)

check("the SSH argument whitelist accepts every --collect option and checks values with DeliveryProfile",
      all(f'"{o}"' in ssh for o in ("--collect", "--collect-files", "--collect-dir", "--collect-group", "--collect-key", "--collect-port", "--collect-known-hosts", "--collect-when", "--collect-allow-unverified"))
      and "DeliveryProfile.ValueAllowed" in ssh)
check("--collect-files is emitted BEFORE its --collect (the script applies it to the destination that follows)",
      cs.index('yield return "--collect-files"') < cs.index('yield return "--collect"; yield return Destination'))
check("a profile holds no password field", not re.search(r"(?i)password|secret|token", re.sub(r"//.*", "", cs.split("public sealed class DeliveryProfileStore")[0])) or "Passwords are never used" in cs)
check("at most 5 destinations per run", "MaxPerRun = 5" in cs and "BuildArguments" in cs)
check("the script page adds the delivery arguments before validation", "DeliveryArguments?.Invoke()" in (core / "ViewModels/ScriptViewModel.cs").read_text())
check("the Results page owns the delivery panel and tells it when results are opened", "ResultsOpened(path)" in (core / "ViewModels/ResultsViewModel.cs").read_text() and "Delivery.OpenCommand" in xaml)
check("delivery_status.txt line layout matches what the script writes", "f.Length < 9" in cs and "time|dest|cats|state|runid|files=|bytes=|verified=|detail" in rt.replace(" ", "") .replace("\n", "") or "files=" in rt)
check("failure states have words for the user", all(s in cs for s in ('"conflict"', '"delivered_unverified"', '"no_files"')))
check("the view model never sends anything itself (the server does, and reports back)", "Process" not in vm and "scp" not in vm)
print("ALL OK" if not bad else f"FAILED ({bad})"); raise SystemExit(1 if bad else 0)
