# ScriptIX screen by screen

Screenshots of ScriptIX 2.9.6 on Windows 11, in the order of a typical engagement. The servers, names and addresses are examples. The results come from a real check run on a test Linux host.

- [First start](#first-start)
- [1 Rules: choose what to check](#1-rules-choose-what-to-check)
- [2 Script: generate and deliver](#2-script-generate-and-deliver)
- [3 Servers: run on a fleet](#3-servers-run-on-a-fleet)
- [4 Results: review and report](#4-results-review-and-report)
- [Backup & Recovery](#backup--recovery)
- [Help](#help)
- [Windows installer](#windows-installer)

## First start

A short introduction explains the four steps. It can be replayed from **Help > Replay intro**.

![Introduction on first start](images/welcome.png)

## 1 Rules: choose what to check

**Empty workspace.** Open a CIS benchmark PDF, SCAP/XCCDF content or a rule table, or load the built-in examples.

![The Rules page before a file is opened](images/rules-empty.png)

**Rules loaded.** Each rule is classified as *Ready*, *Needs review* or *Risky*. Ready rules are ticked by default; risky ones never are. The counters at the top update as you tick.

![The Rules page with the example rules](images/rules.png)

**SCAP content.** When a SCAP data stream holds several profiles, choose the profile first, then tick within it. (This picture was taken with an earlier version; the page works the same way in 2.9.6.)

![Choosing a SCAP profile](images/rules-scap.png)

**A CIS benchmark PDF.** The CIS IBM AIX 7.1 Benchmark v2.0.0 opened directly. ScriptIX reads the audit command and the expected output of each recommendation; anything it cannot read with confidence is marked *Needs review*, and nothing is guessed. The PDF itself is not part of this project: download it from CIS.

![The Rules page with the CIS AIX 7.1 benchmark imported](images/rules-cis-pdf.png)

After the import, a summary says how many recommendations got a check, which ones CIS marks Manual, and which rows could not be used and why. Here two Audit sections held commands that would change the server, so they were not used as checks.

![The CIS PDF import summary](images/cis-import-summary.png)

**Your own commands.** Instead of a benchmark, type or import one command per line. Markers such as `## expect:` and `## os: aix` set the expected result and the target platform. Commands that look like they change the server are listed for review.

![My own commands](images/own-commands.png)

## 2 Script: generate and deliver

**The generated script.** The apply and check-only scripts, their SHA-256, the options that were baked in, and the exact commands to verify, preview, apply, undo and restore on the server.

![The Script page](images/script.png)

**Run over SSH.** Run the script on one or more servers through Windows OpenSSH or PuTTY, with an optional jump host, SSH options and a restricted set of run arguments. The results are brought back automatically.

![Run over SSH](images/run-over-ssh.png)

**Email.** Opens a draft in your own mail application with the scripts attached and their SHA-256 listed. ScriptIX never sends mail itself.

![Email the script](images/email.png)

**Without SSH.** For servers this PC cannot reach: a self-verifying folder to carry on removable media, or to paste into a console in parts.

![Hand-off for a server without a connection](images/offline-handoff.png)

## 3 Servers: run on a fleet

**Add servers.** Several names at once, with a group, user, port, key file and sudo.

![Adding servers](images/servers-add.png)

**The server list.** Tick servers to run a script on all of them, compare their last results side by side, or manage the on-host package.

![The Servers page](images/servers.png)

**The scriptix package.** Install or update the on-host scanner on the ticked servers, schedule a daily scan, scan now, collect the last results, or remove it.

![The package panel](images/package.png)

## 4 Results: review and report

**Results of a run.** Totals and pass rate, a filterable list of rules, and for each one the command, the expected value and the evidence. Record your own answer and reason where a finding is accepted, re-run the failures, or build a fix script for the failures only.

![The Results page](images/results.png)

**Report details.** Title, names, organization, notes, a logo and pictures for the exported report (PDF, Word, Excel, HTML).

![Report details](images/report-details.png)

**Send copies.** Keep a verified copy of every run's reports and logs on a collector server or share. The copy is checked with SHA-256 at the destination and never overwritten.

![Send copies of the reports](images/send-copies.png)

## Backup & Recovery

A standalone configuration backup tool: choose a full or selective backup, then save the script or a complete kit with instructions. The generated tool supports dry run, backup, verify, diff and restore preview.

![The Backup & Recovery workspace](images/backup.png)

## Help

Searchable help for every topic, the full step-by-step guide, the introduction and the log folder.

![Help](images/help.png)

## Windows installer

**Install mode.** Install for the current user without administrator rights, or for all users.

![Select the install mode](images/setup-install-mode.png)

**License.**

![License agreement](images/setup-license.png)

**Optional tasks.** A desktop shortcut, and `scriptix-cli` on the PATH.

![Additional tasks](images/setup-tasks.png)
