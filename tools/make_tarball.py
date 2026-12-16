#!/usr/bin/env python3
"""Packs a folder into NAME.tar.gz with POSIX permissions, so executables keep their execute bit
even when the archive is built on Windows.  Usage: python tools/make_tarball.py SRC_DIR OUT.tar.gz EXEC_NAME..."""
import sys, tarfile, time
from pathlib import Path

src, out, execs = Path(sys.argv[1]), sys.argv[2], set(sys.argv[3:])
now = int(time.time())

def norm(ti: tarfile.TarInfo) -> tarfile.TarInfo:
    ti.uid = ti.gid = 0; ti.uname = ti.gname = "root"; ti.mtime = now
    ti.mode = 0o755 if ti.isdir() or Path(ti.name).name in execs else 0o644
    return ti

with tarfile.open(out, "w:gz", format=tarfile.PAX_FORMAT) as t:
    t.add(src, arcname=src.name, filter=norm)
print("Wrote", out)
