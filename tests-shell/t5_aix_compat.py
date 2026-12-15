#!/usr/bin/env python3
"""Mock-based regression tests for ScriptIX's AIX SRC/startup handling.

These tests exercise POSIX shell control flow on the host shell; they do not
replace testing with AIX's real lssrc/lsitab/rmitab/mkitab/stopsrc utilities.
Run: python3 tests-shell/t5_aix_compat.py
"""
from pathlib import Path
import os
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[1]
RUNTIME = (ROOT / "src/ScriptIX.Core/Engine/runtime.sh").read_text()
start = RUNTIME.index("svc_disable() {")
end = RUNTIME.index("\n# aix_no OPTION VALUE", start)
FUNCTION = RUNTIME[start:end]
FUNCTION = FUNCTION.replace('/etc/rc.tcpip', '"$TEST_ROOT/etc/rc.tcpip"')

HARNESS = r'''#!/bin/sh
set -f
TEST_ROOT="${TEST_ROOT:?}"
WORK="$TEST_ROOT/work"
MAN="$TEST_ROOT/manifest"
BAK="$TEST_ROOT/backup"
TAB=$(printf '\t')
OS=AIX
DRY=${DRY:-0}
mkdir -p "$WORK" "$BAK"
: > "$MAN"
msg() { printf '%s\n' "$*"; }
have() { command -v "$1" >/dev/null 2>&1; }
man_add() { printf '%s\n' "$1" >> "$MAN"; }
backup_file() {
  [ -f "$1" ] || return 0
  mkdir -p "$(dirname "$BAK$1")" || return 1
  cp -p "$1" "$BAK$1" || return 1
  man_add "FILE${TAB}$1${TAB}$BAK$1"
}
replace_file() { cat "$2" > "$1" && rm -f "$2"; }
lssrc() {
  [ "$1" = -s ] || return 1
  printf 'Subsystem Group PID Status\n%s test 123 %s\n' "$2" "${STATE:-active}"
}
lsitab() {
  if [ "$1" = -a ]; then cat "$TEST_ROOT/etc/inittab"; else grep "^$1:" "$TEST_ROOT/etc/inittab"; fi
}
rmitab() {
  awk -F: -v id="$1" '$1 != id { print }' "$TEST_ROOT/etc/inittab" > "$WORK/inittab.new" &&
    cat "$WORK/inittab.new" > "$TEST_ROOT/etc/inittab"
}
mkitab() { printf '%s\n' "$1" >> "$TEST_ROOT/etc/inittab"; }
stopsrc() { [ "$1" = -s ] && [ -n "$2" ] || return 1; : > "$TEST_ROOT/stopped"; }
'''


