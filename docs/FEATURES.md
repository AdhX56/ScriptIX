# ScriptIX feature reference

ScriptIX is a shell script maker and server automation tool for AIX, Linux and UNIX: it turns your own commands, CIS benchmarks, compliance scan reports and SCAP content into one verified POSIX script, runs it on one server or a fleet, and reports the result. This is a tour of every capability, grouped by task. For a guided walkthrough with pictures see [GUIDE.md](GUIDE.md); for every option and file format see [REFERENCE.md](REFERENCE.md).

## Build and start

| File        | What it does |
|-------------|--------------|
| `build.bat` | Builds everything (needs the .NET 8 SDK or newer). Output: `dist\ScriptIX.exe` and `dist\scriptix-cli.exe` (command line). |
| `tools\run.bat`   | Builds if needed, then starts the app. |
| `tools\clean.bat` | Removes `bin`, `obj`, `dist` and the build log. |

Each `.bat` ends with `pause`, so the window never closes before you can read it.

## Use it

On first start a short intro walks through the pages (replay it any time from *Help*).

1. **Pick**: *Rules* → import a CIS benchmark PDF, a rule file (`.csv`, `.json`) or SCAP/XCCDF `.xml`
   (see `samples\sample_rules.csv`), choose a profile (Level 1 / Level 2) and tick rules. Or *My own commands* → type one command per line (see `samples\sample_commands.txt`).
2. **Create script**: you get an *apply* script, a *check-only* script and, when rules have undo commands, an *undo* script.
3. **On the server**: either press **Copy ready to paste** and paste the block into your SSH session (it writes the
   script, checks its SHA-256 and runs `--dry-run`; no scp needed), or save the `.sh`, copy it over and run:
   ```sh
   sh scriptix_apply.sh --verify      # SHA-256 where available, POSIX cksum fallback on legacy targets
   sh scriptix_apply.sh --selftest    # first time on this OS/shell: every tool present and behaving?
   sh scriptix_apply.sh --dry-run     # preview, changes nothing
   sh scriptix_apply.sh               # explains, asks "Apply? [y/N]", then runs
   sh scriptix_apply.sh --undo scriptix_apply_*/changes_*.manifest   # put it all back
   ```
   Or press **Run over SSH…**: Windows' own `ssh` runs the script on one or more servers in a console window and brings
   the results back. Choose the user, port, key, sudo, jump host, SSH options, transfer method and a restricted set of
   runtime arguments (`--only`, `--skip`, `--timeout`, `--dry-run`, `--stop-on-fail`). The app rejects arbitrary shell
   text in that argument field. Check scripts just run; other scripts still ask before they change anything.
   To hand it to someone else, press **Email…**: ScriptIX opens a draft in your own mail app (Outlook, Thunderbird,
   Mail) with the script(s) attached, a subject and a message that lists each SHA-256 and how to run it. Type your own
   subject and text, or press *Fill in for me*. You press Send; ScriptIX never sends mail or asks for a password.
4. **Review**: copy `results_*.csv` back, open it in *Results* (or drop it on the window). *Report details* adds a title, names, organization, notes, a logo and pictures
   (PNG, JPG, GIF, BMP). *Export* saves PDF, Word, Excel, HTML, Markdown, text, CSV or JSON, or all of them at once
   (PDF uses the Edge or Chrome on this PC; CSV holds the rows only, JSON has no pictures),
   or press *Fix failed* to build a script for just the rules that failed.

## Many servers

*Servers* keeps a list of your servers (name, group, user, port, key file, sudo; never a password). Tick some and:

- **Run on ticked** runs a script on all of them over SSH, one after the other, and brings the results back.
- **Side by side** shows the last results rule by rule, one column per server. Save it as CSV.
- **Package…** installs, updates or removes the `scriptix` package, sets a daily scan, scans with the installed
  scripts, or only fetches their last results.

## Two ways to scan, you choose

| | From Windows | On the server |
|---|---|---|
| What you need | the ScriptIX app, nothing on the server | the `scriptix` package, no Windows |
| SCAP scan | *Rules* > *Check only*, then *Run over SSH* or copy the script | `scriptix eval --profile P FILE` |
| Reports | *Results > Export* (PDF, Word, Excel, HTML, XCCDF, ARF, CSV, JSON...) | HTML, XCCDF, ARF, CSV |
| Guide, fixes, tailoring, content check | *SCAP* menu | `scriptix guide`, `fix`, `tailor`, `validate` |
| Other servers | *Servers* | `scriptix ssh` |
| Every day | *Servers > Package…* | `scriptix schedule` |

Both make the same check scripts, byte for byte, so the results are the same. PDF, Word, Excel and CVSS are only in the app.

## The scriptix package

