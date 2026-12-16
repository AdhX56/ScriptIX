# ScriptIX 2.10.0 change report

Last updated: 2026-12-16

## Summary

2.10.0 adds what larger AIX and Linux estates need around the scripts: a fleet view, a second person's approval before production changes, and a guided way to patch. It also ships `scriptix-cli` for Linux and macOS. Existing scripts, options and file formats are unchanged; everything new is opt-in.

## What changed and why

| Area | Change | Why |
|---|---|---|
| Fleet dashboard | `FleetDashboard` builds a model (per-server runs, drift between the last two runs of the same kind, most common failures, stale servers) and renders a self-contained HTML page or JSON. CLI `dashboard`; app button on Results. | Results already reach a collector; nobody could see the fleet on one page or what regressed. |
| Four-eyes approval | `runtime.sh`: `approval_check`, Gate 2b after the signature gate, preflight line, options `--require-approval`, `--approval`, `--approver-keys`, policy file `/etc/scriptix/require_approval`. `ScriptApproval` (C#) writes and verifies the same format. `scriptix.sh` (installed command) requires a verified signature whenever approval is required. | Change processes need proof that someone other than the author approved this exact change. A signature only proves authorship. |
| Approval format | A signed statement `scriptix-approval 1` with the script's SHA-256, ticket, approver and an expiry in UTC; the `#` lines are notes. Ticket and expiry are inside the signed part, so they cannot be edited. Expiry is compared as date and time apart (12-digit numbers overflow 32-bit shells). | Header lines of `.sig` files are not signed; the approval's facts had to be. |
| Separation of duties | The approver's key must differ from the key that verified the script's signature; approver keys have their own folder; under the policy file `--approver-keys` is ignored and `--allow-unsigned` has no effect. | An author must not be able to approve their own change, or point the server at their own approver key. |
| Patch kits | `PatchPlanner` turns options into ordinary ScriptIX rules (CSV) and a runbook; the CLI `patch` command generates the scripts through the normal `generate` path with `--all --check --stop-on-fail`. | Patch scripts then get the same snapshots, audit, signatures, approval and windows as every other script, and the plan stays reviewable. |
| Linux and macOS CLI | `tools/build-release.ps1` publishes `scriptix-cli` for linux-x64, linux-arm64, osx-x64 and osx-arm64; `tools/make_tarball.py` packs them with POSIX modes. | Automation hosts and pipelines are mostly Linux; the CLI already ran there but was never shipped. |
| Documentation | README positioning and comparison; GitHub Pages configuration; reference sections 8b to 8d; guide section 18a; install section for the CLI. | |

## Files changed

| File | Change |
|---|---|
| `src/ScriptIX.Core/Reporting/FleetDashboard.cs` | New: dashboard model, HTML and JSON |
| `src/ScriptIX.Core/Engine/ScriptApproval.cs` | New: approve and verify |
| `src/ScriptIX.Core/Engine/PatchPlanner.cs` | New: patch plans and runbook |
| `src/ScriptIX.Core/Engine/runtime.sh` | Approval check, gate, preflight line, options and help |
| `src/ScriptIX.Core/Packaging/scriptix.sh` | `apply` requires a verified signature when approval is required |
| `src/ScriptIX.Core/Engine/SshRun.cs` | `--require-approval` accepted as a run argument |
| `src/ScriptIX.Core/ViewModels/ResultsViewModel.cs` | Fleet dashboard command |
| `src/ScriptIX.App/Views/ResultsView.xaml` | Fleet dashboard button |
| `src/ScriptIX.Cli/Program.cs` | `dashboard`, `approve`, `verify-approval`, `patch` |
| `tools/build-release.ps1` | Linux and macOS CLI archives |
| `tools/make_tarball.py` | New: tar.gz with POSIX permissions |
| `tests/shell/t33_four_eyes_approval.py` | New: 22 checks per shell, including the Linux CLI round trip |
| `tests/ScriptIX.ImportTests/Program.cs` | Dashboard, patch planner and approval tests |
| `docs/_config.yml` | New: documentation site |
| `docs/index.md` | New: documentation site home |
| `docs/engineering/index.md` | New: section page |
| `README.md` | Positioning, comparison, new features |
| `CHANGELOG.md` | 2.10.0 |

Version 2.10.0 in `Models.cs`, the three project files, `app.manifest`, `installer/ScriptIX.iss` and `tests/aix/preflight.ksh`.

## Verification

See [TEST_REPORT.md](TEST_REPORT.md), round of 2026-12-16.

## Known limits

- Nothing in this release was run on AIX. The AIX patch commands follow IBM's documented usage; the approval check uses only `sed`, `tr`, `cut`, `date -u` and `openssl`, as the signature check already does.
- The app's SSH runs do not carry `.sig` or `.approval` files; for approved production runs, deliver with packages or the hand-off folder.
- `apt` and `zypper` kits have no undo; the runbook says so and asks for a snapshot.

---

# ScriptIX 2.9.8 change report


## Summary

2.9.8 changes how ScriptIX describes itself, nothing else. ScriptIX was introduced everywhere as a hardening tool, while most of what it does is making and running shell scripts: your own commands, on one server or a fleet, on AIX as well as Linux. The texts now say so.

## What changed and why

| Where | Before | Now |
|---|---|---|
| Window title (`AppInfo.Tagline`) | Hardening scripts for Linux & AIX | Script maker and server automation for AIX, Linux & UNIX |
| Sidebar under the logo | Linux & AIX hardening | AIX, Linux & UNIX scripts |
| Welcome tour, first page | ...a script that checks or hardens... | ...a script from your own commands, a CIS benchmark or SCAP content... on one server or on many |
| Generated script, `--help` | checks and hardens AIX, Linux and other Unix servers | runs its commands on AIX, Linux and other Unix servers, checks or changes them safely |
| `.deb` / `.rpm` summary and description | Check and harden this server... | Run, schedule and report ScriptIX scripts and checks on this server; the description lists running, previewing, applying and undoing scripts first |
| AIX fileset (`lpp_name`) | ScriptIX checks and hardening | ScriptIX scripts and checks |
| Windows file description, installer comments | Hardening... | Shell script maker and server automation for AIX, Linux and UNIX |

## Files changed

| File | Change |
|---|---|
| `src/ScriptIX.Core/Domain/Models.cs` | Tagline, version |
| `src/ScriptIX.App/Views/MainWindow.xaml` | Sidebar text |
| `src/ScriptIX.Core/ViewModels/TutorialViewModel.cs` | Welcome text |
| `src/ScriptIX.Core/Engine/runtime.sh` | `--help` text |
| `src/ScriptIX.Core/Packaging/Packages.cs` | Package summary, description, AIX fileset description |
| `src/ScriptIX.App/ScriptIX.App.csproj` | File description, version |
| `installer/ScriptIX.iss` | Comments, version |
| Linux and AIX packages (`.deb`, `.rpm`, AIX `.rpm`, AIX installp) | Rebuilt as 2.9.8 and published with the v1.2 release |
| `README.md`, `docs/FEATURES.md` | What ScriptIX is used for, every capability |

## Verification

See docs/engineering/TEST_REPORT.md: build, import tests, full shell suite, packages, the app's title and sidebar, and the installer.

## Repository layout (after the 2.9.8 release)

No change to the application or the generated scripts. The source tree follows a conventional layout:

| Before | Now |
|---|---|
| `tests-shell/`, `tests-aix/` | `tests/shell/`, `tests/aix/`, next to `tests/ScriptIX.ImportTests/` |
| `tests-shell/t1.py`, `t2.sh`, `t3.py` | `t1_apply_basics.py`, `t2_restore_manual.sh`, `t3_rollback_modes.py` |
| `TEST_REPORT.md`, `docs/CHANGE_REPORT.md`, `docs/HANDOFF.md` | `docs/engineering/` (`TEST_REPORT.md`, `CHANGE_REPORT.md`, `ARCHITECTURE.md`) |
| `packages/` with prebuilt `.deb`, `.rpm` and AIX files | Removed from the source tree; the packages are release assets. Install notes: `docs/PACKAGES.md` |
| `RELEASE_MANIFEST.json` in the root | Written to `out/` by `tools/make_release_manifest.py` |
| `run.bat`, `clean.bat` in the root | `tools/` |
| — | `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md`, `SUPPORT.md`, `.editorconfig`, issue and pull request templates, Dependabot, `tests/shell/run-all.sh` |

# Earlier: 2.9.7


## Summary

2.9.7 makes the importers read what people actually have: CIS benchmark PDFs in every layout seen so far, and the CIS compliance scan reports of Tenable scanners. It was prompted by two files: the CIS IBM AIX 7.1 Benchmark v2.0.0 (handled since the last 2.9.6 commit) and a Tenable Security Center compliance report in PDF, which 2.9.6 could not read at all. Neither file is part of the repository.

## What changed and why

1. **Fonts are measured, not guessed from their name.** The reader marked a line as code when more than half of its glyphs came from a font whose name matched `courier|mono|...|code`. *ArialUnicodeMS* contains "code", so nearly every line of the scan report was code. Now `ReadLines` collects, per font (subset prefix removed), the advance of every visible single glyph relative to its size; a font with at least 20 measured glyphs and 6 different letters is fixed pitch when 96 % of its advances are within 3 % of each other. The name is only used for a font with too little text to measure, and the pattern no longer matches *Unicode* or *Monotype*.
2. **Headers and footers.** The old rule removed any non-code line in the top or bottom 12 % of a page whose text (digits ignored) appeared there on 30 % of the pages. Section labels such as *Remediation:* qualify in a long benchmark, so their sections vanished. The test corpus showed it: 4 of 35 recommendations were lost. Now a line is removed only when it is one of the two outermost lines of its page and the same text sits at the same height (4 pt buckets) on 30 % of the pages. The AIX 7.1 import is unchanged by this (207 recommendations, 158 checks, identical rules).
3. **Watermarks, fake bold, reading direction.** Letters whose orientation differs from the page's dominant one are dropped (diagonal "Licensed to" or "Confidential" stamps). Glyphs repeated at almost the same position are kept once. Lines are formed along the page's reading direction, so a page set sideways is read in order.
4. **Damaged input.** Lenient parsing and skipped missing fonts; a password-protected PDF gets its own message; when more than 30 % of the lines decode to private-use or control characters the import stops and suggests printing the PDF to a new one.
5. **Compliance scan reports** (`Importers/ComplianceImporter.cs`). One reader for three sources: PDF lines, `.nessus` `cm:compliance-*` fields and CSV cells (Nessus "Description" in the `"NAME" : [RESULT]` form, Security Center "Plugin Output" in the `Check Name:` form). The Policy Value is split into its keys (`cmd`, `expect`, `not_expect`, `file`, `regex`...).
   - `cmd` + `expect`: the command is the check, `expect` becomes the expected pattern (mode Regex).
   - `cmd` + `not_expect`: `{ CMD; } 2>&1 | grep -E -e 'ERE'` must print nothing.
   - `expect: ^Manual Review Required$`: a manual question with the command.
   - `cmd: multiple line script`, file-content and composite checks: notes only (the report does not show what ran, or whether a match passes or fails).
   - The audit command goes through the same "a check must only read" guard as CIS Audit sections.
6. **Rebuilding wrapped commands.** A PDF report breaks lines at the margin wherever that falls and drops a space that lands on the break. For each copy the reader keeps the visible characters and the white space after each one, with "unknown" at a break of a full line. The report prints the command twice (`Policy Value: cmd:` and `Actual Value: The command '...' returned :`); because the prefixes differ, the breaks fall in different places, and each unknown gap of one copy is answered by the other. A gap that stays unknown means the command is not used as a check. On the real report both copies agreed.
7. **PCRE to POSIX ERE.** `(?i)` (letters become `[aA]`, ranges get both cases), `\h \s \d \w` and their negations, `\b` (as `(^|[^[:alnum:]_])` or `([^[:alnum:]_]|$)`, which is equivalent for "is there a match"), `\A \z`, lazy quantifiers, `(?:`, and bracket expressions with `\]`, `\-`, `\\` and `\n` placed the way POSIX needs them. Look-around, back-references, `\n` outside a class, `\p{}` and possessive quantifiers return no translation, and the finding keeps the pattern in its notes.
8. **System-change guard.** The file-write test now ignores quoted text (`--queryformat '... --> ...'` is not a redirect); a program name is also recognised right after `sh -c '` or `eval "`.
9. **CIS layouts.** Headings without a status are accepted when *Profile Applicability* follows within three lines; labels are accepted without a colon when they are the whole line; in a PDF without any fixed-pitch font, `# command` lines of Audit and Remediation are the commands and such checks need review.

## Verification

- `tests/ScriptIX.ImportTests`: 120 checks, 0 failed. It found the header bug (item 2), a wrong case-insensitive range (`[aA-ca-c]`) and a too-wide quote rule in the system-change guard before release.
- `tests/shell/t32_imported_patterns.py`: 11 translated patterns, each against matching and non-matching lines, through `grep -E` under `dash`: pass.
- CIS IBM AIX 7.1 Benchmark v2.0.0 (the user's copy): 207 recommendations, 158 checks, rules identical before and after the reader changes.
- A real Security Center compliance report in PDF (the user's, not in the repository; no details of it are recorded here): every failed and warning finding is read and the target OS is detected; the findings with a single audit command become manual or automatic checks, the rest are multi-line scripts or file checks that the PDF does not show. Before: nothing could be imported.
- Full shell suite, build with 0 warnings, release files: see docs/engineering/TEST_REPORT.md.

## Files changed

| File | Change |
|---|---|
| `src/ScriptIX.Core/Importers/CisPdfImporter.cs` | Text reader (font measurement, headers and footers, watermarks, fake bold, reading direction, damaged and protected files); CIS layouts; system-change guard |
| `src/ScriptIX.Core/Importers/ComplianceImporter.cs` | New: compliance scan reports, command rebuild, PCRE to ERE |
| `src/ScriptIX.Core/Importers/OtherImporters.cs` | Report detection; `.nessus` and CSV compliance findings through the new reader; `Plugin` id column |
| `src/ScriptIX.Core/ViewModels/RulesViewModel.cs` | Reports open directly in the app |
| `src/ScriptIX.Cli/Program.cs` | Reports in `validate` and `generate`; help text |
| `src/ScriptIX.Core/ScriptIX.Core.csproj` | Version; internals visible to the import tests |
| `tests/ScriptIX.ImportTests/Program.cs` | New: 120 import checks |
| `tests/shell/t32_imported_patterns.py` | New: translated patterns through `grep -E` |
| `packages/scriptix_2.9.7-20261215.162210_all.deb` | Rebuilt as 2.9.7 (server side unchanged) |
| `packages/scriptix-2.9.7-20261215.162210.noarch.rpm` | Rebuilt as 2.9.7 |
| `packages/scriptix-2.9.7-20261215.162210.aix6.1.noarch.rpm` | Rebuilt as 2.9.7 |
| `packages/scriptix-2.9.2540.982-aix.sh` | Rebuilt as 2.9.7 (AIX fileset version) |
| `CHANGELOG.md`, `README.md`, `docs/FEATURES.md`, `docs/GUIDE.md`, `docs/BUILD.md`, `docs/INSTALL.md`, `docs/REFERENCE.md` | Documentation |

## Known limits

- A scanned PDF (pictures of text) has no text to read; ScriptIX says so. OCR is not built in.
- Report layouts of other scanners (Qualys, Rapid7, CIS-CAT HTML) are read as generic findings, not with their checks.
- Tenable `.audit` policy files themselves are not imported yet.

# Earlier: 2.9.6


Last updated: 2026-12-15

## Summary

2.9.6 closes the review's two production-blocking findings (a script could be edited and re-hashed; a timeout could be reported wrongly) and adds verified delivery of each run's evidence to central collectors. A test round on 2026-12-15 compiled the C# for the first time, fixed five bugs it found (see "Test round fixes"), tested the Windows app, the CLI and the shell suite, and rebuilt every package from 2.9.6. **Nothing was run on AIX.** See "Verification" before relying on any of it.

## What was added

1. **Optional detached script signatures, OFF by default** (`SCRIPT.sig`, RSA-SHA256, PKCS#1 v1.5, checked with `openssl dgst -sha256 -verify`). Nothing is checked unless you pass `--require-signature` or the server has `/etc/scriptix/require_signed`; `--prod` alone still only needs the script to match its SHA-256, as in 2.9.5. When on, an unsigned or wrongly signed modifying run is refused. Keys come from `/etc/scriptix/trusted_keys/*.pem` (several allowed = rotation) or `--pubkey`; key files must be root-owned and not group/world-writable. `--allow-unsigned` is an audited legacy override and is ignored under `require_signed`; a present-but-wrong signature is never overridden. `--verify-signature` prints key id, signer and digest. `scriptix apply` checks the signature from outside the script, because an edited script can skip its own checks. Without `openssl` the check fails closed.
2. **Signing tools and SSH plumbing.** `scriptix-cli keygen | sign | verify-sig`; `ScriptSigner.cs`; `%LOCALAPPDATA%\ScriptIX\signing.json` (key path, signer name, name of the environment variable that holds the password: the password is never stored). The SSH run uploads the signature (`echo B64 > payload.sig`) with the script.
3. **Wall-clock timeout** with a fallback to the tick count when the clock jumps; clearer message ("stopped: it reached the Ns time limit and was killed").
4. **Verified collection** (`--collect`): up to five destinations, each with its own categories; layout `BASE/[GROUP/]HOST/YYYY/MM/DD/RUN-ID/` with `manifest.json`; copied files are hashed first, uploaded to a staging folder, verified (size, SHA-256, manifest hash) at the collector, then moved into place. Never overwrites; identical repeat = no-op; different/damaged = conflict. Refused when the sender has no SHA-256 tool unless `--collect-allow-unverified` (then labelled `delivered_unverified`). ssh uses `BatchMode=yes StrictHostKeyChecking=yes`; an unknown or changed host key stops the copy. `--collect-run DIR` retries only the failed destinations; exit 6 while something is undelivered; the run's own exit code is unchanged. Audit events `collect_started/ok/failed`, also for aborted runs. `delivery_status.txt` and `delivery_targets.txt` in the run folder. `--preflight` has one row per collector.
5. **`scriptix collect NAME --to DEST [--include CATS] [--status|--retry|--list]`** in the installed command.
6. **Windows app.** Results page, **Send copies…**: saved destinations (`%LOCALAPPDATA%\ScriptIX\delivery.json`, no passwords), category tick boxes, a plain-words preview, validation that mirrors the server's, the arguments added to every SSH run, and the last delivery state read from `delivery_status.txt` with a retry command. The server does the copying; the app shows what the server recorded.
7. `run_id` in `summary_*.json`; `tools/make_release_manifest.py` (version-consistency check plus SHA-256 of every source file); `docs/BUILD.md`; `tests/aix/AIX_VALIDATION_PLAN.md`; `docs/engineering/TEST_REPORT.md`; GUIDE section 18b and help text.

## How to use it

See `docs/GUIDE.md` section 18b (GUI step, then command-line step for each) and the 2.9.6 notes in the README.

## Migration notes

- Nothing to migrate: signing is off unless you turn it on (`--require-signature`, or `/etc/scriptix/require_signed` on a server). To use it: `scriptix-cli keygen`, `scriptix-cli sign`, put the public key in `/etc/scriptix/trusted_keys/`.
- `--ship` (flat archive) is unchanged and still works; `--collect` is the new, verified path. Do not point both at the same destination folder.
- `--collect-files` applies to the `--collect` that comes **after** it.
- If you turn signing on, servers whose `openssl` lives outside `/usr/bin:/bin:/usr/sbin:/sbin` (typical on AIX: `/opt/freeware/bin`) cannot verify signatures because the runtime pins PATH. Link it into `/usr/bin` or use the override.
- `packages/` now holds fresh 2.9.6 builds (deb, rpm, AIX rpm, AIX installp script, `SHA256SUMS`); the 2.6.1 files are gone. Installing the .deb over an older ScriptIX upgrades it in place.

## Verification

See `docs/engineering/TEST_REPORT.md`. Short form: the solution builds with 0 warnings and 0 errors; the Windows app was opened and driven through every tab and the Send copies panel; the CLI, signing (checked against openssl on Linux) and package build work; the Linux shell suite (30 files, dash and bash) passes; the .deb was installed on Ubuntu 24.04 and `scan`, `results` and `collect` were run. AIX is **not tested**; ssh is tested only against a fake `ssh` that runs the remote command locally; the rpms were checked but not installed on RHEL.

## Test round fixes (2026-12-15)

1. **Build failure.** `PasteBlock.cs` had unescaped braces in an interpolated string (CS1073); nothing compiled. Fixed.
2. **Shell injection in `scriptix collect`.** Option values (`--to`, `--include`, `--dir`, `--group`, `--key`, `--port`, `--known-hosts`) were wrapped in plain single quotes and then `eval`'d, so a value containing `'` could run commands as root. They now go through the existing `quoted` helper.
3. **On / off in Send copies did not update the list.** `DeliveryProfile` now raises change notifications, so the tick box follows the button.
4. **`delivery.json` stored a computed field** (`IsFolder`). It is now left out when saving.
5. **`scriptix-cli sign` accepted unknown options** silently. It now stops with "unknown option".

## Windows editions and public repository (2026-12-15)

1. **Installer and portable edition.** `installer/ScriptIX.iss` (Inno Setup 6) and `tools/build-release.ps1` build a self-contained setup and a portable zip; no .NET runtime is needed on the target PC. Verified: silent per-user install, start, uninstall (files, shortcuts and PATH entry removed); portable zip unpacked and started.
2. **Portable mode.** New `AppPaths` (`src/ScriptIX.Core/Services/AppPaths.cs`): with `portable.txt` next to the exe, settings, logs and working files go to `data\` beside it, falling back to `%LOCALAPPDATA%\ScriptIX` when that folder cannot be written. All ten places that built the settings path now use it. A first version of the change made the normal (installed) mode recurse into itself and crash at start; the installer test caught it before release and it is fixed.
3. **Servers page layout.** The table had one star-width column, so WPF squeezed every other column until headers, tick boxes and the client drop-down were cut off. The server column now has a fixed width, the other columns are slightly wider, and the table scrolls sideways when the window is narrow.
4. **Icon.** `ScriptIX.ico` for the app, the command line tool and the installer, drawn in the app's own colors.
5. **CIS PDF import without prompts.** `CisPdfImporter` documented a fallback for Audit sections whose commands carry no `# `/`$ ` prompt but never implemented it, so the CIS IBM AIX 7.1 Benchmark v2.0.0 yielded 4 checks out of 207. New `Unprompted`: the monospace lines are the command until a prose line announces the result ("should yield the following output"); the monospace lines after it are the expected output; "should yield no output" means empty output, with stderr ignored (`{ CMD\n} 2>/dev/null`) so "does not exist" is not mistaken for output. A single expected line becomes a whole-line ERE with flexible blanks (AIX pads `wc -l`). A check is kept only for exactly one command with a stated result, so a command whose output a person must read never becomes an always-PASS exit-code check. Result: 158 of 207 with a check. Verified: patterns tested in dash against compliant and non-compliant sample outputs; the generated script passes `dash -n`, `bash -n`, `--verify`, and runs (all AIX items skipped on Linux).
6. **Audit commands that change the system.** Rule 3.1.1.1 of the same PDF printed `# While command below is remediation, ...` followed by `/usr/bin/chuser account_locked='true' ${user}`; the prompt parser took it as the check, so a check-only script would have run `chuser`. Now an English sentence after a prompt sign is not a command, and `ChangesSystem` rejects any audit command that starts a changing program (chuser, chsec, chmod, rm, stopsrc, `no -p`, `sed -i`, package installs, ...) or redirects into a file; the importer reports it as a problem instead. A recommendation with a fix but no usable check now always needs review, so *Tick all safe* can no longer pick a fix that would run without checking first (in the AIX 7.1 PDF this was the `chuser account_locked='true' ${user}` fix of 3.1.1.1).
7. **Documentation.** New README, `docs/INSTALL.md`, `docs/SCREENSHOTS.md` (19 new screenshots), `docs/FEATURES.md` (the former README body), `CHANGELOG.md`, `SECURITY.md`; `docs/BUILD.md` rewritten; the guide uses the new screenshots and covers the two editions.

## Files changed

| File | Change |
|---|---|
| `src/ScriptIX.Core/Engine/runtime.sh` | signature gate, wall-clock timeout, collection engine, preflight rows, run_id |
| `src/ScriptIX.Core/Packaging/scriptix.sh` | outside signature check, `collect` command |
| `src/ScriptIX.Core/Engine/ScriptSigner.cs` | new: key generation, signing, verification |
| `src/ScriptIX.Core/Engine/DeliveryProfiles.cs` | new: destination profiles, validation, store, status parser |
| `src/ScriptIX.Core/Engine/SshRun.cs` | signature upload, `--collect*` and `--allow-unsigned` arguments |
| `src/ScriptIX.Core/ViewModels/DeliveryViewModel.cs` | new: Send copies panel |
| `src/ScriptIX.Core/ViewModels/ScriptViewModel.cs` | signs before sending, adds delivery arguments |
| `src/ScriptIX.Core/ViewModels/ResultsViewModel.cs` | owns the delivery panel |
| `src/ScriptIX.Core/ViewModels/MainViewModel.cs` | wiring |
| `src/ScriptIX.Core/ViewModels/HelpViewModel.cs` | help text |
| `src/ScriptIX.App/Views/ResultsView.xaml` | Send copies button and panel |
| `src/ScriptIX.Cli/Program.cs` | keygen, sign, verify-sig |
| `tests/shell/t26_script_signature.py` | new |
| `tests/shell/t27_timeout_interrupt_descendants.py` | new |
| `tests/shell/t28_ssh_signature_plumbing.py` | new |
| `tests/shell/t29_collection.py` | new |
| `tests/shell/t30_package_collect.py` | new |
| `tests/shell/t31_delivery_profiles_static.py` | new |
| `tools/make_release_manifest.py` | new |
| `docs/GUIDE.md` | section 18b |
| `docs/BUILD.md` | new |
| `docs/engineering/ARCHITECTURE.md` | new |
| `docs/REFERENCE.md` | new: complete reference |
| `tests/aix/AIX_VALIDATION_PLAN.md` | new |
| `docs/engineering/TEST_REPORT.md` | new |
| `src/ScriptIX.Core/Engine/PasteBlock.cs` | test round: compile error fixed |
| `tests/shell/t17_verbose_progress.py` | test round: timing checks allow whole-second rounding and a slow machine |
| `packages/scriptix_2.9.6-20261215.142105_all.deb` | rebuilt from 2.9.6 |
| `packages/scriptix-2.9.6-20261215.142105.noarch.rpm` | rebuilt from 2.9.6 |
| `packages/scriptix-2.9.6-20261215.142105.aix6.1.noarch.rpm` | rebuilt from 2.9.6 |
| `packages/scriptix-2.9.2540.861-aix.sh` | rebuilt from 2.9.6 |
| `packages/SHA256SUMS` | rebuilt |
| `docs/PACKAGES.md` | new: install commands and contents |
| `README.md` | 2.9.6 notes |

## Known limits and next steps

- **Not implemented from the master prompt:** SCAP/OVAL fixtures and evaluator work (section 10), changes to remediation ordering/dependencies (section 9), new snapshot/restore features (section 8; the existing snapshot, rollback and undo tests still pass and were not changed), Windows Credential Manager integration (profiles keep only a key path), a one-click retry button in the app (it copies the command), progress bars per destination while a run is in flight (the status is read afterwards).
- **The review's reported hang** could not be reproduced on Linux; if it exists it is more likely in the Windows code that reads SSH output.
- The header lines of a script run before the signature gate; `scriptix apply` closes that from outside, a hand-run edited script does not protect itself.
- A repeat delivery tolerates growth of `audit_*` and `run_*` files (they record the delivery itself); every other file must match.
- The SSH client in the app and the collection path through real OpenSSH are unverified.
- The rpms passed `rpm -K` and list the right files, but were not installed on a RHEL-family system; the AIX files were only syntax-checked.
- The master prompt's "maintenance working copy" (`scriptix collect`, t24_collection, t25_prod_integrity_fail_closed) was not in the supplied zip; this work was built on the supplied 2.9.5.

# Earlier: 2.9.5

## Summary

ScriptIX 2.9.5 adds the controls an enterprise admin expects before running a script on a production server: an audit trail, a machine-readable run summary, a readiness check, a disk-space gate, an integrity check in `--prod`, and change-ticket tracking. All 24 shell tests pass on dash and bash. This round started with research on what admins expect of hardening and compliance tools (sources at the end of this section). The C# was not compiled in the build environment (no .NET SDK), so build and click through the app on Windows before release.

| Change | Why it matters | Where |
| --- | --- | --- |
| Audit trail (`audit_*.txt` plus syslog) | Who ran what, on which host, under which ticket, with which script, and how it ended | `runtime.sh` |
| `summary_*.json` | A pipeline or ticket system reads the result without parsing the log | `runtime.sh` |
| `--preflight` | "Can I trust this server and this script?" answered read-only, before anything runs | `runtime.sh` |
| Disk-space gate | A change never starts with no room for the log and snapshot | `runtime.sh` |
| `--prod` integrity gate | A script edited after generation is refused on production | `runtime.sh` |
| `--ticket REF`, `--no-syslog` | Change management traceability | `runtime.sh`, `SshRun.cs` |
| Packages: the `scriptix` command | Every package the app builds (.deb, .rpm, AIX rpm, AIX installp/.bff, the handoff folder, the e-mail text) now carries the 2.9.5 features | `Packaging/scriptix.sh`, `Packages.cs`, `EmailDraft.cs`, `PasteBlock.cs` |
| Ship reports to a collector (`--ship`) | After a scan or run, the reports and logs also go to another server or folder (the originals stay); several places, only-on-failure, checksum, collector tested by `--preflight` | `runtime.sh`, `scriptix.sh`, `SshRun.cs` |
| Exceptions (accepted risks) | A waiver has an owner, a reason and an expiry date, is logged and counted, and cannot be edited by non-root | `runtime.sh`, `scriptix.sh` |
| Change window | A run that changes a server refuses outside the agreed window | `runtime.sh`, `scriptix.sh`, `SshRun.cs` |
| Fleet rollout stop | `scriptix ssh --apply` stops at the first failed server | `scriptix.sh` |
| `--debug` and abort report | Bugs are easy to spot: a decision trace for bug reports, and a run that stops early says where | `runtime.sh` |
| Version 2.9.5 | New feature set | project files |
| Tests `t19` to `t25` | Guard all of the above on dash and bash | `tests/shell/` |

## What was added

**Audit trail.** Every run writes `audit_<host>_<time>.txt` in its output folder. Each line has the time, host, effective user, the person behind the session (`SUDO_USER`, then `logname`), the ticket, the process id, the ScriptIX version and the script SHA-256, then the event: `started`, `snapshot_ready`, `rollback_started`, `rollback_finished`, `refused`, `finished`. The same lines go to syslog (`auth.notice`, tag `scriptix`) for real runs when `logger` exists; dry runs stay out of syslog. Commands and their output never appear in the audit trail.

**Run summary.** `summary_<host>_<time>.json` holds version, host, operator, ticket, start and end time, state, exit code, dry-run and rolled-back flags, counts, output folder and snapshot path.

**Readiness check.** `--preflight` prints PASS, WARN or FAIL for privileges, script integrity, output folder, disk space, run lock, required tools, audit logging and host name. It changes nothing. Exit 0 means ready, 3 means not ready.

**Gates.** A modifying run exits 3 with nothing changed when less than 100 MB is free where the output goes (`SX_MINFREE_MB=NN` changes the limit once). With `--prod`, a script that no longer matches its SHA-256 is refused. If the script was piped in, or the server has no checksum tool, `--prod` warns instead, because it cannot tell.

**Easy to debug.** `--debug` writes `debug_<host>_<time>.txt`: the settings of the run, each phase (`lock-and-start`, `snapshot`, `commands`, `post-checks`, `rollback`, `report`) and every command's result and time. It never holds command output, so it is safe to attach to a bug report. Without `--debug`, a run that stops before writing its report (a crash, a failed snapshot, an unexpected `exit`) now prints which step it was in, writes the same to the log and logs `event=aborted` in the audit trail; before, it ended silently.

**What admins want (research).** Change-management guidance asks for rollback provisions, approval and review for every change, and audit-ready evidence that ties a ticket to the verified system state. Compliance tools such as Lynis Enterprise, Qualys and BigFix list exceptions management and compliance reporting as core features, and the Ansible community's practice is a check-only run first, then apply, with drift visible between runs and fleet rollouts that stop on failure. IBM's PowerSC compliance automation (the AIX reference tool) investigates a failed rule and updates it rather than letting it fail silently. From that, 2.9.5 now has: tickets and audit trail (earlier), exceptions with expiry, change windows, and a rollout that stops at the first failed server.

**Shipping reports.** `--ship DEST` sends an archive (`scriptix_<host>_<time>.tgz`, or `.tar` where there is no gzip) plus a `.sha256` file to `[USER@]HOST:DIR` (scp over ssh key login, no password question, 15 s connect limit) or to an absolute folder (an NFS or SMB mount). It holds the run log, history, results csv, summary, audit trail, debug file, html/xml reports and the change list. It never holds snapshots or backups of configuration files, which can contain secrets. Up to 5 destinations. `--ship-when fail` sends only when a command failed or the run rolled back. A failed shipment is a warning plus a `ship_failed` audit event and never changes the exit code; the files stay on the server. `--preflight --ship ...` shows PASS or FAIL for each collector. In the package, `scriptix ssh ... --ship DEST` sends every server's results from the admin machine to the collector, `scriptix scan --ship DEST` does the same for local scans, and `scriptix ship DEST [NAME]` sends the last run later.

**Exceptions.** A line `ID|until YYYY-MM-DD|owner|reason|ticket` in `/etc/scriptix/exceptions.conf` (or `--exceptions FILE`) makes that rule SKIPPED with detail `EXCEPTION`. The owner, date and reason are shown in the log; the audit trail records `exception_applied` (never the free-text reason); the summary counts `exceptions_applied` and `exceptions_expired`. After its date the exception no longer hides the rule: it runs and warns. A line with no valid date is ignored with a warning. The run is refused (exit 3) when the file is a symbolic link, not owned by root, or writable by group or others. `scriptix exceptions add|list|remove` manages the file; every exception needs `--until` (in the future) and `--reason`.

**Change window.** `--window HH:MM-HH:MM` (local time, midnight-crossing allowed). A modifying run outside it exits 3 with no output folder and nothing changed; `--preflight` shows PASS or FAIL; dry runs and checks are not limited.

**Fleet rollout.** `scriptix ssh --apply` stops starting new servers after the first one fails (`--max-fail N`, `--continue-on-fail`); the remaining servers are listed as NOT STARTED and the exit code is 3. Checks keep scanning all servers.

**Packages.** Packages are built by the app from templates, so changing the templates updates every package it builds. The `scriptix` command inside them gained: `scriptix preflight [NAME]`, `scriptix audit [NAME]`, `scriptix summary [NAME]`; `--ticket REF`, `--no-syslog` and `--debug` for `scan`; `--ticket` and `--no-syslog` for `ssh` (recorded on each server); `apply` already passes every runtime option through (`--prod`, `--ticket`, `--debug`, `--preflight`, `--no-syslog`). The help text, exit codes (now 4 and 5 too) and the man page list them. The e-mail text and the paste block now also say to run `--preflight`, and to send back `summary_*.json` and `audit_*.txt`.

**Ticket.** `--ticket REF` (up to 64 characters: letters, digits, `. _ - /`) appears in the header, history, audit trail, syslog and summary.

## How to use it

Each step gives the app way first, then the command-line way.

1. **Check the server and the script first.**
    - App: **Script** tab, **Run over SSH...**, type `--preflight` in **Run args**.
    - Command line: `sh scriptix_apply.sh --preflight`
2. **Preview.**
    - App: **Copy ready to paste** (it previews with `--dry-run`).
    - Command line: `sh scriptix_apply.sh --dry-run`
3. **Run on production with a ticket.**
    - App: **Run over SSH...**, Run args `--ticket CHG0012345`; add `--rollback health` if wanted.
    - Command line: `sh scriptix_apply.sh --prod --ticket CHG0012345` (with `-y` also `--confirm-host HOSTNAME`)
4. **Read the result.**
    - App: open the output folder shown at the end; `history_*.txt` is the readable report.
    - Command line: `cat summary_*.json`, `cat audit_*.txt`; exit code 0 passed, 1 failed, 3 refused, 4 interrupted, 5 rolled back.
5. **Keep audit events out of syslog (rare).**
    - App: add `--no-syslog` to **Run args**.
    - Command line: `sh scriptix_apply.sh --no-syslog`
6. **Investigate a problem.**
    - App: **Run over SSH...**, Run args `--debug`; send `debug_*.txt` and `run_*.txt` from the output folder.
    - Command line: `sh scriptix_apply.sh --debug`, then `cat debug_*.txt`.
7. **Use the new commands from a package.**
    - App: **Script** tab, **Packages...** builds the package; **Servers** area, **Run over SSH...** with Run args `--ticket CHG0012345`.
    - Command line (on the server): `scriptix preflight`, `scriptix scan --ticket CHG0012345`, `scriptix audit`, `scriptix summary`.
8. **Send the reports to a collector server.**
    - App: **Run over SSH...**, Run args `--ship backup@collector:/reports` (the server needs ssh key login to the collector; add `--ship-when fail` to send only failures).
    - Command line: `sh scriptix_apply.sh --ship backup@collector:/reports`, or from the package `scriptix scan --ship backup@collector:/reports`, `scriptix ssh -f servers.txt --ship backup@collector:/reports`, later `scriptix ship backup@collector:/reports`.
9. **Accept a risk for a limited time.**
    - App: not available yet; edit `/etc/scriptix/exceptions.conf` on the server or use the command.
    - Command line: `scriptix exceptions add RULE-ID --until 2027-03-31 --reason "legacy app needs it" --ticket CHG0012345`, then `scriptix exceptions list`.
10. **Limit changes to the change window.**
    - App: **Run over SSH...**, Run args `--window 22:00-04:00`.
    - Command line: `sh scriptix_apply.sh --prod --window 22:00-04:00`
11. **Roll out to many servers safely.**
    - App: **Servers** area, tick the servers, **Run over SSH...** (it stops at the first failed server).
    - Command line: `scriptix ssh --apply NAME -f servers.txt --ticket CHG0012345` (add `--continue-on-fail` to go on after a failure).
12. **Run the new tests.**
    - App: none.
    - Command line: from `tests/shell`, `python3 t19_enterprise_controls.py` and `python3 t20_diagnosability.py` and `python3 t21_package_command.py`, `python3 t22_exceptions_window.py` and `python3 t23_fleet_and_exceptions_cmd.py`, `python3 t24_ship_reports.py` and `python3 t25_ship_command.py`.

Scripts exported before this version keep their old runtime. Regenerate them to get these controls.

## Tests and verification

All 24 shell tests pass (`t1`, `t3` to `t25`), each on dash and bash where they run shells.

| Test | What it proves |
| --- | --- |
| `t19_enterprise_controls.py` (new) | `--preflight` ready, not ready on a changed script and on low disk, and changes nothing; unsafe or over-long `--ticket` rejected; summary is valid JSON with correct counts, ticket, exit code and dry-run flag; audit file has host, operator, ticket and the start, snapshot, rollback and finish events and no command text; a failed change run rolls back (exit 5, config restored); low disk refuses before any change; `--prod` runs an untouched script and refuses a changed one with nothing executed |
| `t20_diagnosability.py` (new) | `--debug` writes settings, steps and each item result and no command output; no debug file without it; a run stopped before its report exits with its own code, names the step on screen, in the log and as `event=aborted` in the audit; a normal run reports no abort |
| `t21_package_command.py` (new) | The `scriptix` command from the package template, run on dash and bash against an installed script: `preflight`, `scan --ticket --no-syslog`, unsafe ticket rejected (also for `ssh`), `audit` and `summary` (valid JSON), `apply --preflight` passthrough; help and man page list every new command |
| `t22_exceptions_window.py` (new) | Active exception skips the rule (it does not run) with owner and reason logged; expired runs and warns; bad date ignored; missing, world-writable files refused; summary and audit counts; `--window` validation, refusal outside, run inside, dry run allowed, midnight-crossing, preflight FAIL |
| `t23_fleet_and_exceptions_cmd.py` (new) | `scriptix exceptions add/list/remove` (0600 file, no field injection, past date and missing reason refused, replace on re-add); `ssh` with a fake local ssh: first failed server stops the rollout (NOT STARTED, exit 3), `--continue-on-fail` goes on, all fine exits 0 |
| `t24_ship_reports.py` (new) | `--ship` to a folder: archive plus matching checksum, original stays, archive holds log, history, csv, summary and audit; `--ship-when fail` both ways; a failing destination warns, is audited and keeps the exit code; bad destinations and more than 5 rejected; with a fake local ssh and scp: server destination, key and port options, preflight tests every collector |
| `t25_ship_command.py` (new) | `scriptix scan --ship`, `scriptix ship DEST NAME`, `--ship-when fail`, bad destinations refused, unwritable destination warns with exit 0, `scriptix ssh --ship` (fake ssh) sends each server's results and warns for a dead collector |
| `t1`, `t3` to `t18` | Unchanged and passing |

**Not verified.** No .NET SDK was available: the C# and XAML edits (`SshRun.cs`, `HelpViewModel.cs`, `ScriptView.xaml`) were checked by reading only. Real syslog delivery was not read back (the audit file is what the tests check). AIX ksh88, busybox and Solaris sh were not run; the new code uses only constructs the runtime already relies on (`df -Pk`, `awk`, `sed`, `tr`, `kill -0`).

## Files changed

| File | Change |
| --- | --- |
| `src/ScriptIX.Core/Engine/runtime.sh` | `audit`, `write_summary`, `--preflight`, `integrity_check`, disk gate, `--prod` integrity gate, `--ticket`, `--no-syslog`, `--debug`, `dbg`, `step`, `on_exit`, `final_rc` |
| `src/ScriptIX.Core/Engine/SshRun.cs` | `--ticket`, `--no-syslog`, `--preflight`, `--debug` allowed as run arguments |
| `src/ScriptIX.Core/ViewModels/HelpViewModel.cs` | Help page lists the new options |
| `src/ScriptIX.App/Views/ScriptView.xaml` | Run-args tooltip lists the new options |
| `src/ScriptIX.Core/Domain/Models.cs` | Version 2.9.5 |
| `src/ScriptIX.Core/ScriptIX.Core.csproj` | Version 2.9.5 |
| `src/ScriptIX.App/ScriptIX.App.csproj` | Version 2.9.5 |
| `src/ScriptIX.Cli/ScriptIX.Cli.csproj` | Version 2.9.5 |
| `src/ScriptIX.App/app.manifest` | Version 2.9.5.0 |
| `tests/aix/preflight.ksh` | Version 2.9.5 |
| `README.md` | 2.9.5 section, option table rows |
| `src/ScriptIX.Core/Packaging/scriptix.sh` | `preflight`, `audit`, `summary`, `--ticket`, `--no-syslog`, `--debug` for scan, `--ticket`/`--no-syslog` for ssh, help and exit codes |
| `src/ScriptIX.Core/Packaging/Packages.cs` | Man page |
| `src/ScriptIX.Core/Engine/EmailDraft.cs` | Steps now include `--preflight`, `--prod --ticket`; asks for summary and audit files back |
| `src/ScriptIX.Core/Engine/PasteBlock.cs` | Paste block runs `--preflight` before the preview |
| `docs/GUIDE.md` | Table rows for preflight, audit and summary |
| `docs/PACKAGES.md` | Says which commands only freshly built packages have |
| `tests/shell/t24_ship_reports.py`, `t25_ship_command.py` (new) | Tests for shipping reports |
| `tests/shell/t22_exceptions_window.py` (new) | Tests for exceptions and the change window |
| `tests/shell/t23_fleet_and_exceptions_cmd.py` (new) | Tests for the exceptions command and the rollout stop |
| `tests/shell/t21_package_command.py` (new) | Tests for the package command |
| `tests/shell/t20_diagnosability.py` (new) | Tests for `--debug` and the abort report |
| `docs/engineering/CHANGE_REPORT.md` | This report |
| `tests/shell/t19_enterprise_controls.py` (new) | Tests for the controls above |

Sources for the research: Netwrix, [server hardening policy](https://netwrix.com/en/resources/blog/server-hardening-policy-examples-and-tips/) and [change management security tools](https://netwrix.com/en/resources/blog/change-management-security-tools/); CISOfy, [Lynis and Lynis Enterprise compared](https://cisofy.com/compare/lynis-and-lynis-enterprise/); HCLSoftware, [BigFix Compliance](https://hcl-software.com/blog/bigfix/harden-your-servers-with-bigfix-compliance); IBM, [PowerSC compliance automation](https://www.ibm.com/support/pages/node/1165450); Ansible, [check mode and diff mode](https://docs.ansible.com/projects/ansible/latest/playbook_guide/playbooks_checkmode.html).

## Known limits and next steps

**Limits**

- **Not compiled.** Run `build.bat` and open the Script tab and the Help page before release.
- **Piped scripts.** `--prod` cannot check integrity of a script piped into `sh`; it warns. Use the saved file for production.
- **Stale packages.** The files in `packages/` are old 2.6.1 builds and do NOT have these features. Only the app can rebuild them (no .NET SDK was available here). In the app: **Script > Packages...**, or `scriptix-cli package`, then replace the files in `packages/` and `SHA256SUMS`.
- **Shipping needs ssh key login** from the server (or the admin machine for `ssh` scans) to the collector; there is no password question by design. The first connection to a collector must have been accepted once by hand (host key). Shipping is tested with a fake local ssh and scp, not a real network. The app has no collector field yet; use Run args.
- **Exceptions in the app.** The app has no screen for exceptions yet; use the command or the file. The rollout stop is tested with a fake local ssh, not a real network.
- **ssh readiness.** `scriptix ssh` has no remote `--preflight` yet; run `scriptix preflight` on the server.
- **Old exports.** Scripts exported earlier keep their old runtime.
- **No app checkbox.** Ticket and preflight are run arguments, not buttons.

**Next steps**

- [ ] Build on Windows and open every tab.
- [ ] Run `--preflight` and a `--prod --ticket` run on a test server and read `audit_*.txt` and your syslog.
- [ ] Decide whether the app should have a Ticket field and a Preflight button.
- [ ] Rebuild the packages in `packages/` with the app (**Script > Packages...**) and install one on a test server: `scriptix preflight`, `scriptix scan --ticket TEST1`, `scriptix audit`.

---

# Earlier: 2.9.4

### Summary

ScriptIX 2.9.4 no longer crashes on the Backup & Recovery tab, reports a failed startup honestly, and shows live progress for every command it runs. All 17 shell tests pass on dash and bash. The C# was not compiled in the build environment (no .NET SDK was reachable), so build and click through the app on Windows before release.

| Change | Why it matters | Where |
| --- | --- | --- |
| Crash fix: `ScriptPreview` binding set to `Mode=OneWay` | The app threw this error on first layout of the main window | `BackupView.xaml` |
| Startup failure handling | A failed start no longer pretends "the app is still open" | `App.xaml.cs` |
| Backup tab validation | Save and Create are disabled while the selection is invalid; the message turns red | `BackupViewModel.cs`, `BackupView.xaml` |
| Live per-command progress (`--verbose`, on by default) | A slow command can be told from a stuck one | `runtime.sh` and the builders |
| Phase lines in the backup script | A large `tar` no longer looks hung | `BackupPackageBuilder.cs` |
| Three new tests | `t16` guards the crash class, `t17` guards the progress output, `t18` keeps this report current | `tests/shell/` |

### The crash

The Backup tab's script preview was bound two-way to a property that has a private setter, and WPF refuses that when it first lays out the window.

**Evidence.** `crash_log.txt` recorded the same error at 2026-12-12 20:38:54 and 20:39:05, both from version 2.9.4, action "user interface":

```text
System.InvalidOperationException: A TwoWay or OneWayToSource binding cannot work on
the read-only property 'ScriptPreview' of type 'ScriptIX.ViewModels.BackupViewModel'.
   ...
   at System.Windows.Window.Show()
   at ScriptIX.App.App.OnStartup(StartupEventArgs e)
```

**Cause.** `BackupView.xaml` line 86 had `<TextBox Text="{Binding ScriptPreview}" IsReadOnly="True" ...>`. `TextBox.Text` binds two-way by default, and `ScriptPreview` is declared `{ get => preview; private set => Set(ref preview, value); }`. `IsReadOnly="True"` only blocks typing; it does not change the binding mode.

**Fix.** One attribute: `Text="{Binding ScriptPreview, Mode=OneWay}"`.

**Scope check.** Every other read-only TextBox in the project (`Command`, `Expected`, `Output`, `PanelText`, `Sha256`, `Content`) already used `Mode=OneWay`; this was the only one missed. Test `t16` now scans every XAML file for this class of mistake and fails on the original 2.9.4 with exactly the `ScriptPreview` message.

### Backup tab and startup hardening

Two defects sat next to the crash and are fixed with it.

**A failed startup was reported as a minor error.** The crash happened inside `OnStartup` while the main window was being shown. The global handler swallowed it (`e.Handled = true`) and told the user "Your work is safe and the app is still open", although session restore and the intro never ran.

| | Before | After |
| --- | --- | --- |
| Error while building or showing the main window | Dialog says the app is still open; half-started window remains | Dialog says "ScriptIX could not start", details go to the log, the app exits with code 1 |
| Error after the window is showing | "Something went wrong" dialog, app stays open | Unchanged |
| Log entry | Action "user interface" | Action "startup" for a failed start |

The app marks itself as started the moment the window is showing, so an unrelated error later (for example while the restore dialog is open) cannot shut a working app down.

**The Backup tab let you click into an error.** With an invalid custom path, or with every category unticked, the preview showed the error but **Save script only** and **Create backup kit** stayed enabled. Clicking them threw a `FormatException` into the generic error dialog.

- Both buttons are disabled while the selection cannot produce a script.
- The message under "Selected paths" turns red (`HasPathError`).
- The custom-paths box rebuilds the preview 250 ms after you stop typing instead of on every keystroke (`Delay=250`).

### Live progress for every command

Generated scripts now show each command start, keep proving it is alive while it runs, and report how it ended. It is on by default.

**The problem.** `run_cmd` ran each command in the background with its output captured to a file and printed nothing until it finished. A 60-second command looked the same as a hung one.

**What you see.**

```text
=== [3/3] DEMO-1.3
$ sleep 12
   >> started 21:01:52  shell=sh  time limit=8s  so far: 2 pass, 0 fail, 0 skipped
   .. still running: 2s (limit 8s), 0 byte(s) of output, pid 10709
   .. still running: 4s (limit 8s), no new output for 2s, pid 10709
   << stopped after 8s: it reached the 8s time limit and was killed
   -> FAIL (timed out after 8s)
```

| Line | Content |
| --- | --- |
| Start `>>` | Time, shell, time limit, running pass, fail and skipped counts |
| Heartbeat `..` | Every 5 s: time spent against the limit, bytes of output so far, the last output line, "no new output for Ns" when silent, process id |
| End `<<` | Duration, exit code, output size, or a clear "stopped at the time limit" message |
| Output `\|` | Up to 200 lines per command on screen (was 15); the log keeps all of it |

**Where it goes.** Heartbeats are screen only; the log keeps the start and end lines, so it does not fill with progress noise. Heartbeat output passes through the same secret redaction as command output.

**Other phases.**

- The snapshot step prints the path it is reading and a count every 250 files.
- The standalone backup script prints a timestamped line for each phase: archive, checksum, verify, diff, restore.

**Controls.**

| Control | Effect |
| --- | --- |
| `-v`, `--verbose` | Turn progress on in a script generated with it off |
| `-q`, `--quiet` | Results only, the old output |
| `SX_HEARTBEAT=2` | Change the 5-second interval (whole seconds) |
| `scriptix-cli generate ... --no-verbose` | Bake progress off at generation time |
| SSH run arguments | `--verbose` and `--quiet` are now allowed |

**Also fixed.** A command killed at its time limit no longer makes the shell print a stray `Terminated` line.

### How to use it

Each step gives the app way first, then the command-line way.

1. **Build and open the app.**
    - App: double-click `run.bat` (builds if needed, then starts ScriptIX). Open the **Backup & Recovery** tab; it should load with no error dialog.
    - Command line: `build.bat`, then `dist\ScriptIX.exe`. Needs the .NET 8 SDK or newer.
2. **Generate a script with live progress.** Progress is on by default.
    - App: **Rules** tab, tick rules, then the **Script** tab.
    - Command line: `scriptix-cli generate INPUT --out DIR`. Add `--no-verbose` to bake progress off.
3. **Run it on a server.**
    - App: **Copy ready to paste** into your SSH session, or **Run over SSH...** on the Servers area.
    - Command line: `sh scriptix_apply.sh --dry-run` first, then `sh scriptix_apply.sh`.
4. **Switch progress off or on for one run.**
    - App: type `--quiet` or `--verbose` in the **Run args** box of the SSH panel.
    - Command line: `sh scriptix_apply.sh -q` or `sh scriptix_apply.sh -v`.
5. **Change the heartbeat interval.**
    - App: no control for this; it is an environment setting.
    - Command line: `SX_HEARTBEAT=2 sh scriptix_apply.sh` (whole seconds).
6. **Create a configuration backup.**
    - App: **Backup & Recovery** tab, choose categories and paths, then **Create backup kit...** or **Save script only...**.
    - Command line: `sh scriptix-backup.sh backup`, then `verify`, `diff` or `restore` with the snapshot folder.
7. **Run the regression tests.**
    - App: none.
    - Command line: from `tests/shell`, `python3 t16_xaml_twoway_readonly.py` and `python3 t17_verbose_progress.py`, or loop over every `t*.py`.

Scripts exported before this version keep their old runtime. Regenerate them to get progress, snapshots and rollback.

### Tests and verification

All 17 shell tests pass: the 14 that shipped with 2.9.4 plus three new ones. The existing tests render scripts with progress off, so their expected output is unchanged.

| Test | What it proves |
| --- | --- |
| `t16_xaml_twoway_readonly.py` (new) | No XAML binding is two-way by default onto a read-only property. Passes on this build; fails on the original 2.9.4 with the `ScriptPreview` message |
| `t17_verbose_progress.py` (new) | On dash and bash: start and end line for every command, heartbeat on a slow command, last output line shown, silence flagged, timeout explained, no heartbeat for fast commands, log keeps start and end lines but not heartbeats, no shell "Killed" or "Terminated" noise |
| `t17` (continued) | `-q` removes all progress; `-v` turns it on in a script built with it off; dry-run plus verbose runs cleanly; default interval is 5 s; Ctrl-C leaves no orphaned process; no process holds the output pipe open after the script ends |
| `t18_change_report.py` (new) | This report exists, names the current version, has a "Last updated" date, is linked from the README, and every file in the "Files changed" table exists |
| `t10`, `t11` | Backup workspace and runtime still pass with the new phase lines |
| `t1` to `t9`, `t12` to `t15` | Unchanged and passing |

**Other checks.**

- Every XAML binding name matches a real property (script cross-check).
- Tab indices match the order of the tabs in `MainWindow.xaml`.
- Brace and parenthesis balance of each edited C# file, compared with the original where the checker was ambiguous (`SshRun.cs` shows the same count before and after).
- `sh -n` on `runtime.sh` reports no syntax errors.

**Not verified.** No .NET SDK was available, so the C# and XAML were not compiled and the WPF app was not run. The scripts were not run on AIX, ksh88 or busybox.

### Files changed in 2.9.4

Fourteen files changed and three were added; nothing was removed. Paths are under the project root.

| File | Change |
| --- | --- |
| `src/ScriptIX.App/Views/BackupView.xaml` | `ScriptPreview` binding set to `Mode=OneWay`; custom-paths `Delay=250`; red message style on `HasPathError` |
| `src/ScriptIX.Core/ViewModels/BackupViewModel.cs` | `pathsValid` state, `HasPathError`, Save and Create commands gated on validity |
| `src/ScriptIX.App/App.xaml.cs` | Startup guard, `started` flag, "could not start" dialog and exit |
| `src/ScriptIX.Core/Engine/runtime.sh` | `VERBOSE` setting, `-v` and `-q`, `heartbeat`, `vb_start`, `vb_done`, longer output, snapshot progress, quiet `wait` |
| `src/ScriptIX.Core/Domain/Models.cs` | `ScriptOptions.Verbose`, default true |
| `src/ScriptIX.Core/Engine/ScriptBuilder.cs` | Bakes `{{VERBOSE}}` into the script |
| `src/ScriptIX.Core/Engine/SshRun.cs` | `-v`, `--verbose`, `-q`, `--quiet` allowed as run arguments |
| `src/ScriptIX.Core/Engine/BackupPackageBuilder.cs` | `step` helper and a timestamped line per backup, verify, diff and restore phase |
| `src/ScriptIX.Cli/Program.cs` | `--no-verbose` for `generate` |
| `src/ScriptIX.App/Views/ScriptView.xaml` | Run-args tooltip lists the new options |
| `src/ScriptIX.Core/ViewModels/HelpViewModel.cs` | Help page lists `-v` and `-q` |
| `README.md` | Changelog entry, option table, CLI usage, link to this report |
| `tests/shell/render.py` | `verbose` parameter, default off for the existing tests |
| `tests/aix/preflight.ksh` | Fills the new `{{VERBOSE}}` placeholder |
| `docs/engineering/CHANGE_REPORT.md` (new) | This report |
| `tests/shell/t16_xaml_twoway_readonly.py` (new) | Static guard for the crash class |
| `tests/shell/t17_verbose_progress.py` (new) | Progress output and process-hygiene tests |
| `tests/shell/t18_change_report.py` (new) | Keeps this report present, current and accurate |

### Known limits and next steps

The C# and XAML changes are small and were checked by reading, but only a Windows build can confirm them.

**Limits**

- **Not compiled.** Run `build.bat` and open the Backup & Recovery tab before release.
- **Shells tested.** dash and bash only. AIX ksh88, busybox ash and Solaris sh were not run; the new code uses only constructs the existing runtime already relies on (`kill -0`, `wc -c`, `tail -1`, integer `sleep`).
- **Heartbeat timing.** Lines appear roughly every 5 s, not on exact boundaries; elapsed time is read from the clock each time.
- **Interval setting.** Only the environment variable `SX_HEARTBEAT` changes it; there is no app control.
- **Server package.** The `scriptix` wrapper uses `-v` to mean "full" and still ignores `--verbose`. It runs generated scripts, so those scripts show progress unless run with its `--quiet`.
- **Stale packages.** `packages/` still holds the 2.6.1 `.deb` and `.rpm` builds; rebuild them before release.
- **Old exports.** Scripts exported earlier keep their old runtime.

**Next steps**

- [ ] Build on Windows and open every tab, Backup & Recovery first.
- [ ] Generate one script and run it with `--dry-run`, then on a test server, to see the progress lines in a real SSH session.
- [ ] Decide whether the app needs a "Live progress" checkbox that bakes `--quiet`.
- [ ] Decide whether to raise the version to 2.9.5 for this change set.
- [ ] Rebuild the packages in `packages/`.