def run_case(name, service, inittab, rctcpip, expected_rc=0, dry=0, state="active"):
    with tempfile.TemporaryDirectory(prefix="scriptix-aix-test-") as temp:
        root = Path(temp)
        (root / "etc").mkdir()
        (root / "work").mkdir()
        (root / "backup").mkdir()
        (root / "etc/inittab").write_text(inittab)
        (root / "etc/rc.tcpip").write_text(rctcpip)
        (root / "harness.sh").write_text(HARNESS + "\n" + FUNCTION + f"\nsvc_disable {service}\nexit $?\n")
        env = os.environ.copy()
        env.update(TEST_ROOT=temp, DRY=str(dry), STATE=state)
        result = subprocess.run(["dash", "harness.sh"], cwd=temp, env=env,
                                text=True, capture_output=True)
        ok = result.returncode == expected_rc
        if name == "direct-inittab":
            ok &= "foo:" not in (root / "etc/inittab").read_text()
            ok &= (root / "stopped").exists()
            manifest = (root / "manifest").read_text()
            ok &= "AIXITAB\tfoo\t2:wait:/usr/bin/startsrc -s foo" in manifest
            ok &= "SVC\tfoo\taix/active" in manifest
            # Replay the stored inittab record in the same form used by undo.
            fields = next(line.split("\t", 2) for line in manifest.splitlines() if line.startswith("AIXITAB\t"))
            restored = fields[1] + ":" + fields[2]
            with (root / "etc/inittab").open("a") as f:
                f.write(restored + "\n")
            ok &= "foo:2:wait:/usr/bin/startsrc -s foo" in (root / "etc/inittab").read_text()
        elif name == "rc-tcpip":
            edited = (root / "etc/rc.tcpip").read_text()
            ok &= "# SCRIPTIX_DISABLED start /usr/sbin/syslogd" in edited
            ok &= 'start /usr/sbin/sendmail "$src_running"' in edited
            ok &= (root / "stopped").exists()
            ok &= list((root / "backup").rglob("rc.tcpip")) != []
        elif name == "unknown-startup":
            ok &= not (root / "stopped").exists()
            ok &= "cannot safely disable startup" in result.stdout
        elif name == "dry-run":
            ok &= "foo:2:wait:/usr/bin/startsrc -s foo" in (root / "etc/inittab").read_text()
            ok &= not (root / "stopped").exists()
        print(("ok   " if ok else "FAIL ") + name)
        if not ok:
            print("rc:", result.returncode, "expected:", expected_rc)
            print("stdout:", result.stdout)
            print("stderr:", result.stderr)
        return ok


def main():
    passed = True
    passed &= run_case(
        "direct-inittab", "foo",
        "foo:2:wait:/usr/bin/startsrc -s foo\nother:2:wait:/usr/bin/startsrc -s bar\n",
        "start /usr/sbin/inetd \"$src_running\"\n")
    passed &= run_case(
        "rc-tcpip", "syslogd", "",
        "start /usr/sbin/syslogd \"$src_running\"\nstart /usr/sbin/sendmail \"$src_running\"\n")
    passed &= run_case(
        "unknown-startup", "customsvc", "custom:2:wait:/etc/rc.custom\n",
        "start /usr/sbin/other \"$src_running\"\n", expected_rc=254)
    passed &= run_case(
        "dry-run", "foo", "foo:2:wait:/usr/bin/startsrc -s foo\n", "",
        dry=1)

    # Static security regressions: caller-controlled PATH must not be re-added.
    runtime = (ROOT / "src/ScriptIX.Core/Engine/runtime.sh").read_text()
    handoff = (ROOT / "src/ScriptIX.Core/Engine/Handoff.cs").read_text()
    package = (ROOT / "src/ScriptIX.Core/Packaging/scriptix.sh").read_text()
    path_safe = "sx_oldpath=$PATH" not in runtime and ":$PATH; export PATH" not in handoff
    path_safe &= "PATH=\\$PATH:/usr/local/bin:/opt/freeware/bin" not in package
    path_safe &= 'sx_check "$W/$PAYLOAD"' in handoff and 'W=$HERE' not in handoff
    path_safe &= "PERL5OPT" in handoff
    print(("ok   " if path_safe else "FAIL ") + "no inherited PATH appended; handoff payload is privately staged and re-verified")
    passed &= path_safe

    strict = "AIXSTRICT={{AIXSTRICT}}" in runtime and '"$AIXSTRICT" = 1' in runtime
    strict &= '"${BASH_VERSION:-}"' in runtime
    strict &= "AixStrictErrors" in (ROOT / "src/ScriptIX.Core/Engine/ManualParser.cs").read_text()
    strict &= "AIXSTRICT => '0'" in (ROOT / "src/ScriptIX.Core/Packaging/scap.pl").read_text()
    print(("ok   " if strict else "FAIL ") + "AIX Strict profile wired into runtime, validator and SCAP generator")
    passed &= strict
    print("ALL OK" if passed else "FAILED")
    return 0 if passed else 1


if __name__ == "__main__":
    raise SystemExit(main())