The package builders create platform-specific installers from the current source. Ready-made packages are published with every release (see [PACKAGES.md](PACKAGES.md)); rebuild them from the app/CLI after changing the shell side, or to add your own scripts. The basic package content contains 36 checks (`basic`: accounts, files, sshd, network, kernel and AIX password rules; a small set of our own, not a benchmark). To put your own scripts inside, *Script > Packages…* (or *Servers > Package… > Save the files…*, or `scriptix-cli package`) makes:

| File | For | Install by hand |
|---|---|---|
| `scriptix_..._all.deb` | Debian, Ubuntu | `dpkg -i FILE` |
| `scriptix-...noarch.rpm` | RHEL, CentOS, Rocky, Alma, Oracle, Amazon Linux, SUSE, Fedora, Alpine | `rpm -Uvh FILE` |
| `scriptix-...aix6.1.noarch.rpm` | AIX 6.1+ when an RPM manager is installed | `rpm -Uvh FILE` |
| `scriptix-...-aix.sh` | AIX 4.1+ with native `backup`, `restore`, `ar` and `installp` | `sh FILE --install` |

The `-aix.sh` file holds everything and makes a real `scriptix.rte...bff` on AIX with AIX's own `backup` and `ar`
(`sh FILE`, for installp, smit or NIM), or installs it at once (`--install`). It needs no download. On AIX 4.1–6.1 this is the intended package path; an RPM package is only an alternative when a compatible RPM manager is already installed. Use the AIX `.rpm` or the fileset, not both.

Packages made in the app have the scripts from the Script page inside and, if you say yes, the SCAP file that is open
(`scriptix-cli package --content FILE.xml`). Each one puts a `scriptix` command on the server. Scanning needs only `sh` and
the system's own tools; SCAP commands need Perl 5.8+ (legacy AIX may need a compatible Perl installed separately; on a minimal Red Hat use `dnf install perl-interpreter`, and on Debian/Ubuntu use `apt install perl-base`). Installing runs nothing; the packages are not signed (compare `SHA256SUMS`).

Scan with a SCAP file (data stream, XCCDF or OVAL), as with oscap:

```sh
scriptix content                                   # the SCAP files here (SCAP Security Guide, or from the package)
scriptix info FILE.xml                             # what is inside, with the profiles
scriptix eval --profile cis_level1_server FILE.xml --report r.html --results r.xml --results-arf arf.xml
scriptix eval --profile cis_level1_server          # no file: the one made for this system
scriptix eval --profile P --remediate FILE.xml     # fix what failed (asks first), scan again; no undo, have a backup
scriptix report NAME                               # web page of the last run
scriptix guide --profile P FILE.xml --out g.html
scriptix fix --profile P --type ansible --results NAME FILE.xml   # bash, ansible, puppet...; script = a ScriptIX script of them
scriptix tailor --profile P --unselect RULE --set NAME=VALUE --out t.xml FILE.xml
scriptix eval --profile P --tailoring-file t.xml FILE.xml
scriptix add FILE.xml --profile P --name cis       # keep it as a check script: scan, schedule, status, ssh
scriptix ssh -c FILE.xml --profile P --out reports root@web1 root@aix1
scriptix xccdf eval --profile P --report r.html FILE.xml          # oscap's names and exit codes (0, 2, 1)
```

The other commands:

```sh
scriptix list                    # the scripts
scriptix scan                    # run the check scripts, keep the results (the last 30 scans)
scriptix status                  # last result of each script, and the schedule
scriptix results                 # what failed        (--all: every rule)
scriptix diff                    # what changed since the scan before
scriptix preflight               # is this server ready for the script? (read-only)
scriptix preview apply           # what the apply script would change
scriptix apply apply             # run it (asks first);  scriptix undo  puts it back
scriptix ssh root@web1 admin@db1:2222     # run the check scripts on other servers
scriptix ssh --sudo -i KEY -f servers.txt # many servers, with a key and sudo
scriptix ssh --apply apply root@web1      # run the apply script there (asks first)
scriptix servers                 # last result of every server; results, diff and export take --host HOST
scriptix schedule daily 02:30    # or: weekly sun 02:30, off   (cron.d, systemd timer or root's crontab)
scriptix add FILE.sh             # one more ScriptIX script;  remove, verify, export, selftest, help
```

`scriptix ssh` works like `oscap-ssh`, but the other server needs only `sh` and `sshd`, no ScriptIX and no oscap. The
script is sent, its hash is checked there, it runs, the results come back, and it is removed again. `ssh` asks for
passwords itself, once per server; they never pass through ScriptIX. New host keys are never accepted without asking.

A script that was changed after it was made is never run. Results stay in `/var/lib/scriptix` when the package is removed.

Tested: the `.deb` with dpkg and the `.rpm` with rpm 4.18 on Ubuntu 24.04, the command on dash, bash, ksh93, mksh, yash and
posh, and the SSH jobs with Windows' ssh as root and with sudo. The AIX `.rpm` was installed with Linux' rpm and

