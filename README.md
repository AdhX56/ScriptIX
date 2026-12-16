<p align="center">
  <img src="docs/images/logo.png" width="88" alt="ScriptIX">
</p>

<h1 align="center">ScriptIX</h1>

<p align="center">
  Configuration, compliance and patching for AIX, Linux and UNIX fleets.<br>
  No agent, no Python, no bash on the target: one POSIX <code>sh</code> script that runs on AIX 4.1 through 7.3.
</p>

<p align="center">
  <a href="https://github.com/AdhX56/ScriptIX/releases/latest"><img alt="Release" src="https://img.shields.io/github/v/release/AdhX56/ScriptIX"></a>
  <a href="LICENSE"><img alt="License" src="https://img.shields.io/github/license/AdhX56/ScriptIX"></a>
  <img alt="Platform" src="https://img.shields.io/badge/platform-Windows%20%7C%20Linux%20%7C%20macOS%20%7C%20AIX%20%7C%20UNIX-informational">
</p>

<p align="center">
  <a href="https://adhx56.github.io/ScriptIX/">Documentation</a> ·
  <a href="https://github.com/AdhX56/ScriptIX/releases/latest">Download</a> ·
  <a href="docs/GUIDE.md">User guide</a> ·
  <a href="CHANGELOG.md">Changelog</a>
</p>

<p align="center">
  <a href="#scriptix-pro"><img alt="ScriptIX Pro: paid edition" src="https://img.shields.io/badge/ScriptIX%20Pro-paid%20edition%20%C2%B7%20updates%20%26%20support-d4a017?style=for-the-badge"></a>
</p>

