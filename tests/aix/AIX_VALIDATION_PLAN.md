# AIX validation plan (NOT executed: no AIX system was available when this was written)

Nothing below has been run on AIX. Linux tests with dash/bash prove POSIX behaviour only; they are not AIX evidence.
Run on a **non-production** LPAR first, as root, from a copy of the release zip. Record each result with the build id
(`out/RELEASE_MANIFEST.json` from `tools/make_release_manifest.py`, version 2.9.8) in `docs/engineering/TEST_REPORT.md`. A step that cannot be run is "blocked", never "passed".

| # | Area | How | Pass when |
|---|---|---|---|
| 1 | Tool inventory | `/usr/bin/ksh tests/aix/preflight.ksh` | exit 0; `sh`, `awk`, `sed`, `tar`, `df -P` present; note whether `openssl` and a SHA-256 tool (`csum -h SHA256`, `digest -a sha256`, `openssl`) exist and where (`/opt/freeware/bin`?) |
| 2 | Runtime pins PATH | `sh SCRIPT --selftest` with openssl only in `/opt/freeware/bin` | signature check reports "cannot verify" (fails closed), never "verified"; decide: symlink openssl into `/usr/bin` or accept unsigned-with-override |
| 3 | Signature | install `corp.pub` in `/etc/scriptix/trusted_keys/` (root, 0644, dir not group/world writable); `sh SCRIPT --verify-signature` | verified, key id printed; tampered copy refused |
| 4 | Timeout | script with `sleep 600`, `--timeout 10` | stops at ~10 s, no child left (`ps -ef`); `kill` of the wrapper leaves nothing |
| 5 | Interrupt | Ctrl-C and `kill -TERM` during a run | exit 4, lock released, audit says aborted |
| 6 | Collection to folder | `--collect /nfs/share` | files + manifest.json present; SHA-256 identical (`csum -h SHA256`) |
| 7 | Collection over ssh | `--collect user@collector` (key login, known host) | delivered verified; then unknown host key: refused, nothing sent |
| 8 | Collector without SHA-256 | remove tool from PATH of the *collector* | `NOHASH`/refused unless `--collect-allow-unverified` |
| 9 | `uname -u` | `uname -u` | manifest `target_id` is filled |
| 10 | Snapshot/restore | `--prod` run on a test file set, then `--undo` | files back byte-identical; mksysb/`lsvg` state untouched |
| 11 | Old AIX (4.3-5.x) | steps 1, 4, 6 | note any missing `tar`/`awk` features |
| 12 | Package install | `installp`/rpm per `docs/PACKAGES.md` using **freshly generated** packages | `scriptix list` works; `scriptix collect --status` works |

Known unknowns to resolve here: `tar` flags for stdin extraction on AIX 6.1/7.x, `wc -c` padding, `df -P` units, `ssh` option support
(`BatchMode`, `ServerAliveInterval`) on the bundled OpenSSH, and whether `/usr/bin/sh` (ksh88) accepts every construct in `runtime.sh`
(the Linux suite runs `dash` and `bash`, which are stricter on some points and looser on others).