`scriptix eval` gave the same result as oscap 1.3.9 for every rule of the Ubuntu 22.04 CIS Level 1 Server profile, and its check
scripts were compared byte for byte with the app's for 44 profiles of the Ubuntu SCAP Security Guide.

Drag and drop works anywhere in the window: rules, SCAP files, command lists and results are recognised automatically.

## SCAP (what OpenSCAP does)

Open a SCAP data stream (`ssg-*-ds.xml`), an XCCDF benchmark or an OVAL/CVE file, pick a profile and press **Check only**.
The OVAL checks are compiled into the script and run by a small engine written in plain `awk`, so the server needs
neither oscap nor bash.

| OpenSCAP | ScriptIX |
|---|---|
| `oscap xccdf eval`, `oscap oval eval` | *Check only*, then run the script; on the server `scriptix eval` |
| `oscap info` | *SCAP > Info*, `scriptix info` |
| profiles, `--tailoring-file`, SCAP Workbench | *SCAP > Values*, the IN PROFILE column, *Load/Save tailoring* |
| `--results`, `--results-arf`, scores | *Results > Export > XCCDF / ARF*, the SCORE tile (default, flat, flat-unweighted, absolute) |
| `generate report` / `guide` / `fix` | *Export*, *SCAP > Security guide*, *SCAP > Export fixes* (Bash, Ansible, Puppet, Kubernetes, Ignition, blueprint, Kickstart, Bootc) |
| `--remediate` | *Fix failed*, `scriptix eval --remediate`. Both ask first. Undo covers only ScriptIX's own helpers, not the shell fixes of a SCAP file |
| `oscap-ssh` | *Run over SSH* on Windows, `scriptix ssh` on Linux and AIX (`ssh` asks for the password; it is never seen or stored) |
| `oscap-diff` | *Results > Compare* |
| SCE scripts, OCIL questions | run in the script / answered with *Your answer* on the Results page |
| `oscap cvss` | *SCAP > CVSS score* |
| `oscap ... validate` | *SCAP > Check this content*: ids and references (not a full schema validation) |

OVAL tests that run: textfilecontent54, file, filehash58, symlink, password, shadow, environmentvariable(58), variable,
family, uname, partition, sysctl, dpkginfo, rpminfo, systemdunitproperty, systemdunitdependency, interface,
inetlisteningservers, process58, runlevel, selinuxboolean, selinuxsecuritycontext, and on AIX fileset, oslevel, no and
interim_fix. Anything else ends as **NOT-CHECKED**, never as a pass. A tool that fails ends as **ERROR**.

Not included: image, VM and container scanning (`oscap-vm`, `oscap-podman`; run the script inside them instead), Windows,
LDAP, SQL and xmlfilecontent tests, rpmverify, schema (XSD) and Schematron validation, signature checks, CVSS 4, and
downloading content from the internet.

Checked against oscap 1.3.9 with the SSG content for Ubuntu 16.04-22.04 (about 2000 rules, dash and mawk): the same
result for every selected rule. The 22.04 content was also run on bash, mksh, ksh93, yash and busybox sh, with gawk,
gawk --posix and busybox awk, and on a hardened copy of the system. The AIX tests were
checked with stand-in commands only, not on a real AIX server.

## CIS benchmark PDFs (experimental)

Drop a CIS benchmark PDF on the window. ScriptIX reads each recommendation (`1.2.3 Title (Automated)`): its
profiles, the audit command and its expected output, and the remediation command. It does not need the CIS-CAT tool.

- Rules with a plain audit command and fix command are **Ready**.
- *Manual* recommendations, fixes written only as prose, and commands with placeholders such as `<user>` are
  marked **Needs review**. Fill them in on the rule's details panel before you tick them.
- The CIS audit scripts (`#!/usr/bin/env bash` blocks) are kept as one check that passes on `** PASS **`.

- Benchmarks that print commands without a `#` prompt (the AIX benchmarks) are read too: the monospace lines are
  the command, and the lines after "should yield the following output" are the expected result. "Should yield no
  output" means the output must be empty (error messages such as "does not exist" are not output).
- An Audit command that would change the server (for example `chuser`, `chsec`, `rm`, `sed -i`, `> file`) is never
  used as a check: it is listed as a problem and left to you.
- Older layouts (*Scored* / *Not Scored*, "Audit Procedure"), headings without a status, labels without a colon, and
  PDFs that print commands in their normal font (only `# command` lines are taken then) are read as well.
- The text reader measures each font to tell fixed from proportional pitch, ignores diagonal watermarks and "fake
  bold" double printing, only removes headers and footers that repeat at the edge of the page, and stops with a clear
  message for a password-protected, scanned or undecodable PDF.

PDF layouts vary between benchmarks. Look at what was imported before you create the script.

## CIS compliance scan reports

