# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the project uses [Semantic Versioning](https://semver.org/spec/v2.0.0.html). Engineering detail and verification for each release are in [docs/engineering/CHANGE_REPORT.md](docs/engineering/CHANGE_REPORT.md).

> **2.10.0 is the final release of the free open-source edition.** Later versions are released as [ScriptIX Pro](https://github.com/AdhX56/ScriptIX#scriptix-pro), the paid edition.

## [Unreleased]

## [2.10.0] - 2026-12-16

### Added
- **Fleet compliance dashboard.** `scriptix-cli dashboard DIR...` and **Results > Fleet dashboard…** in the app build one self-contained HTML page from every `results_*.csv` under the folders given, such as a collector folder: compliance per server with a trend line, rules that changed since each server's previous run (regressions first), the most common failures across the fleet and servers not scanned recently. `--json` writes the same data; `--fail-under PCT` makes scheduled jobs fail when the fleet drops below a threshold.
- **Four-eyes approval.** `scriptix-cli approve SCRIPT --key approver.key --ticket CHG...` writes `SCRIPT.approval`, a signed statement of the script's SHA-256, ticket, approver and expiry. With `--require-approval`, or on servers with `/etc/scriptix/require_approval`, a modifying run is refused unless the approval verifies against `/etc/scriptix/approver_keys/`, matches the script, has not expired, matches `--ticket`, and was made with a different key from the one that signed the script. The server policy cannot be overridden from the command line; approval implies a required signature; the installed `scriptix apply` command enforces it too. `scriptix-cli verify-approval` checks an approval as a server would.
- **Patch kits.** `scriptix-cli patch` writes an editable patch plan, a runbook for rolling out in waves, a read-only preview script, the apply script and an undo script where the platform supports one. Linux: `dnf`, `yum`, `apt`, `zypper`, security-only or all updates; `dnf`/`yum` undo rolls back exactly the transaction the run made. AIX: TL/SP from an lpp_source or NFS directory with `install_all_updates`, interim fixes with `emgr` (preview first, removed by the undo script), an optional `alt_disk_copy` clone as the way back, `lppchk -v` before and after. Steps already done are skipped, prechecks stop the run, and the last step reports or performs the reboot.
- **`scriptix-cli` for Linux and macOS.** Self-contained archives for Linux x64 and arm64 and macOS Intel and Apple silicon are part of each release.
- Documentation site configuration for GitHub Pages (`docs/_config.yml`, `docs/index.md`).

### Changed
- README: positioning for AIX and mixed UNIX estates, comparison with agent-based and Python-based tools, and the new features.
- Repository layout: tests under `tests/` (`shell`, `aix`, `ScriptIX.ImportTests`), engineering records under `docs/engineering/`, helper scripts under `tools/`. Prebuilt packages are no longer stored in the source tree; they are published as release assets (see [docs/PACKAGES.md](docs/PACKAGES.md)).
- Links from the documentation to files outside `docs/` point at GitHub, so they also work on the documentation site.

### Added (repository)
- `tests/shell/run-all.sh`: runs the whole shell suite and prints a summary.
- `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md`, `SUPPORT.md`, issue and pull request templates, `.editorconfig`.

Scripts made with earlier versions keep working unchanged; regenerate them to use `--require-approval`.

## [2.9.8] - 2026-12-15

### Changed
- The app, its installer, every generated script and the Linux and AIX packages now describe ScriptIX as a shell script maker and server automation tool for AIX, Linux and UNIX, not only a hardening tool: the window title, the sidebar, the welcome tour, the script's `--help`, the `.deb`/`.rpm` summary and description, the AIX fileset description, the Windows file description and the installer's comments.
- README: an overview of what ScriptIX is used for (AIX scripting, running scripts on many servers, applying CIS benchmarks, patch and vulnerability checks, compliance scanning, configuration backup) and every capability, grouped by task.

No behaviour changed. Scripts made with 2.9.7 and 2.9.8 differ only in the first lines of `--help`.

## [2.9.7] - 2026-12-15

### Added
- **CIS compliance scan reports.** The results of a CIS compliance scan by Tenable Nessus or Security Center open directly, as a PDF report, a `.nessus` file or a CSV export. Each failed or warning finding becomes a rule. Where the audit ran one command with an expected pattern, that command is the check and the pattern is translated to POSIX `grep -E`; "Manual Review Required" becomes a question in the check script. Long commands that the PDF broke over lines are rebuilt exactly from the two copies the report prints.
- `.nessus` and CSV compliance exports now carry the audit command, the expected pattern and the `# command` lines of the solution, instead of notes only. A CSV `Plugin` column is read as the finding id.
- CIS PDFs: headings without *(Automated)/(Manual)* (recognised by the *Profile Applicability* that follows), section labels without a colon, and PDFs that print commands in their normal font (`# command` lines are taken; those checks are marked *Needs review* because the expected output cannot be told from prose).
- Clear messages for a password-protected PDF and for a PDF whose fonts do not say which letters they draw.
- `tests/ScriptIX.ImportTests`: 120 checks on PDFs built in memory (standard, AIX, old style, no status, body-font commands, fake bold, a scan report with wrapped commands, `.nessus`, CSV, non-CIS, empty and damaged files) and on the pattern translation. `tests/shell/t32_imported_patterns.py` runs the translated patterns through `grep -E` under `dash`.

### Fixed
- PDF text: a font was taken for monospace when its name contained "code", so every line of a report set in *Arial Unicode* was read as a command. Fixed and proportional pitch is now measured per font over the whole document.
- PDF text: a line near the top or bottom of a page that happened to repeat (such as *Remediation:* or *Profile Applicability:*) was removed as a running header, silently dropping that section of some recommendations. Only the outermost lines of a page, at the same height on many pages, are removed now.
- PDF text: diagonal watermarks and glyphs printed twice for a bold effect no longer mix into the text.
- A check command with `>` inside quotes (for example `rpm -q --queryformat '... --> ...'`) was taken for a command that writes a file and dropped.

## [2.9.6] - 2026-12-15

First public release.

### Added
- **Windows installer** (`ScriptIX-2.9.6-setup-win-x64.exe`): per-user install without administrator rights (all-users optional), Start menu entry, optional desktop shortcut, optional `scriptix-cli` on the PATH, clean uninstall that also removes the PATH entry.
- **Portable edition** (`ScriptIX-2.9.6-portable-win-x64.zip`): no installation. A `portable.txt` file next to the exe keeps settings, server list and logs in a `data` folder beside it; if that folder is read-only, the normal location is used.
- Both editions are self-contained: the .NET runtime is no longer a prerequisite.
- `tools/build-release.ps1` builds both editions and `SHA256SUMS.txt` in one step.
- Application icon for the app, the command line tool and the installer.
- **Verified copies of every run.** `--collect DEST` (USER@HOST[:PORT] with ssh key login, or an absolute folder) sends the chosen categories to up to five collectors, checks size and SHA-256 at the collector, never overwrites, and keeps the originals. `scriptix collect NAME --to DEST`, `--status`, `--retry`. In the app: **Results > Send copies…**. Guide: section 18b.
- **Signing is OFF by default.** Nothing changes for you: no keys, no extra steps. If you want proof of who made a script, turn it on: add `--require-signature` to a run, or create `/etc/scriptix/require_signed` on a server to require it for every change. Then a detached `SCRIPT.sig` must verify against a public key in `/etc/scriptix/trusted_keys/*.pem`. A signature that is present but wrong is never overridden; `--allow-unsigned` (audited) works only with `--require-signature`, not with the server policy file.
- **Make and use keys.** `scriptix-cli keygen`, `scriptix-cli sign SCRIPT.sh --key corp.key`, `scriptix-cli verify-sig`. On the server: `sh SCRIPT --verify-signature`; `scriptix apply` checks the signature from outside the script before it starts.
- **Timeouts** are measured on the wall clock. SSH runs from the app sign the script and upload the `.sig` with it (set up `%LOCALAPPDATA%\\ScriptIX\\signing.json`). Details and limits are in [docs/engineering/CHANGE_REPORT.md](docs/engineering/CHANGE_REPORT.md).

### Fixed
- The solution did not compile (`PasteBlock.cs`, CS1073).
- Shell injection through `scriptix collect` option values (`--to`, `--include`, `--dir`, `--group`, `--key`, `--port`, `--known-hosts`).
- *Send copies… > On / off* did not refresh the tick box in the list.
- A computed field (`IsFolder`) was written into `delivery.json`.
- `scriptix-cli sign` ignored unknown options instead of rejecting them.
- Servers page: columns were squeezed until headers, tick boxes and the client drop-down were cut off; the table now keeps its column widths and scrolls sideways.
- Linux and AIX packages rebuilt from 2.9.6 (they still held 2.6.1).
- CIS PDF import (experimental): benchmarks that print commands without a `#` or `$` prompt (the CIS AIX benchmarks) now get their audit commands and expected output. The CIS IBM AIX 7.1 Benchmark v2.0.0 went from 4 to 158 of 207 recommendations with a check. One-line expected output tolerates the spacing AIX commands produce; "should yield no output" ignores error messages such as "file does not exist".
- CIS PDF import: a command in an Audit section that would change the system (for example `chuser account_locked=true`, printed after an English comment line) is no longer used as a check; the importer lists it as a problem and leaves it to a person.
- CIS PDF import: a recommendation with a fix but no usable check is marked *Needs review* instead of *Ready*, so it is never ticked automatically.

### Changed
- Licensed under the Apache License, Version 2.0 (the previous LICENSE file was incomplete).

## [2.9.5]

### Added
- **Audit trail.** Every modifying run writes `audit_*.txt` (who, which host, which ticket, which script SHA-256, what happened: started, snapshot ready, rollback, finished) and sends the same lines to syslog (`auth.notice`, tag `scriptix`) when `logger` exists. Commands and their output are never written to the audit trail. `--no-syslog` keeps it local.
- **`summary_*.json` for automation.** One small file per run: version, host, operator, ticket, start and end time, state, exit code, counts, output folder, snapshot. A pipeline or a ticket system can read it without parsing the log.
- **`--preflight`.** A read-only readiness report for the server in front of you: root, script integrity (SHA-256), writable output folder, free disk space, no other run active, required tools, audit logging. Exit 0 = ready, 3 = not ready.
- **Disk-space gate.** A modifying run refuses to start (exit 3, nothing changed) when less than 100 MB is free where the output goes. `SX_MINFREE_MB=NN` changes the limit.
- **`--prod` checks the script.** On production the script must still match the SHA-256 it was generated with; a changed script is refused before anything runs.
- **Change window.** `--window 22:00-04:00`: a run that changes the server refuses outside the window (exit 3, nothing changed). Dry runs and checks are always allowed. Over SSH it is an allowed run argument.
- **Exceptions (accepted risks).** One line per rule in `/etc/scriptix/exceptions.conf` (or `--exceptions FILE`): `ID|until YYYY-MM-DD|owner|reason|ticket`. A rule with a valid exception is skipped (`EXCEPTION`), logged with owner and reason, and counted in the summary; after its date it runs again and warns. The file must be owned by root and not writable by others, or the run is refused. With the package: `scriptix exceptions add ID --until 2027-03-31 --reason "legacy app" --ticket CHG1`, `list`, `remove`.
- **Send the reports to a collector (`--ship`).** After a run, the run log, history, results csv, summary, audit trail and change list are also sent to another server (`--ship USER@HOST:/reports`, ssh key login) or to an absolute folder such as an NFS share (`--ship /mnt/collect`). Up to 5 places; the originals stay where they are; each archive comes with a `.sha256` file. Snapshots and backups of configuration files are never sent. `--ship-when fail` sends only when something failed; `--ship-key FILE` and `--ship-port N` set the ssh login. A shipment that fails is a warning in the log and an `ship_failed` audit event; it never changes the result of the run. `--preflight --ship ...` tests every collector first. With the package: `scriptix scan --ship DEST`, `scriptix ssh ... --ship DEST` (results from every server land on the collector) and `scriptix ship DEST [NAME]` for the last run.
- **Safer fleet rollouts.** `scriptix ssh --apply NAME` now stops after the first server that fails, so a bad change reaches one server, not all (`--max-fail N`, `--continue-on-fail`, `--window`).
- **Easy to debug.** `--debug` writes `debug_*.txt`: the settings of the run, every decision (gates, lock, snapshot, each command's result and time, rollback). It never contains command output. Independently of `--debug`, a run that stops before writing its report now says so, with the step it was in (`lock-and-start`, `snapshot`, `commands`, `post-checks`, `rollback`, `report`) in the screen, the log and the audit trail (`event=aborted`), instead of ending silently.
- **`--ticket REF`.** The change ticket is shown in the header, history, audit trail, syslog and summary. Over SSH it is an allowed run argument.

## [2.9.4]

### Added
- **Live progress for every command (`--verbose`, on by default).** Each command now shows when it starts (time, shell, time limit, running pass/fail/skip count), then a proof-of-life line every 5 seconds while it runs (time spent against the limit, bytes of output so far, the last output line, `no new output for Ns` when it is silent, and the process id), then how it ended (duration, exit code, output size; a command stopped at its limit says so). A slow command can now be told from a stuck one. Progress lines go to the screen; the log keeps only the start and end lines. Use `-q` / `--quiet` for the old results-only output, or generate with `scriptix-cli generate ... --no-verbose` to bake it off. `SX_HEARTBEAT=2 sh SCRIPT ...` changes the 5-second interval. The snapshot step reports the path it is reading and a count every 250 files, and the standalone backup tool prints a timestamped line for each phase (archive, checksum, verify, diff, restore). Over SSH, `--verbose` and `--quiet` are allowed run arguments.
- A command killed at its time limit no longer makes the shell print a stray `Terminated` line.
- Fixed a startup crash on the Backup & Recovery tab (a two-way binding on the read-only script preview). The Save script and Create kit buttons are now disabled, with the message in red, while the selection is invalid, and a failure while the main window starts is reported as "could not start" instead of leaving a half-open app.
- Added a separate **Backup & Recovery** workspace. Choose a full configuration backup, individual categories (security, network, services/startup, cron, package state), or custom absolute paths.
- Save a standalone POSIX shell script only, or create a backup kit with instructions and the selected path list. The target script supports dry-run, backup, checksum verification, file-level diff reports, restore preview and explicit restore apply. Restore creates a pre-restore backup first; pruning newly added files is a separate destructive opt-in.
- The standalone Backup & Recovery workspace remains independent from normal script generation and execution. Separately, every modifying apply, undo and restore operation now takes a mandatory pre-change configuration snapshot by default, whether or not the standalone workspace is used. Read-only checks and dry runs do not snapshot. Disabling the per-run snapshot requires `--no-snapshot` plus two exact uppercase `YES` entries on the target; `-y` cannot bypass the prompt. Failure to capture or verify the snapshot stops the operation before changes.
- Added **MAX Compatibility Mode** profiles for AIX, Ubuntu, Debian, RHEL, CentOS, Rocky Linux, AlmaLinux, Oracle Linux, Amazon Linux, Fedora, Alpine, SUSE Linux Enterprise, openSUSE, Solaris, Illumos, FreeBSD, OpenBSD, NetBSD and generic POSIX Unix. MAX mode blocks Bash and known non-portable syntax, checks that the selected OS family matches the target, adds package-manager mismatch checks for the selected family, and uses the common POSIX `sh` runtime.
- Added per-profile package-state backup path selection and stricter handling of missing paths when creating backups. Backup archive and manifest are both checked with POSIX `cksum` to detect accidental corruption.
- AIX compatibility retains the 2.8.2 release/capability detection, legacy AIX 4.1+ best-effort profile, native Korn shell guard and POSIX checksum fallback. Real AIX validation is still required on each target release/TL/SP.
- The default `fail` rollback policy is fail-fast: a failed command stops later script steps and triggers rollback even when the optional stop-on-fail setting is off. Rollback restores captured file contents, symlink targets, directory ownership/modes and deleted empty directories. Untracked files and directories created during the run are preserved rather than deleted blindly and are listed in the post-rollback change report; this avoids deleting objects an administrator or daemon may have created concurrently.
- The mandatory snapshot and rollback enforcement is embedded in the generated script. Regenerate scripts created by earlier ScriptIX versions before deploying them; old exported scripts retain their older embedded runtime and do not gain these protections automatically.

MAX Compatibility is a conservative portability mode, **not a mathematical guarantee** that an arbitrary command will exist or be accepted on every installation. It cannot override permissions, missing packages, vendor patches, shell customizations, utility-specific options or local security policy. It rejects known incompatibilities and keeps the script in POSIX `sh`; command availability and behavior must still be checked on the actual server.

[Unreleased]: https://github.com/AdhX56/ScriptIX/compare/v2.0...HEAD
[2.10.0]: https://github.com/AdhX56/ScriptIX/releases/tag/v2.0
[2.9.8]: https://github.com/AdhX56/ScriptIX/releases/tag/v1.2
[2.9.7]: https://github.com/AdhX56/ScriptIX/releases/tag/v1.1
[2.9.6]: https://github.com/AdhX56/ScriptIX/releases/tag/v1
