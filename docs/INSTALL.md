# Installing ScriptIX

> **Note:** this is the free open-source edition, 2.10.0, which is no longer updated. Newer versions come with [ScriptIX Pro](https://github.com/AdhX56/ScriptIX#scriptix-pro), the paid edition.

This document covers the Windows application (installer and portable edition), `scriptix-cli` for Linux and macOS, and the on-host `scriptix` package for Linux and AIX. All files are on the [Releases page](https://github.com/AdhX56/ScriptIX/releases/latest).

- [Verify the download](#verify-the-download)
- [Windows installer](#windows-installer)
- [Windows portable edition](#windows-portable-edition)
- [Where ScriptIX keeps its data](#where-scriptix-keeps-its-data)
- [scriptix-cli for Linux and macOS](#scriptix-cli-for-linux-and-macos)
- [Linux and AIX packages](#linux-and-aix-packages)
- [Building your own](#building-your-own)

## Verify the download

Each release includes `SHA256SUMS.txt`. Compare the hash of the file you downloaded with the line for that file:

```powershell
Get-FileHash .\ScriptIX-2.10.0-setup-win-x64.exe -Algorithm SHA256
```

The Windows binaries are not code-signed. Windows SmartScreen may show *Windows protected your PC* on first start; select **More info**, then **Run anyway**, after the hash matches.

## Windows installer

**File:** `ScriptIX-<version>-setup-win-x64.exe`  ·  **Requires:** Windows 10 or 11, x64. The .NET runtime is included.

### Interactive installation

1. Run the setup. Choose **Install for me only** (no administrator rights; installs to `%LOCALAPPDATA%\Programs\ScriptIX`) or **Install for all users** (administrator rights; installs to `C:\Program Files\ScriptIX`).

   ![Choose the install mode](images/setup-install-mode.png)

2. Accept the license.
3. Optionally select **Create a desktop shortcut** and **Add scriptix-cli to PATH**.

   ![Additional tasks](images/setup-tasks.png)

4. Select **Install**. ScriptIX appears in the Start menu with a shortcut to the offline guide.

### Unattended installation

The installer accepts the standard Inno Setup command-line switches, for software distribution tools such as Microsoft Intune or Configuration Manager:

```powershell
# Current user, no prompts, with the command line tool on the PATH
.\ScriptIX-2.10.0-setup-win-x64.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CURRENTUSER /TASKS="addtopath"

# All users (run elevated), custom folder, log file
.\ScriptIX-2.10.0-setup-win-x64.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /ALLUSERS /DIR="D:\Tools\ScriptIX" /LOG="C:\Temp\scriptix-setup.log"
```

| Switch | Effect |
|---|---|
| `/VERYSILENT` | No wizard and no progress window. `/SILENT` shows progress only. |
| `/SUPPRESSMSGBOXES` | Answers message boxes with their default. |
| `/CURRENTUSER`, `/ALLUSERS` | Install mode. `/ALLUSERS` requires elevation. |
| `/DIR="path"` | Installation folder. |
| `/TASKS="desktopicon,addtopath"` | Optional tasks. Omit for none. |
| `/LOG="file"` | Writes a setup log. |

Exit code `0` means success.

### Upgrading

Run the newer installer. It replaces the program files in place and keeps your settings. Close ScriptIX first, or let the installer close it.

### Uninstalling

Use **Settings > Apps > Installed apps > ScriptIX > Uninstall**, or run unattended:

```powershell
& "$env:LOCALAPPDATA\Programs\ScriptIX\unins000.exe" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART
```

The uninstaller removes the program files, the shortcuts and the PATH entry. Your settings and server list are kept (see [Where ScriptIX keeps its data](#where-scriptix-keeps-its-data)); delete that folder to remove them as well.

## Windows portable edition

**File:** `ScriptIX-<version>-portable-win-x64.zip`  ·  **Requires:** Windows 10 or 11, x64. Nothing is installed.

1. Right-click the zip and select **Extract All…**. Do not run ScriptIX from inside the zip.
2. Open the extracted folder and start **ScriptIX.exe**.

The folder contains:

| File | Purpose |
|---|---|
| `ScriptIX.exe` | The application. |
| `scriptix-cli.exe` | The command line tool. |
| `portable.txt` | Turns on portable mode (see below). |
| `guide.html` | The step-by-step guide, for offline reading. |
| `samples\` | An example rule file and command list. |

**Portable mode.** While `portable.txt` is next to `ScriptIX.exe`, all settings, the server list, logs and working files are kept in a `data` folder beside the exe, so the whole folder can be moved or carried on removable media. If that location cannot be written (for example a read-only share), ScriptIX falls back to the normal location. Delete `portable.txt` to always use the normal location.

## Where ScriptIX keeps its data

| Edition | Folder |
|---|---|
| Installer, or portable without `portable.txt` | `%LOCALAPPDATA%\ScriptIX` |
| Portable with `portable.txt` | `data\` next to `ScriptIX.exe` |

| File | Content |
|---|---|
| `servers.json` | Server list: names, groups, users, ports, key file paths, SSH options. Never passwords. |
| `delivery.json` | Collector destinations for **Send copies…**. |
| `signing.json` | Path of the signing key, when signing is used. Never the key itself. |
| `report.json` | Report details: title, names, organization, logo and pictures. |
| `autosave.json` | The last session, offered for restore on the next start. |
| `ssh\` | Working folders of SSH runs, including the results brought back. |
| `logs\crash_log.txt` | Details of any unexpected error. **Help > Open log folder** opens it. |

## scriptix-cli for Linux and macOS

**Files:** `scriptix-cli-<version>-linux-x64.tar.gz`, `-linux-arm64`, `-osx-x64`, `-osx-arm64`  ·  **Requires:** nothing; the .NET runtime is included.

The command-line tool for automation hosts, jump servers and pipelines: generate, sign, approve, patch kits, reports and the fleet dashboard. It is the same engine as the Windows application.

```sh
tar -xzf scriptix-cli-<version>-linux-x64.tar.gz
sudo install -m 755 scriptix-cli-<version>-linux-x64/scriptix-cli /usr/local/bin/
scriptix-cli version
```

On macOS, a downloaded binary is quarantined until you allow it: `xattr -d com.apple.quarantine scriptix-cli` (after checking the hash).

## Linux and AIX packages

The `scriptix` package installs the on-host scanner, its man page and the basic check content. Installation commands, package contents and verification are in [PACKAGES.md](PACKAGES.md). In summary:

| Platform | Install |
|---|---|
| Debian, Ubuntu | `sudo dpkg -i scriptix_2.10.0-<build>_all.deb` |
| RHEL, Rocky, AlmaLinux, Oracle Linux, SUSE | `sudo rpm -Uvh scriptix-2.10.0-<build>.noarch.rpm` |
| AIX 7.1 or later, with RPM | `rpm -Uvh scriptix-2.10.0-<build>.aix6.1.noarch.rpm` |
| AIX, installp | `sh scriptix-<fileset>-aix.sh --install` (without `--install` it only builds the `.bff` for SMIT or NIM) |

Use either the RPM or the installp package on AIX, not both. AIX filesets use a four-part version (V.R.M.F): ScriptIX uses the major and minor version, then the build day and minute, so `2.9.2540.861` is a 2.9 build. Every build therefore installs as an upgrade of the previous one.

After installation, `scriptix help` lists the commands and `man scriptix` documents them.

## Building your own

To build any of the above from source, see [BUILD.md](BUILD.md).