The results of a CIS compliance scan by a Tenable scanner (Nessus, Security Center / Tenable.sc) open directly, as a
PDF report, a `.nessus` file or a CSV export. Each failed or warning finding becomes a rule; passed checks are skipped.

- When the audit ran one command with an expected pattern (`cmd:` and `expect:` in the Policy Value), that command is
  the check and the pattern is translated from Perl style (`\h`, `\s`, `\d`, `\b`, `(?i)`) to the POSIX form every
  target's `grep -E` understands. `not_expect:` becomes "this output must be empty". A pattern that needs something
  POSIX does not have (look-ahead, back-references) is kept in the notes instead.
- "Manual Review Required" findings become a question in the check script, with the command to run.
- A PDF breaks long commands at the page margin and may drop a space there. The report prints each command twice
  (Policy Value and Actual Value), broken at different places; ScriptIX rebuilds the exact text from both. Where
  that is not possible the command stays in the notes and is not used. The `.nessus` and CSV exports have the exact text.
- Multi-line audit scripts, file-content and composite checks are not printed in the report: their notes say what
  was checked. Fixes are taken only from `# command` lines of the solution. Every finding is *Needs review*.

## Backup & Recovery workspace (standalone and opt-in)

The app has a separate **Backup & Recovery** tab. Select the entire `/etc` tree, individual security/PAM, network, service/startup, cron and package-state categories, or add custom absolute paths. **Full configuration backup** selects all offered categories and the selected OS profile's package-state paths.

Choose either **Save script only** or **Create backup kit** (script, README and selected-path list). On the target host the generated POSIX shell utility supports:

```sh
sh scriptix-backup.sh backup --dry-run
sh scriptix-backup.sh backup [--output /safe/backup/location]
sh scriptix-backup.sh verify ./scriptix_backup_HOST_TIMESTAMP
sh scriptix-backup.sh diff ./scriptix_backup_HOST_TIMESTAMP
sh scriptix-backup.sh restore ./scriptix_backup_HOST_TIMESTAMP       # preview only
sh scriptix-backup.sh restore ./scriptix_backup_HOST_TIMESTAMP --apply
```

The diff report identifies added, removed and changed files, with line-level diffs where the target `diff` supports them. Restore previews the archive first; `--apply` is required to write files back and creates a pre-restore backup before extraction. `--prune-new` is a separate destructive option. Use root for complete protected-file coverage and restore. Missing OS-specific paths are skipped with warnings instead of invalidating an otherwise useful backup.

This is a configuration-file backup, not a disk image or application-consistent database backup. POSIX `cksum` detects accidental corruption but is not cryptographic authentication. File ownership, modes and symlink behavior depend on the target `tar`; inspect them after restore. Store backups on protected/off-host media and test on a non-production machine.

**This workspace is independent.** Creating a kit or saving its script does not execute it. It provides a user-directed, reusable backup utility. In addition, modifying hardening scripts always take their own verified pre-change configuration snapshot; that mandatory safety snapshot does not depend on this workspace or its selections.

## Production servers: mandatory snapshots, rollback and safety prompts

Every modifying apply script, `--undo` operation and `--restore-snapshot` operation takes a new pre-operation configuration snapshot automatically. This applies even if the standalone Backup & Recovery workspace was never opened and even if an older generated script contains `SNAPSHOT=0`. Read-only check scripts and `--dry-run` previews do not take snapshots because they do not modify the host.

The snapshot captures regular files and discoverable symbolic-link targets under the complete `/etc` tree, the platform's cron configuration paths (including AIX `/var/adm/cron`), FreeBSD/DragonFly `/usr/local/etc`, and every additional absolute path supplied with `--snapshot-paths`. It records file content checksums, file and directory owner/mode information, symlink targets, a system-state record (services, packages, network/listening state and platform-specific settings where supported), and a post-run change report. Added, removed and modified files and directories are reported; line-level diffs for changed file contents are included when the target has `diff`. The snapshot directory is private to root (`umask 077`) because it may contain password hashes, keys and other secrets. Store or transfer it only through protected locations.

**Fail closed:** if ScriptIX cannot enumerate or copy all selected regular configuration files, or if the copied file fails checksum verification, it aborts before running the first change. It does not silently skip large files or continue without a recovery point. A modifying run therefore requires root access and sufficient free space. Symlink targets are captured where the target has `readlink` or a compatible `ls -ld` representation; check the snapshot index for any explicitly skipped entries. The portable copy preserves file contents plus basic file/directory ownership and mode; it is not a guarantee of ACL, extended-attribute, SELinux-label or full filesystem metadata preservation. Restore may need policy-specific relabeling or permissions review.

