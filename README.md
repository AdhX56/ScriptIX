<p align="center">
  <img src="docs/images/logo.png" width="96" alt="ScriptIX logo">
</p>

<h1 align="center">ScriptIX</h1>

<p align="center">
  <b>The shell script maker and server automation tool for AIX, Linux and UNIX</b><br>
  Write or import commands, CIS benchmarks and SCAP content; get one verified POSIX <code>sh</code> script; run it on one server or hundreds; prove the result.
</p>

<p align="center">
  <a href="https://github.com/AdhX56/ScriptIX/releases/latest"><img alt="Release" src="https://img.shields.io/github/v/release/AdhX56/ScriptIX?label=release"></a>
  <img alt="Windows 10/11" src="https://img.shields.io/badge/app-Windows%2010%20%7C%2011-0078D4">
  <img alt="Targets" src="https://img.shields.io/badge/targets-AIX%20%7C%20Linux%20%7C%20Solaris%20%7C%20BSD-555">
  <img alt=".NET 8" src="https://img.shields.io/badge/.NET-8-512BD4">
  <a href="LICENSE"><img alt="License: Apache-2.0" src="https://img.shields.io/badge/license-Apache--2.0-blue"></a>
</p>

<p align="center">
  <img src="docs/images/rules.png" width="860" alt="ScriptIX: picking the rules to check">
</p>

---

## Contents

