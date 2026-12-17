---
title: ScriptIX
description: Free, open-source tool for AIX, Linux and UNIX server hardening, CIS benchmark compliance checks and patching, using one POSIX shell script with no agent on the server.
nav_order: 1
permalink: /
---

# ScriptIX

Configuration, compliance and patching for AIX, Linux and UNIX fleets, with nothing installed on the target.
{: .fs-6 .fw-300 }

[Download](https://github.com/AdhX56/ScriptIX/releases/latest){: .btn .btn-primary .mr-2 } [User guide](GUIDE.md){: .btn .mr-2 } [Source](https://github.com/AdhX56/ScriptIX){: .btn }

![ScriptIX, Rules page](images/rules.png)

ScriptIX turns the commands you would type by hand, a CIS benchmark, a compliance scan report or SCAP content into one verified POSIX `sh` script. The same script runs on AIX 4.1 through 7.3, current Linux distributions, Solaris, HP-UX and the BSDs, without an agent, Python or bash on the server. Every script checks its own integrity, previews its changes, snapshots the configuration, logs each command and rolls back on failure.

## What it does

| | |
|---|---|
| **Script maker** | Your own commands, one per line, with expectations, OS filters and time limits; apply, check and undo scripts from one list; strict AIX and maximum-compatibility modes. |
| **Compliance** | CIS benchmark PDFs, Nessus and Security Center reports, XCCDF, OVAL and SCAP data streams. OVAL runs as `awk` on the server. Reports in PDF, Word, Excel, HTML, XCCDF and ARF. |
| **Patching** | Patch kits for AIX (TL/SP, interim fixes, `alt_disk_copy` rollback) and Linux (`dnf`, `yum`, `apt`, `zypper`) with preview, prechecks, verification, undo and a runbook for rolling out in waves. |
| **Fleet** | SSH with OpenSSH or PuTTY, jump hosts, staged rollouts, offline hand-off, verified collection of results, and a fleet compliance dashboard with trends and drift. |
| **Change control** | Production mode, change tickets and windows, RSA signatures, four-eyes approval, exceptions with expiry, and an audit trail forwarded to syslog. |

## Where to start

- [Installation](INSTALL.md): the Windows application, the portable edition, `scriptix-cli` for Linux and macOS.
- [User guide](GUIDE.md): from the first start to the report, with screenshots.
- [Packages](PACKAGES.md): the `scriptix` command for Linux and AIX servers.
- [Features](FEATURES.md) and [Reference](REFERENCE.md): every option, exit code and file format.

## Status

ScriptIX is tested on Linux with `dash` and `bash`, and its AIX compatibility is checked statically against ksh88 rules. Validation on real AIX systems is planned: see the [AIX validation plan](https://github.com/AdhX56/ScriptIX/blob/main/tests/aix/AIX_VALIDATION_PLAN.md). Try changes on a test system first, as with any tool that changes servers.

This site documents the free, open-source edition, 2.10.0, which is no longer updated. Newer versions and support come with ScriptIX Pro, the paid edition: see [Updates and support](https://github.com/AdhX56/ScriptIX/blob/main/SUPPORT.md#updates-and-support).