Failure-triggered rollback is enabled by default (`--rollback fail`): the first failed command stops subsequent script steps, ScriptIX replays its own tracked helper changes, and restores the pre-change snapshot. A failed health check also triggers rollback. `--rollback health` limits automatic rollback to failed health checks. Turning rollback off does **not** turn off the snapshot; it requires a separate two-stage target-side confirmation. Automatic rollback restores captured pre-existing files, symlinks, directory metadata and deleted empty directories. It deliberately leaves newly created, untracked files and directories in place to avoid deleting objects that an administrator or daemon may have created concurrently; those paths are listed as `ADDED` / `ADDED_DIR` in `CONFIG_CHANGES_AFTER_ROLLBACK.tsv` for review. The snapshot is a file-level recovery point, not a universal transaction: package operations, user/account changes not represented in captured files, running processes, databases, external storage and application data may need their own application-consistent backup and recovery plan.

A snapshot opt-out is deliberately difficult. Pass `--no-snapshot` only when running the generated script on the target; ScriptIX displays an extreme-risk warning and requires the exact uppercase word `YES` twice in two separate prompts. `-y`/`--yes`, Production mode, saved preferences and GUI checkboxes cannot bypass these prompts. If there is no interactive terminal, the opt-out is refused and the snapshot remains enabled. In the Windows SSH workflow, requesting an opt-out also triggers a separate local two-field confirmation; the target server then asks again.

| What you want | In the app (Script page, Production safety) | On the server |
|---|---|---|
| Back up now, change nothing | Backup & Recovery or Script page snapshot action | `sh scriptix_X.sh --snapshot-only` |
| Default modifying run | Mandatory snapshot and failure rollback are already enabled | Run normally; snapshot is always taken first |
| Stricter production guard | Tick Production mode | `--prod` (with `-y`, also requires `--confirm-host NAME`) |
| Deliberately disable snapshot for one run | Requires the separate extreme-risk confirmation when running over SSH | `--no-snapshot`, then type exact `YES` twice on the target |
| Roll back after any failed command or failed health check | Automatic rollback: fail | `--rollback fail` (default) |
| Roll back only after failed health checks | Automatic rollback: health | `--rollback health` |
| Deliberately disable automatic rollback | Two exact `YES` entries in the app, then two again on the target | `--rollback off` |
| Keep-or-revert window (a dead-man switch) | Keep-or-revert window | `--confirm-window 120`, then from a second login `--keep` or `--revert` |
| Your own health check | Your own health check | `--health-cmd 'systemctl is-active myapp'` |
| Add more paths to the snapshot | Extra paths to back up | `--snapshot-paths /opt/app/conf,/etc/myapp.conf` |
| Undo the recorded changes | | `--undo MANIFEST` (`--dry-run`, `--undo-only R1,R2`) |
| Restore a previous snapshot | | `--restore-snapshot DIR_OR_TAR` (the current state is snapshotted first) |

With the package: `scriptix snapshot NAME`, `scriptix restore NAME DIR`, `scriptix undo --only ID --dry-run`, `scriptix apply NAME --prod --ticket CHG0012345 --rollback fail`, `scriptix preflight`, `scriptix audit` and `scriptix summary`. `scan` and `ssh` take `--ticket REF` and `--no-syslog`.

## How the script gets onto other servers

The app asks which copy method to use (and can remember it per server, column "Copy by"): over the ssh login, scp, scp -O (old protocol, AIX), sftp or rsync. Automatic uses one login when it can, else scp, then the old scp protocol, then sftp. `scriptix ssh --via pipe|scp|scp-old|sftp|rsync` does the same from a server; on a terminal it asks.

## Air-gapped servers and servers this PC cannot reach

Everything above starts with an ssh connection from this PC. When that is not possible there are more ways, and none needs a connection:

| Situation | Use |
|---|---|
| A bastion or jump host sits in front of the servers | Servers list, column **JUMP HOST**: `ops@bastion` or `ops@bastion:2222` (several hops: commas). `scriptix ssh --jump ops@bastion` does the same. An HMC works as a bastion. |
| Old servers refuse the connection (no common key or host key algorithm, typical for old AIX) | Column **SSH OPTIONS**, e.g. `HostKeyAlgorithms=+ssh-rsa KexAlgorithms=+diffie-hellman-group14-sha1`. Only options that change how the connection is made are accepted. CLI: `--ssh-opt`. |
| The PC has PuTTY but no OpenSSH | Column **CLIENT**: PuTTY. Uses plink, pscp and psftp (on the PATH or in `C:\Program Files\PuTTY`). It asks for the password at each step, and has no jump host or options (put those in OpenSSH, or use Pageant). **Not tested on a real PC yet.** |
| No network path at all (USB stick, file share, ticket, e-mail) | Script page, **Without SSH**: a folder with the script, `run.sh`, `SHA256SUMS`, `README.txt` and paste parts. On the server: `sh run.sh`. It checks size and SHA-256, runs the script and keeps `results_*.csv` beside it; carry that file back and drop it on ScriptIX. CLI: `scriptix-cli handoff SCRIPT.sh`. |
| Only a console (HMC virtual terminal, iDRAC, iLO, serial) | The same folder has `paste/paste_01_of_NN.txt` ...: paste one part after the other. The last part rebuilds the files, checks them and says OK, or says to start again (a console that drops characters is caught). Text only goes through: files travel as base64, decoded with base64, openssl, Perl 5.8+ (if installed) or python3. Option "Small" makes 4 KB parts, "gzip" makes them smaller if the server has gzip. |
| The server can reach this PC, but this PC cannot reach the server | **Without SSH**, then "Let the servers download": `scriptix-cli serve FOLDER` serves the files for 30 minutes under a random address and prints the curl, wget and Perl 5.8+ commands (when Perl is installed) to type on the server. Plain http: only on a network you trust. |

