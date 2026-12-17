<p align="center">
  <img src="docs/images/logo.png" width="88" alt="ScriptIX">
</p>

<h1 align="center">ScriptIX</h1>

<p align="center">
  Builds shell scripts that harden, audit and patch AIX, Linux and UNIX servers, with CIS benchmark compliance reports.<br>
  The servers only need a POSIX <code>sh</code>, which means anything from AIX 4.1 to 7.3 will do.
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
> This is the free, open-source edition of ScriptIX, and it stops at version 2.10.0. New versions, fixes and support now come with ScriptIX Pro, the paid edition. [See what Pro includes and how to get it](#scriptix-pro).

<p align="center">
  <img src="docs/images/rules.png" width="860" alt="ScriptIX application, Rules page">
</p>

ScriptIX writes shell scripts for servers. You give it the commands you would otherwise type by hand, or a CIS benchmark PDF, a compliance scan report or SCAP content, and it produces a single POSIX `sh` script. You can run that script on one server or on a few hundred, and ScriptIX collects the results and turns them into a report.

The script runs as-is on AIX 4.1 through 7.3, on current Linux distributions, and on Solaris, HP-UX and the BSDs. The target server needs nothing installed for it to work.

Before a generated script changes anything, it checks that it hasn't been altered, shows you what it is going to do, and asks you to confirm. It then takes a copy of the configuration it is about to touch. Every command it runs is logged, and if a command fails the script puts the old configuration back.

## Why ScriptIX

Most automation tools expect a fairly modern Linux server with Python, an agent or bash on it. Plenty of AIX machines, older UNIX boxes and locked-down production servers have none of those. Changes on those servers also tend to need a ticket, a second pair of eyes and a way to undo them. ScriptIX was written for that situation.

| | ScriptIX | Agent-based or Python-based tools |
|---|---|---|
| On the target | Nothing to install. The script uses POSIX `sh` and the standard tools, and it is safe for AIX ksh88. | An agent, or a supported version of Python |
| AIX | AIX 4.1 to 7.3, using the native commands (`chsec`, `chuser`, `no -p`, SRC, `installp`, `emgr`) | Usually only recent AIX, through extra modules |
| Servers you can't reach over the network | Carry a folder over, paste the script into a console, or let the server download it once | Needs SSH or an agent connection |
| Change control | Configuration snapshot with automatic rollback, signed scripts, approval by a second person, change windows, tickets, audit trail | Varies, and is often a separate product |
| Compliance evidence | Imports CIS PDFs and SCAP content, evaluates OVAL without `oscap`, and writes reports as PDF, Word, Excel, XCCDF or ARF | Usually a separate scanner and a separate reporting tool |

ScriptIX isn't meant to replace your configuration-management tool. Keep using it on the servers it can reach, and use ScriptIX on the ones it can't.

## ScriptIX Pro

ScriptIX Pro is the paid edition. This repository contains the free, open-source edition at version 2.10.0. It remains available under the Apache-2.0 licence, but it won't get any more releases, features or fixes. All further development goes into ScriptIX Pro.

| | ScriptIX (open source) | ScriptIX Pro (paid) |
|---|---|---|
| Price | Free | Paid licence |
| Version | 2.10.0, the last one | The current version, and each new release |
| New features | None | Yes |
| Bug and security fixes | None | Yes, and licensed customers come first |
| Support | The documentation in this repository | Direct help from the maintainer |
| Rollout help | None | Help getting a fleet set up, with signing and approval keys, and with patch waves |
| AIX validation | Not tested on real AIX hardware | Tested on the AIX levels you run |
| Custom rules and profiles | Write your own | Available on request |

If you want ScriptIX Pro, write to the maintainer at the address in [Updates and support](SUPPORT.md#updates-and-support). Mention which platforms you run, about how many servers you have, and what you need. The price depends on the size of the fleet and how much support you want, and you'll get a quote by reply.

## Contents

- [ScriptIX Pro](#scriptix-pro)
- [What people use it for](#what-people-use-it-for)
- [Features](#features)
- [Installation](#installation)
- [Getting started](#getting-started)
- [Documentation](#documentation)
- [Building from source](#building-from-source)
- [Repository layout](#repository-layout)
- [Contributing](#contributing)
- [Security](#security)
- [License](#license)

## What people use it for

| Task | How ScriptIX helps |
|---|---|
| Writing scripts for AIX | It produces ksh88-safe scripts for AIX 4.1 to 7.3 that don't need bash, GNU tools or Python. There are helpers for `chsec`, `chuser`, `no -p` and SRC services, and it can build installp packages. |
| Running commands across many servers | Run your own commands or checks on one server or hundreds, over SSH, through a jump host, or on servers you can't reach over the network at all. |
| CIS benchmarks | Open the CIS PDF, pick Level 1 or Level 2, check and fix one server or many, and export the results for the auditors. |
| Patch and vulnerability checks | Compare fileset, package and interim-fix levels with OVAL patch and CVE feeds. Your patch commands (`installp`, `emgr`, `dnf`, `yum`, `apt`, `zypper`) run as a logged script that checks itself. |
| Compliance scans | Run CIS and SCAP scans from Windows or on the server itself, by hand or once a day. The results are compatible with OpenSCAP. |
| Configuration backups | Back up `/etc` and any other paths, compare two backups, and restore one, on any UNIX system. |

## Features

ScriptIX comes in three parts. They all use the same script engine, so you get the same result whichever one you use.

| Part | Runs on | What it's for |
|---|---|---|
| ScriptIX for Windows (`ScriptIX.exe`) | Windows 10 and 11 | Building scripts, running them over SSH, collecting the results and writing reports |
| `scriptix-cli` | Windows, Linux, macOS | The same engine from the command line, for automation and pipelines. It can generate, sign, approve, patch, report and build the fleet dashboard. |
| `scriptix` package (`.deb`, `.rpm`, AIX `.rpm`, installp) | Linux and AIX servers | A command on the server itself, used much like OpenSCAP. It scans, applies, undoes, runs on a schedule, and can reach other servers over SSH. |

### Building scripts

You write one command per line. A line can say what output or exit code it expects (`## expect:`, `## expect-regex:`, `## expect-rc:`), which operating systems it applies to, and how long it may take. From one list you get an apply script, a check-only script and an undo script.

Two strict modes, AIX Strict and MAX Compatibility, refuse anything the target shell wouldn't run. Helper functions such as `setcfg`, `sysctl_set`, `fperm`, `fowner`, `line_add`, `line_del`, `svc_disable`, `aix_chsec`, `aix_chuser` and `aix_no` back up a file before they change it and do nothing if the setting is already right. `setcfg` also runs `sshd -t` before it touches the SSH configuration.

Each script understands `--selftest`, `--verify`, `--dry-run`, `--preflight`, `--only`, `--skip`, `--timeout`, `--ticket` and `--undo`.

### Running scripts

ScriptIX connects with OpenSSH or PuTTY. It handles keys, sudo, jump hosts (an HMC works as one) and per-server options, and it has five ways of copying the script over. You can group servers, roll a change out in stages that stop at the first failure, and compare the results of several servers side by side.

When there's no network path, you can carry a folder to the server that checks itself before it runs, paste the script into a console (HMC, iDRAC, iLO or a serial line), or let the server download it once from your workstation.

### Compliance

ScriptIX reads CIS benchmark PDFs whatever their layout, Tenable Nessus and Security Center reports (PDF, `.nessus` or CSV), XCCDF, OVAL, and SCAP data streams with their profiles and tailoring. It compiles OVAL to `awk`, so the target needs neither `oscap` nor bash. On the SCAP Security Guide content we tested, the results matched `oscap` 1.3.9.

You can fix only what failed, compare two scans, and record an exception for a rule with an owner, a reason and an expiry date.

### Production safety

A script won't change a server until it has taken a snapshot of the configuration and checked that the snapshot is good. If a command or a health check fails, it rolls back on its own. You can also give yourself a window in which you decide whether to keep the change or revert it.

Production mode adds more checks. You confirm the host name, attach a change ticket, and stay inside a change window. The script checks free disk space, allows only one run at a time per server, and verifies its own SHA-256. It can require an RSA signature too, and it sends an audit trail to syslog.

Four-eyes approval means a second person signs off on the exact script, for one ticket and for a limited time, using their own key. A server that requires approval refuses anything without it, and nobody can switch that off from the command line.

### Patching

A patch kit covers AIX (technology levels, service packs and interim fixes, with an `alt_disk_copy` clone to fall back on) or Linux (`dnf`, `yum`, `apt` or `zypper`, with security updates only or everything). It shows you what's pending without changing anything, runs prechecks that stop the run if something is wrong, and checks the result afterwards. It also tells you whether a reboot is needed, undoes the patch where the platform allows it, and comes with a runbook for rolling out in waves.

### Fleet dashboard

From the results you've collected, ScriptIX builds a single HTML page with a score for each server, the trend over time, what changed since the last run, the failures that turn up most often, and servers that haven't been scanned lately. It also writes the same data as JSON, and you can set a threshold so a scheduled job fails when the fleet drops below it.

### Reports

Reports can be exported to PDF, Word, Excel, HTML, Markdown, CSV, JSON, XCCDF and ARF, with your organization's name and logo. A copy of each run can go to as many as five collectors, and each copy is checked on arrival. Every run also leaves a short machine-readable summary.

The [feature reference](docs/FEATURES.md) goes through all of this in more detail.

## Installation

Download the [latest release](https://github.com/AdhX56/ScriptIX/releases/latest).

| Package | File | Notes |
|---|---|---|
| Windows installer | `ScriptIX-<version>-setup-win-x64.exe` | Installs for the current user, so you don't need administrator rights. It can also put `scriptix-cli` on your PATH. |
| Windows portable | `ScriptIX-<version>-portable-win-x64.zip` | Nothing to install. Settings are stored next to the program. |
| Linux and AIX | `.deb`, `.rpm`, AIX `.rpm`, `-aix.sh` (installp) | The command for the server. See [docs/PACKAGES.md](docs/PACKAGES.md). |
| `scriptix-cli` for Linux and macOS | `scriptix-cli-<version>-<os>-<arch>.tar.gz` | The command-line tool for automation hosts and pipelines, for x64 and arm64. It doesn't need .NET installed. |

The Windows versions don't need the .NET runtime either. To check a download, compare its hash with `SHA256SUMS.txt`:

```powershell
Get-FileHash .\ScriptIX-2.10.0-setup-win-x64.exe -Algorithm SHA256
```

The Windows programs aren't code-signed, so SmartScreen may ask you to confirm the first time you start one. [docs/INSTALL.md](docs/INSTALL.md) explains silent installs, upgrades and where ScriptIX keeps its data.

### Requirements

| | |
|---|---|
| Workstation | Windows 10 or 11 (x64). For remote runs you need the OpenSSH client or PuTTY, and PDF export uses Microsoft Edge or Google Chrome. |
| Automation host | `scriptix-cli` runs on Windows, Linux (x64 and arm64) and macOS (Intel and Apple silicon). |
| Target servers | AIX 4.1 or later (7.1 to 7.3 recommended), RHEL 6 or later and its rebuilds, Debian, Ubuntu, SUSE, Alpine, Solaris 10 and 11, FreeBSD, OpenBSD and HP-UX 11i. Changes need root or sudo. |

Not every feature works on every platform; the [support matrix](docs/FEATURES.md#where-it-runs) has the details. On a platform you haven't used it on before, run `sh SCRIPT --selftest` first.

## Getting started

1. Pick your rules. On the **Rules** page, open a CIS PDF, a scan report, SCAP content or a CSV or JSON rule file. You can also load the examples. Rules that ScriptIX considers risky are never ticked for you.
2. Click **Create script**. You get the apply script and, if you want it, a check-only script, each with its SHA-256.
3. Run the script over SSH on one or more servers, paste it into a session you already have open, or take it to a server offline.

   ```sh
   sh scriptix_apply.sh --verify     # check the script hasn't changed
   sh scriptix_apply.sh --dry-run    # show what it would do, change nothing
   sh scriptix_apply.sh              # confirm, take a snapshot, apply
   ```

4. Look at the results on the **Results** page. From there you can record exceptions and build a new script for just the rules that failed.
5. Export a report in whatever format your auditors want.

The [user guide](docs/GUIDE.md) walks through each of these with screenshots. You'll find the same guide in the app under **Help**.

Here's a patch rollout with four-eyes approval, done from the command line:

```sh
scriptix-cli patch --os linux --pm dnf --scope security --out kit   # write the plan, runbook and scripts
scriptix-cli sign kit/scriptix_apply.sh --key author.key            # the author signs
scriptix-cli approve kit/scriptix_apply.sh --key approver.key --ticket CHG0042   # someone else approves
# then on each server, one wave at a time:  sh scriptix_apply.sh --prod --require-approval --collect ...
scriptix-cli dashboard /srv/scriptix-results --out fleet.html       # check the whole fleet afterwards
```

## Documentation

| Document | What's in it |
|---|---|
| [User guide](docs/GUIDE.md) | A walkthrough by task, from the first start to the report |
| [Installation](docs/INSTALL.md) | The installer, the portable version, silent installs and where data is kept |
| [Packages](docs/PACKAGES.md) | The Linux and AIX packages and the `scriptix` command |
| [Features](docs/FEATURES.md) | Everything ScriptIX can do, grouped by task |
| [Reference](docs/REFERENCE.md) | Options, exit codes and file formats |
| [Screenshots](docs/SCREENSHOTS.md) | Each screen of the app |
| [Building](docs/BUILD.md) | How to build, test and release |
| [Architecture](docs/engineering/ARCHITECTURE.md) | How the parts fit together and the rules the code follows |
| [Changelog](CHANGELOG.md) | What changed in each version |
| [Change report](docs/engineering/CHANGE_REPORT.md) and [test report](docs/engineering/TEST_REPORT.md) | Engineering notes and test results for each release |

## Building from source

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows.

```powershell
git clone https://github.com/AdhX56/ScriptIX.git
cd ScriptIX
dotnet build ScriptIX.sln -c Release
```

| Task | Command |
|---|---|
| Build and publish to `dist\` | `build.bat` |
| Build the release files (installer, portable zip, checksums) | `powershell -ExecutionPolicy Bypass -File tools\build-release.ps1` |
| Build the Linux and AIX packages | `dist\scriptix-cli.exe package --out out\packages` |
| Run the import tests | `dotnet tests\ScriptIX.ImportTests\bin\Release\net8.0\ScriptIX.ImportTests.dll` |
| Run the shell tests (Linux or WSL) | `sudo setsid -w sh tests/shell/run-all.sh` |

[docs/BUILD.md](docs/BUILD.md) lists the prerequisites and the release checklist.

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

This repository is a frozen snapshot, so pull requests aren't accepted. You're still welcome to report bugs, and the fixes go into ScriptIX Pro. See [CONTRIBUTING.md](CONTRIBUTING.md) and [SUPPORT.md](SUPPORT.md).

## Security

Please don't report security problems in a public issue. [SECURITY.md](SECURITY.md) explains how to report them privately.

Try changes on a test server before production. When you change SSH or PAM settings, keep a second root session open so you can't lock yourself out.

## License

ScriptIX is licensed under the [Apache License, Version 2.0](LICENSE). [NOTICE](NOTICE) lists the third-party attributions.

AIX is a trademark of International Business Machines Corporation. CIS and CIS Benchmarks are trademarks of the Center for Internet Security. ScriptIX is an independent project and has no connection with either organization, nor is it endorsed by them.
