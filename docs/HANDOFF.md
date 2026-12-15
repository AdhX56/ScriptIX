# Developer handoff (read this first)

ScriptIX 2.9.8. C# .NET 8 WPF app (`src/ScriptIX.App`), shared logic (`src/ScriptIX.Core`), command line (`src/ScriptIX.Cli`).
The scripts it generates run on servers (AIX, Linux) as POSIX `sh`; their runtime is `src/ScriptIX.Core/Engine/runtime.sh`,
the installed command is `src/ScriptIX.Core/Packaging/scriptix.sh`.

## Do this first
1. `dotnet build ScriptIX.sln -c Release` on Windows with the .NET 8 SDK. Release files: `tools\build-release.ps1` (installer and portable, see BUILD.md). Builds clean as of 2026-12-15 (0 warnings, 0 errors);
   `TreatWarningsAsErrors` is on in Core.
2. `cd tests-shell && for t in t*.py; do python3 $t || echo FAILED $t; done` (Linux or WSL; needs dash, bash, openssl, root for t30). Expect all green (645 checks). Run without a terminal (`setsid -w`), or t13 waits for a YES on /dev/tty.
3. After changing `docs/GUIDE.md`, regenerate `docs/guide.html` on Windows: `powershell -File docs/make-guide.ps1`.
4. After changing the shell side, rebuild packages: `scriptix-cli package --out packages` (`packages/` holds 2.9.8 builds from 2026-12-15).
5. `python3 tools/make_release_manifest.py` (checks that every place that carries the version agrees).

## Rules that must keep holding
- Security never makes a run fail by default: signing is OFF (`--require-signature` or `/etc/scriptix/require_signed` turns it on);
  a collector that is down never changes the run's exit code. `--prod` still refuses a script that no longer matches its SHA-256.
- Scripts must stay POSIX `sh` and work on old AIX: no bashisms (tests t5, t6, t7, t9 enforce this).
- Never overwrite delivered evidence; never accept an unknown ssh host key silently; no secrets on command lines or in logs.
- Every release updates `docs/CHANGE_REPORT.md`, `TEST_REPORT.md`, version in all places, and keeps every test file green.
- Unsupported checks are never reported as pass.

## Map
- Collection: `runtime.sh` (`coll_*`, `collect_run`, `--collect*`), `scriptix.sh` (`do_collect`), app: `DeliveryProfiles.cs`, `DeliveryViewModel.cs`, panel at the end of `ResultsView.xaml`.
- Signatures: `runtime.sh` (`sig_check`, gate 2), `scriptix.sh` (`ext_sig`), `ScriptSigner.cs`, CLI `keygen|sign|verify-sig`.
- Tests: `tests-shell/` (t26 signatures, t27 timeouts, t28 ssh plumbing, t29 collection, t30 package collect, t31 profile rules). `render.py` builds a runtime script for tests.
- Not done / unverified: see `docs/CHANGE_REPORT.md` ("Known limits") and `TEST_REPORT.md`; AIX plan in `tests-aix/AIX_VALIDATION_PLAN.md`.
