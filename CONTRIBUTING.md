# Contributing to ScriptIX

Thanks for taking an interest in ScriptIX.

> This repository is a public snapshot, and it doesn't accept pull requests. Development carries on in ScriptIX Pro, the paid edition. You're welcome to report bugs as issues, and [SUPPORT.md](SUPPORT.md#updates-and-support) explains how to get updates and support.

The license lets you build and change your own copy. The rest of this page describes how the code is put together and the rules it follows, which you'll want to know if you do.

## Before you start

Search the [issues](https://github.com/AdhX56/ScriptIX/issues) before you open a new one, and use the template that fits. Security problems don't belong in a public issue, so please follow [SECURITY.md](SECURITY.md) for those. Everyone taking part is expected to follow the [Code of Conduct](CODE_OF_CONDUCT.md).

## What you need

| Tool | Used for |
|---|---|
| Windows 10 or 11 with the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) | The app, the command-line tool and the import tests |
| Linux or WSL with Python 3, `dash`, `bash` and `openssl` | The shell tests |
| [Inno Setup 6](https://jrsoftware.org/isinfo.php) | The Windows installer, and only for release builds |

[docs/BUILD.md](docs/BUILD.md) explains how to build and test. [docs/engineering/ARCHITECTURE.md](docs/engineering/ARCHITECTURE.md) explains how the parts fit together and which rules the code has to keep.

## Checking a change

Build the solution and run the import tests on Windows:

```powershell
dotnet build ScriptIX.sln -c Release
dotnet tests\ScriptIX.ImportTests\bin\Release\net8.0\ScriptIX.ImportTests.dll
```

Then run the shell tests on Linux or WSL:

```sh
sudo setsid -w sh tests/shell/run-all.sh
```

Note what you changed in [CHANGELOG.md](CHANGELOG.md) under **Unreleased**.

## Rules the code follows

The C# code follows the existing style and the settings in [.editorconfig](.editorconfig). `ScriptIX.Core` and `ScriptIX.Cli` treat compiler warnings as errors.

Anything that runs on a server, meaning the generated scripts and the `scriptix` command, has to be plain POSIX `sh` that also works under AIX `ksh88`. In practice that means no bash syntax such as `[[ ]]`, arrays, `$'...'`, `<<<` or process substitution, and only the POSIX options of `sed`, `awk`, `grep`, `find`, `tar` and `df`. Any value a user typed is single-quoted before it goes into a script, and passwords and keys are kept out of command lines, logs and reports. Tests `t5`, `t6`, `t7` and `t9` in the shell suite check most of this.

A few things must stay true after any change. A check must not change the server. A run that changes the server must still ask for confirmation, take its snapshot and verify its own checksum. Evidence that has been delivered to a collector must not be overwritten, and an unknown SSH host key must not be accepted. A check that couldn't run must not show up as passed.

Write commit subjects as a short instruction, for example `Fix rollback of symlink targets`, and use the body to explain why when the reason isn't obvious.

## License

Anything you contribute is licensed under the [Apache License 2.0](LICENSE), the same as the rest of the project.
