#!/usr/bin/env python3
"""Smoke tests for the generated AIX Strict runtime guard (host-side only).

Run from tests-shell: python3 t6_aix_strict.py
These tests do not simulate AIX utilities or certify ksh88 compatibility.
"""
from pathlib import Path
import subprocess
import tempfile
from render import render


def main():
    with tempfile.TemporaryDirectory(prefix="scriptix-aix-strict-") as temp:
        root = Path(temp)
        marker = root / "should-not-run"
        script = root / "strict.sh"
        render([("AIX-STRICT-TEST", f"touch '{marker}'")], str(script), aixstrict=1)

        listing = subprocess.run(["dash", str(script), "--list"], text=True, capture_output=True)
        assert listing.returncode == 0, (listing.returncode, listing.stdout, listing.stderr)
        assert "AIX-STRICT-TEST" in listing.stdout

        execute = subprocess.run(["dash", str(script), "-y"], text=True, capture_output=True)
        assert execute.returncode == 2, (execute.returncode, execute.stdout, execute.stderr)
        assert "only execute on AIX" in execute.stderr
        assert not marker.exists(), "Strict runtime executed a rule on a non-AIX host"

    print("ok   AIX Strict permits non-executing list/verify workflow")
    print("ok   AIX Strict refuses execution on non-AIX")
    print("ALL OK")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
