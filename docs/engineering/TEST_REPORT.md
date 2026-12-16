# ScriptIX 2.10.0 test report

## Fleet, approval and patching round, 2026-12-16 (latest)

| Area | What was done | Result |
|---|---|---|
| Build | `dotnet build ScriptIX.sln -c Release` | 0 warnings, 0 errors |
| Import tests | `tests/ScriptIX.ImportTests`, with new dashboard, patch planner and approval cases | 175 of 175 pass |
| Shell suite | all 32 files under `dash` and `bash` (WSL Ubuntu), including the new `t33_four_eyes_approval.py` | 32 of 32 pass |
| Four-eyes approval | t33: approved run and audit line; missing, expired, edited, other script, own key, outsider key, ticket mismatch; unsigned script; server policy file (cannot be overridden); dry run; preflight; round trip with the Linux `scriptix-cli approve` | 22 checks per shell, all pass |
| Fleet dashboard | 8 hosts, 44 result files; HTML checked in a browser (light and dark), JSON, `--fail-under` | Fleet score, regressions and stale server correct; exit 1 below the threshold |
| Patch kits | apt, dnf and AIX kits generated; unsafe `--source` refused; apt security preview run read-only on Ubuntu 24.04 | 4 of 4 checks pass; pending updates detected as non-security, matching `apt-get -s` |
| Linux CLI | `scriptix-cli-2.10.0-linux-x64.tar.gz` extracted in WSL | Execute bit kept; `version` prints 2.10.0; generate, validate, check, report, package, keygen, sign, verify-sig, approve tested |
| Release files | `tools/build-release.ps1` | Portable zip, installer, 4 CLI archives, SHA256SUMS |
| Not done | AIX, macOS, the dashboard button in the running app | Not tested |

## Description round, 2026-12-15

| Area | What was done | Result |
|---|---|---|
| Build | `dotnet build ScriptIX.sln -c Release` | 0 warnings, 0 errors |
| Import tests | `tests/ScriptIX.ImportTests` | 120 of 120 pass |
| Shell suite | all 31 files under `dash` and `bash` (WSL Ubuntu) | 31 of 31 pass |
| Packages | checksums, `dpkg-deb --info`, `rpm -qp` (Linux and AIX `.rpm`), `dash -n` of the AIX installer | Version 2.9.8 and the new summary and description in each |
| Generated script | `scriptix-cli generate samples/sample_commands.txt` | `--help` text has the new first lines |
| Installer | silent per-user install, `scriptix-cli version`, file properties, Apps entry, the app started, uninstall | Exit 0; title, sidebar, file description and installer comments show the new text; PATH entry removed on uninstall |

## Import round, 2026-12-15

| Area | What was done | Result |
|---|---|---|
| Import tests | `tests/ScriptIX.ImportTests` (PDFs built in memory: standard CIS, AIX unprompted, old style, no status, body-font commands, fake bold, Tenable-style report with wrapped commands, `.nessus`, CSV, non-CIS, empty, not a PDF; pattern translation; system-change guard; command rebuild) | 120 of 120 pass (3 product bugs found and fixed on the way) |
| Patterns in the shell | `tests/shell/t32_imported_patterns.py` under `dash` with GNU grep | Pass, 11 patterns |
| Real CIS PDF | CIS IBM AIX 7.1 Benchmark v2.0.0 | 207 recommendations, 158 checks; same rules before and after the reader changes; check script passes `dash -n`, `bash -n`, `--verify` and runs (all AIX items skipped on Linux) |
| Real scan report | A Security Center compliance report in PDF (not in the repository) | Every finding read (none before); also opened in the app from the portable build |
| Shell suite, build | see below | see below |

## Windows test round, 2026-12-15

Environment: Windows 11, .NET SDK 8 (and later), WSL Ubuntu 24.04 with `dash`, `bash`, OpenSSL, `dpkg-deb`, `rpmbuild`, run as root. No AIX, no RHEL, no real ssh collector.

