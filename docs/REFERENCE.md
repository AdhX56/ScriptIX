# ScriptIX 2.10.0: complete reference (A to Z)

This is the one place that states exactly what ScriptIX does, what it does not do, and what was and was not verified.
Everything here was checked against the source of this release. Where something is unverified, it says so.
For step-by-step use, read `docs/GUIDE.md`. For what changed in this release, read `docs/engineering/CHANGE_REPORT.md`.

---------------------------------------------------------------------------------------------------

## 1. What ScriptIX is

ScriptIX turns a list of security/hardening rules (CIS benchmarks, SCAP files, CSV/JSON lists, command lists) into **shell scripts**,
then runs those scripts on servers (AIX, Linux and other Unix) and records what happened.

It has three parts:

| Part | What it is | Where it runs |
|---|---|---|
| **The app** (`ScriptIX.App`) | Windows desktop program (WPF, .NET 8). Pages: Rules, Manual, Script, Servers, Results, Backup, Help. | A Windows PC |
| **`scriptix-cli`** (`ScriptIX.Cli`) | The same engine as a command line. | A Windows (or any .NET 8) PC |
| **Generated scripts** + **`scriptix`** | A plain POSIX `sh` script per job (`runtime.sh` is baked into every one). `scriptix` is an optional installed command that manages scripts on a server. | The servers |

The servers need nothing installed to run a generated script: `sh SCRIPT [options]`.

## 2. What is verified and what is not (read this)

| Area | Status |
|---|---|
| Shell side (runtime, `scriptix` command, collection, signatures, timeouts, snapshots, rollback) | Tested on Linux with `dash` and `bash`: 30 test files, 645 checks, all passing (`docs/engineering/TEST_REPORT.md`). |
| **AIX** | **Not run on AIX.** Linux tests are not AIX evidence. Plan: `tests/aix/AIX_VALIDATION_PLAN.md`. |
| C# (app and CLI) | Builds with 0 warnings, 0 errors (2026-12-15). App opened and driven through every tab; CLI commands tested. See `docs/engineering/TEST_REPORT.md`. |
| Collection over real ssh | Tested only against a fake `ssh` that runs the command locally. |
| Packages (deb, rpm, AIX; release assets) | Rebuilt from 2.9.8 on 2026-12-15. The .deb was installed and used on Ubuntu 24.04; the rpms were checked, not installed; AIX files only syntax-checked. |
| `docs/guide.html` | Regenerated 2026-12-15 (has section 18b). |

Nothing here is claimed production-ready.

## 3. Design rules (what always holds)

1. **Security never makes a run fail by default.** Script signing is OFF unless you turn it on. A collector that is down never changes a run's exit code.
2. **The one default refusal:** with `--prod`, a script that no longer matches the SHA-256 stored in it is refused (exit 3, nothing changed). This detects edits and damage.
3. **Every modifying run takes a configuration snapshot first** and rolls back automatically on failure (modes below). Opting out needs typing `YES` twice on the server's terminal; `-y` cannot bypass it.
4. **Originals are never deleted by delivery.** `--ship` and `--collect` copy; the run folder stays.
5. **Delivered evidence is never overwritten.**
6. **Unknown ssh host keys are never accepted automatically** for `--collect`.
7. **No secrets on command lines or in logs.** Signing passwords come from an environment variable name, never a value. Destination profiles hold no passwords.
8. A check that cannot be done is reported as not done; it is never counted as passed.

## 4. Installing and building

- **Build the app:** Windows 10/11, .NET 8 SDK: `dotnet build ScriptIX.sln -c Release` (details and publish: `docs/BUILD.md`). `TreatWarningsAsErrors` is on in Core.
- **Run the script tests:** Linux/WSL with `python3`, `dash`, `bash`, `openssl`; root for `t30`:
  `cd tests/shell && for t in t*.py; do python3 $t || echo FAILED $t; done`