Through an HMC: ssh to the HMC, open the partition with `mkvterm -m SYSTEM -p LPAR` and paste. A VIOS is an AIX shell after `oem_setup_env`. With NIM, put the folder into a script resource.

## Other files than CIS

CIS Benchmark PDFs, CIS compliance scan reports, SCAP and ScriptIX rule files open directly. Anything else (a STIG or vendor PDF, a Nessus scan, a Lynis report, a CSV exported from a scanner) is explained and you are asked how to read it first. Findings become rules that need review: nothing is ticked and no fix command is invented. On the command line add `--accept-non-cis`. The Rules page has a Select menu: all with a fix, Level 1, Level 2, Automated only, one chapter, invert, untick shown.

## AIX Strict compatibility mode

In the Windows app, enable **Script > Options > AIX Strict compatibility mode** before saving the generated script. With the CLI, add `--aix-strict` to `generate` or `validate`. The mode:

- restricts rule targets to `AIX`, `Unix` or `any` (the generated runtime still requires the host to identify as AIX before execution);
- rejects Bash items and the known non-portable constructs in ScriptIX's portability lint (for example `[[ ]]`, `local`, `sed -i`, `grep -P`, `find -printf`, `stat -c`, GNU `date -d` and `systemctl`);
- uses the POSIX script runtime and AIX base Korn shell, with a controlled system PATH; before execution it checks that the host is AIX, detects the release, rejects Bash, and checks for a Korn-shell `typeset` builtin. Its supported baseline is AIX 4.1+; AIX 4.x–6.1 is legacy/best-effort, while AIX 7.1–7.3 is the modern profile.

This is a conservative compatibility guard, **not** a universal command allowlist or a guarantee that every arbitrary utility and option exists on a particular TL/SP. Check command availability and semantics on the target before applying changes.

## MAX Compatibility Mode

Enable **MAX Compatibility Mode** on the Script page and select the intended target profile, or use `--max-compat --max-compat-profile PROFILE` with the CLI. Profiles include `AIX`, `Ubuntu`, `Debian`, `RHEL`, `CentOS`, `Rocky Linux`, `AlmaLinux`, `Oracle Linux`, `Amazon Linux`, `Fedora`, `Alpine`, `SUSE Linux Enterprise`, `openSUSE`, `Solaris`, `Illumos`, `FreeBSD`, `OpenBSD`, `NetBSD`, `Generic POSIX Unix` and `Auto`.

MAX mode uses POSIX shell syntax, blocks Bash rule items and the known portability-lint patterns, rejects rule targets that conflict with the selected OS family, and performs a runtime OS-family check before execution. `Auto` leaves family selection to the target detector. Older saved family names remain accepted for backward compatibility.

No mode can promise that every command will be present or accepted on every installation: packages, vendor utilities, local patches, permissions, mandatory access controls, and site policies vary. MAX mode is the strongest common-denominator profile, not a command whitelist or emulator. Use `--selftest`, dry-run, and a test LPAR/VM; inspect each command's required utilities and options before production use.

## AIX validation

The portable shell tests run on Linux and validate syntax, synthetic version detection and mocked AIX startup behavior; they do not prove compatibility with a real AIX ksh88 interpreter or native SRC tools. Before production rollout, run `/usr/bin/ksh tests/aix/preflight.ksh` on each supported AIX release/TL/SP and test package installation, remediation and undo on a non-production LPAR. Do not treat a host-side shell-parser pass as an AIX certification. The 4.1–6.1 tier is legacy/best-effort and is not an assertion of IBM support or full feature parity.

## Where it runs

The generated script uses only POSIX `sh` features and POSIX tool options. It does **not** need bash, GNU tools,
`timeout`, `mktemp`, `sed -i`, `tee`, `[[ ]]`, `local` or `echo -e`.

