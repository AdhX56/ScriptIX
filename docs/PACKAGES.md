# Linux and AIX packages

The `scriptix` package installs the on-host command, the full script runtime, the SCAP engine and a small set of basic checks. It is published with every [release](https://github.com/AdhX56/ScriptIX/releases/latest); it is not stored in the source tree.

Nothing runs by itself after installation. Run the commands below as root.

## Install

| Platform | File | Command |
|---|---|---|
| Debian, Ubuntu | `scriptix_<version>_all.deb` | `dpkg -i scriptix_<version>_all.deb` |
| RHEL, Rocky, AlmaLinux, Oracle Linux, SUSE | `scriptix-<version>.noarch.rpm` | `rpm -Uvh scriptix-<version>.noarch.rpm` |
| AIX 7.1 and later, RPM | `scriptix-<version>.aix6.1.noarch.rpm` | `rpm -Uvh scriptix-<version>.aix6.1.noarch.rpm` |
| AIX, installp | `scriptix-<fileset-version>-aix.sh` | `sh scriptix-<fileset-version>-aix.sh --install` |
| AIX, `.bff` for SMIT or NIM | `scriptix-<fileset-version>-aix.sh` | `sh scriptix-<fileset-version>-aix.sh` (writes the `.bff`) |

On AIX, install either the RPM or the installp fileset, not both. A `.bff` can only be built on AIX, which is why the `-aix.sh` file builds it on the target.

## Verify

The packages are not signed. Compare each file with `SHA256SUMS.txt` from the same release before installing:

```sh
sha256sum -c SHA256SUMS.txt --ignore-missing      # Linux
csum -h SHA256 scriptix-*.rpm                      # AIX
```

## Commands

| Command | Purpose |
|---|---|
| `scriptix scan`, `results`, `diff`, `export`, `status` | Check this server; changes nothing |
| `scriptix preflight` | Readiness: privileges, integrity, disk space, lock, tools |
| `scriptix apply NAME [--prod --ticket CHG...]` | Run a fixing script, with a snapshot first and rollback on failure |
| `scriptix undo`, `snapshot`, `restore` | Recovery |
| `scriptix audit`, `summary`, `exceptions` | Audit trail and machine-readable summary |
| `scriptix ssh root@HOST` | Check another server; nothing is installed there |
| `scriptix schedule daily 02:30` | Scan every day |
| `scriptix ship DEST`, `scriptix collect --to DEST` | Send reports; `collect` makes verified copies (SHA-256, never overwrites) |
| `--require-signature`, `/etc/scriptix/require_signed` | Optional detached signatures (off by default) |
| `--require-approval`, `/etc/scriptix/require_approval` | Optional four-eyes approval: `SCRIPT.approval` from a second person, keys in `/etc/scriptix/approver_keys/` |
| `scriptix content`, `info`, `eval`, `add FILE.xml` | SCAP content, as with `oscap` (requires `perl`) |
| `scriptix help` | Everything else |

The basic checks are a small ScriptIX set, not a benchmark.

## Package your own scripts

In the application: **Script > Packages...**. From the command line:

```powershell
scriptix-cli package SCRIPT.sh --content FILE.xml --out out\packages
```

## Test status

The `.deb` is installed and exercised on Ubuntu 24.04 for each release. The RPMs are checked with `rpm -K` and `rpm -qpl`. The AIX files have not yet been run on AIX; validate them on a test server first, following [tests/aix/AIX_VALIDATION_PLAN.md](https://github.com/AdhX56/ScriptIX/blob/main/tests/aix/AIX_VALIDATION_PLAN.md).
