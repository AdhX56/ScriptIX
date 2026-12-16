# Contributing to ScriptIX

Thank you for your interest in ScriptIX.

> **This repository is a public snapshot and does not take pull requests.** Development continues in ScriptIX Pro, a paid edition. Bug reports are welcome as issues. For updates and support, see [SUPPORT.md](SUPPORT.md#updates-and-support).

The rest of this document describes the engineering standards the code follows, for anyone building or changing their own copy under the license.

## Before you start

- **Bugs and features:** search the [issues](https://github.com/AdhX56/ScriptIX/issues) first, then open one with the matching template. For larger changes, agree on the approach in the issue before writing code.
- **Security vulnerabilities:** never open a public issue. Follow [SECURITY.md](SECURITY.md).
- **Conduct:** all participation is covered by the [Code of Conduct](CODE_OF_CONDUCT.md).

## Development environment

| Tool | Purpose |
|---|---|
| Windows 10 or 11, [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) | Application, CLI and import tests |
| Linux or WSL with Python 3, `dash`, `bash`, `openssl` | Shell test suite |
| [Inno Setup 6](https://jrsoftware.org/isinfo.php) | Windows installer (release builds only) |

Build and test instructions are in [docs/BUILD.md](docs/BUILD.md). The architecture and the rules the code must keep are in [docs/engineering/ARCHITECTURE.md](docs/engineering/ARCHITECTURE.md).

## Workflow

1. Fork the repository and create a branch from `main` (`fix/short-description` or `feature/short-description`).
2. Make the change, with tests.
3. Run the checks locally:
   ```powershell
   dotnet build ScriptIX.sln -c Release
   dotnet tests\ScriptIX.ImportTests\bin\Release\net8.0\ScriptIX.ImportTests.dll
   ```
   ```sh
   sudo setsid -w sh tests/shell/run-all.sh      # Linux or WSL
   ```
4. Add an entry to [CHANGELOG.md](CHANGELOG.md) under **Unreleased**.
5. Open a pull request and complete the template. The checks in step 3 must pass before review.

## Standards

**C#.** Follow the existing style and the settings in [.editorconfig](.editorconfig). `ScriptIX.Core` and `ScriptIX.Cli` build with warnings as errors.

**Generated scripts and the `scriptix` command.** Everything that runs on a server must be POSIX `sh` and must work on AIX `ksh88`:

- no bash-only syntax (`[[ ]]`, arrays, `$'...'`, `<<<`, process substitution);
- only POSIX options of `sed`, `awk`, `grep`, `find`, `tar` and `df`;
- every value that comes from the user is single-quoted when it is written into a script;
- secrets are never written to command lines, logs or reports.

The shell suite (`t5`, `t6`, `t7`, `t9`) enforces the compatibility rules.

**Safety rules that must always hold.** A change must not:

- make a check modify the server;
- let a modifying run skip its confirmation, recovery snapshot or integrity check;
- overwrite delivered evidence or accept an unknown SSH host key;
- report a check that could not run as passed.

**Commits.** Use the imperative mood and a short subject line (`Fix rollback of symlink targets`). Explain *why* in the body when it is not obvious.

## Licensing

By contributing, you agree that your contribution is licensed under the [Apache License 2.0](LICENSE), the license of this project.
