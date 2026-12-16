# Building ScriptIX

This document describes how to build ScriptIX from source, run the test suites, and produce the release files.

**Status:** verified on 2026-12-15 on Windows 11 with the .NET 8 SDK: 0 warnings, 0 errors. Shell suite: 30 of 30 files pass (Ubuntu 24.04 under WSL). See [the test report](engineering/TEST_REPORT.md).

## Prerequisites

| Tool | Version | Needed for |
|---|---|---|
| Windows | 10 or 11, x64 | Building and running the application |
| [.NET SDK](https://dotnet.microsoft.com/download/dotnet/8.0) | 8.0 or later | Everything |
| [Inno Setup](https://jrsoftware.org/isinfo.php) | 6 | The Windows installer only (`winget install JRSoftware.InnoSetup`) |
| Python 3, `dash`, `bash`, `openssl` | Any current | The shell test suite (Linux or WSL) |

`ScriptIX.Core` and `ScriptIX.Cli` build with `TreatWarningsAsErrors`; a warning fails the build.

## 1. Build

From the folder that contains `ScriptIX.sln`:

```powershell
dotnet restore ScriptIX.sln
dotnet build ScriptIX.sln -c Release --no-restore
```

Or double-click `build.bat`. It checks the SDK, builds, and publishes framework-dependent single-file executables to `dist\`:

| File | Description |
|---|---|
| `dist\ScriptIX.exe` | The Windows application (requires the .NET 8 Desktop Runtime) |
| `dist\scriptix-cli.exe` | The command line tool (requires the .NET 8 Runtime) |

`tools\run.bat` builds if necessary and starts the application. `tools\clean.bat` removes `bin`, `obj` and `dist`.

## 2. Test

**Shell suite.** The generated scripts and the `scriptix` package are POSIX `sh`; their tests run on Linux or WSL. Run them as root for the package tests, and without a controlling terminal, otherwise `t13` waits for a confirmation on `/dev/tty`:

```sh
cd tests/shell
for t in t*.py; do setsid -w python3 "$t" || echo "FAILED $t"; done
```

Every file must pass. The suite covers POSIX compliance on `dash` and `bash`, AIX compatibility rules, the runtime (snapshots, rollback, timeouts, signatures, collection) and the package command.

**Import tests.** The importers (CIS PDF layouts, compliance scan reports in PDF, `.nessus` and CSV, the pattern translation) are tested on Windows. Every PDF is built in memory from invented text, so no benchmark or scan report is needed:

```powershell
dotnet build tests\ScriptIX.ImportTests -c Release
dotnet tests\ScriptIX.ImportTests\bin\Release\net8.0\ScriptIX.ImportTests.dll
```

It prints the number of checks and exits with 1 when one fails. `tests/shell/t32_imported_patterns.py` runs the same patterns through `grep -E` under `dash`.

**AIX.** The suite cannot run AIX itself. Before claiming support for an AIX release, follow [tests/aix/AIX_VALIDATION_PLAN.md](https://github.com/AdhX56/ScriptIX/blob/main/tests/aix/AIX_VALIDATION_PLAN.md) on that release.

## 3. Release files

```powershell
powershell -ExecutionPolicy Bypass -File tools\build-release.ps1
```

The script reads the version from `src\ScriptIX.App\ScriptIX.App.csproj`, publishes self-contained single-file executables (no .NET runtime needed on the target PC) and writes to `out\`:

| File | Description |
|---|---|
| `ScriptIX-<version>-setup-win-x64.exe` | Installer, built from [installer/ScriptIX.iss](https://github.com/AdhX56/ScriptIX/blob/main/installer/ScriptIX.iss) |
| `ScriptIX-<version>-portable-win-x64.zip` | Portable edition, with `portable.txt`, the guide and the samples |
| `SHA256SUMS.txt` | SHA-256 of both |

Use `-SkipInstaller` when Inno Setup is not installed.

**Linux and AIX packages.** The packages are published as release assets and are not kept in the source tree. After a change to the shell side (`runtime.sh`, `scriptix.sh`), rebuild them:

```powershell
dist\scriptix-cli.exe package --out out\packages
```

## 4. Before publishing a release

1. Update the version in every project file (`<Version>` in the three `.csproj` files).
2. Update [CHANGELOG.md](https://github.com/AdhX56/ScriptIX/blob/main/CHANGELOG.md), [the change report](engineering/CHANGE_REPORT.md) and [the test report](engineering/TEST_REPORT.md).
3. After a change to [GUIDE.md](GUIDE.md), regenerate the in-app guide: `powershell -File docs\make-guide.ps1`.
4. Run `python tools/make_release_manifest.py`. It writes `out/RELEASE_MANIFEST.json` and fails when two places disagree about the version.
5. Build, run the import tests and the full shell suite, build the release files, and install the setup once on a clean machine.

## Checks before merging

A change is merged only when these pass:

| Check | Where | Command |
|---|---|---|
| Build (warnings are errors in Core and CLI) | Windows | `dotnet build ScriptIX.sln -c Release` |
| Import tests | Windows | `dotnet tests\ScriptIX.ImportTests\bin\Release\net8.0\ScriptIX.ImportTests.dll` |
| Version consistency | Windows or Linux | `python tools/make_release_manifest.py` |
| Shell suite | Linux or WSL, as root | `sudo setsid -w sh tests/shell/run-all.sh` |