- [Overview](#overview)
- [Key capabilities](#key-capabilities)
- [Download and install](#download-and-install)
- [System requirements](#system-requirements)
- [Quick start](#quick-start)
- [Screenshots](#screenshots)
- [Building from source](#building-from-source)
- [Documentation](#documentation)
- [Safety model](#safety-model)
- [Project structure](#project-structure)
- [Support, security and license](#support-security-and-license)

## Overview

ScriptIX is a **script maker** first. Type the commands you would run by hand, or import them from a CIS benchmark, a compliance scan report or SCAP content, and ScriptIX turns them into one portable shell script that runs the same way on AIX 4.1 and on today's Linux. The script checks itself, previews its changes, asks before it acts, backs up the configuration, logs every command and rolls back on failure. Then ScriptIX runs it for you on one server or a whole fleet and turns the results into a report.

Use it for:

- **AIX scripting.** Build ksh88-safe scripts for AIX 4.1 to 7.3 without bash, GNU tools or Python on the server, with native AIX helpers (`chsec`, `chuser`, `no -p`, SRC services) and installp packaging.
- **Running scripts on many servers.** Your own commands, checks or changes on one server or hundreds, over SSH, through a jump host, or with no network at all.
- **Applying CIS benchmarks.** Import the CIS PDF, pick Level 1 or Level 2, check and fix one server or many, and hand the auditor the evidence.
- **Patch and vulnerability checks.** Check fileset, package and interim-fix levels against OVAL patch and CVE feeds, then roll out your own patch commands (`installp`, `emgr`, `dnf`, `yum`, `apt`, `zypper`) as a logged, verified script, server by server.
- **Compliance scanning.** CIS and SCAP scans from Windows or on the server itself, daily if you like, with OpenSCAP-compatible results.
- **Configuration backup and recovery.** Back up `/etc` and more, compare, and restore, on any UNIX.

It has two components that can be used separately or together:

| Component | Runs on | What it does |
|---|---|---|
| **ScriptIX for Windows** (`ScriptIX.exe`, `scriptix-cli.exe`) | Windows 10/11 | Turns your own commands, a CIS benchmark (PDF), a CIS compliance scan report (Tenable Nessus or Security Center: PDF, `.nessus` or CSV), SCAP/XCCDF content or a rule table into check, fix and undo scripts; runs them over SSH on one or many servers; turns the results into PDF, Word, Excel, HTML, XCCDF or ARF reports. Nothing has to be installed on the servers. |
| **The `scriptix` package** (`.deb`, `.rpm`, AIX `.rpm` and installp) | The server itself | An on-host command in the style of OpenSCAP: runs your scripts and SCAP content, scans daily, remediates, runs scripts on other servers over SSH and ships evidence to a collector. No Windows needed. |

Both components produce the same scripts, so a result is the same whichever way it was obtained.

## Key capabilities

### Script maker

- **Your commands become a production script.** One command per line, in the app or a text file. Name a step with a `#` line, and say what a good result looks like with `## expect:`, `## expect-regex:`, `## expect-not:` or `## expect-rc:`. Limit a step to one OS with `## os: aix`, give it a time limit with `## timeout:`.
- **Three scripts from one list:** an *apply* script, a read-only *check* script, and an *undo* script when fixes have undo commands.
- **One portable script.** Only POSIX `sh` and POSIX tool options, from AIX 4.1 ksh88 to current Linux, Solaris, HP-UX and BSD. No bash, Python or agent on the target. **AIX Strict** and **MAX Compatibility** modes reject anything that would not run on the target you name.
- **Safe helpers for fixes:** `setcfg` (tests `sshd -t` before saving), `sysctl_set`, `fperm`, `fowner`, `line_add`, `line_del`, `svc_disable` (systemd, SysV, AIX SRC and inittab, Solaris SMF, BSD rc), `aix_chsec`, `aix_chuser`, `aix_no`. Each one is idempotent, backs up first and records how to undo.
- **Built-in options on every script:** `--selftest`, `--verify` (SHA-256), `--dry-run`, `--preflight`, `--only` / `--skip`, `--timeout`, `--stop-on-fail`, `--ticket`, `--undo`, and live progress for long commands.
- **Package your scripts.** Put your own scripts inside a `.deb`, `.rpm`, AIX `.rpm` or AIX installp fileset (`.bff`, for smit and NIM) with a `scriptix` command to list, run, schedule and undo them.

### Run on one server or a fleet

- **Run over SSH** with Windows' own `ssh` (or PuTTY): user, port, key, sudo, jump hosts (an HMC works), per-server SSH options for old AIX, and a choice of copy method (ssh pipe, scp, old scp, sftp, rsync).
- **Server list** with groups; **Run on ticked**; **staged rollouts** that stop at the first failing server; **side-by-side** results, one column per server.
- **Copy ready to paste** into a terminal you already have open: it writes the script, checks its SHA-256 and runs `--dry-run`, with no file copy.
- **No network path?** A self-verifying hand-off folder for a USB stick or share, paste-in parts for a console only (HMC virtual terminal, iDRAC, iLO, serial) that detect dropped characters, or let the server download it once from this PC.
- **Email** the scripts with their checksums and run instructions as a draft in your own mail app.
- **On the server:** `scriptix ssh` runs your check or apply scripts on other servers, with nothing installed there; `scriptix schedule daily 02:30` scans every day.

### CIS benchmarks and compliance

- **CIS benchmark PDFs** in any layout (prompted or not, old *Scored* style, commands in any font): every recommendation becomes a rule with its audit, fix, level and section. Pick Level 1 or Level 2, a chapter, or *Automated only*.
- **Compliance scan reports** from Tenable Nessus and Security Center (PDF, `.nessus`, CSV): every failed finding becomes a rule, and the scanner's own audit command becomes a check you can run again.
- **Other findings** (STIG or vendor PDFs, Lynis, scanner CSV exports) become rules to review.
- **Fix failed** builds a script for just the rules that failed. **Compare** shows what changed between two scans.
- **Exceptions** for accepted risks, with a reason and an expiry date.

### SCAP and OpenSCAP compatibility

- Data streams, XCCDF, OVAL and CVE files, profiles and tailoring, compiled into the script and evaluated by a small `awk` engine: the server needs neither `oscap` nor bash.
- Matches `oscap` 1.3.9 rule for rule on the SCAP Security Guide content it was compared with.
- Security guides, fixes exported as Bash, Ansible, Puppet, Kubernetes, Kickstart and more, CVSS scores, content checks.
- OVAL tests for AIX filesets, `oslevel`, `no` tunables and interim fixes, as well as Linux packages, files, services and kernel settings.

### Safety for production

- **Check before you change.** Checks only read. Fixes preview with `--dry-run` and ask for confirmation.
- **Mandatory recovery snapshot.** Every run that changes something first snapshots `/etc`, cron and any paths you add, and verifies the copy; it refuses to start if it cannot.
- **Automatic rollback** on a failed command or a failed health check (`--health-cmd`), and a **keep-or-revert window** that undoes the change unless you confirm it from a second login.
- **Production controls:** Production mode with host confirmation, change-ticket references, change windows, a disk-space gate, one run at a time per server, script integrity checks (SHA-256), optional RSA signatures, and an audit trail that is also sent to syslog.
- Secrets are masked in logs, and every value you type is single-quoted in the script.

### Reports and evidence

- **Results** with pass rate, score, failures and the evidence for each rule; answers for manual questions.
- **Export** to PDF, Word, Excel, HTML, Markdown, text, CSV, JSON, XCCDF and ARF, with your title, names, organization, notes, logo and pictures.
- Verified copies of every run on a **collector**, and a machine-readable summary for your own tools.

### Backup and recovery

- A separate **Backup & Recovery** workspace: back up all of `/etc` or chosen categories (security and PAM, network, services, cron, package state) and your own paths.
- `backup`, `verify`, `diff` (added, removed and changed files, line by line) and `restore`, with a preview first and a backup before restoring.

### Interfaces

- A Windows app with a guided first-start tour, drag and drop for every file type, and a built-in step-by-step guide.
- `scriptix-cli` for every step from the command line: generate, validate, report, compare, package, hand-off, SCAP tools.
- The `scriptix` command on Linux and AIX servers: scan, results, diff, apply, undo, snapshot, restore, preflight, audit, ssh, schedule.

See the [feature reference](docs/FEATURES.md) for the details of each one.

## Download and install

Download from the [latest release](https://github.com/AdhX56/ScriptIX/releases/latest).

| Edition | File | Choose it when |
|---|---|---|
| **Windows installer** | `ScriptIX-<version>-setup-win-x64.exe` | You want Start menu shortcuts, a standard uninstaller and, optionally, `scriptix-cli` on the PATH. Installs per user; no administrator rights required. |
| **Windows portable** | `ScriptIX-<version>-portable-win-x64.zip` | You cannot install software, or you want to run ScriptIX from a USB drive or a share. Settings are kept in a `data` folder beside the exe. |
| **Linux and AIX packages** | `.deb`, `.rpm`, AIX `.rpm`, AIX installp (`-aix.sh`) | You want the on-host scanner. See [packages/INSTALL.txt](packages/INSTALL.txt). |
| **Source code** | `Source code (zip / tar.gz)` | You want to review or build it yourself. See [Building from source](#building-from-source). |

Both Windows editions are self-contained; the .NET runtime is not required. Verify a download against `SHA256SUMS.txt` in the release:

```powershell
Get-FileHash .\ScriptIX-2.9.7-setup-win-x64.exe -Algorithm SHA256
```

> **Note:** The Windows binaries are not code-signed. On first start, Windows SmartScreen may show *Windows protected your PC*. Select **More info**, then **Run anyway**, after you have verified the checksum.

Unattended installation, upgrades, uninstallation and data locations are described in [docs/INSTALL.md](docs/INSTALL.md).

## System requirements

| | Requirement |
|---|---|
| **Windows app** | Windows 10 or 11, x64. OpenSSH Client (built into Windows) or PuTTY for remote runs. Microsoft Edge or Google Chrome for PDF export. |
| **Target servers** | AIX 4.1 and later (7.1–7.3 recommended); RHEL, CentOS, Rocky, AlmaLinux, Oracle Linux 6 and later; Debian; Ubuntu; SUSE; Alpine; Solaris 10/11; FreeBSD; OpenBSD; HP-UX 11i. Root, or a user with sudo, to apply fixes. |
| **Building from source** | .NET 8 SDK. Inno Setup 6 for the installer. Python 3, `dash` and `bash` (Linux or WSL) for the shell test suite. |

Support differs by platform; the [support matrix](docs/FEATURES.md#where-it-runs) lists what each one provides. Run `sh SCRIPT --selftest` on a new platform before first use.

## Quick start

1. **Choose the rules.** Open **Rules** and select **Open rules file…** (CIS PDF, compliance scan report, SCAP `.xml`, `.csv` or `.json`), or **Load examples** to explore. Ready rules are ticked; rules marked *Risky* are never ticked for you.
2. **Create the script.** Select **Create script**. You get an apply script and, optionally, a check-only script, each with its SHA-256.
3. **Run it.** Choose one:
   - **Run over SSH…** for one or more servers reachable from this PC;
   - **Copy ready to paste** for a server you already have a terminal session on;
   - **Without SSH…** for a server this PC cannot reach.

   On the server the script always verifies itself first, and asks before it changes anything:
   ```sh
   sh scriptix_apply.sh --verify     # integrity check
   sh scriptix_apply.sh --dry-run    # preview, changes nothing
   sh scriptix_apply.sh              # explains, asks, snapshots, applies
   ```
4. **Review the results.** Open the `results_*.csv` file in **Results**. Filter by outcome, record an exception with its reason, and select **Fix failed** to build a script for the failures only.
5. **Report.** Add a title, names and a logo in **Report details…**, then **Export** to PDF, Word, Excel, HTML, XCCDF or ARF.

The [step-by-step guide](docs/GUIDE.md) covers each scenario in detail. It is also built into the app under **Help**.

## Screenshots

| | |
|---|---|
| <img src="docs/images/script.png" alt="Generated script"><br>**Script**: the generated script, its SHA-256 and the exact commands to run it. | <img src="docs/images/results.png" alt="Results"><br>**Results**: pass rate, failures and the evidence for each rule. |
| <img src="docs/images/servers.png" alt="Servers"><br>**Servers**: a fleet with groups, users, SSH options and the last scan per server. | <img src="docs/images/backup.png" alt="Backup and Recovery"><br>**Backup & Recovery**: standalone configuration backup, diff and restore. |

More, covering every workflow and the installer: [docs/SCREENSHOTS.md](docs/SCREENSHOTS.md).

## Building from source

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows.

```powershell
git clone https://github.com/AdhX56/ScriptIX.git
cd ScriptIX
dotnet build ScriptIX.sln -c Release
```

| Goal | Command | Output |
|---|---|---|
| Build and run (framework-dependent, small) | `build.bat`, then `run.bat` | `dist\ScriptIX.exe`, `dist\scriptix-cli.exe` |
| Release editions (installer and portable) | `powershell -ExecutionPolicy Bypass -File tools\build-release.ps1` | `out\` with the setup, the portable zip and `SHA256SUMS.txt` |
| Portable edition only (no Inno Setup) | `... tools\build-release.ps1 -SkipInstaller` | `out\` |
| Linux and AIX packages | `scriptix-cli package --out packages` | `.deb`, `.rpm`, AIX `.rpm`, AIX installer |

The full procedure, including the shell test suite and release checks, is in [docs/BUILD.md](docs/BUILD.md).

## Documentation

| Document | Audience | Content |
|---|---|---|
| [GUIDE.md](docs/GUIDE.md) | Operators | Task-based walkthrough with screenshots, from first start to report. |
| [INSTALL.md](docs/INSTALL.md) | Administrators | Installer, portable edition, unattended deployment, packages, data locations. |
| [FEATURES.md](docs/FEATURES.md) | Everyone | Every capability, grouped by task. |
| [REFERENCE.md](docs/REFERENCE.md) | Operators, integrators | Every option, exit code and file format. |
| [SCREENSHOTS.md](docs/SCREENSHOTS.md) | Evaluators | The application, screen by screen. |
| [BUILD.md](docs/BUILD.md) | Developers | Build, test and release procedure. |
| [HANDOFF.md](docs/HANDOFF.md) | Maintainers | Architecture map and rules that must keep holding. |
| [CHANGELOG.md](CHANGELOG.md) | Everyone | What changed in each version. |
| [CHANGE_REPORT.md](docs/CHANGE_REPORT.md) | Reviewers | Engineering detail and verification for each change. |
| [TEST_REPORT.md](TEST_REPORT.md) | Reviewers | What was tested, how, and what was not. |

## Safety model

ScriptIX is designed so that the safe path is the default:

- A **check** only reads. It never changes a setting and can be run at any time.
- A **fix** previews first, asks before it starts, takes a verified configuration snapshot, logs every command with its output and exit code, and rolls back on failure.
- Every value is single-quoted in the generated script; secrets are masked in logs and CSV; CSV cells are neutralised against formula injection.
- Security features never make a run fail unexpectedly: signing is off until you turn it on, and an unreachable collector never changes a run's result.

> **Important:** Test on a non-production server first, and keep a second root session open while changing SSH or PAM settings.

## Project structure

```
src/ScriptIX.Core     Engine, importers, reports and view models; embedded runtime.sh and the package scripts
src/ScriptIX.App      Windows user interface (WPF, MVVM)
src/ScriptIX.Cli      scriptix-cli command line tool
installer/            Inno Setup script for the Windows installer
packages/             Prebuilt Linux and AIX packages
tests-shell/          Shell test suite (POSIX compliance, runtime, packages)
tests-aix/            AIX validation plan
tools/                Release build and manifest tools
docs/                 Documentation and screenshots
samples/              Example rule file and command list
```

## Support, security and license

- **Questions and defects:** open an issue on the [issue tracker](https://github.com/AdhX56/ScriptIX/issues). Include the version (`scriptix-cli version`), the target platform and, where possible, the run log.
- **Security vulnerabilities:** do not open a public issue. Follow [SECURITY.md](SECURITY.md).
- **License:** Apache License, Version 2.0. See [LICENSE](LICENSE) and [NOTICE](NOTICE).

AIX is a trademark of International Business Machines Corporation. CIS and CIS Benchmarks are trademarks of the Center for Internet Security. ScriptIX is an independent project and is not affiliated with or endorsed by either organization.
