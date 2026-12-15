#!/usr/bin/env python3
"""MAX Compatibility distro/profile detection tests; synthetic host data only."""
from pathlib import Path
import os
import subprocess
import tempfile
from render import render

ROOT = Path(__file__).resolve().parents[1]
RUNTIME = (ROOT / "src/ScriptIX.Core/Engine/runtime.sh").read_text()
start = RUNTIME.index("max_profile_matches() {")
end = RUNTIME.index("\n}\n", start) + 3
FUNCTION = RUNTIME[start:end]

HARNESS = r'''#!/bin/sh
OS=${MOCK_OS:-Linux}
AIX_SUPPORTED=${MOCK_AIX_SUPPORTED:-0}
OS_ID=${MOCK_ID:-unknown}
OS_ID_LIKE=${MOCK_ID_LIKE:-}
is_bsd() { case "$OS" in *BSD|DragonFly) return 0 ;; esac; return 1; }
'''


def match(profile, os_name, ident="unknown", like="", aix_supported="0"):
    # Profile labels are fixed test inputs; quote them as shell data.
    script = HARNESS + FUNCTION + "\nMAXPROFILE='" + profile.replace("'", "'\\''") + "'\nmax_profile_matches; echo $?\n"
    env = {**os.environ, "MOCK_OS": os_name, "MOCK_ID": ident,
           "MOCK_ID_LIKE": like, "MOCK_AIX_SUPPORTED": aix_supported}
    out = subprocess.run(["dash", "-c", script], env=env, text=True,
                         capture_output=True, check=True).stdout.strip()
    return out == "0"


def main():
    cases = [
        ("AIX", "AIX", "unknown", "", "1", True),
        ("AIX rejects unsupported release", "AIX", "unknown", "", "0", False),
        ("Ubuntu", "Linux", "ubuntu", "debian", "0", True),
        ("Ubuntu does not silently match Debian", "Linux", "debian", "", "0", False),
        ("Debian", "Linux", "debian", "", "0", True),
        ("RHEL", "Linux", "rhel", "fedora", "0", True),
        ("Rocky", "Linux", "rocky", "rhel", "0", True),
        ("AlmaLinux", "Linux", "almalinux", "rhel", "0", True),
        ("Oracle Linux", "Linux", "ol", "fedora", "0", True),
        ("Fedora", "Linux", "fedora", "", "0", True),
        ("CentOS", "Linux", "centos", "rhel", "0", True),
        ("Amazon Linux", "Linux", "amzn", "rhel", "0", True),
        ("Alpine", "Linux", "alpine", "", "0", True),
        ("SLES", "Linux", "sles", "suse", "0", True),
        ("openSUSE Leap", "Linux", "opensuse-leap", "suse", "0", True),
        ("Solaris", "SunOS", "unknown", "", "0", True),
        ("Illumos", "SunOS", "illumos", "", "0", True),
        ("FreeBSD", "FreeBSD", "unknown", "", "0", True),
        ("OpenBSD", "OpenBSD", "unknown", "", "0", True),
        ("NetBSD", "NetBSD", "unknown", "", "0", True),
        ("Generic POSIX", "HP-UX", "unknown", "", "0", True),
        ("Wrong-family rejection", "Linux", "ubuntu", "", "0", False),
    ]
    all_ok = True
    for name, os_name, ident, like, aix, expected in cases:
        profile = {
            "AIX": "AIX", "AIX rejects unsupported release": "AIX", "Ubuntu": "Ubuntu",
            "Ubuntu does not silently match Debian": "Ubuntu", "Debian": "Debian", "RHEL": "RHEL",
            "Rocky": "Rocky Linux", "AlmaLinux": "AlmaLinux", "Oracle Linux": "Oracle Linux",
            "Fedora": "Fedora", "CentOS": "CentOS", "Amazon Linux": "Amazon Linux", "Alpine": "Alpine",
            "SLES": "SUSE Linux Enterprise", "openSUSE Leap": "openSUSE",
            "Solaris": "Solaris", "Illumos": "Illumos", "FreeBSD": "FreeBSD",
            "OpenBSD": "OpenBSD", "NetBSD": "NetBSD", "Generic POSIX": "Generic POSIX Unix",
            "Wrong-family rejection": "RHEL"
        }[name]
        actual = match(profile, os_name, ident, like, aix)
        ok = actual == expected
        print(("ok   " if ok else "FAIL ") + name)
        if not ok:
            print(" expected:", expected, "actual:", actual)
        all_ok &= ok

    with tempfile.TemporaryDirectory(prefix="scriptix-maxcompat-") as temp:
        marker = Path(temp) / "should-not-run"
        script = Path(temp) / "max-ubuntu.sh"
        render([("MAX-TEST", f"touch '{marker}'")], str(script), maxcompat=1, maxprofile="Ubuntu")
        result = subprocess.run(["dash", str(script), "-y", "--dry-run"],
                                text=True, capture_output=True)
        # Host OS distro is intentionally not assumed; on this test platform the
        # expected result is determined from /etc/os-release by the runtime.
        if Path("/etc/os-release").exists():
            import shlex
            data = {}
            for line in Path("/etc/os-release").read_text().splitlines():
                if "=" in line and not line.startswith("#"):
                    k, v = line.split("=", 1)
                    data[k] = v.strip().strip('"').lower()
            if data.get("ID") == "ubuntu":
                all_ok &= result.returncode == 0
            else:
                all_ok &= result.returncode == 2 and "does not match this host" in result.stderr
        all_ok &= not marker.exists()
        print(("ok   " if all_ok else "FAIL ") + "generated MAX runtime enforces the selected distro before rule execution")

    print("ALL OK" if all_ok else "FAILED")
    return 0 if all_ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
