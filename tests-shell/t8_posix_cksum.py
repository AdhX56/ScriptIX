#!/usr/bin/env python3
"""Check the legacy integrity fallback uses the POSIX cksum algorithm.
Run: python3 tests-shell/t8_posix_cksum.py
"""
from pathlib import Path
import re
import subprocess
import tempfile
import sys

import render

ROOT = Path(__file__).resolve().parents[1]
SOURCE = (ROOT / "src/ScriptIX.Core/Engine/ScriptBuilder.cs").read_text()
RUNTIME = (ROOT / "src/ScriptIX.Core/Engine/runtime.sh").read_text()


def posix_cksum(data: bytes) -> str:
    def update(crc: int, value: int) -> int:
        crc ^= value << 24
        for _ in range(8):
            crc = (((crc << 1) ^ 0x04C11DB7) & 0xFFFFFFFF
                   if crc & 0x80000000 else (crc << 1) & 0xFFFFFFFF)
        return crc

    crc = 0
    for value in data:
        crc = update(crc, value)
    length = len(data)
    while length:
        crc = update(crc, length & 0xFF)
        length >>= 8
    return f"{(~crc) & 0xFFFFFFFF} {len(data)}"


def main():
    vectors = [b"", b"a", b"abc", b"ScriptIX\n", bytes(range(256))]
    for index, data in enumerate(vectors, 1):
        expected = " ".join(subprocess.run(["cksum"], input=data, capture_output=True,
                                           check=True).stdout.decode().split()[:2])
        actual = posix_cksum(data)
        assert actual == expected, (index, actual, expected)
        print(f"ok   POSIX cksum vector {index}")

    assert "uint crc = 0u;" in SOURCE
    assert "0x04C11DB7u" in SOURCE
    assert "SX_CKSUM='{cksum}'" in SOURCE
    assert "cksum \"$vd/body\"" in RUNTIME
    assert "if [ -n \"$got\" ]; then" in RUNTIME
    print("ok   ScriptBuilder emits the POSIX checksum alongside SHA-256")
    print("ok   runtime only falls back when SHA-256 tooling is unavailable")

    # Force the generated test runtime to have no SHA-256 utility. This tests
    # the actual --verify fallback path, including failure after tampering.
    no_sha = re.sub(r"sha_of\(\) \{.*?\n\}", "sha_of() { return 1; }", render.rt, count=1, flags=re.S)
    assert no_sha != render.rt, "could not replace sha_of for fallback test"
    old_runtime = render.rt
    try:
        render.rt = no_sha
        with tempfile.TemporaryDirectory(prefix="scriptix-cksum-") as temp:
            script = Path(temp) / "verify.sh"
            render.render([], str(script), readonly=1)
            verified = subprocess.run(["sh", str(script), "--verify"], text=True, capture_output=True)
            assert verified.returncode == 0, (verified.returncode, verified.stdout, verified.stderr)
            assert "verified with POSIX cksum" in verified.stdout
            print("ok   generated runtime verifies with POSIX cksum when SHA-256 is absent")

            text = script.read_text()
            script.write_text(text.replace("ScriptIX runtime.", "Tampered runtime.", 1))
            tampered = subprocess.run(["sh", str(script), "--verify"], text=True, capture_output=True)
            assert tampered.returncode == 1, (tampered.returncode, tampered.stdout, tampered.stderr)
            assert "does not match its POSIX cksum" in tampered.stdout
            print("ok   cksum fallback detects an accidental script change")
    finally:
        render.rt = old_runtime

    print("ALL OK")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