| Area | What was done | Result |
|---|---|---|
| Build | `dotnet build ScriptIX.sln -c Release` | First build failed (CS1073 in `PasteBlock.cs`); after the fix: **0 warnings, 0 errors** |
| Code review | 2.9.6 C# and `scriptix.sh` read through | 5 bugs fixed (see `docs/engineering/CHANGE_REPORT.md`, "Test round fixes") |
| Windows app | `dist/ScriptIX.exe` started and driven with UI Automation: all 7 tabs, Load examples (11 rows), Create script, Send copies (bad and good destination, save, On / off) | Pass; On / off did not refresh the list before the fix |
| CLI | `version`, `generate` (`--all`, `--check-only`), `keygen`, `sign`, `verify-sig` (good and tampered), `package` | Pass |
| Signing across systems | Signature made on Windows checked with `openssl dgst -verify` on Linux; key id compared | Pass, same key id |
| Shell suite | `tests/shell/t*.py` in WSL as root, no terminal (`setsid`) | 30 of 30 files pass (see note on t17) |
| Packages | `scriptix-cli package`; `dpkg-deb --info/--contents`, `rpm -qpi/-qpl`, `rpm -K`, `sh -n`/`dash -n` on the AIX script, `sha256sum -c` | Pass |
| .deb install | `dpkg -i` on Ubuntu 24.04 (upgrading an installed 2.4.1), then `version`, `help`, man page, `list`, `scan`, `results`, `collect --to /folder` (and repeat), `collect --status`, a quote-injection attempt on `--to` | Pass; injection refused, nothing run |

Note on t17: its timing checks failed now and then (about 1 run in 3) because times are shown in whole seconds and a busy machine runs late (under load a `sleep 7` took 10 s). The checks now leave room for that while still testing the same thing (for example: the first heartbeat comes after about 5 s and never after 1 s). The product was not changed for this. After the change: 8 of 8 repeated runs pass, and the full suite passes on a fresh copy.

**Release editions (same day, after the round above).**

