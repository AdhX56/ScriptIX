# Changelog

This file lists the notable changes in each version of ScriptIX.

It follows the [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) format, and version numbers follow [Semantic Versioning](https://semver.org/spec/v2.0.0.html). For the engineering detail behind each release and how it was tested, see [docs/engineering/CHANGE_REPORT.md](docs/engineering/CHANGE_REPORT.md).

> 2.10.0 is the last release of the free, open-source edition. Later versions are released as [ScriptIX Pro](https://github.com/AdhX56/ScriptIX#scriptix-pro), the paid edition.

## [Unreleased]

## [2.10.0] - 2026-12-16

### Added
- A fleet compliance dashboard. Run `scriptix-cli dashboard DIR...`, or use **Results > Fleet dashboard…** in the app, and ScriptIX reads every `results_*.csv` it finds under those folders (a collector folder, for example) and builds one HTML page from them. The page shows each server's compliance with a trend line, the rules that changed since that server's previous run with regressions at the top, the failures seen most often across the fleet, and any servers that haven't been scanned recently. `--json` writes the same data as JSON. With `--fail-under PCT`, a scheduled job fails when the fleet drops below that percentage.
- Four-eyes approval. `scriptix-cli approve SCRIPT --key approver.key --ticket CHG...` writes `SCRIPT.approval`, which is a signed record of the script's SHA-256, the ticket, who approved it and when the approval runs out. If you pass `--require-approval`, or the server has `/etc/scriptix/require_approval`, a run that would change the server only goes ahead when the approval checks out. It has to verify against a key in `/etc/scriptix/approver_keys/`, match the script and the `--ticket` value, still be in date, and come from a different key than the one that signed the script. The server's policy file can't be overridden from the command line. Requiring approval also means requiring a signature, and the installed `scriptix apply` command enforces both. `scriptix-cli verify-approval` lets you check an approval the same way a server would.
- Patch kits. `scriptix-cli patch` writes a patch plan you can edit, a runbook for rolling out in waves, a preview script that changes nothing, the apply script, and an undo script where the platform has a way to undo.
  - On Linux it works with `dnf`, `yum`, `apt` and `zypper`, for security updates only or for everything. With `dnf` and `yum`, the undo script rolls back exactly the transaction the run made.
  - On AIX it installs a technology level or service pack from an lpp_source or an NFS directory with `install_all_updates`, and interim fixes with `emgr`. Interim fixes are previewed first and the undo script removes them. It can take an `alt_disk_copy` clone first so you have a disk to boot back to, and it runs `lppchk -v` before and after.
  - Steps that are already done get skipped, a failed precheck stops the run, and the last step either reports that a reboot is needed or reboots.
- `scriptix-cli` for Linux and macOS. Each release now includes archives for Linux x64 and arm64 and for macOS on Intel and Apple silicon. They don't need .NET installed.
- Configuration for a GitHub Pages documentation site (`docs/_config.yml` and `docs/index.md`).

### Changed
- The README now explains who ScriptIX is for (AIX and mixed UNIX environments), compares it with agent-based and Python-based tools, and describes the new features.
- The repository is reorganised. Tests are under `tests/` (`shell`, `aix` and `ScriptIX.ImportTests`), engineering records are under `docs/engineering/`, and helper scripts are under `tools/`. Prebuilt packages aren't kept in the source tree any more. You'll find them attached to each release instead (see [docs/PACKAGES.md](docs/PACKAGES.md)).
- Links from the documentation to files outside `docs/` now point at GitHub, so they work on the documentation site too.

### Added to the repository
- `tests/shell/run-all.sh`, which runs the whole shell test suite and prints a summary.
- `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md`, `SUPPORT.md`, issue and pull request templates, and `.editorconfig`.

Scripts made with earlier versions still work as before. To use `--require-approval`, generate them again with 2.10.0.

## [2.9.8] - 2026-12-15

### Changed
- ScriptIX used to call itself a hardening tool. The app, the installer, the generated scripts and the Linux and AIX packages now describe it as a shell script maker and server automation tool for AIX, Linux and UNIX. The new wording appears in the window title, the sidebar, the welcome tour, the script's `--help`, the `.deb` and `.rpm` summary and description, the AIX fileset description, the Windows file description and the installer's comments.
- The README now has an overview of what people use ScriptIX for (scripting for AIX, running scripts on many servers, applying CIS benchmarks, checking patches and vulnerabilities, compliance scanning and configuration backups) and lists the features by task.

Nothing behaves differently. A script made with 2.9.8 differs from one made with 2.9.7 only in the first lines of its `--help` text.

## [2.9.7] - 2026-12-15

### Added
- CIS compliance scan reports. ScriptIX now opens the results of a CIS compliance scan from Tenable Nessus or Security Center, whether it's a PDF report, a `.nessus` file or a CSV export. Each failed finding, and each warning, becomes a rule. When the audit ran a single command and compared its output with a pattern, that command becomes the check and the pattern is translated to POSIX `grep -E`. Findings marked "Manual Review Required" become a question in the check script. When the PDF breaks a long command across lines, ScriptIX puts it back together exactly, using the two copies of it that the report prints.
- `.nessus` files and CSV exports now bring in the audit command, the expected pattern and the `# command` lines from the solution. Before, only the notes came through. A `Plugin` column in a CSV file is used as the finding's ID.
- More CIS PDF layouts are understood. These include headings without *(Automated)* or *(Manual)*, which are recognised by the *Profile Applicability* line after them, section labels without a colon, and PDFs that print commands in the normal body font. In that last case ScriptIX takes the `# command` lines, but marks the checks *Needs review*, because it can't tell the expected output from the surrounding text.
- A clear message when a PDF is password-protected, or when its fonts don't say which letters they draw.
- `tests/ScriptIX.ImportTests`, with 120 checks. They run against PDFs built in memory (standard, AIX, old-style, without status, with commands in the body font, with fake bold, a scan report with wrapped commands) and against `.nessus` and CSV files, non-CIS files, empty files and damaged files, and they test the pattern translation. `tests/shell/t32_imported_patterns.py` runs the translated patterns through `grep -E` under `dash`.

### Fixed
- Any font with "code" in its name was treated as a monospace font, so in a report set in *Arial Unicode* every line was read as a command. ScriptIX now measures each font across the whole document to decide whether it's fixed-width.
- A line near the top or bottom of a page that happened to repeat, such as *Remediation:* or *Profile Applicability:*, was removed as if it were a running header, and that section of the recommendation went missing without any warning. Now only the outermost lines of a page are removed, and only when they sit at the same height on many pages.
- Diagonal watermarks, and letters printed twice to look bold, no longer end up mixed into the text.
- A check command with `>` inside quotes, such as `rpm -q --queryformat '... --> ...'`, was mistaken for a command that writes to a file and was dropped.

## [2.9.6] - 2026-12-15

The first public release.

### Added
- A Windows installer (`ScriptIX-2.9.6-setup-win-x64.exe`). By default it installs for the current user without administrator rights, though you can install for all users instead. It adds a Start menu entry and, if you want them, a desktop shortcut and `scriptix-cli` on the PATH. Uninstalling removes everything, including the PATH entry.
- A portable version (`ScriptIX-2.9.6-portable-win-x64.zip`) that needs no installation. If there's a `portable.txt` file next to the program, settings, the server list and logs go into a `data` folder beside it. If that folder can't be written to, the usual location is used.
- Neither version needs the .NET runtime installed any more.
- `tools/build-release.ps1` builds both versions and `SHA256SUMS.txt` in one go.
- An icon for the app, the command-line tool and the installer.
- Checked copies of each run. `--collect DEST` sends the categories you pick to as many as five collectors. A destination can be `USER@HOST[:PORT]` with an SSH key login, or an absolute folder path. ScriptIX checks the size and SHA-256 of each copy at the collector, never overwrites anything there, and leaves the originals where they are. On the server, use `scriptix collect NAME --to DEST` with `--status` or `--retry`. In the app it's **Results > Send copies…**, and section 18b of the guide covers it.
- Script signing, which stays off unless you turn it on, so if you don't need it nothing changes and you don't need any keys. To require a signature for one run, add `--require-signature`. To require it for every change on a server, create `/etc/scriptix/require_signed` there. A script then needs a detached `SCRIPT.sig` that verifies against one of the public keys in `/etc/scriptix/trusted_keys/*.pem`. A signature that's present but wrong is always refused. `--allow-unsigned` gets around a missing signature, and is recorded in the audit trail, but it only works with `--require-signature` and not with the server's policy file.
- Commands for keys and signatures: `scriptix-cli keygen`, `scriptix-cli sign SCRIPT.sh --key corp.key` and `scriptix-cli verify-sig`. On the server, `sh SCRIPT --verify-signature` checks a script, and `scriptix apply` checks the signature from outside the script before starting it.
- Time limits are now measured on the wall clock. When the app runs a script over SSH, it signs the script and uploads the `.sig` file with it, once you've set up `%LOCALAPPDATA%\\ScriptIX\\signing.json`. The details and limits are in [docs/engineering/CHANGE_REPORT.md](docs/engineering/CHANGE_REPORT.md).

### Fixed
- The solution didn't compile, because of an error in `PasteBlock.cs` (CS1073).
- Option values passed to `scriptix collect` could inject shell commands. This affected `--to`, `--include`, `--dir`, `--group`, `--key`, `--port` and `--known-hosts`.
- Switching a destination on or off in *Send copies…* didn't update its tick box in the list.
- A calculated field, `IsFolder`, was being saved into `delivery.json`.
- `scriptix-cli sign` ignored options it didn't know instead of rejecting them.
- On the Servers page the columns got squeezed until headers, tick boxes and the client list were cut off. The table now keeps its column widths and scrolls sideways.
- The Linux and AIX packages have been rebuilt for 2.9.6. They were still the 2.6.1 builds.
- CIS PDF import (still experimental) now finds the audit commands and expected output in benchmarks that print commands without a `#` or `$` prompt, which is how the CIS AIX benchmarks do it. On the CIS IBM AIX 7.1 Benchmark v2.0.0, the number of recommendations with a check went from 4 to 158 out of 207. A one-line expected output now allows for the extra spacing AIX commands print, and "should yield no output" ignores error messages such as "file does not exist".
- If a command in an Audit section would change the system, such as `chuser account_locked=true` printed after a line of English, ScriptIX no longer uses it as a check. It lists it as a problem for a person to look at.
- A recommendation that has a fix but no usable check is now marked *Needs review* rather than *Ready*, so it's never ticked automatically.

### Changed
- ScriptIX is now licensed under the Apache License, Version 2.0. The old LICENSE file was incomplete.

## [2.9.5]

### Added
- An audit trail. Each run that changes the server writes an `audit_*.txt` file saying who ran it, on which host, under which ticket, with which script SHA-256, and what happened (started, snapshot ready, rolled back, finished). If `logger` is available, the same lines go to syslog as `auth.notice` with the tag `scriptix`. Commands and their output are never written to the audit trail. Use `--no-syslog` to keep it local.
- A `summary_*.json` file for automation. It's a small file written for each run, with the version, host, operator, ticket, start and end times, final state, exit code, counts, output folder and snapshot. A pipeline or ticketing system can read it without having to parse the log.
- `--preflight`, a read-only report on whether the server is ready. It checks for root, verifies the script's SHA-256, and makes sure the output folder is writable, there's enough disk space, no other run is active, the tools it needs are there and audit logging works. It exits with 0 when the server is ready and 3 when it isn't.
- A disk space check. A run that would change the server won't start if less than 100 MB is free where the output goes. It exits with 3 and changes nothing. You can set a different limit with `SX_MINFREE_MB=NN`.
- With `--prod`, the script has to match the SHA-256 it was generated with. If it has been changed, it's refused before anything runs.
- Change windows. With `--window 22:00-04:00`, a run that would change the server refuses to start outside those hours. It exits with 3 and changes nothing. Dry runs and checks can run at any time. Over SSH, `--window` is one of the arguments you're allowed to pass.
- Exceptions, for risks you've decided to accept. You add one line per rule to `/etc/scriptix/exceptions.conf` (or a file given with `--exceptions FILE`), in the form `ID|until YYYY-MM-DD|owner|reason|ticket`. A rule with a valid exception is skipped and shown as `EXCEPTION`, the owner and reason are logged, and it's counted in the summary. Once the date has passed, the rule runs again and you get a warning. The file must be owned by root and not writable by anyone else, otherwise the run is refused. With the package installed you can manage it with `scriptix exceptions add ID --until 2027-03-31 --reason "legacy app" --ticket CHG1`, `list` and `remove`.
- `--ship`, which sends the reports to a collector. After a run, the log, history, results CSV, summary, audit trail and list of changes are also copied to another server (`--ship USER@HOST:/reports`, with an SSH key login) or to an absolute folder such as an NFS share (`--ship /mnt/collect`). You can give up to five destinations. The originals stay where they are, and each archive comes with a `.sha256` file. Snapshots and configuration backups are never sent. `--ship-when fail` only sends when something failed, and `--ship-key FILE` and `--ship-port N` set up the SSH login. If sending fails, you get a warning in the log and a `ship_failed` audit event, but the result of the run doesn't change. `--preflight --ship ...` tests each collector first. With the package, you can use `scriptix scan --ship DEST`, `scriptix ssh ... --ship DEST` (results from all the servers end up on the collector) and `scriptix ship DEST [NAME]` for the last run.
- Safer rollouts. `scriptix ssh --apply NAME` now stops after the first server that fails, so a bad change only reaches one server. You can change that with `--max-fail N` or `--continue-on-fail`, and limit the rollout with `--window`.
- `--debug`, which writes a `debug_*.txt` file with the run's settings and each decision it made: the checks before the run, the lock, the snapshot, the result and time of each command, and any rollback. Command output is never included. Separately from `--debug`, a run that stops before writing its report now tells you so, and names the step it was on (`lock-and-start`, `snapshot`, `commands`, `post-checks`, `rollback` or `report`). That shows on screen, in the log and in the audit trail as `event=aborted`. Before, it just stopped without a word.
- `--ticket REF`. The change ticket appears in the header, the history, the audit trail, syslog and the summary. Over SSH it's one of the arguments you're allowed to pass.

## [2.9.4]

### Added
- Live progress for each command, using `--verbose`, which is on by default. When a command starts, you see the time, the shell, its time limit and the running count of passes, failures and skips. While it runs, a line every 5 seconds shows that it's still alive: how long it has taken against its limit, how much output it has produced, its last line of output, `no new output for Ns` if it has gone quiet, and its process ID. When it finishes you see how long it took, its exit code and the size of its output, and whether it was stopped at its time limit. This makes it possible to tell a slow command from a stuck one. Progress lines go to the screen, and the log only keeps the start and end lines. For the old output with only the results, use `-q` or `--quiet`, or generate the script with `scriptix-cli generate ... --no-verbose` to turn it off for good. `SX_HEARTBEAT=2 sh SCRIPT ...` changes the 5-second interval. The snapshot step now shows the path it's reading and a count every 250 files, and the standalone backup tool prints a line with the time for each phase (archive, checksum, verify, diff and restore). Over SSH, `--verbose` and `--quiet` are among the arguments you're allowed to pass.
- A command killed at its time limit no longer makes the shell print a stray `Terminated` line.
- The Backup & Recovery tab no longer crashes on startup. The cause was a two-way binding on the read-only script preview. While the selection isn't valid, the Save script and Create kit buttons are disabled and the message shows in red. If something fails while the main window is opening, you now get a "could not start" message instead of a half-open app.
- A separate **Backup & Recovery** area. You can back up the whole configuration, pick categories (security, network, services and startup, cron, package state), or give your own absolute paths.
- You can save just a POSIX shell script, or create a backup kit that also has instructions and the list of selected paths. The script on the server can do a dry run, take a backup, verify checksums, report differences file by file, preview a restore, and carry out a restore when you ask it to. Before a restore it takes another backup. Removing files that were added since the backup is a separate option, because it deletes things, and you have to choose it.
- The Backup & Recovery area works on its own, apart from normal script generation. Separately from that, any apply, undo or restore that changes the server now takes a configuration snapshot first, whether you use the Backup & Recovery area or not. Read-only checks and dry runs don't take one. To skip the snapshot for a run you have to pass `--no-snapshot` and type `YES` in capitals twice on the server, and `-y` doesn't answer that question for you. If the snapshot can't be taken or verified, the operation stops before it changes anything.
- **MAX Compatibility Mode**, with profiles for AIX, Ubuntu, Debian, RHEL, CentOS, Rocky Linux, AlmaLinux, Oracle Linux, Amazon Linux, Fedora, Alpine, SUSE Linux Enterprise, openSUSE, Solaris, Illumos, FreeBSD, OpenBSD, NetBSD and generic POSIX UNIX. In this mode, bash syntax and other syntax known not to be portable is refused. ScriptIX checks that the OS family you picked matches the server, warns when a package manager doesn't belong to that family, and uses the common POSIX `sh` runtime.
- For package state, each profile now has its own backup paths, and missing paths are handled more strictly when a backup is made. The backup archive and its manifest are both checked with POSIX `cksum` to catch accidental damage.
- AIX support keeps what 2.8.2 added: detecting the release and what it can do, a best-effort profile for AIX 4.1 and later, a guard for the native Korn shell, and a POSIX checksum fallback. It still has to be tested on real AIX, on each release, TL and SP you run.
- By default, rollback uses the `fail` policy and stops at the first failure. A failed command stops the remaining steps and starts a rollback, even if the optional stop-on-fail setting is off. Rollback puts back the saved file contents, symlink targets, directory owners and permissions, and any empty directories that were deleted. Files and directories that were created during the run and weren't tracked are left alone, because an administrator or a daemon may have created them at the same time. They're listed in the change report after the rollback.
- The snapshot and rollback rules are built into the generated script. If you made scripts with an earlier version, generate them again before you use them. An exported script keeps the runtime it was built with, so old scripts don't get these protections.

MAX Compatibility is a careful portability mode. It can't promise that any given command will exist or behave the same on every installation. It can't get around permissions, missing packages, vendor patches, shell customisations, options specific to one utility, or local security policy. What it does is refuse known incompatibilities and keep the script in POSIX `sh`. You still need to check on the actual server that the commands are there and do what you expect.

[Unreleased]: https://github.com/AdhX56/ScriptIX/compare/v2.0...HEAD
[2.10.0]: https://github.com/AdhX56/ScriptIX/releases/tag/v2.0
[2.9.8]: https://github.com/AdhX56/ScriptIX/releases/tag/v1.2
[2.9.7]: https://github.com/AdhX56/ScriptIX/releases/tag/v1.1
[2.9.6]: https://github.com/AdhX56/ScriptIX/releases/tag/v1