| System | Shell used | Status |
|---|---|---|
| AIX 4.1–6.1 | Base Korn shell (ksh88) | Legacy/best-effort profile. Uses version detection fallback to `uname`; basic POSIX scan/runtime only. Optional capabilities (SRC, security, networking and packaging utilities) are detected individually. Old releases are out of IBM regular support; test on the exact TL/SP before use. |
| AIX 7.1–7.3 | Base Korn shell (ksh88); ksh93 may also be installed | Modern compatibility profile. Includes native AIX helpers, with per-command capability checks. Current IBM lifecycle data lists AIX 7.3 TL5 and AIX 7.2 TL5 as active service streams; 7.1 has reached end of standard support. |
| AIX 3.1–3.2 | — | Not supported. These pre-4.x releases are outside the POSIX/Korn-shell baseline used by this runtime. |
| RHEL / CentOS / Rocky / Alma 6+, Oracle Linux | bash as sh | Full: engine + `sysctl_set`, `svc_disable` (systemd or SysV), file helpers |
| Debian / Ubuntu | dash | Full |
| SUSE / SLES | bash as sh | Full |
| Alpine / busybox | busybox ash | Full engine and file helpers |
| Solaris 10 / 11 | re-runs under `/usr/xpg4/bin/sh` | Engine, file helpers, `svc_disable` (SMF) |
| FreeBSD, OpenBSD | sh | Engine, file helpers, `sysctl_set`, `svc_disable` (rc.conf / rcctl) |
| HP-UX 11i | sh (POSIX) | Engine and file helpers |

A helper that does not apply to the OS returns *SKIPPED (not supported)*, never a false FAIL. Rules can be limited
to one OS (`## os: aix`, or the OS column in a rule file); they are SKIPPED elsewhere.

**Not sure about a server?** Run `sh SCRIPT --selftest` on it. It checks every tool and shell feature the script uses
(including a real timeout of a hung command) and prints one line per check and a final
`SELFTEST ... result=PASS|FAIL`. It changes nothing and does not need root.

## Script options

| Option | Meaning |
|---|---|
| `--selftest` | Check this server has everything the script needs. No root, changes nothing. |
| `--verify` | Check the script matches the SHA-256 shown in the app (uses sha256sum, shasum, openssl, digest, sha256 or csum). |
| `--dry-run` | Change nothing. Helpers print what they would change. |
| `-y`, `--yes` | Do not ask for confirmation. |
| `--stop-on-fail` | Stop at the first failure; the rest are SKIPPED. |
| `-v`, `--verbose` / `-q`, `--quiet` | Live progress for every command (start line, a line every 5 s while it runs, end line). On by default; `-q` shows only the results. |
| `--preflight` | Read-only readiness report for this server (privileges, integrity, disk space, lock, tools, audit logging). Exit 0 ready, 3 not ready. |
| `--ticket REF` / `--no-syslog` | Record a change ticket everywhere (log, audit trail, syslog, summary); keep the audit events out of syslog. |
| `--only ID,ID` / `--skip ID,ID` | Run only / leave out these IDs. |
| `--timeout SEC` | Time limit per command, 0 = none. A hung command is stopped and marked FAIL (TIMEOUT). |
| `--list` | List the commands. |
| `--undo MANIFEST` | Restore everything the helpers recorded, newest first. |

Exit codes: `0` all passed · `1` at least one failed · `2` usage error · `3` precondition failed (not root, lock held, no SHA tool) · `4` interrupted.

Output folder `./scriptix_<kind>_<host>_<time>/` (mode 0700): `run_*.txt` full log, `history_*.txt`, `results_*.csv`,
`changes_*.manifest` and `backup/`.

## Helpers

Use them in fix commands. Each one is idempotent (does nothing when already right), backs up first, records undo
data, and only previews in `--dry-run`.

| Helper | What it does |
|---|---|
| `setcfg FILE KEY VALUE [SEP]` | Set `KEY VALUE` in a config file. Skips sshd `Match` blocks, tests sshd_config with `sshd -t` before saving. |
| `sysctl_set KEY VALUE` | Linux/BSD kernel parameter, now and after reboot. |
| `fperm MODE FILE` / `fowner OWNER[:GROUP] FILE` | File mode / owner. |
| `line_add FILE LINE` / `line_del FILE REGEX` | Add a missing line / remove matching lines (no `sed -i`). |
| `svc_disable NAME` | Stop and disable a service: systemd, SysV, recognized AIX SRC/inittab and `/etc/rc.tcpip` startup entries, Solaris SMF, FreeBSD rc.conf, OpenBSD rcctl. Unknown AIX startup mechanisms are skipped as unsupported. |
| `aix_chsec FILE STANZA ATTR VALUE` | AIX stanza attribute (`/etc/security/user`, `login.cfg`...). |
| `aix_chuser ATTR=VALUE USER` | AIX user attribute. |
| `aix_no OPTION VALUE` | AIX network tunable, now and after reboot (`no -p`). |

## Markers for your own commands