- **Install `scriptix` on a server:** from a package made by the app or `scriptix-cli package` (`--type deb,rpm,aixrpm,aix`). Files: command, scripts in `/usr/share/scriptix/scripts`, state in `/var/lib/scriptix` (runs in `/var/lib/scriptix/runs/NAME/`).
- **No install at all:** copy one script and run `sh SCRIPT`. Servers with no network path from the PC: `scriptix-cli handoff` (folder to carry) or `scriptix-cli serve`.

## 5. The app, page by page

| Page | Purpose |
|---|---|
| Rules | Open a rules/SCAP/CIS file, tick rules, choose profile, tailor, make scripts. |
| Manual | Type or paste your own commands to make a script. |
| Script | View the script, copy it, save it, run over SSH, run checks. |
| Servers | Saved servers (`%LOCALAPPDATA%\ScriptIX\servers.json`), run check or change scripts on several. |
| Results | Open results (`results_*.csv`), see failed rules, fix failed, export reports, **Send copies…** (collector panel), Report details. |
| Backup | Backup workspace tools. |
| Help | Built-in help (command reference). |

Files the app keeps (Windows, `%LOCALAPPDATA%\ScriptIX\`): `servers.json`, `delivery.json` (collector destinations), `signing.json` (only if you set up signing), `autosave.json`, `logs\crash_log.txt`, `ssh\` (one folder per SSH run, named by date and time).

## 6. Generated script: every option (`sh SCRIPT [options]`)

Read-only / information: `--selftest`, `--aix-info`, `--list`, `--verify`, `--verify-signature`, `--preflight`, `--help`, `--version`.

Running: no option = explain, then ask "Apply? [y/N]". `-y/--yes` no question. `--dry-run` change nothing. `--stop-on-fail`. `--only ID,ID`. `--skip ID,ID`.
`--timeout SEC` per command (0 = none; measured on the wall clock; the command and everything it started are killed). `-v/--verbose` live progress (default in generated scripts). `-q/--quiet`.
`--ticket REF` recorded in log, audit trail, syslog. `--window HH:MM-HH:MM` modifying runs refuse outside it (local time; `22:00-04:00` crosses midnight).
`--exceptions FILE` accepted-risk list (default `/etc/scriptix/exceptions.conf`; lines `ID|until YYYY-MM-DD|owner|reason|ticket`; root-owned, not group/world-writable). `--debug` writes `debug_*.txt`. `--no-syslog`.

Safety: `--prod` (mandatory snapshot, stop at first failure, rollback on failed health check, type the host name, or `--confirm-host NAME` with `-y`). `--snapshot-only`. `--snapshot-paths A,B`. `--restore-snapshot DIR|FILE.tar`.
`--rollback fail|health|off` (default fail; `off` needs `YES` twice). `--health-cmd CMD`. `--confirm-window SEC` (+ `--keep` / `--revert` from a second login). `--no-snapshot` (needs `YES` twice). `--undo MANIFEST` (+ `--undo-only ID,ID`, `--dry-run`).

Signing (optional): `--require-signature`, `--sig FILE`, `--pubkey FILE`, `--allow-unsigned`, `--verify-signature`. See section 8.
Four-eyes approval (optional): `--require-approval`, `--approval FILE`, `--approver-keys DIR`. See section 8b.

Delivery: `--ship`, `--ship-when`, `--ship-key`, `--ship-port` (older flat archive). `--collect`, `--collect-files`, `--collect-dir`, `--collect-group`, `--collect-key`, `--collect-port`, `--collect-known-hosts`, `--collect-when`, `--collect-allow-unverified`, `--collect-run DIR`. See section 9.

Environment: `SX_MINFREE_MB=NN` changes the free-space limit (default 100 MB) that a modifying run needs where it writes.

### Exit codes
| Code | Meaning |
|---|---|
| 0 | all commands passed |
| 1 | at least one command failed |
| 2 | usage error (nothing ran) |
| 3 | precondition failed: not root, lock held, low disk space, wrong host name, outside the change window, script changed (`--prod`), a **required** signature missing/invalid, preflight not ready |
| 4 | interrupted (Ctrl-C, `kill`) |
| 5 | rolled back automatically |
| 6 | `--collect-run` only: something is still undelivered |

A normal run with `--collect` keeps the run's own exit code even if delivery fails.

### Output of a run: folder `./scriptix_<kind>_<host>_<time>/` (mode 0700)
`run_*.txt` full log; `history_*.txt`; `results_*.csv`; `summary_*.json` (state, exit code, counts, `run_id`, signature state, folder); `audit_*.txt` (who ran what, when; same lines to syslog); `debug_*.txt` (only with `--debug`); `changes_*.manifest` and `backup/` (only when something changed); `CONFIG_CHANGES.tsv`; `snapshot/`; `delivery_status.txt`, `delivery_targets.txt` (only with collection).
Via the installed command the folder is under `/var/lib/scriptix/runs/NAME/`.

## 7. The installed `scriptix` command
`list`, `scan [NAME...]`, `status`, `results`, `diff`, `export`, SCAP: `content`, `info`, `eval`, `add`, `report`, `guide`, `fix`, `tailor`, `validate`, `xccdf ...`.
Other servers: `ssh [USER@]HOST...` (options: `-c`, `--profile`, `--out`, `-f`, `-s`, `-i`, `-p`, `--sudo`, `-q`, `--via pipe|scp|scp-old|sftp|rsync`, `--jump`, `--ssh-opt`, `--apply NAME`, `--ticket`, `--ship*`, `--max-fail`, `--continue-on-fail`, `--window`, `--no-syslog`), `servers`.
Safety/ops: `preflight`, `preview`, `apply NAME [options]`, `undo [MANIFEST] [--only] [--dry-run]`, `snapshot`, `restore`, `exceptions [list|add|remove]`, `ship`, **`collect`**, `audit`, `summary`.
`apply` passes its options to the script and first checks that the script still matches its SHA-256. If signing is on (`--require-signature`, `--require-approval`, `/etc/scriptix/require_signed` or `/etc/scriptix/require_approval`) it also checks the signature **from outside the script**.
Run `scriptix` with no arguments for the full text.

## 8. Script signing (optional, OFF by default)

**Why:** the SHA-256 inside a script only detects accidental damage; whoever edits a script can recompute it. A signature proves the script came from the holder of a private key you trust.

**Off means off:** no key, no `openssl`, no `.sig`, no check. Nothing fails.

**Turn it on** either per run (`--require-signature`) or for a whole server (create the file `/etc/scriptix/require_signed`; then every modifying run needs a valid signature and `--allow-unsigned` is ignored).

**Make keys and sign (on the PC):**
`scriptix-cli keygen --out DIR --name corp [--password-env VAR]` → `corp.key` (private, keep safe) and `corp.pem` (public).
`scriptix-cli sign SCRIPT.sh --key corp.key [--signer NAME] [--password-env VAR]` → `SCRIPT.sh.sig`. Sign **last**: any later change breaks it.
`scriptix-cli verify-sig SCRIPT.sh --pub corp.pem`.
App: create `%LOCALAPPDATA%\ScriptIX\signing.json` with `KeyPath`, `Signer`, `PasswordEnv` (the *name* of an environment variable); then SSH runs from the app sign the script and upload the `.sig`. If signing is configured and fails, **nothing is sent** (the app says why).

**On the server:** copy the public key to `/etc/scriptix/trusted_keys/` (several keys = key rotation). The directory and key must be owned by root and not writable by group/others when running as root. `sh SCRIPT --verify-signature` prints the key id, signer and digest.
**Algorithm:** RSA, SHA-256, PKCS#1 v1.5, checked with `openssl dgst -sha256 -verify`. `.sig` is base64; `#` header lines in it are informational and not covered. Key id = first 16 hex of SHA-256 of the public key (SPKI DER).
**Rules when on:** a present-but-wrong signature is never overridden. A missing signature can be overridden only with `--require-signature --allow-unsigned` (audited as `unsigned_override`), never under the server policy file. No `openssl` → fails closed (when required). The runtime pins `PATH=/usr/bin:/bin:/usr/sbin:/sbin`: an `openssl` only in `/opt/freeware/bin` (common on AIX) is not found; link it into `/usr/bin`.
**Limit:** an edited script can skip its own checks; `scriptix apply` verifies from outside, a hand-run edited script does not protect itself.

## 8b. Four-eyes approval (optional, OFF by default)

**Why:** a signature proves who wrote a script. Many change processes also require that a *second* person approved this exact change before it runs in production.

**Turn it on** per run (`--require-approval`) or for a whole server (create `/etc/scriptix/require_approval`, owned by root). Under the server policy nothing on the command line can turn it off, and `--approver-keys` is ignored. Approval always requires the author's signature as well (section 8), so `--allow-unsigned` has no effect.

**Approve (on the approver's PC or automation host):**
`scriptix-cli approve SCRIPT.sh --key approver.key --ticket CHG0042 [--approver NAME] [--valid 8h] [--password-env VAR]` → `SCRIPT.sh.approval`.
`--valid` is 1 minute to 90 days (`90m`, `8h`, `3d`); the default is 8 hours. The command refuses a key that signed the script.
`scriptix-cli verify-approval SCRIPT.sh --pub approver.pem` checks it as a server would.

**On the server:** put the approvers' public keys in `/etc/scriptix/approver_keys/` (root-owned, not writable by others), separate from the authors' keys in `/etc/scriptix/trusted_keys/`. Copy `SCRIPT.sh.sig` and `SCRIPT.sh.approval` next to the script.

**What is checked:** the approval is a signed statement (`scriptix-approval 1`, script SHA-256, ticket, approver, expiry in UTC). The run is refused (exit 3, nothing changed, audited) when the approval is missing, not signed by an approver key, changed after signing, for another script, expired, made with the key that signed the script, or for another ticket than `--ticket`. An approved run records `approval_verified` with the approver, the ticket and the author's key id; the approval's ticket becomes the run's ticket when `--ticket` is not given. `--preflight` shows the approval state. Dry runs and check scripts need no approval.

## 8c. Patch kits (`scriptix-cli patch`)

`scriptix-cli patch --os linux --pm dnf|yum|apt|zypper [--scope security|all]` or `scriptix-cli patch --os aix [--source DIR --level 7300-03-01-2446] [--ifix FILE[=LABEL]]... [--alt-disk hdiskN]`, with `[--reboot never|if-needed] [--min-free-mb N] [--timeout SECONDS] [--prod] [--out DIR]`.

The kit folder holds `patch_plan.csv` (every command, as a ScriptIX rules file you can edit and load in the app), `RUNBOOK.md` (waves, approval, rollback), `scriptix_check.sh` (read-only: what is pending), `scriptix_apply.sh` (stops at the first failed step) and `scriptix_undo_rules.sh` where the platform can undo.

| Platform | Prechecks | Patch | Undo |
|---|---|---|---|
| dnf, yum | package manager present, free space in `/var` | `upgrade --security` or `upgrade`; the transaction id is kept in `/var/lib/scriptix/patch_txn` | `history undo` of exactly that transaction |
| apt | as above | `unattended-upgrade` (security) or `apt-get upgrade` keeping local configuration | none: take a snapshot or backup |
| zypper | as above | `patch --category security` or `update` | none (snapper on Btrfs) |
| AIX | `lppchk -v`, free space in `/usr`, update source readable | optional `alt_disk_copy` clone; `install_all_updates` to the given level; `emgr -p` then `emgr -X` per interim fix; `lppchk -v` afterwards | `emgr -r -L LABEL`; TL/SP: boot the clone |

Every step is skipped when it is already done (level reached, fix installed, nothing pending), so a kit can be run again. The reboot step reports a needed reboot, or reboots in one minute with `--reboot if-needed`. The AIX commands follow IBM's documented usage but have not been run on AIX by the project yet.

## 8d. Fleet dashboard (`scriptix-cli dashboard`)

`scriptix-cli dashboard DIR|RESULTS... [--out dashboard.html] [--json F.json] [--title T] [--stale-days 7] [--fail-under PCT]` reads every `results_*.csv` under the folders, for example a collector folder. Per server: compliance of the latest run (passed / (passed + failed)), trend, passed, failed and other counts, last run and stale flag. Fleet: overall compliance, servers with failures, regressions (rules that passed in the previous run of the same kind and fail now) and the most common failures. Output is one HTML file with no external resources; `--json` writes the same data. `--fail-under` exits 1 when the fleet compliance is below the threshold. In the app: **Results > Fleet dashboard…**.

## 9. Verified collection (`--collect`)

**Purpose:** keep a verified copy of each run's evidence on a collector, so it survives the loss of the scanned server.

**Destination:** `[USER@]HOST[:PORT]` (ssh **key** login; no passwords) or an absolute folder (for example an NFS mount). Up to 5 per run.
**Categories** (`--collect-files`, applies to the `--collect` that comes **after** it; default `all`):
`reports` (`*.html *.xml *.pdf`), `csv` (`results_*.csv`), `summary` (`summary_*.json`), `logs` (`run_*.txt history_*.txt`), `audit` (`audit_*.txt`), `debug` (`debug_*.txt`), `changes` (`*.manifest CONFIG_CHANGES.tsv`).
**Never sent:** snapshots, backups, symlinks, files with unusual names.
**Layout at the collector:** `BASE/[GROUP/]HOST/YYYY/MM/DD/RUN-YYYYMMDD_HHMMSS/` plus `manifest.json` (schema, tool, version, run_id, host, OS, target id, group, ticket, operator, categories, each file with size and SHA-256). `BASE` is `--collect-dir` (default `ScriptIX-Collection`); for a folder destination the folder itself is the base.
**How it works:** files are copied and hashed first; the *copies'* size and SHA-256 go in the manifest; upload goes to `.staging-RUNID`; the collector verifies size, SHA-256 and the manifest hash; only then the folder is moved into place. A failed upload leaves no final folder.
**Results per destination:** delivered (verified) · `delivered_unverified` (size only, see below) · conflict (a different or damaged copy already exists; **never overwritten**) · failed (with the reason in words: host key, permission denied, disk full, unreachable).
**Repeat:** sending the same run again changes nothing ("already there and identical"). The audit trail and run log legitimately grow after delivery (they record it), so a repeat requires only that they exist; every other file must match.
**No SHA-256 tool on the sending server:** refused, unless `--collect-allow-unverified` (size-only, labelled).
**ssh options used:** `BatchMode=yes`, `StrictHostKeyChecking=yes`, `ConnectTimeout=15`, optional `-i KEY`, `-p PORT`, `UserKnownHostsFile`. The server must already know the collector's host key.
**Retry:** `sh SCRIPT --collect-run RUNFOLDER` or `scriptix collect --retry` re-sends only destinations whose last state is not delivered (no re-scan). Exit 0 if all delivered, 6 otherwise.
**When:** `--collect-when fail` sends only if a command failed or the run rolled back. Failed and interrupted runs are collected too.
**Audit events:** `collect_started`, `collect_ok`, `collect_failed`. **Preflight:** one row per collector (folder writable/creatable; ssh key login works and host key known), writes nothing there.
**Installed command:** `scriptix collect [NAME] --to DEST [--include CATS] [--to DEST2 --include CATS2] [--dir D] [--group G] [--key F] [--known-hosts F] [--allow-unverified]`, `--list`, `--status`, `--retry`.
**App:** Results → **Send copies…**. Destinations are saved in `%LOCALAPPDATA%\ScriptIX\delivery.json`; those switched on are added to every SSH run; the panel shows the last delivery state read from `delivery_status.txt` next to the open results, and copies `scriptix collect --retry`. Key and known_hosts paths are paths **as the server sees them**. The app does not copy files itself; the server does, and reports back.
**Older `--ship`:** unchanged (flat archive + `.sha256` sidecar, no staging or conflict handling). Do not point `--ship` and `--collect` at the same folder.

## 10. Snapshot, rollback, undo
Every modifying run first snapshots configuration files and system state into `snapshot/`. If a command fails (`--rollback fail`, default) or the health check fails (`health`), changes are rolled back; exit 5. `--undo MANIFEST` restores recorded changes later; `--restore-snapshot` restores the whole snapshot. `--confirm-window SEC` rolls back unless you run `--keep` from another login. A snapshot covers configuration files and recorded system state, **not** packages, databases or external state: keep an independent backup for those.

## 11. Other server-side gates
Root required for modifying runs; one run at a time (lock in `/var/run/scriptix.lock` or `/tmp/scriptix.lock`); at least 100 MB free (`SX_MINFREE_MB`); change window; host-name confirmation with `--prod`; `--preflight` reports all of these read-only (exit 0 ready, 3 not ready).

## 12. Reports and SCAP
Export from Results: PDF (needs Edge or Chrome), Word, Excel, CSV, HTML, text, Markdown, JSON, XCCDF, ARF. `scriptix-cli report`, `compare`, `matrix`, `dashboard`, `cvss`, `oscap`, `fix --type bash|ansible|puppet|kubernetes|ignition|blueprint|kickstart|bootc`, `tailor`, `guide`, `info`, `check-content`, `profiles`, `validate`. Full list: `scriptix-cli` with no arguments. SCAP/OVAL evaluation here is as implemented in earlier versions; **no new SCAP/OVAL work or fixtures were added since 2.9.6.**

## 13. What 2.10.0 does NOT do
Run on AIX (the patch kits, approvals and runtime are tested on Linux only); patch kits for Solaris, HP-UX or the BSDs; SUMA downloads or NIM operations (the AIX kit uses an lpp_source or NFS directory you provide); an approval flow inside the Windows application (approve with `scriptix-cli`); carrying `.sig` and `.approval` files over the app's SSH runs (use packages or the hand-off folder); a hosted dashboard service (the dashboard is a file); Windows Credential Manager; SCAP/OVAL fixture work.

## 14. Migrating
From 2.9.x: nothing is required. Approval, patch kits and the dashboard are new and optional; regenerate scripts to get `--require-approval`. From 2.9.5: nothing is required. `--prod` behaves as before. Signing and collection are new and optional. Regenerate scripts to get 2.9.6 and 2.9.7 features (old scripts keep the runtime they were made with).

## 15. Tests (what each file covers)
`t33` four-eyes approval (and the Linux `scriptix-cli` round trip) · `t26` signatures · `t27` timeouts/interrupts · `t28` ssh signature plumbing · `t29` collection (fake ssh) · `t30` installed `scriptix collect` · `t31` Windows profile rules vs server rules · `t24/t25` `--ship` · `t13/t14` snapshot, rollback · `t17` verbose progress · `t19` enterprise controls · `t20` diagnosability · `t21`, `t22`, `t23` package, exceptions, fleet · `t5–t9` AIX/POSIX compatibility rules · `t10/t11` backup · `t12` ssh arguments · `t15/t16` C#/XAML static checks · `t18` this documentation set exists and is current · `t4` handoff · `t1`, `t3` apply, restore and rollback basics.

## 16. Glossary
**Collector** a server or folder that receives copies of run evidence. **Run folder** the output folder of one run. **Run id** `RUN-YYYYMMDD_HHMMSS`. **Snapshot** copy of config files/state before the first change. **Manifest** list of files with size and SHA-256 (also the changes manifest used by `--undo`; the two are different files). **Preflight** read-only readiness report. **Trusted key** a public key in `/etc/scriptix/trusted_keys/`.
