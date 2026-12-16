# Architecture

This document describes how ScriptIX is organized, the invariants every change must preserve, and where to find each subsystem. Build and test procedures are in [BUILD.md](../BUILD.md); the contribution process is in [CONTRIBUTING.md](https://github.com/AdhX56/ScriptIX/blob/main/CONTRIBUTING.md).

## Overview

ScriptIX has two halves that meet in one artifact: a generated POSIX `sh` script.

```
 Windows                                         Target server (AIX, Linux, UNIX)
 ┌──────────────────────────────────────┐        ┌─────────────────────────────────────┐
 │ ScriptIX.App (WPF)   scriptix-cli    │        │ generated script  (sh SCRIPT ...)   │
 │        │                  │          │  ssh,  │   runtime.sh: gates, snapshot,      │
 │        └──── ScriptIX.Core ┘         │  copy, │   commands, rollback, report        │
 │  importers → rules → ScriptBuilder ──┼──────► │                                     │
 │  reports  ◄── results (CSV, XCCDF) ◄─┼─────── │ scriptix (optional package):        │
 └──────────────────────────────────────┘        │   scan, apply, undo, ssh, schedule  │
                                                 └─────────────────────────────────────┘
```

| Project | Role |
|---|---|
| `src/ScriptIX.Core` | All logic, independent of the user interface: domain model, importers, script generation, SCAP compiler, reporting, packaging, view models. |
| `src/ScriptIX.App` | WPF user interface (MVVM). Views bind to the view models in Core; `WpfServices.cs` implements the dialogs and file pickers. |
| `src/ScriptIX.Cli` | `scriptix-cli`: every Core function from the command line. |
| `tests/ScriptIX.ImportTests` | Importer and pattern-translation tests on documents built in memory. |
| `tests/shell` | Runtime, package and portability tests, run with `dash` and `bash`. |
| `tests/aix` | AIX preflight script and the validation plan for real AIX systems. |

## Core subsystems

| Area | Location | Notes |
|---|---|---|
| Domain model | `Domain/Models.cs`, `Risk.cs`, `StarterChecks.cs` | Rules, risk classification, version (`AppInfo.Version`). |
| Importers | `Importers/` | `CisPdfImporter` (CIS benchmark PDFs, PdfPig), `ComplianceImporter` (Tenable PDF, `.nessus`, CSV), `XccdfImporter`, `RuleImporter` (CSV and JSON), `OtherImporters`. |
| Script generation | `Engine/ScriptBuilder.cs`, `Engine/runtime.sh` | `runtime.sh` is embedded in every generated script. |
| Remote execution | `Engine/SshRun.cs`, `PasteBlock.cs`, `Handoff.cs`, `PullServer.cs`, `EmailDraft.cs` | SSH, paste-in, offline hand-off and pull delivery. |
| Signing and delivery | `Engine/ScriptSigner.cs`, `DeliveryProfiles.cs` | Detached RSA signatures; collector destinations. |
| SCAP | `Scap/`, `Engine/oval.awk` | XCCDF, OVAL, tailoring and CVSS; OVAL is compiled to `awk` so targets need no `oscap`. |
| Reporting | `Reporting/` | PDF, Word, Excel, HTML, CSV, JSON, XCCDF and ARF; fleet matrix. |
| Packaging | `Packaging/Packages.cs`, `scriptix.sh`, `aix.sh`, `scap.pl` | `.deb`, `.rpm`, AIX `.rpm` and installp; `scriptix.sh` is the installed command. |

## Invariants

These rules hold in every release. The test suites enforce most of them; reviewers enforce the rest.

1. **Checks never change the server.** Only an apply, undo or restore run modifies anything.
2. **Every modifying run is recoverable.** It takes and verifies a configuration snapshot before the first change and rolls back on failure. Skipping the snapshot requires two explicit confirmations on the target; `-y` cannot bypass them.
3. **Security controls never cause unexpected failures.** Signing is off until enabled (`--require-signature` or `/etc/scriptix/require_signed`); an unreachable collector never changes a run's exit code. With `--prod`, a script that no longer matches its SHA-256 is refused.
4. **Portability.** Server-side code is POSIX `sh` that runs on AIX `ksh88` (enforced by `t5`, `t6`, `t7`, `t9`).
5. **Evidence integrity.** Delivered evidence is never overwritten; unknown SSH host keys are never accepted silently.
6. **No secret exposure.** No secrets on command lines, in logs or in reports; user values are single-quoted in scripts; CSV output is protected against formula injection.
7. **Honest results.** A check that could not run is reported as not run, never as passed.

## Feature map

| Feature | Server side | Windows side | Tests |
|---|---|---|---|
| Verified collection | `runtime.sh` (`coll_*`, `collect_run`), `scriptix.sh` (`do_collect`) | `DeliveryProfiles.cs`, `DeliveryViewModel.cs`, `ResultsView.xaml` | `t29`, `t30`, `t31` |
| Signatures | `runtime.sh` (`sig_check`), `scriptix.sh` (`ext_sig`) | `ScriptSigner.cs`, CLI `keygen`, `sign`, `verify-sig` | `t26`, `t28` |
| Snapshots and rollback | `runtime.sh` | `ScriptBuilder.cs` | `t3`, `t13`, `t14` |
| Timeouts and progress | `runtime.sh` | — | `t17`, `t27` |
| Production controls | `runtime.sh`, `scriptix.sh` | `ScriptViewModel.cs` | `t19` to `t25` |
| Backup and recovery | standalone backup script (generated by `BackupPackageBuilder.cs`) | `BackupViewModel.cs`, `BackupView.xaml` | `t10`, `t11` |

`tests/shell/render.py` renders a runtime script for the tests without the .NET build.

## Release obligations

Each release updates the version in every place that carries it (`tools/make_release_manifest.py` verifies this), [CHANGELOG.md](https://github.com/AdhX56/ScriptIX/blob/main/CHANGELOG.md), the [change report](CHANGE_REPORT.md) and the [test report](TEST_REPORT.md), and keeps every test green. Known limits and unverified areas are recorded in those reports; the AIX plan is [tests/aix/AIX_VALIDATION_PLAN.md](https://github.com/AdhX56/ScriptIX/blob/main/tests/aix/AIX_VALIDATION_PLAN.md).