Put them at the end of a line: `## expect: text`, `## expect-exact: text`, `## expect-regex: re`,
`## expect-not: text`, `## expect-rc: N`, `## timeout: N`, `## os: linux|aix|solaris|hpux|bsd|unix`, `## id: X`,
`## shell: bash`. A line starting with `#` names the next command. End a line with `\` to continue it.

## Command line

```
scriptix-cli generate INPUT [--out DIR] [--profile ID] [--all] [--check | --check-only] [--timeout N] [--stop-on-fail] [--no-redact] [--no-verbose]
scriptix-cli validate INPUT
scriptix-cli profiles FILE.xml
scriptix-cli info FILE.xml
scriptix-cli check-content FILE.xml
scriptix-cli guide FILE.xml [--profile ID] [--out F.html]
scriptix-cli fix FILE.xml --type bash|ansible|puppet|... [--profile ID] [--results F] [--out F]
scriptix-cli tailor FILE.xml [--profile ID] [--select A,B] [--unselect C,D] [--set NAME=VALUE] [--title T] [--out F.xml]
scriptix-cli oscap FILE.xml [--profile ID] [--out DIR]
scriptix-cli report RESULTS [--content FILE.xml] [--profile ID] [--xccdf F] [--arf F] [--html F] [--csv F] [--json F] [--md F] [--docx F] [--xlsx F]
scriptix-cli compare NOW BEFORE
scriptix-cli cvss VECTOR
scriptix-cli package [SCRIPT.sh...] [--content FILE.xml] [--type deb,rpm,aixrpm,aix] [--out DIR]
scriptix-cli matrix RESULTS... [--out F.csv]
scriptix-cli dashboard DIR|RESULTS... [--out F.html] [--json F.json] [--title T] [--stale-days N] [--fail-under PCT]
scriptix-cli patch --os linux --pm dnf|yum|apt|zypper [--scope security|all] [--reboot never|if-needed] [--out DIR]
scriptix-cli patch --os aix [--source DIR --level LEVEL] [--ifix FILE[=LABEL]]... [--alt-disk hdiskN] [--out DIR]
scriptix-cli keygen | sign | verify-sig | approve | verify-approval
scriptix-cli version
```

Commands that read SCAP content also take `--tailoring FILE`, `--set NAME=VALUE` and `--benchmark ID`.

`scriptix-cli` runs on Windows, Linux (x64, arm64) and macOS (Intel, Apple silicon); the release has a self-contained archive for each.

## Patching

`scriptix-cli patch` writes a patch kit: the plan as an editable rules file, a runbook, a read-only preview script, the apply script and, where the platform can undo, an undo script. Linux: `dnf`, `yum`, `apt` or `zypper`, security fixes only or all updates; the `dnf`/`yum` undo rolls back exactly the transaction the run made. AIX: technology levels and service packs from an lpp_source or NFS directory, interim fixes with `emgr` (removed again by the undo script), an optional `alt_disk_copy` clone of rootvg as the way back, and `lppchk -v` before and after. Every kit stops at the first failed precheck, skips steps that are already done and ends with a reboot decision. The runbook describes rolling out in waves: preview, sign and approve, one canary, a tenth, the rest, then confirm on the dashboard.

## Fleet dashboard

`scriptix-cli dashboard` (or **Results > Fleet dashboard…** in the app) turns a folder of collected results into one page: compliance per server with a trend line, what changed since each server's previous run, the most common failures across the fleet and the servers that were not scanned recently. The page is self-contained and works offline; `--json` gives the same data to other tools and `--fail-under` makes a scheduled job fail when compliance drops.

## Four-eyes approval

With `--require-approval`, or on servers with `/etc/scriptix/require_approval`, a modifying run needs `SCRIPT.approval` from a second person: `scriptix-cli approve` signs the script's SHA-256, a change ticket, the approver's name and an expiry with the approver's own key. The server checks it against `/etc/scriptix/approver_keys/`, refuses an approval made with the key that signed the script, and records the approver in the audit trail.

## Safety

* Every value you type is single-quoted in the script, so nothing is expanded by accident.
* Only one ScriptIX run at a time per server (lock in `/var/run` or `/tmp`, stale locks are detected).
* Passwords, tokens and secrets are masked in logs and CSV (can be turned off).
* CSV cells that start with `= + - @` are neutralised so a spreadsheet cannot run them.
* Always run `--dry-run` first, on a test server first, and keep a second root session open while changing SSH or PAM.

## Project layout

```
src/ScriptIX.Core   engine, importers, reports, view-models (no WPF), runtime.sh, oval.awk and the packages' scripts, scap.pl included (embedded)
src/ScriptIX.App    WPF views (MVVM, no logic in code-behind)
src/ScriptIX.Cli    scriptix-cli.exe
docs/               the step-by-step guide (GUIDE.md; make-guide.ps1 makes the guide.html that is in the app)
samples/            sample_rules.csv, sample_commands.txt
```

## License

Apache License, Version 2.0. See [LICENSE](https://github.com/AdhX56/ScriptIX/blob/main/LICENSE) and [NOTICE](https://github.com/AdhX56/ScriptIX/blob/main/NOTICE).