| Area | What was done | Result |
|---|---|---|
| Portable zip | Unpacked to a new folder, `ScriptIX.exe` started, `scriptix-cli version` | Pass; settings written to `data\` beside the exe |
| Setup | `/VERYSILENT /CURRENTUSER /TASKS=addtopath` install, app started, silent uninstall | Pass after one fix: the first build crashed at start in installed mode (`AppPaths` fallback); fixed and retested. Uninstall removed files, shortcuts, uninstall entry and the PATH entry |
| Setup wizard | Install-mode, license and tasks pages opened and cancelled | Pass |
| Screenshots | Every page and panel captured from the portable build with example data; results from a real check run on a Linux host with a demo host name | 19 images in `docs/images` |

Not covered by this round: AIX (nothing run), rpm install on a RHEL-family system, a real ssh collector, the app's SSH run against a real server.

# Earlier: Linux sandbox round


Date: 2026-12-15. Environment: Linux sandbox, Python 3, `dash` and `bash`, root, OpenSSL. **No .NET SDK, no AIX, no real ssh server, no Windows.**

## What was run

`tests/shell/t*.py`, each under both `dash` and `bash` where the test supports it. Results (ok-lines per file, "pass" = exit code 0):

| File | Checks | Result |
|---|---|---|
| `t1.py` | 0 | pass |
| `t10_backup_workspace.py` | 11 | pass |
| `t11_backup_runtime.py` | 10 | pass |
| `t12_ssh_runtime_args.py` | 5 | pass |
| `t13_production_snapshot.py` | 11 | pass |
| `t14_automatic_rollback.py` | 10 | pass |
| `t15_csharp_raw_string_regression.py` | 2 | pass |
| `t16_xaml_twoway_readonly.py` | 0 | pass |
| `t17_verbose_progress.py` | 40 | pass |
| `t18_change_report.py` | 6 | pass |
| `t19_enterprise_controls.py` | 34 | pass |
| `t20_diagnosability.py` | 10 | pass |
| `t21_package_command.py` | 26 | pass |
| `t22_exceptions_window.py` | 34 | pass |
| `t23_fleet_and_exceptions_cmd.py` | 34 | pass |
| `t24_ship_reports.py` | 34 | pass |
| `t25_ship_command.py` | 27 | pass |
| `t26_script_signature.py` | 92 | pass |
| `t27_timeout_interrupt_descendants.py` | 20 | pass |
| `t28_ssh_signature_plumbing.py` | 10 | pass |
| `t29_collection.py` | 66 | pass |
| `t3.py` | 0 | pass |
| `t30_package_collect.py` | 25 | pass |
| `t31_delivery_profiles_static.py` | 55 | pass |
| `t4_handoff.py` | 30 | pass |
| `t5_aix_compat.py` | 6 | pass |
| `t6_aix_strict.py` | 2 | pass |
| `t7_aix_versions.py` | 13 | pass |
| `t8_posix_cksum.py` | 9 | pass |
| `t9_max_compat.py` | 23 | pass |

Total: 645 checks in 30 files. (`t18` checks this report exists, so it was run again after this file was written; see the end.)

## Implemented and tested (Linux, dash and bash)

- Detached signature (optional, off by default; default `--prod` run without keys is tested): valid, unsigned, forged hash recompute, header edit, wrong key, truncated or garbage signature, missing key, piped script, no `openssl`, unsafe key permissions, key rotation, `require_signed` policy, legacy override audit (t26, 86 checks).
- Timeout kills the process tree; SIGINT/SIGTERM/SIGHUP exit 4 with nothing left behind (t27, t17).
- SSH signature upload: exact remote command shape and C# plumbing by text (t28, t12).
- Collection: one and several destinations with different categories, originals retained, identical repeat, different copy never overwritten, partial failure then retry of only the failed destination, unreachable, host key, permission and disk-full reasons, interrupted run collected, `--collect-when`, input validation, snapshots/unsafe names never sent, no SHA-256 tool refused / size-only allowed and labelled, preflight rows (t29, 66 checks, against a **fake `ssh`**).
- Installed `scriptix collect` (t30), the older `--ship` (t24, t25), and the earlier suites (snapshot, rollback, AIX-compat syntax rules, verbose progress, audit).
- Rule parity between the C# destination validation and the script's (t31, by running both rule sets on the same samples).

## Implemented but not fully tested

- **All C# in this release** (`ScriptSigner.cs`, `DeliveryProfiles.cs`, `DeliveryViewModel.cs`, `SshRun.cs`, `ScriptViewModel.cs`, CLI commands, XAML panel): checked only by text-based tests and `XAML` well-formedness. **Never compiled.** Expect build errors; `TreatWarningsAsErrors` is on in Core.
- Collection over real OpenSSH (only a fake ssh that runs the command locally was used), including `tar` over stdin.
- The Windows-side signing config and the in-app panel behaviour.

## Not implemented

- SCAP/OVAL fixtures and evaluator changes (master prompt section 10); remediation dependency/ordering work (section 9); new snapshot/restore features (section 8) beyond keeping the existing ones green; Windows Credential Manager; a retry button (the app copies the command); live per-destination progress in the app.

## Blocked by unavailable hardware or tools

- AIX behaviour of every shell construct, `tar`, `df -P`, ssh options, `uname -u`, SHA-256 tools: see `tests/aix/AIX_VALIDATION_PLAN.md`. Not run.
- .NET build and WPF run: see `docs/BUILD.md`. Not run.
- A real collector over the network and host-key behaviour with real known_hosts.

## Statement

This release is **not claimed production-ready**. Since the 2026-12-15 round the Windows build, app and packages are tested; AIX is still unverified.