> [!IMPORTANT]
> **This is the free, open-source edition of ScriptIX, frozen at 2.10.0. It will not receive further updates.**
> All new versions, new features, fixes and support are part of **ScriptIX Pro**, the paid edition. [What ScriptIX Pro includes and how to get it](#scriptix-pro).

<p align="center">
  <img src="docs/images/rules.png" width="860" alt="ScriptIX application, Rules page">
</p>

ScriptIX turns the commands you would type by hand, a CIS benchmark, a compliance scan report or SCAP content into one verified POSIX `sh` script, runs it on one server or a fleet, and reports the result. The same script runs unchanged on AIX 4.1 through 7.3, current Linux distributions, Solaris, HP-UX and the BSDs, with nothing installed on the target.

Every generated script verifies its own integrity, previews changes, asks before it acts, snapshots the configuration, logs each command and rolls back on failure.

### Why ScriptIX

Most automation tools assume a modern Linux target: Python on the server, an agent, or bash. AIX estates, older UNIX systems and locked-down production servers often have none of these, and change control there needs evidence, approvals and a way back. ScriptIX is built for that environment.

| | ScriptIX | Agent-based or Python-based tools |
|---|---|---|
| On the target | Nothing to install. POSIX `sh` and standard tools, AIX ksh88-safe | An agent, or Python of a supported version |
| AIX coverage | AIX 4.1 to 7.3; native `chsec`, `chuser`, `no -p`, SRC, `installp`, `emgr` | Usually recent AIX only, through extra modules |
| No network path to the server | Hand-off folder, console paste blocks, one-time download | Requires SSH or an agent connection |
| Change control | Snapshot and automatic rollback, signatures, four-eyes approval, change windows, tickets, audit trail | Varies; usually built separately |
| Compliance evidence | CIS PDF and SCAP import, OVAL without `oscap`, reports in PDF, Word, Excel, XCCDF and ARF | Separate scanner and reporting tools |

ScriptIX works alongside configuration-management tools: they manage the systems they can reach, and ScriptIX covers the rest with the same discipline.

## ScriptIX Pro

**ScriptIX Pro is the paid, commercial edition of ScriptIX.** This repository holds the free open-source edition, frozen at 2.10.0: it stays available under the Apache-2.0 licence, but it gets no new releases, features or fixes. Everything from here on is developed for ScriptIX Pro.

| | ScriptIX (open source) | ScriptIX Pro (paid) |
|---|---|---|
| Price | Free | Paid licence |
| Version | 2.10.0, final | Current version, with every new release |
| New features | None | Yes, as they are released |
| Bug and security fixes | None | Yes, with priority for licensed customers |
| Support | Documentation only | Direct support from the maintainer |
| Rollout help | None | Help with fleet onboarding, signing and approval keys, patch waves |
| AIX validation | Not validated on real AIX | Validation on the AIX levels you run |
| Custom rules and profiles | Do it yourself | Available on request |

**How to get ScriptIX Pro:** write to the maintainer at the address under [Updates and support](SUPPORT.md#updates-and-support). Say which platforms you run, roughly how many servers, and what you need. Pricing depends on the size of the fleet and the level of support, and is quoted on request.

## Contents

- [ScriptIX Pro](#scriptix-pro)
- [Use cases](#use-cases)
- [Features](#features)
- [Installation](#installation)
- [Getting started](#getting-started)
- [Documentation](#documentation)
- [Building from source](#building-from-source)
- [Repository layout](#repository-layout)
- [Contributing](#contributing)
- [Security](#security)
- [License](#license)

## Use cases

| Use case | What ScriptIX provides |
|---|---|
| AIX scripting | ksh88-safe scripts for AIX 4.1 to 7.3 without bash, GNU tools or Python; native helpers for `chsec`, `chuser`, `no -p` and SRC services; installp packaging. |
| Fleet automation | Run your own commands, checks or changes on one server or hundreds: over SSH, through a jump host, or with no network path at all. |
| CIS benchmarks | Import the CIS PDF, select Level 1 or Level 2, check and remediate one server or many, and export the evidence for audit. |
| Patch and vulnerability checks | Check fileset, package and interim-fix levels against OVAL patch and CVE feeds; roll out your patch commands (`installp`, `emgr`, `dnf`, `yum`, `apt`, `zypper`) as a logged, verified script. |
| Compliance scanning | CIS and SCAP scans from Windows or on the server, on demand or daily, with OpenSCAP-compatible results. |
| Configuration backup | Back up, compare and restore `/etc` and other paths on any UNIX. |

## Features

ScriptIX has two components that share one script engine, so a result is identical whichever is used.

| Component | Runs on | Purpose |
|---|---|---|
| ScriptIX for Windows (`ScriptIX.exe`) | Windows 10 and 11 | Build scripts, run them over SSH, collect results and produce reports. |
| `scriptix-cli` | Windows, Linux, macOS | The same engine for automation and pipelines: generate, sign, approve, patch, report, dashboard. |
| `scriptix` package (`.deb`, `.rpm`, AIX `.rpm`, installp) | Linux and AIX servers | On-host command in the style of OpenSCAP: scan, apply, undo, schedule, and run on other servers over SSH. |

**Script generation**
- One command per line, with optional expectations (`## expect:`, `## expect-regex:`, `## expect-rc:`), OS filters and time limits.
- Apply, check-only and undo scripts from one list.
- Strict portability modes (AIX Strict, MAX Compatibility) that reject constructs the named target would not run.
- Idempotent helpers that back up before changing: `setcfg` (validates `sshd -t`), `sysctl_set`, `fperm`, `fowner`, `line_add`, `line_del`, `svc_disable`, `aix_chsec`, `aix_chuser`, `aix_no`.
- Built-in options on every script: `--selftest`, `--verify`, `--dry-run`, `--preflight`, `--only`, `--skip`, `--timeout`, `--ticket`, `--undo`.

**Execution**
- SSH with OpenSSH or PuTTY: keys, sudo, jump hosts (including an HMC), per-server options and five copy methods.
- Server groups, staged rollouts that stop at the first failure, and side-by-side results per server.
- Offline delivery: a self-verifying hand-off folder, paste-in blocks for consoles (HMC, iDRAC, iLO, serial) or a one-time download from the workstation.

**Compliance**
- CIS benchmark PDFs in any layout, Tenable Nessus and Security Center reports (PDF, `.nessus`, CSV), XCCDF, OVAL and SCAP data streams with profiles and tailoring.
- OVAL compiled to `awk`: targets need neither `oscap` nor bash. Results match `oscap` 1.3.9 on the SCAP Security Guide content tested.
- Remediate failures only, compare two scans, and record exceptions with an owner, reason and expiry date.

**Production safety**
- Mandatory verified configuration snapshot before any change, automatic rollback on a failed command or health check, and an optional keep-or-revert window.
- Production mode with host confirmation, change tickets and windows, a disk-space gate, one run at a time per server, SHA-256 integrity checks, optional RSA signatures, and an audit trail forwarded to syslog.
- Four-eyes approval: a second person approves the exact script, for a ticket and a limited time, with their own key. Servers that require approval refuse anything else, and the policy cannot be overridden from the command line.

**Patching**
- Patch kits for AIX (technology levels and service packs, interim fixes, an `alt_disk_copy` clone as the way back) and Linux (`dnf`, `yum`, `apt`, `zypper`; security-only or all updates).
- Read-only preview of what is pending, prechecks that stop the run, verification afterwards, a reboot decision, undo where the platform supports it, and a runbook for rolling out in waves.

**Fleet visibility**
- A fleet compliance dashboard built from collected results: score per server, trend, what changed since the previous run, the most common failures and servers not scanned recently. One self-contained HTML file, with JSON for other tools and a threshold for scheduled jobs.

**Reporting and evidence**
- Export to PDF, Word, Excel, HTML, Markdown, CSV, JSON, XCCDF and ARF with your organization's details and logo.
- Verified copies of each run delivered to up to five collectors; a machine-readable summary per run.

The [feature reference](docs/FEATURES.md) describes each capability in detail.

## Installation

Download the [latest release](https://github.com/AdhX56/ScriptIX/releases/latest).

| Package | File | Notes |
|---|---|---|
| Windows installer | `ScriptIX-<version>-setup-win-x64.exe` | Per-user install, no administrator rights required. Optionally adds `scriptix-cli` to the PATH. |
| Windows portable | `ScriptIX-<version>-portable-win-x64.zip` | No installation; settings are kept beside the executable. |
| Linux and AIX | `.deb`, `.rpm`, AIX `.rpm`, `-aix.sh` (installp) | On-host command. See [docs/PACKAGES.md](docs/PACKAGES.md). |
| `scriptix-cli` for Linux and macOS | `scriptix-cli-<version>-<os>-<arch>.tar.gz` | The command-line tool for automation hosts and pipelines (x64 and arm64), self-contained. |

The Windows editions are self-contained and do not require the .NET runtime. Verify downloads against `SHA256SUMS.txt`:

```powershell
Get-FileHash .\ScriptIX-2.10.0-setup-win-x64.exe -Algorithm SHA256
```

The Windows binaries are not code-signed; SmartScreen may ask for confirmation on first start. Unattended deployment, upgrades and data locations are covered in [docs/INSTALL.md](docs/INSTALL.md).

### Requirements

| | |
|---|---|
| Workstation | Windows 10 or 11 (x64) for the application. OpenSSH Client or PuTTY for remote runs. Microsoft Edge or Google Chrome for PDF export. |
| Automation host | `scriptix-cli` on Windows, Linux (x64, arm64) or macOS (Intel, Apple silicon). |
| Targets | AIX 4.1 and later (7.1 to 7.3 recommended); RHEL and derivatives 6 and later; Debian; Ubuntu; SUSE; Alpine; Solaris 10 and 11; FreeBSD; OpenBSD; HP-UX 11i. Root or sudo to apply changes. |

Support differs by platform; see the [support matrix](docs/FEATURES.md#where-it-runs). Run `sh SCRIPT --selftest` before first use on a new platform.

## Getting started

1. **Select rules.** On the **Rules** page, open a CIS PDF, a scan report, SCAP content or a CSV/JSON rule file, or load the examples. Rules classified as risky are never selected automatically.
2. **Create the script.** Select **Create script** to produce the apply script and, optionally, a check-only script, each with its SHA-256.
3. **Run it** over SSH on one or more servers, by pasting it into an existing session, or offline.

   ```sh
   sh scriptix_apply.sh --verify     # integrity check
   sh scriptix_apply.sh --dry-run    # preview; changes nothing
   sh scriptix_apply.sh              # confirm, snapshot, apply
   ```

4. **Review results** on the **Results** page, record exceptions, and build a script for the failures only.
5. **Export a report** in the format your auditors require.

The [user guide](docs/GUIDE.md) walks through each workflow with screenshots; it is also available in the application under **Help**.

From the command line, the same steps for a patch rollout with four-eyes approval:

```sh
scriptix-cli patch --os linux --pm dnf --scope security --out kit   # plan, runbook and scripts
scriptix-cli sign kit/scriptix_apply.sh --key author.key            # the author signs
scriptix-cli approve kit/scriptix_apply.sh --key approver.key --ticket CHG0042   # a second person approves
# on each server, wave by wave:  sh scriptix_apply.sh --prod --require-approval --collect ...
scriptix-cli dashboard /srv/scriptix-results --out fleet.html       # confirm across the fleet
```

## Documentation

| Document | Content |
|---|---|
| [User guide](docs/GUIDE.md) | Task-based walkthrough, from first start to report |
| [Installation](docs/INSTALL.md) | Installer, portable edition, unattended deployment, data locations |
| [Packages](docs/PACKAGES.md) | Linux and AIX packages and the `scriptix` command |
| [Features](docs/FEATURES.md) | Every capability, grouped by task |
| [Reference](docs/REFERENCE.md) | Options, exit codes and file formats |
| [Screenshots](docs/SCREENSHOTS.md) | The application, screen by screen |
| [Building](docs/BUILD.md) | Build, test and release procedure |
| [Architecture](docs/engineering/ARCHITECTURE.md) | Components, invariants and feature map |
| [Changelog](CHANGELOG.md) | Changes in each version |
| [Change report](docs/engineering/CHANGE_REPORT.md) and [test report](docs/engineering/TEST_REPORT.md) | Engineering detail and verification for each release |

## Building from source

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows.

```powershell
git clone https://github.com/AdhX56/ScriptIX.git
cd ScriptIX
dotnet build ScriptIX.sln -c Release
```

| Task | Command |
|---|---|
| Build and publish to `dist\` | `build.bat` |
| Release editions (installer, portable, checksums) | `powershell -ExecutionPolicy Bypass -File tools\build-release.ps1` |
| Linux and AIX packages | `dist\scriptix-cli.exe package --out out\packages` |
| Import tests | `dotnet tests\ScriptIX.ImportTests\bin\Release\net8.0\ScriptIX.ImportTests.dll` |
| Shell suite (Linux or WSL) | `sudo setsid -w sh tests/shell/run-all.sh` |

See [docs/BUILD.md](docs/BUILD.md) for prerequisites and the release checklist.

## Repository layout

```
src/
  ScriptIX.Core/        Engine, importers, SCAP, reporting, packaging, view models
  ScriptIX.App/         Windows application (WPF, MVVM)
  ScriptIX.Cli/         scriptix-cli command-line tool
tests/
  ScriptIX.ImportTests/ Importer and pattern-translation tests
  shell/                Runtime, package and portability tests (dash, bash)
  aix/                  AIX preflight script and validation plan
docs/                   User and administrator documentation
  engineering/          Architecture, change and test reports
installer/              Inno Setup script
samples/                Example rule file and command list
tools/                  Release build, manifest and developer scripts
```

## Contributing

This repository is a snapshot and does not take pull requests. Bug reports are welcome; fixes ship in ScriptIX Pro. See [CONTRIBUTING.md](CONTRIBUTING.md) and [SUPPORT.md](SUPPORT.md).

## Security

Do not report vulnerabilities in public issues. Report them privately as described in [SECURITY.md](SECURITY.md).

Test on a non-production server first, and keep a second root session open while changing SSH or PAM settings.

## License

Licensed under the [Apache License, Version 2.0](LICENSE). See [NOTICE](NOTICE) for attributions.

AIX is a trademark of International Business Machines Corporation. CIS and CIS Benchmarks are trademarks of the Center for Internet Security. ScriptIX is an independent project and is not affiliated with or endorsed by either organization.
