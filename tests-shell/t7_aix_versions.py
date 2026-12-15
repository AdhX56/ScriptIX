#!/usr/bin/env python3
"""Synthetic AIX release-detection tests for the POSIX runtime.

These validate parsing and tier selection only. They do not emulate an AIX host.
Run: python3 tests-shell/t7_aix_versions.py
"""
from pathlib import Path
import os
import subprocess

ROOT = Path(__file__).resolve().parents[1]
RUNTIME = (ROOT / "src/ScriptIX.Core/Engine/runtime.sh").read_text()
start = RUNTIME.index("aix_detect() {")
end = RUNTIME.index("\n}\n\naix_detect", start) + 2
FUNCTION = RUNTIME[start:end]

HARNESS = r'''#!/bin/sh
OS=AIX
AIX_MAJOR=''; AIX_MINOR=''; AIX_VERSION=''; AIX_OSLEVEL=''; AIX_TL=''; AIX_SP=''
AIX_PROFILE=not-aix; AIX_SUPPORTED=0
have() { [ "$1" = oslevel ] && [ "${MOCK_OSLEVEL_AVAILABLE:-0}" = 1 ]; }
uname() {
  case "$1" in
    -v) printf '%s\n' "${MOCK_UNAME_V:-7}" ;;
    -r) printf '%s\n' "${MOCK_UNAME_R:-3}" ;;
    -s) printf '%s\n' AIX ;;
    *) return 1 ;;
  esac
}
oslevel() {
  case "$1" in
    -s) [ -n "${MOCK_OSLEVEL_S:-}" ] && printf '%s\n' "$MOCK_OSLEVEL_S" ;;
    -r) [ -n "${MOCK_OSLEVEL_R:-}" ] && printf '%s\n' "$MOCK_OSLEVEL_R" ;;
    *) return 1 ;;
  esac
}
'''


def detect(env):
    script = HARNESS + FUNCTION + r'''
aix_detect
printf '%s|%s|%s|%s|%s|%s\n' "$AIX_VERSION" "$AIX_PROFILE" "$AIX_SUPPORTED" "$AIX_OSLEVEL" "$AIX_TL" "$AIX_SP"
'''
    result = subprocess.run(["dash", "-c", script], env={**os.environ, **env},
                            text=True, capture_output=True, check=True)
    return result.stdout.strip().split("|", 5)


def main():
    cases = [
        ("AIX 4.1 uname fallback", {"MOCK_UNAME_V": "4", "MOCK_UNAME_R": "1"}, ("4.1", "legacy", "1")),
        ("AIX 4.0 unsupported", {"MOCK_UNAME_V": "4", "MOCK_UNAME_R": "0"}, ("4.0", "unsupported", "0")),
        ("AIX 4.3 oslevel", {"MOCK_OSLEVEL_AVAILABLE": "1", "MOCK_OSLEVEL_S": "4300-09-00-0000"}, ("4.3", "legacy", "1")),
        ("AIX 5.3", {"MOCK_OSLEVEL_AVAILABLE": "1", "MOCK_OSLEVEL_S": "5300-12-00-0000"}, ("5.3", "legacy", "1")),
        ("AIX 6.1", {"MOCK_OSLEVEL_AVAILABLE": "1", "MOCK_OSLEVEL_S": "6100-09-00-0000"}, ("6.1", "legacy", "1")),
        ("AIX 7.1", {"MOCK_OSLEVEL_AVAILABLE": "1", "MOCK_OSLEVEL_S": "7100-05-12-0000"}, ("7.1", "modern", "1")),
        ("AIX 7.2", {"MOCK_OSLEVEL_AVAILABLE": "1", "MOCK_OSLEVEL_S": "7200-05-14-0000"}, ("7.2", "modern", "1")),
        ("AIX 7.3 TL5", {"MOCK_OSLEVEL_AVAILABLE": "1", "MOCK_OSLEVEL_S": "7300-05-00-0000"}, ("7.3", "modern", "1")),
        ("Future major version parser", {"MOCK_OSLEVEL_AVAILABLE": "1", "MOCK_OSLEVEL_S": "8100-00-00-0000"}, ("8.1", "modern", "1")),
        ("two-digit major version parser", {"MOCK_OSLEVEL_AVAILABLE": "1", "MOCK_OSLEVEL_S": "10100-01-00-0000"}, ("10.1", "modern", "1")),
        ("AIX 3.2 excluded", {"MOCK_UNAME_V": "3", "MOCK_UNAME_R": "2"}, ("3.2", "unsupported", "0")),
        ("missing release component fails closed", {"MOCK_UNAME_V": "7", "MOCK_UNAME_R": "?"}, ("unknown", "unknown", "0")),
        ("unknown release fails closed", {"MOCK_UNAME_V": "x", "MOCK_UNAME_R": "?"}, ("unknown", "unknown", "0")),
    ]
    all_ok = True
    for name, env, expected in cases:
        actual = detect(env)
        ok = tuple(actual[:3]) == expected
        print(("ok   " if ok else "FAIL ") + name)
        if not ok:
            print(" expected:", expected, "actual:", actual)
        all_ok &= ok
    print("ALL OK" if all_ok else "FAILED")
    return 0 if all_ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
